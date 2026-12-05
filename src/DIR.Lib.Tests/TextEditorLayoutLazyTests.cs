using System;
using System.Linq;
using DIR.Lib;
using Shouldly;
using Xunit;

namespace DIR.Lib.Tests;

/// <summary>
/// <see cref="TextEditorLayout"/> of a large <see cref="TextBuffer"/> (#270): it wraps only the lines asked about, counts
/// the rest as one row each, and once complete answers exactly as the layout of the same text as a string does.
/// </summary>
public class TextEditorLayoutLazyTests
{
    private const float LineHeight = 10f;

    private static float OneUnitEach(ReadOnlySpan<char> text) => text.Length;

    /// <summary>Lines of 1 to 90 characters, so a width of 30 wraps some to several rows.</summary>
    private static string Document(int lines)
        => string.Join("\n", Enumerable.Range(0, lines).Select(i => string.Join(" ", Enumerable.Repeat("word", i * 7 % 18))));

    [Fact]
    public void A_large_buffer_is_wrapped_only_where_it_is_asked_about()
    {
        var buffer = new TextBuffer(Document(5_000));
        var layout = new TextEditorLayout(buffer, 30f, OneUnitEach, LineHeight);

        layout.IsComplete.ShouldBeFalse();
        layout.LineCount.ShouldBe(5_000, "nothing wrapped yet: one row a line");
        layout.VisibleLines(1, 40).ShouldBe(40, "a bounded box needs no wrapping to know it is full");
        layout.LineCount.ShouldBe(5_000);

        var row = layout.LineOf(buffer.LineStart(4_000));
        layout.LineCount.ShouldBeGreaterThan(5_000, "the line asked about wrapped to several rows");
        layout.LineAt(row).Start.ShouldBe(buffer.LineStart(4_000));
        layout.IsComplete.ShouldBeFalse();
    }

    [Fact]
    public void Complete_it_answers_as_the_layout_of_the_same_string()
    {
        var text = Document(1_200);
        var buffer = new TextBuffer(text);
        var lazy = new TextEditorLayout(buffer, 30f, OneUnitEach, LineHeight);
        var eager = new TextEditorLayout(text, 30f, OneUnitEach, LineHeight);
        lazy.IsComplete.ShouldBeFalse("1200 lines of up to 90 characters is past the eager limit");

        // Asked out of order, so rows are wrapped in no particular order before the whole is compared.
        var random = new Random(4);
        for (var i = 0; i < 300; i++)
        {
            var index = random.Next(text.Length + 1);
            lazy.XOf(index);
            lazy.Home(index);
        }

        lazy.Lines.ToArray().ShouldBe(eager.Lines.ToArray());
        lazy.IsComplete.ShouldBeTrue();
        lazy.LineCount.ShouldBe(eager.LineCount);
        for (var i = 0; i < 500; i++)
        {
            var index = random.Next(text.Length + 1);
            lazy.LineOf(index).ShouldBe(eager.LineOf(index));
            lazy.XOf(index).ShouldBe(eager.XOf(index));
            lazy.End(index).ShouldBe(eager.End(index));
            var line = random.Next(eager.LineCount);
            var x = random.Next(32);
            lazy.IndexAtX(line, x).ShouldBe(eager.IndexAtX(line, x));
            lazy.MoveVertically(index, 3, 12f).ShouldBe(eager.MoveVertically(index, 3, 12f));
        }
    }

    [Fact]
    public void A_small_buffer_is_wrapped_whole_as_a_string_is()
    {
        var text = Document(40);
        var layout = new TextEditorLayout(new TextBuffer(text), 30f, OneUnitEach, LineHeight);
        layout.IsComplete.ShouldBeTrue();
        layout.Lines.ToArray().ShouldBe(new TextEditorLayout(text, 30f, OneUnitEach, LineHeight).Lines.ToArray());
    }

    [Fact]
    public void A_layout_refuses_to_read_a_buffer_edited_since_it_was_made()
    {
        var buffer = new TextBuffer(Document(5_000));
        var layout = new TextEditorLayout(buffer, 30f, OneUnitEach, LineHeight);
        buffer.Insert(0, "x");
        Should.Throw<InvalidOperationException>(() => layout.LineAt(3_000));
        layout.WithBuffer(buffer).LineAt(0).Start.ShouldBe(0);
    }

    [Fact]
    public void A_preedit_spliced_in_lays_out_as_the_text_with_it_written_in()
    {
        var text = "first line here\nsecond line of text\nthird";
        var at = text.IndexOf("of", StringComparison.Ordinal);
        var spliced = new TextEditorLayout(new TextBuffer(text), 12f, OneUnitEach, LineHeight).Splice(at, "PRE ");
        var written = new TextEditorLayout(text.Insert(at, "PRE "), 12f, OneUnitEach, LineHeight);

        spliced.Lines.ToArray().ShouldBe(written.Lines.ToArray());
        spliced.GetText(0, spliced.TextLength).ShouldBe(text.Insert(at, "PRE "));
        spliced.LineOf(at + 2).ShouldBe(written.LineOf(at + 2));
    }

    [Fact]
    public void The_editor_hands_out_a_layout_of_its_text_as_it_is_now()
    {
        var editor = new TextEditorState { Text = Document(2_000), MaxLines = 20 };
        editor.SetLayout(new TextEditorLayout(editor.Buffer, 30f, OneUnitEach, LineHeight));
        editor.CursorPos = editor.Buffer.LineStart(1_000);
        editor.InsertText("hello ");

        var layout = editor.VisualLayout!;
        layout.Buffer.ShouldBeSameAs(editor.Buffer);
        layout.LineAt(layout.LineOf(editor.CursorPos)).Start.ShouldBe(editor.Buffer.LineStart(1_000));
        layout.IsComplete.ShouldBeFalse("a keystroke in the middle wraps the caret's line, not the document");
    }
}
