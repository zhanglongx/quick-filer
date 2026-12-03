using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using QuickFiler.Core.Text;

namespace QuickFiler.Core.Tests
{
    [TestClass]
    public class TokenizerTests
    {
        [DataTestMethod]
        [DataRow("ABC1234v2需求说明-20240101.docx", true, "#1234 #1234v #abc1234 abc v2 求说 说明 需求")]
        [DataRow("回复: 转发: XY5678B 测试报告(1).xlsx", true, "#5678 #5678b #xy5678 xy 报告 测试 试报")]
        [DataRow("Re: Fw: 项目周报2025年3月", false, "周报 目周 项目")]
        [DataRow("rk3588 平台 V3 方案_2.pdf", true, "#3588 #rk3588 rk v3 平台 方案")]
        [DataRow("Ｑ７７８８ＡＢ全角.txt", true, "#7788 #7788a #q7788 ab 全角")]
        [DataRow("Gamma/子目录.需求", false, "gamma 子目 目录 需求")]
        public void TokenizesAsExpected(string text, bool isFileName, string expected)
        {
            var toks = new Tokenizer().Tokenize(text, isFileName).OrderBy(t => t, System.StringComparer.Ordinal);
            Assert.AreEqual(expected, string.Join(" ", toks));
        }

        [TestMethod]
        public void StopWordsAreRemoved()
        {
            var toks = new Tokenizer(new[] { "说明" }).Tokenize("需求说明.docx", true);
            CollectionAssert.DoesNotContain(toks.ToList(), "说明");
            CollectionAssert.Contains(toks.ToList(), "需求");
        }

        [TestMethod]
        public void ConversationKeyStripsReplyPrefixes()
        {
            Assert.AreEqual("周报 汇总", Tokenizer.ConversationKey("回复：RE: Fw:  周报   汇总"));
        }
    }
}
