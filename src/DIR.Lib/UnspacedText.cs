using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace DIR.Lib;

/// <summary>
/// Where a line may break in Chinese and Japanese, which put no space between their words: before and after any character
/// of theirs (CJK, kana, their punctuation and wide forms; not Hangul, since Korean has spaces), but no line begins with a
/// mark that closes or goes on with what is before it (，。）」ー っ, a slash, a hyphen or a wave dash) or with a combining
/// mark or variation selector, and none ends with a mark that opens what comes after it (（「, a full-width currency sign).
/// A straight quote does not say which side it is on, so a line neither begins nor ends with one. A run of another script inside (a name, a number, a path) is one
/// piece. Without this a whole Chinese sentence is one word to a view that wraps at white space.
/// </summary>
public static class UnspacedText
{
    // The characters a piece holds where it can: about as wide as an English word, so line ends are as even and there are
    // not a leaf per character to lay out.
    private const int PieceLength = 4;

    // The lowest character of these scripts; text with none at or above it holds none of them.
    private const char FirstUnspaced = '\u2E80';

    // Closing punctuation, wide and plain: no line begins with it, and a piece ends after it, so the next one begins with a phrase.
    private const string Closing = "、。，．・：；？！…‥’”）〕］｝〉》」』】〟〗〙％℃￠｡､｣･" + ",.:;?!)]}%";

    // Marks that voice, repeat or lengthen what is before them, and the small kana: no line begins with one either.
    private const string Following = "゛゜ヽヾゝゞ々〻ー" + "ぁぃぅぇぉっゃゅょゎァィゥェォッャュョヮヵヶ" + "ｧｨｩｪｫｬｭｮｯｰﾞﾟ"
        // A slash, a hyphen and a wave dash join what is on their two sides; they read best at the end of a line.
        + "/／-－～〜";

    // Opening punctuation, wide and plain: no line ends with it.
    private const string Opening = "‘“（〔［｛〈《「『【〝〖〘｢＄￡￥￦" + "([{";

    // The quotes that open and close with one character: no break on either side of them (UAX #14, class QU).
    private const string Quotes = "\"'＂＇";

    /// <summary>Whether <paramref name="text"/> holds any character of a script written without spaces.</summary>
    /// <param name="text">The text to look through.</param>
    public static bool In(ReadOnlySpan<char> text)
    {
        // Asked for every word of every build, so text below the first of these characters costs one vectorised scan.
        var at = text.IndexOfAnyInRange(FirstUnspaced, char.MaxValue);
        if (at < 0)
        {
            return false;
        }
        foreach (var rune in text[at..].EnumerateRunes())
        {
            if (IsUnspaced(rune))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Whether a line may end after <paramref name="before"/> and the next one begin with <paramref name="after"/>, two
    /// parts of one word. False when either is empty.
    /// </summary>
    /// <param name="before">The text the line would end with.</param>
    /// <param name="after">The text the next line would begin with.</param>
    public static bool MayBreak(ReadOnlySpan<char> before, ReadOnlySpan<char> after) =>
        Rune.DecodeLastFromUtf16(before, out var last, out _) == System.Buffers.OperationStatus.Done
        && Rune.DecodeFromUtf16(after, out var first, out _) == System.Buffers.OperationStatus.Done
        && MayBreak(last, first);

    /// <summary>
    /// <paramref name="word"/> (a text with no white space in it) in the pieces a line may break between, of up to four
    /// characters of these scripts where the marks allow it. The pieces joined are the text, and a space after the word
    /// stays with the last one. A run of another script in it is one piece, whatever its length.
    /// </summary>
    /// <param name="word">The word to cut.</param>
    public static IEnumerable<string> Pieces(string word)
    {
        var start = 0;
        var last = default(Rune);
        var at = 0;
        foreach (var rune in word.EnumerateRunes())
        {
            if (at > start && MayBreak(last, rune) && (at - start >= PieceLength || Holds(Closing, last) || IsUnspaced(last) != IsUnspaced(rune)))
            {
                yield return word[start..at];
                start = at;
            }
            last = rune;
            at += rune.Utf16SequenceLength;
        }
        yield return word[start..];
    }

    // Whether a line may begin with this text: not with a closing or following mark, a quote of either side, a combining
    // mark or a variation selector. For a view that also cuts a word after its separators, where the word holds one of these scripts.
    internal static bool MayBeginLine(ReadOnlySpan<char> text) =>
        Rune.DecodeFromUtf16(text, out var first, out _) != System.Buffers.OperationStatus.Done || !(Follows(first) || Holds(Quotes, first));

    private static bool MayBreak(Rune last, Rune first) =>
        (IsUnspaced(last) || IsUnspaced(first))
        && !Holds(Opening, last) && !Follows(first) && !Rune.IsWhiteSpace(first)
        && !Holds(Quotes, last) && !Holds(Quotes, first);

    // Whether a character belongs with the one before it, so no line begins with it.
    private static bool Follows(Rune rune) =>
        Holds(Closing, rune) || Holds(Following, rune)
        // An accent or a variation selector belongs to the character before it.
        || Rune.GetUnicodeCategory(rune) is UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark or UnicodeCategory.SpacingCombiningMark;

    private static bool Holds(string marks, Rune rune) => rune.IsBmp && marks.Contains((char)rune.Value);

    // Chinese characters, kana (the halfwidth ones too), their punctuation and the wide forms. Not Hangul: Korean puts spaces between its words,
    // and its won sign (U+FFE6) is left out with it, so a Korean price stays one word.
    private static bool IsUnspaced(Rune rune) => rune.Value
        is >= FirstUnspaced and <= 0x312F
        or >= 0x3190 and <= 0x9FFF
        or >= 0xF900 and <= 0xFAFF
        or >= 0xFF01 and <= 0xFF9F
        or >= 0xFFE0 and <= 0xFFE5
        or >= 0x20000 and <= 0x3FFFF;
}
