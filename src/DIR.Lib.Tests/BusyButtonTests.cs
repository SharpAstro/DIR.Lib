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
/// <see cref="Builder.BusyButton"/>: the busy part keeps the rest button's exact rect, Stop grows out of its left edge and is
/// the only part that takes a press, no Stop without an onStop or while stopping, the estimate's DimText and Warn inks, done
/// and failed. Pixel baseline busy_states_dark.png (the screen's States panel at a fixed motion time).
/// </summary>
public class BusyButtonTests
{
    private static readonly bool UpdateBaselines = Environment.GetEnvironmentVariable("DIR_LIB_UPDATE_BASELINES") == "1";
    private static readonly string FontPath = Path.Combine(AppContext.BaseDirectory, "Fonts", "DejaVuSans.ttf");
    private static readonly string BaselineDir = Path.Combine(AppContext.BaseDirectory, "Baselines");
    private static readonly string SourceBaselineDir = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "Baselines");

    private static RGBAColor32 Hex(int rgb) => new((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 0xff);

    private static readonly UiPalette Palette = new()
    {
        ContentBg = Hex(0x101318), PanelBg = Hex(0x171b22), HeaderBg = Hex(0x1e232c), Separator = Hex(0x2a3039),
        SeparatorStrong = Hex(0x3c444f), BodyText = Hex(0xe2e6ec), DimText = Hex(0x8b939f), Accent = Hex(0xff5e00),
        Selection = Hex(0x302820), Info = Hex(0x5aa0ff), Warn = Hex(0xe6b800), Error = Hex(0xff7a70), Success = Hex(0x3ddc97), Focus = Hex(0xff5e00),
    };

    private static readonly UiTheme Theme = new() { Palette = Palette, Metrics = new UiMetrics(14f, 6f, 28f, 24f, 28f) { ControlRadius = 8f } };

    private sealed class FloatCtx : IMeasureContext<float>
    {
        public Size<float> MeasureText(ReadOnlySpan<char> text, float fontSize) => new(text.Length * 8f, 14f);
        public float ToSurface(float designUnits) => designUnits;
        public float ToSurfaceX(float designUnits) => designUnits;
        public float ToSurfaceY(float designUnits) => designUnits;
    }

    private static List<ArrangedNode<float>> Arrange(Node row)
        => [.. Engine.Arrange(Builder.HStack(row).Stretch(), new Rect<float>(0, 0, 400f, 60f), new FloatCtx())];

    private static Node Busy(BusyState state, string? estimate = "about 15 seconds", Action? onStop = null, int[]? pressed = null)
        => Builder.BusyButton("Plate solve", "Solving…", state, estimate, onStop, () => { if (pressed is not null) pressed[0]++; }, Theme);

    private static ArrangedNode<float> RestButton(List<ArrangedNode<float>> a) => a.Single(n => n.Node.Hit is HitResult.ButtonHit { Action: "Plate solve" });
    private static ArrangedNode<float> BusyPart(List<ArrangedNode<float>> a) => a.Single(n => n.Node.Hit is HitResult.ChromeHit);
    private static ArrangedNode<float>? Stop(List<ArrangedNode<float>> a)
        => a.Where(n => n.Node.Hit is HitResult.ButtonHit { Action: "Plate solve/stop" }).Select(n => (ArrangedNode<float>?)n).SingleOrDefault();

    private static RGBAColor32? InkOf(List<ArrangedNode<float>> a, string text)
        => a.Select(n => n.Node).OfType<Node.Leaf>().Select(l => l.Content).OfType<Content.Text>().SingleOrDefault(t => t.Value == text)?.Color;

    // The measured width: the engine's own measure of the widest state, at a given base font size, with 8 units a character.
    private static UiTheme ThemeAt(float fontSize) => Theme with { Metrics = new UiMetrics(fontSize, 6f, 28f, 24f, 28f) { ControlRadius = 8f } };

    private static Node Measured(BusyState state, UiTheme theme, string busyLabel, string doneLabel, string restLabel = "Run", float? width = null,
        string? disabledReason = null, string stoppingLabel = "Cancelling…")
        => Builder.BusyButton(restLabel, busyLabel, state, null, null, () => { }, theme, stoppingLabel, doneLabel, null, width, null, null, disabledReason);

    private static float ControlWidth(Node row)
    {
        var arranged = Arrange(row);
        // The control is the last child of the row: the widest right-edge-aligned box whose right edge is the row's.
        return arranged
            .Where(n => n.Bounds.X + n.Bounds.Width >= 399.9f && n.Bounds.Height <= 28.1f && n.Bounds.Width < 399f).Max(n => n.Bounds.Width);
    }

    [Theory]
    [InlineData(14f)]
    [InlineData(22f)]
    public void With_no_width_every_state_is_as_wide_as_the_widest_state_and_holds_its_content(float fontSize)
    {
        var theme = ThemeAt(fontSize);
        // 8 units a character: "Enhancing…" is 10 chars, "Cancelling…" 11, "Enhanced" 8.
        BusyState[] states = [BusyState.Rest, BusyState.Busy, BusyState.Stopping, BusyState.Done(), BusyState.Failed("no")];
        var widths = states.Select(s => ControlWidth(Measured(s, theme, "Enhancing…", "Enhanced"))).ToArray();
        widths.Distinct().Count().ShouldBe(1, "the right-aligned row never changes width between states");
        // Widest: spinner + gap + "Cancelling…" + both paddings, never below the 140 floor.
        var pad = theme.Controls.Standard.PaddingX + theme.Controls.Standard.EdgeWidth;
        var wanted = Math.Max(140f, 14f + 8f + 11 * 8f + 2 * pad);
        widths[0].ShouldBe(wanted, 0.01f);

        // A long label raises it past the floor: nothing is clipped.
        var longWidth = ControlWidth(Measured(BusyState.Rest, theme, "Enhancing the whole image…", "Enhanced"));
        longWidth.ShouldBe(Math.Max(140f, 14f + 8f + 26 * 8f + 2 * pad), 0.01f);
        longWidth.ShouldBeGreaterThan(140f);
    }

    [Fact]
    public void A_long_rest_or_done_label_raises_the_width_of_every_state()
    {
        var pad = Theme.Controls.Standard.PaddingX + Theme.Controls.Standard.EdgeWidth;
        BusyState[] states = [BusyState.Rest, BusyState.Busy, BusyState.Stopping, BusyState.Done(), BusyState.Failed("no")];

        var longRest = "Enhance the whole stacked image now";
        var restWidths = states.Select(s => ControlWidth(Measured(s, Theme, "Go…", "Ok", restLabel: longRest))).ToArray();
        restWidths.Distinct().Count().ShouldBe(1, string.Join(",", restWidths));
        restWidths[0].ShouldBe(longRest.Length * 8f + 2 * pad, 0.01f);

        var longDone = "Enhanced and saved to the library";
        var doneWidths = states.Select(s => ControlWidth(Measured(s, Theme, "Go…", longDone))).ToArray();
        doneWidths.Distinct().Count().ShouldBe(1, string.Join(",", doneWidths));
        doneWidths[0].ShouldBeGreaterThanOrEqualTo(longDone.Length * 8f + 2 * pad);
    }

    [Fact]
    public void Every_text_a_state_paints_is_a_word_it_draws_so_a_hidden_label_is_never_painted()
    {
        // The width sizer carries the other states' words in WidthSample on empty runs: no surface paints them.
        foreach (var (state, drawn) in new (BusyState, string[])[]
        {
            (BusyState.Rest, ["Run"]),
            (BusyState.Busy, ["Enhancing…"]),
            (BusyState.Stopping, ["Cancelling…"]),
            (BusyState.Done(), ["Enhanced"]),
            (BusyState.Failed("no stars"), ["Run", "no stars"]),
        })
        {
            var painted = Arrange(Measured(state, Theme, "Enhancing…", "Enhanced"))
                .Select(n => n.Node).OfType<Node.Leaf>().Select(l => l.Content).OfType<Content.Text>()
                .Where(t => t.Value.Length > 0).Select(t => t.Value).ToArray();
            painted.OrderBy(x => x).ToArray().ShouldBe(drawn.OrderBy(x => x).ToArray(), $"state {state.Phase}");
        }
    }

    [Fact]
    public void The_11_113_overload_with_a_float_width_is_still_in_the_assembly()
    {
        typeof(Builder).GetMethods().Any(m => m.Name == "BusyButton"
            && m.GetParameters().Length == 13
            && m.GetParameters()[10].ParameterType == typeof(float)).ShouldBeTrue();
    }

    [Fact]
    public void An_explicit_width_wins_at_every_state()
    {
        // The parts themselves (the rest button and the busy part), not their containers, which measure a fixed extent plus padding.
        Arrange(Measured(BusyState.Rest, Theme, "Enhancing the whole image…", "Enhanced", width: 200f))
            .Single(n => n.Node.Hit is HitResult.ButtonHit { Action: "Run" }).Bounds.Width.ShouldBe(200f, 0.01f);
        Arrange(Measured(BusyState.Busy, Theme, "Enhancing the whole image…", "Enhanced", width: 200f))
            .Single(n => n.Node.Hit is HitResult.ChromeHit).Bounds.Width.ShouldBe(200f, 0.01f);
        Arrange(Measured(BusyState.Stopping, Theme, "Enhancing the whole image…", "Enhanced", width: 200f))
            .Single(n => n.Node.Hit is HitResult.ChromeHit).Bounds.Width.ShouldBe(200f, 0.01f);
        Arrange(Measured(BusyState.Failed("no stars"), Theme, "Enhancing the whole image…", "Enhanced", width: 200f))
            .Single(n => n.Node.Hit is HitResult.ButtonHit { Action: "Run" }).Bounds.Width.ShouldBe(200f, 0.01f);
        // Done has no hit: its part is the one edged in Success.
        Arrange(Measured(BusyState.Done(), Theme, "Enhancing the whole image…", "Enhanced the whole image and saved it", width: 200f))
            .Single(n => n.Node.BorderStyle is { } b && b.Color == Theme.Palette.Success).Bounds.Width.ShouldBe(200f, 0.01f);
    }

    [Fact]
    public void A_disabled_rest_takes_no_press_and_says_why()
    {
        foreach (var state in new[] { BusyState.Rest, BusyState.Failed("no stars") })
        {
            var button = Arrange(Measured(state, Theme, "Working…", "Done", disabledReason: "Nothing to run on"))
                .Single(n => n.Node.Hit is HitResult.ButtonHit { Action: "Run" });
            button.Node.OnClick.ShouldBeNull();
            button.Node.DisabledReason.ShouldBe("Nothing to run on");
        }
        // A busy button takes no press and ignores the reason.
        Arrange(Measured(BusyState.Busy, Theme, "Working…", "Done", disabledReason: "x"))
            .Any(n => n.Node.DisabledReason is not null).ShouldBeFalse();
    }

    [Fact]
    public void The_busy_part_keeps_the_rest_buttons_exact_rect()
    {
        var rest = RestButton(Arrange(Busy(BusyState.Rest))).Bounds;
        foreach (var state in new[] { BusyState.Busy, BusyState.Overdue, BusyState.Stopping })
        {
            var arranged = Arrange(Busy(state, onStop: () => { }));
            BusyPart(arranged).Bounds.ShouldBe(rest);
        }
        BusyPart(Arrange(Busy(BusyState.Busy))).Bounds.ShouldBe(rest, "without Stop as well");
    }

    [Fact]
    public void Stop_grows_out_of_the_left_edge_and_lies_wholly_left_of_the_busy_part()
    {
        var arranged = Arrange(Busy(BusyState.Busy, onStop: () => { }));
        var stop = Stop(arranged).ShouldNotBeNull().Bounds;
        var part = BusyPart(arranged).Bounds;
        (stop.X + stop.Width).ShouldBeLessThanOrEqualTo(part.X);
        stop.Y.ShouldBe(part.Y);
        stop.Height.ShouldBe(part.Height);
    }

    [Fact]
    public void Only_stop_takes_a_press()
    {
        var stops = new[] { 0 };
        var arranged = Arrange(Busy(BusyState.Busy, onStop: () => stops[0]++));
        BusyPart(arranged).Node.OnClick.ShouldBeNull("the busy part takes no press");
        var stop = Stop(arranged).ShouldNotBeNull().Node;
        stop.OnClick.ShouldNotBeNull();
        stop.OnClick!(default);
        stops[0].ShouldBe(1);
        stop.HoverBackground.ShouldNotBeNull();
    }

    [Fact]
    public void The_stop_square_turns_Error_with_the_segment_under_the_pointer()
    {
        var arranged = Arrange(Busy(BusyState.Busy, onStop: () => { }));
        var stop = Stop(arranged).ShouldNotBeNull();
        var square = arranged.Single(n => n.Node.HitHoverBackground is not null);
        square.Node.HitHoverBackground.ShouldBe(Palette.Error);
        square.Depth.ShouldBeGreaterThan(stop.Depth);
    }

    [Fact]
    public void Two_buttons_with_one_label_and_their_own_hits_have_their_own_stop()
    {
        HitResult StopOf(Node n) => Arrange(n).Single(a => a.Node.OnClick is not null).Node.Hit!; // busy: only Stop takes a press
        var a = StopOf(Builder.BusyButton("Solve", "Solving…", BusyState.Busy, null, () => { }, () => { }, Theme, hit: new HitResult.ButtonHit("solve:main")));
        var b = StopOf(Builder.BusyButton("Solve", "Solving…", BusyState.Busy, null, () => { }, () => { }, Theme, hit: new HitResult.ButtonHit("solve:guide")));
        a.ShouldBe(new HitResult.ButtonHit("solve:main/stop"));
        b.ShouldBe(new HitResult.ButtonHit("solve:guide/stop"));
        StopOf(Builder.BusyButton("Solve", "Solving…", BusyState.Busy, null, () => { }, () => { }, Theme, stopHit: new HitResult.ButtonHit("halt")))
            .ShouldBe(new HitResult.ButtonHit("halt"));
    }

    [Fact]
    public void No_stop_without_onStop_or_while_stopping()
    {
        Stop(Arrange(Busy(BusyState.Busy))).ShouldBeNull();
        Stop(Arrange(Busy(BusyState.Stopping, onStop: () => { }))).ShouldBeNull();
        Stop(Arrange(Busy(BusyState.Rest, onStop: () => { }))).ShouldBeNull();
    }

    [Fact]
    public void The_rest_button_starts_the_task()
    {
        var presses = new[] { 0 };
        RestButton(Arrange(Busy(BusyState.Rest, pressed: presses))).Node.OnClick!(default);
        presses[0].ShouldBe(1);
    }

    [Fact]
    public void The_estimate_is_DimText_and_turns_Warn_past_it()
    {
        InkOf(Arrange(Busy(BusyState.Busy)), "about 15 seconds").ShouldBe(Palette.DimText);
        InkOf(Arrange(Busy(BusyState.Overdue, "longer than usual (45 s)")), "longer than usual (45 s)").ShouldBe(Palette.Warn);
        InkOf(Arrange(Busy(BusyState.Busy)), "Solving…").ShouldBe(Palette.DimText);
    }

    [Fact]
    public void Done_is_a_Success_tick_and_edge_with_the_result_beside_it()
    {
        var arranged = Arrange(Busy(BusyState.Done("RA 5h 35m"), onStop: () => { }));
        InkOf(arranged, "Done").ShouldBe(Palette.Success);
        InkOf(arranged, "RA 5h 35m").ShouldBe(Palette.BodyText);
        arranged.Any(n => n.Node.BorderStyle?.Color == Palette.Success).ShouldBeTrue();
        arranged.Any(n => n.Node is Node.Leaf { Content: Content.Icon { Kind: IconKind.Check } }).ShouldBeTrue();
        Stop(arranged).ShouldBeNull();
        arranged.Any(n => n.Node is Node.Leaf { Content: Content.Icon { Kind: IconKind.Spinner } }).ShouldBeFalse();
    }

    /// <summary>
    /// A busy, a stopping and a done button's words are read on the button's own fill in every palette. The dim ink was 1.6 to 3.4:1 on it in the red
    /// night ones, and Success 4.3:1 in a light one.
    /// </summary>
    [Fact]
    public void Every_states_words_read_at_4_5_to_1_on_the_buttons_fill()
    {
        (string Name, UiPalette Palette)[] palettes =
        [
            ("this class's dark", Palette),
            ("dark", NotificationsRenderTests.Dark),
            ("light", NotificationsRenderTests.Light),
            ("one hue", NotificationsRenderTests.OneHue),
            ("night", NotificationsRenderTests.Night),
            ("pilot's night", SegmentedOneHueTests.Night),
        ];
        foreach (var (name, palette) in palettes)
        {
            var theme = new UiTheme { Palette = palette, Metrics = Theme.Metrics };
            var fill = theme.Controls.Standard.RestFill.ShouldNotBeNull();
            foreach (var (state, words) in new[] { (BusyState.Busy, "Solving…"), (BusyState.Stopping, "Cancelling…"), (BusyState.Done("done"), "Solved") })
            {
                var ink = InkOf(Arrange(Measured(state, theme, "Solving…", "Solved")), words).ShouldNotBeNull($"{name}: {words}");
                RGBAColor32.ContrastRatio(ink, fill).ShouldBeGreaterThanOrEqualTo(4.5f, $"{name}: {words} in {ink} on {fill}");
            }
        }
    }

    /// <summary>
    /// A host may restyle the Standard button with a fill of the other lightness: the words then step toward that button's own ink, not the
    /// palette's, which would take them into the fill.
    /// </summary>
    [Fact]
    public void Every_states_words_read_on_a_restyled_Standard_button()
    {
        var white = new RGBAColor32(0xff, 0xff, 0xff, 0xff);
        var black = new RGBAColor32(0, 0, 0, 0xff);
        var theme = Theme with { Controls = Theme.Controls with { Standard = Theme.Controls.Standard with { RestFill = white, Ink = black } } };
        foreach (var (state, words) in new[] { (BusyState.Busy, "Solving…"), (BusyState.Stopping, "Cancelling…"), (BusyState.Done("done"), "Solved") })
        {
            var ink = InkOf(Arrange(Measured(state, theme, "Solving…", "Solved")), words).ShouldNotBeNull(words);
            RGBAColor32.ContrastRatio(ink, white).ShouldBeGreaterThanOrEqualTo(4.5f, $"{words} in {ink}");
        }
    }

    /// <summary>The Stop square is seen on a restyled white button in a dark palette, at rest and under the pointer (it was about 1.25:1).</summary>
    [Fact]
    public void The_Stop_square_is_seen_on_a_restyled_Standard_button()
    {
        var white = new RGBAColor32(0xff, 0xff, 0xff, 0xff);
        var black = new RGBAColor32(0, 0, 0, 0xff);
        var theme = Theme with { Controls = Theme.Controls with { Standard = Theme.Controls.Standard with { RestFill = white, Ink = black } } };
        var arranged = Arrange(Builder.BusyButton("Plate solve", "Solving…", BusyState.Busy, null, () => { }, () => { }, theme));
        var square = arranged.Select(n => n.Node).Single(n => n.HitHoverBackground is not null);
        var hoverFill = Stop(arranged).ShouldNotBeNull().Node.HoverBackground.ShouldNotBeNull();

        RGBAColor32.ContrastRatio(square.Background.ShouldNotBeNull(), white).ShouldBeGreaterThanOrEqualTo(3f);
        RGBAColor32.ContrastRatio(square.HitHoverBackground.ShouldNotBeNull(), hoverFill).ShouldBeGreaterThanOrEqualTo(3f);
    }

    /// <summary>A square that misses 3:1 is moved only until it is seen, so it stays the Error colour rather than the 4.5:1 of words.</summary>
    [Fact]
    public void The_Stop_square_under_the_pointer_stops_stepping_once_it_is_seen()
    {
        var theme = new UiTheme { Palette = NotificationsRenderTests.Dark, Metrics = Theme.Metrics };
        var arranged = Arrange(Builder.BusyButton("Plate solve", "Solving…", BusyState.Busy, null, () => { }, () => { }, theme));
        var square = arranged.Select(n => n.Node).Single(n => n.HitHoverBackground is not null);
        var hoverFill = Stop(arranged).ShouldNotBeNull().Node.HoverBackground.ShouldNotBeNull();
        var hovered = square.HitHoverBackground.ShouldNotBeNull();

        RGBAColor32.ContrastRatio(theme.Palette.Error, hoverFill).ShouldBeLessThan(3f, "the case: Error alone is not seen here");
        RGBAColor32.ContrastRatio(hovered, hoverFill).ShouldBeInRange(3f, 4.5f, $"{hovered} on {hoverFill}");
    }

    private static ArrangedNode<float> Arc(List<ArrangedNode<float>> a) => a.Single(n => n.Node is Node.Leaf { Content: Content.Icon { Kind: IconKind.Spinner } });

    private static RGBAColor32 InkOfIcon(ArrangedNode<float> icon) => ((Content.Icon)((Node.Leaf)icon.Node).Content).Color;

    [Fact]
    public void A_spinner_alone_is_the_busy_buttons_mark_at_the_size_asked()
    {
        var alone = Arrange(Builder.Spinner(Theme, 20f));
        var arc = Arc(alone);
        InkOfIcon(arc).ShouldBe(Palette.Accent);
        arc.Bounds.Width.ShouldBe(20f);
        arc.Bounds.Height.ShouldBe(20f);
        alone.ShouldContain(n => n.Node.BorderStyle != null && n.Node.BorderStyle.Color == Palette.SeparatorStrong, "the ring the arc turns on");

        var stopping = Arc(Arrange(Builder.Spinner(Theme, stopping: true)));
        InkOfIcon(stopping).ShouldBe(Palette.DimText, "a stopping task's arc, as in a stopping busy button");

        var inButton = Arc(Arrange(Busy(BusyState.Busy)));
        inButton.Bounds.Width.ShouldBe(stopping.Bounds.Width, "the busy button draws this spinner at the default size");
        InkOfIcon(inButton).ShouldBe(Palette.Accent);
        InkOfIcon(Arc(Arrange(Busy(BusyState.Stopping)))).ShouldBe(Palette.DimText);
    }

    [Fact]
    public void Failed_is_the_rest_button_with_the_reason_in_Error()
    {
        var failed = Arrange(Busy(BusyState.Failed("No stars found")));
        InkOf(failed, "No stars found").ShouldBe(Palette.Error);
        RestButton(failed).Bounds.ShouldBe(RestButton(Arrange(Busy(BusyState.Rest))).Bounds);
        failed.Any(n => n.Node.Hit is HitResult.ChromeHit).ShouldBeFalse();
    }

    [Fact]
    public void The_done_hold_is_three_seconds_on_the_callers_clock()
    {
        BusyState.HoldsDone(1000, 3999).ShouldBeTrue();
        BusyState.HoldsDone(1000, 4000).ShouldBeFalse();
    }

    // ---- baseline: the screen's States panel at a fixed motion time ----

    private static Node Card(Node control, string caption)
        => Builder.VStack(control.HFixed(30f), Builder.Text(caption, 12f, Palette.DimText, TextAlign.Center).WStar())
            .WithGap(10f).Pad(12f).WFixed(380f).HFixed(84f).Bg(Palette.PanelBg).Radius(8f);

    private static Node StatesPanel()
    {
        Node B(BusyState s, string? est, bool stop = true, string label = "Solving…")
            => Builder.BusyButton("Plate solve", label, s, est, stop ? () => { } : null, () => { }, Theme, doneLabel: "Solved");
        return Builder.VStack(
            Builder.HStack(
                Card(B(BusyState.Rest, null), "Rest"),
                Card(B(BusyState.Busy, "about 15 seconds"), "Busy: Stop joins it on the left"),
                Card(B(BusyState.Busy, "about 15 seconds"), "Hover on Stop")).WithGap(10f).HFixed(84f),
            Builder.HStack(
                Card(B(BusyState.Busy, "step 4 of 9", label: "Focusing…"), "Busy, counted in steps"),
                Card(B(BusyState.Overdue, "longer than usual (45 s)"), "Past its estimate"),
                Card(B(BusyState.Stopping, null), "Stopping: Stop folds away")).WithGap(10f).HFixed(84f),
            Builder.HStack(
                Card(B(BusyState.Busy, "about 40 seconds", stop: false, label: "Warming…"), "Cannot be stopped: no Stop"),
                Card(B(BusyState.Done("RA 5h 35m · Dec −5° 23′"), null), "Done: holds 3 s, then rests"),
                Card(B(BusyState.Failed("No stars found"), null), "Failed: rests, says why")).WithGap(10f).HFixed(84f))
            .WithGap(10f).Pad(20f);
    }

    private sealed class Widget(Renderer<RgbaImage> renderer) : PixelWidgetBase<RgbaImage>(renderer)
    {
        public Node Tree { get; set; } = Builder.Box(0, 0);
        public void Render(float w, float h)
        {
            BeginFrame();
            RenderLayout(Tree, new RectF32(0, 0, w, h), FontPath, DesignScale.One);
        }
    }

    [Fact]
    public void States_dark()
    {
        var renderer = new RgbaImageRenderer(1220u, 340u);
        renderer.Surface.Clear(Palette.ContentBg);
        var widget = new Widget(renderer) { FontPath = FontPath, Tree = StatesPanel() };
        widget.Ui.MotionMilliseconds = 250;
        // Over the Stop segment of the third card (right-aligned control: card x 800, inner pad 12, row 356 wide, Stop 34 wide).
        widget.Pointer = (1010f, 47f);
        widget.Render(1220f, 340f);
        widget.Ui.IsMoving.ShouldBeTrue("the spinners move");
        CompareBaseline(renderer.Surface, "busy_states_dark.png");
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
