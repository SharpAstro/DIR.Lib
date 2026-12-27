using System;
using System.Collections.Generic;
using System.Text;
using DIR.Lib.Markdown;

namespace DIR.Lib.Layout;

/// <summary>
/// How <see cref="Builder.Markdown(string, MarkdownStyle)"/> draws a document: the body's size and colour, and the
/// colours that set its parts apart. A surface-neutral palette, as everything in a tree is: the TUI maps each colour to
/// its nearest SGR.
/// </summary>
public sealed record MarkdownStyle
{
    /// <summary>The body's font size, in design units; a heading is larger by its level.</summary>
    public float FontSize { get; init; } = 13f;

    public RGBAColor32 Text { get; init; } = new(0xc4, 0xc6, 0xd0, 0xff);

    /// <summary>Headings and <c>**strong**</c> text.</summary>
    public RGBAColor32 Strong { get; init; } = new(0xe6, 0xe7, 0xee, 0xff);

    /// <summary><c>*Emphasis*</c>: a surface with one face has no italic, so it is a colour of its own.</summary>
    public RGBAColor32 Emphasis { get; init; } = new(0xd8, 0xc8, 0xa8, 0xff);

    /// <summary>Inline code and fenced code blocks.</summary>
    public RGBAColor32 Code { get; init; } = new(0x9f, 0xc8, 0x8a, 0xff);

    /// <summary>The ground under a fenced code block.</summary>
    public RGBAColor32 CodeBackground { get; init; } = new(0x1c, 0x1e, 0x26, 0xff);

    public RGBAColor32 Link { get; init; } = new(0x6f, 0x9b, 0xd8, 0xff);

    /// <summary>List bullets, table rules and a thematic break.</summary>
    public RGBAColor32 Muted { get; init; } = new(0x86, 0x89, 0x98, 0xff);

    /// <summary>Opens a link's target, for a <c>[text](url)</c> link and for a bare <c>http://</c>, <c>https://</c> or <c>www.</c>
    /// address in the text too (an autolink); the hand cursor shows over each. Null leaves links as coloured text with nothing to click.</summary>
    public Action<string>? OnLink { get; init; }

    /// <summary>
    /// When set, each fenced code block gets a Copy button at its top right, inside the block, shown only while the
    /// pointer is inside the block; pressing it calls this with the fenced text exactly (lines joined with
    /// <c>\n</c>, no fence lines, no language tag). Null (the default) draws no button and reserves no room.
    /// With a button the block keeps a fixed right reserve of <see cref="CopyReserve"/> units, so a long line is cut
    /// before it, never under the button, and showing or hiding the button moves nothing. A cell grid keeps no reserve
    /// (its cell form takes no column), so a block's lines are as wide as with a null OnCopy; cells draw no marker yet.
    /// </summary>
    public Action<string>? OnCopy { get; init; }

    /// <summary>The Copy button's height, and its width until "Copied" needs more, in design units.</summary>
    internal const float CopyButtonSize = 24f;

    /// <summary>How long the "Copied" confirmation shows in the icon's place after a press, on the motion clock.</summary>
    public static readonly int CopiedMilliseconds = 1500;

    /// <summary>The "Copied" word's size: a little under the code's.</summary>
    internal float CopiedFontSize => FontSize * 0.85f;

    /// <summary>
    /// The Copy button's width, in design units: the wider of the icon's square and "Copied" with a margin either side, so
    /// the button is as wide from the first frame and showing the confirmation moves nothing.
    /// </summary>
    public float CopyButtonWidth => MathF.Max(CopyButtonSize, CopiedFontSize * 6f * 0.62f + FontSize * 0.8f);

    /// <summary>The room a code block keeps on the right for the Copy button: its width plus a gap.</summary>
    public float CopyReserve => CopyButtonWidth + FontSize * 0.4f;

    /// <summary>
    /// The "Copied" ink: <see cref="Text"/>, moved toward black or white until it reaches 4.5:1 on <see cref="CodeBackground"/>
    /// and on <see cref="CopyHoverFill"/> (the button is hovered when it is pressed).
    /// </summary>
    public RGBAColor32 CopiedInk
    {
        get
        {
            var hover = CopyHoverFill;
            bool Ok(RGBAColor32 c) => RGBAColor32.ContrastRatio(c, CodeBackground) >= 4.5f && RGBAColor32.ContrastRatio(c, hover) >= 4.5f;
            var ink = Text;
            if (Ok(ink)) return ink;
            var pole = RGBAColor32.ContrastRatio(RGBAColor32.Black, hover) >= RGBAColor32.ContrastRatio(RGBAColor32.White, hover)
                ? RGBAColor32.Black : RGBAColor32.White;
            for (var i = 1; i <= 10 && !Ok(ink); i++) ink = RGBAColor32.Mix(Text, pole, i / 10f);
            return ink;
        }
    }

    /// <summary>The Copy button's fill while hovered: <see cref="CodeBackground"/> moved toward <see cref="Text"/>.</summary>
    public RGBAColor32 CopyHoverFill => RGBAColor32.Mix(CodeBackground, Text, 0.18f);

    /// <summary>
    /// The Copy icon's ink: <see cref="Muted"/>, moved in tenths toward <see cref="Text"/> (then black or white) until it
    /// reaches 3:1 on <see cref="CodeBackground"/> and on <see cref="CopyHoverFill"/>.
    /// </summary>
    public RGBAColor32 CopyInk
    {
        get
        {
            var hover = CopyHoverFill;
            bool Ok(RGBAColor32 c) => RGBAColor32.ContrastRatio(c, CodeBackground) >= 3f && RGBAColor32.ContrastRatio(c, hover) >= 3f;
            var ink = Muted;
            for (var i = 1; i <= 10 && !Ok(ink); i++) ink = RGBAColor32.Mix(Muted, Text, i / 10f);
            if (Ok(ink)) return ink;
            var pole = RGBAColor32.ContrastRatio(RGBAColor32.Black, hover) >= RGBAColor32.ContrastRatio(RGBAColor32.White, hover)
                ? RGBAColor32.Black : RGBAColor32.White;
            for (var i = 1; i <= 10 && !Ok(ink); i++) ink = RGBAColor32.Mix(Text, pole, i / 10f);
            return ink;
        }
    }
}

public static partial class Builder
{
    private static readonly MarkdownBlockVisitor s_markdown = new();
    private static readonly object s_markdownGate = new();

    /// <summary>
    /// A Markdown document as a tree: headings, paragraphs that wrap at the width they are given, lists, fenced code,
    /// tables and thematic breaks, with <c>**strong**</c>, <c>*emphasis*</c>, <c>`code`</c> and links set apart by
    /// colour. Parsed by <see cref="MarkdownBlockVisitor"/>, the grammar Console.Lib's terminal renderer reads too.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>A paragraph is its words</b>, each a text leaf ending in its space, in a <see cref="WrapH"/>: a text leaf is one
    /// line, and wrapping the words is what lets a paragraph follow its width on every surface, cells included. A word
    /// whose parts are styled differently (<c>**this**,</c>) is one unit, its parts side by side with no gap, so the
    /// comma never wraps away from its word.
    /// </para>
    /// <para>
    /// Chinese and Japanese put no space between words, so a word holding their characters is cut where
    /// <see cref="UnspacedText"/> says a line may break, each piece a leaf of its own with its part's colour, face and link.
    /// </para>
    /// <para>
    /// Code is not re-wrapped: a fenced block's line is a line, cut where it does not fit, as a terminal would show it.
    /// Math is its Unicode rendering, inline and as a block; images are their alt text.
    /// </para>
    /// <para>
    /// A bare <c>http://</c>, <c>https://</c> or <c>www.</c> address in the text is a link too (a GFM autolink, found by the
    /// inline parser), opened through <see cref="MarkdownStyle.OnLink"/> like a <c>[text](url)</c> link.
    /// </para>
    /// </remarks>
    public static Node Markdown(string source, MarkdownStyle? style = null)
    {
        IReadOnlyList<MdBlock> blocks;
        lock (s_markdownGate)
        {
            blocks = s_markdown.Parse(source);
        }
        return Markdown(blocks, style ?? new MarkdownStyle());
    }

    /// <summary>Already-parsed blocks as a tree, as <see cref="Markdown(string, MarkdownStyle)"/> draws them.</summary>
    public static Node Markdown(IReadOnlyList<MdBlock> blocks, MarkdownStyle style)
    {
        var nodes = new List<Node>(blocks.Count);
        foreach (var block in blocks)
        {
            nodes.Add(MarkdownBlock(block, style));
        }
        return VStack([.. nodes]).WithGap(style.FontSize * 0.5f).WStar();
    }

    // Every block takes its container's width: a paragraph wraps at the width it is given, and one left at its
    // intrinsic width (a wrap's is nothing) would put a word on each line.
    private static Node MarkdownBlock(MdBlock block, MarkdownStyle style) => MarkdownBlockAtItsWidth(block, style).WStar();

    private static Node MarkdownBlockAtItsWidth(MdBlock block, MarkdownStyle style) => block switch
    {
        MdHeading h => Paragraph(h.Content, style, style.FontSize * (h.Level switch { 1 => 1.45f, 2 => 1.25f, 3 => 1.1f, _ => 1f }), style.Strong),
        MdParagraph p => Paragraph(p.Content, style, style.FontSize, style.Text),
        MdCodeFence code => MarkdownCodeBlock(code, style),
        MdMathBlock math => Text(math.Unicode, style.FontSize, style.Code),
        MdList list => MarkdownList(list, style),
        MdTable table => MarkdownTable(table, style),
        MdThematicBreak => Box(1f, 1f, style.Muted).WStar(),
        _ => Text(block.ToString() ?? "", style.FontSize, style.Text),
    };

    private static Node MarkdownCodeBlock(MdCodeFence code, MarkdownStyle style)
    {
        var lines = VStack([.. MarkdownCodeLines(code.Lines, style)]);
        if (style.OnCopy is not { } copy)
        {
            return lines.Pad(style.FontSize * 0.6f, style.FontSize * 0.35f).Bg(style.CodeBackground);
        }

        var text = string.Join("\n", code.Lines);
        // The hit is keyed by the text, not the parsed block: the window remembers a press by its hit across frames, and a
        // build parses afresh. Two blocks with identical text share a hit; the window tells them apart by their order in the paint.
        var button = Icon(IconKind.Copy, 14f, style.CopyInk)
            .WFixed(style.CopyButtonWidth).HFixed(MarkdownStyle.CopyButtonSize).Radius(4f)
            .BgHover(style.CopyHoverFill)
            .Clickable(new HitResult.ButtonHit("markdown-copy:" + text.GetHashCode()), _ => copy(text))
            .WithTooltip("Copy")
            // After a press "Copied" takes the icon's place in the same rect for a moment (motion clock, no timer).
            .ConfirmPress(new Content.Text("Copied", style.CopiedFontSize) { Color = style.CopiedInk, HAlign = TextAlign.Center, VAlign = TextAlign.Center }, MarkdownStyle.CopiedMilliseconds)
            .RevealOnRowHover()
            // A terminal draws no marker for now; Console.Lib decides ([copy] or none) in its own flight.
            .OrInCells(Spacer());
        // The reserve is a fixed column the lines never enter; the button sits at its top.
        // On a cell grid the button is a Spacer and the reserve takes no column either: the cell form carries its own
        // WFixed(0), since a parent reads the cell form's Width, not the pixel form's.
        var reserve = VStack(button).WFixed(style.CopyReserve).OrInCells(Spacer().WFixed(0));
        return HStack(lines.WStar(), reserve).HAuto().HoverRow()
            .Pad(style.FontSize * 0.6f, style.FontSize * 0.35f).Bg(style.CodeBackground);
    }

    private static IEnumerable<Node> MarkdownCodeLines(IReadOnlyList<string> lines, MarkdownStyle style)
    {
        foreach (var line in lines)
        {
            yield return Text(line.Length == 0 ? " " : line, style.FontSize, style.Code).Mono();
        }
    }

    private static Node MarkdownList(MdList list, MarkdownStyle style)
    {
        var items = new List<Node>(list.Items.Count);
        for (var i = 0; i < list.Items.Count; i++)
        {
            var marker = list.Ordered ? $"{list.OrderedStart + i}." : "•";
            var body = new List<Node>();
            foreach (var block in list.Items[i].Body)
            {
                body.Add(MarkdownBlock(block, style));
            }
            items.Add(HStack(
                    Text(marker, style.FontSize, style.Muted, vAlign: TextAlign.Near).WFixed(style.FontSize * (list.Ordered ? 2f : 1.2f)),
                    VStack([.. body]).WithGap(style.FontSize * 0.3f).WStar())
                .HAuto().WStar());
        }
        return VStack([.. items]).WithGap(style.FontSize * 0.25f);
    }

    private static Node MarkdownTable(MdTable table, MarkdownStyle style)
    {
        var rows = new List<Node> { MarkdownTableRow(table.Headers, table.Alignments, style, style.Strong), Box(1f, 1f, style.Muted).WStar() };
        foreach (var row in table.Rows)
        {
            rows.Add(MarkdownTableRow(row, table.Alignments, style, style.Text));
        }
        return VStack([.. rows]).WithGap(style.FontSize * 0.25f);
    }

    private static Node MarkdownTableRow(IReadOnlyList<IReadOnlyList<MdInline>> cells, IReadOnlyList<MdTableAlignment> alignments, MarkdownStyle style, RGBAColor32 color)
    {
        var nodes = new List<Node>(cells.Count);
        foreach (var cell in cells)
        {
            nodes.Add(Paragraph(cell, style, style.FontSize, color).WStar());
        }
        return HStack([.. nodes]).WithGap(style.FontSize).HAuto().WStar();
    }

    // A run of inlines as words that wrap; a hard break starts a new line of them.
    private static Node Paragraph(IReadOnlyList<MdInline> content, MarkdownStyle style, float size, RGBAColor32 color)
    {
        var runs = new List<MarkdownRun>();
        FlattenInlines(content, color, null, style, runs);
        var lines = new List<Node>();
        var words = new List<Node>();
        var parts = new List<MarkdownRun>();
        var text = new StringBuilder();

        void EndPart(MarkdownRun run)
        {
            if (text.Length > 0)
            {
                parts.Add(run with { Text = text.ToString() });
                text.Clear();
            }
        }
        void EndWord()
        {
            if (parts.Count > 0)
            {
                // The space after a word is its own, measured in its font, rather than the wrap's gap: a gap is in
                // design units, and on a cell surface a fraction of a cell rounds to none, running the words together.
                parts[^1] = parts[^1] with { Text = parts[^1].Text + " " };
                if (HoldsUnspaced(parts))
                {
                    AddUnspacedWord(parts, size, style, words);
                }
                else
                {
                    words.Add(MarkdownWord(parts, size, style));
                }
                parts.Clear();
            }
        }
        void EndLine()
        {
            EndWord();
            if (words.Count > 0)
            {
                lines.Add(WrapH([.. words]).WithLineGap(size * 0.2f).WStar());
                words.Clear();
            }
        }

        foreach (var run in runs)
        {
            if (run.HardBreak)
            {
                EndLine();
                continue;
            }
            foreach (var c in run.Text)
            {
                if (char.IsWhiteSpace(c))
                {
                    EndPart(run);
                    EndWord();
                }
                else
                {
                    text.Append(c);
                }
            }
            EndPart(run);
        }
        EndLine();
        return lines.Count == 1 ? lines[0] : VStack([.. lines]).WithGap(size * 0.2f);
    }

    private static bool HoldsUnspaced(List<MarkdownRun> parts)
    {
        foreach (var part in parts)
        {
            if (UnspacedText.In(part.Text))
            {
                return true;
            }
        }
        return false;
    }

    // A word of Chinese or Japanese (often a whole sentence) is cut into the pieces a line may break between, taken over the
    // whole word so that styling moves no break: a piece that runs from one part into the next (a comma after a code span, a
    // bracket before bold text) is one unit of those parts, each with its own colour, link and face.
    private static void AddUnspacedWord(List<MarkdownRun> parts, float size, MarkdownStyle style, List<Node> words)
    {
        var word = new StringBuilder();
        foreach (var part in parts)
        {
            word.Append(part.Text);
        }
        var unit = new List<MarkdownRun>();
        var at = 0;
        var used = 0;
        foreach (var piece in UnspacedText.Pieces(word.ToString()))
        {
            for (var left = piece.Length; left > 0;)
            {
                var part = parts[at];
                var take = Math.Min(left, part.Text.Length - used);
                unit.Add(part with { Text = part.Text.Substring(used, take) });
                left -= take;
                used += take;
                if (used == part.Text.Length)
                {
                    at++;
                    used = 0;
                }
            }
            words.Add(MarkdownWord(unit, size, style));
            unit.Clear();
        }
    }

    private static Node MarkdownWord(List<MarkdownRun> parts, float size, MarkdownStyle style)
    {
        if (parts.Count == 1)
        {
            return MarkdownPart(parts[0], size, style);
        }
        var nodes = new Node[parts.Count];
        for (var i = 0; i < parts.Count; i++)
        {
            nodes[i] = MarkdownPart(parts[i], size, style);
        }
        return HStack(nodes).WAuto();
    }

    private static Node MarkdownPart(MarkdownRun run, float size, MarkdownStyle style)
    {
        var node = Text(run.Text, size, run.Color).WAuto();
        if (run.Mono)
        {
            node = node.Mono();
        }
        return run.Url is { } url && style.OnLink is { } open
            ? node.Clickable(new HitResult.LinkHit(url), _ => open(url), CursorKind.Pointer)
            : node;
    }

    // The inlines as runs of one colour (and link) each, emphasis and links nested as the grammar gives them.
    private static void FlattenInlines(IReadOnlyList<MdInline> inlines, RGBAColor32 color, string? url, MarkdownStyle style, List<MarkdownRun> runs)
    {
        foreach (var inline in inlines)
        {
            switch (inline)
            {
                case MdLiteral literal:
                    runs.Add(new MarkdownRun(literal.Text, color, url));
                    break;
                case MdCodeInline code:
                    runs.Add(new MarkdownRun(code.Content, style.Code, url) { Mono = true });
                    break;
                case MdMathInline math:
                    runs.Add(new MarkdownRun(math.Unicode, style.Code, url));
                    break;
                case MdEmphasis emphasis:
                    FlattenInlines(emphasis.Content, emphasis.Level >= 2 ? style.Strong : style.Emphasis, url, style, runs);
                    break;
                case MdLink link:
                    FlattenInlines(link.Text, style.Link, link.Url, style, runs);
                    break;
                case MdImage image:
                    FlattenInlines(image.Alt, style.Muted, url, style, runs);
                    break;
                case MdColor colored:
                    FlattenInlines(colored.Text, color, url, style, runs);
                    break;
                case MdLineBreak { Hard: true }:
                    runs.Add(new MarkdownRun("", color, url) { HardBreak = true });
                    break;
                case MdLineBreak:
                    runs.Add(new MarkdownRun(" ", color, url));
                    break;
                default:
                    runs.Add(new MarkdownRun(inline.ToString() ?? "", color, url));
                    break;
            }
        }
    }

    private sealed record MarkdownRun(string Text, RGBAColor32 Color, string? Url)
    {
        public bool HardBreak { get; init; }

        // Inline code is drawn in the monospace face; ordinary text and math stay in the UI face.
        public bool Mono { get; init; }
    }
}
