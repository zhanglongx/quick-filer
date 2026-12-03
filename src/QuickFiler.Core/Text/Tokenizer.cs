using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace QuickFiler.Core.Text
{
    /// <summary>
    /// 文本归一化与分词。只包含语言/格式层面的通用规则；
    /// 词的重要性由 IDF 统计决定，额外停用词由设置提供。
    /// </summary>
    public sealed class Tokenizer
    {
        /// <summary>型号编码 token 的前缀，与普通词区分。</summary>
        public const string CodePrefix = "#";

        static readonly Regex ReplyPrefix = new Regex(
            @"^\s*((re|fw|fwd|回复|答复|转发)\s*[:：]\s*)+", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        static readonly Regex[] DatePatterns =
        {
            new Regex(@"(19|20)\d{2}\s*年\s*\d{1,2}\s*月(\s*\d{1,2}\s*日)?", RegexOptions.Compiled),
            new Regex(@"\d{1,2}\s*月\s*\d{1,2}\s*日", RegexOptions.Compiled),
            new Regex(@"(?<!\d)(19|20)\d{2}[-_./](0?[1-9]|1[0-2])([-_./](0?[1-9]|[12]\d|3[01]))?(?!\d)", RegexOptions.Compiled),
            new Regex(@"(?<!\d)(19|20)\d{2}(0[1-9]|1[0-2])([0-2]\d|3[01])(?!\d)", RegexOptions.Compiled),
            new Regex(@"(?<!\d)(19|20)\d{2}\s*年", RegexOptions.Compiled),
        };

        static readonly Regex CopySuffix = new Regex(@"(\s*\(\d{1,2}\)|[-_ ]\d{1,2})$", RegexOptions.Compiled);
        static readonly Regex Extension = new Regex(@"\.[A-Za-z0-9]{1,5}$", RegexOptions.Compiled);
        static readonly Regex Cjk = new Regex(@"[一-鿿]", RegexOptions.Compiled);
        static readonly Regex CjkRun = new Regex(@"[一-鿿]+", RegexOptions.Compiled);
        static readonly Regex AlNum = new Regex(@"[a-z0-9]+", RegexOptions.Compiled);
        static readonly Regex Segment = new Regex(@"[a-z]+|[0-9]+", RegexOptions.Compiled);

        readonly string[] _stopWords;

        public Tokenizer(IEnumerable<string> stopWords = null)
        {
            var list = new List<string>();
            if (stopWords != null)
            {
                foreach (var w in stopWords)
                {
                    if (!string.IsNullOrWhiteSpace(w))
                        list.Add(Fold(w.Trim()));
                }
            }
            _stopWords = list.ToArray();
        }

        /// <summary>全角转半角、转小写。</summary>
        public static string Fold(string text)
        {
            return text.Normalize(NormalizationForm.FormKC).ToLower(CultureInfo.InvariantCulture);
        }

        /// <summary>去掉邮件主题的回复/转发前缀，并压缩空白，用作会话键。</summary>
        public static string ConversationKey(string subject)
        {
            if (string.IsNullOrEmpty(subject))
                return "";
            var s = ReplyPrefix.Replace(Fold(subject), "");
            return Regex.Replace(s, @"\s+", " ").Trim();
        }

        public string Normalize(string text, bool isFileName)
        {
            text = Fold(text ?? "");
            if (isFileName)
                text = Extension.Replace(text, "");
            text = ReplyPrefix.Replace(text, "");
            foreach (var p in DatePatterns)
                text = p.Replace(text, " ");
            if (isFileName)
                text = CopySuffix.Replace(text, "");
            foreach (var w in _stopWords)
                text = text.Replace(w, " ");
            return text;
        }

        /// <summary>
        /// 分词：型号编码（#9550、#rk3588、#9550a）、版本（v2）、英文词、中文字符 bigram。
        /// </summary>
        public HashSet<string> Tokenize(string text, bool isFileName = false)
        {
            var toks = new HashSet<string>();
            text = Normalize(text, isFileName);

            var asciiPart = Cjk.Replace(text, " ");
            foreach (Match m in AlNum.Matches(asciiPart))
                AddAsciiTokens(m.Value, toks);

            foreach (Match m in CjkRun.Matches(text))
            {
                var run = m.Value;
                if (run.Length == 1)
                    toks.Add(run);
                for (int i = 0; i + 1 < run.Length; i++)
                    toks.Add(run.Substring(i, 2));
            }
            return toks;
        }

        /// <summary>
        /// 字母数字串拆段：3~4 位数字为型号核心，并与相邻的短字母组合；v+数字为版本。
        /// </summary>
        static void AddAsciiTokens(string run, HashSet<string> toks)
        {
            var segs = new List<string>();
            foreach (Match m in Segment.Matches(run))
                segs.Add(m.Value);

            for (int i = 0; i < segs.Count; i++)
            {
                var s = segs[i];
                var prev = i > 0 ? segs[i - 1] : "";
                var next = i + 1 < segs.Count ? segs[i + 1] : "";
                if (char.IsDigit(s[0]))
                {
                    if (prev == "v" && s.Length <= 2)
                    {
                        toks.Add("v" + s);
                    }
                    else if (s.Length >= 3 && s.Length <= 4)
                    {
                        toks.Add(CodePrefix + s);
                        if (prev.Length > 0 && prev.Length <= 3 && prev != "v")
                            toks.Add(CodePrefix + prev + s);
                        if (next.Length > 0 && !char.IsDigit(next[0]))
                            toks.Add(CodePrefix + s + next[0]);
                    }
                }
                else if (s.Length >= 2)
                {
                    toks.Add(s);
                }
            }
        }
    }
}
