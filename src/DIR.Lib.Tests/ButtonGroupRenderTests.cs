using System;
using System.IO;
using DIR.Lib;
using DIR.Lib.Layout;
using SharpAstro.Png;
using Shouldly;
using Xunit;

namespace DIR.Lib.Tests;

/// <summary>
/// Pixel baseline for a <see cref="Builder.ButtonGroup{T}"/> in the equal-to-widest mode
/// (<see cref="ButtonGroupStyle.EqualToWidest"/>): every segment as wide as the widest word plus padding, at Auto
/// width beside a Star spacer, as a consumer's header row places it. Baseline button_group_equal_to_widest.png.
/// The chosen segment's edge (<see cref="ButtonGroupStyle.SelectedEdge"/>) has button_group_chosen_edge.png, and
/// button_group_chosen_edge_wide.png at two units (<see cref="ButtonGroupStyle.SelectedEdgeWidth"/>).
/// </summary>
public class ButtonGroupRenderTests
{
    private enum Alert { Off, Errors, All }

    private static readonly bool UpdateBaselines = Environment.GetEnvironmentVariable("DIR_LIB_UPDATE_BASELINES") == "1";
    private static readonly string FontPath = Path.Combine(AppContext.BaseDirectory, "Fonts", "DejaVuSans.ttf");
    private static readonly string BaselineDir = Path.Combine(AppContext.BaseDirectory, "Baselines");
    private static readonly string SourceBaselineDir = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "Baselines");

    private static readonly UiPalette Palette = NotificationsRenderTests.Dark;

    private static ButtonGroupOption<Alert>[] Options() =>
    [
        new(Alert.Off, "Off"),
        new(Alert.Errors, "Errors and safety"),
        new(Alert.All, "All warnings"),
    ];

    private static ButtonGroupStyle StyleOf() => new(Palette.Accent, Palette.HeaderBg, Palette.ContentBg, Palette.BodyText, Palette.Separator)
    {
        EqualToWidest = true,
        SegmentPadding = 8f,
    };

    private static Node Row(Alert chosen, ButtonGroupStyle style)
        => Builder.HStack(
                Builder.Spacer().WFixed(12f),
                Builder.ButtonGroup<Alert>(Options(), chosen, _ => { }, style),
                Builder.Spacer().WStar())
            .HFixed(32f);

    private sealed class Widget(Renderer<RgbaImage> renderer) : PixelWidgetBase<RgbaImage>(renderer)
    {
        public Node Tree { get; set; } = Builder.Box(0, 0);

        public void Render(float width, float height)
        {
            BeginFrame();
            RenderLayout(Tree, new RectF32(0, 0, width, height), FontPath, DesignScale.One);
        }
    }

    private static RgbaImage Draw()
    {
        const int width = 480, height = 90;
        var renderer = new RgbaImageRenderer(width, height);
        renderer.Surface.Clear(Palette.ContentBg);
        var widget = new Widget(renderer) { FontPath = FontPath };
        widget.Tree = Builder.VStack(
            Builder.Spacer().HFixed(8f),
            Row(Alert.Off, StyleOf()),
            Builder.Spacer().HFixed(8f),
            Row(Alert.Errors, StyleOf() with { InsetFraction = 0.7f, CornerRadius = 4f })
        ).Stretch();
        widget.Render(width, height);
        return renderer.Surface;
    }

    [Fact]
    public void Equal_to_widest() => CompareBaseline(Draw(), "button_group_equal_to_widest.png");

    // A red night palette: a wash of its accent leaves no ink that reads on it, so the chosen segment is a dark fill with the
    // accent as its edge and its words (ButtonGroupStyle.SelectedEdge). Top to bottom: square, rounded, an inset pill at the
    // widest word's width, and a group nobody can press, whose edge says what is chosen all the same.
    private static RgbaImage DrawChosenEdge(float edgeWidth = 1f)
    {
        const int width = 480, height = 172;
        var ground = new RGBAColor32(0x0c, 0x04, 0x00, 0xff);
        var accent = new RGBAColor32(0xff, 0x6a, 0x00, 0xff);
        var style = new ButtonGroupStyle(new RGBAColor32(0x18, 0x08, 0x00, 0xff), new RGBAColor32(0x24, 0x0c, 0x00, 0xff), accent,
            new RGBAColor32(0xe0, 0x4a, 0x00, 0xff), new RGBAColor32(0x34, 0x12, 0x00, 0xff))
        {
            SelectedEdge = accent,
            SelectedEdgeWidth = edgeWidth,
        };
        var renderer = new RgbaImageRenderer(width, height);
        renderer.Surface.Clear(ground);
        var widget = new Widget(renderer) { FontPath = FontPath };
        widget.Tree = Builder.VStack(
            Builder.Spacer().HFixed(8f),
            Wide(Alert.Off, style, _ => { }),
            Builder.Spacer().HFixed(8f),
            Wide(Alert.Errors, style with { CornerRadius = 4f }, _ => { }),
            Builder.Spacer().HFixed(8f),
            Row(Alert.All, style with { EqualToWidest = true, SegmentPadding = 8f, InsetFraction = 0.75f, CornerRadius = 6f }),
            Builder.Spacer().HFixed(8f),
            Wide(Alert.Errors, style with { CornerRadius = 4f }, null)
        ).Stretch();
        widget.Render(width, height);
        return renderer.Surface;

        // Segments that share the width of their row equally. The row states its width: in a stack it would have its content's, which is none.
        static Node Wide(Alert chosen, ButtonGroupStyle look, Action<Alert>? onSelect)
            => Builder.HStack(
                    Builder.Spacer().WFixed(12f),
                    Builder.ButtonGroup<Alert>(Options(), chosen, onSelect, look).WStar(),
                    Builder.Spacer().WFixed(12f))
                .WStar().HFixed(32f);
    }

    [Fact]
    public void Chosen_edge() => CompareBaseline(DrawChosenEdge(), "button_group_chosen_edge.png");

    // The same four rows with the edge two units wide.
    [Fact]
    public void Chosen_edge_two_units() => CompareBaseline(DrawChosenEdge(2f), "button_group_chosen_edge_wide.png");

    private static void CompareBaseline(RgbaImage img, string name)
    {
        var baselinePath = Path.Combine(BaselineDir, name);
        if (UpdateBaselines)
        {
            Directory.CreateDirectory(SourceBaselineDir);
            Directory.CreateDirectory(BaselineDir);
            var png = PngWriter.Encode(img.Pixels, img.Width, img.Height);
            File.WriteAllBytes(Path.Combine(SourceBaselineDir, name), png);
            File.WriteAllBytes(baselinePath, png);
            return;
        }

        File.Exists(baselinePath).ShouldBeTrue($"Baseline '{name}' is missing; generate it with DIR_LIB_UPDATE_BASELINES=1.");
        var baseline = PngReader.Decode(File.ReadAllBytes(baselinePath));
        baseline.Width.ShouldBe(img.Width);
        baseline.Height.ShouldBe(img.Height);
        var maxDiff = 0;
        for (var i = 0; i < baseline.Pixels.Length; i++)
        {
            maxDiff = Math.Max(maxDiff, Math.Abs(img.Pixels[i] - baseline.Pixels[i]));
        }

        if (maxDiff > 2)
        {
            var actualPath = Path.ChangeExtension(baselinePath, ".actual.png");
            PngWriter.Save(actualPath, img.Pixels, img.Width, img.Height);
            Assert.Fail($"Baseline mismatch for '{name}': max diff={maxDiff}. Actual saved to '{actualPath}'.");
        }
    }
}
