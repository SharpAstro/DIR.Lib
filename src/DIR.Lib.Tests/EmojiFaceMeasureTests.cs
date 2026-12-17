using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using DIR.Lib.Layout;
using Shouldly;
using Xunit;

namespace DIR.Lib.Tests;

/// <summary>
/// #424: a widget that sets only <see cref="PixelWidgetBase{TSurface}.EmojiFontPath"/> (no <c>FontFallback</c>) draws a
/// label's emoji in the emoji face, so it has to MEASURE it there too. DejaVu Sans has no U+1F5FC (the Tokyo tower) and
/// Noto-COLRv1 has it, which is what makes the two faces tell apart.
/// </summary>
public class EmojiFaceMeasureTests
{
    private const string Label = "\U0001F5FC Ask";
    private static readonly string TextFont = Path.Combine(AppContext.BaseDirectory, "Fonts", "DejaVuSans.ttf");
    private static readonly string BoldFont = Path.Combine(AppContext.BaseDirectory, "Fonts", "DejaVuSans-Bold.ttf");
    private static readonly string MonoFont = Path.Combine(AppContext.BaseDirectory, "Fonts", "DejaVuSansMono.ttf");
    private static readonly string EmojiFont = Path.Combine(AppContext.BaseDirectory, "Fonts", "Noto-COLRv1.ttf");

    private static UiTheme Theme => new()
    {
        Palette = NotificationsRenderTests.Dark,
        Metrics = new UiMetrics(14f, 6f, 28f, 24f, 28f),
    };

    /// <summary>Real measuring, records every run that reached the surface: text, face, size and the rect it was given.</summary>
    private sealed class RecordingRenderer(uint w, uint h) : RgbaImageRenderer(w, h)
    {
        public List<(string Text, string Font, float Size, RectInt Rect)> Runs { get; } = [];

        /// <summary>When set, every rectangle filled lands here too (a hover underline is one).</summary>
        public List<RectInt>? Fills { get; set; }

        public override void FillRectangle(in RectInt rect, RGBAColor32 fillColor)
        {
            Fills?.Add(rect);
            base.FillRectangle(rect, fillColor);
        }

        public override void DrawText(ReadOnlySpan<char> text, string fontFamily, float fontSize,
            RGBAColor32 fontColor, in RectInt layout, TextAlign horizAlign = TextAlign.Near,
            TextAlign vertAlign = TextAlign.Center)
            => Runs.Add((text.ToString(), fontFamily, fontSize, layout));
    }

    private sealed class Widget(Renderer<RgbaImage> renderer) : PixelWidgetBase<RgbaImage>(renderer)
    {
        public ImmutableArray<ArrangedNode<float>> Arranged { get; private set; }

        public void Render(Node root, RectF32 bounds, float scale)
        {
            BeginFrame();
            Arranged = ArrangeLayout(root, bounds, FontPath, new DesignScale(scale, scale));
            PaintLayout(Arranged, FontPath, new DesignScale(scale, scale));
        }
    }

    private static Widget NewWidget(RecordingRenderer renderer, string? emojiFont = null)
        => new(renderer) { FontPath = TextFont, EmojiFontPath = emojiFont ?? EmojiFont };

    private static float DrawnWidth(RecordingRenderer renderer)
        => renderer.Runs.Sum(r => renderer.MeasureText(r.Text, r.Font, r.Size).Width);

    private static ArrangedNode<float> LabelLeaf(Widget widget, string containing)
        => widget.Arranged.Single(a => a.Node is Node.Leaf { Content: Content.Text t } && t.Value.Contains(containing, StringComparison.Ordinal));

    [Theory]
    [InlineData(1f)]
    [InlineData(1.5f)]
    public void AContentSizedButtonLabelIsAsWideAsTheRunsDrawn(float scale)
    {
        static void Nop() { }
        using var renderer = new RecordingRenderer(400, 100);
        var widget = NewWidget(renderer);
        widget.Render(Builder.Button(Label, ButtonKind.Standard, Nop, Theme, hit: new HitResult.ButtonHit("b")),
            new RectF32(0, 0, 400, 100), scale);

        var leaf = LabelLeaf(widget, "Ask");
        var button = widget.Arranged[0];
        var drawn = DrawnWidth(renderer);

        renderer.Runs.Select(r => r.Font).ShouldContain(EmojiFont);
        leaf.Bounds.Width.ShouldBe(drawn, 1f);
        var last = renderer.Runs[^1];
        (last.Rect.UpperLeft.X + renderer.MeasureText(last.Text, last.Font, last.Size).Width)
            .ShouldBeLessThanOrEqualTo(button.Bounds.X + button.Bounds.Width + 0.5f);
    }

    private static Widget NewMultiFaceWidget(RecordingRenderer renderer)
    {
        var widget = NewWidget(renderer);
        widget.Ui.BoldFontPath = BoldFont;
        widget.Ui.MonoFontPath = MonoFont;
        return widget;
    }

    /// <summary>The text leaf of <paramref name="label"/> in a row, so it takes its own intrinsic width.</summary>
    private static float ArrangedVersusDrawn(string label, Func<Node, Node> style, float scale = 1.5f, string? emojiFont = null)
    {
        using var renderer = new RecordingRenderer(600, 100);
        var widget = NewMultiFaceWidget(renderer);
        if (emojiFont is not null) widget.EmojiFontPath = emojiFont;
        widget.Render(Builder.HStack(style(Builder.Text(label, 14f))), new RectF32(0, 0, 600, 100), scale);
        return LabelLeaf(widget, label.Trim()).Bounds.Width - DrawnWidth(renderer);
    }

    [Theory]
    [InlineData("regular", 1f)]
    [InlineData("bold", 1f)]
    [InlineData("mono", 1f)]
    [InlineData("monobold", 1f)]
    [InlineData("regular", 1.5f)]
    [InlineData("bold", 1.5f)]
    [InlineData("mono", 1.5f)]
    [InlineData("monobold", 1.5f)]
    public void BoldAndMonoRunsMeasureAsDrawn(string kind, float scale)
    {
        Node Style(Node n) => kind switch
        {
            "bold" => n.Bold(),
            "mono" => n.Mono(),
            "monobold" => n.Mono().Bold(),
            _ => n,
        };
        ArrangedVersusDrawn(Label, Style, scale).ShouldBe(0f, 1f);
    }

    [Theory]
    [InlineData("\U0001F5FC")]
    [InlineData("Ask \U0001F5FC")]
    [InlineData("Ask \U0001F5FC now")]
    [InlineData("Ask \U0001F5FC\uFE0F now")]
    [InlineData("\U0001F5FC\u200D\U0001F5FC x")]
    [InlineData("\U0001F5FC\U0001F5FC")]
    public void EmojiAloneAtTheEndInTheMiddleAndWithVariationSelectorMeasuresAsDrawn(string label)
        => ArrangedVersusDrawn(label, n => n).ShouldBe(0f, 1f);

    private static PixelMeasureContext<RgbaImage> Context(Renderer<RgbaImage> renderer, string? emoji, FontFallbackResolver? fallback = null)
        => new(renderer, TextFont, 1f) { EmojiFontPath = emoji, Fallback = fallback };

    [Fact]
    public void NoEmojiANullFaceAndAFaceEqualToTheTextFaceMeasureAsBefore()
    {
        using var renderer = new RecordingRenderer(100, 100);
        renderer.MeasureText("Ask", TextFont, 14f).Width
            .ShouldBe(Context(renderer, EmojiFont).MeasureText("Ask", 14f).Width);
        renderer.MeasureText(Label, TextFont, 14f).Width
            .ShouldBe(Context(renderer, null).MeasureText(Label, 14f).Width);
        renderer.MeasureText(Label, TextFont, 14f).Width
            .ShouldBe(Context(renderer, TextFont).MeasureText(Label, 14f).Width);
        Context(renderer, EmojiFont).MeasureText(Label, 14f).Width
            .ShouldBeGreaterThan(renderer.MeasureText(Label, TextFont, 14f).Width);
    }

    [Fact]
    public void ACoverageSplitByFontFallbackMeasuresAsBefore()
    {
        using var renderer = new RecordingRenderer(100, 100);
        var fallback = FontFallbackResolver.FromRoles(TextFont, null, EmojiFont);
        var expected = fallback.Measure(renderer, Label, 14f).Width;
        Context(renderer, null, fallback).MeasureText(Label, 14f).Width.ShouldBe(expected);
        // The same resolver with the same stated face: the coverage split still comes first.
        Context(renderer, EmojiFont, fallback).MeasureText(Label, 14f).Width.ShouldBe(expected);
    }

    private const string Gothic = "a\U00010300b";

    [Fact]
    public void BothSetAndASupplementaryCharacterThePrimaryCoversMeasureAsDrawn()
    {
        using var renderer = new RecordingRenderer(600, 100);
        var widget = NewWidget(renderer);
        widget.FontFallback = FontFallbackResolver.FromRoles(TextFont, null, EmojiFont);
        widget.Render(Builder.HStack(Builder.Text(Gothic, 14f)), new RectF32(0, 0, 600, 100), 1f);
        LabelLeaf(widget, "a").Bounds.Width.ShouldBe(DrawnWidth(renderer), 1f);
        renderer.Runs.Select(r => r.Font).ShouldContain(EmojiFont);
    }

    [Fact]
    public void AFallbackRoleAloneMeasuresThePrimarysCharacterInThePrimaryAndKeysDifferently()
    {
        using var renderer = new RecordingRenderer(600, 100);
        var fallback = FontFallbackResolver.FromRoles(TextFont, null, EmojiFont);
        var roleOnly = Context(renderer, null, fallback);
        var stated = Context(renderer, EmojiFont, fallback);
        roleOnly.MeasureText(Gothic, 14f).Width.ShouldBe(renderer.MeasureText(Gothic, TextFont, 14f).Width);
        roleOnly.MeasureKey.ShouldNotBe(stated.MeasureKey);
        // And the widget with only the role draws it in the primary, as it measured it.
        var widget = NewWidget(renderer);
        widget.EmojiFontPath = null;
        widget.FontFallback = fallback;
        widget.Render(Builder.HStack(Builder.Text(Gothic, 14f)), new RectF32(0, 0, 600, 100), 1f);
        LabelLeaf(widget, "a").Bounds.Width.ShouldBe(DrawnWidth(renderer), 1f);
        renderer.Runs.Select(r => r.Font).ShouldAllBe(f => f == TextFont);
    }

    [Theory]
    [InlineData(TextTrim.End)]
    [InlineData(TextTrim.Start)]
    [InlineData(TextTrim.Middle)]
    [InlineData(TextTrim.Shrink)]
    public void ARectNarrowerThanTheLabelKeepsTheDrawnRunsInsideIt(TextTrim trim)
    {
        const string longLabel = "\U0001F5FC Ask the tower about everything \U0001F5FC";
        foreach (var width in new[] { 60f, 90f, 130f, 180f })
        {
            using var renderer = new RecordingRenderer(400, 60);
            var widget = NewWidget(renderer);
            widget.Render(Builder.Text(longLabel, 14f, trim: trim).WStarUpToContent().HStar(), new RectF32(0, 0, width, 60), 1f);
            // Shrink stops at its floor (6) and overflows by design, which 113 units of this label do below 120.
            if (trim == TextTrim.Shrink && width < 120f) continue;
            var right = renderer.Runs.Count == 0 ? 0f
                : renderer.Runs.Max(r => r.Rect.UpperLeft.X + renderer.MeasureText(r.Text, r.Font, r.Size).Width);
            right.ShouldBeLessThanOrEqualTo(width + 0.5f, $"{trim} at {width}");
            if (trim != TextTrim.Shrink && width <= 130f)
            {
                renderer.Runs.Select(r => r.Text).ShouldContain(t => t.Contains('\u2026'));
            }
        }
    }

    [Fact]
    public void TheSameStringCutWithAndWithoutTheEmojiFaceGetsEachItsOwnAnswer()
    {
        using var renderer = new RecordingRenderer(100, 100);
        var text = new string("\U0001F5FC\U0001F5FC\U0001F5FC\U0001F5FC abcdefghijkl".AsSpan());
        const float max = 70f;
        var without = TextFit.TrimToWidth(renderer, text, TextFont, null, null, 14f, max, TextTrim.End);
        var with = TextFit.TrimToWidth(renderer, text, TextFont, null, EmojiFont, 14f, max, TextTrim.End);
        var withoutAgain = TextFit.TrimToWidth(renderer, text, TextFont, null, null, 14f, max, TextTrim.End);
        with.ShouldNotBe(without);
        withoutAgain.ShouldBe(without);
        EmojiRuns.Measure(renderer, with, TextFont, EmojiFont, 14f).ShouldBeLessThanOrEqualTo(max);
        renderer.MeasureText(without, TextFont, 14f).Width.ShouldBeLessThanOrEqualTo(max);
    }

    [Fact]
    public void TheUnderlineOfAHoveredHyperlinkIsAsWideAsItsDrawnRuns()
    {
        static void Nop() { }
        using var renderer = new RecordingRenderer(400, 100);
        var fills = new List<RectInt>();
        renderer.Fills = fills;
        var widget = NewWidget(renderer);
        widget.Pointer = (10f, 10f);
        widget.Render(Builder.Hyperlink(Label, Nop, Theme, hit: new HitResult.LinkHit("https://example.org")),
            new RectF32(0, 0, 400, 100), 1f);
        var drawn = DrawnWidth(renderer);
        var rule = fills.Where(f => f.LowerRight.Y - f.UpperLeft.Y <= 2).ToList();
        rule.ShouldNotBeEmpty();
        ((float)(rule[^1].LowerRight.X - rule[^1].UpperLeft.X)).ShouldBe(drawn, 1.5f);
    }

    private sealed class ButtonWidthWidget(Renderer<RgbaImage> renderer) : PixelWidgetBase<RgbaImage>(renderer)
    {
        public float ButtonWidth(string label, float size) => MeasureButtonWidth(label, FontPath, size, 6f);
        public float FitSize(string text, float max) => FitFontSize(text.AsSpan(), 14f, max);
    }

    [Fact]
    public void AButtonWidthAndAFittedSizeCountTheEmojiFace()
    {
        using var renderer = new RecordingRenderer(100, 100);
        var widget = new ButtonWidthWidget(renderer) { FontPath = TextFont, EmojiFontPath = EmojiFont };
        var wide = EmojiRuns.Measure(renderer, Label, TextFont, EmojiFont, 14f);
        widget.ButtonWidth(Label, 14f).ShouldBe(wide + 12f, 0.01f);
        var size = widget.FitSize(Label, wide / 2f);
        size.ShouldBeLessThan(14f);
        EmojiRuns.Measure(renderer, Label, TextFont, EmojiFont, size).ShouldBeLessThanOrEqualTo(wide / 2f + 0.5f);
    }

    [Fact]
    public void ATabTitleWithAnEmojiIsCutInsideItsTab()
    {
        using var renderer = new RecordingRenderer(600, 60);
        var bar = new TabBar<RgbaImage>(renderer) { FontPath = TextFont, EmojiFontPath = EmojiFont };
        bar.Render(new RectF32(0, 0, 600, 40), ["\U0001F5FC Ask the tower about everything today", "Home"], 0);
        renderer.Runs.ShouldContain(r => r.Font == EmojiFont);
        renderer.Runs.Max(r => r.Rect.UpperLeft.X + renderer.MeasureText(r.Text, r.Font, r.Size).Width)
            .ShouldBeLessThanOrEqualTo(600f);
    }

    private sealed class CountingRenderer(uint w, uint h) : RgbaImageRenderer(w, h)
    {
        public override (float Width, float Height) MeasureText(ReadOnlySpan<char> text, string fontFamily, float fontSize)
            => (text.Length * fontSize * 0.5f, fontSize);
    }

    [Fact]
    public void MeasuringAnEmojiLabelRepeatedlyAllocatesNothing()
    {
        using var renderer = new CountingRenderer(10, 10);
        var ctx = Context(renderer, EmojiFont);
        var sink = 0f;
        for (var i = 0; i < 8; i++) sink += ctx.MeasureText(Label, 14f).Width;
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 1000; i++) sink += ctx.MeasureText(Label, 14f).Width;
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        allocated.ShouldBe(0L);
        sink.ShouldBeGreaterThan(0f);
    }

    /// <summary>
    /// A text editor and a text input draw and wrap in the text face alone, so the declared emoji face must not change the
    /// box they are sized to: with it set the box is as tall (and as wide) as without, i.e. no empty line the paint never fills.
    /// </summary>
    [Theory]
    [InlineData(1f)]
    [InlineData(1.5f)]
    public void AnEditorAndAnInputAreSizedForTheLinesTheyPaintWhateverTheEmojiFace(float scale)
    {
        var text = string.Concat(Enumerable.Repeat("\U0001F5FC ask ", 12));
        (float EditorHeight, float EditorWidth, float InputWidth) Size(string? emoji)
        {
            using var renderer = new RecordingRenderer(600, 400);
            var widget = new Widget(renderer) { FontPath = TextFont, EmojiFontPath = emoji };
            var state = new TextEditorState { Text = text };
            var input = new TextInputState { Text = text };
            var root = Builder.VStack(
                Builder.TextEditor(state, 14f).WFixed(240f),
                Builder.TextInput(input, 14f, widthSample: text));
            widget.Render(root, new RectF32(0, 0, 600, 400), scale);
            var editor = widget.Arranged.Single(a => a.Node is Node.Leaf { Content: Content.TextEditor }).Bounds;
            var field = widget.Arranged.Single(a => a.Node is Node.Leaf { Content: Content.TextInput }).Bounds;
            return (editor.Height, editor.Width, field.Width);
        }

        Size(EmojiFont).ShouldBe(Size(null));
    }
}
