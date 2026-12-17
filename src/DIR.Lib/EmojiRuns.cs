namespace DIR.Lib;

/// <summary>
/// The split of a string into text runs and emoji runs, which a run drawn with exactly one font needs when a widget
/// declares only an emoji face (<see cref="PixelWidgetBase{TSurface}.EmojiFontPath"/>) and no coverage resolver.
/// ONE rule answers measure, trim and paint (#424): the painter draws each run in its own face, so the measure, the
/// ellipsis cut and the hover underline must add up the same runs in the same faces, or a label with an emoji is
/// laid out as if the emoji had no advance and draws wider than its box.
/// </summary>
internal static class EmojiRuns
{
    /// <summary>
    /// Whether a run of <paramref name="text"/> drawn in <paramref name="fontPath"/> is split between that face and
    /// <paramref name="emojiFont"/>: an emoji face is stated, it is not the text face, and the text holds a codepoint
    /// that needs it. The order of rules in the painter is coverage split first, then this, then one face.
    /// </summary>
    public static bool Applies(string? emojiFont, string fontPath, ReadOnlySpan<char> text)
        => emojiFont is { Length: > 0 }
            && !string.Equals(emojiFont, fontPath, StringComparison.Ordinal)
            && ContainsEmoji(text);

    /// <summary>
    /// Whether <paramref name="text"/> holds a codepoint that needs the emoji font.
    /// <para>
    /// <b>Supplementary planes only</b> (U+1F000 and above), deliberately. The BMP symbol blocks are full
    /// of glyphs the text font already draws well and the app already relies on -- arrows, box drawing,
    /// stars, check marks -- and routing those to an emoji font would change existing chrome everywhere.
    /// Every pictograph anyone actually wants a colour glyph for lives in the supplementary planes.
    /// </para>
    /// </summary>
    public static bool ContainsEmoji(ReadOnlySpan<char> text)
    {
        // A supplementary codepoint is encoded as a surrogate pair, so a high surrogate is the cheap test.
        foreach (var c in text)
        {
            if (char.IsHighSurrogate(c)) return true;
        }
        return false;
    }

    /// <summary>
    /// Walks <paramref name="text"/> as maximal runs of "needs the emoji font" / "does not", without allocating.
    /// Call with <paramref name="index"/> 0 and keep calling until it returns false.
    /// <para>
    /// A variation selector, a zero-width joiner and a skin-tone modifier all attach to the glyph before
    /// them, so they stay in the emoji run they belong to -- splitting there would break a ZWJ sequence
    /// into pieces that render as separate glyphs.
    /// </para>
    /// </summary>
    public static bool NextRun(ReadOnlySpan<char> text, ref int index, out int start, out int length, out bool isEmoji)
    {
        if (index >= text.Length)
        {
            start = length = 0;
            isEmoji = false;
            return false;
        }

        start = index;
        isEmoji = IsEmojiAt(text, index, out var len);
        var i = index + len;
        while (i < text.Length && IsEmojiAt(text, i, out var nextLen) == isEmoji)
        {
            i += nextLen;
        }

        length = i - start;
        index = i;
        return true;
    }

    private static bool IsEmojiAt(ReadOnlySpan<char> text, int index, out int length)
    {
        var c = text[index];
        if (char.IsHighSurrogate(c) && index + 1 < text.Length && char.IsLowSurrogate(text[index + 1]))
        {
            length = 2;
            return true;
        }

        length = 1;
        // Attaches to whatever came before, so it must not start a run of the other kind.
        return c is '\uFE0F' or '\u200D';
    }

    /// <summary>
    /// The advance width of <paramref name="text"/> drawn as its text and emoji runs, each in its own face. Walks the
    /// runs and sums them, so it allocates nothing: layout measures every leaf every frame.
    /// </summary>
    public static float Measure<TSurface>(Renderer<TSurface> renderer, ReadOnlySpan<char> text, string fontPath,
        string emojiFont, float fontSize)
    {
        var total = 0f;
        var index = 0;
        while (NextRun(text, ref index, out var start, out var length, out var isEmoji))
        {
            total += renderer.MeasureText(text.Slice(start, length), isEmoji ? emojiFont : fontPath, fontSize).Width;
        }
        return total;
    }
}
