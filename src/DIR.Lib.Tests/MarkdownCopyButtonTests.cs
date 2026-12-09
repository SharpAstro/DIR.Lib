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
    public void NullOnCopyDrawsNoButtonAndRegistersNothing()
    {
        // The no-change guarantee itself (the tree is the pre-change one) is pinned by LayoutMarkdownTests, which pass unchanged.
        var rig = new Rig(Short, Dark, 300f, null);
        rig.Arrange().Any(IsCopy).ShouldBeFalse();
        rig.MoveTo(20f, 60f);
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

    // Whether every pixel outside `skip` is the same in both images.
    private static bool SameOutside(RgbaImage a, RgbaImage b, Rect<float> skip)
    {
        for (var y = 0; y < a.Height; y++)
        {
            for (var x = 0; x < a.Width; x++)
            {
                if (x >= (int)skip.X - 1 && x <= (int)(skip.X + skip.Width) + 1 && y >= (int)skip.Y - 1 && y <= (int)(skip.Y + skip.Height) + 1) continue;
                var i = (y * (int)a.Width + x) * 4;
                for (var c = 0; c < 4; c++) if (a.Pixels[i + c] != b.Pixels[i + c]) return false;
            }
        }
        return true;
    }

    private static RgbaImage Snapshot(Rig rig) => new(rig.Renderer.Surface.Width, rig.Renderer.Surface.Height, (byte[])rig.Renderer.Surface.Pixels.Clone());

    [Fact]
    public void ShowingTheButtonAndItsCopiedStateMoveNothingElse()
    {
        var copied = new List<string>();
        var rig = new Rig(Short, Dark, 300f, copied.Add);
        var button = rig.Arrange().Single(IsCopy).Bounds;
        var (x, y) = Centre(button);
        var outside = Snapshot(rig);

        rig.MoveTo(20f, y);
        var inside = Snapshot(rig);
        SameOutside(outside, inside, button).ShouldBeTrue("the pointer entering the block changes only the button's rect");
        SameOutside(outside, inside, new Rect<float>(0, 0, 0, 0)).ShouldBeFalse("the button does appear");

        rig.Click(x, y);
        rig.Paint();
        var confirmed = Snapshot(rig);
        SameOutside(inside, confirmed, button).ShouldBeTrue("Copied replaces the icon in the same rect and moves nothing else, text included");
        SameOutside(inside, confirmed, new Rect<float>(0, 0, 0, 0)).ShouldBeFalse("the word does appear");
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

    /// <summary>One cell per character and one row per line, 8 x 16 design units a cell, so the reserve is a few columns wide.</summary>
    private sealed class CellGridCtx : IMeasureContext<int>
    {
        public Size<int> MeasureText(ReadOnlySpan<char> text, float fontSize) => new(text.Length, 1);
        public int ToSurface(float designUnits) => (int)MathF.Round(designUnits / 8f);
        public int ToSurfaceX(float designUnits) => (int)MathF.Round(designUnits / 8f);
        public int ToSurfaceY(float designUnits) => (int)MathF.Round(designUnits / 16f);
        public bool IsCellGrid => true;
    }

    private static (int Block, int Line) CellWidths(Action<string>? onCopy)
    {
        var tree = Builder.Markdown(Long, Dark with { OnCopy = onCopy });
        var arranged = Engine.Arrange(tree, new Rect<int>(0, 0, 60, 20), new CellGridCtx());
        var line = arranged.First(n => n.Node is Node.Leaf { Content: Content.Text { Face: TextFace.Mono } });
        // The block is the node that paints the code background, not arranged[0] (the whole page, always 60 wide) and not
        // the line stack inside it, which sits inside the block's padding.
        var block = arranged.Single(n => n.Node.Background == Dark.CodeBackground);
        return (block.Bounds.Width, line.Bounds.Width);
    }

    [Fact]
    public void OnACellGridTheCopyReserveTakesNoColumn()
    {
        var without = CellWidths(null);
        var with = CellWidths(_ => { });
        without.Line.ShouldBeGreaterThan(0);
        with.Line.ShouldBe(without.Line, "the code line is as wide as without OnCopy");
        with.Block.ShouldBe(without.Block, "the code block is as wide as without OnCopy");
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
    public void TheReservedButtonIsWideEnoughForCopied()
    {
        var style = Dark;
        var measured = new RgbaImageRenderer(300, (uint)H);
        var word = measured.MeasureText("Copied", FontPath, style.CopiedFontSize * 1f);
        word.Width.ShouldBeLessThan(style.CopyButtonWidth, "the word fits the reserved button");
        style.CopyButtonWidth.ShouldBeGreaterThanOrEqualTo(MarkdownStyle.CopyButtonSize);
    }

    [Fact]
    public void TheConfirmationIsTimedFromThePaintThatShowsItNotFromTheClick()
    {
        // The host sets the clock once per committed frame, so at the click it can be long stale.
        var rig = Pressed(Dark, 1000, out _);
        rig.Widget.Ui.MotionMilliseconds = 5000;
        rig.Paint();
        rig.Widget.Ui.IsMoving.ShouldBeTrue("shown from the first paint after the press, whatever the clock said at the click");

        rig.Widget.Ui.MotionMilliseconds = 5000 + MarkdownStyle.CopiedMilliseconds - 1;
        rig.Paint();
        rig.Widget.Ui.IsMoving.ShouldBeTrue();

        rig.Widget.Ui.MotionMilliseconds = 5000 + MarkdownStyle.CopiedMilliseconds;
        rig.Paint();
        rig.Widget.Ui.IsMoving.ShouldBeFalse("ends CopiedMilliseconds after it first showed");
    }

    [Fact]
    public void PressingCopyInOneOfTwoIdenticalBlocksConfirmsOnlyThatOne()
    {
        const string Twice = "```\nmake\n```\n\n```\nmake\n```\n";
        var got = new List<string>();
        var rig = new Rig(Twice, Dark, 300f, got.Add);
        var buttons = rig.Arrange().Where(IsCopy).Select(n => n.Bounds).ToList();
        buttons.Count.ShouldBe(2);
        var rest = Snapshot(rig);

        var (x, y) = Centre(buttons[0]);
        rig.MoveTo(20f, y);
        rig.Click(x, y);
        got.ShouldBe(["make"]);
        rig.Paint();
        rig.Widget.GetRegisteredRegions().Count(r => r.Result is HitResult.ButtonHit b && b.Action.StartsWith("markdown-copy:", StringComparison.Ordinal))
            .ShouldBe(1, "the other block's button is hidden and registers no region");
        SameOutside(rest, Snapshot(rig), buttons[0]).ShouldBeTrue("the second block paints nothing of the confirmation");
    }

    [Fact]
    public void AConfirmationForABlockThatIsGoneIsForgotten()
    {
        var rig = Pressed(Dark, 1000, out _);
        rig.Paint();
        // Painted a whole cycle without the block: its entry is dropped, so the same block coming back is not confirming.
        rig.Widget.Render(Builder.Spacer());
        rig.Widget.Render(Builder.Spacer());
        rig.Renderer.Surface.Clear(DarkPaper);
        rig.Widget.Ui.MotionMilliseconds = 1001;
        rig.Paint();
        rig.Widget.Ui.IsMoving.ShouldBeFalse();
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
