using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using QuickFiler.Core.Text;

namespace QuickFiler.Core.Index
{
    public sealed class DirEntry
    {
        public string Path;
        /// <summary>所属根目录；不在任何根下（历史中学到的目录）时为 null。</summary>
        public string Root;
        public DateTime LastWriteUtc;
        public HashSet<string> Tokens;

        /// <summary>相对根目录的路径；无根时为完整路径。</summary>
        public string RelPath => Root == null ? Path : Path.Substring(Root.Length).TrimStart('\\', '/');
    }

    public sealed class FileEntry
    {
        public int Dir;
        public string Name;
        public DateTime LastWriteUtc;
        public HashSet<string> Tokens;
    }

    /// <summary>
    /// 目录/文件索引的只读快照：IDF、倒排表。扫描线程生成新快照后整体替换，读侧无需加锁。
    /// </summary>
    public sealed class IndexSnapshot
    {
        public readonly IReadOnlyList<DirEntry> Dirs;
        public readonly IReadOnlyList<FileEntry> Files;
        public readonly Tokenizer Tokenizer;

        readonly Dictionary<string, int> _dirId = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, double> _idf = new Dictionary<string, double>();
        readonly Dictionary<string, List<int>> _fileInv = new Dictionary<string, List<int>>();
        readonly Dictionary<string, List<int>> _dirInv = new Dictionary<string, List<int>>();
        readonly double _maxIdf;

        public static readonly IndexSnapshot Empty = new IndexSnapshot(new List<DirEntry>(), new List<FileEntry>(), new Tokenizer());

        public IndexSnapshot(List<DirEntry> dirs, List<FileEntry> files, Tokenizer tokenizer)
        {
            Dirs = dirs;
            Files = files;
            Tokenizer = tokenizer;

            for (int i = 0; i < dirs.Count; i++)
            {
                _dirId[dirs[i].Path] = i;
                if (dirs[i].Tokens == null)
                    dirs[i].Tokens = tokenizer.Tokenize(dirs[i].RelPath);
                AddPostings(_dirInv, dirs[i].Tokens, i);
            }
            for (int i = 0; i < files.Count; i++)
            {
                if (files[i].Tokens == null)
                    files[i].Tokens = tokenizer.Tokenize(files[i].Name, true);
                AddPostings(_fileInv, files[i].Tokens, i);
            }

            var df = new Dictionary<string, int>();
            foreach (var f in files)
                Count(df, f.Tokens);
            foreach (var d in dirs)
                Count(df, d.Tokens);
            int n = files.Count + dirs.Count;
            foreach (var kv in df)
                _idf[kv.Key] = Math.Log((n + 1.0) / (kv.Value + 1.0)) + 1;
            _maxIdf = Math.Log(n + 1.0) + 1;
        }

        static void AddPostings(Dictionary<string, List<int>> inv, HashSet<string> toks, int id)
        {
            foreach (var t in toks)
            {
                if (!inv.TryGetValue(t, out var list))
                    inv[t] = list = new List<int>();
                list.Add(id);
            }
        }

        static void Count(Dictionary<string, int> df, HashSet<string> toks)
        {
            foreach (var t in toks)
            {
                df.TryGetValue(t, out var c);
                df[t] = c + 1;
            }
        }

        public bool Known(string token) => _idf.ContainsKey(token);

        /// <summary>token 权重：IDF，型号编码加权 1.5。</summary>
        public double Weight(string token)
        {
            if (!_idf.TryGetValue(token, out var w))
                w = _maxIdf;
            return token.StartsWith(Tokenizer.CodePrefix, StringComparison.Ordinal) ? w * 1.5 : w;
        }

        public int DirId(string path) => _dirId.TryGetValue(path, out var id) ? id : -1;

        public IReadOnlyList<int> FilesWith(string token) =>
            _fileInv.TryGetValue(token, out var l) ? l : (IReadOnlyList<int>)Array.Empty<int>();

        public IReadOnlyList<int> DirsWith(string token) =>
            _dirInv.TryGetValue(token, out var l) ? l : (IReadOnlyList<int>)Array.Empty<int>();

        /// <summary>按路径片段模糊过滤目录（搜索框用）：所有空格分隔的关键字都出现在路径中。</summary>
        public IEnumerable<DirEntry> Search(string query)
        {
            var keys = Tokenizer.Fold(query ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (keys.Length == 0)
                return Enumerable.Empty<DirEntry>();
            return Dirs.Where(d =>
            {
                var p = Tokenizer.Fold(d.RelPath);
                return keys.All(k => p.Contains(k));
            });
        }
    }
}
