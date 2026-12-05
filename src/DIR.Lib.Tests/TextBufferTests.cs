using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using DIR.Lib;
using Shouldly;
using Xunit;

namespace DIR.Lib.Tests;

/// <summary>
/// <see cref="TextBuffer"/>, the piece tree under the editor (#270): every edit shape at the start, middle and end,
/// across pieces and across line breaks, CRLF turned to LF, offset to line both ways, marks, search, the change
/// event, a property test against a plain string doing the same edits, and typing that allocates the same whatever
/// the document's length.
/// </summary>
public class TextBufferTests
{
    /// <summary>Checks every reading of <paramref name="buffer"/> against <paramref name="expected"/>, the same text held as one string.</summary>
    private static void ShouldRead(TextBuffer buffer, string expected)
    {
        buffer.Length.ShouldBe(expected.Length);
        buffer.ToString().ShouldBe(expected);
        var lines = expected.Split('\n');
        buffer.LineCount.ShouldBe(lines.Length);
        var start = 0;
        for (var line = 0; line < lines.Length; line++)
        {
            buffer.LineStart(line).ShouldBe(start, $"start of line {line}");
            buffer.LineEnd(line).ShouldBe(start + lines[line].Length, $"end of line {line}");
            buffer.GetLine(line).ShouldBe(lines[line]);
            start += lines[line].Length + 1;
        }

        var lineOf = 0;
        for (var offset = 0; offset <= expected.Length; offset++)
        {
            buffer.LineOf(offset).ShouldBe(lineOf, $"line of offset {offset}");
            if (offset < expected.Length)
            {
                buffer[offset].ShouldBe(expected[offset]);
                if (expected[offset] == '\n')
                {
                    lineOf++;
                }
            }
        }
    }

    [Fact]
    public void An_empty_buffer_is_one_empty_line()
    {
        var buffer = new TextBuffer();
        ShouldRead(buffer, "");
        buffer.LineStart(0).ShouldBe(0);
        buffer.LineOf(0).ShouldBe(0);
        buffer.GetLine(0).ShouldBe("");
    }

    [Theory]
    [InlineData(0, "X", "Xab\ncd")]
    [InlineData(1, "X", "aXb\ncd")]
    [InlineData(3, "X", "ab\nXcd")]
    [InlineData(5, "X", "ab\ncdX")]
    [InlineData(2, "1\n2", "ab1\n2\ncd")]
    [InlineData(3, "\n", "ab\n\ncd")]
    public void Insert_at_the_start_middle_and_end(int offset, string text, string expected)
    {
        var buffer = new TextBuffer("ab\ncd");
        buffer.Insert(offset, text);
        ShouldRead(buffer, expected);
    }

    [Theory]
    [InlineData(0, 1, "b\ncd")]
    [InlineData(1, 2, "acd")]
    [InlineData(2, 1, "abcd")]
    [InlineData(4, 1, "ab\nc")]
    [InlineData(0, 5, "")]
    public void Delete_at_the_start_middle_and_end_and_across_a_line_break(int offset, int length, string expected)
    {
        var buffer = new TextBuffer("ab\ncd");
        buffer.Delete(offset, length).ShouldBe("ab\ncd".Substring(offset, length));
        ShouldRead(buffer, expected);
    }

    [Theory]
    [InlineData(0, 1, "XY", "XYb\ncd")]
    [InlineData(1, 3, "-", "a-d")]
    [InlineData(4, 1, "e\nf", "ab\nce\nf")]
    [InlineData(0, 5, "new", "new")]
    public void Replace_is_one_edit(int offset, int length, string text, string expected)
    {
        var buffer = new TextBuffer("ab\ncd");
        var changes = new List<TextChange>();
        buffer.Changed += changes.Add;
        buffer.Replace(offset, length, text).ShouldBe("ab\ncd".Substring(offset, length));
        ShouldRead(buffer, expected);
        changes.Count.ShouldBe(1);
        changes[0].ShouldBe(new TextChange(offset, length, text, buffer.Version));
    }

    [Fact]
    public void Edits_across_several_pieces_read_back_whole()
    {
        var buffer = new TextBuffer("0123456789");
        buffer.Insert(5, "ab");          // 01234ab56789
        buffer.Insert(0, "\n");          // \n01234ab56789
        buffer.Insert(13, "x\ny");       // \n01234ab56789x\ny
        buffer.PieceCount.ShouldBeGreaterThan(3);
        ShouldRead(buffer, "\n01234ab56789x\ny");

        buffer.Delete(3, 9);             // across the original, typed and original pieces
        ShouldRead(buffer, "\n019x\ny");
        buffer.Replace(1, 5, "Q\nR");    // across typed pieces and a break
        ShouldRead(buffer, "\nQ\nRy");
    }

    [Fact]
    public void A_run_of_typing_extends_one_piece()
    {
        var buffer = new TextBuffer("hello world");
        buffer.Insert(5, ",");
        var pieces = buffer.PieceCount;
        for (var i = 0; i < 20; i++)
        {
            buffer.Insert(6 + i, i % 5 == 4 ? "\n" : "x");
        }

        buffer.PieceCount.ShouldBe(pieces, "typing after what was typed last adds no piece");
        ShouldRead(buffer, "hello,xxxx\nxxxx\nxxxx\nxxxx\n world");
    }

    [Theory]
    [InlineData("a\r\nb\rc\n", "a\nb\nc\n")]
    [InlineData("\r\n\r\n", "\n\n")]
    [InlineData("\r", "\n")]
    public void CRLF_and_a_lone_CR_are_LF_on_load_and_on_insert(string text, string expected)
    {
        ShouldRead(new TextBuffer(text), expected);

        var typed = new TextBuffer("[]");
        typed.Insert(1, text);
        ShouldRead(typed, "[" + expected + "]");
    }

    [Fact]
    public void Offset_to_line_and_line_to_offset_agree_both_ways()
    {
        var text = string.Join("\n", Enumerable.Range(0, 300).Select(i => new string((char)('a' + i % 26), i % 7)));
        var buffer = new TextBuffer(text);
        for (var i = 0; i < 40; i++)
        {
            buffer.Insert(i * 31 % buffer.Length, i % 3 == 0 ? "\n" : "zz");
        }

        for (var line = 0; line < buffer.LineCount; line++)
        {
            buffer.LineOf(buffer.LineStart(line)).ShouldBe(line);
            buffer.LineOf(buffer.LineEnd(line)).ShouldBe(line);
        }

        for (var offset = 0; offset <= buffer.Length; offset++)
        {
            var line = buffer.LineOf(offset);
            offset.ShouldBeInRange(buffer.LineStart(line), buffer.LineEnd(line));
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void Random_edits_read_back_as_a_plain_string_doing_the_same(int seed)
    {
        var random = new Random(seed);
        var reference = new StringBuilder("The quick\nbrown fox\n\njumps over\nthe lazy dog\n");
        var buffer = new TextBuffer(reference.ToString());
        const string alphabet = "ab\n xyz\n";

        for (var step = 0; step < 1500; step++)
        {
            var offset = random.Next(reference.Length + 1);
            switch (random.Next(4))
            {
                case 0:
                case 1:
                {
                    var text = new string(Enumerable.Range(0, random.Next(1, 6)).Select(_ => alphabet[random.Next(alphabet.Length)]).ToArray());
                    buffer.Insert(offset, text);
                    reference.Insert(offset, text);
                    break;
                }
                case 2:
                {
                    var length = random.Next(Math.Min(8, reference.Length - offset) + 1);
                    buffer.Delete(offset, length).ShouldBe(reference.ToString(offset, length));
                    reference.Remove(offset, length);
                    break;
                }
                default:
                {
                    var length = random.Next(Math.Min(8, reference.Length - offset) + 1);
                    var text = random.Next(2) == 0 ? "\n" : "Q";
                    buffer.Replace(offset, length, text);
                    reference.Remove(offset, length).Insert(offset, text);
                    break;
                }
            }

            buffer.Length.ShouldBe(reference.Length);
            if (step % 50 == 0)
            {
                ShouldRead(buffer, reference.ToString());
            }
        }

        ShouldRead(buffer, reference.ToString());
    }

    [Fact]
    public void Marks_keep_their_place_across_edits()
    {
        var buffer = new TextBuffer("one two three");
        var left = buffer.AddMark(4, MarkSide.Left);
        var right = buffer.AddMark(4, MarkSide.Right);
        var late = buffer.AddMark(8);

        buffer.Insert(4, ">>");                 // exactly at both marks
        left.Offset.ShouldBe(4, "an insert at a left mark lands after it");
        right.Offset.ShouldBe(6, "an insert at a right mark lands before it");
        late.Offset.ShouldBe(10);

        buffer.Insert(0, "0 ");
        (left.Offset, right.Offset, late.Offset).ShouldBe((6, 8, 12));

        buffer.Delete(5, 5);                    // " >>tw" around the first two marks
        (left.Offset, right.Offset, late.Offset).ShouldBe((5, 5, 7));
        buffer.ToString().ShouldBe("0 oneo three");

        buffer.RemoveMark(late).ShouldBeTrue();
        late.IsRemoved.ShouldBeTrue();
        buffer.Insert(0, "!!");
        late.Offset.ShouldBe(7, "a removed mark no longer moves");
        buffer.Marks.Count.ShouldBe(2);
    }

    [Fact]
    public void Search_finds_matches_across_pieces_and_reads()
    {
        var text = new string('.', 70_000) + "needle" + new string('.', 10) + "needle";
        var buffer = new TextBuffer(text);
        // A read is 65536 units plus the value's length less one, so a match starting at 65535 ends on the first read's
        // last unit: found only through the overlap. Typed in two inserts, so it also spans a piece boundary.
        buffer.Insert(65_535, "ne");
        buffer.Insert(65_537, "edle");
        buffer.IndexOf("needle", 0).ShouldBe(65_535);
        buffer.IndexOf("needle", 65_536).ShouldBe(70_006);
        buffer.IndexOf("NEEDLE", 70_007, StringComparison.OrdinalIgnoreCase).ShouldBe(70_022);
        buffer.IndexOf("needle", 70_023).ShouldBe(-1);

        buffer.LastIndexOf("needle", buffer.Length).ShouldBe(70_022);
        buffer.LastIndexOf("needle", 70_027).ShouldBe(70_006);
        buffer.LastIndexOf("needle", 65_541).ShouldBe(65_535);
        buffer.LastIndexOf("needle", 65_540).ShouldBe(-1);
        Should.Throw<ArgumentException>(() => buffer.IndexOf("x", 0, StringComparison.CurrentCulture));
    }

    [Fact]
    public void Reset_loads_a_new_document_named_as_the_whole_range()
    {
        var buffer = new TextBuffer("abc");
        var mark = buffer.AddMark(3);
        var changes = new List<TextChange>();
        buffer.Changed += changes.Add;
        var version = buffer.Version;

        buffer.Reset("x\r\ny");

        ShouldRead(buffer, "x\ny");
        changes.ShouldBe([new TextChange(0, 3, "x\ny", buffer.Version)]);
        buffer.Version.ShouldBeGreaterThan(version);
        mark.Offset.ShouldBe(3);
        buffer.Reset("z");
        mark.Offset.ShouldBe(1, "a mark is pulled back inside the new length");
    }

    /// <summary>Bytes allocated by 1000 keystrokes typed in the middle of a document of <paramref name="lines"/> lines.</summary>
    private static long TypingAllocation(int lines)
    {
        var buffer = new TextBuffer(string.Join("\n", Enumerable.Repeat("a line of some forty characters of text..", lines)));
        var at = buffer.LineStart(lines / 2) + 5;
        buffer.Insert(at, "w");                 // the first insert splits the loaded piece; typing goes on from there
        at++;
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 1000; i++)
        {
            buffer.Insert(at + i, i % 40 == 39 ? "\n" : "x");
        }

        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    [Fact]
    public void Typing_allocates_the_same_whatever_the_documents_length()
    {
        var small = TypingAllocation(1_000);
        var large = TypingAllocation(100_000);

        // Only the typed buffer grows (doubling), so 1000 keystrokes allocate a few kilobytes at any length.
        small.ShouldBeLessThan(16_384);
        large.ShouldBeLessThan(16_384, $"1k lines: {small} bytes, 100k lines: {large} bytes");
    }
}
