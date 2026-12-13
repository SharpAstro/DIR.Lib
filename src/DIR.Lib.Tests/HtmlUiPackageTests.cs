using System.IO.Compression;
using System.Reflection;
using System.Reflection.PortableExecutable;
using System.Reflection.Metadata;
using Shouldly;

namespace DIR.Lib.Tests;

/// <summary>Opens the DIR.Lib nupkg the Release build packed and checks what the HTML generator (#370) needs in it.</summary>
public class HtmlUiPackageTests
{
    private static string PackageDir() =>
        typeof(HtmlUiPackageTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .First(a => a.Key == "DirLibPackageDir").Value!;

    private static ZipArchive OpenNupkg()
    {
        var dir = PackageDir();
        Directory.Exists(dir).ShouldBeTrue($"no package folder at {dir}: build src/DIR.Lib with -c Release (it packs on build) before this test");
        var nupkg = Directory.GetFiles(dir, "SharpAstro.DIR.*.nupkg")
            .Where(f => !Path.GetFileName(f).StartsWith("SharpAstro.DIR.Debug.", StringComparison.Ordinal)
                        && !Path.GetFileName(f).StartsWith("SharpAstro.DIR.Shaping.", StringComparison.Ordinal)
                        && !Path.GetFileName(f).StartsWith("SharpAstro.DIR.Html.", StringComparison.Ordinal))
            .OrderByDescending(File.GetLastWriteTimeUtc)
            .FirstOrDefault();
        nupkg.ShouldNotBeNull($"no SharpAstro.DIR nupkg in {dir}: a missing package proves nothing, so this fails rather than passing");
        return ZipFile.OpenRead(nupkg);
    }

    [Fact]
    public void Nupkg_CarriesTheGeneratorAndTheNetStandardTranslatorInAnalyzers()
    {
        using var zip = OpenNupkg();
        zip.GetEntry("analyzers/dotnet/cs/DIR.Lib.SourceGenerators.dll").ShouldNotBeNull();
        var html = zip.GetEntry("analyzers/dotnet/cs/DIR.Lib.Html.dll");
        html.ShouldNotBeNull();

        // The compiler loads it, so it must be the netstandard2.0 build: it references netstandard, not System.Runtime.
        using var ms = new MemoryStream();
        using (var s = html.Open()) s.CopyTo(ms);
        ms.Position = 0;
        using var pe = new PEReader(ms);
        var md = pe.GetMetadataReader();
        var refs = md.AssemblyReferences.Select(r => md.GetString(md.GetAssemblyReference(r).Name)).ToList();
        refs.ShouldContain("netstandard");
        refs.ShouldNotContain("System.Runtime");
    }

    [Fact]
    public void BuildTransitiveTargets_DeclareTheAdditionalFilesMetadataTheGeneratorReads()
    {
        using var zip = OpenNupkg();
        var entry = zip.GetEntry("buildTransitive/SharpAstro.DIR.targets");
        entry.ShouldNotBeNull();
        using var reader = new StreamReader(entry.Open());
        var text = reader.ReadToEnd();

        text.ShouldContain("<CompilerVisibleItemMetadata Include=\"AdditionalFiles\" MetadataName=\"Namespace\" />");
        text.ShouldContain("<CompilerVisibleItemMetadata Include=\"AdditionalFiles\" MetadataName=\"ClassName\" />");
    }
}
