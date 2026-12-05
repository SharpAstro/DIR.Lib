using DIR.Lib.Html;
using Shouldly;

namespace DIR.Lib.Tests;

/// <summary>Everything outside the first HTML subset is a problem at its line and column. Each snippet sits on line 2,
/// after a body line that gives the document its size, so the column is the column within the snippet.</summary>
public sealed class HtmlProblemTests
{
    private const string Body = "<body style=\"width:360px;height:640px\">";

    private static void At(string snippet, int column, string subject, int line = 2)
    {
        var t = HtmlPrototype.Translate(Body + "\n" + snippet);

        t.Json.ShouldBeNull();
        t.Problems.Any(p => p.Line == line && p.Column == column && p.Subject == subject && p.File == null)
            .ShouldBeTrue(snippet + " => " + string.Join("; ", t.Problems.Select(p => p + " [" + p.Subject + "]")));
    }

    [Theory]
    [InlineData("<textarea></textarea>", 1, "textarea")]
    [InlineData("<br>", 1, "br")]
    [InlineData("<table></table>", 1, "table")]
    [InlineData("<ul></ul>", 1, "ul")]
    public void UnsupportedElement(string snippet, int column, string subject) => At(snippet, column, subject);

    [Fact]
    public void OtherInputType() => At("<input type=\"radio\">", 14, "input");

    [Fact]
    public void AttributeTheElementDoesNotRead() => At("<div data-foo=\"x\"></div>", 6, "data-foo");

    [Fact]
    public void UnknownIcon() => At("<i data-icon=\"Nope\"></i>", 15, "data-icon");

    [Fact]
    public void IconWithContent() => At("<i data-icon=\"Pin\">x</i>", 20, "text");

    [Fact]
    public void IconWithoutAName() => At("<i></i>", 1, "i");

    [Fact]
    public void TwoActionsOnOneElement() => At("<button onclick=\"x\" data-action=\"call:y\">b</button>", 21, "data-action");

    [Fact]
    public void TwoActionsOnALink() => At("<a data-action=\"call:y\" href=\"#main\">b</a>", 25, "href");

    [Fact]
    public void MalformedWhen() => At("<div data-when=\"nope\"><p>x</p></div>", 17, "data-when");

    [Fact]
    public void WhenOnTargetOtherThanCompactOrRegular() => At("<div data-selected-when=\"target=wide\"><p>x</p></div>", 26, "data-selected-when");

    [Fact]
    public void SetTheReadOnlyTarget() => At("<button data-action=\"set:target=compact\">b</button>", 22, "data-action");

    [Fact]
    public void ToggleTheReadOnlyTarget() => At("<button data-double-action=\"toggle:target\">b</button>", 29, "data-double-action");

    [Fact]
    public void UnknownActionForm() => At("<div data-action=\"run:x\"><p>x</p></div>", 19, "data-action");

    [Fact]
    public void GotoToNoScreen() => At("<div data-action=\"goto:nowhere\"><p>x</p></div>", 6, "data-action");

    [Fact]
    public void PercentageOtherThanOneHundred() => At("<div style=\"width:50%\"><p>x</p></div>", 19, "50%");

    [Fact]
    public void OneHundredPercentAlongAFlexMainAxis() => At("<div style=\"display:flex\"><p style=\"width:100%\">x</p></div>", 43, "width");

    [Fact]
    public void PreWithoutDataMarkdown() => At("<pre>x</pre>", 1, "pre");

    [Fact]
    public void CanvasSizeNotANumber() => At("<canvas width=\"big\"></canvas>", 16, "width");

    [Fact]
    public void CheckboxAttributeNotRead() => At("<label><input type=\"checkbox\" checked> L</label>", 31, "checked");

    [Fact]
    public void IdBreakingTheRule() => At("<div id=\"a b\"></div>", 10, "id");

    [Fact]
    public void HrefOtherThanAnAnchor() => At("<a href=\"http://x\">t</a>", 10, "href");

    [Fact]
    public void LinkWithNoHref() => At("<a>t</a>", 1, "a");

    [Fact]
    public void OnclickNotACallName() => At("<button onclick=\"a b\">x</button>", 18, "onclick");

    [Fact]
    public void InlineFormattingInText() => At("<p>a <b>x</b></p>", 6, "b");

    [Fact]
    public void TextBesideElementsInAContainer() => At("<div>hi <p>x</p></div>", 6, "text");

    [Fact]
    public void CheckboxWithoutALabel() => At("<input type=\"checkbox\">", 1, "input");

    [Fact]
    public void ImageWithoutSource() => At("<img alt=\"x\">", 1, "img");

    [Fact]
    public void ImageSizeNotPx() => At("<img src=\"a.png\" width=\"10%\">", 25, "width");

    [Fact]
    public void UnevenPadding() => At("<div style=\"padding:1px 2px 3px 4px\"><p>x</p></div>", 21, "padding");

    [Fact]
    public void Margin() => At("<div style=\"margin:4px\"><p>x</p></div>", 13, "margin");

    [Fact]
    public void PerSideBorderColours() => At("<div style=\"border-color:red blue\"><p>x</p></div>", 26, "border-color");

    [Fact]
    public void NonSolidBorder() => At("<div style=\"border:1px dashed red\"><p>x</p></div>", 20, "border");

    [Fact]
    public void FlexGrowOutsideAFlexParent() => At("<div><p style=\"flex-grow:1\">x</p></div>", 16, "flex-grow");

    [Fact]
    public void UnknownUnit() => At("<div style=\"width:10em\"><p>x</p></div>", 19, "10em");

    [Fact]
    public void UnknownColourRole() => At("<p style=\"color:var(--Nope)\">x</p>", 17, "var(--Nope)");

    [Fact]
    public void BackgroundThatIsNotAColour() => At("<div style=\"background:url(x.png)\"><p>x</p></div>", 24, "url(x.png)");

    [Fact]
    public void DisplayOutsideBlockAndFlex() => At("<div style=\"display:grid\"><p>x</p></div>", 21, "display");

    [Fact]
    public void HoverWithAnotherProperty() => At("<style>.a:hover { color: red }</style><p class=\"a\">x</p>", 19, "color");

    [Fact]
    public void ColourOnAButton() => At("<button style=\"color:red\">b</button>", 16, "color");

    [Fact]
    public void JustifiedText() => At("<p style=\"text-align:justify\">x</p>", 22, "text-align");

    [Fact]
    public void OtherFontFamily() => At("<p style=\"font-family:serif\">x</p>", 23, "font-family");

    [Fact]
    public void OtherFontWeight() => At("<p style=\"font-weight:600\">x</p>", 23, "font-weight");

    [Fact]
    public void AlignItemsStretch() => At("<div style=\"display:flex;align-items:stretch\"><p>x</p></div>", 38, "align-items");

    [Fact]
    public void JustifyContentSpaceAround() => At("<div style=\"display:flex;justify-content:space-around\"><p>x</p></div>", 42, "justify-content");

    [Fact]
    public void ReverseFlexDirection() => At("<div style=\"display:flex;flex-direction:row-reverse\"><p>x</p></div>", 41, "flex-direction");

    [Fact]
    public void FlexPropertyWithoutFlex() => At("<div style=\"gap:4px\"><p>x</p></div>", 13, "gap");

    [Fact]
    public void BodyWithoutASize()
    {
        var t = HtmlPrototype.Translate("<body><p>x</p></body>");

        t.Json.ShouldBeNull();
        t.Problems.ShouldContain(p => p.Line == 1 && p.Column == 1 && p.Subject == "body");
    }

    [Fact]
    public void BodyMixingScreensWithOtherContent() => At("<section data-screen id=\"a\"><p>x</p></section>\n<p>stray</p>", 1, "p", 3);

    [Fact]
    public void ScreenWithoutAnId() => At("<section data-screen><p>x</p></section>", 1, "section");

    [Fact]
    public void MissingDocumentBody()
    {
        var t = HtmlPrototype.Translate("<p>x</p>");

        t.Json.ShouldBeNull();
        t.Problems.ShouldContain(p => p.Line == 1 && p.Column == 1 && p.Subject == "p");
    }

    [Fact]
    public void ProblemsInALinkedSheetNameTheFile()
    {
        var t = HtmlPrototype.Translate("<head><link rel=\"stylesheet\" href=\"a.css\"></head>" + Body + "<p class=\"x\">x</p></body>",
            _ => ".x { float: left }");

        t.Json.ShouldBeNull();
        t.Problems.ShouldContain(p => p.File == "a.css" && p.Line == 1 && p.Column == 6);
    }
}
