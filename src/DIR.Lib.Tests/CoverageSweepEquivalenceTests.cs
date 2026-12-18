using DIR.Lib;
using Xunit;

namespace DIR.Lib.Tests;

/// <summary>
/// The sweep and the mask do only the work a fill's own pixels need: a row clears and hands over just
/// the columns its spans wrote, the mask composites just the rectangle it was given, a row is blended
/// with its clip and mapping settled once, and the crossings and edges are sorted without a delegate.
/// None of that may move a pixel. <see cref="Reference"/> is the sweep and the flush as they were, and
/// every case here is held to it byte for byte.
/// </summary>
public class CoverageSweepEquivalenceTests
{
    private const int Size = 96;

    public static TheoryData<int> Seeds => new() { 1, 2, 3, 4, 5, 6, 7, 8 };

    [Theory]
    [MemberData(nameof(Seeds))]
    public void RandomFillsComeOutAsTheyDidBefore(int seed) => AssertSame(seed, image => { });

    [Theory]
    [MemberData(nameof(Seeds))]
    public void RandomFillsUnderAClipComeOutAsTheyDidBefore(int seed) =>
        AssertSame(seed, image => image.SetClip(13, 7, 71, 88));

    [Theory]
    [MemberData(nameof(Seeds))]
    public void RandomFillsOnAQuarterTurnedImageComeOutAsTheyDidBefore(int seed) =>
        AssertSame(seed, image => image.SetContentTransform(new ContentTransform(Rotation90.Cw90, 1f, Size - 1, 0)));

    [Fact]
    public void ATransparentFlushStillClearsWhatWasGathered()
    {
        // It used to return before clearing, so the next operation composited the transparent one's
        // coverage in its own colour.
        var mask = new CoverageMask(Size, Size);
        var image = Blank(_ => { });
        var rasterizer = new PolygonRasterizer();

        rasterizer.FillInto(mask, [10, 10, 40, 10, 40, 40, 10, 40], default, evenOdd: false);
        mask.FlushTo(image, new RGBAColor32(0, 0, 0, 0));
        Assert.True(mask.IsEmpty);

        rasterizer.FillInto(mask, [60, 60, 90, 60, 90, 90, 60, 90], default, evenOdd: false);
        mask.FlushTo(image, new RGBAColor32(0, 0, 0, 255));

        Assert.Equal(255, image.Pixels[(20 * Size + 20) * 4]);
        Assert.Equal(0, image.Pixels[(70 * Size + 70) * 4]);
    }

    [Fact]
    public void ARowHandedOverFromAColumnLandsThere()
    {
        var mask = new CoverageMask(Size, Size);
        mask.MaxRow(5, 40, [0f, 0.5f, 1f]);
        mask.MaxRow(6, -2, [1f, 1f, 0.25f, 0f]);   // starts off the left edge: its first two are dropped

        Assert.Equal([0f, 0.5f, 1f], mask.Row(5)[40..43].ToArray());
        Assert.Equal(0f, mask.Row(5)[39]);
        Assert.Equal([0.25f, 0f], mask.Row(6)[..2].ToArray());
    }

    private static void AssertSame(int seed, Action<RgbaImage> setUp)
    {
        var random = new Random(seed);
        var actual = Blank(setUp);
        var expected = Blank(setUp);
        var mask = new CoverageMask(Size, Size);
        var rasterizer = new PolygonRasterizer();
        var reference = new Reference(Size, Size);

        for (var shape = 0; shape < 40; shape++)
        {
            var (points, starts) = RandomShape(random);
            var evenOdd = random.Next(2) == 0;
            var color = new RGBAColor32((byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256),
                (byte)(random.Next(3) == 0 ? 255 : random.Next(256)));

            rasterizer.FillInto(mask, points, starts, evenOdd);
            mask.FlushTo(actual, color);

            reference.Fill(points, starts, evenOdd);
            reference.FlushTo(expected, color);
        }

        Assert.Equal(expected.Pixels, actual.Pixels);
    }

    // One or two contours of 3 to 9 points anywhere over the surface and a little past it, with some
    // points shared and some sides along a scanline, as page geometry has them.
    private static (float[] Points, int[] Starts) RandomShape(Random random)
    {
        var contours = random.Next(1, 3);
        var points = new List<float>();
        var starts = new List<int>();
        for (var c = 0; c < contours; c++)
        {
            starts.Add(points.Count / 2);
            var n = random.Next(3, 10);
            float cx = random.Next(-10, Size + 10), cy = random.Next(-10, Size + 10);
            var reach = random.Next(1, 60);
            float lastY = cy;
            for (var i = 0; i < n; i++)
            {
                var x = cx + (float)(random.NextDouble() * 2 - 1) * reach;
                var y = random.Next(4) == 0 ? lastY : cy + (float)(random.NextDouble() * 2 - 1) * reach;
                points.Add(x);
                points.Add(y);
                lastY = y;
            }
        }
        return ([.. points], contours > 1 ? [.. starts] : []);
    }

    private static RgbaImage Blank(Action<RgbaImage> setUp)
    {
        var image = new RgbaImage(Size, Size);
        image.Clear(new RGBAColor32(255, 255, 255, 255));
        setUp(image);
        return image;
    }

    /// <summary>
    /// The sweep and the flush as they were: every row cleared and handed over across the whole width,
    /// sorts through a comparison delegate, every pixel of every dirty row blended through
    /// <see cref="RgbaImage.BlendPixelAt"/>. Kept here, not in the library, as the oracle. One thing is
    /// as it is now and not as it was: a transparent flush clears what was gathered, which the old flush
    /// forgot (<see cref="ATransparentFlushStillClearsWhatWasGathered"/>).
    /// </summary>
    private sealed class Reference(int width, int height)
    {
        private readonly float[] _mask = new float[width * height];
        private int _top = int.MaxValue, _bottom = int.MinValue;

        private readonly record struct Edge(float YMin, float YMax, float XAtYMin, float DxDy, int Dir);

        public void Fill(float[] points, int[] starts, bool evenOdd)
        {
            var edges = new List<Edge>();
            var n = points.Length / 2;
            if (starts.Length > 1)
            {
                for (var c = 0; c < starts.Length; c++)
                    AddContour(edges, points, starts[c], c + 1 < starts.Length ? starts[c + 1] : n);
            }
            else
            {
                AddContour(edges, points, 0, n);
            }
            if (edges.Count == 0) return;
            edges.Sort((p, q) => p.YMin.CompareTo(q.YMin));

            float minY = float.MaxValue, maxY = float.MinValue;
            foreach (var e in edges)
            {
                minY = MathF.Min(minY, e.YMin);
                maxY = MathF.Max(maxY, e.YMax);
            }
            var yStart = Math.Max(0, (int)MathF.Floor(minY));
            var yEnd = Math.Min(height - 1, (int)MathF.Ceiling(maxY));

            var coverage = new float[width];
            var active = new List<int>();
            var crossings = new List<(float X, int Dir)>();
            var next = 0;
            for (var py = yStart; py <= yEnd; py++)
            {
                Array.Clear(coverage);
                while (next < edges.Count && edges[next].YMin < py + 1f) active.Add(next++);
                active.RemoveAll(i => edges[i].YMax <= py);
                if (active.Count == 0) continue;

                for (var s = 0; s < 4; s++)
                {
                    var sy = py + (s + 0.5f) / 4;
                    crossings.Clear();
                    foreach (var i in active)
                    {
                        var e = edges[i];
                        if (sy < e.YMin || sy >= e.YMax) continue;
                        crossings.Add((e.XAtYMin + (sy - e.YMin) * e.DxDy, e.Dir));
                    }
                    if (crossings.Count < 2) continue;
                    crossings.Sort((p, q) => p.X.CompareTo(q.X));

                    var winding = 0;
                    for (var c = 0; c < crossings.Count - 1; c++)
                    {
                        winding += crossings[c].Dir;
                        if (evenOdd ? ((c + 1) & 1) == 1 : winding != 0)
                            AddSpan(coverage, crossings[c].X, crossings[c + 1].X, 1f / 4);
                    }
                }

                var touched = false;
                for (var x = 0; x < width; x++)
                {
                    var v = coverage[x];
                    if (v <= 0f) continue;
                    ref var m = ref _mask[py * width + x];
                    if (v > m) m = v;
                    touched = true;
                }
                if (!touched) continue;
                _top = Math.Min(_top, py);
                _bottom = Math.Max(_bottom, py);
            }
        }

        public void FlushTo(RgbaImage image, RGBAColor32 color)
        {
            if (_top > _bottom) return;
            for (var y = _top; y <= _bottom; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    var c = _mask[y * width + x];
                    if (c <= 0f || color.Alpha == 0) continue;
                    if (c > 1f) c = 1f;
                    var a = (byte)Math.Clamp(MathF.Round(color.Alpha * c), 0, 255);
                    if (a == 0) continue;
                    image.BlendPixelAt(x, y, new RGBAColor32(color.Red, color.Green, color.Blue, a));
                }
            }
            Array.Clear(_mask);
            (_top, _bottom) = (int.MaxValue, int.MinValue);
        }

        private static void AddContour(List<Edge> edges, float[] points, int from, int to)
        {
            var count = to - from;
            if (count < 3) return;
            for (var i = 0; i < count; i++)
            {
                var a = from + i;
                var b = from + (i + 1) % count;
                float x0 = points[a * 2], y0 = points[a * 2 + 1], x1 = points[b * 2], y1 = points[b * 2 + 1];
                if (y0 == y1) continue;
                edges.Add(y0 < y1
                    ? new Edge(y0, y1, x0, (x1 - x0) / (y1 - y0), +1)
                    : new Edge(y1, y0, x1, (x0 - x1) / (y0 - y1), -1));
            }
        }

        private static void AddSpan(float[] coverage, float xa, float xb, float weight)
        {
            if (xb <= xa) return;
            var w = coverage.Length;
            if (xa < 0f) xa = 0f;
            if (xb > w) xb = w;
            if (xb <= xa) return;
            var ia = (int)MathF.Floor(xa);
            var ib = (int)MathF.Floor(xb);
            if (ia == ib)
            {
                if (ia < w) coverage[ia] += (xb - xa) * weight;
                return;
            }
            coverage[ia] += (ia + 1 - xa) * weight;
            for (var i = ia + 1; i < ib && i < w; i++) coverage[i] += weight;
            if (ib < w) coverage[ib] += (xb - ib) * weight;
        }
    }
}
