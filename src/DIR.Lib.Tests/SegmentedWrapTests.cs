using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using DIR.Lib.Layout;
using Shouldly;
using Xunit;

namespace DIR.Lib.Tests;

/// <summary>
/// #389 item 3 (pilot #1713): the opt-in wrap on <c>Builder.Segmented</c> and <c>Builder.SegmentedMany</c>.
/// </summary>
public class SegmentedWrapTests
{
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
        public int ToSurface(float designUnits) => ToSurfaceX(designUnits);
        public int ToSurfaceX(float designUnits) => (int)MathF.Round(designUnits / 8f);
        public int ToSurfaceY(float designUnits) => (int)MathF.Round(designUnits / 16f);
        public bool IsCellGrid => true;
    }

    private static readonly FloatCtx Pixel = new();
    private static readonly CellCtx Cells = new();
    private static UiTheme Theme => new() { Palette = NotificationsRenderTests.Dark, Metrics = new UiMetrics(14f, 6f, 28f, 24f, 28f) };
    private static float RowHeight => Theme.Metrics.ButtonHeight;

    public enum Kind { Single, Many }

    private static ButtonGroupOption<int>[] Options(int n = 12) =>
        [.. Enumerable.Range(0, n).Select(i => new ButtonGroupOption<int>(i, "Option number " + i) { Hit = new HitResult.ButtonHit("o" + i) })];

    private static Node Build(Kind kind, SegmentedLook look, bool wrap, Action<int>? onSelect = null, Action<int, InputModifier>? onPress = null, HashSet<int>? chosen = null)
    {
        var cursor = new ListCursor();
        var options = Options();
        return kind == Kind.Single
            ? Builder.Segmented<int>(options, 1, onSelect ?? (_ => { }), Theme, cursor, "s", look, wrap)
            : Builder.SegmentedMany<int>(options, chosen ?? [1, 2], onPress ?? ((_, _) => { }), Theme, cursor, "s", look, wrap);
    }

    private static List<ArrangedNode<float>> Arrange(Node n, float width, float height = 600f)
        => [.. Engine.Arrange(n, new Rect<float>(0, 0, width, height), Pixel)];

    public static TheoryData<Kind, SegmentedLook> Cases()
    {
        var d = new TheoryData<Kind, SegmentedLook>();
        foreach (var k in Enum.GetValues<Kind>())
            foreach (var l in Enum.GetValues<SegmentedLook>()) d.Add(k, l);
        return d;
    }

    [Theory, MemberData(nameof(Cases))]
    public void Twelve_segments_at_300_wrap_onto_rows_no_wider_than_300_and_button_height_high(Kind kind, SegmentedLook look)
    {
        var a = Arrange(Build(kind, look, wrap: true), 300f);
        var wrapEntry = a.Single(x => x.Node is Node.Wrap);
        wrapEntry.LineBars.Length.ShouldBeGreaterThan(1);
        for (var i = 0; i < wrapEntry.LineBars.Length; i++)
        {
            var bar = wrapEntry.LineBars[i];
            (bar.X + bar.Width).ShouldBeLessThanOrEqualTo(300.01f);
            bar.Height.ShouldBe(RowHeight, 0.01f);
            if (i > 0)
            {
                var prev = wrapEntry.LineBars[i - 1];
                (bar.Y - (prev.Y + prev.Height)).ShouldBe(Builder.SegmentedInset, 0.01f);
            }
        }
    }

    [Theory, MemberData(nameof(Cases))]
    public void At_2000_the_bar_stays_one_row_and_arranges_as_without_wrap(Kind kind, SegmentedLook look)
    {
        var plain = Arrange(Build(kind, look, wrap: false), 2000f);
        var wrapped = Arrange(Build(kind, look, wrap: true), 2000f);
        wrapped.Count.ShouldBe(plain.Count);
        for (var i = 0; i < plain.Count; i++)
        {
            wrapped[i].Bounds.ShouldBe(plain[i].Bounds);
        }
    }

    [Theory, MemberData(nameof(Cases))]
    public void Inside_a_wrap_item_the_bar_never_measures_wider_than_offered(Kind kind, SegmentedLook look)
    {
        var bar = Build(kind, look, wrap: true);
        foreach (var offered in new[] { 300f, 220f, 600f })
        {
            var size = Engine.Measure(bar, new Size<float>(offered, 1000f), Pixel);
            size.Width.ShouldBeLessThanOrEqualTo(offered + 0.01f);
        }

        var flow = Builder.WrapH(Builder.Text("lead", 14f, default), bar).WithGap(6f);
        var a = Arrange(flow, 300f, 1000f);
        a.Where(x => x.Node is Node.Wrap).ShouldAllBe(x => x.Bounds.X + x.Bounds.Width <= 300.01f);
    }

    [Theory, MemberData(nameof(Cases))]
    public void Cell_form_at_40_columns_wraps_onto_several_one_cell_rows(Kind kind, SegmentedLook look)
    {
        var a = Engine.Arrange(Build(kind, look, wrap: true), new Rect<int>(0, 0, 40, 30), Cells).ToList();
        var texts = a.Where(x => x.Node is Node.Leaf { Content: Content.Text }).ToList();
        texts.Select(x => x.Bounds.Y).Distinct().Count().ShouldBeGreaterThan(1);
        texts.ShouldAllBe(x => x.Bounds.X + x.Bounds.Width <= 40 && x.Bounds.Height == 1);
    }

    [Theory, MemberData(nameof(Cases))]
    public void Every_wrapped_segment_keeps_its_hit_press_and_pointer(Kind kind, SegmentedLook look)
    {
        var pressed = new List<int>();
        var root = Build(kind, look, wrap: true, onSelect: pressed.Add, onPress: (v, _) => pressed.Add(v));
        var clickable = Arrange(root, 300f).Select(x => x.Node).Where(n => n.Hit is HitResult.ButtonHit).ToList();
        clickable.Count.ShouldBe(12);
        clickable.ShouldAllBe(n => n.Cursor == CursorKind.Pointer);
        foreach (var n in clickable) n.OnClick?.Invoke(InputModifier.None);
        pressed.Count.ShouldBe(kind == Kind.Many ? 12 : 11);
    }

    [Fact]
    public void A_chosen_run_in_many_splits_at_a_row_break()
    {
        var chosen = new HashSet<int>(Enumerable.Range(0, 12));
        var a = Arrange(Build(Kind.Many, SegmentedLook.Neutral, wrap: true, chosen: chosen), 300f);
        a.Single(x => x.Node is Node.Wrap).LineBars.Length.ShouldBeGreaterThan(1);
        // No run container: every chosen segment carries its own fill, so a row break cuts the run.
        var segs = a.Select(x => x.Node).Where(n => n.Hit is HitResult.ButtonHit).ToList();
        segs.Count.ShouldBe(12);
        segs.ShouldAllBe(n => n.Background != null);
    }

    [Fact]
    public void Accent_dividers_sit_only_between_neighbours_on_one_row()
    {
        var a = Arrange(Build(Kind.Single, SegmentedLook.Accent, wrap: true), 300f);
        var wrap = a.Single(x => x.Node is Node.Wrap);
        wrap.LineJoints.IsDefaultOrEmpty.ShouldBeFalse();
        foreach (var j in wrap.LineJoints)
        {
            var bar = wrap.LineBars.Single(b => j.Y >= b.Y - 0.01f && j.Y < b.Y + b.Height - 0.01f);
            j.X.ShouldBeGreaterThan(bar.X + 0.01f);
            j.X.ShouldBeLessThan(bar.X + bar.Width - 0.01f);
        }
    }

    // ---- pixel baselines: wrapped bars with long labels, narrow and wide, dark and light ----

    private static readonly bool UpdateBaselines = Environment.GetEnvironmentVariable("DIR_LIB_UPDATE_BASELINES") == "1";
    private static readonly string FontPath = Path.Combine(AppContext.BaseDirectory, "Fonts", "DejaVuSans.ttf");
    private static readonly string BaselineDir = Path.Combine(AppContext.BaseDirectory, "Baselines");
    private static readonly string SourceBaselineDir = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "Baselines");

    private sealed class Widget(Renderer<RgbaImage> renderer) : PixelWidgetBase<RgbaImage>(renderer)
    {
        public Node Tree { get; set; } = Builder.Box(0, 0);

        public void Render(float width, float height)
        {
            BeginFrame();
            RenderLayout(Tree, new RectF32(0, 0, width, height), FontPath, DesignScale.One);
        }
    }

    private static RgbaImage Draw(UiPalette palette, SegmentedLook look, float width, float height)
    {
        var theme = new UiTheme { Palette = palette, Metrics = new UiMetrics(14f, 6f, 28f, 24f, 28f) };
        ButtonGroupOption<int>[] options =
        [
            new(0, "Single image", IconKind.OpenInPage), new(1, "Side by side comparison", IconKind.CompareSideBySide),
            new(2, "Overlay with a blend", IconKind.CompareOverlay), new(3, "Slider", IconKind.CompareSlider),
            new(4, "Flicker between frames", IconKind.Refresh), new(5, "Difference map", IconKind.CompareOverlay),
        ];
        var renderer = new RgbaImageRenderer((uint)width, (uint)height);
        renderer.Surface.Clear(palette.ContentBg);
        var widget = new Widget(renderer) { FontPath = FontPath };
        widget.Tree = Builder.HStack(Builder.Spacer().WFixed(12f),
            Builder.Segmented<int>(options, 1, _ => { }, theme, new ListCursor(), "m", look, wrap: true).WStar(),
            Builder.Spacer().WFixed(12f)).Stretch();
        widget.Render(width, height);
        return renderer.Surface;
    }

    [Theory]
    [InlineData("dark", SegmentedLook.Accent, 300f, 150f, "segmented_wrap_accent_dark_300.png")]
    [InlineData("dark", SegmentedLook.Accent, 2000f, 56f, "segmented_wrap_accent_dark_2000.png")]
    [InlineData("light", SegmentedLook.Accent, 300f, 150f, "segmented_wrap_accent_light_300.png")]
    [InlineData("light", SegmentedLook.Accent, 2000f, 56f, "segmented_wrap_accent_light_2000.png")]
    [InlineData("dark", SegmentedLook.Neutral, 300f, 150f, "segmented_wrap_neutral_dark_300.png")]
    [InlineData("dark", SegmentedLook.Neutral, 2000f, 56f, "segmented_wrap_neutral_dark_2000.png")]
    [InlineData("light", SegmentedLook.Neutral, 300f, 150f, "segmented_wrap_neutral_light_300.png")]
    [InlineData("light", SegmentedLook.Neutral, 2000f, 56f, "segmented_wrap_neutral_light_2000.png")]
    public void Baseline(string palette, SegmentedLook look, float width, float height, string name)
    {
        var img = Draw(palette == "dark" ? NotificationsRenderTests.Dark : NotificationsRenderTests.Light, look, width, height);
        var baselinePath = Path.Combine(BaselineDir, name);
        if (UpdateBaselines)
        {
            Directory.CreateDirectory(SourceBaselineDir);
            Directory.CreateDirectory(BaselineDir);
            var png = SharpAstro.Png.PngWriter.Encode(img.Pixels, img.Width, img.Height);
            File.WriteAllBytes(Path.Combine(SourceBaselineDir, name), png);
            File.WriteAllBytes(baselinePath, png);
            return;
        }

        File.Exists(baselinePath).ShouldBeTrue($"Baseline '{name}' is missing; generate it with DIR_LIB_UPDATE_BASELINES=1.");
        var baseline = SharpAstro.Png.PngReader.Decode(File.ReadAllBytes(baselinePath));
        baseline.Width.ShouldBe(img.Width);
        baseline.Height.ShouldBe(img.Height);
        var maxDiff = 0;
        for (var i = 0; i < baseline.Pixels.Length; i++) maxDiff = Math.Max(maxDiff, Math.Abs(img.Pixels[i] - baseline.Pixels[i]));
        maxDiff.ShouldBeLessThanOrEqualTo(2, $"Baseline mismatch for '{name}'");
    }

    [Fact]
    public void Existing_public_overloads_keep_their_exact_signatures()
    {
        static string Sig(MethodInfo m) => string.Join(",", m.GetParameters().Select(p => p.ParameterType.Name + (p.HasDefaultValue ? "=" : "")));
        var seg = typeof(Builder).GetMethods().Where(m => m.Name == "Segmented").Select(Sig).ToList();
        seg.ShouldContain("ReadOnlySpan`1,T,Action`1,UiTheme,ListCursor,String,Single=");
        seg.ShouldContain("ReadOnlySpan`1,T,Action`1,UiTheme,ListCursor,String,String,Single=");
        seg.ShouldContain("ReadOnlySpan`1,T,Action`1,UiTheme,ListCursor,String,SegmentedLook,String=,Boolean=,Single=");
        seg.ShouldContain("ReadOnlySpan`1,T,Action`1,UiTheme,ListCursor,String,String,Boolean,Single=");
        var many = typeof(Builder).GetMethods().Where(m => m.Name == "SegmentedMany").Select(Sig).ToList();
        many.ShouldContain("ReadOnlySpan`1,IReadOnlySet`1,Action`2,UiTheme,ListCursor,String,SegmentedLook=,String=,Boolean=,Single=");
    }
}
