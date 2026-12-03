using System;
using System.IO;

namespace QuickFiler.Core.Tests
{
    /// <summary>测试用临时目录，结束时删除。</summary>
    sealed class TempDir : IDisposable
    {
        public readonly string Path;

        public TempDir()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "qf-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        public string Dir(string rel)
        {
            var p = System.IO.Path.Combine(Path, rel);
            Directory.CreateDirectory(p);
            return p;
        }

        public string File(string rel, string content = "x")
        {
            var p = System.IO.Path.Combine(Path, rel);
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(p));
            System.IO.File.WriteAllText(p, content);
            return p;
        }

        public void Dispose()
        {
            try { Directory.Delete(Path, true); } catch (IOException) { }
        }
    }
}
