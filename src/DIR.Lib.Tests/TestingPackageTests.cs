using System.IO.Compression;
using System.Reflection;
using System.Xml.Linq;
using Shouldly;

namespace DIR.Lib.Tests;

/// <summary>Opens the DIR.Lib.Testing nupkg the Release build packed and checks what a consumer's test suite gets (#395).</summary>
[Trait("Category", "Invariant")]
public class TestingPackageTests
{
    private static ZipArchive OpenNupkg()
    {
        var dir = typeof(TestingPackageTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .First(a => a.Key == "DirLibTestingPackageDir").Value!;
        Directory.Exists(dir).ShouldBeTrue($"no package folder at {dir}: build src/DIR.Lib.Testing with -c Release (it packs on build) before this test");
        var nupkg = Directory.GetFiles(dir, "SharpAstro.DIR.Testing.*.nupkg")
            .Where(f => !f.EndsWith(".symbols.nupkg", StringComparison.Ordinal))
            .OrderByDescending(File.GetLastWriteTimeUtc)
            .FirstOrDefault();
        nupkg.ShouldNotBeNull($"no SharpAstro.DIR.Testing nupkg in {dir}: a missing package proves nothing, so this fails rather than passing");
        return ZipFile.OpenRead(nupkg);
    }

    [Fact]
    public void Nupkg_CarriesTheDllAndItsXmlDocs()
    {
        using var zip = OpenNupkg();
        zip.GetEntry("lib/net10.0/DIR.Lib.Testing.dll").ShouldNotBeNull();
        zip.GetEntry("lib/net10.0/DIR.Lib.Testing.xml").ShouldNotBeNull();
    }

    [Fact]
    public void Nuspec_DeclaresNoDependency()
    {
        using var zip = OpenNupkg();
        var entry = zip.Entries.First(e => e.FullName.EndsWith(".nuspec", StringComparison.Ordinal));
        using var stream = entry.Open();
        var doc = XDocument.Load(stream);
        // The scan must not drag xunit, Shouldly or DIR.Lib into a consumer.
        doc.Descendants().Where(e => e.Name.LocalName == "dependency")
            .Select(e => (string?)e.Attribute("id")).ToList().ShouldBeEmpty();
    }
}
