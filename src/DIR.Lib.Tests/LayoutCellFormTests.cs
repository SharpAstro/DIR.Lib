using System;
using System.Collections.Immutable;
using System.Linq;
using System.Numerics;
using DIR.Lib;
using Shouldly;

namespace DIR.Lib.Tests;

/// <summary>
/// <see cref="Layout.Node.CellForm"/> (set with <c>OrInCells</c>): the form a node takes on a character-cell grid, decided
/// in the engine's one form helper beside <see cref="Layout.Node.NarrowForm"/>, in measure and arrange, float and int.
/// </summary>
public class LayoutCellFormTests
{
    private sealed class PixelCtx : Layout.IMeasureContext<float>
    {
        public Layout.Size<float> MeasureText(ReadOnlySpan<char> text, float fontSize) => new(text.Length * 7f, 16f);
        public float ToSurface(float designUnits) => designUnits;
    }

    /// <summary>Modelled on Console.Lib's CellMeasureContext.PixelAuthored: 8x16 cells, padding floors, a border is a cell.</summary>
    private sealed class PixelAuthoredCellCtx : Layout.IMeasureContext<int>
    {
        public Layout.Size<int> MeasureText(ReadOnlySpan<char> text, float fontSize) => new(text.Length, 1);
        public int ToSurface(float designUnits) => (int)MathF.Round(designUnits / 8f);
        public int ToSurfaceX(float designUnits) => (int)MathF.Round(designUnits / 8f);
        public int ToSurfaceY(float designUnits) => (int)MathF.Round(designUnits / 16f);

        public int MapExtent(in Layout.ExtentRequest request)
        {
            if (request.Kind == Layout.ExtentKind.Padding)
            {
                return request.Axis == Layout.Axis.Vertical
                    ? (int)MathF.Floor(request.Value / 16f)
                    : Math.Min(1, (int)MathF.Floor(request.Value / 8f));
            }

            if (request.Kind == Layout.ExtentKind.Border)
            {
                return request.Value > 0f ? 1 : 0;
            }

            return request.Axis == Layout.Axis.Horizontal ? ToSurfaceX(request.Value) : ToSurfaceY(request.Value);
        }

        public bool IsCellGrid => true;
    }

    /// <summary>A cell context that does not override IsCellGrid.</summary>
    private sealed class PlainCellCtx : Layout.IMeasureContext<int>
    {
        public Layout.Size<int> MeasureText(ReadOnlySpan<char> text, float fontSize) => new(text.Length, 1);
        public int ToSurface(float designUnits) => (int)MathF.Round(designUnits);
    }

    private static Layout.Node.Leaf Box(float w, float h) =>
        new(new Layout.Content.Box(0, 0)) { Width = Layout.Sizing.Fixed(w), Height = Layout.Sizing.Fixed(h) };

    private static Layout.Node.Leaf Words(string text) => new(new Layout.Content.Text(text));

    private static bool Has<T>(ImmutableArray<Layout.ArrangedNode<T>> list, Layout.Node n) where T : INumber<T>
    {
        foreach (var a in list)
        {
            if (ReferenceEquals(a.Node, n))
            {
                return true;
            }
        }

        return false;
    }

    private static Rect<T> RectOf<T>(ImmutableArray<Layout.ArrangedNode<T>> list, Layout.Node n) where T : INumber<T>
    {
        foreach (var a in list)
        {
            if (ReferenceEquals(a.Node, n))
            {
                return a.Bounds;
            }
        }

        throw new InvalidOperationException("not arranged");
    }

    [Fact]
    public void PixelContext_ArrangesFullForm()
    {
        var cell = Box(80f, 16f);
        var full = Box(200f, 48f).OrInCells(cell);
        var list = Layout.Engine.Arrange<float>(full, new Rect<float>(0f, 0f, 400f, 100f), new PixelCtx());
        Has(list, full).ShouldBeTrue();
        Has(list, cell).ShouldBeFalse();
        Layout.Engine.Measure<float>(full, new Layout.Size<float>(400f, 100f), new PixelCtx()).Width.ShouldBe(200f);
    }

    [Fact]
    public void CellContext_ArrangesCellFormAndMeasuresIt()
    {
        var cell = Box(80f, 16f);
        var full = Box(200f, 48f).OrInCells(cell);
        var ctx = new PixelAuthoredCellCtx();
        var list = Layout.Engine.Arrange<int>(full, new Rect<int>(0, 0, 50, 10), ctx);
        Has(list, cell).ShouldBeTrue();
        Has(list, full).ShouldBeFalse();
        Layout.Engine.Measure<int>(full, new Layout.Size<int>(50, 10), ctx).Width.ShouldBe(10);

        var avail = new Layout.Size<int>(50, 10);
        Layout.Engine.Measure<int>(full, avail, ctx).ShouldBe(Layout.Engine.Measure<int>(cell, avail, ctx));
    }

    [Fact]
    public void CellForm_OwnNarrowFormStillApplies()
    {
        var narrow = Words("x");
        var cell = Words("a long cell label here").OrWhenNarrow(narrow);
        var full = Box(200f, 48f).OrInCells(cell);
        var ctx = new PixelAuthoredCellCtx();

        var wide = Layout.Engine.Arrange<int>(full, new Rect<int>(0, 0, 40, 3), ctx);
        Has(wide, cell).ShouldBeTrue();

        var tight = Layout.Engine.Arrange<int>(full, new Rect<int>(0, 0, 5, 3), ctx);
        Has(tight, narrow).ShouldBeTrue();
        Has(tight, cell).ShouldBeFalse();
    }

    [Fact]
    public void ContextNotOverridingIsCellGrid_IsUnchanged()
    {
        var cell = Box(80f, 16f);
        var full = Box(20f, 4f).OrInCells(cell);
        ((Layout.IMeasureContext<int>)new PlainCellCtx()).IsCellGrid.ShouldBeFalse();
        var list = Layout.Engine.Arrange<int>(full, new Rect<int>(0, 0, 50, 10), new PlainCellCtx());
        Has(list, full).ShouldBeTrue();
        Has(list, cell).ShouldBeFalse();
    }

    [Fact]
    public void IsArrangedFormOf_MatchesCellForm()
    {
        var cell = Box(80f, 16f);
        var full = Box(200f, 48f).OrInCells(cell);
        cell.IsArrangedFormOf(full).ShouldBeTrue();
        full.IsArrangedFormOf(full).ShouldBeTrue();
    }

    private static int Rows(Layout.Node n) => Layout.Engine.Measure<int>(n, new Layout.Size<int>(80, 20), new PixelAuthoredCellCtx()).Height;

    [Fact]
    public void CellFormSizing_WinsInsideAStack()
    {
        var cell = Words("cell");
        var full = Box(200f, 48f).OrInCells(cell);
        var ctx = new PixelAuthoredCellCtx();
        var after = Words("after");

        var v = Layout.Builder.VStack(full, after);
        Rows(v).ShouldBe(2);
        var a = Layout.Engine.Arrange<int>(v, new Rect<int>(0, 0, 80, 20), ctx);
        a.First(n => ReferenceEquals(n.Node, cell)).Bounds.Height.ShouldBe(1);
        a.First(n => ReferenceEquals(n.Node, after)).Bounds.Y.ShouldBe(1);

        var h = Layout.Builder.HStack(full, after);
        var b = Layout.Engine.Arrange<int>(h, new Rect<int>(0, 0, 80, 20), ctx);
        b.First(n => ReferenceEquals(n.Node, cell)).Bounds.Height.ShouldBe(1);
        Rows(h).ShouldBe(1);
    }

    [Fact]
    public void CellFormHoldingATextEditor_IsNotPure()
    {
        var editorForm = Layout.Builder.TextEditor(new TextEditorState());
        var full = Box(20f, 4f).OrInCells(editorForm);
        Layout.MeasurePurity.IsPure(full).ShouldBeFalse();
        Layout.MeasurePurity.IsPure(Box(20f, 4f).OrInCells(Box(1f, 1f))).ShouldBeTrue();
    }
}
