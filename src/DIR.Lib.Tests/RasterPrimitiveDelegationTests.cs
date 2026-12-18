using SharpAstro.Raster;
using Shouldly;

namespace DIR.Lib.Tests;

/// <summary>
/// RgbaImageRenderer draws its lines and ellipses through SharpAstro.Raster's RgbaImage primitives, and its
/// polyline and dash methods stay on the base class, which loops over the virtual DrawLine. Pinned here: the
/// renderer's pixels equal a bare RgbaImage drawn with the primitive, and a non-painting WireframeRenderer, whose
/// DrawLine override draws nothing, still draws no polyline or dash (an override calling Surface.DrawPolyline would).
/// </summary>
// This class shows delegation only. The proof that 13.0 draws the same pixels as 12.x is DrawLineTests, AffineEllipseTests and the render baselines.
public class RasterPrimitiveDelegationTests
{
    private const uint N = 260;
    private static readonly RGBAColor32 Ink = new(200, 120, 40, 255);
    private static readonly RGBAColor32 Back = new(10, 20, 30, 255);
    private static readonly RectInt Clip = new(new PointInt(180, 150), new PointInt(40, 30));

    public enum Mode { Plain, Clipped, Turned }

    private static readonly (float X, float Y)[] Poly = [(10, 20), (120, 30), (60, 200), (240, 220), (30, 240)];

    private static ContentTransform Turn() => ContentTransform.CenteredRotation(Rotation90.Cw90, N, N);

    private static RgbaImageRenderer Renderer(Mode mode, Func<uint, uint, RgbaImageRenderer>? make = null)
    {
        var r = make?.Invoke(N, N) ?? new RgbaImageRenderer(N, N);
        r.Surface.Clear(Back);
        if (mode == Mode.Turned) r.ContentTransform = Turn();
        if (mode == Mode.Clipped) r.PushClip(Clip);
        return r;
    }

    private static RgbaImage Direct(Mode mode)
    {
        var img = new RgbaImage((int)N, (int)N);
        img.Clear(Back);
        if (mode == Mode.Turned) img.SetContentTransform(Turn());
        if (mode == Mode.Clipped) img.SetClip(Clip.UpperLeft.X, Clip.UpperLeft.Y, Clip.LowerRight.X, Clip.LowerRight.Y);
        return img;
    }

    private static readonly (string Name, Action<Renderer<RgbaImage>> ViaRenderer, Action<RgbaImage> ViaRaster)[] Calls =
    [
        ("line-thin-h", r => r.DrawLine(5, 50, 200, 50, Ink), i => i.DrawLine(5, 50, 200, 50, Ink)),
        ("line-thick-h", r => r.DrawLine(5, 50, 200, 50, Ink, 4), i => i.DrawLine(5, 50, 200, 50, Ink, 4)),
        ("line-thin-v", r => r.DrawLine(70, 5, 70, 230, Ink), i => i.DrawLine(70, 5, 70, 230, Ink)),
        ("line-thick-v", r => r.DrawLine(70, 5, 70, 230, Ink, 3), i => i.DrawLine(70, 5, 70, 230, Ink, 3)),
        ("line-short-diag", r => r.DrawLine(20, 20, 90, 70, Ink), i => i.DrawLine(20, 20, 90, 70, Ink)),
        ("line-short-diag-thick", r => r.DrawLine(20, 20, 90, 70, Ink, 5), i => i.DrawLine(20, 20, 90, 70, Ink, 5)),
        ("line-long-diag", r => r.DrawLine(3, 4, 250, 240, Ink, 3), i => i.DrawLine(3, 4, 250, 240, Ink, 3)),
        ("line-long-diag-thin", r => r.DrawLine(250, 4, 3, 240, Ink), i => i.DrawLine(250, 4, 3, 240, Ink)),
        ("ellipse-stroke1", r => r.DrawEllipse(Box(), Ink), i => i.DrawEllipse(30, 50, 220, 170, Ink)),
        ("ellipse-stroke3", r => r.DrawEllipse(Box(), Ink, 3f), i => i.DrawEllipse(30, 50, 220, 170, Ink, 3f)),
        ("ellipse-fill", r => r.FillEllipse(Box(), Ink), i => i.FillEllipse(30, 50, 220, 170, Ink)),
        ("polyline", r => r.DrawPolyline(Poly, Ink, 2), i => i.DrawPolyline(Poly, Ink, 2)),
        ("line-dashed", r => r.DrawLineDashed(5, 30, 240, 90, Ink, 7, 4, 2), i => i.DrawLineDashed(5, 30, 240, 90, Ink, 7, 4, 2)),
        ("polyline-dashed", r => r.DrawPolylineDashed(Poly, Ink, 6, 3, 1), i => i.DrawPolylineDashed(Poly, Ink, 6, 3, 1)),
    ];

    // RectInt takes LowerRight first.
    private static RectInt Box() => new(new PointInt(220, 170), new PointInt(30, 50));

    public static TheoryData<string, Mode> Cases()
    {
        var data = new TheoryData<string, Mode>();
        foreach (var c in Calls)
            foreach (var m in Enum.GetValues<Mode>())
                data.Add(c.Name, m);
        return data;
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void RendererPixels_EqualTheRasterPrimitiveDrawnDirectly(string name, Mode mode)
    {
        var call = Calls.Single(c => c.Name == name);
        var renderer = Renderer(mode);
        call.ViaRenderer(renderer);
        var direct = Direct(mode);
        call.ViaRaster(direct);

        renderer.Surface.Pixels.SequenceEqual(direct.Pixels).ShouldBeTrue();
        // Guard against a call that draws nothing on both sides.
        var blank = Direct(mode);
        direct.Pixels.SequenceEqual(blank.Pixels).ShouldBeFalse();
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void NonPaintingWireframe_LeavesItsSurfaceUntouched(string name, Mode mode)
    {
        var call = Calls.Single(c => c.Name == name);
        var renderer = Renderer(mode, (w, h) => new WireframeRenderer(w, h, paint: false));
        var before = renderer.Surface.Pixels.ToArray();
        call.ViaRenderer(renderer);

        renderer.Surface.Pixels.SequenceEqual(before).ShouldBeTrue();
    }
}
