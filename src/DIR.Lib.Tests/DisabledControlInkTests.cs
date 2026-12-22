using System;
using System.Collections.Generic;
using System.Linq;
using DIR.Lib;
using DIR.Lib.Layout;
using Shouldly;
using Xunit;

namespace DIR.Lib.Tests;

/// <summary>
/// What a themed control states as its disabled ink is what is DRAWN. The painter dims what a caller disables half way to its
/// background (<see cref="LayoutDisabledTests"/>); it did so to these controls as well, on top of the ink their builder had already
/// dimmed, so an ink chosen to read at 3:1 or 4.5:1 reached the screen at about 2:1 and a locked segment was barely there. The
/// styles' own tests could not see it: they measure the style, and these read the colours the painter hands the renderer.
/// </summary>
public class DisabledControlInkTests
{
    private const string Why = "Not while a session runs";

    private static UiTheme ThemeOf(UiPalette p) => new() { Palette = p, Metrics = new UiMetrics(14f, 6f, 28f, 24f, 28f) };

    private static readonly (string Name, UiTheme Theme)[] Themes =
    [
        ("dark", ThemeOf(NotificationsRenderTests.Dark)),
        ("light", ThemeOf(NotificationsRenderTests.Light)),
        ("one hue", ThemeOf(NotificationsRenderTests.OneHue)),
    ];

    private static readonly (string Name, UiTheme Theme)[] ThemesAndTheNightOnes =
    [
        .. Themes,
        ("night", ThemeOf(NotificationsRenderTests.Night)),
        ("pilot night", ThemeOf(SegmentedOneHueTests.Night)),
    ];

    /// <summary>Every themed control that draws words or marks in a disabled ink of its own, with the ink.</summary>
    private static IEnumerable<(string Name, Node Node, RGBAColor32? Ink)> Controls(UiTheme theme)
    {
        var c = theme.Controls;
        foreach (var kind in Enum.GetValues<ButtonKind>())
        {
            var style = kind switch
            {
                ButtonKind.Accent => c.Accent,
                ButtonKind.Standard => c.Standard,
                ButtonKind.Subtle => c.Subtle,
                ButtonKind.Destructive => c.DestructiveOrDerived,
                ButtonKind.Pass => c.PassOrDerived,
                ButtonKind.Pending => c.PendingOrDerived,
                ButtonKind.Fail => c.FailOrDerived,
                ButtonKind.Lit => c.LitOrDerived,
                _ => throw new ArgumentOutOfRangeException(nameof(theme), kind, "a button kind this test does not know"),
            };
            yield return ($"{kind} button", Builder.Button("Save", kind, () => { }, theme, IconKind.Pin, opens: true, disabledReason: Why), style.DisabledInk);
        }

        foreach (var on in new[] { false, true })
        {
            yield return ($"chip, on: {on}", Builder.Chip("Filter", on, _ => { }, theme, IconKind.Pin, Why), c.ChipOrDerived.DisabledInk);
            yield return ($"split button, on: {on}", Builder.SplitButton("Run", on, _ => { }, () => { }, theme, IconKind.Pin, disabledReason: Why), c.Standard.DisabledInk);
            yield return ($"tile, on: {on}", Builder.ToggleTile(IconKind.Pin, "Grid", on, _ => { }, theme, disabledReason: Why), c.TileOrDerived.DisabledInk);
            yield return ($"switch, on: {on}", Builder.Switch(on, _ => { }, theme, "Cooling", disabledReason: Why), c.SwitchOrDerived.DisabledInk);
        }

        yield return ("removable chip", Builder.RemovableChip("Tag", () => { }, theme, _ => { }, Why), c.ChipOrDerived.DisabledInk);
        yield return ("busy button at rest", Builder.BusyButton("Solve", "Solving…", BusyState.Rest, null, null, () => { }, theme, disabledReason: Why), c.Standard.DisabledInk);
    }

    [Fact]
    public void A_disabled_controls_words_and_marks_are_drawn_in_the_ink_its_style_states()
    {
        foreach (var (theme, t) in Themes)
        {
            foreach (var (name, node, stated) in Controls(t))
            {
                var ink = stated.ShouldNotBeNull($"{theme}: {name} states a disabled ink");
                var drawn = Draw(node, t);
                drawn.Words.ShouldNotBeEmpty($"{theme}: {name}");
                drawn.Words.ShouldAllBe(w => w.Color == ink, $"{theme}: {name} is {ink}");
                if (HasMark(node)) drawn.Pixels(ink).ShouldBeGreaterThan(0, $"{theme}: {name}'s mark is {ink}");
            }
        }
    }

    [Fact]
    public void A_locked_segmented_controls_words_read_at_3_to_1_on_what_they_stand_on()
    {
        foreach (var (theme, t) in ThemesAndTheNightOnes)
        {
            var drawn = Draw(Locked(t, ownInk: null), t);
            var chosen = drawn.InkOf("Auto");
            var unchosen = drawn.InkOf("Off");
            RGBAColor32.ContrastRatio(chosen, t.Palette.Separator).ShouldBeGreaterThanOrEqualTo(3f, $"{theme}: chosen {chosen}");
            RGBAColor32.ContrastRatio(unchosen, t.Palette.PanelBg).ShouldBeGreaterThanOrEqualTo(3f, $"{theme}: unchosen {unchosen}");
            chosen.ShouldNotBe(unchosen, theme);
        }
    }

    [Fact]
    public void A_single_disabled_segment_reads_at_3_to_1_on_what_it_stands_on()
    {
        foreach (var (theme, t) in ThemesAndTheNightOnes)
        {
            var accent = t.Controls.SegmentedAccentOrDerived;
            foreach (var (look, chosen, fill) in new[]
            {
                (SegmentedLook.Neutral, false, t.Palette.HeaderBg),
                (SegmentedLook.Neutral, true, t.Palette.SeparatorStrong),
                (SegmentedLook.Accent, false, accent.TintFill),
                (SegmentedLook.Accent, true, accent.ChosenFill),
            })
            {
                RGBAColor32 InkOfOff(bool dim) => Draw(Builder.Segmented<string>(
                    [new("Off") { Label = "Off", DisabledReason = Why, Dim = dim }, new("Auto") { Label = "Auto" }],
                    chosen ? "Off" : "Auto", _ => { }, t, new ListCursor(), "bar", look), t).InkOf("Off");

                var ink = InkOfOff(dim: false);

                RGBAColor32.ContrastRatio(ink, fill).ShouldBeGreaterThanOrEqualTo(3f, $"{theme}: {look}, chosen: {chosen}, {ink}");
                InkOfOff(dim: true).ShouldBe(ink, $"{theme}: {look}, chosen: {chosen}, a disabled segment's ink wins over Dim");
            }
        }
    }

    [Fact]
    public void A_disabled_segments_own_ink_is_still_dimmed()
    {
        var theme = Themes[0].Theme;
        var own = new RGBAColor32(0xf0, 0x40, 0x40, 0xff);
        var bar = Builder.Segmented<string>(
            [new("Off") { Label = "Off", Ink = own, DisabledReason = Why }, new("Auto") { Label = "Auto" }],
            "Auto", _ => { }, theme, new ListCursor(), "bar");

        Draw(bar, theme).InkOf("Off").ShouldBe(HalfWay(own, theme.Palette.HeaderBg), "the caller's colour is nobody's disabled ink");
    }

    [Fact]
    public void A_one_hue_palette_rings_the_locked_chosen_segment()
    {
        var t = ThemeOf(SegmentedOneHueTests.Night);
        var edge = t.Palette.ControlChosenEdge.ShouldNotBeNull();

        Engine.Arrange(Locked(t, ownInk: null), new Rect<float>(0, 0, 300f, 80f), new FloatCtx())
            .ShouldContain(a => a.Node.BorderStyle != null && a.Node.BorderStyle.Color == edge);
    }

    [Fact]
    public void A_segments_own_ink_is_dimmed_when_the_control_is_locked()
    {
        var theme = Themes[0].Theme;
        var own = new RGBAColor32(0xf0, 0x40, 0x40, 0xff);
        Draw(Locked(theme, own), theme).InkOf("Off").ShouldBe(HalfWay(own, theme.Palette.PanelBg), "the caller's colour is nobody's disabled ink");
    }

    /// <summary>Its own ink wins over what stands round it, and ends with it: the words beside it are the caller's, so they dim.</summary>
    [Fact]
    public void In_a_disabled_row_only_what_states_no_ink_of_its_own_is_dimmed()
    {
        var theme = Themes[0].Theme;
        var body = theme.Palette.BodyText;
        var panel = theme.Palette.PanelBg;
        var standard = theme.Controls.Standard;
        var drawn = Draw(Builder.VStack(
                Builder.Text("before", 14f, body).RowH(20f),
                Builder.HStack(
                    Builder.Button("disabled", ButtonKind.Standard, () => { }, theme, disabledReason: Why),
                    Builder.Button("enabled", ButtonKind.Standard, () => { }, theme),
                    Builder.Text("beside", 14f, body)).RowH(28f).Disabled("The row waits"),
                Builder.Text("after", 14f, body).RowH(20f))
            .Bg(panel).Stretch(), theme);

        drawn.InkOf("before").ShouldBe(body);
        drawn.InkOf("disabled").ShouldBe(standard.DisabledInk.ShouldNotBeNull());
        drawn.InkOf("enabled").ShouldBe(HalfWay(standard.Ink, standard.RestFill ?? panel));
        drawn.InkOf("beside").ShouldBe(HalfWay(body, panel));
        drawn.InkOf("after").ShouldBe(body);
    }

    [Fact]
    public void Who_dims_a_disabled_control_is_part_of_its_paint_signature()
    {
        var bounds = new Rect<float>(0, 0, 60f, 28f);
        var control = Builder.Button("Save", ButtonKind.Standard, () => { }, Themes[0].Theme, disabledReason: Why);
        var callers = control with { DisabledInkStated = false };

        LayoutDamage.Signature(new ArrangedNode<float>(control, bounds), null, null)
            .ShouldNotBe(LayoutDamage.Signature(new ArrangedNode<float>(callers, bounds), null, null));
    }

    private static Node Locked(UiTheme theme, RGBAColor32? ownInk) => Builder.Segmented<string>(
        [new("Off") { Label = "Off", Ink = ownInk }, new("Auto") { Label = "Auto" }], "Auto", _ => { }, theme, new ListCursor(), "bar", Why);

    private static RGBAColor32 HalfWay(RGBAColor32 color, RGBAColor32 ground) => new(
        (byte)((color.Red + ground.Red) / 2), (byte)((color.Green + ground.Green) / 2), (byte)((color.Blue + ground.Blue) / 2), color.Alpha);

    private static bool HasMark(Node node)
        => Engine.Arrange(node, new Rect<float>(0, 0, 300f, 80f), new FloatCtx()).Any(a => a.Node is Node.Leaf { Content: Content.Icon });

    private sealed class FloatCtx : IMeasureContext<float>
    {
        public Size<float> MeasureText(ReadOnlySpan<char> text, float fontSize) => new(text.Length * 8f, 14f);
        public float ToSurface(float designUnits) => designUnits;
        public float ToSurfaceX(float designUnits) => designUnits;
        public float ToSurfaceY(float designUnits) => designUnits;
    }

    private static Recorded Draw(Node tree, UiTheme theme)
    {
        var renderer = new Recorded(300, 80);
        renderer.Surface.Clear(theme.Palette.PanelBg);
        new DeclarationWidget(renderer).Render(tree, new RectF32(0, 0, 300, 80));
        return renderer;
    }

    /// <summary>Keeps the words and the colour of every text run it is told to draw; marks are drawn, and read back as pixels.</summary>
    private sealed class Recorded(uint w, uint h) : RgbaImageRenderer(w, h)
    {
        public List<(string Text, RGBAColor32 Color)> Words { get; } = [];

        public RGBAColor32 InkOf(string text) => Words.Single(w => w.Text == text).Color;

        public int Pixels(RGBAColor32 c)
        {
            var n = 0;
            for (var i = 0; i + 3 < Surface.Pixels.Length; i += 4)
            {
                if (Surface.Pixels[i] == c.Red && Surface.Pixels[i + 1] == c.Green && Surface.Pixels[i + 2] == c.Blue) n++;
            }

            return n;
        }

        public override (float Width, float Height) MeasureText(ReadOnlySpan<char> text, string fontFamily, float fontSize)
            => (text.Length * fontSize * 0.5f, fontSize);

        public override void DrawText(ReadOnlySpan<char> text, string fontFamily, float fontSize,
            RGBAColor32 fontColor, in RectInt layout, TextAlign horizAlign = TextAlign.Near,
            TextAlign vertAlign = TextAlign.Center)
        {
            // BusyButton's sizer paints an empty run; it says nothing.
            if (!text.IsEmpty) Words.Add((text.ToString(), fontColor));
        }
    }
}
