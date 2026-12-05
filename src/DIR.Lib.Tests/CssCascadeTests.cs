using DIR.Lib.Html;
using Shouldly;

namespace DIR.Lib.Tests;

/// <summary>The cascade: style elements, linked sheets through a callback, specificity, source order, inline style,
/// inheritance and :hover, with every problem asserted by file, line and column.</summary>
public sealed class CssCascadeTests
{
    private static HtmlElement El(HtmlDocument doc, string name) => doc.Root.Descendants().First(e => e.Name == name);

    private static void ShouldBeAt(HtmlProblem p, int line, int column, string subject, string? file = null)
    {
        p.File.ShouldBe(file);
        p.Line.ShouldBe(line);
        p.Column.ShouldBe(column);
        p.Subject.ShouldBe(subject);
    }

    [Fact]
    public void StyleElement_AppliesWithThePositionOfItsDeclaration()
    {
        var doc = HtmlDocument.Load("<style>p { color: red }</style><p>x</p>");

        doc.Problems.ShouldBeEmpty();
        var color = El(doc, "p").Style["color"];
        color.Text.ShouldBe("red");
        color.Inherited.ShouldBeFalse();
        color.Pos.ShouldBe(new Loc(null, 1, 12));
    }

    [Fact]
    public void Specificity_BeatsSourceOrder()
    {
        var doc = HtmlDocument.Load("<style>.a { color: red } p { color: blue }</style><p class=\"a\">x</p>");

        El(doc, "p").Style["color"].Text.ShouldBe("red");
    }

    [Fact]
    public void IdBeatsClassBeatsType()
    {
        var doc = HtmlDocument.Load("<style>#i { color: red } .a { color: blue } p { color: green }</style><p id=\"i\" class=\"a\">x</p>");

        El(doc, "p").Style["color"].Text.ShouldBe("red");
    }

    [Fact]
    public void SourceOrder_DecidesEqualSpecificity_AcrossStyleElements()
    {
        var doc = HtmlDocument.Load("<style>p { color: red }</style><style>p { color: blue }</style><p>x</p>");

        El(doc, "p").Style["color"].Text.ShouldBe("blue");
    }

    [Fact]
    public void StyleAttribute_IsLast()
    {
        var doc = HtmlDocument.Load("<style>#i { color: red }</style><p id=\"i\" style=\"color: blue\">x</p>");

        var color = El(doc, "p").Style["color"];
        color.Text.ShouldBe("blue");
        color.Pos.ShouldBe(new Loc(null, 1, 50));
    }

    [Fact]
    public void Inheritance_CarriesTheFiveInheritedPropertiesOnly()
    {
        var doc = HtmlDocument.Load(
            "<div style=\"color: red; font-size: 12px; font-weight: bold; font-family: x; text-align: center; width: 5px\"><p><span>x</span></p></div>");

        doc.Problems.ShouldBeEmpty();
        var span = El(doc, "span").Style;
        foreach (var name in new[] { "color", "font-size", "font-weight", "font-family", "text-align" })
        {
            span[name].Inherited.ShouldBeTrue(name);
            span[name].Pos.ShouldBe(El(doc, "div").Style[name].Pos);
        }

        span["color"].Text.ShouldBe("red");
        span.ContainsKey("width").ShouldBeFalse();
    }

    [Fact]
    public void Inheritance_OwnValueWins()
    {
        var doc = HtmlDocument.Load("<div style=\"color: red\"><p style=\"color: blue\">x</p></div>");

        var color = El(doc, "p").Style["color"];
        color.Text.ShouldBe("blue");
        color.Inherited.ShouldBeFalse();
    }

    [Fact]
    public void DescendantAndChildCombinators()
    {
        var doc = HtmlDocument.Load(
            "<style>div p { color: red } div > span { background-color: blue }</style>" +
            "<div><p><span id=\"deep\">x</span></p><span id=\"direct\">y</span></div>");

        var deep = doc.Root.Descendants().First(e => e.Id == "deep");
        var direct = doc.Root.Descendants().First(e => e.Id == "direct");
        El(doc, "p").Style["color"].Text.ShouldBe("red");
        deep.Style.ContainsKey("background-color").ShouldBeFalse();
        direct.Style["background-color"].Text.ShouldBe("blue");
        direct.Style.ContainsKey("color").ShouldBeFalse();
    }

    [Fact]
    public void Hover_IsKeptSeparately_AndNotInherited()
    {
        var doc = HtmlDocument.Load(
            "<style>button { color: red } button.b:hover { color: blue } button:hover { color: green }</style>" +
            "<button class=\"b\"><span>x</span></button>");

        var button = El(doc, "button");
        button.Style["color"].Text.ShouldBe("red");
        button.HoverStyle["color"].Text.ShouldBe("blue");
        El(doc, "span").HoverStyle.ShouldBeEmpty();
        El(doc, "span").Style["color"].Text.ShouldBe("red");
    }

    [Fact]
    public void LinkedSheet_IsLoadedThroughTheCallback_AndItsProblemsCarryItsHref()
    {
        var asked = new List<string>();
        var doc = HtmlDocument.Load(
            "<link rel=\"stylesheet\" href=\"a.css\"><p>x</p>",
            href =>
            {
                asked.Add(href);
                return "p { color: red; margin: 0 }";
            });

        asked.ShouldBe(["a.css"]);
        var color = El(doc, "p").Style["color"];
        color.Text.ShouldBe("red");
        color.Pos.ShouldBe(new Loc("a.css", 1, 5));
        ShouldBeAt(doc.Problems.Single(), 1, 17, "margin", "a.css");
    }

    [Fact]
    public void LinkedSheetAndStyleElement_FollowDocumentOrder()
    {
        var doc = HtmlDocument.Load(
            "<link rel=\"stylesheet\" href=\"a.css\"><style>p { color: blue }</style><p>x</p>",
            _ => "p { color: red }");

        El(doc, "p").Style["color"].Text.ShouldBe("blue");
    }

    [Fact]
    public void LinkedSheet_WithNoCallback_IsAProblemAtTheLink()
    {
        var doc = HtmlDocument.Load("<p>x</p>\n<link rel=\"stylesheet\" href=\"a.css\">");

        ShouldBeAt(doc.Problems.Single(), 2, 1, "a.css");
    }

    [Fact]
    public void LinkedSheet_TheCallbackCannotFind_IsAProblemAtTheLink()
    {
        var doc = HtmlDocument.Load("<head>\n  <link rel=\"stylesheet\" href=\"gone.css\"></head>", _ => null);

        ShouldBeAt(doc.Problems.Single(), 2, 3, "gone.css");
    }

    [Fact]
    public void LinkThatIsNotAStylesheet_IsIgnored()
    {
        var doc = HtmlDocument.Load("<link rel=\"icon\" href=\"a.png\"><p>x</p>", _ => throw new InvalidOperationException());

        doc.Problems.ShouldBeEmpty();
    }

    [Fact]
    public void StyleElement_ProblemsLandInTheHtmlByLineAndColumn()
    {
        var doc = HtmlDocument.Load("<style>\np {\n  margin: 0 }</style>");

        ShouldBeAt(doc.Problems.Single(), 3, 3, "margin");
    }

    [Fact]
    public void StyleElement_OnTheFirstLine_OffsetsTheColumn()
    {
        var doc = HtmlDocument.Load("<style>@media print { }</style>");

        ShouldBeAt(doc.Problems.Single(), 1, 8, "@media");
    }

    [Fact]
    public void StyleAttribute_UnknownProperty_IsAProblemInsideTheValue()
    {
        var doc = HtmlDocument.Load("<p style=\"margin: 0\">x</p>");

        ShouldBeAt(doc.Problems.Single(), 1, 11, "margin");
    }

    [Fact]
    public void ImportantAndUnsupportedSelectors_AreReportedFromTheCascade()
    {
        var doc = HtmlDocument.Load("<style>\na[x] { color: red }\np { color: red !important }\n</style><p>x</p>");

        doc.Problems.Count.ShouldBe(2);
        ShouldBeAt(doc.Problems[0], 2, 1, "a[x]");
        ShouldBeAt(doc.Problems[1], 3, 16, "!important");
        El(doc, "p").Style.ContainsKey("color").ShouldBeFalse();
    }

    [Fact]
    public void UniversalSelector_MatchesEveryElement_AndLosesToATypeSelector()
    {
        var doc = HtmlDocument.Load("<style>* { color: red; box-sizing: border-box } p { color: blue }</style><p>x</p><div>y</div>");

        doc.Problems.ShouldBeEmpty();
        El(doc, "p").Style["color"].Text.ShouldBe("blue");
        El(doc, "div").Style["color"].Text.ShouldBe("red");
        El(doc, "p").Style["box-sizing"].Text.ShouldBe("border-box");
        El(doc, "div").Style["box-sizing"].Text.ShouldBe("border-box");
    }
}
