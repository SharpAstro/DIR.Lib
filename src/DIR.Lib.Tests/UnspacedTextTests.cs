using System;
using System.Linq;
using DIR.Lib;
using Shouldly;
using Xunit;

namespace DIR.Lib.Tests;

/// <summary>
/// <see cref="UnspacedText"/> alone: where a line of Chinese or Japanese, which put no space between their words, may break.
/// </summary>
public class UnspacedTextTests
{
    private const string Chinese = "请检查一下今天早上合并队列里失败的那几个拉取请求，看看是不是同一个原因造成的（如果是的话，就把修复放在一个分支里）。";
    private const string Japanese = "コンピューターでテストしました。「ちょっと待って」と言った。";

    // What no line may begin and end with, of the marks the texts here hold.
    private const string Closing = "，。）！？」、ーっょ", Opening = "（「";

    private static bool MayStandAlone(string line) => !Closing.Contains(line.TrimStart()[0]) && !Opening.Contains(line.TrimEnd()[^1]);

    [Theory]
    [InlineData(Chinese)]
    [InlineData(Japanese)]
    [InlineData("修复在src/Pilot.Ui/WindowFonts.cs里，版本2.2.1已经发布了！")]
    public void ThePiecesJoinedAreTheTextAndNoneBeginsWithAClosingMarkOrEndsWithAnOpeningOne(string word)
    {
        var pieces = UnspacedText.Pieces(word).ToArray();

        UnspacedText.In(word).ShouldBeTrue();
        string.Concat(pieces).ShouldBe(word);
        pieces.ShouldAllBe(p => MayStandAlone(p));
        pieces.Where(p => UnspacedText.In(p)).ShouldAllBe(p => p.Length <= 7, "it breaks all along");
    }

    [Fact]
    public void SmallKanaAndLongVowelMarksStayWithTheCharacterBeforeThem()
    {
        var pieces = UnspacedText.Pieces("ちょっとコンピューター").ToArray();

        pieces.ShouldAllBe(p => !"ょっー".Contains(p[0]));
        string.Concat(pieces).ShouldBe("ちょっとコンピューター");
    }

    [Fact]
    public void ANameANumberAndAPathInsideStayWhole()
    {
        UnspacedText.Pieces("测试在Windows上慢11倍").ShouldBe(["测试在", "Windows", "上慢", "11", "倍"]);
        UnspacedText.Pieces("见src/a.cs里").ShouldBe(["见", "src/a.cs", "里"]);
        UnspacedText.Pieces("WindowFonts").ShouldBe(["WindowFonts"]);
    }

    [Theory]
    [InlineData("확인했습니다")]
    [InlineData("￦10,000")]
    [InlineData("가격은￦10,000입니다")]
    [InlineData("price:￦500")]
    [InlineData("WindowFonts.cs")]
    [InlineData("done✓")]
    [InlineData("😀👍")]
    [InlineData("")]
    public void KoreanEnglishAndSymbolsAreOnePiece(string word)
    {
        UnspacedText.In(word).ShouldBeFalse();
        UnspacedText.Pieces(word).ShouldBe([word]);
    }

    [Fact]
    public void ACharacterOfTwoCodeUnitsAndAMarkAreNeverCutFromWhatTheyBelongTo()
    {
        // 𠮷 and 𡨸 are outside the basic plane, then か with a combining voiced mark and 葛 with a variation selector.
        var word = "𠮷𡨸𠮷か\u3099葛\U000E0100々木";

        var pieces = UnspacedText.Pieces(word).ToArray();

        UnspacedText.In("𠮷").ShouldBeTrue();
        string.Concat(pieces).ShouldBe(word);
        pieces.ShouldAllBe(p => !char.IsLowSurrogate(p[0]) && !char.IsHighSurrogate(p[p.Length - 1])
            && p[0] != '\u3099' && p[0] != '々' && !p.StartsWith("\U000E0100", StringComparison.Ordinal));
    }

    [Fact]
    public void ASpaceAfterTheWordStaysWithTheLastPiece()
    {
        // A Markdown word ends in its space: a piece of its own could begin a line.
        UnspacedText.Pieces("把结果告诉我。 ").ShouldBe(["把结果告", "诉我。 "]);
    }

    [Theory]
    [InlineData("他说\"你好\"。", "\"")]
    [InlineData("他说'你好'。", "'")]
    [InlineData("他说＂你好＂。", "＂")]
    public void AStraightQuoteIsNotPartedFromEitherSide(string word, string quote)
    {
        var pieces = UnspacedText.Pieces(word).ToArray();

        string.Concat(pieces).ShouldBe(word);
        pieces.ShouldAllBe(p => !p.StartsWith(quote, StringComparison.Ordinal) && !p.EndsWith(quote, StringComparison.Ordinal));
        UnspacedText.MayBreak("说", quote).ShouldBeFalse();
        UnspacedText.MayBreak(quote, "你").ShouldBeFalse();
    }

    [Theory]
    [InlineData("合并/拉取请求", "/")]
    [InlineData("周一-周五", "-")]
    [InlineData("大约10～20个", "～")]
    [InlineData("大约10〜20个", "〜")]
    [InlineData("中文｡次", "｡")]
    [InlineData("中文､次", "､")]
    [InlineData("ﾃｽﾄﾃﾞｰﾀｰ", "ﾞ")]
    [InlineData("ﾃｽﾄﾃﾞｰﾀｰ", "ｰ")]
    public void NoLineBeginsWithAJoiningOrHalfwidthMark(string word, string mark)
    {
        var pieces = UnspacedText.Pieces(word).ToArray();

        string.Concat(pieces).ShouldBe(word);
        pieces.ShouldAllBe(p => !p.StartsWith(mark, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("价格＄100元", "＄")]
    [InlineData("价格￥五百元", "￥")]
    [InlineData("价格￦100元", "￦")]
    [InlineData("价格￦五百元", "￦")]
    public void NoLineEndsWithACurrencySignBeforeItsAmount(string word, string sign)
    {
        var pieces = UnspacedText.Pieces(word).ToArray();

        string.Concat(pieces).ShouldBe(word);
        pieces.ShouldAllBe(p => !p.EndsWith(sign, StringComparison.Ordinal));
    }

    [Fact]
    public void AWonSignAndACentSignStayWithTheirAmount()
    {
        UnspacedText.Pieces("价格￦100元").ShouldBe(["价格", "￦100", "元"]);
        UnspacedText.Pieces("5￠").ShouldBe(["5￠"]);
    }

    [Theory]
    [InlineData("你好", "，", false)]
    [InlineData("，", "今天", true)]
    [InlineData("他说", "（", true)]
    [InlineData("（", "如果", false)]
    [InlineData("code", "，", false)]
    [InlineData("修复", "src", true)]
    [InlineData("abc", "def", false)]
    [InlineData("か", "\u3099", false)]
    [InlineData("", "中", false)]
    [InlineData("中", "", false)]
    public void MayBreakLooksAtTheMarksOnBothSides(string before, string after, bool expected)
        => UnspacedText.MayBreak(before, after).ShouldBe(expected);
}
