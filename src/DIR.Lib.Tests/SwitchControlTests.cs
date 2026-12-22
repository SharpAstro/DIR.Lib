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
/// the sized <c>Builder.Switch</c> (DSN-1 v4): the arranged geometry of both sizes and the knob's side, that only the track is the hit,
/// locked and changing taking no press, locked and refused showing their reason, a null onToggle registering nothing, and
/// the knob colours in tianwen's Dark and Light and a one-hue Night palette, in the style and in the pixels: a style that
/// says "outlined" and a node that declares it were both right while nothing was drawn. Pixel baselines
/// switch_v4_states_dark.png (the screen's States panel) and switch_v4_sizes_themes.png (its Sizes and themes panel).
/// </summary>
public class SwitchControlTests
{
    private static readonly bool UpdateBaselines = Environment.GetEnvironmentVariable("DIR_LIB_UPDATE_BASELINES") == "1";
    private static readonly string FontPath = Path.Combine(AppContext.BaseDirectory, "Fonts", "DejaVuSans.ttf");
    private static readonly string BaselineDir = Path.Combine(AppContext.BaseDirectory, "Baselines");
    private static readonly string SourceBaselineDir = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "Baselines");

    private static RGBAColor32 Hex(int rgb) => new((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 0xff);

    private static UiTheme ThemeOf(UiPalette p) => new() { Palette = p, Metrics = new UiMetrics(14f, 6f, 28f, 24f, 28f) };

    // tianwen's three palettes as home.json draws them. Dark's BodyText is the screen's white knob, which the knob rule takes.
    private static readonly UiPalette DarkPalette = new()
    {
        ContentBg = Hex(0x101318), PanelBg = Hex(0x171b22), HeaderBg = Hex(0x1e232c), Separator = Hex(0x2a3039),
        SeparatorStrong = Hex(0x3c444f), BodyText = Hex(0xffffff), DimText = Hex(0x8b939f), Accent = Hex(0xff5e00),
        Selection = Hex(0x302820), Info = Hex(0x5aa0ff), Warn = Hex(0xffb020), Error = Hex(0xff7a70), Focus = Hex(0xff5e00),
    };

    private static readonly UiPalette LightPalette = new()
    {
        ContentBg = Hex(0xffffff), PanelBg = Hex(0xffffff), HeaderBg = Hex(0xe9edf1), Separator = Hex(0xd8dee5),
        SeparatorStrong = Hex(0xbcc5cf), BodyText = Hex(0x1c2026), DimText = Hex(0x5a626c), Accent = Hex(0xb83c00),
        Selection = Hex(0xf3e6de), Info = Hex(0x1464d2), Warn = Hex(0xaa6400), Error = Hex(0xc81e28), Focus = Hex(0xb83c00),
    };

    // No blue in any role: every colour is an orange or a red.
    private static readonly UiPalette NightPalette = new()
    {
        ContentBg = Hex(0x000000), PanelBg = Hex(0x0c0400), HeaderBg = Hex(0x180800), Separator = Hex(0x2e1200),
        SeparatorStrong = Hex(0x4d1e00), BodyText = Hex(0xff7a2e), DimText = Hex(0xb83c00), Accent = Hex(0xff6a00),
        Selection = Hex(0x2e1200), Info = Hex(0xff7a2e), Warn = Hex(0xff6a00), Error = Hex(0xff4020), Success = Hex(0xff8c00), Focus = Hex(0xff6a00),
    };

    private static readonly UiTheme Dark = ThemeOf(DarkPalette);
    private static readonly UiTheme CyanDark = ThemeOf(DarkPalette with { Accent = Hex(0x1CF2D8), Focus = Hex(0x1CF2D8) });
    private static readonly UiTheme CyanLight = ThemeOf(LightPalette with { Accent = Hex(0x1CF2D8), Focus = Hex(0x1CF2D8) });
    private static readonly UiTheme Light = ThemeOf(LightPalette);
    private static readonly UiTheme Night = ThemeOf(NightPalette);

    // ---- arranged geometry ----

    private sealed class FloatCtx(float scale = 1f) : IMeasureContext<float>
    {
        public Size<float> MeasureText(ReadOnlySpan<char> text, float fontSize) => new(text.Length * 8f, 14f);
        public float ToSurface(float designUnits) => designUnits * scale;
        public float ToSurfaceX(float designUnits) => designUnits * scale;
        public float ToSurfaceY(float designUnits) => designUnits * scale;
    }

    private static List<ArrangedNode<float>> Arrange(Node root, float scale = 1f)
        => [.. Engine.Arrange(root, new Rect<float>(0, 0, 800f, 200f), new FloatCtx(scale))];

    private static ArrangedNode<float> Track(List<ArrangedNode<float>> a)
        => a.Single(n => n.Node.Hit is HitResult.ButtonHit);

    // The knob is the round box with a fill; its ink is its background, which a hover fill can replace.
    private static ArrangedNode<float> Knob(List<ArrangedNode<float>> a, float diameter)
        => a.Single(n => n.Node is Node.Leaf { Content: Content.Box, Background: not null } && n.Node.CornerRadius == diameter / 2f);

    [Theory]
    [InlineData(SwitchSize.Regular, 40f, 22f, 18f)]
    [InlineData(SwitchSize.Small, 30f, 16f, 12f)]
    public void Both_sizes_are_the_designed_track_with_the_knob_at_the_side_the_value_says(SwitchSize size, float w, float h, float d)
    {
        // In every palette: the outline a light one gives the off knob is part of the knob, not 2 units more of it.
        foreach (var theme in new[] { Dark, Light, Night })
        {
            var off = Arrange(Builder.Switch(false, _ => { }, theme, size));
            var offTrack = Track(off).Bounds;
            offTrack.Width.ShouldBe(w);
            offTrack.Height.ShouldBe(h);
            Knob(off, d).Bounds.ShouldBe(new Rect<float>(offTrack.X + 2f, offTrack.Y + 2f, d, d));

            var on = Arrange(Builder.Switch(true, _ => { }, theme, size));
            var onTrack = Track(on).Bounds;
            Knob(on, d).Bounds.ShouldBe(new Rect<float>(onTrack.X + w - 2f - d, onTrack.Y + 2f, d, d));

            var changing = Arrange(Builder.Switch(true, _ => { }, theme, size, changing: true));
            var mid = Track(changing).Bounds;
            Knob(changing, d).Bounds.ShouldBe(new Rect<float>(mid.X + (w - d) / 2f, mid.Y + 2f, d, d));
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void The_knob_of_the_labelled_form_is_as_big_off_as_on(int which)
    {
        var theme = new[] { Dark, Light, Night }[which];
        var style = theme.Controls.SwitchOrDerived;
        var d = theme.Metrics.ButtonHeight * style.HeightScale - 2f * style.KnobInset;
        foreach (var on in new[] { false, true })
        {
            var knob = Knob(Arrange(Builder.Switch(on, _ => { }, theme, "Cooling")), d).Bounds;
            knob.Width.ShouldBe(d, on ? "on" : "off");
            knob.Height.ShouldBe(d, on ? "on" : "off");
        }
    }

    [Fact]
    public void The_track_is_fully_round_and_the_layout_does_not_move_when_asking()
    {
        var plain = Arrange(Builder.Switch(false, _ => { }, Dark, SwitchSize.Regular));
        Track(plain).Node.CornerRadius.ShouldBe(11f);
        var asking = Arrange(Builder.Switch(false, _ => { }, Dark, SwitchSize.Regular, asking: true));
        Track(asking).Bounds.ShouldBe(Track(plain).Bounds);
        asking[0].Node.BorderStyle.ShouldNotBeNull().Color.ShouldBe(DarkPalette.Warn);
        plain[0].Node.BorderStyle.ShouldBeNull();
    }

    // ---- input ----

    private sealed class Widget(Renderer<RgbaImage> renderer) : PixelWidgetBase<RgbaImage>(renderer)
    {
        public Node Tree { get; set; } = Builder.Box(0, 0);

        public void Render(float width, float height)
        {
            BeginFrame();
            RenderLayout(Tree, new RectF32(0, 0, width, height), FontPath, DesignScale.One);
        }
    }

    private sealed class Rig
    {
        private readonly RgbaImageRenderer _renderer = new(300u, 60u);

        public List<bool> Toggles { get; } = [];
        public Widget Widget { get; }
        public InputRouter Router { get; }

        public Rig(Func<Action<bool>, Node> build)
        {
            Widget = new Widget(_renderer) { FontPath = FontPath };
            Router = new InputRouter(Widget.Ui, new BackgroundTaskTracker(), static () => { }) { Widgets = () => [Widget] };
            Widget.Tree = Builder.HStack(build(Toggles.Add)).Stretch();
            Paint();
        }

        public void Paint()
        {
            Widget.Render(300f, 60f);
            Router.AfterPaint();
        }

        /// <summary>The pixels through the middle of the track, from its left edge to its right one, as drawn.</summary>
        public RGBAColor32[] MiddleOfTheTrack()
        {
            var track = Regions().Single(r => r.Result is HitResult.ButtonHit);
            var img = _renderer.Surface;
            var at = ((int)(track.Y + track.Height / 2f) * img.Width + (int)track.X) * 4;
            return [.. Enumerable.Range(0, (int)track.Width).Select(x => at + x * 4)
                .Select(i => new RGBAColor32(img.Pixels[i], img.Pixels[i + 1], img.Pixels[i + 2], img.Pixels[i + 3]))];
        }

        public void PointAtTheTrack()
        {
            var track = Regions().Single(r => r.Result is HitResult.ButtonHit);
            Router.Handle(new InputEvent.MouseMove(track.X + track.Width / 2f, track.Y + track.Height / 2f));
            Paint();
        }

        public List<ClickableRegion> Regions()
        {
            var regions = new List<ClickableRegion>();
            Widget.CollectPaintedRegions(regions);
            return regions;
        }

        public void ClickAt(float x, float y)
        {
            Router.Handle(new InputEvent.MouseDown(x, y, MouseButton.Left, InputModifier.None, 1));
            Router.Handle(new InputEvent.MouseUp(x, y, MouseButton.Left, InputModifier.None));
        }

        public void ClickCentre(ClickableRegion r) => ClickAt(r.X + r.Width / 2f, r.Y + r.Height / 2f);
    }

    [Fact]
    public void A_press_on_the_track_toggles_to_the_new_value()
    {
        var rig = new Rig(t => Builder.Switch(false, t, Dark, SwitchSize.Regular));
        rig.ClickCentre(rig.Regions().Single(r => r.Result is HitResult.ButtonHit));
        rig.Toggles.ShouldBe([true]);

        var on = new Rig(t => Builder.Switch(true, t, Dark, SwitchSize.Regular));
        on.ClickCentre(on.Regions().Single(r => r.Result is HitResult.ButtonHit));
        on.Toggles.ShouldBe([false]);
    }

    [Fact]
    public void Only_the_track_is_the_hit_a_press_on_the_state_label_does_nothing()
    {
        var rig = new Rig(t => Builder.Switch(false, t, Dark, SwitchSize.Regular, stateLabel: "One per pool"));
        var track = rig.Regions().Single(r => r.Result is HitResult.ButtonHit);
        rig.Regions().Count.ShouldBe(1);
        // The label sits right of the track: a press well beyond the track's right edge.
        rig.ClickAt(track.X + track.Width + 40f, track.Y + track.Height / 2f);
        rig.Toggles.ShouldBeEmpty();
    }

    [Fact]
    public void Locked_takes_no_press_and_shows_its_reason()
    {
        var rig = new Rig(t => Builder.Switch(true, t, Dark, SwitchSize.Regular, lockedReason: "A session is running"));
        var region = rig.Regions().Single(r => r.Result is HitResult.ButtonHit);
        region.IsDisabled.ShouldBeTrue();
        region.Tooltip.ShouldBe("A session is running");
        rig.ClickCentre(region);
        rig.Toggles.ShouldBeEmpty();
    }

    [Fact]
    public void Changing_takes_no_press()
    {
        var rig = new Rig(t => Builder.Switch(false, t, Dark, SwitchSize.Regular, changing: true));
        var region = rig.Regions().Single(r => r.Result is HitResult.ButtonHit);
        region.IsDisabled.ShouldBeTrue();
        rig.ClickCentre(region);
        rig.Toggles.ShouldBeEmpty();
    }

    [Fact]
    public void Refused_keeps_the_press_draws_an_error_edge_and_shows_its_reason()
    {
        var rig = new Rig(t => Builder.Switch(false, t, Dark, SwitchSize.Regular, refusedReason: "The focuser said no"));
        var region = rig.Regions().Single(r => r.Result is HitResult.ButtonHit);
        region.Tooltip.ShouldBe("The focuser said no");
        region.IsDisabled.ShouldBeFalse();
        Track(Arrange(Builder.Switch(false, _ => { }, Dark, SwitchSize.Regular, refusedReason: "x"))).Node.BorderStyle.ShouldNotBeNull().Color.ShouldBe(DarkPalette.Error);
        rig.ClickCentre(region);
        rig.Toggles.ShouldBe([true]);
    }

    [Fact]
    public void A_null_onToggle_is_a_display_that_registers_nothing()
    {
        var rig = new Rig(_ => Builder.Switch(true, null, Dark, SwitchSize.Regular, stateLabel: "On"));
        rig.Regions().ShouldBeEmpty();
    }

    // ---- colours ----

    [Fact]
    public void Night_is_a_one_hue_palette_and_Dark_and_Light_are_not()
    {
        NightPalette.IsOneHue.ShouldBeTrue();
        DarkPalette.IsOneHue.ShouldBeFalse();
        LightPalette.IsOneHue.ShouldBeFalse();
    }

    [Theory]
    [InlineData("dark", 0xffffff, 0xff5e00)]
    [InlineData("light", 0xffffff, 0xb83c00)]
    [InlineData("night", 0x000000, 0xff6a00)]
    public void The_on_knob_is_white_on_Dark_and_Light_and_black_on_the_one_hue_Night(string name, int knob, int track)
    {
        var theme = name switch { "dark" => Dark, "light" => Light, _ => Night };
        var style = theme.Controls.SwitchOrDerived;
        style.OnKnob.ShouldBe(Hex(knob));
        style.OnFill.ShouldBe(Hex(track));
        var arranged = Arrange(Builder.Switch(true, _ => { }, theme, SwitchSize.Regular));
        Knob(arranged, 18f).Node.Background.ShouldBe(Hex(knob));
        Track(arranged).Node.Background.ShouldBe(Hex(track));
    }

    [Fact]
    public void A_bright_accent_gets_the_darker_on_knob_and_orange_keeps_white()
    {
        var dark = CyanDark.Controls.SwitchOrDerived;
        dark.OnKnob.ShouldBe(DarkPalette.ContentBg);
        RGBAColor32.ContrastRatio(dark.OnKnob, dark.OnFill).ShouldBeGreaterThanOrEqualTo(SwitchStyle.OnKnobMinContrast);
        RGBAColor32.ContrastRatio(DarkPalette.BodyText, Hex(0x1CF2D8)).ShouldBeLessThan(SwitchStyle.OnKnobMinContrast);
        Dark.Controls.SwitchOrDerived.OnKnob.ShouldBe(DarkPalette.BodyText);
        // The hovered off knob stays light on the dark off track.
        RGBAColor32.ContrastRatio(dark.OffHoverKnobOrDerived, dark.OffHoverFill).ShouldBeGreaterThanOrEqualTo(3f);
    }

    [Fact]
    public void The_floor_is_the_boundary_between_the_lighter_and_the_darker_on_knob()
    {
        // Walk grey accents from dark to light: the knob is the lighter one exactly while it reaches the floor on the accent,
        // and the walk crosses the floor once (#402).
        var lighter = DarkPalette.BodyText.RelativeLuminance >= DarkPalette.ContentBg.RelativeLuminance ? DarkPalette.BodyText : DarkPalette.ContentBg;
        var darker = lighter == DarkPalette.BodyText ? DarkPalette.ContentBg : DarkPalette.BodyText;
        int flips = 0;
        bool? previous = null;
        for (var g = 0; g <= 255; g++)
        {
            var accent = Hex((g << 16) | (g << 8) | g);
            var knob = ThemeOf(DarkPalette with { Accent = accent }).Controls.SwitchOrDerived.OnKnob;
            var reaches = RGBAColor32.ContrastRatio(lighter, accent) >= SwitchStyle.OnKnobMinContrast;
            knob.ShouldBe(reaches ? lighter : darker);
            if (previous is { } was && was != reaches) flips++;
            previous = reaches;
        }
        flips.ShouldBe(1);
    }

    [Fact]
    public void On_a_light_palette_with_a_bright_accent_the_off_knob_still_reads_on_the_off_track()
    {
        var s = CyanLight.Controls.SwitchOrDerived;
        s.OnKnob.ShouldBe(LightPalette.BodyText);
        s.OffKnob.ShouldBe(s.OnKnob);
        RGBAColor32.ContrastRatio(s.OffKnob, s.OffFill).ShouldBeGreaterThanOrEqualTo(3f);
        RGBAColor32.ContrastRatio(s.OffHoverKnobOrDerived, s.OffHoverFill).ShouldBeGreaterThanOrEqualTo(3f);
        s.OffKnobEdge.ShouldBe(LightPalette.SeparatorStrong);
    }

    [Fact]
    public void The_off_knob_is_dim_on_a_dark_palette_and_an_outlined_on_knob_on_a_light_one()
    {
        Dark.Controls.SwitchOrDerived.OffKnob.ShouldBe(DarkPalette.DimText);
        Dark.Controls.SwitchOrDerived.OffKnobEdge.ShouldBeNull();
        Light.Controls.SwitchOrDerived.OffKnob.ShouldBe(Light.Controls.SwitchOrDerived.OnKnob);
        Light.Controls.SwitchOrDerived.OffKnobEdge.ShouldBe(LightPalette.SeparatorStrong);
        Dark.Controls.SwitchOrDerived.OffFill.ShouldBe(DarkPalette.HeaderBg);
        Dark.Controls.SwitchOrDerived.OffEdge.ShouldBe(DarkPalette.SeparatorStrong);
        Dark.Controls.SwitchOrDerived.RefusedEdge.ShouldBe(DarkPalette.Error);
        Dark.Controls.SwitchOrDerived.AskingRing.ShouldBe(DarkPalette.Warn);
    }

    [Fact]
    public void A_ControlStyles_written_without_a_switch_still_derives_one()
    {
        var styles = Dark.Controls with { Switch = null };
        styles.SwitchOrDerived.ShouldNotBeNull();
        var theme = Dark with { Controls = styles };
        Arrange(Builder.Switch(true, _ => { }, theme, SwitchSize.Regular)).Count.ShouldBeGreaterThan(0);
    }

    [Fact]
    public void The_off_knob_lightens_with_its_track_under_the_pointer_and_a_locked_one_does_not()
    {
        var style = Dark.Controls.SwitchOrDerived;
        Arrange(Builder.Switch(false, _ => { }, Dark, SwitchSize.Regular)).Single(n => n.Node.HitHoverBackground is not null)
            .Node.HitHoverBackground.ShouldBe(style.OffHoverKnobOrDerived);
        Arrange(Builder.Switch(false, _ => { }, Dark, SwitchSize.Regular, lockedReason: "Locked")).Any(n => n.Node.HitHoverBackground is not null).ShouldBeFalse();
        Arrange(Builder.Switch(true, _ => { }, Dark, SwitchSize.Regular)).Any(n => n.Node.HitHoverBackground is not null).ShouldBeFalse();
    }

    // A reserved border is whole pixels (2 at 150% and 175%) and the padding beside it is not.
    [Theory]
    [InlineData(1.25f)]
    [InlineData(1.5f)]
    [InlineData(1.75f)]
    public void An_off_knob_is_round_and_as_big_as_an_on_one_at_a_fractional_display_scale(float scale)
    {
        foreach (var theme in new[] { Dark, Light, Night })
        {
            var style = theme.Controls.SwitchOrDerived;
            var row = theme.Metrics.ButtonHeight - 2f * (theme.Metrics.FocusRingWidth + theme.Metrics.FocusRingGap);
            var labelled = theme.Metrics.ButtonHeight * style.HeightScale - 2f * style.KnobInset;
            (Func<bool, Node> Build, float Diameter, float Inset)[] forms =
            [
                (on => Builder.Switch(on, _ => { }, theme, SwitchSize.Regular), 18f, 2f),
                (on => Builder.Switch(on, _ => { }, theme, SwitchSize.Small), 12f, 2f),
                (on => Builder.Switch(on, _ => { }, theme, SwitchSize.Row), row - 4f, 2f),
                (on => Builder.Switch(on, _ => { }, theme, "Cooling"), labelled, style.KnobInset),
            ];
            foreach (var (build, d, inset) in forms)
            {
                foreach (var on in new[] { false, true })
                {
                    var arranged = Arrange(build(on), scale);
                    // The labelled form's caption carries the track's hit too, so the track is the one that is no leaf.
                    var track = arranged.Single(n => n.Node.Hit is HitResult.ButtonHit && n.Node is not Node.Leaf).Bounds;
                    var knob = Knob(arranged, d).Bounds;
                    var why = $"{d} units, {(on ? "on" : "off")}, at {scale}";
                    knob.Width.ShouldBe(d * scale, 0.001f, why);
                    knob.Height.ShouldBe(d * scale, 0.001f, why);
                    knob.Y.ShouldBe(track.Y + inset * scale, 0.001f, why);
                    (on ? track.X + track.Width - knob.X - knob.Width : knob.X - track.X).ShouldBe(inset * scale, 0.001f, why);
                }
            }
        }
    }

    // ---- the same, in the pixels ----

    [Theory]
    [InlineData(SwitchSize.Regular, 18)]
    [InlineData(SwitchSize.Small, 12)]
    public void A_light_palettes_off_knob_is_drawn_with_its_outline_and_is_as_wide_as_a_dark_ones(SwitchSize size, int d)
    {
        var light = Light.Controls.SwitchOrDerived;
        var outline = light.OffKnobEdge.ShouldNotBeNull();
        var row = new Rig(t => Builder.Switch(false, t, Light, size)).MiddleOfTheTrack();
        row[0].ShouldBe(light.OffEdge.ShouldNotBeNull(), "the track's edge");
        row[1].ShouldBe(light.OffFill, "the track between its edge and the knob");
        row[2].ShouldBe(outline, "the knob's outline, left");
        row[3..(1 + d)].ShouldAllBe(p => p == light.OffKnob);
        row[1 + d].ShouldBe(outline, "the knob's outline, right");
        row[2 + d].ShouldBe(light.OffFill, "the track after the knob");

        var dark = Dark.Controls.SwitchOrDerived;
        var plain = new Rig(t => Builder.Switch(false, t, Dark, size)).MiddleOfTheTrack();
        plain[1].ShouldBe(dark.OffFill);
        plain[2..(2 + d)].ShouldAllBe(p => p == dark.OffKnob);
        plain[2 + d].ShouldBe(dark.OffFill);
    }

    [Theory]
    [InlineData("dark")]
    [InlineData("night")]
    [InlineData("light")]
    public void The_off_knob_is_drawn_in_its_hover_ink_under_the_pointer(string name)
    {
        var theme = name switch { "dark" => Dark, "light" => Light, _ => Night };
        var style = theme.Controls.SwitchOrDerived;
        // A light palette's knob is as light as it gets, so there only the track changes and the outline has to stay.
        (style.OffHoverKnobOrDerived == style.OffKnob).ShouldBe(name == "light");

        var rig = new Rig(t => Builder.Switch(false, t, theme, SwitchSize.Regular));
        rig.MiddleOfTheTrack()[11].ShouldBe(style.OffKnob);
        rig.PointAtTheTrack();
        var row = rig.MiddleOfTheTrack();
        row[11].ShouldBe(style.OffHoverKnobOrDerived);
        row[25].ShouldBe(style.OffHoverFill);
        row[2].ShouldBe(style.OffKnobEdge ?? style.OffHoverKnobOrDerived);
    }

    // ---- row-height form (11.132) ----

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void Row_form_is_exactly_ButtonHeight_high_with_the_track_centred_and_a_knob_of_16(int which)
    {
        var theme = new[] { Dark, Light, Night }[which];
        foreach (var asking in new[] { false, true })
        {
            var sw = Builder.Switch(true, _ => { }, theme, SwitchSize.Row, asking: asking);
            var a = Arrange(Builder.VStack(sw).CrossCenter());
            var outer = a.First(n => ReferenceEquals(n.Node, sw)).Bounds;
            outer.Height.ShouldBe(theme.Metrics.ButtonHeight);
            var track = Track(a);
            track.Bounds.Height.ShouldBe(20f);
            track.Bounds.Width.ShouldBe(36f);
            (track.Bounds.Y + track.Bounds.Height / 2f).ShouldBe(outer.Y + outer.Height / 2f);
            Knob(a, 16f).Bounds.Height.ShouldBe(16f);
        }
    }

    [Fact]
    public void Row_form_and_a_Standard_Button_in_one_HStack_share_top_and_bottom()
    {
        var button = Builder.Button("Apply", ButtonKind.Standard, () => { }, Dark);
        var a = Arrange(Builder.HStack(button, Builder.Switch(false, _ => { }, Dark, SwitchSize.Row)).WithGap(8f).CrossCenter().HFixed(28f));
        var btn = a.First(n => ReferenceEquals(n.Node, button));
        var outer = a.Where(n => n.Node is Node.Stack && n.Bounds.Height == 28f && n.Bounds.X > btn.Bounds.X).First();
        outer.Bounds.Y.ShouldBe(btn.Bounds.Y);
        outer.Bounds.Height.ShouldBe(btn.Bounds.Height);
    }

    private static Node RowPanel(UiTheme t)
        => Builder.HStack(
                Builder.Button("Apply", ButtonKind.Standard, () => { }, t),
                Builder.Switch(true, _ => { }, t, SwitchSize.Row),
                Builder.Switch(false, _ => { }, t, SwitchSize.Row),
                Builder.Text(t.Palette.Accent == LightPalette.Accent ? "Light" : "Dark", t.Metrics.BaseFontSize, t.Palette.DimText).WAuto())
            .WithGap(10f).CrossCenter().Pad(14f, 0f).WFixed(300f).HFixed(48f).Bg(t.Palette.PanelBg).Radius(8f);

    [Fact]
    public void Row_height() => CompareBaseline(Draw(Dark, Builder.VStack(RowPanel(Dark), RowPanel(Light)).WithGap(10f).Pad(20f), 340, 140), "switch_row_height.png");

    // ---- baselines ----

    private static UiTheme WithTrackFills(UiTheme theme)
    {
        var s = theme.Controls.SwitchOrDerived;
        return theme with { Controls = theme.Controls with { Switch = s with { OnFill = s.OnHoverFill, OffFill = s.OffHoverFill, OffKnob = s.OffHoverKnobOrDerived } } };
    }

    private static Node Card(UiTheme theme, Node sw, string caption, float width = 120f)
        => Builder.VStack(
                Builder.HStack(Builder.Spacer().Stretch(), sw, Builder.Spacer().Stretch()).CrossCenter().WStar().HFixed(30f),
                Builder.Text(caption, 12f, theme.Palette.DimText, TextAlign.Center).WStar())
            .WithGap(10f).Pad(10f).WFixed(width).HFixed(80f).Bg(theme.Palette.PanelBg).Radius(8f);

    private static Node StatesPanel(UiTheme t)
    {
        const string list = "states";
        Node Sw(bool on, Action<bool>? f = null, SwitchSize size = SwitchSize.Regular, string? label = null, string? locked = null,
            bool changing = false, string? refused = null, HitResult? hit = null)
            => Builder.Switch(on, f ?? (_ => { }), t, size, label, locked, changing, refused, hit: hit);
        var hover = WithTrackFills(t);
        return Builder.VStack(
            Builder.HStack(
                Card(t, Sw(false), "Off"),
                Card(t, Sw(true), "On"),
                Card(t, Builder.Switch(false, _ => { }, hover, SwitchSize.Regular), "Off, hover"),
                Card(t, Builder.Switch(true, _ => { }, hover, SwitchSize.Regular), "On, hover"),
                Card(t, Sw(true, hit: new HitResult.ListItemHit(list, 0)), "Keyboard focus")).WithGap(10f).HFixed(80f),
            Builder.HStack(
                Card(t, Sw(false, locked: "A session is running"), "Off, locked"),
                Card(t, Sw(true, locked: "A session is running"), "On, locked"),
                Card(t, Sw(false, changing: true), "Changing…"),
                Card(t, Sw(false, refused: "The far end said no"), "Refused"),
                Card(t, Sw(true, label: "One per pool"), "With a state label", 250f)).WithGap(10f).HFixed(80f))
            .WithGap(10f).Pad(20f);
    }

    private static Node ThemeCard(UiTheme t, string name, float width)
        => Builder.HStack(
                Builder.Switch(true, _ => { }, t, SwitchSize.Regular),
                Builder.Switch(false, _ => { }, t, SwitchSize.Regular),
                Builder.Text(name, t.Metrics.BaseFontSize, t.Palette.DimText, TextAlign.Far).Stretch())
            .WithGap(8f).CrossCenter().Pad(14f, 0f).WFixed(width).HFixed(52f)
            .Bg(t.Palette.PanelBg).Border(t.Palette.Separator, 1f, 8f).Radius(8f);

    private static Node SizesThemesPanel(UiTheme t)
        => Builder.VStack(
            Builder.HStack(
                Builder.HStack(Builder.Switch(true, _ => { }, t, SwitchSize.Regular), Builder.Text("Regular 40 × 22: settings", t.Metrics.BaseFontSize, t.Palette.BodyText).Stretch())
                    .WithGap(12f).CrossCenter().Pad(14f, 0f).WFixed(280f).HFixed(52f).Bg(t.Palette.PanelBg).Radius(8f),
                Builder.HStack(Builder.Switch(true, _ => { }, t, SwitchSize.Small), Builder.Text("Small 30 × 16: dense rows", t.Metrics.BaseFontSize, t.Palette.BodyText).Stretch())
                    .WithGap(12f).CrossCenter().Pad(14f, 0f).WFixed(280f).HFixed(52f).Bg(t.Palette.PanelBg).Radius(8f)).WithGap(10f).HFixed(52f),
            Builder.HStack(ThemeCard(Light, "Light", 280f), ThemeCard(Night, "Night", 280f)).WithGap(10f).HFixed(52f))
            .WithGap(10f).Pad(20f);

    private static RgbaImage Draw(UiTheme theme, Node tree, int width, int height, string? focusList = null)
    {
        var renderer = new RgbaImageRenderer((uint)width, (uint)height);
        renderer.Surface.Clear(theme.Palette.ContentBg);
        var widget = new Widget(renderer) { FontPath = FontPath };
        if (focusList is not null) widget.ListCursor.Open(focusList, 0);
        widget.Tree = tree;
        widget.Render(width, height);
        return renderer.Surface;
    }

    [Fact] public void States_dark() => CompareBaseline(Draw(Dark, StatesPanel(Dark), 820, 230, "states"), "switch_v4_states_dark.png");

    [Fact] public void Sizes_and_themes() => CompareBaseline(Draw(Dark, SizesThemesPanel(Dark), 620, 164), "switch_v4_sizes_themes.png");

    private static Node KnobFloorCard(UiTheme t, string name)
    {
        var hover = WithTrackFills(t);
        Node Sw(UiTheme th, bool on) => Builder.Switch(on, _ => { }, th, SwitchSize.Regular);
        return Builder.VStack(
                Builder.Text(name, 12f, t.Palette.DimText).WStar(),
                Builder.HStack(Sw(t, true), Sw(t, false), Sw(hover, true), Sw(hover, false)).WithGap(16f).CrossCenter().HFixed(30f))
            .WithGap(8f).Pad(12f).WFixed(260f).HFixed(80f).Bg(t.Palette.PanelBg).Radius(8f);
    }

    [Fact]
    public void Knob_floor() => CompareBaseline(Draw(Dark, Builder.VStack(
        Builder.HStack(KnobFloorCard(CyanDark, "Cyan, dark: on, off, on hover, off hover"), KnobFloorCard(CyanLight, "Cyan, light")).WithGap(10f).HFixed(80f),
        Builder.HStack(KnobFloorCard(Dark, "Orange, dark"), KnobFloorCard(Light, "Orange, light")).WithGap(10f).HFixed(80f)).WithGap(10f).Pad(20f), 590, 230),
        "switch_knob_floor.png");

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
