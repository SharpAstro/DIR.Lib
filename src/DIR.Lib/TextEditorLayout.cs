using System;
using System.Collections.Generic;
using System.Globalization;

namespace DIR.Lib;

/// <summary>The width of a run of text in the layout's own units; the only question a wrap asks of a font.</summary>
/// <remarks>
/// A delegate rather than a renderer so the wrap is a pure function of text, width and this. The paint hands it
/// the measure the single-line field uses (the fallback chain's <c>Measure</c>, or <c>MeasureText</c> on the
/// primary), and a test hands it a fixed advance per character.
/// </remarks>
public delegate float TextMeasure(ReadOnlySpan<char> text);

/// <summary>
/// One row of a wrapped text: the characters <c>Text[Start..End)</c>. A hard line ends at its <c>'\n'</c>
/// (<c>End</c> is the break's own index, which the next line starts one past) or at the end of the text; a soft
/// line ends where the width ran out, and the next starts exactly at its <c>End</c>.
/// </summary>
public readonly record struct VisualLine(int Start, int End, bool IsSoftWrapped);

/// <summary>
/// The visual-line geometry of a multi-line text: <see cref="TextEditorState"/>'s text wrapped to a width.
/// Pure -- text, width, line height and a <see cref="TextMeasure"/>, no surface -- so the wrap, the vertical
/// motions and the hit test are testable with a stub measure and no font.
/// </summary>
/// <remarks>
/// <para>
/// <b>Where a line breaks.</b> At a <c>'\n'</c> always; otherwise when the next character would push the line
/// past the width, in this order of preference: after the last run of spaces (a word boundary), after the last
/// separator <c>/ \ . - _ :</c> (so a long path or URL breaks at a segment, not mid-name), and only for a run
/// with neither, at any grapheme boundary. A word that fits a line of its own is moved whole to the next line
/// rather than broken. A cluster is never split.
/// </para>
/// <para>
/// <b>Trailing spaces hang.</b> They stay on the line they follow and do not count against the width, so
/// typing a space at the edge of the box does not wrap by itself, and a line never begins with the spaces that
/// separated it from the one before.
/// </para>
/// <para>
/// <b>A caret at a soft break belongs to the next line.</b> The index where one line ends and the next starts
/// is one position and is drawn at the start of the lower line; the last caret position of a soft line is the
/// boundary before its end (<see cref="LastCaretIndex"/>). At a hard break the caret before the <c>'\n'</c> is
/// the end of its own line.
/// </para>
/// <para>
/// A <see cref="Width"/> that is not positive or not finite turns soft wrapping off: lines break at
/// <c>'\n'</c> only.
/// </para>
/// <para>
/// <b>A large document is laid out only where it is looked at.</b> A layout of a <see cref="TextBuffer"/> past
/// <see cref="EagerLineLimit"/> lines or <see cref="EagerLengthLimit"/> units wraps a logical line the first time a
/// question touches it (the caret's line, the rows a paint draws, a line a motion lands on) and counts every line
/// not yet wrapped as one row; only the lines that wrap to more than one row are kept beside it. Its
/// <see cref="LineCount"/> and <see cref="ContentHeight"/> are then exact for what has been seen and grow as more is,
/// so a document of a million lines scrolls and takes a keystroke without being laid out whole. A layout of a string,
/// and of a small buffer, wraps every line when it is made, so everything it answers is exact. A layout of a buffer
/// is of the version it was made for: after an edit ask <see cref="TextEditorState.VisualLayout"/> for the current one.
/// </para>
/// </remarks>
public sealed class TextEditorLayout
{
    /// <summary>A buffer of at most this many lines (and <see cref="EagerLengthLimit"/> units) is wrapped whole when laid out.</summary>
    public const int EagerLineLimit = 512;

    /// <summary>A buffer of at most this many UTF-16 units (and <see cref="EagerLineLimit"/> lines) is wrapped whole when laid out.</summary>
    public const int EagerLengthLimit = 32 * 1024;

    private static readonly char[] Separators = ['/', '\\', '.', '-', '_', ':'];

    /// <summary>One logical line wrapped: its grapheme boundaries (absolute, first the line's start, last its end) and its rows.</summary>
    private sealed record LineWrap(int[] Bounds, VisualLine[] Rows);

    private readonly TextMeasure _measure;
    private readonly ITextLines _source;
    private readonly bool _wrap;
    private readonly TextBuffer? _buffer;
    private readonly long _bufferVersion;

    private readonly Dictionary<int, LineWrap> _wraps = [];

    // The logical lines that wrap to more than one row, sorted, with the rows each adds and a running total, so the row
    // a logical line starts on is its index plus the rows the taller lines before it add.
    private readonly List<int> _tallLines = [];
    private readonly List<int> _tallExtra = [];
    private readonly List<int> _extraBefore = [0];

    private string? _text;
    private List<VisualLine>? _all;
    private char[] _scratch = new char[256];

    /// <summary>Wraps <paramref name="text"/> to <paramref name="width"/>, one <paramref name="lineHeight"/> per line.</summary>
    public TextEditorLayout(string text, float width, TextMeasure measure, float lineHeight)
        : this(new StringLines(text ?? ""), width, measure, lineHeight, eager: true, null)
    {
        _text = text ?? "";
    }

    /// <summary>
    /// Lays out <paramref name="buffer"/> as it is now, wrapped to <paramref name="width"/>, one
    /// <paramref name="lineHeight"/> per line: whole when it is small, line by line as it is asked about when it is not.
    /// </summary>
    public TextEditorLayout(TextBuffer buffer, float width, TextMeasure measure, float lineHeight)
        : this(new BufferLines(buffer ?? throw new ArgumentNullException(nameof(buffer))), width, measure, lineHeight,
            IsSmall(buffer.LineCount, buffer.Length), buffer)
    {
    }

    private TextEditorLayout(ITextLines source, float width, TextMeasure measure, float lineHeight, bool eager, TextBuffer? buffer)
    {
        _source = source;
        Width = width;
        LineHeight = lineHeight;
        _measure = measure ?? throw new ArgumentNullException(nameof(measure));
        _wrap = width > 0f && float.IsFinite(width);
        _buffer = buffer;
        _bufferVersion = buffer?.Version ?? 0;
        IsComplete = eager;
        if (eager)
        {
            for (var line = 0; line < source.LineCount; line++)
            {
                Wrap(line);
            }
        }
    }

    private static bool IsSmall(int lines, int length) => lines <= EagerLineLimit && length <= EagerLengthLimit;

    /// <summary>The text this layout is of. A layout of a buffer reads it whole on first use: ask by line or range where you can.</summary>
    public string Text => _text ??= GetText(0, _source.Length);

    /// <summary>The width lines wrap to, in the units of the measure.</summary>
    public float Width { get; }

    /// <summary>The height of one visual line.</summary>
    public float LineHeight { get; }

    /// <summary>True when every logical line has been wrapped, so <see cref="LineCount"/> and <see cref="ContentHeight"/> are exact.</summary>
    public bool IsComplete { get; private set; }

    /// <summary>The buffer this is a layout of, or null for a layout of a string.</summary>
    internal TextBuffer? Buffer => _buffer;

    /// <summary>The <see cref="TextBuffer.Version"/> this layout was made for.</summary>
    internal long BufferVersion => _bufferVersion;

    /// <summary>The number of UTF-16 units in the text laid out.</summary>
    public int TextLength => _source.Length;

    /// <summary>
    /// The visual lines in order; there is always at least one, an empty text being one empty line. Wraps every line:
    /// a paint of a large document asks <see cref="LineAt"/> for the rows it draws instead.
    /// </summary>
    public IReadOnlyList<VisualLine> Lines
    {
        get
        {
            if (_all is null)
            {
                Complete();
                var all = new List<VisualLine>(LineCount);
                for (var line = 0; line < _source.LineCount; line++)
                {
                    all.AddRange(_wraps[line].Rows);
                }

                _all = all;
            }

            return _all;
        }
    }

    /// <summary>The number of visual lines: exact once <see cref="IsComplete"/>, otherwise every line not yet wrapped counted as one.</summary>
    public int LineCount => _source.LineCount + _extraBefore[^1];

    /// <summary>The height of every line together (see <see cref="LineCount"/>).</summary>
    public float ContentHeight => LineCount * LineHeight;

    /// <summary>The same wrap, measure and line height over <paramref name="text"/>.</summary>
    public TextEditorLayout WithText(string text) => new(text, Width, _measure, LineHeight);

    /// <summary>The same wrap, measure and line height over <paramref name="buffer"/> as it is now.</summary>
    public TextEditorLayout WithBuffer(TextBuffer buffer) => new(buffer, Width, _measure, LineHeight);

    /// <summary>
    /// This layout's text with <paramref name="run"/> (which holds no line break) drawn in at <paramref name="at"/>: the
    /// input method's preedit, which is not part of the text until it commits.
    /// </summary>
    internal TextEditorLayout Splice(int at, string run)
    {
        var spliced = new SplicedLines(_source, at, run);
        return new TextEditorLayout(spliced, Width, _measure, LineHeight,
            _buffer is null || IsSmall(spliced.LineCount, spliced.Length), _buffer);
    }

    /// <summary>The <paramref name="end"/> - <paramref name="start"/> units of the text from <paramref name="start"/>.</summary>
    public string GetText(int start, int end) => end <= start ? "" : new string(Read(start, end));

    /// <summary>The units <c>[start, end)</c> without a copy of their own: valid until the layout next reads, so measure it at once.</summary>
    internal ReadOnlySpan<char> ReadRange(int start, int end) => Read(start, end);

    // ---- Geometry --------------------------------------------------------------------------------

    /// <summary>The visual line the caret at <paramref name="index"/> is drawn on (a soft break's index is the next line's).</summary>
    public int LineOf(int index)
    {
        index = Math.Clamp(index, 0, _source.Length);
        var logical = _source.LineOf(index);
        var rows = Wrap(logical).Rows;
        var lo = 0;
        var hi = rows.Length - 1;
        while (lo < hi)
        {
            var mid = (lo + hi + 1) / 2;
            if (rows[mid].Start <= index) lo = mid; else hi = mid - 1;
        }

        return RowOfLine(logical) + lo;
    }

    /// <summary>The visual line <paramref name="line"/> (clamped into the layout), wrapping its logical line if it was not yet.</summary>
    public VisualLine LineAt(int line)
    {
        var (logical, row) = Locate(line);
        return _wraps[logical].Rows[row];
    }

    /// <summary>The top of <paramref name="line"/>, in content coordinates (before any scroll).</summary>
    public float YOf(int line) => Math.Clamp(line, 0, LineCount - 1) * LineHeight;

    /// <summary>How far right of its line's start the caret at <paramref name="index"/> is drawn.</summary>
    public float XOf(int index)
    {
        index = Math.Clamp(index, 0, _source.Length);
        var line = LineAt(LineOf(index));
        return _measure(Read(line.Start, index));
    }

    /// <summary>
    /// The last index the caret can have on <paramref name="line"/> and still be drawn there: the line's end for
    /// a hard line, the grapheme boundary before it for a soft one (whose end is the next line's start).
    /// </summary>
    public int LastCaretIndex(int line)
    {
        var (logical, row) = Locate(line);
        var wrap = _wraps[logical];
        var l = wrap.Rows[row];
        return l.IsSoftWrapped ? Math.Max(l.Start, PreviousBoundary(wrap.Bounds, l.End)) : l.End;
    }

    /// <summary>Home on a visual line: the start of the line the caret at <paramref name="index"/> is on.</summary>
    public int Home(int index) => LineAt(LineOf(index)).Start;

    /// <summary>End on a visual line: the last caret position of the line the caret at <paramref name="index"/> is on.</summary>
    public int End(int index) => LastCaretIndex(LineOf(index));

    /// <summary>
    /// The caret index on <paramref name="line"/> nearest <paramref name="x"/> (a clamped line, an x before the
    /// start or past the end landing at the line's first or last caret position).
    /// </summary>
    public int IndexAtX(int line, float x)
    {
        var (logical, row) = Locate(line);
        var bounds = _wraps[logical].Bounds;
        var l = _wraps[logical].Rows[row];
        var last = LastCaretIndex(line);
        if (x <= 0f || last <= l.Start)
        {
            return l.Start;
        }

        // Prefix widths are monotonic in the boundary, which is what lets this search them; the nearer of the two
        // boundaries around x wins, so the right half of a character means "after it".
        var lo = BoundaryAtOrAfter(bounds, l.Start);
        var hi = BoundaryAtOrAfter(bounds, last);
        // The row is read into the scratch array once; nothing below reads again, so every prefix is a slice of it.
        Read(l.Start, l.End);
        float WidthTo(int b) => _measure(_scratch.AsSpan(0, bounds[b] - l.Start));

        var first = lo;
        var limit = hi;
        while (lo < hi)
        {
            var mid = (lo + hi + 1) / 2;
            if (WidthTo(mid) <= x) lo = mid; else hi = mid - 1;
        }

        var pick = lo;
        if (lo < limit && WidthTo(lo + 1) - x < x - WidthTo(lo))
        {
            pick = lo + 1;
        }

        return bounds[Math.Max(first, pick)];
    }

    /// <summary>
    /// The caret index under a point, in content coordinates (the box's top-left, scroll already added): a
    /// point above the first line is on it, a point right of a line's last character is at its end, and one
    /// below the last line is at the text's end.
    /// </summary>
    public int CaretIndexAt(float x, float y)
    {
        if (y < 0f)
        {
            return IndexAtX(0, x);
        }

        var line = (int)(y / LineHeight);
        return line >= LineCount ? _source.Length : IndexAtX(line, x);
    }

    /// <summary>
    /// Where the caret at <paramref name="index"/> lands after <paramref name="lines"/> visual lines down (up
    /// when negative), at <paramref name="preferredX"/>. Past the first line it is the text's start, past the
    /// last its end, as the logical-line motion of <see cref="TextEditorState"/> is.
    /// </summary>
    public int MoveVertically(int index, int lines, float preferredX)
    {
        var target = LineOf(index) + lines;
        if (target < 0)
        {
            return 0;
        }

        return target >= LineCount ? _source.Length : IndexAtX(target, preferredX);
    }

    // ---- Growth and scroll -----------------------------------------------------------------------

    /// <summary>
    /// The lines the box shows: as many as there are, but at least <paramref name="minLines"/> and at most
    /// <paramref name="maxLines"/> (a max below the min is the min). A layout not yet complete wraps from the top only
    /// until it knows there are <paramref name="maxLines"/>, so a bounded box over a large document costs that many lines.
    /// </summary>
    public int VisibleLines(int minLines, int maxLines)
    {
        minLines = Math.Max(1, minLines);
        maxLines = Math.Max(1, maxLines);

        // Every unwrapped line counts as one row and is at least one, so the count only grows as lines are wrapped:
        // once it reaches the max, the max is the answer, however much of the text is still unseen.
        for (var line = 0; !IsComplete && LineCount < maxLines && line < _source.LineCount; line++)
        {
            Wrap(line);
        }

        return Math.Max(minLines, Math.Min(LineCount, maxLines));
    }

    /// <summary>The height of the box: <see cref="VisibleLines"/> lines, so it grows with the text up to the max and then stops.</summary>
    public float ViewportHeight(int minLines, int maxLines) => VisibleLines(minLines, maxLines) * LineHeight;

    /// <summary>The largest scroll offset: how far the content overruns a viewport of <paramref name="viewportHeight"/>.</summary>
    public float MaxScroll(float viewportHeight) => Math.Max(0f, ContentHeight - viewportHeight);

    /// <summary>
    /// <paramref name="offset"/> moved the least that shows the whole of <paramref name="line"/> in a viewport
    /// of <paramref name="viewportHeight"/>, then held inside <c>[0, MaxScroll]</c> so a shrinking text drags the
    /// window back with it.
    /// </summary>
    public float RevealLine(int line, float offset, float viewportHeight)
    {
        var top = YOf(line);
        var bottom = top + LineHeight;
        if (top < offset)
        {
            offset = top;
        }
        else if (bottom > offset + viewportHeight)
        {
            offset = bottom - viewportHeight;
        }

        return Math.Clamp(offset, 0f, MaxScroll(viewportHeight));
    }

    // ---- Rows of logical lines -------------------------------------------------------------------

    /// <summary>The visual row logical line <paramref name="logical"/> starts on.</summary>
    private int RowOfLine(int logical)
    {
        var i = _tallLines.BinarySearch(logical);
        return logical + _extraBefore[i >= 0 ? i : ~i];
    }

    /// <summary>The logical line and the row within it of visual line <paramref name="line"/>, clamped into the layout, wrapping that logical line.</summary>
    private (int Logical, int Row) Locate(int line)
    {
        line = Math.Clamp(line, 0, LineCount - 1);
        var lo = 0;
        var hi = _source.LineCount - 1;
        while (lo < hi)
        {
            var mid = (lo + hi + 1) >>> 1;
            if (RowOfLine(mid) <= line) lo = mid; else hi = mid - 1;
        }

        // Wrapping it changes no row before it, so where it starts is still right.
        var rows = Wrap(lo).Rows;
        return (lo, Math.Clamp(line - RowOfLine(lo), 0, rows.Length - 1));
    }

    private void Complete()
    {
        if (IsComplete)
        {
            return;
        }

        for (var line = 0; line < _source.LineCount; line++)
        {
            Wrap(line);
        }

        IsComplete = true;
    }

    // ---- Wrapping --------------------------------------------------------------------------------

    /// <summary>The units <c>[start, end)</c> of the text, read into a scratch array valid until the next read.</summary>
    private ReadOnlySpan<char> Read(int start, int end)
    {
        var length = Math.Max(0, end - start);
        if (_scratch.Length < length)
        {
            _scratch = new char[Math.Max(length, _scratch.Length * 2)];
        }

        var span = _scratch.AsSpan(0, length);
        if (_text is not null)
        {
            _text.AsSpan(start, length).CopyTo(span);
        }
        else
        {
            CheckFresh();
            _source.CopyTo(start, span);
        }

        return span;
    }

    private void CheckFresh()
    {
        if (_buffer is not null && _buffer.Version != _bufferVersion)
        {
            throw new InvalidOperationException(
                "The buffer changed since this layout was made; TextEditorState.VisualLayout gives the current one.");
        }
    }

    private LineWrap Wrap(int logical)
    {
        if (_wraps.TryGetValue(logical, out var known))
        {
            return known;
        }

        var start = _source.LineStart(logical);
        var end = _source.LineEnd(logical);
        var text = Read(start, end);

        var bounds = new List<int> { start };
        for (var pos = 0; pos < text.Length;)
        {
            pos += Math.Max(1, StringInfo.GetNextTextElementLength(text[pos..]));
            bounds.Add(start + pos);
        }

        var rows = new List<VisualLine>(1);
        WrapSegment(bounds, text, start, rows);
        var wrap = new LineWrap([.. bounds], [.. rows]);
        _wraps[logical] = wrap;
        if (rows.Count > 1)
        {
            AddTall(logical, rows.Count - 1);
        }

        if (_wraps.Count == _source.LineCount)
        {
            IsComplete = true;
        }

        return wrap;
    }

    private void AddTall(int logical, int extra)
    {
        var i = ~_tallLines.BinarySearch(logical);
        _tallLines.Insert(i, logical);
        _tallExtra.Insert(i, extra);
        _extraBefore.Insert(i + 1, 0);
        for (var k = i; k < _tallLines.Count; k++)
        {
            _extraBefore[k + 1] = _extraBefore[k] + _tallExtra[k];
        }
    }

    /// <summary>Wraps one logical line, whose text (from <paramref name="lineStart"/>) is <paramref name="text"/> and whose grapheme boundaries are <paramref name="bounds"/>.</summary>
    private void WrapSegment(List<int> bounds, ReadOnlySpan<char> text, int lineStart, List<VisualLine> rows)
    {
        var last = bounds.Count - 1;
        var end = bounds[last];
        var p = 0;
        while (true)
        {
            var start = bounds[p];
            if (!_wrap || Fits(text, lineStart, start, end))
            {
                rows.Add(new VisualLine(start, end, false));
                return;
            }

            if (p + 1 >= last)
            {
                // A single cluster wider than the box: nothing to break.
                rows.Add(new VisualLine(start, end, false));
                return;
            }

            // The furthest boundary that still fits, and always at least one cluster so the wrap advances.
            var lo = p + 1;
            var hi = last - 1;
            while (lo < hi)
            {
                var mid = (lo + hi + 1) / 2;
                if (Fits(text, lineStart, start, bounds[mid])) lo = mid; else hi = mid - 1;
            }

            var next = ChooseBreak(text, lineStart, bounds, start, bounds[lo]);
            rows.Add(new VisualLine(start, next, true));
            var at = bounds.BinarySearch(next);
            p = at >= 0 ? at : ~at;
        }
    }

    /// <summary>Where the row starting at <paramref name="start"/> ends, given that <c>[start, fit)</c> is the most that fits.</summary>
    private static int ChooseBreak(ReadOnlySpan<char> text, int lineStart, List<int> bounds, int start, int fit)
    {
        // The last word boundary, so the word that did not fit moves down whole. <fit> already runs over the
        // spaces after a word (they do not count against the width), so a word ending exactly at the edge
        // breaks here too. Spaces that only indent do not count: breaking after them would leave a line of nothing.
        var firstInk = start;
        while (firstInk < fit && IsBlank(text[firstInk - lineStart]))
        {
            firstInk++;
        }

        for (var j = fit; j > firstInk; j--)
        {
            if (IsBlank(text[j - 1 - lineStart]) && !IsBlank(text[j - lineStart]) && bounds.BinarySearch(j) >= 0)
            {
                return j;
            }
        }

        // One long word: after its last separator that fits. A break that leaves only separators on the row
        // ("/" of "/abcdefghij") would waste the row, so the leading run of separators is not a break point.
        var firstWord = firstInk;
        while (firstWord < fit && Array.IndexOf(Separators, text[firstWord - lineStart]) >= 0)
        {
            firstWord++;
        }

        for (var j = fit; j > firstWord; j--)
        {
            if (Array.IndexOf(Separators, text[j - 1 - lineStart]) >= 0 && bounds.BinarySearch(j) >= 0)
            {
                return j;
            }
        }

        return fit;
    }

    /// <summary>Whether <c>[from, to)</c> fits the width, not counting the spaces it ends in.</summary>
    private bool Fits(ReadOnlySpan<char> text, int lineStart, int from, int to)
    {
        while (to > from && IsBlank(text[to - 1 - lineStart]))
        {
            to--;
        }

        return _measure(text.Slice(from - lineStart, to - from)) <= Width;
    }

    private static bool IsBlank(char c) => c is ' ' or '\t';

    private static int BoundaryAtOrAfter(int[] bounds, int index)
    {
        var i = Array.BinarySearch(bounds, index);
        return i >= 0 ? i : ~i;
    }

    private static int PreviousBoundary(int[] bounds, int index)
    {
        var i = BoundaryAtOrAfter(bounds, index);
        return bounds[Math.Max(0, i - 1)];
    }
}
