using DIR.Lib.Prototyping;
using Shouldly;

namespace DIR.Lib.Tests;

/// <summary>Prototype.LoadHtml: a problem of either stage comes back at its place in the HTML (or the linked stylesheet).</summary>
public sealed class PrototypeLoadHtmlTests
{
    private const string Body = "<body style=\"width:360px;height:240px\">";

    [Fact]
    public void ASoundDocumentLoadsLikeLoad()
    {
        var result = Prototype.LoadHtml(Body + "<p>Hi</p></body>");

        result.Problems.ShouldBeEmpty();
        result.IsValid.ShouldBeTrue();
        result.Document!.Entry.ShouldBe("main");
    }

    [Fact]
    public void ATranslationProblemKeepsItsLineAndColumn()
    {
        var html = "<!DOCTYPE html>\n<html>\n" + Body + "\n  <p>Hi</p>\n  <video src=\"x.mp4\"></video>\n</body></html>";

        var result = Prototype.LoadHtml(html);

        result.IsValid.ShouldBeFalse();
        var p = result.Problems.ShouldHaveSingleItem();
        p.Line.ShouldBe(5);
        p.Column.ShouldBe(3);
        p.File.ShouldBeNull();
        p.Message.ShouldContain("video");
        p.ToString().ShouldStartWith("html:5:3:");
    }

    [Fact]
    public void ALoaderProblemComesBackAtTheLinkInTheHtml()
    {
        var html = "<html>\n" + Body + "\n<section data-screen id=\"home\">\n  <p>Home</p>\n  <a href=\"#nowhere\">Lost</a>\n</section>\n</body></html>";

        var result = Prototype.LoadHtml(html);

        result.IsValid.ShouldBeFalse();
        result.Problems.ShouldContain(x => x.Message.Contains("nowhere"));
        var p = result.Problems.First(x => x.Message.Contains("nowhere"));
        p.Line.ShouldBe(5);
        p.Column.ShouldBeGreaterThanOrEqualTo(3);
        p.Path.ShouldContain(".action");
        p.File.ShouldBeNull();
    }

    [Fact]
    public void AProblemInALinkedSheetCarriesItsFile()
    {
        var html = "<html><head>\n<link rel=\"stylesheet\" href=\"bad.css\">\n</head>" + Body + "<p class=\"x\">Hi</p></body></html>";
        string? Sheet(string href) => href == "bad.css" ? ".x {\n  float: left;\n}\n" : null;

        var result = Prototype.LoadHtml(html, Sheet);

        result.IsValid.ShouldBeFalse();
        var p = result.Problems.ShouldHaveSingleItem();
        p.File.ShouldBe("bad.css");
        p.Line.ShouldBe(2);
        p.Column.ShouldBe(3);
        p.ToString().ShouldStartWith("bad.css:2:3:");
    }

    [Fact]
    public void ProblemsOfLoadPrintAndSerialiseAsBefore()
    {
        var result = Prototype.Load("{ not json");

        result.Problems[0].Line.ShouldBe(0);
        result.Problems[0].ToString().ShouldStartWith("$: not valid JSON");
        result.ProblemsToJson().ShouldNotContain("\"Line\"");
        result.ProblemsToJson().ShouldNotContain("\"Column\"");
        result.ProblemsToJson().ShouldNotContain("\"File\"");
    }
}
