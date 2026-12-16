using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DIR.Lib.Layout;
using DIR.Lib.Markdown;
using SharpAstro.Png;
using Shouldly;
using Xunit;

namespace DIR.Lib.Tests;

/// <summary>
/// GFM extended autolinks in the inline parser (#419): a bare <c>http://</c>, <c>https://</c> or <c>www.</c> address
/// in text is an <see cref="MdLink"/> with <see cref="MdLink.IsAutolink"/>. Each rule of the scan is pinned by a case.
/// Baselines <c>markdown_autolink_{dark,light}_{narrow,wide}.png</c>, written by <c>DIR_LIB_UPDATE_BASELINES=1</c> with
/// a filter on this class.
/// </summary>
public class MarkdownAutolinkTests
{
    private static readonly MarkdownBlockVisitor Blocks = new();
    private static readonly MarkdownInlineVisitor Inline = new();

    private static void Collect(IEnumerable<MdInline> spans, List<MdLink> into)
    {
        foreach (var span in spans)
        {
            switch (span)
            {
                case MdLink link: into.Add(link); Collect(link.Text, into); break;
                case MdEmphasis em: Collect(em.Content, into); break;
                case MdColor color: Collect(color.Text, into); break;
                case MdImage image: Collect(image.Alt, into); break;
            }
        }
    }

    private static void Collect(IEnumerable<MdBlock> blocks, List<MdLink> into)
    {
        foreach (var block in blocks)
        {
            switch (block)
            {
                case MdParagraph p: Collect(p.Content, into); break;
                case MdHeading h: Collect(h.Content, into); break;
                case MdList list: foreach (var item in list.Items) Collect(item.Body, into); break;
                case MdTable t:
                    foreach (var cell in t.Headers) Collect(cell, into);
                    foreach (var row in t.Rows) foreach (var cell in row) Collect(cell, into);
                    break;
            }
        }
    }

    // Every autolink in the document, as "label=url".
    private static string[] Autolinks(string source)
    {
        var links = new List<MdLink>();
        Collect(Blocks.Parse(source), links);
        return [.. links.Where(l => l.IsAutolink).Select(l => $"{Label(l)}={l.Url}")];
    }

    private static string Label(MdLink link) => string.Concat(link.Text.OfType<MdLiteral>().Select(l => l.Text));

    [Theory]
    [InlineData("see https://x.com now", "https://x.com=https://x.com")]
    [InlineData("see http://x.com now", "http://x.com=http://x.com")]
    [InlineData("HTTPS://X.COM/A", "HTTPS://X.COM/A=HTTPS://X.COM/A")]
    [InlineData("go to www.x.com now", "www.x.com=http://www.x.com")]
    [InlineData("WWW.X.COM", "WWW.X.COM=http://WWW.X.COM")]
    [InlineData("http://localhost:8080/x", "http://localhost:8080/x=http://localhost:8080/x")]
    [InlineData("https://x.com/a.", "https://x.com/a=https://x.com/a")]
    [InlineData("https://x.com/a,", "https://x.com/a=https://x.com/a")]
    [InlineData("https://x.com/a;", "https://x.com/a=https://x.com/a")]
    [InlineData("https://x.com/a:", "https://x.com/a=https://x.com/a")]
    [InlineData("https://x.com/a!", "https://x.com/a=https://x.com/a")]
    [InlineData("https://x.com/a?", "https://x.com/a=https://x.com/a")]
    [InlineData("https://x.com/a*", "https://x.com/a=https://x.com/a")]
    [InlineData("https://x.com/a_", "https://x.com/a=https://x.com/a")]
    [InlineData("https://x.com/a~", "https://x.com/a=https://x.com/a")]
    [InlineData("https://x.com/a'", "https://x.com/a=https://x.com/a")]
    [InlineData("\"https://x.com/a\"", "https://x.com/a=https://x.com/a")]
    [InlineData("https://x.com/a?!.", "https://x.com/a=https://x.com/a")]
    [InlineData("(https://x.com/a)", "https://x.com/a=https://x.com/a")]
    [InlineData("(https://en.wikipedia.org/wiki/Foo_(bar))", "https://en.wikipedia.org/wiki/Foo_(bar)=https://en.wikipedia.org/wiki/Foo_(bar)")]
    [InlineData("https://en.wikipedia.org/wiki/Foo_(bar).", "https://en.wikipedia.org/wiki/Foo_(bar)=https://en.wikipedia.org/wiki/Foo_(bar)")]
    [InlineData("[see https://x.com/a]", "https://x.com/a=https://x.com/a")]
    [InlineData("https://x.com/a]b", "https://x.com/a=https://x.com/a")]
    [InlineData("https://x.com/[a]", "https://x.com/[a]=https://x.com/[a]")]
    [InlineData("https://x.com/a&amp;", "https://x.com/a=https://x.com/a")]
    [InlineData("https://x.com/a&copy;", "https://x.com/a=https://x.com/a")]
    [InlineData("https://x.com/a&b=c", "https://x.com/a&b=c=https://x.com/a&b=c")]
    [InlineData("https://x.com\\\nnext", "https://x.com=https://x.com")]
    [InlineData("https://x.com/a*b_c$d[a]e!f", "https://x.com/a*b_c$d[a]e!f=https://x.com/a*b_c$d[a]e!f")]
    [InlineData("https://a.com and www.b.com.", "https://a.com=https://a.com;www.b.com=http://www.b.com")]
    [InlineData("**https://x.com**", "https://x.com=https://x.com")]
    [InlineData("**see https://x.com**", "https://x.com=https://x.com")]
    [InlineData("*https://x.com*", "https://x.com=https://x.com")]
    [InlineData("- item https://x.com", "https://x.com=https://x.com")]
    [InlineData("# head https://x.com", "https://x.com=https://x.com")]
    [InlineData("| a |\n|---|\n| https://x.com |\n", "https://x.com=https://x.com")]
    [InlineData("[https://x.com]{red}", "https://x.com=https://x.com")]
    [InlineData("[see https://x.com]", "https://x.com=https://x.com")]
    public void AnAddressIsALink(string source, string expected)
        => string.Join(";", Autolinks(source)).ShouldBe(expected);

    [Theory]
    [InlineData("xhttps://x.com")]
    [InlineData("a/https://x.com")]
    [InlineData("a@www.x.com")]
    [InlineData("www.")]
    [InlineData("https://")]
    [InlineData("http://a_b")]
    [InlineData("www.a_b.c_d")]
    [InlineData("www.x..com")]
    [InlineData("<https://x.com>")]
    [InlineData("`https://x.com`")]
    [InlineData("```\nhttps://x.com\n```")]
    [InlineData("$https://x.com$")]
    [InlineData("[https://x.com](https://y.com)")]
    [InlineData("![https://x.com](a.png)")]
    [InlineData("[a](https://y.com \"https://x.com\")")]
    public void ThisIsNotAnAutolink(string source)
        => Autolinks(source).ShouldBeEmpty();

    [Fact]
    public void ALinkLabelHoldingAnAddressIsOneLinkWithALiteralLabel()
    {
        var links = new List<MdLink>();
        Collect(Blocks.Parse("[https://x.com](https://y.com)"), links);
        var link = links.ShouldHaveSingleItem();
        link.IsAutolink.ShouldBeFalse();
        link.Url.ShouldBe("https://y.com");
        link.Text.ShouldHaveSingleItem().ShouldBeOfType<MdLiteral>().Text.ShouldBe("https://x.com");
    }

    [Fact]
    public void AnAddressBetweenTextKeepsTheTextAndStandsAlone()
    {
        var paragraph = Inline.Parse("(see https://x.com/a).");
        paragraph.Count.ShouldBe(3);
        paragraph[0].ShouldBeOfType<MdLiteral>().Text.ShouldBe("(see ");
        paragraph[1].ShouldBeOfType<MdLink>().IsAutolink.ShouldBeTrue();
        paragraph[2].ShouldBeOfType<MdLiteral>().Text.ShouldBe(").");
    }

    [Fact]
    public void AHalfWrittenLinkDoesNotThrowAndItsAddressIsALink()
    {
        var links = Autolinks("see [a](https://x.com/b");
        links.ShouldBe(["https://x.com/b=https://x.com/b"]);
    }

    [Theory]
    [InlineData("see [see https://x.com/[a and more](https://y.com)", "https://y.com")]
    [InlineData("[a $[$ https://x.com](https://y.com)", "https://y.com")]
    [InlineData("![$[$ https://x.com](https://y.com)", null)]
    public void AnAddressInALabelTakenLateIsNotALink(string source, string? target)
    {
        var links = new List<MdLink>();
        Collect(Blocks.Parse(source), links);
        links.Count(l => l.IsAutolink).ShouldBe(0);
        links.Select(l => l.Url).ShouldBe(target is null ? [] : [target]);
    }

    [Theory]
    [InlineData("a1https://x.com")]
    [InlineData("a.https://x.com")]
    [InlineData("a-https://x.com")]
    [InlineData("a#https://x.com")]
    [InlineData("a%https://x.com")]
    [InlineData("a=https://x.com")]
    [InlineData("a&https://x.com")]
    [InlineData("1www.x.com")]
    public void ACharacterBeforeAnAddressThatMakesItText(string source) =>
        Autolinks(source).ShouldBeEmpty();

    [Theory]
    [InlineData("https://x.com/a<b", "https://x.com/a=https://x.com/a")]
    [InlineData("https://x.com/a>b", "https://x.com/a=https://x.com/a")]
    [InlineData("https://x.com/a`b`", "https://x.com/a=https://x.com/a")]
    public void AnAddressEndsAtAngleBracketOrBacktick(string source, string expected) =>
        Autolinks(source).ShouldBe([expected]);

    [Fact]
    public void ABareAddressAndALinkAreOneLinkEach()
    {
        var links = new List<MdLink>();
        Collect(Blocks.Parse("[a](https://y.com) and https://x.com"), links);
        links.Select(l => l.IsAutolink).ShouldBe([false, true]);
    }

    [Theory]
    [InlineData("(https://x.com/) ")]
    [InlineData("(http://_x/")]
    [InlineData("https://x.com/a)) ")]
    [InlineData("www.a.b.c.d.e_f.g ")]
    [InlineData("www._")]
    [InlineData("_www.")]
    [InlineData("www.a_")]
    [InlineData("www.x_www.")]
    public void ManyAddressesParseInLinearTime(string unit)
    {
        var parser = new MarkdownInlineVisitor();
        int StepsFor(int length)
        {
            parser.Parse(string.Concat(Enumerable.Repeat(unit, length / unit.Length)));
            return MarkdownInlineVisitor.LastPairingSteps;
        }

        var small = StepsFor(16_000);
        var large = StepsFor(64_000);
        large.ShouldBeLessThanOrEqualTo(6 * 64_000, $"16k chars took {small} steps, 64k took {large}");
        ((double)large / small).ShouldBeLessThan(4.1, $"16k chars took {small} steps, 64k took {large}");
    }

    [Fact]
    public void AnAddressFollowedByManyClosersParsesInLinearTime()
    {
        var parser = new MarkdownInlineVisitor();
        int StepsFor(int n)
        {
            parser.Parse("https://x.com/a" + new string(')', n));
            return MarkdownInlineVisitor.LastPairingSteps;
        }

        var small = StepsFor(16_000);
        var large = StepsFor(64_000);
        ((double)large / small).ShouldBeLessThan(4.1, $"16k took {small} steps, 64k took {large}");
    }

    // ── Rendering ─────────────────────────────────────────────────────

    private static readonly bool UpdateBaselines = Environment.GetEnvironmentVariable("DIR_LIB_UPDATE_BASELINES") == "1";
    private static readonly string FontPath = Path.Combine(AppContext.BaseDirectory, "Fonts", "DejaVuSans.ttf");
    private static readonly string BaselineDir = Path.Combine(AppContext.BaseDirectory, "Baselines");
    private static readonly string SourceBaselineDir = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "Baselines");
    private const float H = 200f;

    private const string Sample = "Docs are at (https://x.test/docs/getting-started) for now. "
        + "Read https://x.test/very/long/path/that/keeps/going/and/going. Or try www.x.test, "
        + "or [the guide](https://x.test/guide), or `https://x.test/code`.";

    private static readonly MarkdownStyle DarkStyle = new() { OnLink = _ => { } };
    private static readonly MarkdownStyle LightStyle = new()
    {
        Text = new(0x24, 0x29, 0x2f, 0xff), Strong = new(0x10, 0x14, 0x18, 0xff), Code = new(0x1a, 0x7f, 0x37, 0xff),
        CodeBackground = new(0xf0, 0xf2, 0xf5, 0xff), Muted = new(0x57, 0x60, 0x6a, 0xff), Link = new(0x09, 0x69, 0xda, 0xff),
        OnLink = _ => { },
    };

    private sealed class Widget(Renderer<RgbaImage> renderer, float width) : PixelWidgetBase<RgbaImage>(renderer)
    {
        public void Render(Node root) { BeginFrame(); RenderLayout(root, new RectF32(0, 0, width, H), FontPath, DesignScale.One); }
    }

    private static void Baselines(string theme, MarkdownStyle style, RGBAColor32 paper)
    {
        foreach (var (name, width) in new[] { ("narrow", 220f), ("wide", 520f) })
        {
            var renderer = new RgbaImageRenderer((uint)width, (uint)H);
            renderer.Surface.Clear(paper);
            new Widget(renderer, width) { FontPath = FontPath }.Render(Builder.Markdown(Sample, style));
            CompareBaseline(renderer.Surface, $"markdown_autolink_{theme}_{name}.png");
        }
    }

    [Fact] public void DarkBaselines() => Baselines("dark", DarkStyle, new(0x12, 0x13, 0x18, 0xff));
    [Fact] public void LightBaselines() => Baselines("light", LightStyle, new(0xff, 0xff, 0xff, 0xff));

    private static void CompareBaseline(RgbaImage img, string name)
    {
        var baselinePath = Path.Combine(BaselineDir, name);
        if (UpdateBaselines)
        {
            Directory.CreateDirectory(SourceBaselineDir);
            Directory.CreateDirectory(BaselineDir);
            var png = PngWriter.Encode(img.Pixels, img.Width, img.Height);
            File.WriteAllBytes(Path.Combine(SourceBaselineDir, name), png);
            File.WriteAllBytes(baselinePath, png);
            return;
        }

        File.Exists(baselinePath).ShouldBeTrue($"Baseline '{name}' is missing; generate it with DIR_LIB_UPDATE_BASELINES=1.");
        var baseline = PngReader.Decode(File.ReadAllBytes(baselinePath));
        baseline.Width.ShouldBe(img.Width);
        baseline.Height.ShouldBe(img.Height);
        var maxDiff = 0;
        for (var i = 0; i < baseline.Pixels.Length; i++)
            maxDiff = Math.Max(maxDiff, Math.Abs(img.Pixels[i] - baseline.Pixels[i]));
        if (maxDiff > 2)
        {
            var actualPath = Path.ChangeExtension(baselinePath, ".actual.png");
            PngWriter.Save(actualPath, img.Pixels, img.Width, img.Height);
            Assert.Fail($"Baseline mismatch for '{name}': max diff={maxDiff}. Actual saved to '{actualPath}'.");
        }
    }
}
