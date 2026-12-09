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
/// <see cref="MarkdownStyle.OnCopy"/>: a Copy button at the top right of each fenced code block, shown while the
/// pointer is inside the block. Painted in memory through <see cref="RgbaImageRenderer"/> (DejaVu Sans); baselines
/// <c>markdown_copy_{light,dark}_{outside,inside,long_narrow,long_wide}.png</c>, written by
/// <c>DIR_LIB_UPDATE_BASELINES=1</c> with a filter on this class.
/// </summary>
public class MarkdownCopyButtonTests
{
    private const float H = 120f;
    private static readonly bool UpdateBaselines = Environment.GetEnvironmentVariable("DIR_LIB_UPDATE_BASELINES") == "1";
    private static readonly string FontPath = Path.Combine(AppContext.BaseDirectory, "Fonts", "DejaVuSans.ttf");
    private static readonly string BaselineDir = Path.Combine(AppContext.BaseDirectory, "Baselines");
    private static readonly string SourceBaselineDir = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "Baselines");

    private const string Short = "Run it:\n\n```bash\ndotnet build\n```\n";
    private const string Multi = "```\nif (x) {  \n\treturn 1;\t\n}\n```\n";
    private const string Long = "```sh\ndotnet test --project src/DIR.Lib.Tests -c Release --no-build --filter-class '*MarkdownCopyButtonTests'\n```\n";

    private static readonly MarkdownStyle Dark = new();
    private static readonly MarkdownStyle Light = new()
    {
        Text = new(0x24, 0x29, 0x2f, 0xff), Strong = new(0x10, 0x14, 0x18, 0xff), Code = new(0x1a, 0x7f, 0x37, 0xff),
        CodeBackground = new(0xf0, 0xf2, 0xf5, 0xff), Muted = new(0x57, 0x60, 0x6a, 0xff), Link = new(0x09, 0x69, 0xda, 0xff),
    };
    private static readonly RGBAColor32 DarkPaper = new(0x12, 0x13, 0x18, 0xff);
    private static readonly RGBAColor32 LightPaper = new(0xff, 0xff, 0xff, 0xff);

    private sealed class Widget(Renderer<RgbaImage> renderer, float width) : PixelWidgetBase<RgbaImage>(renderer)
    {
        public void Render(Node root) { BeginFrame(); RenderLayout(root, new RectF32(0, 0, width, H), FontPath, DesignScale.One); }
    }

    private sealed class Rig
    {
        public readonly RgbaImageRenderer Renderer;
        public readonly Widget Widget;
        public readonly InputRouter Router;
        public readonly float Width;
        private readonly Func<Node> _build;
        private readonly RGBAColor32 _paper;

        public Rig(string source, MarkdownStyle style, float width, Action<string>? onCopy)
        {
            Width = width;
            _paper = style.CodeBackground.Luminance > 0x80 ? LightPaper : DarkPaper;
            _build = () => Builder.Markdown(source, style with { OnCopy = onCopy });
            Renderer = new((uint)width, (uint)H);
            Widget = new Widget(Renderer, width) { FontPath = FontPath };
            Router = new InputRouter(Widget.Ui, new BackgroundTaskTracker(), static () => { }) { Widgets = () => [Widget] };
            Paint();
        }

        public void Paint()
        {
            Renderer.Surface.Clear(_paper);
            Widget.Render(_build());
            Router.AfterPaint();
        }

        public void MoveTo(float x, float y) { Router.Handle(new InputEvent.MouseMove(x, y)); Paint(); }

        public void Click(float x, float y)
        {
            Router.Handle(new InputEvent.MouseDown(x, y, MouseButton.Left, InputModifier.None, 1));
            Router.Handle(new InputEvent.MouseUp(x, y, MouseButton.Left, InputModifier.None));
        }

        public IReadOnlyList<ArrangedNode<float>> Arrange()
            => Engine.Arrange(_build(), new Rect<float>(0, 0, Width, H), new PixelMeasureContext<RgbaImage>(new RgbaImageRenderer((uint)Width, (uint)H), FontPath));
    }

    private static bool IsCopy(ArrangedNode<float> n) => n.Node is Node.Leaf { Content: Content.Icon { Kind: IconKind.Copy } };
    private static bool IsMonoText(ArrangedNode<float> n) => n.Node is Node.Leaf { Content: Content.Text { Face: TextFace.Mono } };
    private static (float X, float Y) Centre(Rect<float> r) => (r.X + r.Width / 2f, r.Y + r.Height / 2f);

    [Fact]
    public void NullOnCopyDrawsNoButtonAndChangesNothing()
    {
        var rig = new Rig(Short, Dark, 300f, null);
        var plain = rig.Arrange();
        plain.Any(IsCopy).ShouldBeFalse();
        var baseline = Engine.Arrange(Builder.Markdown(Short, Dark), new Rect<float>(0, 0, 300f, H),
            new PixelMeasureContext<RgbaImage>(new RgbaImageRenderer(300, (uint)H), FontPath));
        plain.Select(n => n.Bounds).ShouldBe(baseline.Select(n => n.Bounds));
        rig.Widget.GetRegisteredRegions().ShouldBeEmpty();
    }

    [Theory]
    [InlineData(Short, "dotnet build")]
    [InlineData(Multi, "if (x) {  \n\treturn 1;\t\n}")]
    public void PressingCopyPassesTheFencedTextExactly(string source, string expected)
    {
        var got = new List<string>();
        var rig = new Rig(source, Dark, 300f, got.Add);
        var (x, y) = Centre(rig.Arrange().Single(IsCopy).Bounds);

        rig.Click(x, y);
        got.ShouldBeEmpty("hidden at rest, so a press reaches no button");

        rig.MoveTo(20f, y);
        rig.Click(x, y);
        got.ShouldBe([expected]);
    }

    [Fact]
    public void ShowingTheButtonMovesNothing()
    {
        var rig = new Rig(Short, Dark, 300f, _ => { });
        var rest = rig.Arrange().Select(n => n.Bounds).ToList();
        var (_, y) = Centre(rig.Arrange().Single(IsCopy).Bounds);
        rig.MoveTo(20f, y);
        rig.Arrange().Select(n => n.Bounds).ShouldBe(rest);
    }

    [Theory]
    [InlineData(220f)]
    [InlineData(520f)]
    public void ALongCommandStopsBeforeTheButton(float width)
    {
        var arranged = new Rig(Long, Dark, width, _ => { }).Arrange();
        var button = arranged.Single(IsCopy).Bounds;
        var line = arranged.Single(IsMonoText).Bounds;
        (line.X + line.Width).ShouldBeLessThanOrEqualTo(button.X, "the line is cut before the reserve, never under the button");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheIconReaches3To1OnTheBlockAndOnItsHoverFill(bool light)
    {
        var style = light ? Light : Dark;
        var ink = style.CopyInk;
        RGBAColor32.ContrastRatio(ink, style.CodeBackground).ShouldBeGreaterThanOrEqualTo(3f);
        RGBAColor32.ContrastRatio(ink, style.CopyHoverFill).ShouldBeGreaterThanOrEqualTo(3f);
    }

    private static void Baselines(string theme, MarkdownStyle style)
    {
        var rig = new Rig(Short, style, 300f, _ => { });
        CompareBaseline(rig.Renderer.Surface, $"markdown_copy_{theme}_outside.png");
        rig.MoveTo(20f, Centre(rig.Arrange().Single(IsCopy).Bounds).Y);
        CompareBaseline(rig.Renderer.Surface, $"markdown_copy_{theme}_inside.png");

        foreach (var (name, width) in new[] { ("narrow", 220f), ("wide", 520f) })
        {
            var longRig = new Rig(Long, style, width, _ => { });
            longRig.MoveTo(20f, Centre(longRig.Arrange().Single(IsCopy).Bounds).Y);
            CompareBaseline(longRig.Renderer.Surface, $"markdown_copy_{theme}_long_{name}.png");
        }
    }

    [Fact] public void DarkBaselines() => Baselines("dark", Dark);
    [Fact] public void LightBaselines() => Baselines("light", Light);

    // Presses the button at motion time t0 with the pointer inside the block, then paints at `at`.
    private static Rig Pressed(MarkdownStyle style, long t0, out List<string> got)
    {
        var copied = new List<string>();
        got = copied;
        var rig = new Rig(Short, style, 300f, copied.Add);
        rig.Widget.Ui.MotionMilliseconds = t0;
        var (x, y) = Centre(rig.Arrange().Single(IsCopy).Bounds);
        rig.MoveTo(20f, y);
        rig.Click(x, y);
        return rig;
    }

    [Fact]
    public void AfterAPressCopiedShowsUntilItExpiresAndTheIconReturns()
    {
        var rig = Pressed(Dark, 1000, out var got);
        got.ShouldBe(["dotnet build"]);
        var (_, y) = Centre(rig.Arrange().Single(IsCopy).Bounds);

        rig.Widget.Ui.MotionMilliseconds = 1000;
        rig.Paint();
        rig.Widget.Ui.IsMoving.ShouldBeTrue("the confirmation shows");

        // The pointer leaves the block: the confirmation stays until it expires.
        rig.Widget.Ui.MotionMilliseconds = 1700;
        rig.Router.Handle(new InputEvent.MouseMove(290f, H - 2f));
        rig.Paint();
        rig.Widget.Ui.IsMoving.ShouldBeTrue("still shown with the pointer outside, until it expires");

        rig.Widget.Ui.MotionMilliseconds = 1000 + MarkdownStyle.CopiedMilliseconds;
        rig.Paint();
        rig.Widget.Ui.IsMoving.ShouldBeFalse("expired: nothing moves, an idle window costs no frames");

        rig.MoveTo(20f, y);
        rig.Widget.Ui.IsMoving.ShouldBeFalse();
    }

    [Fact]
    public void WithoutAMovingClockTheConfirmationLandsAtOnce()
    {
        var rig = Pressed(Dark, 1000, out _);
        rig.Paint();
        rig.Widget.Ui.IsMoving.ShouldBeTrue();
        rig.Paint();
        rig.Widget.Ui.IsMoving.ShouldBeFalse("a later cycle on an unmoved clock ends it, as a knob lands");
    }

    [Fact]
    public void TheButtonAndEveryTextBoundAreTheSameInBothStates()
    {
        var rig = Pressed(Dark, 1000, out _);
        var icon = rig.Arrange().Select(n => n.Bounds).ToList();
        rig.Paint();
        rig.Arrange().Select(n => n.Bounds).ShouldBe(icon, "arrangement never reads the confirmation");

        var style = Dark;
        var measured = new RgbaImageRenderer(300, (uint)H);
        var word = measured.MeasureText("Copied", FontPath, style.CopiedFontSize * 1f);
        word.Width.ShouldBeLessThan(style.CopyButtonWidth, "the word fits the reserved button");
        style.CopyButtonWidth.ShouldBeGreaterThanOrEqualTo(MarkdownStyle.CopyButtonSize);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CopiedReaches4To1OnTheBlockAndOnItsHoverFill(bool light)
    {
        var style = light ? Light : Dark;
        RGBAColor32.ContrastRatio(style.CopiedInk, style.CodeBackground).ShouldBeGreaterThanOrEqualTo(4.5f);
        RGBAColor32.ContrastRatio(style.CopiedInk, style.CopyHoverFill).ShouldBeGreaterThanOrEqualTo(4.5f);
    }

    private static void CopiedBaseline(string theme, MarkdownStyle style)
    {
        var rig = Pressed(style, 1000, out _);
        rig.Paint();
        CompareBaseline(rig.Renderer.Surface, $"markdown_copy_{theme}_copied.png");
    }

    [Fact] public void DarkCopiedBaseline() => CopiedBaseline("dark", Dark);
    [Fact] public void LightCopiedBaseline() => CopiedBaseline("light", Light);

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
        for (var i = 0; i < baseline.Pixels.Length; i++) maxDiff = Math.Max(maxDiff, Math.Abs(img.Pixels[i] - baseline.Pixels[i]));
        if (maxDiff > 2)
        {
            PngWriter.Save(Path.ChangeExtension(baselinePath, ".actual.png"), img.Pixels, img.Width, img.Height);
            Assert.Fail($"Baseline mismatch for '{name}': max diff={maxDiff}.");
        }
    }
}
