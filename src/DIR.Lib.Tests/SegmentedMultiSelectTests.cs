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
/// The multi-select form, <see cref="Builder.SegmentedMany{T}"/> (#380): a plain press picks one value and Shift or Ctrl toggles it
/// (through <see cref="SegmentedSelection.Next{T}"/>), Left and Right only move the keyboard while Enter and Space press the
/// segment under it, disabled and locked segments take no press, chosen neighbours are one run (no divider, no gap, square
/// inner corners), the cell form is one row, ink holds 4.5:1 on the chosen fill, and pixel baselines of 2, 3 and 5 segments with
/// runs, wide and narrow, in both looks and four palettes. In memory against <see cref="RgbaImageRenderer"/> and <see cref="InputRouter"/>.
/// </summary>
public class SegmentedMultiSelectTests
{
    private enum M { A, B, C, D, E }

    private static readonly bool UpdateBaselines = Environment.GetEnvironmentVariable("DIR_LIB_UPDATE_BASELINES") == "1";
    private static readonly string FontPath = Path.Combine(AppContext.BaseDirectory, "Fonts", "DejaVuSans.ttf");
    private static readonly string BaselineDir = Path.Combine(AppContext.BaseDirectory, "Baselines");
    private static readonly string SourceBaselineDir = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "Baselines");

    private static UiTheme ThemeOf(UiPalette p) => new() { Palette = p, Metrics = new UiMetrics(14f, 6f, 28f, 24f, 28f) };

    private static UiPalette PaletteNamed(string name) => name switch
    {
        "dark" => NotificationsRenderTests.Dark,
        "light" => NotificationsRenderTests.Light,
        "pale" => NotificationsRenderTests.Dark with { Accent = new(0x00, 0xe5, 0xd5, 0xff) },
        _ => NotificationsRenderTests.Light with { Accent = new(0x00, 0x63, 0xb1, 0xff) },
    };

    public static TheoryData<string> Palettes => new() { "dark", "light", "pale", "deep" };

    private static ButtonGroupOption<M>[] Options(int count, string? disabledB = null)
    {
        ButtonGroupOption<M>[] all =
        [
            new(M.A, "Single", IconKind.OpenInPage),
            new(M.B, "Side by side", IconKind.CompareSideBySide) { DisabledReason = disabledB },
            new(M.C, "Overlay", IconKind.CompareOverlay),
            new(M.D, "Slider", IconKind.CompareSlider),
            new(M.E, "Flicker", IconKind.Refresh),
        ];
        return [.. all.Take(count)];
    }

    private static Node Build(UiTheme theme, int count, IReadOnlySet<M> chosen, SegmentedLook look, Action<M, InputModifier>? onPress = null,
        ListCursor? cursor = null, string? locked = null, ButtonGroupOption<M>[]? options = null)
        => Builder.SegmentedMany<M>(options ?? Options(count), chosen, onPress ?? ((_, _) => { }), theme, cursor ?? new ListCursor(), "m", look, locked);

    private sealed class FloatCtx : IMeasureContext<float>
    {
        public Size<float> MeasureText(ReadOnlySpan<char> text, float fontSize) => new(text.Length * 8f, 14f);
        public float ToSurface(float designUnits) => designUnits;
        public float ToSurfaceX(float designUnits) => designUnits;
        public float ToSurfaceY(float designUnits) => designUnits;
    }

    private static List<ArrangedNode<float>> Arrange(Node root, float width)
        => [.. Engine.Arrange(root, new Rect<float>(0, 0, width, 40f), new FloatCtx())];

    // ---- the selection rule ----

    [Fact]
    public void A_plain_press_picks_only_that_value_and_shift_or_ctrl_toggles_it()
    {
        IReadOnlySet<M> set = new HashSet<M> { M.A, M.C };
        SegmentedSelection.Next(set, M.B, InputModifier.None).ShouldBe([M.B], ignoreOrder: true);
        SegmentedSelection.Next(set, M.A, InputModifier.None).ShouldBe([M.A], ignoreOrder: true);
        SegmentedSelection.Next(set, M.B, InputModifier.Shift).ShouldBe([M.A, M.B, M.C], ignoreOrder: true);
        SegmentedSelection.Next(set, M.A, InputModifier.Ctrl).ShouldBe([M.C], ignoreOrder: true);
        SegmentedSelection.Next(set, M.A, InputModifier.Shift | InputModifier.Ctrl).ShouldBe([M.C], ignoreOrder: true);
        set.Count.ShouldBe(2); // the caller's set is not changed
    }

    // ---- input through the router ----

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
        public HashSet<M> Chosen { get; private set; } = [M.A];
        public List<(M Value, InputModifier Mods)> Presses { get; } = [];
        public ListCursor Cursor { get; } = new();
        public Widget Widget { get; }
        public InputRouter Router { get; }
        private readonly string? _locked;
        private readonly ButtonGroupOption<M>[] _options;

        public Rig(string? locked = null, string? disabledB = null)
        {
            _locked = locked;
            _options = Options(3, disabledB);
            var renderer = new RgbaImageRenderer(900u, 60u);
            Widget = new Widget(renderer) { FontPath = FontPath };
            Router = new InputRouter(Widget.Ui, new BackgroundTaskTracker(), static () => { }) { Widgets = () => [Widget] };
            Paint();
        }

        public void Paint()
        {
            var theme = ThemeOf(NotificationsRenderTests.Dark);
            // Room around the bar, so a focus ring is not clipped by the surface edge.
            var bar = Build(theme, 3, Chosen, SegmentedLook.Neutral, (v, m) =>
            {
                Presses.Add((v, m));
                Chosen = SegmentedSelection.Next(Chosen, v, m);
            }, Cursor, _locked, _options);
            Widget.Tree = Builder.VStack(Builder.Spacer().HFixed(12f),
                Builder.HStack(Builder.Spacer().WFixed(12f), bar, Builder.Spacer().WFixed(12f)).HFixed(theme.Metrics.ButtonHeight)).Stretch();
            Widget.Surface.Clear(NotificationsRenderTests.Dark.ContentBg);
            Widget.Render(900f, 60f);
            Router.AfterPaint();
        }

        public void Click(int index, InputModifier mods = InputModifier.None)
        {
            var regions = new List<ClickableRegion>();
            Widget.CollectPaintedRegions(regions);
            var r = regions.First(x => x.Result is HitResult.ListItemHit h && h.Index == index);
            var x = r.X + r.Width / 2f;
            var y = r.Y + r.Height / 2f;
            Router.Handle(new InputEvent.MouseDown(x, y, MouseButton.Left, mods, 1));
            Router.Handle(new InputEvent.MouseUp(x, y, MouseButton.Left, mods));
            Paint();
        }

        public bool Key(InputKey key, InputModifier mods = InputModifier.None)
        {
            var handled = Router.Handle(new InputEvent.KeyDown(key, mods));
            Paint();
            return handled;
        }
    }

    [Fact]
    public void A_plain_click_picks_one_and_shift_or_ctrl_click_adds_or_removes()
    {
        var rig = new Rig();
        rig.Click(2);
        rig.Chosen.ShouldBe([M.C], ignoreOrder: true);
        rig.Click(0, InputModifier.Shift);
        rig.Chosen.ShouldBe([M.A, M.C], ignoreOrder: true);
        rig.Click(2, InputModifier.Ctrl);
        rig.Chosen.ShouldBe([M.A], ignoreOrder: true);
        rig.Presses.Select(p => p.Mods).ShouldBe([InputModifier.None, InputModifier.Shift, InputModifier.Ctrl]);
        // a press on a chosen segment is a press too (the toggle off), unlike the single-select control
        rig.Click(0);
        rig.Presses.Count.ShouldBe(4);
    }

    [Fact]
    public void Left_and_Right_only_move_the_keyboard_and_Enter_and_Space_toggle()
    {
        var rig = new Rig();
        rig.Key(InputKey.Right).ShouldBeTrue();
        rig.Presses.ShouldBeEmpty(); // no select-on-step
        rig.Chosen.ShouldBe([M.A], ignoreOrder: true);
        rig.Cursor.Index.ShouldBe(0); // the cursor was not open, so the first step lands on the first segment
        rig.Key(InputKey.Right);
        rig.Cursor.Index.ShouldBe(1);
        rig.Key(InputKey.Enter, InputModifier.Shift).ShouldBeTrue();
        rig.Chosen.ShouldBe([M.A, M.B], ignoreOrder: true);
        rig.Key(InputKey.Right);
        rig.Key(InputKey.Space, InputModifier.Ctrl).ShouldBeTrue();
        rig.Chosen.ShouldBe([M.A, M.B, M.C], ignoreOrder: true);
        rig.Key(InputKey.Left);
        rig.Key(InputKey.Space).ShouldBeTrue(); // plain Space picks only the segment under the cursor
        rig.Chosen.ShouldBe([M.B], ignoreOrder: true);
        rig.Key(InputKey.Up).ShouldBeFalse();
    }

    [Fact]
    public void A_disabled_segment_takes_no_press_and_a_locked_control_takes_none_at_all()
    {
        var rig = new Rig(disabledB: "Needs two images");
        rig.Click(1);
        rig.Click(1, InputModifier.Shift);
        rig.Presses.ShouldBeEmpty();
        rig.Click(2);
        rig.Presses.Count.ShouldBe(1);

        var locked = new Rig(locked: "Not now");
        locked.Click(1);
        locked.Click(2, InputModifier.Shift);
        locked.Key(InputKey.Right);
        locked.Key(InputKey.Enter);
        locked.Presses.ShouldBeEmpty();
    }

    [Fact]
    public void A_null_handler_makes_a_display_that_registers_nothing()
    {
        var tree = Builder.SegmentedMany<M>(Options(3), new HashSet<M> { M.A }, null, ThemeOf(NotificationsRenderTests.Dark), new ListCursor(), "m");
        Arrange(tree, 900f).Count(n => n.Node.Hit is HitResult.ListItemHit).ShouldBe(0);
    }

    // ---- runs ----

    [Theory]
    [InlineData(SegmentedLook.Neutral)]
    [InlineData(SegmentedLook.Accent)]
    public void Adjacent_chosen_segments_are_one_run_with_no_gap_and_no_divider(SegmentedLook look)
    {
        var theme = ThemeOf(NotificationsRenderTests.Dark);
        var fill = look == SegmentedLook.Accent ? theme.Controls.SegmentedAccentOrDerived.ChosenFill : theme.Palette.SeparatorStrong;
        var divider = theme.Controls.SegmentedAccentOrDerived.Edge;

        // A, B chosen of five: one run of two, then C, D, E apart.
        var a = Arrange(Build(theme, 5, new HashSet<M> { M.A, M.B }, look), 900f);
        var cells = a.Where(n => n.Node.Hit is HitResult.ListItemHit).ToList();
        cells.Count.ShouldBe(5);
        var runs = a.Where(n => n.Node.Background == fill && n.Node.Hit is null && n.Node is Node.Stack).ToList();
        runs.Count.ShouldBe(1);
        (cells[1].Bounds.X - (cells[0].Bounds.X + cells[0].Bounds.Width)).ShouldBe(0f);
        runs[0].Bounds.X.ShouldBe(cells[0].Bounds.X);
        (runs[0].Bounds.X + runs[0].Bounds.Width).ShouldBe(cells[1].Bounds.X + cells[1].Bounds.Width, 0.01f);
        runs[0].Node.CornerRadius.ShouldBe(look == SegmentedLook.Accent ? theme.Metrics.ButtonHeight / 2f - theme.Controls.SegmentedAccentOrDerived.LineWidth : Builder.SegmentRadius);
        cells.Take(2).ShouldAllBe(c => c.Node.Background == null); // the fill is the run's, not the segments'
        if (look == SegmentedLook.Accent)
        {
            // a ring-coloured divider between each pair of items (run, C, D, E), none inside the run
            a.Count(n => n.Node is not Node.Stack && n.Node.Hit is null && n.Node.Background == divider && n.Bounds.Width == 1f).ShouldBe(3);
        }

        // A and C chosen with B between: two runs, apart.
        var b = Arrange(Build(theme, 3, new HashSet<M> { M.A, M.C }, look), 900f);
        b.Count(n => n.Node.Background == fill && n.Node.Hit is null && n.Node is Node.Stack).ShouldBe(2);
    }

    [Fact]
    public void A_run_is_painted_as_one_solid_fill_with_round_outer_ends_and_square_inner_ones()
    {
        var theme = ThemeOf(NotificationsRenderTests.Dark);
        var fill = theme.Controls.SegmentedAccentOrDerived.ChosenFill;
        var renderer = new RgbaImageRenderer(640u, 56u);
        renderer.Surface.Clear(theme.Palette.ContentBg);
        var widget = new Widget(renderer) { FontPath = FontPath };
        var bar = Build(theme, 3, new HashSet<M> { M.A, M.B }, SegmentedLook.Accent);
        widget.Tree = Builder.VStack(Builder.Spacer().HFixed(12f),
            Builder.HStack(Builder.Spacer().WFixed(12f), bar, Builder.Spacer().WFixed(12f)).HFixed(theme.Metrics.ButtonHeight)).Stretch();
        widget.Render(640f, 56f);

        var cells = new List<ClickableRegion>();
        widget.CollectPaintedRegions(cells);
        var first = cells.First(r => r.Result is HitResult.ListItemHit { Index: 0 });
        var second = cells.First(r => r.Result is HitResult.ListItemHit { Index: 1 });
        var seamX = (int)MathF.Round(second.X);
        var top = (int)MathF.Round(first.Y) + 1;
        var mid = (int)MathF.Round(first.Y + first.Height / 2f);
        var img = widget.Surface;

        // The seam: every row of the run, top included, is the chosen fill on both sides (square inner corners).
        for (var y = top; y <= mid; y += 3)
        {
            PixelAt(img, seamX - 1, y).ShouldBe(fill, $"y={y}");
            PixelAt(img, seamX, y).ShouldBe(fill, $"y={y}");
        }

        // The outer left end is round: the top-left corner pixel of the first segment is not the fill.
        PixelAt(img, (int)MathF.Round(first.X) + 1, top).ShouldNotBe(fill);
        PixelAt(img, (int)MathF.Round(first.X) + 2, mid).ShouldBe(fill);
    }

    private static RGBAColor32 PixelAt(RgbaImage img, int x, int y)
    {
        var i = (y * img.Width + x) * 4;
        return new RGBAColor32(img.Pixels[i], img.Pixels[i + 1], img.Pixels[i + 2], img.Pixels[i + 3]);
    }

    // ---- contrast ----

    [Theory]
    [MemberData(nameof(Palettes))]
    public void Ink_reads_at_4_5_to_1_on_the_chosen_fill_in_both_looks(string name)
    {
        var p = PaletteNamed(name);
        var theme = ThemeOf(p);
        var s = theme.Controls.SegmentedAccentOrDerived;
        RGBAColor32.ContrastRatio(s.ChosenInk, s.ChosenFill).ShouldBeGreaterThanOrEqualTo(4.5f);
        RGBAColor32.ContrastRatio(s.TintInk, s.TintFill).ShouldBeGreaterThanOrEqualTo(4.5f);

        foreach (var look in new[] { SegmentedLook.Neutral, SegmentedLook.Accent })
        {
            var a = Arrange(Build(theme, 3, new HashSet<M> { M.A, M.B }, look), 900f);
            var run = a.First(n => n.Node is Node.Stack && n.Node.Hit is null && n.Node.Background is not null && n.Node.CornerRadius > 0f
                && n.Node.Background != s.TintFill);
            var ink = ((Content.Text)((Node.Leaf)a.First(n => n.Node is Node.Leaf { Content: Content.Text } && n.Bounds.X >= run.Bounds.X).Node).Content).Color;
            RGBAColor32.ContrastRatio(ink, run.Node.Background!.Value).ShouldBeGreaterThanOrEqualTo(4.5f, $"{name} {look}");
        }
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
    [InlineData(SegmentedLook.Neutral)]
    [InlineData(SegmentedLook.Accent)]
    public void On_cells_it_is_one_row_with_every_chosen_segment_filled(SegmentedLook look)
    {
        var theme = ThemeOf(NotificationsRenderTests.Dark);
        var tree = Build(theme, 5, new HashSet<M> { M.A, M.B, M.D }, look);
        tree.CellForm.ShouldNotBeNull();
        var a = Engine.Arrange(tree, new Rect<int>(0, 0, 100, 3), new CellCtx()).ToList();
        var segs = a.Where(n => n.Node.Hit is HitResult.ListItemHit).ToList();
        segs.Count.ShouldBe(5);
        segs.ShouldAllBe(n => n.Bounds.Height == 1);
        segs.Select(n => n.Bounds.Y).Distinct().Count().ShouldBe(1);
        var chosenFill = look == SegmentedLook.Accent ? theme.Controls.SegmentedAccentOrDerived.ChosenFill : theme.Palette.SeparatorStrong;
        segs.Where(n => n.Node.Background == chosenFill).Select(n => segs.IndexOf(n)).ShouldBe([0, 1, 3]);
    }

    // ---- baselines ----

    private static readonly Dictionary<int, M[]> ChosenOf = new()
    {
        [2] = [M.B],
        [3] = [M.A, M.B],
        [5] = [M.A, M.B, M.D],
    };

    private static RgbaImage Draw(UiTheme theme, int count, SegmentedLook look, float width)
    {
        var renderer = new RgbaImageRenderer((uint)width, 56u);
        renderer.Surface.Clear(theme.Palette.ContentBg);
        var widget = new Widget(renderer) { FontPath = FontPath };
        widget.Tree = Builder.VStack(
            Builder.Spacer().HFixed(12f),
            Builder.HStack(Builder.Spacer().WFixed(12f), Build(theme, count, new HashSet<M>(ChosenOf[count]), look), Builder.Spacer().WFixed(12f))
                .HFixed(theme.Metrics.ButtonHeight)).Stretch();
        widget.Render(width, 56f);
        return renderer.Surface;
    }

    private static (int Count, float Wide, float Narrow)[] Sizes => [(2, 520f, 120f), (3, 640f, 160f), (5, 860f, 230f)];

    public static TheoryData<string, string, int, bool> BaselineCases
    {
        get
        {
            var data = new TheoryData<string, string, int, bool>();
            foreach (var palette in new[] { "dark", "light", "pale", "deep" })
            {
                foreach (var look in new[] { "accent", "neutral" })
                {
                    // The neutral look is pinned in the two stock palettes; the accent look in all four.
                    if (look == "neutral" && palette is "pale" or "deep") continue;
                    foreach (var (count, _, _) in Sizes)
                    {
                        data.Add(palette, look, count, true);
                        data.Add(palette, look, count, false);
                    }
                }
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(BaselineCases))]
    public void Baseline(string palette, string look, int count, bool wide)
    {
        var size = Sizes.First(s => s.Count == count);
        var img = Draw(ThemeOf(PaletteNamed(palette)), count, look == "accent" ? SegmentedLook.Accent : SegmentedLook.Neutral, wide ? size.Wide : size.Narrow);
        CompareBaseline(img, $"segmented_many_{look}_{palette}_{count}_{(wide ? "wide" : "narrow")}.png");
    }

    // ---- keyboard mark, hover, divider, comparer, Space opt-in ----

    private static int FocusPixels(RgbaImage img, int x0, int x1, RGBAColor32 focus)
    {
        var n = 0;
        for (var y = 0; y < (int)img.Height; y++)
        {
            for (var x = Math.Max(0, x0); x < Math.Min((int)img.Width, x1); x++)
            {
                var i = (y * (int)img.Width + x) * 4;
                if (img.Pixels[i] == focus.Red && img.Pixels[i + 1] == focus.Green && img.Pixels[i + 2] == focus.Blue) n++;
            }
        }

        return n;
    }

    [Fact]
    public void After_Right_only_the_segment_under_the_cursor_paints_the_focus_mark()
    {
        var rig = new Rig();
        var focus = NotificationsRenderTests.Dark.Focus;
        int[] Bands()
        {
            var regions = new List<ClickableRegion>();
            rig.Widget.CollectPaintedRegions(regions);
            return [.. Enumerable.Range(0, 3).Select(i =>
            {
                var r = regions.First(x => x.Result is HitResult.ListItemHit h && h.Index == i);
                return FocusPixels(rig.Widget.Surface, (int)r.X + 8, (int)(r.X + r.Width) - 8, focus);
            })];
        }

        Bands().ShouldAllBe(n => n == 0); // nobody has touched the control: no mark
        rig.Key(InputKey.Right);
        var first = Bands();
        first[0].ShouldBeGreaterThan(0);
        first[1].ShouldBe(0);
        first[2].ShouldBe(0);
        rig.Key(InputKey.Right);
        var after = Bands();
        after[0].ShouldBe(0);
        after[1].ShouldBeGreaterThan(0);
        after[2].ShouldBe(0);
    }

    [Fact]
    public void With_the_keyboard_held_after_a_click_only_the_cursors_segment_is_ringed_never_the_whole_bar()
    {
        // A press on a row makes the router hand the list the keyboard (KeyboardListId); the bar must not ring itself
        // then, or the bar's ring and the segment's ring show at once.
        var rig = new Rig();
        var focus = NotificationsRenderTests.Dark.Focus;
        int[] Bands()
        {
            var regions = new List<ClickableRegion>();
            rig.Widget.CollectPaintedRegions(regions);
            return [.. Enumerable.Range(0, 3).Select(i =>
            {
                var r = regions.First(x => x.Result is HitResult.ListItemHit h && h.Index == i);
                return FocusPixels(rig.Widget.Surface, (int)r.X + 8, (int)(r.X + r.Width) - 8, focus);
            })];
        }

        rig.Click(1);
        rig.Widget.Ui.KeyboardListId.ShouldNotBeNull();
        var clicked = Bands();
        clicked[0].ShouldBe(0);
        clicked[1].ShouldBeGreaterThan(0);
        clicked[2].ShouldBe(0);

        rig.Key(InputKey.Right);
        var stepped = Bands();
        stepped[0].ShouldBe(0);
        stepped[1].ShouldBe(0);
        stepped[2].ShouldBeGreaterThan(0);
    }

    [Theory]
    [InlineData(SegmentedLook.Neutral)]
    [InlineData(SegmentedLook.Accent)]
    public void A_chosen_segment_has_a_hover_and_pressed_fill_since_it_takes_a_press(SegmentedLook look)
    {
        var theme = ThemeOf(NotificationsRenderTests.Dark);
        var cells = Arrange(Build(theme, 3, new HashSet<M> { M.A }, look), 900f).Where(n => n.Node.Hit is HitResult.ListItemHit).ToList();
        cells[0].Node.HoverBackground.ShouldNotBeNull();
        cells[0].Node.PressedBackground.ShouldNotBeNull();
        cells[0].Node.HoverBackground.ShouldNotBe(cells[1].Node.HoverBackground);
    }

    [Fact]
    public void The_accent_divider_is_centred_on_the_bar()
    {
        var theme = ThemeOf(NotificationsRenderTests.Dark);
        var divider = theme.Controls.SegmentedAccentOrDerived.Edge;
        var a = Arrange(Build(theme, 5, new HashSet<M> { M.A }, SegmentedLook.Accent), 900f);
        var bar = a.First(n => n.Node.Hit is null && n.Node.BorderStyle is not null && n.Node is Node.Stack);
        var dividers = a.Where(n => n.Node is not Node.Stack && n.Node.Hit is null && n.Node.Background == divider && n.Bounds.Width == 1f).ToList();
        dividers.Count.ShouldBeGreaterThan(0);
        foreach (var d in dividers)
        {
            (d.Bounds.Y + d.Bounds.Height / 2f).ShouldBe(bar.Bounds.Y + bar.Bounds.Height / 2f, 0.01f);
        }
    }

    [Fact]
    public void Next_keeps_the_callers_comparer()
    {
        IReadOnlySet<string> set = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "a" };
        SegmentedSelection.Next(set, "B", InputModifier.None).Contains("b").ShouldBeTrue();
        SegmentedSelection.Next(set, "B", InputModifier.Shift).Contains("A").ShouldBeTrue();
        SegmentedSelection.Next(set, "A", InputModifier.Shift).Count.ShouldBe(0);
    }

    [Fact]
    public void Space_presses_no_row_of_a_list_that_did_not_opt_in_and_never_confirms_a_ConfirmStrip()
    {
        var theme = ThemeOf(NotificationsRenderTests.Dark);
        var renderer = new RgbaImageRenderer(600u, 120u);
        var widget = new Widget(renderer) { FontPath = FontPath };
        var router = new InputRouter(widget.Ui, new BackgroundTaskTracker(), static () => { }) { Widgets = () => [widget] };

        var pressed = 0;
        var cursor = new ListCursor();
        cursor.Open("plain", 0);
        widget.Tree = Builder.VStack(Builder.Text("row", 14f, theme.Palette.BodyText).Clickable(new HitResult.ListItemHit("plain", 0), _ => pressed++))
            .ListOf(cursor, "plain");
        widget.Render(600f, 120f);
        router.AfterPaint();
        router.Handle(new InputEvent.KeyDown(InputKey.Space, InputModifier.None));
        pressed.ShouldBe(0);
        router.Handle(new InputEvent.KeyDown(InputKey.Enter, InputModifier.None));
        pressed.ShouldBe(1);

        var state = new ConfirmState();
        state.Ask();
        var confirmed = 0;
        widget.Tree = Builder.ConfirmStrip(state, theme, ask => Builder.Text("rest", 14f, theme.Palette.BodyText), "Abort?", "Abort", () => confirmed++);
        widget.Render(600f, 120f);
        router.AfterPaint();
        router.Handle(new InputEvent.KeyDown(InputKey.Space, InputModifier.None));
        confirmed.ShouldBe(0);
        state.IsAsking.ShouldBeTrue();
        router.Handle(new InputEvent.KeyDown(InputKey.Enter, InputModifier.None));
        confirmed.ShouldBe(1);
    }

    [Fact]
    public void Baseline_with_the_cursor_on_an_unchosen_segment()
    {
        var theme = ThemeOf(NotificationsRenderTests.Dark);
        foreach (var look in new[] { SegmentedLook.Neutral, SegmentedLook.Accent })
        {
            var cursor = new ListCursor();
            cursor.Open("m", 2);
            var renderer = new RgbaImageRenderer(640u, 56u);
            renderer.Surface.Clear(theme.Palette.ContentBg);
            var widget = new Widget(renderer) { FontPath = FontPath };
            widget.Tree = Builder.VStack(Builder.Spacer().HFixed(12f),
                Builder.HStack(Builder.Spacer().WFixed(12f), Build(theme, 3, new HashSet<M> { M.A, M.B }, look, cursor: cursor), Builder.Spacer().WFixed(12f))
                    .HFixed(theme.Metrics.ButtonHeight)).Stretch();
            widget.Render(640f, 56f);
            CompareBaseline(renderer.Surface, $"segmented_many_{(look == SegmentedLook.Accent ? "accent" : "neutral")}_cursor_unchosen.png");
        }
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
