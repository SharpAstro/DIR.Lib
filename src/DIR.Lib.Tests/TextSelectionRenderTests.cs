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
/// The selection highlight drawn in pixels (DejaVu Sans), through <see cref="PixelWidgetBase{TSurface}.WithSelection"/>, the way a consumer
/// uses it (#426): a paragraph of one selectable run per word, wrapped over several lines, then a paragraph break and a second paragraph,
/// at a narrow and a wide width; and a two-column table whose second column holds one cell that wraps onto three lines. Each scene is dragged
/// over from its first glyph to its last. <c>DIR_LIB_UPDATE_BASELINES=1</c> with a filter on this class writes the baselines.
/// </summary>
public class TextSelectionRenderTests
{
    private const float NarrowW = 260f;
    private const float WideW = 520f;
    private const float TableW = 316f;
    private const float H = 230f;

    private static readonly bool UpdateBaselines = Environment.GetEnvironmentVariable("DIR_LIB_UPDATE_BASELINES") == "1";
    private static readonly string FontPath = Path.Combine(AppContext.BaseDirectory, "Fonts", "DejaVuSans.ttf");
    private static readonly string BaselineDir = Path.Combine(AppContext.BaseDirectory, "Baselines");
    private static readonly string SourceBaselineDir = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "Baselines");

    private const string First = "The selection paints one band for each visual line of a wrapped paragraph and never a patch for each word on it";
    private const string Second = "A second paragraph follows after a break, so the gap between the two stays open";

    private sealed class Widget(Renderer<RgbaImage> renderer, float width, UiPalette palette, Func<UiPalette, Node> scene) : PixelWidgetBase<RgbaImage>(renderer)
    {
        public void Render()
        {
            BeginFrame();
            SelectionPalette = palette;
            RenderLayout(WithSelection(scene(palette)), new RectF32(0, 0, width, H), FontPath, DesignScale.One);
        }
    }

    private static Node Words(string text, UiPalette p, float gap = 4f) =>
        Builder.WrapH([.. text.Split(' ').Select(w => Builder.Text(w, 14f, p.BodyText).Selectable())]).WithGap(gap).WithLineGap(6f).WStar();

    private static Node Paragraphs(UiPalette p) =>
        Builder.VStack(Words(First, p), Words(Second, p)).WithGap(22f).Pad(12f).Bg(p.PanelBg);

    private static Node Table(UiPalette p)
    {
        Node Cell(string t, float w) => Builder.Text(t, 14f, p.BodyText).Selectable().WFixed(w);
        Node Wrapped() => Builder.WrapH(Builder.Text("A cell that", 14f, p.BodyText).Selectable(), Builder.Text("wraps onto", 14f, p.BodyText).Selectable(),
            Builder.Text("two lines", 14f, p.BodyText).Selectable()).WithGap(4f).WithLineGap(6f).WFixed(170);
        return Builder.Grid(2,
                Cell("Mount", 110), Cell("EQ6-R Pro", 170),
                Cell("Camera", 110), Wrapped(),
                Cell("Filter wheel", 110), Cell("7 position", 170),
                Cell("Focuser", 110), Cell("Absolute", 170)).WithGaps(10f, 12f).Pad(12f).Bg(p.PanelBg);
    }

    private static RgbaImage Draw(UiPalette p, float width, Func<UiPalette, Node> scene)
    {
        var renderer = new RgbaImageRenderer((uint)width, (uint)H);
        renderer.Surface.Clear(p.PanelBg);
        var widget = new Widget(renderer, width, p, scene) { FontPath = FontPath };
        widget.Render();
        widget.Selection.HandleInput(new InputEvent.MouseDown(12.5f, 22f), (_, _) => true).ShouldBeTrue();
        widget.Selection.HandleInput(new InputEvent.MouseMove(width - 1f, H - 1f, MouseButton.Left), (_, _) => true);
        widget.Selection.HandleInput(new InputEvent.MouseUp(width - 1f, H - 1f), (_, _) => true);
        widget.Selection.HasSelection.ShouldBeTrue();
        renderer.Surface.Clear(p.PanelBg);
        widget.Render();
        return renderer.Surface;
    }

    [Fact] public void ParagraphWideDark() => CompareBaseline(Draw(NotificationsRenderTests.Dark, WideW, Paragraphs), "text_selection_paragraph_wide_dark.png");
    [Fact] public void ParagraphWideLight() => CompareBaseline(Draw(NotificationsRenderTests.Light, WideW, Paragraphs), "text_selection_paragraph_wide_light.png");
    [Fact] public void ParagraphNarrowDark() => CompareBaseline(Draw(NotificationsRenderTests.Dark, NarrowW, Paragraphs), "text_selection_paragraph_narrow_dark.png");
    [Fact] public void ParagraphNarrowLight() => CompareBaseline(Draw(NotificationsRenderTests.Light, NarrowW, Paragraphs), "text_selection_paragraph_narrow_light.png");
    [Fact] public void TableDark() => CompareBaseline(Draw(NotificationsRenderTests.Dark, TableW, Table), "text_selection_table_dark.png");
    [Fact] public void TableLight() => CompareBaseline(Draw(NotificationsRenderTests.Light, TableW, Table), "text_selection_table_light.png");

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
