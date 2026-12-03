using System;
using System.Collections.Generic;
using System.Linq;
using QuickFiler.Core.Index;
using QuickFiler.Core.Text;

namespace QuickFiler.Core.History
{
    /// <summary>冷启动输入：一封邮件的元数据。</summary>
    public sealed class MailInfo
    {
        public DateTime TimeUtc;
        public string Sender;
        public string ConversationId;
        public string Subject;
        public List<string> Attachments = new List<string>();
    }

    /// <summary>
    /// 冷启动：历史邮件附件名与索引中的文件名精确匹配（忽略大小写），推断"该邮件的附件曾保存到该目录"。
    /// 同名附件出现在多封邮件时，取文件修改时间之前（含宽限）最近的一封。
    /// </summary>
    public sealed class ColdStartMatcher
    {
        /// <summary>同名文件分布在超过该数量的目录中时视为通用名，不采用。</summary>
        public int MaxDirsPerName = 3;
        /// <summary>文件修改时间早于邮件时间的宽限天数（另存时文件时间可能取自邮件）。</summary>
        public double SlackDays = 3;

        readonly Dictionary<string, List<int>> _filesByName;
        readonly IndexSnapshot _index;
        readonly Dictionary<string, List<MailInfo>> _mailsByAttachment = new Dictionary<string, List<MailInfo>>(StringComparer.OrdinalIgnoreCase);

        public ColdStartMatcher(IndexSnapshot index)
        {
            _index = index;
            _filesByName = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < index.Files.Count; i++)
            {
                var n = index.Files[i].Name;
                if (!_filesByName.TryGetValue(n, out var l))
                    _filesByName[n] = l = new List<int>();
                l.Add(i);
            }
        }

        /// <summary>附件名在索引中存在时才需要收集该邮件（供调用方提前跳过）。</summary>
        public bool IsKnownFileName(string name) => _filesByName.ContainsKey(name);

        public void Add(MailInfo mail)
        {
            foreach (var a in mail.Attachments.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (!_filesByName.ContainsKey(a))
                    continue;
                if (!_mailsByAttachment.TryGetValue(a, out var l))
                    _mailsByAttachment[a] = l = new List<MailInfo>();
                l.Add(mail);
            }
        }

        public List<HistoryRecord> Build()
        {
            var result = new List<HistoryRecord>();
            foreach (var kv in _mailsByAttachment)
            {
                var files = _filesByName[kv.Key];
                var dirs = files.Select(f => _index.Files[f].Dir).Distinct().ToList();
                if (dirs.Count > MaxDirsPerName)
                    continue;
                var mtime = files.Min(f => _index.Files[f].LastWriteUtc);
                var limit = mtime.AddDays(SlackDays);
                var mail = kv.Value.Where(m => m.TimeUtc <= limit).OrderByDescending(m => m.TimeUtc).FirstOrDefault();
                if (mail == null)
                    continue;
                var name = mail.Attachments.First(a => string.Equals(a, kv.Key, StringComparison.OrdinalIgnoreCase));
                foreach (var d in dirs)
                {
                    result.Add(new HistoryRecord
                    {
                        TimeUtc = mail.TimeUtc,
                        AttachmentName = name,
                        Dir = _index.Dirs[d].Path,
                        Sender = mail.Sender,
                        ConversationId = mail.ConversationId,
                        ConversationKey = Tokenizer.ConversationKey(mail.Subject),
                        Source = HistorySource.ColdStart,
                        Weight = 1.0 / dirs.Count,
                    });
                }
            }
            result.Sort((a, b) => a.TimeUtc.CompareTo(b.TimeUtc));
            return result;
        }
    }
}
