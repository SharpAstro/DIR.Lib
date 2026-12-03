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

/// <summary>A picture that is a vector drawing, rasterised at the size it is drawn (kept by <see cref="VectorIcon"/>).</summary>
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
