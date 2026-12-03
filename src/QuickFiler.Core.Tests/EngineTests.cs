using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using QuickFiler.Core.History;
using QuickFiler.Core.Index;
using QuickFiler.Core.Recommend;

namespace QuickFiler.Core.Tests
{
    [TestClass]
    public class EngineTests
    {
        static TempDir _t;
        static IndexSnapshot _index;
        static string _root;

        [ClassInitialize]
        public static void Init(TestContext _)
        {
            _t = new TempDir();
            _root = _t.Dir("root");
            _t.File(@"root\Alpha.1234\接口协议V1.docx");
            _t.File(@"root\Alpha.1234\设计方案.docx");
            _t.File(@"root\Beta.5678\需求\界面需求.docx");
            _t.File(@"root\Beta.5678\测试\测试报告.xlsx");
            _t.File(@"root\Gamma\会议纪要.docx");
            _t.File(@"root\Gamma\周报汇总.xlsx");
            var settings = new Settings();
            settings.Roots.Add(_root);
            var di = new DirectoryIndex(Path.Combine(_t.Path, "index.txt"));
            di.RebuildAsync(settings, null).Wait();
            _index = di.Current;
        }

        [ClassCleanup]
        public static void Cleanup() => _t.Dispose();

        static string Dir(string rel) => Path.Combine(_root, rel);

        static Engine NewEngine(List<HistoryRecord> history = null) =>
            new Engine(_index, history ?? new List<HistoryRecord>(), new Settings(), d => d.StartsWith(_root));

        [TestMethod]
        public void CodeAndKeywordsPointToSubdirectory()
        {
            var r = NewEngine().Recommend(new AttachmentQuery { FileName = "5678界面需求-v2.docx", Subject = "5678 界面修改" }, 5);
            Assert.AreEqual(Dir(@"Beta.5678\需求"), r[0].Dir);
            Assert.IsTrue(r[0].Reasons.Any(x => x.Kind == ReasonKind.SimilarFile && x.Detail == "界面需求.docx"));
        }

        [TestMethod]
        public void SiblingFileSimilarityWithoutPathMatch()
        {
            var r = NewEngine().Recommend(new AttachmentQuery { FileName = "周报汇总0312.xlsx" }, 3);
            Assert.AreEqual(Dir("Gamma"), r[0].Dir);
        }

        [TestMethod]
        public void ConversationHistoryWins()
        {
            var history = new List<HistoryRecord>
            {
                new HistoryRecord { TimeUtc = DateTime.UtcNow.AddDays(-1), Dir = Dir("Gamma"), ConversationKey = "接口讨论", Sender = "a@x" },
            };
            var r = NewEngine(history).Recommend(new AttachmentQuery { FileName = "接口协议V2.docx", Subject = "回复: 接口讨论" }, 3);
            Assert.AreEqual(Dir("Gamma"), r[0].Dir);
            Assert.AreEqual(ReasonKind.Conversation, r[0].Reasons[0].Kind);
        }

        [TestMethod]
        public void HistoryDirOutsideIndexIsKeptOnlyIfExists()
        {
            var history = new List<HistoryRecord>
            {
                new HistoryRecord { TimeUtc = DateTime.UtcNow, Dir = @"Z:\gone", Sender = "s@x" },
                new HistoryRecord { TimeUtc = DateTime.UtcNow, Dir = Dir("Elsewhere"), Sender = "s@x" },
            };
            var r = NewEngine(history).Recommend(new AttachmentQuery { FileName = "无关.bin", Sender = "S@X" }, 5);
            var dirs = r.Select(x => x.Dir).ToList();
            CollectionAssert.DoesNotContain(dirs, @"Z:\gone");
            CollectionAssert.Contains(dirs, Dir("Elsewhere"));
        }

        [TestMethod]
        public void RecommendAllSumsAcrossAttachments()
        {
            var e = NewEngine();
            var r = e.RecommendAll(new[]
            {
                new AttachmentQuery { FileName = "1234接口协议V2.docx" },
                new AttachmentQuery { FileName = "1234设计方案V2.docx" },
            }, 3);
            Assert.AreEqual(Dir("Alpha.1234"), r[0].Dir);
            Assert.AreEqual(1, r[0].Reasons.Count(x => x.Kind == ReasonKind.SimilarFile));
        }
    }
}
