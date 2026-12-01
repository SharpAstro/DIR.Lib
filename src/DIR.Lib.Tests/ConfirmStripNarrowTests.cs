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
/// The narrow form of <see cref="Builder.ConfirmStrip"/> and <see cref="Builder.ConfirmChoices"/> (#345): taken when the room is
/// narrower than the WHOLE question plus the buttons, never cutting the question, the same hits and list in both forms.
/// Geometry with a float and an int (cell) stub context, input through <see cref="InputRouter"/>, a
/// <see cref="Wireframe.Check"/> over a DejaVuSans render at tianwen's two scenarios, and the baseline confirm_narrow_dark.png.
/// </summary>
public class ConfirmStripNarrowTests
{
    private static readonly bool UpdateBaselines = Environment.GetEnvironmentVariable("DIR_LIB_UPDATE_BASELINES") == "1";
    private static readonly string FontPath = Path.Combine(AppContext.BaseDirectory, "Fonts", "DejaVuSans.ttf");
    private static readonly string BaselineDir = Path.Combine(AppContext.BaseDirectory, "Baselines");
    private static readonly string SourceBaselineDir = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "Baselines");

    private static RGBAColor32 Hex(int rgb) => new((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 0xff);

    private static readonly UiPalette DarkPalette = new()
    {
        ContentBg = Hex(0x101318), PanelBg = Hex(0x171b22), HeaderBg = Hex(0x1e232c), Separator = Hex(0x2a3039),
        SeparatorStrong = Hex(0x3c444f), BodyText = Hex(0xe2e6ec), DimText = Hex(0x8b939f), Accent = Hex(0xff5e00),
        Selection = Hex(0x302820), Info = Hex(0x5aa0ff), Warn = Hex(0xccac18), Error = Hex(0xff7a70), Focus = Hex(0xff5e00),
    };

    private static readonly UiTheme Dark = new() { Palette = DarkPalette, Metrics = new UiMetrics(14f, 6f, 30f, 24f, 28f) };

    private sealed class FloatCtx : IMeasureContext<float>
    {
        public Size<float> MeasureText(ReadOnlySpan<char> text, float fontSize) => new(text.Length * 8f, 14f);
        public float ToSurface(float designUnits) => designUnits;
        public float ToSurfaceX(float designUnits) => designUnits;
        public float ToSurfaceY(float designUnits) => designUnits;
    }

    /// <summary>A cell surface: a char is a cell, a row is 16 units, a cell 8 units.</summary>
    private sealed class CellCtx : IMeasureContext<int>
    {
        public Size<int> MeasureText(ReadOnlySpan<char> text, float fontSize) => new(text.Length, 1);
        public int ToSurface(float designUnits) => (int)MathF.Round(designUnits / 8f);
        public int ToSurfaceX(float designUnits) => (int)MathF.Round(designUnits / 8f);
        public int ToSurfaceY(float designUnits) => (int)MathF.Round(designUnits / 16f);
    }

    private const string CameraQuestion = "The sensor is at −10 °C. Warm it before disconnecting?";

    private static Node Choices(ConfirmState state, List<string>? log = null)
        => Builder.ConfirmChoices(state, Dark, CameraQuestion,
        [
            new ConfirmChoice("Warm, then off", ConfirmChoiceLook.Accent, () => log?.Add("warm")),
            new ConfirmChoice("Off now", ConfirmChoiceLook.Outlined, () => log?.Add("now")),
        ]);

    private static Node Remove(ConfirmState state, float? width, List<string>? log = null)
        => Builder.ConfirmStrip(state, Dark, open => Builder.Button("Remove", ButtonKind.Destructive, open, Dark),
            "Remove ZWO EAF?", "Remove", () => log?.Add("remove"), Consequence.Destroys, width);

    private static Node RowOf(Node cell) => Builder.HStack(Builder.Spacer().WStar(), cell).CrossCenter().Stretch();

    /// <summary>The cell as a fixed-width column beside a star spacer, so it really gets <paramref name="width"/>
    /// (Engine.Arrange ignores a root's WFixed).</summary>
    private static Node Column(Node cell, float width) => Builder.HStack(Builder.VStack(cell).WFixed(width), Builder.Spacer().WStar());

    private static List<ArrangedNode<float>> Arrange(Node root, float width)
        => [.. Engine.Arrange(root, new Rect<float>(0, 0, width, 400f), new FloatCtx())];

    private static Rect<float> Hit(List<ArrangedNode<float>> a, int index)
        => a.Single(n => n.Node.Hit is HitResult.ListItemHit h && h.Index == index).Bounds;

    private static bool Overlap(Rect<float> a, Rect<float> b)
        => a.X < b.X + b.Width && b.X < a.X + a.Width && a.Y < b.Y + b.Height && b.Y < a.Y + a.Height;

    private static bool Inside(Rect<float> inner, Rect<float> outer)
        => inner.X >= outer.X - 0.01f && inner.Y >= outer.Y - 0.01f
           && inner.X + inner.Width <= outer.X + outer.Width + 0.01f && inner.Y + inner.Height <= outer.Y + outer.Height + 0.01f;

    private static Rect<float> Chrome(List<ArrangedNode<float>> a) => a.Single(n => n.Node.DeclaredList is not null).Bounds;

    // ---- choices ----

    [Fact]
    public void Choices_at_220_take_the_narrow_form_with_everything_inside_and_cancel_last()
    {
        var state = new ConfirmState { ListId = "camera" };
        state.Ask();
        var a = Arrange(Column(Choices(state), 220f), 400f);
        var strip = Chrome(a);
        strip.Width.ShouldBeLessThanOrEqualTo(220.01f);
        strip.Height.ShouldBeGreaterThan(Dark.Metrics.ButtonHeight * 52f / 28f, "the narrow form is taller than the full one");

        var hits = new[] { Hit(a, 0), Hit(a, 1), Hit(a, 2) };
        foreach (var h in hits) Inside(h, strip).ShouldBeTrue();
        for (var i = 0; i < hits.Length; i++)
            for (var j = i + 1; j < hits.Length; j++) Overlap(hits[i], hits[j]).ShouldBeFalse($"hits {i} and {j} overlap");
        (hits[2].Y > hits[0].Y || hits[2].X > hits[1].X).ShouldBeTrue("Cancel is last");

        var question = a.Where(n => n.Node is Node.Leaf { Content: Content.Text } && n.Bounds.Y < hits[0].Y).ToList();
        question.ShouldNotBeEmpty("the question is above the buttons");
        foreach (var q in question) Inside(q.Bounds, strip).ShouldBeTrue();
    }

    [Fact]
    public void Choices_at_780_take_the_full_form_which_starts_at_762_with_this_stub()
    {
        var state = new ConfirmState { ListId = "camera" };
        state.Ask();
        var a = Arrange(Column(Choices(state), 780f), 800f);
        Chrome(a).Height.ShouldBe(Dark.Metrics.ButtonHeight * 52f / 28f, 0.01f);
        Hit(a, 0).Y.ShouldBe(Hit(a, 2).Y, "one row");

        // A true 760 is below the 762 the whole question and buttons need here.
        var narrow = Arrange(Column(Choices(state), 760f), 800f);
        Chrome(narrow).Height.ShouldBeGreaterThan(Dark.Metrics.ButtonHeight * 52f / 28f);
    }

    [Fact]
    public void A_strip_narrower_than_its_buttons_wraps_them_with_cancel_under_the_confirming_button()
    {
        var state = new ConfirmState();
        state.Ask();
        var a = Arrange(RowOf(Remove(state, 120f)), 400f);
        var strip = Chrome(a);
        strip.Width.ShouldBeLessThanOrEqualTo(120.01f);
        var confirm = Hit(a, 0);
        var cancel = Hit(a, 1);
        Inside(confirm, strip).ShouldBeTrue();
        Inside(cancel, strip).ShouldBeTrue();
        Overlap(confirm, cancel).ShouldBeFalse();
        cancel.Y.ShouldBeGreaterThan(confirm.Y, "Cancel wraps under the confirming button");
    }

    // ---- strip ----

    [Fact]
    public void Remove_in_a_200_row_takes_the_narrow_form_and_keeps_the_rest_buttons_right_edge()
    {
        var state = new ConfirmState();
        var rest = Arrange(RowOf(Remove(state, 200f)), 400f);
        var restButton = rest.Single(n => n.Node.Hit is HitResult.ButtonHit).Bounds;

        state.Ask();
        var a = Arrange(RowOf(Remove(state, 200f)), 400f);
        var strip = Chrome(a);
        strip.Width.ShouldBeLessThanOrEqualTo(200.01f);
        strip.Height.ShouldBeGreaterThan(Dark.Metrics.ButtonHeight, "taller than the one-row full form");
        (strip.X + strip.Width).ShouldBe(restButton.X + restButton.Width, 0.01f);

        var confirm = Hit(a, 0);
        var cancel = Hit(a, 1);
        Inside(confirm, strip).ShouldBeTrue();
        Inside(cancel, strip).ShouldBeTrue();
        (cancel.Y > confirm.Y || cancel.X > confirm.X).ShouldBeTrue("Cancel after the confirming button");
        Overlap(confirm, cancel).ShouldBeFalse();
        var cx = restButton.X + restButton.Width / 2f;
        var cy = restButton.Y + restButton.Height / 2f;
        (cx >= confirm.X && cx < confirm.X + confirm.Width && cy >= confirm.Y && cy < confirm.Y + confirm.Height)
            .ShouldBeFalse("the first press would land on the confirming button");
    }

    [Fact]
    public void Remove_at_356_is_the_full_form_and_unwidthed_stays_as_wide_as_its_content()
    {
        var state = new ConfirmState();
        state.Ask();
        var a = Arrange(RowOf(Remove(state, 356f)), 500f);
        Chrome(a).Height.ShouldBe(Dark.Metrics.ButtonHeight, 0.01f);
        Hit(a, 0).Y.ShouldBe(Hit(a, 1).Y);

        var auto = Arrange(RowOf(Remove(state, null)), 500f);
        Chrome(auto).Height.ShouldBe(Dark.Metrics.ButtonHeight, 0.01f);
    }

    // ---- int (cell) context agrees ----

    private static int StripHeight(Node root, int width)
        => Engine.Arrange(root, new Rect<int>(0, 0, width, 60), new CellCtx()).Single(n => n.Node.DeclaredList is not null).Bounds.Height;

    [Theory]
    [InlineData(27, true)]
    [InlineData(110, false)]
    public void A_cell_context_picks_the_same_form_for_the_choices(int cells, bool narrow)
    {
        var state = new ConfirmState { ListId = "camera" };
        state.Ask();
        var full = StripHeight(Builder.VStack(Choices(state)).WFixed(1200f), 150);
        var h = StripHeight(Column(Choices(state), cells * 8f), 150);
        (h > full).ShouldBe(narrow);
    }

    [Theory]
    [InlineData(25, true)]
    [InlineData(45, false)]
    public void A_cell_context_picks_the_same_form_for_the_remove_strip(int cells, bool narrow)
    {
        var state = new ConfirmState();
        state.Ask();
        var full = StripHeight(RowOf(Remove(state, 600f)), 100);
        var h = StripHeight(RowOf(Remove(state, cells * 8f)), 100);
        (h > full).ShouldBe(narrow);
    }

    // ---- input ----

    private sealed class Widget(Renderer<RgbaImage> renderer) : PixelWidgetBase<RgbaImage>(renderer)
    {
        public Node Tree { get; set; } = Builder.Box(0, 0);

        public void Render(float width, float height, DesignScale scale)
        {
            BeginFrame();
            RenderLayout(Tree, new RectF32(0, 0, width, height), FontPath, scale);
        }
    }

    private sealed class Rig
    {
        private readonly Func<Node> _build;
        public Widget Widget { get; }
        public InputRouter Router { get; }

        public Rig(Func<Node> build)
        {
            _build = build;
            Widget = new Widget(new RgbaImageRenderer(400u, 300u)) { FontPath = FontPath };
            Router = new InputRouter(Widget.Ui, new BackgroundTaskTracker(), static () => { }) { Widgets = () => [Widget] };
            Repaint();
        }

        public void Repaint()
        {
            Widget.Tree = _build();
            Widget.Render(400f, 300f, DesignScale.One);
            Router.AfterPaint();
        }

        public ClickableRegion Region(Func<HitResult, bool> match)
        {
            var regions = new List<ClickableRegion>();
            Widget.CollectPaintedRegions(regions);
            return regions.Last(r => r.Result is { } h && match(h));
        }

        public void PressCentre(ClickableRegion r, int clicks = 1)
        {
            var x = r.X + r.Width / 2f;
            var y = r.Y + r.Height / 2f;
            Router.Handle(new InputEvent.MouseDown(x, y, MouseButton.Left, InputModifier.None, clicks));
            Router.Handle(new InputEvent.MouseUp(x, y, MouseButton.Left, InputModifier.None));
            Repaint();
        }

        public void Key(InputKey key)
        {
            Router.Handle(new InputEvent.KeyDown(key, InputModifier.None));
            Repaint();
        }
    }

    private static (Rig, ConfirmState, List<string>) NarrowRig()
    {
        var state = new ConfirmState();
        var log = new List<string>();
        state.Ask();
        return (new Rig(() => RowOf(Remove(state, 200f, log))), state, log);
    }

    [Fact]
    public void Narrow_Enter_confirms_once_and_closes()
    {
        var (rig, state, log) = NarrowRig();
        rig.Key(InputKey.Enter);
        log.ShouldBe(["remove"]);
        state.IsAsking.ShouldBeFalse();
    }

    [Fact]
    public void Narrow_Escape_cancels_and_runs_nothing()
    {
        var (rig, state, log) = NarrowRig();
        rig.Key(InputKey.Escape);
        log.ShouldBeEmpty();
        state.IsAsking.ShouldBeFalse();
    }

    [Fact]
    public void Narrow_double_click_on_the_confirming_button_runs_nothing_and_keeps_asking()
    {
        var (rig, state, log) = NarrowRig();
        rig.PressCentre(rig.Region(h => h is HitResult.ListItemHit { Index: 0 }), clicks: 2);
        log.ShouldBeEmpty();
        state.IsAsking.ShouldBeTrue();
    }

    [Fact]
    public void Narrow_single_click_on_the_confirming_button_confirms()
    {
        var (rig, state, log) = NarrowRig();
        rig.PressCentre(rig.Region(h => h is HitResult.ListItemHit { Index: 0 }));
        log.ShouldBe(["remove"]);
        state.IsAsking.ShouldBeFalse();
    }

    // ---- modal routing in the narrow form (#347) ----

    private static (Rig Rig, ConfirmState State, List<string> Log) ChoicesBelowARow()
    {
        var state = new ConfirmState { ListId = "camera" };
        var log = new List<string>();
        state.Ask();
        var rig = new Rig(() => Column(Builder.VStack(
            Builder.Spacer().RowH(20f).Clickable(new HitResult.ButtonHit("row"), _ => log.Add("row")),
            Choices(state, log)), 220f));

        // The routing cases below only mean something if the painted Top is the narrow form (taller than the full one).
        rig.Region(h => h is HitResult.ChromeHit).Height.ShouldBeGreaterThan(Dark.Metrics.ButtonHeight * 52f / 28f,
            "the narrow form is what was painted");
        return (rig, state, log);
    }

    [Fact]
    public void Narrow_choices_consume_and_dismiss_on_a_press_on_a_row_painted_before_them()
    {
        var (rig, state, log) = ChoicesBelowARow();
        state.IsAsking.ShouldBeTrue();
        rig.PressCentre(rig.Region(h => h is HitResult.ButtonHit { Action: "row" }));
        state.IsAsking.ShouldBeFalse("a press outside the strip closes it, narrow form or not");
        log.ShouldBeEmpty("neither the row nor a choice runs");
    }

    [Fact]
    public void Narrow_choices_consume_and_dismiss_on_a_press_right_of_the_column()
    {
        var (rig, state, log) = ChoicesBelowARow();
        rig.Router.Handle(new InputEvent.MouseDown(350f, 250f, MouseButton.Left, InputModifier.None, 1)).ShouldBeTrue();
        rig.Router.Handle(new InputEvent.MouseUp(350f, 250f, MouseButton.Left, InputModifier.None));
        rig.Repaint();
        state.IsAsking.ShouldBeFalse();
        log.ShouldBeEmpty();
    }

    [Fact]
    public void Narrow_choices_close_on_Escape()
    {
        var (rig, state, log) = ChoicesBelowARow();
        rig.Key(InputKey.Escape);
        state.IsAsking.ShouldBeFalse();
        log.ShouldBeEmpty();
    }

    [Fact]
    public void A_press_on_the_narrow_strips_own_chrome_keeps_asking()
    {
        var (rig, state, log) = ChoicesBelowARow();
        var chrome = rig.Region(h => h is HitResult.ChromeHit);
        rig.PressCentre(chrome);
        state.IsAsking.ShouldBeTrue();
        log.ShouldBeEmpty();
    }

    // ---- wireframe ----

    private static string Findings(Node tree, DesignScale scale, uint w, uint h)
    {
        var renderer = new WireframeRenderer(w, h);
        var widget = new Widget(renderer) { FontPath = FontPath };
        widget.Tree = tree;
        renderer.Begin();
        widget.Render(w, h, scale);
        return Wireframe.Describe(Wireframe.Check(renderer.Frame));
    }

    [Fact]
    public void Wireframe_finds_nothing_in_the_narrow_choices_at_220_units()
    {
        var state = new ConfirmState { ListId = "camera" };
        state.Ask();
        Findings(Column(Choices(state), 220f), DesignScale.One, 220, 200).ShouldBeEmpty();
    }

    [Fact]
    public void Wireframe_finds_nothing_in_the_remove_strip_at_200_units_scale_1_5()
    {
        var state = new ConfirmState();
        state.Ask();
        Findings(RowOf(Remove(state, 200f)), new DesignScale(1.5f), 300, 240).ShouldBeEmpty();
    }

    // ---- baseline ----

    private static RgbaImage DrawOne(Node tree, uint w, uint h)
    {
        var renderer = new RgbaImageRenderer(w, h);
        renderer.Surface.Clear(DarkPalette.ContentBg);
        var widget = new Widget(renderer) { FontPath = FontPath };
        widget.Tree = tree;
        widget.Render(w, h, DesignScale.One);
        return renderer.Surface;
    }

    // Each form is a modal, and a frame paints one modal at a time, so the two are drawn apart and set side by side.
    private static RgbaImage Draw()
    {
        var a = new ConfirmState { ListId = "camera" };
        a.Ask();
        var b = new ConfirmState();
        b.Ask();
        var left = DrawOne(Column(Choices(a), 220f).Pad(16f), 252u, 150u);
        var right = DrawOne(RowOf(Remove(b, 200f)).Pad(16f), 232u, 150u);
        var img = new RgbaImageRenderer(484u, 150u).Surface;
        img.Clear(DarkPalette.ContentBg);
        var w = (int)img.Width;
        for (var y = 0; y < 150; y++)
        {
            Array.Copy(left.Pixels, y * (int)left.Width * 4, img.Pixels, y * w * 4, (int)left.Width * 4);
            Array.Copy(right.Pixels, y * (int)right.Width * 4, img.Pixels, (y * w + (int)left.Width) * 4, (int)right.Width * 4);
        }

        return img;
    }

    [Fact]
    public void Confirm_narrow_dark()
    {
        var img = Draw();
        var name = "confirm_narrow_dark.png";
        var baselinePath = Path.Combine(BaselineDir, name);
        if (UpdateBaselines)
        {
            var png = PngWriter.Encode(img.Pixels, img.Width, img.Height);
            Directory.CreateDirectory(SourceBaselineDir);
            Directory.CreateDirectory(BaselineDir);
            File.WriteAllBytes(Path.Combine(SourceBaselineDir, name), png);
            File.WriteAllBytes(baselinePath, png);
            return;
        }

        File.Exists(baselinePath).ShouldBeTrue($"Baseline '{name}' is missing; generate it with DIR_LIB_UPDATE_BASELINES=1.");
        var baseline = PngReader.Decode(File.ReadAllBytes(baselinePath));
        baseline.Width.ShouldBe(img.Width);
        baseline.Height.ShouldBe(img.Height);
        var maxDiff = 0;
        for (var i = 0; i < baseline.Pixels.Length; i++) maxDiff = Math.Max(maxDiff, Math.Abs(img.Pixels[i] - baseline.Pixels[i]));
        if (maxDiff > 2)
        {
            PngWriter.Save(Path.ChangeExtension(baselinePath, ".actual.png"), img.Pixels, img.Width, img.Height);
            Assert.Fail($"Baseline mismatch for '{name}': max diff={maxDiff}.");
        }
    }
}
