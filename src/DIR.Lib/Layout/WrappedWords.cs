using System.Collections.Generic;

namespace DIR.Lib.Layout;

/// <summary>Words in a wrapping row capped at a number of lines, shared by the notification rows and the confirm strips.</summary>
internal static class WrappedWords
{
    // Words shorter than this stay one leaf, so "2.1", "e.g." and "v11.95" are never cut across lines.
    private const int LongWord = 16;

    // A long word split where a line may break: after a path separator or punctuation, never inside a number (a '.' or ','
    // with a digit on each side).
    // A short word is one piece; a long run with no break point is cut by the engine's ellipsis rule instead.
    // A word of Chinese or Japanese is cut into its pieces first (UnspacedText), and each is then broken as it would be alone.
    private static List<string> BreakPieces(string word)
    {
        var pieces = new List<string>();
        if (UnspacedText.In(word))
        {
            foreach (var part in UnspacedText.Pieces(word))
            {
                AddPieces(part, unspaced: true, pieces);
            }
        }
        else
        {
            AddPieces(word, unspaced: false, pieces);
        }
        return pieces;
    }

    private static void AddPieces(string word, bool unspaced, List<string> pieces)
    {
        if (word.Length < LongWord)
        {
            pieces.Add(word);
            return;
        }

        var start = 0;
        for (var i = 1; i < word.Length; i++)
        {
            var prev = word[i - 1];
            var after = prev is '\\' or '/' or '|' or ',' or ';' or '=' or '&' or '-' or '_' or '.';
            // A '.' or ',' with a digit on each side is inside a number ("11.95", "1,024"): no break there.
            var inNumber = prev is '.' or ',' && i >= 2 && char.IsDigit(word[i - 2]) && char.IsDigit(word[i]);
            if (after && !inNumber && (!unspaced || UnspacedText.MayBeginLine(word.AsSpan(i))))
            {
                pieces.Add(word[start..i]);
                start = i;
            }
        }

        pieces.Add(word[start..]);
    }

    // Words in a WrapH capped at maxLines: the text wraps, and what does not fit ends in an ellipsis with the whole
    // text as the hover, so nothing is cut silently.
    internal static Node Build(string text, float fontSize, RGBAColor32 ink, int maxLines)
    {
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var leaves = new List<Node>(words.Length);
        for (var i = 0; i < words.Length; i++)
        {
            var pieces = BreakPieces(words[i]);
            for (var k = 0; k < pieces.Count; k++)
            {
                // The trailing space stays on the word's last piece; pieces of one word touch (zero gap).
                var last = k == pieces.Count - 1;
                var piece = last && i < words.Length - 1 ? pieces[k] + " " : pieces[k];
                var leaf = Builder.Text(piece, fontSize, ink).WAuto();
                leaves.Add(leaf);
            }
        }

        return Builder.WrapH([.. leaves]).WithMaxLines(maxLines, true).WStar().WithTooltip(text);
    }
}
