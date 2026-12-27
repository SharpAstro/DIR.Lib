using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using DIR.Lib;
using DIR.Lib.Layout;
using DIR.Lib.Notifications;
using Shouldly;
using Xunit;

namespace DIR.Lib.Tests;

/// <summary>
/// The views that break text at white space, given Chinese and Japanese: the tooltip's paragraph, the Markdown paragraph and
/// the capped words of notifications and confirm strips. Every width of a sweep, on a pixel and a cell surface, with stubs
/// where a character is one em (cells: two for these scripts), so no machine needs a face for them.
/// </summary>
public class UnspacedWrapTests
{
    private const string Closing = "，。）！？」、ーっ：；", Opening = "（「";

    private const string Sentence = "请检查一下今天早上合并队列里失败的那几个拉取请求，看看是不是同一个原因造成的（如果是的话，就把修复放在一个分支里）。";

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NoLineBeginsOrEndsWithAStraightQuote(bool cells)
    {
        const string text = "他说\"你好\"。然后就把修复放在\"同一个分支\"里，再看看\"合并队列\"。";
        var tree = Builder.Markdown(text);

        foreach (var width in Widths(cells))
        {
            var lines = Lines(Arrange(tree, cells, width));

            string.Concat(lines).TrimEnd().ShouldBe(text, $"at {width}");
            LinesAreWellFormed(lines, $"at {width}");
            // No break is allowed on either side of a quote, so no line begins or ends with one.
            lines.ShouldAllBe(line => !line.StartsWith('"') && !line.TrimEnd().EndsWith('"'), $"at {width}");
        }
    }

    // ---- copying what wrapped, drawn by a fallback face ----

    // No fixture face holds Chinese, so the "sentence" is of the circled ideographs and part marks Noto's emoji face has and
    // DejaVu lacks: characters of the same ranges, cut into the same pieces. The stub draws a face's missing glyph narrow, so
    // measuring a run in the primary alone would put the glyphs apart, as tofu widths did with a real Chinese font.
    private const string Primary = "DejaVuSans.ttf", Fallback = "NotoColorEmoji.ttf";

    private static string FontFile(string name) => Path.Combine(AppContext.BaseDirectory, "Fonts", name);

    private sealed class ByFaceRenderer() : RgbaImageRenderer(400, 400)
    {
        public override (float Width, float Height) MeasureText(ReadOnlySpan<char> text, string fontFamily, float fontSize)
        {
            var width = 0f;
            foreach (var rune in text.EnumerateRunes())
            {
                var missing = rune.Value >= 0x2E80 && fontFamily == FontFile(Primary);
                width += (missing ? 0.25f : 1f) * fontSize;
            }
            return (width, fontSize);
        }

        public override void DrawText(ReadOnlySpan<char> text, string fontFamily, float fontSize, RGBAColor32 fontColor,
            in RectInt layout, TextAlign horizAlign = TextAlign.Near, TextAlign vertAlign = TextAlign.Center)
        {
        }
    }

    private sealed class SelectingHost(Renderer<RgbaImage> renderer) : PixelWidgetBase<RgbaImage>(renderer)
    {
        public void Render(Node page, float width)
        {
            BeginFrame();
            RenderLayout(WithSelection(page), new RectF32(0f, 0f, width, 400f), fontPath: FontFile(Primary), scale: DesignScale.One);
        }
    }

    [Fact]
    public void AWrappedSentenceDrawnByAFallbackFaceCopiesAsItsSource()
    {
        const string sentence = "㊗㊙㊗㊙㊗㊙㊗㊙㊗㊙㊗㊙㊗㊙㊗㊙㊗㊙㊗㊙㊗㊙㊗㊙";
        var resolver = new FontFallbackResolver(FontFile(Primary), [FontFile(Fallback)]);
        resolver.PrimaryCoversAll(sentence).ShouldBeFalse("the fallback draws it");
        using var renderer = new ByFaceRenderer();
        var host = new SelectingHost(renderer) { FontFallback = resolver };
        // A link is the Markdown text the painter registers as selectable.
        var page = Builder.Markdown($"[{sentence}](https://x.test/q)", new MarkdownStyle { OnLink = _ => { } });

        host.Render(page, 150f);
        var regions = host.SelectableTextRegions.ToArray();
        regions.Length.ShouldBeGreaterThan(2, "one region a piece");
        regions.Select(r => r.Y).Distinct().Count().ShouldBeGreaterThan(1, "and wrapped");

        string Drag(float fromX, float fromY, float toX, float toY)
        {
            host.Selection.HandleInput(new InputEvent.MouseDown(fromX, fromY), (_, _) => true).ShouldBeTrue();
            host.Selection.HandleInput(new InputEvent.MouseMove(toX, toY, MouseButton.Left), (_, _) => true);
            host.Selection.HandleInput(new InputEvent.MouseUp(toX, toY, MouseButton.Left), (_, _) => true);
            return host.Selection.Text!.Replace("\n", "");
        }

        var first = regions[0];
        var last = regions[^1];
        var middle = first.Y + first.Height / 2f;
        Drag(first.X + 0.5f, middle, 390f, 390f).ShouldBe(sentence, "no space where two pieces meet");

        // From two characters in, to two characters into the last piece.
        var size = first.FontSize;
        Drag(first.X + 2f * size, middle, last.X + 2f * size, last.Y + last.Height / 2f)
            // The last region of a paragraph carries the space Markdown ends it with.
            .ShouldBe(sentence[2..(sentence.Length - last.Text.TrimEnd().Length + 2)], "a drag lands on the glyphs as they are drawn");
    }

    private sealed class PixelCtx : IMeasureContext<float>
    {
        public Size<float> MeasureText(ReadOnlySpan<char> text, float fontSize) => new(text.Length * fontSize, fontSize * 1.3f);
        public float ToSurface(float designUnits) => designUnits;
    }

    private sealed class CellCtx : IMeasureContext<int>
    {
        public bool IsCellGrid => true;

        public Size<int> MeasureText(ReadOnlySpan<char> text, float fontSize)
        {
            var cells = 0;
            Span<char> units = stackalloc char[2];
            foreach (var rune in text.EnumerateRunes())
            {
                var length = rune.EncodeToUtf16(units);
                cells += UnspacedText.In(units[..length]) ? 2 : 1;
            }
            return new(cells, 1);
        }

        public int ToSurface(float designUnits) => (int)MathF.Round(designUnits / 8f);
        public int ToSurfaceX(float designUnits) => (int)MathF.Round(designUnits / 8f);
        public int ToSurfaceY(float designUnits) => (int)MathF.Round(designUnits / 16f);
    }

    /// <summary>One arranged node as a rect of floats, whichever surface arranged it.</summary>
    private readonly record struct Placed(Node Node, int Depth, float X, float Y, float Right)
    {
        public string? Text => Node is Node.Leaf { Content: Content.Text text } ? text.Value : null;
    }

    private static List<Placed> Arrange(Node tree, bool cells, float width)
        => cells
            ? [.. Engine.Arrange(tree, new Rect<int>(0, 0, (int)width, 2000), new CellCtx())
                .Select(a => new Placed(a.Node, a.Depth, a.Bounds.X, a.Bounds.Y, a.Bounds.X + a.Bounds.Width))]
            : [.. Engine.Arrange(tree, new Rect<float>(0, 0, width, 8000), new PixelCtx())
                .Select(a => new Placed(a.Node, a.Depth, a.Bounds.X, a.Bounds.Y, a.Bounds.X + a.Bounds.Width))];

    // The text of each line: the text leaves by their top, then from left to right.
    private static List<string> Lines(IEnumerable<Placed> placed)
        => [.. placed.Where(p => !string.IsNullOrEmpty(p.Text))
            .GroupBy(p => MathF.Round(p.Y))
            .OrderBy(g => g.Key)
            .Select(g => string.Concat(g.OrderBy(p => p.X).Select(p => p.Text)))];

    private static string NoSpaces(string text) => text.Replace(" ", "");

    private static void LinesAreWellFormed(List<string> lines, string at)
    {
        foreach (var line in lines)
        {
            Closing.Contains(line.TrimStart()[0]).ShouldBeFalse($"a line begins with a closing mark {at}: {line}");
            Opening.Contains(line.TrimEnd()[^1]).ShouldBeFalse($"a line ends with an opening mark {at}: {line}");
        }
    }

    // Widths from just above the widest unit that may not be parted (four characters and a mark) to a comfortable column.
    private static IEnumerable<float> Widths(bool cells, float fontSize = 13f)
    {
        var (from, to, step) = cells ? (16f, 70f, 1f) : (fontSize * 8f, fontSize * 36f, fontSize / 3f);
        for (var width = from; width <= to; width += step)
        {
            yield return width;
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AMarkdownParagraphWrapsWithCodeBoldAndALinkInIt(bool cells)
    {
        var source = "修复在 `a.cs`，分支（**今天早上**）。详见[合并队列的说明](https://x.test/q)：" + Sentence;
        var expected = NoSpaces("修复在a.cs，分支（今天早上）。详见合并队列的说明：" + Sentence);
        var tree = Builder.Markdown(source, new MarkdownStyle { OnLink = _ => { } });

        foreach (var width in Widths(cells))
        {
            var placed = Arrange(tree, cells, width);
            var lines = Lines(placed);

            NoSpaces(string.Concat(lines)).ShouldBe(expected, $"at {width}");
            LinesAreWellFormed(lines, $"at {width}");
            lines.Count.ShouldBeGreaterThan(1, $"at {width}");
            placed.Where(p => p.Text is not null).ShouldAllBe(p => p.X >= 0 && p.Right <= width + 0.01f, $"at {width}");

            var link = placed.Where(p => p.Node.Hit is HitResult.LinkHit).ToList();
            string.Concat(link.Select(p => p.Text)).ShouldBe("合并队列的说明", $"at {width}");
            link.Count.ShouldBeGreaterThan(1, "the link's words are in pieces");
            link.ShouldAllBe(p => ((HitResult.LinkHit)p.Node.Hit!).Url == "https://x.test/q" && p.Node.Cursor == CursorKind.Pointer);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AMarkdownListWraps(bool cells)
    {
        var items = new[] { "检查合并队列里失败的请求，看看原因。", "把修复放在一个分支里（如果是同一个原因的话）。", "コンピューターで「テストして」ください。" };
        var tree = Builder.Markdown(string.Concat(items.Select(i => "- " + i + "\n")));

        foreach (var width in Widths(cells))
        {
            var placed = Arrange(tree, cells, width);
            var lines = Lines(placed.Where(p => p.Text != "•"));

            NoSpaces(string.Concat(lines)).ShouldBe(string.Concat(items), $"at {width}");
            LinesAreWellFormed(lines, $"at {width}");
            // Wider than the longest item, each is one line.
            if (width < items.Max(i => i.Length) * (cells ? 2f : 13f))
            {
                lines.Count.ShouldBeGreaterThan(items.Length, $"at {width}");
            }
            placed.Where(p => p.Text is not null).ShouldAllBe(p => p.Right <= width + 0.01f, $"at {width}");
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ATooltipsLinesFitItsBox(bool cells)
    {
        var text = Sentence + "版本2.2.1）。见src/ui/Font.cs。";
        var style = new TooltipStyle(
            Background: new RGBAColor32(0x20, 0x20, 0x20, 0xff),
            Text: new RGBAColor32(0xee, 0xee, 0xee, 0xff),
            Border: new RGBAColor32(0x80, 0x80, 0x80, 0xff),
            FontSize: 13f);
        var tree = Builder.Tooltip(new TooltipRequest(text, new RectF32(2f, 2f, 4f, 2f)), style);

        foreach (var width in Widths(cells))
        {
            var placed = Arrange(tree, cells, width);
            var box = placed.First(p => p.Depth == 1);
            var lines = Lines(placed);

            NoSpaces(string.Concat(lines)).ShouldBe(NoSpaces(text), $"at {width}");
            LinesAreWellFormed(lines, $"at {width}");
            lines.Count.ShouldBeGreaterThan(1, $"at {width}");
            box.Right.ShouldBeLessThanOrEqualTo(width + 0.01f, $"at {width}");
            placed.Where(p => p.Text is not null).ShouldAllBe(p => p.X >= box.X && p.Right <= box.Right + 0.01f, $"at {width}");
        }
    }

    private static readonly NotificationsColors Colors = new()
    {
        Page = new(0x10, 0x10, 0x14, 0xff),
        Surface = new(0x20, 0x20, 0x28, 0xff),
        Card = new(0x30, 0x30, 0x3a, 0xff),
        Text = new(0xee, 0xee, 0xee, 0xff),
        Dim = new(0x90, 0x90, 0x98, 0xff),
        Separator = new(0x50, 0x50, 0x58, 0xff),
        Accent = new(0xff, 0x5e, 0x00, 0xff),
        Info = new(0x10, 0x80, 0xff, 0xff),
        Warn = new(0xff, 0xb0, 0x20, 0xff),
        Error = new(0xff, 0x30, 0x30, 0xff),
        Success = new(0x20, 0xc0, 0x60, 0xff),
        Track = new(0x40, 0x40, 0x48, 0xff),
    };

    private static readonly UiTheme Theme = new()
    {
        Palette = new UiPalette
        {
            ContentBg = new(0x10, 0x13, 0x18, 0xff), PanelBg = new(0x17, 0x1b, 0x22, 0xff), HeaderBg = new(0x1e, 0x23, 0x2c, 0xff),
            Separator = new(0x2a, 0x30, 0x39, 0xff), SeparatorStrong = new(0x3c, 0x44, 0x4f, 0xff), BodyText = new(0xe2, 0xe6, 0xec, 0xff),
            DimText = new(0x8b, 0x93, 0x9f, 0xff), Accent = new(0xff, 0x5e, 0x00, 0xff), Selection = new(0x30, 0x28, 0x20, 0xff),
            Info = new(0x5a, 0xa0, 0xff, 0xff), Warn = new(0xcc, 0xac, 0x18, 0xff), Error = new(0xff, 0x7a, 0x70, 0xff),
        },
        Metrics = new UiMetrics(14f, 6f, 30f, 24f, 28f),
    };

    // The leaves under the wrap that carries the whole text as its tooltip.
    private static (Placed Wrap, List<Placed> Leaves) WrappedText(List<Placed> placed, string text)
    {
        var at = placed.FindIndex(p => p.Node is Node.Wrap && p.Node.Tooltip == text);
        at.ShouldBeGreaterThanOrEqualTo(0, "the wrapped text is there");
        var wrap = placed[at];
        return (wrap, [.. placed.Skip(at + 1).TakeWhile(p => p.Depth > wrap.Depth)]);
    }

    private static Node Toast(string text, int maxTextLines, bool cells)
    {
        var feed = new NotificationFeed();
        feed.Post(new Notification { Title = "s", Text = text, Severity = NotificationSeverity.Warn, Kind = NotificationKind.Staying },
            new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero));
        // A cell surface takes its column width in design units, eight to a cell.
        var style = new NotificationsStyle { MaxTextLines = maxTextLines, BarWidth = cells ? 320f : 340f };
        return NotificationsLayout.BuildList(feed, new NotificationsState(), Colors, style);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ANotificationsTextWraps(bool cells)
    {
        var tree = Toast(Sentence, 100, cells);

        foreach (var width in cells ? Enumerable.Range(30, 40).Select(w => (float)w) : Enumerable.Range(0, 60).Select(i => 200f + i * 5f))
        {
            var (wrap, leaves) = WrappedText(Arrange(tree, cells, width), Sentence);
            var lines = Lines(leaves);

            string.Concat(lines).ShouldBe(Sentence, $"at {width}");
            LinesAreWellFormed(lines, $"at {width}");
            lines.Count.ShouldBeGreaterThan(1, $"at {width}");
            leaves.ShouldAllBe(p => p.X >= wrap.X && p.Right <= wrap.Right + 0.01f, $"at {width}");
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ACappedTextStillEndsInAnEllipsisWithTheWholeAsItsTooltip(bool cells)
    {
        var text = Sentence + Sentence;
        var (_, leaves) = WrappedText(Arrange(Toast(text, 2, cells), cells, cells ? 40f : 300f), text);
        var lines = Lines(leaves);

        lines.Count.ShouldBe(2);
        lines[^1].ShouldEndWith("…");
        text.ShouldStartWith(string.Concat(lines).TrimEnd('…'));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AConfirmQuestionWrapsInItsNarrowForm(bool cells)
    {
        const string question = "分支里还有没有合并的修复，（今天早上的那几个请求）现在就删除它吗？";
        var state = new ConfirmState();
        state.Ask();
        // Narrower than the whole question on one line beside its buttons, so always the narrow form. A strip's width is in
        // design units, eight to a cell.
        var (from, to) = cells ? (30f, 60f) : (240f, 420f);
        var whole = 0;
        for (var width = from; width <= to; width += cells ? 1f : 4f)
        {
            var tree = Builder.HStack(Builder.ConfirmStrip(state, Theme, open => Builder.Button("删除", ButtonKind.Destructive, open, Theme),
                question, "删除", () => { }, Consequence.Destroys, cells ? width * 8f : width), Builder.Spacer().WStar());
            var (wrap, leaves) = WrappedText(Arrange(tree, cells, width), question);
            var lines = Lines(leaves);
            var at = $"at {width}: {string.Join(" | ", lines)}";

            // The narrow question takes three lines at most, and past them ends in an ellipsis; its tooltip is the whole.
            if (lines[^1].EndsWith('…'))
            {
                lines.Count.ShouldBe(3, at);
                question.ShouldStartWith(string.Concat(lines).TrimEnd('…'), customMessage: at);
            }
            else
            {
                string.Concat(lines).ShouldBe(question, at);
                whole++;
            }

            LinesAreWellFormed(lines, at);
            lines.Count.ShouldBeGreaterThan(1, at);
            leaves.ShouldAllBe(p => p.X >= wrap.X && p.Right <= Math.Min(wrap.Right, width) + 0.01f, at);
        }

        whole.ShouldBeGreaterThan(0, "the wider strips show the whole question");
    }

    // ---- text without such characters ----

    private static List<string> Leaves(Node tree)
        => [.. Arrange(tree, cells: false, 2000f).Where(p => p.Text is not null).Select(p => p.Text!)];

    private static readonly TooltipStyle PlainTooltip = new(
        Background: new RGBAColor32(0x20, 0x20, 0x20, 0xff),
        Text: new RGBAColor32(0xee, 0xee, 0xee, 0xff),
        Border: new RGBAColor32(0x80, 0x80, 0x80, 0xff),
        FontSize: 13f);

    private static List<string> TooltipLeaves(string text)
        => Leaves(Builder.Tooltip(new TooltipRequest(text, new RectF32(2f, 2f, 4f, 2f)), PlainTooltip));

    private static List<string> NotificationLeaves(string text)
        => [.. WrappedText(Arrange(Toast(text, 100, cells: false), cells: false, 2000f), text).Leaves
            .Where(p => p.Text is not null).Select(p => p.Text!)];

    [Fact]
    public void EnglishWithAStyledWordAndItsCommaIsAsBefore()
    {
        const string text = "see **this**, then go";

        Leaves(Builder.Markdown(text)).ShouldBe(["see ", "this", ", ", "then ", "go "]);
        TooltipLeaves("see this, then go").ShouldBe(["see ", "this, ", "then ", "go"]);
        NotificationLeaves("see this, then go").ShouldBe(["see ", "this, ", "then ", "go"]);
    }

    [Fact]
    public void KoreanIsAsBefore()
    {
        const string text = "확인했습니다 다시 시도하세요";

        Leaves(Builder.Markdown(text)).ShouldBe(["확인했습니다 ", "다시 ", "시도하세요 "]);
        TooltipLeaves(text).ShouldBe(["확인했습니다 ", "다시 ", "시도하세요"]);
        NotificationLeaves(text).ShouldBe(["확인했습니다 ", "다시 ", "시도하세요"]);
    }

    [Fact]
    public void ALongPathIsAsBefore()
    {
        const string path = "src/DIR.Lib/Layout/Builder.cs";

        Leaves(Builder.Markdown(path)).ShouldBe([path + " "]);
        TooltipLeaves(path).ShouldBe(["src/", "DIR.", "Lib/", "Layout/", "Builder.", "cs"]);
        NotificationLeaves(path).ShouldBe(["src/", "DIR.", "Lib/", "Layout/", "Builder.", "cs"]);
    }

    [Fact]
    public void AnEmojiLineIsAsBefore()
    {
        const string text = "done 👍🏽 ✓ ok";

        Leaves(Builder.Markdown(text)).ShouldBe(["done ", "👍🏽 ", "✓ ", "ok "]);
        TooltipLeaves(text).ShouldBe(["done ", "👍🏽 ", "✓ ", "ok"]);
        NotificationLeaves(text).ShouldBe(["done ", "👍🏽 ", "✓ ", "ok"]);
    }
}
