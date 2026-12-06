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
/// The accent form of <see cref="Builder.Segmented{T}(ReadOnlySpan{ButtonGroupOption{T}}, T, Action{T}?, UiTheme, ListCursor, string, SegmentedLook, string?, bool, float)"/>
/// (#380): ink at 4.5:1 on the chosen fill and on every tint fill, divider and edge at 3:1, the bar
/// <see cref="UiMetrics.ButtonHeight"/> tall with a radius of half of it, one row on a cell grid, and pixel baselines of 2, 3 and 5
/// segments wide and narrow in a dark and a light palette. Neutral stays the default, so the neutral overloads draw as before.
/// </summary>
public class SegmentedAccentTests
{
    private enum M { A, B, C, D, E }

    private static readonly bool UpdateBaselines = Environment.GetEnvironmentVariable("DIR_LIB_UPDATE_BASELINES") == "1";
    private static readonly string FontPath = Path.Combine(AppContext.BaseDirectory, "Fonts", "DejaVuSans.ttf");
    private static readonly string BaselineDir = Path.Combine(AppContext.BaseDirectory, "Baselines");
    private static readonly string SourceBaselineDir = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "Baselines");

    private static UiTheme ThemeOf(UiPalette p) => new() { Palette = p, Metrics = new UiMetrics(14f, 6f, 28f, 24f, 28f) };

    public static TheoryData<string> Palettes => new() { "dark", "light", "pale", "deep" };

    private static UiPalette PaletteNamed(string name) => name switch
    {
        "dark" => NotificationsRenderTests.Dark,
        "light" => NotificationsRenderTests.Light,
        "pale" => NotificationsRenderTests.Dark with { Accent = new(0x00, 0xe5, 0xd5, 0xff) },
        _ => NotificationsRenderTests.Light with { Accent = new(0x00, 0x63, 0xb1, 0xff) },
    };

    private static ButtonGroupOption<M>[] Options(int count)
    {
        ButtonGroupOption<M>[] all =
        [
            new(M.A, "Single", IconKind.OpenInPage),
            new(M.B, "Side by side", IconKind.CompareSideBySide),
            new(M.C, "Overlay", IconKind.CompareOverlay),
            new(M.D, "Slider", IconKind.CompareSlider),
            new(M.E, "Flicker", IconKind.Refresh),
        ];
        return [.. all.Take(count)];
    }

    private static Node Build(UiTheme theme, int count, M selected, Action<M>? onSelect = null)
        => Builder.Segmented<M>(Options(count), selected, onSelect ?? (_ => { }), theme, new ListCursor(), "m", SegmentedLook.Accent);

    private sealed class FloatCtx : IMeasureContext<float>
    {
        public Size<float> MeasureText(ReadOnlySpan<char> text, float fontSize) => new(text.Length * 8f, 14f);
        public float ToSurface(float designUnits) => designUnits;
        public float ToSurfaceX(float designUnits) => designUnits;
        public float ToSurfaceY(float designUnits) => designUnits;
    }

    private static List<ArrangedNode<float>> Arrange(Node root, float width)
        => [.. Engine.Arrange(root, new Rect<float>(0, 0, width, 40f), new FloatCtx())];

    // ---- contrast of what is painted ----

    [Theory]
    [MemberData(nameof(Palettes))]
    public void Ink_reads_on_the_chosen_fill_and_on_every_tint_fill_and_the_lines_hold_3_to_1(string name)
    {
        var p = PaletteNamed(name);
        var s = ThemeOf(p).Controls.SegmentedAccentOrDerived;
        RGBAColor32.ContrastRatio(s.ChosenInk, s.ChosenFill).ShouldBeGreaterThanOrEqualTo(4.5f);
        s.ChosenFill.ShouldBe(p.Accent);
        s.ChosenInk.ShouldBe(p.InkOn(p.Accent));
        foreach (var fill in new[] { s.TintFill, s.TintHoverFill, s.TintPressedFill })
        {
            RGBAColor32.ContrastRatio(s.TintInk, fill).ShouldBeGreaterThanOrEqualTo(4.5f, name);
        }

        RGBAColor32.ContrastRatio(s.Divider, s.TintFill).ShouldBeGreaterThanOrEqualTo(3f, name);
        RGBAColor32.ContrastRatio(s.Edge, p.ContentBg).ShouldBeGreaterThanOrEqualTo(3f, name);
    }

    [Theory]
    [MemberData(nameof(Palettes))]
    public void The_built_tree_paints_those_colours(string name)
    {
        var theme = ThemeOf(PaletteNamed(name));
        var s = theme.Controls.SegmentedAccentOrDerived;
        var tree = Build(theme, 3, M.B);
        tree.Background.ShouldBe(s.TintFill);
        tree.BorderStyle.ShouldNotBeNull().Color.ShouldBe(s.Edge);

        var a = Arrange(tree, 900f);
        var cells = a.Where(n => n.Node.Hit is HitResult.ListItemHit).ToList();
        cells.Count.ShouldBe(3);
        cells[1].Node.Background.ShouldBe(s.ChosenFill);
        foreach (var i in new[] { 0, 2 })
        {
            cells[i].Node.Background.ShouldBeNull();
            cells[i].Node.HoverBackground.ShouldBe(s.TintHoverFill);
            cells[i].Node.PressedBackground.ShouldBe(s.TintPressedFill);
        }

        var texts = a.Where(n => n.Node is Node.Leaf { Content: Content.Text }).ToList();
        texts.Count.ShouldBe(3);
        for (var i = 0; i < 3; i++)
        {
            var ink = ((Content.Text)((Node.Leaf)texts[i].Node).Content).Color;
            ink.ShouldBe(i == 1 ? s.ChosenInk : s.TintInk);
        }

        // A divider in the ring colour between every two segments (one choice, so no run): n - 1 of them.
        a.Count(n => n.Node.Background == s.Edge && n.Node.Hit is null && n.Bounds.Width == s.LineWidth).ShouldBe(2);
        Arrange(Build(theme, 3, M.A), 900f).Count(n => n.Node.Background == s.Edge && n.Node.Hit is null && n.Bounds.Width == s.LineWidth).ShouldBe(2);
        Arrange(Build(theme, 5, M.C), 900f).Count(n => n.Node.Background == s.Edge && n.Node.Hit is null && n.Bounds.Width == s.LineWidth).ShouldBe(4);
    }

    // ---- height and radius ----

    [Theory]
    [MemberData(nameof(Palettes))]
    public void The_bar_is_one_button_tall_and_fully_round(string name)
    {
        var theme = ThemeOf(PaletteNamed(name));
        var tree = Build(theme, 3, M.A);
        var half = theme.Metrics.ButtonHeight / 2f;
        tree.CornerRadius.ShouldBe(half);
        tree.BorderStyle.ShouldNotBeNull().Radius.ShouldBe(half);
        Arrange(Builder.HStack(tree).HFixed(theme.Metrics.ButtonHeight), 900f).First(n => n.Node.BorderStyle is not null).Bounds.Height.ShouldBe(theme.Metrics.ButtonHeight);
        // The segments fill the bar edge to edge: only the first and last are rounded, with the bar's inner radius.
        var segments = Arrange(tree, 900f).Where(n => n.Node.Hit is HitResult.ListItemHit).ToList();
        var inner = half - theme.Controls.SegmentedAccentOrDerived.LineWidth;
        segments[0].Node.CornerRadius.ShouldBe(inner);
        segments[1].Node.CornerRadius.ShouldBe(0f);
        segments[2].Node.CornerRadius.ShouldBe(inner);
    }

    [Theory]
    [InlineData(3, 0, false)]
    [InlineData(3, 2, false)]
    [InlineData(5, 2, true)]
    [InlineData(2, 1, true)]
    public void The_segments_span_the_bars_full_inner_height_and_width(int count, int chosenIndex, bool fillTrack)
    {
        var theme = ThemeOf(NotificationsRenderTests.Dark);
        var tree = Builder.Segmented<M>(Options(count), (M)chosenIndex, _ => { }, theme, new ListCursor(), "m", SegmentedLook.Accent, fillTrack: fillTrack);
        var a = Arrange(tree, 900f);
        var bar = a.First(n => n.Node.BorderStyle is not null).Bounds;
        var line = theme.Controls.SegmentedAccentOrDerived.LineWidth;
        var segs = a.Where(n => n.Node.Hit is HitResult.ListItemHit).Select(n => n.Bounds).ToList();
        segs.Count.ShouldBe(count);
        foreach (var r in segs)
        {
            r.Y.ShouldBe(bar.Y + line);
            r.Height.ShouldBe(bar.Height - 2 * line);
        }

        segs[0].X.ShouldBe(bar.X + line);
        if (fillTrack)
        {
            (segs[^1].X + segs[^1].Width).ShouldBe(bar.X + bar.Width - line);
            var w = segs.Select(r => r.Width).ToList();
            (w.Max() - w.Min()).ShouldBeLessThanOrEqualTo(1f);
        }
    }

    [Fact]
    public void Neutral_stays_the_default_and_matches_the_overloads_without_a_look()
    {
        var theme = ThemeOf(NotificationsRenderTests.Dark);
        var plain = Builder.Segmented<M>(Options(3), M.B, _ => { }, theme, new ListCursor(), "m");
        var neutral = Builder.Segmented<M>(Options(3), M.B, _ => { }, theme, new ListCursor(), "m", SegmentedLook.Neutral);
        plain.Background.ShouldBe(neutral.Background);
        plain.CornerRadius.ShouldBe(neutral.CornerRadius);
        plain.Background.ShouldBe(theme.Palette.HeaderBg);
    }

    [Fact]
    public void A_locked_accent_bar_draws_the_neutral_locked_look()
    {
        var theme = ThemeOf(NotificationsRenderTests.Dark);
        var tree = Builder.Segmented<M>(Options(3), M.B, _ => { }, theme, new ListCursor(), "m", SegmentedLook.Accent, "Not now");
        tree.Background.ShouldBe(theme.Palette.PanelBg);
    }

    // ---- cell form ----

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

    [Theory]
    [MemberData(nameof(Palettes))]
    public void On_cells_it_is_one_row_with_the_chosen_segment_in_the_accent(string name)
    {
        var theme = ThemeOf(PaletteNamed(name));
        var s = theme.Controls.SegmentedAccentOrDerived;
        var tree = Build(theme, 3, M.B);
        tree.CellForm.ShouldNotBeNull();
        var a = Engine.Arrange(tree, new Rect<int>(0, 0, 80, 3), new CellCtx()).ToList();
        var segs = a.Where(n => n.Node.Hit is HitResult.ListItemHit).ToList();
        segs.Count.ShouldBe(3);
        segs.ShouldAllBe(n => n.Bounds.Height == 1);
        segs.Select(n => n.Bounds.Y).Distinct().Count().ShouldBe(1);
        segs[1].Node.Background.ShouldBe(s.ChosenFill);
        segs[0].Node.Background.ShouldBe(s.TintFill);
        segs[2].Node.Background.ShouldBe(s.TintFill);
        var chosenText = a.Where(n => n.Node is Node.Leaf { Content: Content.Text }).ElementAt(1);
        ((Content.Text)((Node.Leaf)chosenText.Node).Content).Color.ShouldBe(s.ChosenInk);
    }

    // ---- baselines ----

    private sealed class Widget(Renderer<RgbaImage> renderer) : PixelWidgetBase<RgbaImage>(renderer)
    {
        public Node Tree { get; set; } = Builder.Box(0, 0);

        public void Render(float width, float height)
        {
            BeginFrame();
            RenderLayout(Tree, new RectF32(0, 0, width, height), FontPath, DesignScale.One);
        }
    }

    private static RgbaImage Draw(UiTheme theme, int count, M selected, float width)
    {
        var renderer = new RgbaImageRenderer((uint)width, 56u);
        renderer.Surface.Clear(theme.Palette.ContentBg);
        var widget = new Widget(renderer) { FontPath = FontPath };
        widget.Tree = Builder.VStack(
            Builder.Spacer().HFixed(12f),
            Builder.HStack(Builder.Spacer().WFixed(12f), Build(theme, count, selected), Builder.Spacer().WFixed(12f)).HFixed(theme.Metrics.ButtonHeight)
        ).Stretch();
        widget.Render(width, 56f);
        return renderer.Surface;
    }

    // Wide fits the words; narrow (230) drops them for the icon-only form.
    [Theory]
    [InlineData("dark", 2, 520f, "segmented_accent_dark_2_wide.png")]
    [InlineData("dark", 3, 640f, "segmented_accent_dark_3_wide.png")]
    [InlineData("dark", 5, 860f, "segmented_accent_dark_5_wide.png")]
    [InlineData("dark", 2, 120f, "segmented_accent_dark_2_narrow.png")]
    [InlineData("dark", 3, 160f, "segmented_accent_dark_3_narrow.png")]
    [InlineData("dark", 5, 230f, "segmented_accent_dark_5_narrow.png")]
    [InlineData("light", 2, 520f, "segmented_accent_light_2_wide.png")]
    [InlineData("light", 3, 640f, "segmented_accent_light_3_wide.png")]
    [InlineData("light", 5, 860f, "segmented_accent_light_5_wide.png")]
    [InlineData("light", 2, 120f, "segmented_accent_light_2_narrow.png")]
    [InlineData("light", 3, 160f, "segmented_accent_light_3_narrow.png")]
    [InlineData("light", 5, 230f, "segmented_accent_light_5_narrow.png")]
    [InlineData("pale", 2, 520f, "segmented_accent_pale_2_wide.png")]
    [InlineData("pale", 3, 640f, "segmented_accent_pale_3_wide.png")]
    [InlineData("pale", 5, 860f, "segmented_accent_pale_5_wide.png")]
    [InlineData("pale", 2, 120f, "segmented_accent_pale_2_narrow.png")]
    [InlineData("pale", 3, 160f, "segmented_accent_pale_3_narrow.png")]
    [InlineData("pale", 5, 230f, "segmented_accent_pale_5_narrow.png")]
    [InlineData("deep", 2, 520f, "segmented_accent_deep_2_wide.png")]
    [InlineData("deep", 3, 640f, "segmented_accent_deep_3_wide.png")]
    [InlineData("deep", 5, 860f, "segmented_accent_deep_5_wide.png")]
    [InlineData("deep", 2, 120f, "segmented_accent_deep_2_narrow.png")]
    [InlineData("deep", 3, 160f, "segmented_accent_deep_3_narrow.png")]
    [InlineData("deep", 5, 230f, "segmented_accent_deep_5_narrow.png")]
    public void Baseline(string palette, int count, float width, string file)
        => CompareBaseline(Draw(ThemeOf(PaletteNamed(palette)), count, M.B, width), file);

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
