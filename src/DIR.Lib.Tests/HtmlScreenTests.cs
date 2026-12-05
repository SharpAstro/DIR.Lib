using System.Text.Json.Nodes;
using DIR.Lib.Html;
using DIR.Lib.Prototyping;
using Shouldly;

namespace DIR.Lib.Tests;

/// <summary>HtmlPrototype.TranslateScreen: one screen per file, as a host that keeps a screen in each file uses it.</summary>
public sealed class HtmlScreenTests
{
    private const string Home = """
        <html>
        <head><title>Home page</title></head>
        <body style="display:flex;flex-direction:column;gap:4px">
          <span>Hello</span>
          <a href="#about">About</a>
        </body>
        </html>
        """;

    private const string About = """
        <html>
        <body>
          <p>About</p>
          <button onclick="back">Back</button>
        </body>
        </html>
        """;

    private static string Problems(HtmlTranslation t) => string.Join("; ", t.Problems.Select(p => p.ToString()));

    [Fact]
    public void AOneScreenBodyGivesThatScreensObjectWithNoSizeRequired()
    {
        var t = HtmlPrototype.TranslateScreen(Home, "home");

        t.Problems.ShouldBeEmpty(Problems(t));
        var json = JsonNode.Parse(t.Json!)!.AsObject();
        json["id"]!.GetValue<string>().ShouldBe("home");
        json["title"]!.GetValue<string>().ShouldBe("Home page");
        json["root"]!["kind"]!.GetValue<string>().ShouldBe("vstack");
        json["root"]!["children"]!.AsArray().Count.ShouldBe(2);
        json.ContainsKey("width").ShouldBeFalse();
        json.ContainsKey("screens").ShouldBeFalse();
        t.Screens.Select(s => s.Id).ShouldBe(["home"]);
    }

    [Fact]
    public void TheTitleIsTheIdWhenThereIsNoHeadTitle()
    {
        var t = HtmlPrototype.TranslateScreen(About, "about");

        t.Problems.ShouldBeEmpty(Problems(t));
        JsonNode.Parse(t.Json!)!["title"]!.GetValue<string>().ShouldBe("about");
        t.Calls.Select(c => c.Name).ShouldBe(["back"]);
    }

    private const string WidthBody = "<body style=\"width:640px;height:200px\"><p>x</p></body>";

    private static int Col(string line, string needle)
    {
        var i = line.IndexOf(needle, StringComparison.Ordinal);
        i.ShouldBeGreaterThanOrEqualTo(0, needle);
        return i + 1;
    }

    [Fact]
    public void ABodyWidthOrHeightIsAProblemSayingTheHeaderHoldsTheSize()
    {
        var t = HtmlPrototype.TranslateScreen(WidthBody, "a");

        t.Json.ShouldBeNull();
        t.Problems.Count.ShouldBe(2);
        t.Problems.ShouldAllBe(p => p.Message.Contains("header") && p.Line == 1);
        t.Problems.Select(p => p.Column).ShouldBe([Col(WidthBody, "width"), Col(WidthBody, "height")], ignoreOrder: true);
    }

    [Fact]
    public void ASectionIsAProblem()
    {
        var t = HtmlPrototype.TranslateScreen("<body>\n<section id=\"s\" data-screen=\"S\"><p>x</p></section>\n</body>", "a");

        t.Json.ShouldBeNull();
        t.Problems.ShouldContain(p => p.Subject == "section" && p.Line == 2 && p.Column == 1, Problems(t));
    }

    [Theory]
    [InlineData("has space")]
    [InlineData("")]
    [InlineData("a.b")]
    public void ABadIdIsAProblem(string id)
    {
        var t = HtmlPrototype.TranslateScreen("<body><p>x</p></body>", id);

        t.Json.ShouldBeNull();
        var p = t.Problems.ShouldHaveSingleItem();
        p.Subject.ShouldBe("id");
        p.Message.ShouldContain("'" + id + "'");
    }

    [Fact]
    public void AProblemInALinkedStylesheetIsReportedWithItsFileLineAndColumn()
    {
        const string html = "<html><head><link rel=\"stylesheet\" href=\"s.css\"></head><body><p class=\"x\">x</p></body></html>";
        const string css = ".x {\n  color: red;\n  margin: 4px;\n}\n";

        var t = HtmlPrototype.TranslateScreen(html, "a", href => href == "s.css" ? css : null);

        t.Json.ShouldBeNull();
        var p = t.Problems.ShouldHaveSingleItem();
        p.File.ShouldBe("s.css");
        p.Line.ShouldBe(3);
        p.Column.ShouldBe(3);
    }

    [Fact]
    public void TranslateIsUnchangedAndStillNeedsTheBodySize()
    {
        var t = HtmlPrototype.Translate(Home);

        t.Json.ShouldBeNull();
        t.Problems.ShouldContain(p => p.Message.Contains("width"));
    }

    private static string Assemble(params string[] screens)
    {
        var header = JsonNode.Parse("{\"width\":400,\"height\":300,\"entry\":\"home\",\"screens\":[]}")!.AsObject();
        var array = new JsonArray();
        foreach (var s in screens)
        {
            array.Add(JsonNode.Parse(s));
        }

        header["screens"] = array;
        return header.ToJsonString();
    }

    [Fact]
    public void TwoScreenTranslationsAssembleUnderAHeaderAndLoad()
    {
        var home = HtmlPrototype.TranslateScreen(Home, "home");
        var about = HtmlPrototype.TranslateScreen(About, "about");

        var result = Prototype.Load(Assemble(home.Json!, about.Json!));

        result.Problems.ShouldBeEmpty(string.Join("; ", result.Problems));
        result.Document!.Screens.Select(s => s.Id).ShouldBe(["home", "about"]);
    }

    [Fact]
    public void ALoaderProblemInTheAssembledDocumentMapsBackToTheScreensHtmlLine()
    {
        // The host's Prototype.Load checks the goto, since a screen file cannot see the other files.
        var home = HtmlPrototype.TranslateScreen(Home, "home");
        var lost = HtmlPrototype.TranslateScreen("<body>\n<p>Lost</p>\n<a href=\"#nowhere\">Go</a>\n</body>", "about");
        lost.Problems.ShouldBeEmpty(Problems(lost));

        var result = Prototype.Load(Assemble(home.Json!, lost.Json!));

        var problem = result.Problems.ShouldHaveSingleItem();
        problem.Path.ShouldStartWith("$.screens[1]");
        var stripped = "$" + problem.Path.Substring("$.screens[1]".Length);
        lost.TryGetSource(stripped, out var at).ShouldBeTrue(problem.Path);
        at.Line.ShouldBe(3);
        at.Column.ShouldBe(4);
    }

    /// <summary>The label and the dialog are the div's only element children and the switch that consumes the label is
    /// outside it, so the div reads as a modal only when the consumed label is counted. Counted, the modal's layer was
    /// gone by the time it was translated and the translation threw; uncounted, the div is a plain container and the
    /// dialog in it is the problem.</summary>
    [Fact]
    public void AModalWhoseFirstChildIsAConsumedLabelIsAProblemAtTheDialogNotAnException()
    {
        const string html = "<body>\n<div><label for=\"s\">Dark</label>\n<dialog open><p>x</p></dialog></div>\n"
            + "<input type=\"checkbox\" role=\"switch\" id=\"s\" name=\"dark\">\n</body>";

        var t = HtmlPrototype.TranslateScreen(html, "a");

        t.Json.ShouldBeNull();
        var problem = t.Problems.ShouldHaveSingleItem(Problems(t));
        problem.Subject.ShouldBe("dialog");
        problem.Line.ShouldBe(3);
        problem.Column.ShouldBe(1);
    }
}
