using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DIR.Lib;
using DIR.Lib.Layout;
using Shouldly;
using Xunit;

namespace DIR.Lib.Tests;

/// <summary>
/// #392: the ring of the accent <see cref="Builder.Segmented{T}(ReadOnlySpan{ButtonGroupOption{T}}, T, Action{T}?, UiTheme, ListCursor, string, SegmentedLook, string?, bool, float)"/>
/// is ONE whole-pixel width all round: along the top and the bottom of every segment and at both round ends, at rest and under the
/// pointer, at scale 1.0, 1.25 and 1.5, and each divider meets it with no gap or step.
/// </summary>
/// <remarks>
/// DIR.Lib's <c>NotificationsRenderTests.Dark</c> and <c>Light</c> palettes stand in for pilot's Night and Standard. The chosen fill is
/// moved off the ring colour for the measure (where the style derives them equal the ring could not be told from the fill), so a
/// ring pixel is exactly a pixel of <see cref="SegmentedAccentStyle.Edge"/>.
/// </remarks>
public class SegmentedAccentRingTests
{
    private enum M { A, B, C }

    private static readonly string FontPath = Path.Combine(AppContext.BaseDirectory, "Fonts", "DejaVuSans.ttf");

    private static UiTheme ThemeOf(UiPalette p)
    {
        var theme = new UiTheme { Palette = p, Metrics = new UiMetrics(14f, 6f, 28f, 24f, 28f) };
        var style = theme.Controls.SegmentedAccentOrDerived;
        // A chosen fill that is not the ring colour, so the ring can be read off the chosen segment too.
        var chosen = style.ChosenFill == style.Edge ? RGBAColor32.Mix(style.Edge, new RGBAColor32(255, 0, 255, 255), 0.5f) : style.ChosenFill;
        return theme with { Controls = theme.Controls with { SegmentedAccent = style with { ChosenFill = chosen } } };
    }

    private static UiPalette PaletteNamed(string name) => name == "dark" ? NotificationsRenderTests.Dark : NotificationsRenderTests.Light;

    private static ButtonGroupOption<M>[] Options() =>
    [
        new(M.A, "Single", IconKind.OpenInPage),
        new(M.B, "Side by side", IconKind.CompareSideBySide),
        new(M.C, "Overlay", IconKind.CompareOverlay),
    ];

    private sealed class Widget(Renderer<RgbaImage> renderer) : PixelWidgetBase<RgbaImage>(renderer)
    {
        public Node Tree { get; set; } = Builder.Box(0, 0);
        public DesignScale Design { get; set; } = DesignScale.One;

        public System.Collections.Immutable.ImmutableArray<ArrangedNode<float>> Render(float width, float height)
        {
            BeginFrame();
            return RenderLayout(Tree, new RectF32(0, 0, width, height), FontPath, Design);
        }
    }

    private sealed record Shot(RgbaImage Image, List<ArrangedNode<float>> Segments, List<ArrangedNode<float>> Dividers,
        ArrangedNode<float> Bar, SegmentedAccentStyle Style, RGBAColor32 Page);

    // top: the design-unit gap above the bar. The default 12 lands the bar's top on a whole pixel at 1.0, 1.25 and 1.5; a fractional
    // one (FractionalCases) puts it part way into a pixel, so the stroke and the fills must truncate alike for the ring to hold.
    private static Shot Draw(string palette, float scale, int chosen, bool many, int hover, float top = 12f)
    {
        var theme = ThemeOf(PaletteNamed(palette));
        var style = theme.Controls.SegmentedAccentOrDerived;
        var cursor = new ListCursor();
        var node = many
            ? Builder.SegmentedMany<M>(Options(), new HashSet<M> { (M)chosen }, (_, _) => { }, theme, cursor, "m", SegmentedLook.Accent)
            : Builder.Segmented<M>(Options(), (M)chosen, _ => { }, theme, cursor, "m", SegmentedLook.Accent);
        var width = 520f;
        var renderer = new RgbaImageRenderer((uint)MathF.Ceiling(width * scale), (uint)MathF.Ceiling(56f * scale));
        renderer.Surface.Clear(theme.Palette.ContentBg);
        var widget = new Widget(renderer) { FontPath = FontPath, Design = new DesignScale(scale) };
        widget.Tree = Builder.VStack(
            Builder.Spacer().HFixed(top),
            Builder.HStack(Builder.Spacer().WFixed(12f), node, Builder.Spacer().WFixed(12f)).HFixed(theme.Metrics.ButtonHeight)
        ).Stretch();
        var arranged = widget.Render(width, 56f);
        if (hover >= 0)
        {
            // Two frames: the first lays out and registers, the second paints the hover state.
            var seg = arranged.Where(n => n.Node.Hit is HitResult.ListItemHit).ElementAt(hover).Bounds;
            widget.Pointer = (seg.X + seg.Width / 2f, seg.Y + seg.Height / 2f);
            renderer.Surface.Clear(theme.Palette.ContentBg);
            arranged = widget.Render(width, 56f);
        }

        var segments = arranged.Where(n => n.Node.Hit is HitResult.ListItemHit).ToList();
        var dividers = arranged.Where(n => n.Node.Hit is null && n.Node.Background == style.Edge && n.Bounds.Width < 3f * scale && n.Bounds.Height > 5f).ToList();
        var bar = arranged.First(n => n.Node.BorderStyle is not null);
        return new Shot(renderer.Surface, segments, dividers, bar, style, theme.Palette.ContentBg);
    }

    private static bool IsEdge(RgbaImage img, int x, int y, RGBAColor32 edge) => IsColour(img, x, y, edge);

    private static bool IsColour(RgbaImage img, int x, int y, RGBAColor32 c)
    {
        var o = (y * (int)img.Width + x) * 4;
        var p = img.Pixels;
        return Math.Abs(p[o] - c.Red) <= 2 && Math.Abs(p[o + 1] - c.Green) <= 2 && Math.Abs(p[o + 2] - c.Blue) <= 2;
    }

    // Consecutive ring-colour pixels walking from (x, y) by (dx, dy).
    private static int Run(Shot s, int x, int y, int dx, int dy)
    {
        var n = 0;
        while (x >= 0 && y >= 0 && x < (int)s.Image.Width && y < (int)s.Image.Height && IsEdge(s.Image, x, y, s.Style.Edge))
        {
            n++; x += dx; y += dy;
        }

        return n;
    }

    // The hover targets are none (-1), an unchosen segment and the chosen one. Single-select Segmented declares no hover fill on its
    // chosen segment (only SegmentedMany does, on a chosen segment and on a chosen run), so the cases with many == false and
    // hover == chosen draw the same frame as rest: they are kept as a check that hovering it changes nothing, and are not a
    // chosen-segment hover check.
    public static TheoryData<string, float, int, bool, int> Cases()
    {
        var data = new TheoryData<string, float, int, bool, int>();
        foreach (var palette in new[] { "dark", "light" })
        foreach (var scale in new[] { 1f, 1.25f, 1.5f })
        foreach (var chosen in new[] { 0, 1, 2 })
        foreach (var many in new[] { false, true })
        foreach (var hover in new[] { -1, chosen == 0 ? 1 : 0, chosen })
        {
            data.Add(palette, scale, chosen, many, hover);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void The_ring_is_one_whole_pixel_width_all_round(string palette, float scale, int chosen, bool many, int hover)
        => AssertRing(Draw(palette, scale, chosen, many, hover), scale);

    private static void AssertRing(Shot s, float scale)
    {
        s.Segments.Count.ShouldBe(3);
        var top = (int)s.Bar.Bounds.Y;
        var bottom = (int)(s.Bar.Bounds.Y + s.Bar.Bounds.Height) - 1;
        var left = (int)s.Bar.Bounds.X;
        var right = (int)(s.Bar.Bounds.X + s.Bar.Bounds.Width) - 1;
        var mid = (top + bottom) / 2;
        var curve = (int)MathF.Ceiling(14f * scale);
        var measured = new List<(string Where, int Width)>();
        // Where the walk leaves the ring, one step past its last ring pixel: (where, x, y).
        var inside = new List<(string Where, int X, int Y)>();

        for (var i = 0; i < 3; i++)
        {
            var seg = s.Segments[i].Bounds;
            var from = (int)seg.X + (i == 0 ? curve : 2);
            var to = (int)(seg.X + seg.Width) - (i == 2 ? curve : 2);
            for (var x = from; x < to; x++)
            {
                measured.Add(($"segment {i} top x={x}", Run(s, x, top, 0, 1)));
                measured.Add(($"segment {i} bottom x={x}", Run(s, x, bottom, 0, -1)));
            }

            var centre = (int)(seg.X + seg.Width / 2f);
            inside.Add(($"segment {i} top x={centre}", centre, top + Run(s, centre, top, 0, 1)));
            inside.Add(($"segment {i} bottom x={centre}", centre, bottom - Run(s, centre, bottom, 0, -1)));
        }

        measured.Add(("left end", Run(s, left, mid, 1, 0)));
        measured.Add(("right end", Run(s, right, mid, -1, 0)));
        inside.Add(("left end", left + Run(s, left, mid, 1, 0), mid));
        inside.Add(("right end", right - Run(s, right, mid, -1, 0), mid));

        var expected = Math.Max(1, (int)MathF.Round(s.Style.LineWidth * scale));
        var wrong = measured.Where(m => m.Width != expected).Take(8).Select(m => $"{m.Where}: {m.Width}").ToList();
        wrong.ShouldBeEmpty($"expected a ring {expected} px wide everywhere; some places differ");

        // A clear row between the ring and the fill would still read as a one-pixel ring above, so the pixel just inside the ring
        // must be a fill or ink pixel: neither the page nor the ring colour.
        var clear = inside.Where(p => IsColour(s.Image, p.X, p.Y, s.Page) || IsEdge(s.Image, p.X, p.Y, s.Style.Edge))
            .Select(p => $"{p.Where} ({p.X}, {p.Y})").ToList();
        clear.ShouldBeEmpty("the pixel just inside the ring is page or ring colour, so something other than a fill meets the ring");
    }

    public static TheoryData<string, float, int, bool> WrappedCases()
    {
        var data = new TheoryData<string, float, int, bool>();
        foreach (var palette in new[] { "dark", "light" })
        foreach (var scale in new[] { 1f, 1.25f, 1.5f })
        foreach (var chosen in new[] { 0, 1, 2 })
        foreach (var many in new[] { false, true })
        {
            data.Add(palette, scale, chosen, many);
        }

        return data;
    }

    // The wrapped form (the Wrap line bar): each row's ring is the same whole-pixel width along its top and bottom.
    [Theory]
    [MemberData(nameof(WrappedCases))]
    public void The_wrapped_ring_is_one_whole_pixel_width_on_every_row(string palette, float scale, int chosen, bool many)
    {
        var theme = ThemeOf(PaletteNamed(palette));
        var style = theme.Controls.SegmentedAccentOrDerived;
        var cursor = new ListCursor();
        var node = many
            ? Builder.SegmentedMany<M>(Options(), new HashSet<M> { (M)chosen }, (_, _) => { }, theme, cursor, "m", SegmentedLook.Accent, true)
            : Builder.Segmented<M>(Options(), (M)chosen, _ => { }, theme, cursor, "m", SegmentedLook.Accent, true);
        // Narrow enough that the three segments break onto more than one row.
        var width = 200f;
        var height = 140f;
        var renderer = new RgbaImageRenderer((uint)MathF.Ceiling(width * scale), (uint)MathF.Ceiling(height * scale));
        renderer.Surface.Clear(theme.Palette.ContentBg);
        var widget = new Widget(renderer) { FontPath = FontPath, Design = new DesignScale(scale) };
        widget.Tree = Builder.VStack(Builder.Spacer().HFixed(12f), Builder.HStack(Builder.Spacer().WFixed(12f), node, Builder.Spacer().WFixed(12f))).Stretch();
        var arranged = widget.Render(width, height);
        var bars = arranged.Where(n => !n.LineBars.IsDefaultOrEmpty).SelectMany(n => n.LineBars).ToList();
        bars.Count.ShouldBeGreaterThan(1, "the control should have wrapped onto rows");
        var shot = new Shot(renderer.Surface, [], [], arranged[0], style, theme.Palette.ContentBg);
        var expected = Math.Max(1, (int)MathF.Round(style.LineWidth * scale));
        var curve = (int)MathF.Ceiling(14f * scale);
        var wrong = new List<string>();
        foreach (var bar in bars)
        {
            var top = (int)bar.Y;
            var bottom = (int)(bar.Y + bar.Height) - 1;
            for (var x = (int)bar.X + curve; x < (int)(bar.X + bar.Width) - curve; x++)
            {
                if (Run(shot, x, top, 0, 1) != expected) wrong.Add($"row y={bar.Y} top x={x}: {Run(shot, x, top, 0, 1)}");
                if (Run(shot, x, bottom, 0, -1) != expected) wrong.Add($"row y={bar.Y} bottom x={x}: {Run(shot, x, bottom, 0, -1)}");
            }
        }

        wrong.Take(8).ShouldBeEmpty($"expected a ring {expected} px wide on every row");
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Each_divider_meets_the_ring_with_no_gap_or_step(string palette, float scale, int chosen, bool many, int hover)
        => AssertDividers(Draw(palette, scale, chosen, many, hover));

    private static void AssertDividers(Shot s)
    {
        // One choice is one segment, so a divider sits between every two of the three.
        s.Dividers.Count.ShouldBe(2);
        var top = (int)s.Bar.Bounds.Y;
        var bottom = (int)(s.Bar.Bounds.Y + s.Bar.Bounds.Height) - 1;
        foreach (var d in s.Dividers)
        {
            // The divider's own pixel columns (a fractional rect paints the whole pixels it touches); every one of them is ring colour
            // from the top edge to the bottom edge, so no row of a fill sits between the ring and the divider.
            var first = (int)d.Bounds.X;
            var last = Math.Max(first, (int)MathF.Ceiling(d.Bounds.X + d.Bounds.Width) - 1);
            var full = Enumerable.Range(first, last - first + 1).Where(x => Run(s, x, top, 0, 1) == bottom - top + 1).ToList();
            full.ShouldNotBeEmpty($"divider at x={d.Bounds.X}: no column of it is ring colour top to bottom");
        }
    }

    // The bar laid at a fractional pixel position: 12.32 design units above it is 15.4 px at 1.25 and 18.48 px at 1.5, so its top
    // edge falls part way into a pixel row. Segmented and SegmentedMany, at rest and with an unchosen segment hovered.
    public static TheoryData<string, float, bool, int> FractionalCases()
    {
        var data = new TheoryData<string, float, bool, int>();
        foreach (var palette in new[] { "dark", "light" })
        foreach (var scale in new[] { 1.25f, 1.5f })
        foreach (var many in new[] { false, true })
        foreach (var hover in new[] { -1, 0 })
        {
            data.Add(palette, scale, many, hover);
        }

        return data;
    }

    private const float FractionalTop = 12.32f;

    [Theory]
    [MemberData(nameof(FractionalCases))]
    public void At_a_fractional_position_the_ring_is_still_one_whole_pixel_width(string palette, float scale, bool many, int hover)
    {
        var s = Draw(palette, scale, 1, many, hover, FractionalTop);
        // Prove the case is fractional, so it does not quietly test a whole-pixel bar.
        (s.Bar.Bounds.Y % 1f).ShouldNotBe(0f);
        AssertRing(s, scale);
    }

    [Theory]
    [MemberData(nameof(FractionalCases))]
    public void At_a_fractional_position_each_divider_meets_the_ring(string palette, float scale, bool many, int hover)
        => AssertDividers(Draw(palette, scale, 1, many, hover, FractionalTop));
}
