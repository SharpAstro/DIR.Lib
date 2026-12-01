using DIR.Lib;
using Shouldly;

namespace DIR.Lib.Tests;

/// <summary>
/// <see cref="Layout.Node.FocusHoverBackground"/>: a node both hovered and the list cursor's row keeps its selection.
/// Order: pressed, focus+hover, hover, focus, background. Read back as pixels; in memory, no real font.
/// </summary>
public class FocusHoverBackgroundTests
{
    private static readonly RGBAColor32 Rest = new(0x20, 0x40, 0x60, 0xff);
    private static readonly RGBAColor32 Hot = new(0xc0, 0x30, 0x10, 0xff);
    private static readonly RGBAColor32 Sel = new(0x10, 0x90, 0xd0, 0xff);
    private static readonly RGBAColor32 SelHot = new(0xe0, 0xe0, 0x30, 0xff);
    private static readonly RGBAColor32 Down = new(0x10, 0xd0, 0x40, 0xff);

    private sealed class StubRenderer(uint w, uint h) : RgbaImageRenderer(w, h)
    {
        public override (float Width, float Height) MeasureText(ReadOnlySpan<char> text, string fontFamily, float fontSize)
            => (text.Length * fontSize * 0.5f, fontSize);
    }

    private sealed class TestWidget(Renderer<RgbaImage> renderer) : PixelWidgetBase<RgbaImage>(renderer)
    {
        public void Render(Layout.Node root, RectF32 bounds)
        {
            BeginFrame();
            RenderLayout(root, bounds, fontPath: "stub.ttf", scale: DesignScale.One);
        }
    }

    private sealed class Harness
    {
        public StubRenderer Renderer { get; } = new(100, 100);
        public TestWidget Widget { get; }
        public InputRouter Router { get; }
        public Layout.Node Root;
        public int Redraws;

        public Harness(Layout.Node root)
        {
            Root = root;
            Widget = new TestWidget(Renderer);
            Router = new InputRouter(Widget.Ui, new BackgroundTaskTracker(), () => Redraws++)
            {
                Widgets = () => [Widget],
            };
            Paint();
        }

        public void Paint()
        {
            Widget.Render(Root, new RectF32(10, 10, 40, 40));
            Router.AfterPaint();
        }

        public void Move(float x, float y) => Router.Handle(new InputEvent.MouseMove(x, y));
        public void Press(float x, float y) => Router.Handle(new InputEvent.MouseDown(x, y, MouseButton.Left, InputModifier.None, 1));

        public RGBAColor32 Pixel(int x, int y)
        {
            var img = Renderer.Surface;
            var i = (y * img.Width + x) * 4;
            return new RGBAColor32(img.Pixels[i], img.Pixels[i + 1], img.Pixels[i + 2], img.Pixels[i + 3]);
        }
    }

    private static Layout.Node Row(bool withFocusHover, bool pressed = false, bool disabled = false)
    {
        var row = Layout.Builder.Spacer().Stretch().Bg(Rest).BgHover(Hot).BgFocus(Sel);
        if (withFocusHover) row = row.BgFocusHover(SelHot);
        if (pressed) row = row.BgPressed(Down);
        row = row.Clickable(new HitResult.ListItemHit("rows", 0));
        return disabled ? row.Disabled("not now") : row;
    }

    private static Harness Make(Layout.Node row, bool cursorOn)
    {
        var h = new Harness(row);
        if (cursorOn) h.Widget.ListCursor.Open("rows", 0);
        h.Paint();
        return h;
    }

    [Fact]
    public void Neither_PaintsBackground()
        => Make(Row(true), false).Pixel(30, 30).ShouldBe(Rest);

    [Fact]
    public void HoverOnly_PaintsHover()
    {
        var h = Make(Row(true), false);
        h.Move(30, 30);
        h.Paint();
        h.Pixel(30, 30).ShouldBe(Hot);
    }

    [Fact]
    public void FocusOnly_PaintsFocus()
        => Make(Row(true), true).Pixel(30, 30).ShouldBe(Sel);

    [Fact]
    public void HoverAndFocus_PaintsFocusHover()
    {
        var h = Make(Row(true), true);
        h.Move(30, 30);
        h.Paint();
        h.Pixel(30, 30).ShouldBe(SelHot);
    }

    [Fact]
    public void HoverAndFocus_WithoutFocusHover_FocusFillWins()
    {
        var h = Make(Row(false), true);
        h.Move(30, 30);
        h.Paint();
        h.Pixel(30, 30).ShouldBe(Sel);
    }

    [Fact]
    public void PressedBeatsFocusHover()
    {
        var h = Make(Row(true, pressed: true), true);
        h.Move(30, 30);
        h.Press(30, 30);
        h.Paint();
        h.Pixel(30, 30).ShouldBe(Down);
    }

    [Fact]
    public void Disabled_HoveringTheCursorRow_PaintsTheFocusFill_NotFocusHoverOrHover()
    {
        // Focus is not gated by disabled (the cursor can sit on a disabled row); hover, focus-hover and pressed are.
        var h = Make(Row(true, disabled: true), true);
        var unhovered = h.Pixel(30, 30);
        unhovered.ShouldBe(Sel, "the cursor's row paints the focus fill even when disabled");

        h.Move(30, 30);
        h.Paint();

        h.Pixel(30, 30).ShouldBe(unhovered, "the pointer changes nothing on a disabled row");
        h.Pixel(30, 30).ShouldNotBe(SelHot);
        h.Pixel(30, 30).ShouldNotBe(Hot);
    }

    [Fact]
    public void Disabled_HoveredWithNoCursor_PaintsNoHoverFill()
    {
        var h = Make(Row(true, disabled: true), false);
        var rest = h.Pixel(30, 30);

        h.Move(30, 30);
        h.Paint();

        h.Pixel(30, 30).ShouldBe(rest, "a disabled row has no hover fill");
        h.Pixel(30, 30).ShouldNotBe(Hot);
        h.Pixel(30, 30).ShouldNotBe(SelHot);
    }

    [Fact]
    public void TheRouterAsksForAFrame_WhenThePointerEntersAndLeavesANodeWithOnlyAFocusHoverFill()
    {
        // No HoverBackground and no pressed fill: only the router's hover gate (InputRouter.ResolveHoverNode) can see this node.
        var h = new Harness(Layout.Builder.Spacer().Stretch().Bg(Rest).BgFocusHover(SelHot));
        h.Redraws = 0;

        h.Move(30, 30);
        h.Redraws.ShouldBe(1, "entering the node changes what the frame shows");
        h.Move(31, 31);
        h.Redraws.ShouldBe(1, "moving inside it does not");
        h.Move(5, 5);
        h.Redraws.ShouldBe(2, "leaving it does");
    }

    [Fact]
    public void ARevealedNode_ShowsWhilePointerIsInItsFocusHoverRow()
    {
        // The row has no hit, no HoverBackground and is not selected: only FocusHoverBackground makes it a row scope (PixelWidgetBase).
        var revealed = Layout.Builder.Spacer().WFixed(10).HStar().Bg(Hot).RevealOnRowHover();
        var row = Layout.Builder.HStack(Layout.Builder.Spacer().Stretch(), revealed).Stretch().Bg(Rest).BgFocusHover(SelHot);
        var h = new Harness(row);

        h.Pixel(45, 30).ShouldBe(Rest, "hidden at rest");
        h.Move(15, 30);   // in the row, far from the revealed node
        h.Paint();
        h.Pixel(45, 30).ShouldBe(Hot, "shown while the pointer is in its row");
    }

    [Fact]
    public void FocusHoverBackground_IsSetByBgFocusHover()
        => Layout.Builder.Spacer().BgFocusHover(SelHot).FocusHoverBackground.ShouldBe(SelHot);
}
