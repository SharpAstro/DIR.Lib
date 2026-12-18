using SharpAstro.Raster;
using Shouldly;

namespace DIR.Lib.Tests;

/// <summary>
/// A backend that only fills rectangles gets <see cref="Renderer{TSurface}"/>'s default line and ellipse outline, which
/// cut the shape with SharpAstro.Raster's <see cref="ShapeSpans"/> as <see cref="RgbaImage"/> does. So it draws the
/// pixels RgbaImage draws, on a plain, a clipped and a quarter-turned image, and there is no second copy of either walk
/// to drift from it. The test pins delegation (the same arguments and sink semantics as RgbaImage), not coverage per pixel.
/// </summary>
public class RendererDefaultsTests
{
    private const int N = 200;
    private static readonly RGBAColor32 Ink = new(200, 120, 40, 160);
    private static readonly RGBAColor32 Back = new(10, 20, 30, 255);

    public enum Mode { Plain, Clipped, Turned }

    /// <summary>Fills rectangles on an <see cref="RgbaImage"/> and does nothing else of its own.</summary>
    private sealed class RectanglesOnly(RgbaImage surface) : Renderer<RgbaImage>(surface)
    {
        public override uint Width => (uint)Surface.Width;
        public override uint Height => (uint)Surface.Height;
        public override void Resize(uint width, uint height) => throw new NotSupportedException();
        public override void DrawRectangle(in RectInt rect, RGBAColor32 strokeColor, int strokeWidth) => throw new NotSupportedException();

        public override void FillRectangle(in RectInt rect, RGBAColor32 fillColor)
            => Surface.FillRect(rect.UpperLeft.X, rect.UpperLeft.Y, rect.LowerRight.X, rect.LowerRight.Y, fillColor);

        public override void FillEllipse(in RectInt rect, RGBAColor32 fillColor) => throw new NotSupportedException();

        public override void DrawText(ReadOnlySpan<char> text, string fontFamily, float fontSize, RGBAColor32 fontColor, in RectInt layout,
            TextAlign horizAlignment = TextAlign.Center, TextAlign vertAlignment = TextAlign.Near) => throw new NotSupportedException();

        public override (float Width, float Height) MeasureText(ReadOnlySpan<char> text, string fontFamily, float fontSize)
            => throw new NotSupportedException();

        public override void Dispose() { }
    }

    private static RgbaImage Image(Mode mode)
    {
        var image = new RgbaImage(N, N);
        image.Clear(Back);
        if (mode == Mode.Clipped) image.SetClip(13, 7, 171, 188);
        if (mode == Mode.Turned) image.SetContentTransform(ContentTransform.CenteredRotation(Rotation90.Cw90, N, N));
        return image;
    }

    private static void AssertSame(Mode mode, string what, Action<Renderer<RgbaImage>> viaDefault, Action<RgbaImage> direct)
    {
        var a = Image(mode);
        using (var renderer = new RectanglesOnly(a))
        {
            viaDefault(renderer);
        }
        var b = Image(mode);
        direct(b);
        a.Pixels.AsSpan().SequenceEqual(b.Pixels).ShouldBeTrue($"{mode}, {what}: the default drew other pixels than RgbaImage");
    }

    [Theory]
    [InlineData(Mode.Plain)]
    [InlineData(Mode.Clipped)]
    [InlineData(Mode.Turned)]
    public void TheDefaultLine_IsRgbaImagesLine(Mode mode)
    {
        (float X0, float Y0, float X1, float Y1)[] lines =
        [
            (10, 10, 190, 10), (20, 5, 20, 190), (10, 10, 60, 45), (60, 45, 10, 10), (100, 100, 100, 100),
            (3, 2, 33, 195), (5, 190, 195, 3), (-20, -10, 230, 250),
        ];
        foreach (var (x0, y0, x1, y1) in lines)
            foreach (var t in new[] { 1, 2, 3 })
                AssertSame(mode, $"line ({x0}, {y0}) to ({x1}, {y1}), thickness {t}",
                    r => r.DrawLine(x0, y0, x1, y1, Ink, t),
                    img => img.DrawLine(x0, y0, x1, y1, Ink, t));
    }

    [Theory]
    [InlineData(Mode.Plain)]
    [InlineData(Mode.Clipped)]
    [InlineData(Mode.Turned)]
    public void TheDefaultEllipseOutline_IsRgbaImagesOutline(Mode mode)
    {
        (int X0, int Y0, int X1, int Y1)[] boxes =
            [(20, 20, 120, 90), (20, 20, 121, 91), (30, 30, 33, 33), (30, 30, 32, 90), (120, 90, 20, 20), (-10, -10, 40, 30)];
        foreach (var (x0, y0, x1, y1) in boxes)
            foreach (var stroke in new[] { 1f, 2f, 3f, 5f })
                AssertSame(mode, $"outline of ({x0}, {y0}, {x1}, {y1}), stroke {stroke}",
                    r => r.DrawEllipse(new RectInt(new PointInt(x1, y1), new PointInt(x0, y0)), Ink, stroke),
                    img => img.DrawEllipse(x0, y0, x1, y1, Ink, stroke));
    }
}
