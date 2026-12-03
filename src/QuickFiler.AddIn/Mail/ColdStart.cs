using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using QuickFiler.AddIn.UI;
using QuickFiler.Core.History;
using Outlook = Microsoft.Office.Interop.Outlook;

namespace QuickFiler.AddIn.Mail
{
    /// <summary>
    /// 冷启动导入：遍历所有邮件文件夹中带附件的邮件，与磁盘已有文件同名匹配，生成初始历史。
    /// OOM 只能在 UI 线程访问，因此用定时器分片处理，每片限时，保持 Outlook 可响应。
    /// </summary>
    sealed class ColdStart
    {
        const string HasAttachmentFilter = "@SQL=\"urn:schemas:httpmail:hasattachment\" = 1";
        static readonly TimeSpan SliceBudget = TimeSpan.FromMilliseconds(80);

        readonly Outlook.Application _app;
        readonly AppServices _services;
        readonly List<KeyValuePair<Outlook.Folder, bool>> _folders = new List<KeyValuePair<Outlook.Folder, bool>>();
        readonly TaskCompletionSource<int> _done = new TaskCompletionSource<int>();

        ColdStartMatcher _matcher;
        ProgressForm _progress;
        Timer _timer;
        int _folderIndex;
        Outlook.Items _items;
        int _itemIndex;
        int _scanned;
        int _collected;

        public ColdStart(Outlook.Application app, AppServices services)
        {
            _app = app;
            _services = services;
        }

        /// <summary>运行导入，返回生成的历史记录数；取消时返回 -1。</summary>
        public async Task<int> RunAsync()
        {
            _progress = new ProgressForm("QuickFiler - 导入历史");
            _progress.Show();
            _progress.Report("正在更新目录索引…");
            await _services.RebuildIndexAsync();

            _matcher = new ColdStartMatcher(_services.Index.Current);
            CollectFolders();
            _timer = new Timer { Interval = 1 };
            _timer.Tick += OnTick;
            _timer.Start();
            return await _done.Task;
        }

        void CollectFolders()
        {
            var stores = _app.Session.Stores;
            for (int i = 1; i <= stores.Count; i++)
            {
                var store = stores[i];
                string sentId = null;
                try
                {
                    sentId = ((Outlook.Folder)store.GetDefaultFolder(Outlook.OlDefaultFolders.olFolderSentMail)).EntryID;
                }
                catch (COMException)
                {
                    // 部分存储（如公共文件夹）没有已发送邮件
                }
                try
                {
                    AddFolder((Outlook.Folder)store.GetRootFolder(), sentId);
                }
                catch (COMException ex)
                {
                    Log.Error("读取存储失败: " + MailReader.SafeGet(() => store.DisplayName), ex);
                }
            }
        }

        void AddFolder(Outlook.Folder folder, string sentId)
        {
            if (folder.DefaultItemType == Outlook.OlItemType.olMailItem)
                _folders.Add(new KeyValuePair<Outlook.Folder, bool>(folder, folder.EntryID == sentId));
            var subs = folder.Folders;
            for (int i = 1; i <= subs.Count; i++)
                AddFolder((Outlook.Folder)subs[i], sentId);
        }

        void OnTick(object sender, EventArgs e)
        {
            var sw = Stopwatch.StartNew();
            try
            {
                while (sw.Elapsed < SliceBudget)
                {
                    if (_progress.Cancelled)
                    {
                        Finish(-1);
                        return;
                    }
                    if (_items == null && !NextFolder())
                    {
                        Finish(Commit());
                        return;
                    }
                    if (_itemIndex > _items.Count)
                    {
                        Marshal.ReleaseComObject(_items);
                        _items = null;
                        _folderIndex++;
                        continue;
                    }
                    ProcessItem((object)_items[_itemIndex++]);
                    _scanned++;
                }
                var f = _folders[Math.Min(_folderIndex, _folders.Count - 1)].Key;
                _progress.Report($"{MailReader.SafeGet(() => f.FolderPath)}\n已检查 {_scanned} 封邮件，匹配 {_collected} 个附件");
            }
            catch (Exception ex)
            {
                Log.Error("导入历史失败", ex);
                _done.TrySetException(ex);
                Stop();
            }
        }

        bool NextFolder()
        {
            while (_folderIndex < _folders.Count)
            {
                try
                {
                    _items = _folders[_folderIndex].Key.Items.Restrict(HasAttachmentFilter);
                    _itemIndex = 1;
                    return true;
                }
                catch (COMException ex)
                {
                    Log.Error("读取文件夹失败", ex);
                    _folderIndex++;
                }
            }
            return false;
        }

        void ProcessItem(object item)
        {
            var mail = item as Outlook.MailItem;
            try
            {
                if (mail == null)
                    return;
                var atts = mail.Attachments;
                var names = new List<string>();
                for (int i = 1; i <= atts.Count; i++)
                {
                    var a = atts[i];
                    var name = MailReader.AttachmentFileName(a);
                    if (_matcher.IsKnownFileName(name))
                        names.Add(name);
                    Marshal.ReleaseComObject(a);
                }
                Marshal.ReleaseComObject(atts);
                if (names.Count == 0)
                    return;

                bool isSent = _folders[_folderIndex].Value;
                _matcher.Add(new MailInfo
                {
                    TimeUtc = (isSent ? MailReader.SafeGet(() => mail.SentOn) : MailReader.SafeGet(() => mail.ReceivedTime)).ToUniversalTime(),
                    Sender = isSent ? FirstRecipient(mail) : MailReader.SenderAddress(mail),
                    ConversationId = MailReader.SafeGet(() => mail.ConversationID),
                    Subject = MailReader.SafeGet(() => mail.Subject),
                    Attachments = names,
                });
                _collected += names.Count;
            }
            catch (COMException ex)
            {
                Log.Error("读取邮件失败", ex);
            }
            finally
            {
                if (item != null)
                    Marshal.ReleaseComObject(item);
            }
        }

        /// <summary>已发送邮件按第一个收件人关联。</summary>
        static string FirstRecipient(Outlook.MailItem mail)
        {
            var rs = mail.Recipients;
            try
            {
                return rs.Count > 0 ? MailReader.RecipientAddress(rs[1]) : "";
            }
            finally
            {
                Marshal.ReleaseComObject(rs);
            }
        }

        int Commit()
        {
            var records = _matcher.Build();
            _services.History.RemoveSource(HistorySource.ColdStart);
            _services.History.Add(records);
            Log.Info($"导入历史：检查 {_scanned} 封邮件，生成 {records.Count} 条记录");
            _services.RebuildIndexInBackground();
            return records.Count;
        }

        void Finish(int result)
        {
            Stop();
            _done.TrySetResult(result);
        }

        void Stop()
        {
            _timer?.Stop();
            _timer?.Dispose();
            _timer = null;
            if (_items != null)
                Marshal.ReleaseComObject(_items);
            _items = null;
            _progress?.Close();
        }
    }
}
