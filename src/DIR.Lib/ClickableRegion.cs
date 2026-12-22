using System;

namespace DIR.Lib;

/// <summary>
/// A clickable region registered during rendering. The hit test walks these
/// in reverse order (last-registered = on top) to find what was clicked.
/// </summary>
/// <param name="Cursor">What the pointer looks like here, or null to leave it to whatever is
/// underneath. Declared beside the click for the reason given on <see cref="CursorKind"/>: the region
/// list already knows what is under the pointer, so a host that answers it separately is maintaining a
/// second, divergent copy of the same knowledge.</param>
/// <remarks><see cref="FocusOnOpen"/>: this region is a text field that asked for the keyboard when it appeared
/// (<see cref="Layout.Content.TextInput.FocusOnOpen"/>). Carried on the region because the request has to
/// be answered AFTER the frame is painted, when the whole painted set is known, and the regions are what
/// records that set. The request never takes the keyboard off a field being typed in -- the rule, and why
/// it can only be applied after the paint, is on the property.</remarks>
public readonly record struct ClickableRegion(
    float X, float Y, float Width, float Height, HitResult Result,
    Action<InputModifier>? OnClick = null, CursorKind? Cursor = null)
{
    // The 9.2 additions are init-only properties rather than further positional parameters, for the
    // reason ArrangedNode.Depth is: an optional parameter added to a record's primary constructor DELETES
    // the old constructor from the assembly, so every already-compiled caller of the 7-argument form
    // would throw MissingMethodException. Init-only properties add nothing to the constructor's identity.

    /// <summary>
    /// The press handler bound from <see cref="Layout.Node.OnPress"/>: it is handed the position, the
    /// button and the click count, and returns a <see cref="DragCapture"/> to claim the gesture until the
    /// button comes up -- or null to decline, leaving the press to <see cref="OnClick"/>.
    /// </summary>
    public Func<PointerPress, DragCapture?>? OnPress { get; init; }

    /// <summary>
    /// What Enter on this row does when it differs from a click, bound from
    /// <see cref="Layout.Node.OnActivate"/>. Null means the two are the same thing, which is the ordinary
    /// case; <c>PixelWidgetBase.ActivateListCursor</c> prefers this and falls back to
    /// <see cref="OnClick"/>.
    /// </summary>
    /// <remarks>
    /// It rides on the REGION rather than being looked up on the node afterwards, so a list assembled
    /// imperatively and a list declared as a tree answer Enter the same way -- the region list is where
    /// both end up, and it is what the cursor already resolves against.
    /// </remarks>
    public Action<InputModifier>? OnActivate { get; init; }

    /// <summary>
    /// What the second press of a double-click runs, in place of <see cref="OnClick"/>, bound from
    /// <see cref="Layout.Node.OnDoubleClick"/>. Null (nearly every region) means a double-click is two
    /// clicks.
    /// </summary>
    public Action<InputModifier>? OnDoubleClick { get; init; }

    /// <summary>
    /// What a right press runs, in place of <see cref="OnClick"/>, bound from
    /// <see cref="Layout.Node.OnContextMenu"/>. Null means a right press is handled as it always was.
    /// </summary>
    public Action<PointerPress>? OnContextMenu { get; init; }

    /// <summary>
    /// Told of a left press anywhere inside this region before the topmost region acts, bound from
    /// <see cref="Layout.Node.OnPressWithin"/>. Null on nearly every region.
    /// </summary>
    public Action<PointerPress>? OnPressWithin { get; init; }

    /// <summary>
    /// The hover text for this region, from <see cref="Layout.Node.Tooltip"/> -- or, for a disabled one,
    /// the reason it is disabled, since the answer to "why can't I press this" belongs where the press
    /// was refused rather than in a panel the reader only reaches by making the choice that just failed.
    /// </summary>
    public string? Tooltip { get; init; }

    /// <summary>
    /// Which side of the region its <see cref="Tooltip"/> opens on, from <see cref="Layout.Node.TooltipSide"/>;
    /// null is below it.
    /// </summary>
    public Layout.DockSide? TooltipSide { get; init; }

    /// <summary>
    /// Whether this region is inert by declaration (<see cref="Layout.Node.DisabledReason"/>). It still
    /// takes part in hit testing, which is the point: the press is SWALLOWED rather than falling through
    /// to whatever is behind it, and the list cursor steps over it.
    /// </summary>
    public bool IsDisabled { get; init; }

    /// <summary>
    /// The scroll controller this region's node declared (<see cref="Layout.Node.Scroll"/>), so a wheel
    /// can be delivered to the innermost list under the pointer instead of every list testing the pointer
    /// against a rect of its own.
    /// </summary>
    public ListScrollController? Scroll { get; init; }

    /// <summary>
    /// The region is a field that asked for the keyboard as it appeared
    /// (<see cref="Layout.Content.TextInput.FocusOnOpen"/>). The painter only REPORTS it here; the rule
    /// that acts on it -- the first painted field that asks, once, since it was last not painted, and never
    /// off a field being typed in -- runs after the frame is painted, where "is the focused field still on
    /// screen" has an answer.
    /// </summary>
    public bool FocusOnOpen { get; init; }

    /// <summary>
    /// The field or editor drawn here inside a disabled node, which is no field to the router: the region is plain
    /// chrome. It says the field is still on screen, so one whose <see cref="FocusOnOpen"/> was already answered
    /// does not take the keyboard again when it is enabled. A surface that draws a disabled field sets it too.
    /// </summary>
    public TextInputState? DisabledField { get; init; }

    /// <summary>
    /// The popover this region is the trigger of (<see cref="Layout.Node.OpensPopover"/>): a press toggles
    /// it, and while it is open a press on its backdrop that lands on this region reaches this region.
    /// Null on a region that opens nothing, which is nearly all of them.
    /// </summary>
    public PopoverState? Opens { get; init; }

    /// <summary>
    /// The popover this region is the backdrop of (<see cref="Layout.Node.DismissesPopover"/>). The router
    /// reads it to tell a trigger beneath the backdrop from the dismissed popover's own trigger, which
    /// must not toggle it straight back open. The backdrop also ends the router's tooltip and hover lookups,
    /// as a surface does, so what it covers says nothing through a popover row that states no tooltip.
    /// </summary>
    public PopoverState? Dismisses { get; init; }

    /// <summary>
    /// This region is a SURFACE (<see cref="Layout.Node.IsSurface"/>): within its rect, nothing registered before it, in
    /// this widget or in a widget painted beneath, gets the pointer. <see cref="InputRouter"/> stops every walk down the
    /// regions here: the press, the release click, the double click, the tooltip, the cursor, the wheel and a context
    /// menu. What is registered after it (the surface's own buttons) works as ever. A surface with no handler of its own
    /// takes a press and does nothing with it.
    /// </summary>
    /// <remarks>An init-only property, so the record's constructor keeps its shape (11.86).</remarks>
    public bool IsSurface { get; init; }
}

/// <summary>
/// What a field's paint knows about its own text that a hit test cannot see: the left edge it drew from
/// and the face it drew with. Enough, with <see cref="TextInputRenderer.CaretIndexAt"/>, to turn a pointer
/// position into a character index through the same measurements that placed the caret.
/// </summary>
/// <param name="X">The FIELD's left edge, not the text origin — the insets are
/// <see cref="TextInputRenderer"/>'s to apply, and applying them here would be the second copy.</param>
/// <param name="FontFamily">The face the glyphs were measured and drawn with; empty where no font was
/// configured, which is the same case the paint declines to draw.</param>
/// <param name="LeadingRoom">Room taken by a leading mark, as handed to the paint.</param>
public readonly record struct TextInputGeometry(int X, string FontFamily, float FontSize, float LeadingRoom);

/// <summary>
/// What a multi-line editor's paint knows about its own text that a hit test cannot see: the top-left of the
/// box it drew into and the size it drew at. The editor's counterpart of <see cref="TextInputGeometry"/>, with
/// the y a single line never needed.
/// </summary>
/// <param name="X">The BOX's left edge, not the text origin -- the insets are <see cref="TextEditorRenderer"/>'s
/// to apply (<see cref="TextEditorRenderer.TextOriginX"/>), for the reason <see cref="TextInputGeometry.X"/> states.</param>
/// <param name="Y">The BOX's top edge; see <see cref="TextEditorRenderer.TextOriginY"/>.</param>
/// <param name="FontFamily">The face the glyphs were measured and drawn with.</param>
/// <param name="FontSize">The size they were drawn at, in surface pixels: the insets are a multiple of it.</param>
public readonly record struct TextEditorGeometry(int X, int Y, string FontFamily, float FontSize);

/// <summary>
/// Describes what was hit during a click. Open hierarchy — extend with
/// app-specific subclasses in downstream projects.
/// </summary>
public record HitResult
{
    /// <summary>A text input field was clicked — activate it and start text input.</summary>
    /// <param name="Painted">
    /// Where this field's text was laid down, so the click can be resolved to a character.
    /// <para>
    /// Stated as part of the HIT for the reason <see cref="LinkHit"/> is: it keeps the drawn region and the
    /// clickable region the same arranged rect. A host that re-derived the text origin from the region's own
    /// x would be keeping a second copy of the field's insets, and the copy that drifts is the one nobody
    /// looks at — a caret landing a padding-width off the pointer is not obviously a bug, it just feels
    /// wrong.
    /// </para>
    /// <para>
    /// <b>Required since 10.0, and the arity is the reason.</b> It arrived in 9.1 as an optional parameter
    /// on the primary constructor, which is source-compatible and binary-fatal: the published Console.Lib,
    /// compiled against 9.0, called <c>new HitResult.TextInputHit(field.State)</c> in
    /// <c>CellLayout.HitOf</c>, so against 9.1 every terminal hit test threw <c>MissingMethodException</c>.
    /// 9.2 papered over that with a one-argument constructor beside the primary one, which left the record
    /// with two shapes and a default that reads as "geometry optional" -- and a hit registered without it
    /// puts every caret at the start of the field, silently, since nothing distinguishes <c>default</c>
    /// from a field genuinely painted at zero. 10.0 rebuilds the whole chain, so the record states one
    /// constructor and a surface that registers a field says where it laid the text down.
    /// </para>
    /// </param>
    public sealed record TextInputHit(TextInputState Input, TextInputGeometry Painted) : HitResult;

    /// <summary>
    /// A multi-line editor was clicked -- activate it, place the caret, and start text input. A record of its own
    /// rather than a changed <see cref="TextInputHit"/>, which is pinned to one constructor and one meaning: an
    /// editor is a <see cref="TextInputState"/> for focus, Tab order and the clipboard (so everything that asks
    /// for the fields on screen counts it), but a point in it needs a y and the wrapped layout to resolve to a
    /// character, which a host that only knows the single-line hit cannot be handed.
    /// </summary>
    /// <param name="Input">The editor the click landed in.</param>
    /// <param name="Painted">Where its text was laid down; resolve a point with <see cref="CaretIndexAt"/>.</param>
    public sealed record TextEditorHit(TextEditorState Input, TextEditorGeometry Painted) : HitResult
    {
        /// <summary>
        /// The caret index under a pointer at (<paramref name="pointerX"/>, <paramref name="pointerY"/>), in the
        /// space the regions were registered in. The wrapped layout and scroll are the editor's own, so this needs
        /// no renderer -- and cannot disagree with what the paint drew. Zero before the first paint.
        /// </summary>
        public int CaretIndexAt(float pointerX, float pointerY)
            => Input.CaretIndexAt(
                pointerX - TextEditorRenderer.TextOriginX(Painted.X, Painted.FontSize),
                pointerY - TextEditorRenderer.TextOriginY(Painted.Y, Painted.FontSize)) ?? 0;
    }

    /// <summary>A named action button was clicked.</summary>
    public sealed record ButtonHit(string Action) : HitResult;

    /// <summary>
    /// A chrome surface with no action of its own — a panel's card, a bar's background. Registered so
    /// the surface can state its cursor and so a host can tell "the pointer is over my overlay" from
    /// "the pointer is over the content", which is otherwise a geometry predicate the host has to keep
    /// in step with every overlay by hand.
    /// </summary>
    public sealed record ChromeHit : HitResult;

    /// <summary>
    /// A hyperlink was hit. Carries the target <see cref="Url"/> so a host can open it (desktop:
    /// the OS browser) and drive a pointer/hand cursor on hover. A web host that renders links as real
    /// DOM elements handles the navigation itself and can leave this inert.
    /// <para>
    /// <b>This is also how a layout tree DECLARES a link, not merely how a click reports one</b> (7.7+).
    /// A painter that can express a hyperlink does so for text under a node carrying this hit:
    /// <c>PixelWidgetBase.PaintLayout</c> emits the run with <see cref="SelectableTextRegion.Href"/> set, so
    /// a DOM host renders a real <c>&lt;a href&gt;</c>, and Console.Lib's <c>CellLayout</c> wraps the glyphs
    /// in an OSC 8 pair. Both resolve it through the same nearest-enclosing walk, so the link may sit on a
    /// row wrapper rather than on the text itself.
    /// </para>
    /// <para>
    /// Stating the link as the HIT is what keeps the drawn region and the clickable region the same arranged
    /// rect — there is deliberately no <c>Layout.Node.Link</c> property to disagree with it. A raster host
    /// has no navigation model and just paints the text, so the affordance is a progressive enhancement
    /// rather than something a tree has to ask for once per surface.
    /// </para>
    /// </summary>
    public sealed record LinkHit(string Url) : HitResult;

    /// <summary>A list item was clicked at the given index.</summary>
    public sealed record ListItemHit(string ListId, int Index) : HitResult;

    /// <summary>A slot was clicked for assignment. Payload is app-specific.</summary>
    public sealed record SlotHit<T>(T Slot) : HitResult;

    /// <summary>
    /// A <see cref="Layout.Content.Slider"/> leaf was pressed or dragged. Carries the live
    /// <see cref="SliderState"/> itself rather than an index: the leaf's identity IS its state, the same
    /// reason a <see cref="TextInputHit"/> carries a <see cref="TextInputState"/> rather than a field id.
    /// </summary>
    public sealed record SliderStateHit(SliderState State) : HitResult;
}
