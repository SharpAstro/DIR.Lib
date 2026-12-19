using System;

namespace DIR.Lib;

/// <summary>
/// The pixel-surface implementation of <see cref="Layout.IMeasureContext{T}"/>: text intrinsic width comes from
/// <see cref="Renderer{TSurface}.MeasureText"/> and its height is the face's line box (see <see cref="MeasureText(ReadOnlySpan{char}, float)"/>),
/// and design-unit scalars (padding, gaps, fixed/font sizes)
/// scale into device pixels. So the arranged rects come back in device pixels; the painter must
/// draw text at <c>fontSize * FontScale</c> to match what was measured — which is why the painter should be
/// handed THIS context (<see cref="PixelWidgetBase{TSurface}"/>'s context-taking layout methods) rather than a
/// scale of its own that has to agree with it by hand.
/// <para>
/// <b>The unit convention belongs to the TREE</b> (see <c>CellMeasureContext</c> in Console.Lib, which
/// states the same rule from the terminal's side). The common case is a pixel-authored tree on a pixel
/// surface — one uniform <paramref name="scaleX"/> = <paramref name="scaleY"/> = DPI scale, the single-scalar
/// constructor. The per-axis constructor exists for a CELL-authored tree (<c>RowH(1)</c> means one terminal
/// row) arranged onto pixels, where one design unit spans a full cell: ~8 pixels across but ~16 down, which
/// one scalar cannot express. <see cref="CellAuthored"/> is that mapping, the exact mirror of
/// <c>CellMeasureContext.PixelAuthored</c> — together they let a tree authored in either convention arrange
/// on either surface.
/// </para>
/// </summary>
/// <param name="renderer">The renderer whose glyph metrics answer <see cref="MeasureText(ReadOnlySpan{char}, float)"/>.</param>
/// <param name="fontPath">The font the text will be drawn with, so measure and paint agree on metrics.</param>
/// <param name="scaleX">Device pixels spanned by one design unit horizontally.</param>
/// <param name="scaleY">Device pixels spanned by one design unit vertically.</param>
public sealed class PixelMeasureContext<TSurface>(Renderer<TSurface> renderer, string fontPath, float scaleX, float scaleY)
    : Layout.IMeasureContext<float>, Layout.IOneFaceMeasure
{
    /// <summary>The isotropic mapping: one design unit is <paramref name="dpiScale"/> pixels on both axes —
    /// the convention every pixel-authored tree uses, and the default, so existing callers are unchanged.</summary>
    public PixelMeasureContext(Renderer<TSurface> renderer, string fontPath, float dpiScale = 1f)
        : this(renderer, fontPath, dpiScale, dpiScale)
    {
    }

    /// <summary>
    /// For a tree authored in cell design units (a shared tree that also renders on a terminal), mapped onto
    /// a nominal 8x16 cell by default — pass the terminal's real cell size when it is known. The mirror of
    /// <c>CellMeasureContext.PixelAuthored</c>: a <c>fontSize: 1f</c> text leaf (one cell tall there) is
    /// measured and painted at <paramref name="cellHeight"/> pixels here.
    /// <para>
    /// <b>Its line box is one cell, not 1.3 em.</b> On a terminal the line box IS the cell --
    /// <c>CellMeasureContext</c> gives a <c>fontSize: 1f</c> run one row -- so a text leaf here measures
    /// exactly <c>fontSize</c> cells tall. With the pixel line box instead, the same shared tree would stack
    /// its lines 1.3 cells apart on pixels and 1 apart on a terminal, and the two would no longer mirror.
    /// </para>
    /// </summary>
    public static PixelMeasureContext<TSurface> CellAuthored(Renderer<TSurface> renderer, string fontPath,
        float cellWidth = 8f, float cellHeight = 16f) => new(renderer, fontPath, cellWidth, cellHeight)
        {
            LineHeightFactor = 1f,
        };

    /// <summary>
    /// A text leaf's line box as a multiple of its scaled font size: <see cref="TextBaseline.LineHeightFactor"/>
    /// on every pixel-authored mapping, one on <see cref="CellAuthored"/>, where a line is a cell.
    /// </summary>
    private float LineHeightFactor { get; init; } = TextBaseline.LineHeightFactor;

    /// <summary>The font the tree's text is measured against; the painter must draw with the same one.</summary>
    public string FontPath => fontPath;

    /// <summary>
    /// Optional per-codepoint font fallback. When set, a text leaf is measured across its
    /// coverage runs instead of against <see cref="FontPath"/> alone — so a label mixing scripts,
    /// or carrying a symbol the primary face lacks, is sized for the fonts it will actually be
    /// drawn with. The painter reads this same property, which is what stops measure and paint
    /// from disagreeing; set it on the context, not separately on both halves.
    ///
    /// <para>Null (the default) leaves every measurement byte-identical to before.</para>
    /// </summary>
    public FontFallbackResolver? Fallback { get; init; }

    private readonly string? _emojiFontPath;

    /// <summary>
    /// The emoji face, for the callers that draw emoji through a dedicated path rather than by coverage.
    /// <para>
    /// <b>Derived from <see cref="Fallback"/> when one is set</b>, because a resolver built by
    /// <see cref="FontFallbackResolver.FromRoles"/> ALREADY carries the emoji role and already resolves an
    /// emoji codepoint to that face by coverage, exactly as it does any other script. Storing it a second
    /// time would be the same fact in two places, free to disagree -- and the one that disagrees silently
    /// is the one nothing draws from. Setting it explicitly still wins, for a consumer that has an emoji
    /// face but no fallback chain at all.
    /// </para>
    /// </summary>
    public string? EmojiFontPath
    {
        get => _emojiFontPath ?? Fallback?.EmojiFontPath;
        init => _emojiFontPath = value;
    }

    /// <summary>
    /// The emoji face this context was GIVEN, never the one derived from <see cref="Fallback"/>: the widget draws a run
    /// with the emoji face it declares (<c>EmojiRuns</c>), and a resolver whose primary covers a supplementary
    /// character draws it in the primary when none is declared, so only the stated face splits a run here.
    /// </summary>
    internal string? StatedEmojiFontPath => _emojiFontPath;

    /// <summary>
    /// Device pixels per design unit of FONT size — the vertical scale, because an em is a height. On the
    /// isotropic path this is exactly the DPI scale, so <c>fontSize * FontScale</c> is the same number the
    /// painter always multiplied by; on the cell-authored path it is the cell height, so <c>fontSize: 1f</c>
    /// means one cell of text on both surfaces.
    /// </summary>
    public float FontScale => scaleY;

    /// <summary>
    /// A text leaf's intrinsic size: the run's advance width, and the face's LINE BOX for height
    /// (<see cref="TextBaseline.LineHeight"/> at the scaled size), whatever glyphs the run holds. On
    /// <see cref="CellAuthored"/> the line box is one cell per unit of font size instead, the terminal's own.
    /// <para>
    /// Not the ink. Every renderer's <c>DrawText</c> lays a line out in that box, so a leaf measured to it
    /// and drawn top-aligned sits exactly where a hand-centred row would put it -- which is what lets a
    /// button size itself from its padding alone, with no <c>.RowH(fontSize + gap)</c>. Measuring the ink
    /// made the height depend on which letters were present: "LOG" and "gjpq" at one size came back
    /// different heights, so a row of labels could not agree on how tall it was. The renderer's own
    /// <see cref="Renderer{TSurface}.MeasureText"/> still answers ink; only the layout's question changed.
    /// </para>
    /// </summary>
    public Layout.Size<float> MeasureText(ReadOnlySpan<char> text, float fontSize)
        => MeasureText(text, fontSize, Layout.TextFace.Ui, Layout.TextWeight.Regular);

    /// <summary>The bold Ui face (<see cref="WindowUiSettings.BoldFontPath"/>); null draws bold runs in <see cref="FontPath"/>.</summary>
    public string? BoldFontPath { get; init; }

    /// <summary>The monospace face (<see cref="WindowUiSettings.MonoFontPath"/>); null draws mono runs in <see cref="FontPath"/>.</summary>
    public string? MonoFontPath { get; init; }

    /// <summary>The bold monospace face; null falls back to <see cref="MonoFontPath"/>.</summary>
    public string? MonoBoldFontPath { get; init; }

    /// <summary>
    /// The font file a run of this face and weight is measured and drawn with: the face the context was given for it, else
    /// the regular <see cref="FontPath"/>, so a host that supplies none draws every run as it always did. The one place
    /// that rule lives, read by measure and paint alike.
    /// </summary>
    public string ResolveFontPath(Layout.TextFace face, Layout.TextWeight weight)
    {
        var bold = weight == Layout.TextWeight.Bold;
        var resolved = face == Layout.TextFace.Mono
            ? (bold ? MonoBoldFontPath : null) ?? MonoFontPath
            : bold ? BoldFontPath : null;
        return string.IsNullOrEmpty(resolved) ? fontPath : resolved;
    }

    /// <summary>
    /// As <see cref="MeasureText(ReadOnlySpan{char}, float)"/>, in the face and weight the run will be drawn with. A run in
    /// a face other than the regular one is split through the resolver for that face (<c>ForFace</c>: that face, the
    /// regular face, then the fallbacks), as it is drawn.
    /// </summary>
    public Layout.Size<float> MeasureText(ReadOnlySpan<char> text, float fontSize, Layout.TextFace face, Layout.TextWeight weight)
        => MeasureCore(text, fontSize, face, weight, splitEmoji: true);

    /// <summary>
    /// For the text inputs and editors, which draw and wrap in the text face alone (a fallback split still applies, as
    /// it does in their paint) and never through <c>EmojiRuns</c>: measured here the same way, so a box is sized for the
    /// lines it paints.
    /// </summary>
    Layout.Size<float> Layout.IOneFaceMeasure.MeasureTextInTextFace(ReadOnlySpan<char> text, float fontSize)
        => MeasureCore(text, fontSize, Layout.TextFace.Ui, Layout.TextWeight.Regular, splitEmoji: false);

    private Layout.Size<float> MeasureCore(ReadOnlySpan<char> text, float fontSize, Layout.TextFace face, Layout.TextWeight weight, bool splitEmoji)
    {
        var runPath = ResolveFontPath(face, weight);
        var px = fontSize * FontScale;
        var lineHeight = px * LineHeightFactor;

        if (string.IsNullOrEmpty(fontPath) || text.IsEmpty)
        {
            // No font (e.g. headless) or empty run: width 0, but keep a sensible line height for row sizing.
            // The same line box a drawn run gets, so an empty label does not collapse its row.
            return new Layout.Size<float>(0f, lineHeight);
        }

        // Only split when the primary can't draw the whole run — PrimaryCoversAll is
        // allocation-free and true for essentially all chrome, so the common path is unchanged.
        // The resolver for this run's face (the resolver itself for the regular face), so a symbol a bold or mono face
        // lacks is measured in the face that has it.
        if (Fallback?.ForFace(runPath) is { } fallback && !fallback.PrimaryCoversAll(text))
        {
            var runs = _runs ??= [];
            fallback.CoverageRuns(text, runs);
            float w = 0f;
            foreach (var (start, length, runFont) in runs)
            {
                w += renderer.MeasureText(text.Slice(start, length), runFont, px).Width;
            }
            return new Layout.Size<float>(w, lineHeight);
        }

        // The widget draws a run holding an emoji in two faces when it declares an emoji face, so the advance is the sum
        // of the two, not the whole run in the text face (which has no glyph for the emoji and gives it no advance).
        if (splitEmoji && _emojiFontPath is { } emojiFont && EmojiRuns.Applies(emojiFont, runPath, text))
        {
            return new Layout.Size<float>(EmojiRuns.Measure(renderer, text, runPath, emojiFont, px), lineHeight);
        }

        var width = renderer.MeasureText(text, runPath, px).Width;
        return new Layout.Size<float>(width, lineHeight);
    }

    // Scratch for the run split. A context is per-widget-per-paint and used from the render
    // thread, so one reusable list keeps the fallback path off the allocator too.
    private List<FontFallbackResolver.FontRun>? _runs;

    /// <summary>
    /// The axis-free mapping, used for genuinely axis-free scalars such as a corner radius. Resolved against
    /// the HORIZONTAL scale, mirroring <c>CellMeasureContext</c>'s column choice, so a scalar round-trips the
    /// two contexts to the same extent. Identical to the per-axis calls whenever the mapping is isotropic.
    /// </summary>
    public float ToSurface(float designUnits) => designUnits * scaleX;

    public float ToSurfaceX(float designUnits) => designUnits * scaleX;

    public float ToSurfaceY(float designUnits) => designUnits * scaleY;

    /// <summary>
    /// This context's design→surface mapping on its own, for the pieces that need it but cannot hold a
    /// context: the scroll controller, the gesture recognizer, the tab bar's metrics, the palette's
    /// offsets — all non-generic, none of which can name <typeparamref name="TSurface"/>.
    /// <para>Handing them THIS is the point of it. They used to take a bare <c>float dpiScale</c> and
    /// keep a copy, which is a second source for a number this context already owns — and the copy is
    /// free to disagree the moment a display changes.</para>
    /// </summary>
    public DesignScale Scale => new(scaleX, scaleY);

    private object? _measureKey;

    /// <summary>
    /// Everything <see cref="MeasureText(ReadOnlySpan{char}, float)"/> and the <c>ToSurface</c> family read, as one value-equal key: the renderer
    /// instance, the font, both scales, the line-height factor, the fallback chain and the STATED emoji face (the one derived from the chain follows the chain, and measures nothing of its own). A context made
    /// afresh each frame over the same inputs has an equal key, so a pure subtree's measure survives the frame.
    /// The fallback resolver and renderer count by reference, so a resolver whose coverage changes in place must be
    /// replaced, not mutated.
    /// The key holds the renderer and the fallback resolver by STRONG reference, and a cached node's slots hold the key, so a long-lived
    /// node keeps a replaced renderer and its font data alive until the node itself is collected or its four slots are overwritten.
    /// A weak identity was not taken: the key must compare equal for the same live renderer without reflection, and a host
    /// that swaps renderers drops its trees with them.
    /// </summary>
    public object? MeasureKey => _measureKey ??= (renderer, fontPath, scaleX, scaleY, LineHeightFactor, Fallback, _emojiFontPath, BoldFontPath, MonoFontPath, MonoBoldFontPath);
}
