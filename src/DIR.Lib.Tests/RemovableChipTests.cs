using System;
using System.Collections.Generic;
using System.IO;
using DIR.Lib;
using DIR.Lib.Layout;
using SharpAstro.Png;
using Shouldly;
using Xunit;

namespace DIR.Lib.Tests;

/// <summary>
/// <see cref="Builder.RemovableChip"/>: the label and the close mark as two hits (only the mark removes), the disabled
/// look, the ellipsis with the whole label as tooltip, the mark's ink at 3:1 on its rest, hover and pressed fills in the
/// dark, light and a red one-hue night palette, and pixel baselines.
/// </summary>
public class RemovableChipTests
{
    private static readonly bool UpdateBaselines = Environment.GetEnvironmentVariable("DIR_LIB_UPDATE_BASELINES") == "1";
    private static readonly string FontPath = Path.Combine(AppContext.BaseDirectory, "Fonts", "DejaVuSans.ttf");
    private static readonly string BaselineDir = Path.Combine(AppContext.BaseDirectory, "Baselines");
    private static readonly string SourceBaselineDir = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "Baselines");

    private static UiTheme ThemeOf(UiPalette p) => new() { Palette = p, Metrics = new UiMetrics(14f, 6f, 28f, 24f, 28f) };

    public static IEnumerable<object[]> Palettes()
    {
        yield return ["dark"];
        yield return ["light"];
        yield return ["onehue"];
        yield return ["night"];
    }

    private static UiTheme Named(string name) => ThemeOf(name switch
    {
        "dark" => NotificationsRenderTests.Dark,
        "light" => NotificationsRenderTests.Light,
        "onehue" => NotificationsRenderTests.OneHue,
        _ => NotificationsRenderTests.Night,
    });

    // ---- stub rig: real InputRouter, no font ----

    private sealed class StubRenderer(uint w, uint h) : RgbaImageRenderer(w, h)
    {
        public List<string> Drawn { get; } = [];

        public override (float Width, float Height) MeasureText(ReadOnlySpan<char> text, string fontFamily, float fontSize)
            => (text.Length * 8f, 14f);

        public override void DrawText(ReadOnlySpan<char> text, string fontFamily, float fontSize,
            RGBAColor32 fontColor, in RectInt layout, TextAlign horizAlign = TextAlign.Near,
            TextAlign vertAlign = TextAlign.Center)
            => Drawn.Add(text.ToString());
    }

    private sealed class TestWidget(Renderer<RgbaImage> renderer) : PixelWidgetBase<RgbaImage>(renderer)
    {
        public void Render(Node root)
        {
            BeginFrame();
            RenderLayout(root, new RectF32(0, 0, 300, 60), fontPath: "stub.ttf", scale: DesignScale.One);
        }
    }

    private sealed class Rig
    {
        private readonly StubRenderer _renderer = new(300, 60);
        private readonly TestWidget _widget;
        private readonly InputRouter _router;
        private readonly UiTheme _theme;
        public int Removes;
        public int Clicks;
        public List<string> Drawn => _renderer.Drawn;

        public Rig(UiTheme theme, string label = "Filter", string? disabledReason = null, float? maxWidth = null, bool body = true)
        {
            _theme = theme;
            var chip = Builder.RemovableChip(label, () => Removes++, theme, body ? _ => Clicks++ : null,
                disabledReason: disabledReason, maxWidth: maxWidth);
            _widget = new TestWidget(_renderer);
            _router = new InputRouter(_widget.Ui, new BackgroundTaskTracker(), static () => { }) { Widgets = () => [_widget] };
            Root = Builder.HStack(chip).HFixed(28f);
            Paint();
        }

        public Node Root { get; }

        public void Paint()
        {
            _renderer.Surface.Clear(_theme.Palette.PanelBg);
            _renderer.Drawn.Clear();
            _widget.Render(Root);
            _router.AfterPaint();
        }

        public void Press(int x)
        {
            _router.Handle(new InputEvent.MouseMove(x, 14));
            _router.Handle(new InputEvent.MouseDown(x, 14, MouseButton.Left, InputModifier.None, 1));
            _router.Handle(new InputEvent.MouseUp(x, 14, MouseButton.Left));
        }

        /// <summary>The x positions of a press that runs the body, and of one that removes.</summary>
        public (List<int> Body, List<int> Mark) Sweep()
        {
            var body = new List<int>();
            var mark = new List<int>();
            for (var x = 1; x < 299; x++)
            {
                var c = Clicks;
                var r = Removes;
                Press(x);
                if (Clicks > c) body.Add(x);
                if (Removes > r) mark.Add(x);
            }
            return (body, mark);
        }
    }

    [Fact]
    public void Two_hits_and_only_the_mark_calls_onRemove()
    {
        var rig = new Rig(Named("dark"));
        var (body, mark) = rig.Sweep();
        body.ShouldNotBeEmpty();
        mark.ShouldNotBeEmpty();
        body.ShouldNotContain(x => mark.Contains(x));
        mark.Min().ShouldBeGreaterThan(body.Min(), "the mark is at the trailing end");
        body.Max().ShouldBeLessThanOrEqualTo(mark.Max() + 5,"only the small inset follows the mark");
        rig.Removes.ShouldBe(mark.Count);
        rig.Clicks.ShouldBe(body.Count);
    }

    [Fact]
    public void A_null_onClick_leaves_the_label_with_no_hit()
    {
        var rig = new Rig(Named("dark"), body: false);
        var (body, mark) = rig.Sweep();
        body.ShouldBeEmpty();
        mark.ShouldNotBeEmpty();
    }

    [Fact]
    public void A_label_with_no_click_never_lights_and_the_cross_never_lights_the_body()
    {
        // The painter decides hover and pressed from a node's rectangle, so the fills sit only on the node that is a hit.
        var theme = Named("dark");
        var s = theme.Controls.ChipOrDerived;
        var plain = (Node.Stack)Builder.RemovableChip("Tag", () => { }, theme);
        plain.HoverBackground.ShouldBeNull();
        plain.PressedBackground.ShouldBeNull();
        plain.Background.ShouldBe(s.OffFill);
        var plainBody = plain.Children[0];
        plainBody.Hit.ShouldBeNull();
        plainBody.HoverBackground.ShouldBeNull();
        plainBody.PressedBackground.ShouldBeNull();
        plainBody.Cursor.ShouldNotBe(CursorKind.Pointer);

        var live = (Node.Stack)Builder.RemovableChip("Tag", () => { }, theme, _ => { });
        live.HoverBackground.ShouldBeNull("the whole chip never takes the body's hover, so the cross cannot light it");
        live.PressedBackground.ShouldBeNull();
        live.Children[0].HoverBackground.ShouldBe(s.OffHoverFill);
        live.Children[0].PressedBackground.ShouldBe(s.OffPressedFill);
        live.Children[0].Cursor.ShouldBe(CursorKind.Pointer);
        live.Children[1].HoverBackground.ShouldBe(s.RemoveHoverFillOrDerived);
        live.Children[1].HoverBackground.ShouldNotBe(s.OffHoverFill);
    }

    [Fact]
    public void The_hits_default_to_ButtonHits_and_the_overrides_win()
    {
        var theme = Named("dark");
        var chip = Builder.RemovableChip("Tag", () => { }, theme, _ => { });
        ((Node.Stack)chip).Children[0].Hit.ShouldBe(new HitResult.ButtonHit("Tag"));
        var custom = Builder.RemovableChip("Tag", () => { }, theme, _ => { },
            hit: new HitResult.ListItemHit("l", 1), removeHit: new HitResult.ListItemHit("l", 2));
        ((Node.Stack)custom).Children[0].Hit.ShouldBe(new HitResult.ListItemHit("l", 1));
        var mark = ((Node.Stack)chip).Children[1];
        mark.Hit.ShouldBe(new HitResult.ButtonHit("Tag:remove"));
        ((Node.Stack)custom).Children[1].Hit.ShouldBe(new HitResult.ListItemHit("l", 2));
        mark.Tooltip.ShouldBe("Remove Tag");
        mark.Cursor.ShouldBe(CursorKind.Pointer);
    }

    [Theory]
    [MemberData(nameof(Palettes))]
    public void Disabled_takes_no_press_on_either_part_and_says_why(string name)
    {
        var theme = Named(name);
        var rig = new Rig(theme, disabledReason: "Locked by the plan");
        var (body, mark) = rig.Sweep();
        body.ShouldBeEmpty(name);
        mark.ShouldBeEmpty(name);
        var chip = Builder.RemovableChip("A", () => { }, theme, _ => { }, disabledReason: "Locked by the plan");
        chip.DisabledReason.ShouldBe("Locked by the plan");
        ((Node.Stack)chip).Children[1].DisabledReason.ShouldBe("Locked by the plan");
        var s = theme.Controls.ChipOrDerived;
        var ink = s.DisabledInk ?? RGBAColor32.Mix(s.OffInk, theme.Palette.PanelBg, 0.5f); // 0.5 is Builder.DisabledInkMix (private in the library)
        // A disabled mark is meant to be dim; the pure-red night palette cannot dim and stay at 3:1, so it is not held to it.
        if (name != "night") RGBAColor32.ContrastRatio(ink, s.OffFill).ShouldBeGreaterThanOrEqualTo(3f, name + " disabled mark ink");
    }

    [Fact]
    public void A_long_label_ends_in_an_ellipsis_and_the_chip_carries_the_whole_label()
    {
        const string label = "A very long label that cannot fit the chip";
        var theme = Named("dark");
        var rig = new Rig(theme, label, maxWidth: 120f);
        rig.Drawn.ShouldNotContain(label);
        rig.Drawn.ShouldContain(t => t.EndsWith('…') && t.Length < label.Length);
        Builder.RemovableChip(label, () => { }, theme, maxWidth: 120f).Tooltip.ShouldBe(label);
        Builder.RemovableChip(label, () => { }, theme, maxWidth: 120f, tooltip: "Other").Tooltip.ShouldBe("Other");
        Builder.RemovableChip(label, () => { }, theme).Tooltip.ShouldBeNull();

        var (body, mark) = rig.Sweep();
        mark.ShouldNotBeEmpty("the mark stays reachable beside an elided label");
        (mark.Max() + 1).ShouldBeLessThanOrEqualTo(121);
    }

    [Fact]
    public void A_short_label_is_drawn_whole()
    {
        var rig = new Rig(Named("dark"), "Short", maxWidth: 200f);
        rig.Drawn.ShouldContain("Short");
    }

    [Theory]
    [MemberData(nameof(Palettes))]
    public void The_mark_ink_keeps_3_to_1_on_rest_hover_and_pressed(string name)
    {
        var s = Named(name).Controls.ChipOrDerived;
        foreach (var fill in new[] { s.OffFill, s.RemoveHoverFillOrDerived, s.RemovePressedFillOrDerived })
        {
            RGBAColor32.ContrastRatio(s.OffInk, fill).ShouldBeGreaterThanOrEqualTo(3f, $"{name} on {fill}");
        }
        s.RemoveHoverFillOrDerived.ShouldNotBe(s.OffFill, name);
        s.RemovePressedFillOrDerived.ShouldNotBe(s.OffFill, name);
        // Pure red on black has 3.46:1 of headroom, so hover and pressed meet at the 3:1 limit there; every other palette steps.
        if (name != "night") s.RemovePressedFillOrDerived.ShouldNotBe(s.RemoveHoverFillOrDerived, name);
    }

    [Theory]
    [MemberData(nameof(Palettes))]
    public void Height_is_the_button_height_and_the_chip_is_fully_round(string name)
    {
        var theme = Named(name);
        var chip = Builder.RemovableChip("Filter", () => { }, theme, _ => { });
        chip.CornerRadius.ShouldBe(theme.Metrics.ButtonHeight / 2f, name);
        chip.Height.ShouldBe(Sizing.Fixed(theme.Metrics.ButtonHeight), name);
    }

    [Fact]
    public void An_authored_style_wins_over_the_derived_fills()
    {
        var theme = Named("dark");
        var red = new RGBAColor32(200, 0, 0, 255);
        var s = theme.Controls.ChipOrDerived with { RemoveHoverFill = red, RemoveMarkScale = 0.5f };
        s.RemoveHoverFillOrDerived.ShouldBe(red);
        s.RemoveMarkScaleOrDerived.ShouldBe(0.5f);
    }

    // ---- baselines ----

    private sealed class Widget(Renderer<RgbaImage> renderer) : PixelWidgetBase<RgbaImage>(renderer)
    {
        public void Render(Node root, float w, float h)
        {
            BeginFrame();
            RenderLayout(root, new RectF32(0, 0, w, h), FontPath, DesignScale.One);
        }
    }

    private static RgbaImage Draw(UiPalette palette)
    {
        var theme = ThemeOf(palette);
        const float w = 360f, h = 150f;
        var renderer = new RgbaImageRenderer((uint)w, (uint)h);
        renderer.Surface.Clear(palette.PanelBg);
        var longLabel = "Andromeda galaxy region with a very long catalogue name";
        Node Row(Node chip) => Builder.HStack(Builder.Spacer().WFixed(12f), chip).HFixed(theme.Metrics.ButtonHeight);
        var tree = Builder.VStack(
            Builder.Spacer().HFixed(12f),
            Row(Builder.RemovableChip("M31", () => { }, theme, _ => { })),
            Builder.Spacer().HFixed(10f),
            Row(Builder.RemovableChip(longLabel, () => { }, theme, _ => { }, maxWidth: 220f)),
            Builder.Spacer().HFixed(10f),
            Row(Builder.RemovableChip("Locked tag", () => { }, theme, _ => { }, disabledReason: "Locked"))).Stretch();
        // The widget's own FontPath property (unset by default) shadows this class's static one inside Widget, so it is set here.
        new Widget(renderer) { FontPath = FontPath }.Render(tree, w, h);
        return renderer.Surface;
    }

    [Fact] public void Dark() => CompareBaseline(Draw(NotificationsRenderTests.Dark), "removable_chip_dark.png");
    [Fact] public void Light() => CompareBaseline(Draw(NotificationsRenderTests.Light), "removable_chip_light.png");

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

        maxDiff.ShouldBeLessThanOrEqualTo(2, $"Rendering of '{name}' differs from its baseline.");
    }
}
