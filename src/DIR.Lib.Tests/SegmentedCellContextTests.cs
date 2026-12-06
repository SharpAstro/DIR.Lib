using System;
using System.Collections.Generic;
using System.Linq;
using DIR.Lib.Layout;
using Shouldly;
using Xunit;

namespace DIR.Lib.Tests;

/// <summary>
/// #386 (pilot #1713): <see cref="Builder.Segmented{T}(ReadOnlySpan{ButtonGroupOption{T}}, T, Action{T}?, UiTheme, ListCursor, string, SegmentedLook, string?, bool, float)"/>
/// and <see cref="Builder.SegmentedMany{T}"/> arrange one row high, with every segment's word and hit visible, under models of
/// Console.Lib's <c>CellMeasureContext.PixelAuthored</c> (8 x 16 units a cell, KeepsRowPerLine) and <c>CellAuthored</c> (1 x 1).
/// </summary>
public class SegmentedCellContextTests
{
    private enum M { A, B, C }

    /// <summary>Console.Lib's CellMeasureContext: PixelAuthored is 8 x 16 with KeepsRowPerLine, CellAuthored 1 x 1 with plain rounding.</summary>
    private sealed class CellCtx(float cellW, float cellH, bool pixelAuthored, bool isCellGrid = true) : IMeasureContext<int>
    {
        public Size<int> MeasureText(ReadOnlySpan<char> text, float fontSize) => new(text.Length, 1);
        public int ToSurface(float designUnits) => ToSurfaceX(designUnits);
        public int ToSurfaceX(float designUnits) => (int)MathF.Round(designUnits / cellW);
        public int ToSurfaceY(float designUnits) => (int)MathF.Round(designUnits / cellH);
        public bool IsCellGrid => isCellGrid;

        public int MapExtent(in ExtentRequest r)
        {
            if (!pixelAuthored) return r.Axis == Axis.Horizontal ? ToSurfaceX(r.Value) : ToSurfaceY(r.Value);
            if (r.Kind == ExtentKind.Border) return r.Value > 0f ? 1 : 0;
            if (r.Axis == Axis.Horizontal)
            {
                var cols = ToSurfaceX(r.Value);
                return r.Kind == ExtentKind.Padding ? Math.Min(1, cols) : cols;
            }

            var rows = (int)MathF.Floor(r.Value / cellH);
            if (r.Kind == ExtentKind.Padding) return rows;
            if (r.HasContent) return Math.Max(r.ContentLines, rows);
            return r.HasFill && r.Value > 0f ? Math.Max(1, rows) : rows;
        }
    }

    // Singletons, as Console.Lib's are: the per-pass layout memo is keyed by context reference. Neither names a MeasureKey,
    // so the cross-call memo cannot answer one context from the other.
    private static readonly CellCtx PixelAuthored = new(8f, 16f, true);
    private static readonly CellCtx CellAuthored = new(1f, 1f, false);
    // The same model with IsCellGrid false: the CellForm is never taken, so the pixel form arranges (issue #386's trace).
    private static readonly CellCtx PixelAuthoredNotCellGrid = new(8f, 16f, true, isCellGrid: false);

    private static UiTheme Theme => new() { Palette = NotificationsRenderTests.Dark, Metrics = new UiMetrics(14f, 6f, 28f, 24f, 28f) };

    private static ButtonGroupOption<M>[] Options =>
    [
        new(M.A, "In play"), new(M.B, "Everything"), new(M.C, "Mine"),
    ];

    public enum Kind { Single, Many }

    private static Node Build(Kind kind, SegmentedLook look, string? locked, bool display)
    {
        var cursor = new ListCursor();
        return kind == Kind.Single
            ? Builder.Segmented<M>(Options, M.B, display ? null : (_ => { }), Theme, cursor, "m", look, locked, false, 12f)
            : Builder.SegmentedMany<M>(Options, new HashSet<M> { M.B }, display ? null : ((_, _) => { }), Theme, cursor, "m", look, locked, false, 12f);
    }

    public static TheoryData<Kind, SegmentedLook, string?, bool> Cases()
    {
        var d = new TheoryData<Kind, SegmentedLook, string?, bool>();
        foreach (var k in Enum.GetValues<Kind>())
            foreach (var l in Enum.GetValues<SegmentedLook>())
            {
                d.Add(k, l, null, false);
                d.Add(k, l, "Locked", false);
                d.Add(k, l, null, true);
            }
        return d;
    }

    private static void ShouldBeOneRow(Node tree, IMeasureContext<int> ctx, int width, bool display)
    {
        var outer = Builder.HStack(tree);
        var a = Engine.Arrange(outer, new Rect<int>(0, 0, width, 5), ctx).ToList();
        a.First(n => ReferenceEquals(n.Node, outer)).Bounds.Height.ShouldBe(1);
        // The control: the cell form is swapped in whole, so the arranged bar is the CellForm node (or the tree when it has none).
        var bar = a.First(n => ReferenceEquals(n.Node, tree.CellForm ?? tree));
        bar.Bounds.Height.ShouldBe(1);
        bar.Bounds.Width.ShouldBeGreaterThan(0);

        var texts = a.Where(n => n.Node is Node.Leaf { Content: Content.Text }).ToList();
        texts.Count.ShouldBe(3);
        texts.ShouldAllBe(n => n.Bounds.Width > 0 && n.Bounds.Height == 1);
        // Every arranged segment (a direct child of the bar) is one row high with a non-empty rect, display included.
        var segments = a.Where(n => n.Depth == bar.Depth + 1).ToList();
        segments.ShouldNotBeEmpty();
        segments.ShouldAllBe(n => n.Bounds.Width > 0 && n.Bounds.Height == 1);
        if (!display)
        {
            var hits = a.Where(n => n.Node.Hit is HitResult.ListItemHit).ToList();
            hits.Count.ShouldBe(3);
            hits.ShouldAllBe(n => n.Bounds.Width > 0 && n.Bounds.Height == 1);
        }

        a.ShouldNotContain(n => n.Node is Node.Overlay);
        // No accent divider of the pixel form (a filled Box spacer) is arranged.
        a.ShouldNotContain(n => n.Node is Node.Leaf { Content: Content.Box } && n.Node.Background is not null);
        texts.Select(n => n.Bounds.Y).Distinct().Count().ShouldBe(1);
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void One_row_under_PixelAuthored_wide_and_narrow(Kind kind, SegmentedLook look, string? locked, bool display)
    {
        var tree = Build(kind, look, locked, display);
        tree.CellForm.ShouldNotBeNull();
        ShouldBeOneRow(tree, PixelAuthored, 100, display);
        ShouldBeOneRow(tree, PixelAuthored, 14, display);
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void One_row_under_CellAuthored_wide_and_narrow(Kind kind, SegmentedLook look, string? locked, bool display)
    {
        var tree = Build(kind, look, locked, display);
        ShouldBeOneRow(tree, CellAuthored, 100, display);
        ShouldBeOneRow(tree, CellAuthored, 14, display);
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void One_node_arranged_under_both_contexts_in_turn_stays_one_row(Kind kind, SegmentedLook look, string? locked, bool display)
    {
        var tree = Build(kind, look, locked, display);
        ShouldBeOneRow(tree, CellAuthored, 100, display);
        ShouldBeOneRow(tree, PixelAuthored, 100, display);
        ShouldBeOneRow(tree, CellAuthored, 100, display);
        ShouldBeOneRow(tree, PixelAuthored, 100, display);
    }

    private static ButtonGroupOption<M>[] IconOptions =>
    [
        new(M.A, "In play", IconKind.InPlay), new(M.B, "Everything", IconKind.Everything),
    ];

    [Fact]
    public void The_issue_repro_In_play_Everything_accent_font_12_is_one_row_under_both_contexts()
    {
        ButtonGroupOption<M>[] two = [new(M.A, "In play"), new(M.B, "Everything")];
        var tree = Builder.Segmented<M>(two, M.A, _ => { }, Theme, new ListCursor(), "m", SegmentedLook.Accent, null, false, 12f);
        foreach (var ctx in new IMeasureContext<int>[] { PixelAuthored, CellAuthored })
        {
            var outer = Builder.HStack(tree);
            var a = Engine.Arrange(outer, new Rect<int>(0, 0, 100, 5), ctx).ToList();
            a.First(n => ReferenceEquals(n.Node, outer)).Bounds.Height.ShouldBe(1);
            var hits = a.Where(n => n.Node.Hit is HitResult.ListItemHit).ToList();
            hits.Count.ShouldBe(2);
            hits.ShouldAllBe(n => n.Bounds.Width > 0 && n.Bounds.Height == 1);
            a.ShouldNotContain(n => n.Node is Node.Overlay);
        }
    }

    [Theory]
    [InlineData(SegmentedLook.Neutral, false)]
    [InlineData(SegmentedLook.Accent, false)]
    [InlineData(SegmentedLook.Neutral, true)]
    [InlineData(SegmentedLook.Accent, true)]
    public void Icon_segments_keep_one_row_wide_and_in_the_icon_only_narrow_form(SegmentedLook look, bool many)
    {
        var cursor = new ListCursor();
        var tree = many
            ? Builder.SegmentedMany<M>(IconOptions, new HashSet<M> { M.A }, (_, _) => { }, Theme, cursor, "m", look, null, false, 12f)
            : Builder.Segmented<M>(IconOptions, M.A, _ => { }, Theme, cursor, "m", look, null, false, 12f);
        foreach (var ctx in new IMeasureContext<int>[] { PixelAuthored, CellAuthored })
            foreach (var width in new[] { 100, 8 })
            {
                var a = Engine.Arrange(Builder.HStack(tree), new Rect<int>(0, 0, width, 5), ctx).ToList();
                var bar = a.First(n => ReferenceEquals(n.Node, tree.CellForm ?? tree));
                bar.Bounds.Height.ShouldBe(1);
                var icons = a.Where(n => n.Node is Node.Leaf { Content: Content.Icon }).ToList();
                icons.Count.ShouldBe(2);
                icons.ShouldAllBe(n => n.Bounds.Width > 0 && n.Bounds.Height > 0);
                var hits = a.Where(n => n.Node.Hit is HitResult.ListItemHit).ToList();
                hits.Count.ShouldBe(2);
                hits.ShouldAllBe(n => n.Bounds.Width > 0 && n.Bounds.Height == 1);
                a.ShouldNotContain(n => n.Node is Node.Overlay);
            }
    }

    /// <summary>
    /// Documents #386's reported trace: a context whose <c>IsCellGrid</c> is false never takes the CellForm, so the PIXEL accent form
    /// arranges (Overlay round ends, a bar border that eats the one row, segment content 0 rows high). It is the consumer's context
    /// that is wrong (an older Console.Lib, or a wrapper not forwarding IsCellGrid), not the cell form.
    /// </summary>
    [Fact]
    public void A_context_that_is_not_a_cell_grid_arranges_the_pixel_form_zero_rows_high_the_issue_trace()
    {
        ButtonGroupOption<M>[] two = [new(M.A, "In play"), new(M.B, "Everything")];
        var tree = Builder.Segmented<M>(two, M.A, _ => { }, Theme, new ListCursor(), "m", SegmentedLook.Accent, null, false, 12f);
        var a = Engine.Arrange(Builder.HStack(tree), new Rect<int>(0, 0, 100, 5), PixelAuthoredNotCellGrid).ToList();
        a.ShouldContain(n => n.Node is Node.Overlay);
        a.Where(n => n.Node.Hit is HitResult.ListItemHit).ShouldAllBe(n => n.Bounds.Height == 0);
        a.Where(n => n.Node is Node.Leaf { Content: Content.Text }).ShouldAllBe(n => n.Bounds.Height == 0);
    }
}
