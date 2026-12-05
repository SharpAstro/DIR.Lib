using System;
using System.Buffers;
using System.Collections.Generic;

namespace DIR.Lib;

/// <summary>
/// A document's text, held so that an edit never moves text: a piece tree. Every piece is a span of one of two
/// buffers, the text the buffer was loaded with and an append-only buffer that only grows as text is typed, so an
/// insert appends the new text and splits or adds a piece, and a delete drops pieces. The pieces sit in a balanced
/// tree (a treap: a binary search tree on document order, heap-ordered by a random priority, so its depth is
/// logarithmic in expectation), each node keeping the length and the line-break count of its subtree. Offset to
/// line, the start of line N, the character at an index and the text of a line are then logarithmic in the number
/// of pieces, and typing at the end of what was typed last extends that piece in place, so a run of typing adds no
/// piece and allocates nothing beyond the growth of the typed buffer.
/// </summary>
/// <remarks>
/// <para>
/// <b>Line breaks are <c>'\n'</c> only.</b> CRLF and a lone CR are turned into it on load and on every insert, so
/// a line is the run between two <c>'\n'</c> and an empty buffer is one empty line. Indices are UTF-16 offsets, as
/// <see cref="TextInputState.CursorPos"/> is.
/// </para>
/// <para>
/// <b>Chosen by measurement</b> against a gap buffer with a line index and against one string (issue #270, where
/// the figures are): the piece tree loads without copying, keeps typing flat at any place in a document of a million
/// lines, and finds a line in logarithmic time.
/// </para>
/// <para>
/// Not thread-safe. <see cref="Changed"/> is raised after every edit, naming the range, so a host can follow a
/// document without diffing it; <see cref="TextMark"/>s keep their place across edits.
/// </para>
/// </remarks>
public sealed class TextBuffer
{
    private sealed class Node
    {
        public Node? Left;
        public Node? Right;
        public uint Priority;
        public bool Added;
        public int Start;
        public int Length;
        public int Breaks;
        public int SubLength;
        public int SubBreaks;
    }

    /// <summary>How many characters a search reads at a time; a match that crosses two reads is found by overlapping them.</summary>
    private const int SearchWindow = 1 << 16;

    private string _original = "";
    private int[] _originalLines = [];
    private int _originalLineCount;

    private char[] _added = new char[256];
    private int _addedLength;
    private int[] _addedLines = new int[16];
    private int _addedLineCount;

    private Node? _root;
    private uint _seed = 2463534242u;

    private Node? _cacheNode;
    private int _cacheStart;
    private long _cacheVersion = -1;

    private readonly List<TextMark> _marks = [];

    /// <summary>An empty buffer: one empty line.</summary>
    public TextBuffer() : this("")
    {
    }

    /// <summary>A buffer holding <paramref name="text"/>, its line breaks normalised to <c>'\n'</c>.</summary>
    public TextBuffer(string text) => Reset(text);

    /// <summary>The number of UTF-16 units in the document.</summary>
    public int Length => _root?.SubLength ?? 0;

    /// <summary>The number of lines: one more than the line breaks, so an empty document is one empty line.</summary>
    public int LineCount => (_root?.SubBreaks ?? 0) + 1;

    /// <summary>Counts every edit and every <see cref="Reset"/>, so a reader can tell whether the text changed since it last looked.</summary>
    public long Version { get; private set; }

    /// <summary>The number of pieces the document is held in, for tests and measurement.</summary>
    internal int PieceCount => Count(_root);

    /// <summary>
    /// Raised after every edit, with the range it replaced and what it put there, so a host can follow the document
    /// without diffing it. <see cref="Reset"/> raises it too, naming the whole document.
    /// </summary>
    public event Action<TextChange>? Changed;

    /// <summary>
    /// Replaces the whole document with <paramref name="text"/>, held as the loaded buffer without a copy (unless it
    /// has a CR to normalise). The typed buffer is dropped. Marks stay, each moved back inside the new length.
    /// <see cref="Changed"/> names the whole old document as replaced.
    /// </summary>
    public void Reset(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        text = Normalize(text);
        var oldLength = Length;
        _original = text;
        var count = 0;
        var lines = _originalLines.Length >= 16 ? _originalLines : new int[16];
        for (var i = text.IndexOf('\n'); i >= 0; i = text.IndexOf('\n', i + 1))
        {
            if (count == lines.Length)
            {
                Array.Resize(ref lines, lines.Length * 2);
            }

            lines[count++] = i + 1;
        }

        _originalLines = lines;
        _originalLineCount = count;
        _addedLength = 0;
        _addedLineCount = 0;
        _root = text.Length == 0 ? null : NewNode(added: false, 0, text.Length, count);
        foreach (var mark in _marks)
        {
            mark.Offset = Math.Min(mark.Offset, text.Length);
        }

        Version++;
        Changed?.Invoke(new TextChange(0, oldLength, text, Version));
    }

    /// <summary>CRLF and a lone CR as <c>'\n'</c>; the string itself when it has no CR.</summary>
    public static string Normalize(string text)
        => text.IndexOf('\r') < 0 ? text : text.Replace("\r\n", "\n").Replace('\r', '\n');

    // ---- Reading --------------------------------------------------------------------------------

    /// <summary>The UTF-16 unit at <paramref name="index"/>.</summary>
    public char this[int index]
    {
        get
        {
            if ((uint)index >= (uint)Length)
            {
                throw new ArgumentOutOfRangeException(nameof(index));
            }

            // Reads walk forwards or backwards a unit at a time (a word, a grapheme), so the piece last found is
            // usually the one asked for again.
            if (_cacheVersion == Version && _cacheNode is { } cached
                && index >= _cacheStart && index < _cacheStart + cached.Length)
            {
                return Chunk(cached.Added)[cached.Start + index - _cacheStart];
            }

            var t = _root;
            var offset = index;
            var pieceStart = 0;
            while (t is not null)
            {
                var leftLength = LengthOf(t.Left);
                if (offset < leftLength)
                {
                    t = t.Left;
                    continue;
                }

                offset -= leftLength;
                pieceStart += leftLength;
                if (offset < t.Length)
                {
                    _cacheNode = t;
                    _cacheStart = pieceStart;
                    _cacheVersion = Version;
                    return Chunk(t.Added)[t.Start + offset];
                }

                offset -= t.Length;
                pieceStart += t.Length;
                t = t.Right;
            }

            throw new InvalidOperationException("The piece tree's lengths disagree with its pieces.");
        }
    }

    /// <summary>The zero-based line <paramref name="offset"/> is on (0 to <see cref="Length"/>): the line breaks before it.</summary>
    public int LineOf(int offset)
    {
        if ((uint)offset > (uint)Length)
        {
            throw new ArgumentOutOfRangeException(nameof(offset));
        }

        var line = 0;
        var t = _root;
        while (t is not null)
        {
            var leftLength = LengthOf(t.Left);
            if (offset < leftLength)
            {
                t = t.Left;
                continue;
            }

            offset -= leftLength;
            line += BreaksOf(t.Left);
            if (offset < t.Length)
            {
                return line + BreaksIn(t.Added, t.Start, t.Start + offset);
            }

            offset -= t.Length;
            line += t.Breaks;
            t = t.Right;
        }

        return line;
    }

    /// <summary>The offset where line <paramref name="line"/> starts (0 to <see cref="LineCount"/> - 1).</summary>
    public int LineStart(int line)
    {
        if ((uint)line >= (uint)LineCount)
        {
            throw new ArgumentOutOfRangeException(nameof(line));
        }

        return line == 0 ? 0 : BreakPosition(line - 1) + 1;
    }

    /// <summary>The offset where line <paramref name="line"/> ends: its line break, or the end of the document for the last line.</summary>
    public int LineEnd(int line)
    {
        if ((uint)line >= (uint)LineCount)
        {
            throw new ArgumentOutOfRangeException(nameof(line));
        }

        return line == LineCount - 1 ? Length : BreakPosition(line);
    }

    /// <summary>The length of line <paramref name="line"/>, without its line break.</summary>
    public int LineLength(int line) => LineEnd(line) - LineStart(line);

    /// <summary>The text of line <paramref name="line"/>, without its line break.</summary>
    public string GetLine(int line)
    {
        var start = LineStart(line);
        return GetText(start, LineEnd(line) - start);
    }

    /// <summary>The <paramref name="length"/> units from <paramref name="start"/>.</summary>
    public string GetText(int start, int length)
    {
        CheckRange(start, length);
        if (length == 0)
        {
            return "";
        }

        return string.Create(length, (this, start), static (span, state) => state.Item1.CopyTo(state.Item2, span));
    }

    /// <summary>Copies the units from <paramref name="start"/> into <paramref name="destination"/>, filling it.</summary>
    public void CopyTo(int start, Span<char> destination)
    {
        CheckRange(start, destination.Length);
        if (destination.Length > 0)
        {
            Copy(_root, 0, start, start + destination.Length, destination, start);
        }
    }

    /// <summary>The whole document as one string. A large document is better read by line or by range.</summary>
    public override string ToString() => GetText(0, Length);

    /// <summary>
    /// The first occurrence of <paramref name="value"/> at or after <paramref name="start"/>, or -1. Only ordinal
    /// comparisons (<see cref="StringComparison.Ordinal"/>, <see cref="StringComparison.OrdinalIgnoreCase"/>), whose
    /// matches are as long as the value, so a match that crosses two reads is still found.
    /// </summary>
    public int IndexOf(string value, int start, StringComparison comparison = StringComparison.Ordinal)
    {
        ArgumentNullException.ThrowIfNull(value);
        CheckOrdinal(comparison);
        if ((uint)start > (uint)Length)
        {
            throw new ArgumentOutOfRangeException(nameof(start));
        }

        if (value.Length == 0)
        {
            return start;
        }

        var window = ArrayPool<char>.Shared.Rent(SearchWindow + value.Length);
        try
        {
            for (var at = start; at + value.Length <= Length; at += SearchWindow)
            {
                var count = Math.Min(SearchWindow + value.Length - 1, Length - at);
                var span = window.AsSpan(0, count);
                CopyTo(at, span);
                var found = span.IndexOf(value, comparison);
                if (found >= 0)
                {
                    return at + found;
                }
            }

            return -1;
        }
        finally
        {
            ArrayPool<char>.Shared.Return(window);
        }
    }

    /// <summary>
    /// The last occurrence of <paramref name="value"/> that ends at or before <paramref name="end"/>, or -1. Ordinal
    /// comparisons only, as <see cref="IndexOf"/>.
    /// </summary>
    public int LastIndexOf(string value, int end, StringComparison comparison = StringComparison.Ordinal)
    {
        ArgumentNullException.ThrowIfNull(value);
        CheckOrdinal(comparison);
        if ((uint)end > (uint)Length)
        {
            throw new ArgumentOutOfRangeException(nameof(end));
        }

        if (value.Length == 0)
        {
            return end;
        }

        var window = ArrayPool<char>.Shared.Rent(SearchWindow + value.Length);
        try
        {
            for (var stop = end; stop >= value.Length; stop -= SearchWindow)
            {
                var from = Math.Max(0, stop - SearchWindow - value.Length + 1);
                var span = window.AsSpan(0, stop - from);
                CopyTo(from, span);
                var found = span.LastIndexOf(value, comparison);
                if (found >= 0)
                {
                    return from + found;
                }
            }

            return -1;
        }
        finally
        {
            ArrayPool<char>.Shared.Return(window);
        }
    }

    // ---- Editing --------------------------------------------------------------------------------

    /// <summary>Inserts <paramref name="text"/> at <paramref name="offset"/>, its line breaks normalised.</summary>
    public void Insert(int offset, string text) => Replace(offset, 0, text);

    /// <summary>Deletes <paramref name="length"/> units from <paramref name="offset"/> and returns them.</summary>
    public string Delete(int offset, int length) => Replace(offset, length, "");

    /// <summary>
    /// Replaces the <paramref name="length"/> units from <paramref name="offset"/> with <paramref name="text"/> (its
    /// line breaks normalised), as one edit and one <see cref="Changed"/>, and returns what was there.
    /// </summary>
    public string Replace(int offset, int length, string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        CheckRange(offset, length);
        text = Normalize(text);
        if (length == 0 && text.Length == 0)
        {
            return "";
        }

        var removed = length == 0 ? "" : GetText(offset, length);
        if (length > 0)
        {
            Split(_root, offset, out var before, out var rest);
            Split(rest, length, out _, out var after);
            _root = Merge(before, after);
        }

        if (text.Length > 0)
        {
            var start = _addedLength;
            var breaks = Append(text);
            Split(_root, offset, out var left, out var right);
            if (!ExtendRightmost(left, start, text.Length, breaks))
            {
                left = Merge(left, NewNode(added: true, start, text.Length, breaks));
            }

            _root = Merge(left, right);
        }

        MoveMarks(offset, length, text.Length);
        Version++;
        Changed?.Invoke(new TextChange(offset, length, text, Version));
        return removed;
    }

    // ---- Marks ----------------------------------------------------------------------------------

    /// <summary>
    /// A mark at <paramref name="offset"/> that keeps its place in the text across edits: an insert before it moves
    /// it on, a delete around it pulls it to the delete's start. <paramref name="side"/> says where an insert exactly
    /// at the mark goes.
    /// </summary>
    public TextMark AddMark(int offset, MarkSide side = MarkSide.Left)
    {
        if ((uint)offset > (uint)Length)
        {
            throw new ArgumentOutOfRangeException(nameof(offset));
        }

        var mark = new TextMark(this, offset, side);
        _marks.Add(mark);
        return mark;
    }

    /// <summary>Stops tracking <paramref name="mark"/>; its offset no longer moves. False when it was not this buffer's or already removed.</summary>
    public bool RemoveMark(TextMark mark)
    {
        ArgumentNullException.ThrowIfNull(mark);
        if (!_marks.Remove(mark))
        {
            return false;
        }

        mark.IsRemoved = true;
        return true;
    }

    /// <summary>The marks this buffer tracks, in the order they were added.</summary>
    public IReadOnlyList<TextMark> Marks => _marks;

    private void MoveMarks(int offset, int removed, int inserted)
    {
        foreach (var mark in _marks)
        {
            var at = mark.Offset;
            if (removed > 0)
            {
                if (at >= offset + removed)
                {
                    at -= removed;
                }
                else if (at > offset)
                {
                    at = offset;
                }
            }

            if (inserted > 0 && (at > offset || (at == offset && mark.Side == MarkSide.Right)))
            {
                at += inserted;
            }

            mark.Offset = at;
        }
    }

    // ---- The two buffers ------------------------------------------------------------------------

    private ReadOnlySpan<char> Chunk(bool added) => added ? _added.AsSpan(0, _addedLength) : _original.AsSpan();

    /// <summary>Appends to the typed buffer and returns the line breaks in what was appended.</summary>
    private int Append(string text)
    {
        if (_addedLength + text.Length > _added.Length)
        {
            Array.Resize(ref _added, Math.Max(_added.Length * 2, _addedLength + text.Length));
        }

        text.CopyTo(0, _added, _addedLength, text.Length);
        var breaks = 0;
        for (var i = text.IndexOf('\n'); i >= 0; i = text.IndexOf('\n', i + 1))
        {
            if (_addedLineCount == _addedLines.Length)
            {
                Array.Resize(ref _addedLines, _addedLines.Length * 2);
            }

            _addedLines[_addedLineCount++] = _addedLength + i + 1;
            breaks++;
        }

        _addedLength += text.Length;
        return breaks;
    }

    /// <summary>The line breaks in <c>[start, end)</c> of a buffer, from its line starts (each one past a break).</summary>
    private int BreaksIn(bool added, int start, int end)
    {
        var (lines, count) = added ? (_addedLines, _addedLineCount) : (_originalLines, _originalLineCount);
        return UpperBound(lines, count, end) - UpperBound(lines, count, start);
    }

    /// <summary>How many of the first <paramref name="count"/> sorted entries are at most <paramref name="value"/>.</summary>
    private static int UpperBound(int[] sorted, int count, int value)
    {
        int lo = 0, hi = count;
        while (lo < hi)
        {
            var mid = (lo + hi) >>> 1;
            if (sorted[mid] <= value)
            {
                lo = mid + 1;
            }
            else
            {
                hi = mid;
            }
        }

        return lo;
    }

    /// <summary>The offset of the document's line break number <paramref name="k"/>, zero-based.</summary>
    private int BreakPosition(int k)
    {
        var t = _root;
        var position = 0;
        while (t is not null)
        {
            var leftBreaks = BreaksOf(t.Left);
            if (k < leftBreaks)
            {
                t = t.Left;
                continue;
            }

            k -= leftBreaks;
            position += LengthOf(t.Left);
            if (k < t.Breaks)
            {
                var (lines, count) = t.Added ? (_addedLines, _addedLineCount) : (_originalLines, _originalLineCount);
                return position + lines[UpperBound(lines, count, t.Start) + k] - 1 - t.Start;
            }

            k -= t.Breaks;
            position += t.Length;
            t = t.Right;
        }

        throw new InvalidOperationException("The piece tree's line counts disagree with its pieces.");
    }

    // ---- The tree -------------------------------------------------------------------------------

    private static int LengthOf(Node? t) => t?.SubLength ?? 0;

    private static int BreaksOf(Node? t) => t?.SubBreaks ?? 0;

    private static int Count(Node? t) => t is null ? 0 : 1 + Count(t.Left) + Count(t.Right);

    private static void Update(Node t)
    {
        t.SubLength = LengthOf(t.Left) + t.Length + LengthOf(t.Right);
        t.SubBreaks = BreaksOf(t.Left) + t.Breaks + BreaksOf(t.Right);
    }

    private Node NewNode(bool added, int start, int length, int breaks)
    {
        // xorshift32: deterministic, so a document's tree, and a test's, is the same on every run.
        var x = _seed;
        x ^= x << 13;
        x ^= x >> 17;
        x ^= x << 5;
        _seed = x;
        var node = new Node { Priority = x, Added = added, Start = start, Length = length, Breaks = breaks };
        Update(node);
        return node;
    }

    /// <summary>Splits <paramref name="t"/> so <paramref name="left"/> holds its first <paramref name="offset"/> units, cutting a piece in two where it must.</summary>
    private void Split(Node? t, int offset, out Node? left, out Node? right)
    {
        if (t is null)
        {
            left = right = null;
            return;
        }

        var leftLength = LengthOf(t.Left);
        if (offset <= leftLength)
        {
            Split(t.Left, offset, out left, out var inner);
            t.Left = inner;
            Update(t);
            right = t;
        }
        else if (offset >= leftLength + t.Length)
        {
            Split(t.Right, offset - leftLength - t.Length, out var inner, out right);
            t.Right = inner;
            Update(t);
            left = t;
        }
        else
        {
            var cut = offset - leftLength;
            var tail = NewNode(t.Added, t.Start + cut, t.Length - cut, BreaksIn(t.Added, t.Start + cut, t.Start + t.Length));
            t.Length = cut;
            t.Breaks -= tail.Breaks;
            var after = t.Right;
            t.Right = null;
            Update(t);
            left = t;
            right = Merge(tail, after);
        }
    }

    private static Node? Merge(Node? a, Node? b)
    {
        if (a is null)
        {
            return b;
        }

        if (b is null)
        {
            return a;
        }

        if (a.Priority > b.Priority)
        {
            a.Right = Merge(a.Right, b);
            Update(a);
            return a;
        }

        b.Left = Merge(a, b.Left);
        Update(b);
        return b;
    }

    /// <summary>Grows the last piece of <paramref name="t"/> when it ends where the typed text just appended starts.</summary>
    private static bool ExtendRightmost(Node? t, int start, int length, int breaks)
    {
        if (t is null)
        {
            return false;
        }

        bool extended;
        if (t.Right is not null)
        {
            extended = ExtendRightmost(t.Right, start, length, breaks);
        }
        else if (t.Added && t.Start + t.Length == start)
        {
            t.Length += length;
            t.Breaks += breaks;
            extended = true;
        }
        else
        {
            extended = false;
        }

        if (extended)
        {
            Update(t);
        }

        return extended;
    }

    private void Copy(Node? t, int subtreeStart, int start, int end, Span<char> destination, int destinationStart)
    {
        if (t is null)
        {
            return;
        }

        var pieceStart = subtreeStart + LengthOf(t.Left);
        if (start < pieceStart)
        {
            Copy(t.Left, subtreeStart, start, end, destination, destinationStart);
        }

        var pieceEnd = pieceStart + t.Length;
        var from = Math.Max(start, pieceStart);
        var to = Math.Min(end, pieceEnd);
        if (from < to)
        {
            Chunk(t.Added).Slice(t.Start + from - pieceStart, to - from).CopyTo(destination[(from - destinationStart)..]);
        }

        if (end > pieceEnd)
        {
            Copy(t.Right, pieceEnd, start, end, destination, destinationStart);
        }
    }

    private void CheckRange(int start, int length)
    {
        if (start < 0 || length < 0 || start > Length - length)
        {
            throw new ArgumentOutOfRangeException(nameof(start), $"{start}+{length} is outside 0..{Length}");
        }
    }

    private static void CheckOrdinal(StringComparison comparison)
    {
        if (comparison is not (StringComparison.Ordinal or StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Only ordinal comparisons, whose matches are as long as the value searched for.", nameof(comparison));
        }
    }
}

/// <summary>
/// One edit of a <see cref="TextBuffer"/>: at <see cref="Offset"/>, <see cref="RemovedLength"/> units were replaced by
/// <see cref="Inserted"/>; <see cref="Version"/> is the buffer's version after it. Applying the same to a copy of the
/// text before keeps the copy equal to the buffer.
/// </summary>
public readonly record struct TextChange(int Offset, int RemovedLength, string Inserted, long Version);

/// <summary>Where an insert exactly at a <see cref="TextMark"/> goes.</summary>
public enum MarkSide
{
    /// <summary>The mark keeps to the text on its left: an insert at it lands after it, and it stays.</summary>
    Left,

    /// <summary>The mark keeps to the text on its right: an insert at it lands before it, and it moves on.</summary>
    Right,
}

/// <summary>
/// A place in a <see cref="TextBuffer"/> that stays with its text across edits (a comment's anchor, a notebook cell's
/// boundary, another author's change), from <see cref="TextBuffer.AddMark"/>.
/// </summary>
public sealed class TextMark
{
    internal TextMark(TextBuffer buffer, int offset, MarkSide side)
    {
        Buffer = buffer;
        Offset = offset;
        Side = side;
    }

    /// <summary>The buffer the mark is in.</summary>
    public TextBuffer Buffer { get; }

    /// <summary>The mark's offset now.</summary>
    public int Offset { get; internal set; }

    /// <summary>Where an insert exactly at the mark goes.</summary>
    public MarkSide Side { get; }

    /// <summary>True once <see cref="TextBuffer.RemoveMark"/> has dropped it; the offset then stays where it was.</summary>
    public bool IsRemoved { get; internal set; }
}
