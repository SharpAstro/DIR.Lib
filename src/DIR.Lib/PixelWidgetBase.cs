using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Runtime.InteropServices;
using DIR.Lib;

namespace DIR.Lib
{
    /// <summary>
    /// Renderer-agnostic widget for hit testing and click dispatch.
    /// </summary>
    /// <summary>
    /// Pixel-coordinate widget interface. Extends <see cref="IWidget"/> with
    /// hit testing, click dispatch, and text input discovery.
    /// </summary>
    public interface IPixelWidget : IWidget
    {
        /// <summary>Hit-tests the last rendered frame. Returns null for no hit.</summary>
        HitResult? HitTest(float x, float y);

        /// <summary>Returns all registered text inputs in order (for Tab cycling).</summary>
        List<TextInputState> GetRegisteredTextInputs();

        /// <summary>
        /// Appends what <see cref="GetRegisteredTextInputs"/> returns to <paramref name="into"/>, without a list of
        /// its own: the router asks every frame (<see cref="InputRouter.AfterPaint"/>), and a list per widget per
        /// frame was 0.8 MB in 26 s of the PDF viewer's pan (2026-11-26).
        /// </summary>
        void CollectRegisteredTextInputs(List<TextInputState> into) => into.AddRange(GetRegisteredTextInputs());

        /// <summary>
        /// Which character of <paramref name="hit"/>'s field a pointer at <paramref name="pointerX"/> is
        /// over -- the pixel host's half of <see cref="TextInputInteraction.HandlePointer"/>, which takes
        /// the index this returns.
        /// </summary>
        /// <remarks>
        /// On the interface because a router holds its widgets as <see cref="IPixelWidget"/>, and a press
        /// over a field is useless without it. Only the widget that PRODUCED the hit can answer: the
        /// answer is measured through the renderer and the fallback chain that drew the text, so anything
        /// else would be a second measurement free to disagree with where the caret was painted. A host
        /// reaching for it through a cast -- or through an interface of its own declaring exactly this one
        /// method, which is what one consumer wrote -- is the shape that says it belongs here.
        /// </remarks>
        int CaretIndexAt(HitResult.TextInputHit hit, float pointerX);

        /// <summary>
        /// The per-window presentation values, and the frame's painted popovers. On the interface so a host
        /// holding only <see cref="IPixelWidget"/> can ask who owns the keyboard without knowing which
        /// concrete widget painted the overlay.
        /// </summary>
        WindowUiSettings Ui { get; }

        /// <summary>
        /// Appends this widget's regions from the frame it last painted, in paint order, and a composite's
        /// children's with them.
        /// </summary>
        /// <remarks>
        /// <para>
        /// Five of the things <see cref="InputRouter"/> resolves live on the region and nowhere else (the
        /// press handler, the cursor, the tooltip, the wheel target and a field's focus-on-open request),
        /// so a router holding <see cref="IPixelWidget"/> needs the list rather than one answer at a time.
        /// </para>
        /// <para>
        /// It fills a caller's list rather than returning one, because the caller has a scratch buffer and
        /// this is on the pointer-move path. <see cref="PixelWidgetBase{TSurface}.GetRegisteredRegions"/>
        /// stays for a reader that wants a snapshot it can keep; what lands here is valid until the next
        /// frame.
        /// </para>
        /// </remarks>
        void CollectPaintedRegions(List<ClickableRegion> into);

        /// <summary>
        /// Appends the arranged nodes this widget PAINTED, in paint order, and a composite's children's
        /// with them.
        /// </summary>
        /// <remarks>
        /// What a declaration carrying no region of its own is read from: a
        /// <see cref="Layout.Node.Shortcut"/> or a <see cref="Layout.Node.HoverBackground"/> lives on the
        /// node. PAINTED rather than arranged is the load-bearing word, and it is what makes a shortcut on
        /// a panel that is not on screen inert with nobody having to say so.
        /// </remarks>
        void CollectPaintedNodes(List<Layout.ArrangedNode<float>> into);

        /// <summary>
        /// Where the pointer is, in this widget's coordinates, or null when it is elsewhere. Set by
        /// whatever routes the motion, read by the paint to resolve hover.
        /// </summary>
        /// <remarks>
        /// On the interface because hover resolves during PAINT, so it has to be stated beforehand by
        /// something that sees the whole frame. A router setting it on each widget it lists is the only
        /// thing that can say which of them the pointer is over.
        /// </remarks>
        (float X, float Y)? Pointer { get; set; }

        /// <summary>The scroll controller of the innermost region under the point that declared one, or
        /// null where nothing there scrolls.</summary>
        ListScrollController? ScrollTargetAt(float x, float y);

        /// <summary>The cursor stated by the topmost region under the point, or null where nothing under
        /// it had a view.</summary>
        CursorKind? HitTestCursor(float x, float y);

        /// <summary>
        /// Appends the rows of list <paramref name="listId"/> that a scrolled list arranged but its viewport
        /// clipped out, so the keyboard can step onto a row nobody can see. A default interface method:
        /// the default reports none, which is right for a surface whose lists are not scrolled.
        /// </summary>
        void CollectClippedListRows(string listId, List<ListCursor.PaintedRow> into) { }

        /// <summary>
        /// Brings the row <paramref name="cursor"/> is on into view, in the scrolled node the last paint met
        /// it in. <see cref="InputRouter"/> calls it after it stepped a declared list's cursor, so an arrow
        /// that lands on a row the viewport clipped scrolls to it. A default interface method: the default
        /// does nothing, which is right for a surface whose lists do not scroll.
        /// </summary>
        void RevealListRow(ListCursor cursor) { }

        /// <summary>
        /// Called when an arrow could not step <paramref name="cursor"/>: no row of the last paint can take it in the
        /// direction of <paramref name="delta"/>. A scrolled list lays out only the rows within a viewport's extent of
        /// its viewport (<c>Engine.ArrangeStack</c>), so a run of disabled rows taller than that holds nothing to
        /// step to although the list goes on. The surface brings the farthest row it holds in that direction into
        /// view and answers whether the list moved: the next paint then lays out the rows after it, and the next
        /// press continues. False is the end of the list: a list that ends in disabled rows takes the presses that
        /// bring them into view and refuses the next. A default interface method (11.90): the default answers
        /// false, which is right for a surface whose lists do not scroll.
        /// </summary>
        bool RevealListEdge(ListCursor cursor, int delta) => false;
    }

    /// <summary>
    /// Chrome colours for <see cref="PixelWidgetBase{TSurface}.DrawTrackSlider(float, float, float, float, float, float, RGBAColor32, RectF32, HitResult, TrackSliderChrome, DesignScale?)"/>: the unfilled track
    /// bar background and the draggable handle marker. The per-slider accent fill is passed separately.
    /// </summary>
    public readonly record struct TrackSliderChrome(RGBAColor32 TrackBackground, RGBAColor32 Handle);

    /// <summary>
    /// Base class for pixel-coordinate widgets. Provides the clickable region system
    /// (RegisterClickable / HitTest) and common drawing helpers.
    /// Generic over <typeparamref name="TSurface"/> so it works with any <see cref="Renderer{TSurface}"/>.
    /// </summary>
    public abstract partial class PixelWidgetBase<TSurface>(Renderer<TSurface> renderer) : IPixelWidget
    {
        private Action<InputModifier> PressNoting(HitResult hit, int ordinal, Action<InputModifier>? inner) => m =>
        {
            Ui.NotePressed(hit, ordinal);
            inner?.Invoke(m);
        };

        private readonly ClickableRegionTracker _tracker = new();

        // Scratch for MoveListCursor: the painted rows of the list the cursor is in, rebuilt per step.
        // Reused rather than allocated, for the reason the router's region buffer is -- a key repeat is
        // a step per frame.
        private readonly List<ListCursor.PaintedRow> _paintedListRows = [];
        private readonly List<ListCursor.PaintedRow> _clippedListRows = [];

        // Every list row this frame's paint met inside a scrolled node, painted or clipped out of its
        // viewport, with where it sits in what that node scrolls over: what lets the keyboard step onto a
        // row the viewport hides, and bring the row it lands on into view. Mirrors _tracker's lifecycle.
        private readonly List<ScrolledListRow> _scrolledListRows = [];
        // The lists the painted tree declared (Node.ListOf), in paint order; rebuilt every frame.
        private readonly List<DeclaredList> _declaredLists = [];

        private readonly record struct ScrolledListRow(
            HitResult.ListItemHit Hit, bool IsDisabled, bool IsClipped, ListScrollController Scroll, float Start, float End);

        // Selectable-text regions registered this frame (paint order). Mirrors _tracker's lifecycle --
        // cleared in BeginFrame, appended by DrawSelectableText, snapshotted by a host that renders the
        // text as native selectable UI (web DOM span / terminal yank). Kept OUT of the clickable tracker
        // on purpose: a selectable-text rect must never shadow a button's click hit-test.
        private readonly List<SelectableTextRegion> _selectableText = [];

        // The arranged layout painted this frame. Retained UNCONDITIONALLY: it is what damage-based
        // repaint diffs against the previous frame, so it is load-bearing rather than a debug aid, and
        // a flag saying whether we have it would be a fact stated twice. It costs one list of structs
        // per widget per frame, which is the trade made deliberately -- a repaint that touches only the
        // rects that changed is worth far more than this allocation (measured: 8% GPU for a full-window
        // repaint of a 4 Mpix pane to update one status-bar number).
        // Mirrors _tracker: cleared in BeginFrame, appended in PaintLayout. Render-thread only.
        // PAINTED, not arranged: a closed popover's subtree is measured and arranged and never drawn, so it
        // is not here. That is what lets a shortcut, a hover background and a debug inspector all read this
        // one list and mean "what is on screen".
        private List<Layout.ArrangedNode<float>>? _capturedLayout;

        protected Renderer<TSurface> Renderer { get; } = renderer;

        /// <summary>
        /// The per-window presentation values (DPI, fonts, fallback chain) this widget draws with. A
        /// composite hands its OWN instance to the widgets it composes via <see cref="ShareUiContext"/>, so
        /// they read one object rather than each holding a copy that has to be kept in agreement.
        /// </summary>
        public WindowUiSettings Ui { get; private set; } = new WindowUiSettings();

        /// <summary>
        /// Give <paramref name="children"/> this widget's context, so every per-window value -- the ones
        /// that exist today and any added later -- reaches them by being read rather than by being pushed.
        /// Call once at construction, after the children exist.
        /// </summary>
        /// <remarks>
        /// Children are shared with EXPLICITLY rather than by walking a tree, because a widget drawing into
        /// the same renderer is not necessarily part of the same font set: an embedded viewer that resolves
        /// its own face must keep it, and simply not being handed the context is how it says so. That opt-out
        /// used to be invisible -- a child was excluded by being absent from a propagation list, which reads
        /// identically to having been forgotten.
        /// <para>
        /// A child's own settings are REPLACED, not merged: whatever it resolved during its construction is
        /// discarded in favour of the window's. That is the point -- a viewer that resolved a system face
        /// while standing alone should use the chrome's face once it is inside one. Merging would be worse
        /// than useless here, since the last child to be shared with would decide the whole window's font.
        /// </para>
        /// </remarks>
        protected void ShareUiContext(params ReadOnlySpan<PixelWidgetBase<TSurface>> children)
        {
            foreach (var child in children)
            {
                child.Ui = Ui;
            }
        }

        /// <summary>
        /// Optional signal bus for deferred inter-component communication.
        /// Set via object initializer at construction time.
        /// </summary>
        public SignalBus? Bus { get; init; }

        /// <summary>
        /// Posts a signal to the bus for delivery at the next <see cref="SignalBus.ProcessPending"/> call.
        /// No-op if <see cref="Bus"/> is null.
        /// </summary>
        protected void PostSignal<T>(T signal) where T : notnull => Bus?.Post(signal);

        /// <summary>
        /// The caret's blink phase for the frame being painted (<see cref="CaretBlink.PhaseAt(TimeProvider)"/>),
        /// set by the host once per frame. It replaces a frame counter that blinked every 30 frames, which
        /// made a focused field a reason to render continuously; see <see cref="CaretBlink"/>.
        /// <para>
        /// Forwards to <see cref="WindowUiSettings.CaretPhase"/> on <see cref="Ui"/>, where the phase now
        /// lives once per window; set that instead. A child given its parent's <see cref="Ui"/> shares the
        /// parent's phase. This forwarder goes in the next major.
        /// </para>
        /// </summary>
        public long CaretPhase
        {
            get => Ui.CaretPhase;
            set => Ui.CaretPhase = value;
        }

        /// <summary>
        /// The window's DPI scale (device pixels per design unit), owned per widget instance -- a widget
        /// belongs to exactly one window/renderer, so the host sets this at startup and on resize (SDL
        /// <c>DisplayScale</c>, web <c>devicePixelRatio</c>; a terminal stays at 1). Layout helpers
        /// (<see cref="RenderLayout(Layout.Node, RectF32, string?, DesignScale?, Action{Layout.Content.Fill, RectF32}?)"/> / <see cref="ArrangeLayout(Layout.Node, RectF32, string?, DesignScale?)"/> / <see cref="PaintLayout(ImmutableArray{Layout.ArrangedNode{float}}, string?, DesignScale?, Action{Layout.Content.Fill, RectF32}?)"/>) and
        /// pixel controls (<see cref="DrawTrackSlider(float,float,float,float,float,RGBAColor32,RectF32,HitResult,TrackSliderChrome,DesignScale?)"/>)
        /// are built from it when their <c>scale</c> argument is omitted, and input handlers can read it
        /// directly (input events carry no DPI). Pass an explicit value only to override -- e.g.
        /// <c>scale: DesignScale.One</c> for a tree whose sizes are already surface units.
        /// Virtual so a composite chrome widget can override the setter to propagate the new scale to the
        /// child widgets it hosts (one set-point at startup/resize instead of per-frame pushes).
        /// <para>
        /// <b>This is the PRE-map scale, and it is deliberately not <see cref="Renderer{TSurface}.ContentTransform"/>.</b>
        /// The two are the two halves of the same ordering rule, not duplicates of each other. This one is
        /// applied to design units BEFORE they are mapped to surface units (it reaches the engine through
        /// <see cref="PixelMeasureContext{TSurface}"/>), so it REFLOWS: text is measured and rasterized at
        /// the size it will occupy, which is what keeps glyphs sharp at 2x. The renderer's transform is
        /// folded into the projection AFTER layout, which is what makes it free for a safe-area shift or a
        /// hot-seat flip -- and is exactly why DPI must not move there: layout would resolve at design size
        /// and the GPU would scale the raster, blurring every glyph. See <see cref="ContentTransform"/> for
        /// the rule in full.
        /// </para>
        /// </summary>
        /// <remarks>
        /// Read, it is the window's DPI times this widget's own <see cref="InterfaceScale"/>: the scale everything this
        /// widget lays out or measures by hand is at. Set, it sets the WINDOW's DPI, which every widget in the window
        /// shares; a widget's own scale is <see cref="InterfaceScale"/> and is never part of what is set.
        /// </remarks>
        public virtual float DpiScale { get => Ui.DpiScale * InterfaceScale; set => Ui.DpiScale = value; }

        /// <summary>
        /// This widget's own scale over the window's DPI, 1 by default: the one dial for a host that wants one widget's
        /// chrome a little larger or smaller than another's drawing into the same window -- a GUI's tabs a tad larger than
        /// the image viewer they embed, whose toolbar keeps the size it has in its own application. <see cref="DpiScale"/>
        /// and <see cref="Scale"/> both include it, so the nodes the widget declares and the sizes it works out by hand are
        /// always at one scale; each widget the host composes is set on its own (an embedded child keeps 1 unless set).
        /// </summary>
        public float InterfaceScale { get; set; } = 1f;

        /// <summary>
        /// The design→surface mapping this widget hands to the pieces that need one — the scroll
        /// controller, the gesture recognizer, the tab bar's metrics, the palette's offsets.
        /// <para><see cref="DpiScale"/> remains the host's set-point, because a window really does have a
        /// single DPI. What changed in 9.0 is what components EXCHANGE: they used to take that float and
        /// keep a copy, which is a second home for a number this already owns, and the copy is free to
        /// drift the moment a display changes. A <see cref="DesignScale"/> also carries both axes, so a
        /// caller can no longer multiply by "the" scale and be right only because the unit happened to be
        /// square.</para>
        /// <para>It follows <see cref="DpiScale"/>, this widget's own <see cref="InterfaceScale"/> included: read straight
        /// off the window it would lay a widget's declared nodes out at one scale while the widget's own arithmetic, which
        /// reads <see cref="DpiScale"/>, ran at another.</para>
        /// </summary>
        public DesignScale Scale => new(DpiScale);

        /// <summary>
        /// The window's primary text font (an absolute path or a family name the
        /// <see cref="Renderer{TSurface}"/> resolves), owned per widget instance like <see cref="DpiScale"/> --
        /// a widget belongs to exactly one window, so the host resolves the font once and sets this at startup
        /// (and again if the font changes). The layout helpers
        /// (<see cref="RenderLayout(Layout.Node, RectF32, string?, DesignScale?, Action{Layout.Content.Fill, RectF32}?)"/> / <see cref="ArrangeLayout(Layout.Node, RectF32, string?, DesignScale?)"/> / <see cref="PaintLayout(ImmutableArray{Layout.ArrangedNode{float}}, string?, DesignScale?, Action{Layout.Content.Fill, RectF32}?)"/>) default to it
        /// when their <c>fontPath</c> argument is omitted; the lower-level draw helpers (<see cref="DrawText(ReadOnlySpan{char}, string, float, float, float, float, float, RGBAColor32, TextAlign, TextAlign)"/>,
        /// <see cref="RenderButton"/>, ...) still take an explicit font so a caller can draw a run in a
        /// different face (e.g. the emoji font). Empty = unresolved: the text helpers no-op on an empty font,
        /// so an unconfigured widget (headless test, pre-resolve frame) draws no text rather than throwing.
        /// Virtual so a composite chrome widget can override the setter to push the font to the child widgets
        /// it hosts (one set-point at startup instead of per-frame pushes).
        /// </summary>
        public virtual string FontPath { get => Ui.FontPath; set => Ui.FontPath = value; }

        /// <summary>
        /// Optional emoji/symbol fallback font for glyphs the primary <see cref="FontPath"/> lacks (colour
        /// emoji, weather/planet symbols). Null = none (callers fall back to <see cref="FontPath"/>). Owned and
        /// propagated exactly like <see cref="FontPath"/>. DIR.Lib consumes it: <c>DrawText</c> draws the supplementary-plane
        /// codepoints of a run in this face, and the measure context, the ellipsis cut, the hover underline and the
        /// width helpers (<see cref="MeasureButtonWidth"/>, <see cref="FitFontSize(ReadOnlySpan{char}, float, float, float)"/>,
        /// the tab titles, the menu) measure them in it too, so a label is as wide as it draws (#424). A run an
        /// <see cref="FontFallback"/> has to split by coverage is split by that instead.
        /// </summary>
        public virtual string? EmojiFontPath { get => Ui.EmojiFontPath; set => Ui.EmojiFontPath = value; }

        /// <summary>
        /// Optional per-codepoint font fallback covering the whole font set — the general form of
        /// <see cref="EmojiFontPath"/>, which handles exactly one extra face and only for the emoji
        /// ranges. When set, <c>DrawText</c> splits a string into runs each drawn with a font that
        /// actually covers it, so a symbol or a foreign script inside an ordinary label renders instead
        /// of coming out as <c>.notdef</c>. The layout helpers propagate it into the measure context, so
        /// text is sized for the fonts it will be drawn with.
        ///
        /// <para>Null (the default) leaves drawing exactly as it was, including the emoji path.</para>
        /// </summary>
        public virtual FontFallbackResolver? FontFallback { get => Ui.FontFallback; set => Ui.FontFallback = value; }

        /// <summary>
        /// Clears clickable regions (and the inspector layout capture, if enabled) and stamps whatever is
        /// registered next as belonging to the window's current frame. Call at the start of each Render
        /// pass.
        /// </summary>
        /// <remarks>
        /// <para>
        /// The stamp is what makes a widget stop answering when the host stops DRAWING it — see
        /// <see cref="WindowUiSettings.FrameId"/>. It costs nothing to a host that never bumps the frame:
        /// the id stays 0, so does the stamp, and every hit test matches as it always did.
        /// </para>
        /// <para>
        /// <b>From a paint, and from nowhere else.</b> The window's paint cycle -- what clears
        /// <see cref="WindowUiSettings.PaintedPopovers"/> and <see cref="WindowUiSettings.PointerOwner"/>
        /// -- ends at the first widget to begin twice, so a call between paints (a Close that wants its
        /// regions gone) moves that boundary onto this widget for good: every later frame then starts a
        /// new cycle when THIS widget begins, wiping whatever the widgets painted before it put on the
        /// window, and a popover painted by one of them stops answering Escape while visibly open. A
        /// widget that wants its regions gone paints nothing next frame, which drops them the same way.
        /// </para>
        /// </remarks>
        protected void BeginFrame()
        {
            _tracker.BeginFrame(Ui.FrameId);
            _selectableText.Clear();
            _capturedLayout?.Clear();
            _scrolledListRows.Clear();
            _declaredLists.Clear();

            // Window-level, so it is cleared once per paint CYCLE rather than once per widget: see the
            // remarks on WindowUiSettings.PointerOwner for why clearing it here unconditionally would break
            // the moment a window had two widgets, and why the cycle cannot be read off Ui.FrameId.
            Ui.NoteFrameBegin(this);
        }

        /// <summary>
        /// Whether the regions on hand are this frame's. False once the host has moved on to a frame this
        /// widget did not draw in, which is precisely when its last frame's regions must stop answering.
        /// </summary>
        private bool RegionsAreCurrent => _tracker.Frame == Ui.FrameId;

        /// <summary>
        /// Whether this widget painted on the frame the window is currently on — so a host can ask "is
        /// my overlay on screen" of the widget, instead of restating the several conditions that decide
        /// whether it drew.
        /// </summary>
        /// <remarks>
        /// The hit reads already decline a stale region set, so an ordinary click that reaches
        /// <see cref="HitTest"/> needs nothing here. This is for the input a host resolves by GEOMETRY
        /// rather than by region — a wheel over a panel's column, a resize gutter beside it, a swallow
        /// so a click on chrome cannot start a drag on the content underneath. Those predicates are the
        /// remaining way a widget the host stopped drawing goes on taking input.
        /// <para>
        /// Always true for a host that does not count frames, which is the same "unchanged unless you
        /// opt in" contract <see cref="WindowUiSettings.FrameId"/> has everywhere else.
        /// </para>
        /// </remarks>
        public bool DrewThisFrame => RegionsAreCurrent;

        /// <summary>
        /// Where the pointer is, in this widget's coordinates, or null when it is outside the window (or
        /// over something in front of this widget). Drives <see cref="Layout.Node.HoverBackground"/> and
        /// the row highlight of a declared dropdown's rows.
        /// <para>
        /// A position rather than a hovered index or rect, for the reason <c>TabBar.Pointer</c> already
        /// takes one: the widget owns the geometry it drew, so it is the only thing that can say what the
        /// pointer is over — and it can only say so for the layout it is about to produce, not last
        /// frame's. Null by default, which makes every consumer that never sets it behave exactly as
        /// before.
        /// </para>
        /// <para>
        /// A host that sets this must repaint on pointer MOTION. Motion is not otherwise a reason to draw
        /// a frame, and a highlight resolved during paint cannot notice that the cursor has left if no
        /// paint happens — it stays lit behind a pointer that is somewhere else entirely.
        /// </para>
        /// </summary>
        /// <remarks>
        /// Virtual so a <see cref="CompositeWidget{TSurface}"/> can pass it on to the widgets it paints.
        /// Without that, setting it on the composite leaves every child at null and nothing a child drew
        /// ever lights, which is the same silent miss the composite's other aggregate queries exist for.
        /// </remarks>
        public virtual (float X, float Y)? Pointer { get; set; }

        /// <summary>Whether <see cref="Pointer"/> is inside an arranged rect, by the hover rule
        /// (<see cref="HoverMayAnswer"/>). Top/left inclusive and bottom/right exclusive, so two rows sharing an
        /// edge never both claim it.</summary>
        /// <param name="r">The node's arranged rect.</param>
        /// <param name="inClaimantContent">Whether the node is painted inside an open popover's content.</param>
        /// <param name="order">The node's paint order (<see cref="WindowUiSettings.NotePaintedNode"/>): a surface painted
        /// after it over the pointer keeps it dark (<see cref="Layout.Node.IsSurface"/>).</param>
        private bool PointerWithin(Rect<float> r, bool inClaimantContent, int order) =>
            Pointer is { } p && HoverMayAnswer(p, inClaimantContent, order)
            && p.X >= r.X && p.X < r.X + r.Width && p.Y >= r.Y && p.Y < r.Y + r.Height;

        /// <summary>Whether the primary button is held with its press inside <paramref name="r"/> and the pointer
        /// still inside it, both by the hover rule (<see cref="HoverMayAnswer"/>). See <see cref="Layout.Node.PressedBackground"/>.</summary>
        private bool PressedWithin(Rect<float> r, bool inClaimantContent, int order) =>
            Ui.PressOrigin is { } o && PointerWithin(r, inClaimantContent, order)
            && HoverMayAnswer(o, inClaimantContent, order)
            && o.X >= r.X && o.X < r.X + r.Width && o.Y >= r.Y && o.Y < r.Y + r.Height;

        /// <summary>
        /// Whether hover may answer at <paramref name="p"/> for a node: always, unless an open popover has claimed the
        /// pointer (<see cref="WindowUiSettings.PointerClaim"/>), and then only for the popover's OWN content, with the
        /// pointer inside it. The claim, not <see cref="WindowUiSettings.PointerOwner"/>, so a node painted BEFORE the
        /// popover in a frame is confined too.
        /// </summary>
        /// <remarks>
        /// <para>Asked of the NODE, never of the point alone. Read as "no claim, or the pointer inside the claim", the rule
        /// let everything painted UNDER the popover answer wherever the pointer was over the popover: a file list's row
        /// under the viewer's stretch menu lit, and its revealed full name, painted last, covered the menu's item
        /// (2026-10-23). Under a claim, a node outside the claimant's content is either under the backdrop or under the
        /// popover itself; neither is pointed at.</para>
        /// <para>Only HOVER is confined; the region tracker still hit-tests in paint order, so the backdrop keeps taking
        /// the click that dismisses.</para>
        /// <para>The same predicate answers for a surface (<see cref="Layout.Node.IsSurface"/>, 11.86): a node at paint
        /// order <paramref name="order"/> under a surface painted after it does not light, whatever the popover claim says.
        /// One rule, two kinds of claim: a popover's over everything outside its content, a surface's over what it covers.</para>
        /// </remarks>
        private bool HoverMayAnswer((float X, float Y) p, bool inClaimantContent, int order) =>
            !Ui.IsCoveredBySurface(p.X, p.Y, order)
            && (Ui.PointerClaim is not { } owner
                || (inClaimantContent
                    && p.X >= owner.X && p.X < owner.X + owner.Width && p.Y >= owner.Y && p.Y < owner.Y + owner.Height));

        /// <summary>
        /// Whether hover may answer at (<paramref name="x"/>, <paramref name="y"/>) for chrome a widget paints by hand:
        /// not while an open popover claims the pointer (<see cref="WindowUiSettings.PointerClaim"/>), wherever the point
        /// is. The rule a declared node's hover fill is painted by, so the two cannot disagree.
        /// </summary>
        /// <remarks>
        /// <para>Hand-painted chrome is never a popover's content (that is declared), so under a claim it is under the
        /// backdrop or under the popover. The point is kept in the signature for the callers that have one; since 11.31 it
        /// no longer decides the answer, which used to be yes for any point inside the popover, over whatever lay under
        /// it.</para>
        /// <para>Before this a consumer kept its own prediction of "does an overlay own the pointer" beside such chrome,
        /// a list of its popovers that every new one had to be added to.</para>
        /// <para>Under a surface (<see cref="Layout.Node.IsSurface"/>) painted after the chrome, as the next node to paint
        /// would be, it is not allowed either.</para>
        /// </remarks>
        protected bool HoverAllowedAt(float x, float y) => HoverMayAnswer((x, y), inClaimantContent: false, Ui.PaintOrder);

        /// <summary>
        /// Whether <see cref="Pointer"/> hovers <paramref name="rect"/> of hand-painted chrome by the rule a declared node
        /// lights by: inside it (top/left inclusive, bottom/right exclusive) and no open popover claiming the pointer
        /// (<see cref="HoverAllowedAt"/>).
        /// </summary>
        protected bool PointerHovers(RectF32 rect) =>
            Pointer is { } p && HoverMayAnswer(p, inClaimantContent: false, Ui.PaintOrder)
            && p.X >= rect.X && p.X < rect.X + rect.Width && p.Y >= rect.Y && p.Y < rect.Y + rect.Height;

        /// <summary>
        /// Where the KEYBOARD is inside a list this widget declared — the counterpart of
        /// <see cref="Pointer"/>, and resolved the same way: against the regions the last paint
        /// registered, so the rows the arrows reach and the rows a click reaches are one list.
        /// </summary>
        /// <remarks>
        /// Drives <see cref="Layout.Node.FocusBackground"/>, and is moved by
        /// <see cref="MoveListCursor"/> / <see cref="HandleListKey"/>. A widget that never opens it is
        /// unaffected: the cursor is in no list, nothing matches, and every node keeps its ordinary
        /// background.
        /// </remarks>
        public ListCursor ListCursor { get; } = new();

        /// <summary>
        /// Moves the cursor <paramref name="delta"/> rows through the list it is in, over the rows this
        /// widget actually painted. False when it is in no list, when nothing of that list was painted,
        /// or when there is no row that way.
        /// </summary>
        /// <remarks>
        /// The walk itself is <see cref="ListCursor.Step"/>'s, and this is the pixel surface's half of
        /// it: which rows are on screen, read off the regions the last paint registered. A cell surface
        /// answers the same question from the window of rows it drew, and gets the same behaviour --
        /// which is why the rule moved onto the cursor rather than staying here, where it was one of two
        /// implementations of "where does Down go".
        /// </remarks>
        public bool MoveListCursor(int delta)
        {
            var cursor = ActiveCursor();
            if (delta == 0 || cursor is null || !cursor.IsOpen) return false;

            _clippedListRows.Clear();
            CollectClippedListRows(cursor.ListId!, _clippedListRows);
            if (!ListKeys.Move(cursor, delta, RegisteredRegions, _clippedListRows, _paintedListRows))
            {
                // Nothing in the frame can take the cursor that way. That is the end of the list only when the
                // list cannot scroll further towards it (see RevealListEdge).
                return RevealListEdge(cursor, delta);
            }

            RevealListCursor(cursor);
            return true;
        }

        /// <inheritdoc cref="IPixelWidget.RevealListEdge"/>
        public virtual bool RevealListEdge(ListCursor cursor, int delta)
        {
            ArgumentNullException.ThrowIfNull(cursor);
            if (delta == 0)
            {
                return false;
            }

            // The farthest row of the cursor's list the last paint met in a scrolled node, beyond the cursor in the
            // direction of the key. Painted or clipped, enabled or not: it is where the laid-out part of the list ends.
            ScrolledListRow? edge = null;
            foreach (var row in _scrolledListRows)
            {
                if (!cursor.Owns(row.Hit))
                {
                    continue;
                }

                var index = row.Hit.Index;
                if (cursor.Index >= 0 && (delta > 0 ? index <= cursor.Index : index >= cursor.Index))
                {
                    continue;
                }

                if (edge is not { } best || (delta > 0 ? index > best.Hit.Index : index < best.Hit.Index))
                {
                    edge = row;
                }
            }

            if (edge is not { } farthest)
            {
                return false;
            }

            var before = farthest.Scroll.Offset;
            farthest.Scroll.RevealExtent(farthest.Start, farthest.End);
            return farthest.Scroll.Offset != before;
        }

        /// <summary>
        /// The cursor the keys act on. Where the painted tree declares lists (<see cref="Layout.Node.ListOf(ListCursor, string)"/>)
        /// it is the active declared list's own cursor, by <see cref="DeclaredList.Active"/>: this widget sees
        /// no presses, so its hint is the one declared list whose cursor is already open (a press opens it),
        /// else the only list on the frame, else none. Where nothing is declared it is
        /// <see cref="ListCursor"/>, exactly as before.
        /// </summary>
        private ListCursor? ActiveCursor()
        {
            if (_declaredLists.Count == 0 || !RegionsAreCurrent) return ListCursor;

            string? openId = null;
            foreach (var list in _declaredLists)
            {
                if (!string.Equals(list.Cursor.ListId, list.ListId, StringComparison.Ordinal)) continue;
                if (openId is not null && !string.Equals(openId, list.ListId, StringComparison.Ordinal))
                {
                    openId = null;
                    break;
                }

                openId = list.ListId;
            }

            var active = DeclaredList.Active(_declaredLists, null, openId);
            if (active is null) return null;
            if (!string.Equals(active.Cursor.ListId, active.ListId, StringComparison.Ordinal))
            {
                active.Cursor.Open(active.ListId);
            }

            return active.Cursor;
        }

        // Whether the row is under this widget's cursor or under any declared list's own cursor.
        private bool CursorIsOn(HitResult? hit)
        {
            if (ListCursor.IsOn(hit)) return true;
            foreach (var list in _declaredLists)
            {
                if (list.Cursor.IsOn(hit)) return true;
            }

            return false;
        }

        /// <summary>
        /// The rows a scrolled list arranged but its viewport clipped out. They registered nothing,
        /// because a row nobody can see must not answer a press, but they are rows of the list all the
        /// same: the paint met them, declared. Without them the arrows stop dead at the last row
        /// the viewport showed, half of which could be under its edge.
        /// </summary>
        public virtual void CollectClippedListRows(string listId, List<ListCursor.PaintedRow> into)
        {
            foreach (var row in _scrolledListRows)
            {
                if (row.IsClipped && string.Equals(row.Hit.ListId, listId, StringComparison.Ordinal))
                {
                    into.Add(new ListCursor.PaintedRow(row.Hit.Index, row.IsDisabled));
                }
            }
        }

        /// <summary>
        /// Scrolls the cursor's row into view in the scrolled node the last paint met it in, minimally and
        /// clear of that node's padding. A row in no scrolled node is already wherever its host put it,
        /// and a row of a virtualised list the paint never arranged is the host's to bring into view, off
        /// <see cref="ListCursor.Moved"/>, as before.
        /// </summary>
        public virtual void RevealListRow(ListCursor cursor) => RevealListCursor(cursor);

        /// <summary>
        /// The scroll behind <see cref="RevealListRow"/>. The widget's own cursor step and its Enter call this
        /// directly, so an override of the public method changes what the router's call does and not theirs.
        /// </summary>
        private void RevealListCursor(ListCursor cursor)
        {
            foreach (var row in _scrolledListRows)
            {
                if (cursor.IsOn(row.Hit))
                {
                    row.Scroll.RevealExtent(row.Start, row.End);
                    return;
                }
            }
        }

        // Where a row sits in what its scrolled node scrolls over: its WHOLE arranged extent, not the
        // part a clip left, since bringing it into view means all of it.
        private void NoteScrolledListRow(HitResult.ListItemHit hit, bool isDisabled, bool isClipped,
            ListScrollController scroll, Rect<float> bounds)
        {
            var (start, end) = scroll.ContentExtentOf(new RectF32(bounds.X, bounds.Y, bounds.Width, bounds.Height));
            _scrolledListRows.Add(new ScrolledListRow(hit, isDisabled, isClipped, scroll, start, end));
        }

        /// <summary>
        /// Invokes the cursor's row exactly as a click on it would, handler and all. False when the
        /// cursor is in no list, when that row was not painted, or when it carries no handler, so the
        /// answer is whether the row was ACTED on and never merely whether it was found.
        /// </summary>
        /// <remarks>
        /// With no row under the cursor yet it acts on the FIRST row of the list, so Enter works before
        /// the reader has pressed an arrow — otherwise a card that deliberately opens unlit would need
        /// a press of Down to do anything at all.
        /// </remarks>
        public bool ActivateListCursor(InputModifier modifier = InputModifier.None)
        {
            var cursor = ActiveCursor();
            if (cursor is null || !cursor.IsOpen) return false;

            // The walk is ListKeys.Activate's: Enter's own handler where the row declared one (Enter pins
            // the target, a click merely selects it), a disabled row refusing, and a row with NEITHER
            // handler answering false, so a host forwarding the key still reaches its own binding.
            _clippedListRows.Clear();
            CollectClippedListRows(cursor.ListId!, _clippedListRows);
            return ListKeys.Activate(cursor, modifier, RegisteredRegions, _clippedListRows, _paintedListRows,
                () => RevealListCursor(cursor));
        }

        /// <summary>
        /// The whole keyboard contract of a declared list: Up and Down move, Enter acts. False for
        /// anything else, so a host forwards a key and lets what it does not claim through, and false
        /// for Enter over a row that carries no handler, which is the same rule: nothing was acted on,
        /// so the key is still the host's to answer.
        /// </summary>
        /// <remarks>
        /// Escape is deliberately NOT here. Closing is the widget's own business — a menu dismisses, a
        /// panel may commit, a nested list may only step out one level — and a shared answer would be
        /// wrong for most of them.
        /// <para>
        /// Where several lists are declared and none is open or alone on the frame (a reader who pressed in
        /// both), this widget cannot tell which list the keys mean, so it answers false and the key stays the
        /// host's. <see cref="InputRouter"/> knows the last pressed list and steps that one, so it is the
        /// router that resolves the ambiguity, never this method guessing.
        /// </para>
        /// </remarks>
        public bool HandleListKey(InputKey key, InputModifier modifier = InputModifier.None) => key switch
        {
            InputKey.Up => MoveListCursor(-1),
            InputKey.Down => MoveListCursor(1),
            InputKey.Enter => ActivateListCursor(modifier),
            _ => false,
        };

        /// <summary>
        /// Registers a clickable region with an optional direct click handler, and an optional press
        /// handler that is told WHERE the press landed and may claim the drag that follows
        /// (<see cref="Layout.Node.OnPress"/>).
        /// </summary>
        protected void RegisterClickable(float x, float y, float w, float h, HitResult result,
            Action<InputModifier>? onClick = null, CursorKind? cursor = null,
            Func<PointerPress, DragCapture?>? onPress = null, bool focusOnOpen = false)
            => RegisterClickable(new ClickableRegion(x, y, w, h, result, onClick, cursor)
            {
                OnPress = onPress,
                FocusOnOpen = focusOnOpen
            });

        /// <summary>
        /// Registers an already-built region, for the paths that state more than the shorthand above
        /// covers -- a tooltip, a scroll target, a disabled row. This is the path
        /// <see cref="PaintLayout(ImmutableArray{Layout.ArrangedNode{float}}, string?, DesignScale?, Action{Layout.Content.Fill, RectF32}?)"/>
        /// takes, since a node can declare all of them at once.
        /// </summary>
        protected void RegisterClickable(in ClickableRegion region)
        {
            var r = region;
            if (HitClip is { } hc)
            {
                // A region is trimmed to the caller's clip, and one wholly outside it is not registered, so
                // what is clipped from the drawing cannot answer a press either.
                var l = Math.Max(r.X, hc.X);
                var t = Math.Max(r.Y, hc.Y);
                var rr = Math.Min(r.X + r.Width, hc.X + hc.Width);
                var b = Math.Min(r.Y + r.Height, hc.Y + hc.Height);
                if (!(rr > l) || !(b > t)) return;
                r = r with { X = l, Y = t, Width = rr - l, Height = b - t };
            }
            _tracker.Register(r);
            Renderer.NoteRegion(r);
        }

        /// <summary>
        /// While set, every region registered is intersected with this rect (surface pixels) and dropped when
        /// wholly outside it. A host sets it around a paint that it has also clipped with
        /// <see cref="Renderer{TSurface}.PushClip"/>, so drawing and hit areas follow one rect. Null (the default)
        /// leaves registration as it was.
        /// <para>
        /// Only click regions (what goes through <see cref="RegisterClickable(in ClickableRegion)"/>) are trimmed. A
        /// drag capture that a press inside the rect began follows the pointer past it until release, and a scrolled
        /// list keeps its scroll offset and kept extents whatever part of it the rect cuts; neither is clipped here.
        /// </para>
        /// </summary>
        protected RectF32? HitClip { get; set; }

        /// <summary>Registers a region that only states a cursor -- a card, a bar -- with no action.</summary>
        protected void RegisterCursor(float x, float y, float w, float h, CursorKind cursor)
            => RegisterClickable(new ClickableRegion(x, y, w, h, new HitResult.ChromeHit(), null, cursor));

        /// <summary>
        /// The scroll controller of the innermost region under the point that declared one
        /// (<see cref="Layout.Node.Scroll"/>), or null where nothing there scrolls.
        /// </summary>
        /// <remarks>
        /// The answer to "whose wheel is this", asked of the region list rather than of every list in
        /// turn. Innermost = last registered, since the painter emits parent before child, which is the
        /// same top-most rule the hit test uses -- a list inside a panel that also scrolls takes the
        /// wheel, as it should. Until the router exists a consumer calls this from its own scroll branch;
        /// after it, the router does.
        /// <para>
        /// Virtual for the reason <see cref="HitTest"/> is: a composite's children register on their own
        /// trackers, so asking only the composite would leave every list they declared unable to take a
        /// wheel.
        /// </para>
        /// </remarks>
        public virtual ListScrollController? ScrollTargetAt(float x, float y)
        {
            if (!RegionsAreCurrent)
            {
                return null;
            }

            var regions = _tracker.Regions;
            for (var i = regions.Length - 1; i >= 0; i--)
            {
                var r = regions[i];
                if (!(x >= r.X && x < r.X + r.Width && y >= r.Y && y < r.Y + r.Height))
                {
                    continue;
                }

                if (r.Scroll is { } scroll)
                {
                    return scroll;
                }

                // Nothing painted before a surface gets the wheel (Layout.Node.IsSurface).
                if (r.IsSurface)
                {
                    return null;
                }
            }
            return null;
        }

        /// <summary>
        /// A colour half way to the background it is drawn on: how this library greys something out.
        /// </summary>
        /// <remarks>
        /// Halved toward the background rather than made translucent, because these things are drawn
        /// over an opaque panel and a translucent colour reads as a different shade per theme -- and per
        /// what happens to be behind it, which is not a property of the control. Alpha is kept, so a
        /// caller that was already drawing translucent stays as translucent as it was.
        /// <para>
        /// One helper because the rule outlived the place it was written. It began as the disabled row of
        /// <c>RenderDropdownMenu</c> (deleted in 10.0, the menu being a declared tree now) and is
        /// <see cref="PaintLayout(ImmutableArray{Layout.ArrangedNode{float}}, PixelMeasureContext{TSurface}, Action{Layout.Content.Fill, RectF32}?)"/>'s
        /// <see cref="Layout.Node.DisabledReason"/> today, which generalises it to any node. Two copies of
        /// one rule is two greys that can drift apart on the same screen.
        /// </para>
        /// </remarks>
        protected static RGBAColor32 DimTowards(RGBAColor32 color, RGBAColor32 background)
            => TextInputColors.HalfWay(color, background);

        /// <summary>
        /// Registers a text input field — renders it and registers the clickable region.
        /// </summary>
        /// <param name="focusOnOpen">The field asked for the keyboard as it appeared; reported on the region
        /// so the request can be answered after the frame is painted. See
        /// <see cref="Layout.Content.TextInput.FocusOnOpen"/>.</param>
        protected void RenderTextInput(TextInputState state, int x, int y, int width, int height, string fontPath,
            float fontSize, TextInputColors? colors = null, float leadingRoom = 0f, bool focusOnOpen = false)
        {
            // The widget's own fallback chain goes in, so a field displays anything the app can display.
            // Nothing else reaches inside a field: the layout painter splits TEXT LEAVES per coverage run,
            // and a field's content is not a leaf.
            var caret = TextInputRenderer.Render(Renderer, state, x, y, width, height, fontPath, fontSize,
                CaretBlink.IsVisible(Ui.CaretPhase), colors, FontFallback, leadingRoom);
            if (state.IsActive)
            {
                Ui.CaretRect = caret;
            }
            // A field is where text is edited, so the I-beam comes with it rather than being arranged for
            // separately by whatever happens to enclose it. The geometry travels with the hit so a click can
            // be resolved to a character without anyone re-deriving where the text began -- see
            // TextInputGeometry.
            // An unfocused field that ended its value in an ellipsis gives the whole of it as hover text.
            RegisterClickable(new ClickableRegion(x, y, width, height,
                new HitResult.TextInputHit(state, new TextInputGeometry(x, fontPath, fontSize, leadingRoom)),
                null, CursorKind.Text)
            {
                FocusOnOpen = focusOnOpen,
                Tooltip = state.IdleCutText,
            });
        }

        /// <summary>
        /// A field inside a disabled node (<see cref="Layout.Node.DisabledReason"/>): drawn at rest, and registered as
        /// no field at all. A press, Tab, a shortcut and <see cref="Layout.Content.TextInput.FocusOnOpen"/> all find a
        /// field through its <see cref="HitResult.TextInputHit"/>, so without one none of them can give it the
        /// keyboard, and a field that had the keyboard when it was disabled is blurred after the frame
        /// (<see cref="TextInputFocus.BlurIfUnpainted"/>). Its rect still swallows a press, as every disabled hit does.
        /// </summary>
        /// <param name="colors">The field's colours, already dimmed.</param>
        /// <param name="says">What hovering the field's node says: its own tooltip or disabled reason, else that of
        /// the nearest node it stands in that states one. This rect lies over the
        /// node's, so a value too long for the box, which is given whole on hover, is given with this on the line under
        /// it.</param>
        private void RenderDisabledTextInput(TextInputState state, RectF32 rect, string fontPath, float fontSize,
            TextInputColors colors, float leadingRoom, string? says)
        {
            var (x, y, width, height) = PixelBoxOf(rect.X, rect.Y, rect.Width, rect.Height);
            TextInputRenderer.Render(Renderer, state, x, y, width, height, fontPath, fontSize,
                caretVisible: false, colors, FontFallback, leadingRoom);
            RegisterClickable(new ClickableRegion(x, y, width, height, new HitResult.ChromeHit(), null, null)
            {
                Tooltip = state.IdleCutText is not { } whole ? null : says is null ? whole : $"{whole}\n{says}",
                IsDisabled = true,
                DisabledField = state,
            });
        }

        /// <summary>
        /// Registers a multi-line editor -- renders it through <see cref="TextEditorRenderer"/> and registers its
        /// <see cref="HitResult.TextEditorHit"/>, with the wheel controller while the text overflows the box.
        /// </summary>
        /// <param name="lineHeight">One visual line, in surface pixels: what the engine measured the box with.</param>
        /// <param name="scale">The design scale the tree was arranged with, which the wheel controller counts in.</param>
        /// <param name="focusOnOpen">The editor asked for the keyboard as it appeared; see
        /// <see cref="Layout.Content.TextEditor.FocusOnOpen"/>.</param>
        protected void RenderTextEditor(TextEditorState state, int x, int y, int width, int height, string fontPath,
            float fontSize, float lineHeight, DesignScale scale, TextInputColors? colors = null, bool focusOnOpen = false)
        {
            var caret = TextEditorRenderer.Render(Renderer, state, x, y, width, height, fontPath, fontSize, lineHeight,
                CaretBlink.IsVisible(Ui.CaretPhase), colors, FontFallback);
            if (state.IsActive)
            {
                Ui.CaretRect = caret;
            }

            RegisterClickable(new ClickableRegion(x, y, width, height,
                new HitResult.TextEditorHit(state, new TextEditorGeometry(x, y, fontPath, fontSize)),
                null, CursorKind.Text)
            {
                FocusOnOpen = focusOnOpen,
                Scroll = EditorWheel(state, x, y, width, height, fontSize, lineHeight, scale),
            });
        }

        /// <summary>
        /// An editor inside a disabled node: as <see cref="RenderDisabledTextInput"/>, no field to the router. The
        /// wheel still turns a text longer than its box, since that is how the rest of it is read.
        /// </summary>
        private void RenderDisabledTextEditor(TextEditorState state, int x, int y, int width, int height, string fontPath,
            float fontSize, float lineHeight, DesignScale scale, TextInputColors colors)
        {
            TextEditorRenderer.Render(Renderer, state, x, y, width, height, fontPath, fontSize, lineHeight,
                caretVisible: false, colors, FontFallback);
            RegisterClickable(new ClickableRegion(x, y, width, height, new HitResult.ChromeHit(), null, null)
            {
                IsDisabled = true,
                DisabledField = state,
                Scroll = EditorWheel(state, x, y, width, height, fontSize, lineHeight, scale),
            });
        }

        /// <summary>The wheel controller of an editor just drawn, or null while its text fits.</summary>
        private static ListScrollController? EditorWheel(TextEditorState state, int x, int y, int width, int height,
            float fontSize, float lineHeight, DesignScale scale)
        {
            // The wheel belongs to the editor only while there is something to scroll: a box that fits leaves it to
            // the pane behind it. Bound over the whole box, which is what the controller tests the pointer against,
            // so the content it is told about carries the two paddings: its furthest offset is then the text's.
            var vp = (int)TextEditorRenderer.VerticalPadding(fontSize);
            return state.VisualLayout is { } layout && layout.ContentHeight > height - vp * 2 + 1f
                ? state.BindWheel(new RectF32(x, y, width, height), layout.ContentHeight + vp * 2, lineHeight, scale)
                : null;
        }

        /// <summary>
        /// Which character of <paramref name="hit"/>'s field a pointer at <paramref name="pointerX"/> is
        /// over, measured through this widget's own renderer and fallback chain -- the same pair that
        /// painted it, so the answer cannot disagree with where the caret was drawn.
        /// </summary>
        /// <remarks>
        /// The pixel host's half of <see cref="TextInputInteraction.HandlePointer"/>, which takes the index
        /// this returns. Feed it the press position in the same space the regions were registered in.
        /// </remarks>
        public int CaretIndexAt(HitResult.TextInputHit hit, float pointerX)
            => TextInputRenderer.CaretIndexAt(
                Renderer, hit.Input, hit.Painted.X, hit.Painted.FontFamily ?? "", hit.Painted.FontSize,
                pointerX, FontFallback, hit.Painted.LeadingRoom);

        /// <summary>
        /// Where the focused field's caret was drawn, from <see cref="WindowUiSettings.CaretRect"/>.
        /// </summary>
        /// <remarks>
        /// On the widget as a convenience for the common case where a host holds one; it is the WINDOW's
        /// value, so a host whose fields sit in several widgets asks the context and does not have to know
        /// which of them painted the focused one.
        /// </remarks>
        public RectInt CaretRect => Ui.CaretRect;

        /// <summary>
        /// Arranged-rect overload of
        /// <see cref="RenderTextInput(TextInputState,int,int,int,int,string,float,TextInputColors?,float,bool)"/> for layout-driven
        /// callers that hold a float <see cref="RectF32"/> (a Fill leaf's arranged bounds) rather than
        /// integer pixel positions. Goes to whole pixels once here -- the text-input renderer is
        /// integer-grid (RectInt) internally -- so call sites stop repeating the four-way (int) cast.
        /// </summary>
        protected void RenderTextInput(TextInputState state, RectF32 rect, string fontPath, float fontSize,
            TextInputColors? colors = null, float leadingRoom = 0f, bool focusOnOpen = false)
        {
            var (x, y, width, height) = PixelBoxOf(rect.X, rect.Y, rect.Width, rect.Height);
            RenderTextInput(state, x, y, width, height, fontPath, fontSize, colors, leadingRoom, focusOnOpen);
        }

        // -------------------------------------------------------------------------------------------------
        // TrackSlider -- the one horizontal press/drag/release track (WB / wavelet / scrub / ...).
        //
        // A horizontal track (unfilled bar + played/value fill + a draggable handle) plus a cursor-X ->
        // fraction mapping against a captured hit-band rect. Generic: the track + handle colours arrive as a
        // TrackSliderChrome, the accent fill + fraction + geometry + hit payload per call, and the scale maps
        // the bar/handle thickness (the only DPI-dependent bit). Consumers pass their own chrome so no widget
        // re-triplicates the bar/fill/handle/clamp math or the drag arithmetic.
        // -------------------------------------------------------------------------------------------------

        /// <summary>
        /// Draws one horizontal track slider and registers its drag hit-band. <paramref name="frac"/> is the
        /// normalised fill/handle position in [0, 1]. <paramref name="barCenterY"/> is the vertical centre of
        /// the thin track bar; the draggable handle is a <paramref name="handleH"/>-tall marker at
        /// <paramref name="handleY"/>. <paramref name="hitBand"/> is the full press/drag region (its X/Width
        /// drive the cursor-X -> value mapping in <see cref="TrackFrac"/>; the caller also stores it in the
        /// slider's track-rect field for that drag). <paramref name="chrome"/> supplies the unfilled-track +
        /// handle colours; <paramref name="fillColor"/> is the per-slider accent; <paramref name="scale"/>
        /// scales the bar/handle thickness.
        /// </summary>
        protected void DrawTrackSlider(float trackX, float trackW, float barCenterY, float handleY,
            float handleH, float frac, RGBAColor32 fillColor, RectF32 hitBand, HitResult hit,
            TrackSliderChrome chrome, DesignScale? scale = null)
        {
            DrawTrackSliderVisual(trackX, trackW, barCenterY, handleY, handleH, frac, fillColor, chrome, scale, null);
            RegisterClickable(hitBand.X, hitBand.Y, hitBand.Width, hitBand.Height, hit);
        }

        /// <summary>
        /// The bar/fill/handle drawing above <see cref="DrawTrackSlider(float,float,float,float,float,float,RGBAColor32,RectF32,HitResult,TrackSliderChrome,DesignScale?)"/>
        /// and a <see cref="Layout.Content.Slider"/> leaf both paint through, so there is exactly one place
        /// a track slider's geometry is computed regardless of how the region around it gets registered.
        /// Registers nothing itself: the two callers state their own region, a plain hit for the
        /// hand-painted overload above and one carrying <see cref="Layout.Node.OnPress"/> for the declared
        /// leaf (<see cref="PaintLayout(System.Collections.Immutable.ImmutableArray{Layout.ArrangedNode{float}},PixelMeasureContext{TSurface},System.Action{Layout.Content.Fill,RectF32}?)"/>).
        /// </summary>
        private void DrawTrackSliderVisual(float trackX, float trackW, float barCenterY, float handleY,
            float handleH, float frac, RGBAColor32 fillColor, TrackSliderChrome chrome, DesignScale? scale,
            (RGBAColor32 Ring, float RingWidth)? roundThumb)
        {
            var s = (scale ?? Scale).OrOne();
            // A bar thickness runs across the track and a handle width along it, but both are the same
            // design units and neither is axis-specific; the axis-free mapping is what they mean.
            //
            // The number is Content.Slider.TrackHeight and not a literal, because the ENGINE measures a
            // slider leaf's intrinsic height from that same constant. Two 6s, one here and one in
            // Engine.MeasureContent, are free to drift into a leaf whose arranged row is not the height of
            // the bar drawn in it, which is the defect this whole line of work exists to remove.
            //
            // The pixel floor stays HERE and is deliberately not pushed into the measure. It is a minimum
            // VISIBLE thickness, so it means something on a GPU surface and nothing on a cell surface,
            // where four cells would be an absurd slider; MeasureContent is generic over the surface and
            // must not carry a pixel rule. The two therefore disagree below a design scale of about 0.67,
            // where this floors at 4 and the intrinsic does not: the bar then paints a little outside a row
            // sized to the intrinsic. Left as is, since a slider is Star-width chrome that is given a row
            // height in practice, and the alternative is a pixel constant in a generic measure.
            var barH = MathF.Max(4f, s.ToSurface(Layout.Content.Slider.TrackHeight));
            var handleW = MathF.Max(4f, s.ToSurface(Layout.Content.Slider.TrackHeight));

            var barY = barCenterY - barH / 2f;
            FillRect(trackX, barY, trackW, barH, chrome.TrackBackground);
            FillRect(trackX, barY, trackW * frac, barH, fillColor);

            // Handle marker; guard the clamp's upper bound for a sliver-thin track (trackW < handleW would
            // make Math.Clamp's max < min and throw -- the minimize-to-sliver crash).
            if (roundThumb is { } round)
            {
                // A round thumb is as wide as the row is tall: a disc of the handle colour inside a ring.
                var radius = handleH / 2f;
                var cx = Math.Clamp(trackX + trackW * frac, trackX + MathF.Min(radius, trackW / 2f), trackX + MathF.Max(trackW - radius, trackW / 2f));
                var cy = handleY + radius;
                FillCircle(cx, cy, radius, round.Ring);
                FillCircle(cx, cy, MathF.Max(0f, radius - s.ToSurface(round.RingWidth)), chrome.Handle);
                return;
            }

            var handleMax = MathF.Max(trackX, trackX + trackW - handleW);
            var handleX = Math.Clamp(trackX + trackW * frac - handleW / 2f, trackX, handleMax);
            FillRect(handleX, handleY, handleW, handleH, chrome.Handle);
        }

        /// <summary>
        /// Arms a <see cref="Layout.Content.Slider"/> leaf's drag: the press itself, and every move until
        /// release, map their X through <see cref="TrackFrac"/> onto <paramref name="state"/>'s
        /// <see cref="SliderState.Value"/> (see <see cref="ApplySliderValueAt"/>). Applying it on the press
        /// too, and not only on a subsequent move, is what makes a plain click jump the handle to where it
        /// landed rather than requiring a drag to go anywhere, the behaviour every existing hand-painted
        /// track slider's own mouse-down already gives it.
        /// </summary>
        private static DragCapture BeginSliderDrag(SliderState state, RectF32 track, PointerPress press)
        {
            ApplySliderValueAt(state, track, press.X);
            return new DragCapture(
                onMove: move => ApplySliderValueAt(state, track, move.X),
                onRelease: release => ApplySliderValueAt(state, track, release.X));
        }

        /// <summary>
        /// One pointer X, mapped through <see cref="TrackFrac"/> onto <paramref name="track"/> and then
        /// onto <paramref name="state"/>'s range: rounded to <see cref="SliderState.Step"/> where it is
        /// non-zero, clamped back to [<see cref="SliderState.Min"/>, <see cref="SliderState.Max"/>] (a
        /// caller may state them in either order, and stepping can overshoot the edge it rounded toward),
        /// written to <see cref="SliderState.Value"/> and handed to <see cref="SliderState.OnChanged"/>.
        /// </summary>
        private static void ApplySliderValueAt(SliderState state, RectF32 track, float x)
        {
            var frac = TrackFrac(track, x);
            var span = state.Max - state.Min;
            var raw = state.Min + frac * span;
            var stepped = state.Step > 0f
                ? state.Min + MathF.Round((raw - state.Min) / state.Step) * state.Step
                : raw;
            var lo = MathF.Min(state.Min, state.Max);
            var hi = MathF.Max(state.Min, state.Max);
            var value = Math.Clamp(stepped, lo, hi);

            state.Value = value;
            state.OnChanged?.Invoke(value);
        }

        /// <summary>
        /// Convenience overload: the thin track bar is centred vertically within the handle band
        /// [<paramref name="handleY"/>, handleY + <paramref name="handleH"/>] -- the common case where the
        /// bar runs through the middle of the handle (so the caller passes the handle band once, not the
        /// handle band AND a separate bar centre). Use the <c>barCenterY</c> overload only when the bar and
        /// handle occupy different vertical bands, e.g. a scrub bar centred on a taller strip while the
        /// handle spans a shorter content row.
        /// </summary>
        protected void DrawTrackSlider(float trackX, float trackW, float handleY, float handleH, float frac,
            RGBAColor32 fillColor, RectF32 hitBand, HitResult hit, TrackSliderChrome chrome, DesignScale? scale = null) =>
            DrawTrackSlider(trackX, trackW, handleY + handleH / 2f, handleY, handleH, frac,
                fillColor, hitBand, hit, chrome, scale);

        /// <summary>
        /// Maps a cursor X onto a fraction in [0, 1] across <paramref name="track"/> (the captured hit-band).
        /// The single drag-math primitive behind every track slider's Update* handler.
        /// </summary>
        protected static float TrackFrac(RectF32 track, float px)
            => track.Width <= 0f ? 0f : Math.Clamp((px - track.X) / track.Width, 0f, 1f);

        /// <summary>
        /// Renders a button and registers the clickable region with an optional direct handler.
        /// </summary>
        protected void RenderButton(string label, float x, float y, float w, float h, string fontPath, float fontSize,
            RGBAColor32 bgColor, RGBAColor32 textColor, string action, Action<InputModifier>? onClick = null)
        {
            FillRect(x, y, w, h, bgColor);
            DrawText(label.AsSpan(), fontPath, x, y, w, h, fontSize, textColor, TextAlign.Center, TextAlign.Center);
            RegisterClickable(x, y, w, h, new HitResult.ButtonHit(action), onClick);
        }

        /// <summary>
        /// The width <see cref="DrawText(ReadOnlySpan{char}, string, float, float, float, float, float, RGBAColor32, TextAlign, TextAlign)"/>
        /// gives a run that holds an emoji where this widget declares an <see cref="EmojiFontPath"/>: the text face and
        /// the emoji face summed run by run (<c>EmojiRuns</c>, #424). Any other run is measured in <paramref name="fontPath"/>
        /// alone, as these helpers always did (a run the resolver has to split by coverage is not measured here).
        /// </summary>
        internal float MeasureWithEmoji(ReadOnlySpan<char> text, string fontPath, float fontSize)
            => EmojiFontPath is { } emoji && EmojiRuns.Applies(emoji, fontPath, text)
                && (FontFallback is null || FontFallback.PrimaryCoversAll(text))
                ? EmojiRuns.Measure(Renderer, text, fontPath, emoji, fontSize)
                : Renderer.MeasureText(text, fontPath, fontSize).Width;

        /// <summary>
        /// Measures text width for button sizing: in <paramref name="fontPath"/> and, where this widget declares an
        /// <see cref="EmojiFontPath"/>, the emoji face, run by run (see <see cref="MeasureWithEmoji"/>). A run the
        /// <see cref="FontFallback"/> resolver must split by coverage is measured in <paramref name="fontPath"/> alone.
        /// </summary>
        protected float MeasureButtonWidth(string label, string fontPath, float fontSize, float padding)
        {
            return MeasureWithEmoji(label.AsSpan(), fontPath, fontSize) + padding * 2f;
        }

        /// <summary>
        /// Measures the width of a shared value column sized to fit the widest of <paramref name="values"/>
        /// (plus <paramref name="horizontalPadding"/> on each side), clamped to
        /// [<paramref name="minWidth"/>, <paramref name="maxWidth"/>]. Intended for "[-] value [+]" stepper
        /// rows so every row aligns in one column and long values neither clip nor collide with the buttons.
        /// <paramref name="maxWidth"/> is floored to <paramref name="minWidth"/>, so a cramped panel collapses
        /// to the minimum rather than going negative. When no font is available (e.g. headless tests) the text
        /// cannot be measured, so <paramref name="minWidth"/> is returned unchanged.
        /// </summary>
        protected float MeasureValueColumnWidth(
            IReadOnlyList<string> values, string fontPath, float fontSize,
            float minWidth, float maxWidth, float horizontalPadding)
        {
            var clampMax = Math.Max(minWidth, maxWidth);

            if (string.IsNullOrEmpty(fontPath))
            {
                return Math.Min(minWidth, clampMax);
            }

            var width = minWidth;
            for (var i = 0; i < values.Count; i++)
            {
                var value = values[i];
                if (string.IsNullOrEmpty(value))
                {
                    continue;
                }

                var measured = MeasureWithEmoji(value.AsSpan(), fontPath, fontSize) + horizontalPadding * 2f;
                if (measured > width)
                {
                    width = measured;
                }
            }

            return Math.Min(width, clampMax);
        }

        /// <summary>
        /// The largest size at or below <paramref name="preferred"/> at which <paramref name="text"/> measures
        /// no wider than <paramref name="maxWidth"/> — <see cref="TextTrim.Shrink"/> for the draw helpers, which
        /// take a rect and a size directly rather than a <see cref="Layout.Node"/> tree.
        ///
        /// <para>Needed because <see cref="DrawText(ReadOnlySpan{char}, string, float, float, float, float, float, RGBAColor32, TextAlign, TextAlign)"/> does not bound a run to the rect it is handed: it starts
        /// at the edge and keeps going, so an over-long label draws over whatever shares its strip. Inside a
        /// layout tree the painter now does this for you from the run's own
        /// <see cref="Layout.Content.Text.Trim"/>; this is the same fit for the hand-placed paths — a status
        /// bar, a two-ended strip either side of a camera cutout, a column header beside a button.</para>
        ///
        /// <para>Measured with the widget's <see cref="FontPath"/> and <see cref="FontFallback"/>, so the width
        /// is the one <see cref="DrawText(ReadOnlySpan{char}, string, float, float, float, float, float, RGBAColor32, TextAlign, TextAlign)"/> will actually produce. Sizes are in drawing units, like every
        /// other <c>fontSize</c> on this type.</para>
        /// </summary>
        /// <param name="text">The run that has to fit.</param>
        /// <param name="preferred">The size it wants; never exceeded.</param>
        /// <param name="maxWidth">Space available. Zero or negative is "unconstrained" and returns
        /// <paramref name="preferred"/> — nothing is known about the space, so nothing is given up.</param>
        /// <param name="minFontSize">Floor, below which overflowing visibly beats shrinking further.</param>
        protected float FitFontSize(ReadOnlySpan<char> text, float preferred, float maxWidth,
            float minFontSize = TextFit.DefaultMinFontSize)
            => FitFontSize(text, FontPath, preferred, maxWidth, minFontSize);

        /// <summary>
        /// <see cref="FitFontSize(ReadOnlySpan{char}, float, float, float)"/> measured with an explicit font —
        /// for a widget that draws a run in a face other than its own <see cref="FontPath"/> (a symbol or
        /// emoji face, a second UI font). The widget's <see cref="FontFallback"/> still applies, matching
        /// <see cref="DrawText(ReadOnlySpan{char}, string, float, float, float, float, float, RGBAColor32, TextAlign, TextAlign)"/>.
        /// </summary>
        protected float FitFontSize(ReadOnlySpan<char> text, string fontPath, float preferred, float maxWidth,
            float minFontSize = TextFit.DefaultMinFontSize)
            => TextFit.ShrinkToWidth(Renderer, text, fontPath, FontFallback, EmojiFontPath, preferred, maxWidth, minFontSize);

        /// <inheritdoc/>
        /// <remarks>Empty on a frame this widget did not draw, so Tab never reaches a field that is not on
        /// screen — the same rule <see cref="TextInputFocus.BlurIfUnpainted"/> applies to the focus itself.</remarks>
        public virtual List<TextInputState> GetRegisteredTextInputs()
        {
            var inputs = new List<TextInputState>();
            CollectRegisteredTextInputs(inputs);
            return inputs;
        }

        /// <inheritdoc/>
        /// <remarks>Nothing on a frame this widget did not draw, as <see cref="GetRegisteredTextInputs"/>.</remarks>
        public virtual void CollectRegisteredTextInputs(List<TextInputState> into)
        {
            ArgumentNullException.ThrowIfNull(into);
            if (RegionsAreCurrent)
            {
                _tracker.CollectTextInputs(into);
            }
        }

        /// <summary>
        /// Returns a snapshot of this widget's clickable regions from the last render pass.
        /// Surfaces the per-frame region set for the debug inspector (region bounds + role/label).
        /// </summary>
        /// <remarks>Empty on a frame this widget did not draw: the inspector's picture of the screen must
        /// not include a widget the host stopped painting.</remarks>
        public ClickableRegion[] GetRegisteredRegions()
            => RegionsAreCurrent ? _tracker.GetRegisteredRegions() : [];

        /// <summary>
        /// This widget's own regions from the frame it last painted, without the copy
        /// <see cref="GetRegisteredRegions"/> makes — so a widget can answer a question about its layout
        /// by READING what it registered rather than by deriving the geometry a second time.
        /// </summary>
        /// <remarks>
        /// The alternative is a parallel cache filled in the draw loop, which is the exact shape that lets
        /// draw and hit drift apart. Render-thread only, and empty on a frame this widget did not draw.
        /// </remarks>
        protected ReadOnlySpan<ClickableRegion> RegisteredRegions
            => RegionsAreCurrent ? _tracker.Regions : default;

        /// <summary>
        /// Returns the arranged <see cref="Layout.ArrangedNode{T}"/> nodes this widget painted via the
        /// layout DSL since the last <c>BeginFrame</c> (each carries its tree <see cref="Layout.ArrangedNode{T}.Depth"/>),
        /// or empty when the widget draws without the layout DSL. Read by damage-based repaint to diff
        /// against the previous frame, and by the DEBUG inspector's describe_layout to surface the full
        /// tree (not just the clickable subset). Render-thread only.
        /// </summary>
        public IReadOnlyList<Layout.ArrangedNode<float>> GetCapturedLayout()
            => RegionsAreCurrent && _capturedLayout is { } captured ? captured : [];

        /// <inheritdoc/>
        /// <remarks>
        /// Virtual for the reason <see cref="HitTest"/> is: a composite draws its children into the same
        /// surface, but their regions are on THEIR trackers, so a router asking only the composite would
        /// silently miss every control they registered.
        /// </remarks>
        public virtual void CollectPaintedRegions(List<ClickableRegion> into)
        {
            ArgumentNullException.ThrowIfNull(into);
            into.AddRange(RegisteredRegions);
        }

        /// <inheritdoc/>
        /// <remarks>Virtual for the same reason <see cref="CollectPaintedRegions"/> is.</remarks>
        public virtual void CollectPaintedNodes(List<Layout.ArrangedNode<float>> into)
        {
            ArgumentNullException.ThrowIfNull(into);
            into.AddRange(GetCapturedLayout());
        }

        /// <inheritdoc/>
        /// <remarks>Null on a frame this widget did not draw — see <see cref="WindowUiSettings.FrameId"/>.</remarks>
        public virtual HitResult? HitTest(float x, float y) => RegionsAreCurrent ? _tracker.HitTest(x, y) : null;

        /// <summary>The cursor stated by the topmost region under the point, or null if none had a
        /// view — see <see cref="CursorKind"/> for why this is asked of the regions rather than
        /// computed from geometry by the host.</summary>
        public virtual CursorKind? HitTestCursor(float x, float y)
            => RegionsAreCurrent ? _tracker.HitTestCursor(x, y) : null;

        /// <summary>
        /// Handles an input event. Returns true if consumed.
        /// Override in tabs to pattern match on <see cref="InputEvent"/> subtypes.
        /// </summary>
        public virtual bool HandleInput(InputEvent evt) => false;

        // --- Declarative layout (Layout.Node tree -> arrange -> paint + auto-bind clicks) ---

        /// <summary>
        /// Arranges a declarative <see cref="Layout.Node"/> tree into <paramref name="bounds"/> using this
        /// widget's renderer as the text-width oracle. Returns the flat pre-order arranged tree (also handy
        /// for inspection / custom hit-testing). <paramref name="fontPath"/> defaults to the widget's
        /// <see cref="FontPath"/> and <paramref name="scale"/> to its <see cref="Scale"/>; pass an
        /// explicit value only to override (e.g. <c>scale: DesignScale.One</c> for a tree whose sizes are already
        /// device pixels).
        /// </summary>
        protected ImmutableArray<Layout.ArrangedNode<float>> ArrangeLayout(Layout.Node root, RectF32 bounds, string? fontPath = null, DesignScale? scale = null)
            => ArrangeLayout(root, bounds, DefaultContext(fontPath, scale));

        /// <summary>
        /// The measure context the scalar overloads use: the widget's font, DPI scale and
        /// <see cref="FontFallback"/>. Threading the resolver through here is what lets a consumer set it
        /// once on the widget and have measure and paint both honour it.
        /// </summary>
        /// <summary>
        /// How big <paramref name="root"/> would be in <paramref name="available"/>, measured through
        /// this widget's own font, scale and fallback chain -- so a box can BE the measurement of its
        /// content instead of a sum of the constants its body happens to draw with.
        /// </summary>
        /// <remarks>
        /// <see cref="Layout.Engine.Measure{T}"/> has always been public and there was no seam for it
        /// here, so a widget wanting one built a <see cref="PixelMeasureContext{TSurface}"/> by hand --
        /// which is a second statement of the font and the scale, free to disagree with the one arrange
        /// and paint share. That is the whole distance between a popover whose box is measured and the
        /// dozens of hand-summed ones beside it.
        /// </remarks>
        protected Layout.Size<float> MeasureLayout(Layout.Node root, Layout.Size<float> available,
            string? fontPath = null, DesignScale? scale = null)
            => Layout.Engine.Measure(root, available, DefaultContext(fontPath, scale));

        /// <summary>
        /// The measure context this widget's layout helpers build for themselves, so measure, arrange and
        /// paint can be handed ONE instance rather than three that agree by hand.
        /// </summary>
        /// <remarks>
        /// Pass the result to the context-taking overloads of <see cref="ArrangeLayout(Layout.Node, RectF32, PixelMeasureContext{TSurface})"/>
        /// and <see cref="PaintLayout(ImmutableArray{Layout.ArrangedNode{float}}, PixelMeasureContext{TSurface}, Action{Layout.Content.Fill, RectF32}?)"/>.
        /// It also reuses one scratch buffer for the fallback run split, so measuring a tree several
        /// times through one context stays off the allocator.
        /// </remarks>
        protected PixelMeasureContext<TSurface> MeasureContext(string? fontPath = null, DesignScale? scale = null)
            => DefaultContext(fontPath, scale);

        private PixelMeasureContext<TSurface> DefaultContext(string? fontPath, DesignScale? scale)
            => new(Renderer, fontPath ?? FontPath, (scale ?? Scale).X, (scale ?? Scale).Y)
            {
                Fallback = FontFallback,
                // An explicitly-set face wins over the chain's emoji role (a caller naming one specifically
                // should be obeyed); null falls through to the role, so a widget that sets only a chain
                // still has an emoji face. In practice they agree here, because the chain is BUILT from
                // this same path.
                EmojiFontPath = EmojiFontPath,
                BoldFontPath = Ui.BoldFontPath,
                MonoFontPath = Ui.MonoFontPath,
                MonoBoldFontPath = Ui.MonoBoldFontPath,
            };

        /// <summary>
        /// <see cref="ArrangeLayout(Layout.Node, RectF32, string?, DesignScale?)"/> with an explicit measure
        /// context — for a tree authored in another unit convention (e.g.
        /// <see cref="PixelMeasureContext{TSurface}.CellAuthored"/> for a cell-authored tree shared with a
        /// terminal). Pass the SAME context to <see cref="PaintLayout(ImmutableArray{Layout.ArrangedNode{float}}, PixelMeasureContext{TSurface}, Action{Layout.Content.Fill, RectF32}?)"/>,
        /// which is what makes measure and paint incapable of disagreeing on font or scale.
        /// </summary>
        protected ImmutableArray<Layout.ArrangedNode<float>> ArrangeLayout(Layout.Node root, RectF32 bounds, PixelMeasureContext<TSurface> ctx)
            => Layout.Engine.Arrange(root, new Rect<float>(bounds.X, bounds.Y, bounds.Width, bounds.Height), ctx);

        /// <summary>
        /// Paints an already-arranged tree: each node's <see cref="Layout.Node.Background"/> fills first
        /// (parent-before-children emission = correct z-order), then leaf content draws, and any
        /// <see cref="Layout.Node.Hit"/> is bound to the node's arranged rect via
        /// <see cref="RegisterClickable(float, float, float, float, HitResult, Action{InputModifier}?, CursorKind?, Func{PointerPress, DragCapture?}?, bool)"/> -- so draw-position and hit-region cannot drift.
        /// <paramref name="drawFill"/> handles <see cref="Layout.Content.Fill"/> escape-hatch leaves
        /// (charts, sky map, custom widgets).
        /// </summary>
        protected void PaintLayout(ImmutableArray<Layout.ArrangedNode<float>> arranged, string? fontPath = null, DesignScale? scale = null,
            Action<Layout.Content.Fill, RectF32>? drawFill = null)
            => PaintLayout(arranged, DefaultContext(fontPath, scale), drawFill);

        /// <summary>
        /// <see cref="PaintLayout(ImmutableArray{Layout.ArrangedNode{float}}, string?, DesignScale?, Action{Layout.Content.Fill, RectF32}?)"/>
        /// driven by the SAME measure context the tree was arranged with — the context is the one authority
        /// on font (<see cref="PixelMeasureContext{TSurface}.FontPath"/>), text scale
        /// (<see cref="PixelMeasureContext{TSurface}.FontScale"/>) and chrome scale, so a paint cannot use a
        /// scale the measure did not. The scalar overload delegates here with an isotropic context, which is
        /// byte-identical to what it always did.
        /// </summary>
        protected void PaintLayout(ImmutableArray<Layout.ArrangedNode<float>> arranged, PixelMeasureContext<TSurface> ctx,
            Action<Layout.Content.Fill, RectF32>? drawFill = null)
        {
            var fp = ctx.FontPath;

            // Retain the painted tree, always: damage-based repaint diffs it against the previous frame to
            // decide which rects need painting at all, so this is not a debug aid that can be switched off.
            // Appended across the frame's multiple PaintLayout calls, like the region tracker.
            var captured = _capturedLayout ??= [];

            // The enclosing hyperlink, so a LinkHit stated on a row wrapper reaches the text leaves under it
            // rather than only working when it happens to sit on the text itself. Keyed by depth: entering a
            // node pops every entry at or below its own depth (those belong to a sibling subtree), so the top
            // is always the nearest enclosing link. Console.Lib's CellLayout resolves it identically -- the
            // two painters have to agree, or the same tree means different things per surface.
            // The depth stacks below come from scratch this widget keeps between paints: they were four
            // stacks allocated per PaintLayout, and a widget paints its layout every frame (traced 2026-11-26: 0.8 MB
            // in 26 s of the PDF viewer's tab bar alone). Taken off the widget while in use, so a paint nested in
            // this one (a fill callback painting a layout) gets stacks of its own rather than these.
            var scratch = _paintScratch ?? new PaintScratch();
            _paintScratch = null;
            scratch.Clear();
            var links = scratch.Links;

            // The nearest enclosing node with a hit (the node itself included), by depth like the link above: a hover
            // underline (Content.Text.UnderlineOnHover) shows while the pointer is anywhere in that region, so a link's
            // trailing arrow underlines its text as the text itself does. LayoutDamage resolves it identically.
            var hitScopes = scratch.HitScopes;

            // The enclosing ROWS, by depth: the nodes a hover-revealed node (Node.RevealsOnRowHover) answers to, those
            // with a hit, a hover background or a selection. LayoutDamage resolves it identically.
            var rowScopes = scratch.RowScopes;

            // What a hover over the enclosing nodes says (tooltip, else disabled reason), by depth, for a disabled
            // field's own region. Not read off the captured list: every PaintLayout of a frame appends to it, a nested
            // one's nodes starting again at depth 0.
            var hoverTexts = scratch.HoverTexts;

            // A hover-revealed node that is hidden this frame: its whole subtree is stepped over, as a closed
            // popover's is (the room stays reserved, nothing is painted, captured or registered). -1 is "none".
            var hiddenDepth = -1;

            // The nearest enclosing DISABLED node, and the background the dim is measured against, both
            // resolved by depth exactly as the link above is. Disabling reaches the subtree because that
            // is what a caller means by it: a row declared unavailable whose label stayed bright would be
            // a row that looks pressable and is not. -1 is "nothing disabled here".
            var disabledDepth = -1;

            // The nearest enclosing control that is disabled in an ink of its own (Node.DisabledInkStated), by depth too: what
            // it holds is painted in the colours it carries, whatever else around it is disabled. -1 is "none here".
            var statedInkDepth = -1;

            var backgrounds = scratch.Backgrounds;

            // A CLOSED popover's whole subtree is skipped, resolved by depth exactly as disabling is: the
            // tree was still measured and arranged (the node is inert everywhere but here), so the closed
            // popover is present in this list and has to be stepped over rather than absent from it.
            // -1 is "no closed popover here".
            var closedPopoverDepth = -1;

            // An OPEN popover claims the pointer for its content. The claim is the ANCHORED node's rect, not
            // the popover root's: the root is the full-bleed overlay, whose rect is everything, and
            // confining hover to everything confines nothing. -1 is "not inside an open popover".
            var openPopoverDepth = -1;

            // Depth at which the popover's content is expected next; -1 when not waiting for it. See the
            // capture below for why the owner cannot be read off the Anchored node itself.
            var pendingOwnerDepth = -1;

            // The open popover being painted, which the claim records so the next cycle can carry it while the
            // popover stays open (WindowUiSettings.PointerClaim).
            PopoverState? openPopover = null;

            // The enclosing SCROLLED nodes, by depth like the link above. A scrolled node's subtree paints
            // under a clip to the node's own rect (the arrange slid the children and clipped nothing --
            // see Engine.ArrangeStack), a child wholly outside that rect is not painted, not registered
            // and not captured, and a child straddling its edge registers only the part that shows. That
            // last one is not cosmetic: a row arranged below the card's bottom edge is invisible, and a
            // region registered for it would take the presses aimed at whatever the card is sitting on.
            var scrolls = scratch.Scrolls;

            // A MODAL overlay being painted: the overlay's depth, and where Top's card is still to be read off
            // the node after an Anchored Top. -1 is "not inside a modal".
            var modalDepth = -1;
            Layout.Node.Overlay? modalOverlay = null;
            ModalClaim? modalClaim = null;
            var modalCardDepth = -1;
            var modalTopDepth = -1;

            foreach (var arrangedNode in arranged)
            {
                var (node, bounds) = arrangedNode;
                // A pressed node shows its confirmation form in its own rect for a while (Node.PressConfirm), and stays shown
                // where a row's hover would hide it.
                var pressOrdinal = node is { PressConfirm: not null, Hit: { } ordinalHit } ? Ui.NextPressOrdinal(ordinalHit) : 0;
                var confirming = node is { PressConfirm: { } confirmation, Hit: { } confirmHit }
                    && Ui.NotePressConfirm(confirmHit, confirmation.Milliseconds, pressOrdinal);
                if (confirming && node is Layout.Node.Leaf confirmLeaf) node = confirmLeaf with { Content = node.PressConfirm!.Form };
                // A list inside a hover-revealed subtree that is hidden this frame is not a list on the frame (see below).
                if (node.DeclaredList is { } declaredList && (hiddenDepth < 0 || arrangedNode.Depth <= hiddenDepth)) _declaredLists.Add(declaredList);

                while (links.Count > 0 && links.Peek().Depth >= arrangedNode.Depth)
                {
                    links.Pop();
                }

                while (hitScopes.Count > 0 && hitScopes.Peek().Depth >= arrangedNode.Depth)
                {
                    hitScopes.Pop();
                }

                while (rowScopes.Count > 0 && rowScopes.Peek().Depth >= arrangedNode.Depth)
                {
                    rowScopes.Pop();
                }

                while (hoverTexts.Count > 0 && hoverTexts.Peek().Depth >= arrangedNode.Depth)
                {
                    hoverTexts.Pop();
                }

                while (scrolls.Count > 0 && scrolls.Peek().Depth >= arrangedNode.Depth)
                {
                    // The bar over the rows, inside the viewport it belongs to, then the clip released.
                    var (_, leaving, _) = scrolls.Pop();
                    leaving.DrawScrollBar(FillRect);
                    RegisterScrollBar(leaving);
                    PopClip();
                }

                if (scrolls.Count > 0 && !Intersects(scrolls.Peek().Clip, bounds))
                {
                    // Not painted, captured or registered: it is off screen and must not answer a press.
                    // A list row is still a row of its list, though, and is noted for the keyboard (see
                    // MoveListCursor), unless it sits in a closed popover, which lists nothing. The depth
                    // markers are read as "an ancestor's", since this skip comes before they are retired.
                    //
                    // A disabled node that is off screen still disables what it holds, so its marker is set here as
                    // it is for a painted node further down (after retiring one an earlier subtree left). Until 11.87
                    // only a painted node set it, and rows under a disabled group scrolled out of view were noted
                    // enabled: the arrows stopped on them and Enter ran their handlers.
                    if (disabledDepth >= 0 && arrangedNode.Depth <= disabledDepth)
                    {
                        disabledDepth = -1;
                    }

                    if (node.IsDisabled && disabledDepth < 0)
                    {
                        disabledDepth = arrangedNode.Depth;
                    }

                    if (statedInkDepth >= 0 && arrangedNode.Depth <= statedInkDepth)
                    {
                        statedInkDepth = -1;
                    }

                    if (node.DisabledInkStated && statedInkDepth < 0)
                    {
                        statedInkDepth = arrangedNode.Depth;
                    }

                    if (node.Hit is HitResult.ListItemHit clipped
                        && !(closedPopoverDepth >= 0 && closedPopoverDepth < arrangedNode.Depth))
                    {
                        NoteScrolledListRow(clipped, node.IsDisabled || (disabledDepth >= 0 && disabledDepth < arrangedNode.Depth),
                            isClipped: true, scrolls.Peek().Scroll, bounds);
                    }

                    continue;
                }

                while (backgrounds.Count > 0 && backgrounds.Peek().Depth >= arrangedNode.Depth)
                {
                    backgrounds.Pop();
                }

                if (disabledDepth >= 0 && arrangedNode.Depth <= disabledDepth)
                {
                    disabledDepth = -1;
                }

                if (statedInkDepth >= 0 && arrangedNode.Depth <= statedInkDepth)
                {
                    statedInkDepth = -1;
                }

                if (closedPopoverDepth >= 0 && arrangedNode.Depth <= closedPopoverDepth)
                {
                    closedPopoverDepth = -1;
                }

                if (openPopoverDepth >= 0 && arrangedNode.Depth <= openPopoverDepth)
                {
                    openPopoverDepth = -1;
                }

                if (node.Popover is { } popover)
                {
                    if (popover.IsOpen)
                    {
                        openPopoverDepth = arrangedNode.Depth;
                        openPopover = popover;

                        // The claim is made BY BEING PAINTED, which is what makes it self-retiring: a
                        // popover that closed simply stops painting, and nothing has to remember to release
                        // anything. Paint order is z-order, so the stack's top is the topmost overlay and
                        // a nested one hands the keyboard back when it closes rather than keeping it.
                        Ui.NotePopoverPainted(popover);
                    }
                    else if (closedPopoverDepth < 0)
                    {
                        closedPopoverDepth = arrangedNode.Depth;
                    }
                }

                if (closedPopoverDepth >= 0)
                {
                    continue;
                }

                if (modalClaim is { } endingClaim && modalTopDepth >= 0 && arrangedNode.Depth <= modalTopDepth)
                {
                    // Top's subtree ends here: what this widget registers from now on is painted after the modal.
                    endingClaim.RegionEnd = _tracker.Regions.Length;
                    endingClaim.NodeEnd = captured.Count;
                    modalTopDepth = -1;
                }

                if (hiddenDepth >= 0 && arrangedNode.Depth <= hiddenDepth)
                {
                    hiddenDepth = -1;
                }

                if (hiddenDepth < 0 && node.RevealsOnRowHover)
                {
                    // Against the nearest enclosing row, else the node's own rect. Resolved before this node's own
                    // scope is pushed below, so a revealed button that has a hit of its own answers to its ROW.
                    var shown = rowScopes.Count > 0
                        ? rowScopes.Peek().Selected
                            || PointerWithin(rowScopes.Peek().Bounds, openPopoverDepth >= 0, rowScopes.Peek().Order)
                        : PointerWithin(bounds, openPopoverDepth >= 0, int.MaxValue);
                    if (!shown && !confirming)
                    {
                        hiddenDepth = arrangedNode.Depth;
                        // The hidden root's own list was noted at the top of this iteration, before it was known hidden.
                        if (node.DeclaredList is { } hiddenList) _declaredLists.Remove(hiddenList);
                    }
                }

                if (hiddenDepth >= 0)
                {
                    continue;
                }

                if (modalDepth >= 0 && arrangedNode.Depth <= modalDepth)
                {
                    modalDepth = -1;
                    modalOverlay = null;
                    modalClaim = null;
                    modalCardDepth = -1;
                }

                if (modalClaim is { } pendingCard && modalCardDepth >= 0 && arrangedNode.Depth == modalCardDepth)
                {
                    pendingCard.Card = new RectF32(bounds.X, bounds.Y, bounds.Width, bounds.Height);
                    modalCardDepth = -1;
                }

                if (node is Layout.Node.Overlay { Modal: true } declaredModal)
                {
                    modalDepth = arrangedNode.Depth;
                    modalOverlay = declaredModal;
                }
                else if (modalOverlay is not null && modalClaim is null && node.IsArrangedFormOf(modalOverlay.Top))
                {
                    // Top begins here: everything this widget registers from now on is Top's. Noted before the
                    // node is captured or registers anything, so the counts are exactly what lay beneath.
                    modalClaim = Ui.NoteModalPainted(this, _tracker.Regions.Length, captured.Count,
                        new RectF32(bounds.X, bounds.Y, bounds.Width, bounds.Height), modalOverlay.OnDismiss);
                    modalTopDepth = arrangedNode.Depth;
                    if (node is Layout.Node.Anchored)
                    {
                        modalCardDepth = arrangedNode.Depth + 1;
                    }
                }

                // Captured HERE, past the closed-popover skip, so what is retained is what was PAINTED and
                // not merely what was arranged. A closed popover is still measured and still arranged (the
                // node is inert everywhere but this loop), so appending the whole arranged array at the end
                // would put its rows in the painted set: a shortcut declared on one would then fire from a
                // panel nobody can see, which is the one thing matching against the painted tree exists to
                // prevent. It also gives damage-based repaint the transition it was missing, an opening
                // popover being nodes that appear rather than nodes whose signature never changed.
                //
                // With whether it is disabled, its own reason or one it stands in, which nobody reading the flat list
                // afterwards can tell from the node alone. The marker of an enclosing one is already retired above
                // where this node is past it; the node's own is set below.
                captured.Add(disabledDepth >= 0 || node.IsDisabled ? arrangedNode with { IsDisabled = true } : arrangedNode);

                // The node's place in the cycle's paint order, which a surface painted after it is compared against
                // (WindowUiSettings.IsCoveredBySurface), and the surface's own note when it is one.
                var paintOrder = Ui.NotePaintedNode();

                if (node.Hit is not null || node.HoverBackground is not null || node.FocusHoverBackground is not null || node.IsSelected || node.IsHoverRow)
                {
                    rowScopes.Push((arrangedNode.Depth, bounds, node.IsSelected, paintOrder));
                }

                // The pointer owner is the popover's CONTENT rect, and it cannot be read off the Anchored
                // node: ArrangeNode records every node against the rect it was GIVEN, so the Anchored node's
                // own entry carries the pane it floats in, and the placed rect belongs to its child, which
                // pre-order puts next at one greater depth. Confining hover to the Anchored node's rect
                // would therefore confine it to the whole pane, which is to say not at all.
                //
                // Taking the FIRST such content means a popover whose content itself anchors something, a
                // submenu, still confines to the outer content, which is the rect being pointed at.
                if (pendingOwnerDepth >= 0 && arrangedNode.Depth == pendingOwnerDepth && openPopover is { } claimant)
                {
                    Ui.ClaimPointer(new RectF32(bounds.X, bounds.Y, bounds.Width, bounds.Height), claimant);
                    pendingOwnerDepth = -1;
                }
                else if (openPopoverDepth >= 0 && node is Layout.Node.Anchored && Ui.PointerOwner is null)
                {
                    pendingOwnerDepth = arrangedNode.Depth + 1;
                }

                if (node.Hit is HitResult.LinkHit linkHit)
                {
                    links.Push((arrangedNode.Depth, linkHit.Url));
                }

                if (node.Hit is not null)
                {
                    hitScopes.Push((arrangedNode.Depth, bounds));
                }

                if ((node.Tooltip ?? node.DisabledReason) is { } says)
                {
                    hoverTexts.Push((arrangedNode.Depth, says));
                }

                if (node.IsDisabled && disabledDepth < 0)
                {
                    disabledDepth = arrangedNode.Depth;
                }

                if (node.DisabledInkStated && statedInkDepth < 0)
                {
                    statedInkDepth = arrangedNode.Depth;
                }

                var disabled = disabledDepth >= 0;
                var dims = disabled && statedInkDepth < 0;

                // A switch's knob that has just changed side is drawn part way between the two: the arrangement put it at
                // its final side, the opposite side is the mirror of that about the track's centre, and the window's
                // motion clock says how far along it is (and raises its moving flag while it is under way).
                if (node.Knob is { } slide && hitScopes.Count > 0)
                {
                    var track = hitScopes.Peek().Bounds;
                    var progress = Ui.NoteKnob(slide.Switch, slide.On, slide.Locked);
                    if (progress < 1f)
                    {
                        var otherX = track.X + (track.X + track.Width) - (bounds.X + bounds.Width);
                        bounds = new Rect<float>(otherX + (bounds.X - otherX) * progress, bounds.Y, bounds.Width, bounds.Height);
                    }
                }

                // CornerRadius is in design units like every other chrome measure, so it scales with DPI —
                // through the context's axis-free mapping, the same one that resolved it at measure time.
                var radius = ctx.ToSurface(node.CornerRadius);

                // Hover resolves HERE, against the rect the node was arranged into, so what lights up and
                // what the pointer is over are the same rectangle by construction -- the guarantee the
                // click region below already has. A node with no HoverBackground, or a host that sets no
                // Pointer, paints exactly as it did before.
                // Order: pressed, then a hovered cursor row (FocusHoverBackground, else FocusBackground), then hover,
                // then focus. A disabled node shows none of pressed, focus-hover or hover.
                var nodeFill = !disabled && node.PressedBackground is { } pressed
                        && PressedWithin(bounds, openPopoverDepth >= 0, paintOrder) ? pressed
                    : !disabled && (node.FocusHoverBackground ?? node.FocusBackground) is { } focusHover
                        && CursorIsOn(node.Hit) && PointerWithin(bounds, openPopoverDepth >= 0, paintOrder) ? focusHover
                    : !disabled && node.HoverBackground is { } hover && PointerWithin(bounds, openPopoverDepth >= 0, paintOrder) ? hover
                    // A part of a control lights with the nearest enclosing hit (a knob with its track).
                    : !disabled && node.HitHoverBackground is { } partHover && hitScopes.Count > 0
                        && PointerWithin(hitScopes.Peek().Bounds, openPopoverDepth >= 0, paintOrder) ? partHover
                    // And the keyboard's own position, resolved against the node's HIT rather than
                    // against a rect -- the row already says which list and index it is.
                    : node.FocusBackground is { } focus && CursorIsOn(node.Hit) ? focus
                    : node.Background;
                // A rounded all-sides border strokes a curved outline, so the fill follows the same
                // outline (the larger of the two radii) and the square corners outside it stay clear.
                var fillRadius = node.BorderStyle is { Radius: > 0f, Sides: Layout.BorderSides.All, Width: > 0f } rb
                    ? MathF.Max(radius, ctx.ToSurface(rb.Radius))
                    : radius;

                // The shadow goes under the background and takes the background's outline. Its design-unit
                // fields scale through the same axis-free mapping as CornerRadius.
                if (node.ShadowStyle is { Color.Alpha: > 0 } shadow && bounds.Width > 0 && bounds.Height > 0)
                {
                    var scaled = shadow with
                    {
                        OffsetX = ctx.ToSurface(shadow.OffsetX),
                        OffsetY = ctx.ToSurface(shadow.OffsetY),
                        Blur = ctx.ToSurface(shadow.Blur),
                    };
                    Renderer.DrawShadow(new RectInt(new PointInt((int)(bounds.X + bounds.Width), (int)(bounds.Y + bounds.Height)),
                        new PointInt((int)bounds.X, (int)bounds.Y)), fillRadius, scaled);
                }

                if (nodeFill is { } bg)
                {
                    FillRect(bounds.X, bounds.Y, bounds.Width, bounds.Height, bg, fillRadius);
                    backgrounds.Push((arrangedNode.Depth, bg));
                }

                // A Box's own colour fills the node as the background does, so it goes on here, over the background and
                // under the border. Painted among the contents below it covered the border its own node declares, and
                // nothing said so: an off switch in a light palette had no outline, a prototype's missing picture no frame.
                if (node is Layout.Node.Leaf { Content: Layout.Content.Box { Color.Alpha: > 0 } box })
                {
                    FillRect(bounds.X, bounds.Y, bounds.Width, bounds.Height, box.Color, fillRadius);
                }

                // The border strokes over the background, in the width the engine reserved (through the same
                // MapExtent mapping, so stroke and reservation agree to the pixel). Hover, focus and disabled
                // never change it. A transparent colour reserves room and paints nothing. A border the arrangement gave
                // back to the children (a cell grid's one-row ring, never a pixel context) is not drawn.
                if (node.BorderStyle is { Color.Alpha: > 0 } border && !arrangedNode.BorderDropped)
                {
                    var inset = Layout.Engine.StrokeInsets(ctx, node);
                    var strokeWidth = (int)MathF.Round(MathF.Max(MathF.Max(inset.Left, inset.Right), MathF.Max(inset.Top, inset.Bottom)));
                    if (strokeWidth > 0 && bounds.Width > 0 && bounds.Height > 0)
                    {
                        var borderRect = new RectInt(new PointInt((int)(bounds.X + bounds.Width), (int)(bounds.Y + bounds.Height)),
                            new PointInt((int)bounds.X, (int)bounds.Y));
                        Renderer.DrawBorder(borderRect, border.Color, strokeWidth, ctx.ToSurface(border.Radius), border.Sides);
                    }
                }

                // A wrap's per-line bar sits over its own fill and border and under every child (children come later in
                // the arranged list). Fill, then the edge inside the rect.
                if (node is Layout.Node.Wrap { LineBar: { } lineBar } && !arrangedNode.LineBars.IsDefaultOrEmpty)
                {
                    var barRadius = ctx.ToSurface(lineBar.Radius);
                    var edgeWidth = lineBar.EdgeWidth > 0f ? (int)MathF.Max(1f, MathF.Round(ctx.ToSurface(lineBar.EdgeWidth))) : 0;
                    var endOutset = lineBar.EndOutset > 0f ? MathF.Round(ctx.ToSurface(lineBar.EndOutset)) : 0f;
                    var horizontalBar = ((Layout.Node.Wrap)node).Axis == Layout.Axis.Horizontal;
                    // What is drawn over the bar dims toward the bar's fill, not toward the page behind the wrap (R1.2).
                    if (lineBar.Fill.Alpha > 0)
                    {
                        backgrounds.Push((arrangedNode.Depth, lineBar.Fill));
                    }

                    foreach (var line in arrangedNode.LineBars)
                    {
                        var lb = line;
                        if (endOutset > 0f)
                        {
                            lb = horizontalBar
                                ? new Rect<float>(lb.X - endOutset, lb.Y, lb.Width + 2f * endOutset, lb.Height)
                                : new Rect<float>(lb.X, lb.Y - endOutset, lb.Width, lb.Height + 2f * endOutset);
                        }

                        if (lb.Width <= 0 || lb.Height <= 0)
                        {
                            continue;
                        }

                        if (lineBar.Fill.Alpha > 0)
                        {
                            FillRect(lb.X, lb.Y, lb.Width, lb.Height, lineBar.Fill, barRadius);
                        }

                        if (edgeWidth > 0 && lineBar.Edge.Alpha > 0)
                        {
                            Renderer.DrawBorder(new RectInt(new PointInt((int)(lb.X + lb.Width), (int)(lb.Y + lb.Height)),
                                new PointInt((int)lb.X, (int)lb.Y)), lineBar.Edge, edgeWidth, barRadius, Layout.BorderSides.All);
                        }
                    }
                }

                // Dividers between neighbours on one line, over the bar's fill and under the items.
                if (node is Layout.Node.Wrap { LineBar: { DividerWidth: > 0f } divBar } && divBar.Divider.Alpha > 0 && !arrangedNode.LineJoints.IsDefaultOrEmpty)
                {
                    var dw = (int)MathF.Max(1f, MathF.Round(ctx.ToSurface(divBar.DividerWidth)));
                    foreach (var joint in arrangedNode.LineJoints)
                    {
                        if (joint.Height > 0)
                        {
                            FillRect(joint.X - dw / 2f, joint.Y, dw, joint.Height, divBar.Divider, 0);
                        }
                    }
                }

                // The focus ring strokes OUTSIDE the edge, after the border so nothing of the node covers it, and takes
                // no layout space. Only while the list cursor is on the node's hit, never for a disabled node.
                // A container that declares a list rings while that list holds the keyboard (Ui.KeyboardListId), so a
                // control made of several rows (a segmented control) rings as one.
                if (!disabled && node.FocusRing is { Color.Alpha: > 0, Width: > 0f } ring
                    && ((node.Hit is { } ringHit && CursorIsOn(ringHit))
                        || (node.DeclaredList is { } ringList && Ui.KeyboardListId is { } kbd
                            && string.Equals(kbd, ringList.ListId, StringComparison.Ordinal)))
                    && bounds.Width > 0 && bounds.Height > 0)
                {
                    var ringWidth = MathF.Max(1f, MathF.Round(ctx.ToSurface(ring.Width)));
                    // The gap (Offset) leaves the page showing between edge and ring, so the ring reads on a control
                    // filled in the ring's own colour.
                    var gap = ring.Offset > 0f ? MathF.Round(ctx.ToSurface(ring.Offset)) : 0f;
                    var reach = ringWidth + gap;
                    var ringRect = new RectInt(
                        new PointInt((int)(bounds.X + bounds.Width + reach), (int)(bounds.Y + bounds.Height + reach)),
                        new PointInt((int)(bounds.X - reach), (int)(bounds.Y - reach)));
                    // DrawBorder rounds only a border on all four sides, so a ring with a side left out is drawn
                    // whole and rounded, inside a clip trimmed on each omitted side to the node's own edge: the
                    // corners stay round and the open end is flat at the neighbour, with no band over it.
                    var partial = ring.Sides != Layout.BorderSides.All;
                    if (partial)
                    {
                        var cl = (int)(bounds.X - reach); var ct = (int)(bounds.Y - reach);
                        var cr = (int)(bounds.X + bounds.Width + reach); var cb = (int)(bounds.Y + bounds.Height + reach);
                        if ((ring.Sides & Layout.BorderSides.Left) == 0) cl = (int)bounds.X;
                        if ((ring.Sides & Layout.BorderSides.Top) == 0) ct = (int)bounds.Y;
                        if ((ring.Sides & Layout.BorderSides.Right) == 0) cr = (int)(bounds.X + bounds.Width);
                        if ((ring.Sides & Layout.BorderSides.Bottom) == 0) cb = (int)(bounds.Y + bounds.Height);
                        Renderer.PushClip(new RectInt(new PointInt(cr, cb), new PointInt(cl, ct)));
                    }
                    Renderer.DrawBorder(ringRect, ring.Color, (int)ringWidth,
                        fillRadius > 0f ? fillRadius + reach : 0f, Layout.BorderSides.All);
                    if (partial) Renderer.PopClip();
                }

                // The engine is the only thing that knows where the list was arranged, so it is the only
                // thing that can state the viewport without keeping a second copy of the rect. What the
                // list contains stays the consumer's, through SetExtent -- and bound BEFORE the leaf
                // draws, so a drawFill that states the whole extent is the later word and wins.
                // A scrolled node's viewport is the rect inside its border (the engine arranges and measures
                // the scroll extent against that same rect), so rows and the bar never cover the stroke.
                var viewBounds = bounds;
                if (node.Scroll is not null && node.BorderStyle is not null)
                {
                    var vi = Layout.Engine.ArrangedBorderInsets(ctx, node, bounds.Width, bounds.Height, out _);
                    if (vi.Any)
                    {
                        viewBounds = new Rect<float>(bounds.X + vi.Left, bounds.Y + vi.Top,
                            MathF.Max(0f, bounds.Width - vi.Left - vi.Right), MathF.Max(0f, bounds.Height - vi.Top - vi.Bottom));
                    }
                }

                node.Scroll?.BindViewport(new RectF32(viewBounds.X, viewBounds.Y, viewBounds.Width, viewBounds.Height));

                // Auto-bind the click region to the arranged rect. Any node can be a hit target -- a whole
                // slot row or panel, not just a leaf -- and inner nodes register later so they win the hit.
                //
                // A disabled node registers too, and that is the point: the press is SWALLOWED rather than
                // falling through to whatever is behind it, which for a row over a menu backdrop would
                // dismiss the menu and so behave exactly like a working row. It registers without its
                // handlers, with the NotAllowed cursor, and with its reason as the hover text -- the answer
                // to "why can't I press this" belongs where the press was refused.
                //
                // Only the node that DECLARES the disability states the cursor. A descendant says
                // nothing -- it must not go on advertising a hand, and it has no need to repeat the
                // refusal: a region with no opinion is transparent to the cursor lookup, so the enclosing
                // NotAllowed shows through, and repeating it would register a region per node in the
                // subtree for no answer that was not already there.
                var cursor = node.IsDisabled ? CursorKind.NotAllowed : disabled ? null : node.Cursor;
                var tooltip = node.Tooltip ?? node.DisabledReason;
                // What the region covers: the arranged rect, or only the part of it inside the enclosing
                // scrolled node's viewport -- the rest is not on screen and must not answer a press.
                var region = scrolls.Count > 0 ? Intersect(scrolls.Peek().Clip, bounds) : bounds;

                // A surface takes the pointer from what was painted before it (Node.IsSurface): its region covers the
                // whole rect, so the router's walk down the regions stops here, and the rect is noted for the hover of
                // the next frame's earlier nodes. A surface with no hit of its own registers plain chrome that is not
                // inert: a press on it is taken and does nothing.
                var surface = node.IsSurface;
                if (surface)
                {
                    Ui.NoteSurfacePainted(new RectF32(region.X, region.Y, region.Width, region.Height), paintOrder);
                }

                if (node.Hit is { } hit)
                {
                    if (hit is HitResult.ListItemHit listRow && scrolls.Count > 0)
                    {
                        NoteScrolledListRow(listRow, disabled, isClipped: false, scrolls.Peek().Scroll, bounds);
                    }

                    RegisterClickable(new ClickableRegion(
                        region.X, region.Y, region.Width, region.Height, hit,
                        disabled ? null : node.PressConfirm is not null ? PressNoting(hit, pressOrdinal, node.OnClick) : node.OnClick, cursor)
                    {
                        OnPress = disabled ? null : node.OnPress,
                        OnActivate = disabled ? null : node.OnActivate,
                        OnDoubleClick = disabled ? null : node.OnDoubleClick,
                        OnContextMenu = disabled ? null : node.OnContextMenu,
                        OnPressWithin = disabled ? null : node.OnPressWithin,
                        Tooltip = tooltip,
                        TooltipSide = node.TooltipSide,
                        IsDisabled = disabled,
                        Scroll = node.Scroll,
                        // A disabled trigger opens nothing, by the same rule that drops its handlers:
                        // the press is swallowed, and swallowed is all it is.
                        Opens = disabled ? null : node.OpensPopover,
                        Dismisses = node.DismissesPopover,
                        IsSurface = surface,
                    });
                }
                else if (surface || cursor is not null || tooltip is not null || node.Scroll is not null || (node.OnPressWithin is not null && !disabled))
                {
                    // A cursor, a tooltip or a scroll target with no hit still needs a region, or the
                    // statement has nowhere to live. Inert to presses (ChromeHit, no handler), which is
                    // what RegisterCursor has always emitted for the cursor-only case.
                    RegisterClickable(new ClickableRegion(
                        region.X, region.Y, region.Width, region.Height, new HitResult.ChromeHit(),
                        null, cursor)
                    {
                        Tooltip = tooltip,
                        TooltipSide = node.TooltipSide,
                        IsDisabled = disabled,
                        Scroll = node.Scroll,
                        OnPressWithin = disabled ? null : node.OnPressWithin,
                        IsSurface = surface,
                    });
                }

                // From here on, this node's children paint under its viewport. Pushed AFTER the node's own
                // background and region, which are the viewport itself and are never clipped by it.
                if (node.Scroll is { } scrolled)
                {
                    var clip = scrolls.Count > 0 ? Intersect(scrolls.Peek().Clip, viewBounds) : viewBounds;
                    PushClip(clip.X, clip.Y, clip.Width, clip.Height);
                    scrolls.Push((arrangedNode.Depth, scrolled, new RectF32(clip.X, clip.Y, clip.Width, clip.Height)));
                }

                if (node is Layout.Node.Leaf leaf)
                {
                    // What a disabled run is dimmed TOWARD: the nearest background actually painted
                    // behind it, since halving toward the wrong colour is how a grey ends up brighter
                    // than the thing it is greying. Nothing painted a background means nothing knows,
                    // and halving toward transparent black is simply "half as bright", which is the
                    // honest answer on a surface that has not said what it is.
                    var behind = backgrounds.Count > 0 ? backgrounds.Peek().Color : default;

                    switch (leaf.Content)
                    {
                        case Layout.Content.Text text:
                            // The context's resolver, not the widget's: paint must split on exactly what
                            // measure split on, or the arranged rect won't fit what lands in it.
                            //
                            // Fit the run to the rect the engine resolved for it, per the run's OWN policy
                            // (Layout.Content.Text.Trim): cut it at either end, scale it down, or -- with
                            // TextTrim.None -- let it overhang, which is what every run did before this
                            // painter learned to fit. Not cosmetic: DrawText starts at the rect edge and
                            // keeps going, so an over-wide run used to draw straight over its neighbour, on
                            // whichever surface sizes happened not to fit. The engine owns the rect; only
                            // the run knows which half of itself carries the meaning, which is why the
                            // policy travels with the run rather than living here.
                            //
                            // The run's own face and weight, resolved by the context that measured it. The resolver is
                            // the one for that face (ForFace: the face, then the regular face, then the fallbacks), as
                            // the measure uses, so a symbol the bold or mono face lacks is drawn from the face that has it.
                            var runPath = ctx.ResolveFontPath(text.Face, text.Weight);
                            var runFallback = ctx.Fallback?.ForFace(runPath);
                            // ONE emoji face for the fit, the draw and the underline: the one the context measured
                            // with, else the widget's own (a context built by hand without one still draws its emoji).
                            var runEmoji = ctx.StatedEmojiFontPath ?? EmojiFontPath;
                            //
                            // A rect 0 or less wide is no room, not "unconstrained" (TextFit.ForLayoutRect, #345):
                            // under End, Start, Middle and Shrink nothing is drawn, and a cut that is only an
                            // ellipsis wider than the rect is not drawn either, since it would spill onto the
                            // neighbour. None still overhangs, a single character is drawn whole, and Shrink at
                            // a positive width stops at its floor.
                            var (fitted, fontSize) = TextFit.ForLayoutRect(
                                Renderer, text.Value, runPath, runFallback, runEmoji,
                                text.FontSize * ctx.FontScale, bounds.Width, text.Trim,
                                zeroIsNoRoom: node.Width.UpToContent);
                            var value = fitted ?? "";
                            //
                            // Text under a LinkHit goes out as a selectable run carrying an Href, which is
                            // how a DOM host gets a real <a href> (new-tab, open, copy-link handled by the
                            // browser) instead of a bare clickable rect it has to reimplement. The click
                            // binding above is unchanged and still applies on every host -- the Href is the
                            // navigation affordance on top of it, the pixel-surface counterpart to the OSC 8
                            // wrap Console.Lib's CellLayout paints for the same node.
                            //
                            // Only LINKED text takes this path, or a run that ASKED for it with
                            // .Selectable(). Ordinary layout text stays on DrawText, so nothing else
                            // starts landing in the host's selection layer. A selectable run that is not
                            // also a link goes out with a null Href, which is a plain span rather than an
                            // anchor -- the two declarations compose, and neither implies the other.
                            var runColor = dims ? DimTowards(text.Color, behind) : text.Color;
                            if (fitted is null)
                            {
                                // Nothing drawn, and no span for a DOM host either.
                            }
                            else if (links.Count > 0 || text.Selectable)
                            {
                                DrawSelectableText(value, runPath, runFallback, runEmoji,
                                    bounds.X, bounds.Y, bounds.Width, bounds.Height,
                                    fontSize, runColor, text.HAlign, text.VAlign,
                                    links.Count > 0 ? links.Peek().Url : null);
                            }
                            else
                            {
                                DrawText(value.AsSpan(), runPath, runFallback, runEmoji,
                                    bounds.X, bounds.Y, bounds.Width, bounds.Height,
                                    fontSize, runColor, text.HAlign, text.VAlign);
                            }

                            // The hover underline: a 1-unit rule under the measured run, in the run's colour.
                            if (text.UnderlineOnHover && !disabled && value.Length > 0
                                && PointerWithin(hitScopes.Count > 0 ? hitScopes.Peek().Bounds : bounds,
                                    openPopoverDepth >= 0, paintOrder))
                            {
                                // The runs as drawn: the width from the same split DrawText uses, the height of the text face's line.
                                // Resolver split first, then EmojiRuns, then one face: the order TextFit.Measure uses.
                                var run = Renderer.MeasureText(value.AsSpan(), runPath, fontSize);
                                if (runFallback is not null || runEmoji is not null)
                                {
                                    run = (TextFit.Measure(Renderer, value.AsSpan(), runPath, runFallback, runEmoji, fontSize), run.Height);
                                }
                                var runW = MathF.Min(run.Width, bounds.Width);
                                var runX = text.HAlign switch
                                {
                                    TextAlign.Center => bounds.X + (bounds.Width - runW) / 2f,
                                    TextAlign.Far => bounds.X + bounds.Width - runW,
                                    _ => bounds.X,
                                };
                                var runTop = text.VAlign switch
                                {
                                    TextAlign.Center => bounds.Y + (bounds.Height - run.Height) / 2f,
                                    TextAlign.Far => bounds.Y + bounds.Height - run.Height,
                                    _ => bounds.Y,
                                };
                                var rule = MathF.Max(1f, ctx.ToSurface(1f));
                                FillRect(runX, MathF.Min(runTop + run.Height - rule, bounds.Y + bounds.Height - rule),
                                    runW, rule, text.Color);
                            }
                            break;
                        case Layout.Content.Image picture when bounds.Width > 0f && bounds.Height > 0f:
                        {
                            // Placed by fit in the content rect. A vector picture is rasterised at the placed size, up to the
                            // raster cap (kept per size by its VectorIcon), a bitmap is scaled by the renderer. Cover overflows the rect,
                            // so it is drawn inside a clip of the rect; the other fits stay inside and need none.
                            var placed = Layout.ImagePlacement.Place(picture.Fit, picture.Source.Width, picture.Source.Height,
                                new RectF32(bounds.X, bounds.Y, bounds.Width, bounds.Height));
                            // The placed rect stays in float until it is known to fit an int: a leaf declared
                            // 100000 wide must neither wrap round nor be rasterised at that size.
                            if (!(placed.Width >= 0.5f) || !(placed.Height >= 0.5f)) break;
                            if (!(MathF.Abs(placed.X) + placed.Width < MaxImageExtent)
                                || !(MathF.Abs(placed.Y) + placed.Height < MaxImageExtent)) break;
                            var pw = (int)MathF.Round(placed.Width);
                            var ph = (int)MathF.Round(placed.Height);
                            if (pw <= 0 || ph <= 0) break;
                            // A drawing is rasterised at most at ImageRasterSurfaces times the surface's longer
                            // side (uniformly scaled down past it) and the renderer scales those pixels to the placed
                            // rect, so the cost of a vector picture follows the surface, not what the document declares.
                            // The allowance keeps a Cover overflow or a picture under a scrolled viewport sharp at the
                            // usual few-fold overshoot; only a far larger one is upscaled (nearest sample). A bitmap
                            // ignores the size.
                            var (rw, rh) = RasterSize(pw, ph,
                                Math.Max(1L, Math.Max((long)Renderer.Width, Renderer.Height)) * ImageRasterSurfaces);
                            var pixels = picture.Source.Pixels(rw, rh);
                            var dx = (int)MathF.Round(placed.X);
                            var dy = (int)MathF.Round(placed.Y);
                            var clipped = picture.Fit == Layout.ImageFit.Cover;
                            if (clipped) PushClip(bounds.X, bounds.Y, bounds.Width, bounds.Height);
                            try
                            {
                                Renderer.DrawImage(pixels, new RectInt(new PointInt(dx + pw, dy + ph), new PointInt(dx, dy)));
                            }
                            finally
                            {
                                if (clipped) PopClip();
                            }
                            break;
                        }
                        case Layout.Content.Icon icon:
                            // Draw at the size the icon DECLARES, centred, rather than filling whatever rect
                            // it was arranged into. Size was previously consulted only at measure time, which
                            // made it meaningless the moment a node carried explicit sizing -- and every real
                            // one does, since an icon lives in a button. The visible symptom was a mark
                            // beside a text run: a 13-unit icon in a 20-unit cell painted at 20, so it stood
                            // 38% taller than the word's cap height and read as misaligned even though both
                            // were centred on the same row. The rect still CLAMPS it, so a collapsed cell
                            // shrinks the mark rather than overflowing.
                            var iconSide = MathF.Min(
                                MathF.Min(bounds.Width, bounds.Height), ctx.ToSurface(icon.Size));
                            DrawLayoutIcon(icon.Kind,
                                new RectF32(
                                    bounds.X + (bounds.Width - iconSide) / 2f,
                                    bounds.Y + (bounds.Height - iconSide) / 2f,
                                    iconSide, iconSide),
                                dims ? DimTowards(icon.Color, behind) : icon.Color);
                            break;
                        case Layout.Content.TextInput field:
                            // RenderTextInput both draws AND registers the TextInputHit + I-beam, which is
                            // the entire point of the leaf: a field declared in the tree is focusable,
                            // tab-reachable and clickable because the painter cannot paint it without
                            // saying so. The font size crosses the same ctx.FontScale every text run does,
                            // so a field and the label beside it are one size at any DPI.
                            //
                            // Registered here rather than above with node.Hit, so it lands AFTER any hit
                            // the enclosing row carries and therefore wins the click -- a row-level
                            // handler must not swallow a click meant to focus the field inside it.
                            var fieldPx = field.FontSize * ctx.FontScale;
                            var lead = TextInputRenderer.LeadingRoom(fieldPx, field.LeadingIcon is not null);
                            // The pixels the box is drawn on, for the box and for the mark inside it: a mark seated on the
                            // arranged floats moved by a pixel in its own field between two pixels.
                            var fieldBox = PixelBoxOf(bounds.X, bounds.Y, bounds.Width, bounds.Height);
                            var fieldRect = new RectF32(fieldBox.X, fieldBox.Y, fieldBox.Width, fieldBox.Height);
                            var fieldColors = field.Colors ?? TextInputRenderer.Colors;
                            if (disabled)
                            {
                                // Dimmed as the label beside it is, and not a field: one that kept its hit took
                                // the press, the Tab and the typing of a form that says it is not to be used.
                                fieldColors = fieldColors.DisabledOver(behind);
                                RenderDisabledTextInput(field.State, fieldRect, fp, fieldPx, fieldColors, lead,
                                    hoverTexts.Count > 0 ? hoverTexts.Peek().Text : null);
                            }
                            else
                            {
                                // FocusOnOpen only travels: the painter reports the request on the region and
                                // takes no focus of its own. Acting on it here would fire once per frame and
                                // from inside a paint, where "is the field that has the keyboard still on
                                // screen" cannot be answered yet -- the rest of the frame has not been drawn.
                                RenderTextInput(field.State, fieldRect, fp, fieldPx, fieldColors, lead, field.FocusOnOpen);
                            }

                            // Drawn HERE rather than inside TextInputRenderer, which is static and has no
                            // icon drawing of its own: the renderer only has to leave the room, and the
                            // widget that owns DrawLayoutIcon fills it. Seated at the field's side padding,
                            // vertically centred, and in the field's own text colour, so it belongs to the
                            // box rather than sitting on it.
                            if (field.LeadingIcon is { } leadingKind)
                            {
                                var markSide = TextInputRenderer.LeadingIconSize(fieldPx);
                                DrawLayoutIcon(leadingKind,
                                    new RectF32(
                                        fieldBox.X + TextInputRenderer.HorizontalPadding(fieldPx),
                                        fieldBox.Y + (fieldBox.Height - markSide) / 2f,
                                        markSide, markSide),
                                    fieldColors.Placeholder);
                            }

                            break;
                        case Layout.Content.TextEditor editor:
                            // As the field above: drawing it and registering its hit are one call, so declaring the
                            // editor is sufficient. The line is what the engine measured the box with, taken from
                            // the same context, so the rows painted are the rows the height was sized for.
                            var editorPx = editor.FontSize * ctx.FontScale;
                            var editorLine = ctx.MeasureText("Ag".AsSpan(), editor.FontSize).Height;
                            var editorBox = PixelBoxOf(bounds.X, bounds.Y, bounds.Width, bounds.Height);
                            if (disabled)
                            {
                                RenderDisabledTextEditor(editor.State, editorBox.X, editorBox.Y, editorBox.Width, editorBox.Height,
                                    fp, editorPx, editorLine, ctx.Scale,
                                    (editor.Colors ?? TextInputRenderer.Colors).DisabledOver(behind));
                                break;
                            }

                            RenderTextEditor(editor.State, editorBox.X, editorBox.Y, editorBox.Width, editorBox.Height,
                                fp, editorPx, editorLine, ctx.Scale, editor.Colors, editor.FocusOnOpen);
                            break;
                        case Layout.Content.Slider slider:
                        {
                            // Enabled is the CONTENT's own flag (a caller disabling this one slider while
                            // the row around it stays live), and the ambient node-level "disabled" folds
                            // into it rather than replacing it: a slider inside a disabled panel is
                            // exactly as inert as a slider whose own state says so.
                            var sliderState = slider.State;
                            var sliderDisabled = disabled || !sliderState.Enabled;
                            var span = sliderState.Max - sliderState.Min;
                            var frac = span > 0f
                                ? Math.Clamp((sliderState.Value - sliderState.Min) / span, 0f, 1f)
                                : 0f;

                            var fillColor = sliderDisabled ? DimTowards(slider.FillColor, behind) : slider.FillColor;
                            var chrome = sliderDisabled
                                ? new TrackSliderChrome(
                                    DimTowards(slider.Chrome.TrackBackground, behind),
                                    DimTowards(slider.Chrome.Handle, behind))
                                : slider.Chrome;
                            (RGBAColor32, float)? roundThumb = slider.RoundThumb
                                ? (sliderDisabled ? DimTowards(slider.ThumbRing, behind) : slider.ThumbRing, slider.ThumbRingWidth)
                                : null;

                            DrawTrackSliderVisual(bounds.X, bounds.Width, bounds.Y + bounds.Height / 2f,
                                bounds.Y, bounds.Height, frac, fillColor, chrome, ctx.Scale, roundThumb);

                            // draw == hit: the drag reads the SAME rect it was just painted into, captured
                            // once here rather than re-derived from wherever the press lands.
                            var track = new RectF32(bounds.X, bounds.Y, bounds.Width, bounds.Height);
                            RegisterClickable(new ClickableRegion(
                                bounds.X, bounds.Y, bounds.Width, bounds.Height,
                                new HitResult.SliderStateHit(sliderState), null,
                                sliderDisabled ? CursorKind.NotAllowed : null)
                            {
                                OnPress = sliderDisabled ? null : press => BeginSliderDrag(sliderState, track, press),
                                IsDisabled = sliderDisabled,
                            });
                            break;
                        }
                        case Layout.Content.Fill { Key: SelectionKey } when _selectionOptedIn:
                            PaintSelection(new RectF32(bounds.X, bounds.Y, bounds.Width, bounds.Height));
                            break;
                        case Layout.Content.Fill fill:
                            drawFill?.Invoke(fill, new RectF32(bounds.X, bounds.Y, bounds.Width, bounds.Height));
                            break;
                    }
                }
            }

            // A scrolled node whose subtree ran to the end of the tree is left open by the loop above,
            // which only closes one on meeting the next node outside it.
            while (scrolls.Count > 0)
            {
                var (_, leaving, _) = scrolls.Pop();
                leaving.DrawScrollBar(FillRect);
                RegisterScrollBar(leaving);
                PopClip();
            }

            _paintScratch = scratch;
        }

        /// <summary>The depth stacks <see cref="PaintLayout(ImmutableArray{Layout.ArrangedNode{float}}, PixelMeasureContext{TSurface}, Action{Layout.Content.Fill, RectF32}?)"/>
        /// resolves enclosing links, hit scopes, backgrounds and scrolls with, kept between paints.</summary>
        private sealed class PaintScratch
        {
            public readonly Stack<(int Depth, string Url)> Links = new();
            public readonly Stack<(int Depth, Rect<float> Bounds)> HitScopes = new();
            public readonly Stack<(int Depth, Rect<float> Bounds, bool Selected, int Order)> RowScopes = new();
            public readonly Stack<(int Depth, RGBAColor32 Color)> Backgrounds = new();
            public readonly Stack<(int Depth, string Text)> HoverTexts = new();
            public readonly Stack<(int Depth, ListScrollController Scroll, RectF32 Clip)> Scrolls = new();

            public void Clear()
            {
                Links.Clear();
                HitScopes.Clear();
                RowScopes.Clear();
                Backgrounds.Clear();
                HoverTexts.Clear();
                Scrolls.Clear();
            }
        }

        private PaintScratch? _paintScratch;

        /// <summary>
        /// Registers the bar just drawn as a press region, on top of the rows registered before it, so a press
        /// on the thumb or the track reaches the controller through the router alone
        /// (<see cref="ListScrollController.BeginScrollBarPress"/>). A decorative or absent bar, or a list that
        /// fits, registers nothing: the rows beneath keep the press.
        /// </summary>
        private void RegisterScrollBar(ListScrollController scroll)
        {
            if (scroll.InteractiveScrollBarRect is { } bar)
            {
                RegisterClickable(bar.X, bar.Y, bar.Width, bar.Height, new HitResult.ChromeHit(),
                    cursor: CursorKind.Default, onPress: scroll.BeginScrollBarPress);
            }
        }

        /// <summary>The farthest from the origin, in surface pixels, a placed image may reach and still be drawn.</summary>
        private const float MaxImageExtent = 1 << 24;

        /// <summary>How many surface-lengths a drawing may be rasterised at before it is scaled down.</summary>
        private const long ImageRasterSurfaces = 4;

        /// <summary>
        /// The size to rasterise a picture placed <paramref name="width"/> x <paramref name="height"/> pixels at: the
        /// placed size, scaled down uniformly (at least 1 a side) when either side is over <paramref name="cap"/>.
        /// </summary>
        internal static (int Width, int Height) RasterSize(int width, int height, long cap)
        {
            var longer = Math.Max(width, height);
            if (longer <= cap) return (width, height);
            var k = (double)cap / longer;
            return (Math.Max(1, (int)(width * k)), Math.Max(1, (int)(height * k)));
        }

        /// <summary>Whether an arranged rect shows at all inside a scrolled node's viewport.</summary>
        private static bool Intersects(RectF32 clip, Rect<float> bounds)
            => bounds.X < clip.Right && bounds.X + bounds.Width > clip.X
               && bounds.Y < clip.Bottom && bounds.Y + bounds.Height > clip.Y;

        /// <summary>The part of an arranged rect inside a scrolled node's viewport.</summary>
        private static Rect<float> Intersect(RectF32 clip, Rect<float> bounds)
        {
            var x0 = MathF.Max(clip.X, bounds.X);
            var y0 = MathF.Max(clip.Y, bounds.Y);
            var x1 = MathF.Min(clip.Right, bounds.X + bounds.Width);
            var y1 = MathF.Min(clip.Bottom, bounds.Y + bounds.Height);
            return new Rect<float>(x0, y0, MathF.Max(0f, x1 - x0), MathF.Max(0f, y1 - y0));
        }

        /// <summary>
        /// Convenience: <see cref="ArrangeLayout(Layout.Node, RectF32, string?, DesignScale?)"/> + <see cref="PaintLayout(ImmutableArray{Layout.ArrangedNode{float}}, string?, DesignScale?, Action{Layout.Content.Fill, RectF32}?)"/> in one call.
        /// <paramref name="fontPath"/> defaults to the widget's <see cref="FontPath"/> and
        /// <paramref name="scale"/> to its <see cref="Scale"/>.
        /// </summary>
        protected ImmutableArray<Layout.ArrangedNode<float>> RenderLayout(Layout.Node root, RectF32 bounds, string? fontPath = null,
            DesignScale? scale = null, Action<Layout.Content.Fill, RectF32>? drawFill = null)
            => RenderLayout(root, bounds, DefaultContext(fontPath, scale), drawFill);

        /// <summary>
        /// <see cref="RenderLayout(Layout.Node, RectF32, string?, DesignScale?, Action{Layout.Content.Fill, RectF32}?)"/>
        /// with an explicit measure context, threaded through BOTH halves — one object answers measure and
        /// paint, so the two cannot drift.
        /// </summary>
        protected ImmutableArray<Layout.ArrangedNode<float>> RenderLayout(Layout.Node root, RectF32 bounds,
            PixelMeasureContext<TSurface> ctx, Action<Layout.Content.Fill, RectF32>? drawFill = null)
        {
            var arranged = ArrangeLayout(root, bounds, ctx);
            PaintLayout(arranged, ctx, drawFill);
            return arranged;
        }

        // --- Drawing helpers ---

        /// <summary>
        /// Restricts drawing to this rect until <see cref="PopClip"/> — the x/y/w/h form of
        /// <see cref="Renderer{TSurface}.PushClip"/>, which takes a <see cref="RectInt"/> and so takes
        /// its corners in the opposite order to every other rect a widget states. Nests: a push inside
        /// a push draws in the intersection, so a child states its own bounds and nothing else.
        /// </summary>
        protected void PushClip(float x, float y, float w, float h)
            => Renderer.PushClip(new RectInt(new PointInt((int)(x + w), (int)(y + h)), new PointInt((int)x, (int)y)));

        /// <summary>
        /// The whole pixels a field or an editor arranged at this rect is drawn on: each edge cut down to its pixel, as
        /// <see cref="FillRect(float, float, float, float, RGBAColor32, float)"/>, a border and a clip take theirs, so it stands
        /// exactly on its row's ground.
        /// </summary>
        /// <remarks>
        /// Its corner and its size were rounded instead, each on its own. In a row from 484.6 to 510.6 the ground goes from 484 up to
        /// 510 and the field went from 485 up to 511: a pixel under its row, with its lower edge on the next row's first line, whose
        /// ground then covered it.
        /// </remarks>
        private static (int X, int Y, int Width, int Height) PixelBoxOf(float x, float y, float w, float h)
            => ((int)x, (int)y, (int)(x + w) - (int)x, (int)(y + h) - (int)y);

        /// <summary>Restores the enclosing clip, or the whole surface at the outermost level. Throws
        /// when nothing is pushed — see <see cref="Renderer{TSurface}.PopClip"/>.</summary>
        protected void PopClip() => Renderer.PopClip();

        protected void FillRect(float x, float y, float w, float h, RGBAColor32 color)
            => FillRect(x, y, w, h, color, cornerRadius: 0f);

        /// <summary>
        /// Fills a rect, optionally with rounded corners. A <paramref name="cornerRadius"/> of 0 routes to
        /// <see cref="Renderer{TSurface}.FillRectangle"/> so the untouched path stays byte-identical; a
        /// positive one goes through <see cref="Renderer{TSurface}.FillRoundedRectangle"/>, which a GPU
        /// backend may override with a single SDF quad.
        /// <para>
        /// The radius is expected in <b>surface</b> pixels here (already multiplied by the DPI scale),
        /// unlike <see cref="Layout.Node.CornerRadius"/>, which is in design units.
        /// </para>
        /// </summary>
        protected void FillRect(float x, float y, float w, float h, RGBAColor32 color, float cornerRadius)
        {
            if (w <= 0 || h <= 0) return;
            var rect = new RectInt(new PointInt((int)(x + w), (int)(y + h)), new PointInt((int)x, (int)y));
            if (cornerRadius > 0f)
            {
                Renderer.FillRoundedRectangle(rect, color, cornerRadius);
            }
            else
            {
                Renderer.FillRectangle(rect, color);
            }
        }

        /// <summary>
        /// Draws a baked glyph coverage mask (see <see cref="IconBaker"/>) as a tinted mark.
        /// </summary>
        /// <remarks>
        /// <para>The one place a baked icon is painted, so every host gets the same result instead of
        /// re-implementing the loop. The run's own coverage MODULATES the ink's alpha rather than replacing
        /// it, which is what makes a baked mark dim exactly as the label beside it does -- the property a
        /// colour-emoji glyph cannot have.</para>
        /// <para>Row and column boundaries are SNAPPED to whole pixels rather than passed through as
        /// floats, and that is load-bearing: <see cref="FillRect(float, float, float, float, RGBAColor32)"/> truncates its rect to int, so a scaled
        /// row of height 0.97 can round to zero height and vanish, leaving gaps through the mark. Snapping
        /// each edge and taking the difference makes consecutive rows tile by construction, whatever the
        /// scale.</para>
        /// </remarks>
        /// <param name="mask">The baked coverage, at whatever size it was baked.</param>
        /// <param name="x">Left edge of the square to draw into, in surface pixels.</param>
        /// <param name="y">Top edge of the square to draw into, in surface pixels.</param>
        /// <param name="size">Edge of that square. The mask is scaled to it.</param>
        /// <param name="ink">The colour to tint with; its alpha scales the whole mark.</param>
        protected void DrawCoverageMask(in IconBaker.CoverageMask mask, float x, float y, float size,
            RGBAColor32 ink)
        {
            if (mask.IsEmpty || size <= 0f || mask.Size <= 0)
            {
                return;
            }

            var scale = size / mask.Size;
            foreach (var run in mask.Runs)
            {
                var x0 = MathF.Round(x + (run.X * scale));
                var x1 = MathF.Round(x + ((run.X + run.Width) * scale));
                var y0 = MathF.Round(y + (run.Y * scale));
                var y1 = MathF.Round(y + ((run.Y + 1) * scale));

                var alpha = (byte)(ink.Alpha * run.Alpha / 255);
                FillRect(x0, y0, MathF.Max(1f, x1 - x0), MathF.Max(1f, y1 - y0),
                    new RGBAColor32(ink.Red, ink.Green, ink.Blue, alpha));
            }
        }

        /// <summary>
        /// Draws a line between two points with the given color and thickness.
        /// </summary>
        protected void DrawLine(float x0, float y0, float x1, float y1, RGBAColor32 color, int thickness = 1)
            => Renderer.DrawLine(x0, y0, x1, y1, color, thickness);

        /// <summary>
        /// Fills a circle centered at (<paramref name="cx"/>, <paramref name="cy"/>).
        /// </summary>
        protected void FillCircle(float cx, float cy, float radius, RGBAColor32 color)
        {
            if (radius <= 0) return;
            var r = (int)radius;
            Renderer.FillEllipse(
                new RectInt(new PointInt((int)(cx + r), (int)(cy + r)), new PointInt((int)(cx - r), (int)(cy - r))),
                color);
        }

        /// <summary>
        /// Draws a circle outline centered at (<paramref name="cx"/>, <paramref name="cy"/>).
        /// Delegates to <see cref="Renderer{TSurface}.DrawEllipse(in RectInt, RGBAColor32, float)"/> for GPU-efficient rendering
        /// when available.
        /// </summary>
        protected void DrawCircle(float cx, float cy, float radius, RGBAColor32 color, float strokeWidth = 1f)
        {
            if (radius <= 0) return;
            var r = (int)radius;
            Renderer.DrawEllipse(
                new RectInt(new PointInt((int)(cx + r), (int)(cy + r)), new PointInt((int)(cx - r), (int)(cy - r))),
                color, strokeWidth);
        }

        /// <summary>
        /// Draws an ellipse outline bounded by the given rectangle.
        /// </summary>
        protected void DrawEllipse(float x, float y, float w, float h, RGBAColor32 color, float strokeWidth = 1f)
        {
            if (w <= 0 || h <= 0) return;
            Renderer.DrawEllipse(
                new RectInt(new PointInt((int)(x + w), (int)(y + h)), new PointInt((int)x, (int)y)),
                color, strokeWidth);
        }

        /// <summary>
        /// Fills an axis-aligned ellipse bounded by the given rectangle.
        /// </summary>
        protected void FillEllipse(float x, float y, float w, float h, RGBAColor32 color)
        {
            if (w <= 0 || h <= 0) return;
            Renderer.FillEllipse(
                new RectInt(new PointInt((int)(x + w), (int)(y + h)), new PointInt((int)x, (int)y)),
                color);
        }

        protected void DrawText(ReadOnlySpan<char> text, string fontPath, float x, float y, float w, float h,
            float fontSize, RGBAColor32 color, TextAlign horizAlign = TextAlign.Near, TextAlign vertAlign = TextAlign.Center)
            => DrawText(text, fontPath, FontFallback, EmojiFontPath, x, y, w, h, fontSize, color, horizAlign, vertAlign);

        /// <summary>
        /// <see cref="DrawText(ReadOnlySpan{char}, string, float, float, float, float, float, RGBAColor32, TextAlign, TextAlign)"/>
        /// with an explicit fallback resolver and emoji face, so a layout paint can draw with exactly the faces its
        /// measure used rather than with whatever the widget currently has set.
        /// </summary>
        private void DrawText(ReadOnlySpan<char> text, string fontPath, FontFallbackResolver? fallback, string? emojiFont,
            float x, float y, float w, float h,
            float fontSize, RGBAColor32 color, TextAlign horizAlign, TextAlign vertAlign)
        {
            if (string.IsNullOrEmpty(fontPath)) return;

            // The resolver for this run's face (idempotent), so a hand-placed run in a bold or mono face keeps that face
            // as its primary, as the measure (TextFit.Measure) assumes.
            fallback = fallback?.ForFace(fontPath);

            // A run draws with exactly one font, so any string whose glyphs don't all live in one face has
            // to be split. The general form is coverage-driven: ask the resolver which font covers each
            // codepoint. PrimaryCoversAll is allocation-free and true for essentially all chrome, so the
            // split machinery only engages for the strings that actually need it.
            if (fallback is not null && !fallback.PrimaryCoversAll(text))
            {
                DrawCoverageRuns(text, fallback, x, y, w, h, fontSize, color, horizAlign, vertAlign);
                return;
            }

            // Mixed text + emoji needs two fonts, because a run is drawn with exactly one. Without this an
            // emoji inside ordinary text renders as blank space (a text font has no pictograph glyphs), which
            // is why callers used to have to pass the emoji font AS the font and therefore could never put a
            // glyph and a label in the same string. Superseded by the resolver above when one is set; kept
            // for widgets that declare only an emoji font.
            if (emojiFont is { } emoji && EmojiRuns.Applies(emoji, fontPath, text))
            {
                DrawMixedEmojiText(text, fontPath, emoji, x, y, w, h, fontSize, color, horizAlign, vertAlign);
                return;
            }

            Renderer.DrawText(text, fontPath, fontSize, color,
                new RectInt(new PointInt((int)(x + w), (int)(y + h)), new PointInt((int)x, (int)y)),
                horizAlign, vertAlign);
        }

        // Reusable scratch for the coverage split — a widget paints on the render thread, one string at a
        // time, so a single list per widget keeps the fallback path allocation-free.
        private List<FontFallbackResolver.FontRun>? _coverageRuns;
        private float[]? _coverageWidths;

        private void DrawCoverageRuns(ReadOnlySpan<char> text, FontFallbackResolver fallback,
            float x, float y, float w, float h, float fontSize, RGBAColor32 color,
            TextAlign horizAlign, TextAlign vertAlign)
        {
            var runs = _coverageRuns ??= [];
            fallback.CoverageRuns(text, runs);
            if (runs.Count == 0) return;

            // Split and measure ONCE: alignment needs the total before anything can be placed, so the widths
            // are kept rather than recomputed on a second pass over the same runs.
            if (_coverageWidths is null || _coverageWidths.Length < runs.Count)
                _coverageWidths = new float[Math.Max(runs.Count, 8)];
            var widths = _coverageWidths;

            var total = 0f;
            for (var i = 0; i < runs.Count; i++)
            {
                var (start, length, runFont) = runs[i];
                widths[i] = Renderer.MeasureText(text.Slice(start, length), runFont, fontSize).Width;
                total += widths[i];
            }

            var cursor = horizAlign switch
            {
                TextAlign.Center => x + (w - total) / 2f,
                TextAlign.Far => x + w - total,
                _ => x,
            };

            for (var i = 0; i < runs.Count; i++)
            {
                var (start, length, runFont) = runs[i];
                Renderer.DrawText(text.Slice(start, length), runFont, fontSize, color,
                    new RectInt(
                        new PointInt((int)(cursor + widths[i]), (int)(y + h)),
                        new PointInt((int)cursor, (int)y)),
                    TextAlign.Near, vertAlign);
                cursor += widths[i];
            }
        }

        /// <summary>
        /// Draws <paramref name="text"/> as alternating text/emoji runs, each with its own font, laid out
        /// left to right and aligned as a whole.
        /// <para>
        /// Alignment is resolved from the summed width of every run, then each run is drawn
        /// <see cref="TextAlign.Near"/> inside its own slice -- so a centred or right-aligned mixed string
        /// lands where a single-font one would, rather than each run centring itself.
        /// </para>
        /// </summary>
        private void DrawMixedEmojiText(ReadOnlySpan<char> text, string fontPath, string emojiFont,
            float x, float y, float w, float h, float fontSize, RGBAColor32 color,
            TextAlign horizAlign, TextAlign vertAlign)
        {
            // Alignment needs the total before anything can be placed, so the total comes
            // from one walk over the runs (EmojiRuns, the same split the layout measure uses) and the second walk
            // draws them, measuring each run again. Nothing is allocated for the split.
            var total = EmojiRuns.Measure(Renderer, text, fontPath, emojiFont, fontSize);

            var cursor = horizAlign switch
            {
                TextAlign.Center => x + (w - total) / 2f,
                TextAlign.Far => x + w - total,
                _ => x,
            };

            var index = 0;
            while (EmojiRuns.NextRun(text, ref index, out var start, out var length, out var isEmoji))
            {
                var run = text.Slice(start, length);
                var runFont = isEmoji ? emojiFont : fontPath;
                var width = Renderer.MeasureText(run, runFont, fontSize).Width;
                Renderer.DrawText(run, runFont, fontSize, color,
                    new RectInt(
                        new PointInt((int)(cursor + width), (int)(y + h)),
                        new PointInt((int)cursor, (int)y)),
                    TextAlign.Near, vertAlign);
                cursor += width;
            }
        }

        /// <summary>
        /// Draws a run of text AND registers it as a selectable region for this frame. Unless the host
        /// has opted into native text rendering
        /// (<see cref="Renderer{TSurface}.HostRendersSelectableText"/>, default off) this is
        /// <see cref="DrawText(ReadOnlySpan{char}, string, float, float, float, float, float, RGBAColor32, TextAlign, TextAlign)"/> plus a region registration; a host that HAS opted in (web with a DOM
        /// text layer) gets the region ONLY and paints a real, selectable DOM node over the rect itself.
        /// <para>
        /// Takes an immutable <see cref="string"/> (not a <c>ReadOnlySpan&lt;char&gt;</c>) on purpose: the
        /// region has to outlive the frame for the host to read after paint, so a durable reference is
        /// stored with ZERO copy -- the raster backend never allocates, and the web host hands the same
        /// string straight to JS. Selectable text is always string-backed (panel/detail readouts), so this
        /// costs nothing at the call site.
        /// </para>
        /// <para>
        /// Use for stable, read-only text worth selecting/copying -- info panels, detail readouts. Do NOT
        /// use for high-churn scene labels (sky-map star/constellation names reflow every pan frame); those
        /// stay on <see cref="DrawText(ReadOnlySpan{char}, string, float, float, float, float, float, RGBAColor32, TextAlign, TextAlign)"/> so they never spill into the host's DOM/selection layer.
        /// </para>
        /// <para>
        /// Pass <paramref name="href"/> to mark the run as a hyperlink (see
        /// <see cref="SelectableTextRegion.Href"/>): a DOM host renders a real <c>&lt;a href&gt;</c>; the
        /// raster path is unchanged (no navigation model), so links are a web-only progressive enhancement.
        /// </para>
        /// </summary>
        protected void DrawSelectableText(string text, string fontPath, float x, float y, float w, float h,
            float fontSize, RGBAColor32 color, TextAlign horizAlign = TextAlign.Near, TextAlign vertAlign = TextAlign.Center,
            string? href = null)
            => DrawSelectableText(text, fontPath, FontFallback, EmojiFontPath, x, y, w, h, fontSize, color, horizAlign, vertAlign, href);

        /// <summary>
        /// <see cref="DrawSelectableText(string, string, float, float, float, float, float, RGBAColor32, TextAlign, TextAlign, string?)"/>
        /// with an explicit fallback resolver, mirroring the <see cref="DrawText(ReadOnlySpan{char}, string, float, float, float, float, float, RGBAColor32, TextAlign, TextAlign)"/>
        /// pair — so a layout paint draws with exactly the resolver its MEASURE used rather than with
        /// whatever the widget currently has set. Without this overload, routing a linked run through
        /// selectable text would silently drop back to the widget's resolver and split the string
        /// differently from the arrange that sized its rect.
        /// </summary>
        private void DrawSelectableText(string text, string fontPath, FontFallbackResolver? fallback, string? emojiFont,
            float x, float y, float w, float h,
            float fontSize, RGBAColor32 color, TextAlign horizAlign, TextAlign vertAlign, string? href)
        {
            if (string.IsNullOrEmpty(fontPath) || string.IsNullOrEmpty(text)) return;
            if (!Renderer.HostRendersSelectableText)
            {
                DrawText(text.AsSpan(), fontPath, fallback, emojiFont, x, y, w, h, fontSize, color, horizAlign, vertAlign);
            }
            _selectableText.Add(new SelectableTextRegion(
                x, y, w, h, text, fontPath, fontSize, color, horizAlign, vertAlign, href)
            {
                FontFallback = fallback,
                EmojiFontPath = emojiFont,
            });
        }

        /// <summary>
        /// The selectable-text regions registered during the last render pass, in paint order, as a
        /// ZERO-COPY view over the internal frame list (no allocation, O(1) -- this API can carry
        /// thousands of runs per frame in a document viewer, so a defensive array copy is off the table).
        /// <para>
        /// Lifetime contract: the view stays valid until the widget's NEXT Render pass
        /// (<see cref="BeginFrame"/> clears the backing list) -- in a render-on-demand host that can be
        /// arbitrarily long, so a reader that skips a frame loses nothing; this is snapshot state (a
        /// stale overlay reconciles fully on the next read), not an event stream. The reader must be the
        /// same thread that runs Render (it is the frame driver itself), which makes a torn read
        /// structurally impossible; the ref-struct nature of <see cref="ReadOnlySpan{T}"/> additionally
        /// prevents stashing the view across frames. If a cross-thread consumer ever appears, switch this
        /// to a published immutable snapshot (CircularBuffer / ImmutableArray-CAS pattern) instead.
        /// </para>
        /// </summary>
        public ReadOnlySpan<SelectableTextRegion> SelectableTextRegions
            => CollectionsMarshal.AsSpan(_selectableText);

        /// <summary>
        /// Fills a horizontal text bar with <paramref name="bgColor"/> and draws a single line of
        /// <paramref name="text"/> inside it.  The text rect is inset by <paramref name="horizontalPadding"/>
        /// on each side; vertical alignment defaults to <see cref="TextAlign.Center"/> so the text is
        /// centred within the bar height without a manual y-nudge.
        /// </summary>
        /// <param name="text">The text to render.</param>
        /// <param name="fontPath">Path to the font file; no-op when null or empty.</param>
        /// <param name="x">Left edge of the bar, in pixels.</param>
        /// <param name="y">Top edge of the bar, in pixels.</param>
        /// <param name="w">Width of the bar, in pixels.</param>
        /// <param name="h">Height of the bar, in pixels.</param>
        /// <param name="fontSize">Font size in points/pixels.</param>
        /// <param name="bgColor">Background fill color.</param>
        /// <param name="textColor">Text color.</param>
        /// <param name="horizontalPadding">Pixels inset from left and right edges before drawing text (default 8).</param>
        /// <param name="alignX">Horizontal text alignment within the inset rect (default <see cref="TextAlign.Near"/>).</param>
        /// <param name="alignY">Vertical text alignment within the bar height (default <see cref="TextAlign.Center"/>).</param>
        protected void RenderTextBar(
            ReadOnlySpan<char> text,
            string fontPath,
            float x, float y, float w, float h,
            float fontSize,
            RGBAColor32 bgColor,
            RGBAColor32 textColor,
            float horizontalPadding = 8f,
            TextAlign alignX = TextAlign.Near,
            TextAlign alignY = TextAlign.Center)
        {
            FillRect(x, y, w, h, bgColor);
            DrawText(text, fontPath,
                x + horizontalPadding, y, w - horizontalPadding * 2f, h,
                fontSize, textColor, alignX, alignY);
        }
    }
}
