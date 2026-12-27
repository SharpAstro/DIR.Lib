using System.Text;
using DIR.Lib;
using SharpAstro.Fonts;
using SharpAstro.Fonts.Rendering;
using SharpAstro.VectorGraphics;
using Shouldly;

namespace DIR.Lib.Tests;

/// <summary>
/// The faces <see cref="SceneFonts"/> and <see cref="FontFallbackResolver"/> hold are the process's shared ones
/// (<see cref="OpenTypeFont.LoadSharedById(string)"/>), so a font file is mapped and opened once, whoever looks a
/// character up in it or draws it. Each test works on its own copy of a fixture, so no other test has its face open.
/// </summary>
public sealed class SharedFontFaceTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("dir-shared-faces-").FullName;

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // The faces stay mapped while the process runs, and not every file system can delete a mapped file.
            // A temp folder left behind is not worth failing a test for.
        }
    }

    private static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fonts", name);

    private string Copy(string fixture, string? name = null)
    {
        var path = Path.Combine(_dir, name ?? fixture);
        File.Copy(Fixture(fixture), path);
        return path;
    }

    private static void DrawEmoji(RgbaImageRenderer renderer, FontFallbackResolver resolver)
    {
        var rocket = new Rune(0x1F680);
        var face = resolver.TryResolveFont(rocket).ShouldNotBeNull();
        renderer.DrawText(rocket.ToString(), face, 48f, new RGBAColor32(255, 255, 255, 255),
            new RectInt(new PointInt(96, 96), new PointInt(0, 0)));
    }

    [Fact]
    public void SceneFontsAndTheRasterizer_ShareOneFace()
    {
        var path = Copy("DejaVuSans.ttf");

        var glyphs = SceneFonts.From(path)("A", new VectorFont([], 12f, 400, FontSlant.Normal, 100));
        var shared = OpenTypeFont.LoadShared(path);

        glyphs[0].Font.ShouldBeSameAs(shared);
        using var rasterizer = new ManagedFontRasterizer();
        rasterizer.TryGetOpenTypeFont(path, out var drawn).ShouldBeTrue();
        drawn.ShouldBeSameAs(shared);
    }

    [Fact]
    public void LookingUpAndDrawing_ALargeFace_AllocatesAFractionOfItsFile()
    {
        var primary = Fixture("DejaVuSans.ttf");
        var emoji = Copy("NotoColorEmoji.ttf");
        using var renderer = new RgbaImageRenderer(96, 96);

        // Warm up the same code on another face, so one-time statics are not counted.
        DrawEmoji(renderer, new FontFallbackResolver(primary, [Copy("Noto-COLRv1.ttf")]));

        var resolver = new FontFallbackResolver(primary, [emoji]);
        // The warm-up drew on this surface too, so it is cleared: what is there afterwards is the measured draw's.
        Array.Clear(renderer.Surface.Pixels);
        var before = GC.GetAllocatedBytesForCurrentThread();
        DrawEmoji(renderer, resolver);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        // A draw that drew nothing would allocate little too.
        renderer.Surface.Pixels.ShouldContain(b => b != 0);

        // Measured: about 180 KB with the shared face, and 11.8 MB with OpenTypeFont.LoadFromFile put back (the file is
        // 10.7 MB, and reading it into memory costs all of it).
        allocated.ShouldBeLessThan(new FileInfo(emoji).Length / 4);
        GC.KeepAlive(resolver);
    }

    [Fact]
    public void AResolver_AnswersFromAFaceWhoseFileWasDeleted()
    {
        var fallback = Copy("NotoColorEmoji.ttf");
        var resolver = new FontFallbackResolver(Fixture("DejaVuSans.ttf"), [fallback]);
        resolver.TryResolveFont(new Rune(0x1F680)).ShouldBe(fallback);

        File.Delete(fallback);

        resolver.TryResolveFont(new Rune(0x1F355)).ShouldBe(fallback);
    }
}
