using System;
using System.Drawing;
using System.Windows.Forms;

namespace QuickFiler.AddIn.UI
{
    /// <summary>长任务进度窗口（非模态），带取消按钮。</summary>
    sealed class ProgressForm : Form
    {
        readonly Label _label = new Label { Dock = DockStyle.Top, Height = 40, AutoEllipsis = true };
        readonly Button _cancel = new Button { Text = "取消", Anchor = AnchorStyles.Bottom | AnchorStyles.Right };

        public bool Cancelled { get; private set; }

        public ProgressForm(string title)
        {
            Text = title;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(460, 90);
            Font = SystemFonts.MessageBoxFont;
            _label.Padding = new Padding(10, 10, 10, 0);
            _cancel.SetBounds(ClientSize.Width - 90, ClientSize.Height - 36, 80, 26);
            _cancel.Click += (s, e) => Cancelled = true;
            Controls.Add(_label);
            Controls.Add(_cancel);
            CancelButton = _cancel;
            FormClosing += (s, e) => Cancelled = true;
        }

        public void Report(string text)
        {
            _label.Text = text;
        }
    }
}
