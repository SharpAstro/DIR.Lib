using DIR.Lib.Html;
using Shouldly;

namespace DIR.Lib.Tests;

/// <summary>Holds <c>html-for-ui.md</c> to the translator's element, attribute and property tables, both ways, and to
/// the copy of it <see cref="HtmlGuide"/> ships.</summary>
[Trait("Category", "Invariant")]
public sealed class HtmlForUiDocTests
{
    private static string[] DocLines()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var f = Path.Combine(dir.FullName, "src", "DIR.Lib", "Prototype", "html-for-ui.md");
            if (File.Exists(f)) return File.ReadAllLines(f);
            dir = dir.Parent;
        }

        throw new FileNotFoundException("html-for-ui.md not found above " + AppContext.BaseDirectory);
    }

    private static List<string[]> Rows(string section)
    {
        var lines = DocLines();
        var start = Array.IndexOf(lines, "## " + section) + 1;
        start.ShouldBeGreaterThan(0, $"the page has a '{section}' section");
        var end = Array.FindIndex(lines, start, l => l.StartsWith("## ", StringComparison.Ordinal));
        if (end < 0) end = lines.Length;
        return lines[start..end].Where(l => l.StartsWith("| `", StringComparison.Ordinal))
            .Select(l => l.Trim('|').Split('|').Select(c => c.Trim()).ToArray()).ToList();
    }

    private static string[] Ticked(string cell)
    {
        var names = new List<string>();
        var i = 0;
        while ((i = cell.IndexOf('`', i)) >= 0)
        {
            var end = cell.IndexOf('`', i + 1);
            if (end < 0) break;
            names.Add(cell[(i + 1)..end]);
            i = end + 1;
        }

        return [.. names];
    }

    [Fact]
    public void TheDocListsExactlyTheElementsTheTranslatorAccepts()
    {
        var listed = Rows("Elements").Select(r => Ticked(r[0]).Single()).Order().ToArray();
        listed.ShouldBe(HtmlPrototype.Elements.Keys.Order().ToArray());
    }

    [Fact]
    public void EachElementsAttributesMatchTheDocBothWays()
    {
        foreach (var row in Rows("Elements"))
        {
            var name = Ticked(row[0]).Single();
            Ticked(row[1]).Order().ToArray().ShouldBe(HtmlPrototype.Elements[name].Order().ToArray(), $"attributes of <{name}>");
        }
    }

    [Fact]
    public void TheDocListsExactlyTheGlobalAttributesTheTranslatorAccepts()
    {
        var listed = Rows("Global attributes").Select(r => Ticked(r[0]).Single()).Order().ToArray();
        listed.ShouldBe(HtmlPrototype.GlobalAttributes.Order().ToArray());
    }

    [Fact]
    public void TheDocNamesTheHundredPercentRule()
    {
        var text = string.Join('\n', DocLines());
        text.ShouldContain("`100%`");
    }

    [Fact]
    public void TheFurnitureElementsAreNamed()
    {
        var text = string.Join('\n', DocLines());
        foreach (var f in HtmlPrototype.Furniture) text.ShouldContain($"`{f}`");
    }

    [Fact]
    public void TheDocListsExactlyThePropertiesTheCascadeKnows()
    {
        var listed = Rows("Properties").Select(r => Ticked(r[0]).Single()).Order().ToArray();
        listed.ShouldBe(CssProperties.Names.Order().ToArray());
    }

    [Fact]
    public void TheDocMarksTheInheritedPropertiesAndOnlyThose()
    {
        foreach (var row in Rows("Properties"))
        {
            var name = Ticked(row[0]).Single();
            row[1].Contains("inherited", StringComparison.Ordinal).ShouldBe(CssProperties.IsInherited(name), name);
        }
    }

    [Fact]
    public void TheDocNamesEveryColourRole()
    {
        var text = string.Join('\n', DocLines());
        text.ShouldContain("var(--Role)");
        HtmlPrototype.ColorRoles.Length.ShouldBe(17);
    }

    [Fact]
    public void TheDiagnosticsTableMatchesTheGeneratorsDescriptorsBothWays()
    {
        var listed = Rows("At build time").ToDictionary(r => Ticked(r[0]).Single(), r => r[1]);
        var all = DIR.Lib.SourceGenerators.HtmlUiDiagnostics.All;
        listed.Keys.Order().ToArray().ShouldBe(all.Select(d => d.Id).Order().ToArray());
        foreach (var d in all)
        {
            listed[d.Id].ShouldNotBeNullOrWhiteSpace($"{d.Id} has a meaning in the table");
            d.DefaultSeverity.ShouldBe(Microsoft.CodeAnalysis.DiagnosticSeverity.Error);
        }
    }

    [Fact]
    public void TheShippedGuideIsThePage()
        => HtmlGuide.Text.ShouldBe(string.Join('\n', DocLines()) + "\n");

    [Fact]
    public void TheBrowserDifferencesAreThatSectionsList()
    {
        var list = HtmlGuide.BrowserDifferences;
        list.ShouldStartWith("- A container is a `vstack`.");
        list.ShouldNotContain("## ");
        list.Split('\n').ShouldAllBe(l => l.StartsWith("- ", StringComparison.Ordinal) || l.StartsWith("  ", StringComparison.Ordinal));
        HtmlGuide.Section("No such heading").ShouldBeNull();
    }
}
