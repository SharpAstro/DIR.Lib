using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DIR.Lib.Layout;
using SharpAstro.Png;
using Shouldly;
using Xunit;

namespace DIR.Lib.Tests;

/// <summary>
/// Two places where something was drawn over its neighbour, drawn in pixels (DejaVu Sans): a segmented bar that wraps onto two rows inside a
/// centred row, with a line of text under it (#422, pilot's node filter), and fields without the keyboard whose value or placeholder is
/// longer than the box, each with a button beside it (#421, pilot's Bench image). <c>DIR_LIB_UPDATE_BASELINES=1</c> with a filter on this
/// class writes the baselines.
/// </summary>
public class OverNeighbourRenderTests
{
    private const float W = 500f;
    private const float H = 230f;

    private static readonly bool UpdateBaselines = Environment.GetEnvironmentVariable("DIR_LIB_UPDATE_BASELINES") == "1";
    private static readonly string FontPath = Path.Combine(AppContext.BaseDirectory, "Fonts", "DejaVuSans.ttf");
    private static readonly string BaselineDir = Path.Combine(AppContext.BaseDirectory, "Baselines");
    private static readonly string SourceBaselineDir = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "Baselines");

    private static UiTheme ThemeOf(UiPalette p) => new() { Palette = p, Metrics = new UiMetrics(14f, 6f, 28f, 24f, 28f) };

    private sealed class Widget(Renderer<RgbaImage> renderer) : PixelWidgetBase<RgbaImage>(renderer)
    {
        public void Render(Node root)
        {
            BeginFrame();
            RenderLayout(root, new RectF32(0, 0, W, H), FontPath, DesignScale.One);
        }
    }

    private static RgbaImage Draw(UiTheme theme)
    {
        static void Nop() { }
        string[] nodes = ["SE1", "DE1", "Observatory", "Workshop", "Laptop", "Build box", "Spare", "Cloud west", "Cloud east"];
        ButtonGroupOption<int>[] options = [.. nodes.Select(static (name, i) => new ButtonGroupOption<int>(i, name) { Hit = new HitResult.ButtonHit("n" + i) })];
        var bar = Builder.SegmentedMany<int>(options, new HashSet<int> { 0, 2 }, (_, _) => { }, theme, new ListCursor(), "nodes", SegmentedLook.Neutral, wrap: true);
        var filter = Builder.HStack(bar, Builder.Text("", 12f).WFixed(1).HFixed(28)).CrossCenter();

        Node Field(string caption, TextInputState state, string button) => Builder.HStack(
            Builder.Text(caption, 14f, theme.Palette.BodyText).WFixed(96),
            Builder.TextInput(state, 14f, colors: TextInputColors.FromPalette(theme.Palette)).WFixed(220).HFixed(28),
            Builder.Button(button, ButtonKind.Standard, Nop, theme, hit: new HitResult.ButtonHit(button))).WithGap(8).CrossCenter();

        var tree = Builder.VStack(
                filter,
                Builder.Text("2 of 9 nodes shown", 14f, theme.Palette.BodyText).HFixed(20),
                Field("Bench image", new TextInputState { Text = "Canonical:ubuntu-24_04-lts:server:latest" }, "Save"),
                Field("Root folder", new TextInputState { Placeholder = "A folder that holds the clones, such as C:/repos" }, "Add"),
                Field("Name", new TextInputState { Text = "Observatory" }, "Rename"))
            .WithGap(8f).Pad(12f).Bg(theme.Palette.PanelBg);

        var renderer = new RgbaImageRenderer((uint)W, (uint)H);
        renderer.Surface.Clear(theme.Palette.PanelBg);
        new Widget(renderer) { FontPath = FontPath }.Render(tree);
        return renderer.Surface;
    }

    [Fact] public void Dark() => CompareBaseline(Draw(ThemeOf(NotificationsRenderTests.Dark)), "over_neighbour_dark.png");
    [Fact] public void Light() => CompareBaseline(Draw(ThemeOf(NotificationsRenderTests.Light)), "over_neighbour_light.png");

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
        var diffCount = 0;
        for (var i = 0; i < baseline.Pixels.Length; i++)
        {
            var diff = Math.Abs(img.Pixels[i] - baseline.Pixels[i]);
            if (diff > 0) diffCount++;
            if (diff > maxDiff) maxDiff = diff;
        }

        if (maxDiff > 2)
        {
            var actualPath = Path.ChangeExtension(baselinePath, ".actual.png");
            PngWriter.Save(actualPath, img.Pixels, img.Width, img.Height);
            Assert.Fail($"Baseline mismatch for '{name}': {diffCount} pixels differ, max diff={maxDiff}. Actual saved to '{actualPath}'.");
        }
    }
}
