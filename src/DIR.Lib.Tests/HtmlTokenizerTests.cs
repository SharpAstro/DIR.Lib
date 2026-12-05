using DIR.Lib.Html;
using Shouldly;

namespace DIR.Lib.Tests;

/// <summary>The HTML tokenizer and tree builder: strings in memory, every problem asserted by line and column.</summary>
public sealed class HtmlTokenizerTests
{
    private static (List<HtmlToken> Tokens, List<HtmlProblem> Problems) Tokenize(string html)
    {
        var problems = new List<HtmlProblem>();
        return (HtmlTokenizer.Tokenize(html, problems), problems);
    }

    private static void ShouldBeAt(HtmlProblem p, int line, int column, string subject)
    {
        p.File.ShouldBeNull();
        p.Line.ShouldBe(line);
        p.Column.ShouldBe(column);
        p.Subject.ShouldBe(subject);
    }

    [Fact]
    public void Attributes_QuotedUnquotedAndBare_WithPositions()
    {
        var (tokens, problems) = Tokenize("<div id=\"a\" class='b c' hidden data-x=1>hi</div>");

        problems.ShouldBeEmpty();
        var div = tokens[0];
        div.Kind.ShouldBe(HtmlTokenKind.StartTag);
        div.Name.ShouldBe("div");
        div.Pos.ShouldBe(new Loc(null, 1, 1));
        div.Attributes.Select(a => a.Name).ShouldBe(["id", "class", "hidden", "data-x"]);
        div.Attributes.Select(a => a.Value).ShouldBe(["a", "b c", "", "1"]);
        div.Attributes.Select(a => a.HasValue).ShouldBe([true, true, false, true]);
        div.Attributes.Select(a => a.Pos.Column).ShouldBe([6, 13, 25, 32]);
        div.Attributes[0].ValuePos.Column.ShouldBe(10);
        tokens[1].Kind.ShouldBe(HtmlTokenKind.Text);
        tokens[1].Text.ShouldBe("hi");
        tokens[1].Pos.ShouldBe(new Loc(null, 1, 41));
        tokens[2].Kind.ShouldBe(HtmlTokenKind.EndTag);
    }

    [Fact]
    public void VoidElements_WithAndWithoutSlash_AreNeverOpen()
    {
        var doc = HtmlDocument.Parse("<p><br><img src=\"a\"/><input><meta><link rel=\"x\"/>t</p>");

        doc.Problems.ShouldBeEmpty();
        var p = doc.Root.Children.OfType<HtmlElement>().Single();
        p.Children.OfType<HtmlElement>().Select(e => e.Name).ShouldBe(["br", "img", "input", "meta", "link"]);
        p.Children.OfType<HtmlElement>().ShouldAllBe(e => e.Children.Count == 0);
        p.Children.OfType<HtmlText>().Single().Text.ShouldBe("t");
    }

    [Fact]
    public void DoctypeCommentAndRawStyleText()
    {
        var (tokens, problems) = Tokenize("<!DOCTYPE html><!-- c --><style>a > b { x: 1 & 2 }</style>");

        problems.ShouldBeEmpty();
        tokens.Select(t => t.Kind).ShouldBe([HtmlTokenKind.Doctype, HtmlTokenKind.Comment, HtmlTokenKind.StartTag, HtmlTokenKind.Text, HtmlTokenKind.EndTag]);
        tokens[1].Text.ShouldBe(" c ");
        tokens[3].Text.ShouldBe("a > b { x: 1 & 2 }");
        tokens[3].Pos.ShouldBe(new Loc(null, 1, 33));
    }

    [Fact]
    public void Entities_AreDecoded()
    {
        var (tokens, problems) = Tokenize("<p title=\"&lt;&amp;\">a &amp; &lt;&gt;&quot; &#65;&#x42;</p>");

        problems.ShouldBeEmpty();
        tokens[0].Attributes[0].Value.ShouldBe("<&");
        tokens[1].Text.ShouldBe("a & <>\" AB");
    }

    [Fact]
    public void UnknownEntity_IsAProblemAtItsAmpersand()
    {
        var (_, problems) = Tokenize("<p>x\n  &nbsp;</p>");

        ShouldBeAt(problems.Single(), 2, 3, "&nbsp;");
    }

    [Fact]
    public void UnknownEntity_InAnAttribute_IsAProblemAtItsAmpersand()
    {
        var (_, problems) = Tokenize("<a title=\"x &copy; y\">");

        ShouldBeAt(problems.Single(), 1, 13, "&copy;");
    }

    [Fact]
    public void BareAmpersand_IsAProblem()
    {
        var (_, problems) = Tokenize("a & b");

        ShouldBeAt(problems.Single(), 1, 3, "&");
    }

    [Fact]
    public void StrayLessThan_IsAProblem()
    {
        var (_, problems) = Tokenize("<p>1 < 2</p>");

        ShouldBeAt(problems.Single(), 1, 6, "<");
    }

    [Fact]
    public void EndTag_WhileAnotherElementIsOpen_IsAProblemAtTheEndTag()
    {
        var doc = HtmlDocument.Parse("<div>\n<span>x</div>");

        ShouldBeAt(doc.Problems.Single(), 2, 8, "</div>");
    }

    [Fact]
    public void UnclosedElements_AreProblemsAtTheirStartTags()
    {
        var doc = HtmlDocument.Parse("<div><p>x");

        doc.Problems.Count.ShouldBe(2);
        ShouldBeAt(doc.Problems[0], 1, 6, "<p>");
        ShouldBeAt(doc.Problems[1], 1, 1, "<div>");
    }

    [Fact]
    public void EndTag_WithNoOpenElement_IsAProblem()
    {
        var doc = HtmlDocument.Parse("<p></p>\n</b>");

        ShouldBeAt(doc.Problems.Single(), 2, 1, "</b>");
    }

    [Fact]
    public void EndTag_OfAVoidElement_IsAProblem()
    {
        var doc = HtmlDocument.Parse("<br></br>");

        ShouldBeAt(doc.Problems.Single(), 1, 5, "</br>");
    }

    [Fact]
    public void UnclosedAttributeValue_IsAProblemAtTheQuote()
    {
        var (_, problems) = Tokenize("<a href=\"x>");

        ShouldBeAt(problems.First(), 1, 9, "href");
    }

    [Fact]
    public void UnclosedTag_IsAProblemAtItsStart()
    {
        var (_, problems) = Tokenize("ab <p class=x");

        ShouldBeAt(problems.Single(), 1, 4, "<p");
    }

    [Fact]
    public void UnclosedComment_IsAProblemAtItsStart()
    {
        var (_, problems) = Tokenize("x<!-- y");

        ShouldBeAt(problems.Single(), 1, 2, "<!--");
    }

    [Fact]
    public void Tree_KeepsNestingParentsIdAndClasses()
    {
        var doc = HtmlDocument.Parse("<div id=\"top\" class=\"a  b\"><p>x</p></div>");

        doc.Problems.ShouldBeEmpty();
        var div = doc.Root.Children.OfType<HtmlElement>().Single();
        div.Id.ShouldBe("top");
        div.Classes.ShouldBe(["a", "b"]);
        var p = div.Children.OfType<HtmlElement>().Single();
        p.Parent.ShouldBeSameAs(div);
        p.Pos.ShouldBe(new Loc(null, 1, 28));
    }
}
