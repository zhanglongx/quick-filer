using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using QuickFiler.Core.Text;

namespace QuickFiler.Core.Index
{
    /// <summary>
    /// 目录索引：扫描根目录（限深度）并缓存到文件；目录修改时间未变则复用缓存中的子项，实现增量扫描。
    /// </summary>
    public sealed class DirectoryIndex
    {
        const string CacheHeader = "QFIDX1";

        sealed class CachedDir
        {
            public string Path;
            public string Root;
            public DateTime LastWriteUtc;
            public List<string> SubDirs = new List<string>();
            public List<KeyValuePair<string, DateTime>> Files = new List<KeyValuePair<string, DateTime>>();
        }

        readonly string _cachePath;
        readonly SemaphoreSlim _scanLock = new SemaphoreSlim(1, 1);
        Dictionary<string, CachedDir> _cache = new Dictionary<string, CachedDir>(StringComparer.OrdinalIgnoreCase);
        volatile IndexSnapshot _current = IndexSnapshot.Empty;

        public DirectoryIndex(string cachePath)
        {
            _cachePath = cachePath;
        }

        public IndexSnapshot Current => _current;

        /// <summary>新快照生效后触发（在扫描线程上）。</summary>
        public event EventHandler Updated;

        /// <summary>读取缓存并立即生成快照，供启动时快速可用。</summary>
        public void LoadCache(Settings settings)
        {
            var cache = ReadCache(_cachePath);
            _cache = cache;
            Publish(cache.Values, new Tokenizer(settings.StopWords));
        }

        /// <summary>
        /// 扫描根目录与额外目录（历史中学到的根外目录，只取其自身）。同一时间只有一个扫描在运行。
        /// </summary>
        public async Task RebuildAsync(Settings settings, IEnumerable<string> extraDirs, CancellationToken ct = default(CancellationToken))
        {
            var extras = (extraDirs ?? Enumerable.Empty<string>()).ToList();
            await _scanLock.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                var result = await Task.Run(() => Scan(settings, extras, _cache, ct), ct).ConfigureAwait(false);
                _cache = result;
                Publish(result.Values, new Tokenizer(settings.StopWords));
                WriteCache(_cachePath, result.Values);
            }
            finally
            {
                _scanLock.Release();
            }
        }

        void Publish(IEnumerable<CachedDir> dirs, Tokenizer tokenizer)
        {
            var dirList = new List<DirEntry>();
            var files = new List<FileEntry>();
            foreach (var d in dirs.OrderBy(x => x.Path, StringComparer.OrdinalIgnoreCase))
            {
                int id = dirList.Count;
                dirList.Add(new DirEntry { Path = d.Path, Root = d.Root, LastWriteUtc = d.LastWriteUtc });
                foreach (var f in d.Files)
                    files.Add(new FileEntry { Dir = id, Name = f.Key, LastWriteUtc = f.Value });
            }
            _current = new IndexSnapshot(dirList, files, tokenizer);
            Updated?.Invoke(this, EventArgs.Empty);
        }

        static Dictionary<string, CachedDir> Scan(Settings settings, List<string> extras,
            Dictionary<string, CachedDir> old, CancellationToken ct)
        {
            var result = new Dictionary<string, CachedDir>(StringComparer.OrdinalIgnoreCase);
            var exclude = new HashSet<string>(settings.ExcludeDirNames ?? new List<string>(), StringComparer.OrdinalIgnoreCase);
            var roots = (settings.Roots ?? new List<string>()).Select(NormalizePath).Where(r => r != null).ToList();

            foreach (var root in roots)
            {
                if (!Directory.Exists(root))
                    continue;
                var queue = new Queue<KeyValuePair<string, int>>();
                queue.Enqueue(new KeyValuePair<string, int>(root, 0));
                while (queue.Count > 0)
                {
                    ct.ThrowIfCancellationRequested();
                    var item = queue.Dequeue();
                    if (result.ContainsKey(item.Key))
                        continue;
                    var cd = Visit(item.Key, root, old);
                    if (cd == null)
                        continue;
                    result[cd.Path] = cd;
                    if (item.Value >= settings.MaxDepth)
                        continue;
                    foreach (var sub in cd.SubDirs)
                    {
                        if (!exclude.Contains(sub))
                            queue.Enqueue(new KeyValuePair<string, int>(Path.Combine(cd.Path, sub), item.Value + 1));
                    }
                }
            }

            foreach (var raw in extras)
            {
                var p = NormalizePath(raw);
                if (p == null || result.ContainsKey(p))
                    continue;
                var cd = Visit(p, roots.FirstOrDefault(r => IsUnder(p, r)), old);
                if (cd != null)
                    result[cd.Path] = cd;
            }
            return result;
        }

        /// <summary>读取一个目录；修改时间与缓存一致时直接复用缓存。不可访问时返回 null。</summary>
        static CachedDir Visit(string path, string root, Dictionary<string, CachedDir> old)
        {
            try
            {
                var di = new DirectoryInfo(path);
                if (!di.Exists)
                    return null;
                var mtime = di.LastWriteTimeUtc;
                if (old.TryGetValue(path, out var prev) && prev.LastWriteUtc == mtime)
                {
                    prev.Root = root;
                    return prev;
                }

                var cd = new CachedDir { Path = path, Root = root, LastWriteUtc = mtime };
                foreach (var fsi in di.EnumerateFileSystemInfos())
                {
                    var attr = fsi.Attributes;
                    if ((attr & (FileAttributes.Hidden | FileAttributes.System)) != 0 || fsi.Name.StartsWith("."))
                        continue;
                    if ((attr & FileAttributes.Directory) != 0)
                    {
                        if ((attr & FileAttributes.ReparsePoint) == 0)
                            cd.SubDirs.Add(fsi.Name);
                    }
                    else
                    {
                        cd.Files.Add(new KeyValuePair<string, DateTime>(fsi.Name, fsi.LastWriteTimeUtc));
                    }
                }
                return cd;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is System.Security.SecurityException)
            {
                return null;
            }
        }

        public static string NormalizePath(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return null;
            try
            {
                var full = Path.GetFullPath(path.Trim());
                return full.Length > 3 ? full.TrimEnd('\\', '/') : full;
            }
            catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException || ex is PathTooLongException)
            {
                return null;
            }
        }

        /// <summary>路径 child 是否等于 parent 或在其之下。</summary>
        public static bool IsUnder(string child, string parent)
        {
            if (child.Equals(parent, StringComparison.OrdinalIgnoreCase))
                return true;
            var p = parent.EndsWith("\\") ? parent : parent + "\\";
            return child.StartsWith(p, StringComparison.OrdinalIgnoreCase);
        }

        // 缓存格式（UTF-8 文本）：
        //   QFIDX1
        //   D\t<路径>\t<修改时间 ticks>\t<根目录或空>
        //   S\t<子目录名>
        //   F\t<文件名>\t<修改时间 ticks>
        static Dictionary<string, CachedDir> ReadCache(string path)
        {
            var result = new Dictionary<string, CachedDir>(StringComparer.OrdinalIgnoreCase);
            if (!File.Exists(path))
                return result;
            try
            {
                using (var r = new StreamReader(path, Encoding.UTF8))
                {
                    if (r.ReadLine() != CacheHeader)
                        return result;
                    CachedDir cur = null;
                    string line;
                    while ((line = r.ReadLine()) != null)
                    {
                        var parts = line.Split('\t');
                        switch (parts[0])
                        {
                            case "D" when parts.Length >= 4:
                                cur = new CachedDir
                                {
                                    Path = parts[1],
                                    LastWriteUtc = new DateTime(long.Parse(parts[2]), DateTimeKind.Utc),
                                    Root = parts[3].Length > 0 ? parts[3] : null,
                                };
                                result[cur.Path] = cur;
                                break;
                            case "S" when cur != null && parts.Length >= 2:
                                cur.SubDirs.Add(parts[1]);
                                break;
                            case "F" when cur != null && parts.Length >= 3:
                                cur.Files.Add(new KeyValuePair<string, DateTime>(parts[1], new DateTime(long.Parse(parts[2]), DateTimeKind.Utc)));
                                break;
                        }
                    }
                }
            }
            catch (Exception ex) when (ex is IOException || ex is FormatException || ex is OverflowException)
            {
                // 缓存损坏：丢弃，下次扫描重建
                result.Clear();
            }
            return result;
        }

        static void WriteCache(string path, IEnumerable<CachedDir> dirs)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var tmp = path + ".tmp";
            using (var w = new StreamWriter(tmp, false, new UTF8Encoding(false)))
            {
                w.WriteLine(CacheHeader);
                foreach (var d in dirs)
                {
                    w.WriteLine("D\t" + d.Path + "\t" + d.LastWriteUtc.Ticks + "\t" + (d.Root ?? ""));
                    foreach (var s in d.SubDirs)
                        w.WriteLine("S\t" + s);
                    foreach (var f in d.Files)
                        w.WriteLine("F\t" + f.Key + "\t" + f.Value.Ticks);
                }
            }
            if (File.Exists(path))
                File.Replace(tmp, path, null);
            else
                File.Move(tmp, path);
        }
    }
}
