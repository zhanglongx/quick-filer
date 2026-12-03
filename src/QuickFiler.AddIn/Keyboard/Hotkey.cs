using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace QuickFiler.AddIn.Keyboard
{
    /// <summary>快捷键组合，文本形式如 "Ctrl+Alt+S"。</summary>
    struct Hotkey
    {
        public Keys Key;
        public bool Ctrl;
        public bool Alt;
        public bool Shift;

        public bool IsValid => Key != Keys.None && (Ctrl || Alt);

        public static bool TryParse(string text, out Hotkey hk)
        {
            hk = default(Hotkey);
            if (string.IsNullOrWhiteSpace(text))
                return false;
            foreach (var raw in text.Split('+'))
            {
                var p = raw.Trim();
                if (p.Equals("Ctrl", StringComparison.OrdinalIgnoreCase) || p.Equals("Control", StringComparison.OrdinalIgnoreCase))
                    hk.Ctrl = true;
                else if (p.Equals("Alt", StringComparison.OrdinalIgnoreCase))
                    hk.Alt = true;
                else if (p.Equals("Shift", StringComparison.OrdinalIgnoreCase))
                    hk.Shift = true;
                else if (p.Length == 1 && char.IsDigit(p[0]))
                    hk.Key = Keys.D0 + (p[0] - '0');
                else if (Enum.TryParse(p, true, out Keys k) && !IsModifier(k))
                    hk.Key = k;
                else
                    return false;
            }
            return hk.IsValid;
        }

        public static Hotkey FromKeyData(Keys keyData)
        {
            var key = keyData & Keys.KeyCode;
            return new Hotkey
            {
                Key = IsModifier(key) ? Keys.None : key,
                Ctrl = (keyData & Keys.Control) != 0,
                Alt = (keyData & Keys.Alt) != 0,
                Shift = (keyData & Keys.Shift) != 0,
            };
        }

        static bool IsModifier(Keys k) =>
            k == Keys.ControlKey || k == Keys.LControlKey || k == Keys.RControlKey ||
            k == Keys.Menu || k == Keys.LMenu || k == Keys.RMenu ||
            k == Keys.ShiftKey || k == Keys.LShiftKey || k == Keys.RShiftKey ||
            k == Keys.LWin || k == Keys.RWin;

        public override string ToString()
        {
            var parts = new List<string>();
            if (Ctrl) parts.Add("Ctrl");
            if (Alt) parts.Add("Alt");
            if (Shift) parts.Add("Shift");
            if (Key >= Keys.D0 && Key <= Keys.D9)
                parts.Add(((char)('0' + (Key - Keys.D0))).ToString());
            else if (Key != Keys.None)
                parts.Add(Key.ToString());
            return string.Join("+", parts);
        }
    }
}
