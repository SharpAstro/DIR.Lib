using System;
using System.IO;
using System.Linq;
using DIR.Lib;
using DIR.Lib.Layout;
using Shouldly;
using Xunit;

namespace DIR.Lib.Tests;

/// <summary>
/// <see cref="Node.Wrap.LineBar"/>: one declared bar per arranged line, spanning that line's items, reported on
/// <see cref="ArrangedNode{T}.LineBars"/> and drawn behind the items by a pixel surface; no layout change.
/// </summary>
public class WrapLineBarTests
{
    private static readonly RGBAColor32 Ink = new(0, 200, 0, 255);
    private static readonly RGBAColor32 BarFill = new(200, 0, 0, 255);
    private static readonly RGBAColor32 BarEdge = new(0, 0, 220, 255);
    private static readonly RGBAColor32 Page = new(0, 0, 0, 255);
    private static readonly string FontPath = Path.Combine(AppContext.BaseDirectory, "Fonts", "DejaVuSans.ttf");

    private sealed class FloatCtx : IMeasureContext<float>
    {
        public Size<float> MeasureText(ReadOnlySpan<char> text, float fontSize) => new(text.Length * 10f, 10f);
        public float ToSurface(float designUnits) => designUnits;
        public float ToSurfaceX(float designUnits) => designUnits;
        public float ToSurfaceY(float designUnits) => designUnits;
    }

    private static WrapLineBarStyle Bar(float radius = 0f, float edge = 0f) => new()
    {
        Fill = BarFill,
        Edge = BarEdge,
        EdgeWidth = edge,
        Radius = radius,
    };

    /// <summary>Five 60 x 20 boxes with a gap of 10 and a line gap of 4: two per line at width 150.</summary>
    private static Node Items(WrapLineBarStyle? bar, bool empty = false)
    {
        var wrap = Builder.WrapH([.. Enumerable.Range(0, 5).Select(_ => empty ? Builder.Spacer().WFixed(60f).HFixed(20f) : Builder.Box(60f, 20f, Ink))])
            .WithGap(10f).WithLineGap(4f);
        return bar is null ? wrap : wrap.WithLineBar(bar);
    }

    private static ArrangedNode<float>[] Arrange(Node root, float width)
        => [.. Engine.Arrange(root, new Rect<float>(0, 0, width, 200), new FloatCtx())];

    [Fact]
    public void ABreakIntoThreeLinesReportsOneBarPerLine()
    {
        var a = Arrange(Items(Bar()), 150f);
        var bars = a[0].LineBars;
        bars.Length.ShouldBe(3);

        var items = a.Where(e => e.Depth == 1).Select(e => e.Bounds).ToArray();
        items.Length.ShouldBe(5);
        int[][] lines = [[0, 1], [2, 3], [4]];
        for (var l = 0; l < lines.Length; l++)
        {
            var first = items[lines[l][0]];
            var last = items[lines[l][^1]];
            bars[l].X.ShouldBe(first.X);
            bars[l].Width.ShouldBe(last.X + last.Width - first.X);
            bars[l].Y.ShouldBe(first.Y);
            bars[l].Height.ShouldBe(20f);
        }

        bars[0].Width.ShouldBe(130f);
        bars[1].Y.ShouldBe(24f);
        bars[2].Width.ShouldBe(60f);
    }

    [Fact]
    public void AWidthHoldingAllItemsIsOneBar()
    {
        var a = Arrange(Items(Bar()), 400f);
        a[0].LineBars.Length.ShouldBe(1);
        a[0].LineBars[0].Width.ShouldBe(5 * 60f + 4 * 10f);
        a[0].LineBars[0].Height.ShouldBe(20f);
    }

    [Fact]
    public void AWrapWithoutTheBarArrangesTheSameAndAllocatesNoBars()
    {
        var plain = Arrange(Items(null), 150f);
        var barred = Arrange(Items(Bar()), 150f);
        plain[0].LineBars.IsDefault.ShouldBeTrue();
        plain.Length.ShouldBe(barred.Length);
        for (var i = 0; i < plain.Length; i++)
        {
            plain[i].Bounds.ShouldBe(barred[i].Bounds);
            plain[i].Depth.ShouldBe(barred[i].Depth);
        }

        var m = new FloatCtx();
        Engine.Measure(Items(null), new Size<float>(150f, 200f), m)
            .ShouldBe(Engine.Measure(Items(Bar()), new Size<float>(150f, 200f), m));
    }

    private sealed class Widget(Renderer<RgbaImage> renderer) : PixelWidgetBase<RgbaImage>(renderer)
    {
        public Node Tree { get; set; } = Builder.Box(0, 0);

        public void Render(float width, float height)
        {
            BeginFrame();
            RenderLayout(Tree, new RectF32(0, 0, width, height), FontPath, DesignScale.One);
        }
    }

    private static (byte R, byte G, byte B) At(RgbaImage img, int x, int y)
    {
        var i = (y * img.Width + x) * 4;
        return (img.Pixels[i], img.Pixels[i + 1], img.Pixels[i + 2]);
    }

    private static RgbaImage Draw(WrapLineBarStyle bar, bool empty = true)
    {
        var renderer = new RgbaImageRenderer(150, 70);
        renderer.Surface.Clear(Page);
        var widget = new Widget(renderer) { FontPath = FontPath, Tree = Items(bar, empty) };
        widget.Render(150, 70);
        return renderer.Surface;
    }

    [Fact]
    public void ThePixelPainterDrawsTheFillBehindTheItemsWithRoundEnds()
    {
        var img = Draw(Bar(radius: 8f));
        // Inside line 1's span, between and under the items, is the bar fill.
        At(img, 65, 10).ShouldBe((BarFill.Red, BarFill.Green, BarFill.Blue));
        At(img, 30, 10).ShouldBe((BarFill.Red, BarFill.Green, BarFill.Blue));
        // The corners at each line's ends are rounded: the outermost pixel is the page.
        At(img, 0, 0).ShouldBe((Page.Red, Page.Green, Page.Blue));
        At(img, 129, 0).ShouldBe((Page.Red, Page.Green, Page.Blue));
        At(img, 0, 24).ShouldBe((Page.Red, Page.Green, Page.Blue));
        // Past the line's last item is the page, and so is the gap between lines.
        At(img, 140, 10).ShouldBe((Page.Red, Page.Green, Page.Blue));
        At(img, 65, 22).ShouldBe((Page.Red, Page.Green, Page.Blue));
        // The one-item last line is a bar as wide as the item.
        At(img, 30, 58).ShouldBe((BarFill.Red, BarFill.Green, BarFill.Blue));
        At(img, 100, 58).ShouldBe((Page.Red, Page.Green, Page.Blue));
    }

    [Fact]
    public void AnItemIsDrawnOverTheBar()
    {
        var img = Draw(Bar(), empty: false);
        At(img, 30, 10).ShouldBe((Ink.Red, Ink.Green, Ink.Blue));
        At(img, 65, 10).ShouldBe((BarFill.Red, BarFill.Green, BarFill.Blue));
    }

    [Fact]
    public void TheEdgeIsDrawnAroundEachLine()
    {
        var img = Draw(Bar(edge: 1f));
        At(img, 65, 0).ShouldBe((BarEdge.Red, BarEdge.Green, BarEdge.Blue));
        At(img, 65, 19).ShouldBe((BarEdge.Red, BarEdge.Green, BarEdge.Blue));
        At(img, 65, 10).ShouldBe((BarFill.Red, BarFill.Green, BarFill.Blue));
    }

    [Fact]
    public void TheBarIsInThePaintSignatureAndTakesNoDamageMargin()
    {
        var plain = Arrange(Items(null), 150f)[0];
        var barred = Arrange(Items(Bar()), 150f)[0];
        var other = Arrange(Items(Bar(radius: 4f)), 150f)[0];
        var sp = LayoutDamage.Signature(plain, null);
        var sb = LayoutDamage.Signature(barred, null);
        sb.LineBar.ShouldNotBeNull();
        sb.ShouldNotBe(sp);
        LayoutDamage.Signature(other, null).ShouldNotBe(sb);
        LayoutDamage.DamageRect(sb).ShouldBe(sb.Bounds);
    }
}
