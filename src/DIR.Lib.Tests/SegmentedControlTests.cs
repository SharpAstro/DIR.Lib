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
/// <see cref="Builder.Segmented{T}(ReadOnlySpan{ButtonGroupOption{T}}, T, Action{T}, UiTheme, ListCursor, string, float)"/>: icon and word per segment, every word dropping at once when the control does not
/// fit (measured, never a host constant), Left/Right and press choosing, disabled segments, and the contrast of its
/// ink in a dark, a light and a one-hue palette. Pixel baselines segmented_wide.png and segmented_narrow.png.
/// </summary>
public class SegmentedControlTests
{
    private enum Mode { Single, Side, Overlay, Slider }

    private static readonly bool UpdateBaselines = Environment.GetEnvironmentVariable("DIR_LIB_UPDATE_BASELINES") == "1";
    private static readonly string FontPath = Path.Combine(AppContext.BaseDirectory, "Fonts", "DejaVuSans.ttf");
    private static readonly string BaselineDir = Path.Combine(AppContext.BaseDirectory, "Baselines");
    private static readonly string SourceBaselineDir = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "Baselines");

    private static UiTheme ThemeOf(UiPalette p) => new() { Palette = p, Metrics = new UiMetrics(14f, 6f, 28f, 24f, 28f) };

    private static readonly UiTheme Dark = ThemeOf(NotificationsRenderTests.Dark);

    private static ButtonGroupOption<Mode>[] Options(string? disabledReason = null) =>
    [
        new(Mode.Single, "Single", IconKind.OpenInPage),
        new(Mode.Side, "Side by side", IconKind.CompareSideBySide),
        new(Mode.Overlay, "Overlay", IconKind.CompareOverlay) { DisabledReason = disabledReason },
        new(Mode.Slider, "Slider with a long word", IconKind.CompareSlider),
    ];

    private static Node Build(UiTheme theme, Mode selected, Action<Mode>? onSelect, ListCursor? cursor = null,
        ButtonGroupOption<Mode>[]? options = null)
        => Builder.Segmented<Mode>(options ?? Options(), selected, onSelect, theme, cursor ?? new ListCursor(), "mode");

    // ---- measured switch ----

    private sealed class FloatCtx : IMeasureContext<float>
    {
        public Size<float> MeasureText(ReadOnlySpan<char> text, float fontSize) => new(text.Length * 8f, 14f);
        public float ToSurface(float designUnits) => designUnits;
        public float ToSurfaceX(float designUnits) => designUnits;
        public float ToSurfaceY(float designUnits) => designUnits;
    }

    private static List<ArrangedNode<float>> Arrange(Node root, float width)
        => [.. Engine.Arrange(root, new Rect<float>(0, 0, width, 40f), new FloatCtx())];

    private static int Words(List<ArrangedNode<float>> a)
        => a.Count(n => n.Node is Node.Leaf { Content: Content.Text });

    [Fact]
    public void Every_word_drops_together_at_the_measured_width_and_each_segment_keeps_its_tooltip()
    {
        var tree = Build(Dark, Mode.Single, _ => { });
        var full = Engine.Measure(tree, new Size<float>(100_000f, 40f), new FloatCtx()).Width;

        var wide = Arrange(tree, full);
        Words(wide).ShouldBe(4);

        var narrow = Arrange(tree, full - 1f);
        Words(narrow).ShouldBe(0);
        var tips = narrow.Where(n => n.Node.Hit is HitResult.ListItemHit).Select(n => n.Node.Tooltip).ToArray();
        tips.Length.ShouldBe(4);
        tips[0].ShouldBe("Single");
        tips[1].ShouldBe("Side by side");
        tips[3].ShouldBe("Slider with a long word");
    }

    [Fact]
    public void The_narrow_form_is_narrower_than_the_full_one()
    {
        var tree = Build(Dark, Mode.Single, _ => { });
        var full = Engine.Measure(tree, new Size<float>(100_000f, 40f), new FloatCtx()).Width;
        var narrow = Engine.Measure(tree, new Size<float>(full - 1f, 40f), new FloatCtx()).Width;
        narrow.ShouldBeLessThan(full);
    }

    [Fact]
    public void The_control_is_a_button_tall_with_a_declared_horizontal_list()
    {
        var tree = Build(Dark, Mode.Single, _ => { });
        Engine.Measure(tree, new Size<float>(100_000f, 100f), new FloatCtx()).Height.ShouldBe(28f);
        tree.DeclaredList.ShouldNotBeNull().Horizontal.ShouldBeTrue();
        tree.NarrowForm!.DeclaredList.ShouldNotBeNull().Horizontal.ShouldBeTrue();
    }

    // ---- input ----

    private sealed class Widget(Renderer<RgbaImage> renderer) : PixelWidgetBase<RgbaImage>(renderer)
    {
        public RgbaImage Surface => ((RgbaImageRenderer)Renderer).Surface;

        public Node Tree { get; set; } = Builder.Box(0, 0);

        public void Render(float width, float height)
        {
            BeginFrame();
            RenderLayout(Tree, new RectF32(0, 0, width, height), FontPath, DesignScale.One);
        }
    }

    private sealed class Rig
    {
        public Mode Selected { get; private set; } = Mode.Single;
        public List<Mode> Chosen { get; } = [];
        public ListCursor Cursor { get; } = new();
        public Widget Widget { get; }
        public InputRouter Router { get; }
        private readonly float _width;
        private readonly ButtonGroupOption<Mode>[] _options;

        private readonly float _pad;

        public Rig(float width = 900f, ButtonGroupOption<Mode>[]? options = null, float pad = 0f)
        {
            _width = width;
            _pad = pad;
            _options = options ?? Options();
            var renderer = new RgbaImageRenderer((uint)width, 60u);
            Widget = new Widget(renderer) { FontPath = FontPath };
            Router = new InputRouter(Widget.Ui, new BackgroundTaskTracker(), static () => { }) { Widgets = () => [Widget] };
            Paint();
        }

        public void Paint()
        {
            var seg = Builder.Segmented<Mode>(_options, Selected, m => { Chosen.Add(m); Selected = m; }, Dark, Cursor, "mode");
            Widget.Tree = _pad > 0f ? Builder.VStack(seg).Pad(_pad) : seg;
            Widget.Surface.Clear(Dark.Palette.ContentBg);
            Widget.Render(_width, 60f);
            Router.AfterPaint();
        }

        public ClickableRegion Region(int index)
        {
            var regions = new List<ClickableRegion>();
            Widget.CollectPaintedRegions(regions);
            return regions.First(r => r.Result is HitResult.ListItemHit h && h.Index == index);
        }

        public void Click(int index)
        {
            var r = Region(index);
            var x = r.X + r.Width / 2f;
            var y = r.Y + r.Height / 2f;
            Router.Handle(new InputEvent.MouseDown(x, y, MouseButton.Left, InputModifier.None, 1));
            Router.Handle(new InputEvent.MouseUp(x, y, MouseButton.Left, InputModifier.None));
            Paint();
        }

        public bool Key(InputKey key)
        {
            var handled = Router.Handle(new InputEvent.KeyDown(key, InputModifier.None));
            Paint();
            return handled;
        }
    }

    [Fact]
    public void A_press_on_another_segment_chooses_it_and_a_press_on_the_chosen_one_does_not()
    {
        var rig = new Rig();
        rig.Click(1);
        rig.Chosen.ShouldBe([Mode.Side]);
        rig.Click(1);
        rig.Chosen.ShouldBe([Mode.Side]);
    }

    [Fact]
    public void Right_and_Left_move_the_choice_and_skip_the_disabled_segment()
    {
        var rig = new Rig(options: Options("Needs two images"));
        rig.Key(InputKey.Right).ShouldBeTrue();
        rig.Selected.ShouldBe(Mode.Side);
        rig.Key(InputKey.Right).ShouldBeTrue();
        rig.Selected.ShouldBe(Mode.Slider); // Overlay (2) is disabled and stepped over
        rig.Key(InputKey.Right).ShouldBeFalse(); // the end reads as an end
        rig.Selected.ShouldBe(Mode.Slider);
        rig.Key(InputKey.Left).ShouldBeTrue();
        rig.Selected.ShouldBe(Mode.Side);
        rig.Chosen.ShouldBe([Mode.Side, Mode.Slider, Mode.Side]);
    }

    [Fact]
    public void Up_and_Down_are_not_this_lists_keys()
    {
        var rig = new Rig();
        rig.Key(InputKey.Down).ShouldBeFalse();
        rig.Chosen.ShouldBeEmpty();
    }

    [Fact]
    public void A_disabled_segment_takes_no_press_and_shows_its_reason()
    {
        var rig = new Rig(options: Options("Needs two images"));
        var region = rig.Region(2);
        region.IsDisabled.ShouldBeTrue();
        region.Tooltip.ShouldBe("Needs two images");
        rig.Click(2);
        rig.Chosen.ShouldBeEmpty();
    }

    [Fact]
    public void A_segment_shortcut_chooses_it()
    {
        ButtonGroupOption<Mode>[] options =
        [
            new(Mode.Single, "Single", IconKind.OpenInPage),
            new(Mode.Side, "Side", IconKind.CompareSideBySide) { Shortcut = new KeyChord(InputKey.D2) },
        ];
        var rig = new Rig(options: options);
        rig.Key(InputKey.D2).ShouldBeTrue();
        rig.Selected.ShouldBe(Mode.Side);
    }

    [Fact]
    public void A_null_onSelect_is_a_display_that_registers_nothing()
    {
        var rig = new Rig();
        rig.Widget.Tree = Build(Dark, Mode.Side, null);
        rig.Widget.Render(900f, 60f);
        var regions = new List<ClickableRegion>();
        rig.Widget.CollectPaintedRegions(regions);
        regions.Count(r => r.Result is HitResult.ListItemHit).ShouldBe(0);
    }

    // ---- own hit ----

    [Fact]
    public void A_selected_option_with_its_own_hit_leaves_the_cursor_closed()
    {
        var own = new HitResult.ButtonHit("mode-side");
        var options = Options();
        options[1] = new ButtonGroupOption<Mode>(Mode.Side, "Side by side", IconKind.CompareSideBySide) { Hit = own };

        var cursor = new ListCursor();
        var tree = Build(Dark, Mode.Side, _ => { }, cursor, options);
        cursor.IsOpen.ShouldBeFalse();
        var arranged = Arrange(tree, 900f);
        arranged.Any(n => Equals(n.Node.Hit, own)).ShouldBeTrue();
        arranged.Any(n => n.Node.Hit is HitResult.ListItemHit { Index: 1 }).ShouldBeFalse();

        var plain = new ListCursor();
        var plainTree = Build(Dark, Mode.Side, _ => { }, plain);
        plain.IsOpen.ShouldBeTrue();
        plain.ListId.ShouldBe("mode");
        plain.Index.ShouldBe(1);
        Arrange(plainTree, 900f).Any(n => n.Node.Hit is HitResult.ListItemHit { Index: 1 }).ShouldBeTrue();
    }

    // ---- contrast ----

    public static TheoryData<string> Palettes => new() { "dark", "light", "onehue" };

    private static UiPalette PaletteNamed(string name) => name switch
    {
        "dark" => NotificationsRenderTests.Dark,
        "light" => NotificationsRenderTests.Light,
        _ => NotificationsRenderTests.OneHue,
    };

    [Theory]
    [MemberData(nameof(Palettes))]
    public void The_chosen_ink_reads_on_the_neutral_pill_and_the_others_on_the_track(string name)
    {
        var p = PaletteNamed(name);
        RGBAColor32.ContrastRatio(p.BodyText, p.SeparatorStrong).ShouldBeGreaterThanOrEqualTo(3f);
        // The unchosen word sits on the track, and on the faint hover pill under the pointer.
        RGBAColor32.ContrastRatio(p.DimText, p.HeaderBg).ShouldBeGreaterThanOrEqualTo(3f);
        RGBAColor32.ContrastRatio(p.DimText, p.Separator).ShouldBeGreaterThanOrEqualTo(2.5f);
    }

    [Theory]
    [MemberData(nameof(Palettes))]
    public void The_painted_chosen_segment_is_a_SeparatorStrong_pill_in_BodyText_and_never_the_accent(string name)
    {
        var p = PaletteNamed(name);
        var arranged = Arrange(Build(ThemeOf(p), Mode.Side, _ => { }), 2000f);
        var chosen = arranged.First(n => n.Node.Hit is HitResult.ListItemHit { Index: 1 });
        chosen.Node.Background.ShouldBe(p.SeparatorStrong);
        chosen.Node.Background.ShouldNotBe(p.Accent);
        InkOf(arranged, chosen).ShouldBe([p.BodyText]);

        var other = arranged.First(n => n.Node.Hit is HitResult.ListItemHit { Index: 0 });
        other.Node.Background.ShouldBeNull();
        other.Node.HoverBackground.ShouldBe(p.Separator);
        // dark and light draw DimText exactly; the one-hue palette draws the lifted ink (#430).
        InkOf(arranged, other).ShouldBe([name == "onehue" ? p.ControlDimText : p.DimText]);
    }

    private static RGBAColor32[] InkOf(List<ArrangedNode<float>> arranged, ArrangedNode<float> cell)
        => [.. arranged.Where(n => n.Node is Node.Leaf { Content: Content.Text } && n.Bounds.X >= cell.Bounds.X
            && n.Bounds.X < cell.Bounds.X + cell.Bounds.Width).Select(n => ((Content.Text)((Node.Leaf)n.Node).Content).Color)];

    [Fact]
    public void The_track_is_one_rounded_HeaderBg_holder_with_no_edge()
    {
        var p = Dark.Palette;
        var tree = Build(Dark, Mode.Single, _ => { });
        tree.Background.ShouldBe(p.HeaderBg);
        tree.CornerRadius.ShouldBe(9f);
        tree.BorderStyle.ShouldBeNull();
    }

    // ---- the old signature, for callers compiled against it ----

    [Fact]
    public void The_original_Segmented_signature_still_exists_beside_the_lockedReason_one()
    {
        var methods = typeof(Builder).GetMethods().Where(m => m.Name == "Segmented").ToArray();
        methods.Length.ShouldBe(5); // the three shapes below, the one that takes a SegmentedLook (#380) and the one that adds wrap (#389)
        // (ReadOnlySpan<ButtonGroupOption<T>>, T, Action<T>?, UiTheme, ListCursor, string, float): the shape a build against 11.x compiled.
        methods.ShouldContain(m => m.GetParameters().Length == 7 && m.GetParameters()[5].ParameterType == typeof(string)
            && m.GetParameters()[6].ParameterType == typeof(float) && m.GetParameters()[4].ParameterType == typeof(ListCursor));
        methods.ShouldContain(m => m.GetParameters().Length == 8 && m.GetParameters()[6].ParameterType == typeof(string)
            && m.GetParameters()[7].ParameterType == typeof(float));
    }

    // ---- locked ----

    [Fact]
    public void A_locked_control_takes_no_press_no_key_and_gives_its_reason_on_every_segment()
    {
        var chosen = new List<Mode>();
        var cursor = new ListCursor();
        var tree = Builder.Segmented<Mode>(Options(), Mode.Single, chosen.Add, Dark, cursor, "mode", "A session is running");
        cursor.IsOpen.ShouldBeFalse();
        tree.DeclaredList.ShouldBeNull();
        tree.NarrowForm!.DeclaredList.ShouldBeNull();
        var cells = Arrange(tree, 900f).Where(n => n.Node.Hit is HitResult.ListItemHit).ToArray();
        cells.Length.ShouldBe(4);
        cells.ShouldAllBe(c => c.Node.DisabledReason == "A session is running");
        tree.Background.ShouldBe(Dark.Palette.PanelBg);
        tree.BorderStyle.ShouldNotBeNull().Color.ShouldBe(Dark.Palette.Separator);
    }

    // ---- focus ring ----

    private static RGBAColor32 PixelAt(RgbaImage img, int x, int y)
    {
        var i = (y * img.Width + x) * 4;
        return new RGBAColor32(img.Pixels[i], img.Pixels[i + 1], img.Pixels[i + 2], img.Pixels[i + 3]);
    }

    // The y of a pixel in the ring's band above the first segment (the track is 2 units above it; ring gap 2, width 2).
    private static int RingBandY(ClickableRegion first) => (int)first.Y - 2 - 3;

    [Fact]
    public void The_track_is_ringed_while_its_list_holds_the_keyboard_and_not_otherwise()
    {
        var rig = new Rig(pad: 12f);
        var ring = Dark.Palette.Focus;
        var x = (int)rig.Region(0).X + 10;
        var y = RingBandY(rig.Region(0));

        PixelAt(rig.Widget.Surface, x, y).ShouldNotBe(ring);   // untouched: no ring, the list is only the one on the frame

        rig.Click(1);                                          // a press in the list gives it the keyboard
        PixelAt(rig.Widget.Surface, x, y).ShouldBe(ring);

        rig.Key(InputKey.Right).ShouldBeTrue();                // and the arrows keep it
        PixelAt(rig.Widget.Surface, x, y).ShouldBe(ring);

        rig.Router.Handle(new InputEvent.MouseDown(1f, 1f, MouseButton.Left, InputModifier.None, 1)); // a press elsewhere
        rig.Router.Handle(new InputEvent.MouseUp(1f, 1f, MouseButton.Left, InputModifier.None));
        rig.Paint();
        PixelAt(rig.Widget.Surface, x, y).ShouldNotBe(ring);
    }

    [Fact]
    public void A_locked_control_never_rings()
    {
        var rig = new Rig(pad: 12f);
        rig.Click(1);
        var ring = Dark.Palette.Focus;
        var x = (int)rig.Region(0).X + 10;
        var y = RingBandY(rig.Region(0));
        PixelAt(rig.Widget.Surface, x, y).ShouldBe(ring);
        rig.Widget.Tree = Builder.VStack(Builder.Segmented<Mode>(Options(), Mode.Side, _ => { }, Dark, rig.Cursor, "mode", "Locked")).Pad(12f);
        rig.Widget.Surface.Clear(Dark.Palette.ContentBg);
        rig.Widget.Render(900f, 60f);
        PixelAt(rig.Widget.Surface, x, y).ShouldNotBe(ring);
    }

    // ---- baselines ----

    private static RgbaImage Draw(UiTheme theme, float width)
    {
        var renderer = new RgbaImageRenderer((uint)width, 56u);
        renderer.Surface.Clear(theme.Palette.ContentBg);
        var widget = new Widget(renderer) { FontPath = FontPath };
        widget.Tree = Builder.VStack(
            Builder.Spacer().HFixed(12f),
            Builder.HStack(Builder.Spacer().WFixed(12f), Build(theme, Mode.Side, _ => { }), Builder.Spacer().WFixed(12f)).HFixed(theme.Metrics.ButtonHeight)
        ).Stretch();
        widget.Render(width, 56f);
        return renderer.Surface;
    }

    [Fact] public void Wide() => CompareBaseline(Draw(Dark, 640f), "segmented_wide.png");

    [Fact] public void Narrow() => CompareBaseline(Draw(Dark, 232f), "segmented_narrow.png");

    // ---- the segments screen: States panel and tianwen's rows ----

    private static ButtonGroupOption<string>[] Of(params string[] words) => [.. words.Select(w => new ButtonGroupOption<string>(w, w))];

    // tianwen's Dark palette as the segments screen draws it (its focus ring is the accent orange).
    private static RGBAColor32 Hex(int rgb) => new((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 0xff);

    private static readonly UiTheme Tianwen = ThemeOf(new UiPalette
    {
        ContentBg = Hex(0x101318), PanelBg = Hex(0x171b22), HeaderBg = Hex(0x1e232c), Separator = Hex(0x2a3039),
        SeparatorStrong = Hex(0x3c444f), BodyText = Hex(0xe2e6ec), DimText = Hex(0x8b939f), Accent = Hex(0xff5e00),
        Selection = Hex(0x302820), Info = Hex(0x7cc4ff), Warn = Hex(0xccac18), Error = Hex(0xff7a70), Focus = Hex(0xff5e00),
        Success = Hex(0x4cc38a),
    });

    private static Node Seg(UiTheme t, string[] words, string chosen, string listId, string? locked = null, bool fill = false)
        => Builder.Segmented<string>(Of(words), chosen, _ => { }, t, new ListCursor(), listId, locked, fillTrack: fill, fontSize: 14f).HFixed(30f);

    private static Node StateCard(UiTheme t, Node seg, string caption)
        => Builder.VStack(seg, Builder.Text(caption, 12f, t.Palette.DimText, TextAlign.Center).WStar())
            .WithGap(10f).Pad(12f).WFixed(250f).HFixed(84f).Bg(t.Palette.PanelBg).Radius(8f);

    private static Node SettingRow(UiTheme t, string title, string sub, Node seg)
        => Builder.HStack(
                Builder.VStack(Builder.Text(title, 14f, t.Palette.BodyText), Builder.Text(sub, 12f, t.Palette.DimText)).WithGap(2f).WFixed(304f),
                Builder.VStack(Builder.Spacer().Stretch(), seg.WStar(), Builder.Spacer().Stretch()).WFixed(300f))
            .WithGap(12f).Pad(12f).HFixed(56f);

    private static Node TianwenRows(UiTheme t)
        => Builder.VStack(
                SettingRow(t, "Stretch", "Frame preview", Seg(t, ["Linear", "Auto STF", "Histogram"], "Linear", "stretch", fill: true)),
                Builder.Spacer().HFixed(1f).Bg(t.Palette.Separator),
                SettingRow(t, "Recenter", "Planetary capture", Seg(t, ["Off", "Auto", "Manual"], "Off", "recenter", fill: true)),
                Builder.Spacer().HFixed(1f).Bg(t.Palette.Separator),
                SettingRow(t, "Theme", "Home board header", Seg(t, ["Light", "Dark", "Night", "System"], "Dark", "theme", fill: true)))
            .Bg(t.Palette.PanelBg).Radius(8f).WFixed(640f).HFixed(56f * 3 + 2f);

    private static RgbaImage DrawPanel(UiTheme theme, Node tree, int width, int height, string? hoverList = null, string? keyboardList = null)
    {
        var renderer = new RgbaImageRenderer((uint)width, (uint)height);
        renderer.Surface.Clear(theme.Palette.ContentBg);
        var widget = new Widget(renderer) { FontPath = FontPath };
        widget.Ui.KeyboardListId = keyboardList;
        widget.Tree = Builder.VStack(tree).Pad(20f);
        widget.Render(width, height);
        if (hoverList is not null)
        {
            var regions = new List<ClickableRegion>();
            widget.CollectPaintedRegions(regions);
            var auto = regions.First(r => r.Result is HitResult.ListItemHit h && h.ListId == hoverList && h.Index == 1);
            widget.Pointer = (auto.X + auto.Width / 2f, auto.Y + auto.Height / 2f);
            renderer.Surface.Clear(theme.Palette.ContentBg);
            widget.Render(width, height);
        }

        return renderer.Surface;
    }

    [Fact]
    public void States_panel() => CompareBaseline(DrawPanel(Tianwen, Builder.HStack(
            StateCard(Tianwen, Seg(Tianwen, ["Off", "Auto", "Manual"], "Manual", "hover"), "Hover on Auto"),
            StateCard(Tianwen, Seg(Tianwen, ["Off", "Auto", "Manual"], "Auto", "locked", "A session is running"), "Locked"),
            StateCard(Tianwen, Seg(Tianwen, ["Off", "Auto", "Manual"], "Auto", "focus"), "Keyboard focus (← → move)")).WithGap(10f).HFixed(84f),
        830, 124, hoverList: "hover", keyboardList: "focus"), "segmented_states.png");

    [Fact]
    public void Tianwen_rows() => CompareBaseline(DrawPanel(Tianwen, TianwenRows(Tianwen), 680, 208), "segmented_tianwen_rows.png");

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

    // ---- cell form (#299) ----

    /// <summary>Modelled on Console.Lib's CellMeasureContext.PixelAuthored: 8x16 cells, padding floors, a border is a cell.</summary>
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

    private static List<ArrangedNode<int>> ArrangeCells(Node root, int width)
        => [.. Engine.Arrange(root, new Rect<int>(0, 0, width, 3), new CellCtx())];

    public static IEnumerable<object[]> Overloads()
    {
        yield return new object[] { "enabled" };
        yield return new object[] { "locked" };
        yield return new object[] { "display" };
    }

    private static Node BuildFor(string kind) => kind switch
    {
        "locked" => Builder.Segmented<Mode>(Options(), Mode.Single, _ => { }, Dark, new ListCursor(), "mode", "Not now"),
        "display" => Build(Dark, Mode.Single, null),
        _ => Build(Dark, Mode.Single, _ => { }),
    };

    private static int WordCount(List<ArrangedNode<int>> a) => a.Count(n => n.Node is Node.Leaf { Content: Content.Text });

    [Theory]
    [MemberData(nameof(Overloads))]
    public void Every_overload_carries_a_cell_form_wide_and_narrow(string kind)
    {
        var tree = BuildFor(kind);
        tree.CellForm.ShouldNotBeNull();
        tree.CellForm!.NarrowForm.ShouldNotBeNull();
    }

    [Theory]
    [MemberData(nameof(Overloads))]
    public void On_cells_the_segments_are_one_row_with_no_container_fill_and_words_inside_their_segments(string kind)
    {
        var tree = BuildFor(kind);
        var form = tree.CellForm!;
        form.Background.ShouldBeNull();
        form.BorderStyle.ShouldBeNull();
        form.CornerRadius.ShouldBe(0f);

        var a = ArrangeCells(tree, 80);
        var texts = a.Where(n => n.Node is Node.Leaf { Content: Content.Text }).ToList();
        texts.Count.ShouldBe(4);
        var segs = a.Where(n => n.Node.Background is not null).ToList();
        segs.Count.ShouldBe(4);
        foreach (var seg in segs) seg.Bounds.Height.ShouldBe(1);
        for (var i = 0; i < 4; i++)
        {
            var t = texts[i];
            var s = segs[i];
            (t.Bounds.X >= s.Bounds.X && t.Bounds.X + t.Bounds.Width <= s.Bounds.X + s.Bounds.Width
                && t.Bounds.Y >= s.Bounds.Y && t.Bounds.Y + t.Bounds.Height <= s.Bounds.Y + s.Bounds.Height).ShouldBeTrue($"word {i} inside segment {i}");
        }
    }

    [Theory]
    [InlineData("enabled")]
    [InlineData("locked")]
    public void On_cells_each_segment_registers_its_own_distinct_non_empty_hit_rect(string kind)
    {
        var hits = ArrangeCells(BuildFor(kind), 80).Where(n => n.Node.Hit is HitResult.ListItemHit).ToList();
        hits.Count.ShouldBe(4);
        foreach (var h in hits) (h.Bounds.Width > 0 && h.Bounds.Height > 0).ShouldBeTrue();
        hits.Select(h => h.Bounds.X).Distinct().Count().ShouldBe(4);
        for (var i = 1; i < hits.Count; i++) hits[i].Bounds.X.ShouldBeGreaterThanOrEqualTo(hits[i - 1].Bounds.X + hits[i - 1].Bounds.Width);
    }

    [Theory]
    [MemberData(nameof(Overloads))]
    public void On_cells_the_words_drop_together_when_there_is_too_little_room(string kind)
    {
        var tree = BuildFor(kind);
        var full = Engine.Measure(tree, new Size<int>(1000, 3), new CellCtx()).Width;
        WordCount(ArrangeCells(tree, full)).ShouldBe(4);
        var tight = ArrangeCells(tree, full - 1);
        WordCount(tight).ShouldBe(0);
        tight.Count(n => n.Node is Node.Leaf { Content: Content.Icon }).ShouldBe(4);
    }

    private static Node After() => new Node.Leaf(new Content.Text("after"));

    [Theory]
    [MemberData(nameof(Overloads))]
    public void On_cells_inside_an_HStack_the_control_is_one_row_and_measure_matches_arrange(string kind)
    {
        var tree = BuildFor(kind);
        var row = Builder.HStack(tree, After());
        var measured = Engine.Measure(row, new Size<int>(80, 5), new CellCtx());
        measured.Height.ShouldBe(1);
        var a = ArrangeCells(row, 80);
        var control = a.First(n => n.Node.IsArrangedFormOf(tree)).Bounds;
        control.Height.ShouldBe(1);
        control.Width.ShouldBe(Engine.Measure(tree, new Size<int>(80, 5), new CellCtx()).Width);
        a.First(n => n.Node is Node.Leaf { Content: Content.Text { Value: "after" } }).Bounds.X.ShouldBe(control.Width);
    }

    [Theory]
    [MemberData(nameof(Overloads))]
    public void On_cells_inside_a_VStack_the_next_sibling_sits_at_row_one_and_measure_matches_arrange(string kind)
    {
        var tree = BuildFor(kind);
        var col = Builder.VStack(tree, After());
        Engine.Measure(col, new Size<int>(80, 6), new CellCtx()).Height.ShouldBe(2);
        var a = ArrangeCells(col, 80);
        a.First(n => n.Node.IsArrangedFormOf(tree)).Bounds.Height.ShouldBe(1);
        var after = a.First(n => n.Node is Node.Leaf { Content: Content.Text { Value: "after" } });
        after.Bounds.Y.ShouldBe(1);
        (after.Bounds.Y + after.Bounds.Height).ShouldBe(2);
    }
}
