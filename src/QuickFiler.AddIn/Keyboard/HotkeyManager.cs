using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using static QuickFiler.AddIn.Keyboard.NativeMethods;

namespace QuickFiler.AddIn.Keyboard
{
    /// <summary>
    /// 插件快捷键。
    /// - 线程级键盘钩子（只挂 Outlook UI 线程）：先于 Outlook 窗口收到按键，命中后吞掉，覆盖 Outlook 自带快捷键。
    /// - 强制模式另加低级键盘钩子：先于其他程序的全局热键收到按键，仅 Outlook 在前台时吞掉。
    /// 钩子回调只做判断与投递，动作通过 SynchronizationContext 异步执行。
    /// </summary>
    sealed class HotkeyManager : IDisposable
    {
        readonly Action _onHotkey;
        readonly Func<bool> _isEnabled;
        readonly HookProc _threadProc;
        readonly HookProc _llProc;
        readonly uint _pid = (uint)Process.GetCurrentProcess().Id;

        SynchronizationContext _context;
        Hotkey _hotkey;
        IntPtr _threadHook = IntPtr.Zero;
        IntPtr _llHook = IntPtr.Zero;
        bool _threadSwallowing;
        bool _llSwallowing;

        public HotkeyManager(Action onHotkey, Func<bool> isEnabled)
        {
            _onHotkey = onHotkey;
            _isEnabled = isEnabled;
            // 委托必须由字段持有，防止被 GC 回收后钩子回调崩溃
            _threadProc = ThreadHookProc;
            _llProc = LowLevelHookProc;
        }

        /// <summary>安装钩子；须在 Outlook UI 线程调用。</summary>
        public void Apply(Hotkey hotkey, bool force)
        {
            Uninstall();
            _hotkey = hotkey;
            if (!hotkey.IsValid)
                return;
            _context = SynchronizationContext.Current;
            _threadHook = SetWindowsHookEx(WH_KEYBOARD, _threadProc, IntPtr.Zero, GetCurrentThreadId());
            if (_threadHook == IntPtr.Zero)
                Log.Error("安装键盘钩子失败，错误码 " + Marshal.GetLastWin32Error());
            if (force)
            {
                _llHook = SetWindowsHookEx(WH_KEYBOARD_LL, _llProc, GetModuleHandle(null), 0);
                if (_llHook == IntPtr.Zero)
                    Log.Error("安装低级键盘钩子失败，错误码 " + Marshal.GetLastWin32Error());
            }
        }

        /// <summary>
        /// 检测组合键是否已被其他程序注册为全局热键（线程级钩子无法抢先这类热键）。
        /// Outlook 自带快捷键不是全局热键，不会被检测为冲突，由线程级钩子覆盖。
        /// </summary>
        public static bool IsTakenGlobally(Hotkey hk)
        {
            const int probeId = 0x5146; // "QF"
            uint mods = MOD_NOREPEAT | (hk.Ctrl ? MOD_CONTROL : 0) | (hk.Alt ? MOD_ALT : 0) | (hk.Shift ? MOD_SHIFT : 0);
            if (!RegisterHotKey(IntPtr.Zero, probeId, mods, (uint)hk.Key))
                return true;
            UnregisterHotKey(IntPtr.Zero, probeId);
            return false;
        }

        IntPtr ThreadHookProc(int nCode, IntPtr wParam, IntPtr lParam)
        {
            try
            {
                if (nCode == HC_ACTION && (int)wParam == (int)_hotkey.Key)
                {
                    long flags = lParam.ToInt64();
                    bool up = (flags & 0x80000000L) != 0;
                    bool repeat = !up && (flags & 0x40000000L) != 0;
                    if (up)
                    {
                        // 吞掉与已处理的 KeyDown 配对的 KeyUp
                        if (_threadSwallowing)
                        {
                            _threadSwallowing = false;
                            return (IntPtr)1;
                        }
                    }
                    else if (ModifiersMatch(GetKeyState) && _isEnabled())
                    {
                        if (!repeat)
                            Fire();
                        _threadSwallowing = true;
                        return (IntPtr)1;
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Error("键盘钩子异常", ex);
            }
            return CallNextHookEx(_threadHook, nCode, wParam, lParam);
        }

        IntPtr LowLevelHookProc(int nCode, IntPtr wParam, IntPtr lParam)
        {
            try
            {
                if (nCode == HC_ACTION)
                {
                    var data = Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(lParam);
                    if (data.vkCode == (uint)_hotkey.Key)
                    {
                        int msg = (int)wParam;
                        bool down = msg == WM_KEYDOWN || msg == WM_SYSKEYDOWN;
                        if (!down)
                        {
                            if (_llSwallowing)
                            {
                                _llSwallowing = false;
                                return (IntPtr)1;
                            }
                        }
                        else if (OutlookIsForeground() && ModifiersMatch(GetAsyncKeyState) && _isEnabled())
                        {
                            if (!_llSwallowing)
                                Fire();
                            _llSwallowing = true;
                            return (IntPtr)1;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Error("低级键盘钩子异常", ex);
            }
            return CallNextHookEx(_llHook, nCode, wParam, lParam);
        }

        bool ModifiersMatch(Func<int, short> keyState)
        {
            bool ctrl = keyState(VK_CONTROL) < 0;
            bool alt = keyState(VK_MENU) < 0;
            bool shift = keyState(VK_SHIFT) < 0;
            return ctrl == _hotkey.Ctrl && alt == _hotkey.Alt && shift == _hotkey.Shift;
        }

        bool OutlookIsForeground()
        {
            GetWindowThreadProcessId(GetForegroundWindow(), out var pid);
            return pid == _pid;
        }

        void Fire()
        {
            if (_context != null)
                _context.Post(_ => SafeInvoke(), null);
            else
                SafeInvoke();
        }

        void SafeInvoke()
        {
            try
            {
                _onHotkey();
            }
            catch (Exception ex)
            {
                Log.Error("快捷键动作失败", ex);
            }
        }

        void Uninstall()
        {
            if (_threadHook != IntPtr.Zero)
                UnhookWindowsHookEx(_threadHook);
            if (_llHook != IntPtr.Zero)
                UnhookWindowsHookEx(_llHook);
            _threadHook = _llHook = IntPtr.Zero;
            _threadSwallowing = _llSwallowing = false;
        }

        public void Dispose()
        {
            Uninstall();
        }
    }
}
