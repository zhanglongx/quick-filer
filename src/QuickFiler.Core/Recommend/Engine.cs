using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using QuickFiler.Core.History;
using QuickFiler.Core.Index;
using QuickFiler.Core.Text;

namespace QuickFiler.Core.Recommend
{
    public sealed class AttachmentQuery
    {
        public string FileName;
        public string Subject;
        public string Sender;
        public string ConversationId;
        public DateTime TimeUtc = DateTime.UtcNow;
    }

    public enum ReasonKind
    {
        Conversation,
        SimilarFile,
        PathMatch,
        Sender,
        Recent,
    }

    public sealed class Reason
    {
        public ReasonKind Kind;
        /// <summary>加权后的得分贡献。</summary>
        public double Score;
        /// <summary>SimilarFile：相似的文件名；其余为空。</summary>
        public string Detail;
    }

    public sealed class Recommendation
    {
        public string Dir;
        /// <summary>所属根目录；根外目录为 null。</summary>
        public string Root;
        public double Score;
        public List<Reason> Reasons = new List<Reason>();
    }

    /// <summary>
    /// 推荐引擎：各信号归一到 0~1 后加权求和。
    /// </summary>
    public sealed class Engine
    {
        /// <summary>出现在过多文件中的 token 不用于找相似文件候选（区分度低、开销大）。</summary>
        const int MaxPostings = 2000;

        readonly IndexSnapshot _index;
        readonly List<HistoryRecord> _history;
        readonly Settings _settings;
        readonly Func<string, bool> _dirExists;

        public Engine(IndexSnapshot index, List<HistoryRecord> history, Settings settings, Func<string, bool> dirExists = null)
        {
            _index = index;
            _history = history;
            _settings = settings;
            _dirExists = dirExists ?? Directory.Exists;
        }

        public List<Recommendation> Recommend(AttachmentQuery q, int topN)
        {
            return Top(Score(q), topN);
        }

        /// <summary>多个附件（可来自多封邮件）的整体推荐：各附件得分求和。</summary>
        public List<Recommendation> RecommendAll(IEnumerable<AttachmentQuery> queries, int topN)
        {
            var total = new Dictionary<string, Recommendation>(StringComparer.OrdinalIgnoreCase);
            foreach (var q in queries)
            {
                foreach (var r in Score(q).Values)
                {
                    if (!total.TryGetValue(r.Dir, out var acc))
                        total[r.Dir] = acc = new Recommendation { Dir = r.Dir, Root = r.Root };
                    acc.Score += r.Score;
                    foreach (var reason in r.Reasons)
                    {
                        var same = acc.Reasons.FirstOrDefault(x => x.Kind == reason.Kind);
                        if (same == null)
                            acc.Reasons.Add(new Reason { Kind = reason.Kind, Score = reason.Score, Detail = reason.Detail });
                        else
                        {
                            if (reason.Score > same.Score)
                                same.Detail = reason.Detail;
                            same.Score += reason.Score;
                        }
                    }
                }
            }
            return Top(total, topN);
        }

        List<Recommendation> Top(Dictionary<string, Recommendation> scores, int topN)
        {
            var result = new List<Recommendation>();
            foreach (var r in scores.Values.OrderByDescending(x => x.Score))
            {
                if (result.Count >= topN)
                    break;
                // 索引中的目录在扫描时已存在；仅来自历史的目录需检查是否仍存在
                if (_index.DirId(r.Dir) < 0 && !_dirExists(r.Dir))
                    continue;
                r.Reasons.Sort((a, b) => b.Score.CompareTo(a.Score));
                result.Add(r);
            }
            return result;
        }

        Dictionary<string, Recommendation> Score(AttachmentQuery q)
        {
            var w = _settings.Weights;
            var acc = new Dictionary<string, Recommendation>(StringComparer.OrdinalIgnoreCase);
            var tk = _index.Tokenizer;
            var nameToks = tk.Tokenize(q.FileName ?? "", true);
            var subjToks = tk.Tokenize(q.Subject ?? "");
            var bothToks = new HashSet<string>(nameToks);
            bothToks.UnionWith(subjToks);

            string bestFile;
            foreach (var kv in SiblingScores(nameToks, out var bestFiles))
            {
                bestFiles.TryGetValue(kv.Key, out bestFile);
                Add(acc, _index.Dirs[kv.Key].Path, ReasonKind.SimilarFile, w.Sibling * kv.Value, bestFile);
            }
            foreach (var kv in PathScores(bothToks))
                Add(acc, _index.Dirs[kv.Key].Path, ReasonKind.PathMatch, w.Path * kv.Value, null);

            var convKey = Tokenizer.ConversationKey(q.Subject);
            var conv = _history.Where(r =>
                (!string.IsNullOrEmpty(q.ConversationId) && string.Equals(r.ConversationId, q.ConversationId, StringComparison.OrdinalIgnoreCase)) ||
                (convKey.Length > 0 && r.ConversationKey == convKey));
            foreach (var kv in HistoryScores(conv, q.TimeUtc, _settings.HistoryHalfLifeDays))
                Add(acc, kv.Key, ReasonKind.Conversation, w.Conversation * kv.Value, null);

            if (!string.IsNullOrEmpty(q.Sender))
            {
                var bySender = _history.Where(r => string.Equals(r.Sender, q.Sender, StringComparison.OrdinalIgnoreCase));
                foreach (var kv in HistoryScores(bySender, q.TimeUtc, _settings.HistoryHalfLifeDays))
                    Add(acc, kv.Key, ReasonKind.Sender, w.Sender * kv.Value, null);
            }

            var recent = _history.Skip(Math.Max(0, _history.Count - _settings.RecentCount));
            foreach (var kv in HistoryScores(recent, q.TimeUtc, _settings.RecentHalfLifeDays))
                Add(acc, kv.Key, ReasonKind.Recent, w.Recent * kv.Value, null);

            return acc;
        }

        void Add(Dictionary<string, Recommendation> acc, string dir, ReasonKind kind, double score, string detail)
        {
            if (score <= 0)
                return;
            if (!acc.TryGetValue(dir, out var r))
            {
                int id = _index.DirId(dir);
                acc[dir] = r = new Recommendation
                {
                    Dir = id >= 0 ? _index.Dirs[id].Path : dir,
                    Root = id >= 0 ? _index.Dirs[id].Root : null,
                };
            }
            r.Score += score;
            r.Reasons.Add(new Reason { Kind = kind, Score = score, Detail = detail });
        }

        /// <summary>目录内已有文件与附件名的最大加权 Jaccard 相似度。</summary>
        Dictionary<int, double> SiblingScores(HashSet<string> q, out Dictionary<int, string> bestFile)
        {
            var cand = new HashSet<int>();
            foreach (var t in q)
            {
                var list = _index.FilesWith(t);
                if (list.Count < MaxPostings)
                    cand.UnionWith(list);
            }
            var outScores = new Dictionary<int, double>();
            bestFile = new Dictionary<int, string>();
            foreach (var fi in cand)
            {
                var f = _index.Files[fi];
                var s = WeightedJaccard(q, f.Tokens);
                outScores.TryGetValue(f.Dir, out var prev);
                if (s > prev)
                {
                    outScores[f.Dir] = s;
                    bestFile[f.Dir] = f.Name;
                }
            }
            return outScores;
        }

        double WeightedJaccard(HashSet<string> a, HashSet<string> b)
        {
            double inter = 0, union = 0;
            foreach (var t in a)
            {
                if (b.Contains(t))
                    inter += _index.Weight(t);
                if (_index.Known(t))
                    union += _index.Weight(t);
            }
            if (inter == 0)
                return 0;
            foreach (var t in b)
            {
                if (!a.Contains(t) && _index.Known(t))
                    union += _index.Weight(t);
            }
            return inter / union;
        }

        /// <summary>查询与目录路径的匹配：覆盖目录 token 的比例与覆盖查询 token 的比例的几何平均。</summary>
        Dictionary<int, double> PathScores(HashSet<string> q)
        {
            var cand = new HashSet<int>();
            foreach (var t in q)
                cand.UnionWith(_index.DirsWith(t));
            double qw = q.Where(_index.Known).Sum(t => _index.Weight(t));
            if (qw == 0)
                qw = 1;
            var result = new Dictionary<int, double>();
            foreach (var di in cand)
            {
                var dt = _index.Dirs[di].Tokens;
                double inter = 0, dw = 0;
                foreach (var t in dt)
                {
                    var wt = _index.Weight(t);
                    dw += wt;
                    if (q.Contains(t))
                        inter += wt;
                }
                if (dw == 0)
                    dw = 1;
                result[di] = Math.Sqrt((inter / dw) * (inter / qw));
            }
            return result;
        }

        /// <summary>历史记录按目录累加（时间衰减），再按最大值归一化。</summary>
        static Dictionary<string, double> HistoryScores(IEnumerable<HistoryRecord> records, DateTime now, double halfLifeDays)
        {
            var acc = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            foreach (var r in records)
            {
                var age = Math.Max(0, (now - r.TimeUtc).TotalDays);
                acc.TryGetValue(r.Dir, out var v);
                acc[r.Dir] = v + r.Weight * Math.Pow(0.5, age / halfLifeDays);
            }
            if (acc.Count == 0)
                return acc;
            var max = acc.Values.Max();
            return max <= 0 ? new Dictionary<string, double>() : acc.ToDictionary(kv => kv.Key, kv => kv.Value / max, StringComparer.OrdinalIgnoreCase);
        }
    }
}
