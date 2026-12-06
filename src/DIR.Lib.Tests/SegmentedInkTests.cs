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
/// A per-segment ink on <see cref="ButtonGroupOption{T}"/> (#385): <c>Ink</c> is drawn as stated, <c>Dim</c> draws an unchosen
/// segment dimmer (4.5:1 kept on its rest, hover and pressed fills) while it stays pressable, a chosen Dim segment keeps its
/// chosen ink, and the record's constructor and Deconstruct keep their arity.
/// </summary>
public class SegmentedInkTests
{
    private enum M { A, B, C }

    private static readonly bool UpdateBaselines = Environment.GetEnvironmentVariable("DIR_LIB_UPDATE_BASELINES") == "1";
    private static readonly string FontPath = Path.Combine(AppContext.BaseDirectory, "Fonts", "DejaVuSans.ttf");
    private static readonly string BaselineDir = Path.Combine(AppContext.BaseDirectory, "Baselines");
    private static readonly string SourceBaselineDir = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "Baselines");

    private static readonly RGBAColor32 Own = new(0xff, 0x00, 0xff, 0xff);

    private static UiTheme ThemeOf(UiPalette p) => new() { Palette = p, Metrics = new UiMetrics(14f, 6f, 28f, 24f, 28f) };

    public static TheoryData<string> Palettes => new() { "dark", "light", "pale", "deep" };

    private static UiPalette PaletteNamed(string name) => name switch
    {
        "dark" => NotificationsRenderTests.Dark,
        "light" => NotificationsRenderTests.Light,
        "pale" => NotificationsRenderTests.Dark with { Accent = new(0x00, 0xe5, 0xd5, 0xff) },
        _ => NotificationsRenderTests.Light with { Accent = new(0x00, 0x63, 0xb1, 0xff) },
    };

    private static ButtonGroupOption<M>[] Options(Func<ButtonGroupOption<M>, int, ButtonGroupOption<M>>? edit = null)
    {
        ButtonGroupOption<M>[] all = [new(M.A, "Single"), new(M.B, "Side by side"), new(M.C, "Overlay")];
        return edit is null ? all : [.. all.Select((o, i) => edit(o, i))];
    }

    private static Node Build(UiTheme theme, SegmentedLook look, ButtonGroupOption<M>[] options, M selected = M.B)
        => Builder.Segmented<M>(options, selected, _ => { }, theme, new ListCursor(), "m", look);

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
        => [.. Engine.Arrange(root, new Rect<float>(0, 0, width, 40f), new FloatCtx())];

    private static RGBAColor32[] Inks<TNum>(IEnumerable<ArrangedNode<TNum>> a) where TNum : struct, System.Numerics.INumber<TNum>
        => [.. a.Where(n => n.Node is Node.Leaf { Content: Content.Text }).Select(n => ((Content.Text)((Node.Leaf)n.Node).Content).Color)];

    // ---- derived dim ink ----

    [Theory]
    [MemberData(nameof(Palettes))]
    public void Accent_dim_ink_keeps_4_5_to_1_on_every_tint_fill_and_differs_from_the_tint_ink(string name)
    {
        var s = ThemeOf(PaletteNamed(name)).Controls.SegmentedAccentOrDerived;
        var dim = s.TintDimInkOrDerived;
        foreach (var fill in new[] { s.TintFill, s.TintHoverFill, s.TintPressedFill })
        {
            RGBAColor32.ContrastRatio(dim, fill).ShouldBeGreaterThanOrEqualTo(4.5f, name);
        }

        // It differs wherever the tint ink has room above 4.5:1 on the strongest fill (pale's has almost none).
        if (RGBAColor32.ContrastRatio(s.TintInk, s.TintPressedFill) > 5.5f || name is "dark" or "light") dim.ShouldNotBe(s.TintInk, name);
        (s with { TintDimInk = Own }).TintDimInkOrDerived.ShouldBe(Own);
    }

    [Theory]
    [MemberData(nameof(Palettes))]
    public void Neutral_dim_ink_is_dimmer_than_DimText_and_keeps_4_5_to_1_on_the_track(string name)
    {
        var p = PaletteNamed(name);
        var ink = Inks(Arrange(Build(ThemeOf(p), SegmentedLook.Neutral, Options((o, i) => i == 0 ? o with { Dim = true } : o)), 900f));
        RGBAColor32.ContrastRatio(ink[0], p.HeaderBg).ShouldBeGreaterThanOrEqualTo(4.5f, name);
        if (RGBAColor32.ContrastRatio(p.DimText, p.HeaderBg) > 4.6f) ink[0].ShouldNotBe(p.DimText, name);
    }

    [Theory]
    [InlineData("dark")]
    [InlineData("light")]
    public void Neutral_dim_ink_differs_from_DimText_on_the_shipped_palettes(string name)
    {
        var p = PaletteNamed(name);
        var ink = Inks(Arrange(Build(ThemeOf(p), SegmentedLook.Neutral, Options((o, i) => i == 0 ? o with { Dim = true } : o)), 900f));
        ink[0].ShouldNotBe(p.DimText, name);
        RGBAColor32.ContrastRatio(ink[0], p.HeaderBg).ShouldBeGreaterThanOrEqualTo(4.5f, name);
    }

    [Theory]
    [InlineData(SegmentedLook.Accent)]
    [InlineData(SegmentedLook.Neutral)]
    public void SegmentedMany_wrapped_dims_an_unchosen_segment_and_keeps_a_chosen_one(SegmentedLook look)
    {
        var theme = ThemeOf(NotificationsRenderTests.Dark);
        HashSet<M> chosen = [M.A];
        var presses = new List<M>();
        Node Make(Func<ButtonGroupOption<M>, int, ButtonGroupOption<M>>? edit)
            => Builder.SegmentedMany<M>(Options(edit), chosen, (m, _) => presses.Add(m), theme, new ListCursor(), "m", look, wrap: true);
        var plain = Inks(Arrange(Make(null), 900f));
        var dimmed = Arrange(Make((o, i) => i != 1 ? o with { Dim = true } : o), 900f);
        var after = Inks(dimmed);
        after[0].ShouldBe(plain[0]);
        after[1].ShouldBe(plain[1]);
        after[2].ShouldNotBe(plain[2]);
        var cells = dimmed.Where(n => n.Node.Hit is HitResult.ListItemHit).ToList();
        cells[0].Node.OnClick.ShouldNotBeNull();
        cells[2].Node.OnClick.ShouldNotBeNull();
        cells.ShouldAllBe(n => n.Node.DisabledReason == null);
    }

    [Theory]
    [InlineData(SegmentedLook.Accent)]
    [InlineData(SegmentedLook.Neutral)]
    public void A_locked_bar_still_draws_an_own_ink_as_stated(SegmentedLook look)
    {
        var theme = ThemeOf(NotificationsRenderTests.Dark);
        var tree = Builder.Segmented<M>(Options((o, i) => i == 2 ? o with { Ink = Own } : o), M.B, _ => { }, theme, new ListCursor(), "m", look, lockedReason: "locked");
        Inks(Arrange(tree, 900f))[2].ShouldBe(Own);
    }

    // ---- what is drawn ----

    [Theory]
    [InlineData(SegmentedLook.Accent)]
    [InlineData(SegmentedLook.Neutral)]
    public void Dim_draws_an_unchosen_segment_dimmer_but_a_chosen_one_keeps_its_ink_and_both_stay_pressable(SegmentedLook look)
    {
        var theme = ThemeOf(NotificationsRenderTests.Dark);
        var plain = Arrange(Build(theme, look, Options()), 900f);
        var dimmed = Arrange(Build(theme, look, Options((o, i) => i != 1 ? o with { Dim = true } : o), M.A), 900f);
        // Selected A (Dim, chosen): ink unchanged. C (Dim, unchosen) differs or stays at the floor; B is untouched.
        var before = Inks(Arrange(Build(theme, look, Options(), M.A), 900f));
        var after = Inks(dimmed);
        after[0].ShouldBe(before[0]);
        after[1].ShouldBe(before[1]);
        after[2].ShouldNotBe(before[2]);

        var cells = dimmed.Where(n => n.Node.Hit is HitResult.ListItemHit).ToList();
        cells.Count.ShouldBe(3);
        cells.ShouldAllBe(n => n.Node.DisabledReason == null);
        cells[2].Node.OnClick.ShouldNotBeNull();
        plain.Count.ShouldBe(dimmed.Count);
    }

    [Theory]
    [InlineData(SegmentedLook.Accent)]
    [InlineData(SegmentedLook.Neutral)]
    public void Ink_is_drawn_as_stated_chosen_or_not_and_wins_over_dim(SegmentedLook look)
    {
        var theme = ThemeOf(NotificationsRenderTests.Dark);
        var ink = Inks(Arrange(Build(theme, look, Options((o, i) => i != 2 ? o with { Ink = Own, Dim = true } : o)), 900f));
        ink[0].ShouldBe(Own);
        ink[1].ShouldBe(Own);
        ink[2].ShouldNotBe(Own);
    }

    [Theory]
    [InlineData(SegmentedLook.Accent)]
    [InlineData(SegmentedLook.Neutral)]
    public void The_cell_form_honours_both(SegmentedLook look)
    {
        var theme = ThemeOf(NotificationsRenderTests.Dark);
        var tree = Build(theme, look, Options((o, i) => i == 0 ? o with { Ink = Own } : i == 2 ? o with { Dim = true } : o));
        var cells = Inks(Engine.Arrange(tree, new Rect<int>(0, 0, 80, 3), new CellCtx()).ToList());
        var plain = Inks(Engine.Arrange(Build(theme, look, Options()), new Rect<int>(0, 0, 80, 3), new CellCtx()).ToList());
        cells[0].ShouldBe(Own);
        cells[1].ShouldBe(plain[1]);
        if (look == SegmentedLook.Accent) cells[2].ShouldNotBe(plain[2]);
    }

    [Fact]
    public void ButtonGroup_draws_the_option_ink_over_the_style_content()
    {
        var style = new ButtonGroupStyle(new(1, 2, 3, 255), null, new(250, 250, 250, 255), new(200, 200, 200, 255), new(9, 9, 9, 255));
        ButtonGroupOption<M>[] options = [new(M.A, "A") { Ink = Own }, new(M.B, "B")];
        var ink = Inks(Arrange(Builder.ButtonGroup<M>(options, M.B, _ => { }, style), 300f));
        ink[0].ShouldBe(Own);
        ink[1].ShouldBe(style.SelectedContent);
    }

    [Fact]
    public void ButtonGroupOption_keeps_its_three_parameter_constructor_and_deconstruct()
    {
        var type = typeof(ButtonGroupOption<M>);
        type.GetConstructors().Any(c => c.GetParameters().Length == 3).ShouldBeTrue();
        type.GetConstructors().Any(c => c.GetParameters().Length > 3).ShouldBeFalse();
        type.GetMethod("Deconstruct")!.GetParameters().Length.ShouldBe(3);
        type.GetProperty(nameof(ButtonGroupOption<M>.Ink))!.SetMethod!.ReturnParameter.GetRequiredCustomModifiers().ShouldNotBeEmpty();
        type.GetProperty(nameof(ButtonGroupOption<M>.Dim))!.SetMethod!.ReturnParameter.GetRequiredCustomModifiers().ShouldNotBeEmpty();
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

    private static RgbaImage Draw(UiTheme theme, SegmentedLook look)
    {
        const float width = 640f;
        var renderer = new RgbaImageRenderer((uint)width, 56u);
        renderer.Surface.Clear(theme.Palette.ContentBg);
        var widget = new Widget(renderer) { FontPath = FontPath };
        var options = Options((o, i) => i == 2 ? o with { Dim = true } : o);
        widget.Tree = Builder.VStack(
            Builder.Spacer().HFixed(12f),
            Builder.HStack(Builder.Spacer().WFixed(12f), Build(theme, look, options), Builder.Spacer().WFixed(12f)).HFixed(theme.Metrics.ButtonHeight)
        ).Stretch();
        widget.Render(width, 56f);
        return renderer.Surface;
    }

    [Theory]
    [InlineData(SegmentedLook.Accent, "dark", "segmented_ink_accent_dark.png")]
    [InlineData(SegmentedLook.Accent, "light", "segmented_ink_accent_light.png")]
    [InlineData(SegmentedLook.Neutral, "dark", "segmented_ink_neutral_dark.png")]
    [InlineData(SegmentedLook.Neutral, "light", "segmented_ink_neutral_light.png")]
    public void Baseline(SegmentedLook look, string palette, string file)
        => CompareBaseline(Draw(ThemeOf(PaletteNamed(palette)), look), file);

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
