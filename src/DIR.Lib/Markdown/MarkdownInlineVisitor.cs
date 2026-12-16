using System;
using System.Collections.Generic;
using System.Text;
using DIR.Lib.MathLayout;
using LALR.CC.LexicalGrammar;

namespace DIR.Lib.Markdown;

/// <summary>
/// Phase-B visitor over the <c>markdown-inline.lalr.yaml</c> grammar.
/// Produces an <see cref="IReadOnlyList{MdInline}"/> by composing per-span
/// builders; for every math form, the rewriter invokes the existing
/// <see cref="Latex"/> parser as a sub-parser on the captured body string
/// and stores the resulting Unicode rendering on <see cref="MdMathInline"/>.
///
/// <para><b>Sub-parser pattern.</b> Symbol-ID spaces stay disjoint because
/// the LaTeX parser is a separate <see cref="LALR.CC.Parser"/> instance;
/// communication is one-way via the visitor's return value stored on
/// <c>Item.Content</c>.</para>
///
/// <para><b>What's covered:</b> plain text, <c>$..$</c>, <c>$$..$$</c>,
/// <c>\(..\)</c>, <c>\[..\]</c>, <c>\boxed{..}</c> (with balanced braces
/// via the recursive <c>BoxedBody</c> rule). Phase B-extension will add
/// inline code, emphasis, links, line breaks, and color inlines.</para>
/// </summary>
public sealed class MarkdownInlineVisitor : MarkdownInline.IVisitor<object>
{
    /// <summary>Parses an inline-only markdown string and returns the
    /// produced span list with transient nodes (MdGroup, MdStarMarker)
    /// resolved. A math delimiter, bracket or backtick run that does not
    /// pair is text (see <see cref="MarkUnpaired"/>). Returns an empty
    /// list on any other parse error so the caller can fall through to a
    /// literal-text render of the source.</summary>
    public IReadOnlyList<MdInline> Parse(string source) =>
        string.IsNullOrEmpty(source) ? Array.Empty<MdInline>() : ParseWithoutPairing(MarkUnpaired(source));

    /// <summary>Test seam: lexes and parses <paramref name="source"/> with
    /// no pairing pass, so a test can reach the grammar's own error path,
    /// which <see cref="Parse"/> is meant never to.</summary>
    internal IReadOnlyList<MdInline> ParseWithoutPairing(string source)
    {
        try
        {
            using var lexer = global::LALR.CC.LexicalGrammar.BytesLexer.FromString(source, s_lexerTable);
            using var tokens = new global::LALR.CC.LexicalGrammar.SyncLATokenIterator(lexer);
            var result = s_parser.ParseInput(tokens, debugger: null);
            if (result.IsError) return Array.Empty<MdInline>();
            var flat = result.Content is SpansBuilder spans ? spans.ToList() : Array.Empty<MdInline>();
            return Process(flat);
        }
        catch (global::LALR.CC.ParseErrorException)
        {
            return Array.Empty<MdInline>();
        }
    }

    // ── Delimiter pairing (runs before the lexer) ────────────────────
    //
    // The lexer pushes a math state on every `$`, `$$`, `\(`, `\[` and
    // `\boxed{` it meets in root, so one that never closes used to leave
    // it in that state, fail the parse and blank the whole paragraph. A
    // regular lexer cannot see whether a closer is coming, and Pandoc's
    // dollar rule looks one character past the closer, so the pairing is
    // decided here instead. The pass walks the source the way the root
    // lexer would, finds each opener's closer by the same rules its math
    // state uses, and replaces every character of an opener that does
    // not pair with a stand-in the lexer reads as plain text. A bracket
    // with no partner and a backtick run that never closes are handled
    // the same way, since the grammar has no rule for either.
    // LiteralSpan turns the stand-ins back. The grammar is unchanged,
    // so a delimiter that reaches the lexer always pairs.

    /// <summary>Stand-ins for the characters of a delimiter that delimits
    /// nothing: Unicode noncharacters, which are reserved for a program's
    /// internal use and so do not occur in text. They are outside every
    /// special byte the root lexer knows, so they lex as part of a text
    /// run, and outside the dollar states' closers, so a <c>$</c> inside a
    /// <c>\text{..}</c> group in math lexes as body.</summary>
    private const char UnpairedDollar = '\uFDD0';
    private const char UnpairedBackslash = '\uFDD1';
    private const char UnpairedBracket = '\uFDD2';
    private const char UnpairedCloseBracket = '\uFDD3';
    private const char UnpairedBacktick = '\uFDD4';
    private const char UnpairedBang = '\uFDD5';
    /// <summary>The <c>*</c> of a bare address: it is a stand-in so the lexer reads
    /// the address as text, and not as an emphasis marker.</summary>
    private const char AddressStar = '\uFDD6';
    /// <summary>Put before and after a bare address in the marked string, so
    /// <c>LiteralSpan</c> can cut the address out of the text run holding it.</summary>
    private const char AddressBegin = '\uFDD7';
    private const char AddressEnd = '\uFDD8';

    /// <summary>Returns <paramref name="s"/> with every math opener that
    /// does not pair, every bracket with no partner and every backtick run
    /// that never closes replaced by stand-ins, or <paramref name="s"/>
    /// itself when everything pairs.
    /// <para>A <c>$</c> follows Pandoc's <c>tex_math_dollars</c>: it opens
    /// only with a non-space to its right, and its closer is the next
    /// unescaped <c>$</c>, which needs a non-space to its left and no digit
    /// to its right. <c>$$</c> closes at the next unescaped <c>$$</c>. In
    /// either, <c>\text</c> and the balanced brace group after it are one
    /// piece of the body, so a <c>$</c> inside the braces closes nothing.
    /// <c>\(</c>, <c>\[</c> and <c>\boxed{</c> close where their lexer
    /// state pops.</para>
    /// <para>A link, image or colour label is parsed on its own: its
    /// <c>[</c> opens before any math in it, so an opener inside the label
    /// pairs only inside it. The label is found first (<c>LabelEnd</c>),
    /// the way a code span is. A math span that opens before the <c>[</c>
    /// runs to its own closer and takes the bracket with it; the bracket
    /// or link tail it leaves with no <c>[</c> is then text.</para>
    /// <para>This deliberately differs from Pandoc, whose bracket scan
    /// (<c>inBalancedBrackets</c>, Readers/Markdown.hs:217-243 in
    /// jgm/pandoc) skips a math span whole, so Pandoc renders
    /// <c>See [the $5 plan](https://x) or pay 5$ later.</c> as
    /// <c>See [the </c> + math <c>5 plan](https://x) or pay 5</c> +
    /// <c> later.</c>. Here a link label bounds the math inside it, and
    /// math that opens before the <c>[</c> still takes the bracket.</para>
    /// <para>A <c>[</c> or <c>]</c> with no partner, a backtick run with no
    /// closing run and a link or colour tail that never closes are literal,
    /// as in CommonMark and Pandoc. So is the <c>!</c> of an image opener
    /// that no <c>](url)</c> closes; its <c>[</c> is then a plain bracket.</para>
    /// <para>A bare <c>http://</c>, <c>https://</c> or <c>www.</c> address
    /// (GFM extended autolink, see <c>FindAddress</c> in
    /// <c>MarkUnpaired</c>) outside a link or image label is handed to the lexer as
    /// one text run: every <c>* [ ] $ \</c> and <c>!</c> in it is a stand-in
    /// and <see cref="AddressBegin"/> and <see cref="AddressEnd"/> surround it,
    /// so <c>LiteralSpan</c> makes it an autolink. Its host is checked before
    /// the rest is read, and the rest in one scan, so the pass stays linear.</para>
    /// <para>One departure from Pandoc: a closer inside a code span that
    /// opens after the opener does not count, so the <c>$</c> in
    /// <c>$5 to run `echo $PATH`</c> stays with the code span (code spans
    /// bind tighter, as in CommonMark).</para></summary>
    private static string MarkUnpaired(string s)
    {
        char[]? marked = null;
        int steps = 0;   // characters visited by Walk and ScanLabels, published once at the end

        List<int>? textDollars = null;
        List<(int Start, int End)>? addresses = null;   // bare addresses found, in order
        void Mark(int at, char standIn) => (marked ??= s.ToCharArray())[at] = standIn;

        // Walks the text the way the root lexer would, a region at a time.
        // A region is the whole text, or a label up to its `]` (the bound),
        // which nothing opened inside the label may cross: a math span, a
        // code span or a tail that would end past it does not pair here.
        // Math can take a `[` LabelEnd counted, so a label walk can read
        // text LabelEnd skipped as a URL, and a construct there that ran
        // past the bound would leave the walk out of step with the lexer.
        void Walk()
        {
            // The regions a label interrupted, innermost last, each with the
            // index to resume at, after the label's tail. They wait on the
            // heap rather than the call stack, so labels nested ten thousand
            // deep take no stack frames.
            Stack<(int Resume, int Bound, List<(int At, bool Image)>? Open, bool InLink)>? outer = null;
            // Each `[` in this region that opens no label (a plain bracket,
            // or one with no partner), innermost last; a `]` closes the last.
            List<(int At, bool Image)>? open = null;
            int i = 0, bound = s.Length;
            bool inLink = false;   // in a link or image label, where an address is text
            while (true)
            {
                steps++;
                if (i >= bound)
                {
                    // A `[` that nothing closed is text. No pairing above
                    // depended on it, since nothing ever paired with it.
                    if (open is not null)
                        foreach (var (at, _) in open) Mark(at, UnpairedBracket);
                    if (outer is not { Count: > 0 }) return;
                    (i, bound, open, inLink) = outer.Pop();
                    continue;
                }
                switch (s[i])
                {
                    case '$' when At(s, i + 1) == '$':
                    {
                        int end = DisplayDollarEnd(s, i, bound, textDollars ??= new());
                        if (end > 0) { MarkTextDollars(textDollars); i = end; break; }
                        Mark(i, UnpairedDollar);
                        Mark(i + 1, UnpairedDollar);
                        i += 2;
                        break;
                    }
                    case '$':
                    {
                        int end = InlineDollarEnd(s, i, bound, textDollars ??= new());
                        if (end > 0) { MarkTextDollars(textDollars); i = end; break; }
                        Mark(i, UnpairedDollar);
                        i++;
                        break;
                    }
                    case '\\' when s.AsSpan(i).StartsWith(@"\boxed{"):
                    {
                        int end = BoxedEnd(s, i + 7, bound);
                        if (end > 0) { i = end; break; }
                        Mark(i, UnpairedBackslash);   // `boxed{` after it is plain text
                        i++;
                        break;
                    }
                    case '\\' when At(s, i + 1) is '(' or '[':
                    {
                        char opener = s[i + 1];
                        int end = LatexEnd(s, i + 2, opener == '(' ? ')' : ']', bound);
                        if (end > 0) { i = end; break; }
                        Mark(i, UnpairedBackslash);
                        if (opener == '[') Mark(i + 1, UnpairedBracket);   // a bare `[` would open a bracket span
                        i += 2;
                        break;
                    }
                    case '\\' when i + 1 >= bound:
                        // A backslash at the very end matches no root lexer
                        // rule (an escape and a hard break both need the
                        // character after it), so it is text. So is one just
                        // before a label's `]`, which it would escape.
                        Mark(i, UnpairedBackslash);
                        i++;
                        break;
                    case '\\':
                        // Any other `\X` is one token (escape, command or hard
                        // break), so X opens nothing: `\$` is a literal dollar.
                        if (IsLoneCarriageReturn(s, i + 1)) Mark(i + 1, '\n');
                        i += 2;
                        break;
                    case '\r' when IsLoneCarriageReturn(s, i):
                        // A carriage return with no line feed matches no root
                        // lexer rule. It is a line ending, as in CommonMark,
                        // so the lexer gets one.
                        Mark(i, '\n');
                        i++;
                        break;
                    case '`':
                    {
                        // A code span is opaque. A fence that never closes
                        // (here: before the bound) is text, and so is the
                        // rest of its run.
                        int end = CodeSpanEnd(s, i);
                        if (end > 0 && end <= bound) { i = end; break; }
                        int fence = FenceLength(s, i);
                        for (int k = i; k < i + fence; k++) Mark(k, UnpairedBacktick);
                        i += fence;
                        break;
                    }
                    case '[':
                    case '!' when At(s, i + 1) == '[':
                    {
                        bool image = s[i] == '!';
                        int label = i + (image ? 2 : 1);
                        int close = LabelEnd(label);
                        char tail = close > 0 && close < bound ? At(s, close + 1) : '\0';
                        if (image && tail == '{')
                        {
                            // No image takes a colour: this is a `!` and
                            // then a colour label.
                            Mark(i, UnpairedBang);
                            i++;
                            break;
                        }
                        int tailEnd = tail is '(' or '{' ? TailEnd(close, bound) : -1;
                        if (tailEnd > 0)
                        {
                            // The label is a region of its own; this one
                            // resumes after its tail.
                            (outer ??= new()).Push((tailEnd, bound, open, inLink));
                            open = null;
                            i = label;
                            bound = close;
                            inLink |= tail == '(';
                        }
                        else
                        {
                            // Not a label, so it bounds nothing; a math
                            // span may still close past its `]`.
                            (open ??= new()).Add((label - 1, image));
                            i = label;
                        }
                        break;
                    }
                    case ']':
                    {
                        bool hasTail = At(s, i + 1) is '(' or '{';
                        int tailEnd = hasTail ? TailEnd(i, bound) : -1;
                        if (open is not { Count: > 0 } || (hasTail && tailEnd < 0))
                        {
                            // No `[` for this bracket (or a math span took
                            // it), or a tail that never closes: text, and so
                            // is what follows it.
                            Mark(i, UnpairedCloseBracket);
                            i++;
                            break;
                        }
                        var (at, image) = open[^1];
                        open.RemoveAt(open.Count - 1);
                        // A link or image label holds no autolink, so an
                        // address found inside this bracket before its tail
                        // was seen is text again: stand-ins, no marks.
                        if (hasTail && s[i + 1] == '(')
                            while (addresses is { Count: > 0 } && addresses[^1].Start > at)
                            {
                                var (aStart, aEnd) = addresses[^1];
                                addresses.RemoveAt(addresses.Count - 1);
                                for (int k = aStart; k < aEnd; k++)
                                    if (StandIn(s[k]) is var sub && sub != s[k]) Mark(k, sub);
                            }
                        // An image needs `](url)`. Closed any other way, its
                        // `!` is text and its `[` a plain bracket, which
                        // pairs with this `]` just the same.
                        if (image && !(hasTail && s[i + 1] == '(')) Mark(at - 1, UnpairedBang);
                        i = hasTail ? tailEnd : i + 1;
                        break;
                    }
                    case 'h' or 'H' or 'w' or 'W' when !inLink && FindAddress(i, bound) is var end && end > 0:
                        (addresses ??= new()).Add((i, end));
                        i = end;
                        break;
                    default:
                        i++;
                        break;
                }
            }
        }

        // End (exclusive) of the bare address starting at `at`, or 0 when
        // none does. The host is checked before the rest is read, so many
        // failing candidates in one long token cost a host each. The
        // character before a candidate may not be a letter or a digit, but it
        // may be `_`, which is also a host character: so several `www.` can
        // start inside one host run (`www._www._`). The run is read once, and
        // every later candidate in it is answered from what that read kept
        // (its end and where its last dots, empty segment and `_` are).
        int runFrom = -1, runBound = -1, runEnd = 0, runHostEnd = 0, runLastDot = -1, runPrevDot = -1, runEmptyDot = -1, runUnderscore = -1;

        int FindAddress(int at, int bound)
        {
            if (at > 0 && s[at - 1] is var before
                && (char.IsLetterOrDigit(before) || before is '/' or '.' or '-' or '#' or '@' or '%' or '=' or '&' or '<'))
                return 0;
            int hostStart, minSegments;
            if (StartsWithIgnoreCase(s, at, bound, "https://")) { hostStart = at + 8; minSegments = 1; }
            else if (StartsWithIgnoreCase(s, at, bound, "http://")) { hostStart = at + 7; minSegments = 1; }
            else if (StartsWithIgnoreCase(s, at, bound, "www.")) { hostStart = at; minSegments = 2; }
            else return 0;

            // Segments of letters, digits, - and _ separated by periods.
            if (!(runFrom >= 0 && runBound == bound && hostStart >= runFrom && hostStart < runEnd))
            {
                int run = hostStart;
                while (run < bound && (char.IsAsciiLetterOrDigit(s[run]) || s[run] is '-' or '_' or '.')) run++;
                steps += run - at;
                runFrom = hostStart; runBound = bound; runEnd = run;
                int he = run;
                while (he > hostStart && s[he - 1] == '.') he--;   // a trailing period is not the host's
                runHostEnd = he;
                runLastDot = runPrevDot = runEmptyDot = runUnderscore = -1;
                for (int k = hostStart; k < he; k++)
                {
                    if (s[k] == '_') runUnderscore = k;
                    else if (s[k] == '.')
                    {
                        if (k > hostStart && s[k - 1] == '.') runEmptyDot = k;
                        runPrevDot = runLastDot;
                        runLastDot = k;
                    }
                }
            }
            int j = runEnd, hostEnd = runHostEnd;
            if (hostEnd <= hostStart) return 0;
            if (s[hostStart] == '.' || runEmptyDot > hostStart) return 0;   // empty segment
            int segments = runLastDot >= hostStart ? 2 : 1;
            if (segments < minSegments) return 0;
            // No _ in the last two segments.
            int twoBack = segments >= 2 ? (runPrevDot >= hostStart ? runPrevDot + 1 : hostStart) : hostStart;
            if (runUnderscore >= twoBack) return 0;

            // The rest, in one scan.
            int end = j, brackets = 0, opens = 0, closes = 0;   // the host holds no bracket or parenthesis
            while (end < bound)
            {
                char c = s[end];
                if (char.IsWhiteSpace(c) || c is '<' or '>' or '`') break;
                if (c == '[') brackets++;
                else if (c == ']') { if (brackets == 0) break; brackets--; }
                else if (c == '(') opens++;
                else if (c == ')') closes++;
                end++;
            }
            steps += end - j;

            // Trim the end, repeatedly.
            while (end > hostStart)
            {
                char c = s[end - 1];
                if (c == ';')
                {
                    // An entity such as &amp; goes whole.
                    int k = end - 2;
                    while (k > hostStart && char.IsAsciiLetterOrDigit(s[k])) k--;
                    steps += end - 2 - k;
                    if (k < end - 2 && s[k] == '&') { end = k; continue; }
                    end--;
                }
                else if (c is '.' or ',' or ':' or '!' or '?' or '*' or '_' or '~' or '\'' or '"' or '\\') end--;
                else if (c == ')' && closes > opens) { end--; closes--; }
                else break;
            }
            return end > hostStart ? end : 0;
        }

        static char StandIn(char c) => c switch
        {
            '*' => AddressStar,
            '[' => UnpairedBracket,
            ']' => UnpairedCloseBracket,
            '$' => UnpairedDollar,
            '\\' => UnpairedBackslash,
            '!' => UnpairedBang,
            _ => c,
        };

        // The list is passed in, rather than read from the local, so no null-forgiving `!` is needed.
        void MarkTextDollars(List<int> dollars)
        {
            foreach (int at in dollars) Mark(at, UnpairedDollar);
        }

        // Index of the `]` that closes the bracket whose label starts at
        // `from`, or -1 when none does. Brackets nest. A code span, a `\X`
        // pair, and a link's URL or a colour's value hide the brackets they
        // hold, as they do from the lexer; a `]` whose tail never closes is
        // text, as Walk makes it. Math does not: the label is found before
        // the math in it is paired, so a `$` in the label cannot carry its
        // bracket away. One scan records the `]` of every `[` it passes,
        // which a scan from that `[` would find the same way, so each part
        // of the text is scanned once however many `[` it holds.
        int[]? labelEnds = null;   // by label start: 0 not known, -1 none, else the `]` + 1

        int LabelEnd(int from)
        {
            var ends = labelEnds ??= new int[s.Length + 1];
            if (ends[from] == 0) ScanLabels(ends, from);
            return ends[from] - 1 < 0 ? -1 : ends[from] - 1;
        }

        void ScanLabels(int[] ends, int from)
        {
            var starts = new List<int> { from };   // labels still open, innermost last
            for (int k = from; k < s.Length; k++)
            {
                steps++;
                switch (s[k])
                {
                    case '\\':
                        k++;
                        break;
                    case '`':
                    {
                        int end = CodeSpanEnd(s, k);
                        k = (end > 0 ? end : k + FenceLength(s, k)) - 1;
                        break;
                    }
                    case '[':
                    {
                        int known = ends[k + 1];
                        if (known < 0)
                        {
                            // It never closes, so every `]` after it closes
                            // something inside it, and no label open here
                            // closes either.
                            foreach (int start in starts) ends[start] = -1;
                            return;
                        }
                        starts.Add(k + 1);
                        if (known > 0) k = known - 2;   // on to its `]`, scanned already
                        break;
                    }
                    case ']':
                    {
                        int tailEnd = At(s, k + 1) is '(' or '{' ? TailEnd(k, s.Length) : 0;
                        if (tailEnd < 0) break;   // text
                        ends[starts[^1]] = k + 1;
                        starts.RemoveAt(starts.Count - 1);
                        if (starts.Count == 0) return;
                        if (tailEnd > 0) k = tailEnd - 1;
                        break;
                    }
                }
            }
            foreach (int start in starts) ends[start] = -1;
        }

        // End (exclusive) of the link or colour tail whose `]` is at
        // `close`, or -1 when it never closes before `bound`: url_body and
        // color_body run to the next `)` or `}`, found by binary search
        // over where each one is.
        int[]? parens = null, braces = null;

        int TailEnd(int close, int bound)
        {
            int[] closers = s[close + 1] == '('
                ? parens ??= PositionsOf(s, ')')
                : braces ??= PositionsOf(s, '}');
            int at = Array.BinarySearch(closers, close + 2);
            if (at < 0) at = ~at;
            return at < closers.Length && closers[at] < bound ? closers[at] + 1 : -1;
        }

        Walk();
        LastPairingSteps = steps;
        if (addresses is null) return marked is null ? s : new string(marked);

        // Each address gets its stand-ins and its two marks, put in as the string is built.
        var text = marked ?? s.ToCharArray();
        var sb = new System.Text.StringBuilder(text.Length + addresses.Count * 2);
        int from = 0;
        foreach (var (start, end) in addresses)
        {
            sb.Append(text, from, start - from).Append(AddressBegin);
            for (int k = start; k < end; k++)
                sb.Append(StandIn(text[k]));
            sb.Append(AddressEnd);
            from = end;
        }
        return sb.Append(text, from, text.Length - from).ToString();
    }

    /// <summary>
    /// How many characters the pairing pass of this thread's last <see cref="Parse"/> visited, counting
    /// a character once per scan that reached it. A test reads it to hold the pass linear in the text,
    /// a count no machine load can move where a timing could (it failed under a parallel suite).
    /// </summary>
    [ThreadStatic]
    internal static int LastPairingSteps;


    /// <summary>End (exclusive) of the <c>$..$</c> span opening at
    /// <paramref name="i"/> and closing before <paramref name="bound"/>, or
    /// -1. The closer is the next <c>$</c> that is not escaped, the same
    /// one math_dollar's body stops at: that body takes <c>\</c> and the
    /// character after it as one piece. An escaped space before the closer
    /// is such a piece, not a bare space. A <c>\text{..}</c> group is one
    /// piece too (<see cref="TextGroupEnd"/>); the <c>$</c> inside it go
    /// into <paramref name="textDollars"/>.</summary>
    private static int InlineDollarEnd(string s, int i, int bound, List<int> textDollars)
    {
        textDollars.Clear();
        if (i + 1 >= bound || char.IsWhiteSpace(s[i + 1])) return -1;
        bool bareSpaceBefore = false;
        for (int k = i + 1; k < bound; k++)
        {
            switch (s[k])
            {
                case '$':
                    if (bareSpaceBefore || char.IsAsciiDigit(At(s, k + 1))) return -1;
                    return CodeSpanCrosses(s, i + 1, k) ? -1 : k + 1;
                case '\\':
                    if (k + 1 >= bound) return -1;
                    int text = TextGroupEnd(s, k, bound, textDollars);
                    k = text > 0 ? text - 1 : k + 1;
                    bareSpaceBefore = false;
                    break;
                default:
                    bareSpaceBefore = char.IsWhiteSpace(s[k]);
                    break;
            }
        }
        return -1;
    }

    /// <summary>End (exclusive) of the <c>$$..$$</c> span opening at
    /// <paramref name="i"/> and closing before <paramref name="bound"/>, or
    /// -1. The closer is the next unescaped <c>$$</c>: math_dollar2 lexes a
    /// body of one or more pieces (a non-dollar, or <c>\</c> and the
    /// character after it), each of which may carry one <c>$</c> in front,
    /// and then <c>$$</c>. A <c>\text{..}</c> group is one piece, as in
    /// <see cref="InlineDollarEnd"/>.</summary>
    private static int DisplayDollarEnd(string s, int i, int bound, List<int> textDollars)
    {
        textDollars.Clear();
        for (int k = i + 2; k < bound; k++)
        {
            switch (s[k])
            {
                case '$':
                    if (At(s, k + 1) != '$') break;   // a lone `$` is body
                    return k == i + 2 || CodeSpanCrosses(s, i + 2, k) ? -1 : k + 2;
                case '\\':
                    if (k + 1 >= bound) return -1;
                    int text = TextGroupEnd(s, k, bound, textDollars);
                    k = text > 0 ? text - 1 : k + 1;
                    break;
            }
        }
        return -1;
    }

    /// <summary>End (exclusive) of the <c>\text{..}</c> group at
    /// <paramref name="k"/>, or -1 when there is none or its braces do not
    /// balance before <paramref name="bound"/>. Pandoc's math scanner reads
    /// <c>\text</c> and the brace group right after it as one piece of the
    /// body (a <c>\</c> inside takes the next character with it), so a
    /// <c>$</c> in the braces closes nothing. Each such <c>$</c> is added
    /// to <paramref name="dollars"/>, for the caller to hide from the lexer
    /// once the span pairs.</summary>
    private static int TextGroupEnd(string s, int k, int bound, List<int> dollars)
    {
        const string Text = @"\text{";
        if (!s.AsSpan(k, bound - k).StartsWith(Text)) return -1;
        int found = dollars.Count;
        int depth = 1;
        for (int j = k + Text.Length; j < bound; j++)
        {
            switch (s[j])
            {
                case '\\':
                    j++;
                    break;
                case '{':
                    depth++;
                    break;
                case '}':
                    if (--depth == 0) return j + 1;
                    break;
                case '$':
                    dollars.Add(j);
                    break;
            }
        }
        dollars.RemoveRange(found, dollars.Count - found);
        return -1;
    }

    /// <summary>End (exclusive) of a <c>\(..\)</c> or <c>\[..\]</c> body
    /// starting at <paramref name="from"/> and closing before
    /// <paramref name="bound"/>, or -1. math_paren and math_bracket lex
    /// every <c>\X</c> as one fragment and pop on <c>\)</c> / <c>\]</c>; a
    /// <c>\</c> at the very end matches nothing.</summary>
    private static int LatexEnd(string s, int from, char close, int bound)
    {
        for (int k = from; k < bound; k++)
        {
            if (s[k] != '\\') continue;
            if (k + 1 >= bound) return -1;
            if (s[k + 1] == close) return CodeSpanCrosses(s, from, k) ? -1 : k + 2;
            k++;
        }
        return -1;
    }

    /// <summary>End (exclusive) of a <c>\boxed{..}</c> body starting at
    /// <paramref name="from"/> and closing before <paramref name="bound"/>,
    /// or -1. math_boxed nests on <c>{</c> and <c>}</c>, lexes <c>\X</c> as
    /// one fragment, and has no rule for <c>\{</c> or <c>\}</c>.</summary>
    private static int BoxedEnd(string s, int from, int bound)
    {
        int depth = 1;
        for (int k = from; k < bound; k++)
        {
            switch (s[k])
            {
                case '{':
                    depth++;
                    break;
                case '}':
                    if (--depth == 0) return CodeSpanCrosses(s, from, k) ? -1 : k + 1;
                    break;
                case '\\':
                    if (k + 1 >= bound || s[k + 1] is '{' or '}') return -1;
                    k++;
                    break;
            }
        }
        return -1;
    }

    /// <summary>End (exclusive) of the code span whose fence starts at
    /// <paramref name="i"/>, or -1 when it never closes. A <c>``</c>
    /// fence closes at the next <c>``</c> (a single backtick inside lexes
    /// with the character after it); a <c>`</c> fence at the next
    /// <c>`</c>.</summary>
    private static int CodeSpanEnd(string s, int i)
    {
        if (FenceLength(s, i) == 1)
        {
            int close = s.IndexOf('`', i + 1);
            return close < 0 ? -1 : close + 1;
        }
        for (int k = i + 2; k < s.Length; k++)
        {
            if (s[k] != '`') continue;
            if (At(s, k + 1) == '`') return k + 2;
            k++;
        }
        return -1;
    }

    private static int FenceLength(string s, int i) => At(s, i + 1) == '`' ? 2 : 1;

    /// <summary>Whether a code span opening in
    /// [<paramref name="from"/>, <paramref name="closer"/>) is still open
    /// at <paramref name="closer"/>, which makes that closer code rather
    /// than math.</summary>
    private static bool CodeSpanCrosses(string s, int from, int closer)
    {
        for (int k = from; k < closer; k++)
        {
            if (s[k] == '\\') { k++; continue; }
            if (s[k] != '`') continue;
            int end = CodeSpanEnd(s, k);
            if (end > closer) return true;
            k = end > 0 ? end - 1 : k + FenceLength(s, k) - 1;
        }
        return false;
    }

    private static char At(string s, int i) => i < s.Length ? s[i] : '\0';

    private static int[] PositionsOf(string s, char c)
    {
        var positions = new List<int>();
        for (int k = s.IndexOf(c); k >= 0; k = s.IndexOf(c, k + 1)) positions.Add(k);
        return positions.ToArray();
    }

    private static bool StartsWithIgnoreCase(string s, int at, int bound, string prefix) =>
        at + prefix.Length <= bound && string.Compare(s, at, prefix, 0, prefix.Length, StringComparison.OrdinalIgnoreCase) == 0;

    private static bool IsLoneCarriageReturn(string s, int i) => At(s, i) == '\r' && At(s, i + 1) != '\n';

    /// <summary>Turns <see cref="MarkUnpaired"/>'s stand-ins back into
    /// the delimiter characters they replaced.</summary>
    private static string RestoreUnpaired(string text) =>
        text.AsSpan().IndexOfAnyInRange(UnpairedDollar, AddressEnd) < 0
            ? text
            : text.Replace(UnpairedDollar, '$').Replace(AddressStar, '*')
                .Replace(AddressBegin.ToString(), "").Replace(AddressEnd.ToString(), "").Replace(UnpairedBackslash, '\\')
                .Replace(UnpairedBracket, '[').Replace(UnpairedCloseBracket, ']')
                .Replace(UnpairedBacktick, '`').Replace(UnpairedBang, '!');

    /// <summary>Post-pass over the raw span list: flatten <see cref="MdGroup"/>
    /// wrappers (transient containers produced by plain-bracket spans)
    /// into the parent sequence, then pair <see cref="MdStarMarker"/>
    /// tokens into <see cref="MdEmphasis"/>. Run on every inline-content
    /// region — top-level spans plus the inner content of link / color
    /// containers. <see cref="MdEmphasis"/> nodes built inside this pass
    /// already have processed content, so they don't get re-walked.</summary>
    private static IReadOnlyList<MdInline> Process(IReadOnlyList<MdInline> spans) =>
        MergeAdjacentLiterals(PairEmphasis(Flatten(spans)));

    /// <summary>Coalesce adjacent <see cref="MdLiteral"/> spans into one,
    /// recursively inside containers. The lexer emits separate text
    /// tokens for non-space runs vs space runs (so the hard-break
    /// rule's leading `  +` can win on longest match), which leaves
    /// consumers with fragmented literals like [text("Hello"),
    /// text(" "), text("world")] for plain prose. This pass stitches
    /// them back together so downstream consumers see the natural
    /// single literal. Recurses into <see cref="MdEmphasis.Content"/>
    /// because nested emphasis is the most common place adjacent
    /// literals stay split.</summary>
    private static IReadOnlyList<MdInline> MergeAdjacentLiterals(IReadOnlyList<MdInline> spans)
    {
        // First pass: recurse into containers. Always do this because
        // even when the top-level has no adjacent literals, inner
        // contents might.
        var recursed = new List<MdInline>(spans.Count);
        bool changed = false;
        foreach (var s in spans)
        {
            if (s is MdEmphasis em)
            {
                var inner = MergeAdjacentLiterals(em.Content);
                if (!ReferenceEquals(inner, em.Content)) { changed = true; recursed.Add(new MdEmphasis(em.Level, inner)); }
                else recursed.Add(em);
            }
            else
            {
                recursed.Add(s);
            }
        }
        var src = changed ? (IReadOnlyList<MdInline>)recursed : spans;

        bool hasAdjacent = false;
        for (int i = 0; i + 1 < src.Count && !hasAdjacent; i++)
            hasAdjacent = src[i] is MdLiteral && src[i + 1] is MdLiteral;
        if (!hasAdjacent) return src;

        // Each run of literals is joined once: concatenating them pairwise
        // copied the growing text again for every literal in the run.
        var result = new List<MdInline>(src.Count);
        for (int i = 0; i < src.Count;)
        {
            int run = i + 1;
            while (src[i] is MdLiteral && run < src.Count && src[run] is MdLiteral) run++;
            if (run == i + 1) { result.Add(src[i++]); continue; }
            var text = new StringBuilder();
            for (; i < run; i++) text.Append(((MdLiteral)src[i]).Text);
            result.Add(new MdLiteral(text.ToString()));
        }
        return result;
    }

    private static IReadOnlyList<MdInline> Flatten(IReadOnlyList<MdInline> spans)
    {
        bool anyGroup = false;
        for (int i = 0; i < spans.Count && !anyGroup; i++)
            anyGroup = spans[i] is MdGroup;
        if (!anyGroup) return spans;

        var result = new List<MdInline>(spans.Count);
        foreach (var s in spans)
        {
            if (s is MdGroup g) result.AddRange(Flatten(g.Children));
            else result.Add(s);
        }
        return result;
    }

    /// <summary>
    /// Post-pass over the flat span list: pairs <see cref="MdStarMarker"/>
    /// tokens into <see cref="MdEmphasis"/> nodes via a delimiter stack
    /// (the same approach Markdig uses). Unmatched markers are rewritten
    /// back to literal text so the rendered output shows the original
    /// `*` or `**` — matching CommonMark's behaviour for unbalanced
    /// delimiters (a stray `*` in <c>2 * 3 = 6</c> stays literal).
    ///
    /// <para><b>Pairing rule:</b> scan left to right. On each marker,
    /// search backwards in the open-marker stack for a same-level match.
    /// If found, collapse the range between them into an
    /// <see cref="MdEmphasis"/>; otherwise push the marker as an
    /// open candidate. CommonMark's flanking rules (which `*` left/right
    /// flanks based on surrounding whitespace + punctuation) are not yet
    /// applied — for typical LLM output the simpler "match nearest
    /// same-level opener" is close enough.</para>
    /// </summary>
    private static IReadOnlyList<MdInline> PairEmphasis(IReadOnlyList<MdInline> flat)
    {
        // Fast path: nothing to pair.
        var anyMarker = false;
        for (int i = 0; i < flat.Count && !anyMarker; i++)
            anyMarker = flat[i] is MdStarMarker;
        if (!anyMarker) return flat;

        // Output buffer + stack of (index-in-output, level) for open markers.
        var output = new List<MdInline>(flat.Count);
        var openStack = new List<(int Index, int Level)>();

        foreach (var span in flat)
        {
            if (span is not MdStarMarker marker)
            {
                output.Add(span);
                continue;
            }

            // Look for matching opener: same level, nearest first.
            int matchIdx = -1;
            for (int j = openStack.Count - 1; j >= 0; j--)
            {
                if (openStack[j].Level == marker.Level) { matchIdx = j; break; }
            }

            if (matchIdx < 0)
            {
                // No matching opener — record as potential opener.
                openStack.Add((output.Count, marker.Level));
                output.Add(marker);
                continue;
            }

            // Collapse: drop any intervening unpaired openers (they didn't
            // find a match) and wrap the content between opener and this
            // marker in an MdEmphasis. Those openers are text, and are made
            // text here: the rewrite below sees the top level only, so one
            // left in the content reached the public AST as a marker.
            int openerOutputIdx = openStack[matchIdx].Index;
            openStack.RemoveRange(matchIdx, openStack.Count - matchIdx);
            var content = new List<MdInline>(output.Count - openerOutputIdx - 1);
            for (int k = openerOutputIdx + 1; k < output.Count; k++)
                content.Add(output[k] is MdStarMarker unpaired ? MarkerText(unpaired) : output[k]);
            output.RemoveRange(openerOutputIdx, output.Count - openerOutputIdx);
            output.Add(new MdEmphasis(marker.Level, content));
        }

        // Rewrite any markers that survived (unpaired delimiters) back
        // to literal text so the renderer shows the original characters.
        for (int i = 0; i < output.Count; i++)
        {
            if (output[i] is MdStarMarker m)
                output[i] = MarkerText(m);
        }

        return output;
    }

    /// <summary>An unpaired marker as the text it was written as.</summary>
    private static MdLiteral MarkerText(MdStarMarker marker) =>
        new(marker.Level switch { 3 => "***", 2 => "**", _ => "*" });

    // ── Span-list assembly (epsilon-base + cons recursion) ────────────

    public object Visit(MarkdownInline.SpansEmpty node) => new SpansBuilder();

    public object Visit(MarkdownInline.SpansCons node) =>
        ((SpansBuilder)node.Arg1.Content).Prepend((MdInline)node.Arg0.Content);

    /// <summary>A <c>Spans</c> being reduced. The rule is right-recursive,
    /// so its spans arrive last first, and prepending each one to a copy
    /// of the rest made a paragraph's assembly quadratic in its spans. They
    /// are gathered back to front instead and put in order once.</summary>
    private sealed class SpansBuilder
    {
        private readonly List<MdInline> _backToFront = new();

        public SpansBuilder Prepend(MdInline span)
        {
            _backToFront.Add(span);
            return this;
        }

        public IReadOnlyList<MdInline> ToList()
        {
            var spans = new List<MdInline>(_backToFront);
            spans.Reverse();
            return spans;
        }
    }

    private static IReadOnlyList<MdInline> SpansOf(object content) => ((SpansBuilder)content).ToList();

    // ── Plain text ────────────────────────────────────────────────────

    public object Visit(MarkdownInline.LiteralSpan node)
    {
        var raw = (string)node.Arg0.Content;
        // `\name` LaTeX commands in prose surface to the inline grammar
        // as `text` tokens via the `\\[a-zA-Z]+` rule. The Markdig path
        // ran SubstituteLooseLatex to convert known commands to Unicode
        // (\div → ÷, \alpha → α, etc.) before parsing. Replicate that
        // here at the literal-emission site so the LALR path produces
        // the same output for prose-embedded LaTeX commands.
        if (raw.Length >= 2 && raw[0] == '\\' && IsAsciiLetter(raw[1]))
        {
            var name = raw.Substring(1);
            if (s_looseLatexCommands.TryGetValue(name, out var glyph))
                return new MdLiteral(glyph);
        }
        // Text runs and dollar bodies are the only tokens a stand-in can land in.
        if (raw.Contains(AddressBegin)) return SplitAddresses(raw);
        return new MdLiteral(RestoreUnpaired(raw));
    }

    /// <summary>Cuts the bare addresses <c>MarkUnpaired</c> marked out of a text run: the
    /// literals around them and an <see cref="MdLink"/> with <c>IsAutolink</c> for each.</summary>
    private static MdGroup SplitAddresses(string raw)
    {
        var parts = new List<MdInline>();
        int from = 0;
        while (true)
        {
            int begin = raw.IndexOf(AddressBegin, from);
            if (begin < 0) break;
            int end = raw.IndexOf(AddressEnd, begin + 1);
            if (end < 0) break;
            if (begin > from) parts.Add(new MdLiteral(RestoreUnpaired(raw.Substring(from, begin - from))));
            string address = RestoreUnpaired(raw.Substring(begin + 1, end - begin - 1));
            string url = address.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? "http://" + address : address;
            parts.Add(new MdLink(new MdInline[] { new MdLiteral(address) }, url) { IsAutolink = true });
            from = end + 1;
        }
        if (from < raw.Length) parts.Add(new MdLiteral(RestoreUnpaired(raw.Substring(from))));
        return new MdGroup(parts);
    }

    private static bool IsAsciiLetter(char c) => (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z');

    /// <summary>Mirror of <c>MarkdownRenderer.LooseLatexCommands</c> for
    /// prose-embedded LaTeX commands (commands the model emits without
    /// math-delimiter wrappers, like <c>v \ll c</c> or <c>131 \div 2</c>).
    /// The Markdig path applies these via a regex pre-pass; the LALR
    /// path applies them per-literal at visit time.</summary>
    private static readonly Dictionary<string, string> s_looseLatexCommands = new(StringComparer.Ordinal)
    {
        ["div"] = "÷",
        ["times"] = "×",
        ["cdot"] = "·",
        ["approx"] = "≈",
        ["equiv"] = "≡",
        ["to"] = "→",
        ["rightarrow"] = "→",
        ["leftarrow"] = "←",
        ["infty"] = "∞",
        ["partial"] = "∂",
        ["nabla"] = "∇",
        ["alpha"] = "α", ["beta"] = "β", ["gamma"] = "γ", ["delta"] = "δ",
        ["epsilon"] = "ε", ["theta"] = "θ", ["lambda"] = "λ", ["mu"] = "μ",
        ["pi"] = "π", ["sigma"] = "σ", ["phi"] = "φ", ["omega"] = "ω",
        ["Gamma"] = "Γ", ["Delta"] = "Δ", ["Sigma"] = "Σ", ["Omega"] = "Ω",
        ["quad"] = "  ", ["qquad"] = "    ",
        ["dots"] = "…", ["ldots"] = "…", ["cdots"] = "⋯", ["vdots"] = "⋮", ["ddots"] = "⋱",
        ["ll"] = "≪", ["gg"] = "≫",
    };

    // ── Inline code (single-backtick fences) ─────────────────────────

    public object Visit(MarkdownInline.CodeSpan node) =>
        new MdCodeInline((string)node.Arg1.Content);

    public object Visit(MarkdownInline.CodeSpan2 node) =>
        new MdCodeInline((string)node.Arg1.Content);

    public object Visit(MarkdownInline.CodeBody2Empty node) => string.Empty;

    public object Visit(MarkdownInline.CodeBody2Cons node)
    {
        var head = (string)node.Arg0.Content;
        var tail = (string)node.Arg1.Content;
        return head + tail;
    }

    // ── Backslash escape (\* → *, \_ → _, \\ → \, …) ─────────────────

    public object Visit(MarkdownInline.EscapeSpan node)
    {
        // Lexer matched `\X` as the two-char escape token where X is a
        // non-letter. Most of these are CommonMark escapes — `\X` → X
        // literal — but four LaTeX thin-space macros (`\,` `\;` `\:`
        // `\!`) need special handling: the math-benchmark LaTeX renders
        // them as visible (or invisible) horizontal space, so render
        // them as whitespace rather than literal punctuation.
        var raw = (string)node.Arg0.Content;
        if (raw.Length >= 2)
        {
            switch (raw[1])
            {
                case ',':
                case ';':
                case ':':
                    return new MdLiteral(" ");
                case '!':
                    return new MdLiteral(string.Empty);
            }
            return new MdLiteral(raw.Substring(1));
        }
        return new MdLiteral(raw);
    }

    // ── Emphasis markers (paired by the post-pass) ───────────────────

    public object Visit(MarkdownInline.StarMarkerSpan node) => new MdStarMarker(Level: 1);
    public object Visit(MarkdownInline.Star2MarkerSpan node) => new MdStarMarker(Level: 2);
    public object Visit(MarkdownInline.Star3MarkerSpan node) => new MdStarMarker(Level: 3);

    // ── Line breaks (soft / hard per CommonMark) ─────────────────────

    public object Visit(MarkdownInline.SoftBreakSpan node) => new MdLineBreak(Hard: false);
    public object Visit(MarkdownInline.HardBreakSpan node) => new MdLineBreak(Hard: true);

    // ── Bracket constructs: link, color, plain ───────────────────────
    //
    // The grammar disambiguates via the `](` / `]{` compound tokens —
    // the lexer emits link_tail_open or color_tail_open only when the
    // matching follower is present, so a plain `[text]` (with no tail)
    // tokenises as lbracket + Spans + rbracket and reduces here
    // unchanged. Link and color bodies are captured by dedicated
    // lexer states (url_body / color_body) that pop on the close
    // delimiter; the visitor just receives the raw body string.

    public object Visit(MarkdownInline.PlainBracketSpan node)
    {
        // `[text]` with no link/color tail — surface as literal text
        // including the brackets. Inline content inside the brackets
        // is preserved so e.g. `[**bold**]` still emphasises.
        var inner = SpansOf(node.Arg1.Content);
        var list = new List<MdInline>(inner.Count + 2)
        {
            new MdLiteral("["),
        };
        list.AddRange(inner);
        list.Add(new MdLiteral("]"));
        // Returning a list here would conflict with Span's expected
        // single-inline shape — wrap in a synthetic single MdLink-like
        // container? No: just return the inline list via a marker that
        // gets flattened in SpansCons. Simpler: emit as a literal that
        // re-stringifies the inner. For nested emphasis to survive,
        // emit a Group container instead.
        return new MdGroup(list);
    }

    public object Visit(MarkdownInline.LinkSpan node)
    {
        var text = Process(SpansOf(node.Arg1.Content));
        var url = (string)node.Arg3.Content;
        return new MdLink(text, url);
    }

    // Same arg shape as LinkSpan (Arg0=image_open, Arg1=Spans alt-text,
    // Arg2=link_tail_open `](`, Arg3=urlbody, Arg4=rparen) — the image
    // production reuses the link tail tokens, differing only in the opener.
    public object Visit(MarkdownInline.ImageSpan node)
    {
        var alt = Process(SpansOf(node.Arg1.Content));
        var url = (string)node.Arg3.Content;
        return new MdImage(alt, url);
    }

    public object Visit(MarkdownInline.ColorSpan node)
    {
        var text = Process(SpansOf(node.Arg1.Content));
        var color = (string)node.Arg3.Content;
        return new MdColor(text, color);
    }

    // An empty tail: `[a]()` is a link with an empty URL (CommonMark's
    // reading), `![a]()` an image with an empty source, and `[a]{}` names
    // no colour, so it is its label, which is how an unknown colour shows
    // too. The label is processed here, on its own, before it joins the
    // spans around it.

    public object Visit(MarkdownInline.LinkSpanEmpty node) =>
        new MdLink(Process(SpansOf(node.Arg1.Content)), string.Empty);

    public object Visit(MarkdownInline.ImageSpanEmpty node) =>
        new MdImage(Process(SpansOf(node.Arg1.Content)), string.Empty);

    // `[]{}` has no label to show either, so it stays its own text rather
    // than flattening to nothing.
    public object Visit(MarkdownInline.ColorSpanEmpty node)
    {
        var label = Process(SpansOf(node.Arg1.Content));
        return label.Count == 0 ? new MdLiteral("[]{}") : new MdGroup(label);
    }

    // ── Math: dollar forms ($..$, $$..$$) ─────────────────────────────
    //
    // A dollar body can hold stand-ins: the `$` inside a `\text{..}`
    // group, which MarkUnpaired hides from the closer.

    public object Visit(MarkdownInline.MathSpan node) =>
        BuildMath(RestoreUnpaired((string)node.Arg1.Content));

    public object Visit(MarkdownInline.MathDisplaySpan node) =>
        BuildMath(RestoreUnpaired((string)node.Arg1.Content), isDisplay: true);

    // ── Math: LaTeX-backslash forms (\(..\), \[..\]) ──────────────────

    public object Visit(MarkdownInline.MathParenSpan node) =>
        BuildMath((string)node.Arg1.Content);

    public object Visit(MarkdownInline.MathBracketSpan node) =>
        BuildMath((string)node.Arg1.Content, isDisplay: true);

    // ── Math: \boxed{..} with balanced braces ─────────────────────────
    //
    // Body is captured as a balanced-brace structure (BoxedBody). The
    // sub-parser invocation wraps the body in `\boxed{X}` again so the
    // existing math pipeline's \boxed handler (frame in Unicode mode,
    // strip in box mode) sees the macro it expects.

    public object Visit(MarkdownInline.MathBoxedSpan node)
    {
        // Source = the body alone (consistent with the other math forms,
        // where the wrapper delimiters are not part of `Source`). The
        // math grammar's lexer has no `\boxed` rule, so feeding the
        // wrapped `\boxed{X}` directly would tokenise as cmd(\boxed) +
        // group({X}), parse as juxtaposition, and render `\boxedX` with
        // both halves visible. Instead we recursively parse the body
        // alone and wrap the result in brackets — same convention the
        // Markdig path's ExpandLatexMacros uses for `\boxed{}`.
        var body = (string)node.Arg1.Content;
        return new MdMathInline(
            Source: body,
            Unicode: "[" + ParseMathUnicode(body) + "]",
            Builder: null);
    }

    // ── LatexBody assembly: concat frags ──────────────────────────────

    public object Visit(MarkdownInline.LatexBodyEmpty node) => string.Empty;

    public object Visit(MarkdownInline.LatexBodyCons node)
    {
        var head = (string)node.Arg0.Content;
        var tail = (string)node.Arg1.Content;
        return head + tail;
    }

    // ── BoxedBody assembly: items can be frags or { nested } groups ──

    public object Visit(MarkdownInline.BoxedBodyEmpty node) => string.Empty;

    public object Visit(MarkdownInline.BoxedBodyCons node)
    {
        var head = (string)node.Arg0.Content;
        var tail = (string)node.Arg1.Content;
        return head + tail;
    }

    public object Visit(MarkdownInline.BoxedItemFrag node) =>
        (string)node.Arg0.Content;

    public object Visit(MarkdownInline.BoxedItemGroup node)
    {
        // Preserve the literal `{ inner }` so the LaTeX sub-parser sees
        // it as the grouping construct it is.
        var inner = (string)node.Arg1.Content;
        return "{" + inner + "}";
    }

    // ── LaTeX sub-parser invocation ───────────────────────────────────

    private static MdMathInline BuildMath(string body, bool isDisplay = false) =>
        new(Source: body,
            Unicode: ParseMathUnicode(body),
            Builder: null)
        { IsDisplay = isDisplay };

    private static readonly LatexUnicodeVisitor s_unicodeVisitor = new();
    private static readonly global::LALR.CC.Parser s_unicodeParser = Latex.BuildParser(s_unicodeVisitor);
    private static readonly Dictionary<string, LexRule[]> s_mathLexerTable = Latex.BuildLexer();

    private static string ParseMathUnicode(string source)
    {
        // Delegate to MarkdownMacros.RenderMathUnicode — it does the full
        // ExpandLatexMacros pre-pass (`\text{}`, `\boxed{}`, `\ce{}`,
        // `\begin{...}\end{...}`, backslash-escape resolution, unsafe-byte
        // placeholder mapping) plus the LaTeX grammar parse + Unicode
        // visitor. Duplicating that here would mean re-implementing the
        // macro-expansion logic in the inline visitor; delegating keeps a
        // single source of truth.
        return MarkdownMacros.RenderMathUnicode(source);
    }

    // ── Parser construction ───────────────────────────────────────────

    private static readonly global::LALR.CC.Parser s_parser =
        MarkdownInline.BuildParser(new MarkdownInlineVisitor());

    private static readonly Dictionary<string, LexRule[]> s_lexerTable =
        MarkdownInline.BuildLexer();
}
