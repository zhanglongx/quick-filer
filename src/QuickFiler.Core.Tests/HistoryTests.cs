using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using QuickFiler.Core.History;
using QuickFiler.Core.Index;

namespace QuickFiler.Core.Tests
{
    [TestClass]
    public class HistoryTests
    {
        [TestMethod]
        public void StorePersistsAndRemovesBySource()
        {
            using (var t = new TempDir())
            {
                var path = Path.Combine(t.Path, "h", "history.txt");
                var s = new HistoryStore(path);
                s.Add(new[]
                {
                    new HistoryRecord { TimeUtc = new DateTime(2024, 1, 2, 0, 0, 0, DateTimeKind.Utc), Dir = @"C:\a", AttachmentName = "x\ty.doc", Source = HistorySource.User },
                    new HistoryRecord { TimeUtc = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc), Dir = @"C:\b", Source = HistorySource.ColdStart, Weight = 0.5 },
                });

                var reloaded = new HistoryStore(path).Snapshot();
                Assert.AreEqual(2, reloaded.Count);
                Assert.AreEqual(@"C:\b", reloaded[0].Dir);
                Assert.AreEqual(0.5, reloaded[0].Weight);
                Assert.AreEqual("x y.doc", reloaded[1].AttachmentName);

                s.RemoveSource(HistorySource.ColdStart);
                var after = new HistoryStore(path).Snapshot();
                Assert.AreEqual(1, after.Count);
                Assert.AreEqual(HistorySource.User, after[0].Source);
            }
        }

        [TestMethod]
        public void ColdStartPicksLatestMailBeforeFileTime()
        {
            using (var t = new TempDir())
            {
                var root = t.Dir("root");
                var f = t.File(@"root\P1\规格书.docx");
                File.SetLastWriteTimeUtc(f, new DateTime(2024, 3, 10, 0, 0, 0, DateTimeKind.Utc));
                for (int i = 0; i < 4; i++)
                    t.File($@"root\D{i}\README.md");
                var settings = new Settings();
                settings.Roots.Add(root);
                var di = new DirectoryIndex(Path.Combine(t.Path, "index.txt"));
                di.RebuildAsync(settings, null).Wait();

                var m = new ColdStartMatcher(di.Current);
                Func<int, string, MailInfo> mail = (day, sender) => new MailInfo
                {
                    TimeUtc = new DateTime(2024, 3, day, 0, 0, 0, DateTimeKind.Utc),
                    Sender = sender,
                    Subject = "Re: 规格",
                    Attachments = { "规格书.DOCX", "README.md" },
                };
                m.Add(mail(1, "early"));
                m.Add(mail(9, "latest"));
                m.Add(mail(20, "after"));
                var recs = m.Build();

                Assert.AreEqual(1, recs.Count, "通用名 README.md 分布在过多目录，应忽略");
                Assert.AreEqual("latest", recs[0].Sender);
                Assert.AreEqual("规格", recs[0].ConversationKey);
                Assert.AreEqual(Path.Combine(root, "P1"), recs[0].Dir);
            }
        }

        [TestMethod]
        public void UniquePathAddsCounter()
        {
            using (var t = new TempDir())
            {
                t.File("a.txt");
                t.File("a (2).txt");
                Assert.AreEqual(Path.Combine(t.Path, "a (3).txt"), FileNaming.UniquePath(t.Path, "a.txt"));
                Assert.AreEqual("a_b.txt", FileNaming.Sanitize("a:b.txt"));
            }
        }

        [TestMethod]
        public void SettingsKeepDefaultsForMissingFields()
        {
            using (var t = new TempDir())
            {
                var path = t.File("s.json", "{\"Roots\":[\"C:\\\\x\"],\"Weights\":{\"Path\":0.9}}");
                var s = Settings.Load(path);
                CollectionAssert.AreEqual(new[] { @"C:\x" }, s.Roots);
                Assert.AreEqual(0.9, s.Weights.Path);
                Assert.AreEqual(0.35, s.Weights.Conversation);
                Assert.AreEqual(4, s.MaxDepth);
                Assert.AreEqual("Ctrl+Alt+S", s.Hotkey);

                s.Save(path);
                Assert.AreEqual(0.9, Settings.Load(path).Weights.Path);
                Assert.IsTrue(new Settings().ExcludeDirNames.Contains(".git"));

                var c = s.Clone();
                c.Roots.Add(@"D:\y");
                Assert.AreEqual(1, s.Roots.Count, "Clone 应为深拷贝");
            }
        }
    }
}
