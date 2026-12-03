namespace DIR.Lib;

/// <summary>
/// A picture a <see cref="Layout.Content.Image"/> leaf draws: its own size and the pixels at a size asked for. Made
/// once and kept (the painter asks every frame), so reading and rasterising happen once per size, never per frame.
/// </summary>
public abstract class PictureSource
{
    /// <summary>The picture's own width in design units (pixels for a bitmap, the drawing's units for an SVG).</summary>
    public abstract float Width { get; }

    /// <summary>The picture's own height in design units.</summary>
    public abstract float Height { get; }

    /// <summary>
    /// The pixels to draw into a <paramref name="width"/> x <paramref name="height"/> pixel box, straight RGBA. A
    /// bitmap returns itself whatever the size (the renderer scales it); a drawing rasterises at the size.
    /// The image is shared: do not draw into it.
    /// </summary>
    public abstract RgbaImage Pixels(int width, int height);
}

/// <summary>A picture that is already pixels (a decoded PNG, or the first frame of an animated one).</summary>
public sealed class BitmapPicture(RgbaImage image) : PictureSource
{
    /// <summary>The pixels.</summary>
    public RgbaImage Image { get; } = image ?? throw new ArgumentNullException(nameof(image));

    /// <inheritdoc />
    public override float Width => Image.Width;

    /// <inheritdoc />
    public override float Height => Image.Height;

    /// <inheritdoc />
    public override RgbaImage Pixels(int width, int height) => Image;
}

/// <summary>A picture that is a vector drawing, rasterised at the size it is drawn, up to the surface raster cap (kept by <see cref="VectorIcon"/>).</summary>
public sealed class VectorPicture(VectorIcon icon) : PictureSource
{
    /// <summary>The drawing.</summary>
    public VectorIcon Icon { get; } = icon ?? throw new ArgumentNullException(nameof(icon));

    /// <inheritdoc />
    public override float Width => Icon.Width;

    /// <inheritdoc />
    public override float Height => Icon.Height;

    /// <inheritdoc />
    public override RgbaImage Pixels(int width, int height) => Icon.Image(Math.Max(1, width), Math.Max(1, height));
}

/// <summary>
/// An animated picture (an APNG): every frame already composited on the canvas, with its own delay and the loop count.
/// It is a pure function of elapsed time (<see cref="FrameAt"/>): it holds no clock and starts no timer, so the host's
/// frame clock (<see cref="WindowUiSettings.MotionMilliseconds"/>) is the only thing that moves it. As a plain
/// <see cref="PictureSource"/> it is its first frame, which is what a render or a check draws.
/// </summary>
public sealed class AnimatedPicture : PictureSource
{
    /// <summary>The shortest a frame shows, in milliseconds: a frame declaring none would otherwise play at the host's frame rate.</summary>
    public const int MinFrameMilliseconds = 10;

    private readonly BitmapPicture[] _frames;
    private readonly long[] _ends;

    /// <summary>Creates the picture from its frames and their delays in milliseconds (one each); <paramref name="playCount"/> 0 loops for ever.</summary>
    public AnimatedPicture(IReadOnlyList<RgbaImage> frames, IReadOnlyList<int> delaysMs, uint playCount)
    {
        ArgumentNullException.ThrowIfNull(frames);
        ArgumentNullException.ThrowIfNull(delaysMs);
        if (frames.Count == 0 || frames.Count != delaysMs.Count)
            throw new ArgumentException("An animation needs at least one frame and one delay per frame.");
        _frames = new BitmapPicture[frames.Count];
        _ends = new long[frames.Count];
        long total = 0;
        for (var i = 0; i < _ends.Length; i++)
        {
            _frames[i] = new BitmapPicture(frames[i]);
            total += Math.Max(MinFrameMilliseconds, delaysMs[i]);
            _ends[i] = total;
        }
        PlayCount = playCount;
    }

    /// <summary>How many frames the animation has.</summary>
    public int FrameCount => _frames.Length;

    /// <summary>How many times it plays; 0 for ever.</summary>
    public uint PlayCount { get; }

    /// <summary>The length of one play in milliseconds.</summary>
    public long CycleMilliseconds => _ends[^1];

    /// <inheritdoc />
    public override float Width => _frames[0].Width;

    /// <inheritdoc />
    public override float Height => _frames[0].Height;

    /// <inheritdoc />
    public override RgbaImage Pixels(int width, int height) => _frames[0].Image;

    /// <summary>
    /// The frame to show <paramref name="elapsedMilliseconds"/> after the animation started. <paramref name="more"/> is
    /// true while a later frame is still to come (so the host must keep frames coming), false once a one-frame
    /// animation, or the last play of a counted one, rests on its last frame.
    /// </summary>
    public BitmapPicture FrameAt(long elapsedMilliseconds, out bool more)
    {
        if (_frames.Length == 1) { more = false; return _frames[0]; }
        var elapsed = Math.Max(0L, elapsedMilliseconds);
        var cycle = CycleMilliseconds;
        if (PlayCount != 0 && elapsed / cycle >= PlayCount)
        {
            more = false;
            return _frames[^1];
        }
        var inCycle = elapsed % cycle;
        more = true;
        for (var i = 0; i < _ends.Length; i++)
            if (inCycle < _ends[i]) return _frames[i];
        return _frames[^1];
    }
}
