using System.IO;
using System.Linq;

namespace QuickFiler.Core
{
    public static class FileNaming
    {
        /// <summary>替换文件名中的非法字符。</summary>
        public static string Sanitize(string name)
        {
            var invalid = Path.GetInvalidFileNameChars();
            var s = new string((name ?? "").Select(c => invalid.Contains(c) ? '_' : c).ToArray()).Trim().TrimEnd('.');
            return s.Length == 0 ? "attachment" : s;
        }

        /// <summary>目录中不重名的路径：name.ext → name (2).ext → name (3).ext …</summary>
        public static string UniquePath(string dir, string name)
        {
            var path = Path.Combine(dir, name);
            if (!File.Exists(path))
                return path;
            var stem = Path.GetFileNameWithoutExtension(name);
            var ext = Path.GetExtension(name);
            for (int i = 2; ; i++)
            {
                path = Path.Combine(dir, stem + " (" + i + ")" + ext);
                if (!File.Exists(path))
                    return path;
            }
        }
    }
}
