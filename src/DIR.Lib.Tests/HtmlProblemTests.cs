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
    [InlineData("<caption></caption>", 1, "caption")]
    [InlineData("<ul></ul>", 1, "ul")]
    public void UnsupportedElement(string snippet, int column, string subject) => At(snippet, column, subject);

    [Fact]
    public void OtherInputType() => At("<input type=\"file\">", 14, "input");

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
    public void DisplayOutsideBlockAndFlex() => At("<div style=\"display:inline\"><p>x</p></div>", 21, "display");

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

    // ---------- containers (#374): grid, wrap, dock, overlay, modal ----------

    /// <summary>As <see cref="At"/>, with the column found as where <paramref name="needle"/> first sits in the snippet.</summary>
    private static void AtNeedle(string snippet, string needle, string subject)
    {
        var index = snippet.IndexOf(needle, StringComparison.Ordinal);
        index.ShouldBeGreaterThanOrEqualTo(0, needle);
        At(snippet, index + 1, subject);
    }

    [Fact]
    public void OverlayWithThreeChildren()
        => AtNeedle("<div style=\"position:relative\"><p>a</p><div style=\"position:absolute;inset:0\"><p>b</p></div><p>c</p></div>", "<p>c", "p");

    [Fact]
    public void OverlayWithOneChild()
        => AtNeedle("<div style=\"position:relative\"><p>a</p></div>", "<div", "div");

    [Fact]
    public void OverlaySecondChildNotAbsolute()
        => AtNeedle("<div style=\"position:relative\"><p>a</p><p>b</p></div>", "<p>b", "p");

    [Fact]
    public void OverlaySecondChildWithoutInset()
        => AtNeedle("<div style=\"position:relative\"><p>a</p><div style=\"position:absolute\"><p>b</p></div></div>", "position:absolute", "position");

    [Fact]
    public void InsetOtherThanZero()
        => AtNeedle("<div style=\"position:relative\"><p>a</p><div style=\"position:absolute;inset:4px\"><p>b</p></div></div>", "4px", "inset");

    [Fact]
    public void PositionedElementThatIsNotAnOverlaysSecondChild()
        => AtNeedle("<div><p style=\"position:absolute\">x</p></div>", "position", "position");

    [Fact]
    public void InsetOutsideAnOverlay()
        => AtNeedle("<div><p style=\"inset:0\">x</p></div>", "inset", "inset");

    [Fact]
    public void PositionOtherThanRelativeOrAbsolute()
        => AtNeedle("<div style=\"position:fixed\"><p>x</p></div>", "position", "position");

    [Fact]
    public void DockWithTwoUnsidedChildren()
        => AtNeedle("<div data-dock><p>a</p><p>b</p></div>", "<p>b", "p");

    [Fact]
    public void DockWithNoUnsidedChild()
        => AtNeedle("<div data-dock><p data-side=\"top\" style=\"height:10px\">a</p></div>", "data-dock", "data-dock");

    [Fact]
    public void DockSideNotOneOfFour()
        => AtNeedle("<div data-dock><p data-side=\"middle\">a</p><p>b</p></div>", "middle", "data-side");

    [Fact]
    public void DockedChildWithoutItsExtent()
        => AtNeedle("<div data-dock><p data-side=\"left\">a</p><p>b</p></div>", "<p data-side", "p");

    [Fact]
    public void DockedChildWithAHeightWhereAWidthIsNeeded()
        => AtNeedle("<div data-dock><p data-side=\"left\" style=\"height:10px\">a</p><p>b</p></div>", "<p data-side", "p");

    [Fact]
    public void DockOnAFlexContainer()
        => AtNeedle("<div data-dock style=\"display:flex\"><p>a</p></div>", "flex", "display");

    [Fact]
    public void DockOnALeaf()
        => AtNeedle("<p data-dock>a</p>", "data-dock", "data-dock");

    [Fact]
    public void DataSideOutsideADock()
        => AtNeedle("<div><p data-side=\"left\">x</p></div>", "data-side", "data-side");

    [Fact]
    public void DialogThatIsNotTheSecondChild()
        => AtNeedle("<div><dialog><p>x</p></dialog><p>y</p></div>", "<dialog", "dialog");

    [Fact]
    public void DialogAmongThreeChildren()
        => AtNeedle("<div><p>a</p><dialog><p>x</p></dialog><p>y</p></div>", "<dialog", "dialog");

    [Fact]
    public void DialogAlone()
        => AtNeedle("<dialog><p>x</p></dialog>", "<dialog", "dialog");

    [Fact]
    public void OpenOutsideADialog()
        => AtNeedle("<div open><p>x</p></div>", "open", "open");

    [Fact]
    public void DismissWithAnUnknownAction()
        => AtNeedle("<div><p>a</p><dialog data-dismiss=\"run:x\"><p>b</p></dialog></div>", "run:x", "data-dismiss");

    [Theory]
    [InlineData("repeat(3, 2fr)")]
    [InlineData("100px 1fr")]
    [InlineData("auto auto")]
    [InlineData("1fr 2fr")]
    [InlineData("repeat(2, minmax(0, 1fr))")]
    [InlineData("repeat(auto-fill, 1fr)")]
    public void GridTemplateOtherThanEqualColumns(string template)
        => AtNeedle("<div style=\"display:grid;grid-template-columns:" + template + "\"><p>x</p></div>", template, "grid-template-columns");

    [Fact]
    public void GridTemplateWithoutDisplayGrid()
        => AtNeedle("<div style=\"grid-template-columns:1fr 1fr\"><p>x</p></div>", "grid-template-columns", "grid-template-columns");

    [Fact]
    public void GridWithoutATemplate()
        => AtNeedle("<div style=\"display:grid\"><p>x</p></div>", "grid", "display");

    [Fact]
    public void FlexDirectionOnAGrid()
        => AtNeedle("<div style=\"display:grid;grid-template-columns:1fr;flex-direction:column\"><p>x</p></div>", "flex-direction", "flex-direction");

    [Fact]
    public void JustifyContentOnAGrid()
        => AtNeedle("<div style=\"display:grid;grid-template-columns:1fr;justify-content:center\"><p>x</p></div>", "justify-content", "justify-content");

    [Fact]
    public void FlexWrapWithoutDisplayFlex()
        => AtNeedle("<div style=\"flex-wrap:wrap\"><p>x</p></div>", "flex-wrap", "flex-wrap");

    [Fact]
    public void FlexWrapOtherThanWrapOrNowrap()
        => AtNeedle("<div style=\"display:flex;flex-wrap:wrap-reverse\"><p>x</p></div>", "wrap-reverse", "flex-wrap");

    [Fact]
    public void JustifyContentOnAWrap()
        => AtNeedle("<div style=\"display:flex;flex-wrap:wrap;justify-content:center\"><p>x</p></div>", "justify-content", "justify-content");

    [Fact]
    public void AlignItemsOnAWrap()
        => AtNeedle("<div style=\"display:flex;flex-wrap:wrap;align-items:center\"><p>x</p></div>", "align-items", "align-items");

    [Fact]
    public void FlexGrowOnAWrapsChild()
        => AtNeedle("<div style=\"display:flex;flex-wrap:wrap\"><p style=\"flex-grow:1\">x</p></div>", "flex-grow", "flex-grow");

    [Fact]
    public void WidthOneHundredPercentOnARowWrapsChild()
        => AtNeedle("<div style=\"display:flex;flex-wrap:wrap\"><p style=\"width:100%\">x</p></div>", "100%", "width");

    [Fact]
    public void HeightOneHundredPercentOnARowWrapsChild()
        => AtNeedle("<div style=\"display:flex;flex-wrap:wrap\"><p style=\"height:100%\">x</p></div>", "100%", "height");

    [Fact]
    public void HeightOneHundredPercentOnAColumnWrapsChild()
        => AtNeedle("<div style=\"display:flex;flex-direction:column;flex-wrap:wrap\"><p style=\"height:100%\">x</p></div>", "100%", "height");

    /// <summary>The label and the dialog are the div's only element children and the switch is outside it: the shape
    /// that threw while a consumed label still counted as the modal's layer.</summary>
    [Fact]
    public void ModalWhoseFirstChildIsALabelConsumedByASwitch()
        => AtNeedle("<div><label for=\"s\">Dark</label><dialog open><p>x</p></dialog></div><input type=\"checkbox\" role=\"switch\" id=\"s\" name=\"dark\">", "<dialog", "dialog");

    [Fact]
    public void DismissBesideADataActionOnTheModal()
        => AtNeedle("<div data-action=\"call:x\"><p>a</p><dialog data-dismiss=\"call:y\"><p>b</p></dialog></div>", "data-dismiss", "data-dismiss");

    [Fact]
    public void RadioGroupThatIsAlsoADock()
        => AtNeedle("<div role=\"radiogroup\" data-dock><label><input type=\"radio\" name=\"a\"> A</label></div>", "data-dock", "data-dock");

    [Fact]
    public void GapNeedsFlexOrGrid()
        => AtNeedle("<div style=\"gap:4px\"><p>x</p></div>", "gap", "gap");

    // ---- controls (#374) ----

    private const string Group = "<div role=\"radiogroup\">";

    [Fact]
    public void RadioGroupWithTwoNames()
        => AtNeedle(Group + "<label><input type=\"radio\" name=\"a\"> A</label><label><input type=\"radio\" name=\"b\"> B</label></div>", "b\"> B", "name");

    [Fact]
    public void RadioOutsideARadiogroup() => At("<input type=\"radio\" name=\"a\">", 1, "input");

    [Fact]
    public void RadioInALabelOutsideARadiogroup()
        => AtNeedle("<label><input type=\"radio\" name=\"a\"> A</label>", "<input", "input");

    [Fact]
    public void RadioWithNoLabel() => AtNeedle(Group + "<input type=\"radio\" name=\"a\"></div>", "<input", "input");

    [Fact]
    public void RadioChecked() => AtNeedle(Group + "<label><input type=\"radio\" name=\"a\" checked> A</label></div>", "checked", "checked");

    [Fact]
    public void RadioValueDiffersFromItsLabel()
        => AtNeedle(Group + "<label><input type=\"radio\" name=\"a\" value=\"x\"> A</label></div>", "x\"", "value");

    [Fact]
    public void RadioGroupWithOtherContent() => AtNeedle(Group + "<label><input type=\"radio\" name=\"a\"> A</label><p>x</p></div>", "<p>", "p");

    [Fact]
    public void RadioGroupWithNoRadio() => At("<div role=\"radiogroup\"></div>", 1, "div");

    [Fact]
    public void RadioGroupWithAnUnknownDataStyle()
        => AtNeedle("<div role=\"radiogroup\" data-style=\"chips\"><label><input type=\"radio\" name=\"a\"> A</label></div>", "chips", "data-style");

    [Fact]
    public void SelectWithNoOption() => At("<select name=\"a\"></select>", 1, "select");

    [Fact]
    public void SelectHoldingSomethingElse() => AtNeedle("<select name=\"a\"><option>A</option><p>x</p></select>", "<p>", "p");

    [Fact]
    public void OptionSelected() => AtNeedle("<select name=\"a\"><option selected>A</option></select>", "selected", "selected");

    [Fact]
    public void OptionValueDiffersFromItsText() => AtNeedle("<select name=\"a\"><option value=\"x\">A</option></select>", "x\"", "value");

    [Fact]
    public void RangeBoundNotANumber() => AtNeedle("<input type=\"range\" name=\"a\" min=\"x\">", "x\"", "min");

    [Fact]
    public void RangeMaxNotAboveMin() => AtNeedle("<input type=\"range\" name=\"a\" min=\"5\" max=\"5\">", "5\">", "max");

    [Fact]
    public void ProgressValueAboveItsMax() => AtNeedle("<progress value=\"5\" max=\"4\"></progress>", "5\"", "value");

    [Fact]
    public void ProgressWithNoValue() => At("<progress></progress>", 1, "progress");

    [Fact]
    public void SwitchWithAnotherRole() => AtNeedle("<input type=\"checkbox\" role=\"button\" name=\"a\">", "button", "role");

    [Fact]
    public void AlignItemsStretchOnARowIsAProblemThatSaysARowCentres()
    {
        var t = HtmlPrototype.Translate(Body + "\n<div style=\"display:flex;align-items:stretch\"><span>a</span></div>");

        t.Json.ShouldBeNull();
        t.Problems.Any(p => p.Line == 2 && p.Subject == "align-items" && p.Message.Contains("a row centres")).ShouldBeTrue(string.Join("; ", t.Problems));
    }

    [Fact]
    public void AlignItemsStretchOnAColumnIsNotAProblem()
        => HtmlPrototype.Translate(Body + "\n<div style=\"display:flex;flex-direction:column;align-items:stretch\"><span>a</span></div></body>").Problems.ShouldBeEmpty();

    // ---------- tables ----------

    private const string Head = "<tr><th>A</th></tr>";

    [Fact]
    public void TableWithNoHeaderRow() => At("<table><tr><td>a</td></tr></table>", 1, "table");

    [Fact]
    public void TableHeaderAfterItsRows()
        => AtNeedle("<table>" + Head + "<tr><td>a</td></tr><thead><tr><th>B</th></tr></thead></table>", "<thead", "thead");

    [Fact]
    public void TableCaption() => AtNeedle("<table><caption>x</caption>" + Head + "</table>", "<caption", "caption");

    [Fact]
    public void TableHoldingText() => AtNeedle("<table>x" + Head + "</table>", "x<tr", "text");

    [Fact]
    public void TableWithDisplay() => AtNeedle("<table style=\"display:flex\">" + Head + "</table>", "display", "display");

    [Fact]
    public void HeaderCellWithPadding() => AtNeedle("<table><tr><th style=\"padding:4px\">A</th></tr></table>", "padding", "padding");

    [Fact]
    public void HeaderCellWithAnAttribute() => AtNeedle("<table><tr><th title=\"t\">A</th></tr></table>", "title", "title");

    [Fact]
    public void HeaderCellHoldingAnElement() => AtNeedle("<table><tr><th><i data-icon=\"Pin\"></i></th></tr></table>", "<i ", "i");

    [Fact]
    public void HeaderCellWithAPercentWidth() => AtNeedle("<table><tr><th style=\"width:50%\">A</th></tr></table>", "50%", "width");

    [Fact]
    public void TheadWithABackground()
        => AtNeedle("<table><thead style=\"background-color:red\">" + Head + "</thead></table>", "background-color", "background-color");

    [Fact]
    public void TbodyWithAnAttribute()
        => AtNeedle("<table>" + Head + "<tbody data-when=\"a=b\"><tr><td>a</td></tr></tbody></table>", "data-when", "data-when");

    [Fact]
    public void RowWithPadding() => AtNeedle("<table>" + Head + "<tr style=\"padding:4px\"><td>a</td></tr></table>", "padding", "padding");

    [Fact]
    public void RowWithMoreCellsThanColumns() => AtNeedle("<table>" + Head + "<tr><td>a</td><td>b</td></tr></table>", "<td>b", "td");

    [Fact]
    public void HeaderCellInABodyRow() => AtNeedle("<table>" + Head + "<tr><th>B</th></tr></table>", "<th>B", "th");

    [Fact]
    public void CellWithColspan()
        => AtNeedle("<table><tr><th>A</th><th>B</th></tr><tr><td colspan=\"2\">a</td></tr></table>", "colspan", "colspan");

    [Fact]
    public void CellWithDisplay() => AtNeedle("<table>" + Head + "<tr><td style=\"display:flex\">a</td></tr></table>", "flex", "display");

    [Fact]
    public void CellWithAWidth() => AtNeedle("<table>" + Head + "<tr><td style=\"width:40px\">a</td></tr></table>", "width", "width");

    [Fact]
    public void RowHeightIsNotAProblem()
        => HtmlPrototype.Translate(Body + "\n<table>" + Head + "<tr style=\"height:40px\"><td>a</td></tr></table></body>").Problems.ShouldBeEmpty();

    [Fact]
    public void RowOutsideATable() => At("<tr><td>a</td></tr>", 1, "tr");

    [Fact]
    public void CellOutsideARow() => At("<td>a</td>", 1, "td");
}
