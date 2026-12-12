using System;
using System.IO;
using DIR.Lib.Layout;
using SharpAstro.Png;
using Shouldly;
using Xunit;

namespace DIR.Lib.Tests;

/// <summary>
/// The fixed-width Standard <see cref="Builder.Button(string, ButtonKind, Action, UiTheme, IconKind?, bool, string?, string?, HitResult?, float?, bool)"/>
/// drawn in pixels (DejaVu Sans) at 100 and 160 design units: the old way (<c>.WFixed(w)</c>, label at the start) beside the new way
/// (<c>width: w</c>, label centred), then an icon plus opens chevron, a long label that ends in an ellipsis, a disabled button, and a fill button.
/// These are issue #410's before and after captures. <c>DIR_LIB_UPDATE_BASELINES=1</c> with a filter on this class writes the baselines.
/// </summary>
public class ButtonWidthRenderTests
{
    private const float W = 420f;
    private const float H = 330f;
    private const float Pad = 12f;
    private const float Gap = 8f;
    private const float LabelW = 120f;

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

    private static Node Row(string caption, Node button, UiTheme theme)
        => Builder.HStack(Builder.Text(caption, 12f, theme.Palette.DimText).WFixed(LabelW), button).WithGap(Gap);

    private static RgbaImage Draw(UiTheme theme)
    {
        static void Nop() { }
        var tree = Builder.VStack(
                Row("before 100", Builder.Button("Refresh", ButtonKind.Standard, Nop, theme, hit: new HitResult.ButtonHit("b100")).WFixed(100), theme),
                Row("after 100", Builder.Button("Refresh", ButtonKind.Standard, Nop, theme, hit: new HitResult.ButtonHit("a100"), width: 100), theme),
                Row("before 160", Builder.Button("Refresh", ButtonKind.Standard, Nop, theme, hit: new HitResult.ButtonHit("b160")).WFixed(160), theme),
                Row("after 160", Builder.Button("Refresh", ButtonKind.Standard, Nop, theme, hit: new HitResult.ButtonHit("a160"), width: 160), theme),
                Row("icon + opens 160", Builder.Button("Refresh", ButtonKind.Standard, Nop, theme, IconKind.Refresh, opens: true, hit: new HitResult.ButtonHit("io"), width: 160), theme),
                Row("long label 160", Builder.Button("Refresh the whole pull request list now", ButtonKind.Standard, Nop, theme, hit: new HitResult.ButtonHit("long"), width: 160), theme),
                Row("disabled 160", Builder.Button("Refresh", ButtonKind.Standard, Nop, theme, disabledReason: "Not available yet", hit: new HitResult.ButtonHit("dis"), width: 160), theme),
                Row("fill (row 356)", Builder.Button("Refresh", ButtonKind.Standard, Nop, theme, hit: new HitResult.ButtonHit("fill"), fill: true), theme).WFixed(W - 2 * Pad - 40))
            .WithGap(Gap).Pad(Pad).Bg(theme.Palette.PanelBg);

        var renderer = new RgbaImageRenderer((uint)W, (uint)H);
        renderer.Surface.Clear(theme.Palette.PanelBg);
        new Widget(renderer) { FontPath = FontPath }.Render(tree);
        return renderer.Surface;
    }

    [Fact] public void Dark() => CompareBaseline(Draw(ThemeOf(NotificationsRenderTests.Dark)), "button_width_dark.png");
    [Fact] public void Light() => CompareBaseline(Draw(ThemeOf(NotificationsRenderTests.Light)), "button_width_light.png");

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
