namespace DIR.Lib;

/// <summary>
/// Per-pixel coverage for one paint operation, composited onto an <see cref="RgbaImage"/> when the
/// operation is complete.
///
/// <para><b>Why an operation does not composite as it draws.</b> A stroked polyline is many segments
/// that overlap at every join, and a source-over blend applied per segment darkens those overlaps:
/// a right angle comes out visibly heavier than the two lines meeting at it. Gathering the whole
/// operation's coverage first, by <see cref="MaxRow(int, int, ReadOnlySpan{float})"/> rather than by addition, makes an overlap
/// idempotent, which is what one stroke actually means.</para>
///
/// <para>Only the rectangle an operation touched is composited and cleared, so a drawing made of
/// thousands of small marks pays for each mark's own pixels. It used to be the rows alone, each across
/// the whole surface: on a 1,448 px wide page of 2,400 small fills that full-width walk was 40% of the
/// render.</para>
/// </summary>
public sealed class CoverageMask
{
    private readonly float[] _coverage;
    private int _dirtyTop = int.MaxValue;
    private int _dirtyBottom = int.MinValue;
    private int _dirtyLeft = int.MaxValue;
    private int _dirtyRight = int.MinValue;

    public CoverageMask(int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        Width = width;
        Height = height;
        _coverage = new float[checked(width * height)];
    }

    public int Width { get; }
    public int Height { get; }

    public bool IsEmpty => _dirtyTop > _dirtyBottom;

    public ReadOnlySpan<float> Row(int y) => _coverage.AsSpan(y * Width, Width);

    /// <summary>
    /// Unions <paramref name="values"/> into row <paramref name="y"/>, keeping the larger per pixel.
    /// Union rather than sum: see the type's remarks.
    /// </summary>
    public void MaxRow(int y, ReadOnlySpan<float> values) => MaxRow(y, 0, values);

    /// <summary>
    /// Unions <paramref name="values"/> into row <paramref name="y"/> from column <paramref name="x0"/>
    /// on, keeping the larger per pixel: a caller that knows where its span lies hands over only that.
    /// </summary>
    public void MaxRow(int y, int x0, ReadOnlySpan<float> values)
    {
        if ((uint)y >= (uint)Height) return;
        if (x0 < 0)
        {
            values = values[Math.Min(-x0, values.Length)..];
            x0 = 0;
        }

        var to = Math.Min(values.Length, Width - x0);
        if (to <= 0) return;

        var row = _coverage.AsSpan(y * Width + x0, to);
        int first = -1, last = -1;

        for (var x = 0; x < to; x++)
        {
            var v = values[x];
            if (v <= 0f) continue;
            if (v > row[x]) row[x] = v;
            if (first < 0) first = x;
            last = x;
        }

        if (first < 0) return;
        Touch(x0 + first, x0 + last, y);
    }

    /// <summary>Unions a single pixel, for marks too small to have a span.</summary>
    public void MaxPixel(int x, int y, float value)
    {
        if ((uint)x >= (uint)Width || (uint)y >= (uint)Height || value <= 0f) return;

        var i = y * Width + x;
        if (value > _coverage[i]) _coverage[i] = value;

        Touch(x, x, y);
    }

    private void Touch(int left, int right, int y)
    {
        if (y < _dirtyTop) _dirtyTop = y;
        if (y > _dirtyBottom) _dirtyBottom = y;
        if (left < _dirtyLeft) _dirtyLeft = left;
        if (right > _dirtyRight) _dirtyRight = right;
    }

    /// <summary>
    /// Composites what has been gathered onto <paramref name="image"/> in <paramref name="color"/>,
    /// and clears it ready for the next operation, which a fully transparent colour does as well: it
    /// paints nothing, but what it gathered must not carry into the next operation.
    /// </summary>
    public void FlushTo(RgbaImage image, RGBAColor32 color)
    {
        ArgumentNullException.ThrowIfNull(image);
        if (IsEmpty) return;

        if (color.Alpha != 0)
        {
            var top = Math.Max(0, _dirtyTop);
            var bottom = Math.Min(image.Height - 1, _dirtyBottom);
            var left = Math.Max(0, _dirtyLeft);
            var right = Math.Min(image.Width - 1, _dirtyRight);

            // Coverage scales the source alpha, which is what makes a half-covered pixel a half strength
            // mark rather than a differently coloured one: RgbaImage.CoverageAlpha, a row at a time.
            for (var y = top; y <= bottom && left <= right; y++)
            {
                image.BlendCoverageRow(y, left, Row(y)[left..(right + 1)], color);
            }
        }

        var clearFrom = Math.Max(0, _dirtyLeft);
        var clearLength = Math.Min(Width - 1, _dirtyRight) - clearFrom + 1;
        for (var y = Math.Max(0, _dirtyTop); y <= _dirtyBottom && y < Height; y++)
        {
            _coverage.AsSpan(y * Width + clearFrom, clearLength).Clear();
        }

        _dirtyTop = int.MaxValue;
        _dirtyBottom = int.MinValue;
        _dirtyLeft = int.MaxValue;
        _dirtyRight = int.MinValue;
    }
}
