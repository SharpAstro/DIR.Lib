using System;
using System.IO;
using DIR.Lib.Layout;
using SharpAstro.Png;
using Shouldly;
using Xunit;

namespace DIR.Lib.Tests;

/// <summary>
/// The tinted and lit <see cref="Builder.Button(string, ButtonKind, Action, UiTheme, IconKind?, bool, string?, string?, HitResult?)"/> kinds
/// drawn in pixels (<see cref="RgbaImageRenderer"/>, DejaVu Sans, a general-purpose UI face) beside a Standard and an Accent button: one row per
/// kind (Standard, Accent, Pass, Pending, Fail, Lit, a host-tinted style), one button per state (rest, hover, pressed, disabled), then a long merge
/// choice. Hover and pressed are the style's own declared fills laid as the background (the router's pointer is not needed to see them).
/// Baselines live in <c>Baselines/</c>; <c>DIR_LIB_UPDATE_BASELINES=1</c> with a filter on this class writes them; read each before keeping it.
/// </summary>
public class TintedButtonRenderTests
{
    private const float WideW = 560f;
    private const float NarrowW = 250f;
    private const float Pad = 12f;
    private const float Gap = 8f;
    private const string LongLabel = "Merge #1288: Replace CardsView.ChoicePill's own drawing with the themed button";

    private static readonly bool UpdateBaselines = Environment.GetEnvironmentVariable("DIR_LIB_UPDATE_BASELINES") == "1";
    private static readonly string FontPath = Path.Combine(AppContext.BaseDirectory, "Fonts", "DejaVuSans.ttf");
    private static readonly string BaselineDir = Path.Combine(AppContext.BaseDirectory, "Baselines");
    private static readonly string SourceBaselineDir = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "Baselines");

    private static UiTheme ThemeOf(UiPalette p) => new() { Palette = p, Metrics = new UiMetrics(14f, 6f, 28f, 24f, 28f) };

    private sealed class Widget(Renderer<RgbaImage> renderer, float w, float h) : PixelWidgetBase<RgbaImage>(renderer)
    {
        public void Render(Node root)
        {
            BeginFrame();
            RenderLayout(root, new RectF32(0, 0, w, h), FontPath, DesignScale.One);
        }
    }

    private static Node Pill(string label, ButtonStyle style, string state, UiTheme theme)
    {
        var button = Builder.Button(label, style, () => { }, theme, disabledReason: state == "disabled" ? "Not available yet" : null,
            hit: new HitResult.ButtonHit(label + state));
        return state switch
        {
            "hover" => button.Bg(style.HoverFill),
            "pressed" => button.Bg(style.PressedFill),
            _ => button,
        };
    }

    private static Node KindRow(string label, ButtonStyle style, UiTheme theme)
        => Builder.WrapH(Pill(label, style, "rest", theme), Pill(label, style, "hover", theme),
                Pill(label, style, "pressed", theme), Pill(label, style, "disabled", theme))
            .WithGap(Gap);

    private static RgbaImage Draw(UiTheme theme, float width)
    {
        var c = theme.Controls;
        var tinted = ButtonStyle.Tinted(new RGBAColor32(120, 90, 200, 255), new RGBAColor32(140, 110, 220, 255), theme.Palette, theme.Metrics);
        var tree = Builder.VStack(
                KindRow("Standard", c.Standard, theme),
                KindRow("Accent", c.Accent, theme),
                KindRow("Pass", c.PassOrDerived, theme),
                KindRow("Pending", c.PendingOrDerived, theme),
                KindRow("Fail", c.FailOrDerived, theme),
                KindRow("Lit", c.LitOrDerived, theme),
                KindRow("Tinted", tinted, theme),
                KindRow(LongLabel, c.PassOrDerived, theme))
            .WithGap(Gap).Pad(Pad).Bg(theme.Palette.PanelBg);

        var h = width >= WideW ? 388f : 712f;
        var renderer = new RgbaImageRenderer((uint)width, (uint)h);
        renderer.Surface.Clear(theme.Palette.PanelBg);
        var widget = new Widget(renderer, width, h) { FontPath = FontPath };
        widget.Render(tree);
        return renderer.Surface;
    }

    [Fact] public void DarkWide() => CompareBaseline(Draw(ThemeOf(NotificationsRenderTests.Dark), WideW), "tinted_button_dark_wide.png");
    [Fact] public void DarkNarrow() => CompareBaseline(Draw(ThemeOf(NotificationsRenderTests.Dark), NarrowW), "tinted_button_dark_narrow.png");
    [Fact] public void LightWide() => CompareBaseline(Draw(ThemeOf(NotificationsRenderTests.Light), WideW), "tinted_button_light_wide.png");
    [Fact] public void LightNarrow() => CompareBaseline(Draw(ThemeOf(NotificationsRenderTests.Light), NarrowW), "tinted_button_light_narrow.png");
    [Fact] public void OneHueWide() => CompareBaseline(Draw(ThemeOf(NotificationsRenderTests.OneHue), WideW), "tinted_button_onehue_wide.png");
    [Fact] public void OneHueNarrow() => CompareBaseline(Draw(ThemeOf(NotificationsRenderTests.OneHue), NarrowW), "tinted_button_onehue_narrow.png");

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
