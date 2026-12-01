using System;
using DIR.Lib;
using Shouldly;

namespace DIR.Lib.Tests;

/// <summary>
/// The pixel painter fitting a text run to the rect the engine arranged for it, per the run's own
/// <see cref="Layout.Content.Text.Trim"/>.
///
/// <para>What these pin is the failure this closes: <c>DrawText</c> starts at its rect's edge and keeps
/// going, so before the painter fitted anything, a run wider than its rect drew straight over its
/// neighbour — and only at the surface sizes where it happened not to fit, which is the worst way to find
/// out. The engine already owned the rect; the run already declared which half of itself mattered; the
/// painter was the piece not honouring either.</para>
///
/// <para>Widths come from a stub oracle (half the font size per character) rather than a real face, so every
/// expectation here is arithmetic rather than a baseline that shifts with a font update.</para>
/// </summary>
public class LayoutTextFitTests
{
    private const string Font = "stub.ttf";

    /// <summary>Half the font size per char, and records what was finally drawn — so a test asserts on the
    /// string and size that reached the surface, not on an intermediate.</summary>
    private sealed class FitRenderer(uint w, uint h) : RgbaImageRenderer(w, h)
    {
        public List<(string Text, float FontSize)> Runs { get; } = [];

        public override (float Width, float Height) MeasureText(ReadOnlySpan<char> text, string fontFamily, float fontSize)
            => (text.Length * fontSize * 0.5f, fontSize);

        public override void DrawText(ReadOnlySpan<char> text, string fontFamily, float fontSize,
            RGBAColor32 fontColor, in RectInt layout, TextAlign horizAlign = TextAlign.Near,
            TextAlign vertAlign = TextAlign.Center)
            => Runs.Add((text.ToString(), fontSize));
    }

    private sealed class Widget(Renderer<RgbaImage> renderer) : PixelWidgetBase<RgbaImage>(renderer)
    {
        public void Render(Layout.Node root, RectF32 bounds)
        {
            BeginFrame();
            RenderLayout(root, bounds, Font, scale: DesignScale.One);
        }

        public new float FitFontSize(ReadOnlySpan<char> text, float preferred, float maxWidth,
            float minFontSize = TextFit.DefaultMinFontSize)
            => base.FitFontSize(text, Font, preferred, maxWidth, minFontSize);
    }

    private static (string Text, float FontSize) Paint(string text, float fontSize, float width, TextTrim trim)
    {
        using var renderer = new FitRenderer(400, 40);
        new Widget(renderer).Render(
            Layout.Builder.Text(text, fontSize, trim: trim).WStarUpToContent().HStar(), new RectF32(0, 0, width, 40));
        return renderer.Runs.ShouldHaveSingleItem();
    }

    // "abcdefghij" at 10f measures 10 * 10 * 0.5 = 50; a 30-wide rect fits six characters.

    /// <summary>The label as a content-capped Star beside a fixed block and a plain Star (the hint that
    /// gives way), painted into a row <paramref name="width"/> wide.</summary>
    private static (string Text, float FontSize) PaintStarUpToContent(float width, TextTrim trim)
    {
        using var renderer = new FitRenderer(400, 40);
        new Widget(renderer).Render(
            Layout.Builder.HStack(
                Layout.Builder.Text("abcdefghij", 10f, trim: trim).WStarUpToContent(min: 5f).HStar(),
                Layout.Builder.Spacer().WFixed(20f),
                Layout.Builder.Spacer().WStar()),
            new RectF32(0, 0, width, 40));
        return renderer.Runs.ShouldHaveSingleItem();
    }

    [Fact]
    public void AContentCappedStarWithRoom_IsDrawnWhole()
    {
        // 80 wide: a plain Star label would get (80 - 20) / 2 = 30 and be trimmed to "abcde…" with the hint
        // still holding 30 of empty row. Capped at its content it gets its full 50.
        PaintStarUpToContent(80f, TextTrim.End).ShouldBe(("abcdefghij", 10f));
    }

    [Fact]
    public void AContentCappedStarInAShortRow_TrimsThroughItsOwnTextTrim()
    {
        // 50 wide: 20 fixed leaves 30, all of it the label's, so it trims exactly like a 30-wide rect.
        PaintStarUpToContent(50f, TextTrim.End).ShouldBe(("abcde…", 10f));
        var (text, fontSize) = PaintStarUpToContent(50f, TextTrim.Shrink);
        text.ShouldBe("abcdefghij");
        fontSize.ShouldBe(6f, 0.01);
    }

    [Fact]
    public void ARunThatFits_IsDrawnExactlyAsAuthored()
    {
        // The common case, and the one that must stay free: no truncation, no rescale, one measurement.
        Paint("abcdefghij", 10f, 100f, TextTrim.End).ShouldBe(("abcdefghij", 10f));
    }

    [Fact]
    public void End_DropsTheTailAndKeepsTheHead()
    {
        var (text, fontSize) = Paint("abcdefghij", 10f, 30f, TextTrim.End);
        text.ShouldBe("abcde…");           // 6 chars * 5 = 30, exactly the rect
        fontSize.ShouldBe(10f, "End trims the string; it must not also rescale");
    }

    [Fact]
    public void Start_DropsTheHeadAndKeepsTheTail()
    {
        // The case TextTrim exists for: a path or URL identifies itself at the END.
        Paint("abcdefghij", 10f, 30f, TextTrim.Start).Text.ShouldBe("…fghij");
    }

    [Fact]
    public void Middle_KeepsBothEndsAndDropsTheMiddle()
    {
        // Symmetric by construction: 2k+1 characters must fit six, so k = 2 from each end.
        // The case neither Start nor End covers -- a path needs its root AND its leaf.
        Paint("abcdefghij", 10f, 30f, TextTrim.Middle).Text.ShouldBe("ab…ij");
    }

    [Fact]
    public void Middle_OnARunThatFits_IsUntouched()
    {
        // Same free path as every other policy: one measurement, no cut.
        Paint("abcdefghij", 10f, 100f, TextTrim.Middle).ShouldBe(("abcdefghij", 10f));
    }

    /// <summary>
    /// One character is never replaced by an ellipsis, under any trim policy: the ellipsis is one
    /// character too, so the cut saves nothing and loses the run. It overhangs instead. The G of an
    /// R / G / B label column sized to R came out as a lone ellipsis until this.
    /// </summary>
    [Theory]
    [InlineData(TextTrim.End)]
    [InlineData(TextTrim.Start)]
    [InlineData(TextTrim.Middle)]
    public void ASingleCharacter_IsNeverReplacedByAnEllipsis(TextTrim trim)
    {
        // 5 wide at 10f against a 3-wide rect: it does not fit, and it is drawn whole anyway.
        Paint("G", 10f, 3f, trim).ShouldBe(("G", 10f));

        // A letter with a combining mark is two chars and ONE character on screen, so it is kept too.
        Paint("e\u0301", 10f, 3f, trim).ShouldBe(("e\u0301", 10f));
    }

    [Fact]
    public void TwoCharacters_AreStillCut()
    {
        // The rule is about one character and nothing wider: "ab" at 10f is 10 wide, and a 5-wide rect
        // gets the one character that fits.
        Paint("ab", 10f, 5f, TextTrim.End).Text.ShouldBe("…");
    }

    [Fact]
    public void Middle_WithRoomForNothing_IsJustTheEllipsis()
    {
        // 5px fits one character, and one character cannot show two ends, so it shows neither
        // rather than picking an end arbitrarily -- Start and End are the policies that pick.
        Paint("abcdefghij", 10f, 5f, TextTrim.Middle).Text.ShouldBe("…");
    }

    [Fact]
    public void Shrink_KeepsEveryCharacterAndScalesDown()
    {
        // 10 chars must fit 30px: 10 * size * 0.5 <= 30 => size <= 6.
        var (text, fontSize) = Paint("abcdefghij", 10f, 30f, TextTrim.Shrink);
        text.ShouldBe("abcdefghij", "Shrink is for runs where every character carries meaning");
        fontSize.ShouldBe(6f, 0.01);
    }

    [Fact]
    public void None_DrawsTheRunWholeAndLetsItOverflow()
    {
        // The compatibility statement, and the painter's behaviour for EVERY run before it learned to fit:
        // a deliberately overhanging label says so rather than being silently ellipsized.
        Paint("abcdefghij", 10f, 30f, TextTrim.None).ShouldBe(("abcdefghij", 10f));
    }

    [Fact]
    public void Shrink_StopsAtItsFloorAndOverflowsVisiblyRatherThanVanishing()
    {
        // A rect too narrow for the run at ANY sane size: text scaled towards nothing is a worse outcome
        // than text a reader can see is too big for its box, so the floor wins over the fit.
        var (_, fontSize) = Paint("abcdefghij", 10f, 1f, TextTrim.Shrink);
        fontSize.ShouldBe(TextFit.DefaultMinFontSize);
    }

    private static List<(string Text, float FontSize)> PaintRuns(string text, float fontSize, float width, TextTrim trim)
    {
        using var renderer = new FitRenderer(400, 40);
        new Widget(renderer).Render(
            Layout.Builder.Text(text, fontSize, trim: trim).WStarUpToContent().HStar(), new RectF32(0, 0, width, 40));
        return [.. renderer.Runs];
    }

    [Theory]
    [InlineData(TextTrim.End)]
    [InlineData(TextTrim.Start)]
    [InlineData(TextTrim.Middle)]
    [InlineData(TextTrim.Shrink)]
    public void AZeroWidthRect_DrawsNoRun(TextTrim trim)
    {
        // The engine gave the run no room (#345): drawing it whole lands it on its neighbours.
        PaintRuns("abcdefghij", 10f, 0f, trim).ShouldBeEmpty();
    }

    [Fact]
    public void AZeroWidthRect_UnderNone_StillDrawsTheWholeRun()
        => PaintRuns("abcdefghij", 10f, 0f, TextTrim.None).ShouldBe([("abcdefghij", 10f)]);

    [Theory]
    [InlineData(TextTrim.End)]
    [InlineData(TextTrim.Start)]
    [InlineData(TextTrim.Middle)]
    public void ARectNarrowerThanTheEllipsis_DrawsNoRun(TextTrim trim)
    {
        // The ellipsis is 5 wide at 10f; in 3 it would spill onto the neighbour.
        PaintRuns("abcdefghij", 10f, 3f, trim).ShouldBeEmpty();
    }

    [Fact]
    public void ASqueezedWStarRun_DrawsNothingBesideAFixedBlock()
    {
        // A filled block painted BEFORE the run, the red run squeezed to no room after it (drawn whole it would land
        // beside the block, at x=60), and a transparent block that takes the rest: the whole row must equal the row
        // with no text.
        var font = Path.Combine(AppContext.BaseDirectory, "Fonts", "DejaVuSans.ttf");
        var red = new RGBAColor32(200, 30, 30, 255);
        byte[] Row(string question)
        {
            using var renderer = new RgbaImageRenderer(200, 30);
            renderer.Surface.Clear(new RGBAColor32(255, 255, 255, 255));
            var widget = new RealWidget(renderer, font);
            widget.Render(
                Layout.Builder.HStack(
                    Layout.Builder.Box(0, 0, new RGBAColor32(30, 60, 200, 255)).WFixed(60f),
                    Layout.Builder.Text(question, 14f, color: red, trim: TextTrim.End).WStarUpToContent(),
                    Layout.Builder.Box(0, 0).WFixed(60f)),
                new RectF32(0, 0, 100, 30));
            return [.. renderer.Surface.Pixels];
        }

        Row("Are you sure you want to delete everything?").ShouldBe(Row(""));
    }

    [Fact]
    public void ACheckboxLabelInAnAutoWidthColumn_StillDrawsItsText()
    {
        // A plain WStar counts nothing in an Auto parent's natural width, so the label is arranged 0 wide
        // though nothing squeezed it; it is drawn whole, as before #345 (prototype_sample_form_360x640.png).
        var font = Path.Combine(AppContext.BaseDirectory, "Fonts", "DejaVuSans.ttf");
        var style = new Layout.CheckboxStyle(
            new RGBAColor32(0x20, 0x20, 0x28, 0xff), new RGBAColor32(0x60, 0xd0, 0x60, 0xff),
            new RGBAColor32(0xc0, 0xc0, 0xc0, 0xff), new RGBAColor32(0x50, 0x50, 0x58, 0xff));
        byte[] Draw(string label)
        {
            using var renderer = new RgbaImageRenderer(200, 30);
            renderer.Surface.Clear(new RGBAColor32(0, 0, 0, 255));
            new RealWidget(renderer, font).Render(
                Layout.Builder.VStack(Layout.Builder.Checkbox(label, false, _ => { }, style)), new RectF32(0, 0, 200, 30));
            return [.. renderer.Surface.Pixels];
        }

        Draw("Notify me").ShouldNotBe(Draw(""));
    }

    private sealed class RealWidget(Renderer<RgbaImage> renderer, string font) : PixelWidgetBase<RgbaImage>(renderer)
    {
        public void Render(Layout.Node root, RectF32 bounds)
        {
            BeginFrame();
            RenderLayout(root, bounds, font, scale: DesignScale.One);
        }
    }

    [Fact]
    public void FitFontSize_IsTheSameAnswerTheShrinkPolicyGives()
    {
        // The hand-placed draw helpers (status bars, two-ended strips) and the layout painter must not
        // disagree about what fits, or a widget that uses both gets two different sizes for one width.
        using var renderer = new FitRenderer(400, 40);
        var widget = new Widget(renderer);

        widget.FitFontSize("abcdefghij", 10f, 30f).ShouldBe(6f, 0.01);
        widget.FitFontSize("abcdefghij", 10f, 100f).ShouldBe(10f, "a run that fits keeps its size");
        widget.FitFontSize("abcdefghij", 10f, 0f).ShouldBe(10f, "unconstrained means unchanged");
        widget.FitFontSize("", 10f, 1f).ShouldBe(10f, "an empty run always fits");
    }

    /// <summary>
    /// The reason this belongs in the painter rather than in each consumer: two runs sharing a strip. The
    /// trailing control takes its measured width and the label takes the remainder — and the label must then
    /// stay inside that remainder, which is exactly what an un-fitted painter would not do.
    /// </summary>
    [Fact]
    public void TwoRunsSharingAStrip_TheLabelStaysOutOfTheControl()
    {
        using var renderer = new FitRenderer(400, 40);
        // Label 20 chars (100px at 10f) docked beside a 40px control in a 100px strip: the label's rect is
        // 60px, so an unfitted paint would run 40px into the control.
        new Widget(renderer).Render(
            Layout.Builder.Dock(
                Layout.Builder.Text("a-very-long-label-xx", 10f, trim: TextTrim.Shrink).Stretch(),
                Layout.Builder.Right(Layout.Builder.Text("GO", 10f).Stretch(), 40f)),
            new RectF32(0, 0, 100, 40));

        // Dock arranges its pinned strips before the fill, so the control is painted first.
        renderer.Runs[0].ShouldBe(("GO", 10f), "the control was never the thing that had to give");

        var label = renderer.Runs[1];
        label.Text.ShouldBe("a-very-long-label-xx");
        (label.Text.Length * label.FontSize * 0.5f).ShouldBeLessThanOrEqualTo(60f,
            "the label must stay inside the rect the dock left it");
    }

    /// <summary>
    /// A real rasterizer quantizes the pixel size, so measured width is a STEP function of the requested
    /// size — and <see cref="FitRenderer"/>'s continuous oracle above cannot express that, which is exactly
    /// why it never caught the bug below. Rounds the size to whole pixels before measuring, as a glyph raster
    /// does.
    /// </summary>
    private sealed class QuantizedRenderer(uint w, uint h) : RgbaImageRenderer(w, h)
    {
        public override (float Width, float Height) MeasureText(ReadOnlySpan<char> text, string fontFamily, float fontSize)
            => (text.Length * MathF.Round(fontSize) * 0.5f, fontSize);
    }

    /// <summary>
    /// <see cref="TextFit.ShrinkToWidth"/> must return a size it has MEASURED to fit, never an unverified
    /// estimate.
    ///
    /// <para>The ratio refinement assumes width scales continuously with the size. Against a quantizing
    /// rasterizer it does not: successive estimates land inside one step, measure identically, and the ratio
    /// reapplies the same factor — converging to a fixed point still above the budget, which was then returned
    /// as the answer. Chess found it as a 12-glyph panel header drawn ~1px past the column it had just been
    /// fitted to, on one surface aspect, every frame.</para>
    ///
    /// <para>Swept across budgets so what is asserted is the INVARIANT (what comes back fits) rather than one
    /// arithmetic answer — a step function has plateaus, and a budget landing mid-plateau is the whole
    /// hazard.</para>
    /// </summary>
    [Theory]
    [InlineData(182f)]
    [InlineData(183f)]
    [InlineData(100f)]
    [InlineData(61f)]
    [InlineData(60f)]
    [InlineData(59.5f)]
    [InlineData(36f)]   // exactly the floor's own width — fits, but only just
    public void ShrinkToWidth_ReturnsASizeThatWasMeasuredToFit(float maxWidth)
    {
        using var renderer = new QuantizedRenderer(400, 40);

        var size = TextFit.ShrinkToWidth(renderer, "Move History".AsSpan(), Font, null,
            fontSize: 30.25f, maxWidth: maxWidth);

        size.ShouldBeLessThanOrEqualTo(30.25f, "the preferred size is a ceiling, never exceeded");
        renderer.MeasureText("Move History".AsSpan(), Font, size).Width
            .ShouldBeLessThanOrEqualTo(maxWidth,
                $"ShrinkToWidth returned {size}, which does not fit {maxWidth} — an unverified estimate");
    }

    /// <summary>The floor still wins: a budget nothing can satisfy comes back AT the floor and overflows
    /// visibly, rather than scaling the run away to nothing.</summary>
    [Fact]
    public void ShrinkToWidth_KeepsTheFloorWhenNothingFits()
    {
        using var renderer = new QuantizedRenderer(400, 40);

        TextFit.ShrinkToWidth(renderer, "Move History".AsSpan(), Font, null,
                fontSize: 30.25f, maxWidth: 1f, minFontSize: 6f)
            .ShouldBe(6f, "the floor is the answer when even it overflows");
    }
}
