using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Shouldly;
using Xunit;

namespace DIR.Lib.Tests;

/// <summary>
/// The consumer checks under tools/ restore the repo's own packed version from a local folder (#414). NuGet merges
/// <c>packageSourceMapping</c> from every config in effect, so a user-level mapping of <c>*</c> to nuget.org sends the
/// stamped ids to nuget.org unless the tool's own config clears and restates the mapping.
/// </summary>
[Trait("Category", "Invariant")]
public class ToolNuGetConfigTests
{
    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "DIR.Lib.sln"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("DIR.Lib.sln not found above " + AppContext.BaseDirectory);
    }

    private static bool IsUrl(string value) =>
        value.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || value.StartsWith("https://", StringComparison.OrdinalIgnoreCase);

    private static List<string> LocalConfigs() =>
        [.. Directory.GetFiles(Path.Combine(RepoRoot(), "tools"), "*", SearchOption.AllDirectories)
            .Where(f => string.Equals(Path.GetFileName(f), "nuget.config", StringComparison.OrdinalIgnoreCase))
            .Where(f => XDocument.Load(f).Root?.Element("packageSources")?.Elements("add")
                .Any(a => !IsUrl((string?)a.Attribute("value") ?? "")) == true)];

    [Fact]
    public void A_tool_config_with_a_local_source_maps_every_id_explicitly()
    {
        var configs = LocalConfigs();
        configs.ShouldNotBeEmpty("no tools/*/nuget.config with a local source found, so this guard checked nothing");

        foreach (var file in configs)
        {
            var name = Path.GetRelativePath(RepoRoot(), file);
            var root = XDocument.Load(file).Root!;
            var added = root.Element("packageSources")!.Elements("add")
                .ToDictionary(a => (string)a.Attribute("key")!, a => (string?)a.Attribute("value") ?? "");
            var mapping = root.Element("packageSourceMapping");
            var why = " (#414: NuGet merges packageSourceMapping from every config in effect, so a user-level mapping of * sends the stamped ids to nuget.org)";

            mapping.ShouldNotBeNull(name + " has a local source but no packageSourceMapping" + why);
            mapping.Elements().First().Name.LocalName.ShouldBe("clear", name + ": packageSourceMapping must start with <clear />" + why);

            var sources = mapping.Elements("packageSource").ToList();
            foreach (var s in sources)
                added.ShouldContainKey((string)s.Attribute("key")!, name + ": a mapping to a source the file does not add matches nothing");

            foreach (var (key, value) in added.Where(kv => !IsUrl(kv.Value)))
            {
                var patterns = sources.Where(s => (string?)s.Attribute("key") == key)
                    .SelectMany(s => s.Elements("package")).Select(p => (string)p.Attribute("pattern")!).ToList();
                patterns.ShouldNotBeEmpty(name + ": local source " + key + " maps no id" + why);
                patterns.ShouldAllBe(p => !p.Contains('*'), name + ": local source " + key + " must map exact ids, not a wildcard");
            }

            var star = sources.Where(s => s.Elements("package").Any(p => (string?)p.Attribute("pattern") == "*"))
                .Select(s => (string)s.Attribute("key")!).ToList();
            star.ShouldBe(["nuget.org"], name + ": * must map to nuget.org alone");
        }
    }

    [Fact]
    public void The_stamped_references_are_exact()
    {
        var projects = Directory.GetFiles(Path.Combine(RepoRoot(), "tools"), "*.csproj", SearchOption.AllDirectories);
        var stamped = 0;
        foreach (var file in projects)
        {
            foreach (var r in XDocument.Load(file).Descendants("PackageReference"))
            {
                var version = (string?)r.Attribute("Version") ?? "";
                if (!version.Contains("$(DirLib")) continue;
                stamped++;
                var name = Path.GetRelativePath(RepoRoot(), file);
                (version.StartsWith('[') && version.EndsWith(']')).ShouldBeTrue(
                    name + ": " + (string?)r.Attribute("Include") + " Version=\"" + version + "\" must be exact ([$(DirLib...)]); with >= and no local hit NuGet quietly resolves a published build (#414)");
            }
        }
        stamped.ShouldBeGreaterThan(0, "no stamped PackageReference found, so this guard checked nothing");
    }
}
