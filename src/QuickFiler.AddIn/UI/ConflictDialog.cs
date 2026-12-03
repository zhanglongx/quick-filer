using System.Drawing;
using System.Windows.Forms;

namespace QuickFiler.AddIn.UI
{
    enum ConflictAction
    {
        Overwrite,
        Rename,
        Skip,
    }

    /// <summary>目标文件已存在时的处理选择。</summary>
    sealed class ConflictDialog : Form
    {
        readonly CheckBox _applyAll = new CheckBox { Text = "对后续重名文件执行相同操作", AutoSize = true };

        public ConflictAction Action { get; private set; } = ConflictAction.Skip;
        public bool ApplyToAll => _applyAll.Checked;

        public ConflictDialog(string path)
        {
            Text = "文件已存在";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            Font = SystemFonts.MessageBoxFont;
            ClientSize = new Size(520, 140);

            var label = new Label
            {
                Text = "目标位置已有同名文件：\n" + path,
                AutoEllipsis = true,
                Bounds = new Rectangle(12, 12, 496, 48),
            };
            _applyAll.Location = new Point(12, 68);

            var rename = MakeButton("自动编号(&R)", ConflictAction.Rename, 180);
            var overwrite = MakeButton("覆盖(&O)", ConflictAction.Overwrite, 290);
            var skip = MakeButton("跳过(&S)", ConflictAction.Skip, 400);

            Controls.AddRange(new Control[] { label, _applyAll, rename, overwrite, skip });
            AcceptButton = rename;
            CancelButton = skip;
        }

        Button MakeButton(string text, ConflictAction action, int x)
        {
            var b = new Button { Text = text, Bounds = new Rectangle(x, 100, 100, 28) };
            b.Click += (s, e) =>
            {
                Action = action;
                DialogResult = DialogResult.OK;
            };
            return b;
        }
    }
}
