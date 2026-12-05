using DIR.Lib.Html;
using Shouldly;

namespace DIR.Lib.Tests;

/// <summary>The CSS subset parser, selectors with specificity, the property table and the value readers.</summary>
public sealed class CssParserTests
{
    private static (List<CssRule> Rules, List<HtmlProblem> Problems) Parse(string css, string? file = null)
    {
        var problems = new List<HtmlProblem>();
        return (CssParser.ParseStylesheet(css, new Loc(file, 1, 1), problems), problems);
    }

    private static void ShouldBeAt(HtmlProblem p, int line, int column, string subject, string? file = null)
    {
        p.File.ShouldBe(file);
        p.Line.ShouldBe(line);
        p.Column.ShouldBe(column);
        p.Subject.ShouldBe(subject);
    }

    [Fact]
    public void RuleSet_SelectorListAndDeclarations_WithPositions()
    {
        var (rules, problems) = Parse("a, b.c { color: red; width: 10px }");

        problems.ShouldBeEmpty();
        var rule = rules.Single();
        rule.Selectors.Select(s => s.Text).ShouldBe(["a", "b.c"]);
        rule.Declarations.Select(d => (d.Name, d.Value)).ShouldBe([("color", "red"), ("width", "10px")]);
        rule.Declarations[0].Pos.ShouldBe(new Loc(null, 1, 10));
        rule.Declarations[0].ValuePos.ShouldBe(new Loc(null, 1, 17));
        rule.Declarations[1].Pos.ShouldBe(new Loc(null, 1, 22));
    }

    [Fact]
    public void Comments_AreSkipped()
    {
        var (rules, problems) = Parse("/* a */ p { color: red /* c */ }\n/* d */");

        problems.ShouldBeEmpty();
        rules.Single().Declarations.Single().Value.ShouldBe("red");
    }

    [Fact]
    public void Declaration_NamesAreLowerCased()
    {
        var (rules, problems) = Parse("P { COLOR: Red }");

        problems.ShouldBeEmpty();
        rules.Single().Declarations.Single().Name.ShouldBe("color");
        rules.Single().Selectors.Single().Parts[0].Tag.ShouldBe("p");
    }

    [Theory]
    [InlineData("p", 1)]
    [InlineData(".a", 256)]
    [InlineData("#i", 65536)]
    [InlineData("div.a#i", 65536 + 256 + 1)]
    [InlineData("ul > li:hover", 256 + 2)]
    [InlineData("a b", 2)]
    [InlineData("button.primary#save", 65536 + 256 + 1)]
    public void Specificity_IsCountedAsCssDoes(string selector, int expected)
    {
        var (rules, problems) = Parse(selector + " { color: red }");

        problems.ShouldBeEmpty();
        rules.Single().Selectors.Single().Specificity.ShouldBe(expected);
    }

    [Fact]
    public void Combinators_AndHoverOnTheLastCompound()
    {
        var (rules, problems) = Parse("ul > li a:hover { color: red }");

        problems.ShouldBeEmpty();
        var sel = rules.Single().Selectors.Single();
        sel.Parts.Count.ShouldBe(3);
        sel.Combinators[1].ShouldBe('>');
        sel.Combinators[2].ShouldBe(' ');
        sel.Hover.ShouldBeTrue();
        sel.Parts[2].Tag.ShouldBe("a");
    }

    [Theory]
    [InlineData("*")]
    [InlineData("*.a")]
    [InlineData("*#x")]
    [InlineData("*:hover")]
    [InlineData(".a > *")]
    [InlineData("* .b")]
    public void UniversalSelector_Parses_AddingNothingToSpecificity(string selector)
    {
        var (rules, problems) = Parse(selector + " { color: red }");

        problems.ShouldBeEmpty();
        var sel = rules.Single().Selectors[0];
        sel.Specificity.ShouldBe(selector switch
        {
            "*" => 0,
            "*#x" => 65536,
            _ => 256,
        });
    }

    [Theory]
    [InlineData("a*")]
    [InlineData("a[href]")]
    [InlineData("a + b")]
    [InlineData("a ~ b")]
    [InlineData("a:focus")]
    [InlineData("a:first-child")]
    [InlineData("a::before")]
    [InlineData(".a:hover b")]
    public void UnsupportedSelector_IsAProblemAtItsPosition_AndOnlyItsRuleIsLeftOut(string selector)
    {
        var (rules, problems) = Parse("p { color: red }\n  " + selector + " { color: red }\nq { color: blue }");

        ShouldBeAt(problems.Single(), 2, 3, selector);
        rules.Select(r => r.Selectors[0].Text).ShouldBe(["p", "q"]);
    }

    [Fact]
    public void UnsupportedSelector_InAList_LeavesTheWholeRuleOut()
    {
        var (rules, problems) = Parse("a, a[x], b { color: red }");

        ShouldBeAt(problems.Single(), 1, 4, "a[x]");
        rules.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("@media screen { a { color: red } }")]
    [InlineData("@import url(x.css);")]
    [InlineData("@keyframes k { from { color: red } to { color: blue } }")]
    [InlineData("@font-face { font-family: x }")]
    [InlineData("@charset \"utf-8\";")]
    public void AtRule_IsAProblemAtItsPosition_AndTheNextRuleStillParses(string atRule)
    {
        var (rules, problems) = Parse("\n" + atRule + "\np { color: red }");

        var name = atRule.Substring(0, atRule.IndexOfAny([' ', ';'])).TrimEnd();
        ShouldBeAt(problems.Single(), 2, 1, name);
        rules.Single().Selectors[0].Text.ShouldBe("p");
    }

    [Fact]
    public void Important_IsAProblemAtTheBang_AndTheDeclarationIsDropped()
    {
        var (rules, problems) = Parse("p {\n  color: red !important;\n  width: 1px\n}");

        ShouldBeAt(problems.Single(), 2, 14, "!important");
        rules.Single().Declarations.Select(d => d.Name).ShouldBe(["width"]);
    }

    [Theory]
    [InlineData("margin")]
    [InlineData("margin-left")]
    [InlineData("padding-top")]
    [InlineData("padding-left")]
    [InlineData("float")]
    [InlineData("top")]
    [InlineData("left")]
    [InlineData("right")]
    [InlineData("bottom")]
    [InlineData("z-index")]
    [InlineData("animation")]
    [InlineData("transition")]
    [InlineData("border-left-color")]
    [InlineData("border-top-width")]
    [InlineData("frobnicate")]
    public void OutOfSubsetProperty_IsAProblemAtItsDeclaration(string name)
    {
        var (rules, problems) = Parse("p {\n   " + name + ": 1 }");

        ShouldBeAt(problems.Single(), 2, 4, name);
        rules.Single().Declarations.ShouldBeEmpty();
    }

    [Fact]
    public void OutOfSubsetProperty_IsReportedEvenWhenItsRuleIsLeftOut()
    {
        var (rules, problems) = Parse("a[x] { margin: 0 }");

        problems.Count.ShouldBe(2);
        ShouldBeAt(problems[0], 1, 1, "a[x]");
        ShouldBeAt(problems[1], 1, 8, "margin");
        rules.ShouldBeEmpty();
    }

    [Fact]
    public void EveryPropertyOfTheSubsetIsKnown()
    {
        CssProperties.Names.Length.ShouldBe(26);
        foreach (var name in CssProperties.Names)
        {
            var (rules, problems) = Parse("p { " + name + ": 1 }");
            problems.ShouldBeEmpty();
            rules.Single().Declarations.Single().Name.ShouldBe(name);
        }
    }

    [Fact]
    public void MalformedDeclarations_AreProblems()
    {
        var (_, problems) = Parse("p { color }\nq { width: }");

        problems.Count.ShouldBe(2);
        ShouldBeAt(problems[0], 1, 5, "color");
        ShouldBeAt(problems[1], 2, 5, "width");
    }

    [Fact]
    public void StyleAttributeDeclarations_MapIntoTheHtml()
    {
        var problems = new List<HtmlProblem>();

        var decls = CssParser.ParseDeclarations("color: red;  margin: 0", new Loc(null, 3, 10), problems);

        decls.Single().Pos.ShouldBe(new Loc(null, 3, 10));
        decls.Single().ValuePos.ShouldBe(new Loc(null, 3, 17));
        ShouldBeAt(problems.Single(), 3, 23, "margin");
    }

    [Fact]
    public void StyleAttributeDeclarations_OnLaterLines_UseTheirOwnColumn()
    {
        var problems = new List<HtmlProblem>();

        CssParser.ParseDeclarations("color: red;\n  margin: 0", new Loc(null, 2, 5), problems);

        ShouldBeAt(problems.Single(), 3, 3, "margin");
    }

    [Fact]
    public void ProblemsInASheet_CarryItsFile()
    {
        var (_, problems) = Parse("p { margin: 0 }", "site.css");

        ShouldBeAt(problems.Single(), 1, 5, "margin", "site.css");
    }

    [Theory]
    [InlineData("#abc", "#aabbcc")]
    [InlineData("#abcd", "#aabbccdd")]
    [InlineData("#A1B2C3", "#a1b2c3")]
    [InlineData("#a1b2c3d4", "#a1b2c3d4")]
    [InlineData("rgb(255, 0, 128)", "#ff0080")]
    [InlineData("rgba(0, 0, 0, 0.5)", "#00000080")]
    [InlineData("rgba(10,20,30,1)", "#0a141eff")]
    [InlineData("RED", "#ff0000")]
    [InlineData("transparent", "#00000000")]
    [InlineData("var(--Accent)", "Accent")]
    public void Colour_IsReadToHexOrRole(string css, string expected)
    {
        var problems = new List<HtmlProblem>();

        CssValues.TryReadColor(css, new Loc(null, 1, 1), problems, out var value).ShouldBeTrue();

        value.ShouldBe(expected);
        problems.ShouldBeEmpty();
    }

    [Fact]
    public void Colour_BasicNamesAndAllRoles()
    {
        CssValues.Roles.Length.ShouldBe(17);
        foreach (var role in CssValues.Roles)
        {
            CssValues.TryReadColor("var(--" + role + ")", new Loc(null, 1, 1), new List<HtmlProblem>(), out var v).ShouldBeTrue();
            v.ShouldBe(role);
        }

        foreach (var name in new[] { "black", "silver", "gray", "white", "maroon", "red", "purple", "fuchsia", "green", "lime", "olive", "yellow", "navy", "blue", "teal", "aqua" })
        {
            CssValues.TryReadColor(name, new Loc(null, 1, 1), new List<HtmlProblem>(), out _).ShouldBeTrue(name);
        }
    }

    [Theory]
    [InlineData("orange")]
    [InlineData("#12")]
    [InlineData("#12345")]
    [InlineData("#ggg")]
    [InlineData("var(--Other)")]
    [InlineData("var(--accent)")]
    [InlineData("hsl(0, 0%, 0%)")]
    [InlineData("rgb(1, 2)")]
    [InlineData("rgb(a, b, c)")]
    public void Colour_OutsideTheSubset_IsAProblemAtTheValue(string css)
    {
        var problems = new List<HtmlProblem>();

        CssValues.TryReadColor(css, new Loc("x.css", 4, 7), problems, out _).ShouldBeFalse();

        ShouldBeAt(problems.Single(), 4, 7, css, "x.css");
    }

    [Theory]
    [InlineData("12px", 12)]
    [InlineData("0", 0)]
    [InlineData("1.5px", 1.5)]
    [InlineData("-4px", -4)]
    [InlineData("0px", 0)]
    public void Length_IsReadToPx(string css, double expected)
    {
        var problems = new List<HtmlProblem>();

        CssValues.TryReadLength(css, new Loc(null, 1, 1), problems, out var px).ShouldBeTrue();

        px.ShouldBe(expected);
        problems.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("1em")]
    [InlineData("12")]
    [InlineData("50%")]
    [InlineData("auto")]
    [InlineData("px")]
    public void Length_OutsideTheSubset_IsAProblemAtTheValue(string css)
    {
        var problems = new List<HtmlProblem>();

        CssValues.TryReadLength(css, new Loc(null, 2, 9), problems, out _).ShouldBeFalse();

        ShouldBeAt(problems.Single(), 2, 9, css);
    }
}
