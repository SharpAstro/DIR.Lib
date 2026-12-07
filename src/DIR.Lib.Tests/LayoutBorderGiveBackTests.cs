using System;
using System.Collections.Generic;
using System.Linq;
using DIR.Lib;
using DIR.Lib.Layout;
using Shouldly;
using Xunit;

namespace DIR.Lib.Tests;

/// <summary>
/// A bordered node whose rect cannot hold its border around one cell of content gives the border's room to its children
/// on a character-cell grid, and is marked <see cref="ArrangedNode{T}.BorderDropped"/> so a painter draws no ring (#358).
/// The case that found it: a <see cref="Builder.Button"/> at a 28-unit button height is one row in a pixel-authored
/// terminal tree, the ring is a cell a side, and its label was arranged in zero rows. A pixel context and a cell context
/// that does not say <see cref="IMeasureContext{T}.IsCellGrid"/> arrange exactly as before.
/// </summary>
public class LayoutBorderGiveBackTests
{
    /// <summary>Modelled on Console.Lib's CellMeasureContext.PixelAuthored: 8x16 cells, a Fixed extent with content keeps
    /// its lines, padding floors (one column at most across), a border is a cell a side.</summary>
    private class PixelAuthoredCellCtx : IMeasureContext<int>
    {
        public Size<int> MeasureText(ReadOnlySpan<char> text, float fontSize) => new(text.Length, 1);
        public int ToSurface(float designUnits) => (int)MathF.Round(designUnits / 8f);
        public int ToSurfaceX(float designUnits) => (int)MathF.Round(designUnits / 8f);
        public int ToSurfaceY(float designUnits) => (int)MathF.Round(designUnits / 16f);

        public int MapExtent(in ExtentRequest request)
        {
            if (request.Kind == ExtentKind.Border)
            {
                return request.Value > 0f ? 1 : 0;
            }

            if (request.Axis == Axis.Horizontal)
            {
                var columns = ToSurfaceX(request.Value);
                return request.Kind == ExtentKind.Padding ? Math.Min(1, columns) : columns;
            }

            var rows = (int)MathF.Floor(request.Value / 16f);
            if (request.Kind == ExtentKind.Padding)
            {
                return rows;
            }

            return request.HasContent ? Math.Max(request.ContentLines, rows) : rows;
        }
    }

    private sealed class CellGridCtx : PixelAuthoredCellCtx, IMeasureContext<int>
    {
        public bool IsCellGrid => true;
    }

    /// <summary>One design unit a cell, as a hand-written terminal tree is authored.</summary>
    private sealed class CellAuthoredGridCtx : IMeasureContext<int>
    {
        public Size<int> MeasureText(ReadOnlySpan<char> text, float fontSize) => new(text.Length, 1);
        public int ToSurface(float designUnits) => (int)MathF.Round(designUnits);
        public bool IsCellGrid => true;
    }

    private sealed class PixelCtx : IMeasureContext<float>
    {
        public Size<float> MeasureText(ReadOnlySpan<char> text, float fontSize) => new(text.Length * 8f, 14f);
        public float ToSurface(float designUnits) => designUnits;
    }

    private static readonly UiTheme Dark = new() { Palette = NotificationsRenderTests.Dark, Metrics = new UiMetrics(14f, 6f, 28f, 24f, 28f) };

    private static readonly RGBAColor32 Edge = new(200, 200, 200, 255);

    private static List<ArrangedNode<int>> Arrange(Node root, IMeasureContext<int> ctx, int width = 40, int height = 10)
        => [.. Engine.Arrange(new Node.Stack([root]), new Rect<int>(0, 0, width, height), ctx)];

    private static ArrangedNode<T> Of<T>(IEnumerable<ArrangedNode<T>> arranged, Node node) where T : System.Numerics.INumber<T>
        => arranged.Single(a => ReferenceEquals(a.Node, node));

    // The button's label sits inside a one-line Wrap (so it can end in an ellipsis); find the text leaf through it.
    private static Node LabelOf(Node button)
        => button is Node.Stack s
            ? s.Children.Select(c => c is Node.Wrap w ? w.Children.Single() : c).Single(c => c is Node.Leaf { Content: Content.Text })
            : throw new InvalidOperationException();

    // The node holding the label: the one-line Wrap round the text leaf. In a context that is no cell grid the ring still takes
    // the row twice over, so this box has no rows; the leaf inside is laid out on a line of its own and keeps its one row.
    private static Node LabelBoxOf(Node button)
        => button is Node.Stack s ? s.Children.Single(c => c is Node.Wrap) : throw new InvalidOperationException();

    [Fact]
    public void A_one_row_button_on_a_cell_grid_arranges_its_label_in_its_row_and_drops_its_ring()
    {
        var button = Builder.Button("Save", ButtonKind.Standard, () => { }, Dark);
        button.BorderStyle.ShouldNotBeNull("the Standard button is bordered, which is the case");
        var arranged = Arrange(button, new CellGridCtx());

        var at = Of(arranged, button);
        at.Bounds.Height.ShouldBe(1);
        at.BorderDropped.ShouldBeTrue();

        var label = Of(arranged, LabelOf(button)).Bounds;
        label.Height.ShouldBe(1, "the label has the row");
        label.Y.ShouldBe(at.Bounds.Y);
        label.Width.ShouldBe(4);
        // The columns the ring took across stay reserved, so the label keeps the room either side that the measure counted.
        label.X.ShouldBeGreaterThan(at.Bounds.X);
        (label.X + label.Width).ShouldBeLessThan(at.Bounds.X + at.Bounds.Width);
    }

    [Fact]
    public void A_one_row_off_chip_on_a_cell_grid_arranges_its_label_too()
    {
        // Only an off chip is edged; an on chip is filled and has no ring to give back.
        var chip = Builder.Chip("Mine", false, _ => { }, Dark);
        chip.BorderStyle.ShouldNotBeNull("the off chip is edged, which is the case");
        var arranged = Arrange(chip, new CellGridCtx());
        var at = Of(arranged, chip);
        at.Bounds.Height.ShouldBe(1);
        at.BorderDropped.ShouldBeTrue();

        var label = arranged.Single(a => a.Node is Node.Leaf { Content: Content.Text { Value: "Mine" } }).Bounds;
        label.Height.ShouldBe(1);
    }

    [Fact]
    public void A_cell_context_that_does_not_say_it_is_a_cell_grid_arranges_as_before()
    {
        var button = Builder.Button("Save", ButtonKind.Standard, () => { }, Dark);
        var arranged = Arrange(button, new PixelAuthoredCellCtx());

        Of(arranged, button).BorderDropped.ShouldBeFalse();
        Of(arranged, LabelBoxOf(button)).Bounds.Height.ShouldBe(0, "today's arrangement: the ring takes the row twice over");
    }

    [Fact]
    public void A_bordered_stack_with_room_for_its_ring_keeps_it()
    {
        var label = Builder.Text("Hi", 14f, Edge, TextAlign.Near, TextAlign.Near);
        var box = Builder.VStack(label).Border(Edge).HFixed(3f).WFixed(6f);
        var arranged = Arrange(box, new CellAuthoredGridCtx());

        var at = Of(arranged, box);
        at.BorderDropped.ShouldBeFalse();
        var inner = Of(arranged, label).Bounds;
        inner.Y.ShouldBe(at.Bounds.Y + 1);
        inner.X.ShouldBe(at.Bounds.X + 1);
        inner.Height.ShouldBe(1);
    }

    [Theory]
    [InlineData(1f)]
    [InlineData(2f)]
    public void A_cell_authored_stack_too_short_for_its_ring_gives_the_rows_to_its_child(float rows)
    {
        var label = Builder.Text("Hi", 14f, Edge, TextAlign.Near, TextAlign.Near);
        var box = Builder.VStack(label).Border(Edge).HFixed(rows).WFixed(6f);
        var arranged = Arrange(box, new CellAuthoredGridCtx());

        var at = Of(arranged, box);
        at.BorderDropped.ShouldBeTrue();
        var inner = Of(arranged, label).Bounds;
        inner.Y.ShouldBe(at.Bounds.Y, "no row is kept for the ring");
        inner.Height.ShouldBe(1);
        inner.X.ShouldBe(at.Bounds.X + 1, "the columns across keep their reservation");
    }

    [Fact]
    public void A_top_rule_alone_on_one_row_gives_the_row_back()
    {
        var label = Builder.Text("Hi", 14f, Edge, TextAlign.Near, TextAlign.Near);
        var box = Builder.VStack(label).BorderTop(Edge).HFixed(1f).WFixed(6f);
        var arranged = Arrange(box, new CellAuthoredGridCtx());

        Of(arranged, box).BorderDropped.ShouldBeTrue();
        Of(arranged, label).Bounds.ShouldBe(new Rect<int>(0, 0, 2, 1));
    }

    [Fact]
    public void A_stack_too_narrow_for_its_side_lines_gives_the_columns_back_and_keeps_the_rows_reserved()
    {
        var label = Builder.Text("H", 14f, Edge, TextAlign.Near, TextAlign.Near);
        var box = Builder.VStack(label).Border(Edge).HFixed(5f).WFixed(2f);
        var arranged = Arrange(box, new CellAuthoredGridCtx());

        var at = Of(arranged, box);
        at.BorderDropped.ShouldBeTrue();
        var inner = Of(arranged, label).Bounds;
        inner.X.ShouldBe(at.Bounds.X);
        inner.Y.ShouldBe(at.Bounds.Y + 1);
    }

    [Fact]
    public void An_auto_sized_bordered_stack_still_measures_its_ring_so_a_parent_with_the_rows_gives_them()
    {
        // The give-back is the arrangement's: the measure counts the whole ring, or no Auto node would ever get one.
        var label = Builder.Text("Hi", 14f, Edge, TextAlign.Near, TextAlign.Near);
        var box = Builder.VStack(label).Border(Edge);
        var ctx = new CellAuthoredGridCtx();
        Engine.Measure(box, new Size<int>(40, 10), ctx).ShouldBe(new Size<int>(4, 3));

        var arranged = Arrange(box, ctx);
        var at = Of(arranged, box);
        at.Bounds.Height.ShouldBe(3);
        at.BorderDropped.ShouldBeFalse();
        Of(arranged, label).Bounds.Y.ShouldBe(at.Bounds.Y + 1);
    }

    [Fact]
    public void A_pixel_button_keeps_its_border_inset_and_draws_it()
    {
        var button = Builder.Button("Save", ButtonKind.Standard, () => { }, Dark);
        var arranged = Engine.Arrange(new Node.Stack([button]), new Rect<float>(0, 0, 300f, 40f), new PixelCtx()).ToList();

        var at = Of(arranged, button);
        at.BorderDropped.ShouldBeFalse();
        at.Bounds.Height.ShouldBe(28f);
        var label = Of(arranged, LabelOf(button)).Bounds;
        label.Height.ShouldBe(14f);
        label.Y.ShouldBeGreaterThan(at.Bounds.Y);
    }

    [Fact]
    public void A_pixel_node_thinner_than_its_border_is_unchanged()
    {
        // Pixels are no cell grid: a 2-unit bordered box still insets its child by the border on every side, as before.
        var label = Builder.Text("Hi", 14f, Edge, TextAlign.Near, TextAlign.Near);
        var box = Builder.VStack(label).Border(Edge).HFixed(2f).WFixed(40f);
        var arranged = Engine.Arrange(new Node.Stack([box]), new Rect<float>(0, 0, 300f, 40f), new PixelCtx()).ToList();

        var at = Of(arranged, box);
        at.BorderDropped.ShouldBeFalse();
        var inner = Of(arranged, label).Bounds;
        inner.X.ShouldBe(at.Bounds.X + 1f);
        inner.Y.ShouldBe(at.Bounds.Y + 1f);
    }
}
