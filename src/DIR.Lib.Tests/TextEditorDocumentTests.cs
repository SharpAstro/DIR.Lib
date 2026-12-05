using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using DIR.Lib;
using Shouldly;
using Xunit;

namespace DIR.Lib.Tests;

/// <summary>
/// <see cref="TextEditorState"/> as a document editor on its <see cref="TextBuffer"/> (#270): typing in a long document
/// costs what typing in a short one does, undo keeps edits (under 1 MB for 200 steps in 100 thousand lines), a host's
/// assignment, read-only ranges, find and replace, and the change event.
/// </summary>
public class TextEditorDocumentTests
{
    private const float LineHeight = 10f;

    private static float OneUnitEach(ReadOnlySpan<char> text) => text.Length;

    private static string Document(int lines)
        => string.Join("\n", Enumerable.Range(0, lines).Select(i => $"line {i:D6}: the quick brown fox jumps over"));

    /// <summary>An editor holding <paramref name="text"/> in a bounded box with a layout, as a paint leaves it.</summary>
    private static TextEditorState Editor(string text, int maxLines = 40)
    {
        var editor = new TextEditorState { Text = text, MaxLines = maxLines };
        editor.SetLayout(new TextEditorLayout(editor.Buffer, 60f, OneUnitEach, LineHeight));
        editor.PaintedViewportHeight = maxLines * LineHeight;
        return editor;
    }

    /// <summary>Bytes allocated by <paramref name="keys"/> keystrokes in the middle of a document of <paramref name="lines"/> lines.</summary>
    private static long TypingAllocation(int lines, int keys)
    {
        var editor = Editor(Document(lines));
        editor.CursorPos = editor.Buffer.LineStart(lines / 2) + 5;
        editor.InsertText("w");
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < keys; i++)
        {
            editor.InsertText(i % 40 == 39 ? "\n" : "x");
        }

        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    [Fact]
    public void Typing_in_a_hundred_thousand_lines_allocates_what_typing_in_a_thousand_does()
    {
        TypingAllocation(1_000, 50);                    // warm the JIT so neither run pays for it
        var small = TypingAllocation(1_000, 1_000);
        var large = TypingAllocation(100_000, 1_000);

        // Each keystroke lays out only the caret's line, so the allocation is the same per key at any length; before
        // the buffer, one keystroke in 100 thousand lines copied the 8 MB text.
        large.ShouldBeLessThan(small * 2 + 64 * 1024, $"1k lines: {small} bytes, 100k lines: {large} bytes for 1000 keys");
        (large / 1000).ShouldBeLessThan(16 * 1024, $"{large / 1000} bytes a keystroke");
    }

    [Fact]
    public void Two_hundred_undo_steps_in_a_hundred_thousand_lines_hold_under_a_megabyte()
    {
        var editor = Editor(Document(100_000));
        var random = new Random(9);
        for (var i = 0; i < TextEditorState.HistoryLimit; i++)
        {
            editor.MoveCaretTo(random.Next(editor.Buffer.Length));    // a click ends the run, so each word is a step
            foreach (var c in "word ")
            {
                editor.InsertText(c.ToString());
            }
        }

        editor.HistoryBytes.ShouldBeLessThan(1L << 20);
        var steps = 0;
        while (editor.Undo())
        {
            steps++;
        }

        steps.ShouldBe(TextEditorState.HistoryLimit);
        editor.Buffer.ToString().ShouldBe(Document(100_000));
    }

    [Theory]
    [InlineData(11)]
    [InlineData(12)]
    [InlineData(13)]
    public void Undo_takes_every_edit_back_and_redo_makes_it_again(int seed)
    {
        var random = new Random(seed);
        var original = "alpha beta\ngamma delta\n\nepsilon";
        var editor = new TextEditorState { Text = original };
        for (var i = 0; i < 120; i++)
        {
            editor.MoveCaretTo(random.Next(editor.Buffer.Length + 1));
            if (random.Next(3) == 0)
            {
                editor.MoveCaretTo(random.Next(editor.Buffer.Length + 1), extend: true);
            }

            switch (random.Next(5))
            {
                case 0: editor.InsertText("xy"); break;
                case 1: editor.HandleKey(TextInputKey.Enter); break;
                case 2: editor.HandleKey(TextInputKey.Backspace); break;
                case 3: editor.HandleKey(TextInputKey.Delete); break;
                default: editor.InsertText("z"); break;
            }
        }

        var final = editor.Text;
        while (editor.Undo())
        {
        }

        editor.Text.ShouldBe(original);
        while (editor.Redo())
        {
        }

        editor.Text.ShouldBe(final);
    }

    [Fact]
    public void A_hosts_assignment_seeds_silently_and_is_a_step_once_there_is_history()
    {
        var editor = new TextEditorState { Text = "one two" };
        editor.CanUndo.ShouldBeFalse("seeding is not an edit to undo");

        editor.CursorPos = 7;
        editor.InsertText("!");
        editor.Text = "one TWO!";                       // a host replaces part of it
        editor.Text.ShouldBe("one TWO!");

        editor.Undo().ShouldBeTrue();
        editor.Text.ShouldBe("one two!", "the host's change is a step of its own");
        editor.Undo().ShouldBeTrue();
        editor.Text.ShouldBe("one two");
        editor.CanUndo.ShouldBeFalse();
    }

    [Fact]
    public void A_hosts_assignment_keeps_marks_where_their_text_is()
    {
        var editor = new TextEditorState { Text = "keep this, change that" };
        var mark = editor.Buffer.AddMark(5);            // before "this"
        editor.Text = "keep this, alter that";
        mark.Offset.ShouldBe(5, "only the changed middle was replaced");
        editor.Text = "now keep this, alter that";
        mark.Offset.ShouldBe(9);
    }

    [Fact]
    public void Line_breaks_in_a_hosts_text_are_LF()
    {
        var editor = new TextEditorState { Text = "a\r\nb\rc" };
        editor.Text.ShouldBe("a\nb\nc");
        editor.LineCount.ShouldBe(3);
    }

    [Fact]
    public void The_text_is_built_once_per_edit()
    {
        var editor = new TextEditorState { Text = "abc" };
        var first = editor.Text;
        editor.Text.ShouldBeSameAs(first, "no edit in between, the same string");
        editor.CursorPos = 3;
        editor.InsertText("d");
        editor.Text.ShouldBe("abcd");
    }

    [Fact]
    public void Every_edit_is_named_by_the_change_event()
    {
        var editor = new TextEditorState { Text = "hello" };
        var changes = new List<TextChange>();
        editor.Buffer.Changed += changes.Add;

        editor.CursorPos = 5;
        editor.InsertText("!");
        editor.HandleKey(TextInputKey.Backspace);
        editor.SelectWordAt(1);
        editor.InsertText("bye");

        changes.Select(c => (c.Offset, c.RemovedLength, c.Inserted)).ShouldBe([(5, 0, "!"), (5, 1, ""), (0, 5, "bye")]);
    }

    [Fact]
    public void A_read_only_range_refuses_edits_inside_it_and_takes_typing_at_its_edges()
    {
        var editor = new TextEditorState { Text = "head [frame] tail" };
        var range = editor.AddReadOnlyRange(5, 12);
        var refused = new List<(int, int)>();
        editor.EditRefused += (offset, length) => refused.Add((offset, length));

        editor.CursorPos = 8;
        editor.InsertText("x");
        editor.Text.ShouldBe("head [frame] tail", "typing inside is refused");

        editor.CursorPos = 12;
        editor.HandleKey(TextInputKey.Backspace);
        editor.Text.ShouldBe("head [frame] tail", "Backspace into it is refused");

        editor.MoveCaretTo(2);
        editor.MoveCaretTo(7, extend: true);
        editor.HandleKey(TextInputKey.Delete);
        editor.Text.ShouldBe("head [frame] tail", "a selection reaching into it is not deleted");
        refused.ShouldBe([(8, 0), (11, 1), (2, 5)]);
        (editor.SelectionStart, editor.SelectionEnd).ShouldBe((2, 7), "a refused edit leaves the selection as it was");

        editor.MoveCaretTo(5);
        editor.InsertText("<");
        editor.MoveCaretTo(13);
        editor.InsertText(">");
        editor.Text.ShouldBe("head <[frame]> tail", "typing at either edge goes outside it");
        (range.Start, range.End).ShouldBe((6, 13), "the range kept to its text");

        editor.CursorPos = 0;
        editor.InsertText("new ");
        (range.Start, range.End).ShouldBe((10, 17));

        editor.RemoveReadOnlyRange(range).ShouldBeTrue();
        editor.ReplaceRange(11, 5, "FRAME").ShouldBeTrue();
        editor.Text.ShouldBe("new head <[FRAME]> tail");
    }

    [Fact]
    public void Find_wraps_around_and_replace_all_is_one_step_that_leaves_read_only_text_alone()
    {
        var editor = new TextEditorState { Text = "cat Cat\ncat [cat] cat" };
        editor.CursorPos = 0;

        editor.FindNext("cat").ShouldBeTrue();
        (editor.SelectionStart, editor.SelectionEnd).ShouldBe((0, 3));
        editor.FindNext("cat").ShouldBeTrue();
        (editor.SelectionStart, editor.SelectionEnd).ShouldBe((4, 7), "case is ignored by default");
        editor.FindNext("cat", matchCase: true).ShouldBeTrue();
        (editor.SelectionStart, editor.SelectionEnd).ShouldBe((8, 11));
        editor.FindPrevious("Cat", matchCase: true).ShouldBeTrue();
        (editor.SelectionStart, editor.SelectionEnd).ShouldBe((4, 7));
        editor.FindPrevious("cat", matchCase: true).ShouldBeTrue();
        (editor.SelectionStart, editor.SelectionEnd).ShouldBe((0, 3));
        editor.FindPrevious("cat", matchCase: true).ShouldBeTrue();
        (editor.SelectionStart, editor.SelectionEnd).ShouldBe((18, 21), "wrapped to the last");
        editor.FindNext("dog").ShouldBeFalse();

        editor.AddReadOnlyRange(12, 17);
        editor.ReplaceAll("cat", "dog").ShouldBe(4);
        editor.Text.ShouldBe("dog dog\ndog [cat] dog");
        editor.Undo().ShouldBeTrue();
        editor.Text.ShouldBe("cat Cat\ncat [cat] cat", "one step");
        editor.Redo().ShouldBeTrue();
        editor.Text.ShouldBe("dog dog\ndog [cat] dog");
    }

    [Fact]
    public void Replace_next_replaces_the_match_it_has_and_moves_on()
    {
        var editor = new TextEditorState { Text = "a-a-a" };
        editor.CursorPos = 0;
        editor.FindNext("a").ShouldBeTrue();
        editor.ReplaceNext("a", "aa").ShouldBeTrue();
        editor.Text.ShouldBe("aa-a-a");
        (editor.SelectionStart, editor.SelectionEnd).ShouldBe((3, 4), "the next match, not one inside the replacement");
        editor.ReplaceNext("a", "aa");
        editor.Text.ShouldBe("aa-aa-a");
    }

    [Fact]
    public void Copy_reads_the_selection_from_the_buffer()
    {
        var editor = new TextEditorState { Text = "one\ntwo\nthree" };
        editor.MoveCaretTo(4);
        editor.MoveCaretTo(7, extend: true);
        editor.SelectedText.ShouldBe("two");
    }
}
