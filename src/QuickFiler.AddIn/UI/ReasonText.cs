using System.Collections.Generic;
using System.IO;
using System.Linq;
using QuickFiler.Core.Recommend;

namespace QuickFiler.AddIn.UI
{
    static class ReasonText
    {
        public static string Format(IEnumerable<Reason> reasons)
        {
            return string.Join("；", reasons.Select(Format));
        }

        static string Format(Reason r)
        {
            switch (r.Kind)
            {
                case ReasonKind.Conversation: return "同会话曾保存";
                case ReasonKind.SimilarFile: return "相似文件 " + r.Detail;
                case ReasonKind.PathMatch: return "目录名匹配";
                case ReasonKind.Sender: return "该发件人曾保存";
                case ReasonKind.Recent: return "最近使用";
                default: return r.Kind.ToString();
            }
        }

        /// <summary>显示用路径：根目录下显示"根名\相对路径"，根外目录显示完整路径。</summary>
        public static string DisplayPath(string dir, string root)
        {
            if (root == null)
                return dir;
            var rel = dir.Length > root.Length ? dir.Substring(root.Length).TrimStart('\\') : "";
            var rootName = Path.GetFileName(root.TrimEnd('\\'));
            if (string.IsNullOrEmpty(rootName))
                rootName = root;
            return rel.Length == 0 ? rootName : rootName + "\\" + rel;
        }
    }
}
