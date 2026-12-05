using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace DIR.Lib;

/// <summary>
/// State for a multi-line text editor: <see cref="TextInputState"/> with line breaks, so Enter inserts one
/// and a separate chord commits. Renderer-agnostic, like the field it extends.
/// </summary>
/// <remarks>
/// <para>
/// <b>A subclass, not a sibling.</b> Everything that already handles a <see cref="TextInputState"/> --
/// <see cref="TextInputFocus"/> and its owner rules (<see cref="TextInputState.IsActive"/> is written only
/// there), the router's field list, Tab cycling, <see cref="TextInputState.OnCommit"/> /
/// <see cref="TextInputState.OnCancel"/> / <see cref="TextInputState.OnTextChanged"/>, the clipboard path in
/// <see cref="TextInputInteraction"/> -- takes an editor unchanged, and a consumer that holds a
/// <c>TextInputState</c> need not know which kind it has. A parallel type would have needed all of that
/// repeated, and a second focus owner is exactly the bug <see cref="TextInputFocus"/> exists to prevent.
/// What differs is overridden: <see cref="HandleKey"/>, <see cref="InsertText"/>, <see cref="MoveCaretTo"/>
/// and <see cref="Clear"/>.
/// </para>
/// <para>
/// <b>The text is a <see cref="TextBuffer"/>.</b> Every edit goes to <see cref="Buffer"/>, a piece tree, so a
/// keystroke costs the same in a chat box and in a document of a hundred thousand lines, and finding a line is
/// logarithmic. <see cref="TextInputState.Text"/> still reads and writes the whole text for a small field; it is
/// built from the buffer on the first read after an edit, so a host following a large document reads
/// <see cref="Buffer"/> by line or range, and follows <see cref="TextBuffer.Changed"/>, which names each edited range.
/// </para>
/// <para>
/// <b>Indices are UTF-16, steps are graphemes.</b> <see cref="TextInputState.CursorPos"/> and
/// <see cref="TextInputState.SelectionAnchor"/> index the text exactly as the single-line field's do, so the
/// renderer and the clipboard need no second coordinate system. Every motion and deletion here steps a whole
/// extended grapheme cluster, so an emoji ZWJ sequence or a letter with a combining mark is one caret step and one
/// Backspace, and the caret is never left inside one. The text holds <c>'\n'</c> only: an insert and a host's
/// assignment turn CRLF and a lone CR into it.
/// </para>
/// <para>
/// <b>Undo keeps edits, not copies.</b> A step is the range replaced and the text that was there, so the history
/// holds what was typed, not a copy of the document per step. A run of typing, of Backspace or of Delete is one step
/// while nothing else happens in between. A host's assignment of the text is a step of its own once there is history
/// to undo past it (it holds only the part that changed), and seeds the editor silently before there is.
/// </para>
/// <para>
/// <b>Lines are logical until a layout is set.</b> <see cref="LineCount"/>, <see cref="Line"/> and
/// <see cref="Column"/> always count the runs between <c>'\n'</c>. Home, End, Up, Down, PageUp and PageDown
/// follow them too, until the paint hands over a <see cref="TextEditorLayout"/> (<see cref="SetLayout"/>);
/// from then on they follow its visual lines, with an x that Up and Down keep, and <see cref="ScrollOffsetY"/>
/// is kept so the caret's line is in view.
/// </para>
/// </remarks>
public class TextEditorState : TextInputState
{
    /// <summary>How many undo steps are kept; the oldest is dropped past it.</summary>
    public const int HistoryLimit = 200;

    /// <summary>How far past a position a grapheme cluster is looked for; a longer cluster is stepped in pieces.</summary>
    private const int ClusterReach = 256;

    private enum EditKind { None, Typing, Backspacing, Deleting, Other }

    /// <summary>One replace: at <see cref="Offset"/>, <see cref="Removed"/> became <see cref="Inserted"/>.</summary>
    private sealed class Edit(int offset, string removed, string inserted)
    {
        public int Offset = offset;
        public readonly StringBuilder Removed = new(removed);
        public readonly StringBuilder Inserted = new(inserted);
    }

    /// <summary>An undo step: its edits in the order they were made, and the caret and anchor either side.</summary>
    private sealed class Step
    {
        public required List<Edit> Edits;
        public int CaretBefore;
        public int AnchorBefore;
        public int CaretAfter;
        public int AnchorAfter;
    }

    private readonly List<Step> _undo = [];
    private readonly List<Step> _redo = [];

    // What the last edit was and the buffer version it left, so a run of the same kind coalesces into one undo step
    // only while nothing else -- a motion, a click, a host assigning Text -- has happened in between.
    private EditKind _lastEdit = EditKind.None;
    private long _versionAfterLastEdit = -1;
    private int _caretAfterLastEdit = -1;

    // The column Up and Down keep while they cross shorter lines; -1 when no vertical run is in progress.
    private int _preferredColumn = -1;

    // The same, as an x in the visual layout, which is what wrapped lines keep.
    private float _preferredX = -1f;

    private TextEditorLayout? _layout;

    // A layout of a string the paint handed over is of the buffer version it matched when it was set; -1 when it matched none.
    private long _stringLayoutVersion = -1;

    private string _textCache = "";
    private long _textCacheVersion = -1;
    private char[] _scratch = new char[ClusterReach];

    private readonly List<ReadOnlyRange> _readOnly = [];

    /// <summary>
    /// The document. Read a large one here, by line (<see cref="TextBuffer.GetLine"/>) or range
    /// (<see cref="TextBuffer.GetText"/>), follow its edits through <see cref="TextBuffer.Changed"/>, and keep places in
    /// it with <see cref="TextBuffer.AddMark"/>. Edit it through this state, so the caret, the read-only ranges and the
    /// undo history follow: an edit made on the buffer directly is not in the history.
    /// </summary>
    public TextBuffer Buffer { get; } = new();

    /// <summary>
    /// Raised when an edit is refused because it would change a read-only range (<see cref="AddReadOnlyRange"/>), with
    /// the offset and length of the edit, so a host can say why nothing happened.
    /// </summary>
    public event Action<int, int>? EditRefused;

    /// <inheritdoc/>
    public override bool IsMultiLine => true;

    /// <summary>
    /// The chord that commits, since Enter does not. Ctrl+Enter by default. A chat box that sends on Enter
    /// and breaks the line on Shift+Enter sets <c>new KeyChord(InputKey.Enter)</c>. Matched exactly,
    /// modifiers included, by <see cref="TextInputInteraction.HandleKey"/>; any other Enter inserts a line
    /// break, Ctrl+Enter among them when it is not the chord.
    /// </summary>
    public KeyChord CommitChord { get; set; } = new(InputKey.Enter, InputModifier.Ctrl);

    /// <summary>
    /// How many lines PageUp and PageDown move while the box is not bounded (<see cref="MaxLines"/>) or has
    /// no layout yet; once it has both, they move the box's <see cref="VisibleLines"/>.
    /// </summary>
    public int PageLines { get; set; } = 10;

    /// <summary>The fewest lines the box shows, however little text there is. At least 1.</summary>
    public int MinLines { get; set; } = 1;

    /// <summary>
    /// The most lines the box shows. The box grows with its content up to this and then scrolls
    /// (<see cref="ScrollOffsetY"/>); unbounded by default, so the box never scrolls. Bound it for a large document:
    /// an unbounded box is as tall as all of its lines, and has to lay all of them out to know how tall that is.
    /// </summary>
    public int MaxLines { get; set; } = int.MaxValue;

    /// <summary>
    /// How far the content is slid up in the box, in layout units, so the caret's line stays in view. Kept by
    /// the state after every edit and motion; zero until a layout is set and while the text fits.
    /// </summary>
    public float ScrollOffsetY { get; internal set; }

    /// <summary>
    /// The wrapped layout the paint last built, or null before there is one; every vertical motion and the
    /// scroll follow it, and fall back to logical lines without it. Always of the current text: one built for
    /// older text is laid out again with the same width and measure on the way out (lazily, so only the lines
    /// asked about are wrapped).
    /// </summary>
    public TextEditorLayout? VisualLayout
    {
        get
        {
            if (_layout is not null && LayoutVersion(_layout) != Buffer.Version)
            {
                _layout = _layout.WithBuffer(Buffer);
            }

            return _layout;
        }
    }

    /// <summary>
    /// The height of the text area the paint last drew into, or zero before one has. The paint is the authority
    /// on how tall the box is -- a parent may arrange it shorter than its content asked for -- and the scroll that
    /// keeps the caret in view has to be of the box that is on screen, not of the one the content would like.
    /// </summary>
    internal float PaintedViewportHeight { get; set; }

    /// <summary>What the paint last laid the text out with (face, size, fallback chain), so a frame that changed none of it reuses the wrap.</summary>
    internal (string Font, float Size, object? Fallback)? PaintKey { get; set; }

    /// <summary>
    /// The lines the box shows now: the painted box's once there is one, otherwise its content's, within
    /// <see cref="MinLines"/> and <see cref="MaxLines"/>.
    /// </summary>
    public int VisibleLines => PaintedViewportHeight > 0f && VisualLayout is { } painted
        ? Math.Max(1, (int)Math.Floor(PaintedViewportHeight / painted.LineHeight + 1e-3f))
        : VisualLayout?.VisibleLines(MinLines, MaxLines) ?? Math.Max(1, Math.Min(LineCount, MaxLines));

    /// <summary>The box's height in layout units, or zero before a layout is set.</summary>
    public float ViewportHeight => PaintedViewportHeight > 0f
        ? PaintedViewportHeight
        : VisualLayout?.ViewportHeight(MinLines, MaxLines) ?? 0f;

    private ListScrollController? _wheel;
    private bool _syncingWheel;

    /// <summary>
    /// The controller the wheel is delivered to while the text overflows its box, bound by the paint and null
    /// before one. Counts in pixels, so <see cref="ScrollOffsetY"/> and its offset are the same number; a wheel
    /// notch moves three lines.
    /// </summary>
    internal ListScrollController? WheelScroll => _wheel;

    /// <summary>States where the box is this frame and how tall its text is, and keeps the controller's offset and <see cref="ScrollOffsetY"/> one number.</summary>
    internal ListScrollController BindWheel(RectF32 viewport, float contentHeight, float lineHeight, DesignScale scale)
    {
        if (_wheel is null)
        {
            _wheel = new ListScrollController { Mode = ScrollBarMode.None, WheelStepAtoms = 3f };
            _wheel.Changed += () =>
            {
                // A wheel notch moved the controller; the state follows. The paint's own write to it is not a notch.
                if (!_syncingWheel)
                {
                    ScrollOffsetY = _wheel.Offset;
                }
            };
        }

        _wheel.LineExtentPx = lineHeight;
        _wheel.SetExtent(viewport, 1f, (int)Math.Ceiling(contentHeight), scale);
        var want = (int)MathF.Round(ScrollOffsetY);
        if (_wheel.AtomOffset != want)
        {
            _syncingWheel = true;
            try
            {
                _wheel.AtomOffset = want;
            }
            finally
            {
                _syncingWheel = false;
            }
        }

        return _wheel;
    }

    /// <summary>
    /// Hands the state the layout the paint just built. A new width or text brings the caret back into view;
    /// the same layout again only holds the scroll inside its range, so a scroll the host moved is not undone
    /// by the next frame.
    /// </summary>
    public void SetLayout(TextEditorLayout? layout)
    {
        var previous = _layout;
        var previousVersion = previous is null ? -2 : LayoutVersion(previous);
        if (layout is not null && layout.Buffer is null)
        {
            // A layout of a string is of this text only if it says the same; it is compared once, here.
            _stringLayoutVersion = string.Equals(layout.Text, Text, StringComparison.Ordinal) ? Buffer.Version : -1;
        }

        var changed = layout is null || previous is null || layout.Width != previous.Width
            || layout.LineHeight != previous.LineHeight
            || LayoutVersion(layout) != previousVersion;
        _layout = layout;
        if (layout is null)
        {
            ScrollOffsetY = 0f;
        }
        else if (changed)
        {
            KeepCaretInView();
        }
        else
        {
            ScrollOffsetY = Math.Clamp(ScrollOffsetY, 0f, VisualLayout!.MaxScroll(ViewportHeight));
        }
    }

    /// <summary>The buffer version a layout is of: its own for a layout of this buffer, the one it matched for a layout of a string.</summary>
    private long LayoutVersion(TextEditorLayout layout)
        => layout.Buffer is null ? _stringLayoutVersion : ReferenceEquals(layout.Buffer, Buffer) ? layout.BufferVersion : -1;

    /// <summary>
    /// The caret index under a point in the box (its top-left is the origin), the scroll added. Null before a
    /// layout is set, when the host has only the single-line hit test to ask.
    /// </summary>
    public int? CaretIndexAt(float x, float y) => VisualLayout?.CaretIndexAt(x, y + ScrollOffsetY);

    /// <summary>Whether <see cref="Undo"/> has a step to take.</summary>
    public bool CanUndo => _undo.Count > 0;

    /// <summary>Whether <see cref="Redo"/> has a step to take.</summary>
    public bool CanRedo => _redo.Count > 0;

    /// <summary>Bytes the undo and redo history hold, the text of its edits counted at two per unit; for tests and measurement.</summary>
    internal long HistoryBytes
    {
        get
        {
            long bytes = 0;
            foreach (var list in new[] { _undo, _redo })
            {
                foreach (var step in list)
                {
                    bytes += 64;
                    foreach (var edit in step.Edits)
                    {
                        bytes += 96 + 2L * (edit.Removed.Capacity + edit.Inserted.Capacity);
                    }
                }
            }

            return bytes;
        }
    }

    /// <summary>The number of logical lines; an empty text is one empty line.</summary>
    public int LineCount => Buffer.LineCount;

    /// <summary>The caret's logical line, zero-based.</summary>
    public int Line => Buffer.LineOf(Math.Clamp(CursorPos, 0, Buffer.Length));

    /// <summary>The caret's column in its logical line, zero-based, counted in grapheme clusters.</summary>
    public int Column => ColumnOf(Math.Clamp(CursorPos, 0, Buffer.Length));

    /// <summary>
    /// The text index of (<paramref name="line"/>, <paramref name="column"/>), both clamped into the text:
    /// a line past the last is the last, a column past the end of its line is the end of it.
    /// </summary>
    public int IndexOf(int line, int column)
    {
        line = Math.Clamp(line, 0, LineCount - 1);
        var start = Buffer.LineStart(line);
        var span = Window(start, Buffer.LineEnd(line));
        var index = 0;
        for (var col = 0; col < column && index < span.Length; col++)
        {
            index += ClusterLength(span, index);
        }

        return start + Math.Min(index, span.Length);
    }

    /// <summary>
    /// Puts the caret at (<paramref name="line"/>, <paramref name="column"/>), clamped as
    /// <see cref="IndexOf"/> clamps it. Like <see cref="MoveCaretTo"/>, <paramref name="extend"/> grows the
    /// selection from where the caret was.
    /// </summary>
    public void SetCaret(int line, int column, bool extend = false) => MoveCaretTo(IndexOf(line, column), extend);

    /// <summary>
    /// Selects the whole logical line <paramref name="index"/> is on, without its line break: what a triple
    /// click means in a box of lines, where selecting everything would be a Ctrl+A with extra steps.
    /// </summary>
    public void SelectLineAt(int index)
    {
        ClampToText();
        var line = Buffer.LineOf(Math.Clamp(index, 0, Buffer.Length));
        Select(Buffer.LineStart(line), Buffer.LineEnd(line));
    }

    /// <inheritdoc/>
    /// <remarks>
    /// What a double click means in a box of lines. The word is found in whole grapheme clusters, so an emoji
    /// is selected whole and a letter keeps its combining mark, and a line break is never part of it: a click
    /// past the end of a line selects the last cluster on it, and a click on an empty line selects nothing and
    /// only places the caret, so typing over the selection cannot join two lines.
    /// </remarks>
    public override void SelectWordAt(int position)
    {
        ClampToText();
        var length = Buffer.Length;
        if (length == 0)
        {
            return;
        }

        if (IsMasked)
        {
            SelectAll();
            return;
        }

        position = Math.Clamp(position, 0, length);
        var atLineEnd = position == length || Buffer[position] == '\n';
        if (atLineEnd && (position == 0 || Buffer[position - 1] == '\n'))
        {
            // An empty line: there is no word to take, and the break must not be selected.
            MoveCaretTo(position);
            return;
        }

        var start = atLineEnd ? PreviousBoundary(position) : SnapToBoundary(position, -1);
        var end = NextBoundary(start);
        if (IsWordAt(start))
        {
            while (start > 0 && Buffer[start - 1] != '\n')
            {
                var before = PreviousBoundary(start);
                if (!IsWordAt(before))
                {
                    break;
                }

                start = before;
            }

            while (end < length && IsWordAt(end))
            {
                end = NextBoundary(end);
            }
        }

        Select(start, end);
    }

    /// <summary>Whether the cluster starting at <paramref name="index"/> is a word's: its first code point is a letter, digit, <c>_</c>, <c>-</c> or a mark.</summary>
    private bool IsWordAt(int index)
    {
        var span = Window(index, Math.Min(Buffer.Length, index + 2));
        Rune.DecodeFromUtf16(span, out var rune, out _);
        return Rune.IsLetterOrDigit(rune) || span[0] is '_' or '-'
            || Rune.GetUnicodeCategory(rune)
                is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark;
    }

    /// <summary>The text of the logical line <paramref name="line"/>, without its line break.</summary>
    public string GetLine(int line) => Buffer.GetLine(Math.Clamp(line, 0, LineCount - 1));

    /// <inheritdoc/>
    /// <remarks>
    /// The index is moved to a grapheme boundary (down, when it falls inside a cluster), so a click or a
    /// host's own index cannot leave the caret inside one.
    /// </remarks>
    public override void MoveCaretTo(int index, bool extend = false)
    {
        ClampToText();
        base.MoveCaretTo(index, extend);
        CursorPos = SnapToBoundary(CursorPos, -1);
        _preferredColumn = -1;
        _preferredX = -1f;
        EndRun();
        KeepCaretInView();
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Normalises CRLF and a lone CR to <c>'\n'</c> and keeps every line break, which is what a paste needs.
    /// One typed grapheme coalesces with the typing around it into a single undo step; anything longer, a
    /// replaced selection or a line break is a step of its own.
    /// </remarks>
    public override void InsertText(string input) => Insert(input, mayCoalesce: true);

    /// <inheritdoc/>
    /// <remarks>A paste is a step of its own even when it is one grapheme long: it never joins the typing around it.</remarks>
    internal override void InsertPastedText(string input) => Insert(input, mayCoalesce: false);

    private void Insert(string input, bool mayCoalesce)
    {
        if (string.IsNullOrEmpty(input))
        {
            return;
        }

        input = TextBuffer.Normalize(input);
        ClampToText();

        var typed = mayCoalesce && !HasSelection && input != "\n" && input.Length <= 2 && IsOneGrapheme(input);
        ReplaceSelection(input, typed ? EditKind.Typing : EditKind.Other);
        IsCommitted = false;
        IsCancelled = false;
        _preferredColumn = -1;
        _preferredX = -1f;
        KeepCaretInView();
    }

    /// <summary>
    /// Replaces the <paramref name="length"/> units from <paramref name="start"/> with <paramref name="text"/> as one
    /// undo step, and puts the caret after what was put there: an edit a host makes on the user's behalf (a template,
    /// a completion). Refused, returning false, where it would change a read-only range.
    /// </summary>
    public bool ReplaceRange(int start, int length, string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        ClampToText();
        if (start < 0 || length < 0 || start > Buffer.Length - length)
        {
            throw new ArgumentOutOfRangeException(nameof(start), $"{start}+{length} is outside 0..{Buffer.Length}");
        }

        text = TextBuffer.Normalize(text);
        var done = Apply(start, length, text, EditKind.Other, start + text.Length);
        _preferredColumn = -1;
        _preferredX = -1f;
        KeepCaretInView();
        return done;
    }

    /// <summary>
    /// What a chord means to this editor: <see cref="TextInputKey.Commit"/> for <see cref="CommitChord"/>
    /// exactly; the keys only a box of lines has (Up, Down, the Page keys, Ctrl+Home/End, undo and redo); and
    /// otherwise the single-line mapping, in which Ctrl+Enter that is not the chord is only an Enter. Kept
    /// here rather than in <see cref="InputKeyExtensions.ToTextInputKey"/> so a single-line field's mapping
    /// does not change under hosts that call that directly.
    /// </summary>
    internal TextInputKey? KeyFor(InputKey key, InputModifier modifiers)
    {
        if (key == CommitChord.Key && modifiers == CommitChord.Modifiers)
        {
            return TextInputKey.Commit;
        }

        var ctrl = (modifiers & InputModifier.Ctrl) != 0;
        var shift = (modifiers & InputModifier.Shift) != 0;
        return key switch
        {
            InputKey.Z when ctrl && shift => TextInputKey.Redo,
            InputKey.Z when ctrl => TextInputKey.Undo,
            InputKey.Y when ctrl => TextInputKey.Redo,
            InputKey.Home when ctrl => TextInputKey.DocumentStart,
            InputKey.End when ctrl => TextInputKey.DocumentEnd,
            InputKey.Up => TextInputKey.Up,
            InputKey.Down => TextInputKey.Down,
            InputKey.PageUp => TextInputKey.PageUp,
            InputKey.PageDown => TextInputKey.PageDown,
            _ => key.ToTextInputKey(modifiers)
        };
    }

    /// <inheritdoc/>
    public override bool HandleKey(TextInputKey key, bool extend = false)
    {
        ClampToText();
        var vertical = false;
        var handled = true;

        switch (key)
        {
            case TextInputKey.Backspace:
                Delete(-1, EditKind.Backspacing, wordwise: false);
                break;

            case TextInputKey.Delete:
                Delete(1, EditKind.Deleting, wordwise: false);
                break;

            case TextInputKey.WordBackspace:
                Delete(-1, EditKind.Other, wordwise: true);
                break;

            case TextInputKey.Enter:
                ReplaceSelection("\n", EditKind.Other);
                break;

            case TextInputKey.Left:
                if (HasSelection && !extend)
                {
                    Move(SelectionStart, extend: false);
                }
                else
                {
                    Move(PreviousBoundary(CursorPos), extend);
                }
                break;

            case TextInputKey.Right:
                if (HasSelection && !extend)
                {
                    Move(SelectionEnd, extend: false);
                }
                else
                {
                    Move(NextBoundary(CursorPos), extend);
                }
                break;

            case TextInputKey.WordLeft:
                Move(WordBoundary(CursorPos, -1), extend);
                break;

            case TextInputKey.WordRight:
                Move(WordBoundary(CursorPos, 1), extend);
                break;

            case TextInputKey.Home:
                Move(VisualLayout?.Home(CursorPos) ?? Buffer.LineStart(Line), extend);
                break;

            case TextInputKey.End:
                Move(VisualLayout?.End(CursorPos) ?? Buffer.LineEnd(Line), extend);
                break;

            case TextInputKey.DocumentStart:
                Move(0, extend);
                break;

            case TextInputKey.DocumentEnd:
                Move(Buffer.Length, extend);
                break;

            case TextInputKey.Up:
                vertical = true;
                MoveLines(-1, extend);
                break;

            case TextInputKey.Down:
                vertical = true;
                MoveLines(1, extend);
                break;

            case TextInputKey.PageUp:
                vertical = true;
                MoveLines(-PageStep, extend);
                break;

            case TextInputKey.PageDown:
                vertical = true;
                MoveLines(PageStep, extend);
                break;

            case TextInputKey.Undo:
                Undo();
                break;

            case TextInputKey.Redo:
                Redo();
                break;

            case TextInputKey.Commit:
                EndRun();
                SelectionAnchor = -1;
                IsCommitted = true;
                break;

            case TextInputKey.Escape:
                EndRun();
                SelectionAnchor = -1;
                IsCancelled = true;
                break;

            case TextInputKey.SelectAll:
                SelectAll();
                EndRun();
                break;

            case TextInputKey.Paste:
            case TextInputKey.Copy:
            case TextInputKey.Cut:
                // The clipboard is the host's; consumed here, as the single-line field does.
                break;

            default:
                handled = false;
                break;
        }

        if (!vertical)
        {
            _preferredColumn = -1;
            _preferredX = -1f;
        }

        KeepCaretInView();
        return handled;
    }

    /// <summary>
    /// Undoes the last edit step, restoring its text, caret and selection. Returns false when there is none.
    /// </summary>
    public bool Undo()
    {
        if (_undo.Count == 0)
        {
            return false;
        }

        var step = _undo[^1];
        _undo.RemoveAt(_undo.Count - 1);

        // Redo comes back to where the caret is now, as the snapshot it replaces did.
        step.CaretAfter = CursorPos;
        step.AnchorAfter = SelectionAnchor;
        for (var i = step.Edits.Count - 1; i >= 0; i--)
        {
            var edit = step.Edits[i];
            Buffer.Replace(edit.Offset, edit.Inserted.Length, edit.Removed.ToString());
        }

        Restore(step.CaretBefore, step.AnchorBefore);
        _redo.Add(step);
        KeepCaretInView();
        return true;
    }

    /// <summary>Redoes the step <see cref="Undo"/> took back. Returns false when there is none.</summary>
    public bool Redo()
    {
        if (_redo.Count == 0)
        {
            return false;
        }

        var step = _redo[^1];
        _redo.RemoveAt(_redo.Count - 1);
        step.CaretBefore = CursorPos;
        step.AnchorBefore = SelectionAnchor;
        foreach (var edit in step.Edits)
        {
            Buffer.Replace(edit.Offset, edit.Removed.Length, edit.Inserted.ToString());
        }

        Restore(step.CaretAfter, step.AnchorAfter);
        _undo.Add(step);
        KeepCaretInView();
        return true;
    }

    /// <inheritdoc/>
    /// <remarks>Also forgets the undo history: a cleared editor is a new document.</remarks>
    public override void Clear()
    {
        _undo.Clear();
        _redo.Clear();
        base.Clear();
        EndRun();
        ScrollOffsetY = 0f;
    }

    // ---- The text ---------------------------------------------------------------------------------

    /// <inheritdoc/>
    private protected override string GetText()
    {
        if (_textCacheVersion != Buffer.Version)
        {
            _textCache = Buffer.ToString();
            _textCacheVersion = Buffer.Version;
        }

        return _textCache;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Only the part that changed is replaced (the common start and end are kept), so marks keep their places and the
    /// history holds the change, not the document. Before there is history this seeds the editor silently, loading an
    /// empty buffer without a copy.
    /// </remarks>
    private protected override void SetText(string value)
    {
        value = TextBuffer.Normalize(value);
        EndRun();
        if (Buffer.Length == 0 && value.Length == 0)
        {
            return;
        }

        if (_undo.Count == 0 && (Buffer.Length == 0 || Buffer.Marks.Count == 0))
        {
            _redo.Clear();
            Buffer.Reset(value);
            return;
        }

        var oldLength = Buffer.Length;
        var prefix = 0;
        var most = Math.Min(oldLength, value.Length);
        while (prefix < most && Buffer[prefix] == value[prefix])
        {
            prefix++;
        }

        var suffix = 0;
        while (suffix < most - prefix && Buffer[oldLength - 1 - suffix] == value[value.Length - 1 - suffix])
        {
            suffix++;
        }

        var removedLength = oldLength - prefix - suffix;
        var inserted = value.Substring(prefix, value.Length - prefix - suffix);
        if (removedLength == 0 && inserted.Length == 0)
        {
            return;
        }

        var removed = Buffer.Replace(prefix, removedLength, inserted);
        _redo.Clear();
        if (_undo.Count > 0)
        {
            Push(new Step
            {
                Edits = [new Edit(prefix, removed, inserted)],
                CaretBefore = CursorPos,
                AnchorBefore = SelectionAnchor,
                CaretAfter = CursorPos,
                AnchorAfter = SelectionAnchor,
            });
        }
    }

    /// <inheritdoc/>
    internal override int TextLength => Buffer.Length;

    /// <inheritdoc/>
    internal override long TextVersion => Buffer.Version;

    /// <inheritdoc/>
    internal override string SelectedText
    {
        get
        {
            var start = Math.Clamp(SelectionStart, 0, Buffer.Length);
            var end = Math.Clamp(SelectionEnd, start, Buffer.Length);
            return Buffer.GetText(start, end - start);
        }
    }

    /// <summary>
    /// <see cref="TextInputState.Text"/> is a plain settable property, so a host can shorten it under a
    /// caret; every operation starts by pulling caret and anchor back inside what is there.
    /// </summary>
    private void ClampToText()
    {
        CursorPos = Math.Clamp(CursorPos, 0, Buffer.Length);
        if (SelectionAnchor > Buffer.Length)
        {
            SelectionAnchor = Buffer.Length;
        }
    }

    /// <summary>The units <c>[start, end)</c>, read into a scratch array valid until the next read.</summary>
    private ReadOnlySpan<char> Window(int start, int end)
    {
        var length = Math.Max(0, end - start);
        if (_scratch.Length < length)
        {
            _scratch = new char[Math.Max(length, _scratch.Length * 2)];
        }

        var span = _scratch.AsSpan(0, length);
        Buffer.CopyTo(start, span);
        return span;
    }

    // ---- Read-only ranges -----------------------------------------------------------------------

    /// <summary>
    /// Makes <c>[start, end)</c> read-only: an edit that would change any of it is refused (<see cref="EditRefused"/>),
    /// while typing at either edge goes outside it. The range keeps to its text across edits around it. A notebook
    /// cell's frame, a prompt's fixed part. Undo and redo, and a host's assignment of the text, are not refused.
    /// </summary>
    public ReadOnlyRange AddReadOnlyRange(int start, int end)
    {
        if (start < 0 || end > Buffer.Length || start >= end)
        {
            throw new ArgumentOutOfRangeException(nameof(start), $"[{start}, {end}) is not a non-empty range inside 0..{Buffer.Length}");
        }

        var range = new ReadOnlyRange(Buffer.AddMark(start, MarkSide.Right), Buffer.AddMark(end, MarkSide.Left));
        _readOnly.Add(range);
        return range;
    }

    /// <summary>Makes <paramref name="range"/> editable again. False when it was not this editor's or already removed.</summary>
    public bool RemoveReadOnlyRange(ReadOnlyRange range)
    {
        ArgumentNullException.ThrowIfNull(range);
        if (!_readOnly.Remove(range))
        {
            return false;
        }

        Buffer.RemoveMark(range.StartMark);
        Buffer.RemoveMark(range.EndMark);
        return true;
    }

    /// <summary>The read-only ranges, in the order they were added.</summary>
    public IReadOnlyList<ReadOnlyRange> ReadOnlyRanges => _readOnly;

    /// <summary>
    /// Whether replacing <paramref name="length"/> units at <paramref name="offset"/> would change a read-only range: a
    /// removal that takes any of it, or an insert strictly inside it.
    /// </summary>
    public bool IsReadOnly(int offset, int length)
    {
        foreach (var range in _readOnly)
        {
            var touches = length > 0
                ? offset < range.End && offset + length > range.Start
                : offset > range.Start && offset < range.End;
            if (touches)
            {
                return true;
            }
        }

        return false;
    }

    // ---- Find and replace -----------------------------------------------------------------------

    /// <summary>
    /// Selects the next occurrence of <paramref name="value"/> after the selection (or the caret), wrapping past the
    /// end to the start. False, and nothing selected, when there is none.
    /// </summary>
    public bool FindNext(string value, bool matchCase = false)
    {
        if (string.IsNullOrEmpty(value))
        {
            return false;
        }

        ClampToText();
        var comparison = matchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        var at = Buffer.IndexOf(value, HasSelection ? SelectionEnd : CursorPos, comparison);
        if (at < 0)
        {
            at = Buffer.IndexOf(value, 0, comparison);
        }

        if (at < 0)
        {
            return false;
        }

        Select(at, at + value.Length);
        return true;
    }

    /// <summary>
    /// Selects the occurrence of <paramref name="value"/> before the selection (or the caret), wrapping past the start
    /// to the end. False, and nothing selected, when there is none.
    /// </summary>
    public bool FindPrevious(string value, bool matchCase = false)
    {
        if (string.IsNullOrEmpty(value))
        {
            return false;
        }

        ClampToText();
        var comparison = matchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        var at = Buffer.LastIndexOf(value, HasSelection ? SelectionStart : CursorPos, comparison);
        if (at < 0)
        {
            at = Buffer.LastIndexOf(value, Buffer.Length, comparison);
        }

        if (at < 0)
        {
            return false;
        }

        Select(at, at + value.Length);
        return true;
    }

    /// <summary>
    /// When the selection is an occurrence of <paramref name="value"/>, replaces it with <paramref name="replacement"/>
    /// (one undo step, refused in a read-only range); then selects the next occurrence. False when there is none.
    /// </summary>
    public bool ReplaceNext(string value, string replacement, bool matchCase = false)
    {
        ArgumentNullException.ThrowIfNull(replacement);
        if (string.IsNullOrEmpty(value))
        {
            return false;
        }

        ClampToText();
        var comparison = matchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        if (HasSelection && SelectionEnd - SelectionStart == value.Length
            && string.Equals(SelectedText, value, comparison))
        {
            replacement = TextBuffer.Normalize(replacement);
            var start = SelectionStart;
            if (Apply(start, value.Length, replacement, EditKind.Other, start + replacement.Length))
            {
                // Found again from after the replacement, so a replacement that holds the value is not found inside itself.
                CursorPos = start + replacement.Length;
            }
        }

        return FindNext(value, matchCase);
    }

    /// <summary>
    /// Replaces every occurrence of <paramref name="value"/> with <paramref name="replacement"/>, as one undo step,
    /// leaving those in a read-only range alone. Returns how many were replaced.
    /// </summary>
    public int ReplaceAll(string value, string replacement, bool matchCase = false)
    {
        ArgumentNullException.ThrowIfNull(replacement);
        if (string.IsNullOrEmpty(value))
        {
            return 0;
        }

        ClampToText();
        replacement = TextBuffer.Normalize(replacement);
        var comparison = matchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        var matches = new List<int>();
        for (var at = Buffer.IndexOf(value, 0, comparison); at >= 0; at = Buffer.IndexOf(value, at + value.Length, comparison))
        {
            if (!IsReadOnly(at, value.Length))
            {
                matches.Add(at);
            }

            if (at + value.Length > Buffer.Length)
            {
                break;
            }
        }

        if (matches.Count == 0)
        {
            return 0;
        }

        // From the last to the first, so every match found in the text before is still where it was found.
        var step = new Step { Edits = new List<Edit>(matches.Count), CaretBefore = CursorPos, AnchorBefore = SelectionAnchor };
        for (var i = matches.Count - 1; i >= 0; i--)
        {
            var removed = Buffer.Replace(matches[i], value.Length, replacement);
            step.Edits.Add(new Edit(matches[i], removed, replacement));
        }

        SelectionAnchor = -1;
        CursorPos = Math.Clamp(CursorPos, 0, Buffer.Length);
        CursorPos = SnapToBoundary(CursorPos, -1);
        step.CaretAfter = CursorPos;
        step.AnchorAfter = -1;
        Push(step);
        _redo.Clear();
        EndRun();
        KeepCaretInView();
        return matches.Count;
    }

    // ---- Lines and graphemes ---------------------------------------------------------------------

    private static int ClusterLength(ReadOnlySpan<char> span, int index)
        => Math.Max(1, StringInfo.GetNextTextElementLength(span[index..]));

    private int ColumnOf(int index)
    {
        var line = Buffer.LineOf(index);
        var start = Buffer.LineStart(line);
        var span = Window(start, Math.Min(Buffer.LineEnd(line), index + ClusterReach));
        var column = 0;
        for (var i = 0; i < index - start; i += ClusterLength(span, i))
        {
            column++;
        }

        return column;
    }

    /// <summary>The grapheme boundary after <paramref name="index"/>; a line break is a step of its own.</summary>
    private int NextBoundary(int index)
    {
        var length = Buffer.Length;
        if (index >= length)
        {
            return length;
        }

        var end = Buffer.LineEnd(Buffer.LineOf(index));
        if (index >= end)
        {
            return index + 1;
        }

        return index + ClusterLength(Window(index, Math.Min(end, index + ClusterReach)), 0);
    }

    /// <summary>The grapheme boundary before <paramref name="index"/>.</summary>
    private int PreviousBoundary(int index)
    {
        if (index <= 0)
        {
            return 0;
        }

        var lineStart = Buffer.LineStart(Buffer.LineOf(index));
        if (lineStart == index)
        {
            // Just after a line break: the break is the one cluster before.
            return index - 1;
        }

        return SnapToBoundary(index - 1, -1, lineStart);
    }

    /// <summary>
    /// <paramref name="index"/> itself when it is a grapheme boundary, otherwise the boundary of its cluster
    /// in <paramref name="direction"/> (negative: its start, else its end). Scans from the line start, since
    /// a boundary cannot depend on what lies before a line break.
    /// </summary>
    private int SnapToBoundary(int index, int direction, int lineStart = -1)
    {
        index = Math.Clamp(index, 0, Buffer.Length);
        if (index == 0 || index == Buffer.Length)
        {
            return index;
        }

        var line = Buffer.LineOf(index);
        var from = lineStart >= 0 ? lineStart : Buffer.LineStart(line);
        var span = Window(from, Math.Min(Buffer.LineEnd(line), index + ClusterReach));
        var target = index - from;
        var pos = 0;
        while (pos < target)
        {
            var next = pos + ClusterLength(span, pos);
            if (next > target)
            {
                return from + (direction < 0 ? pos : next);
            }

            pos = next;
        }

        return index;
    }

    private static bool IsOneGrapheme(string s) => StringInfo.GetNextTextElementLength(s) == s.Length;

    // ---- Words (the single-line field's, over lines) ---------------------------------------------

    private int WordBoundary(int from, int direction)
    {
        var length = Buffer.Length;
        var index = Math.Clamp(from, 0, length);

        if (direction < 0)
        {
            while (index > 0 && !IsWordChar(Buffer[index - 1]))
            {
                index--;
            }

            while (index > 0 && IsWordChar(Buffer[index - 1]))
            {
                index--;
            }
        }
        else
        {
            while (index < length && IsWordChar(Buffer[index]))
            {
                index++;
            }

            while (index < length && !IsWordChar(Buffer[index]))
            {
                index++;
            }
        }

        return SnapToBoundary(index, direction);
    }

    // The single-line field's word, plus the marks that belong to a letter so a combining accent is not a gap.
    private static bool IsWordChar(char c) => char.IsLetterOrDigit(c) || c == '_' || c == '-'
        || char.GetUnicodeCategory(c) is UnicodeCategory.NonSpacingMark
            or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark;

    // ---- Motion and edits ------------------------------------------------------------------------

    /// <summary>Moves the caret to <paramref name="index"/>, growing the selection from where it was when extending.</summary>
    private void Move(int index, bool extend)
    {
        if (extend)
        {
            if (SelectionAnchor < 0)
            {
                SelectionAnchor = CursorPos;
            }
        }
        else
        {
            SelectionAnchor = -1;
        }

        CursorPos = Math.Clamp(index, 0, Buffer.Length);
        EndRun();
    }

    /// <summary>Selects <c>[start, end)</c> with the caret at the end, ending any run, and scrolls it into view.</summary>
    private void Select(int start, int end)
    {
        SelectionAnchor = start;
        CursorPos = end;
        _preferredColumn = -1;
        _preferredX = -1f;
        EndRun();
        KeepCaretInView();
    }

    /// <summary>How far PageUp and PageDown move: the box's lines once it is bounded, else <see cref="PageLines"/>.</summary>
    private int PageStep => Math.Max(1, MaxLines < int.MaxValue && VisualLayout is not null ? VisibleLines : PageLines);

    /// <summary>Scrolls the least that shows the caret's visual line, and holds the offset inside the content.</summary>
    private void KeepCaretInView()
    {
        if (VisualLayout is not { } layout)
        {
            return;
        }

        var caret = Math.Clamp(CursorPos, 0, Buffer.Length);
        ScrollOffsetY = layout.RevealLine(layout.LineOf(caret), ScrollOffsetY, ViewportHeight);
    }

    private void MoveLines(int delta, bool extend)
    {
        if (VisualLayout is { } layout)
        {
            // Wrapped lines keep an x, not a column: the characters differ in width, so the same column on the
            // next row is not the same place under the caret.
            if (_preferredX < 0f)
            {
                _preferredX = layout.XOf(CursorPos);
            }

            Move(layout.MoveVertically(CursorPos, delta, _preferredX), extend);
            return;
        }

        var line = Line;
        if (_preferredColumn < 0)
        {
            _preferredColumn = Column;
        }

        var target = line + delta;
        if (target < 0)
        {
            Move(0, extend);
        }
        else if (target >= LineCount)
        {
            Move(Buffer.Length, extend);
        }
        else
        {
            Move(IndexOf(target, _preferredColumn), extend);
        }
    }

    /// <summary>
    /// Backspace, Delete and the word backspace: the selection if there is one, otherwise a cluster (or a
    /// word) on <paramref name="direction"/>'s side of the caret.
    /// </summary>
    private void Delete(int direction, EditKind kind, bool wordwise)
    {
        if (!HasSelection)
        {
            SelectionAnchor = -1;               // an anchor collapsed onto the caret
            var cursor = Math.Clamp(CursorPos, 0, Buffer.Length);
            var edge = wordwise
                ? WordBoundary(cursor, direction)
                : direction < 0 ? PreviousBoundary(cursor) : NextBoundary(cursor);
            if (edge == cursor)
            {
                return;
            }

            var start = Math.Min(edge, cursor);
            Apply(start, Math.Abs(edge - cursor), "", kind, start);
            return;
        }

        Apply(SelectionStart, SelectionEnd - SelectionStart, "", EditKind.Other, SelectionStart);
    }

    /// <summary>Replaces the selection, or inserts at the caret when there is none, as an edit of <paramref name="kind"/>.</summary>
    private void ReplaceSelection(string input, EditKind kind)
    {
        var start = HasSelection ? SelectionStart : Math.Clamp(CursorPos, 0, Buffer.Length);
        var length = HasSelection ? SelectionEnd - SelectionStart : 0;
        Apply(start, length, input, kind, start + input.Length);
    }

    /// <summary>
    /// The one way the user's edits reach the buffer: refused where it would change a read-only range, otherwise
    /// applied, the caret put at <paramref name="caretAfter"/> with no selection, and recorded as an undo step or
    /// folded into the run it continues.
    /// </summary>
    private bool Apply(int offset, int length, string text, EditKind kind, int caretAfter)
    {
        if (IsReadOnly(offset, length))
        {
            EndRun();
            EditRefused?.Invoke(offset, length);
            return false;
        }

        var caretBefore = CursorPos;
        var anchorBefore = SelectionAnchor;
        var continues = kind != EditKind.Other && kind == _lastEdit && _undo.Count > 0
            && Buffer.Version == _versionAfterLastEdit && caretBefore == _caretAfterLastEdit && !HasSelection;

        var removed = Buffer.Replace(offset, length, text);
        CursorPos = caretAfter;
        SelectionAnchor = -1;

        if (continues)
        {
            var top = _undo[^1];
            var edit = top.Edits[0];
            switch (kind)
            {
                case EditKind.Typing:
                    edit.Inserted.Append(text);
                    break;
                case EditKind.Backspacing:
                    edit.Offset = offset;
                    edit.Removed.Insert(0, removed);
                    break;
                case EditKind.Deleting:
                    edit.Removed.Append(removed);
                    break;
            }

            top.CaretAfter = caretAfter;
            top.AnchorAfter = -1;
        }
        else
        {
            Push(new Step
            {
                Edits = [new Edit(offset, removed, text)],
                CaretBefore = caretBefore,
                AnchorBefore = anchorBefore,
                CaretAfter = caretAfter,
                AnchorAfter = -1,
            });
        }

        _redo.Clear();
        _lastEdit = kind;
        _versionAfterLastEdit = Buffer.Version;
        _caretAfterLastEdit = CursorPos;
        return true;
    }

    // ---- Undo history ----------------------------------------------------------------------------

    private void Push(Step step)
    {
        _undo.Add(step);
        if (_undo.Count > HistoryLimit)
        {
            _undo.RemoveAt(0);
        }
    }

    private void Restore(int caret, int anchor)
    {
        CursorPos = Math.Clamp(caret, 0, Buffer.Length);
        SelectionAnchor = anchor > Buffer.Length ? -1 : anchor;
        EndRun();
    }

    /// <summary>A motion, a click or an undo ends the run of typing, so the next edit is a step of its own.</summary>
    private void EndRun() => _lastEdit = EditKind.None;
}

/// <summary>
/// A read-only range of a <see cref="TextEditorState"/>, from <see cref="TextEditorState.AddReadOnlyRange"/>: its
/// ends are marks in the buffer, so it keeps to its text as edits around it move it.
/// </summary>
public sealed class ReadOnlyRange
{
    internal ReadOnlyRange(TextMark start, TextMark end)
    {
        StartMark = start;
        EndMark = end;
    }

    internal TextMark StartMark { get; }

    internal TextMark EndMark { get; }

    /// <summary>Where the range starts now.</summary>
    public int Start => StartMark.Offset;

    /// <summary>Where the range ends now (exclusive).</summary>
    public int End => EndMark.Offset;
}
