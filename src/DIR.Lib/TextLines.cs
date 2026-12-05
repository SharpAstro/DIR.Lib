using System;
using System.Collections.Generic;

namespace DIR.Lib;

/// <summary>
/// What a <see cref="TextEditorLayout"/> reads its text through: lines and ranges, never one string. Held by a
/// string, by a <see cref="TextBuffer"/>, or by a buffer with an input method's preedit spliced in at the caret.
/// </summary>
internal interface ITextLines
{
    int Length { get; }
    int LineCount { get; }
    int LineOf(int offset);
    int LineStart(int line);
    int LineEnd(int line);
    void CopyTo(int start, Span<char> destination);
}

/// <summary>A string's lines, indexed once.</summary>
internal sealed class StringLines : ITextLines
{
    private readonly string _text;
    private readonly List<int> _starts = [0];

    public StringLines(string text)
    {
        _text = text;
        for (var i = text.IndexOf('\n'); i >= 0; i = text.IndexOf('\n', i + 1))
        {
            _starts.Add(i + 1);
        }
    }

    public string Text => _text;
    public int Length => _text.Length;
    public int LineCount => _starts.Count;

    public int LineOf(int offset)
    {
        var i = _starts.BinarySearch(offset);
        return i >= 0 ? i : ~i - 1;
    }

    public int LineStart(int line) => _starts[line];
    public int LineEnd(int line) => line + 1 < _starts.Count ? _starts[line + 1] - 1 : _text.Length;
    public void CopyTo(int start, Span<char> destination) => _text.AsSpan(start, destination.Length).CopyTo(destination);
}

/// <summary>A buffer's lines, read through the buffer.</summary>
internal sealed class BufferLines(TextBuffer buffer) : ITextLines
{
    public TextBuffer Buffer { get; } = buffer;
    public int Length => Buffer.Length;
    public int LineCount => Buffer.LineCount;
    public int LineOf(int offset) => Buffer.LineOf(offset);
    public int LineStart(int line) => Buffer.LineStart(line);
    public int LineEnd(int line) => Buffer.LineEnd(line);
    public void CopyTo(int start, Span<char> destination) => Buffer.CopyTo(start, destination);
}

/// <summary>
/// A text with a run spliced in at one offset that is not part of it: what the editor draws while an input method
/// composes, whose preedit belongs to the input method until it commits. The run holds no line break, so the lines
/// are the base's, each one past the splice moved on by the run's length.
/// </summary>
internal sealed class SplicedLines : ITextLines
{
    private readonly ITextLines _base;
    private readonly int _at;
    private readonly string _run;

    public SplicedLines(ITextLines baseLines, int at, string run)
    {
        _base = baseLines;
        _at = at;
        _run = run;
    }

    public int Length => _base.Length + _run.Length;
    public int LineCount => _base.LineCount;

    public int LineOf(int offset) => _base.LineOf(offset <= _at ? offset : Math.Max(_at, offset - _run.Length));

    public int LineStart(int line)
    {
        var start = _base.LineStart(line);
        return start > _at ? start + _run.Length : start;
    }

    public int LineEnd(int line)
    {
        var end = _base.LineEnd(line);
        return end >= _at ? end + _run.Length : end;
    }

    public void CopyTo(int start, Span<char> destination)
    {
        var end = start + destination.Length;
        var written = 0;

        // Before the splice, the run, after it: each part that falls in [start, end).
        if (start < _at)
        {
            var n = Math.Min(end, _at) - start;
            _base.CopyTo(start, destination[..n]);
            written = n;
        }

        var runFrom = Math.Max(start, _at) - _at;
        var runTo = Math.Min(end, _at + _run.Length) - _at;
        if (runFrom < runTo)
        {
            _run.AsSpan(runFrom, runTo - runFrom).CopyTo(destination[written..]);
            written += runTo - runFrom;
        }

        if (written < destination.Length)
        {
            var baseFrom = Math.Max(start, _at + _run.Length) - _run.Length;
            _base.CopyTo(baseFrom, destination[written..]);
        }
    }
}
