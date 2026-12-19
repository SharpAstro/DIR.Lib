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
/// DIR.Lib#440 (pilot PIL1966 R1.2): a bold or mono run is measured, fitted, drawn and underlined through the resolver for
/// its own face (<c>FontFallbackResolver.ForFace</c>), so a symbol that face lacks is drawn from the face that has it.
/// <para>U+23F8 (pause) was chosen because DejaVu Sans Bold has no glyph for it and the regular DejaVu Sans does not
/// cover it either, while NotoColorEmoji does, so the run's own face, the regular face and the emoji face all tell apart.
/// U+01C4 (a Latin digraph) is covered by DejaVu Sans and not by DejaVu Sans Mono, so a mono run must reach the regular
/// face for it.</para>
/// </summary>
public class FaceRunFallbackTests
{
    private const string Pause = "\u23F8 Pause";
    private static readonly string Fonts = Path.Combine(AppContext.BaseDirectory, "Fonts");
    private static readonly string Regular = Path.Combine(Fonts, "DejaVuSans.ttf");
    private static readonly string Bold = Path.Combine(Fonts, "DejaVuSans-Bold.ttf");
    private static readonly string Mono = Path.Combine(Fonts, "DejaVuSansMono.ttf");
    // No mono-bold fixture exists, so the bold DejaVu stands in: what matters is that the face differs from Mono, so a
    // mono-bold run that wrongly took the mono face (or the regular one) is told apart.
    private static readonly string MonoBold = Bold;
    private static readonly string Emoji = Path.Combine(Fonts, "NotoColorEmoji.ttf");

    private static UiTheme Theme => new()
    {
        Palette = NotificationsRenderTests.Dark,
        Metrics = new UiMetrics(14f, 6f, 28f, 24f, 28f),
    };

    private sealed class RecordingRenderer(uint w, uint h) : RgbaImageRenderer(w, h)
    {
        public List<(string Text, string Font, float Size, RectInt Rect)> Runs { get; } = [];
        public List<RectInt> Fills { get; } = [];

        public override void FillRectangle(in RectInt rect, RGBAColor32 fillColor)
        {
            Fills.Add(rect);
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

        public void Place(string text, string fontPath)
            => DrawText(text.AsSpan(), fontPath, 0f, 0f, 400f, 40f, 14f, default);
    }

    private static Widget NewWidget(RecordingRenderer renderer)
    {
        var widget = new Widget(renderer)
        {
            FontPath = Regular,
            FontFallback = FontFallbackResolver.FromRoles(Regular, emojiFontPath: Emoji),
        };
        widget.Ui.BoldFontPath = Bold;
        widget.Ui.MonoFontPath = Mono;
        widget.Ui.MonoBoldFontPath = MonoBold;
        return widget;
    }

    private static Node Style(Node n, string kind) => kind switch
    {
        "bold" => n.Bold(),
        "mono" => n.Mono(),
        "monobold" => n.Mono().Bold(),
        _ => n,
    };

    private static string FaceOf(string kind) => kind switch
    {
        "bold" => Bold,
        "mono" => Mono,
        "monobold" => MonoBold,
        _ => Regular,
    };

    private static float DrawnWidth(RecordingRenderer renderer)
        => renderer.Runs.Sum(r => renderer.MeasureText(r.Text, r.Font, r.Size).Width);

    private static ArrangedNode<float> Leaf(Widget widget, string containing)
        => widget.Arranged.Single(a => a.Node is Node.Leaf { Content: Content.Text t } && t.Value.Contains(containing, StringComparison.Ordinal));

    [Theory]
    [InlineData("regular", 1f)]
    [InlineData("bold", 1f)]
    [InlineData("mono", 1f)]
    [InlineData("monobold", 1f)]
    [InlineData("regular", 1.5f)]
    [InlineData("bold", 1.5f)]
    [InlineData("mono", 1.5f)]
    [InlineData("monobold", 1.5f)]
    public void ASymbolTheFaceLacksIsDrawnInTheFaceThatHasItAndMeasuredThere(string kind, float scale)
    {
        using var renderer = new RecordingRenderer(600, 100);
        var widget = NewWidget(renderer);
        widget.Render(Builder.HStack(Style(Builder.Text(Pause, 14f), kind)), new RectF32(0, 0, 600, 100), scale);

        renderer.Runs.Single(r => r.Text.Contains('\u23F8')).Font.ShouldBe(Emoji);
        renderer.Runs.Single(r => r.Text.Contains("Pause", StringComparison.Ordinal)).Font.ShouldBe(FaceOf(kind));
        Leaf(widget, "Pause").Bounds.Width.ShouldBe(DrawnWidth(renderer), 1f);
    }

    [Fact]
    public void AMonoRunHoldingAGlyphOnlyTheRegularFaceCoversIsDrawnInTheRegularFace()
    {
        using var renderer = new RecordingRenderer(600, 100);
        var widget = NewWidget(renderer);
        widget.Render(Builder.HStack(Builder.Text("a\u01C4b", 14f).Mono()), new RectF32(0, 0, 600, 100), 1f);

        renderer.Runs.Single(r => r.Text.Contains('\u01C4')).Font.ShouldBe(Regular);
        renderer.Runs.Where(r => !r.Text.Contains('\u01C4')).ShouldAllBe(r => r.Font == Mono);
    }

    [Fact]
    public void ARunCutByEndTrimInANarrowRectKeepsItsDrawnRunsInsideTheRect()
    {
        using var renderer = new RecordingRenderer(200, 100);
        var widget = NewWidget(renderer);
        const float room = 60f;
        var run = Builder.Text("\u23F8 Pause the whole sequence now", 14f).Bold().WFixed(room);
        widget.Render(Builder.HStack(run), new RectF32(0, 0, 200, 100), 1f);

        renderer.Runs.ShouldNotBeEmpty();
        // On main the pause is drawn as nothing (the bold face lacks it); here it comes from the emoji face.
        renderer.Runs.Any(r => r.Text.Contains('\u23F8') && r.Font == Emoji).ShouldBeTrue();
        renderer.Runs.Where(r => !r.Text.Contains('\u23F8')).ShouldAllBe(r => r.Font == Bold);
        var left = renderer.Runs.Min(r => r.Rect.UpperLeft.X);
        var right = renderer.Runs.Max(r => r.Rect.UpperLeft.X + renderer.MeasureText(r.Text, r.Font, r.Size).Width);
        (right - left).ShouldBeLessThanOrEqualTo(room + 0.5f);
        renderer.Runs.Select(r => r.Text).Any(t => t.Contains('\u2026')).ShouldBeTrue();
    }

    [Fact]
    public void TheUnderlineOfAHoveredBoldLinkIsAsWideAsItsDrawnRuns()
    {
        using var renderer = new RecordingRenderer(400, 100);
        var widget = NewWidget(renderer);
        widget.Pointer = (10f, 10f);
        widget.Render(Builder.HStack(Builder.Text(Pause, 14f).Bold().UnderlineOnHover()
                .Clickable(new HitResult.LinkHit("https://example.org"), _ => { })),
            new RectF32(0, 0, 400, 100), 1f);

        var rule = renderer.Fills.Where(f => f.LowerRight.Y - f.UpperLeft.Y <= 2).ToList();
        rule.ShouldNotBeEmpty();
        ((float)(rule[^1].LowerRight.X - rule[^1].UpperLeft.X)).ShouldBe(DrawnWidth(renderer), 1.5f);
    }

    [Fact]
    public void AHandPlacedRunInTheBoldFaceKeepsTheBoldFaceForTheRestOfTheRun()
    {
        using var renderer = new RecordingRenderer(400, 100);
        var widget = NewWidget(renderer);
        widget.Place(Pause, Bold);

        renderer.Runs.Single(r => r.Text.Contains('\u23F8')).Font.ShouldBe(Emoji);
        renderer.Runs.Single(r => r.Text.Contains("Pause", StringComparison.Ordinal)).Font.ShouldBe(Bold);
    }

    private sealed class FitWidget(Renderer<RgbaImage> renderer) : PixelWidgetBase<RgbaImage>(renderer)
    {
        public float Fit(string text, string fontPath, float max) => FitFontSize(text.AsSpan(), fontPath, 14f, max);
    }

    [Fact]
    public void AHandPlacedFitAndTextFitMeasureKeepTheBoldFaceAsThePrimary()
    {
        using var renderer = new RecordingRenderer(400, 100);
        var widget = new FitWidget(renderer)
        {
            FontPath = Regular,
            FontFallback = FontFallbackResolver.FromRoles(Regular, emojiFontPath: Emoji),
        };

        var bold = TextFit.Measure(renderer, Pause, Bold, widget.FontFallback, null, 14f);
        var regular = TextFit.Measure(renderer, Pause, Regular, widget.FontFallback, null, 14f);
        bold.ShouldBeGreaterThan(regular, "the letters are measured in the bold face, which is wider");

        var drawn = new Widget(renderer) { FontPath = Regular, FontFallback = widget.FontFallback };
        drawn.Place(Pause, Bold);
        bold.ShouldBe(DrawnWidth(renderer), 0.5f);

        var max = bold / 2f;
        var size = widget.Fit(Pause, Bold, max);
        size.ShouldBeLessThan(14f);
        TextFit.Measure(renderer, Pause, Bold, widget.FontFallback, null, size).ShouldBeLessThanOrEqualTo(max + 0.5f);
    }
}
