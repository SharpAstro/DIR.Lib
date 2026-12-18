using System;
using System.Collections.Generic;
using System.Linq;
using DIR.Lib;
using Shouldly;

namespace DIR.Lib.Tests;

/// <summary>
/// The raster-host wiring of <see cref="TextSelection{TSurface}"/>: a <see cref="PixelWidgetBase{TSurface}"/> that opts in with
/// <c>WithSelection</c>, routed through a real <see cref="InputRouter"/>. Pixel and clipboard assertions, no baselines.
/// </summary>
public class TextSelectionHostTests : IDisposable
{
    private static readonly RGBAColor32 Bar = new(255, 0, 0, 255);
    private static readonly RGBAColor32 Cover = new(0, 255, 0, 255);

    /// <summary>Fixed-pitch measure (half the size per char) and glyphs recorded rather than rastered.</summary>
    private sealed class StubRenderer(uint w, uint h) : RgbaImageRenderer(w, h)
    {
        public List<(string Text, RGBAColor32 Color)> Drawn { get; } = [];

        public override (float Width, float Height) MeasureText(ReadOnlySpan<char> text, string fontFamily, float fontSize)
            => (text.Length * fontSize * 0.5f, fontSize);

        public override void DrawText(ReadOnlySpan<char> text, string fontFamily, float fontSize,
            RGBAColor32 fontColor, in RectInt layout, TextAlign horizAlign = TextAlign.Near,
            TextAlign vertAlign = TextAlign.Center)
            => Drawn.Add((text.ToString(), fontColor));
    }

    private sealed class Host(Renderer<RgbaImage> renderer, bool optIn, bool routed = true) : PixelWidgetBase<RgbaImage>(renderer)
    {
        protected override bool SelectionRouted => routed;

        protected override RGBAColor32 SelectionBackground => Bar;

        public void ShareWith(Host other) => ShareUiContext(other);

        public void Render(Layout.Node page, Layout.Node? over = null)
        {
            BeginFrame();
            var root = optIn ? WithSelection(page) : page;
            if (over is not null)
            {
                root = Layout.Builder.Overlay(root, over);
            }

            RenderLayout(root, new RectF32(0f, 0f, 200f, 120f), fontPath: "stub.ttf", scale: DesignScale.One);
        }

        /// <summary><paramref name="page"/> opted in and laid to the right of <paramref name="beside"/>, which is not: a rail beside the page.</summary>
        public void RenderBeside(Layout.Node beside, Layout.Node page)
        {
            BeginFrame();
            RenderLayout(Layout.Builder.HStack(beside, WithSelection(page).Stretch()), new RectF32(0f, 0f, 200f, 120f), fontPath: "stub.ttf", scale: DesignScale.One);
        }
    }

    private readonly StubRenderer _renderer = new(200, 120);
    private readonly List<string> _clipboard = [];
    private int _clicks;
    private int _redraws;

    public void Dispose() => _renderer.Dispose();

    private (Host Host, InputRouter Router) Fixture(bool optIn = true)
    {
        var host = new Host(_renderer, optIn);
        var router = new InputRouter(host.Ui, new BackgroundTaskTracker(), () => _redraws++)
        {
            Widgets = () => [host],
            SetClipboardText = _clipboard.Add,
        };
        return (host, router);
    }

    private Layout.Node Page(float lift = 0f, TextInputState? field = null)
    {
        var rows = new List<Layout.Node>();
        if (lift > 0f)
        {
            rows.Add(Layout.Builder.Spacer().WFixed(1f).HFixed(lift));
        }

        rows.Add(Layout.Builder.Text("hello world", 20f).Selectable().WFixed(200f).HFixed(20f));
        rows.Add(Layout.Builder.Box(80f, 20f).WFixed(80f).HFixed(20f).Clickable(new HitResult.ButtonHit("go"), _ => _clicks++));
        rows.Add(Layout.Builder.Text("below", 20f).Selectable().WFixed(200f).HFixed(20f));
        if (field is not null)
        {
            rows.Add(Layout.Builder.TextInput(field, 14f).WFixed(120f).HFixed(20f));
        }

        return Layout.Builder.VStack(rows.ToArray());
    }

    private static bool Down(InputRouter r, float x, float y, MouseButton b = MouseButton.Left, int clicks = 1)
        => r.Handle(new InputEvent.MouseDown(x, y, b, InputModifier.None, clicks));

    // "hello" is five chars at 10 px each: x 0..50 on the row at y 0..20.
    private static void DragHello(InputRouter r)
    {
        Down(r, 1f, 10f).ShouldBeTrue();
        r.Handle(new InputEvent.MouseMove(50f, 10f, MouseButton.Left));
        r.Handle(new InputEvent.MouseUp(50f, 10f, MouseButton.Left));
    }

    private bool IsColour(int x, int y, RGBAColor32 c)
    {
        var img = _renderer.Surface;
        var i = (y * img.Width + x) * 4;
        return img.Pixels[i] == c.Red && img.Pixels[i + 1] == c.Green && img.Pixels[i + 2] == c.Blue && img.Pixels[i + 3] == 255;
    }

    [Fact]
    public void TheIBeamShowsOverSelectableTextAndBesideItWhereAPressStartsASelection()
    {
        // The owner, 2026-11-10: the pointer stayed an arrow in front of the text, so nothing said a press there would select.
        // The region of "hi" is its node's rect, x 150..200 on the row at y 0..20 (WFixed(50)); the reach is measured from that rect,
        // and at 20 px a press reaches 100 px beside it.
        var (host, router) = Fixture();
        host.Render(Layout.Builder.VStack(
            Layout.Builder.HStack(Layout.Builder.Spacer().WFixed(150f).HFixed(20f), Layout.Builder.Text("hi", 20f).Selectable().WFixed(50f).HFixed(20f)),
            Page()));

        router.CursorAt(155f, 10f).ShouldBe(CursorKind.Text, "on the text");
        router.CursorAt(100f, 10f).ShouldBe(CursorKind.Text, "50 px in front of it, within reach");
        router.CursorAt(10f, 10f).ShouldBeNull("140 px in front of it, out of reach");
    }

    [Fact]
    public void APressBesideTheTextButOutsideTheNodeTheSelectionWasLaidOverStartsNothing()
    {
        // pilot's nav rail, 2026-12-18: a tab level with the page's first column lay within the 100 px a press reaches beside a line,
        // the rail had no region there that the page could see, and a click on the tab selected the page's text instead.
        // A rail x 0..50 that did not opt in; the page x 50..200, its text 30 px in, at x 80..200 on the text's row.
        var (host, router) = Fixture();
        host.RenderBeside(
            Layout.Builder.Spacer().WFixed(50f).HFixed(120f),
            Layout.Builder.HStack(Layout.Builder.Spacer().WFixed(30f).HFixed(20f), Layout.Builder.Text("hello world", 20f).Selectable().WFixed(120f).HFixed(20f)));
        var text = host.SelectableTextRegions.ToArray().ShouldHaveSingleItem();
        text.X.ShouldBe(80f);
        var y = text.Y + text.Height / 2f;

        router.CursorAt(30f, y).ShouldBeNull("in the rail, 50 px in front of the text: within reach, but not the page's");
        host.Selection.StartsAt(49f, y).ShouldBeFalse("the rail's last pixel");
        Down(router, 30f, y).ShouldBeFalse("the press is the rail's");
        router.Handle(new InputEvent.MouseMove(120f, y, MouseButton.Left));
        router.Handle(new InputEvent.MouseUp(120f, y, MouseButton.Left));
        host.Selection.HasSelection.ShouldBeFalse("nothing was selected from the rail");

        // Inside the page, in front of the text, the reach is as before.
        router.CursorAt(55f, y).ShouldBe(CursorKind.Text, "the page's first pixel, 25 px in front of the text");
        Down(router, 55f, y).ShouldBeTrue();
        router.Handle(new InputEvent.MouseMove(130f, y, MouseButton.Left));
        router.Handle(new InputEvent.MouseUp(130f, y, MouseButton.Left));
        router.Handle(new InputEvent.KeyDown(InputKey.C, InputModifier.Ctrl)).ShouldBeTrue();
        _clipboard.ShouldBe(["hello"]);
    }

    [Fact]
    public void ADragBegunInsideTheNodeFollowsThePointerOutOfItAndAFrameWithNoAreaClearsTheLimit()
    {
        // Rail x 0..50, page x 50..200 with its text at x 80..200 (as above).
        var (host, router) = Fixture();
        host.RenderBeside(
            Layout.Builder.Spacer().WFixed(50f).HFixed(120f),
            Layout.Builder.HStack(Layout.Builder.Spacer().WFixed(30f).HFixed(20f), Layout.Builder.Text("hello world", 20f).Selectable().WFixed(120f).HFixed(20f)));
        var y = host.SelectableTextRegions.ToArray().ShouldHaveSingleItem().Y + 10f;

        // Nearest is unconstrained: a drag from inside that leaves the node to the left still selects up to the pointer.
        Down(router, 120f, y).ShouldBeTrue();
        router.Handle(new InputEvent.MouseMove(10f, y, MouseButton.Left));
        router.Handle(new InputEvent.MouseUp(10f, y, MouseButton.Left));
        host.Selection.HasSelection.ShouldBeTrue("the drag followed the pointer into the rail");
        host.Selection.Clear();

        // The two-argument Frame states no area, so it clears the limit set by the painted frame.
        host.Selection.StartsAt(30f, y).ShouldBeFalse("limited to the node");
        host.Selection.Frame(host.SelectableTextRegions, default);
        host.Selection.StartsAt(30f, y).ShouldBeTrue("no area, no limit");
    }

    [Fact]
    public void AButtonWithinReachOfSelectableTextKeepsItsOwnCursorAndTheIBeamStartsOnePixelOffIt()
    {
        // One row: a button (x 0..80, no cursor of its own) then selectable text (x 150..200), the text within reach of the button.
        // The press on the button is the button's (SelectionInert is false there), so the hover must not promise a selection.
        var (host, router) = Fixture();
        host.Render(Layout.Builder.HStack(
            Layout.Builder.Box(80f, 20f).WFixed(80f).HFixed(20f).Clickable(new HitResult.ButtonHit("go"), _ => _clicks++),
            Layout.Builder.Spacer().WFixed(70f).HFixed(20f),
            Layout.Builder.Text("hi", 20f).Selectable().WFixed(50f).HFixed(20f)));

        router.CursorAt(40f, 10f).ShouldBeNull("over the button, though the text is in reach of a press beside it");
        router.CursorAt(79f, 10f).ShouldBeNull("on the button's last pixel");
        router.CursorAt(81f, 10f).ShouldBe(CursorKind.Text, "one pixel off the button, beside the text");
    }

    [Fact]
    public void ASelectionDragKeepsTheIBeamOutOfReachAndOverARegionThatStatesACursor()
    {
        // The text "hi" is at x 150..200; a card at x 0..80 states a resize cursor. At rest the card's cursor wins, as the
        // topmost-region contract says; a drag armed on the text holds the I-beam wherever the pointer goes, as a captured drag does.
        var (host, router) = Fixture();
        host.Render(Layout.Builder.HStack(
            Layout.Builder.Box(80f, 20f).WFixed(80f).HFixed(20f).Clickable(new HitResult.ChromeHit(), null, CursorKind.ResizeEW),
            Layout.Builder.Spacer().WFixed(70f).HFixed(20f),
            Layout.Builder.Text("hi", 20f).Selectable().WFixed(50f).HFixed(20f)));

        router.CursorAt(40f, 10f).ShouldBe(CursorKind.ResizeEW, "at rest, a region's stated cursor wins");

        Down(router, 155f, 10f).ShouldBeTrue();
        router.Handle(new InputEvent.MouseMove(40f, 10f, MouseButton.Left));
        router.CursorAt(40f, 10f).ShouldBe(CursorKind.Text, "mid-drag, over the card that states a cursor");
        router.CursorAt(20f, 110f).ShouldBe(CursorKind.Text, "mid-drag, out of reach of any text");

        router.Handle(new InputEvent.MouseUp(40f, 10f, MouseButton.Left));
        router.CursorAt(40f, 10f).ShouldBe(CursorKind.ResizeEW, "the drag is over");
    }

    [Fact]
    public void AHostThatDidNotOptInShowsNoIBeam()
    {
        var (host, router) = Fixture(optIn: false);
        host.Render(Page());

        router.CursorAt(5f, 10f).ShouldBeNull();
    }

    [Fact]
    public void DragSelectsAndCtrlCCopies()
    {
        var (host, router) = Fixture();
        host.Render(Page());

        DragHello(router);
        router.Handle(new InputEvent.KeyDown(InputKey.C, InputModifier.Ctrl)).ShouldBeTrue();

        _clipboard.ShouldBe(["hello"]);
    }

    [Fact]
    public void HighlightSitsUnderTheSelectedRunAndItsGlyphsAreRedrawn()
    {
        var (host, router) = Fixture();
        host.Render(Page());
        DragHello(router);

        _renderer.Drawn.Clear();
        host.Render(Page());

        IsColour(25, 10, Bar).ShouldBeTrue("inside the selected 'hello'");
        IsColour(80, 10, Bar).ShouldBeFalse("past it, ' world' is not selected");
        _renderer.Drawn.Count(d => d.Text == "hello").ShouldBe(1, "drawn again on the bar");
    }

    [Fact]
    public void APopoverLaidOverThePageCoversTheHighlight()
    {
        var (host, router) = Fixture();
        host.Render(Page());
        DragHello(router);

        var over = Layout.Builder.Box(200f, 20f).WFixed(200f).HFixed(20f).Bg(Cover);
        host.Render(Page(), over);

        IsColour(25, 10, Cover).ShouldBeTrue();
        IsColour(25, 10, Bar).ShouldBeFalse();
    }

    [Fact]
    public void APressOnAButtonStillFiresItAndSelectsNothing()
    {
        var (host, router) = Fixture();
        host.Render(Page());

        Down(router, 10f, 30f).ShouldBeTrue();
        router.Handle(new InputEvent.MouseMove(60f, 10f, MouseButton.Left));
        router.Handle(new InputEvent.MouseUp(60f, 10f, MouseButton.Left));

        _clicks.ShouldBe(1);
        host.Selection.HasSelection.ShouldBeFalse();
        router.Handle(new InputEvent.KeyDown(InputKey.C, InputModifier.Ctrl));
        _clipboard.ShouldBeEmpty();
    }

    // A list row, as pilot's flights table draws one: clickable as a whole, its text a selectable run inside a cell that carries
    // its own whole-text tooltip (a region of plain chrome painted over the row).
    private Layout.Node Row() =>
        Layout.Builder.HStack(
            Layout.Builder.Text("hello world", 20f).Selectable().WithTooltip("hello world, whole").WFixed(200f).HFixed(20f))
            .Clickable(new HitResult.ListItemHit("rows", 0), _ => _clicks++)
            .WFixed(200f).HFixed(20f);

    [Fact]
    public void AClickWithNoDragOnTheTextOfAClickableRowIsTheRowsClick()
    {
        // pilot, 2026-11-09: a click on a flight row's text, or the blank part of a cell, started an empty selection and the
        // row was never selected; arrow keys did select it.
        var (host, router) = Fixture();
        host.Render(Row());

        Down(router, 25f, 10f).ShouldBeTrue();
        router.Handle(new InputEvent.MouseUp(25f, 10f, MouseButton.Left));
        _clicks.ShouldBe(1);
        host.Selection.HasSelection.ShouldBeFalse();

        // Past the text, inside the cell: the same.
        Down(router, 180f, 10f).ShouldBeTrue();
        router.Handle(new InputEvent.MouseUp(180f, 10f, MouseButton.Left));
        _clicks.ShouldBe(2);
    }

    [Fact]
    public void ADragOnTheTextOfAClickableRowSelectsItAndDoesNotClickTheRow()
    {
        var (host, router) = Fixture();
        host.Render(Row());

        DragHello(router);
        router.Handle(new InputEvent.KeyDown(InputKey.C, InputModifier.Ctrl));

        _clipboard.ShouldBe(["hello"]);
        _clicks.ShouldBe(0, "the gesture was a selection");
    }

    [Fact]
    public void AClickOnTextOverARegionThatClaimsADragArmsNoDragAfterTheButtonIsUp()
    {
        // The release runs only the click half of what lies beneath: an OnPress run there would arm a drag with no button to end it.
        var (host, router) = Fixture();
        var moves = 0;
        host.Render(Layout.Builder.HStack(
                Layout.Builder.Text("hello world", 20f).Selectable().WithTooltip("whole").WFixed(200f).HFixed(20f))
            .Pressable(new HitResult.ListItemHit("rows", 0), _ => new DragCapture(_ => moves++, _ => { }))
            .WFixed(200f).HFixed(20f));

        Down(router, 25f, 10f).ShouldBeTrue();
        router.Handle(new InputEvent.MouseUp(25f, 10f, MouseButton.Left));
        router.Handle(new InputEvent.MouseMove(60f, 10f, MouseButton.None));

        moves.ShouldBe(0, "no capture was armed by the release");
    }

    [Fact]
    public void AClickOnTheTextOfADisabledPartOfAClickableCardIsSwallowedAsBefore()
    {
        // A disabled region registers with its handlers stripped so the press is swallowed: the look-through stops at it.
        var (host, router) = Fixture();
        host.Render(Layout.Builder.HStack(
                Layout.Builder.Text("hello world", 20f).Selectable().Disabled("not now").WFixed(200f).HFixed(20f))
            .Clickable(new HitResult.ButtonHit("card"), _ => _clicks++)
            .WFixed(200f).HFixed(20f));

        Down(router, 25f, 10f);
        router.Handle(new InputEvent.MouseUp(25f, 10f, MouseButton.Left));

        _clicks.ShouldBe(0);
    }

    [Fact]
    public void AClickOnTextInAPanelOverAPageNeverClicksThePageBeneathThePanel()
    {
        // The press stops at the topmost widget with a region under it, as HandleMouseDown does: a row of the page below is covered.
        var page = new Host(_renderer, optIn: false);
        var panel = new Host(_renderer, optIn: true);
        page.ShareWith(panel);
        var router = new InputRouter(page.Ui, new BackgroundTaskTracker(), () => _redraws++) { Widgets = () => [page, panel] };
        page.Render(Layout.Builder.Box(200f, 20f).WFixed(200f).HFixed(20f).Clickable(new HitResult.ButtonHit("page-row"), _ => _clicks++));
        panel.Render(Layout.Builder.Text("hello world", 20f).Selectable().WithTooltip("whole").WFixed(200f).HFixed(20f));

        Down(router, 25f, 10f);
        router.Handle(new InputEvent.MouseUp(25f, 10f, MouseButton.Left));

        _clicks.ShouldBe(0);
    }

    [Fact]
    public void APressElsewhereClearsTheSelection()
    {
        var (host, router) = Fixture();
        host.Render(Page());
        DragHello(router);

        Down(router, 10f, 30f);

        host.Selection.HasSelection.ShouldBeFalse();
    }

    [Fact]
    public void CtrlCWithAFocusedFieldIsTheFields()
    {
        var (host, router) = Fixture();
        var field = new TextInputState { Text = "abc" };
        host.Render(Page(field: field));
        DragHello(router);
        host.Ui.Focus.Focus(field);

        router.Handle(new InputEvent.KeyDown(InputKey.C, InputModifier.Ctrl));

        _clipboard.ShouldNotContain("hello", "the focused field keeps its own Ctrl+C");
    }

    [Fact]
    public void AScrollThatMovesTheTextKeepsTheSelection()
    {
        var (host, router) = Fixture();
        host.Render(Page());
        DragHello(router);

        host.Render(Page(lift: 20f));
        router.Handle(new InputEvent.KeyDown(InputKey.C, InputModifier.Ctrl)).ShouldBeTrue();

        _clipboard.ShouldBe(["hello"]);
        IsColour(25, 30, Bar).ShouldBeTrue("the bar followed the text down");
    }

    [Fact]
    public void RightPressOverTheSelectionAsksTheHostsMenuHook()
    {
        var (host, router) = Fixture();
        string? offered = null;
        router.OpenSelectionMenu = (_, text) => offered = text;
        host.Render(Page());
        DragHello(router);
        host.Render(Page());

        Down(router, 25f, 10f, MouseButton.Right).ShouldBeTrue();
        offered.ShouldBe("hello");

        offered = null;
        Down(router, 10f, 30f, MouseButton.Right);
        offered.ShouldBeNull("the button is not selected text");
    }

    [Fact]
    public void WithNoHookARightPressIsRoutedAsBefore()
    {
        var (host, router) = Fixture();
        host.Render(Page());
        DragHello(router);
        host.Render(Page());

        Down(router, 25f, 10f, MouseButton.Right).ShouldBeFalse();
    }

    [Fact]
    public void AWidgetThatDidNotOptInNeitherPaintsNorConsumes()
    {
        var (host, router) = Fixture(optIn: false);
        host.Render(Page());

        Down(router, 1f, 10f).ShouldBeFalse();
        router.Handle(new InputEvent.MouseMove(50f, 10f, MouseButton.Left)).ShouldBeFalse();
        router.Handle(new InputEvent.MouseUp(50f, 10f, MouseButton.Left)).ShouldBeFalse();
        router.Handle(new InputEvent.KeyDown(InputKey.C, InputModifier.Ctrl)).ShouldBeFalse();
        host.Render(Page());

        _clipboard.ShouldBeEmpty();
        IsColour(25, 10, Bar).ShouldBeFalse();
    }

    // The unrouted widget paints and answers Selection (the widget drives it), while the router leaves it alone.
    private (Host Host, InputRouter Router) Unrouted()
    {
        var host = new Host(_renderer, optIn: true, routed: false);
        var router = new InputRouter(host.Ui, new BackgroundTaskTracker(), () => _redraws++)
        {
            Widgets = () => [host],
            SetClipboardText = _clipboard.Add,
        };
        return (host, router);
    }

    private static void SelectHello(Host host)
    {
        host.Selection.HandleInput(new InputEvent.MouseDown(1f, 10f), (_, _) => true).ShouldBeTrue();
        host.Selection.HandleInput(new InputEvent.MouseMove(50f, 10f, MouseButton.Left), (_, _) => true);
        host.Selection.HandleInput(new InputEvent.MouseUp(50f, 10f, MouseButton.Left), (_, _) => true);
    }

    [Fact]
    public void AnUnroutedWidgetPaintsItsBandAndAnswersSelectionWhileTheRouterLeavesItAlone()
    {
        var (host, router) = Unrouted();
        host.Render(Page());

        // The router never presses, moves or releases for it.
        Down(router, 1f, 10f).ShouldBeFalse();
        router.Handle(new InputEvent.MouseMove(50f, 10f, MouseButton.Left)).ShouldBeFalse();
        router.Handle(new InputEvent.MouseUp(50f, 10f, MouseButton.Left)).ShouldBeFalse();
        host.Selection.Dragging.ShouldBeFalse();
        router.CursorAt(25f, 10f).ShouldBeNull("no I-beam for a selection the router does not drive");

        // The widget drives it itself: the band is painted and Selection answers.
        SelectHello(host);
        host.Render(Page());
        host.Selection.Text.ShouldBe("hello");
        IsColour(25, 10, Bar).ShouldBeTrue("the band is painted");

        // Ctrl+C, a right press, I-beam and a press elsewhere are not the router's.
        router.Handle(new InputEvent.KeyDown(InputKey.C, InputModifier.Ctrl)).ShouldBeFalse();
        _clipboard.ShouldBeEmpty();
        string? offered = null;
        router.OpenSelectionMenu = (_, text) => offered = text;
        Down(router, 25f, 10f, MouseButton.Right).ShouldBeFalse();
        offered.ShouldBeNull();
        router.CursorAt(25f, 10f).ShouldBeNull();
        Down(router, 150f, 100f);
        host.Selection.Text.ShouldBe("hello", "a press elsewhere does not clear it: the widget decides");
    }

    [Fact]
    public void AnUnroutedWidgetsSelectionDoesNotSwallowAClickOnARowOfARoutedWidget()
    {
        var unrouted = new Host(_renderer, optIn: true, routed: false);
        var routed = new Host(_renderer, optIn: true);
        unrouted.ShareWith(routed);
        var router = new InputRouter(unrouted.Ui, new BackgroundTaskTracker(), () => _redraws++)
        {
            Widgets = () => [unrouted, routed],
            SetClipboardText = _clipboard.Add,
        };
        unrouted.Render(Page());
        routed.Render(Layout.Builder.VStack(
            Layout.Builder.Spacer().WFixed(1f).HFixed(60f),
            Row()));
        SelectHello(unrouted);
        unrouted.Selection.Text.ShouldBe("hello");

        // The text of the row carries a tooltip over it, so the press is taken by the routed widget's selection and the click waits
        // for the release, where AnySelection decides; the unrouted widget's selection must not hold it back.
        Down(router, 25f, 70f);
        router.Handle(new InputEvent.MouseUp(25f, 70f, MouseButton.Left));

        _clicks.ShouldBe(1, "the row of the routed widget still takes its click");
        unrouted.Selection.Text.ShouldBe("hello", "and the unrouted widget's selection is left alone");
    }

    // A widget that overrides nothing: routed by default, so existing consumers keep their selection.
    private sealed class PlainHost(Renderer<RgbaImage> renderer) : PixelWidgetBase<RgbaImage>(renderer)
    {
        protected override RGBAColor32 SelectionBackground => Bar;

        public void Render(Layout.Node page)
        {
            BeginFrame();
            RenderLayout(WithSelection(page), new RectF32(0f, 0f, 200f, 120f), fontPath: "stub.ttf", scale: DesignScale.One);
        }
    }

    [Fact]
    public void AWidgetThatOverridesNothingIsRoutedByDefault()
    {
        var host = new PlainHost(_renderer);
        var router = new InputRouter(host.Ui, new BackgroundTaskTracker(), () => _redraws++)
        {
            Widgets = () => [host],
            SetClipboardText = _clipboard.Add,
        };
        host.Render(Page());

        DragHello(router);
        host.Selection.Text.ShouldBe("hello");
        router.Handle(new InputEvent.KeyDown(InputKey.C, InputModifier.Ctrl)).ShouldBeTrue();
        _clipboard.ShouldBe(["hello"]);
        router.CursorAt(25f, 10f).ShouldBe(CursorKind.Text);
    }
}
