using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DIR.Lib;
using DIR.Lib.Layout;
using SharpAstro.Png;
using Shouldly;
using Xunit;

namespace DIR.Lib.Tests;

/// <summary>
/// #430: on a dark one-hue palette (pilot's Night) the Neutral Segmented and SegmentedMany drew an unchosen segment's mark and
/// word in DimText, 700000 on the 140000 track, 1.6:1. They now draw <see cref="UiPalette.ControlDimText"/> (4.5:1 on the track
/// and on the hover fill), in every form; a multi-hue palette keeps DimText exactly.
/// </summary>
public class SegmentedOneHueTests
{
    private enum M { A, B, C }

    private static readonly bool UpdateBaselines = Environment.GetEnvironmentVariable("DIR_LIB_UPDATE_BASELINES") == "1";
    private static readonly string FontPath = Path.Combine(AppContext.BaseDirectory, "Fonts", "DejaVuSans.ttf");
    private static readonly string BaselineDir = Path.Combine(AppContext.BaseDirectory, "Baselines");
    private static readonly string SourceBaselineDir = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "Baselines");

    private static RGBAColor32 Hex(uint rgb) => new((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 0xff);

    /// <summary>Pilot's Night as its UiThemes.Build gives it.</summary>
    internal static readonly UiPalette Night = new()
    {
        ContentBg = Hex(0x000000), PanelBg = Hex(0x100000), HeaderBg = Hex(0x140000), RaisedBg = Hex(0x180000),
        Edge = Hex(0xd00000), Separator = Hex(0x320000), BodyText = Hex(0xff0000), DimText = Hex(0x700000),
        HeaderText = Hex(0xc80000), Accent = Hex(0xf00000), Selection = Hex(0xf00000), SelectionText = Hex(0x000000),
        Info = Hex(0xc80000), Warn = Hex(0xe00000), Error = Hex(0xff0000), Success = Hex(0x870000),
        ControlFill = RGBAColor32.Mix(Hex(0x100000), Hex(0xc80000), 0.06f),
        ControlFillHover = RGBAColor32.Mix(Hex(0x100000), Hex(0xc80000), 0.12f),
        ControlFillPressed = RGBAColor32.Mix(Hex(0x100000), Hex(0xc80000), 0.18f),
        ControlEdge = Hex(0xc80000),
    };

    public static TheoryData<string> OneHuePalettes => new() { "night", "onehue" };

    private static UiPalette PaletteNamed(string name) => name switch
    {
        "night" => Night,
        "onehue" => NotificationsRenderTests.OneHue,
        "dark" => NotificationsRenderTests.Dark,
        _ => NotificationsRenderTests.Light,
    };

    private static UiTheme ThemeOf(UiPalette p) => new() { Palette = p, Metrics = new UiMetrics(14f, 6f, 28f, 24f, 28f) };

    private static ButtonGroupOption<M>[] Options(Func<ButtonGroupOption<M>, int, ButtonGroupOption<M>>? edit = null)
    {
        ButtonGroupOption<M>[] all =
        [
            new(M.A, "Desktop", IconKind.Desktop), new(M.B, "Laptop", IconKind.Laptop), new(M.C, "Tablet", IconKind.Tablet),
        ];
        return edit is null ? all : [.. all.Select((o, i) => edit(o, i))];
    }

    private static Node One(UiTheme t, bool wrap = false)
        => Builder.Segmented<M>(Options(), M.B, _ => { }, t, new ListCursor(), "m", SegmentedLook.Neutral, wrap);

    private static Node Many(UiTheme t, ButtonGroupOption<M>[]? options = null, bool wrap = false)
        => Builder.SegmentedMany<M>(options ?? Options(), new HashSet<M> { M.A, M.B }, (_, _) => { }, t, new ListCursor(), "m", SegmentedLook.Neutral, wrap);

    private sealed class FloatCtx : IMeasureContext<float>
    {
        public Size<float> MeasureText(ReadOnlySpan<char> text, float fontSize) => new(text.Length * 8f, 14f);
        public float ToSurface(float designUnits) => designUnits;
        public float ToSurfaceX(float designUnits) => designUnits;
        public float ToSurfaceY(float designUnits) => designUnits;
    }

    private sealed class CellCtx : IMeasureContext<int>
    {
        public Size<int> MeasureText(ReadOnlySpan<char> text, float fontSize) => new(text.Length, 1);
        public int ToSurface(float designUnits) => (int)MathF.Round(designUnits / 8f);
        public int ToSurfaceX(float designUnits) => (int)MathF.Round(designUnits / 8f);
        public int ToSurfaceY(float designUnits) => (int)MathF.Round(designUnits / 16f);

        public int MapExtent(in ExtentRequest request)
        {
            if (request.Kind == ExtentKind.Padding)
            {
                return request.Axis == Axis.Vertical
                    ? (int)MathF.Floor(request.Value / 16f)
                    : Math.Min(1, (int)MathF.Floor(request.Value / 8f));
            }

            if (request.Kind == ExtentKind.Border) return request.Value > 0f ? 1 : 0;
            return request.Axis == Axis.Horizontal ? ToSurfaceX(request.Value) : ToSurfaceY(request.Value);
        }

        public bool IsCellGrid => true;
    }

    private static List<ArrangedNode<float>> Arrange(Node root, float width)
        => [.. Engine.Arrange(root, new Rect<float>(0, 0, width, 200f), new FloatCtx())];

    // The ink of every mark and word whose segment is not chosen: segment 2 (C) is unchosen in both builders, A and B chosen in Many, B in One.
    private static RGBAColor32[] Inks<TNum>(IEnumerable<ArrangedNode<TNum>> a) where TNum : struct, System.Numerics.INumber<TNum>
        => [.. a.Select(n => n.Node).OfType<Node.Leaf>().Select(l => l.Content switch
        {
            Content.Text t => (RGBAColor32?)t.Color,
            Content.Icon i => i.Color,
            _ => null,
        }).Where(c => c.HasValue).Select(c => c.GetValueOrDefault())];

    // Night's lifted ink holds 4.5:1 on the hover fill too. On the one-hue test palette even ControlText (BodyText) reads
    // only 4.33:1 on the hover fill, and no mix of DimText and ControlText can read higher on a dark fill, so the fallback
    // to ControlText is the ceiling there; the 4.3 floor pins that ceiling.
    private static float HoverFloor(string name) => name == "night" ? 4.5f : 4.3f;

    private static void Reads(UiPalette p, string form, RGBAColor32 ink, float hoverFloor)
    {
        var onTrack = RGBAColor32.ContrastRatio(ink, p.HeaderBg);
        onTrack.ShouldBeGreaterThanOrEqualTo(4.5f, $"{form}: unchosen ink {ink} on the track is {onTrack:F2}:1");
        
        var onHover = RGBAColor32.ContrastRatio(ink, p.Separator);
        onHover.ShouldBeGreaterThanOrEqualTo(hoverFloor, $"{form}: unchosen ink {ink} on the hover fill is {onHover:F2}:1");
    }

    [Fact]
    public void The_night_model_misses_4_5_to_1_with_DimText_which_is_the_fault()
        => RGBAColor32.ContrastRatio(Night.DimText, Night.HeaderBg).ShouldBeLessThan(2f);

    [Theory]
    [MemberData(nameof(OneHuePalettes))]
    public void The_unchosen_ink_of_every_form_reads_on_the_track(string name)
    {
        var p = PaletteNamed(name);
        var t = ThemeOf(p);
        var hover = HoverFloor(name);
        // C is the last segment; its mark and word are the last two inks (icon, then word) in the full form, one in the icon-only form.
        var full = Inks(Arrange(One(t), 900f));
        Reads(p, "one-row Segmented icon", full[^2], hover);
        Reads(p, "one-row Segmented word", full[^1], hover);

        var fullWidth = Engine.Measure(One(t), new Size<float>(2000f, 200f), new FloatCtx()).Width;
        var narrow = Inks(Arrange(One(t), fullWidth - 1f));
        Reads(p, "icon-only Segmented", narrow[^1], hover);

        var wrapped = Inks(Arrange(One(t, wrap: true), fullWidth - 1f));
        Reads(p, "wrapped Segmented icon", wrapped[^2], hover);
        Reads(p, "wrapped Segmented word", wrapped[^1], hover);

        var many = Inks(Arrange(Many(t), 900f));
        Reads(p, "SegmentedMany icon", many[^2], hover);
        Reads(p, "SegmentedMany word", many[^1], hover);

        var manyNarrow = Inks(Arrange(Many(t), Engine.Measure(Many(t), new Size<float>(2000f, 200f), new FloatCtx()).Width - 1f));
        Reads(p, "icon-only SegmentedMany", manyNarrow[^1], hover);

        var manyWrapped = Inks(Arrange(Many(t, wrap: true), Engine.Measure(Many(t), new Size<float>(2000f, 200f), new FloatCtx()).Width - 1f));
        Reads(p, "wrapped SegmentedMany word", manyWrapped[^1], hover);
    }

    [Theory]
    [MemberData(nameof(OneHuePalettes))]
    public void The_cell_form_unchosen_ink_reads_on_the_track(string name)
    {
        var p = PaletteNamed(name);
        var t = ThemeOf(p);
        var cells = Inks(Engine.Arrange(One(t), new Rect<int>(0, 0, 80, 3), new CellCtx()).ToList());
        Reads(p, "cell Segmented word", cells[^1], HoverFloor(name));
        var many = Inks(Engine.Arrange(Many(t), new Rect<int>(0, 0, 80, 3), new CellCtx()).ToList());
        Reads(p, "cell SegmentedMany word", many[^1], HoverFloor(name));
    }

    [Fact]
    public void A_Dim_option_still_reads_4_5_to_1_on_the_track_on_the_night_model()
    {
        var t = ThemeOf(Night);
        var ink = Inks(Arrange(Builder.Segmented<M>(Options((o, i) => i == 2 ? o with { Dim = true } : o), M.B, _ => { }, t, new ListCursor(), "m", SegmentedLook.Neutral), 900f));
        Reads(Night, "Dim word", ink[^1], 0f);
        Reads(Night, "Dim icon", ink[^2], 0f);
    }

    [Theory]
    [InlineData("dark")]
    [InlineData("light")]
    public void A_multi_hue_palette_draws_DimText_exactly(string name)
    {
        var p = PaletteNamed(name);
        p.ControlDimText.ShouldBe(p.DimText);
        var ink = Inks(Arrange(One(ThemeOf(p)), 900f));
        ink[^1].ShouldBe(p.DimText);
        ink[^2].ShouldBe(p.DimText);
    }

    // ---- the chosen edge (#430, leg 2) ----

    private static Node OneChosen(UiTheme t, M chosen, bool wrap = false)
        => Builder.Segmented<M>(Options(), chosen, _ => { }, t, new ListCursor(), "m", SegmentedLook.Neutral, wrap);

    private static Node ManyChosen(UiTheme t, IReadOnlySet<M> chosen, bool wrap = false)
        => Builder.SegmentedMany<M>(Options(), chosen, (_, _) => { }, t, new ListCursor(), "m", SegmentedLook.Neutral, wrap);

    private static List<ArrangedNode<float>> Edges(List<ArrangedNode<float>> a)
        => [.. a.Where(n => n.Node.BorderStyle is { Width: > 0f })];

    private static float FullWidth(Node n) => Engine.Measure(n, new Size<float>(2000f, 200f), new FloatCtx()).Width;

    private static void EdgeReads(UiPalette p, string form, List<ArrangedNode<float>> a, int expected)
    {
        var edges = Edges(a);
        edges.Count.ShouldBe(expected, $"{form}: edges drawn");
        foreach (var e in edges)
        {
            var ratio = RGBAColor32.ContrastRatio(e.Node.BorderStyle!.Color, p.HeaderBg);
            ratio.ShouldBeGreaterThanOrEqualTo(3f, $"{form}: chosen edge {e.Node.BorderStyle.Color} on the track is {ratio:F2}:1");
        }
    }

    [Theory]
    [MemberData(nameof(OneHuePalettes))]
    public void The_chosen_edge_reads_3_to_1_on_the_track_in_every_pixel_form(string name)
    {
        var p = PaletteNamed(name);
        var t = ThemeOf(p);
        var w = FullWidth(One(t));
        EdgeReads(p, "one-row", Arrange(One(t), 900f), 1);
        EdgeReads(p, "narrow", Arrange(One(t), w - 1f), 1);
        EdgeReads(p, "wrapped", Arrange(One(t, wrap: true), w - 1f), 1);
        EdgeReads(p, "many run", Arrange(Many(t), 900f), 1);
        EdgeReads(p, "many wrapped", Arrange(Many(t, wrap: true), FullWidth(Many(t)) - 1f), 2);
    }

    [Theory]
    [MemberData(nameof(OneHuePalettes))]
    public void The_cell_form_gets_no_edge(string name)
    {
        var t = ThemeOf(PaletteNamed(name));
        var cells = Engine.Arrange(One(t), new Rect<int>(0, 0, 80, 3), new CellCtx());
        cells.Count(n => n.Node.BorderStyle is { Width: > 0f }).ShouldBe(0);
    }

    private static List<Rect<float>> Rects(List<ArrangedNode<float>> a)
        => [.. a.Where(n => n.Node is Node.Leaf { Content: Content.Text or Content.Icon }).Select(n => n.Bounds)];

    [Theory]
    [MemberData(nameof(OneHuePalettes))]
    public void No_segment_moves_or_resizes_whichever_is_chosen_nor_against_the_Dark_bar(string name)
    {
        var t = ThemeOf(PaletteNamed(name));
        var dark = ThemeOf(NotificationsRenderTests.Dark);
        foreach (var width in new[] { 900f, FullWidth(One(t)) - 1f })
        {
            var reference = Rects(Arrange(OneChosen(dark, M.A), width));
            foreach (var c in new[] { M.A, M.B, M.C })
            {
                Rects(Arrange(OneChosen(t, c), width)).ShouldBe(reference, $"one-row/narrow at {width}, {c} chosen");
                Rects(Arrange(OneChosen(t, c, wrap: true), width)).ShouldBe(Rects(Arrange(OneChosen(dark, c, wrap: true), width)), $"wrapped at {width}, {c} chosen");
            }
        }

        foreach (var set in new[] { new HashSet<M> { M.A }, new HashSet<M> { M.C }, new HashSet<M> { M.A, M.B }, new HashSet<M> { M.A, M.C } })
        {
            Rects(Arrange(ManyChosen(t, set), 900f)).ShouldBe(Rects(Arrange(ManyChosen(dark, set), 900f)), "many");
        }
    }

    [Fact]
    public void The_first_and_last_segment_chosen_arrange_alike_in_the_overall_bar()
    {
        var t = ThemeOf(Night);
        var first = Arrange(OneChosen(t, M.A), 900f)[0].Bounds;
        Arrange(OneChosen(t, M.C), 900f)[0].Bounds.ShouldBe(first);
    }

    [Theory]
    [InlineData("dark")]
    [InlineData("light")]
    public void A_multi_hue_bar_gains_no_border_and_no_overlay(string name)
    {
        var t = ThemeOf(PaletteNamed(name));
        foreach (var node in new[] { One(t), One(t, wrap: true), Many(t), Many(t, wrap: true) })
        {
            var a = Arrange(node, 900f);
            Edges(a).Count.ShouldBe(0);
            a.Count(n => n.Node is Node.Overlay).ShouldBe(0);
        }
    }

    // ---- baseline ----

    private sealed class Widget(Renderer<RgbaImage> renderer) : PixelWidgetBase<RgbaImage>(renderer)
    {
        public Node Tree { get; set; } = Builder.Box(0, 0);

        public void Render(float width, float height)
        {
            BeginFrame();
            RenderLayout(Tree, new RectF32(0, 0, width, height), FontPath, DesignScale.One);
        }
    }

    [Fact]
    public void Baseline_night_bar()
    {
        const float width = 640f;
        const float height = 260f;
        var theme = ThemeOf(Night);
        var renderer = new RgbaImageRenderer((uint)width, (uint)height);
        renderer.Surface.Clear(Night.ContentBg);
        var widget = new Widget(renderer) { FontPath = FontPath };
        var narrowWidth = 130f;
        widget.Tree = Builder.VStack(
            Builder.Spacer().HFixed(10f),
            Builder.HStack(Builder.Spacer().WFixed(12f), One(theme)).HFixed(theme.Metrics.ButtonHeight),
            Builder.Spacer().HFixed(10f),
            Builder.HStack(Builder.Spacer().WFixed(12f), One(theme).WStar()).WFixed(narrowWidth).HFixed(theme.Metrics.ButtonHeight),
            Builder.Spacer().HFixed(10f),
            Builder.HStack(Builder.Spacer().WFixed(12f), One(theme, wrap: true).WStar()).WFixed(narrowWidth + 40f).HFixed(theme.Metrics.ButtonHeight * 3f + 16f),
            Builder.Spacer().HFixed(10f),
            Builder.HStack(Builder.Spacer().WFixed(12f), Many(theme)).HFixed(theme.Metrics.ButtonHeight)
        ).Stretch();
        widget.Render(width, height);
        CompareBaseline(renderer.Surface, "segmented_onehue_night.png");
    }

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
        {
            maxDiff = Math.Max(maxDiff, Math.Abs(img.Pixels[i] - baseline.Pixels[i]));
        }

        if (maxDiff > 2)
        {
            var actualPath = Path.ChangeExtension(baselinePath, ".actual.png");
            PngWriter.Save(actualPath, img.Pixels, img.Width, img.Height);
            Assert.Fail($"Baseline mismatch for '{name}': max diff={maxDiff}. Actual saved to '{actualPath}'.");
        }
    }
}
