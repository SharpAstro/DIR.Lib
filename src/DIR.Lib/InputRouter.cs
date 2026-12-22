using System;
using System;
using System.Collections.Generic;

namespace DIR.Lib;

/// <summary>
/// A tooltip that is due to be shown: the text, and the rect it belongs to.
/// </summary>
/// <remarks>
/// The anchor is the region's own arranged rect rather than a placed tooltip box, because where a
/// tooltip goes is a question about the WINDOW (which edge it would run off, whether an overlay layer
/// exists to draw it on) and the router knows only the widget. A host places it against this rect; a
/// painter with an overlay layer can clamp it there.
/// </remarks>
/// <param name="Text">What to show, from <see cref="Layout.Node.Tooltip"/> or, on a disabled node,
/// <see cref="Layout.Node.DisabledReason"/>.</param>
/// <param name="Anchor">The rect the pointer is resting on.</param>
public readonly record struct TooltipRequest(string Text, RectF32 Anchor)
{
    /// <summary>
    /// Which side of <see cref="Anchor"/> the tooltip opens on: the region's
    /// <see cref="ClickableRegion.TooltipSide"/>, and below it where the region names none.
    /// <see cref="Layout.Builder.Tooltip(TooltipRequest, Layout.TooltipStyle)"/> places it there.
    /// </summary>
    public Layout.DockSide Side { get; init; } = Layout.DockSide.Bottom;
}

/// <summary>
/// The dispatcher every host was writing: it takes an <see cref="InputEvent"/> and hands it to the
/// regions, fields, shortcuts, captures and controllers the last paint declared, in ONE fixed order.
/// </summary>
/// <remarks>
/// <para>
/// <b>What this replaces is not missing code, it is three copies of the same code that disagree.</b> The
/// library could already place a caret under a pointer, select the word under a second click, cycle Tab
/// in paint order, walk a list with the arrows and close a popover on Escape. None of it ran unless a
/// host wrote the routing that reached it, so every surface wrote its own: one carried
/// <c>if (key == F3) return false;</c> with a comment calling F3 global, beside a hand-written
/// Ctrl+letter map that was not guarded at all, beside a bare <c>F</c> that meant a filter cycle on one
/// panel and a typed letter on another. The routing is the same on every surface. It is the platform
/// binding that is not, and that stays with the host.
/// </para>
/// <para>
/// <b>The KeyDown order is the whole point.</b> A shortcut reaches its node ahead of a focused field only
/// when <see cref="KeyChord.BeatsFocusedField"/> says it may, which is Ctrl, Alt or a function key. Both
/// directions are behaviour someone will notice: get it wrong one way and Ctrl+F cannot reach the search
/// box while another field has the keyboard, get it wrong the other and a bare letter typed into a field
/// fires the application binding for that letter instead of appearing in the box.
/// </para>
/// <para>
/// <b>Everything is resolved against what the last paint REGISTERED</b>, which is what makes a binding on
/// a panel that is not on screen inert with nobody saying so. That is the rule
/// <see cref="TextInputFocus.BlurIfUnpainted"/> and the keyboard claimant already follow, applied to
/// shortcuts, tooltips, scroll targets and presses as well.
/// </para>
/// <para>
/// Hosts keep four things: the <see cref="TextInputFocus.FocusChanged"/> binding to the platform's
/// text-input lifecycle, the clipboard delegates, a call to <see cref="AfterPaint"/> once the frame is
/// drawn, and <see cref="Unhandled"/> for the routing that is genuinely theirs (an active tab, a viewer
/// with its own gesture model).
/// </para>
/// <para>
/// Render-thread only, like the region and layout reads it is built on.
/// </para>
/// </remarks>
/// <param name="ui">The window's shared settings: who has the keyboard, who claimed it, and which rect
/// owns the pointer.</param>
/// <param name="tracker">Tracks a field's async <see cref="TextInputState.OnCommit"/>, so a failing
/// commit is reported rather than swallowed by an unobserved task.</param>
/// <param name="requestRedraw">Marks the surface dirty. Called when something the frame shows changed,
/// and not otherwise; a pointer move over inert chrome asks for nothing.</param>
public sealed class InputRouter(WindowUiSettings ui, BackgroundTaskTracker tracker, Action requestRedraw)
{
    // Scratch buffers, reused across events rather than allocated per pointer move. Render-thread only,
    // and never held across a call: each is filled from one widget, walked, and abandoned.
    private readonly List<ClickableRegion> _regions = [];
    // A second region buffer for the walk BENEATH a popover's backdrop, which crosses into lower widgets
    // while _regions still holds the widget the backdrop was found in.
    private readonly List<ClickableRegion> _beneath = [];
    private readonly List<Layout.ArrangedNode<float>> _nodes = [];
    private readonly List<TextInputState> _fields = [];

    // Fields whose FocusOnOpen request has been honoured while they have stayed painted. Reference
    // identity, TextInputState being a plain class, which is the identity a field actually has.
    private readonly HashSet<TextInputState> _honouredFocusOnOpen = [];

    // The press a text selection took over a region with a click of its own beneath the plain text (a list row under its
    // tooltip-only cells): a release with nothing selected, a click with no drag, is that region's click. Without it a click
    // on a row's text, or the blank part of a cell, started an empty selection and the row never heard of it (pilot, 2026-11-09:
    // "clicks don't always register; arrow up/down do").
    private (IPixelWidget Widget, ClickableRegion Region, PointerPress Press)? _clickUnderSelection;

    private DragCapture? _capture;
    private MouseButton _captureButton;
    private InputModifier _captureModifiers;

    // The cursor of the region whose press armed the capture: a drag keeps the cursor it began with wherever the
    // pointer travels, which no region under the pointer can state (see CursorAt).
    private CursorKind? _captureCursor;

    // The button of a capture Escape cancelled: its release, when it comes, ends nothing and reaches no selection,
    // click or Unhandled. Moves after the cancel route as with no capture (hover and tooltips resume), so need no code.
    private MouseButton? _cancelledButton;

    private (float X, float Y)? _pointer;
    private TooltipRequest? _tooltip;
    private DateTimeOffset _tooltipSince;
    private bool _tooltipAnnounced;

    /// <summary>
    /// The widgets of the frame, in PAINT order (back to front). The router walks it top-most first for
    /// anything the pointer resolves, and front to back for anything that follows reading order (Tab
    /// cycling, and which field a focus-on-open request belongs to).
    /// </summary>
    /// <remarks>
    /// A callback rather than a list because composition changes per frame, and a host that handed over a
    /// list would have to remember to hand over a new one. Empty by default, which routes everything to
    /// <see cref="Unhandled"/>: a router nobody has given widgets to is inert rather than wrong.
    /// <para>
    /// A <see cref="CompositeWidget{TSurface}"/> is listed ALONE, not beside the widgets it composes. It
    /// aggregates its children's regions, nodes, fields and cursor itself, so listing both would offer
    /// every child's field to Tab twice and break the cycle.
    /// </para>
    /// </remarks>
    public Func<IReadOnlyList<IPixelWidget>> Widgets { get; set; } = static () => [];

    /// <summary>
    /// The host's own routing, offered every event the declarations did not answer. Returns true when the
    /// host consumed it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This is where an active tab's <c>HandleInput</c> lives, and a widget's own
    /// <see cref="PixelWidgetBase{TSurface}.HandleListKey"/> with it. It is LAST for every event, so a
    /// declaration always wins over a hand-written arm for the same key or the same rect. That ordering
    /// is what lets a host delete an arm the moment the tree declares the same thing, rather than having
    /// to prove the arm is unreachable first.
    /// </para>
    /// <para>
    /// The mouse's side buttons (<see cref="MouseButton.Back"/>, <see cref="MouseButton.Forward"/>) are the
    /// exception to "the declarations answer first": their press and release never reach a region, a field
    /// or a drag, and arrive here as the app's cue to navigate.
    /// </para>
    /// </remarks>
    public Func<InputEvent, bool>? Unhandled { get; set; }

    /// <summary>Platform paste, handed to the focused field's Ctrl+V. Null where there is no clipboard.</summary>
    public Func<string?>? GetClipboardText { get; set; }

    /// <summary>Platform copy, handed to the focused field's Ctrl+C and Ctrl+X. Null where there is no
    /// clipboard.</summary>
    public Action<string>? SetClipboardText { get; set; }

    /// <summary>
    /// Opens the host's own Copy menu for a right press over selected text, given the press and the selected text. Null
    /// (the default) leaves such a press routed as before. Only asked where no region under the point offers a menu.
    /// </summary>
    public Action<PointerPress, string>? OpenSelectionMenu { get; set; }

    /// <summary>
    /// The search whose field is currently active, enabling Up/Down over its results
    /// (<see cref="TextInputInteraction.KeyContext.ActiveSearch"/>). Null when the focused field is not a
    /// search box.
    /// </summary>
    /// <remarks>
    /// A callback the host answers, because a <see cref="SearchInteraction"/> is not discoverable from the
    /// field it owns: the field holds the four callbacks the search wired into it and no reference back.
    /// Asked once per key press, not per frame.
    /// </remarks>
    public Func<SearchInteraction?>? ActiveSearch { get; set; }

    /// <summary>
    /// The clock the hover delay is measured on. <see cref="TimeProvider.System"/> unless a test says
    /// otherwise, a delay being the one thing here that cannot be driven by feeding it events.
    /// </summary>
    public TimeProvider Clock { get; set; } = TimeProvider.System;

    /// <summary>
    /// How long the pointer must rest on a region before its <see cref="Layout.Node.Tooltip"/> is due.
    /// </summary>
    /// <remarks>
    /// A delay at all is the half three hand-written tooltip painters were missing: a tooltip with none
    /// appears under the pointer on the way past, which is why a reader learns to move the pointer around
    /// them rather than over them.
    /// </remarks>
    public TimeSpan TooltipDelay { get; set; } = TimeSpan.FromMilliseconds(500);

    /// <summary>
    /// Raised for a press on a <see cref="HitResult.LinkHit"/>, with the target. A desktop host opens the
    /// OS browser; a DOM host renders a real anchor and never sees this.
    /// </summary>
    public event Action<string>? OpenUrl;

    /// <summary>
    /// Raised when a declared <see cref="Layout.Node.Shortcut"/> fired, with the chord and the node it
    /// reached. For telemetry, and for a test that needs to see WHICH node answered rather than only that
    /// something did.
    /// </summary>
    public event Action<KeyChord, Layout.Node>? ShortcutFired;

    /// <summary>
    /// The tooltip that is due, or null. Null until the pointer has rested on a region carrying one for
    /// <see cref="TooltipDelay"/>, and null again the moment it moves to a region carrying a different one
    /// (or none).
    /// </summary>
    public TooltipRequest? Tooltip
        => _tooltip is { } due && Clock.GetUtcNow() - _tooltipSince >= TooltipDelay ? due : null;

    /// <summary>
    /// A tooltip has become due and no frame has been painted since: the host should paint one.
    /// </summary>
    /// <remarks>
    /// The delay running out changes what the frame shows while nothing happens -- the pointer is resting,
    /// which is the point -- so a host that paints only when something asks would never show it. A host
    /// with a "does this window need a frame" check ORs this into it, the way it does a blinking caret.
    /// It goes false at the next <see cref="AfterPaint"/>, by which time that frame has drawn
    /// <see cref="Tooltip"/>.
    /// </remarks>
    public bool TooltipNeedsFrame => !_tooltipAnnounced && Tooltip is not null;

    /// <summary>
    /// Routes one event. Returns true when it was consumed, so a host loop can stop.
    /// </summary>
    public bool Handle(InputEvent evt) => evt switch
    {
        InputEvent.MouseDown down => HandleMouseDown(down),
        InputEvent.MouseMove move => HandleMouseMove(move),
        InputEvent.MouseUp up => HandleMouseUp(up),
        InputEvent.Scroll scroll => HandleScroll(scroll),
        InputEvent.KeyDown key => HandleKeyDown(key),
        InputEvent.TextInput text => HandleTextInput(text),
        InputEvent.PointerLeft left => HandlePointerLeft(left),
        _ => Unhandled?.Invoke(evt) ?? false,
    };

    /// <summary>
    /// The pointer left the window: forget it. A drag capture in flight is left alone, because the platform
    /// keeps delivering moves and the release while a button is held. Otherwise the router's pointer and every
    /// widget's go, a lit node goes out and a pending or shown tooltip is dropped, with one redraw if any of
    /// those was showing. The host's own routing (a palette's idle fade) hears it through <see cref="Unhandled"/>.
    /// </summary>
    private bool HandlePointerLeft(InputEvent.PointerLeft left)
    {
        if (_capture is null)
        {
            var changed = _tooltip is not null
                || (_pointer is { } at && ResolveHoverNode(at.X, at.Y) is not null);

            _pointer = null;
            var widgets = Widgets();
            for (var i = 0; i < widgets.Count; i++)
            {
                widgets[i].Pointer = null;
            }

            if (_tooltip is not null)
            {
                SetTooltip(null);
            }

            if (changed)
            {
                requestRedraw();
            }
        }

        return Unhandled?.Invoke(left) ?? false;
    }

    /// <summary>
    /// Call once the whole frame is painted, before the next event is routed.
    /// </summary>
    /// <remarks>
    /// Three rules live here because all three need the same fact, and it is a fact only a finished frame
    /// has: what was actually on screen. A focused field that is no longer painted loses the keyboard
    /// (<see cref="TextInputFocus.BlurIfUnpainted"/>); a field that asked for the keyboard as it appeared
    /// gets it, once; and a tooltip whose region has gone expires. Once per finished frame: a second call with no paint
    /// between leaves the carried surfaces alone. Called before the paint, or with one
    /// surface's widgets when the frame draws several, each of them does the opposite of what it is for.
    /// </remarks>
    public void AfterPaint()
    {
        var widgets = Widgets();

        _fields.Clear();
        for (var i = 0; i < widgets.Count; i++)
        {
            widgets[i].CollectRegisteredTextInputs(_fields);
        }

        if (ui.Focus.BlurIfUnpainted(_fields))
        {
            requestRedraw();
        }

        ApplyFocusOnOpen(widgets);
        ExpireTooltip();

        // A popover opened, moved or closed during the paint, so what was painted before it was confined to the
        // claim it no longer makes (WindowUiSettings.PointerClaim): the next frame carries the new one. Asked of every
        // widget's settings, since a toast in a widget of its own is its own settings' surface.
        // A listed widget that did not paint this cycle is skipped: it is not on screen, and its settings (whose cycle
        // only turns over when one of its widgets begins) still hold the last surfaces it painted, which would ask for
        // redraws for ever and keep a row beneath them dark. "Painted" is decided per settings object, by whether any
        // widget noted a frame on it since the last call, so a wrapper that forwards Ui counts as its inner widget does.
        _painted.Clear();
        var anyPainted = false;
        for (var i = 0; i < widgets.Count; i++)
        {
            var count = widgets[i].Ui.FrameBeginCount;
            var painted = !_seenBegins.TryGetValue(widgets[i].Ui, out var seen) || seen != count;
            _painted.Add(painted);
            anyPainted |= painted;
        }

        for (var i = 0; i < widgets.Count; i++)
        {
            _seenBegins[widgets[i].Ui] = widgets[i].Ui.FrameBeginCount;
        }

        // Forget settings no longer listed, so a host that swaps widgets does not grow this for the router's lifetime,
        // and a settings object listed again later counts as new (painted) rather than as one that did not paint.
        _stale.Clear();
        foreach (var key in _seenBegins.Keys)
        {
            var listed = false;
            for (var i = 0; i < widgets.Count && !listed; i++)
            {
                listed = ReferenceEquals(widgets[i].Ui, key);
            }

            if (!listed)
            {
                _stale.Add(key);
            }
        }

        foreach (var key in _stale)
        {
            _seenBegins.Remove(key);
        }

        // A focus move (or a list that appeared or went) changes which list holds the keyboard without a press. The lists
        // are walked again only when the painted set may have changed: some widget painted, or the widget list changed.
        // A frame that painted nothing (an idle AfterPaint) reuses the last walk, which a press also refreshes.
        if (anyPainted || _stale.Count > 0 || widgets.Count != _listsWalkedFor)
        {
            CollectDeclaredLists(widgets);
            _listsWalkedFor = widgets.Count;
        }

        if (PublishKeyboardList(widgets))
        {
            requestRedraw();
        }

        var settled = ui.PointerClaimSettled;
        for (var i = 0; i < widgets.Count && settled; i++)
        {
            settled = !_painted[i] || widgets[i].Ui.PointerClaimSettled;
        }

        if (!settled | (anyPainted && CarrySurfacesAcrossSettings(widgets)))
        {
            requestRedraw();
        }
    }

    private readonly List<WindowUiSettings.PaintedSurface> _crossSurfaces = [];
    private readonly List<bool> _painted = [];
    private readonly List<WindowUiSettings> _stale = [];
    private readonly Dictionary<WindowUiSettings, int> _seenBegins = new(ReferenceEqualityComparer.Instance);

    /// <summary>
    /// Lays the surfaces each widget painted over the widgets painted before it that do NOT share its settings, so the
    /// painter's hover rule (<see cref="WindowUiSettings.IsCoveredBySurface"/>) holds across them as it does within one
    /// settings object (<see cref="Layout.Node.IsSurface"/>). Returns whether any widget's carried set changed.
    /// </summary>
    /// <remarks>
    /// The list is the one thing that knows the paint order of every widget in the window, so this is the router's: a host
    /// that paints its toasts in a widget of its own, with settings of its own, needs to share nothing for a row under a
    /// toast to stay dark. Each surface reaches the earlier widget's settings with that widget's END as its order (the order
    /// at which the next widget sharing those settings began), so a widget painted after the surface (a panel over the
    /// toasts) still lights. A widget that did not paint this cycle (<c>_painted</c>) contributes no surface: it is
    /// not on screen, and its settings still hold what it last painted. Only the surfaces the later widget itself painted go
    /// across, read off its own range of its settings' paint order, for the same reason.
    /// </remarks>
    private bool CarrySurfacesAcrossSettings(IReadOnlyList<IPixelWidget> widgets)
    {
        var changed = false;
        for (var a = 0; a < widgets.Count; a++)
        {
            var settings = widgets[a].Ui;
            if (FirstWith(widgets, settings) != a)
            {
                continue;   // these settings were handled at the first widget that uses them
            }

            _crossSurfaces.Clear();
            for (var w = a; w < widgets.Count; w++)
            {
                if (!_painted[w] || !ReferenceEquals(widgets[w].Ui, settings))
                {
                    continue;
                }

                var below = PaintRange(widgets, w).End;
                for (var k = w + 1; k < widgets.Count; k++)
                {
                    var other = widgets[k].Ui;
                    if (!_painted[k] || ReferenceEquals(other, settings))
                    {
                        continue;
                    }

                    var (start, end) = PaintRange(widgets, k);
                    foreach (var s in other.PaintedSurfaces)
                    {
                        if (s.Order >= start && s.Order < end)
                        {
                            _crossSurfaces.Add(new WindowUiSettings.PaintedSurface(s.Rect, below));
                        }
                    }
                }
            }

            changed |= settings.CarrySurfacesFromOtherSettings(_crossSurfaces);
        }

        return changed;

        static int FirstWith(IReadOnlyList<IPixelWidget> widgets, WindowUiSettings settings)
        {
            for (var i = 0; i < widgets.Count; i++)
            {
                if (ReferenceEquals(widgets[i].Ui, settings))
                {
                    return i;
                }
            }

            return -1;
        }
    }

    /// <summary>
    /// The paint orders of its settings that widget <paramref name="w"/> painted this cycle: from where it began to where
    /// the next widget of the list sharing its settings began, or to the end. A widget whose start is not known (one that
    /// noted its frame under another object, so it has no order of its own) is taken to start at 0 when nothing before
    /// it shares its settings, and to have painted nothing otherwise.
    /// </summary>
    private static (int Start, int End) PaintRange(IReadOnlyList<IPixelWidget> widgets, int w)
    {
        var settings = widgets[w].Ui;
        var end = int.MaxValue;
        for (var j = w + 1; j < widgets.Count; j++)
        {
            if (ReferenceEquals(widgets[j].Ui, settings) && settings.FrameStartOrder(widgets[j]) is { } next)
            {
                end = next;
                break;
            }
        }

        if (settings.FrameStartOrder(widgets[w]) is { } start)
        {
            return (start, end);
        }

        for (var j = 0; j < w; j++)
        {
            if (ReferenceEquals(widgets[j].Ui, settings))
            {
                return (0, 0);
            }
        }

        return (0, end);
    }

    /// <summary>
    /// What the pointer should look like at this point: the topmost region that states a cursor, across
    /// the widgets top-most first. Null where nothing under the pointer had a view, which is the host's
    /// own default rather than an arrow.
    /// </summary>
    public CursorKind? CursorAt(float x, float y)
    {
        // A drag in flight keeps the cursor of the region that armed it: a divider being dragged shows the resize
        // cursor over the picture it is being dragged across, and a text selection the I-beam past its field's
        // edge. A host used to keep a flag for this ("is the divider being dragged") beside its own cursor rule.
        if (_capture is not null && _captureCursor is { } held)
        {
            return held;
        }

        var widgets = Widgets();

        // A text selection drag in flight keeps the I-beam wherever the pointer goes, over a region that states a cursor too:
        // tested before the region loop, as _capture is, so the drag does not flicker to the cursor of whatever it crosses.
        for (var i = widgets.Count - 1; i >= 0; i--)
        {
            if (widgets[i] is ITextSelectionHost { SelectionEnabled: true, SelectionDragging: true })
            {
                return CursorKind.Text;
            }
        }

        for (var i = widgets.Count - 1; i >= 0; i--)
        {
            // Under a surface, only what was registered from the surface up has a say, and the surface's silence is
            // the host's default rather than the cursor of a row beneath it (Layout.Node.IsSurface). Read off the
            // regions, so a composite whose surface is one child's and whose row is another's agrees.
            if (SurfaceIndexAt(widgets, i, x, y) is var top and >= 0)
            {
                for (var j = _regions.Count - 1; j >= top; j--)
                {
                    if (_regions[j].Cursor is { } stated && Contains(_regions[j], x, y))
                    {
                        return stated;
                    }
                }

                return null;
            }

            if (widgets[i].HitTestCursor(x, y) is { } cursor)
            {
                return cursor;
            }
        }

        // At rest, selectable text, the space just beside it on its line or the leading just above or below it, where a press starts a selection: the I-beam, as over a
        // field. A region that states a cursor keeps it (HitTestCursor's topmost-wins contract), and nothing that acts on a press
        // may be under the point (the same test the press makes), so a button laid over text keeps its own cursor.
        for (var i = widgets.Count - 1; i >= 0; i--)
        {
            if (widgets[i] is ITextSelectionHost { SelectionEnabled: true } host
                && host.SelectionStartsAt(x, y) && SelectionInert(widgets, x, y))
            {
                return CursorKind.Text;
            }
        }

        return null;
    }

    // ---- pointer ----------------------------------------------------------------------------

    private static bool IsSideButton(MouseButton button)
        => button is MouseButton.Back or MouseButton.Forward;

    // ---- declared modal ---------------------------------------------------------------------

    // THE modal rule, in one place. While a Node.Overlay declared Modal is painted (ui.PaintedModal), what the
    // router can see is only what its Top painted: the widgets painted BEFORE the modal's widget contribute
    // nothing, and the modal's own widget contributes only what it registered after Top began (the claim's
    // RegionStart / NodeStart). Every region, node, shortcut, declared list, scroll target and drag the router
    // reaches comes through CollectRegions / CollectNodes, so none of them can see Base, and a press outside
    // Top's card (DispatchModalOutside) is consumed and runs the declared dismiss. A widget painted AFTER the
    // modal is above it and unaffected. The claim is matched by reference in Widgets(); a claim whose widget is
    // not in that list is ignored rather than blanking the window. A composite whose children paint onto their
    // own trackers is a single widget here, so its claim counts are those of the widget that painted Top.
    private int ModalIndex(IReadOnlyList<IPixelWidget> widgets)
    {
        if (ui.PaintedModal is not { } modal) return -1;
        for (var i = widgets.Count - 1; i >= 0; i--)
        {
            if (ReferenceEquals(widgets[i], modal.Widget)) return i;
        }

        return -1;
    }

    private bool ModalActive(IReadOnlyList<IPixelWidget> widgets) => ModalIndex(widgets) >= 0;

    private void CollectRegions(IReadOnlyList<IPixelWidget> widgets, int w, List<ClickableRegion> into)
    {
        var modal = ModalIndex(widgets);
        if (modal < 0)
        {
            widgets[w].CollectPaintedRegions(into);
            return;
        }

        if (w < modal) return;
        var before = into.Count;
        widgets[w].CollectPaintedRegions(into);
        if (w == modal)
        {
            var claim = ui.PaintedModal!;
            var count = into.Count - before;
            if (claim.RegionEnd < count) into.RemoveRange(before + claim.RegionEnd, count - claim.RegionEnd);
            into.RemoveRange(before, Math.Min(claim.RegionStart, into.Count - before));
        }
    }

    private void CollectNodes(IReadOnlyList<IPixelWidget> widgets, int w, List<Layout.ArrangedNode<float>> into)
    {
        var modal = ModalIndex(widgets);
        if (modal < 0)
        {
            widgets[w].CollectPaintedNodes(into);
            return;
        }

        if (w < modal) return;
        var before = into.Count;
        widgets[w].CollectPaintedNodes(into);
        if (w == modal)
        {
            var claim = ui.PaintedModal!;
            var count = into.Count - before;
            if (claim.NodeEnd < count) into.RemoveRange(before + claim.NodeEnd, count - claim.NodeEnd);
            into.RemoveRange(before, Math.Min(claim.NodeStart, into.Count - before));
        }
    }

    /// <summary>Whether a point is inside the painted modal's card.</summary>
    private bool WithinModalCard(float x, float y)
    {
        var card = ui.PaintedModal!.Card;
        return x >= card.X && x < card.X + card.Width && y >= card.Y && y < card.Y + card.Height;
    }

    /// <summary>
    /// Records (or clears) the held press on the router's settings and on every listed widget's own settings, as the
    /// pointer is pushed to each: a widget with unshared <see cref="WindowUiSettings"/> paints its pressed fill too.
    /// </summary>
    private void SetPressOrigin(IReadOnlyList<IPixelWidget> widgets, (float X, float Y)? origin)
    {
        ui.PressOrigin = origin;
        for (var i = 0; i < widgets.Count; i++)
        {
            widgets[i].Ui.PressOrigin = origin;
        }
    }

    /// <summary>A press nothing in Top took, while a modal is painted: consumed, and outside the card it closes the modal.</summary>
    private bool ConsumeModalPress(IReadOnlyList<IPixelWidget> widgets, float x, float y)
    {
        if (ModalIndex(widgets) < 0) return false;
        var modal = ui.PaintedModal!;
        if (!WithinModalCard(x, y))
        {
            modal.Dismiss?.Invoke();
        }

        BlurFocusedField();
        requestRedraw();
        return true;
    }

    private bool HandleMouseDown(InputEvent.MouseDown down)
    {
        _pointer = (down.X, down.Y);

        // A release the platform never delivered (let go outside the window) must not swallow this gesture's release.
        // Only a press of the SAME button clears it: another button pressed while the cancelled one is still held must not
        // let that button's release through to Unhandled.
        if (_cancelledButton == down.Button)
        {
            _cancelledButton = null;
        }

        // A side button means navigation, never a click: it activates no region, arms no drag and takes
        // the keyboard off no field. The app reads it through Unhandled and goes back or forward.
        if (IsSideButton(down.Button))
        {
            return Unhandled?.Invoke(down) ?? false;
        }

        var press = new PointerPress(down.X, down.Y, down.Button, down.Modifiers, down.ClickCount);
        var widgets = Widgets();
        NoteListPress(widgets, down.X, down.Y);

        // A new left press replaces whatever press was recorded (a release the window never saw).
        if (down.Button == MouseButton.Left)
        {
            SetPressOrigin(widgets, null);
        }

        if (!ModalActive(widgets) && SelectionPress(widgets, down, press))
        {
            return true;
        }

        for (var w = widgets.Count - 1; w >= 0; w--)
        {
            var widget = widgets[w];
            _regions.Clear();
            CollectRegions(widgets, w, _regions);

            for (var i = _regions.Count - 1; i >= 0; i--)
            {
                var region = _regions[i];
                if (!Contains(region, down.X, down.Y))
                {
                    continue;
                }

                // A press on plain chrome painted over a region of the same widget (a cell's tooltip-only region over its clickable
                // row) is that region's: the first region beneath that is not plain chrome takes it, a disabled one included, which
                // swallows it as a disabled region does (#205). Only within this widget: a widget below is covered, as before.
                if (IsInertChrome(region) && FirstBeneath(i, down.X, down.Y) is { } beneath)
                {
                    region = beneath;
                }

                // A right press over a part with no menu of its own (a twirl caret, a cell button) belongs to
                // the row's menu beneath it: the reader right-clicked the row. See Node.OnContextMenu.
                // Not from a surface itself: nothing beneath one hears the press (Layout.Node.IsSurface).
                if (down.Button == MouseButton.Right && region.OnContextMenu is null && region.Dismisses is null
                    && !region.IsSurface && ContextMenuBeneath(i, down.X, down.Y) is { } owning)
                {
                    region = owning;
                }

                // Record the held press for Node.PressedBackground. Not when a surface or a popover backdrop took
                // it, and under a declared modal only inside its card: a press such a layer took lights nothing beneath.
                if (down.Button == MouseButton.Left && !region.IsSurface && region.Dismisses is null
                    && (!ModalActive(widgets) || WithinModalCard(down.X, down.Y)))
                {
                    SetPressOrigin(widgets, (down.X, down.Y));
                    requestRedraw();
                }

                // A container that declared OnPressWithin (a floating window) hears the press first, then the topmost
                // region acts as ever.
                var preActed = NotePressWithin(i, press);

                bool acted;
                var hadKeyboard = ui.Focus.Current;

                // A popover's backdrop yields to a TRIGGER beneath it. The backdrop consumes every press
                // outside the content, which is right for the page behind a menu and wrong for the bar the
                // menu hangs from: pressing the next title would only close this one, and the reader
                // pressed twice. So the popover closes AND the trigger is dispatched -- except the
                // dismissed popover's own trigger, which is told not to toggle it straight back open, and
                // that is what makes the lit button's press mean "close". Only the region the press would
                // have hit had the backdrop not been there counts: a trigger under some other card is
                // covered, not reachable. And not inside the popover's own content rect, where a press on
                // the card's padding is a press on the card, whatever the bar holds underneath it.
                if (region.Dismisses is { } dismissed
                    && !WithinPointerOwner(down.X, down.Y)
                    && TryFindTriggerBeneath(widgets, w, i, down.X, down.Y, out var owner, out var trigger))
                {
                    acted = DispatchPress(widget, region, press);
                    acted |= DispatchPress(owner, trigger, press, dismissedByBackdrop: dismissed);
                }
                else
                {
                    acted = DispatchPress(widget, region, press);
                }

                // A press somewhere other than a field takes the keyboard off whichever field had it,
                // and does so AFTER the dispatch so a handler reading the field still reads what the
                // reader saw. A disabled region reaches here with nothing dispatched, which is right:
                // the press was swallowed, and a swallowed press is still a press somewhere else.
                //
                // Unless the press GAVE the keyboard to a field -- a button whose handler opens an editor
                // on a value -- in which case that was the press's whole meaning, and taking it straight
                // back would leave a field painted as focused that swallows nothing. Told apart by whether
                // the focus the dispatch left behind is the one it found.
                if (region.Result is not (HitResult.TextInputHit or HitResult.TextEditorHit)
                    && ReferenceEquals(ui.Focus.Current, hadKeyboard))
                {
                    acted |= BlurFocusedField();
                }

                if (acted || preActed)
                {
                    requestRedraw();
                }

                return true;
            }
        }

        if (ConsumeModalPress(widgets, down.X, down.Y))
        {
            return true;
        }

        // Nothing under the pointer. The press is still a press somewhere other than a field.
        if (BlurFocusedField())
        {
            requestRedraw();
        }

        return Unhandled?.Invoke(down) ?? false;
    }

    /// <summary>
    /// Runs <see cref="ClickableRegion.OnPressWithin"/> of the topmost region at or below <paramref name="top"/> in
    /// the widget whose regions are in <c>_regions</c> that contains the press, for a left press. A popover backdrop
    /// ends the search. Returns whether one ran.
    /// </summary>
    private bool NotePressWithin(int top, in PointerPress press)
    {
        if (press.Button != MouseButton.Left) return false;
        for (var j = top; j >= 0; j--)
        {
            var r = _regions[j];
            if (!Contains(r, press.X, press.Y)) continue;
            if (r.Dismisses is not null) return false;
            if (r.OnPressWithin is { } within)
            {
                within(press);
                return true;
            }

            // A window beneath a toast is not raised by a press on the toast (Layout.Node.IsSurface).
            if (r.IsSurface) return false;
        }
        return false;
    }

    /// <summary>
    /// The region a press would have hit had the backdrop at <paramref name="above"/> in widget
    /// <paramref name="w"/> not been there -- and whether it is a trigger. Only the FIRST region beneath
    /// counts: a trigger covered by some other card is not what the reader pressed.
    /// </summary>
    private bool TryFindTriggerBeneath(IReadOnlyList<IPixelWidget> widgets, int w, int above, float x, float y,
        out IPixelWidget owner, out ClickableRegion trigger)
    {
        // The rest of the backdrop's own widget, below it.
        for (var i = above - 1; i >= 0; i--)
        {
            if (Contains(_regions[i], x, y))
            {
                owner = widgets[w];
                trigger = _regions[i];
                return trigger.Opens is not null && !trigger.IsDisabled;
            }
        }

        for (var v = w - 1; v >= 0; v--)
        {
            _beneath.Clear();
            CollectRegions(widgets, v, _beneath);
            for (var i = _beneath.Count - 1; i >= 0; i--)
            {
                if (Contains(_beneath[i], x, y))
                {
                    owner = widgets[v];
                    trigger = _beneath[i];
                    return trigger.Opens is not null && !trigger.IsDisabled;
                }
            }
        }

        owner = widgets[w];
        trigger = default;
        return false;
    }

    /// <summary>
    /// The nearest region below <paramref name="above"/> in the same widget that contains the point and
    /// declares a context menu -- or null. A backdrop ends the search: what lies under a popover's scrim is
    /// covered, and a right press there is a press on the scrim.
    /// </summary>
    private ClickableRegion? ContextMenuBeneath(int above, float x, float y)
    {
        for (var i = above - 1; i >= 0; i--)
        {
            var r = _regions[i];
            if (!Contains(r, x, y)) continue;
            if (r.Dismisses is not null) return null;
            if (r.OnContextMenu is not null) return r;
            if (r.IsSurface) return null;    // nothing beneath a surface hears the press
        }
        return null;
    }

    private bool WithinPointerOwner(float x, float y)
        => ui.PointerOwner is { } owner
           && x >= owner.X && x < owner.X + owner.Width && y >= owner.Y && y < owner.Y + owner.Height;

    /// <summary>
    /// One press onto one region, in the order a region can answer it. Returns whether anything acted,
    /// which is what decides a redraw; the press is consumed either way, the topmost region under the
    /// pointer being the one that owns it.
    /// </summary>
    /// <param name="dismissedByBackdrop">The popover a backdrop above this region has just closed for this
    /// same press, so a trigger of THAT popover must not toggle it back open. Null for an ordinary press.</param>
    private bool DispatchPress(IPixelWidget widget, in ClickableRegion region, in PointerPress press,
        PopoverState? dismissedByBackdrop = null)
    {
        // A right press on a node with a context menu means the menu, and only the menu: not the click, not
        // the drag, not the popover it may also trigger. A node without one keeps the old behaviour, in which
        // the button was never looked at.
        if (press.Button == MouseButton.Right && region.OnContextMenu is { } contextMenu)
        {
            contextMenu(press);
            return true;
        }

        if (region.Result is HitResult.TextInputHit field)
        {
            BeginFieldPress(widget, field, press);
            return true;
        }

        if (region.Result is HitResult.TextEditorHit editor)
        {
            BeginEditorPress(editor, press);
            return true;
        }

        var acted = false;

        // A link is a DECLARATION on the node (see HitResult.LinkHit), so it composes with a handler
        // rather than replacing one: a node carrying both a target and an OnClick means both, and a
        // router that stopped here would drop whichever half the consumer cared about with no error.
        if (region.Result is HitResult.LinkHit link && OpenUrl is { } open)
        {
            open(link.Url);
            acted = true;
        }

        if (region.OnPress is { } onPress)
        {
            if (onPress(press) is { } capture)
            {
                _capture = capture;
                _captureButton = press.Button;
                _captureModifiers = press.Modifiers;
                _captureCursor = region.Cursor;
                return true;
            }

            // Declining is the documented way to say "not this press", so it falls through to the click
            // exactly as a node carrying only a click would.
        }

        // The second press of a double-click runs the double-click INSTEAD of the click: the first press
        // already clicked, and a click that toggles would otherwise be undone by the gesture meant to open.
        if (press.Clicks >= 2 && region.OnDoubleClick is { } doubleClick)
        {
            doubleClick(press.Modifiers);
            acted = true;
        }
        else if (region.OnClick is { } click)
        {
            click(press.Modifiers);
            acted = true;
        }

        // A trigger toggles its popover after its own handlers have run, so a handler that reads the
        // popover still reads what the reader saw. A press that CLAIMED a drag never gets here: the
        // gesture is that press's meaning, and a menu that opened under a drag would be a surprise.
        if (region.Opens is { } opens && !ReferenceEquals(opens, dismissedByBackdrop))
        {
            opens.Toggle();
            acted = true;
        }

        return acted;
    }

    /// <summary>
    /// A press over a field: focus it, place the caret through the widget that PAINTED the text, and take
    /// the gesture, so dragging out of the press extends the selection.
    /// </summary>
    /// <remarks>
    /// The move and the release are placed with a click count of 1 and <c>extend</c> true whatever the
    /// press was. A drag that began as a double click is still a drag; re-running the word selection on
    /// every move would re-select the word under the pointer instead of extending from the anchor.
    /// </remarks>
    private void BeginFieldPress(IPixelWidget widget, HitResult.TextInputHit hit, in PointerPress press)
    {
        var ctx = new TextInputInteraction.PointerContext(ui.Focus, requestRedraw);
        var extend = (press.Modifiers & InputModifier.Shift) != 0;

        TextInputInteraction.HandlePointer(
            hit.Input, widget.CaretIndexAt(hit, press.X), press.Clicks, extend, ctx);

        void Extend(PointerMove at)
            => TextInputInteraction.HandlePointer(hit.Input, widget.CaretIndexAt(hit, at.X), 1, true, ctx);

        _capture = new DragCapture(Extend, Extend);
        _captureButton = press.Button;
        _captureModifiers = press.Modifiers;
        _captureCursor = CursorKind.Text;
    }

    /// <summary>
    /// A press over a multi-line editor: <see cref="BeginFieldPress"/> with a y. The point is resolved through the
    /// editor's own wrapped layout and scroll (<see cref="HitResult.TextEditorHit.CaretIndexAt"/>), so a click on a
    /// wrapped line lands on the character under it, and a drag that leaves the box above or below extends to its
    /// first or last line, as the layout's point resolution does.
    /// </summary>
    private void BeginEditorPress(HitResult.TextEditorHit hit, in PointerPress press)
    {
        var ctx = new TextInputInteraction.PointerContext(ui.Focus, requestRedraw);
        var extend = (press.Modifiers & InputModifier.Shift) != 0;

        TextInputInteraction.HandlePointer(hit.Input, hit.CaretIndexAt(press.X, press.Y), press.Clicks, extend, ctx);

        void Extend(PointerMove at)
            => TextInputInteraction.HandlePointer(hit.Input, hit.CaretIndexAt(at.X, at.Y), 1, true, ctx);

        _capture = new DragCapture(Extend, Extend);
        _captureButton = press.Button;
        _captureModifiers = press.Modifiers;
        _captureCursor = CursorKind.Text;
    }

    private bool HandleMouseMove(InputEvent.MouseMove move)
    {
        var from = _pointer;
        _pointer = (move.X, move.Y);

        // A gesture in flight owns every move until the button comes up, and it is told the button and
        // the modifiers the PRESS carried: a reader who lets go of Shift mid-drag has not changed what
        // the drag is, and a move event carries no modifiers to ask anyway.
        if (_capture is { } capture)
        {
            capture.Move(new PointerMove(move.X, move.Y, _captureButton, _captureModifiers));
            requestRedraw();
            return true;
        }

        var widgets = Widgets();
        for (var i = 0; i < widgets.Count; i++)
        {
            widgets[i].Pointer = _pointer;
        }

        if (SelectionInput(widgets, move))
        {
            requestRedraw();
            return true;
        }

        // Motion is not a reason to draw a frame by itself. It is a reason when it changed something the
        // frame shows, which is a lit background or a tooltip, and those are the two the router can see.
        if (NoteHover(from, move.X, move.Y))
        {
            requestRedraw();
        }

        return Unhandled?.Invoke(move) ?? false;
    }

    private bool HandleMouseUp(InputEvent.MouseUp up)
    {
        _pointer = (up.X, up.Y);

        // The held press ends with the release, whatever else the release does; the pressed fill goes with it.
        if (up.Button == MouseButton.Left && ui.PressOrigin is not null)
        {
            SetPressOrigin(Widgets(), null);
            requestRedraw();
        }

        // The release of a side button belongs to the app, like its press, and is not the end of a drag
        // another button began: a gesture only ends when its own button comes up.
        if (IsSideButton(up.Button))
        {
            return Unhandled?.Invoke(up) ?? false;
        }

        // The release of a drag Escape cancelled is spent with it.
        if (_capture is null && _cancelledButton == up.Button)
        {
            _cancelledButton = null;
            return true;
        }

        if (_capture is null && SelectionInput(Widgets(), up))
        {
            // A click with no drag selected nothing: it was a click on what lies beneath the text, run as that region's.
            if (_clickUnderSelection is { } pending && up.Button == MouseButton.Left && !AnySelection(Widgets()))
            {
                ReleaseClick(pending.Region, pending.Press);
            }

            _clickUnderSelection = null;
            requestRedraw();
            return true;
        }

        _clickUnderSelection = null;

        if (_capture is { } capture)
        {
            // Cleared BEFORE the release runs, so a handler that arms a fresh gesture from its own
            // release keeps it rather than having it wiped on the way out.
            _capture = null;
            capture.Release(new PointerMove(up.X, up.Y, _captureButton, _captureModifiers));
            requestRedraw();
            return true;
        }

        return Unhandled?.Invoke(up) ?? false;
    }

    // ---- text selection ---------------------------------------------------------------------

    // The region a click on plain chrome lands on: in the topmost widget with a region under the point, past the inert chrome painted
    // over it (a cell's tooltip region), the first other region there, when it clicks, opens or double-clicks. Null when that first
    // region does none of these or is disabled (a disabled region swallows the press, as it does at HandleMouseDown), and never a
    // region of a widget below: HandleMouseDown stops at the topmost widget too.
    private (IPixelWidget Widget, ClickableRegion Region)? ClickableBeneath(IReadOnlyList<IPixelWidget> widgets, float x, float y)
    {
        for (var w = widgets.Count - 1; w >= 0; w--)
        {
            _regions.Clear();
            CollectRegions(widgets, w, _regions);
            var any = false;
            for (var i = _regions.Count - 1; i >= 0; i--)
            {
                var r = _regions[i];
                if (!Contains(r, x, y))
                {
                    continue;
                }

                any = true;
                if (IsInertChrome(r))
                {
                    continue;
                }

                return !r.IsDisabled && r is { OnClick: not null } or { OnDoubleClick: not null } or { Opens: not null } ? (widgets[w], r) : null;
            }

            if (any)
            {
                return null;
            }
        }

        return null;
    }

    // The click half of a region, run at the release of a press the selection took: its click (its double-click on a second press)
    // and the popover it opens. Never its OnPress, a press handler that may arm a drag: run after the button is up, that drag would
    // have no button to end it.
    private void ReleaseClick(in ClickableRegion region, in PointerPress press)
    {
        if (press.Clicks >= 2 && region.OnDoubleClick is { } doubleClick)
        {
            doubleClick(press.Modifiers);
        }
        else
        {
            region.OnClick?.Invoke(press.Modifiers);
        }

        region.Opens?.Toggle();
    }

    private static bool AnySelection(IReadOnlyList<IPixelWidget> widgets)
    {
        for (var i = 0; i < widgets.Count; i++)
        {
            if (widgets[i] is ITextSelectionHost { SelectionEnabled: true, SelectedText: { Length: > 0 } })
            {
                return true;
            }
        }

        return false;
    }

    // Whether the topmost painted region under the point is plain chrome (or there is none) and no popover owns the pointer:
    // a press there is the selection's; on a button, link, field, scrollbar or menu it is the region's.
    private bool SelectionInert(IReadOnlyList<IPixelWidget> widgets, float x, float y)
    {
        if (WithinPointerOwner(x, y))
        {
            return false;
        }

        for (var w = widgets.Count - 1; w >= 0; w--)
        {
            _regions.Clear();
            CollectRegions(widgets, w, _regions);
            for (var i = _regions.Count - 1; i >= 0; i--)
            {
                var r = _regions[i];
                if (Contains(r, x, y))
                {
                    // Not IsInertChrome: this asks whether the press is the text selection's, so a disabled region (its handlers
                    // stripped) and one with only a click or a menu still let the selection take it, and a field that focuses on open does not.
                    // Nor a surface: a press on a toast's body is the toast's, never the start of a selection in the text beneath it.
                    return r is { Result: HitResult.ChromeHit }
                        and not ({ OnPress: not null } or { OnActivate: not null } or { OnDoubleClick: not null } or { Opens: not null }
                            or { Dismisses: not null } or { FocusOnOpen: true } or { IsSurface: true });
                }
            }
        }

        return true;
    }

    // Plain chrome: a region that only shows a tooltip or a cursor, with nothing to do on a press and not disabled. The one rule for
    // looking past chrome to the region beneath, at a press (FirstBeneath) and at a click under a selection (ClickableBeneath).
    // A surface is never plain chrome: the look past it ends there, so the press is the surface's (Layout.Node.IsSurface).
    private static bool IsInertChrome(in ClickableRegion r) =>
        r is { Result: HitResult.ChromeHit, IsDisabled: false, IsSurface: false, OnClick: null, OnPress: null, OnActivate: null, OnDoubleClick: null, Opens: null, Dismisses: null, OnContextMenu: null };

    // In the widget whose regions are in _regions, the first region under the point below index above that is not plain chrome; null
    // when there is none, and the press stays with the chrome (and does nothing), as it did.
    private ClickableRegion? FirstBeneath(int above, float x, float y)
    {
        for (var i = above - 1; i >= 0; i--)
        {
            var r = _regions[i];
            if (Contains(r, x, y) && !IsInertChrome(r))
            {
                return r;
            }
        }

        return null;
    }

    // Top-most first, so a menu beneath a surface does not count: nothing painted before a surface hears the right press.
    private bool AnyRegionOffersMenu(IReadOnlyList<IPixelWidget> widgets, float x, float y)
    {
        for (var w = widgets.Count - 1; w >= 0; w--)
        {
            _regions.Clear();
            CollectRegions(widgets, w, _regions);
            for (var i = _regions.Count - 1; i >= 0; i--)
            {
                if (!Contains(_regions[i], x, y))
                {
                    continue;
                }

                if (_regions[i].OnContextMenu is not null)
                {
                    return true;
                }

                if (_regions[i].IsSurface)
                {
                    return false;
                }
            }
        }

        return false;
    }

    // A press: the right button over selected text asks the host's menu hook; the left starts, or lets go of, a selection.
    private bool SelectionPress(IReadOnlyList<IPixelWidget> widgets, InputEvent.MouseDown down, in PointerPress press)
    {
        if (down.Button == MouseButton.Right)
        {
            if (OpenSelectionMenu is { } open && !AnyRegionOffersMenu(widgets, down.X, down.Y) && SelectionInert(widgets, down.X, down.Y))
            {
                for (var i = widgets.Count - 1; i >= 0; i--)
                {
                    if (widgets[i] is ITextSelectionHost { SelectionEnabled: true } host && host.SelectionContains(down.X, down.Y)
                        && host.SelectedText is { } text)
                    {
                        open(press, text);
                        requestRedraw();
                        return true;
                    }
                }
            }

            return false;
        }

        if (down.Button != MouseButton.Left)
        {
            return false;
        }

        var inert = SelectionInert(widgets, down.X, down.Y);
        var took = false;
        var changed = false;
        for (var i = widgets.Count - 1; i >= 0; i--)
        {
            if (widgets[i] is not ITextSelectionHost { SelectionEnabled: true } host)
            {
                continue;
            }

            var had = host.SelectedText is not null;
            // Only the topmost host that takes the press keeps it; the rest let go.
            if (!took && host.HandleSelectionInput(down, (_, _) => inert))
            {
                took = true;
            }
            else
            {
                host.ClearSelection();
            }

            changed |= had;
        }

        _clickUnderSelection = null;
        if (took)
        {
            if (inert && ClickableBeneath(widgets, down.X, down.Y) is { } beneath)
            {
                _clickUnderSelection = (beneath.Widget, beneath.Region, press);
            }

            BlurFocusedField();
            requestRedraw();
            return true;
        }

        if (changed)
        {
            requestRedraw();
        }

        return false;
    }

    // A move or a left release: followed by whichever host has a drag going.
    private static bool SelectionInput(IReadOnlyList<IPixelWidget> widgets, InputEvent evt)
    {
        var took = false;
        for (var i = widgets.Count - 1; i >= 0; i--)
        {
            if (widgets[i] is ITextSelectionHost { SelectionEnabled: true, SelectionDragging: true } host)
            {
                took |= host.HandleSelectionInput(evt, static (_, _) => false);
            }
        }

        return took;
    }

    private bool ScrollTargetIsTops(IReadOnlyList<IPixelWidget> widgets, int w, ListScrollController controller)
    {
        _regions.Clear();
        CollectRegions(widgets, w, _regions);
        foreach (var r in _regions)
        {
            if (ReferenceEquals(r.Scroll, controller)) return true;
        }

        return false;
    }

    // The innermost scroll target among the regions in _regions from index `from` up, under the point.
    private ListScrollController? ScrollTargetAbove(int from, float x, float y)
    {
        for (var j = _regions.Count - 1; j >= from; j--)
        {
            if (_regions[j].Scroll is { } scroll && Contains(_regions[j], x, y))
            {
                return scroll;
            }
        }

        return null;
    }

    private bool HandleScroll(InputEvent.Scroll scroll)
    {
        var widgets = Widgets();
        var modalAt = ModalIndex(widgets);
        for (var i = widgets.Count - 1; i >= 0; i--)
        {
            // The innermost scrollable under the pointer, which is the one that declared itself last.
            // A controller that declines (nothing to scroll, or the wheel landed outside its viewport)
            // leaves the wheel to whatever is behind it rather than swallowing it, which is what makes a
            // list inside a pane scroll the pane once the list is at its end.
            if (i < modalAt) break;

            // Under a surface, only a list registered from the surface up may take the wheel, and nothing beneath it
            // does, the host's own routing included (Layout.Node.IsSurface).
            var top = SurfaceIndexAt(widgets, i, scroll.X, scroll.Y);
            var target = top >= 0 ? ScrollTargetAbove(top, scroll.X, scroll.Y) : widgets[i].ScrollTargetAt(scroll.X, scroll.Y);
            if (target is { } controller
                && (i != modalAt || ScrollTargetIsTops(widgets, i, controller))
                && controller.HandleInput(scroll))
            {
                requestRedraw();
                return true;
            }

            if (top >= 0)
            {
                return true;
            }
        }

        return modalAt >= 0 || (Unhandled?.Invoke(scroll) ?? false);
    }

    // ---- keyboard ---------------------------------------------------------------------------

    private bool HandleKeyDown(InputEvent.KeyDown key)
    {
        // A drag in flight is what the person is doing, so Escape calls it off ahead of any popover or modal. Cleared
        // BEFORE the cancel runs (as HandleMouseUp does), so a handler that arms a new gesture keeps it.
        if (_capture is { CanCancel: true } cancelling && key.Key == InputKey.Escape)
        {
            _capture = null;
            _captureCursor = null;
            _cancelledButton = _captureButton;
            cancelling.Cancel();
            requestRedraw();
            return true;
        }

        // The OS auto-repeat of the Escape that just cancelled a drag is part of that keypress: swallow it until the
        // release ends the cancelled gesture, so holding Escape does not also close the popover or modal the drag sat in.
        if (_cancelledButton is not null && key is { Key: InputKey.Escape, Repeat: true })
        {
            return true;
        }

        // An overlay that is on screen owns the keyboard: Escape closes a popover before anything else
        // reads the key. Topmost first, which is the LAST one painted -- so a modal over a popover takes
        // the key, and dismissing it gives the keyboard back to the one underneath on the next frame,
        // that one still being painted while the closed one is not.
        var popovers = ui.PaintedPopovers;
        for (var i = popovers.Count - 1; i >= 0; i--)
        {
            if (popovers[i].HandleKeyDown(key.Key))
            {
                requestRedraw();
                return true;
            }
        }

        // A painted modal owns the keyboard next: Escape closes it when it declared how.
        var modalPainted = ModalActive(Widgets());
        if (modalPainted && key is { Key: InputKey.Escape } && ui.PaintedModal!.Dismiss is { } dismissModal)
        {
            dismissModal();
            requestRedraw();
            return true;
        }

        // Ctrl+C copies selected text, unless a field has the keyboard (then it is the field's).
        if (key is { Key: InputKey.C, Modifiers: InputModifier.Ctrl } && ui.Focus.Current is null && !modalPainted && SetClipboardText is { } copy)
        {
            var hosts = Widgets();
            for (var i = hosts.Count - 1; i >= 0; i--)
            {
                if (hosts[i] is ITextSelectionHost { SelectionEnabled: true, SelectedText: { } text })
                {
                    copy(text);
                    requestRedraw();
                    return true;
                }
            }
        }

        var chord = new KeyChord(key.Key, key.Modifiers);

        // THE precedence rule, in one place. A chord carrying Ctrl or Alt, or a function key, reaches its
        // node whatever has the keyboard; anything else waits until no field does, so a bare letter typed
        // into a field is a letter. Stated on the chord (KeyChord.BeatsFocusedField) rather than here, so
        // a test and this line read the same fact.
        if ((chord.BeatsFocusedField || ui.Focus.Current is null) && TryFireShortcut(chord))
        {
            requestRedraw();
            return true;
        }

        if (TextInputInteraction.HandleKey(key.Key, key.Modifiers, KeyContext()))
        {
            return true;
        }

        // Space reaches a declared list only with no text field focused (a field types it), and HandleDeclaredListKey
        // hands it on only to a list that opted in (DeclaredList.ActivateOnSpace).
        if ((key.Key is InputKey.Up or InputKey.Down or InputKey.Left or InputKey.Right or InputKey.Enter
                || key.Key is InputKey.Space && ui.Focus.Current is null) && HandleDeclaredListKey(key))
        {
            requestRedraw();
            return true;
        }

        // Under a modal a key nothing in Top took is still Top's: it does not fall to the host's handler, which
        // is where the page beneath listens.
        return modalPainted || (Unhandled?.Invoke(key) ?? false);
    }

    // ---- declared lists ---------------------------------------------------------------------

    // The list id of the pointer's last press: on one of a declared list's rows, or inside its container's
    // arranged rect. A press anywhere else clears it. Read by DeclaredList.Active.
    private string? _pressedListId;
    private readonly List<DeclaredList> _declaredLists = [];
    // How many widgets the last AfterPaint walk of the declared lists covered; -1 before the first.
    private int _listsWalkedFor = -1;
    private readonly List<RectF32> _declaredBounds = [];
    private readonly List<int> _declaredOrders = [];
    private readonly List<(int Order, RectF32 Bounds)> _surfaceNodes = [];
    private readonly List<ClickableRegion> _listRegions = [];
    private readonly List<ListCursor.PaintedRow> _listClipped = [];
    private readonly List<ListCursor.PaintedRow> _listScratch = [];

    /// <summary>Fills the declared lists of the PAINTED nodes (paint order) and their arranged rects.</summary>
    private void CollectDeclaredLists(IReadOnlyList<IPixelWidget> widgets)
    {
        _declaredLists.Clear();
        _declaredBounds.Clear();
        _declaredOrders.Clear();
        _surfaceNodes.Clear();
        var order = 0;
        for (var w = 0; w < widgets.Count; w++)
        {
            _nodes.Clear();
            CollectNodes(widgets, w, _nodes);
            foreach (var arranged in _nodes)
            {
                var bounds = new RectF32(arranged.Bounds.X, arranged.Bounds.Y, arranged.Bounds.Width, arranged.Bounds.Height);
                if (arranged.Node.DeclaredList is { } list)
                {
                    _declaredLists.Add(list);
                    _declaredBounds.Add(bounds);
                    _declaredOrders.Add(order);
                }

                if (arranged.Node.IsSurface)
                {
                    _surfaceNodes.Add((order, bounds));
                }

                order++;
            }
        }
    }

    // The paint order (in CollectDeclaredLists' walk) of the topmost surface node over the point, or -1: a declared list
    // painted before it lies under it and is not chosen by a press there.
    private int TopSurfaceOrderAt(float x, float y)
    {
        for (var i = _surfaceNodes.Count - 1; i >= 0; i--)
        {
            var b = _surfaceNodes[i].Bounds;
            if (x >= b.X && x < b.X + b.Width && y >= b.Y && y < b.Y + b.Height) return _surfaceNodes[i].Order;
        }

        return -1;
    }

    private int InnermostDeclaredAt(float x, float y)
    {
        for (var i = _declaredBounds.Count - 1; i >= 0; i--)
        {
            var b = _declaredBounds[i];
            if (x >= b.X && x < b.X + b.Width && y >= b.Y && y < b.Y + b.Height) return i;
        }

        return -1;
    }

    private void NoteListPress(IReadOnlyList<IPixelWidget> widgets, float x, float y)
    {
        CollectDeclaredLists(widgets);
        if (_declaredLists.Count == 0) { _pressedListId = null; return; }

        // A press inside a popover's claimed content belongs to the popover: it must not choose the list
        // underneath it, or a menu click would switch the keyboard to whichever list the menu covers. Only a
        // list the popover itself declares (its container lies inside the claim) can be chosen by that press.
        var claimed = WithinPointerOwner(x, y);
        var previous = _pressedListId;
        _pressedListId = null;

        // A press on one of a declared list's rows: the cursor follows the click into that list. A surface ends the
        // walk: a press on a toast does not choose the list beneath it (Layout.Node.IsSurface).
        var covered = false;
        for (var w = widgets.Count - 1; w >= 0 && _pressedListId is null && !covered; w--)
        {
            _listRegions.Clear();
            CollectRegions(widgets, w, _listRegions);
            for (var i = _listRegions.Count - 1; i >= 0; i--)
            {
                var region = _listRegions[i];
                if (!Contains(region, x, y)) continue;
                if (region.Result is HitResult.ListItemHit item)
                {
                    foreach (var list in _declaredLists)
                    {
                        if (!string.Equals(list.ListId, item.ListId, StringComparison.Ordinal)) continue;
                        if (claimed && !DeclaredInsideOwner(list)) break;
                        _pressedListId = list.ListId;
                        if (!string.Equals(list.Cursor.ListId, list.ListId, StringComparison.Ordinal))
                        {
                            list.Cursor.Open(list.ListId, item.Index);
                        }

                        break;
                    }
                }

                covered = region.IsSurface;
                break; // only the topmost region under the point
            }
        }

        if (_pressedListId is null && InnermostDeclaredAt(x, y) is var at and >= 0
            && (!claimed || DeclaredInsideOwner(_declaredLists[at]))
            && _declaredOrders[at] > TopSurfaceOrderAt(x, y))
        {
            _pressedListId = _declaredLists[at].ListId;
        }

        if (claimed && _pressedListId is null)
        {
            _pressedListId = previous;
        }

        PublishKeyboardList(widgets);
    }

    // Tells every listed widget's settings which declared list holds the keyboard, for the painter's list-container ring.
    // Returns whether it changed, so a caller after a paint can ask for the frame that shows it.
    private bool PublishKeyboardList(IReadOnlyList<IPixelWidget> widgets)
    {
        string? id = null;
        if (_declaredLists.Count > 0)
        {
            var focused = FocusedListId(widgets);
            foreach (var list in _declaredLists)
            {
                if (focused is not null && string.Equals(list.ListId, focused, StringComparison.Ordinal)) { id = focused; break; }
            }

            if (id is null && _pressedListId is { } pressed)
            {
                foreach (var list in _declaredLists)
                {
                    if (string.Equals(list.ListId, pressed, StringComparison.Ordinal)) { id = pressed; break; }
                }
            }
        }

        var changed = false;
        for (var i = 0; i < widgets.Count; i++)
        {
            var s = widgets[i].Ui;
            if (!string.Equals(s.KeyboardListId, id, StringComparison.Ordinal)) { s.KeyboardListId = id; changed = true; }
        }

        return changed;
    }

    // Whether a declared list's container lies wholly inside the popover's claimed content.
    private bool DeclaredInsideOwner(DeclaredList list)
    {
        if (ui.PointerOwner is not { } owner) return false;
        var i = _declaredLists.IndexOf(list);
        if (i < 0) return false;
        var b = _declaredBounds[i];
        return b.X >= owner.X && b.Y >= owner.Y && b.X + b.Width <= owner.X + owner.Width && b.Y + b.Height <= owner.Y + owner.Height;
    }

    /// <summary>The list holding the focused field: the innermost declared container around it.</summary>
    private string? FocusedListId(IReadOnlyList<IPixelWidget> widgets)
    {
        if (ui.Focus.Current is not { } field) return null;
        for (var w = widgets.Count - 1; w >= 0; w--)
        {
            _listRegions.Clear();
            CollectRegions(widgets, w, _listRegions);
            foreach (var region in _listRegions)
            {
                if (region.Result is HitResult.TextInputHit hit && ReferenceEquals(hit.Input, field)
                    && InnermostDeclaredAt(region.X + region.Width / 2f, region.Y + region.Height / 2f) is var at and >= 0)
                {
                    return _declaredLists[at].ListId;
                }
            }
        }

        return null;
    }

    /// <summary>
    /// Up/Down step and Enter activates the cursor of the ACTIVE declared list (<see cref="DeclaredList.Active"/>),
    /// over the regions every widget painted. False when no list is active or nothing was moved or acted on,
    /// so the key still reaches <see cref="Unhandled"/>.
    /// </summary>
    private bool HandleDeclaredListKey(InputEvent.KeyDown key)
    {
        var widgets = Widgets();
        CollectDeclaredLists(widgets);
        if (_declaredLists.Count == 0) return false;
        if (DeclaredList.Active(_declaredLists, FocusedListId(widgets), _pressedListId) is not { } active) return false;

        // Up/Down belong to a vertical list and Left/Right to a horizontal one; the other pair is not this list's key.
        if (key.Key is InputKey.Space && !active.ActivateOnSpace) return false;
        if (key.Key is InputKey.Left or InputKey.Right && !active.Horizontal) return false;
        if (key.Key is InputKey.Up or InputKey.Down && active.Horizontal) return false;

        var cursor = active.Cursor;
        if (!string.Equals(cursor.ListId, active.ListId, StringComparison.Ordinal))
        {
            cursor.Open(active.ListId);
        }

        _listRegions.Clear();
        _listClipped.Clear();
        for (var w = 0; w < widgets.Count; w++)
        {
            var widget = widgets[w];
            CollectRegions(widgets, w, _listRegions);
            widget.CollectClippedListRows(active.ListId, _listClipped);
        }

        void Reveal()
        {
            foreach (var widget in widgets) widget.RevealListRow(cursor);
        }

        var regions = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_listRegions);
        switch (key.Key)
        {
            case InputKey.Up or InputKey.Down or InputKey.Left or InputKey.Right:
                var delta = key.Key is InputKey.Up or InputKey.Left ? -1 : 1;
                if (!ListKeys.Move(cursor, delta, regions, _listClipped, _listScratch))
                {
                    // No row in the frame can take the cursor that way. A scrolled list lays out only the rows near its
                    // viewport, so that is the end of the list only when no surface can scroll it further towards the
                    // key (IPixelWidget.RevealListEdge); when one did, the key is taken and the next press continues.
                    var scrolled = false;
                    foreach (var widget in widgets) scrolled |= widget.RevealListEdge(cursor, delta);
                    return scrolled;
                }

                Reveal();
                if (active.SelectOnStep) ListKeys.Activate(cursor, key.Modifiers, regions, _listClipped, _listScratch);
                return true;
            default:
                return ListKeys.Activate(cursor, key.Modifiers, regions, _listClipped, _listScratch, Reveal);
        }
    }

    private bool HandleTextInput(InputEvent.TextInput text)
    {
        if (ui.Focus.Current is { } field)
        {
            TextInputInteraction.HandleText(field, text.Text);
            requestRedraw();
            return true;
        }

        return Unhandled?.Invoke(text) ?? false;
    }

    private TextInputInteraction.KeyContext KeyContext()
        => new(tracker, ui.Focus, requestRedraw, ActiveSearch?.Invoke(), TabFields,
            GetClipboardText, SetClipboardText);

    /// <summary>
    /// Every field painted this frame, in paint order across the widgets, which is the visual order and so
    /// needs no maintaining. Built on Tab and not before: a list rebuilt per keystroke would serve the one
    /// key in a hundred that reads it.
    /// </summary>
    private IReadOnlyList<TextInputState> TabFields()
    {
        var widgets = Widgets();
        var fields = new List<TextInputState>();
        for (var i = 0; i < widgets.Count; i++)
        {
            widgets[i].CollectRegisteredTextInputs(fields);
        }

        return fields;
    }

    /// <summary>
    /// The first painted node whose declared shortcut is this chord, and what that node does about it.
    /// Top-most first, so the binding a reader can see wins over one behind it, and exactly one fires.
    /// </summary>
    private bool TryFireShortcut(KeyChord chord)
    {
        var widgets = Widgets();
        for (var w = widgets.Count - 1; w >= 0; w--)
        {
            _nodes.Clear();
            CollectNodes(widgets, w, _nodes);

            for (var i = _nodes.Count - 1; i >= 0; i--)
            {
                // The painter says whether the node stands in a disabled one: its press is swallowed there, and a key
                // that did what the press may not would be the way around it. The node's own reason is asked as well,
                // since a painter that does not mark what it captured still captured the node.
                var node = _nodes[i].Node;
                if (node.Shortcut != chord || node.IsDisabled || _nodes[i].IsDisabled)
                {
                    continue;
                }

                if (TryActOnShortcut(node, chord))
                {
                    ShortcutFired?.Invoke(chord, node);
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// What a matched shortcut DOES, which depends on the node: a field takes the keyboard, a node that
    /// can be acted on is acted on, a popover toggles.
    /// </summary>
    /// <remarks>
    /// False for a node that declared a chord and nothing to do with it. Consuming the key there would
    /// swallow it silently, and the declaration is a mistake worth leaving visible rather than one worth
    /// covering for; the walk carries on to the next node instead.
    /// </remarks>
    private bool TryActOnShortcut(Layout.Node node, KeyChord chord)
    {
        if (node is Layout.Node.Leaf { Content: Layout.Content.TextInput field })
        {
            // Seeded with its own value, which is what selects it: the shortcut that reaches a search box
            // is the one that means "search for something else", so the first keystroke should replace
            // what is in there rather than append to it. Idempotent, so holding the chord does nothing.
            ui.Focus.Focus(field.State, field.State.Text);
            return true;
        }

        // A trigger's chord does what its press does: the handler AND the toggle, in that order, so the
        // key and the button cannot drift -- which is what a hand-written key map beside a chip row did,
        // the key path closing the siblings and the press path forgetting one.
        var acted = false;
        if ((node.OnActivate ?? node.OnClick) is { } act)
        {
            act(chord.Modifiers);
            acted = true;
        }

        if (node.OpensPopover is { } opens)
        {
            opens.Toggle();
            acted = true;
        }

        if (acted)
        {
            return true;
        }

        if (node.Popover is { } popover)
        {
            // Only reachable while the popover is OPEN, its subtree not being painted otherwise, so this
            // is the binding that dismisses one. The binding that OPENS a popover belongs on the button
            // that opens it, which is painted either way.
            popover.Toggle();
            return true;
        }

        return false;
    }

    // ---- after the paint --------------------------------------------------------------------

    /// <summary>
    /// The first painted field that asked for the keyboard and has not been given it since it last
    /// appeared.
    /// </summary>
    /// <remarks>
    /// Never off a field being typed in: with a focused field the request simply waits, which it can do
    /// because <see cref="TextInputFocus.BlurIfUnpainted"/> has already run and a focused field is
    /// therefore one that is still on screen.
    /// </remarks>
    private void ApplyFocusOnOpen(IReadOnlyList<IPixelWidget> widgets)
    {
        // Forget a field that has left the screen, so the same field asking again when it comes back is a
        // fresh request. That is what "once, since it was last not painted" means. One drawn in a disabled node
        // is no field this frame but is still painted, so it keeps its mark. Read from every widget's own regions,
        // past any modal, as _fields is.
        if (_honouredFocusOnOpen.Count > 0)
        {
            _regions.Clear();
            for (var w = 0; w < widgets.Count; w++)
            {
                widgets[w].CollectPaintedRegions(_regions);
            }

            _honouredFocusOnOpen.RemoveWhere(field => !_fields.Contains(field) && !IsPaintedDisabled(field));
        }

        if (ui.Focus.Current is not null)
        {
            return;
        }

        for (var w = 0; w < widgets.Count; w++)
        {
            _regions.Clear();
            CollectRegions(widgets, w, _regions);

            for (var i = 0; i < _regions.Count; i++)
            {
                var region = _regions[i];
                TextInputState? asking = region.Result switch
                {
                    HitResult.TextInputHit field => field.Input,
                    HitResult.TextEditorHit editor => editor.Input,
                    _ => null,
                };
                if (!region.FocusOnOpen || asking is null || !_honouredFocusOnOpen.Add(asking))
                {
                    continue;
                }

                ui.Focus.Focus(asking);
                requestRedraw();
                return;
            }
        }
    }

    // Whether a region in _regions draws this field inside a disabled node.
    private bool IsPaintedDisabled(TextInputState field)
    {
        foreach (var region in _regions)
        {
            if (ReferenceEquals(region.DisabledField, field)) return true;
        }

        return false;
    }

    private void ExpireTooltip()
    {
        if (_tooltip is null)
        {
            return;
        }

        if (_pointer is not { } p)
        {
            SetTooltip(null);
            return;
        }

        // Re-resolved rather than remembered, which covers both ways a tooltip stops being true: the
        // region moved out from under a pointer that has not moved, or the widget stopped painting it.
        var target = ResolveTooltip(p.X, p.Y);
        if (target != _tooltip)
        {
            SetTooltip(target);
            return;
        }

        // The delay elapsing is a change to what the frame shows, and nothing else is going to notice it.
        if (!_tooltipAnnounced && Clock.GetUtcNow() - _tooltipSince >= TooltipDelay)
        {
            _tooltipAnnounced = true;
            requestRedraw();
        }
    }

    // ---- hover ------------------------------------------------------------------------------

    /// <summary>
    /// Answers whether a move from <paramref name="from"/> to (<paramref name="x"/>, <paramref name="y"/>)
    /// changes what the frame would show: a different node whose <see cref="Layout.Node.HoverBackground"/>
    /// lights, or a region whose tooltip is now the one being waited on.
    /// </summary>
    /// <remarks>
    /// BOTH ends of the move are resolved against the frame on screen and compared by reference, which is
    /// sound because both come from that one frame. It used to compare the node under the new position with
    /// one REMEMBERED from an earlier move; a host builds its tree afresh every paint, so after any repaint
    /// the remembered node was an object no longer on screen, the two never matched, and every move over a
    /// lit control asked for a whole frame, whose paint made the next move ask again.
    /// </remarks>
    private bool NoteHover((float X, float Y)? from, float x, float y)
    {
        var lit = ResolveHoverNode(x, y);
        var changed = from is { } previous
            ? !ReferenceEquals(ResolveHoverNode(previous.X, previous.Y), lit)
            : lit is not null;

        var target = ResolveTooltip(x, y);
        if (target != _tooltip)
        {
            SetTooltip(target);
            changed = true;
        }

        return changed;
    }

    private void SetTooltip(TooltipRequest? target)
    {
        _tooltip = target;
        _tooltipSince = Clock.GetUtcNow();
        _tooltipAnnounced = false;
    }

    /// <summary>
    /// The node the painter would light: the innermost painted node carrying a hover background whose
    /// arranged rect contains the point.
    /// </summary>
    /// <remarks>
    /// Asked with the popover's pointer claim applied, exactly as
    /// <c>PixelWidgetBase.PointerWithin</c> asks it, or the router would request a redraw for a row an
    /// open popover is covering and the painter would then decline to light it. The claim only stops a
    /// point outside the popover's content, so inside it the popover's backdrop node
    /// (<see cref="Layout.Node.DismissesPopover"/>) ends the walk too: the painter declines to light a node
    /// the content covers (<c>HoverMayAnswer</c>), and the router must not ask for a frame for one.
    /// </remarks>
    private Layout.Node? ResolveHoverNode(float x, float y)
    {
        if (ui.PointerOwner is { } owner
            && !(x >= owner.X && x < owner.X + owner.Width && y >= owner.Y && y < owner.Y + owner.Height))
        {
            return null;
        }

        var widgets = Widgets();
        for (var w = widgets.Count - 1; w >= 0; w--)
        {
            _nodes.Clear();
            CollectNodes(widgets, w, _nodes);

            for (var i = _nodes.Count - 1; i >= 0; i--)
            {
                var (node, bounds) = _nodes[i];
                if (!(x >= bounds.X && x < bounds.X + bounds.Width && y >= bounds.Y && y < bounds.Y + bounds.Height))
                {
                    continue;
                }

                if (node.HoverBackground is not null || node.FocusHoverBackground is not null || node.PressedBackground is not null)
                {
                    return node;
                }

                // Nothing painted before a surface lights under it, the painter's rule (Layout.Node.IsSurface).
                // The same for a popover's backdrop (Layout.Node.DismissesPopover): what it covers lights nothing.
                if (node.IsSurface || node.DismissesPopover is not null)
                {
                    return null;
                }
            }
        }

        return null;
    }

    /// <summary>
    /// The topmost region under the point that states a tooltip. Regions with nothing to say are
    /// transparent to this, the same rule the cursor lookup follows, so a row inside a card with a tooltip
    /// shows the card's. A surface is not (<see cref="ClickableRegion.IsSurface"/>): the walk ends there.
    /// </summary>
    /// <remarks>
    /// Two rules keep what an open popover covers silent. The pointer claim (<c>PointerOwner</c>) stops a
    /// lookup outside the popover's content, which also covers a hand-made popover with no backdrop region.
    /// Inside the content, the popover's backdrop (<see cref="ClickableRegion.Dismisses"/>) ends the walk as a
    /// surface does, so a row with no tooltip no longer lets the tooltip of a run it covers through (#408).
    /// The content registers after the backdrop, so a row's own tooltip still wins.
    /// </remarks>
    private TooltipRequest? ResolveTooltip(float x, float y)
    {
        // An open popover claims the pointer, here as for the hover highlight (see ResolveHoverNode): its
        // backdrop states no tooltip, so without this a button underneath it explained itself through it.
        if (ui.PointerOwner is { } owner
            && !(x >= owner.X && x < owner.X + owner.Width && y >= owner.Y && y < owner.Y + owner.Height))
        {
            return null;
        }

        var widgets = Widgets();
        for (var w = widgets.Count - 1; w >= 0; w--)
        {
            _regions.Clear();
            CollectRegions(widgets, w, _regions);

            for (var i = _regions.Count - 1; i >= 0; i--)
            {
                var region = _regions[i];
                if (!Contains(region, x, y))
                {
                    continue;
                }

                if (region.Tooltip is { } text)
                {
                    return new TooltipRequest(text, new RectF32(region.X, region.Y, region.Width, region.Height))
                    {
                        Side = region.TooltipSide ?? Layout.DockSide.Bottom,
                    };
                }

                // A surface with nothing to say is not transparent: a toast's body shows no tooltip of the row beneath.
                if (region.IsSurface || region.Dismisses is not null)
                {
                    return null;
                }
            }
        }

        return null;
    }

    // ---- shared -----------------------------------------------------------------------------

    private bool BlurFocusedField()
    {
        if (ui.Focus.Current is null)
        {
            return false;
        }

        ui.Focus.Blur();
        return true;
    }

    /// <summary>
    /// Fills <c>_regions</c> with widget <paramref name="w"/>'s regions and returns the index of the topmost SURFACE
    /// region over the point (<see cref="ClickableRegion.IsSurface"/>), or -1 when none is. What lies below that index,
    /// and in every widget painted before this one, does not get the pointer there.
    /// </summary>
    private int SurfaceIndexAt(IReadOnlyList<IPixelWidget> widgets, int w, float x, float y)
    {
        _regions.Clear();
        CollectRegions(widgets, w, _regions);
        for (var j = _regions.Count - 1; j >= 0; j--)
        {
            if (_regions[j].IsSurface && Contains(_regions[j], x, y))
            {
                return j;
            }
        }

        return -1;
    }

    /// <summary>Top and left inclusive, bottom and right exclusive, so two regions sharing an edge never
    /// both claim it. The rule <see cref="ClickableRegionTracker.HitTest"/> uses.</summary>
    private static bool Contains(in ClickableRegion r, float x, float y)
        => x >= r.X && x < r.X + r.Width && y >= r.Y && y < r.Y + r.Height;
}
