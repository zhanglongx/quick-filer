using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace QuickFiler.Core
{
    /// <summary>推荐信号权重。默认值来自离线评估。</summary>
    [DataContract]
    public sealed class Weights
    {
        [DataMember] public double Conversation { get; set; } = 0.35;
        [DataMember] public double Sibling { get; set; } = 0.2;
        [DataMember] public double Path { get; set; } = 0.5;
        [DataMember] public double Sender { get; set; } = 0.1;
        [DataMember] public double Recent { get; set; } = 0.1;

        [OnDeserializing]
        void OnDeserializing(StreamingContext c)
        {
            var d = new Weights();
            Conversation = d.Conversation;
            Sibling = d.Sibling;
            Path = d.Path;
            Sender = d.Sender;
            Recent = d.Recent;
        }
    }

    /// <summary>
    /// 用户设置，存为 JSON。不含任何本机相关的默认值：根目录列表初始为空。
    /// </summary>
    [DataContract]
    public sealed class Settings
    {
        [DataMember] public List<string> Roots { get; set; } = new List<string>();
        [DataMember] public int MaxDepth { get; set; } = 4;
        [DataMember] public List<string> ExcludeDirNames { get; set; } = new List<string>
        {
            ".git", ".svn", ".vs", "node_modules", "__pycache__", "bin", "obj",
        };
        [DataMember] public List<string> StopWords { get; set; } = new List<string>();
        [DataMember] public Weights Weights { get; set; } = new Weights();
        [DataMember] public double HistoryHalfLifeDays { get; set; } = 180;
        [DataMember] public double RecentHalfLifeDays { get; set; } = 7;
        [DataMember] public int RecentCount { get; set; } = 50;
        [DataMember] public int TopN { get; set; } = 8;
        [DataMember] public string Hotkey { get; set; } = "Ctrl+Alt+S";
        /// <summary>热键被其他程序全局占用时，用低级键盘钩子抢先（仅 Outlook 在前台时）。</summary>
        [DataMember] public bool ForceHotkey { get; set; }
        [DataMember] public bool OpenFolderAfterSave { get; set; }

        [OnDeserializing]
        void OnDeserializing(StreamingContext c)
        {
            // DataContractSerializer 不调用构造函数，缺失字段需回到默认值
            var d = new Settings();
            Roots = d.Roots;
            MaxDepth = d.MaxDepth;
            ExcludeDirNames = d.ExcludeDirNames;
            StopWords = d.StopWords;
            Weights = d.Weights;
            HistoryHalfLifeDays = d.HistoryHalfLifeDays;
            RecentHalfLifeDays = d.RecentHalfLifeDays;
            RecentCount = d.RecentCount;
            TopN = d.TopN;
            Hotkey = d.Hotkey;
        }

        public static Settings Load(string path)
        {
            if (!File.Exists(path))
                return new Settings();
            using (var fs = File.OpenRead(path))
            {
                var s = (Settings)Serializer().ReadObject(fs);
                return s ?? new Settings();
            }
        }

        public void Save(string path)
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
            var tmp = path + ".tmp";
            using (var fs = File.Create(tmp))
            using (var w = JsonReaderWriterFactory.CreateJsonWriter(fs, Encoding.UTF8, false, true, "  "))
            {
                Serializer().WriteObject(w, this);
            }
            if (File.Exists(path))
                File.Replace(tmp, path, null);
            else
                File.Move(tmp, path);
        }

        public Settings Clone()
        {
            using (var ms = new MemoryStream())
            {
                Serializer().WriteObject(ms, this);
                ms.Position = 0;
                return (Settings)Serializer().ReadObject(ms);
            }
        }

        static DataContractJsonSerializer Serializer()
        {
            return new DataContractJsonSerializer(typeof(Settings));
        }
    }
}
