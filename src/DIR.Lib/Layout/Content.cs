namespace DIR.Lib.Layout;

/// <summary>
/// The paintable + hit-testable payload of a <see cref="Node.Leaf"/>. Surface-neutral: it says
/// <i>what</i> to measure/draw, not <i>how</i> -- a per-surface painter interprets the concrete record.
/// The engine only needs <see cref="Text"/>/<see cref="Box"/>/<see cref="Fill"/> to compute intrinsic
/// (Auto) sizes; <see cref="Node.Hit"/> is the click region the painter auto-binds to the arranged rect.
/// </summary>
public abstract record Content
{
    /// <summary>A text run. Intrinsic size = the measure context's glyph metrics (px) / char count (cells).</summary>
    public sealed record Text(string Value, float FontSize = 14f) : Content
    {
        /// <summary>Glyph colour (default white). Surface-neutral -- Vulkan uses it directly, the TUI maps it to the nearest SGR.</summary>
        public RGBAColor32 Color { get; init; } = new(0xff, 0xff, 0xff, 0xff);

        /// <summary>Horizontal alignment of the text within the leaf's arranged rect.</summary>
        public TextAlign HAlign { get; init; } = TextAlign.Near;

        /// <summary>
        /// Measure the node as if it held this text instead of <see cref="Value"/>. For a readout whose
        /// content changes while its box must not: a zoom percentage reserves the room "1000%" needs and
        /// stops the legend beside it shuffling sideways on every scroll notch.
        /// <para>
        /// Without it the caller measures a sample string itself, converts to a fixed width, and caches
        /// that against every input that could invalidate it — re-deriving what the measure pass does,
        /// in the one place that cannot see the font the painter will actually use. Pair it with
        /// <see cref="HAlign"/> = <see cref="TextAlign.Center"/>, or the shorter live value sits at one
        /// end of the room it reserved.
        /// </para>
        /// </summary>
        public string? WidthSample { get; init; }

        /// <summary>Vertical alignment of the text within the leaf's arranged rect.</summary>
        public TextAlign VAlign { get; init; } = TextAlign.Center;

        /// <summary>
        /// Which end to sacrifice when the run does not fit its arranged rect. Intrinsic to the run for the
        /// same reason <see cref="Color"/> and <see cref="HAlign"/> are: only the author knows which half
        /// carries the meaning. See <see cref="TextTrim"/>.
        /// <para>
        /// Honoured by BOTH painters. Console.Lib's <c>CellLayout</c> cuts because a cell surface measures
        /// in whole characters and has to; the pixel painter fits the run to its arranged rect through
        /// <see cref="TextFit.ForWidth{TSurface}(Renderer{TSurface}, string, string, FontFallbackResolver?, float, float, TextTrim, float)"/>, which also implements <see cref="TextTrim.Shrink"/> (scale the
        /// run down) and <see cref="TextTrim.None"/> (let it overhang).
        /// <para>
        /// It is not cosmetic on either surface: <c>DrawText</c> starts at the rect edge and keeps going,
        /// so an unfitted over-wide run draws straight over its neighbour on whichever sizes happen not to
        /// fit.
        /// </para>
        /// </para>
        /// </summary>
        public TextTrim Trim { get; init; } = TextTrim.End;

        /// <summary>
        /// This run's characters can be selected and copied, the way a paragraph on a web page can and a
        /// readout drawn as glyphs into a texture cannot. Off by default: a raster host has to be ASKED to
        /// put a run into its selection layer, because everything it draws is glyphs and the layer is not
        /// free.
        /// <para>
        /// Declared on the RUN rather than switched on per host, for the reason a
        /// <see cref="HitResult.LinkHit"/> is: only the author knows which text is content the reader may
        /// want to take away (a coordinate, an error message, a file path) and which is chrome. A painter
        /// meeting it routes the run through <c>DrawSelectableText</c> -- the same path linked text already
        /// takes -- so a DOM host overlays a real selectable span and a terminal host can offer a native
        /// drag-select, both from one authored tree.
        /// </para>
        /// <para>
        /// Marking a run costs nothing where the host cannot act on it: the glyphs are drawn identically
        /// and the region is simply never read.
        /// </para>
        /// </summary>
        public bool Selectable { get; init; }

        /// <summary>
        /// Draws a 1-unit rule under the measured run, in <see cref="Color"/>, while the pointer is within the
        /// nearest node with a hit that holds this one (the leaf itself when it is clickable), so the whole of a link's
        /// region, a trailing arrow included, underlines its text. For a hyperlink. The pixel painter honours it; Console.Lib's cell painter does not yet.
        /// </summary>
        public bool UnderlineOnHover { get; init; }

        /// <summary>
        /// The weight of the run: <see cref="TextWeight.Regular"/> (the default, drawn exactly as before) or
        /// <see cref="TextWeight.Bold"/>, for a heading or a section label. The pixel painter resolves it to
        /// the bold face the widget was given (<see cref="WindowUiSettings.BoldFontPath"/>) and measures with it,
        /// and falls back to the regular face when none is set, so a host that supplies no bold face draws and
        /// measures as it always did. Console.Lib's cell painter may map it to SGR bold; init-only, so the
        /// record's constructor keeps its shape.
        /// </summary>
        public TextWeight Weight { get; init; } = TextWeight.Regular;

        /// <summary>
        /// The face of the run: <see cref="TextFace.Ui"/> (the default) or <see cref="TextFace.Mono"/>, for a
        /// command line, a path or a code sample (<see cref="WindowUiSettings.MonoFontPath"/>; falls back to the
        /// regular face when none is set). A non-Ui face is drawn with that face alone: the widget's fallback
        /// chain is built around the Ui face and is not applied to it.
        /// </summary>
        public TextFace Face { get; init; } = TextFace.Ui;
    }

    /// <summary>A fixed-size piece (icon, swatch, separator, spacer) -- intrinsic size is <paramref name="Width"/> x <paramref name="Height"/> design units. The painter fills it only when <see cref="Color"/> is non-transparent, so a transparent Box is a pure spacer.</summary>
    public sealed record Box(float Width, float Height) : Content
    {
        /// <summary>Fill colour. Default transparent => the painter draws nothing (spacer). It is painted under the node's
        /// border and over its <see cref="Node.Background"/>, so it also hides a hover, pressed or focus fill: a box that is
        /// to change under the pointer states its colour with <c>Bg</c> instead.</summary>
        public RGBAColor32 Color { get; init; }
    }

    /// <summary>
    /// A picture (a decoded bitmap or a vector drawing) drawn into the node's content rect by <paramref name="Fit"/>.
    /// Its intrinsic (Auto) size is the picture's own size in design units. A pixel surface draws it; a CELL surface
    /// (Console.Lib) paints nothing for it yet, and a host that needs one there gives the node a fallback itself.
    /// A new content type rather than a parameter on an existing record, so no published constructor changes.
    /// </summary>
    /// <param name="Source">The picture, kept by the caller: the painter asks it for pixels every frame.</param>
    /// <param name="Fit">How the picture sits in the rect when their proportions differ.</param>
    public sealed record Image(PictureSource Source, ImageFit Fit = ImageFit.Contain) : Content;

    /// <summary>
    /// A small pictogram named by MEANING, so that each surface can draw it the way that surface actually
    /// can: the pixel painter constructs it from rectangles, a cell painter picks a block-element glyph.
    /// <para>
    /// A <see cref="Text"/> run carrying a symbol character looks simpler and is the wrong tool, because the
    /// two surfaces fail in opposite directions. On a pixel surface the glyph has to exist in the bound
    /// font, and a missing one arrives as .notdef -- an empty box exactly where the icon should be -- which
    /// is why apps that care draw these from rectangles instead. On a cell surface rectangles are not
    /// available at all, but the box-drawing and block-element ranges are precisely what a terminal font is
    /// relied on to carry. Naming the meaning rather than the drawing lets both be right at once.
    /// </para>
    /// </summary>
    /// <param name="Size">
    /// The mark's size in design units. This is both the intrinsic (Auto) size AND the size it is DRAWN at,
    /// centred in whatever rect it is arranged into and clamped by it -- so an icon in a taller button stays
    /// the size it asked for instead of growing to fill the button. That matters most beside a text run,
    /// where a mark scaled to its cell rather than to its declared size overshoots the word's cap height and
    /// reads as vertically misaligned even when the two are centred on the same row.
    /// <para>
    /// <b>Always a concrete number, whoever supplied it.</b> A caller that states no size gets one derived
    /// from the text beside it -- see <see cref="MatchesText"/> -- so a painter reads this field and never
    /// has to reconstruct a size of its own.
    /// </para>
    /// </param>
    public sealed record Icon(IconKind Kind, float Size = Icon.DefaultSize) : Content
    {
        /// <summary>
        /// The size a mark falls back to when nothing in scope names one: no text to match, and no size
        /// stated. Deliberately the same as <see cref="Text.FontSize"/>'s default, so a lone icon and a lone
        /// run are the same size for the same reason -- neither was told anything.
        /// </summary>
        public const float DefaultSize = 14f;

        /// <summary>
        /// Fraction of a text run's em that a mark beside it takes, when its size comes from that run
        /// (<see cref="MatchesText"/>).
        /// <para>
        /// It is an <b>x-height</b>, not a cap height. A kind inks the FULL square it declares where a glyph
        /// inks perhaps 80% of its em box, so a mark sized to cap height (~0.71 em on a humanist sans) reads
        /// distinctly heavier than the letters beside it; sized to the x-height it matches the visual weight
        /// of the lowercase body, which is what the eye reads as "the same size as that word". 0.54 is
        /// Noto Sans's x-height (0.536 em), and it is also where three chips in one consumer's window had
        /// independently converged by hand, at 7 units against a 13-unit label.
        /// </para>
        /// <para>
        /// A constant rather than a question put to the bound font, for two reasons that both have to hold:
        /// the size is resolved while the tree is being BUILT, before any font is bound or any measure
        /// context exists, and a cell surface has no x-height to report at all. The cost is that a face with
        /// an unusually small or large x-height is matched to the typical one rather than to itself.
        /// </para>
        /// </summary>
        public const float TextSizeRatio = 0.54f;

        /// <summary>Ink colour (default white), the same convention as <see cref="Text.Color"/>.</summary>
        public RGBAColor32 Color { get; init; } = new(0xff, 0xff, 0xff, 0xff);

        /// <summary>
        /// The caller stated no size, so <see cref="Size"/> was derived from a text run in the same
        /// container rather than declared -- <see cref="Builder.Icon"/> sets this, and the container
        /// factories (<see cref="Builder.HStack"/> and friends) do the deriving.
        /// <para>
        /// <b>Why the size cannot be the caller's to state.</b> A caret in a row next to a label is sized BY
        /// that label; every consumer call site was passing the same expression, spelled out a second time,
        /// and the two copies drift in silence -- nothing warns, and the mark simply looks wrong beside its
        /// own text. Worse, the fallback is unusable as a default: <see cref="DefaultSize"/> is a bare
        /// constant, so a consumer whose tree is authored in device pixels and takes the default gets a mark
        /// that does not scale with anything. Derived from the sibling run, the size is expressed in
        /// whatever unit that run is, so it is right under either convention without being told which.
        /// </para>
        /// <para>
        /// It records INTENT and stays set after resolution: <see cref="Size"/> is the resolved value either
        /// way, and this says where it came from -- which is what a layout dump needs in order to explain a
        /// mark nobody sized. The resolution reaches an icon that is a DIRECT child of the container holding
        /// the run (the run itself may be nested as deep as it likes); an icon wrapped in a container of its
        /// own is out of scope of the search and keeps <see cref="DefaultSize"/>, so state a size there.
        /// </para>
        /// </summary>
        public bool MatchesText { get; init; }
    }

    /// <summary>
    /// An editable single-line text field: the node IS the control.
    /// <para>
    /// A field can be expressed as a <see cref="Fill"/> plus a draw closure, and every consumer did exactly
    /// that before this leaf existed. The cost was never the closure -- it was the IDENTITY. A
    /// <see cref="Fill.Key"/> string is shared between the tree and a painter dictionary that nothing checks,
    /// so a key with no entry is a silently blank field rather than an error, and the closure re-states the
    /// font and size the tree already knows. <see cref="Fill"/> means "the app paints something arbitrary
    /// here", which describes a chart exactly and a text box not at all: DIR.Lib already owns a field's
    /// painting, its hit region, its focus semantics and its key handling.
    /// </para>
    /// <para>
    /// A painter meeting this leaf therefore renders the field AND registers a
    /// <see cref="HitResult.TextInputHit"/> over the arranged rect, which it cannot forget to do.
    /// Click-to-focus, blur-on-outside-click, Tab cycling (whose order is derived from region paint order,
    /// so it is the visual order automatically) and the I-beam cursor all follow from that one registration
    /// with no per-field wiring.
    /// </para>
    /// <para>
    /// <b>The node carries a reference to caller-owned mutable state.</b> That is the precedent
    /// <see cref="Node.OnClick"/> already sets by carrying a delegate closing over live state, and the tree is
    /// rebuilt per frame anyway. Ownership does not move: the consumer still owns the
    /// <see cref="TextInputState"/> and its commit wiring. It is also what makes fields created per camera or
    /// per OTA fall out for free -- they appear as hardware does, so they can never be statically declared
    /// controls the way a form designer emits them, but they are an ordinary loop in a per-frame tree.
    /// </para>
    /// </summary>
    /// <param name="State">The caller-owned field state: text, caret, selection and the commit callbacks.</param>
    /// <param name="FontSize">Text size in design units, as <see cref="Text.FontSize"/>.</param>
    public sealed record TextInput(TextInputState State, float FontSize = 14f) : Content
    {
        /// <summary>
        /// Palette for THIS field, or null for the shared <see cref="TextInputRenderer.Colors"/> -- the same
        /// per-call escape hatch <c>TextInputRenderer.Render</c> takes, for the field that genuinely differs
        /// (one inlaid in a toolbar chip too short to afford a fill, a border and a selection at once).
        /// </summary>
        public TextInputColors? Colors { get; init; }

        /// <summary>
        /// Measure the field as if it held this text, the same reservation
        /// <see cref="Text.WidthSample"/> makes and for a sharper reason: <b>a box that resizes while you
        /// type is a bug</b>. So the intrinsic width comes from this sample, or from
        /// <see cref="TextInputState.Placeholder"/> when it is null -- never from the live
        /// <see cref="TextInputState.Text"/>, which would relayout the row on every keystroke.
        /// <para>
        /// Intrinsic sizing is the fallback rather than the normal case: a field almost always takes its
        /// width from its row (<c>.Stretch()</c> inside a labelled row) and its height from the row's own
        /// height, so the measured size only decides anything under <c>Auto</c>.
        /// </para>
        /// </summary>
        public string? WidthSample { get; init; }

        /// <summary>
        /// A mark drawn INSIDE the field at its leading edge, with the text starting after it — the
        /// affordance that says what a box is for before anything has been typed in it. Null (the default)
        /// is a plain field, measured and painted exactly as before.
        /// <para>
        /// Inside rather than beside, which is the whole reason it belongs to the field: the field paints
        /// its own background and border, so a mark placed as a sibling in the row lands outside the box
        /// and reads as a button next to an input. Putting it here also means the room it needs is
        /// reserved by the MEASURE pass and left by the PAINT — see
        /// <see cref="TextInputRenderer.LeadingRoom"/>, which is the one place that number lives, for the
        /// same reason <see cref="TextInputRenderer.HorizontalPadding"/> is.
        /// </para>
        /// <para>
        /// A <see cref="TextInputState.Placeholder"/> says the same thing in words and is not a substitute: it is gone the
        /// moment the field has content, and this is exactly when a reader glancing back at a bar full of
        /// results needs to know which box was the query.
        /// </para>
        /// </summary>
        public IconKind? LeadingIcon { get; init; }

        /// <summary>
        /// This field wants the keyboard as soon as it appears -- the search box of a panel that has just
        /// opened, the editor a row turns into. The declarative form of the "activate this input" signal a
        /// consumer otherwise posts by hand from wherever it decided to open the panel.
        /// <para>
        /// <b>It never takes the keyboard off a field the user is typing in.</b> It fires only where
        /// <c>Focus.Current</c> is null or is itself no longer being painted, and only once per appearance:
        /// a tree is rebuilt every frame, so a naive reading of this flag would re-focus the field sixty
        /// times a second and hold the caret at the end of the value under the user's fingers. The rule is
        /// "the first painted field that asks, once, since it was last not painted".
        /// </para>
        /// <para>
        /// The painter only REPORTS the request, on the region it registers
        /// (<see cref="ClickableRegion.FocusOnOpen"/>); the rule above is applied after the frame is
        /// painted, because that is the only moment the whole painted set is known -- and "is the focused
        /// field still on screen" is exactly the question
        /// <see cref="TextInputFocus.BlurIfUnpainted"/> already answers there.
        /// </para>
        /// </summary>
        public bool FocusOnOpen { get; init; }
    }

    /// <summary>
    /// An editable multi-line text box: the node IS the control, as <see cref="TextInput"/> is for one line.
    /// A painter meeting it draws the box through <see cref="TextEditorRenderer"/> and registers a
    /// <see cref="HitResult.TextEditorHit"/> over the arranged rect, so click-to-focus, shift-click, drag
    /// selection, double- and triple-click, Tab order, the I-beam and the wheel over an overflowing box all follow
    /// from declaring it.
    /// <para>
    /// <b>Height follows the content.</b> The engine wraps the text to the width it is offered and sizes the box
    /// to that many lines, within the state's <see cref="TextEditorState.MinLines"/> and
    /// <see cref="TextEditorState.MaxLines"/>: it grows as the reader types up to the maximum, then scrolls. The
    /// bounds live on the state alone, so the box a parent arranged and the scroll that keeps the caret in view
    /// read the same number. A parent that arranges the box at another height wins, and the box scrolls inside it.
    /// </para>
    /// <para>
    /// The width is the field's rule, not the content's: a box that resizes while you type is a bug, so the
    /// intrinsic width comes from <see cref="WidthSample"/> or the placeholder, and a real one takes its width from
    /// its parent (<c>.Stretch()</c>).
    /// </para>
    /// </summary>
    /// <param name="State">The caller-owned editor state: text, caret, selection, line bounds and the commit callbacks.</param>
    /// <param name="FontSize">Text size in design units, as <see cref="Text.FontSize"/>.</param>
    public sealed record TextEditor(TextEditorState State, float FontSize = 14f) : Content
    {
        /// <summary>Palette for THIS editor, or null for the shared <see cref="TextInputRenderer.Colors"/>; see <see cref="TextInput.Colors"/>.</summary>
        public TextInputColors? Colors { get; init; }

        /// <summary>Measure the intrinsic width as if the box held this text, never the live text; see <see cref="TextInput.WidthSample"/>.</summary>
        public string? WidthSample { get; init; }

        /// <summary>This editor wants the keyboard as it first appears, without taking it off a field being typed in; see <see cref="TextInput.FocusOnOpen"/>.</summary>
        public bool FocusOnOpen { get; init; }
    }

    /// <summary>
    /// A draggable value in a range: the node IS the control, the same precedent <see cref="TextInput"/>
    /// sets for a field. A painter meeting this leaf draws it through the shared
    /// <c>PixelWidgetBase.DrawTrackSlider</c> track/fill/handle implementation (so a slider still has
    /// exactly one drawing, whether it is declared this way or hand-painted), registers a
    /// <see cref="HitResult.SliderStateHit"/> and arms its own drag: a press maps its X through
    /// <c>PixelWidgetBase.TrackFrac</c> to a new <see cref="SliderState.Value"/>, clamped to
    /// [<see cref="SliderState.Min"/>, <see cref="SliderState.Max"/>] and rounded to
    /// <see cref="SliderState.Step"/> where it is non-zero, and calls <see cref="SliderState.OnChanged"/>,
    /// on the press itself and on every move until release.
    /// <para>
    /// <b>The node carries a reference to caller-owned mutable state</b>, exactly as <see cref="TextInput"/>
    /// does: the consumer still owns <see cref="State"/> and its commit wiring, and a tree rebuilt every
    /// frame keeps reading the position the last drag left it at rather than one baked into the record.
    /// </para>
    /// <para>
    /// While <see cref="SliderState.Enabled"/> is false, the leaf paints dimmed (toward whatever background
    /// is behind it, the same rule a <see cref="Node.DisabledReason"/> subtree uses) and its region still
    /// registers, with no press bound, so it keeps its place and swallows a press rather than letting it
    /// fall through to whatever is behind it.
    /// </para>
    /// </summary>
    /// <param name="State">The caller-owned slider state: value, range, step and the change callback.</param>
    public sealed record Slider(SliderState State) : Content
    {
        /// <summary>
        /// The intrinsic (Auto) height in design units, when nothing else states one; the same "6" the
        /// track bar itself is drawn at (not shared code, since the paint reads its own arranged rect and
        /// never this constant, so a slider left to size itself is exactly as tall as the mark it draws,
        /// and a row that wants more gives it explicitly, as every existing hand-painted track slider
        /// already does with its own handle band).
        /// </summary>
        public const float TrackHeight = 6f;

        /// <summary>The played portion of the track and the handle. Default opaque white, the convention
        /// <see cref="Text.Color"/> and <see cref="Icon.Color"/> use; override per slider, the way every
        /// existing hand-painted track slider already supplies its own accent.</summary>
        public RGBAColor32 FillColor { get; init; } = DefaultFillColor;

        /// <summary>The played portion's colour when a slider states none (opaque white).</summary>
        public static readonly RGBAColor32 DefaultFillColor = new(0xff, 0xff, 0xff, 0xff);

        /// <summary>The unfilled track's colour when a slider states none (the old square slider's track).</summary>
        public static readonly RGBAColor32 DefaultTrackColor = new(0x40, 0x40, 0x40, 0xff);

        /// <summary>The handle's colour when a slider states none.</summary>
        public static readonly RGBAColor32 DefaultHandleColor = new(0xff, 0xff, 0xff, 0xff);

        /// <summary>
        /// Draws the thumb as a disc of <see cref="TrackSliderChrome.Handle"/> inside a ring of <see cref="ThumbRing"/>, as
        /// tall as the arranged row, instead of the square handle. Init-only, so the chrome and the hand-painted
        /// <c>DrawTrackSlider</c> keep their shape; the themed <c>Builder.Slider</c> sets it.
        /// </summary>
        public bool RoundThumb { get; init; }

        /// <summary>The round thumb's ring colour (used when <see cref="RoundThumb"/> is set).</summary>
        public RGBAColor32 ThumbRing { get; init; } = DefaultHandleColor;

        /// <summary>The round thumb's ring width in design units (used when <see cref="RoundThumb"/> is set).</summary>
        public float ThumbRingWidth { get; init; } = 1f;

        /// <summary>The unfilled track and the handle marker's own colours: the two chrome tones the
        /// painter needs beside <see cref="FillColor"/>.</summary>
        public TrackSliderChrome Chrome { get; init; } = new(DefaultTrackColor, DefaultHandleColor);
    }

    /// <summary>
    /// An app-drawn escape hatch (chart, sky map, custom widget). Carries only a minimum intrinsic
    /// size in design units; pair with <c>Star</c> sizing to fill available space. The painter draws it via an
    /// app <c>drawFill</c> callback, which receives this instance back -- so when one tree contains several
    /// <see cref="Fill"/> leaves (e.g. a panel with several charts), set <see cref="Key"/> to route each to its
    /// own draw closure (e.g. <c>map[fill.Key]?.Invoke(rect)</c>) without a central switch.
    /// <para>
    /// A text field used to be listed here as an example and is no longer one: it has its own
    /// <see cref="TextInput"/> leaf. This stays the escape hatch for genuinely bespoke content, which is a
    /// narrower set than it looks -- reach for it when no surface could know how to draw the thing.
    /// </para>
    /// </summary>
    public sealed record Fill(float MinWidth = 0f, float MinHeight = 0f, string? Key = null) : Content;
}

/// <summary>The weight of a <see cref="Content.Text"/> run.</summary>
public enum TextWeight
{
    /// <summary>The ordinary weight of the face.</summary>
    Regular = 0,

    /// <summary>Bold: a heading or a section label.</summary>
    Bold,
}

/// <summary>The face of a <see cref="Content.Text"/> run.</summary>
public enum TextFace
{
    /// <summary>The interface face the widget draws its text with.</summary>
    Ui = 0,

    /// <summary>A monospace face: a command line, a path, a code sample.</summary>
    Mono,
}

/// <summary>
/// The pictograms a <see cref="Content.Icon"/> can name. Deliberately a small set that grows only by
/// appending: every kind costs a drawing in the pixel painter AND a glyph choice in every cell painter
/// (<see cref="IconGlyphs.For"/>), so a kind earns its place by having a consumer on both. The older kinds
/// are drawn from rectangles; the members from <see cref="Info"/> on are drawn from embedded SVG outlines
/// on one 16-unit grid and one stroke weight, in the ink given, sharp at any scale. A one-off pictogram
/// belongs in a <see cref="Content.Fill"/> the app draws itself, which is what that escape hatch is for.
/// </summary>
public enum IconKind
{
    /// <summary>A 2x2 of squares: "lay these out as a grid of tiles".</summary>
    Grid,

    /// <summary>
    /// A solid triangle pointing up: "this opens upward", the mark on a control whose menu drops UP out
    /// of a bar at the foot of a window. <see cref="CaretDown"/> is the same mark inverted, for the
    /// opened state or a menu that drops down.
    /// <para>
    /// Filled rather than a chevron of two strokes because at the size a chip affords it -- ten pixels,
    /// often fewer -- a stroked mark is two hairlines with a hole between them, and the hole is the part
    /// that disappears first. Every consumer that wanted one was drawing its own triangle from raw
    /// vertices, which is the tell that the family was missing a member rather than that the mark was
    /// app-specific.
    /// </para>
    /// </summary>
    CaretUp,

    /// <summary><see cref="CaretUp"/> inverted: "this opens downward", or "this is already open".</summary>
    CaretDown,

    /// <summary>
    /// <see cref="CaretUp"/> turned a quarter anticlockwise: "step back", "previous", "collapse this way".
    /// The mark on a jog control, a pan arrow or the backward half of a cycler.
    /// </summary>
    /// <remarks>
    /// The vertical pair alone was not enough, and the gap showed up the way a missing member always does
    /// here: a consumer sweeping its symbol marks into this family could convert its steppers and had to
    /// leave every pan, jog and cycle control spelled as a text rune, because the nearest members named the
    /// direction a MENU opens rather than the direction a control moves. The two questions share a shape and
    /// not a meaning, so borrowing <see cref="CaretUp"/> for "previous" would have made the family's own
    /// documentation wrong.
    /// </remarks>
    CaretLeft,

    /// <summary><see cref="CaretLeft"/> mirrored: "step forward", "next", "expand this way".</summary>
    CaretRight,

    /// <summary>
    /// A cross of two bars: "add one". The mark on a new-tab button, and the increment half of a stepper.
    /// <para>
    /// Unlike most of this set it has a perfectly safe ASCII spelling, so it looks like the one kind that
    /// did not need naming -- and it is the one where the pixel side gains the most. A typeset <c>+</c> is
    /// drawn by whichever face the host resolved, at that face's stroke weight, sitting on the TEXT
    /// baseline rather than centred in its box; two rectangles are crisp at 30 px, weight-matched to
    /// whatever sits beside them, and centred on the rect they were arranged into. Every consumer that
    /// wanted one had already reached that conclusion and was drawing its own two rectangles.
    /// </para>
    /// </summary>
    Plus,

    /// <summary>
    /// One bar: "remove one", the decrement half of a stepper and the mark on an unpin or collapse control.
    /// <para>
    /// The pair is why both earn their place: a stepper is <c>[-] value [+]</c> and needs the two marks to
    /// share a stroke weight and a centre line, which is exactly what two independently-drawn glyphs (or
    /// two hand-rolled rectangle sets) drift apart on. This is also the ONE kind that cannot ink its full
    /// square -- a horizontal bar has no height to give -- so it inks the full WIDTH and takes
    /// <see cref="Plus"/>'s bar thickness verbatim, which is what makes the two line up.
    /// </para>
    /// </summary>
    Minus,

    /// <summary>Three stacked bars: "lay these out as a list of rows".</summary>
    List,

    /// <summary>
    /// An <c>A</c> inside viewfinder corner brackets: "decide this for me". The camera convention for an
    /// automatic mode, which is where a reader most likely met it (every body prints some version of it), and
    /// it composes from the two things that are always safe: brackets are rectangles, and <c>A</c> is ASCII.
    /// The other common rendering wraps the A in cyclic arrows, which a ring cannot say legibly at icon size.
    /// </summary>
    Auto,

    /// <summary>
    /// A disc half filled and half outlined: "follow whatever the desktop is set to".
    /// <para>
    /// The three theme marks are one family and earn their place together: an app with a light/dark setting
    /// needs all three or none, and both surfaces can say each one. The divided disc is the long-standing
    /// contrast mark, and the outlined half is load-bearing rather than decoration -- a bare half-disc reads
    /// as a moon, which is the one neighbour it must not be confused with.
    /// </para>
    /// </summary>
    ThemeSystem,

    /// <summary>A rayed disc: "light, whatever the desktop says". The sun, drawn with the rays clear of the
    /// disc so the two read as separate marks rather than one soft blob at icon size.</summary>
    ThemeLight,

    /// <summary>A crescent: "dark, whatever the desktop says".</summary>
    ThemeDark,

    /// <summary>
    /// A lens with a handle: "search", or "this box is where you type a query".
    /// <para>
    /// It earns its place the way <see cref="Plus"/> did — by consumers already drawing their own. One had
    /// hand-rolled a lens from an ellipse and a line for a marquee-zoom tool, and wanted a second for the
    /// field its search bar is built around; on a cell surface the shape is one of the few pictograms a
    /// terminal font is genuinely relied on to carry (U+1F50D, with U+2315 as the narrow-cell fallback).
    /// </para>
    /// <para>
    /// Outlined rather than filled, unlike the carets: a filled blob at chip size is a dot with a stalk,
    /// and the ring is the whole reading. That makes it the one kind whose weight comes from a pen rather
    /// than from its coverage, so it thickens with size instead of staying a hairline.
    /// </para>
    /// </summary>
    Search,

    /// <summary>
    /// Four arrows from a common centre: "drag to move this", the pan tool every canvas app has.
    /// <para>
    /// Stroked rather than filled, like <see cref="Search"/> and unlike the carets: the mark reads by its
    /// arms reaching out, and a filled version is a blob with four bumps.
    /// </para>
    /// </summary>
    Pan,
    /// <summary>
    /// An I-beam: "this selects text". The text cursor, and a tool button's mark for the same.
    /// <para>
    /// It is a mark, not the platform cursor — <see cref="CursorKind.Text"/> is what a surface applies to
    /// the POINTER, and a tool palette needs the same idea as ink inside a button. The serifs are
    /// load-bearing: a bare vertical bar at chip size is a separator, which is the neighbour it must not be
    /// mistaken for.
    /// </para>
    /// </summary>
    IBeam,

    /// <summary>
    /// A tick: "this is chosen / done / assigned". The mark beside the current row of a list, and the
    /// confirmation in a status cell.
    /// <para>
    /// Stroked, like <see cref="Search"/>: a filled tick is a wedge. Drawn rather than taken from a font's
    /// U+2713, which a text face may lack and a colour emoji face would draw in its own colour, where a
    /// drawn one takes the ink it is given.
    /// </para>
    /// </summary>
    Check,

    /// <summary>
    /// A bell: "notifications". A dome on a flared rim with a clapper beneath, drawn from rectangles so it
    /// takes the ink it is given. Added last so no existing member changes its value; a cell surface needs
    /// its own rune for it (U+1F514, with U+2407 as the narrow fallback).
    /// </summary>
    Bell,

    /// <summary>"Information": a circle with an i. Drawn from an embedded SVG outline in the ink given.</summary>
    Info,

    /// <summary>"Warning": a triangle with an exclamation mark. Embedded SVG outline.</summary>
    Warning,

    /// <summary>"Error": a circle with a cross. Embedded SVG outline.</summary>
    Error,

    /// <summary>"Success": a circle with a tick. Embedded SVG outline.</summary>
    Success,

    /// <summary>"Close" or "dismiss": a cross. Embedded SVG outline.</summary>
    Close,

    /// <summary>"Pin this": an outlined drawing pin. Embedded SVG outline.</summary>
    Pin,

    /// <summary>"Pinned": <see cref="Pin"/> with a solid head. Embedded SVG outline.</summary>
    PinFilled,

    /// <summary>"Open in its own page": a box with an arrow leaving it. Embedded SVG outline.</summary>
    OpenInPage,

    /// <summary>Compare mode "side by side": two panes. Embedded SVG outline.</summary>
    CompareSideBySide,

    /// <summary>Compare mode "overlay": two panes laid over each other. Embedded SVG outline.</summary>
    CompareOverlay,

    /// <summary>Compare mode "slider": one pane with a divider and a grip. Embedded SVG outline.</summary>
    CompareSlider,

    /// <summary>Compare mode "changes": two opposed arrows, before and after. Embedded SVG outline.</summary>
    CompareChanges,

    /// <summary>
    /// A short arc that turns: "this is working". Drawn by the pixel painter from the window's motion clock
    /// (<see cref="WindowUiSettings.MotionMilliseconds"/>), about one turn a second and slower under
    /// <see cref="WindowUiSettings.ReducedMotion"/>, and it raises <see cref="WindowUiSettings.IsMoving"/> while it is
    /// painted. Appended last so the values of the earlier members do not move.
    /// </summary>
    Spinner,

    /// <summary>A desktop monitor on a stand: the Desktop frame size (#300, pilot's Designs page frame toolbar). Embedded SVG outline.</summary>
    Desktop,

    /// <summary>A laptop, a screen over a wider base: the Laptop frame size (#300, pilot's Designs page frame toolbar). Embedded SVG outline.</summary>
    Laptop,

    /// <summary>A tablet, a tall frame with a round home mark: the Tablet frame size (#300, pilot's Designs page frame toolbar). Embedded SVG outline.</summary>
    Tablet,

    /// <summary>A phone, a narrow tall frame with a home bar: the Phone frame size (#300, pilot's Designs page frame toolbar). Embedded SVG outline.</summary>
    Phone,

    /// <summary>A prompt box, a frame holding a &gt; and a cursor: the Terminal frame size (#300, pilot's Designs page frame toolbar). Embedded SVG outline.</summary>
    Terminal,

    /// <summary>Swap a frame's sides: a frame with a turning arrow, unlike a refresh mark (#307, pilot's Designs page frame toolbar). Embedded SVG outline.</summary>
    Rotate,

    /// <summary>A crosshair pointer: "Point at this" (#307, pilot's Designs page toolbar). Embedded SVG outline.</summary>
    Pointer,

    /// <summary>Two overlapping sheets: Copy (#151, pilot's row actions). Embedded SVG outline.</summary>
    Copy,

    /// <summary>A question mark in a circle: Help (#151, pilot's row actions). Embedded SVG outline.</summary>
    Help,

    /// <summary>Two arrows chasing round a circle: Refresh (#151, pilot's row actions). Unlike <see cref="Rotate"/>, it holds no frame. Embedded SVG outline.</summary>
    Refresh,

    /// <summary>Two chain links: pilot's Connect (#151, pilot's row actions). Embedded SVG outline.</summary>
    Link,

    /// <summary>A window frame with an arrow leaving its corner: open in a window (#151, pilot's row actions). Unlike <see cref="OpenInPage"/>, it draws a title bar. Embedded SVG outline.</summary>
    OpenInWindow,

    /// <summary>A sheet with lines of text: Log (#151, pilot's row actions). Embedded SVG outline.</summary>
    Log,

    /// <summary>A free-form board with a sketched line: Canvas (#151, pilot's row actions). Embedded SVG outline.</summary>
    Canvas,

    /// <summary>A moon with a star: the night view (#151, pilot's row actions). Kept apart from <see cref="ThemeDark"/>, whose plain crescent says "dark theme", not "night". Embedded SVG outline.</summary>
    Night,

    /// <summary>Something moving: a solid play triangle. Pilot's In play filter (DIR.Lib #299). Embedded SVG outline.</summary>
    InPlay,

    /// <summary>All of it: a stack of three layers. Pilot's Everything filter (DIR.Lib #299). Embedded SVG outline.</summary>
    Everything,
}

/// <summary>How a <see cref="Content.Image"/> sits in a rect whose proportions are not its own.</summary>
public enum ImageFit
{
    /// <summary>The whole picture, proportions kept, as large as fits and centred; the rest of the rect is left bare.</summary>
    Contain,

    /// <summary>Proportions kept, large enough to cover the rect, centred; what overflows is clipped to the rect.</summary>
    Cover,

    /// <summary>Stretched to the rect, proportions not kept.</summary>
    Stretch,
}

/// <summary>Where a picture lands in a rect for an <see cref="ImageFit"/>: one rule, shared by every painter and the tests.</summary>
public static class ImagePlacement
{
    /// <summary>
    /// The rect the picture is drawn into, in the rect's own units. <see cref="ImageFit.Contain"/> is inside
    /// <paramref name="bounds"/>, <see cref="ImageFit.Cover"/> may overflow it (the painter clips to the bounds), and
    /// <see cref="ImageFit.Stretch"/> is the bounds. A picture or a rect with no area gives an empty rect.
    /// </summary>
    public static RectF32 Place(ImageFit fit, float pictureWidth, float pictureHeight, RectF32 bounds)
    {
        if (!(pictureWidth > 0f) || !(pictureHeight > 0f) || !(bounds.Width > 0f) || !(bounds.Height > 0f))
            return new RectF32(bounds.X, bounds.Y, 0f, 0f);
        if (fit == ImageFit.Stretch) return bounds;
        var sx = bounds.Width / pictureWidth;
        var sy = bounds.Height / pictureHeight;
        var s = fit == ImageFit.Cover ? MathF.Max(sx, sy) : MathF.Min(sx, sy);
        var w = pictureWidth * s;
        var h = pictureHeight * s;
        return new RectF32(bounds.X + (bounds.Width - w) / 2f, bounds.Y + (bounds.Height - h) / 2f, w, h);
    }
}
