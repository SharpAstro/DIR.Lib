using System;
using System.Collections.Generic;
using System.Text;

namespace DIR.Lib;

/// <summary>
/// Software renderer that draws onto an <see cref="RgbaImage"/> pixel buffer.
/// Uses <see cref="ManagedFontRasterizer"/> (pure-managed, AOT-compatible)
/// for text rendering. Renderer-agnostic — usable in GUI (chart caching),
/// TUI (Sixel), and tests.
/// </summary>
public class RgbaImageRenderer : Renderer<RgbaImage>
{
    private readonly ManagedFontRasterizer _rasterizer;

    // Whether Dispose disposes _rasterizer: true for the renderer's own, false for one it was lent.
    private readonly bool _ownsRasterizer;

    // Glyph cache: (fontPath, fontSize, rune) → GlyphBitmap
    /// <summary>The default for <see cref="GlyphCacheMaxEntries"/>.</summary>
    public const int DefaultGlyphCacheMaxEntries = 1 << 16;

    /// <summary>The default for <see cref="GlyphCacheMaxBytes"/>: 256 MiB.</summary>
    public const long DefaultGlyphCacheMaxBytes = 256L << 20;

    private int _glyphCacheMaxEntries = DefaultGlyphCacheMaxEntries;
    private long _glyphCacheMaxBytes = DefaultGlyphCacheMaxBytes;
    private BoundedCache<(string Font, float Size, Rune Rune), GlyphBitmap> _glyphCache =
        NewGlyphCache(DefaultGlyphCacheMaxEntries, DefaultGlyphCacheMaxBytes);

    private static BoundedCache<(string Font, float Size, Rune Rune), GlyphBitmap> NewGlyphCache(int maxEntries, long maxBytes) =>
        new(maxEntries, maxBytes, bitmap => bitmap.Rgba?.Length ?? 0);

    /// <summary>
    /// The most glyphs this renderer's cache keeps (one per font, rounded size and rune); the oldest
    /// generation is dropped past it and a dropped glyph is rasterized again, to the same pixels. Default
    /// <see cref="DefaultGlyphCacheMaxEntries"/>, which a document page does not reach. Setting it empties
    /// the cache; at least 2.
    /// </summary>
    public int GlyphCacheMaxEntries
    {
        get => _glyphCacheMaxEntries;
        set
        {
            _glyphCache = NewGlyphCache(value, _glyphCacheMaxBytes);
            _glyphCacheMaxEntries = value;
        }
    }

    /// <summary>
    /// The most bytes this renderer's glyph cache keeps, each entry counted as its bitmap plus a fixed
    /// per-entry overhead. Default <see cref="DefaultGlyphCacheMaxBytes"/>. Setting it empties the cache.
    /// A tiny app can set a few MiB. Must be at least 192 (twice the 96-byte per-entry overhead), as
    /// <see cref="GlyphCacheMaxEntries"/> must be at least 2; a lower value throws
    /// <see cref="ArgumentOutOfRangeException"/>. A glyph whose bitmap plus the 96-byte per-entry
    /// overhead is larger than half the limit (a generation's share) is not kept at all.
    /// </summary>
    public long GlyphCacheMaxBytes
    {
        get => _glyphCacheMaxBytes;
        set
        {
            _glyphCache = NewGlyphCache(_glyphCacheMaxEntries, value);
            _glyphCacheMaxBytes = value;
        }
    }

    // Reused per-line shaping buffer (cleared + refilled by ITextShaper.Shape each call) so
    // DrawText/MeasureText allocate nothing per call after warmup.
    private readonly List<ShapedGlyph> _shaped = new();

    public RgbaImageRenderer(uint width, uint height)
        : this(width, height, new ManagedFontRasterizer(), ownsRasterizer: true) { }

    /// <summary>
    /// A renderer that draws its text with <paramref name="rasterizer"/>, which it does not own: disposing
    /// the renderer leaves the rasterizer's fonts and caches alone. <see cref="MathLayout.BoxRasterizer"/>
    /// lends every render <see cref="MathLayout.BoxStyle.SharedRasterizer"/>, so a render neither re-reads
    /// and re-parses its fonts nor rasterizes again the glyphs an earlier render drew.
    /// </summary>
    internal RgbaImageRenderer(uint width, uint height, ManagedFontRasterizer rasterizer)
        : this(width, height, rasterizer, ownsRasterizer: false) { }

    private RgbaImageRenderer(uint width, uint height, ManagedFontRasterizer rasterizer, bool ownsRasterizer)
        : base(new RgbaImage((int)width, (int)height))
    {
        _rasterizer = rasterizer;
        _ownsRasterizer = ownsRasterizer;
    }

    public override uint Width => (uint)Surface.Width;
    public override uint Height => (uint)Surface.Height;

    public override void Resize(uint width, uint height) => Surface.Resize((int)width, (int)height);

    /// <summary>
    /// The content→device transform, applied by mapping the writes themselves — a software backend has
    /// no projection to fold it into. Rotation and translation only: a post-layout scale would have to
    /// resample, and a reflowing transform belongs in the measure context instead (see
    /// <see cref="RgbaImage.SetContentTransform"/>, which refuses one rather than quietly blurring).
    /// <para>With this the terminal and image front-ends can make the same across-the-table turn the
    /// GPU backends already do, text included — a glyph's pixels are mapped one at a time, so the
    /// glyph itself turns rather than its box being moved.</para>
    /// </summary>
    public override ContentTransform ContentTransform
    {
        get => base.ContentTransform;
        set
        {
            // Surface first: it validates, so a refused transform leaves the property unchanged too
            // rather than recording a rotation the pixels are not getting.
            Surface.SetContentTransform(value);
            base.ContentTransform = value;
        }
    }

    /// <summary>
    /// Software scissor. The base declares clipping optional -- a backend may ignore it, since on a
    /// GPU it is an optimization -- but a renderer that ignores it is no use for testing a widget that
    /// relies on it: content the real surface trims would spill across the picture, and the test would
    /// disagree with the app about what was drawn. Every write goes through the image's own bounds
    /// check, so honouring this costs a different pair of constants and nothing else.
    /// </summary>
    protected override void ApplyClip(in RectInt rect)
        => Surface.SetClip(rect.UpperLeft.X, rect.UpperLeft.Y, rect.LowerRight.X, rect.LowerRight.Y);

    protected override void ClearClip() => Surface.ResetClip();

    /// <summary>
    /// Draws <paramref name="image"/> stretched (nearest sample) over <paramref name="dest"/>, alpha-blended and
    /// clipped. Through <see cref="RgbaImage.BlendPixelAt"/>, so the clip and a content transform both apply.
    /// </summary>
    public override void DrawImage(RgbaImage image, in RectInt dest)
    {
        ArgumentNullException.ThrowIfNull(image);
        var x0 = dest.UpperLeft.X;
        var y0 = dest.UpperLeft.Y;
        var dw = dest.LowerRight.X - x0;
        var dh = dest.LowerRight.Y - y0;
        if (dw <= 0 || dh <= 0 || image.Width <= 0 || image.Height <= 0) return;
        // The clip is a device rect; on a content-mapped surface it is taken back to content coordinates, so only
        // the rows and columns that land inside it are walked and a destination far larger than the surface costs
        // what it covers.
        var (dcx0, dcy0, dcx1, dcy1) = Surface.ClipBounds;
        var (cx0, cy0, cx1, cy1) = Surface.UnmapRect(dcx0, dcy0, dcx1, dcy1);
        var src = image.Pixels;
        var yStart = Math.Clamp(cy0 - y0, 0, dh);
        var yEnd = Math.Clamp(cy1 - y0, 0, dh);
        var xStart = Math.Clamp(cx0 - x0, 0, dw);
        var xEnd = Math.Clamp(cx1 - x0, 0, dw);
        for (var y = yStart; y < yEnd; y++)
        {
            var dy = y0 + y;
            var sy = (int)((long)y * image.Height / dh);
            for (var x = xStart; x < xEnd; x++)
            {
                var dx = x0 + x;
                var i = (sy * image.Width + (int)((long)x * image.Width / dw)) * 4;
                var a = src[i + 3];
                if (a == 0) continue;
                Surface.BlendPixelAt(dx, dy, new RGBAColor32(src[i], src[i + 1], src[i + 2], a));
            }
        }
    }

    public override void FillRectangle(in RectInt rect, RGBAColor32 fillColor)
        => Surface.FillRect(rect.UpperLeft.X, rect.UpperLeft.Y, rect.LowerRight.X, rect.LowerRight.Y, fillColor);

    public override void FillRectangles(ReadOnlySpan<(RectInt Rect, RGBAColor32 Color)> rectangles)
    {
        foreach (var (rect, color) in rectangles)
            Surface.FillRect(rect.UpperLeft.X, rect.UpperLeft.Y, rect.LowerRight.X, rect.LowerRight.Y, color);
    }

    public override void DrawRectangle(in RectInt rect, RGBAColor32 strokeColor, int strokeWidth)
    {
        var x0 = rect.UpperLeft.X;
        var y0 = rect.UpperLeft.Y;
        var x1 = rect.LowerRight.X;
        var y1 = rect.LowerRight.Y;
        var sw = strokeWidth;

        Surface.FillRect(x0, y0, x1, y0 + sw, strokeColor);       // Top
        Surface.FillRect(x0, y1 - sw, x1, y1, strokeColor);       // Bottom
        Surface.FillRect(x0, y0 + sw, x0 + sw, y1 - sw, strokeColor); // Left
        Surface.FillRect(x1 - sw, y0 + sw, x1, y1 - sw, strokeColor); // Right
    }

    /// <summary>
    /// CPU-optimized DrawLine: calls Surface.FillRect directly, bypassing virtual FillRectangle dispatch.
    /// </summary>
    public override void DrawLine(float x0, float y0, float x1, float y1, RGBAColor32 color, int thickness = 1)
    {
        var t = Math.Max(1, thickness);
        var halfT = (t - 1) / 2;
        var ix0 = (int)x0;
        var iy0 = (int)y0;
        var ix1 = (int)x1;
        var iy1 = (int)y1;
        var img = Surface;

        // Horizontal
        if (iy0 == iy1)
        {
            var xMin = Math.Min(ix0, ix1);
            var xMax = Math.Max(ix0, ix1);
            img.FillRect(xMin, iy0 - halfT, xMax + 1, iy0 - halfT + t, color);
            return;
        }

        // Vertical
        if (ix0 == ix1)
        {
            var yMin = Math.Min(iy0, iy1);
            var yMax = Math.Max(iy0, iy1);
            img.FillRect(ix0 - halfT, yMin, ix0 - halfT + t, yMax + 1, color);
            return;
        }

        // Short diagonal: Bresenham directly to pixel buffer
        var fdx = (double)(ix1 - ix0);
        var fdy = (double)(iy1 - iy0);
        var lenSq = fdx * fdx + fdy * fdy;
        if (lenSq < 0.25) return;

        if (lenSq < 200 * 200)
        {
            var dx = Math.Abs(ix1 - ix0);
            var dy = Math.Abs(iy1 - iy0);
            var sx = ix0 < ix1 ? 1 : -1;
            var sy = iy0 < iy1 ? 1 : -1;
            var err = dx - dy;

            while (true)
            {
                img.FillRect(ix0 - halfT, iy0 - halfT, ix0 - halfT + t, iy0 - halfT + t, color);
                if (ix0 == ix1 && iy0 == iy1) break;
                var e2 = 2 * err;
                if (e2 > -dy) { err -= dy; ix0 += sx; }
                if (e2 < dx) { err += dx; iy0 += sy; }
            }
            return;
        }

        // Long diagonal: scanline quad directly to pixel buffer
        var len = Math.Sqrt(lenSq);
        var hw = t * 0.5;
        var nx = -fdy / len * hw;
        var ny = fdx / len * hw;

        double c0x = ix0 + nx, c0y = iy0 + ny;
        double c1x = ix0 - nx, c1y = iy0 - ny;
        double c2x = ix1 - nx, c2y = iy1 - ny;
        double c3x = ix1 + nx, c3y = iy1 + ny;

        var scanYMin = (int)Math.Floor(Math.Min(Math.Min(c0y, c1y), Math.Min(c2y, c3y)));
        var scanYMax = (int)Math.Ceiling(Math.Max(Math.Max(c0y, c1y), Math.Max(c2y, c3y)));

        ReadOnlySpan<double> edgeX = [c0x, c3x, c2x, c1x, c0x];
        ReadOnlySpan<double> edgeY = [c0y, c3y, c2y, c1y, c0y];

        for (var y = scanYMin; y <= scanYMax; y++)
        {
            var scanY = y + 0.5;
            var xLeft = double.MaxValue;
            var xRight = double.MinValue;

            for (var e = 0; e < 4; e++)
            {
                var ey0d = edgeY[e];
                var ey1d = edgeY[e + 1];
                if ((ey0d <= scanY && ey1d > scanY) || (ey1d <= scanY && ey0d > scanY))
                {
                    var et = (scanY - ey0d) / (ey1d - ey0d);
                    var ex = edgeX[e] + et * (edgeX[e + 1] - edgeX[e]);
                    if (ex < xLeft) xLeft = ex;
                    if (ex > xRight) xRight = ex;
                }
            }

            if (xLeft <= xRight)
            {
                var spanLeft = (int)Math.Round(xLeft);
                var spanRight = (int)Math.Round(xRight);
                if (spanRight <= spanLeft) spanRight = spanLeft + 1;
                img.FillRect(spanLeft, y, spanRight, y + 1, color);
            }
        }
    }

    /// <summary>
    /// CPU-optimized DrawEllipse: midpoint algorithm calling Surface.FillRect directly.
    /// </summary>
    public override void DrawEllipse(in RectInt rect, RGBAColor32 strokeColor, float strokeWidth = 1f)
    {
        var icx = (rect.UpperLeft.X + rect.LowerRight.X) / 2;
        var icy = (rect.UpperLeft.Y + rect.LowerRight.Y) / 2;
        var irx = Math.Abs(rect.LowerRight.X - rect.UpperLeft.X) / 2;
        var iry = Math.Abs(rect.LowerRight.Y - rect.UpperLeft.Y) / 2;
        if (irx < 1 || iry < 1) return;

        var sw = Math.Max(1, (int)strokeWidth);
        var img = Surface;

        if (sw <= 1)
        {
            // Midpoint algorithm with direct pixel buffer writes
            long rx2 = (long)irx * irx;
            long ry2 = (long)iry * iry;
            long twoRx2 = 2 * rx2;
            long twoRy2 = 2 * ry2;

            var x = 0;
            var y = iry;
            long px = 0;
            long py = twoRx2 * y;

            var spanX0 = 0;
            var spanY = y;
            var d1 = ry2 - rx2 * iry + rx2 / 4.0;
            while (px < py)
            {
                x++;
                px += twoRy2;
                if (d1 < 0)
                {
                    d1 += ry2 + px;
                }
                else
                {
                    EmitSpanDirect(img, icx, icy, spanX0, x - 1, spanY, strokeColor);
                    y--;
                    py -= twoRx2;
                    d1 += ry2 + px - py;
                    spanX0 = x;
                    spanY = y;
                }
            }
            EmitSpanDirect(img, icx, icy, spanX0, x, spanY, strokeColor);

            var d2 = ry2 * (x + 0.5) * (x + 0.5) + rx2 * (y - 1.0) * (y - 1.0) - rx2 * ry2;
            while (y >= 0)
            {
                y--;
                py -= twoRx2;
                if (d2 > 0)
                {
                    d2 += rx2 - py;
                }
                else
                {
                    x++;
                    px += twoRy2;
                    d2 += rx2 - py + px;
                }
                EmitSpanDirect(img, icx, icy, x, x, y, strokeColor);
            }
        }
        else
        {
            // Thick: fall back to base scanline ring (already uses FillRectangle virtual)
            base.DrawEllipse(rect, strokeColor, strokeWidth);
        }
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static void EmitSpanDirect(RgbaImage img, int cx, int cy, int x0, int x1, int y, RGBAColor32 color)
    {
        img.FillRect(cx + x0, cy + y, cx + x1 + 1, cy + y + 1, color);
        img.FillRect(cx + x0, cy - y, cx + x1 + 1, cy - y + 1, color);
        img.FillRect(cx - x1, cy + y, cx - x0 + 1, cy + y + 1, color);
        img.FillRect(cx - x1, cy - y, cx - x0 + 1, cy - y + 1, color);
    }

    public override void FillEllipse(in RectInt rect, RGBAColor32 fillColor)
    {
        var x0 = rect.UpperLeft.X;
        var y0 = rect.UpperLeft.Y;
        var x1 = rect.LowerRight.X;
        var y1 = rect.LowerRight.Y;

        var cx = (x0 + x1) * 0.5f;
        var cy = (y0 + y1) * 0.5f;
        var rx = (x1 - x0) * 0.5f;
        var ry = (y1 - y0) * 0.5f;

        if (rx <= 0 || ry <= 0) return;

        var rxSq = rx * rx;
        var rySq = ry * ry;

        for (var y = y0; y < y1; y++)
        {
            var dy = y + 0.5f - cy;
            var xSpan = rxSq * (1 - dy * dy / rySq);
            if (xSpan <= 0) continue;
            var halfW = MathF.Sqrt(xSpan);
            var left = (int)MathF.Ceiling(cx - halfW);
            var right = (int)MathF.Floor(cx + halfW);
            Surface.FillRect(left, y, right + 1, y + 1, fillColor);
        }
    }

    public override void DrawText(ReadOnlySpan<char> text, string fontFamily, float fontSize,
        RGBAColor32 fontColor, in RectInt layout,
        TextAlign horizAlignment = TextAlign.Center, TextAlign vertAlignment = TextAlign.Near)
    {
        if (text.IsEmpty) return;

        var textStr = text.ToString();
        var lines = textStr.Split('\n');

        var lineHeight = fontSize * 1.3f;
        var totalHeight = lines.Length * lineHeight;

        var layoutX = (float)layout.UpperLeft.X;
        var layoutY = (float)layout.UpperLeft.Y;
        var layoutW = (float)layout.Width;
        var layoutH = (float)layout.Height;

        var startY = vertAlignment switch
        {
            TextAlign.Center => layoutY + (layoutH - totalHeight) / 2f,
            TextAlign.Far => layoutY + layoutH - totalHeight,
            _ => layoutY
        };

        for (var lineIdx = 0; lineIdx < lines.Length; lineIdx++)
        {
            var line = lines[lineIdx];
            if (string.IsNullOrEmpty(line)) continue;

            // Shape once per line. AdvanceShaper yields one glyph per rune in input order (so both
            // passes below are byte-identical to the old EnumerateRunes loops); a real shaper can
            // substitute/kern. Base advance and bearings still come from the glyph cache; the shaper
            // only contributes XAdvanceAdjust (kerning/GPOS) and XOffset/YOffset (all zero by default).
            TextShaper.Shape(line.AsSpan(), fontFamily, fontSize, _rasterizer, _shaped);

            // Compute visual text metrics
            var advanceSum = 0f;
            var firstBearingX = 0;
            var lastRightEdge = 0f;
            var maxAscent = 0;
            var maxDescent = 0;
            var first = true;
            foreach (var sg in _shaped)
            {
                var g = GetGlyph(fontFamily, fontSize, sg.Source);
                if (first && g.Width > 0) { firstBearingX = g.BearingX; first = false; }
                if (g.Width > 0) { lastRightEdge = advanceSum + sg.XOffset + g.BearingX + g.Width; }
                if (g.BearingY > maxAscent) maxAscent = g.BearingY;
                var descent = g.Height - g.BearingY;
                if (descent > maxDescent) maxDescent = descent;
                advanceSum += g.AdvanceX + sg.XAdvanceAdjust;
            }
            var visualWidth = first ? advanceSum : lastRightEdge - firstBearingX;

            var penX = horizAlignment switch
            {
                TextAlign.Center => layoutX + (layoutW - visualWidth) / 2f - firstBearingX,
                TextAlign.Far => layoutX + layoutW - visualWidth - firstBearingX,
                _ => layoutX
            };
            var penY = startY + lineIdx * lineHeight;

            // Seat the baseline on the FACE's metrics, not on this run's ink. Centring the measured
            // bounds -- what this did -- moves the baseline with the text: a run of "a" sits at one
            // height, "b" lower (its ascender inflates the box) and "g" higher (its descender does), so
            // labels drawn independently at the same size cannot share a baseline. Chess's file letters
            // a-h stair-stepped at b, d and g for exactly this reason.
            //
            // Fall back to the ink when the face declares no hhea: it is the only information left, and
            // an invented ratio would be a worse answer that is harder to notice.
            var faceMetrics = _rasterizer.GetVerticalMetrics(fontFamily, fontSize);
            var (baseAscent, baseDescent) = faceMetrics is { } fm
                ? (fm.Ascent, fm.Descent)
                : (maxAscent, (float)maxDescent);
            var baseline = penY + TextBaseline.WithinLine(lineHeight, baseAscent, baseDescent);

            foreach (var sg in _shaped)
            {
                var glyph = GetGlyph(fontFamily, fontSize, sg.Source);
                if (glyph.Width == 0)
                {
                    penX += glyph.AdvanceX + sg.XAdvanceAdjust;
                    continue;
                }

                var gx = (int)(penX + glyph.BearingX + sg.XOffset);
                var gy = (int)(baseline - glyph.BearingY + sg.YOffset);

                if (glyph.IsColored)
                {
                    // Its own colours, never tinted, but faded with the text: the GPU renderers' rule.
                    Surface.BlitRgba(gx, gy, glyph.Rgba, glyph.Width, glyph.Height, fontColor.Alpha);
                }
                else
                {
                    BlitGlyphTinted(gx, gy, glyph, fontColor);
                }

                penX += glyph.AdvanceX + sg.XAdvanceAdjust;
            }
        }
    }

    /// <summary>
    /// Entries in this renderer's glyph cache (one per font, rounded size and rune drawn or measured, evicted
    /// only past <see cref="GlyphCacheMaxEntries"/> or <see cref="GlyphCacheMaxBytes"/>) and the bytes they
    /// are counted as: bitmap bytes plus a fixed per-entry overhead.
    /// </summary>
    public GlyphCacheFootprint GlyphCache
    {
        get => new(_glyphCache.Count, _glyphCache.Bytes);
    }

    private GlyphBitmap GetGlyph(string fontPath, float fontSize, Rune rune)
    {
        fontSize = MathF.Round(fontSize);
        var key = (fontPath, fontSize, rune);
        if (_glyphCache.TryGet(key, out var cached))
            return cached;

        var bitmap = _rasterizer.RasterizeGlyph(fontPath, fontSize, rune);

        // A space rasterizes to no ink but keeps its own hmtx advance, which is how wide a space in
        // this font actually is — so it needs no special case. Only a face carrying no glyph for it
        // does: that resolves to .notdef and comes back with no advance at all, which would lay out
        // as no gap, so borrow the 'n' glyph's width. ('n' is not whitespace, so this recurses once.)
        if (bitmap.AdvanceX == 0f && Rune.IsWhiteSpace(rune))
            bitmap = new GlyphBitmap([], 0, 0, 0, 0, GetGlyph(fontPath, fontSize, new Rune('n')).AdvanceX);

        _glyphCache.Add(key, bitmap);
        return bitmap;
    }

    /// <summary>
    /// Draw a pre-rasterized <see cref="GlyphBitmap"/> at <paramref name="dstX"/>/
    /// <paramref name="dstY"/> (top-left corner). Color glyphs (CBDT/COLR/SVG)
    /// keep their own colours and take only <paramref name="color"/>'s alpha, so they
    /// fade with the text; grayscale-alpha glyphs are tinted with
    /// <paramref name="color"/>. Used by MathLayout primitives that compose
    /// their own glyph bitmaps (stretchy delimiters from OT MATH variant /
    /// assembly recipes) and need to paint them with the box's foreground.
    /// </summary>
    public void DrawGlyphBitmap(int dstX, int dstY, in GlyphBitmap glyph, RGBAColor32 color)
    {
        if (glyph.Rgba is null || glyph.Width == 0 || glyph.Height == 0) return;
        if (glyph.IsColored)
            Surface.BlitRgba(dstX, dstY, glyph.Rgba, glyph.Width, glyph.Height, color.Alpha);
        else
            BlitGlyphTinted(dstX, dstY, glyph, color);
    }

    private void BlitGlyphTinted(int dstX, int dstY, GlyphBitmap glyph, RGBAColor32 color)
    {
        var src = glyph.Rgba;
        var w = glyph.Width;
        var h = glyph.Height;

        // Writing Pixels directly is what makes this the fast text path, and it is also why it is the
        // one place a content transform does not reach by itself. Under a turn, hand the glyph to the
        // image a pixel at a time so each one is mapped -- slower, but only when something is actually
        // rotated, and it is what turns the glyph rather than just relocating it.
        if (Surface.IsContentMapped)
        {
            for (var sy = 0; sy < h; sy++)
            {
                for (var sx = 0; sx < w; sx++)
                {
                    var alpha = src[(sy * w + sx) * 4 + 3];
                    if (alpha == 0)
                    {
                        continue;
                    }

                    var a = (byte)((alpha * color.Alpha + 127) / 255);
                    if (a == 0)
                    {
                        continue;
                    }

                    Surface.BlendPixelAt(dstX + sx, dstY + sy,
                        new RGBAColor32(color.Red, color.Green, color.Blue, a));
                }
            }
            return;
        }

        var pixels = Surface.Pixels;
        var surfW = Surface.Width;
        // Against the CLIP, not the surface: this writes Pixels directly rather than going through the
        // image's own primitives, so it is the one text path a clip does not reach by itself.
        var (clipX0, clipY0, clipX1, clipY1) = Surface.ClipBounds;

        for (var sy = 0; sy < h; sy++)
        {
            var dy = dstY + sy;
            if (dy < clipY0 || dy >= clipY1) continue;

            var srcRow = sy * w * 4;
            var dstRow = dy * surfW * 4;

            for (var sx = 0; sx < w; sx++)
            {
                var dx = dstX + sx;
                if (dx < clipX0 || dx >= clipX1) continue;

                var si = srcRow + sx * 4;
                var alpha = src[si + 3];
                if (alpha == 0) continue;

                var di = dstRow + dx * 4;
                var a = (byte)((alpha * color.Alpha + 127) / 255);
                if (a == 0) continue;

                if (a == 255)
                {
                    pixels[di] = color.Red;
                    pixels[di + 1] = color.Green;
                    pixels[di + 2] = color.Blue;
                    pixels[di + 3] = 255;
                }
                else
                {
                    var inv = 256 - a;
                    var aa = a + 1;
                    pixels[di] = (byte)((color.Red * aa + pixels[di] * inv) >> 8);
                    pixels[di + 1] = (byte)((color.Green * aa + pixels[di + 1] * inv) >> 8);
                    pixels[di + 2] = (byte)((color.Blue * aa + pixels[di + 2] * inv) >> 8);
                    pixels[di + 3] = (byte)Math.Min(255, pixels[di + 3] + a - (pixels[di + 3] * a >> 8));
                }
            }
        }
    }

    public override (float Width, float Height) MeasureText(ReadOnlySpan<char> text, string fontFamily, float fontSize)
    {
        // Same shaper as DrawText, so measured width matches drawn advance exactly (including any
        // opt-in kerning). Under AdvanceShaper this is the old per-rune advance sum verbatim.
        TextShaper.Shape(text, fontFamily, fontSize, _rasterizer, _shaped);
        var width = 0f;
        var maxAscent = 0;
        var maxDescent = 0;
        foreach (var sg in _shaped)
        {
            var glyph = GetGlyph(fontFamily, fontSize, sg.Source);
            width += glyph.AdvanceX + sg.XAdvanceAdjust;
            if (glyph.BearingY > maxAscent) maxAscent = glyph.BearingY;
            var descent = glyph.Height - glyph.BearingY;
            if (descent > maxDescent) maxDescent = descent;
        }
        return (width, maxAscent + maxDescent);
    }

    public override void Dispose()
    {
        if (_ownsRasterizer) _rasterizer.Dispose();
        _glyphCache.Clear();
    }
}

/// <summary>What an <see cref="RgbaImageRenderer"/>'s glyph cache holds: entries and bitmap bytes.</summary>
public readonly record struct GlyphCacheFootprint(int Entries, long BitmapBytes);
