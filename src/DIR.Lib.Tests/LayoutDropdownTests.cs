using System.Collections.Immutable;
using System.Linq;
using DIR.Lib;
using Shouldly;

namespace DIR.Lib.Tests;

/// <summary>
/// <see cref="Layout.Builder.Dropdown"/>: the menu as a declared popover rather than a second popup
/// mechanism beside one.
/// <para>
/// The menu predates the popover -- <c>RenderDropdownMenu</c> already implemented the backdrop, the Escape
/// and the swallowed disabled row, as a ten-parameter method that had to be called last in the render pass.
/// So what is pinned here is not that a menu works, which it always did, but that it is now the SAME
/// mechanism: one <see cref="PopoverState"/>, one Escape rule, one backdrop, and a disabled row that still
/// swallows its press once the row is a node instead of a painted rect.
/// </para>
/// </summary>
public class LayoutDropdownTests
{
    private static readonly RectF32 Anchor = new(40f, 20f, 60f, 10f);

    private static (DeclarationWidget Widget, DeclarationStubRenderer Renderer) Fixture()
    {
        var renderer = new DeclarationStubRenderer(200, 200);
        return (new DeclarationWidget(renderer), renderer);
    }

    private static DropdownMenuState<string> Menu(params DropdownItem<string>[] items)
    {
        var state = new DropdownMenuState<string>();
        state.Open(Anchor.Position.X, Anchor.Position.Y, Anchor.Size.X, [.. items]);
        return state;
    }

    private static ImmutableArray<ClickableRegion> Rows(DeclarationWidget widget)
        => [.. widget.GetRegisteredRegions()
            .Where(r => r.Result is HitResult.ListItemHit { ListId: DropdownMenuState<string>.ListId })
            .OrderBy(r => ((HitResult.ListItemHit)r.Result!).Index)];

    private static ClickableRegion? Backdrop(DeclarationWidget widget)
        => widget.GetRegisteredRegions().Cast<ClickableRegion?>()
            .FirstOrDefault(r => r!.Value.Result is HitResult.ChromeHit);

    // ---- a point anchor: a context menu as wide as its entries --------------------------

    private static float MenuWidth(RectF32 bounds, RectF32 at, params string[] labels)
    {
        var (widget, _) = Fixture();
        var state = new DropdownMenuState<string>();
        state.Open(at.X, at.Y, 0f, [.. labels.Select(l => DropdownItem.Text(l))]);
        widget.Render(Layout.Builder.Dropdown(at, state), bounds);
        var rows = Rows(widget);
        rows.ShouldAllBe(r => r.X >= bounds.X && r.X + r.Width <= bounds.X + bounds.Width, "a menu on screen, whatever its entries");
        return rows.Max(r => r.Width);
    }

    [Fact]
    public void AMenuAnchoredAtAPointIsAsWideAsItsWidestEntry()
    {
        var point = new RectF32(20f, 20f, 0f, 0f);
        var bounds = new RectF32(0, 0, 200, 200);

        var narrow = MenuWidth(bounds, point, "Copy", "Open");
        var wide = MenuWidth(bounds, point, "Copy", "Open the session's folder");

        narrow.ShouldBeGreaterThan(0f);
        wide.ShouldBeGreaterThan(narrow);
    }

    [Fact]
    public void AMenuAnchoredAtAPointStaysInsideASmallWindow()
    {
        // Pressed near the right edge, with an entry longer than the window is wide.
        var width = MenuWidth(new RectF32(0, 0, 120, 200), new RectF32(110f, 20f, 0f, 0f), "A very long entry that cannot fit in this window at all");

        width.ShouldBeLessThanOrEqualTo(120f);
    }

    // ---- the state IS a popover ------------------------------------------------------

    [Fact]
    public void TheMenuIsOpenExactlyWhenItsPopoverIs()
    {
        var state = Menu(DropdownItem.Text("One"));

        state.IsOpen.ShouldBeTrue();
        state.Popover.IsOpen.ShouldBeTrue("one flag, not two kept in step by hand");

        state.Close();
        state.IsOpen.ShouldBeFalse();
        state.Popover.IsOpen.ShouldBeFalse();
    }

    /// <summary>
    /// The old <c>Close()</c> set a flag and cleared the highlight inline, because calling it was the only
    /// way to close. A declared menu closes through the backdrop or Escape without going near it, so the
    /// reset hangs off the transition instead -- and every spelling of "close" has to reach it.
    /// </summary>
    [Fact]
    public void EveryWayOfClosingClearsTheHighlight()
    {
        foreach (var close in new System.Action<DropdownMenuState<string>>[]
        {
            s => s.Close(),
            s => s.IsOpen = false,
            s => s.Popover.Close(),
            s => s.HandleKeyDown(InputKey.Escape),
        })
        {
            var state = Menu(DropdownItem.Text("One"), DropdownItem.Text("Two"));
            state.HighlightIndex = 1;

            close(state);

            state.HighlightIndex.ShouldBe(-1);
        }
    }

    [Fact]
    public void EscapeIsThePopoversOwnRuleRatherThanASecondCopyOfIt()
    {
        var state = Menu(DropdownItem.Text("One"));
        var closedRaised = 0;
        state.Popover.Closed += () => closedRaised++;

        state.HandleKeyDown(InputKey.Escape).ShouldBeTrue();

        state.IsOpen.ShouldBeFalse();
        closedRaised.ShouldBe(1, "closing runs the popover's transition, so a consumer observing it sees this");
    }

    // ---- the declaration -------------------------------------------------------------

    [Fact]
    public void TheBuilderHandsTheMenusOwnStateToThePopover()
    {
        var state = Menu(DropdownItem.Text("One"));

        var node = Layout.Builder.Dropdown(Anchor, state);

        node.Popover.ShouldBeSameAs(state.Popover,
            "the backdrop, the Escape claim and IsOpen must be the same object or they can disagree");
    }

    [Fact]
    public void AClosedMenuPaintsNothing()
    {
        var (widget, _) = Fixture();
        var state = Menu(DropdownItem.Text("One"));
        state.Close();

        widget.Render(Layout.Builder.Dropdown(Anchor, state), new RectF32(0, 0, 200, 200));

        widget.GetRegisteredRegions().ShouldBeEmpty();
    }

    [Fact]
    public void AnOpenMenuRegistersOneRowPerEntryAndABackdrop()
    {
        var (widget, _) = Fixture();
        var state = Menu(DropdownItem.Text("One"), DropdownItem.Text("Two"), DropdownItem.Text("Three"));

        widget.Render(Layout.Builder.Dropdown(Anchor, state), new RectF32(0, 0, 200, 200));

        Rows(widget).Length.ShouldBe(3);
        Backdrop(widget).ShouldNotBeNull();
    }

    [Fact]
    public void ClickingARowSelectsThatEntryAndCloses()
    {
        var (widget, _) = Fixture();
        DropdownItem<string>? chosen = null;
        var state = new DropdownMenuState<string>();
        state.Open(Anchor.Position.X, Anchor.Position.Y, Anchor.Size.X,
            [DropdownItem.Text("One"), DropdownItem.Text("Two")],
            onSelect: item => chosen = item);

        widget.Render(Layout.Builder.Dropdown(Anchor, state), new RectF32(0, 0, 200, 200));
        Rows(widget)[1].OnClick!(default);

        chosen!.Value.ShouldBe("Two", "the entry clicked IS the value, with no index mapping");
        state.IsOpen.ShouldBeFalse();
    }

    /// <summary>
    /// The one that is silent when it breaks. <c>.Disabled()</c> STRIPS a handler; it does not create a
    /// region. A disabled row declared without a hit registers nothing, so its press reaches the backdrop
    /// underneath and dismisses the menu -- the click appears to do nothing, which is the dead-end the
    /// disabled state exists to remove.
    /// </summary>
    [Fact]
    public void ADisabledRowSwallowsItsPressInsteadOfFallingThroughToTheBackdrop()
    {
        var (widget, _) = Fixture();
        var state = Menu(
            DropdownItem.Text("One"),
            DropdownItem<string>.Disabled("Two", "two", "No camera is connected"));

        widget.Render(Layout.Builder.Dropdown(Anchor, state), new RectF32(0, 0, 200, 200));

        var disabled = Rows(widget)[1];
        disabled.IsDisabled.ShouldBeTrue();
        disabled.OnClick.ShouldBeNull();
        disabled.Cursor.ShouldBe(CursorKind.NotAllowed);

        // The region exists, so the press stops here -- it must not reach the backdrop behind it, which
        // would dismiss the menu and make a refused row behave exactly like a working one.
        widget.HitTest(disabled.X + 1f, disabled.Y + 1f).ShouldBeOfType<HitResult.ListItemHit>();
        Routing.Press(widget, disabled.X + 1f, disabled.Y + 1f).ShouldBeTrue();
        state.IsOpen.ShouldBeTrue("a refused click must not dismiss the menu");
    }

    [Fact]
    public void TheBackdropClosesTheMenu()
    {
        var (widget, _) = Fixture();
        var state = Menu(DropdownItem.Text("One"));

        widget.Render(Layout.Builder.Dropdown(Anchor, state), new RectF32(0, 0, 200, 200));
        Backdrop(widget)!.Value.OnClick!(default);

        state.IsOpen.ShouldBeFalse();
    }

    [Fact]
    public void TheMenuTakesItsWidthFromTheAnchorItWasPlacedAgainst()
    {
        var (widget, _) = Fixture();
        var state = Menu(DropdownItem.Text("One"));

        widget.Render(Layout.Builder.Dropdown(Anchor, state), new RectF32(0, 0, 200, 200));

        Rows(widget)[0].Width.ShouldBe(Anchor.Size.X, 0.01f);
    }

    [Fact]
    public void AnEntryWiderThanItsButtonWidensTheMenuRatherThanBeingCut()
    {
        // A workflow menu under a narrow chooser: an entry as long as "Deep sky, colour camera" was cut to "Deep sky, colou..." with no
        // hover, because the list was fixed at the button's width. The menu is at least as wide as its button and as wide as its widest entry.
        var (widget, _) = Fixture();
        // The long entry is chosen to FIT the 200 px window (22 characters, about 154 px plus padding), so a menu that merely filled the
        // window could not pass: the width must be the widest entry's, the same a point anchor gives for the same labels.
        const string Long = "Deep sky, colour camer";
        var bounds = new RectF32(0, 0, 200, 200);
        var state = Menu(DropdownItem.Text("One"), DropdownItem.Text(Long));

        widget.Render(Layout.Builder.Dropdown(Anchor, state), bounds);

        var rows = Rows(widget);
        var widest = MenuWidth(bounds, new RectF32(Anchor.X, Anchor.Y, 0f, 0f), "One", Long);
        widest.ShouldBeGreaterThan(Anchor.Size.X);
        widest.ShouldBeLessThan(bounds.Width, "the entry fits the window, so nothing is capped");
        rows[0].Width.ShouldBe(widest, 0.01f, "as wide as its widest entry, not wider and not the button's width");
        rows[0].Width.ShouldBeGreaterThan(Anchor.Size.X);
        rows.ShouldAllBe(r => r.Width == rows[0].Width, "one width for every row");
        rows.ShouldAllBe(r => r.X + r.Width <= 200f, "the menu stays on screen");
    }

    [Fact]
    public void AnOverflowingMenuCarriesTheStatesScrollModel()
    {
        var state = Menu([.. Enumerable.Range(0, 40).Select(i => DropdownItem.Text($"Row {i}"))]);

        var node = Layout.Builder.Dropdown(Anchor, state, maxHeight: 50f);

        // The list node under the popover owns the scroll, and it is the state's own controller -- so a
        // wheel forwarded through HandleScrollInput and the painted bar move together.
        FindScroll(node).ShouldBeSameAs(state.Scroll);
    }

    private static ListScrollController? FindScroll(Layout.Node node) => node switch
    {
        _ when node.Scroll is { } s => s,
        Layout.Node.Anchored a => FindScroll(a.Child),
        Layout.Node.Overlay o => FindScroll(o.Top) ?? FindScroll(o.Base),
        _ => null,
    };

    // ---- the keyboard ----------------------------------------------------------------

    /// <summary>
    /// The popover is what painted, so it is what <see cref="InputRouter"/> asks -- a menu answering keys
    /// for itself never gets asked at all, and reaches them only through
    /// <see cref="PopoverState.ContentKeys"/>. The hand-rendered path did not hit this, because the host
    /// registered the menu as the window's claimant directly; the declared one would have opened a menu
    /// that could be dismissed but not navigated, with nothing to say so.
    /// </summary>
    [Fact]
    public void ADeclaredMenuIsStillNavigableFromTheKeyboard()
    {
        var (widget, _) = Fixture();
        var state = Menu(DropdownItem.Text("One"), DropdownItem.Text("Two"), DropdownItem.Text("Three"));

        widget.Render(Layout.Builder.Dropdown(Anchor, state), new RectF32(0, 0, 200, 200));
        widget.Ui.PaintedPopovers.ShouldBe([state.Popover]);

        Routing.Key(widget, InputKey.Down).ShouldBeTrue();
        state.HighlightIndex.ShouldBe(0);

        Routing.Key(widget, InputKey.Down).ShouldBeTrue();
        state.HighlightIndex.ShouldBe(1);

        Routing.Key(widget, InputKey.Up).ShouldBeTrue();
        state.HighlightIndex.ShouldBe(0);
    }

    [Fact]
    public void EnterThroughThePopoverChoosesTheHighlightedEntry()
    {
        var (widget, _) = Fixture();
        DropdownItem<string>? chosen = null;
        var state = new DropdownMenuState<string>();
        state.Open(Anchor.Position.X, Anchor.Position.Y, Anchor.Size.X,
            [DropdownItem.Text("One"), DropdownItem.Text("Two")],
            onSelect: item => chosen = item, highlightIndex: 1);

        widget.Render(Layout.Builder.Dropdown(Anchor, state), new RectF32(0, 0, 200, 200));
        Routing.Key(widget, InputKey.Enter).ShouldBeTrue();

        chosen!.Value.ShouldBe("Two");
        state.IsOpen.ShouldBeFalse();
    }

    [Fact]
    public void EscapeThroughThePopoverStillClosesIt()
    {
        var (widget, _) = Fixture();
        var state = Menu(DropdownItem.Text("One"));

        widget.Render(Layout.Builder.Dropdown(Anchor, state), new RectF32(0, 0, 200, 200));
        Routing.Key(widget, InputKey.Escape).ShouldBeTrue();

        state.IsOpen.ShouldBeFalse();
    }

    /// <summary>A popover whose content wants no keys is unchanged: it declines everything but Escape.</summary>
    [Fact]
    public void APopoverWithNoContentClaimantDeclinesEverythingButEscape()
    {
        var state = new PopoverState();
        state.Open();

        state.HandleKeyDown(InputKey.Down).ShouldBeFalse();
        state.HandleKeyDown(InputKey.Enter).ShouldBeFalse();
        state.HandleKeyDown(InputKey.Escape).ShouldBeTrue();
    }
}
