using DIR.Lib.Html;
using DIR.Lib.Prototyping;
using SharpAstro.Png;
using Shouldly;

namespace DIR.Lib.Tests;

/// <summary>
/// The three HTML fixtures of #369 (a form, two linked screens, a flex toolbar with a linked stylesheet): each translates
/// and loads with no problems, renders on a dark and a light palette against its baseline, and renders pixel for pixel the
/// same as the hand-written JSON beside it, which proves the translation adds no layout of its own.
/// Set DIR_LIB_UPDATE_BASELINES=1 (with a filter on this class) to write the baselines.
/// </summary>
public sealed class HtmlFixtureTests
{
    private static readonly string FontPath = Path.Combine(AppContext.BaseDirectory, "Fonts", "DejaVuSans.ttf");
    private static readonly string BoldFontPath = Path.Combine(AppContext.BaseDirectory, "Fonts", "DejaVuSans-Bold.ttf");
    private static readonly string MonoFontPath = Path.Combine(AppContext.BaseDirectory, "Fonts", "DejaVuSansMono.ttf");
    private static readonly PrototypeFaces Faces = new() { Regular = FontPath, Bold = BoldFontPath, Mono = MonoFontPath };
    private static readonly string FixtureDir = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Html");
    private static readonly string BaselineDir = Path.Combine(AppContext.BaseDirectory, "Baselines");
    private static readonly string SourceBaselineDir = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "Baselines");
    private static readonly bool UpdateBaselines = Environment.GetEnvironmentVariable("DIR_LIB_UPDATE_BASELINES") == "1";

    private static readonly UiTheme LightTheme = new()
    {
        Palette = NotificationsRenderTests.Light,
        Metrics = Prototype.DefaultTheme.Metrics,
    };

    public static TheoryData<string> Fixtures => ["form", "screens", "toolbar", "leaves", "layout", "controls", "imaging", "tables"];

    public static TheoryData<string, string> FixtureAndPalette => new()
    {
        { "form", "dark" }, { "form", "light" },
        { "screens", "dark" }, { "screens", "light" },
        { "toolbar", "dark" }, { "toolbar", "light" },
        { "leaves", "dark" }, { "leaves", "light" },
        { "layout", "dark" }, { "layout", "light" },
        { "controls", "dark" }, { "controls", "light" },
        { "imaging", "dark" }, { "imaging", "light" },
        { "tables", "dark" }, { "tables", "light" },
    };

    private static string Read(string name) => File.ReadAllText(Path.Combine(FixtureDir, name));

    private static string? Sheet(string href) => File.Exists(Path.Combine(FixtureDir, href)) ? Read(href) : null;

    private static PrototypeDocument FromHtml(string fixture)
    {
        var result = Prototype.LoadHtml(Read(fixture + ".html"), Sheet);
        result.Problems.ShouldBeEmpty(string.Join("; ", result.Problems));
        return result.Document!;
    }

    private static PrototypeDocument FromJson(string fixture)
    {
        var result = Prototype.Load(Read(fixture + ".json"));
        result.Problems.ShouldBeEmpty(string.Join("; ", result.Problems));
        return result.Document!;
    }

    private static UiTheme Theme(string palette) => palette == "dark" ? Prototype.DefaultTheme : LightTheme;

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void TheHtmlTranslatesAndLoadsWithNoProblems(string fixture)
    {
        var t = HtmlPrototype.Translate(Read(fixture + ".html"), Sheet);
        t.Problems.ShouldBeEmpty(string.Join("; ", t.Problems.Select(p => p.ToString())));
        FromHtml(fixture).Screens.Length.ShouldBeGreaterThan(0);
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void TheHandWrittenJsonLoadsWithNoProblems(string fixture)
        => FromJson(fixture).Screens.Select(s => s.Id).ShouldBe(FromHtml(fixture).Screens.Select(s => s.Id));

    [Theory]
    [MemberData(nameof(FixtureAndPalette))]
    public void EachScreenMatchesItsBaseline(string fixture, string palette)
    {
        foreach (var (_, screen, image) in Prototype.Render(FromHtml(fixture), Faces, Theme(palette)))
        {
            CompareBaseline(image, $"html_{fixture}_{screen}_{palette}.png");
        }
    }

    [Theory]
    [MemberData(nameof(FixtureAndPalette))]
    public void TheHandWrittenJsonRendersTheSamePixelsAsTheTranslation(string fixture, string palette)
    {
        var translated = Prototype.Render(FromHtml(fixture), Faces, Theme(palette));
        var written = Prototype.Render(FromJson(fixture), Faces, Theme(palette));

        written.Select(r => r.Screen).ShouldBe(translated.Select(r => r.Screen));
        for (var i = 0; i < translated.Length; i++)
        {
            written[i].Image.Pixels.AsSpan().SequenceEqual(translated[i].Image.Pixels)
                .ShouldBeTrue($"{fixture}/{translated[i].Screen} in {palette}: the translation differs from the hand-written JSON");
        }
    }

    private static void CompareBaseline(RgbaImage img, string name)
    {
        var baselinePath = Path.Combine(BaselineDir, name);
        if (UpdateBaselines)
        {
            Directory.CreateDirectory(SourceBaselineDir);
            Directory.CreateDirectory(BaselineDir);
            var png = PngWriter.Encode(img.Pixels, img.Width, img.Height);
            File.WriteAllBytes(Path.Combine(SourceBaselineDir, name), png);
            File.WriteAllBytes(baselinePath, png);
            return;
        }

        File.Exists(baselinePath).ShouldBeTrue($"Baseline '{name}' is missing; generate it with DIR_LIB_UPDATE_BASELINES=1.");
        var baseline = PngReader.Decode(File.ReadAllBytes(baselinePath));
        baseline.Width.ShouldBe(img.Width);
        baseline.Height.ShouldBe(img.Height);
        var maxDiff = 0;
        var diffCount = 0;
        for (var i = 0; i < baseline.Pixels.Length; i++)
        {
            var d = Math.Abs(baseline.Pixels[i] - img.Pixels[i]);
            if (d > 0) diffCount++;
            if (d > maxDiff) maxDiff = d;
        }

        maxDiff.ShouldBeLessThanOrEqualTo(2, $"{name}: {diffCount} bytes differ");
    }
}
