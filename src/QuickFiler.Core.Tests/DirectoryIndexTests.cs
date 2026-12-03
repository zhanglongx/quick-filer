using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using QuickFiler.Core.Index;

namespace QuickFiler.Core.Tests
{
    [TestClass]
    public class DirectoryIndexTests
    {
        [TestMethod]
        public void ScansWithDepthLimitAndExcludes()
        {
            using (var t = new TempDir())
            {
                var root = t.Dir("root");
                t.File(@"root\a\one.txt");
                t.File(@"root\a\b\two.txt");
                t.File(@"root\a\b\c\three.txt");
                t.File(@"root\node_modules\x.js");
                var settings = new Settings { MaxDepth = 2 };
                settings.Roots.Add(root);

                var index = new DirectoryIndex(Path.Combine(t.Path, "cache", "index.txt"));
                index.RebuildAsync(settings, null).Wait();
                var rel = index.Current.Dirs.Select(d => d.RelPath).ToList();

                CollectionAssert.AreEquivalent(new[] { "", "a", @"a\b" }, rel);
                Assert.AreEqual(2, index.Current.Files.Count);
            }
        }

        [TestMethod]
        public void CacheIsReloadedAndRescanPicksUpNewFiles()
        {
            using (var t = new TempDir())
            {
                var root = t.Dir("root");
                t.File(@"root\p\old.txt");
                var settings = new Settings();
                settings.Roots.Add(root);
                var cache = Path.Combine(t.Path, "index.txt");

                new DirectoryIndex(cache).RebuildAsync(settings, null).Wait();

                var index = new DirectoryIndex(cache);
                index.LoadCache(settings);
                Assert.AreEqual(1, index.Current.Files.Count);

                t.File(@"root\p\new.txt");
                Directory.SetLastWriteTimeUtc(Path.Combine(root, "p"), System.DateTime.UtcNow.AddMinutes(1));
                index.RebuildAsync(settings, null).Wait();
                CollectionAssert.AreEquivalent(new[] { "old.txt", "new.txt" }, index.Current.Files.Select(f => f.Name).ToList());
            }
        }

        [TestMethod]
        public void ExtraDirsOutsideRootsAreIndexedWithoutRoot()
        {
            using (var t = new TempDir())
            {
                var root = t.Dir("root");
                var extra = t.Dir("elsewhere");
                t.File(@"elsewhere\f.txt");
                var settings = new Settings();
                settings.Roots.Add(root);

                var index = new DirectoryIndex(Path.Combine(t.Path, "index.txt"));
                index.RebuildAsync(settings, new[] { extra, Path.Combine(t.Path, "missing") }).Wait();

                var d = index.Current.Dirs.Single(x => x.Path == extra);
                Assert.IsNull(d.Root);
                Assert.AreEqual(1, index.Current.Files.Count(f => index.Current.Dirs[f.Dir].Path == extra));
            }
        }

        [TestMethod]
        public void SearchMatchesAllKeywords()
        {
            using (var t = new TempDir())
            {
                var root = t.Dir("root");
                t.Dir(@"root\Alpha.1234\需求");
                t.Dir(@"root\Beta.5678");
                var settings = new Settings();
                settings.Roots.Add(root);
                var index = new DirectoryIndex(Path.Combine(t.Path, "index.txt"));
                index.RebuildAsync(settings, null).Wait();

                var hits = index.Current.Search("alpha 需求").Select(d => d.RelPath).ToList();
                CollectionAssert.AreEqual(new[] { @"Alpha.1234\需求" }, hits);
            }
        }
    }
}
