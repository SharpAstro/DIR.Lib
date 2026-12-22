using System;
using System.Collections.Generic;
using System.Linq;
using DIR.Lib;
using DIR.Lib.Layout;
using Shouldly;
using Xunit;

namespace DIR.Lib.Tests;

/// <summary>
/// <see cref="ButtonStyle.Tinted"/> and the <see cref="Builder.Button(string, ButtonStyle, Action, UiTheme, IconKind?, bool, string?, string?, HitResult?)"/>
/// overload: the derived ink reads at 4.5:1 on rest, hover and pressed over a spread of host fills on every theme
/// <see cref="ButtonKindsTests"/> uses, the style's fills are painted through real <see cref="InputRouter"/> events, a disabled
/// pill is flat and says why, and a pill and a Standard button on one row share one height and middle.
/// </summary>
public class TintedButtonTests
{
    private static readonly RGBAColor32 Teal = new(0x00, 0xe5, 0xd5, 0xff);
    private static readonly RGBAColor32 Blue = new(0x00, 0x63, 0xb1, 0xff);

    private static UiTheme ThemeOf(UiPalette p) => new() { Palette = p, Metrics = new UiMetrics(14f, 6f, 28f, 24f, 28f) };

    public static IEnumerable<object[]> Themes()
    {
        foreach (var accent in new[] { Teal, Blue })
        {
            yield return [ThemeOf(NotificationsRenderTests.Dark with { Accent = accent }), "dark"];
            yield return [ThemeOf(NotificationsRenderTests.Light with { Accent = accent }), "light"];
        }
    }

    // (rest, hover) pairs a host might give: light, mid, dark, saturated green, amber and red.
    private static readonly (string Name, RGBAColor32 Fill, RGBAColor32 Hover)[] HostFills =
    [
        ("light", new(0xe8, 0xe8, 0xe8, 0xff), new(0xd8, 0xd8, 0xd8, 0xff)),
        ("mid", new(0x80, 0x80, 0x80, 0xff), new(0x90, 0x90, 0x90, 0xff)),
        ("dark", new(0x20, 0x20, 0x24, 0xff), new(0x30, 0x30, 0x36, 0xff)),
        ("green", new(0x00, 0xc0, 0x40, 0xff), new(0x10, 0xd0, 0x50, 0xff)),
        ("amber", new(0xff, 0xb0, 0x00, 0xff), new(0xff, 0xc0, 0x20, 0xff)),
        ("red", new(0xd0, 0x20, 0x20, 0xff), new(0xd8, 0x28, 0x28, 0xff)),
    ];

    public static IEnumerable<object[]> ThemesAndFills()
    {
        foreach (var t in Themes())
        {
            for (var i = 0; i < HostFills.Length; i++) yield return [t[0], t[1], i];
        }
    }

    [Theory]
    [MemberData(nameof(ThemesAndFills))]
    public void Tinted_ink_reads_at_4_5_to_1_on_rest_hover_and_pressed(UiTheme theme, string name, int fillIndex)
    {
        var (fillName, rest, hover) = HostFills[fillIndex];
        var s = ButtonStyle.Tinted(rest, hover, theme.Palette, theme.Metrics);
        s.RestFill.ShouldBe(rest);
        s.HoverFill.ShouldBe(hover);
        s.Edge.ShouldBeNull();
        s.Radius.ShouldBe(theme.Metrics.ButtonHeight / 2f);
        foreach (var fill in new[] { rest, s.HoverFill, s.PressedFill })
        {
            RGBAColor32.ContrastRatio(s.Ink, fill).ShouldBeGreaterThanOrEqualTo(4.5f, $"{name} {fillName} on {fill}");
        }
    }

    [Theory]
    [MemberData(nameof(Themes))]
    public void A_given_pressed_fill_wins_and_ink_reads_on_it(UiTheme theme, string name)
    {
        var pressed = new RGBAColor32(0xc8, 0xc8, 0xc8, 0xff);
        var s = ButtonStyle.Tinted(HostFills[0].Fill, HostFills[0].Hover, theme.Palette, theme.Metrics, pressed);
        s.PressedFill.ShouldBe(pressed, name);
        RGBAColor32.ContrastRatio(s.Ink, pressed).ShouldBeGreaterThanOrEqualTo(4.5f, name);
    }

    [Theory]
    [MemberData(nameof(Themes))]
    public void The_themed_status_and_lit_kinds_are_pills_and_read(UiTheme theme, string name)
    {
        var c = theme.Controls;
        foreach (var s in new[] { c.PassOrDerived, c.PendingOrDerived, c.FailOrDerived, c.LitOrDerived })
        {
            s.Radius.ShouldBe(theme.Metrics.ButtonHeight / 2f, name);
            foreach (var fill in new[] { s.RestFill!.Value, s.HoverFill, s.PressedFill })
            {
                RGBAColor32.ContrastRatio(s.Ink, fill).ShouldBeGreaterThanOrEqualTo(4.5f, name);
            }
        }

        c.LitOrDerived.RestFill.ShouldBe(theme.Palette.Accent, name);
        c.LitOrDerived.Ink.ShouldBe(theme.Palette.InkOn(theme.Palette.Accent), name);
    }

    // Every palette the tests draw tinted pills in, the render baselines' one-hue palette included.
    public static IEnumerable<object[]> AllThemes()
    {
        foreach (var t in Themes()) yield return t;
        yield return [ThemeOf(NotificationsRenderTests.OneHue), "onehue"];
    }

    [Theory]
    [MemberData(nameof(AllThemes))]
    public void A_disabled_pill_reads_at_3_to_1_on_its_fill_and_is_dimmer_than_rest(UiTheme theme, string name)
    {
        var c = theme.Controls;
        var styles = new List<(string, ButtonStyle)>
        {
            ("pass", c.PassOrDerived), ("pending", c.PendingOrDerived), ("fail", c.FailOrDerived), ("lit", c.LitOrDerived),
            ("accent", c.Accent),
            // The host-tinted purple of TintedButtonRenderTests.
            ("purple", ButtonStyle.Tinted(new RGBAColor32(120, 90, 200, 255), new RGBAColor32(140, 110, 220, 255), theme.Palette, theme.Metrics)),
        };
        foreach (var (_, rest, hover) in HostFills) styles.Add(("host", ButtonStyle.Tinted(rest, hover, theme.Palette, theme.Metrics)));

        foreach (var (kind, s) in styles)
        {
            var fill = s.RestFill!.Value;
            var disabled = s.DisabledInk!.Value;
            var dim = RGBAColor32.ContrastRatio(disabled, fill);
            dim.ShouldBeGreaterThanOrEqualTo(3f, $"{name} {kind} disabled {disabled} on {fill}");
            dim.ShouldBeLessThan(RGBAColor32.ContrastRatio(s.Ink, fill), $"{name} {kind}: disabled ink is dimmer than rest");
        }
    }

    // ---- states through real events ----

    private sealed class StubRenderer(uint w, uint h) : RgbaImageRenderer(w, h)
    {
        public override (float Width, float Height) MeasureText(ReadOnlySpan<char> text, string fontFamily, float fontSize)
            => (text.Length * 8f, 14f);

        public override void DrawText(ReadOnlySpan<char> text, string fontFamily, float fontSize,
            RGBAColor32 fontColor, in RectInt layout, TextAlign horizAlign = TextAlign.Near,
            TextAlign vertAlign = TextAlign.Center)
        { }
    }

    private sealed class TestWidget(Renderer<RgbaImage> renderer) : PixelWidgetBase<RgbaImage>(renderer)
    {
        public void Render(Node root)
        {
            BeginFrame();
            RenderLayout(root, new RectF32(0, 0, 200, 60), fontPath: "stub.ttf", scale: DesignScale.One);
        }
    }

    private sealed class Rig
    {
        private readonly StubRenderer _renderer = new(200, 60);
        private readonly TestWidget _widget;
        private readonly InputRouter _router;
        private readonly Node _root;
        private readonly RGBAColor32 _ground;
        public int Clicks;

        public Rig(UiTheme theme, ButtonStyle style, string? disabledReason = null)
        {
            _ground = theme.Palette.PanelBg;
            _root = Builder.HStack(Builder.Button("Save", style, () => Clicks++, theme, disabledReason: disabledReason)).HFixed(28f);
            _widget = new TestWidget(_renderer);
            _router = new InputRouter(_widget.Ui, new BackgroundTaskTracker(), static () => { }) { Widgets = () => [_widget] };
            Paint();
        }

        public void Paint()
        {
            _renderer.Surface.Clear(_ground);
            _widget.Render(_root);
            _router.AfterPaint();
        }

        // Mid-height, 14 units in: inside the pill's round end, clear of the (undrawn) text.
        public RGBAColor32 Fill()
        {
            var img = _renderer.Surface;
            var i = (14 * img.Width + 14) * 4;
            return new RGBAColor32(img.Pixels[i], img.Pixels[i + 1], img.Pixels[i + 2], img.Pixels[i + 3]);
        }

        public void Move() => _router.Handle(new InputEvent.MouseMove(14, 14));
        public void Down() => _router.Handle(new InputEvent.MouseDown(14, 14, MouseButton.Left, InputModifier.None, 1));
        public void Up() => _router.Handle(new InputEvent.MouseUp(14, 14, MouseButton.Left));
    }

    [Theory]
    [MemberData(nameof(Themes))]
    public void The_style_overload_paints_rest_hover_and_pressed_and_a_click_runs(UiTheme theme, string name)
    {
        var (_, rest, hover) = HostFills[3];
        var style = ButtonStyle.Tinted(rest, hover, theme.Palette, theme.Metrics);
        var rig = new Rig(theme, style);
        rig.Fill().ShouldBe(rest, name);

        rig.Move();
        rig.Paint();
        rig.Fill().ShouldBe(hover, name);

        rig.Down();
        rig.Paint();
        rig.Fill().ShouldBe(style.PressedFill, name);

        rig.Up();
        rig.Clicks.ShouldBe(1, name);
    }

    [Theory]
    [MemberData(nameof(Themes))]
    public void A_disabled_pill_is_flat_takes_no_click_and_says_why(UiTheme theme, string name)
    {
        var (_, rest, hover) = HostFills[3];
        var style = ButtonStyle.Tinted(rest, hover, theme.Palette, theme.Metrics);
        var rig = new Rig(theme, style, "Nothing to run");
        rig.Fill().ShouldBe(rest, name);
        rig.Move();
        rig.Paint();
        rig.Fill().ShouldBe(rest, name);
        rig.Down();
        rig.Up();
        rig.Clicks.ShouldBe(0, name);

        var node = Builder.Button("Save", style, () => { }, theme, disabledReason: "Nothing to run");
        node.DisabledReason.ShouldBe("Nothing to run");
    }

    // ---- one height and middle ----

    private sealed class FloatCtx : IMeasureContext<float>
    {
        public Size<float> MeasureText(ReadOnlySpan<char> text, float fontSize) => new(text.Length * 8f, 14f);
        public float ToSurface(float designUnits) => designUnits;
        public float ToSurfaceX(float designUnits) => designUnits;
        public float ToSurfaceY(float designUnits) => designUnits;
    }

    [Theory]
    [MemberData(nameof(Themes))]
    public void A_pill_and_a_standard_button_in_one_row_share_height_and_middle(UiTheme theme, string name)
    {
        var (_, rest, hover) = HostFills[1];
        var row = Builder.HStack(
            Builder.Button("Pass", ButtonStyle.Tinted(rest, hover, theme.Palette, theme.Metrics), () => { }, theme),
            Builder.Button("Cancel", ButtonKind.Standard, () => { }, theme)).CrossCenter();
        var arranged = Engine.Arrange(row, new Rect<float>(0, 0, 300f, 60f), new FloatCtx());
        var buttons = arranged.Where(a => a.Node.Hit is HitResult.ButtonHit).ToList();
        buttons.Count.ShouldBe(2, name);
        buttons[0].Bounds.Height.ShouldBe(buttons[1].Bounds.Height, name);
        buttons[0].Bounds.Height.ShouldBe(theme.Metrics.ButtonHeight, name);
        (buttons[0].Bounds.Y + buttons[0].Bounds.Height / 2f).ShouldBe(buttons[1].Bounds.Y + buttons[1].Bounds.Height / 2f, name);
    }
}
