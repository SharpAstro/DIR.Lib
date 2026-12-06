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
    private sealed class CellCtx(float cellW, float cellH, bool pixelAuthored) : IMeasureContext<int>
    {
        public Size<int> MeasureText(ReadOnlySpan<char> text, float fontSize) => new(text.Length, 1);
        public int ToSurface(float designUnits) => ToSurfaceX(designUnits);
        public int ToSurfaceX(float designUnits) => (int)MathF.Round(designUnits / cellW);
        public int ToSurfaceY(float designUnits) => (int)MathF.Round(designUnits / cellH);
        public bool IsCellGrid => true;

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

    private static CellCtx PixelAuthored => new(8f, 16f, true);
    private static CellCtx CellAuthored => new(1f, 1f, false);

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
        var a = Engine.Arrange(Builder.HStack(tree), new Rect<int>(0, 0, width, 5), ctx).ToList();
        var texts = a.Where(n => n.Node is Node.Leaf { Content: Content.Text }).ToList();
        texts.Count.ShouldBe(3);
        texts.ShouldAllBe(n => n.Bounds.Width > 0 && n.Bounds.Height == 1);
        if (!display)
        {
            var hits = a.Where(n => n.Node.Hit is HitResult.ListItemHit).ToList();
            hits.Count.ShouldBe(3);
            hits.ShouldAllBe(n => n.Bounds.Width > 0 && n.Bounds.Height == 1);
        }

        a.ShouldNotContain(n => n.Node is Node.Overlay);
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
}
