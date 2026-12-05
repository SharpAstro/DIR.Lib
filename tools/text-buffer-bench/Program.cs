using System.Diagnostics;
using System.Text;
using DIR.Lib;

// The storage decision for DIR.Lib #270, with numbers. Each operation runs until it has done its count or used its time
// budget, whichever is first, and reports the mean per operation, so one string at a million lines (where a keystroke
// copies the whole document) finishes in seconds instead of hours. Allocation is GC.GetAllocatedBytesForCurrentThread.
var sizes = args.Length > 0 ? args.Select(int.Parse).ToArray() : [1_000, 100_000, 1_000_000];
const int UndoSteps = 200;
var budget = TimeSpan.FromMilliseconds(400);

// The candidates are only worth timing if they are right: the same random edits on each, every line start checked
// against a plain string after each step and after undoing them all.
{
    var checkRandom = new Random(3);
    var original = Document(300);
    var reference = new StringBuilder(original);
    var checks = new IStorage[] { new StringStorage(original), new GapStorage(original), new PieceStorage(original) };
    for (var i = 0; i < 400; i++)
    {
        var at = checkRandom.Next(reference.Length - 4);
        var length = checkRandom.Next(4);
        var text = checkRandom.Next(3) == 0 ? "a\nb" : "xy";
        foreach (var storage in checks)
        {
            storage.Step(at, length, text);
        }

        reference.Remove(at, length).Insert(at, text);
        Verify(checks, reference.ToString());
    }

    foreach (var storage in checks)
    {
        for (var i = 0; i < 400; i++)
        {
            storage.Undo();
        }
    }

    Verify(checks, original);
    Console.WriteLine("Checked: every storage agrees with a plain string on every line start, after 400 edits and after undoing them.\n");
}

static void Verify(IStorage[] storages, string expected)
{
    var starts = new List<int> { 0 };
    for (var i = expected.IndexOf('\n'); i >= 0; i = expected.IndexOf('\n', i + 1))
    {
        starts.Add(i + 1);
    }

    foreach (var storage in storages)
    {
        if (storage.Length != expected.Length || storage.LineCount != starts.Count
            || Enumerable.Range(0, starts.Count).Any(l => storage.LineStart(l) != starts[l]))
        {
            throw new InvalidOperationException($"{storage.Name} disagrees with the reference text");
        }
    }
}

Console.WriteLine("| storage | lines | load ms | type start us | type middle us | type end us | bytes/key (middle) | line N us | 200 undos ms | undo history held |");
Console.WriteLine("|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|");
foreach (var lines in sizes)
{
    var doc = Document(lines);
    foreach (var make in new Func<string, IStorage>[] { s => new StringStorage(s), s => new GapStorage(s), s => new PieceStorage(s) })
    {
        var name = make("").Name;
        var load = Median(3, () => Time(() => make(doc)));

        double Type(Func<IStorage, int> where, out double bytesPerKey)
        {
            var storage = make(doc);
            var at = where(storage);
            var n = 0;
            var before = GC.GetAllocatedBytesForCurrentThread();
            var sw = Stopwatch.StartNew();
            while (n < 2000 && sw.Elapsed < budget)
            {
                storage.Insert(at + n, n % 40 == 39 ? "\n" : "x");
                n++;
            }

            sw.Stop();
            bytesPerKey = (GC.GetAllocatedBytesForCurrentThread() - before) / (double)n;
            return sw.Elapsed.TotalMicroseconds / n;
        }

        var start = Type(_ => 0, out _);
        var middle = Type(s => s.LineStart(s.LineCount / 2) + 3, out var middleBytes);
        var end = Type(s => s.Length, out _);

        var lookup = make(doc);
        var random = new Random(42);
        var found = 0;
        var swFind = Stopwatch.StartNew();
        long sink = 0;
        while (found < 10_000 && swFind.Elapsed < budget)
        {
            sink += lookup.LineStart(random.Next(lookup.LineCount));
            found++;
        }

        var findUs = swFind.Elapsed.TotalMicroseconds / found;

        // 200 undo steps, each a one-word replace at a random place, then all 200 taken back.
        var history = make(doc);
        var undoRandom = new Random(7);
        var steps = 0;
        var swType = Stopwatch.StartNew();
        while (steps < UndoSteps && swType.Elapsed < budget * 4)
        {
            var at = undoRandom.Next(history.Length - 5);
            history.Step(at, 3, "word");
            steps++;
        }

        var held = history.HistoryBytes;
        var swUndo = Stopwatch.StartNew();
        for (var i = 0; i < steps; i++)
        {
            history.Undo();
        }

        swUndo.Stop();
        var undoNote = steps == UndoSteps ? "" : $" ({steps} steps)";
        var heldNote = steps == UndoSteps ? Bytes(held) : $"{Bytes(held)} for {steps}, {Bytes(held / steps * UndoSteps)} for 200";
        Console.WriteLine($"| {name} | {lines:N0} | {load:F1} | {start:F2} | {middle:F2} | {end:F2} | {middleBytes:F0} | {findUs:F2} | {swUndo.Elapsed.TotalMilliseconds:F2}{undoNote} | {heldNote} |");
        GC.KeepAlive(sink);
        GC.Collect();
    }
}

// The editor itself: TextEditorState on its buffer, in a box bounded to 40 lines with a layout set (wrapping at 60
// units, one unit a character), typing in the middle of the document as a person does. Every keystroke runs the edit,
// the undo record and the caret-in-view scroll, which lays out the caret's line.
Console.WriteLine();
Console.WriteLine("| editor (TextEditorState) | lines | us/key (middle) | bytes/key (middle) |");
Console.WriteLine("|---|---:|---:|---:|");
foreach (var lines in sizes)
{
    var editor = new TextEditorState { Text = Document(lines), MaxLines = 40 };
    editor.SetLayout(new TextEditorLayout(editor.Buffer, 60f, static span => span.Length, 10f));
    editor.CursorPos = editor.Buffer.LineStart(lines / 2) + 3;
    for (var i = 0; i < 200; i++)
    {
        editor.InsertText("w");                 // warm-up
    }

    var keys = 0;
    var before = GC.GetAllocatedBytesForCurrentThread();
    var sw = Stopwatch.StartNew();
    while (keys < 20_000 && sw.Elapsed < budget * 2)
    {
        editor.InsertText(keys % 40 == 39 ? "\n" : "x");
        keys++;
    }

    sw.Stop();
    var bytes = (GC.GetAllocatedBytesForCurrentThread() - before) / (double)keys;
    Console.WriteLine($"| editor | {lines:N0} | {sw.Elapsed.TotalMicroseconds / keys:F2} | {bytes:F0} |");
}

static string Document(int lines)
{
    var sb = new StringBuilder(lines * 40);
    for (var i = 0; i < lines; i++)
    {
        sb.Append("line ").Append(i.ToString("D7")).Append(": the quick brown fox jumps");
        if (i < lines - 1)
        {
            sb.Append('\n');
        }
    }

    return sb.ToString();
}

static double Time(Action action)
{
    var sw = Stopwatch.StartNew();
    action();
    return sw.Elapsed.TotalMilliseconds;
}

static double Median(int runs, Func<double> run)
{
    var values = Enumerable.Range(0, runs).Select(_ => run()).OrderBy(v => v).ToArray();
    return values[runs / 2];
}

static string Bytes(long bytes) => bytes switch
{
    >= 1L << 30 => $"{bytes / (double)(1L << 30):F1} GB",
    >= 1L << 20 => $"{bytes / (double)(1L << 20):F1} MB",
    >= 1L << 10 => $"{bytes / (double)(1L << 10):F1} KB",
    _ => $"{bytes} B",
};

/// <summary>A storage under test: the edits and reads the editor needs, and an undo history of its own kind.</summary>
interface IStorage
{
    string Name { get; }
    int Length { get; }
    int LineCount { get; }
    int LineStart(int line);
    void Insert(int offset, string text);

    /// <summary>An undo step: replaces <paramref name="length"/> units at <paramref name="offset"/> with <paramref name="text"/>.</summary>
    void Step(int offset, int length, string text);
    void Undo();
    long HistoryBytes { get; }
}

/// <summary>The editor before #270: one string, rebuilt on every edit; lines found by scanning; undo as whole snapshots.</summary>
sealed class StringStorage(string text) : IStorage
{
    private string _text = text;
    private readonly List<string> _undo = [];

    public string Name => "string";
    public int Length => _text.Length;
    public int LineCount => _text.AsSpan().Count('\n') + 1;

    public int LineStart(int line)
    {
        var index = 0;
        for (var l = 0; l < line; l++)
        {
            index = _text.IndexOf('\n', index) + 1;
        }

        return index;
    }

    public void Insert(int offset, string text) => _text = _text.Insert(offset, text);

    public void Step(int offset, int length, string text)
    {
        _undo.Add(_text);
        _text = string.Concat(_text.AsSpan(0, offset), text, _text.AsSpan(offset + length));
    }

    public void Undo()
    {
        _text = _undo[^1];
        _undo.RemoveAt(_undo.Count - 1);
    }

    // Each snapshot is a whole copy of the text it was taken of.
    public long HistoryBytes => _undo.Sum(s => 2L * s.Length + 24);
}

/// <summary>The edit-based undo the two candidates share: the range replaced and the text that was there.</summary>
abstract class EditHistory : IStorage
{
    private readonly List<(int Offset, string Removed, string Inserted)> _undo = [];

    public abstract string Name { get; }
    public abstract int Length { get; }
    public abstract int LineCount { get; }
    public abstract int LineStart(int line);
    public abstract void Insert(int offset, string text);
    protected abstract string Replace(int offset, int length, string text);

    public void Step(int offset, int length, string text) => _undo.Add((offset, Replace(offset, length, text), text));

    public void Undo()
    {
        var (offset, removed, inserted) = _undo[^1];
        _undo.RemoveAt(_undo.Count - 1);
        Replace(offset, inserted.Length, removed);
    }

    public long HistoryBytes => _undo.Sum(e => 2L * (e.Removed.Length + e.Inserted.Length) + 64);
}

/// <summary>DIR.Lib's piece tree.</summary>
sealed class PieceStorage(string text) : EditHistory
{
    private readonly TextBuffer _buffer = new(text);

    public override string Name => "piece tree";
    public override int Length => _buffer.Length;
    public override int LineCount => _buffer.LineCount;
    public override int LineStart(int line) => _buffer.LineStart(line);
    public override void Insert(int offset, string text) => _buffer.Insert(offset, text);
    protected override string Replace(int offset, int length, string text) => _buffer.Replace(offset, length, text);
}

/// <summary>
/// A gap buffer for the text and, for the line starts, a gap buffer of ints with a pending step (Scintilla's
/// SplitVector and Partitioning): an edit near the last one moves little of either.
/// </summary>
sealed class GapStorage : EditHistory
{
    private char[] _chars;
    private int _gapStart;
    private int _gapEnd;

    private readonly IntGap _starts = new();
    private int _stepLine;          // lines after this one have _step not yet added to their start
    private int _step;

    public GapStorage(string text)
    {
        _chars = new char[Math.Max(16, text.Length * 2)];
        text.CopyTo(0, _chars, 0, text.Length);
        _gapStart = text.Length;
        _gapEnd = _chars.Length;
        _starts.Insert(0, 0);
        for (var i = text.IndexOf('\n'); i >= 0; i = text.IndexOf('\n', i + 1))
        {
            _starts.Insert(_starts.Count, i + 1);
        }

        _stepLine = _starts.Count - 1;
    }

    public override string Name => "gap buffer";
    public override int Length => _chars.Length - (_gapEnd - _gapStart);
    public override int LineCount => _starts.Count;

    public override int LineStart(int line) => _starts[line] + (line > _stepLine ? _step : 0);

    private char At(int index) => index < _gapStart ? _chars[index] : _chars[index + _gapEnd - _gapStart];

    private int LineOf(int offset)
    {
        int lo = 0, hi = _starts.Count - 1;
        while (lo < hi)
        {
            var mid = (lo + hi + 1) >>> 1;
            if (LineStart(mid) <= offset) lo = mid; else hi = mid - 1;
        }

        return lo;
    }

    /// <summary>Moves the pending step so it applies from <paramref name="line"/> on, settling the lines it passes.</summary>
    private void MoveStep(int line)
    {
        if (_step == 0)
        {
            _stepLine = line;
            return;
        }

        if (line > _stepLine)
        {
            for (var l = _stepLine + 1; l <= line; l++) _starts[l] += _step;
        }
        else
        {
            for (var l = line + 1; l <= _stepLine; l++) _starts[l] -= _step;
        }

        _stepLine = line;
    }

    private void MoveGap(int offset)
    {
        if (offset < _gapStart)
        {
            var n = _gapStart - offset;
            Array.Copy(_chars, offset, _chars, _gapEnd - n, n);
            _gapStart -= n;
            _gapEnd -= n;
        }
        else if (offset > _gapStart)
        {
            var n = offset - _gapStart;
            Array.Copy(_chars, _gapEnd, _chars, _gapStart, n);
            _gapStart += n;
            _gapEnd += n;
        }
    }

    public override void Insert(int offset, string text) => Replace(offset, 0, text);

    protected override string Replace(int offset, int length, string text)
    {
        var line = LineOf(offset);
        MoveStep(line);                 // lines after `line` now carry the pending step
        MoveGap(offset);
        var removed = new string(_chars, _gapEnd, length);

        // The lines that started inside the removed range go; every line after shifts back by its length.
        var breaks = _chars.AsSpan(_gapEnd, length).Count('\n');
        for (var k = 0; k < breaks; k++)
        {
            _starts.RemoveAt(line + 1);
        }

        _gapEnd += length;
        _step -= length;

        if (_gapEnd - _gapStart < text.Length)
        {
            var grown = new char[Math.Max(_chars.Length * 2, Length + text.Length + 16)];
            Array.Copy(_chars, grown, _gapStart);
            var tail = _chars.Length - _gapEnd;
            Array.Copy(_chars, _gapEnd, grown, grown.Length - tail, tail);
            _gapEnd = grown.Length - tail;
            _chars = grown;
        }

        text.CopyTo(0, _chars, _gapStart, text.Length);
        _gapStart += text.Length;
        _step += text.Length;

        // Each new line starts after `line`, so it is stored less the step it is read with.
        var added = 0;
        for (var i = text.IndexOf('\n'); i >= 0; i = text.IndexOf('\n', i + 1))
        {
            _starts.Insert(line + 1 + added++, offset + i + 1 - _step);
        }

        return removed;
    }
}

/// <summary>A gap buffer of ints: inserting or removing near the last change moves little.</summary>
sealed class IntGap
{
    private int[] _items = new int[64];
    private int _gapStart;
    private int _gapEnd = 64;

    public int Count => _items.Length - (_gapEnd - _gapStart);

    public int this[int index]
    {
        get => _items[index < _gapStart ? index : index + _gapEnd - _gapStart];
        set => _items[index < _gapStart ? index : index + _gapEnd - _gapStart] = value;
    }

    private void MoveGap(int index)
    {
        if (index < _gapStart)
        {
            var n = _gapStart - index;
            Array.Copy(_items, index, _items, _gapEnd - n, n);
            _gapStart -= n;
            _gapEnd -= n;
        }
        else if (index > _gapStart)
        {
            var n = index - _gapStart;
            Array.Copy(_items, _gapEnd, _items, _gapStart, n);
            _gapStart += n;
            _gapEnd += n;
        }
    }

    public void Insert(int index, int value)
    {
        MoveGap(index);
        if (_gapStart == _gapEnd)
        {
            var grown = new int[_items.Length * 2];
            Array.Copy(_items, grown, _gapStart);
            var tail = _items.Length - _gapEnd;
            Array.Copy(_items, _gapEnd, grown, grown.Length - tail, tail);
            _gapEnd = grown.Length - tail;
            _items = grown;
        }

        _items[_gapStart++] = value;
    }

    public void RemoveAt(int index)
    {
        MoveGap(index);
        _gapEnd++;
    }
}
