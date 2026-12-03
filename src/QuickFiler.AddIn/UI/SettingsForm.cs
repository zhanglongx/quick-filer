using System;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using QuickFiler.AddIn.Keyboard;
using QuickFiler.Core;

namespace QuickFiler.AddIn.UI
{
    /// <summary>设置窗口。权重等高级参数直接编辑 settings.json。</summary>
    sealed class SettingsForm : Form
    {
        static readonly char[] ListSeparators = { ',', '，', ';', '；', '\r', '\n' };

        readonly Settings _settings;
        readonly ListBox _roots = new ListBox { IntegralHeight = false };
        readonly NumericUpDown _depth = new NumericUpDown { Minimum = 1, Maximum = 10, Width = 60 };
        readonly TextBox _exclude = new TextBox();
        readonly TextBox _stopWords = new TextBox();
        readonly TextBox _hotkey = new TextBox { ReadOnly = true, BackColor = SystemColors.Window };
        readonly Label _hotkeyStatus = new Label { AutoSize = true };
        readonly CheckBox _force = new CheckBox { Text = "强制模式：Outlook 在前台时，抢先于其他程序的全局热键", AutoSize = true };
        Hotkey _pendingHotkey;

        /// <summary>用户点击了"保存并导入历史"。</summary>
        public bool RequestColdStart { get; private set; }

        /// <summary>编辑后的设置（确定时有效）。</summary>
        public Settings Result => _settings;

        public SettingsForm(Settings current, string hint = null)
        {
            _settings = current.Clone();
            Text = "QuickFiler - 设置";
            Font = SystemFonts.MessageBoxFont;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ShowInTaskbar = false;
            ClientSize = new Size(620, 470);

            int y = 12;
            if (hint != null)
            {
                Controls.Add(new Label { Text = hint, ForeColor = Color.DarkRed, AutoSize = true, Location = new Point(12, y) });
                y += 26;
            }

            Controls.Add(new Label { Text = "根目录（在这些目录下查找推荐）：", AutoSize = true, Location = new Point(12, y) });
            y += 22;
            _roots.SetBounds(12, y, 500, 110);
            _roots.Items.AddRange(_settings.Roots.Cast<object>().ToArray());
            var add = new Button { Text = "添加…", Bounds = new Rectangle(520, y, 88, 28) };
            var remove = new Button { Text = "移除", Bounds = new Rectangle(520, y + 34, 88, 28) };
            add.Click += (s, e) => AddRoot();
            remove.Click += (s, e) =>
            {
                if (_roots.SelectedIndex >= 0)
                    _roots.Items.RemoveAt(_roots.SelectedIndex);
            };
            Controls.AddRange(new Control[] { _roots, add, remove });
            y += 120;

            Controls.Add(new Label { Text = "索引深度：", AutoSize = true, Location = new Point(12, y + 3) });
            _depth.Location = new Point(110, y);
            _depth.Value = Math.Max(_depth.Minimum, Math.Min(_depth.Maximum, _settings.MaxDepth));
            Controls.Add(_depth);
            y += 34;

            AddTextRow("排除的目录名：", _exclude, string.Join(", ", _settings.ExcludeDirNames), ref y);
            AddTextRow("忽略的词：", _stopWords, string.Join(", ", _settings.StopWords), ref y);

            Controls.Add(new Label { Text = "快捷键：", AutoSize = true, Location = new Point(12, y + 3) });
            _hotkey.SetBounds(110, y, 160, 24);
            _hotkeyStatus.Location = new Point(280, y + 3);
            Hotkey.TryParse(_settings.Hotkey, out _pendingHotkey);
            _hotkey.Text = _pendingHotkey.ToString();
            _hotkey.KeyDown += OnHotkeyKeyDown;
            Controls.AddRange(new Control[] { _hotkey, _hotkeyStatus });
            y += 30;
            _force.Location = new Point(110, y);
            _force.Checked = _settings.ForceHotkey;
            Controls.Add(_force);
            y += 26;
            Controls.Add(new Label
            {
                Text = "在快捷键框中直接按下组合键即可更改。Outlook 自带的同名快捷键会被覆盖。",
                ForeColor = SystemColors.GrayText, AutoSize = true, Location = new Point(110, y),
            });
            UpdateHotkeyStatus();

            var dataDir = new Button { Text = "打开数据目录", Bounds = new Rectangle(12, 430, 110, 28) };
            dataDir.Click += (s, e) => Process.Start("explorer.exe", "\"" + AppServices.RoamingDir + "\"");
            var coldStart = new Button { Text = "保存并导入历史…", Bounds = new Rectangle(130, 430, 140, 28) };
            coldStart.Click += (s, e) =>
            {
                if (Commit())
                {
                    RequestColdStart = true;
                    DialogResult = DialogResult.OK;
                }
            };
            var ok = new Button { Text = "确定", Bounds = new Rectangle(424, 430, 88, 28) };
            ok.Click += (s, e) =>
            {
                if (Commit())
                    DialogResult = DialogResult.OK;
            };
            var cancel = new Button { Text = "取消", Bounds = new Rectangle(520, 430, 88, 28), DialogResult = DialogResult.Cancel };
            Controls.AddRange(new Control[] { dataDir, coldStart, ok, cancel });
            CancelButton = cancel;
        }

        void AddTextRow(string label, TextBox box, string value, ref int y)
        {
            Controls.Add(new Label { Text = label, AutoSize = true, Location = new Point(12, y + 3) });
            box.SetBounds(110, y, 498, 24);
            box.Text = value;
            Controls.Add(box);
            y += 32;
        }

        void AddRoot()
        {
            using (var dlg = new FolderBrowserDialog { Description = "添加根目录" })
            {
                if (dlg.ShowDialog(this) == DialogResult.OK && !_roots.Items.Contains(dlg.SelectedPath))
                    _roots.Items.Add(dlg.SelectedPath);
            }
        }

        void OnHotkeyKeyDown(object sender, KeyEventArgs e)
        {
            e.SuppressKeyPress = true;
            var hk = Hotkey.FromKeyData(e.KeyData);
            if (hk.Key == Keys.None)
                return;
            _pendingHotkey = hk;
            _hotkey.Text = hk.ToString();
            UpdateHotkeyStatus();
        }

        void UpdateHotkeyStatus()
        {
            if (!_pendingHotkey.IsValid)
            {
                _hotkeyStatus.Text = "需包含 Ctrl 或 Alt";
                _hotkeyStatus.ForeColor = Color.DarkRed;
            }
            else if (HotkeyManager.IsTakenGlobally(_pendingHotkey))
            {
                _hotkeyStatus.Text = "已被其他程序占用：请更换，或开启强制模式";
                _hotkeyStatus.ForeColor = Color.DarkRed;
            }
            else
            {
                _hotkeyStatus.Text = "可用";
                _hotkeyStatus.ForeColor = Color.DarkGreen;
            }
        }

        bool Commit()
        {
            if (!_pendingHotkey.IsValid)
            {
                MessageBox.Show(this, "快捷键需包含 Ctrl 或 Alt。", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
            _settings.Roots = _roots.Items.Cast<string>().ToList();
            _settings.MaxDepth = (int)_depth.Value;
            _settings.ExcludeDirNames = SplitList(_exclude.Text);
            _settings.StopWords = SplitList(_stopWords.Text);
            _settings.Hotkey = _pendingHotkey.ToString();
            _settings.ForceHotkey = _force.Checked;
            return true;
        }

        static System.Collections.Generic.List<string> SplitList(string text)
        {
            return text.Split(ListSeparators, StringSplitOptions.RemoveEmptyEntries)
                .Select(x => x.Trim()).Where(x => x.Length > 0).Distinct().ToList();
        }
    }
}
