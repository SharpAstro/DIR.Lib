namespace DIR.Lib.Tests;

/// <summary>A CPU renderer that keeps every filled rect while painting on the image as usual, so a test counts and measures the fills.</summary>
internal sealed class RecordingRgbaRenderer(uint width, uint height) : RgbaImageRenderer(width, height)
{
    public List<RectInt> Fills { get; } = [];

    public override void FillRectangle(in RectInt rect, RGBAColor32 fillColor)
    {
        Fills.Add(rect);
        base.FillRectangle(rect, fillColor);
    }
}
