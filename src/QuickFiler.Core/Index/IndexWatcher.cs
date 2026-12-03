using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace QuickFiler.Core.Index
{
    /// <summary>
    /// 监听根目录下的目录/文件增删改名，防抖后触发回调（通常为重建索引）。
    /// </summary>
    public sealed class IndexWatcher : IDisposable
    {
        readonly List<FileSystemWatcher> _watchers = new List<FileSystemWatcher>();
        readonly Timer _timer;
        readonly TimeSpan _delay;

        public IndexWatcher(IEnumerable<string> roots, TimeSpan delay, Action onChanged)
        {
            _delay = delay;
            _timer = new Timer(_ => onChanged(), null, Timeout.Infinite, Timeout.Infinite);
            foreach (var raw in roots)
            {
                var root = DirectoryIndex.NormalizePath(raw);
                if (root == null || !Directory.Exists(root))
                    continue;
                try
                {
                    var w = new FileSystemWatcher(root)
                    {
                        IncludeSubdirectories = true,
                        NotifyFilter = NotifyFilters.DirectoryName | NotifyFilters.FileName,
                        InternalBufferSize = 64 * 1024,
                    };
                    w.Created += OnEvent;
                    w.Deleted += OnEvent;
                    w.Renamed += OnEvent;
                    w.Error += (s, e) => Kick();
                    w.EnableRaisingEvents = true;
                    _watchers.Add(w);
                }
                catch (Exception ex) when (ex is IOException || ex is ArgumentException)
                {
                    // 网络盘等不支持监听：忽略，依赖启动时与保存后的重建
                }
            }
        }

        void OnEvent(object sender, FileSystemEventArgs e) => Kick();

        /// <summary>重新计时：最后一次变化后 delay 时间触发一次。</summary>
        void Kick() => _timer.Change(_delay, Timeout.InfiniteTimeSpan);

        public void Dispose()
        {
            foreach (var w in _watchers)
                w.Dispose();
            _timer.Dispose();
        }
    }
}
