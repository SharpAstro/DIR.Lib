using System.Collections.Concurrent;
using System.Text;
using SharpAstro.Fonts;

namespace DIR.Lib;

/// <summary>
/// Per-script font fallback for UI text. A primary font rarely covers every script (a Latin UI
/// face has no CJK/Arabic/Hebrew/Indic glyphs), so text in another script would render as
/// <c>.notdef</c> boxes. This resolver splits a string into consecutive runs that each render with
/// a font that actually covers them, picking from a caller-supplied ordered list of fallback fonts
/// (e.g. the per-script Noto Sans family the host bundles). Coverage is read straight from each
/// candidate's cmap via <see cref="OpenTypeFont.GetGlyphId(uint)"/>; faces are loaded lazily, so a
/// large CJK font isn't touched unless a codepoint actually needs it.
///
/// <para>Coverage is not the whole rule. A rune whose Unicode DEFAULT PRESENTATION is emoji
/// (<see cref="EmojiPresentation"/>) is drawn from the declared <see cref="EmojiFontPath"/> even where
/// the primary covers it, because a text face carrying a pictograph outline is not a reason to prefer
/// it -- see <see cref="TryResolveFont"/>.</para>
///
/// <para>Faces are the process's shared ones (<see cref="OpenTypeFont.LoadSharedById(string)"/>): a font file is
/// mapped and opened once, whoever looks a character up in it or draws it. So the file stays mapped while the process
/// runs: on Windows it cannot be overwritten in place (it can be deleted or renamed away and written anew), and on
/// Linux and macOS a file cut short under a running process ends it. A host replaces a font by a new file.</para>
///
/// <para>Renderer-agnostic: <see cref="CoverageRuns(ReadOnlySpan{char}, List{FontRun})"/> is pure; the <see cref="Measure{TSurface}(Renderer{TSurface}, string, float)"/>/
/// <see cref="Draw"/>/<see cref="FitEllipsis"/> helpers are generic over the backend's
/// <see cref="Renderer{TSurface}"/>. Caches are concurrent; intended for render-thread UI text.</para>
/// </summary>
public sealed class FontFallbackResolver
{
    private readonly string _primaryFontPath;
    private readonly List<string> _fallbackPaths = new();
    // Lazily-loaded face per path for cmap coverage checks. Null = load failed / not present.
    private readonly ConcurrentDictionary<string, OpenTypeFont?> _faces;
    // The resolver ForFace derives from (null on a root), and on a root its derived resolvers by face path.
    private readonly FontFallbackResolver? _root;
    private readonly ConcurrentDictionary<string, FontFallbackResolver> _byFace = new(StringComparer.Ordinal);
    // codepoint -> the font that covers it, or null when none of the available faces does.
    // The hot cache: each codepoint is classified once, for both the drawing path (which
    // substitutes the primary on a miss) and TryResolveFont (which reports the miss).
    private readonly ConcurrentDictionary<int, string?> _fontByCodepoint = new();

    /// <param name="primaryFontPath">The default font; used wherever it covers the codepoint.</param>
    /// <param name="fallbackFontPaths">Fallback fonts in priority order — the first that covers a
    /// codepoint the primary lacks wins. Missing files are skipped.</param>
    public FontFallbackResolver(string primaryFontPath, IEnumerable<string> fallbackFontPaths)
    {
        _primaryFontPath = primaryFontPath;
        _faces = new();
        foreach (var p in fallbackFontPaths)
            if (!string.IsNullOrEmpty(p) && FaceFileExists(p))
                _fallbackPaths.Add(p);
        _primaryCoversAscii = new Lazy<bool>(PrimaryCoversAsciiRange);
    }

    // A resolver for runs in another face: that face first, then the root's primary, then its fallbacks
    // (the face itself skipped). Shares the root's loaded faces.
    private FontFallbackResolver(FontFallbackResolver root, string facePath)
    {
        _root = root;
        _primaryFontPath = facePath;
        _faces = root._faces;
        _fallbackPaths.Add(root._primaryFontPath);
        foreach (var p in root._fallbackPaths)
            if (!string.Equals(p, facePath, StringComparison.Ordinal))
                _fallbackPaths.Add(p);
        SymbolFontPath = root.SymbolFontPath;
        EmojiFontPath = root.EmojiFontPath;
        _primaryCoversAscii = new Lazy<bool>(PrimaryCoversAsciiRange);
    }

    /// <summary>
    /// The resolver for runs drawn in another face (a bold or mono face). Its order is that face first,
    /// then this resolver's primary (the regular face, the nearest in style, so a glyph the styled face
    /// lacks is drawn in the face closest to it before any symbol, emoji or script face is tried), then
    /// the fallbacks in their order (the face itself skipped). <see cref="SymbolFontPath"/> and
    /// <see cref="EmojiFontPath"/> carry over, so the emoji default-presentation rule holds as for the
    /// regular face. Returns this resolver for its own primary and for a null or empty path. Derived
    /// resolvers are cached per path and share the loaded faces; on a derived resolver the call resolves
    /// from the root, so it is idempotent. A face that fails to load covers nothing, so its runs fall to
    /// the regular face.
    /// </summary>
    public FontFallbackResolver ForFace(string? facePath)
    {
        var root = _root ?? this;
        if (string.IsNullOrEmpty(facePath)
            || ReferenceEquals(facePath, root._primaryFontPath)
            || string.Equals(facePath, root._primaryFontPath, StringComparison.Ordinal))
            return root;
        return root._byFace.GetOrAdd(facePath, static (path, r) => new FontFallbackResolver(r, path), root);
    }

    // The ASCII shortcut, valid only once the primary is known to cover ASCII.
    private bool IsPlainAscii(ReadOnlySpan<char> text) => IsAllAscii(text) && _primaryCoversAscii.Value;

    /// <summary>
    /// Build a resolver from the roles a UI actually has, rather than from an anonymous list.
    ///
    /// <para>The order is primary → symbol → emoji → per-script, and it matters: several script
    /// faces incidentally carry a few symbols (the Noto CJK faces cover ▶ ◀ ✓), so without the
    /// symbol face ahead of them a caret would be drawn from a multi-megabyte CJK font. Roles
    /// are <em>declared</em> here because they cannot be detected — a font full of symbols is
    /// metadata-identical to a text font, and only its cmap tells the truth.</para>
    /// <para>Declaring the emoji role does one thing beyond ordering: a rune whose default
    /// presentation is emoji is taken from that face ahead of the primary. That is why the role
    /// matters even when the primary covers every glyph the app draws.</para>
    /// </summary>
    /// <param name="primaryFontPath">The UI's text face.</param>
    /// <param name="symbolFontPath">Face carrying arrows, geometric shapes, ballot boxes, …</param>
    /// <param name="emojiFontPath">Face carrying (usually colour) emoji.</param>
    /// <param name="scriptFontPaths">Per-script faces — CJK, Arabic, Hebrew, Indic, …</param>
    public static FontFallbackResolver FromRoles(string primaryFontPath,
        string? symbolFontPath = null, string? emojiFontPath = null,
        IEnumerable<string>? scriptFontPaths = null)
    {
        List<string> ordered = [];
        if (!string.IsNullOrEmpty(symbolFontPath)) ordered.Add(symbolFontPath);
        if (!string.IsNullOrEmpty(emojiFontPath)) ordered.Add(emojiFontPath);
        if (scriptFontPaths is not null) ordered.AddRange(scriptFontPaths);

        return new FontFallbackResolver(primaryFontPath, ordered)
        {
            // Recorded post-construction so the accessors report only what actually resolved —
            // the constructor drops paths that aren't on disk.
            SymbolFontPath = Available(symbolFontPath),
            EmojiFontPath = Available(emojiFontPath),
        };

        static string? Available(string? path)
            => !string.IsNullOrEmpty(path) && FaceFileExists(path) ? path : null;
    }

    /// <summary>The default font — used wherever it covers the codepoint.</summary>
    public string PrimaryFontPath => _primaryFontPath;

    /// <summary>The declared symbol face, if one was given to <see cref="FromRoles"/> and exists.</summary>
    public string? SymbolFontPath { get; private init; }

    /// <summary>
    /// The declared emoji face, if one was given to <see cref="FromRoles"/> and exists. Codepoints
    /// whose default presentation is emoji resolve here in preference to the primary.
    /// </summary>
    public string? EmojiFontPath { get; private init; }

    /// <summary>True if at least one fallback font is available (else this is a pass-through).</summary>
    public bool HasFallbacks => _fallbackPaths.Count > 0;

    // Whether the primary covers printable ASCII. Nearly every primary does, which is what makes
    // "all-ASCII ⇒ no fallback needed" a sound shortcut — but only once it has been checked. It is
    // computed lazily (constructing a resolver must not touch the disk) and exactly once, so the
    // shortcut stays a plain char scan rather than a per-character cmap lookup.
    private readonly Lazy<bool> _primaryCoversAscii;

    private bool PrimaryCoversAsciiRange()
    {
        for (var c = 0x20; c < 0x7F; c++)
            if (!Covers(_primaryFontPath, new Rune(c))) return false;
        return true;
    }

    /// <summary>
    /// The font that can actually draw <paramref name="rune"/>, or <c>null</c> when none of the
    /// available faces covers it.
    ///
    /// <para>This is the question <see cref="CoverageRuns(ReadOnlySpan{char}, List{FontRun})"/> deliberately cannot answer: it
    /// falls back to the primary so an uncovered glyph degrades to <c>.notdef</c> rather than
    /// vanishing, which is right for drawing but hides the miss from the caller. Ask here when
    /// the answer changes what you draw — substituting an ASCII spelling for a symbol the
    /// machine has no face for, say.</para>
    ///
    /// <para>A control character is asked of the primary alone, so a tab beside a character past
    /// ASCII loads no other face.</para>
    /// </summary>
    public string? TryResolveFont(Rune rune)
    {
        if (_fontByCodepoint.TryGetValue(rune.Value, out var cached)) return cached;

        string? chosen = null;
        // Unicode's DEFAULT PRESENTATION beats coverage order, and this is the one place where asking
        // "who covers it" gives the wrong answer confidently: a text face and an emoji face can BOTH
        // carry a pictograph, so the primary wins by position and the colour face is never consulted.
        // U+2615 is the case that found it -- DejaVu Sans has a real outline for it, so a coffee cup
        // drawn beside a label came out as a small monochrome glyph while every browser drew the emoji.
        // Only the declared emoji ROLE gets this (a resolver built from a bare fallback list has none),
        // and only where that face actually covers the rune, so it can never lose a glyph.
        if (EmojiFontPath is { } emojiFont
            && EmojiPresentation.IsDefaultFor(rune)
            && Covers(emojiFont, rune))
        {
            chosen = emojiFont;
        }
        else if (Covers(_primaryFontPath, rune))
        {
            chosen = _primaryFontPath;
        }
        // A control character is not text to draw, so no fallback is read for one. Most faces have no glyph for it (a few,
        // Batang among them, map a tab to a visible one), so looking for one read every fallback from disk, tens of megabytes
        // for a script's. Drawing names the primary for it, as for any character that no face covers.
        else if (!Rune.IsControl(rune))
        {
            foreach (var fb in _fallbackPaths)
            {
                if (Covers(fb, rune)) { chosen = fb; break; }
            }
        }
        _fontByCodepoint[rune.Value] = chosen;
        return chosen;
    }

    /// <summary>True if any available face covers <paramref name="rune"/>; of a control character only the primary is asked.</summary>
    public bool CanRender(Rune rune) => TryResolveFont(rune) is not null;

    /// <summary>
    /// True if every rune in <paramref name="text"/> can be drawn by some available face. Use it
    /// to choose between a symbol spelling and an ASCII one at the point the string is picked.
    /// </summary>
    public bool CanRender(string text)
    {
        foreach (var rune in text.EnumerateRunes())
            if (TryResolveFont(rune) is null) return false;
        return true;
    }

    /// <summary>A maximal slice of a string that draws with one font.</summary>
    /// <param name="Start">UTF-16 offset of the run within the source text.</param>
    /// <param name="Length">UTF-16 length of the run.</param>
    /// <param name="FontPath">The font to draw it with.</param>
    public readonly record struct FontRun(int Start, int Length, string FontPath);

    /// <summary>
    /// True if the primary font alone can draw every rune of <paramref name="text"/> — i.e. no
    /// run splitting is needed. Allocation-free, and the answer for essentially all UI chrome,
    /// so callers can gate the run machinery behind it and pay nothing in the common case.
    /// </summary>
    public bool PrimaryCoversAll(ReadOnlySpan<char> text)
    {
        // With no fallbacks the primary is the only font there is, so it "covers" by definition —
        // the same pass-through CoverageRuns applies. The ASCII shortcut survives the presentation rule
        // below because no ASCII codepoint has Emoji_Presentation=Yes (the lowest is U+231A).
        if (_fallbackPaths.Count == 0 || IsPlainAscii(text)) return true;

        // Asks the SAME question CoverageRuns will, rather than coverage alone: a rune the primary
        // covers can still resolve to the emoji face by default presentation, and answering "no split
        // needed" for it would draw the whole line in the primary and quietly undo that.
        foreach (var rune in text.EnumerateRunes())
            if (TryResolveFont(rune) != _primaryFontPath) return false;
        return true;
    }

    /// <summary>
    /// Split <paramref name="text"/> into consecutive runs that each render with one font, into
    /// <paramref name="output"/> (cleared first, so one list can be reused across calls). Runs
    /// are offsets into the source rather than substrings, so a draw loop allocates nothing.
    /// </summary>
    public void CoverageRuns(ReadOnlySpan<char> text, List<FontRun> output)
    {
        ArgumentNullException.ThrowIfNull(output);
        output.Clear();
        if (text.IsEmpty) return;

        // Fast path: pure-ASCII text under a primary that covers ASCII (the common case) is one run.
        if (_fallbackPaths.Count == 0 || IsPlainAscii(text))
        {
            output.Add(new FontRun(0, text.Length, _primaryFontPath));
            return;
        }

        string? curFont = null;
        var runStart = 0;
        var pos = 0;
        foreach (var rune in text.EnumerateRunes())
        {
            var font = ResolveFont(rune);
            if (curFont is null)
            {
                curFont = font;
            }
            else if (!ReferenceEquals(font, curFont) && font != curFont)
            {
                output.Add(new FontRun(runStart, pos - runStart, curFont));
                runStart = pos;
                curFont = font;
            }
            pos += rune.Utf16SequenceLength;
        }
        if (pos > runStart && curFont is not null) output.Add(new FontRun(runStart, pos - runStart, curFont));
    }

    /// <summary>
    /// Split <paramref name="text"/> into consecutive runs that each render with one font: the
    /// primary where it covers the codepoint, else the first fallback that does, else the primary
    /// (so the glyph degrades to <c>.notdef</c> rather than vanishing). A control character is always
    /// the primary's.
    /// </summary>
    public List<(string Text, string FontPath)> CoverageRuns(string text)
    {
        var runs = new List<(string, string)>();
        if (string.IsNullOrEmpty(text)) return runs;

        var spans = new List<FontRun>();
        CoverageRuns(text.AsSpan(), spans);
        foreach (var (start, length, font) in spans)
            runs.Add((text.Substring(start, length), font));
        return runs;
    }

    // The drawing path's answer: a font is always named, so an uncovered glyph degrades to the
    // primary's .notdef rather than vanishing from the line.
    private string ResolveFont(Rune rune) => TryResolveFont(rune) ?? _primaryFontPath;

    private bool Covers(string fontPath, Rune rune)
    {
        var face = _faces.GetOrAdd(fontPath, LoadFace);
        return face is not null && face.GetGlyphId((uint)rune.Value) != 0;
    }

    private static OpenTypeFont? LoadFace(string fontId)
    {
        try
        {
            // Fallback fonts are named by FontFaceId, and LoadSharedById reads the '#N' suffix that picks a face out
            // of a collection, so a .ttc fallback is not silently always face 0.
            return OpenTypeFont.LoadSharedById(fontId);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[FontFallback] failed to load '{fontId}': {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// Whether the file behind a <see cref="FontFaceId"/> is present. The id may carry a
    /// <c>#N</c> face suffix, which <see cref="File.Exists"/> would reject outright.
    /// </summary>
    private static bool FaceFileExists(string fontId)
        => File.Exists(fontId)
           || (FontFaceId.TryParse(fontId, out var path, out _) && File.Exists(path));

    private static bool IsAllAscii(ReadOnlySpan<char> s)
    {
        foreach (var c in s) if (c > 0x7F) return false;
        return true;
    }

    // ---- Renderer-coupled measure / draw / fit (shared by any widget) ----

    /// <summary>Total advance width + max height of <paramref name="text"/> across its coverage runs.</summary>
    public (float Width, float Height) Measure<TSurface>(Renderer<TSurface> renderer, string text, float fontSize)
        => Measure(renderer, text.AsSpan(), fontSize);

    /// <summary>
    /// <see cref="Measure{TSurface}(Renderer{TSurface}, string, float)"/> over a span, and allocation-free: a text the
    /// primary covers whole is one run measured as it is, and any other is split into a list kept per thread. It was a
    /// list of runs, a list of (text, font) pairs and a substring per run for every measurement, and every text leaf of
    /// a layout paint measures once a frame (traced 2026-11-25: 10 MB in 18 s of the GUI's atlas).
    /// </summary>
    public (float Width, float Height) Measure<TSurface>(Renderer<TSurface> renderer, ReadOnlySpan<char> text, float fontSize)
    {
        if (text.IsEmpty)
        {
            return (0f, 0f);
        }

        if (PrimaryCoversAll(text))
        {
            return renderer.MeasureText(text, _primaryFontPath, fontSize);
        }

        var runs = t_measureRuns ??= [];
        CoverageRuns(text, runs);
        float w = 0f, h = 0f;
        foreach (var (start, length, font) in runs)
        {
            var (rw, rh) = renderer.MeasureText(text.Slice(start, length), font, fontSize);
            w += rw;
            if (rh > h) h = rh;
        }
        return (w, h);
    }

    // The run split's list for Measure, one per thread: a resolver is shared by every widget of a window, and a
    // measurement can come from a background layout as well as the render thread.
    [ThreadStatic] private static List<FontRun>? t_measureRuns;

    /// <summary>
    /// Draw <paramref name="text"/> into <paramref name="rect"/> with per-run font fallback. Supports
    /// horizontal Near (left) and Center; vertical alignment is delegated to each run's DrawText.
    /// Runs lay out left→right by measured advance.
    /// </summary>
    public void Draw<TSurface>(Renderer<TSurface> renderer, string text, float fontSize, RGBAColor32 color,
        RectInt rect, TextAlign hAlign, TextAlign vAlign)
    {
        var runs = CoverageRuns(text);
        if (runs.Count == 0) return;

        var left = Math.Min(rect.UpperLeft.X, rect.LowerRight.X);
        var right = Math.Max(rect.UpperLeft.X, rect.LowerRight.X);
        var top = Math.Min(rect.UpperLeft.Y, rect.LowerRight.Y);
        var bottom = Math.Max(rect.UpperLeft.Y, rect.LowerRight.Y);

        var startX = (float)left;
        if (hAlign == TextAlign.Center)
        {
            var total = 0f;
            foreach (var (rt, f) in runs) total += renderer.MeasureText(rt.AsSpan(), f, fontSize).Width;
            startX = left + ((right - left) - total) * 0.5f;
        }

        var x = startX;
        foreach (var (runText, font) in runs)
        {
            var rw = renderer.MeasureText(runText.AsSpan(), font, fontSize).Width;
            var runRect = new RectInt(((int)MathF.Ceiling(x + rw), bottom), ((int)x, top));
            renderer.DrawText(runText.AsSpan(), font, fontSize, color, runRect, TextAlign.Near, vAlign);
            x += rw;
        }
    }

    /// <summary>
    /// Truncate <paramref name="text"/> with a trailing ellipsis so its fallback-measured width fits
    /// <paramref name="maxW"/>. Measured across coverage runs, so non-Latin widths are accounted for.
    /// </summary>
    public string FitEllipsis<TSurface>(Renderer<TSurface> renderer, string text, float fontSize, float maxW)
        // One implementation of the cut (TextFit.TrimToWidth): its binary search, its single-character rule
        // (TextFit.IsSingleGrapheme) and its per-thread memo, so a title cut the same way every frame allocates
        // nothing after its first.
        => TextFit.TrimToWidth(renderer, text, _primaryFontPath, this, fontSize, maxW, TextTrim.End);
}
