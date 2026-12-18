using Shouldly;

namespace DIR.Lib.Tests;

/// <summary>
/// The software backend's content→device mapping. A GPU backend folds the transform into its
/// projection and every vertex follows; there is none here, so the mapping happens where pixels are
/// written — and the thing worth proving is that it stays <b>exact</b>. The constraint is what buys
/// that: a quarter turn takes a rect to a rect and a pixel to a pixel, so nothing is resampled and
/// the map is a permutation of the buffer.
/// </summary>
public class RgbaImageContentTransformTests
{
    private static readonly RGBAColor32 Red = new(255, 0, 0, 255);

    private static RGBAColor32 PixelAt(RgbaImage img, int x, int y)
    {
        var i = (y * img.Width + x) * 4;
        return new RGBAColor32(img.Pixels[i], img.Pixels[i + 1], img.Pixels[i + 2], img.Pixels[i + 3]);
    }

    /// <summary>A refused transform must not leave the renderer claiming one the pixels are not
    /// getting — the property and the surface have to agree or hit-testing drifts from drawing.</summary>
    [Fact]
    public void ARefusedTransform_LeavesTheRendererUnchanged()
    {
        var renderer = new RgbaImageRenderer(8, 8);

        Should.Throw<NotSupportedException>(
            () => renderer.ContentTransform = new ContentTransform(Rotation90.Half, 1.5f, 0f, 0f));

        renderer.ContentTransform.ShouldBe(ContentTransform.Identity);
    }

    /// <summary>
    /// The renderer's whole-frame turn, through the public drawing API rather than the image's: what a
    /// host actually does when it flips the frame for the player on the other side of the table.
    /// </summary>
    [Fact]
    public void Renderer_TurnsTheWholeFrame()
    {
        var renderer = new RgbaImageRenderer(10, 10);
        renderer.ContentTransform = ContentTransform.CenteredRotation(Rotation90.Half, 10, 10);

        renderer.FillRectangle(new RectInt(new PointInt(0, 0), new PointInt(3, 2)), Red);

        PixelAt(renderer.Surface, 9, 9).ShouldBe(Red);
        PixelAt(renderer.Surface, 0, 0).ShouldBe(new RGBAColor32(0, 0, 0, 0));
    }

    /// <summary>DrawImage on a turned surface: the picture turns with the frame and the clip (a device rect) still bounds it.</summary>
    [Theory]
    [InlineData(Rotation90.Half)]
    [InlineData(Rotation90.Cw90)]
    public void DrawImage_OnAContentMappedSurface_LandsWhereFillRectangleWould_AndHonoursTheClip(Rotation90 rotation)
    {
        const int n = 10;
        var picture = new RgbaImage(2, 2);
        for (var i = 0; i < picture.Pixels.Length; i += 4)
        {
            picture.Pixels[i] = 255;
            picture.Pixels[i + 3] = 255;
        }

        var rect = new RectInt(new PointInt(5, 4), new PointInt(1, 0));
        var drawn = new RgbaImageRenderer(n, n) { ContentTransform = ContentTransform.CenteredRotation(rotation, n, n) };
        drawn.DrawImage(picture, rect);
        var filled = new RgbaImageRenderer(n, n) { ContentTransform = ContentTransform.CenteredRotation(rotation, n, n) };
        filled.FillRectangle(rect, Red);
        drawn.Surface.Pixels.ShouldBe(filled.Surface.Pixels);

        // A clip over part of the picture leaves the rest untouched, and the walk is bounded by it.
        var clipped = new RgbaImageRenderer(n, n) { ContentTransform = ContentTransform.CenteredRotation(rotation, n, n) };
        // SetClip takes content coordinates and maps them itself: clip the left half of the content rect.
        clipped.Surface.SetClip(1, 0, 3, 4);
        clipped.DrawImage(picture, rect);
        // The exact expectation: a solid fill of the same rect under the same clip covers the same pixels.
        var clippedFill = new RgbaImageRenderer(n, n) { ContentTransform = ContentTransform.CenteredRotation(rotation, n, n) };
        clippedFill.Surface.SetClip(1, 0, 3, 4);
        clippedFill.FillRectangle(rect, Red);
        clipped.Surface.Pixels.ShouldBe(clippedFill.Surface.Pixels);
        clipped.Surface.Pixels.ShouldNotBe(drawn.Surface.Pixels);
        clipped.Surface.Pixels.Any(b => b != 0).ShouldBeTrue();
    }
}
