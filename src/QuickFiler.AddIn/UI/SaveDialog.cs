using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using QuickFiler.AddIn.Mail;
using QuickFiler.Core;
using QuickFiler.Core.History;
using QuickFiler.Core.Recommend;
using QuickFiler.Core.Text;

namespace QuickFiler.AddIn.UI
{
    /// <summary>
    /// 保存附件对话框。左侧附件（按邮件分组，可勾选、F2 改名、单独指定目录），右侧推荐目录或搜索结果。
    /// 打开时焦点在搜索框、首个推荐已选中：快捷键 → Enter 即完成保存。
    /// </summary>
    sealed class SaveDialog : Form
    {
        const int MaxSearchResults = 100;

        readonly AppServices _services;
        readonly List<AttachmentItem> _items;
        readonly Engine _engine;

        readonly TextBox _search = new TextBox { Dock = DockStyle.Fill };
        readonly ListView _atts = new ListView
        {
            Dock = DockStyle.Fill, View = View.Details, CheckBoxes = true, FullRowSelect = true,
            LabelEdit = true, HideSelection = false, ShowGroups = true,
        };
        readonly ListView _dirs = new ListView
        {
            Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, MultiSelect = false,
            HideSelection = false,
        };
        readonly SplitContainer _split = new SplitContainer { Dock = DockStyle.Fill, Padding = new Padding(6) };
        readonly CheckBox _openAfter = new CheckBox { Text = "保存后打开目录", AutoSize = true, Anchor = AnchorStyles.Left };
        readonly Label _status = new Label { AutoSize = true, Anchor = AnchorStyles.Left, ForeColor = SystemColors.GrayText };

        List<Recommendation> _recommendations = new List<Recommendation>();
        string _browsedDir;
        bool _loading;

        public SaveDialog(AppServices services, List<AttachmentItem> items)
        {
            _services = services;
            _items = items;
            _engine = services.CreateEngine();

            Text = "QuickFiler - 保存附件";
            Font = SystemFonts.MessageBoxFont;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(1100, 520);
            MinimumSize = new Size(700, 360);
            KeyPreview = true;
            ShowInTaskbar = false;

            BuildLayout();
            LoadAttachments();
            _openAfter.Checked = services.Settings.OpenFolderAfterSave;

            Shown += (s, e) =>
            {
                // 窗口实际宽度在显示后才确定，此时把分栏放到正中
                _split.SplitterDistance = _split.ClientSize.Width / 2;
                Recompute();
                _search.Focus();
            };
        }

        void BuildLayout()
        {
            _atts.Columns.Add("附件", 260);
            _atts.Columns.Add("大小", 70, HorizontalAlignment.Right);
            _atts.Columns.Add("单独指定的目录", 160);
            _dirs.Columns.Add("#", 32);
            _dirs.Columns.Add("目录", 300);
            _dirs.Columns.Add("推荐理由", 200);

            var searchRow = new TableLayoutPanel { Dock = DockStyle.Top, Height = 32, ColumnCount = 2, Padding = new Padding(6, 6, 6, 0) };
            searchRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            searchRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            searchRow.Controls.Add(new Label { Text = "搜索目录：", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
            searchRow.Controls.Add(_search, 1, 0);

            var split = _split;
            split.Panel1.Controls.Add(_atts);
            split.Panel2.Controls.Add(_dirs);

            var save = new Button { Text = "保存(&S)", AutoSize = true };
            var cancel = new Button { Text = "取消", AutoSize = true, DialogResult = DialogResult.Cancel };
            var browse = new Button { Text = "浏览(&B)…", AutoSize = true };
            var assign = new Button { Text = "指定给选中附件(&D)", AutoSize = true };
            var open = new Button { Text = "打开目录(&O)", AutoSize = true };
            save.Click += (s, e) => SaveAll();
            browse.Click += (s, e) => Browse();
            assign.Click += (s, e) => AssignToSelected();
            open.Click += (s, e) => OpenSelectedDir();

            var buttons = new FlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, WrapContents = false };
            buttons.Controls.AddRange(new Control[] { cancel, save, browse, assign, open });
            var left = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Padding = new Padding(0, 6, 0, 0) };
            left.Controls.AddRange(new Control[] { _openAfter, _status });
            var bottom = new Panel { Dock = DockStyle.Bottom, Height = 40, Padding = new Padding(6) };
            bottom.Controls.Add(left);
            bottom.Controls.Add(buttons);

            Controls.Add(split);
            Controls.Add(searchRow);
            Controls.Add(bottom);
            AcceptButton = save;
            CancelButton = cancel;

            _search.TextChanged += (s, e) => FillDirs();
            _atts.ItemChecked += (s, e) =>
            {
                if (!_loading)
                    Recompute();
            };
            _atts.AfterLabelEdit += OnRename;
            _dirs.DoubleClick += (s, e) => SaveAll();
            _dirs.SelectedIndexChanged += (s, e) => UpdateStatus();
        }

        void LoadAttachments()
        {
            _loading = true;
            var groups = new Dictionary<string, ListViewGroup>();
            foreach (var item in _items)
            {
                if (!groups.TryGetValue(item.MailKey, out var g))
                {
                    var header = item.Subject + (string.IsNullOrEmpty(item.Sender) ? "" : "  —  " + item.Sender);
                    g = new ListViewGroup(header);
                    groups[item.MailKey] = g;
                    _atts.Groups.Add(g);
                }
                var lvi = new ListViewItem(new[] { item.FileName, FormatSize(item.Size), "" })
                {
                    Group = g,
                    Checked = item.Checked,
                    Tag = item,
                    ForeColor = item.IsInline ? SystemColors.GrayText : SystemColors.WindowText,
                };
                _atts.Items.Add(lvi);
            }
            _loading = false;
        }

        IEnumerable<AttachmentItem> CheckedItems() =>
            _atts.Items.Cast<ListViewItem>().Where(x => x.Checked).Select(x => (AttachmentItem)x.Tag);

        void Recompute()
        {
            var basis = CheckedItems().ToList();
            if (basis.Count == 0)
                basis = _items;
            var queries = basis.Select(i => new AttachmentQuery
            {
                FileName = i.FileName,
                Subject = i.Subject,
                Sender = i.Sender,
                ConversationId = i.ConversationId,
                TimeUtc = DateTime.UtcNow,
            });
            try
            {
                _recommendations = _engine.RecommendAll(queries, Math.Max(1, _services.Settings.TopN));
            }
            catch (Exception ex)
            {
                Log.Error("计算推荐失败", ex);
                _recommendations = new List<Recommendation>();
            }
            FillDirs();
        }

        /// <summary>搜索框为空时显示推荐，否则显示搜索结果。</summary>
        void FillDirs()
        {
            _dirs.BeginUpdate();
            _dirs.Items.Clear();
            if (_browsedDir != null)
                AddDirRow(_browsedDir, null, "手动选择");

            var query = _search.Text.Trim();
            if (query.Length == 0)
            {
                foreach (var r in _recommendations)
                {
                    if (!r.Dir.Equals(_browsedDir, StringComparison.OrdinalIgnoreCase))
                        AddDirRow(r.Dir, r.Root, ReasonText.Format(r.Reasons));
                }
            }
            else
            {
                if (Path.IsPathRooted(query) && Directory.Exists(query))
                    AddDirRow(query, null, "输入的路径");
                foreach (var d in _services.Index.Current.Search(query).Take(MaxSearchResults))
                    AddDirRow(d.Path, d.Root, "搜索结果");
            }
            if (_dirs.Items.Count > 0)
                _dirs.Items[0].Selected = true;
            _dirs.EndUpdate();
            UpdateStatus();
        }

        void AddDirRow(string dir, string root, string reason)
        {
            int n = _dirs.Items.Count + 1;
            var lvi = new ListViewItem(new[] { n <= 9 ? n.ToString() : "", ReasonText.DisplayPath(dir, root), reason })
            {
                Tag = dir,
                ToolTipText = dir,
            };
            _dirs.Items.Add(lvi);
        }

        string SelectedDir => _dirs.SelectedItems.Count > 0 ? (string)_dirs.SelectedItems[0].Tag : null;

        void UpdateStatus()
        {
            int n = CheckedItems().Count();
            _status.Text = $"已勾选 {n} 个附件" + (SelectedDir != null ? " → " + SelectedDir : "");
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (_search.Focused && (keyData == Keys.Up || keyData == Keys.Down))
            {
                MoveDirSelection(keyData == Keys.Up ? -1 : 1);
                return true;
            }
            var key = keyData & Keys.KeyCode;
            if ((keyData & Keys.Modifiers) == Keys.Control)
            {
                if (key >= Keys.D1 && key <= Keys.D9)
                {
                    int i = key - Keys.D1;
                    if (i < _dirs.Items.Count)
                    {
                        _dirs.Items[i].Selected = true;
                        SaveAll();
                    }
                    return true;
                }
                switch (key)
                {
                    case Keys.B: Browse(); return true;
                    case Keys.D: AssignToSelected(); return true;
                    case Keys.F: _search.Focus(); _search.SelectAll(); return true;
                }
            }
            if (keyData == Keys.F2 && _atts.Focused && _atts.SelectedItems.Count == 1)
            {
                _atts.SelectedItems[0].BeginEdit();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        void MoveDirSelection(int delta)
        {
            if (_dirs.Items.Count == 0)
                return;
            int i = _dirs.SelectedIndices.Count > 0 ? _dirs.SelectedIndices[0] : -1;
            i = Math.Max(0, Math.Min(_dirs.Items.Count - 1, i + delta));
            _dirs.Items[i].Selected = true;
            _dirs.Items[i].EnsureVisible();
        }

        void OnRename(object sender, LabelEditEventArgs e)
        {
            if (e.Label == null)
                return;
            var lvi = _atts.Items[e.Item];
            var item = (AttachmentItem)lvi.Tag;
            item.FileName = FileNaming.Sanitize(e.Label);
            e.CancelEdit = true;
            BeginInvoke((Action)(() => lvi.Text = item.FileName));
        }

        void Browse()
        {
            using (var dlg = new FolderBrowserDialog { Description = "选择保存目录", SelectedPath = SelectedDir ?? "" })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK)
                    return;
                _browsedDir = dlg.SelectedPath;
                FillDirs();
            }
        }

        /// <summary>把当前选中的目录指定给左侧高亮的附件。</summary>
        void AssignToSelected()
        {
            var dir = SelectedDir;
            foreach (ListViewItem lvi in _atts.SelectedItems)
            {
                var item = (AttachmentItem)lvi.Tag;
                item.TargetDir = dir;
                lvi.SubItems[2].Text = dir == null ? "" : Path.GetFileName(dir);
                lvi.SubItems[2].Tag = dir;
                lvi.Checked = true;
            }
        }

        void OpenSelectedDir()
        {
            var dir = SelectedDir;
            if (dir != null)
                OpenFolder(dir);
        }

        static void OpenFolder(string dir)
        {
            try
            {
                Process.Start("explorer.exe", "\"" + dir + "\"");
            }
            catch (Exception ex)
            {
                Log.Error("打开目录失败: " + dir, ex);
            }
        }

        void SaveAll()
        {
            var items = CheckedItems().ToList();
            if (items.Count == 0)
            {
                MessageBox.Show(this, "没有勾选附件。", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            var defaultDir = SelectedDir;
            if (defaultDir == null && items.Any(i => i.TargetDir == null))
            {
                MessageBox.Show(this, "请先选择保存目录。", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            ConflictAction? remembered = null;
            var errors = new List<string>();
            var skipped = new List<string>();
            var records = new List<HistoryRecord>();
            var savedDirs = new List<string>();

            foreach (var item in items)
            {
                var dir = item.TargetDir ?? defaultDir;
                try
                {
                    if (!Directory.Exists(dir))
                    {
                        errors.Add(item.FileName + "：目录不存在");
                        continue;
                    }
                    var path = Path.Combine(dir, item.FileName);
                    if (File.Exists(path))
                    {
                        var action = remembered ?? AskConflict(path, ref remembered);
                        if (action == ConflictAction.Skip)
                        {
                            skipped.Add(item.FileName);
                            continue;
                        }
                        if (action == ConflictAction.Rename)
                            path = FileNaming.UniquePath(dir, item.FileName);
                        else
                            File.Delete(path);
                    }
                    item.Attachment.SaveAsFile(path);
                    records.Add(new HistoryRecord
                    {
                        TimeUtc = DateTime.UtcNow,
                        AttachmentName = Path.GetFileName(path),
                        Dir = dir,
                        Sender = item.Sender,
                        ConversationId = item.ConversationId,
                        ConversationKey = Tokenizer.ConversationKey(item.Subject),
                        Source = HistorySource.User,
                    });
                    if (!savedDirs.Contains(dir, StringComparer.OrdinalIgnoreCase))
                        savedDirs.Add(dir);
                }
                catch (Exception ex) when (ex is COMException || ex is IOException || ex is UnauthorizedAccessException)
                {
                    Log.Error("保存附件失败: " + item.FileName, ex);
                    errors.Add(item.FileName + "：" + ex.Message);
                }
            }

            if (records.Count > 0)
            {
                _services.History.Add(records);
                _services.RebuildIndexInBackground();
            }
            if (_openAfter.Checked != _services.Settings.OpenFolderAfterSave)
            {
                _services.Settings.OpenFolderAfterSave = _openAfter.Checked;
                _services.PersistSettings();
            }
            if (_openAfter.Checked)
            {
                foreach (var d in savedDirs)
                    OpenFolder(d);
            }

            if (errors.Count > 0 || skipped.Count > 0)
            {
                var text = $"已保存 {records.Count} 个附件。";
                if (skipped.Count > 0)
                    text += "\n\n跳过（重名）：\n" + string.Join("\n", skipped);
                if (errors.Count > 0)
                    text += "\n\n失败：\n" + string.Join("\n", errors);
                MessageBox.Show(this, text, Text, MessageBoxButtons.OK, errors.Count > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
            }
            DialogResult = DialogResult.OK;
            Close();
        }

        ConflictAction AskConflict(string path, ref ConflictAction? remembered)
        {
            using (var dlg = new ConflictDialog(path))
            {
                dlg.ShowDialog(this);
                if (dlg.ApplyToAll)
                    remembered = dlg.Action;
                return dlg.Action;
            }
        }

        static string FormatSize(int bytes)
        {
            if (bytes < 1024)
                return bytes + " B";
            if (bytes < 1024 * 1024)
                return (bytes / 1024.0).ToString("0.0") + " KB";
            return (bytes / 1024.0 / 1024.0).ToString("0.0") + " MB";
        }
    }
}
