using System;
using System.IO;
using DIR.Lib.Layout;
using SharpAstro.Png;
using Shouldly;
using Xunit;

namespace DIR.Lib.Tests;

/// <summary>
/// Issue #424's look: only <c>EmojiFontPath</c> set (DejaVu Sans text, Noto COLRv1 emoji) at 150 %. A content-sized
/// button "🗼 Ask" beside one with no emoji, the same in bold text, a chip, a long label cut in a fixed width and a
/// hovered link. <c>DIR_LIB_UPDATE_BASELINES=1</c> with a filter on this class writes the baselines; when
/// <c>PILOT_TEST_CAPTURE</c> names a folder the images are also written there, for looking at without touching the repo.
/// </summary>
public class EmojiLabelRenderTests
{
    private const float W = 440f;
    private const float H = 330f;
    private const float Zoom = 1.5f;
    private const string Tower = "\U0001F5FC";

    private static readonly bool UpdateBaselines = Environment.GetEnvironmentVariable("DIR_LIB_UPDATE_BASELINES") == "1";
    private static readonly string Fonts = Path.Combine(AppContext.BaseDirectory, "Fonts");
    private static readonly string FontPath = Path.Combine(Fonts, "DejaVuSans.ttf");
    private static readonly string BoldPath = Path.Combine(Fonts, "DejaVuSans-Bold.ttf");
    private static readonly string EmojiPath = Path.Combine(Fonts, "Noto-COLRv1.ttf");
    private static readonly string BaselineDir = Path.Combine(AppContext.BaseDirectory, "Baselines");
    private static readonly string SourceBaselineDir = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "Baselines");

    private static UiTheme ThemeOf(UiPalette p) => new() { Palette = p, Metrics = new UiMetrics(14f, 6f, 28f, 24f, 28f) };

    private sealed class Widget(Renderer<RgbaImage> renderer) : PixelWidgetBase<RgbaImage>(renderer)
    {
        public void Render(Node root)
        {
            BeginFrame();
            RenderLayout(root, new RectF32(0, 0, W, H), FontPath, new DesignScale(Zoom, Zoom));
        }
    }

    private static Node Row(string caption, UiTheme theme, params Node[] items)
        => Builder.HStack(
            [Builder.Text(caption, 11f, theme.Palette.DimText).WFixed(70f), .. items]).WithGap(8f);

    private static Node BoldPill(string label, UiTheme theme)
        => Builder.Text(label, 14f, theme.Palette.BodyText).Bold().Pad(6f).Bg(theme.Palette.HeaderBg);

    private static RgbaImage Draw(UiTheme theme)
    {
        static void Nop() { }
        static void NopMod(InputModifier _) { }
        var tree = Builder.VStack(
                Row("button", theme,
                    Builder.Button(Tower + " Ask", ButtonKind.Standard, Nop, theme, hit: new HitResult.ButtonHit("a")),
                    Builder.Button("Ask", ButtonKind.Standard, Nop, theme, hit: new HitResult.ButtonHit("b"))),
                Row("bold", theme, BoldPill(Tower + " Ask", theme), BoldPill("Ask", theme)),
                Row("chip", theme,
                    Builder.Chip(Tower + " Tower", true, NopMod, theme, hit: new HitResult.ButtonHit("c")),
                    Builder.Chip("Tower", false, NopMod, theme, hit: new HitResult.ButtonHit("d"))),
                Row("cut 110", theme,
                    Builder.Text(Tower + " Ask the tower about everything " + Tower, 14f, theme.Palette.BodyText).WFixed(110f)),
                Row("link", theme,
                    Builder.Hyperlink(Tower + " Ask the tower", Nop, theme, hit: new HitResult.LinkHit("https://example.org"))))
            .WithGap(10f).Pad(12f).Bg(theme.Palette.PanelBg);

        var renderer = new RgbaImageRenderer((uint)W, (uint)H);
        renderer.Surface.Clear(theme.Palette.PanelBg);
        // The pointer rests on the link's row so its underline shows (the link is the last row, near the bottom).
        new Widget(renderer)
        {
            FontPath = FontPath,
            EmojiFontPath = EmojiPath,
            Pointer = (140f, 255f),
            Ui = { BoldFontPath = BoldPath },
        }.Render(tree);
        return renderer.Surface;
    }

    [Fact] public void Dark() => CompareBaseline(Draw(ThemeOf(NotificationsRenderTests.Dark)), "emoji_label_dark.png");
    [Fact] public void Light() => CompareBaseline(Draw(ThemeOf(NotificationsRenderTests.Light)), "emoji_label_light.png");

    private static void CompareBaseline(RgbaImage img, string name)
    {
        if (Environment.GetEnvironmentVariable("PILOT_TEST_CAPTURE") is { Length: > 0 } capture)
        {
            Directory.CreateDirectory(capture);
            File.WriteAllBytes(Path.Combine(capture, name), PngWriter.Encode(img.Pixels, img.Width, img.Height));
        }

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
