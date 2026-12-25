using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DIR.Lib.Layout;
using Shouldly;
using Xunit;

namespace DIR.Lib.Tests;

/// <summary>
/// A button as wide as its label shows the whole label, whatever size it is drawn at: tianwen's atlas showed "-1d  -…  -1…" for its steps back in time, with
/// half the strip empty beside them.
/// </summary>
public class ButtonLabelIsWholeTests(ITestOutputHelper output)
{
    private static readonly string FontPath = Path.Combine(AppContext.BaseDirectory, "Fonts", "DejaVuSans.ttf");
    private static readonly UiTheme Theme = new() { Palette = NotificationsRenderTests.Dark, Metrics = new UiMetrics(14f, 6f, 28f, 24f, 28f) };
    private static readonly string[] Labels = ["-1d", "-1h", "-10m", "+10m", "+1h", "+1d", "Now", "Goto", "Cancel", "Refresh", "View in Planner", "100%"];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AButtonAsWideAsItsLabelNeverCutsIt(bool isInAGroup)
    {
        var renderer = new RgbaImageRenderer(16, 16);
        var cut = new List<string>();
        var asked = 0;
        for (var step = 0; step <= 200; step++)
        {
            var scale = 1f + step * 0.01f;
            var ctx = new PixelMeasureContext<RgbaImage>(renderer, FontPath, scale);
            foreach (var row in isInAGroup ? [Labels] : Labels.Select(label => new[] { label }))
            {
                Node[] buttons = [.. row.Select(label => Builder.Button(label, ButtonKind.Subtle, () => { }, Theme).WAuto())];
                var tree = Builder.HStack(Builder.Spacer().WStar(), Builder.HStack(buttons).WithGap(2f).CrossCenter()).Stretch();
                string[] shown = [.. Engine.Arrange(tree, new Rect<float>(0, 0, 4000f, 200f), ctx)
                    .Select(n => n.Node is Node.Leaf { Content: Content.Text text } ? text.Value : null).OfType<string>()];
                shown.Length.ShouldBe(row.Length, "premise: one text for each button");
                asked += row.Length;
                cut.AddRange(row.Zip(shown).Where(p => p.First != p.Second).Select(p => $"{p.First} as {p.Second} at {scale:0.00}"));
            }
        }

        output.WriteLine($"{cut.Count} of {asked} cut: {string.Join(", ", cut.Take(24))}");
        cut.ShouldBeEmpty();
    }

    /// <summary>The same for a plain text that takes what its padded box leaves it, which the painter fits, not the engine.</summary>
    [Fact]
    public void ATextInABoxMadeForItIsNeverCut()
    {
        var renderer = new RgbaImageRenderer(16, 16);
        var cut = new List<string>();
        var asked = 0;
        for (var step = 0; step <= 200; step++)
        {
            var scale = 1f + step * 0.01f;
            var ctx = new PixelMeasureContext<RgbaImage>(renderer, FontPath, scale);
            foreach (var label in Labels)
            {
                var box = Builder.HStack(Builder.Text(label, 14f, Theme.Palette.BodyText, trim: TextTrim.End).WStarUpToContent()).PadX(6f).WAuto();
                var arranged = Engine.Arrange(Builder.HStack(Builder.Spacer().WStar(), box).Stretch(), new Rect<float>(0, 0, 4000f, 200f), ctx)
                    .Single(n => n.Node is Node.Leaf { Content: Content.Text });
                asked++;
                var (shown, _) = TextFit.ForLayoutRect(renderer, label, FontPath, null, null, 14f * scale, arranged.Bounds.Width, TextTrim.End, zeroIsNoRoom: true);
                if (shown != label)
                {
                    cut.Add($"{label} as {shown} at {scale:0.00}");
                }
            }
        }

        output.WriteLine($"{cut.Count} of {asked} cut: {string.Join(", ", cut.Take(24))}");
        cut.ShouldBeEmpty();
    }

    /// <summary>A control with a narrow form keeps its words in a box made for the full one: the same rounding chose the icon-only form, with no ellipsis.</summary>
    [Theory]
    [InlineData("segmented")]
    [InlineData("segmented accent")]
    [InlineData("icon toggle")]
    public void AControlInABoxMadeForItKeepsItsWords(string kind)
    {
        var renderer = new RgbaImageRenderer(16, 16);
        var lost = new List<string>();
        for (var step = 0; step <= 200; step++)
        {
            var scale = 1f + step * 0.01f;
            var ctx = new PixelMeasureContext<RgbaImage>(renderer, FontPath, scale);
            ButtonGroupOption<int>[] options = [new(0, "In play", IconKind.OpenInPage), new(1, "Everything", IconKind.CompareOverlay), new(2, "Mine", IconKind.CompareSlider)];
            var (control, words) = kind switch
            {
                "icon toggle" => (Builder.IconToggle(IconKind.Pin, false, _ => { }, Theme, "Pin this page", word: "Pin"), 1),
                _ => (Builder.Segmented<int>(options, 1, _ => { }, Theme, new ListCursor(), "m",
                    kind == "segmented accent" ? SegmentedLook.Accent : SegmentedLook.Neutral), options.Length),
            };
            var box = Builder.HStack(control).PadX(6f).WAuto();
            var shown = Engine.Arrange(Builder.HStack(Builder.Spacer().WStar(), box).Stretch(), new Rect<float>(0, 0, 4000f, 200f), ctx)
                .Count(n => n.Node is Node.Leaf { Content: Content.Text });
            if (shown != words)
            {
                lost.Add($"{shown} of {words} words at {scale:0.00}");
            }
        }

        output.WriteLine($"{lost.Count} of 201 sizes lost words: {string.Join(", ", lost.Take(24))}");
        lost.ShouldBeEmpty();
    }
}
