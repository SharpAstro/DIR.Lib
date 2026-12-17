using Shouldly;

namespace DIR.Lib.Tests;

/// <summary>
/// The selection's highlight is one band per visual line (#426, from pilot#1553), over regions given in PAINT order, which is not
/// reading order: a chat row's stamp paints last at the row's top, a table paints column by column. And a press in the leading above
/// or below a line starts a selection at it. These drive the one component directly on a recording renderer, in memory, so a rect is
/// counted and a pixel is read with no page to lay out.
/// </summary>
public class TextSelectionBandTests
{
    private const int W = 800, H = 200;
    private static readonly string Font = Path.Combine(AppContext.BaseDirectory, "Fonts", "DejaVuSans.ttf");
    private static readonly RGBAColor32 Bg = new(0x20, 0x60, 0xd0, 0xff);
    private static readonly RGBAColor32 Fg = new(0xff, 0xff, 0xff, 0xff);

    private static SelectableTextRegion Region(float x, float y, float width, string text, float height = 17f, float size = 14f) =>
        new(x, y, width, height, text, Font, size, default, TextAlign.Near, TextAlign.Center);

    private static (TextSelection<RgbaImage> Selection, RecordingRgbaRenderer Renderer) Frame(SelectableTextRegion[] regions, RectF32 viewport = default)
    {
        var renderer = new RecordingRgbaRenderer(W, H);
        var selection = new TextSelection<RgbaImage>(renderer);
        selection.Frame(regions, viewport);
        return (selection, renderer);
    }

    private static (TextSelection<RgbaImage> Selection, RecordingRgbaRenderer Renderer) Select(SelectableTextRegion[] regions, (float X, float Y) from, (float X, float Y) to, RectF32 viewport = default)
    {
        var (selection, renderer) = Frame(regions, viewport);
        selection.HandleInput(new InputEvent.MouseDown(from.X, from.Y), (_, _) => true).ShouldBeTrue();
        selection.HandleInput(new InputEvent.MouseMove(to.X, to.Y, MouseButton.Left), (_, _) => true);
        selection.HandleInput(new InputEvent.MouseUp(to.X, to.Y), (_, _) => true);
        selection.HasSelection.ShouldBeTrue();
        return (selection, renderer);
    }

    private static void Paint(TextSelection<RgbaImage> selection, RecordingRgbaRenderer renderer)
    {
        renderer.Fills.Clear();
        selection.Paint((_, _, _, _, _, _, _) => { }, Bg, Fg);
    }

    private static bool IsBar(RecordingRgbaRenderer renderer, float x, float y)
    {
        var pixels = renderer.Surface.Pixels;
        var i = ((int)y * W + (int)x) * 4;
        return pixels[i] == Bg.Red && pixels[i + 1] == Bg.Green && pixels[i + 2] == Bg.Blue;
    }

    // A chat row: the name label, a two-line body, and the stamp painted LAST at the row's top (paint order, not reading order).
    private static SelectableTextRegion[] ChatRow() =>
    [
        Region(10f, 40f, 80f, "Alice"),
        Region(100f, 40f, 400f, "first line of the body"),
        Region(100f, 61f, 400f, "second line of it"),
        Region(600f, 40f, 60f, "12:01"),
    ];

    [Fact]
    public void ALabelATwoLineBodyAndAStampPaintedLastAreOneBandPerVisualLine()
    {
        var (selection, renderer) = Select(ChatRow(), (10.5f, 48f), (659f, 48f));
        Paint(selection, renderer);

        // Two visual lines: the stamp joins the first line, it does not open a third.
        renderer.Fills.Count.ShouldBe(2);
        foreach (var fill in renderer.Fills)
        {
            (fill.LowerRight.Y - fill.UpperLeft.Y).ShouldBeGreaterThan(0);
            (fill.LowerRight.X - fill.UpperLeft.X).ShouldBeGreaterThan(0);
        }
        var (first, second) = renderer.Fills[0].UpperLeft.Y <= renderer.Fills[1].UpperLeft.Y ? (renderer.Fills[0], renderer.Fills[1]) : (renderer.Fills[1], renderer.Fills[0]);
        // They meet, and the first line's band runs from the label to the stamp's end, over the gaps between them.
        second.UpperLeft.Y.ShouldBeLessThanOrEqualTo(first.LowerRight.Y);
        first.UpperLeft.X.ShouldBeLessThanOrEqualTo(11);
        first.LowerRight.X.ShouldBeGreaterThan(620);
        IsBar(renderer, 550f, 48f).ShouldBeTrue("between the body and the stamp, on the first line's band");
        IsBar(renderer, 610f, 48f).ShouldBeTrue("on the stamp");
        // The seam between the lines is painted, and the second line stops at its last glyph.
        IsBar(renderer, 110f, 59f).ShouldBeTrue("seam between the lines");
        IsBar(renderer, 450f, 70f).ShouldBeFalse("past the second line's last glyph");
        selection.Contains(450f, 70f).ShouldBeFalse();
        selection.Contains(110f, 70f).ShouldBeTrue();
    }

    [Fact]
    public void ATwoColumnTableRowPaintedColumnByColumnIsOneBandPerRow()
    {
        SelectableTextRegion[] table =
        [
            Region(10f, 40f, 100f, "Name"),
            Region(10f, 61f, 100f, "Other"),
            Region(300f, 40f, 100f, "Value"),
            Region(300f, 61f, 100f, "More"),
        ];
        var (selection, renderer) = Select(table, (10.5f, 48f), (399f, 69f));
        Paint(selection, renderer);

        renderer.Fills.Count.ShouldBe(2);
        foreach (var fill in renderer.Fills)
        {
            (fill.LowerRight.Y - fill.UpperLeft.Y).ShouldBeGreaterThan(0);
        }
    }

    [Fact]
    public void ACollapsedRegionInTheRangeAddsNothingToItsLinesBand()
    {
        // A stamp column collapsed to no width still sits in paint order, between the label and the body.
        SelectableTextRegion[] row =
        [
            Region(10f, 40f, 80f, "Alice"),
            Region(700f, 40f, 0f, "12:01"),
            Region(100f, 40f, 400f, "hello there"),
        ];
        var (selection, renderer) = Select(row, (10.5f, 48f), (499f, 48f));
        Paint(selection, renderer);

        renderer.Fills.Count.ShouldBe(1);
        // The band stops at the last visible glyph, not at the collapsed stamp's x.
        renderer.Fills[0].LowerRight.X.ShouldBeLessThan(400);
        selection.Contains(650f, 48f).ShouldBeFalse();
        IsBar(renderer, 650f, 48f).ShouldBeFalse();
    }

    [Theory]
    [InlineData(40f, false)]
    [InlineData(21f, true)]
    public void TheSeamFillsTheLeadingBetweenLinesOnlyWhenItIsUnderALineHeight(float pitch, bool seamFilled)
    {
        // Bars are about 17 px tall: a 21 px pitch leaves a few px of leading (filled, the bands meet), a 40 px pitch leaves over a line (a break, left open).
        SelectableTextRegion[] lines = [Region(10f, 40f, 300f, "first line"), Region(10f, 40f + pitch, 300f, "second line")];
        var (selection, renderer) = Select(lines, (10.5f, 48f), (200f, 48f + pitch));
        Paint(selection, renderer);

        renderer.Fills.Count.ShouldBe(2);
        var (first, second) = renderer.Fills[0].UpperLeft.Y <= renderer.Fills[1].UpperLeft.Y ? (renderer.Fills[0], renderer.Fills[1]) : (renderer.Fills[1], renderer.Fills[0]);
        if (seamFilled)
        {
            second.UpperLeft.Y.ShouldBeLessThanOrEqualTo(first.LowerRight.Y);
        }
        else
        {
            second.UpperLeft.Y.ShouldBeGreaterThan(first.LowerRight.Y);
        }
    }

    [Fact]
    public void TheSeamJoinsTheNearestLineSharingColumnsWhenAnotherColumnsLineSortsBetween()
    {
        // The right column's two lines leave a gap under a line high, and the left column's small caption sits wholly inside it,
        // so it is a line of its own and sorts between them.
        SelectableTextRegion[] regions =
        [
            Region(400f, 40f, 200f, "right upper"),
            Region(10f, 57f, 200f, "cap", height: 11f, size: 8f),
            Region(400f, 66f, 200f, "right lower"),
        ];
        var (selection, renderer) = Select(regions, (400.5f, 48f), (590f, 74f));
        Paint(selection, renderer);

        // Three lines: were the caption merged into a neighbour, one band would cover the gap and the seam would not be tested.
        renderer.Fills.Count.ShouldBe(3);
        IsBar(renderer, 450f, 60f).ShouldBeTrue("top of the seam between the right column's lines");
        IsBar(renderer, 450f, 63f).ShouldBeTrue("bottom of the seam between the right column's lines");
        selection.Contains(450f, 63f).ShouldBeTrue();
    }

    [Fact]
    public void AFullyCoveredFirstAndMiddleLineStopAtTheirLastGlyphToo()
    {
        SelectableTextRegion[] lines =
        [
            Region(10f, 40f, 500f, "short one"),
            Region(10f, 61f, 500f, "a second short"),
            Region(10f, 82f, 500f, "third line"),
        ];
        var (selection, renderer) = Select(lines, (10.5f, 48f), (200f, 90f));
        Paint(selection, renderer);

        renderer.Fills.Count.ShouldBe(3);
        foreach (var y in new[] { 48f, 69f })
        {
            IsBar(renderer, 400f, y).ShouldBeFalse($"past the end of the line at y={y}");
            selection.Contains(400f, y).ShouldBeFalse();
        }
        IsBar(renderer, 20f, 48f).ShouldBeTrue();
    }

    [Fact]
    public void ARegionCutByTheViewportPaintsNoBandOutsideItAndIsNotContainedThere()
    {
        // A line straddling the scrolled part's top edge: the part above the viewport shows nothing.
        var straddler = Region(10f, 32f, 300f, "half hidden line");
        var viewport = new RectF32(0f, 40f, W, 100f);
        var (selection, renderer) = Select([straddler], (10.5f, 45f), (200f, 45f), viewport);
        Paint(selection, renderer);

        renderer.Fills.Count.ShouldBe(1);
        IsBar(renderer, 20f, 35f).ShouldBeFalse("above the viewport");
        IsBar(renderer, 20f, 45f).ShouldBeTrue("inside the viewport");
        selection.Contains(20f, 35f).ShouldBeFalse();
        selection.Contains(20f, 45f).ShouldBeTrue();
    }

    [Fact]
    public void LinesThatTouchAtFractionalOffsetsStayTwoBands()
    {
        // A page at 150 % lays lines out at fractional offsets: the second bar starts a float error above where the first ends.
        // That is touching, not overlapping, and the two must not merge into one tall band.
        SelectableTextRegion[] lines = [Region(10f, 40f, 300f, "first line", height: 10f), Region(10f, 49.9999f, 300f, "second line", height: 10f)];
        var (selection, renderer) = Select(lines, (10.5f, 45f), (200f, 55f));
        Paint(selection, renderer);

        renderer.Fills.Count.ShouldBe(2);
        renderer.Fills.Max(f => f.LowerRight.Y - f.UpperLeft.Y).ShouldBeLessThanOrEqualTo(12);
    }

    [Fact]
    public void ACentredCellBesideATwoLineCellKeepsAllItsGlyphs()
    {
        // The middle cell's bar overlaps both lines of its neighbour; a band filled after a glyph would cover it, so every band comes first.
        SelectableTextRegion[] row =
        [
            Region(10f, 50f, 80f, "mid"),
            Region(100f, 40f, 200f, "line one"),
            Region(100f, 61f, 200f, "line two"),
        ];
        var (selection, renderer) = Select(row, (10.5f, 58f), (299f, 70f));
        renderer.Fills.Clear();
        var fillsAtFirstGlyph = -1;
        var glyphs = new List<string>();
        selection.Paint((text, _, _, _, _, _, _) =>
        {
            fillsAtFirstGlyph = fillsAtFirstGlyph < 0 ? renderer.Fills.Count : fillsAtFirstGlyph;
            glyphs.Add(text.ToString());
        }, Bg, Fg);

        glyphs.Count.ShouldBe(3);
        renderer.Fills.Count.ShouldBeGreaterThan(0);
        fillsAtFirstGlyph.ShouldBe(renderer.Fills.Count, "every band is filled before the first glyph is drawn");
    }

    // A press at the point, as the router hands it over; true when it started a selection. StartsAt must say the same.
    private static bool Pressed(TextSelection<RgbaImage> selection, float x, float y)
    {
        var starts = selection.StartsAt(x, y);
        var took = selection.HandleInput(new InputEvent.MouseDown(x, y), (_, _) => true);
        took.ShouldBe(starts, $"StartsAt and a press agree at ({x}, {y})");
        selection.Clear();
        return took;
    }

    // Presses at the point, drags to the far end of the page and returns what that selected.
    private static string? SelectedFrom(TextSelection<RgbaImage> selection, float x, float y, float endX = 700f, float endY = 150f)
    {
        selection.HandleInput(new InputEvent.MouseDown(x, y), (_, _) => true).ShouldBeTrue();
        selection.HandleInput(new InputEvent.MouseMove(endX, endY, MouseButton.Left), (_, _) => true);
        selection.HandleInput(new InputEvent.MouseUp(endX, endY), (_, _) => true);
        var text = selection.Text;
        selection.Clear();
        return text;
    }

    [Fact]
    public void APressInTheLeadingStartsAtTheNearerLineWithinHalfTheGap()
    {
        // Two lines with an 8 px gap between (57 to 65): the middle is at 61.
        var (selection, _) = Frame([Region(10f, 40f, 300f, "upper line"), Region(10f, 65f, 300f, "lower line")]);

        SelectedFrom(selection, 10.5f, 62f).ShouldBe("lower line", "3 px above the lower line");
        SelectedFrom(selection, 10.5f, 60f).ShouldBe("upper line\nlower line", "5 px above the lower line is 3 px below the upper one, which takes it");
        Pressed(selection, 20f, 62f).ShouldBeTrue();
        Pressed(selection, 20f, 60f).ShouldBeTrue();
    }

    [Fact]
    public void AWideGapGivesEachLineHalfOfIt()
    {
        // 20 px between the lines (57 to 77): the middle is at 67, so 9 px above the lower line (68) starts at it, while a lone line
        // would reach only 4 px.
        var (selection, _) = Frame([Region(10f, 40f, 300f, "upper line"), Region(10f, 77f, 300f, "lower line")]);

        Pressed(selection, 20f, 68f).ShouldBeTrue("9 px above the lower line");
        Pressed(selection, 20f, 66f).ShouldBeTrue("9 px below the upper line");
        Pressed(selection, 20f, 62f).ShouldBeTrue("5 px below the upper line, past a lone line's 4 px");
    }

    [Fact]
    public void APressFourPixelsFromALoneLineStartsAndFiveDoesNot()
    {
        var (selection, _) = Frame([Region(10f, 40f, 300f, "only line")]);

        Pressed(selection, 20f, 36f).ShouldBeTrue("4 px above");
        Pressed(selection, 20f, 35f).ShouldBeFalse("5 px above");
        Pressed(selection, 20f, 61f).ShouldBeTrue("4 px below");
        Pressed(selection, 20f, 62f).ShouldBeFalse("5 px below");
        SelectedFrom(selection, 10.5f, 36f).ShouldBe("only line");
    }

    [Fact]
    public void APressLeftOrRightOfALineAndInItsLeadingStartsAtIt()
    {
        // Size 14 reaches 70 px beside the line, left and right.
        var (selection, _) = Frame([Region(100f, 40f, 100f, "only line")]);

        Pressed(selection, 60f, 36f).ShouldBeTrue("left, in the leading above");
        Pressed(selection, 20f, 36f).ShouldBeFalse("left, past the reach");
        Pressed(selection, 240f, 61f).ShouldBeTrue("right, in the leading below");
        Pressed(selection, 290f, 61f).ShouldBeFalse("right, past the reach");
        Pressed(selection, 60f, 48f).ShouldBeTrue("left, level");
        Pressed(selection, 240f, 48f).ShouldBeTrue("right, level");
    }

    [Fact]
    public void ARegionBetweenThePressAndALineOnThePressRowBlocksIt()
    {
        // The blocker is small text, out of its own reach (40 px) at the press; the big line behind it reaches 200 px.
        var big = Region(140f, 40f, 100f, "big", size: 40f);
        var small = Region(100f, 40f, 30f, "b", size: 8f);

        var (alone, _) = Frame([big]);
        Pressed(alone, 20f, 48f).ShouldBeTrue("with nothing between, the big line is reached");
        var (left, _) = Frame([big, small]);
        Pressed(left, 20f, 48f).ShouldBeFalse("the small region lies across the way, on the left");

        var bigLeft = Region(20f, 40f, 100f, "big", size: 40f);
        var smallRight = Region(130f, 40f, 30f, "b", size: 8f);
        var (right, _) = Frame([bigLeft, smallRight]);
        Pressed(right, 230f, 48f).ShouldBeFalse("the small region lies across the way, on the right");
    }

    // The word a double press at the point selects (a double press starts at the same spot a single one does), or null.
    private static string? WordAt(TextSelection<RgbaImage> selection, float x, float y)
    {
        selection.HandleInput(new InputEvent.MouseDown(x, y, MouseButton.Left, ClickCount: 2), (_, _) => true);
        var text = selection.Text;
        selection.Clear();
        return text;
    }

    [Fact]
    public void ARunStraightAboveAndARunLevelBesideBothAnswerAndTheNearerWins()
    {
        var above = Region(100f, 20f, 50f, "above");
        var beside = Region(170f, 33f, 100f, "beside");
        var (selection, _) = Frame([beside, above]);

        // At (140, 40) the run above is 3 px up (in its lone 4 px leading) and "beside" is 30 px to the right and level with it.
        WordAt(selection, 140f, 40f).ShouldBe("above");
        // At (168, 45) the run above is 8 px up, out of its leading, so only the run level beside answers.
        WordAt(selection, 168f, 45f).ShouldBe("beside");
        // At (160, 45): the run above is 8 px up, out of range too, so the level one is the only answer again, from further left.
        WordAt(selection, 160f, 45f).ShouldBe("beside");
    }

    [Fact]
    public void StartsAtAnswersOnAPageOfThousandsOfRuns()
    {
        // A page of a few thousand runs: the answers stay right with the sorted index in use.
        var regions = new SelectableTextRegion[3000];
        for (var i = 0; i < regions.Length; i++)
        {
            regions[i] = Region(10f, 10f + i * 21f, 300f, "line " + i);
        }
        var renderer = new RecordingRgbaRenderer(W, H);
        var selection = new TextSelection<RgbaImage>(renderer);
        selection.Frame(regions, default);

        selection.StartsAt(20f, 10f + 1500 * 21f - 3f).ShouldBeTrue();
        selection.StartsAt(20f, 10f + 1500 * 21f + 18f + 1f).ShouldBeTrue();
    }
}
