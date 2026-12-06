using System;
using System.Collections.Generic;
using System.Linq;
using DIR.Lib.Layout;
using Shouldly;
using Xunit;

namespace DIR.Lib.Tests;

/// <summary>
/// #389 (pilot #1713): an enabled segment states <see cref="CursorKind.Pointer"/> as a Button does, and a bar whose enabled
/// segments all carry their own <see cref="ButtonGroupOption{T}.Hit"/> declares no list and no bar focus ring, so it does not
/// take the page's Up and Down.
/// </summary>
public class SegmentedPointerAndListTests
{
    private enum M { A, B, C }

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

    public enum Form { Pixel, PixelNarrow, Cell, CellNarrow }

    public enum Kind { Single, Many }

    private static List<Node> Arranged(Node root, Form form)
    {
        var width = form is Form.Pixel or Form.Cell ? 900 : 1;
        return form switch
        {
            Form.Pixel or Form.PixelNarrow => [.. Engine.Arrange(root, new Rect<float>(0, 0, width, 40f), Pixel).Select(a => a.Node)],
            _ => [.. Engine.Arrange(root, new Rect<int>(0, 0, width, 5), Cells).Select(a => a.Node)],
        };
    }

    private static ButtonGroupOption<M>[] Options(bool ownHits, string? disabledB = null, bool noHitOnA = false) =>
    [
        new(M.A, "In play") { Hit = ownHits && !noHitOnA ? new HitResult.ButtonHit("a") : null },
        new(M.B, "Everything") { Hit = ownHits ? new HitResult.ButtonHit("b") : null, DisabledReason = disabledB },
        new(M.C, "Mine") { Hit = ownHits ? new HitResult.ButtonHit("c") : null },
    ];

    private static Node Build(Kind kind, ButtonGroupOption<M>[] options, string? locked = null)
    {
        var cursor = new ListCursor();
        return kind == Kind.Single
            ? Builder.Segmented<M>(options, M.A, _ => { }, Theme, cursor, "m", SegmentedLook.Neutral, locked)
            : Builder.SegmentedMany<M>(options, new HashSet<M> { M.A }, (_, _) => { }, Theme, cursor, "m", SegmentedLook.Neutral, locked);
    }

    public static TheoryData<Kind, Form> Cases()
    {
        var d = new TheoryData<Kind, Form>();
        foreach (var k in Enum.GetValues<Kind>())
            foreach (var f in Enum.GetValues<Form>()) d.Add(k, f);
        return d;
    }

    [Theory, MemberData(nameof(Cases))]
    public void Enabled_segments_state_a_pointer_and_disabled_ones_do_not(Kind kind, Form form)
    {
        var nodes = Arranged(Build(kind, Options(ownHits: true, disabledB: "No")), form);
        var segments = nodes.Where(n => n.Hit is HitResult.ButtonHit).ToList();
        segments.Count.ShouldBe(3);
        foreach (var s in segments)
        {
            if (s.DisabledReason is null) s.Cursor.ShouldBe(CursorKind.Pointer);
            else s.Cursor.ShouldNotBe(CursorKind.Pointer);
        }

        segments.Count(s => s.Cursor == CursorKind.Pointer).ShouldBe(2);
    }

    [Theory, MemberData(nameof(Cases))]
    public void A_locked_bar_states_no_pointer(Kind kind, Form form)
    {
        var nodes = Arranged(Build(kind, Options(ownHits: true), locked: "Locked"), form);
        nodes.Where(n => n.Hit is HitResult.ButtonHit).ShouldAllBe(n => n.Cursor != CursorKind.Pointer);
    }

    [Theory, MemberData(nameof(Cases))]
    public void An_all_own_hit_bar_declares_no_list_and_no_ring(Kind kind, Form form)
    {
        var nodes = Arranged(Build(kind, Options(ownHits: true)), form);
        nodes.ShouldAllBe(n => n.DeclaredList == null);
        nodes.ShouldAllBe(n => n.FocusRing == null);
    }

    [Theory, MemberData(nameof(Cases))]
    public void A_bar_whose_only_hitless_segment_is_disabled_declares_no_list(Kind kind, Form form)
    {
        var options = Options(ownHits: true);
        options[0] = new ButtonGroupOption<M>(M.A, "In play") { DisabledReason = "No" };
        var nodes = Arranged(Build(kind, options), form);
        nodes.ShouldAllBe(n => n.DeclaredList == null);
    }

    [Theory, MemberData(nameof(Cases))]
    public void A_mixed_bar_still_declares_the_list(Kind kind, Form form)
    {
        var nodes = Arranged(Build(kind, Options(ownHits: true, noHitOnA: true)), form);
        nodes.Count(n => n.DeclaredList != null).ShouldBe(1);
    }

    [Theory, MemberData(nameof(Cases))]
    public void A_bar_with_no_own_hits_declares_the_list(Kind kind, Form form)
    {
        var nodes = Arranged(Build(kind, Options(ownHits: false)), form);
        nodes.Count(n => n.DeclaredList != null).ShouldBe(1);
    }

    private sealed class BareWidget : IPixelWidget
    {
        public List<ClickableRegion> Regions { get; } = [];
        public List<ArrangedNode<float>> Nodes { get; } = [];
        public WindowUiSettings Ui { get; } = new();
        public (float X, float Y)? Pointer { get; set; }
        public HitResult? HitTest(float x, float y) => null;
        public List<TextInputState> GetRegisteredTextInputs() => [];
        public int CaretIndexAt(HitResult.TextInputHit hit, float pointerX) => 0;
        public void CollectPaintedRegions(List<ClickableRegion> into) => into.AddRange(Regions);
        public void CollectPaintedNodes(List<ArrangedNode<float>> into) => into.AddRange(Nodes);
        public ListScrollController? ScrollTargetAt(float x, float y) => null;
        public CursorKind? HitTestCursor(float x, float y) => null;
    }

    [Theory]
    [InlineData(Kind.Single, false)]
    [InlineData(Kind.Many, false)]
    [InlineData(Kind.Single, true)]
    [InlineData(Kind.Many, true)]
    public void Down_reaches_the_vertical_list_beside_an_all_own_hit_bar(Kind kind, bool cells)
    {
        var vertical = new ListCursor();
        var rows = Enumerable.Range(0, 3)
            .Select(i => Builder.Text("row" + i, 12f, Theme.Palette.BodyText).Clickable(new HitResult.ListItemHit("v", i), _ => { }))
            .ToArray();
        var root = Builder.VStack(
            Builder.VStack(rows).ListOf(vertical, "v"),
            Build(kind, Options(ownHits: true)));

        var widget = new BareWidget();
        IEnumerable<(Node Node, Rect<float> Bounds)> arranged = cells
            ? Engine.Arrange(root, new Rect<int>(0, 0, 100, 20), Cells).Select(a => (a.Node, new Rect<float>(a.Bounds.X, a.Bounds.Y, a.Bounds.Width, a.Bounds.Height)))
            : Engine.Arrange(root, new Rect<float>(0, 0, 400f, 200f), Pixel).Select(a => (a.Node, a.Bounds));
        foreach (var (node, b) in arranged)
        {
            widget.Nodes.Add(new ArrangedNode<float>(node, b));
            if (node.Hit is { } hit && node.OnClick is { } click)
                widget.Regions.Add(new ClickableRegion(b.X, b.Y, b.Width, b.Height, hit, null) { OnActivate = click });
        }

        var unhandled = new List<InputEvent>();
        var router = new InputRouter(widget.Ui, new BackgroundTaskTracker(), static () => { })
        {
            Widgets = () => [widget],
            Unhandled = e => { unhandled.Add(e); return false; },
        };

        router.Handle(new InputEvent.KeyDown(InputKey.Down, InputModifier.None)).ShouldBeTrue();
        vertical.IsOpen.ShouldBeTrue();
        vertical.Index.ShouldBe(0);
        unhandled.ShouldBeEmpty();
    }
}
