using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using QuickFiler.Core;
using QuickFiler.Core.History;
using QuickFiler.Core.Index;
using QuickFiler.Core.Recommend;

namespace QuickFiler.AddIn
{
    /// <summary>
    /// 插件全局服务：设置、目录索引、保存历史、目录监听。
    /// 设置与历史放在漫游目录，索引缓存与日志放在本地目录。
    /// </summary>
    sealed class AppServices : IDisposable
    {
        public static readonly string RoamingDir =
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "QuickFiler");
        public static readonly string LocalDir =
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "QuickFiler");

        static string SettingsPath => Path.Combine(RoamingDir, "settings.json");

        public Settings Settings { get; private set; }
        public DirectoryIndex Index { get; }
        public HistoryStore History { get; }

        IndexWatcher _watcher;

        public AppServices()
        {
            Settings = LoadSettings();
            Index = new DirectoryIndex(Path.Combine(LocalDir, "index.txt"));
            History = new HistoryStore(Path.Combine(RoamingDir, "history.txt"));
        }

        static Settings LoadSettings()
        {
            try
            {
                return Settings.Load(SettingsPath);
            }
            catch (Exception ex) when (ex is IOException || ex is System.Runtime.Serialization.SerializationException)
            {
                Log.Error("读取设置失败，使用默认设置", ex);
                return new Settings();
            }
        }

        /// <summary>启动：先加载缓存（立即可用），再在后台重建索引并开始监听。</summary>
        public void Start()
        {
            try
            {
                Index.LoadCache(Settings);
            }
            catch (Exception ex)
            {
                Log.Error("加载索引缓存失败", ex);
            }
            RebuildIndexInBackground();
            RestartWatcher();
        }

        public void SaveSettings(Settings settings)
        {
            settings.Save(SettingsPath);
            Settings = settings;
            RebuildIndexInBackground();
            RestartWatcher();
        }

        /// <summary>只写入设置文件（不涉及索引的选项变化时用）。</summary>
        public void PersistSettings()
        {
            try
            {
                Settings.Save(SettingsPath);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                Log.Error("保存设置失败", ex);
            }
        }

        public Task RebuildIndexAsync()
        {
            return Index.RebuildAsync(Settings, History.DistinctDirs());
        }

        public void RebuildIndexInBackground()
        {
            RebuildIndexAsync().ContinueWith(t => Log.Error("重建索引失败", t.Exception),
                TaskContinuationOptions.OnlyOnFaulted);
        }

        void RestartWatcher()
        {
            _watcher?.Dispose();
            _watcher = new IndexWatcher(Settings.Roots, TimeSpan.FromSeconds(10), RebuildIndexInBackground);
        }

        public Engine CreateEngine()
        {
            return new Engine(Index.Current, History.Snapshot(), Settings);
        }

        public void Dispose()
        {
            _watcher?.Dispose();
        }
    }
}
