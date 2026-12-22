using System;
using System.Collections.Immutable;
using System.Numerics;

namespace DIR.Lib.Layout;

/// <summary>Main axis of a <see cref="Node.Stack"/>.</summary>
public enum Axis { Vertical, Horizontal }

/// <summary>
/// Where a <see cref="Node.Stack"/> places a child ACROSS its axis: for an <see cref="Axis.Horizontal"/>
/// stack, vertically. Only affects a child whose cross-axis sizing is not <c>Star</c>, since a Star child
/// fills the axis and has nowhere to go.
/// </summary>
public enum CrossAlign
{
    /// <summary>Top of a row, left of a column. The long-standing behaviour and the default.</summary>
    Start,

    /// <summary>Centred across the axis: what a row of differently-sized controls almost always wants.</summary>
    Center,

    /// <summary>Bottom of a row, right of a column.</summary>
    End
}

/// <summary>Edge a docked child is pinned to in a <see cref="Node.Dock"/>.</summary>
public enum DockSide { Top, Bottom, Left, Right }

/// <summary>One pinned strip inside a <see cref="Node.Dock"/>.</summary>
public readonly record struct DockChild(DockSide Side, Node Child, Sizing Size);

/// <summary>
/// A declarative layout tree of immutable records. The engine (<see cref="Engine"/>) measures and arranges it
/// into rects; a per-surface painter then walks the arranged tree to draw + bind clicks. Keeping the tree
/// as records (not an imperative <c>cursor += h</c> API) is the load-bearing decision: the data-driven OTA
/// panel becomes "build a tree from the content model", and the <see cref="Builder"/> DSL is just another
/// front-end that emits these same records. The fluent modifiers (<c>.RowH()</c>, <c>.Bg()</c>, ...) that set
/// the chrome are instance methods on this record -- see the partial in <c>Node.Fluent.cs</c>.
/// </summary>
public abstract partial record Node
{
    /// <summary>How this node is sized along the horizontal axis within its parent. Default <see cref="Sizing.Auto"/>.</summary>
    public Sizing Width { get; init; } = Sizing.Auto;

    /// <summary>How this node is sized along the vertical axis within its parent. Default <see cref="Sizing.Auto"/>.</summary>
    public Sizing Height { get; init; } = Sizing.Auto;

    /// <summary>Inner padding (design units) inset from this node's rect before its children are laid out.
    /// Applies to BOTH axes; <see cref="PaddingY"/> overrides it down the vertical.</summary>
    public float Padding { get; init; }

    /// <summary>
    /// Vertical inner padding, when it differs from <see cref="Padding"/>. Null means "the same as
    /// Padding", which is what a symmetric inset wants and what every existing tree gets.
    /// <para>
    /// A fixed-height bar is the case that needs the two apart: a chip inside a 33-unit bar wants ten
    /// units of breathing room either side of its label and nothing above or below it, because there is
    /// nothing above or below to give. Padded symmetrically it gets a three-unit content box, and
    /// anything in there that sizes off its own box — an icon, which is square by the smaller side —
    /// collapses to a stub while the text, which overflows its rect, goes on looking correct. That
    /// asymmetry in the symptom is what makes it worth an axis rather than a caller's spacer sandwich.
    /// </para>
    /// </summary>
    public float? PaddingY { get; init; }

    /// <summary>
    /// Extra main-axis space before this child in a flow (<see cref="Wrap"/>), on top of the container's
    /// own gap -- and suppressed when the child starts a line.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Group separation, without a spacer node.</b> A spacer between two groups is the obvious
    /// spelling and it breaks on exactly the case that matters: when the line happens to break there,
    /// the spacer leads the wrapped row and indents it. Carried on the child instead, the rule is the
    /// one a flow already applies to its own gap -- a line never opens with separation -- so the wrapped
    /// row starts flush under the one above it, which is what the row break already says.
    /// </para>
    /// <para>
    /// Zero, and therefore invisible, on every node that does not set it.
    /// </para>
    /// </remarks>
    public float LeadingGap { get; init; }

    /// <summary>The vertical inset actually applied: <see cref="PaddingY"/> if stated, else <see cref="Padding"/>.</summary>
    public float PadDown => PaddingY ?? Padding;

    /// <summary>
    /// Where a <see cref="Stack"/> places its children across its own axis: an HStack's children up or down,
    /// a VStack's left or right. Default <see cref="Layout.CrossAlign.Start"/>, which is what a stack has
    /// always done.
    /// <para>
    /// Set on the CONTAINER, like <see cref="Padding"/> and like every other layout system's align-items:
    /// the common case is "centre this row's controls", and per-child alignment would mean repeating it on
    /// each. A child sized <c>Star</c> across the axis fills it and is unaffected.
    /// </para>
    /// <para>
    /// Without this, a Fixed-height button in a taller bar hugs the bar's top, and centring it means either
    /// padding the bar or wrapping every child in a spacer sandwich -- both of which re-derive, at the call
    /// site, a position the engine already knows.
    /// </para>
    /// </summary>
    public CrossAlign CrossAlign { get; init; } = CrossAlign.Start;

    /// <summary>Optional fill painted across this node's whole rect before its children. Since arrange emits
    /// parent-before-children, a container's background lands under its content (panels, rows, headers).</summary>
    public RGBAColor32? Background { get; init; }

    /// <summary>
    /// Fill painted instead of <see cref="Background"/> while the pointer is inside this node's arranged
    /// rect. Null (default) is inert: a node without it paints as before, whatever the pointer is doing.
    /// <para>
    /// Resolved at PAINT time against the rect the node was actually arranged into, which is the whole
    /// point of it living here: a consumer computing a control's rect a second time to hover-test it has
    /// no way to stay in step with the engine, and drifts the moment padding, a spacer or a row count
    /// changes. It is the same guarantee <see cref="Hit"/> already gets by being bound to that rect.
    /// </para>
    /// <para>
    /// The pointer comes from the widget (<c>PixelWidgetBase.Pointer</c>), which the host sets — a host
    /// that never sets one has no hover, and every node keeps its ordinary background. A host that does
    /// must repaint on pointer motion, since motion is not otherwise a reason to draw a frame and the
    /// highlight would sit lit behind a cursor that has left.
    /// </para>
    /// <para>
    /// Precedence of the fills: <see cref="PressedBackground"/>, then <see cref="FocusHoverBackground"/> (else
    /// <see cref="FocusBackground"/>) while the pointer is over the cursor's row, then this, then
    /// <see cref="HitHoverBackground"/>, then <see cref="FocusBackground"/>, then <see cref="Background"/>.
    /// </para>
    /// </summary>
    public RGBAColor32? HoverBackground { get; init; }

    /// <summary>
    /// Fill painted instead of <see cref="Background"/> while the pointer is inside the rect of the nearest node at or above
    /// this one that carries a <see cref="Hit"/>, so a part of a control (a switch's knob, a Stop square) lights with the whole
    /// control rather than only when the pointer is on the part itself. Null (default) is inert; a disabled node never lights;
    /// <see cref="HoverBackground"/> on the same node wins. The enclosing hit should itself declare a hover fill, so a move
    /// into it already damages its rect, which holds this node.
    /// </summary>
    public RGBAColor32? HitHoverBackground { get; init; }

    /// <summary>
    /// Background to paint instead of <see cref="HoverBackground"/>, <see cref="FocusBackground"/> and
    /// <see cref="Background"/> while the primary button is HELD down on this node: the press went down inside
    /// the node's arranged rect (not on a surface, popover backdrop or modal that took it) and the pointer is still
    /// inside it. Letting go, or dragging off the node, ends it; a press that started elsewhere and is dragged over
    /// the node lights nothing. A disabled node never shows it.
    /// <para>
    /// The press is recorded by <see cref="InputRouter"/> (<see cref="WindowUiSettings.PressOrigin"/>) on a left
    /// MouseDown and cleared on the MouseUp, with a redraw on both edges, so no host code is needed.
    /// Painted by the pixel painter; Console.Lib's cell painter, SdlVulkan.Renderer and WebGl.Renderer may honour it later.
    /// </para>
    /// </summary>
    public RGBAColor32? PressedBackground { get; init; }

    /// <summary>
    /// Background painted while the pointer is over this node AND the keyboard cursor is on it (<see cref="FocusBackground"/>'s
    /// condition), so a hovered focus row keeps its selection instead of showing plain hover. Order: pressed, then this
    /// (falling back to <see cref="FocusBackground"/> when null and the node declares one), then <see cref="HoverBackground"/>,
    /// <see cref="HitHoverBackground"/>, <see cref="FocusBackground"/>, <see cref="Background"/>. A disabled node never shows it.
    /// Init-only, so the record's constructor keeps its shape. Treated like a hover fill for damage and hover targeting.
    /// </summary>
    public RGBAColor32? FocusHoverBackground { get; init; }

    /// <summary>
    /// Background to paint instead of <see cref="Background"/> while the KEYBOARD cursor is on this
    /// node — the same idea as <see cref="HoverBackground"/>, for the other pointing device.
    /// <para>
    /// The cursor is a position in a list the tree has already declared: it is on this node when
    /// <see cref="Hit"/> is a <see cref="HitResult.ListItemHit"/> whose list and index the widget's
    /// <c>PixelWidgetBase.ListCursor</c> names. So a row states where it is once, as the click binding
    /// it already needs, and is navigable by that alone.
    /// </para>
    /// <para>
    /// <b>A row that is not clickable cannot be reached.</b> It registers no region, so the cursor
    /// steps over it without anything saying so — which is the whole of what a caller would otherwise
    /// write as a "can this row be acted on" predicate beside the list, and keep in step by hand.
    /// </para>
    /// <para>
    /// While the pointer is also over the row, <see cref="FocusHoverBackground"/> (else this fill) outranks
    /// <see cref="HoverBackground"/>, so a hovered cursor row keeps its selection. See <see cref="HoverBackground"/>
    /// for the whole order.
    /// </para>
    /// </summary>
    public RGBAColor32? FocusBackground { get; init; }

    /// <summary>
    /// This node, and everything under it, is painted and hit ONLY while the pointer is inside the nearest
    /// enclosing ROW (the nearest ancestor with a <see cref="Hit"/>, a <see cref="HoverBackground"/>,
    /// <see cref="IsSelected"/> or <see cref="IsHoverRow"/>; this node's own rect when it has no such ancestor), or always while that row
    /// <see cref="IsSelected"/>. For a tree row's run button, shown on hover. The node still takes its room when
    /// hidden, so nothing moves when it appears, and a hidden node registers no region, so it cannot be pressed
    /// unseen. A disabled row is no different: the node's own disabled state is what it is.
    /// <para>
    /// Resolved at paint time like <see cref="HoverBackground"/>, and signed into <see cref="LayoutDamage"/> so the
    /// hover edge repaints. Painted by the pixel painter and, since Console.Lib 5.39, by Console.Lib's cell painter
    /// (<c>CellLayout.HiddenByReveal</c>). The cell surface does not apply the open-popover pointer claim
    /// (<c>HoverMayAnswer</c>), as its <see cref="HoverBackground"/> never did either. SdlVulkan.Renderer and
    /// WebGl.Renderer may honour it later. Init-only, set with <c>RevealOnRowHover()</c>.
    /// </para>
    /// </summary>
    public bool RevealsOnRowHover { get; init; }

    /// <summary>
    /// This node is a ROW for <see cref="RevealsOnRowHover"/> and nothing else: a container with no <see cref="Hit"/>,
    /// <see cref="HoverBackground"/> or selection (a code block) reveals a child while the pointer is anywhere in it.
    /// Paints nothing itself and registers no region. Resolved like a hit row by the pixel painter and
    /// <see cref="LayoutDamage"/>; Console.Lib's cell painter needs the same rule. Init-only, set with <c>HoverRow()</c>.
    /// </summary>
    public bool IsHoverRow { get; init; }

    /// <summary>
    /// This node is the selected row: a node under it that <see cref="RevealOnRowHover"/> shows without the pointer
    /// being near. Paints nothing itself; draw the selection with <see cref="Background"/>. Init-only, set with
    /// <c>Selected()</c>.
    /// </summary>
    public bool IsSelected { get; init; }

    /// <summary>Corner radius in design units for this node's <see cref="Background"/> (and a
    /// <see cref="Content.Box"/> leaf's own fill). 0 (default) is a square corner and paints exactly as
    /// before, so this is inert until asked for.
    /// <para>
    /// Purely a <b>chrome</b> property: arrange does not know about it, so a rounded node occupies and
    /// insets precisely the rect a square one would. Each surface honours it as far as it can -- a pixel
    /// painter through <c>Renderer.FillRoundedRectangle</c>, a cell painter by drawing arc corners
    /// (U+256D..U+2570) since a character grid cannot round by fractions of a cell. A surface that cannot
    /// express it at all just fills square, which is why this is a hint rather than a guarantee.
    /// A rounded all-sides <see cref="BorderStyle"/> also rounds the background on a pixel surface, to the
    /// larger of the two radii, so fill and stroke share one outline.
    /// </para>
    /// Set via <see cref="Radius"/>.</summary>
    public float CornerRadius { get; init; }

    /// <summary>The border this node declares, or null (default) for none, which changes nothing about a tree
    /// that does not set it. The engine reserves it inside this node's extent on every surface, per declared side
    /// and outside <see cref="Padding"/>, through <see cref="ExtentKind.Border"/>, in measure and arrange alike.
    /// Set via <see cref="Border(RGBAColor32, float, float)"/> and the per-side <c>BorderTop</c> family.</summary>
    public BorderStyle? BorderStyle { get; init; }

    /// <summary>The drop shadow this node declares, or null (default) for none. Chrome only: arrange never sees it,
    /// so a shadowed node occupies the rect an unshadowed one would. A pixel surface paints it under the background
    /// (following its corner radius); a cell surface paints nothing. Init-only, never a constructor parameter.
    /// Set via <see cref="Shadow(float, float, float, RGBAColor32)"/> or <see cref="Elevated"/>.</summary>
    public ShadowStyle? ShadowStyle { get; init; }

    /// <summary>The focus ring this node declares, or null (default) for none: a stroke drawn outside the node's edge while
    /// the list cursor is on <see cref="Hit"/>, never for a disabled node. Chrome only: arrange never sees it, so a node with
    /// a ring occupies the rect one without would. A cell surface paints nothing. Init-only, never a constructor parameter.
    /// Set via <see cref="WithFocusRing(RGBAColor32, float, float)"/>.</summary>
    public FocusRingStyle? FocusRing { get; init; }

    /// <summary>Optional click region bound to this node's arranged rect (draw == hit by construction).
    /// Lives on the node, not the content, so a whole container (a slot row, a panel) is clickable -- not
    /// just leaves. Inner nodes registered later win the hit (top-most), so a button inside a clickable row
    /// still beats the row.</summary>
    public HitResult? Hit { get; init; }

    /// <summary>Optional direct click handler, registered alongside <see cref="Hit"/> when present.</summary>
    public Action<InputModifier>? OnClick { get; init; }

    /// <summary>
    /// A press handler that is told WHERE it landed and may claim the gesture that follows, set via
    /// <see cref="Pressable"/>. Returning a <see cref="DragCapture"/> says "mine until the button comes
    /// up"; returning null declines, and the press falls through to <see cref="OnClick"/> as before.
    /// </summary>
    /// <remarks>
    /// The counterpart of <see cref="OnClick"/> for a control whose behaviour depends on where inside
    /// itself it was pressed -- a slider, a scrub bar, a divider. <see cref="OnClick"/> carries no
    /// position, so every one of those instead re-derived its own track rect beside the paint and armed a
    /// flag from the host's dispatcher: three branches of one gesture in three places, over a cached rect
    /// the arranged one is free to disagree with. With the press on the node, "draw == hit" becomes
    /// "draw == drag". See <see cref="PointerPress"/>.
    /// </remarks>
    public Func<PointerPress, DragCapture?>? OnPress { get; init; }

    /// <summary>
    /// Told of every left press that lands inside this node's arranged rect, set via <see cref="WithPressWithin"/>,
    /// BEFORE the topmost region under the point acts. The press is not consumed by it: the topmost region (a
    /// button, a field, this node's own body) still gets it exactly as before.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Why: a floating child window must come to the front and become active on a press anywhere on it, content
    /// controls included, and a control that takes the press is the topmost region, so a window beneath it never
    /// heard. Only the INNERMOST-LAST (topmost painted) node declaring this under the point is told, within the
    /// widget that owns the topmost region, so two overlapping windows never both activate. A popover backdrop
    /// ends the search. A disabled node's rule is dropped, like its other handlers.
    /// </para>
    /// <para>An init-only property, so no constructor changes shape.</para>
    /// </remarks>
    public Action<PointerPress>? OnPressWithin { get; init; }

    /// <summary>
    /// What Enter does on this node when it differs from a click, set via <see cref="Activatable"/>.
    /// Null (the default) means the two are the same thing and Enter runs <see cref="OnClick"/>.
    /// </summary>
    /// <remarks>
    /// A list whose Enter is not its click is ordinary rather than exotic -- a planner row where Enter
    /// pins the target and a click merely selects it -- and until a row could declare both,
    /// <c>PixelWidgetBase.ActivateListCursor</c> was all-or-nothing on the click handler, so such a list
    /// kept its Enter by hand and the cursor could not own the whole keyboard contract of a list.
    /// </remarks>
    public Action<InputModifier>? OnActivate { get; init; }

    /// <summary>
    /// The list this node is the container of, set via <see cref="ListOf(ListCursor, string)"/>: the cursor that owns its rows
    /// and their list id. An init-only property, so no constructor changes shape. See <see cref="DIR.Lib.DeclaredList"/>.
    /// </summary>
    public DIR.Lib.DeclaredList? DeclaredList { get; init; }

    /// <summary>
    /// What the SECOND press of a double-click does, set via <see cref="DoubleClickable"/>: a rig card
    /// that selects on one click and opens on two, a file row that highlights and then loads.
    /// </summary>
    /// <remarks>
    /// <para>
    /// It runs INSTEAD of <see cref="OnClick"/> on that press, not beside it. The first press of the pair
    /// already ran the click, so running it again says the same thing twice at best, and for a click that
    /// toggles it undoes the first one: a double-click on a checkbox row would open the row with the box
    /// back where it started.
    /// </para>
    /// <para>
    /// Declared because a consumer could previously only get the click count through
    /// <see cref="OnPress"/>, and so wrote a press handler that read <see cref="PointerPress.Clicks"/>,
    /// declined the gesture so the click still fired, and had to remember to decline, since claiming would
    /// have swallowed the click. A press claimed for a drag still wins over both. Enter is unchanged: it
    /// runs <see cref="OnActivate"/>, else <see cref="OnClick"/>, so a list whose Enter should open
    /// declares <see cref="Activatable"/> with the same action.
    /// </para>
    /// </remarks>
    public Action<InputModifier>? OnDoubleClick { get; init; }

    /// <summary>
    /// What a RIGHT press on this node does, set via <see cref="WithContextMenu"/>: open a menu of what can
    /// be done to the row, the file, the cell under the pointer. Handed the whole <see cref="PointerPress"/>,
    /// since a context menu opens where the pointer is and the node's own rect does not say where that was.
    /// </summary>
    /// <remarks>
    /// <para>
    /// It runs INSTEAD of <see cref="OnClick"/> for that press. Before it existed the router did not look at
    /// the button at all, so a right press on a row WAS a click -- harmless for a row that selects, a
    /// surprise for one that toggles, and with nowhere to hang a menu. A node that declares nothing keeps
    /// exactly that behaviour, so no existing tree changes meaning.
    /// </para>
    /// <para>
    /// A right press over a part of the row that has no menu of its own -- a twirl caret, a button in a
    /// cell -- reaches the row's menu beneath it rather than clicking the part, because what a reader
    /// right-clicks is the row they are looking at. A popover backdrop stops that search: a right press
    /// on the scrim is a press on the scrim.
    /// </para>
    /// </remarks>
    public Action<PointerPress>? OnContextMenu { get; init; }

    /// <summary>
    /// Hover text for this node, set via <see cref="WithTooltip(string)"/>. A node with a tooltip and no
    /// <see cref="Hit"/> still registers a region -- inert to presses -- because a statement about what
    /// is under the pointer has nowhere else to live.
    /// </summary>
    /// <remarks>
    /// Declared here rather than painted by each consumer, for the reason <see cref="Cursor"/> is: the
    /// region list already knows what is under the pointer. Three separate tooltip painters were counted
    /// in one consumer, none of them with a hover delay, over two declarations (<c>TabItem.Tooltip</c>,
    /// <c>DropdownItem.Tooltip</c>) this library owned and refused to paint.
    /// </remarks>
    public string? Tooltip { get; init; }

    /// <summary>
    /// Which side of this node its <see cref="Tooltip"/> opens on, set via <see cref="WithTooltip(string, DockSide)"/>;
    /// null (the default) is below it. A tab on a strip down the window's left edge says Right, so its
    /// tooltip opens over the content beside the strip rather than over the next tab.
    /// </summary>
    /// <remarks>
    /// Declared on the node, not decided by the painter, because only the declaration knows what it would
    /// cover: the painter sees a rect and a window, and a rect on the left edge is as often a list row as
    /// a rail.
    /// </remarks>
    public DockSide? TooltipSide { get; init; }

    /// <summary>
    /// Why this node cannot be acted on, set via <see cref="Disabled(string)"/>. Null (the default) is an
    /// ordinary node and paints exactly as before.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A REASON rather than a flag, because the two facts are one: something a reader cannot press with
    /// no explanation teaches nothing about how to make it pressable, and the explanation belongs where
    /// the press was refused rather than somewhere they reach by making the choice that just failed. The
    /// reason serves as the node's <see cref="Tooltip"/> when it has no other.
    /// </para>
    /// <para>
    /// The painter dims the subtree's text and icons toward the background they are drawn on
    /// (<c>PixelWidgetBase.DimTowards</c>, the rule <c>RenderDropdownMenu</c> has always used for a
    /// disabled row), and registers the region with no click, no press and a
    /// <see cref="CursorKind.NotAllowed"/> cursor. Registered rather than omitted so the press is
    /// SWALLOWED: a disabled row that let the press through to the backdrop behind it would dismiss the
    /// panel, which is to say it would behave exactly like a working one. The list cursor steps over it.
    /// </para>
    /// <para>
    /// A themed control given a <c>disabledReason</c> (<c>Builder.Button</c>, <c>Chip</c>, <c>SplitButton</c>, <c>ToggleTile</c>,
    /// a labelled <c>Switch</c>, a locked <c>Segmented</c>) is not dimmed by the painter: its style states the disabled ink, and
    /// that ink is what is drawn.
    /// </para>
    /// <para>
    /// A text field or editor inside it is drawn dimmed and is no field to the router: no press, Tab,
    /// shortcut or request to be focused on opening gives it the keyboard, and one that had the keyboard
    /// when it was disabled gives it up. A <see cref="Shortcut"/> anywhere inside it does not fire.
    /// </para>
    /// </remarks>
    public string? DisabledReason { get; init; }

    /// <summary>Whether this node was declared disabled -- <see cref="DisabledReason"/> is stated.</summary>
    public bool IsDisabled => DisabledReason is not null;

    /// <summary>
    /// The node is disabled and what it holds is already in its disabled ink: a control whose style states one
    /// (<see cref="ButtonStyle.DisabledInk"/> and its like). A painter draws that ink as it is. The derived styles choose it to read at 3:1
    /// or more on the fill it stands on, and dimmed again as an ordinary disabled row's text is, it read at about 2:1.
    /// </summary>
    internal bool DisabledInkStated { get; init; }

    /// <summary>
    /// The scroll controller whose viewport is this node's arranged rect, set via
    /// <see cref="WithScroll"/>. The painter binds the rect
    /// (<see cref="ListScrollController.BindViewport"/>) and registers it as the controller's region, so
    /// a wheel can be delivered to the innermost scrollable under the pointer.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The rows and the row height stay the consumer's, stated through
    /// <see cref="ListScrollController.SetExtent"/>; only the viewport moves here, because only the
    /// engine knows it. What it removes is the "is the pointer over my rect" test every wheel handler was
    /// making for itself -- seventeen of them across eleven files in one consumer, each a second
    /// derivation of a rect the arrange pass already held.
    /// </para>
    /// <para>
    /// A stack whose controller draws a bar on the stack's axis also MEASURES that bar's column (6 design
    /// units, less any trailing padding that already covers it) on its cross extent, by the rule the arrange
    /// reserves it by (11.66). A list that fits is measured the same way: the column is reserved by the
    /// measure whether or not it ends up drawn, and the arrange gives the room back.
    /// </para>
    /// </remarks>
    public ListScrollController? Scroll { get; init; }

    /// <summary>
    /// A keyboard binding that reaches this node, set via <see cref="WithShortcut(InputKey, InputModifier)"/>. Inert in measure
    /// and in paint: the router matches it against the PAINTED tree, so a shortcut on a panel that is not
    /// on screen is inert without anyone saying so.
    /// </summary>
    /// <remarks>
    /// What a match DOES depends on the node -- a text-input leaf takes the keyboard, a clickable node is
    /// clicked, a node with <see cref="OnActivate"/> is activated. Whether it fires at all while a field
    /// has the keyboard is <see cref="KeyChord.BeatsFocusedField"/>, stated once, on the chord.
    /// </remarks>
    public KeyChord? Shortcut { get; init; }

    /// <summary>
    /// Marks this node as the root of a popover, so the painter honours its open state rather than the
    /// consumer doing it. Set by <see cref="Builder.Popover"/>; null on every ordinary node.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A closed popover paints NOTHING, itself and its whole subtree, and an open one additionally claims
    /// the keyboard and confines the pointer to its content. That is the entire five-obligation checklist
    /// <see cref="PopoverState"/> describes, moved from every consumer into one place, and it is stated on
    /// the node because the node is the thing that knows whether it was painted.
    /// </para>
    /// <para>
    /// It is INERT in measure and arrange, exactly like <see cref="Shortcut"/>: a closed popover is still
    /// measured and still arranged, and only the paint skips it. That costs a little arithmetic on a closed
    /// popover and buys the property that opening one cannot change the layout of anything around it, which
    /// is what a floating overlay is for.
    /// </para>
    /// </remarks>
    public PopoverState? Popover { get; init; }

    /// <summary>
    /// The popover a press on this node toggles, set via <see cref="Opens"/>: this node is that popover's
    /// TRIGGER. Null on every ordinary node.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A declaration rather than an <see cref="OnClick"/> that calls <see cref="PopoverState.Toggle"/>,
    /// because the router has to be able to tell a trigger from any other button. A popover's backdrop
    /// consumes every press outside its content, which is right for the page behind a menu and wrong for
    /// the menu bar it hangs from: with one menu open, pressing the next title closed the first and did
    /// nothing else, and the reader pressed again. Every consumer with a row of cards then re-ordered its
    /// own dispatcher so the triggers were tested before the cards -- a rule about popovers, written into
    /// each host. Stated on the node, the router applies it once: a press on a backdrop that lands on a
    /// trigger beneath closes the popover AND reaches the trigger, so the switch is one press.
    /// </para>
    /// <para>
    /// The trigger of the popover being dismissed is the one exception, and it is what makes the lit
    /// button's press mean "close": the backdrop already closed it, and toggling again would reopen it.
    /// A shortcut on a trigger toggles the same way a press does.
    /// </para>
    /// <para>
    /// Composes with <see cref="OnPress"/> and <see cref="OnClick"/> rather than replacing them: a press
    /// runs the handler AND toggles, unless the press handler claimed a drag, in which case the gesture is
    /// the press's meaning and nothing toggles. The click count is on the press, so a control that opens
    /// on one click and edits on two declares both and reads <see cref="PointerPress.Clicks"/>.
    /// </para>
    /// </remarks>
    public PopoverState? OpensPopover { get; init; }

    /// <summary>
    /// The popover a press on this node dismisses: this node is that popover's BACKDROP. Set by
    /// <see cref="Builder.Popover"/> on the scrim; a consumer painting a backdrop of its own states it via
    /// <see cref="Dismisses"/>, or the router cannot let a trigger through it.
    /// </summary>
    public PopoverState? DismissesPopover { get; init; }

    /// <summary>What the pointer looks like over this node's arranged rect, or null to inherit from
    /// whatever encloses it. Bound to the rect the content was painted in, like <see cref="Hit"/>.</summary>
    public CursorKind? Cursor { get; init; }

    /// <summary>Told this node's arranged WIDTH, in design units, every time the tree is arranged. It is how a
    /// consumer whose gesture starts from what is DRAWN (a table's divider, beside a star squeezed below its cap)
    /// learns it, since a press handler sees no layout. Called on the arranging thread: keep it to storing a number.</summary>
    public Action<float>? OnArranged { get; init; }

    /// <summary>
    /// The form this node takes when the room offered is too narrow for it, or null for none. The rule, applied
    /// identically in <see cref="Engine.Measure{T}"/> and <see cref="Engine.Arrange{T}"/> (one helper, so they cannot
    /// disagree) and for a float and an int (cell) measure context alike: the FULL form (this node) is used when its
    /// natural width, measured unconstrained on the main axis, fits the width offered; otherwise the narrow form
    /// replaces it whole, so the arranged list, painters, <c>InputRouter</c> and damage see only the chosen form (a
    /// click region exists only for it). The narrow form is never measured against a third form: its own
    /// <c>NarrowForm</c> is ignored. A modal's Top may carry one: the painter matches Top's arranged form through
    /// <see cref="IsArrangedFormOf"/>, so the modal stays modal in the narrow form. Init-only on purpose, never a constructor parameter (the 9.1 binary-break rule).
    /// </summary>
    public Node? NarrowForm { get; init; }

    /// <summary>
    /// The form this node takes on a character-cell grid, or null for none. When the measure context says
    /// <see cref="IMeasureContext{T}.IsCellGrid"/>, the engine replaces the node by this one whole, in
    /// <see cref="Engine.Measure{T}"/> and <see cref="Engine.Arrange{T}"/> alike (one helper, with
    /// <see cref="NarrowForm"/>), before <see cref="NarrowForm"/> is decided, so the cell form may carry its own
    /// <c>NarrowForm</c>. On any other surface it is ignored. Init-only on purpose (the 9.1 binary-break rule). On a cell grid a parent reads the cell form's own <c>Width</c>/<c>Height</c>, so a sizing set on the declared node (<c>.WStar()</c>, <c>.HFixed(...)</c>) applies to the pixel form only.
    /// </summary>
    public Node? CellForm { get; init; }

    /// <summary>A name a host or a test finds the built node by, or null. It takes no part in measure, arrange, paint, damage or hit testing. Set with <see cref="WithId"/>; init-only on purpose (the 9.1 binary-break rule).</summary>
    public string? Id { get; init; }

    /// <summary>
    /// True when this node is what the engine arranged for <paramref name="declared"/>: the declared node itself, or its
    /// <see cref="NarrowForm"/> (which <see cref="Engine.Arrange{T}"/> puts in the arranged list in its place). By
    /// reference, never record equality, and one level only, matching the engine, which never takes a narrow form's own
    /// <c>NarrowForm</c>. This is the way any surface matches an arranged node against a declared one, for instance a
    /// modal's Top (<see cref="Overlay.Top"/>), which stays modal in its narrow form.
    /// </summary>
    public bool IsArrangedFormOf(Node declared)
        => ReferenceEquals(this, declared)
            || (declared.NarrowForm is { } narrow && ReferenceEquals(this, narrow))
            || (declared.CellForm is { } cell && (ReferenceEquals(this, cell) || (cell.NarrowForm is { } cellNarrow && ReferenceEquals(this, cellNarrow))));

    /// <summary>Collapse threshold in design units, honoured by a parent <see cref="Stack"/>: when this
    /// node's resolved main-axis extent lands below the threshold, the node drops out of the arrangement
    /// entirely (not painted, no hit region, no gap) and its space redistributes to the surviving
    /// siblings. The declarative form of "show the strip only when it is at least N tall" -- a squeezed
    /// remnant is unreadable noise, so it collapses instead. 0 (default) = never collapse. Set via
    /// <see cref="CollapseBelow"/>; only a Stack parent honours it (Dock/Grid strips are explicit).</summary>
    public float CollapseThreshold { get; init; }

    /// <summary>A node that is only the space BETWEEN its siblings (a table header's grip cell): a parent
    /// <see cref="Stack"/> draws it only between two surviving non-separator siblings, and one per run, so a
    /// sibling that collapses (<see cref="CollapseBelow"/>) takes one separator with it, as the stack's own
    /// <see cref="Stack.Gap"/> goes with it. A separator never collapses by threshold. Init-only, so it
    /// adds nothing to any record's constructor.</summary>
    public bool Separator { get; init; }

    /// <summary>
    /// This node is a surface: what is painted over something takes the pointer from it. Within the node's arranged rect,
    /// nothing painted BEFORE it, earlier in the same tree or in a widget painted beneath, gets the hover highlight, the
    /// tooltip, the cursor, a press, a release click, a double click or the wheel. What the node itself contains (its
    /// buttons, its own hover rows) works as ever, being painted after it. Set with <see cref="AsSurface"/>.
    /// </summary>
    /// <remarks>
    /// <para>The painter registers a region for the whole rect (the node's own <see cref="Hit"/> when it has one, else a
    /// <see cref="HitResult.ChromeHit"/>) marked <see cref="ClickableRegion.IsSurface"/>, which is where the router stops,
    /// and notes the rect on <see cref="WindowUiSettings"/> beside a popover's pointer claim, which is how a node painted
    /// before it in the next frame knows not to light (<see cref="WindowUiSettings.PointerClaimSettled"/>).</para>
    /// <para>Declared, not inferred from an opaque <see cref="Background"/>: a card a host draws with a background over
    /// nothing costs nothing, and no existing tree changes behaviour until it says so. Init-only (11.86).</para>
    /// </remarks>
    public bool IsSurface { get; init; }

    /// <summary>
    /// Marks a switch's knob (a Box leaf inside the track whose <see cref="Hit"/> is <see cref="KnobSlide.Switch"/>): the
    /// pixel painter then draws it part way between the two sides while the side has just changed
    /// (<see cref="WindowUiSettings.NoteKnob"/>), so <c>Builder.Switch</c> stays stateless. Arrangement is
    /// untouched: the knob is always laid out at its final side. Init-only.
    /// </summary>
    public KnobSlide? Knob { get; init; }

    /// <summary>
    /// What a node with a <see cref="Hit"/> shows in place of its own content for a while after that hit is pressed (a
    /// "Copied" word in a Copy button's place). The window keeps when each hit was pressed
    /// (<see cref="WindowUiSettings.NotePressConfirm"/>) against the motion clock, so the builder stays stateless; the
    /// form is painted in the node's own rect and arrangement is untouched, so nothing moves. While it shows the node
    /// stays shown even where <see cref="RevealsOnRowHover"/> would hide it, and <see cref="WindowUiSettings.IsMoving"/>
    /// is up. A leaf only. Init-only, set with <c>ConfirmPress()</c>.
    /// </summary>
    public PressConfirmation? PressConfirm { get; init; }

    /// <summary>Children laid out sequentially along <paramref name="Axis"/>, separated by <paramref name="Gap"/> design units.</summary>
    public sealed record Stack(ImmutableArray<Node> Children, Axis Axis = Axis.Vertical, float Gap = 0f) : Node;

    /// <summary>Strips pinned to edges (consumed in order); <paramref name="Fill"/> takes the remainder.</summary>
    public sealed record Dock(ImmutableArray<DockChild> Docked, Node Fill) : Node;

    /// <summary>A uniform N-column grid; cells fill row-major. Column widths split evenly, rows size to the tallest Auto cell.</summary>
    /// <param name="AutoRows">
    /// When <see langword="false"/> (the default) the grid divides its rect evenly: every row gets an equal
    /// share of the height, so cells stretch to fill and a row cannot be taller than its neighbours.
    /// <para>
    /// When <see langword="true"/> each row instead takes the height its OWN tallest cell needs, and the
    /// grid's intrinsic height is the sum of those rows. That is what makes cards "push" the rows: adding
    /// one adds height rather than shrinking every existing row, and an Auto-height grid inside a stack
    /// reports exactly the height its content needs, so a trailing spacer can absorb the slack. Columns are
    /// still an even split -- only the cross axis becomes content-driven.
    /// </para>
    /// </param>
    public sealed record Grid(
        int Columns,
        ImmutableArray<Node> Cells,
        float RowGap = 0f,
        float ColumnGap = 0f,
        bool AutoRows = false) : Node
    {
        /// <summary>
        /// Per-column sizing, set via <see cref="WithColumns"/>. Empty (the default) is the even split
        /// this grid has always done, so an untouched grid arranges byte-identically.
        /// </summary>
        /// <remarks>
        /// <para>
        /// <c>Auto</c> measures a column to its own widest cell, <c>Fixed</c> is fixed, and
        /// <c>Star</c> shares whatever the fixed and auto columns leave. That is what a TABLE is: a
        /// label column as wide as its longest label and a value column taking the rest. Without it a
        /// consumer measures the column stops itself and places the cells by hand, which is the one
        /// container that kept re-deriving the arithmetic the engine already owns.
        /// </para>
        /// <para>
        /// Fewer entries than <see cref="Columns"/> leaves the remaining columns <c>Star(1)</c>; extra
        /// entries are ignored. An init-only property rather than a further positional parameter, for
        /// the reason <see cref="ArrangedNode{T}.Depth"/> is one: an optional parameter added to a
        /// record's primary constructor deletes the old constructor from the assembly.
        /// </para>
        /// </remarks>
        public ImmutableArray<Sizing> ColumnSizing { get; init; } = [];
    }

    /// <summary>Children flow along <paramref name="Axis"/> and wrap into a new line when the next child
    /// would overflow the available extent -- the flexbox <c>wrap</c> for toolbars / chip rows on narrow
    /// surfaces (a canvas has no CSS to reflow for it). Each child takes its Fixed/measured main extent
    /// (a <c>Star</c> main is meaningless in a flow and measures as Auto); a line's cross extent is its
    /// tallest child's, and a child with <c>Star</c> cross sizing stretches to that line extent.
    /// <paramref name="Gap"/> separates children within a line, <paramref name="LineGap"/> separates
    /// lines. Intrinsic (Auto) size reflows against the available extent, so an Auto-height wrap grows
    /// taller as its container narrows.</summary>
    public sealed record Wrap(ImmutableArray<Node> Children, Axis Axis = Axis.Horizontal, float Gap = 0f, float LineGap = 0f) : Node
    {
        /// <summary>
        /// Main-axis extent the FIRST line alone must leave free, in design units. Later lines run the
        /// full extent.
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>This is flow around a floated corner item</b>, and it is the one wrap shape a
        /// <see cref="Dock"/> cannot express: docking the corner item reserves its column on EVERY line,
        /// which silently narrows the wrapped rows and starts dropping children that used to fit.
        /// </para>
        /// <para>
        /// The case it was added for is a toolbar with a help button pinned to the top-right corner. The
        /// run wraps beneath that button and uses the whole width once it has, because the button is on
        /// the first row only -- and whether the tail of the bar survives at an ordinary window size
        /// depends on exactly that. Before this existed the reservation was a hand-written wrap walk with
        /// a per-row limit, which is the arithmetic a layout engine is for.
        /// </para>
        /// <para>
        /// An init-only property rather than a primary-constructor parameter: adding an optional
        /// parameter to a record's primary constructor is source-compatible and a BINARY break, and it
        /// changes the arity its <c>Deconstruct</c> takes. See the 9.1 <c>TextInputHit</c> lesson.
        /// </para>
        /// </remarks>
        public float FirstLineReserve { get; init; }

        /// <summary>
        /// A node drawn flush at the main end of the FIRST line only, whose main extent is MEASURED (a Fixed
        /// size goes through <see cref="IMeasureContext{T}.MapExtent"/>, an Auto size is measured by the
        /// surface context). Line 1 holds the items in the room left after that extent and one gap; every
        /// later line uses the full extent. Unlike <see cref="FirstLineReserve"/> (a design-unit number,
        /// wrong in cells) the reservation is whatever the node measures on the surface it lands on.
        /// </summary>
        /// <remarks>
        /// <para>
        /// Why: pilot's top bar. A <see cref="Dock"/> or an HStack narrows EVERY line by the corner node's
        /// width, and a hand-computed reserve is in design units, which is the wrong number on a cell surface.
        /// </para>
        /// <para>
        /// Narrow rule: when the first item does not fit in that room, line 1 holds only the trailing node and
        /// the items start on line 2. (Without a trailing node a child always takes an empty line.) The gap
        /// before the trailing node applies only when line 1 holds at least one item. The line's cross extent
        /// is the larger of its items' and the trailing node's; a Star cross stretches to it like an item.
        /// A <see cref="FirstLineReserve"/>, if also set, is extra space between the items and the trailing
        /// node. With <see cref="MaxLines"/> the trailing node is always kept; the items the cap cuts set
        /// <see cref="ArrangedNode{T}.Truncated"/> and the <see cref="Ellipsis"/> room on line 1 is the item
        /// room. A wrap with no children and a trailing node is one line holding the trailing node. The node
        /// is arranged after line 1's items. An init-only property for the same binary-compatibility reason
        /// as <see cref="FirstLineReserve"/>.
        /// </para>
        /// </remarks>
        public Node? FirstLineTrailing { get; init; }

        /// <summary>
        /// Most lines the flow may use. Children that do not fit within them are DROPPED -- not
        /// arranged, not painted, not registered. Zero (the default) means unlimited. The arranged wrap
        /// reports a cut through <see cref="ArrangedNode{T}.Truncated"/>, and <see cref="Ellipsis"/> opts
        /// into an ellipsis on the last kept line.
        /// </summary>
        /// <remarks>
        /// <para>
        /// Dropping rather than clipping, because a half-painted control is worse than an absent one: a
        /// clipped child still registers its region, so it keeps taking the clicks aimed at whatever is
        /// drawn over it. That is the bug a toolbar hit when its run slid under a pinned corner button.
        /// </para>
        /// <para>
        /// A cap belongs on the flow rather than on its container because the container cannot see where
        /// the lines fall. The alternative -- letting the wrap grow and clipping it with a fixed height
        /// -- turns a small window into a toolbar with a picture attached, and still registers the rows
        /// nobody can see.
        /// </para>
        /// </remarks>
        public int MaxLines { get; init; }

        /// <summary>
        /// A bar a pixel surface draws behind each arranged line, as one rounded rect spanning that line's items
        /// (first item's left to last item's right, the line's cross extent), before the children, so a wrapped run
        /// of segments reads as one joined bar per row. It takes no layout space: measure and arrange are unchanged.
        /// A line holding only the <see cref="FirstLineTrailing"/> node has no bar. The rects are reported on
        /// <see cref="ArrangedNode{T}.LineBars"/>. Cells draw no bar yet (a Console.Lib consumer flight), as with
        /// <see cref="Node.ShadowStyle"/>. An init-only property, so the constructor and Deconstruct keep their shape.
        /// </summary>
        public WrapLineBarStyle? LineBar { get; init; }

        /// <summary>
        /// When <see cref="MaxLines"/> drops children, end the last kept line with an ellipsis: if the last
        /// kept child is a text leaf, its text is cut from the end and U+2026 appended until it fits the
        /// line. A child that is not a text leaf is left alone. Default false.
        /// <para>
        /// An Ellipsis wrap also never lets a text leaf run past its line: a text leaf that opens a line and
        /// is wider than that line's room is cut to the room and ends in an ellipsis, whether or not the cap
        /// cuts there (measure and arrange agree on the cut extent), and a cut leaf ends its line, so nothing
        /// is drawn after its ellipsis. Without Ellipsis such a leaf still gets
        /// a line of its own and overflows.
        /// </para>
        /// </summary>
        /// <remarks>
        /// Opt-in, because a capped toolbar of text buttons must not get a glyph glued to a button label,
        /// and because output of 11.x consumers stays the same. An init-only property rather than a
        /// primary-constructor parameter (a binary break). Whether the wrap was cut is reported by
        /// <see cref="ArrangedNode{T}.Truncated"/> either way.
        /// </remarks>
        public bool Ellipsis { get; init; }
    }

    /// <summary><paramref name="Base"/> drawn first, <paramref name="Top"/> on top (modal / dropdown / popup). Both fill the same rect.</summary>
    public sealed record Overlay(Node Base, Node Top) : Node
    {
        /// <summary>
        /// Declares <see cref="Top"/> modal: while it is painted, <see cref="InputRouter"/> delivers presses, keys,
        /// scroll, drags, shortcuts and declared-list keys to <see cref="Top"/> only, and nothing reaches
        /// <see cref="Base"/> or a widget painted beneath. Default false.
        /// </summary>
        /// <remarks>
        /// Open and closed are the tree's own state: build the overlay while the modal is open and leave it out
        /// when it is not (<see cref="Builder.Modal"/> does that for a null top). An init-only property rather
        /// than a primary-constructor parameter, which would be a binary break.
        /// </remarks>
        public bool Modal { get; init; }

        /// <summary>
        /// What a press outside the modal card, or Escape, does to close it. Null: the press is still consumed,
        /// and nothing closes. Read only when <see cref="Modal"/> is set.
        /// </summary>
        public System.Action? OnDismiss { get; init; }
    }

    /// <summary>
    /// Two resizable panes laid out along <paramref name="Axis"/> with a draggable divider of
    /// <paramref name="DividerThickness"/> design units between them. <paramref name="FirstExtent"/>
    /// (design units) is the first pane's size along the axis and is <b>consumer-owned state</b>: the engine
    /// only arranges given it, so the host updates it from the divider's drag delta and the engine re-arranges
    /// next frame. The divider is emitted as its own node carrying <paramref name="DividerHit"/> (a host hit,
    /// e.g. a resize-handle marker its MouseDown logic recognises) filled with <paramref name="DividerColor"/>,
    /// so the grab region <i>is</i> the drawn bar -- no separate widened-rect arithmetic that can drift.
    /// The leftover space (after the first pane + divider) goes to <paramref name="Second"/>; like
    /// <see cref="Dock"/> a Split expects explicit bounds (pair it with <c>Star</c> sizing to fill).
    /// </summary>
    public sealed record Split(
        Node First,
        Node Second,
        Axis Axis = Axis.Horizontal,
        float FirstExtent = 0f,
        float DividerThickness = 6f,
        HitResult? DividerHit = null,
        RGBAColor32? DividerColor = null) : Node
    {
        /// <summary>
        /// Makes the divider drag itself: its press arms the drag, and every step of it is reported here as the
        /// first pane's new extent in design units, ready to be stored as the next frame's
        /// <see cref="FirstExtent"/>. Null (the default) leaves the divider to the host, as before 11.18.
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>Why the engine and not the host.</b> A divider with a hit and no handler is silently dead under a
        /// router, which consumes a press whether or not anything ran, so every consumer registered a second region
        /// over the divider just to arm the drag, then converted the pointer back into an extent by hand: against a
        /// pane origin it assumed, in a scale it read off the window, jumping by wherever inside the grab band the
        /// press landed. The arrange pass already holds the split's origin, its scale and the extent it laid out, so
        /// the conversion is stated once here.
        /// </para>
        /// <para>
        /// The drag is RELATIVE to the press, so a press anywhere in the grab band moves nothing until the pointer
        /// does, and the extent reported is clamped to what the split can lay out. The press reports the extent it
        /// starts from (<see cref="SplitResize.Ended"/> false), so a consumer can light the divider as the drag
        /// begins, and the release reports the last one with <see cref="SplitResize.Ended"/> true. The divider states
        /// the resize cursor of its axis, and a drag keeps it wherever the pointer travels (11.16). With no
        /// <see cref="DividerHit"/> the divider registers as <see cref="HitResult.ChromeHit"/>.
        /// </para>
        /// </remarks>
        public Action<SplitResize>? OnResize { get; init; }

        /// <summary>
        /// How wide the divider's grab band is, in design units, centred on the drawn divider and never narrower than
        /// it: a two-unit line that answers only on its own two units is one a mouse misses. Zero (the default) is the
        /// drawn thickness. Only a divider with <see cref="OnResize"/> or a <see cref="DividerHit"/> has a band, and a
        /// band wider than the divider is placed over both panes' edges and kept inside the split.
        /// </summary>
        public float GrabThickness { get; init; }

        /// <summary>
        /// The least the second pane keeps along the axis, in design units (mapped like <see cref="FirstExtent"/>).
        /// The first pane gives way: the arrange and the divider drag both cap it at the room left after the divider and
        /// this minimum, never below zero, so no caller clamps <see cref="FirstExtent"/> by hand. When the whole split is
        /// smaller than divider plus minimum the second pane takes what is left. Zero (the default) is no minimum.
        /// Init-only, so the record's constructor keeps its shape.
        /// </summary>
        public float MinSecondExtent { get; init; }
    }

    /// <summary>
    /// One child placed at its own measured size somewhere INSIDE this node's rect, rather than filling it
    /// or taking a share of it — a floating panel over a canvas: a tool palette, a HUD, a chip following a
    /// pointer. Pair it with <see cref="Overlay"/> to put one over content:
    /// <c>Overlay(page, Anchored(palette, DockSide.Right, offsetAlong: y))</c>.
    /// <para>
    /// <b>Why the engine and not the caller.</b> Every consumer that floats a panel writes the same three
    /// things by hand: a switch turning a dock side into a coordinate, the reader's offset along that edge,
    /// and a clamp keeping the thing on screen when the window, the sidebar or the panel itself moves. All
    /// three are arithmetic against a rect the arrange pass already holds, and the switch is where they
    /// drift — a consumer's version pinned the wrong coordinate for one of four sides for as long as that
    /// side existed. Stated here, a floating panel says WHERE it floats and nothing about pixels.
    /// </para>
    /// </summary>
    /// <param name="Side">
    /// The edge the child is pinned to, or null to float free — free meaning both
    /// <paramref name="OffsetAlong"/> and <paramref name="OffsetAcross"/> decide the position, where a
    /// pinned child takes its pinned coordinate from the edge and keeps only the offset along it.
    /// </param>
    /// <param name="OffsetAlong">
    /// Design units along the pinned edge (down a left/right edge, across a top/bottom one), and the
    /// horizontal position when <paramref name="Side"/> is null. <b>Consumer-owned state</b>, exactly as
    /// <see cref="Split.FirstExtent"/> is: the engine only arranges what it is given, so a drag updates
    /// this and the next arrange reflects it.
    /// </param>
    /// <param name="OffsetAcross">The vertical position when <paramref name="Side"/> is null; ignored for a
    /// pinned child, whose across-coordinate IS the edge.</param>
    /// <param name="Margin">Design units kept between the child and the edge it is pinned to, and the
    /// inset its clamp respects on every side.</param>
    /// <param name="Clamp">
    /// Keep the child inside this node's rect (the default). What makes a panel survive a window resize or
    /// a sidebar opening under it, rather than being left stranded off-screen — a consumer doing this by
    /// hand re-clamps every frame for exactly that reason. Set false for a child that is deliberately
    /// allowed to overhang, such as a drag chip tracking a pointer past an edge.
    /// </param>
    /// <param name="Anchor">
    /// A rect to place against INSTEAD of this node's own, in the same surface coordinates the tree is
    /// arranged into, or null for the pre-9.2 behaviour of placing against the parent.
    /// <para>
    /// <b><see cref="Side"/> means the opposite thing when this is set, and that is the point.</b> Against
    /// the parent, a side places the child just INSIDE that edge, which is what pins a panel to the bottom
    /// of a pane. Against an anchor, it places the child just OUTSIDE that edge, because the anchor is a
    /// thing on screen the child must sit beside and not cover: a popover under its button, a tooltip above
    /// its icon. Two different questions that happened to share a word, so the word does what the presence
    /// of an anchor says it does.
    /// </para>
    /// <para>
    /// <see cref="Clamp"/> still clamps into this node's rect, not the anchor's. That combination is the
    /// whole reason this exists in the engine rather than in each consumer: a menu opening under the
    /// rightmost button in a bar has to sit below THAT button and still stay on screen, and the hand-written
    /// version of it was got wrong twice.
    /// </para>
    /// </param>
    public sealed record Anchored(
        Node Child,
        DockSide? Side = null,
        float OffsetAlong = 0f,
        float OffsetAcross = 0f,
        float Margin = 0f,
        bool Clamp = true,
        RectF32? Anchor = null) : Node
    {
        /// <summary>The pre-9.2 shape, kept so an already-compiled consumer keeps binding. A record's
        /// constructor takes its arity from the primary constructor, and a trailing DEFAULT does not help
        /// a caller that was compiled against the shorter one; DIR.Lib 9.1 shipped exactly that mistake on
        /// an input record and broke Console.Lib.</summary>
        public Anchored(Node Child, DockSide? Side, float OffsetAlong, float OffsetAcross, float Margin, bool Clamp)
            : this(Child, Side, OffsetAlong, OffsetAcross, Margin, Clamp, null)
        {
        }

        /// <summary>The six-element deconstruction, for the positional patterns written against it. A
        /// positional pattern resolves by ARITY, so both arities have to exist or every
        /// <c>Anchored(var child, var side, _, _, _, _)</c> stops compiling.</summary>
        public void Deconstruct(out Node child, out DockSide? side, out float offsetAlong,
            out float offsetAcross, out float margin, out bool clamp)
        {
            child = Child;
            side = Side;
            offsetAlong = OffsetAlong;
            offsetAcross = OffsetAcross;
            margin = Margin;
            clamp = Clamp;
        }

        /// <summary>
        /// Against an <see cref="Anchor"/>, centre the child on the edge it opens beside rather than aligning
        /// it with the edge's start: under the middle of a narrow button, level with the middle of a tall tab.
        /// <see cref="OffsetAlong"/> still applies on top. Inert without an anchor.
        /// </summary>
        /// <remarks>
        /// An init-only property rather than another positional parameter, for the reason the 9.2 members on
        /// the records here are: a positional parameter changes the constructor an already-compiled caller binds
        /// to. The centring needs the child's measured size, which is why it is the engine's and not an offset
        /// a consumer could compute when it builds the tree.
        /// </remarks>
        public bool CenterAlong { get; init; }

        /// <summary>
        /// Map <see cref="OffsetAlong"/> and <see cref="OffsetAcross"/> on the axis each runs along
        /// (<see cref="IMeasureContext{T}.ToSurfaceX"/> across the surface, <see cref="IMeasureContext{T}.ToSurfaceY"/>
        /// down it) instead of the axis-less <see cref="IMeasureContext{T}.ToSurface"/>. On a square-unit surface the two
        /// agree; on a terminal, where a cell is 8x16 design units, a free child authored at (280, 180) lands at column 35,
        /// row 11 rather than column 280, row 180. Off by default, so a tree written before it arranges exactly as it did.
        /// </summary>
        /// <remarks>An init-only property, not a positional parameter, for the reason <see cref="CenterAlong"/> is one.</remarks>
        public bool OffsetsPerAxis { get; init; }

        /// <summary>
        /// The widest the child is measured and arranged at, in design units; 0 means no cap beyond the room it floats in.
        /// Wrapping content counts its lines at this width, so a tooltip capped at 280 wraps there and its box holds
        /// every line. An init-only property, not a positional parameter, so no compiled caller's constructor changes.
        /// </summary>
        public float MaxWidth { get; init; }

        /// <summary>
        /// Against an <see cref="Anchor"/>, open on the OPPOSITE side when the child would run past this node's
        /// rect on <see cref="Side"/> and fits on the other: a tooltip under a control at the bottom of the
        /// window opens above it. Where it fits on neither, it stays on <see cref="Side"/> and
        /// <see cref="Clamp"/> keeps it on screen. Inert without an anchor or a side.
        /// </summary>
        /// <remarks>
        /// Without it the clamp alone answers a cramped side by sliding the child back over the very thing it
        /// was opened beside, which for a tooltip is the region the pointer is resting on.
        /// </remarks>
        public bool FlipWhenCramped { get; init; }
    }

    /// <summary>A terminal paintable piece.</summary>
    public sealed record Leaf(Content Content) : Node;
}

/// <summary>The form a pressed node shows (<see cref="Node.PressConfirm"/>) and for how many milliseconds of motion clock.</summary>
public sealed record PressConfirmation(Content Form, int Milliseconds);

/// <summary>
/// One step of a <see cref="Node.Split"/>'s divider drag (<see cref="Node.Split.OnResize"/>): the first pane's extent
/// in design units, and whether this is the release that ends the drag.
/// </summary>
public readonly record struct SplitResize(float FirstExtent, bool Ended);

/// <summary>One node placed at an absolute rect by <see cref="Engine.Arrange{T}"/>. Emitted in
/// pre-order (parent before children, <see cref="Node.Overlay"/> base-subtree before top-subtree)
/// so a painter that draws in list order gets correct z-stacking.</summary>
public readonly record struct ArrangedNode<T>(Node Node, Rect<T> Bounds) where T : INumber<T>
{
    /// <summary>Nesting depth in the arranged pre-order list (root = 0, each child one deeper). The
    /// list is flat, so this lets a consumer reconstruct the tree -- used by the DEBUG inspector's
    /// describe_layout to print the structure. Painters ignore it; it does not affect arrangement,
    /// and the 2-arg ctor / Deconstruct are unchanged (it is an extra init-only property).</summary>
    public int Depth { get; init; }

    /// <summary>True on a <see cref="Node.Wrap"/>'s own entry when its <see cref="Node.Wrap.MaxLines"/> dropped
    /// at least one child (ellipsis or not), so a host can add hover text only when something is hidden.
    /// An init-only property, so the constructor and Deconstruct are unchanged.</summary>
    public bool Truncated { get; init; }

    /// <summary>True when the arrangement gave a bordered node's border room to its children because its rect could
    /// not hold the border around one cell of content on some axis. Only on a character-cell grid
    /// (<see cref="IMeasureContext{T}.IsCellGrid"/>): a one-row Button or Chip, whose ring would take its only row
    /// twice over, arranges its label in that row instead. A painter draws no border for such a node, and keeps its
    /// fill and hover fill. An init-only property, so the constructor and Deconstruct are unchanged.</summary>
    public bool BorderDropped { get; init; }

    /// <summary>True when the painter found this node disabled: by a <see cref="Node.DisabledReason"/> of its own or of
    /// a node it stands in, which the flat list does not say of the node by itself. Set on the nodes a painter captured
    /// (<see cref="IPixelWidget.CollectPaintedNodes"/>); an arrangement leaves it false. An init-only property, so the
    /// constructor and Deconstruct are unchanged.</summary>
    public bool IsDisabled { get; init; }

    /// <summary>The arranged lines of a <see cref="Node.Wrap"/> with <see cref="Node.Wrap.LineBar"/> set, kept behind ONE
    /// reference so every other arranged entry pays 8 bytes for the feature, not 16 (R1.6). Null otherwise. Init-only, so the
    /// constructor and Deconstruct are unchanged.</summary>
    internal WrapLines<T>? Lines { get; init; }

    /// <summary>On a <see cref="Node.Wrap"/>'s own entry with <see cref="Node.Wrap.LineBar"/> set: one rect per arranged
    /// line holding items, spanning the first item's left to the last item's right on the line's cross extent. Default
    /// (not set) otherwise, so nothing is allocated.</summary>
    public ImmutableArray<Rect<T>> LineBars => Lines?.Bars ?? default;

    /// <summary>On a horizontal <see cref="Node.Wrap"/>'s own entry whose <see cref="Node.Wrap.LineBar"/> has a divider: one
    /// zero-width rect per join between two neighbouring items on one line (never at a line's start or end), at the join's
    /// main position on the line's cross extent. Default otherwise.</summary>
    public ImmutableArray<Rect<T>> LineJoints => Lines?.Joints ?? default;
}

/// <summary>The line bars and joints of one arranged <see cref="Node.Wrap"/>, held by <see cref="ArrangedNode{T}.Lines"/>.</summary>
internal sealed record WrapLines<T>(ImmutableArray<Rect<T>> Bars, ImmutableArray<Rect<T>> Joints) where T : INumber<T>;
