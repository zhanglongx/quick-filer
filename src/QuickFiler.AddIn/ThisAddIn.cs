using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using QuickFiler.AddIn.Keyboard;
using QuickFiler.AddIn.Mail;
using QuickFiler.AddIn.UI;
using Office = Microsoft.Office.Core;
using Outlook = Microsoft.Office.Interop.Outlook;

namespace QuickFiler.AddIn
{
    public partial class ThisAddIn
    {
        const string Title = "QuickFiler";

        AppServices _services;
        HotkeyManager _hotkeys;
        /// <summary>对话框打开期间为 true：快捷键放行，避免重入。</summary>
        bool _busy;

        void ThisAddIn_Startup(object sender, EventArgs e)
        {
            // 快捷键与异步续延需要投递回 UI 线程
            if (SynchronizationContext.Current == null)
                SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());

            try
            {
                _services = new AppServices();
                _services.Start();
                _hotkeys = new HotkeyManager(() => SaveFromContext(null), () => !_busy);
                ApplyHotkey();
                Log.Info("插件已启动");
            }
            catch (Exception ex)
            {
                Log.Error("插件启动失败", ex);
            }
        }

        void ThisAddIn_Shutdown(object sender, EventArgs e)
        {
            _hotkeys?.Dispose();
            _services?.Dispose();
        }

        protected override Office.IRibbonExtensibility CreateRibbonExtensibilityObject()
        {
            return new Ribbon();
        }

        void ApplyHotkey()
        {
            if (!Hotkey.TryParse(_services.Settings.Hotkey, out var hk))
            {
                Log.Error("快捷键设置无效: " + _services.Settings.Hotkey);
                return;
            }
            _hotkeys.Apply(hk, _services.Settings.ForceHotkey);
            if (!_services.Settings.ForceHotkey && HotkeyManager.IsTakenGlobally(hk))
                Log.Info($"快捷键 {hk} 已被其他程序注册为全局热键，可能无法触发；可更换或开启强制模式");
        }

        /// <summary>
        /// 保存附件入口。context：功能区/右键菜单传入的上下文；快捷键触发时为 null，按当前活动窗口取邮件。
        /// </summary>
        internal void SaveFromContext(object context)
        {
            if (_busy || _services == null)
                return;
            _busy = true;
            try
            {
                if (!EnsureConfigured())
                    return;
                var items = Collect(context);
                if (items.Count == 0)
                {
                    MessageBox.Show(OwnerWindow(), "所选邮件没有可保存的附件。", Title, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                using (var dlg = new SaveDialog(_services, items))
                    dlg.ShowDialog(OwnerWindow());
            }
            catch (Exception ex)
            {
                Log.Error("保存附件失败", ex);
                MessageBox.Show(OwnerWindow(), "出错：" + ex.Message, Title, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                _busy = false;
            }
        }

        List<AttachmentItem> Collect(object context)
        {
            if (context == null)
                context = Application.ActiveWindow();
            switch (context)
            {
                case Outlook.AttachmentSelection atts:
                    return MailReader.FromAttachmentSelection(atts);
                case Outlook.Selection sel:
                    return MailReader.FromSelection(sel);
                case Outlook.Inspector insp:
                    return insp.CurrentItem is Outlook.MailItem m
                        ? MailReader.FromMails(new[] { m }, null)
                        : new List<AttachmentItem>();
                case Outlook.Explorer exp:
                    return MailReader.FromSelection(MailReader.SafeGet(() => exp.Selection));
                default:
                    return new List<AttachmentItem>();
            }
        }

        /// <summary>未配置根目录时引导设置；返回是否已配置。</summary>
        bool EnsureConfigured()
        {
            if (_services.Settings.Roots.Count > 0)
                return true;
            ShowSettingsCore("首次使用：请添加至少一个根目录（常用的保存位置）。");
            return _services.Settings.Roots.Count > 0;
        }

        internal void ShowSettings()
        {
            if (_busy || _services == null)
                return;
            _busy = true;
            try
            {
                ShowSettingsCore(null);
            }
            finally
            {
                _busy = false;
            }
        }

        void ShowSettingsCore(string hint)
        {
            bool firstTime = _services.Settings.Roots.Count == 0 && _services.History.Count == 0;
            using (var form = new SettingsForm(_services.Settings, hint))
            {
                if (form.ShowDialog(OwnerWindow()) != DialogResult.OK)
                    return;
                try
                {
                    _services.SaveSettings(form.Result);
                }
                catch (Exception ex)
                {
                    Log.Error("保存设置失败", ex);
                    MessageBox.Show(OwnerWindow(), "保存设置失败：" + ex.Message, Title, MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }
                ApplyHotkey();

                bool coldStart = form.RequestColdStart;
                if (!coldStart && firstTime && _services.Settings.Roots.Count > 0)
                {
                    coldStart = MessageBox.Show(OwnerWindow(),
                        "是否从历史邮件导入保存记录？\n\n将遍历邮箱中带附件的邮件，与根目录下已有的同名文件匹配，用于改进推荐。可在设置中随时重新导入。",
                        Title, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
                }
                if (coldStart)
                    RunColdStart();
            }
        }

        async void RunColdStart()
        {
            try
            {
                int n = await new ColdStart(Application, _services).RunAsync();
                if (n >= 0)
                    MessageBox.Show(OwnerWindow(), $"导入完成：生成 {n} 条保存记录。", Title, MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                Log.Error("导入历史失败", ex);
                MessageBox.Show(OwnerWindow(), "导入历史失败：" + ex.Message, Title, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        /// <summary>当前 Outlook 活动窗口，作为对话框的所有者，保证对话框显示在其前面。</summary>
        IWin32Window OwnerWindow()
        {
            try
            {
                if (Application.ActiveWindow() is IOleWindow w)
                {
                    w.GetWindow(out var hwnd);
                    return new Win32Window(hwnd);
                }
            }
            catch (COMException)
            {
            }
            return null;
        }

        [ComImport, Guid("00000114-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IOleWindow
        {
            void GetWindow(out IntPtr phwnd);
            void ContextSensitiveHelp([MarshalAs(UnmanagedType.Bool)] bool fEnterMode);
        }

        sealed class Win32Window : IWin32Window
        {
            public Win32Window(IntPtr handle) { Handle = handle; }
            public IntPtr Handle { get; }
        }

        #region VSTO generated code

        private void InternalStartup()
        {
            this.Startup += new EventHandler(ThisAddIn_Startup);
            this.Shutdown += new EventHandler(ThisAddIn_Shutdown);
        }

        #endregion
    }
}
