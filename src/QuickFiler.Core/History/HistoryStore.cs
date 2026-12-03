using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace QuickFiler.Core.History
{
    public enum HistorySource
    {
        User,
        ColdStart,
    }

    public sealed class HistoryRecord
    {
        public DateTime TimeUtc;
        public string AttachmentName;
        public string Dir;
        public string Sender;
        public string ConversationId;
        /// <summary>归一化后的会话主题（见 Tokenizer.ConversationKey）。</summary>
        public string ConversationKey;
        public HistorySource Source;
        /// <summary>同名文件出现在多个目录时平摊的权重。</summary>
        public double Weight = 1;
    }

    /// <summary>
    /// 保存历史：内存中全量保存，追加写入 UTF-8 制表符分隔文件。线程安全。
    /// </summary>
    public sealed class HistoryStore
    {
        const string Header = "QFHIST1";

        readonly string _path;
        readonly object _lock = new object();
        readonly List<HistoryRecord> _records = new List<HistoryRecord>();

        public HistoryStore(string path)
        {
            _path = path;
            Load();
        }

        public int Count
        {
            get { lock (_lock) return _records.Count; }
        }

        /// <summary>按时间排序的快照。</summary>
        public List<HistoryRecord> Snapshot()
        {
            lock (_lock)
                return _records.ToList();
        }

        public IEnumerable<string> DistinctDirs()
        {
            lock (_lock)
                return _records.Select(r => r.Dir).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        public void Add(IEnumerable<HistoryRecord> records)
        {
            var list = records.ToList();
            if (list.Count == 0)
                return;
            lock (_lock)
            {
                bool isNew = !File.Exists(_path);
                Directory.CreateDirectory(Path.GetDirectoryName(_path));
                using (var w = new StreamWriter(_path, true, new UTF8Encoding(false)))
                {
                    if (isNew)
                        w.WriteLine(Header);
                    foreach (var r in list)
                        w.WriteLine(Format(r));
                }
                _records.AddRange(list);
                _records.Sort((a, b) => a.TimeUtc.CompareTo(b.TimeUtc));
            }
        }

        /// <summary>删除指定来源的记录（如重建冷启动历史前）。</summary>
        public void RemoveSource(HistorySource source)
        {
            lock (_lock)
            {
                _records.RemoveAll(r => r.Source == source);
                Rewrite();
            }
        }

        void Load()
        {
            if (!File.Exists(_path))
                return;
            using (var r = new StreamReader(_path, Encoding.UTF8))
            {
                if (r.ReadLine() != Header)
                    return;
                string line;
                while ((line = r.ReadLine()) != null)
                {
                    var rec = Parse(line);
                    if (rec != null)
                        _records.Add(rec);
                }
            }
            _records.Sort((a, b) => a.TimeUtc.CompareTo(b.TimeUtc));
        }

        void Rewrite()
        {
            var tmp = _path + ".tmp";
            Directory.CreateDirectory(Path.GetDirectoryName(_path));
            using (var w = new StreamWriter(tmp, false, new UTF8Encoding(false)))
            {
                w.WriteLine(Header);
                foreach (var rec in _records)
                    w.WriteLine(Format(rec));
            }
            if (File.Exists(_path))
                File.Replace(tmp, _path, null);
            else
                File.Move(tmp, _path);
        }

        // 字段：ticks, source, weight, dir, attachment, sender, conversationId, conversationKey
        static string Format(HistoryRecord r)
        {
            return string.Join("\t",
                r.TimeUtc.Ticks.ToString(),
                r.Source == HistorySource.ColdStart ? "c" : "u",
                r.Weight.ToString("R", System.Globalization.CultureInfo.InvariantCulture),
                Clean(r.Dir), Clean(r.AttachmentName), Clean(r.Sender),
                Clean(r.ConversationId), Clean(r.ConversationKey));
        }

        static HistoryRecord Parse(string line)
        {
            var p = line.Split('\t');
            if (p.Length < 8 || !long.TryParse(p[0], out var ticks))
                return null;
            double.TryParse(p[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var weight);
            return new HistoryRecord
            {
                TimeUtc = new DateTime(ticks, DateTimeKind.Utc),
                Source = p[1] == "c" ? HistorySource.ColdStart : HistorySource.User,
                Weight = weight > 0 ? weight : 1,
                Dir = p[3],
                AttachmentName = p[4],
                Sender = p[5],
                ConversationId = p[6],
                ConversationKey = p[7],
            };
        }

        static string Clean(string s)
        {
            return (s ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
        }
    }
}
