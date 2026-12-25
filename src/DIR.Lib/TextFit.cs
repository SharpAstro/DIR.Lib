using System;

namespace DIR.Lib;

/// <summary>
/// Making a text run fit a width on a surface that can measure glyphs — the two things such a surface can
/// do about a run that is too wide, and the one honest way to decide it is too wide at all.
///
/// <para><b>Why this has to exist somewhere.</b> Neither pixel text path bounds a run to the rect it was
/// given: <see cref="Renderer{TSurface}.DrawText"/> starts at the rect's edge and keeps going, and the
/// layout painter hands it a rect the engine resolved. So a run wider than its rect draws over whatever is
/// beside it — silently, and only on the surface sizes where it happens not to fit, which is the worst way
/// to find out. Every consumer that shares a strip between two runs was therefore rolling its own
/// measure-and-scale loop; three of them lived in one chess file alone, and none of them measured through
/// the caller's <see cref="FontFallbackResolver"/>, so any run needing a fallback face was fitted against
/// the wrong width.</para>
///
/// <para><b>Design unit vs. surface unit.</b> Everything here is in the caller's DRAWING units — the same
/// <c>fontSize</c> and width it would pass to <c>DrawText</c>, already through any DPI/measure scale. This
/// is deliberately below the <see cref="Layout"/> engine's design-unit convention: the engine's job ends
/// when it hands out a rect, and a rect is in surface units.</para>
///
/// <para><b>An empty font is the only "cannot measure" this handles</b> — it returns the run untouched, which
/// keeps <see cref="PixelWidgetBase{TSurface}.FontPath"/>'s documented unresolved-font contract (empty font =
/// no text, never a throw). A NON-empty font that the renderer cannot load throws here exactly as it already
/// threw from <c>DrawText</c>; a renderer that can draw a font but not measure it is outside the
/// <see cref="Renderer{TSurface}"/> contract, so nothing is swallowed to accommodate one.</para>
/// </summary>
public static class TextFit
{
    /// <summary>The default floor for <see cref="TextTrim.Shrink"/>: below this a UI run is decoration, not
    /// text, and shrinking further trades one unreadable outcome for another.</summary>
    public const float DefaultMinFontSize = 6f;

    /// <summary>
    /// How far a run may measure past its room and still fit: a hundredth of a pixel, which nobody sees. A room is often what is left of a width that had a padding
    /// added to it and taken off again, and that can come back a few millionths short of the very text the width was made for: one button label in 24 was cut for
    /// it, "Cancel" to "Can…". The engine's wrap asks with the same slack.
    /// </summary>
    internal const float RoomSlack = 0.01f;

    /// <summary>
    /// How to draw <paramref name="text"/> so it occupies no more than <paramref name="maxWidth"/>, per the
    /// run's own <paramref name="trim"/> policy: the (possibly shortened) string and the (possibly reduced)
    /// size to draw it at. A run that already fits comes back untouched, which is the common case and costs
    /// exactly one measurement.
    /// </summary>
    /// <param name="renderer">The width oracle; also the surface the result will be drawn on.</param>
    /// <param name="text">The run.</param>
    /// <param name="fontPath">Font for measuring — the same one the caller will draw with.</param>
    /// <param name="fallback">The caller's per-codepoint fallback, or null. When set, widths are measured
    /// across coverage runs, exactly as <c>DrawText</c> will draw them.</param>
    /// <param name="fontSize">The size the run wants to be drawn at.</param>
    /// <param name="maxWidth">The width available. Zero or negative means "unconstrained" — nothing is
    /// known about the space, so the run is returned as-is rather than reduced to nothing. That is for direct
    /// callers (a tab title measured before layout). The layout painter does NOT use this reading: it only
    /// paints rects the engine arranged, so a zero there means the run was given no room, and it goes through
    /// <see cref="ForLayoutRect"/> instead, which draws nothing (#345).</param>
    /// <param name="trim">Which end to sacrifice, or to scale instead. See <see cref="TextTrim"/>.</param>
    /// <param name="minFontSize">Floor for <see cref="TextTrim.Shrink"/>; see <see cref="DefaultMinFontSize"/>.</param>
    public static (string Text, float FontSize) ForWidth<TSurface>(
        Renderer<TSurface> renderer, string text, string fontPath, FontFallbackResolver? fallback,
        float fontSize, float maxWidth, TextTrim trim, float minFontSize = DefaultMinFontSize)
        => ForWidth(renderer, text, fontPath, fallback, null, fontSize, maxWidth, trim, minFontSize);

    /// <summary>
    /// <see cref="ForWidth{TSurface}(Renderer{TSurface}, string, string, FontFallbackResolver?, float, float, TextTrim, float)"/>
    /// with the widget's emoji face, so the width is the one <c>DrawText</c> produces where only an emoji face is
    /// declared (#424). Null leaves every answer as it was.
    /// </summary>
    internal static (string Text, float FontSize) ForWidth<TSurface>(
        Renderer<TSurface> renderer, string text, string fontPath, FontFallbackResolver? fallback, string? emojiFont,
        float fontSize, float maxWidth, TextTrim trim, float minFontSize = DefaultMinFontSize)
    {
        if (trim == TextTrim.None || maxWidth <= 0f || string.IsNullOrEmpty(text) || string.IsNullOrEmpty(fontPath))
        {
            return (text, fontSize);
        }

        // The early-out that keeps this affordable per-leaf per-frame: one measurement answers the
        // overwhelmingly common "it fits" case, and neither branch below is entered.
        if (Measure(renderer, text, fontPath, fallback, emojiFont, fontSize) <= maxWidth + RoomSlack)
        {
            return (text, fontSize);
        }

        return trim == TextTrim.Shrink
            ? (text, ShrinkToWidth(renderer, text, fontPath, fallback, emojiFont, fontSize, maxWidth, minFontSize))
            : (TrimToWidth(renderer, text, fontPath, fallback, emojiFont, fontSize, maxWidth, trim), fontSize);
    }

    /// <summary>
    /// <see cref="ForWidth{TSurface}(Renderer{TSurface}, string, string, FontFallbackResolver?, float, float, TextTrim, float)"/> for the layout painter, which only ever fits a run to a rect the engine arranged.
    /// Returns a null text for "draw nothing". Zero there is not "unconstrained": the engine gave the run no
    /// room, and drawing it whole lands it on its neighbours (a WStar question squeezed to nothing beside a
    /// confirm strip's buttons, #345). So, under every trim but <see cref="TextTrim.None"/> (which overhangs by
    /// declaration): a rect 0 or less wide draws nothing when <paramref name="zeroIsNoRoom"/> says the run was measured into
    /// its parent (a content-capped Star, which counts in the natural width, so a zero is a squeeze; a plain Star counts
    /// for nothing there and a zero is only "unmeasured", drawn whole as before), and under End, Start and Middle a cut that leaves only
    /// the bare ellipsis draws nothing when the ellipsis is wider than the rect, since it would spill past it.
    /// A single character at a positive width is still drawn whole, and Shrink at a positive width still stops
    /// at its floor and overflows.
    /// </summary>
    internal static (string? Text, float FontSize) ForLayoutRect<TSurface>(
        Renderer<TSurface> renderer, string text, string fontPath, FontFallbackResolver? fallback, string? emojiFont,
        float fontSize, float maxWidth, TextTrim trim, bool zeroIsNoRoom, float minFontSize = DefaultMinFontSize)
    {
        if (trim == TextTrim.None || string.IsNullOrEmpty(text) || string.IsNullOrEmpty(fontPath))
        {
            return (text, fontSize);
        }

        if (maxWidth <= 0f && zeroIsNoRoom)
        {
            return (null, fontSize);
        }

        if (maxWidth <= 0f)
        {
            // A plain Star in an Auto-width parent adds nothing to its parent's natural width, so the engine
            // arranges it 0 wide though nothing squeezed it (Builder.Checkbox's label): 0 stays "unconstrained".
            return (text, fontSize);
        }

        var fitted = ForWidth(renderer, text, fontPath, fallback, emojiFont, fontSize, maxWidth, trim, minFontSize);
        if (trim != TextTrim.Shrink && fitted.Text == Ellipsis && text != Ellipsis
            && Measure(renderer, Ellipsis, fontPath, fallback, emojiFont, fontSize) > maxWidth)
        {
            return (null, fontSize);
        }

        return fitted;
    }

    /// <summary>
    /// The largest size at or below <paramref name="fontSize"/> at which <paramref name="text"/> measures no
    /// wider than <paramref name="maxWidth"/>, floored at <paramref name="minFontSize"/>.
    ///
    /// <para>Advance widths scale linearly with the size, so one division lands on the answer; hinting and
    /// integer rounding can still leave a pixel or two over, so the estimate is verified and refined a
    /// bounded few times rather than trusted outright.</para>
    ///
    /// <para><b>The returned size is always one that was MEASURED to fit</b> (or the floor — see below). That
    /// needs saying because the ratio alone cannot promise it: a rasterizer quantizes the pixel size, so the
    /// measured width is a STEP function of the requested one. Every estimate that lands inside one step
    /// measures identically, the ratio then shrinks by the same factor on the next pass, and the iteration
    /// converges to a fixed point that is still ABOVE <paramref name="maxWidth"/> — so the refined estimate
    /// was returned unverified and the run drew wider than the rect it had just been fitted to. Once the
    /// ratio stops converging, the search moves to the grid the rasterizer actually has (whole sizes) and
    /// keeps stepping down until a measurement fits.</para>
    ///
    /// <para>The floor wins over the fit: a run that cannot fit
    /// even at <paramref name="minFontSize"/> comes back AT the floor and overflows visibly, because
    /// overflow a reader can see beats text scaled to nothing.</para>
    /// </summary>
    public static float ShrinkToWidth<TSurface>(
        Renderer<TSurface> renderer, ReadOnlySpan<char> text, string fontPath, FontFallbackResolver? fallback,
        float fontSize, float maxWidth, float minFontSize = DefaultMinFontSize)
        => ShrinkToWidth(renderer, text, fontPath, fallback, null, fontSize, maxWidth, minFontSize);

    /// <summary><see cref="ShrinkToWidth{TSurface}(Renderer{TSurface}, ReadOnlySpan{char}, string, FontFallbackResolver?, float, float, float)"/>
    /// measured with the widget's emoji face too (#424).</summary>
    internal static float ShrinkToWidth<TSurface>(
        Renderer<TSurface> renderer, ReadOnlySpan<char> text, string fontPath, FontFallbackResolver? fallback, string? emojiFont,
        float fontSize, float maxWidth, float minFontSize = DefaultMinFontSize)
    {
        if (maxWidth <= 0f || text.IsEmpty || string.IsNullOrEmpty(fontPath))
        {
            return fontSize;
        }

        var size = fontSize;
        for (var pass = 0; pass < 4; pass++)
        {
            var measured = Measure(renderer, text, fontPath, fallback, emojiFont, size);
            if (measured <= maxWidth || size <= minFontSize)
            {
                return size;
            }

            size = MathF.Max(minFontSize, size * (maxWidth / measured));
        }

        // The ratio has stopped making progress — the estimates are landing inside one quantization step, so
        // they all measure the same and the factor no longer moves the result (see the remarks). Step down
        // whole sizes from here: that is the grid the rasterizer quantizes onto, so each step is the next
        // distinct width available rather than another estimate inside the same one.
        for (var whole = MathF.Floor(size); whole >= minFontSize; whole -= 1f)
        {
            if (Measure(renderer, text, fontPath, fallback, emojiFont, whole) <= maxWidth)
            {
                return whole;
            }
        }

        // Not even the floor fits, so the floor is the answer and the run overflows where a reader can see it.
        return minFontSize;
    }

    /// <summary>
    /// <paramref name="text"/> truncated with an ellipsis at the <paramref name="trim"/> end so it measures
    /// no wider than <paramref name="maxWidth"/> at <paramref name="fontSize"/>.
    ///
    /// <para>The one implementation of every trim: <see cref="FontFallbackResolver.FitEllipsis"/> is this with
    /// the resolver's primary face and <see cref="TextTrim.End"/>, and <see cref="TrimMiddleToWidth"/> is this with
    /// <see cref="TextTrim.Middle"/>, so the fallback and no-fallback paths cannot cut at different lengths.
    /// (FitEllipsis used to be the implementation of the End case, and this delegated to it.)</para>
    /// </summary>
    public static string TrimToWidth<TSurface>(
        Renderer<TSurface> renderer, string text, string fontPath, FontFallbackResolver? fallback,
        float fontSize, float maxWidth, TextTrim trim)
        => TrimToWidth(renderer, text, fontPath, fallback, null, fontSize, maxWidth, trim);

    /// <summary><see cref="TrimToWidth{TSurface}(Renderer{TSurface}, string, string, FontFallbackResolver?, float, float, TextTrim)"/>
    /// cut against the widths the widget's emoji face gives (#424). The face is part of what <see cref="TrimMemo"/> keeps.</summary>
    internal static string TrimToWidth<TSurface>(
        Renderer<TSurface> renderer, string text, string fontPath, FontFallbackResolver? fallback, string? emojiFont,
        float fontSize, float maxWidth, TextTrim trim)
    {
        if (maxWidth <= 0f) return "";
        if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(fontPath)) return text;
        if (TrimMemo.TryGet(text, fontPath, fallback, emojiFont, fontSize, maxWidth, trim, out var remembered)) return remembered;
        if (Measure(renderer, text, fontPath, fallback, emojiFont, fontSize) <= maxWidth + RoomSlack) return text;
        if (IsSingleGrapheme(text)) return text;

        // A binary search over the kept length: the walk down from the full run was one measurement per character
        // cut, each over the whole candidate, so a long card detail in a narrow panel cost hundreds of measurements
        // per line per frame and held pilot-gui's render thread busy all the time (DE1, 2026-10-28). Halving is
        // O(log n) however far the run overflows. Each candidate is built in a buffer kept per thread and measured
        // as a span, and the answer is remembered (TrimMemo), so a run cut the same way frame after frame (a tab
        // title, traced 2026-11-26 at 1.6 MB of candidate strings in 26 s of the PDF viewer's pan) allocates
        // nothing after its first frame.
        var kept = LongestCut(renderer, text, fontPath, fallback, emojiFont, fontSize, maxWidth, trim);
        var result = kept == 0 ? Ellipsis : string.Create(CutLength(text, kept, trim), (text, kept, trim),
            static (into, state) => WriteCut(state.text, state.kept, state.trim, into));
        TrimMemo.Store(text, fontPath, fallback, emojiFont, fontSize, maxWidth, trim, result);
        return result;
    }

    private const string Ellipsis = "…";

    /// <summary>How many characters the cut of <paramref name="text"/> keeping <paramref name="kept"/> takes,
    /// ellipsis included: <paramref name="kept"/> from each end for <see cref="TextTrim.Middle"/>.</summary>
    private static int CutLength(string text, int kept, TextTrim trim) => (trim is TextTrim.Middle ? 2 * kept : kept) + 1;

    /// <summary>Writes the cut of <paramref name="text"/> keeping <paramref name="kept"/> into
    /// <paramref name="into"/>, which is <see cref="CutLength"/> long.</summary>
    private static void WriteCut(string text, int kept, TextTrim trim, Span<char> into)
    {
        switch (trim)
        {
            case TextTrim.Start:
                into[0] = '…';
                text.AsSpan(text.Length - kept).CopyTo(into[1..]);
                break;
            case TextTrim.Middle:
                text.AsSpan(0, kept).CopyTo(into);
                into[kept] = '…';
                text.AsSpan(text.Length - kept).CopyTo(into[(kept + 1)..]);
                break;
            default:
                text.AsSpan(0, kept).CopyTo(into);
                into[kept] = '…';
                break;
        }
    }

    /// <summary>
    /// The largest number of characters <paramref name="trim"/> can keep of <paramref name="text"/> with the cut
    /// measuring no wider than <paramref name="maxWidth"/>, or 0 when only the bare ellipsis is left: a binary
    /// search, since a longer cut of the same run is never narrower. Candidates are built in a buffer kept per
    /// thread and measured as spans, so the search allocates nothing.
    /// </summary>
    private static int LongestCut<TSurface>(Renderer<TSurface> renderer, string text, string fontPath,
        FontFallbackResolver? fallback, string? emojiFont, float fontSize, float maxWidth, TextTrim trim)
    {
        // Middle keeps the same count from each end, so half the run is the most it can keep; the others keep all
        // but one character at most (the whole run already did not fit).
        var lo = 0;
        var hi = trim is TextTrim.Middle ? text.Length / 2 : text.Length - 1;
        var buffer = t_cutBuffer is { } b && b.Length >= text.Length + 1 ? b : t_cutBuffer = new char[text.Length + 1];
        while (lo < hi)
        {
            var mid = (lo + hi + 1) / 2;
            var cut = buffer.AsSpan(0, CutLength(text, mid, trim));
            WriteCut(text, mid, trim, cut);
            if (Measure(renderer, cut, fontPath, fallback, emojiFont, fontSize) <= maxWidth)
            {
                lo = mid;
            }
            else
            {
                hi = mid - 1;
            }
        }
        // Never end a kept run on half a surrogate pair: a lone high surrogate has no advance of its own, so it
        // would measure as fitting and be drawn as a broken glyph. Dropping the half pair only makes the cut shorter.
        // Middle has two ends, and lowering lo for one moves the other, so repeat until neither fires.
        while (lo > 0
            && ((trim is not TextTrim.Start && char.IsHighSurrogate(text[lo - 1]))
                || (trim is not TextTrim.End && char.IsLowSurrogate(text[text.Length - lo]))))
        {
            lo--;
        }
        return lo;
    }

    [ThreadStatic] private static char[]? t_cutBuffer;

    /// <summary>
    /// The largest length in 1..<paramref name="max"/> that <paramref name="fits"/>, or 0 when none does, by
    /// binary search: a longer cut of the same run is never narrower, so the lengths that fit are a prefix.
    /// </summary>
    internal static int LongestFit(int max, Func<int, bool> fits)
    {
        var lo = 0;
        var hi = max;
        while (lo < hi)
        {
            var mid = (lo + hi + 1) / 2;
            if (fits(mid))
            {
                lo = mid;
            }
            else
            {
                hi = mid - 1;
            }
        }
        return lo;
    }

    /// <summary>
    /// <paramref name="text"/> with its MIDDLE replaced by an ellipsis, keeping an equal number of
    /// characters from each end, so it measures no wider than <paramref name="maxWidth"/>.
    ///
    /// <para>Binary search over the kept-end length rather than the descending walk the Start/End
    /// case uses, because this one is called from per-FRAME paint paths on runs that can be several
    /// times too wide (a 120-character install path in a narrow panel). The walk stops at the first
    /// fit, which is cheap when a run barely overflows and O(n) measurements when it badly does;
    /// halving is O(log n) either way. Measured width is not linear in the character count on a
    /// proportional face, so trimming by ratio would over- or under-shoot -- hence a search and not
    /// arithmetic.</para>
    ///
    /// <para>Symmetric by construction: both ends keep the same count. An asymmetric split would
    /// need a rule for which end deserves the odd character, and no such rule generalises past the
    /// one case that suggested it.</para>
    /// </summary>
    public static string TrimMiddleToWidth<TSurface>(
        Renderer<TSurface> renderer, string text, string fontPath, FontFallbackResolver? fallback,
        float fontSize, float maxWidth)
        => TrimToWidth(renderer, text, fontPath, fallback, fontSize, maxWidth, TextTrim.Middle);

    /// <summary>
    /// Whether <paramref name="text"/> is one user-perceived character: a letter, a letter with its
    /// combining marks, a surrogate pair, an emoji sequence. Such a run is NEVER cut by any trim policy.
    /// </summary>
    /// <remarks>
    /// <para>The ellipsis that would replace it is itself one character, and as wide or wider (U+2026 is
    /// close to an em in most faces, against about 0.7 em for a capital), so the cut saves no width at all
    /// and loses the only thing the run said. A single character is drawn whole and overhangs its rect, the
    /// <see cref="TextTrim.None"/> outcome, which a reader can at least read.</para>
    /// <para>Found as the G of an R / G / B label column sized to the width of R: G is the widest of the
    /// three in a round-letter face, so it alone came out as a lone ellipsis (tianwen's white-balance
    /// popover, 2026-09-18). The column was the consumer's bug; the ellipsis was this one's.</para>
    /// <para>Counted in text elements, not chars, so "e" plus a combining acute or a flag emoji is one
    /// character here exactly as it is on screen.</para>
    /// </remarks>
    internal static bool IsSingleGrapheme(string text)
        => text.Length > 0 && System.Globalization.StringInfo.GetNextTextElementLength(text) == text.Length;

    /// <summary>
    /// The one width oracle every branch here uses, in the order <c>DrawText</c> draws by: a fallback resolver that has
    /// to split the run (through it, so a run is measured with the faces it will actually be drawn with), then an emoji
    /// face that splits it (<see cref="EmojiRuns"/>, #424), then the run in one face.
    /// <para>Takes a span because the no-fallback path is the hot one (a layout paint calls it once per text
    /// leaf per frame) and needs no allocation at all, the fallback path and the emoji split included.</para>
    /// </summary>
    internal static float Measure<TSurface>(Renderer<TSurface> renderer, ReadOnlySpan<char> text, string fontPath,
        FontFallbackResolver? fallback, string? emojiFont, float fontSize)
    {
        // The resolver for THIS run's face (idempotent, the resolver itself for its own primary), so a run in a bold or
        // mono face is measured with the faces it is drawn with: its own first, then the regular one, then the fallbacks.
        fallback = fallback?.ForFace(fontPath);
        if (fallback is { } resolver && !resolver.PrimaryCoversAll(text))
        {
            return resolver.Measure(renderer, text, fontSize).Width;
        }

        if (emojiFont is { } emoji && EmojiRuns.Applies(emoji, fontPath, text))
        {
            return EmojiRuns.Measure(renderer, text, fontPath, emoji, fontSize);
        }

        return fallback is { } primaryResolver
            ? primaryResolver.Measure(renderer, text, fontSize).Width
            : renderer.MeasureText(text, fontPath, fontSize).Width;
    }
}
