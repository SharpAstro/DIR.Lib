using DIR.Lib.Layout;
using DIR.Lib.Prototyping;
using SharpAstro.Png;
using Shouldly;

namespace DIR.Lib.Tests;

/// <summary>
/// The prototype <c>image</c> kind: the source rules Load enforces, each problem Check reports at its JSON path, the
/// sizing and fit rules, the click, and a baseline of an SVG, a PNG and an APNG's first frame in a dark and a light
/// palette. Set DIR_LIB_UPDATE_BASELINES=1 (with a filter on this class) to write the baselines and the fixtures.
/// </summary>
public sealed class PrototypeImageTests : IDisposable
{
    private static readonly string FontPath = Path.Combine(AppContext.BaseDirectory, "Fonts", "DejaVuSans.ttf");
    private static readonly string BaselineDir = Path.Combine(AppContext.BaseDirectory, "Baselines");
    private static readonly string SourceBaselineDir = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "Baselines");
    private static readonly string SourceArtDir = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "Fixtures", "Prototype", "art");
    private static readonly bool Update = Environment.GetEnvironmentVariable("DIR_LIB_UPDATE_BASELINES") == "1";

    private static readonly UiTheme Light = new() { Palette = NotificationsRenderTests.Light, Metrics = Prototype.DefaultTheme.Metrics };

    // A scratch folder for the files a test makes to be wrong; removed with the test.
    private readonly string _scratch = Path.Combine(Path.GetTempPath(), "dirlib-image-" + Guid.NewGuid().ToString("N"));

    public PrototypeImageTests() => Directory.CreateDirectory(_scratch);

    public void Dispose()
    {
        try { Directory.Delete(_scratch, recursive: true); } catch (IOException) { }
    }

    private static string OneImage(string props, int w = 200, int h = 120)
        => $$"""
            { "width": {{w}}, "height": {{h}}, "entry": "s", "screens": [ { "id": "s", "root": {
              "kind": "vstack", "padding": 16, "background": "ContentBg", "children": [ { "kind": "image", {{props}} } ] } } ] }
            """;

    private static PrototypeDocument Load(string json)
    {
        var result = Prototype.Load(json);
        result.Problems.ShouldBeEmpty();
        return result.Document!;
    }

    private static PrototypeProblem[] LoadProblems(string json) => [.. Prototype.Load(json).Problems];

    // ---- the committed fixtures ----

    [Fact]
    public void TheCommittedFixturesAreWhatTheGeneratorMakes()
    {
        var files = new (string Name, byte[] Bytes)[]
        {
            ("cat.svg", System.Text.Encoding.UTF8.GetBytes(PrototypeImageFixtures.SvgText)),
            ("cat.png", PrototypeImageFixtures.StillPng()),
            ("blink.apng.png", PrototypeImageFixtures.AnimatedPng()),
        };
        foreach (var (name, bytes) in files)
        {
            if (Update)
            {
                Directory.CreateDirectory(SourceArtDir);
                Directory.CreateDirectory(Path.Combine(PrototypeImageFixtures.Folder, "art"));
                File.WriteAllBytes(Path.Combine(SourceArtDir, name), bytes);
                File.WriteAllBytes(Path.Combine(PrototypeImageFixtures.Folder, "art", name), bytes);
                continue;
            }
            var path = Path.Combine(PrototypeImageFixtures.Folder, "art", name);
            File.Exists(path).ShouldBeTrue($"Fixture '{name}' is missing; generate it with DIR_LIB_UPDATE_BASELINES=1.");
            File.ReadAllBytes(path).ShouldBe(bytes, $"Fixture '{name}' differs from what PrototypeImageFixtures makes.");
            bytes.Length.ShouldBeLessThan(4096);
        }
    }

    [Fact]
    public void TheAnimatedFixtureHasThreeDistinctFrames()
    {
        var frames = PngReader.DecodeFrames(PrototypeImageFixtures.AnimatedPng()).Frames;
        frames.Count.ShouldBe(3);
        frames.Select(f => (f.Rgba[0], f.Rgba[1], f.Rgba[2])).ShouldBe([((byte)255, (byte)0, (byte)0), ((byte)0, (byte)255, (byte)0), ((byte)0, (byte)0, (byte)255)]);
    }

    // ---- Load: the string only ----

    [Fact]
    public void ImageIsAKindWithItsProperties()
    {
        var kind = PrototypeVocabulary.Kinds["image"];
        kind.Properties.Single(p => p.Name == "source").Required.ShouldBeTrue();
        kind.Properties.Single(p => p.Name == "fit").Values.ShouldBe(["contain", "cover", "stretch"]);
        kind.MaxChildren.ShouldBe(0);
    }

    [Theory]
    [InlineData("/etc/cat.png", "absolute")]
    [InlineData("\\\\\\\\server\\\\share\\\\cat.png", "absolute")]
    [InlineData("C:\\\\art\\\\cat.png", "drive")]
    [InlineData("../cat.png", "leaves")]
    [InlineData("art/../../cat.png", "leaves")]
    [InlineData("https://example.com/cat.png", "URL")]
    [InlineData("data:image/png;base64,AAAA", "URL")]
    [InlineData("art/cat.gif", ".gif")]
    [InlineData("art/cat", "no extension")]
    public void LoadRefusesASourceThatIsNotARelativeSvgOrPngPath(string source, string saying)
    {
        var problems = LoadProblems(OneImage($"\"source\": \"{source}\""));
        var problem = problems.ShouldHaveSingleItem();
        problem.Path.ShouldBe("$.screens[0].root.children[0].source");
        problem.Message.ShouldContain(saying);
    }

    [Theory]
    [InlineData("art/cat.svg")]
    [InlineData("art/CAT.PNG")]
    [InlineData("./art/cat.png")]
    [InlineData("art/sub/../cat.png")]
    [InlineData("art\\cat.png")]
    public void LoadAcceptsASourceInsideTheFolder(string source)
        => Load(OneImage($"\"source\": \"{source.Replace("\\", "\\\\")}\""));

    [Fact]
    public void LoadNeedsASource()
        => LoadProblems(OneImage("\"width\": 10")).ShouldContain(p => p.Path.EndsWith(".source") && p.Message.StartsWith("missing"));

    [Fact]
    public void LoadRefusesAFitThatIsNotOneOfTheThree()
        => LoadProblems(OneImage("\"source\": \"art/cat.png\", \"fit\": \"zoom\"")).ShouldHaveSingleItem().Path.ShouldEndWith(".fit");

    // ---- CheckImages: each problem at the node's JSON path ----

    private PrototypeProblem CheckOne(string source, PrototypeAssets? assets = null)
    {
        var doc = Load(OneImage($"\"source\": \"{source}\""));
        return Prototype.CheckImages(doc, assets ?? new PrototypeAssets(_scratch)).ShouldHaveSingleItem();
    }

    [Fact]
    public void CheckPassesTheFixtures()
    {
        var assets = new PrototypeAssets(PrototypeImageFixtures.Folder);
        foreach (var source in new[] { "art/cat.svg", "art/cat.png", "art/blink.apng.png" })
            Prototype.CheckImages(Load(OneImage($"\"source\": \"{source}\"")), assets).ShouldBeEmpty(source);
    }

    [Fact]
    public void CheckSaysAMissingFileIsMissing()
    {
        var p = CheckOne("art/nope.png");
        p.Path.ShouldBe("$.screens[0].root.children[0].source");
        p.Message.ShouldContain("does not exist");
    }

    [Fact]
    public void CheckSaysAFolderIsNotAFile()
    {
        Directory.CreateDirectory(Path.Combine(_scratch, "dir.png"));
        CheckOne("dir.png").Message.ShouldContain("is a folder");
    }

    [Fact]
    public void CheckSaysBytesThatAreNotAPngCannotBeDecoded()
    {
        File.WriteAllBytes(Path.Combine(_scratch, "bad.png"), [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23, 24, 25, 26, 27, 28, 29, 30, 31, 32, 33, 34, 35]);
        CheckOne("bad.png").Message.ShouldContain("not a PNG");
    }

    [Fact]
    public void CheckSaysTextThatIsNotAnSvgCannotBeDecoded()
    {
        File.WriteAllText(Path.Combine(_scratch, "bad.svg"), "this is not a drawing");
        CheckOne("bad.svg").Message.ShouldContain("not an SVG");
    }

    [Fact]
    public void CheckSaysAFileOver2MbIsTooBig()
    {
        File.WriteAllBytes(Path.Combine(_scratch, "big.png"), new byte[PrototypeAssets.MaxBytes + 1]);
        CheckOne("big.png").Message.ShouldContain("over the 2 MB limit");
    }

    [Fact]
    public void CheckSaysAPictureOver2048PxOnASideIsTooBig()
    {
        File.WriteAllBytes(Path.Combine(_scratch, "wide.png"), PngWriter.Encode(new byte[2049 * 4], 2049, 1));
        CheckOne("wide.png").Message.ShouldContain("over 2048 px on a side");
    }

    [Fact]
    public void CheckAcceptsThe2048PxLimitItself()
    {
        File.WriteAllBytes(Path.Combine(_scratch, "edge.png"), PngWriter.Encode(new byte[2048 * 4], 2048, 1));
        Prototype.CheckImages(Load(OneImage("\"source\": \"edge.png\"")), new PrototypeAssets(_scratch)).ShouldBeEmpty();
    }

    [Fact]
    public void CheckSaysAnSvgOver2048UnitsIsTooBig()
    {
        File.WriteAllText(Path.Combine(_scratch, "huge.svg"), "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"4096\" height=\"10\"><rect width=\"4096\" height=\"10\"/></svg>");
        CheckOne("huge.svg").Message.ShouldContain("over 2048 px on a side");
    }

    [Fact]
    public void CheckWithNoFolderIsAProblemNotACrash()
    {
        var doc = Load(OneImage("\"source\": \"art/cat.png\""));
        var p = Prototype.CheckImages(doc, null).ShouldHaveSingleItem();
        p.Path.ShouldBe("$.screens[0].root.children[0].source");
        p.Message.ShouldContain("no folder");
    }

    [Fact]
    public void AssetsRefuseAPathThatEscapesTheFolderEvenWhenTheStringLooksFine()
    {
        // The folder has a sibling; a source that Load accepts as inside can never reach it, and Get checks the resolved path as well.
        var inner = Path.Combine(_scratch, "inner");
        Directory.CreateDirectory(inner);
        File.WriteAllBytes(Path.Combine(_scratch, "outside.png"), PrototypeImageFixtures.StillPng());
        new PrototypeAssets(inner).Get("../outside.png").Error!.ShouldContain("leaves the document's folder");
        new PrototypeAssets(inner).Get("a/../../outside.png").Error!.ShouldContain("leaves the document's folder");
    }

    [Fact]
    public void APictureIsReadOncePerFullPath()
    {
        var assets = new PrototypeAssets(PrototypeImageFixtures.Folder);
        var one = assets.Get("art/cat.png").Picture;
        one.ShouldNotBeNull();
        assets.Get("./art/../art/cat.png").Picture.ShouldBeSameAs(one);
    }

    [Fact]
    public void ThePictureSizesAreTheFilesOwn()
    {
        var assets = new PrototypeAssets(PrototypeImageFixtures.Folder);
        var svg = assets.Get("art/cat.svg").Picture!;
        (svg.Width, svg.Height).ShouldBe((64f, 32f));
        var png = assets.Get("art/cat.png").Picture!;
        (png.Width, png.Height).ShouldBe((48f, 24f));
        var apng = assets.Get("art/blink.apng.png").Picture!;
        (apng.Width, apng.Height).ShouldBe((32f, 16f));
    }

    // ---- sizing and fit ----

    private static Node BuildImage(string props, PrototypeAssets? assets)
    {
        var doc = Load(OneImage(props));
        var builder = new PrototypeTreeBuilder(PrototypeKit.Theme, new PrototypeState()) { Assets = assets };
        var root = builder.Build(doc.Screens[0]);
        return PrototypeKit.Walk(root).Single(n => n is Node.Leaf { Content: Content.Image } or Node.Leaf { Content: Content.Box });
    }

    private static readonly PrototypeAssets Fixtures = new(PrototypeImageFixtures.Folder);

    [Fact]
    public void WidthAloneMakesTheHeightFollowTheAspectRatio()
    {
        var n = BuildImage("\"source\": \"art/cat.png\", \"width\": 120", Fixtures);
        n.Width.ShouldBe(Sizing.Fixed(120f));
        n.Height.ShouldBe(Sizing.Fixed(60f));
    }

    [Fact]
    public void HeightAloneMakesTheWidthFollowTheAspectRatio()
    {
        var n = BuildImage("\"source\": \"art/cat.svg\", \"height\": 50", Fixtures);
        n.Height.ShouldBe(Sizing.Fixed(50f));
        n.Width.ShouldBe(Sizing.Fixed(100f));
    }

    [Fact]
    public void NeitherUsesThePicturesOwnSize()
    {
        var n = BuildImage("\"source\": \"art/cat.png\"", Fixtures);
        n.Width.ShouldBe(Sizing.Fixed(48f));
        n.Height.ShouldBe(Sizing.Fixed(24f));
    }

    [Fact]
    public void BothGivenStandAsGiven()
    {
        var n = BuildImage("\"source\": \"art/cat.png\", \"width\": 70, \"height\": 70", Fixtures);
        n.Width.ShouldBe(Sizing.Fixed(70f));
        n.Height.ShouldBe(Sizing.Fixed(70f));
    }

    [Fact]
    public void ThePictureIsAnImageContentWithItsFit()
    {
        foreach (var (word, fit) in new[] { ("contain", ImageFit.Contain), ("cover", ImageFit.Cover), ("stretch", ImageFit.Stretch) })
        {
            var n = (Node.Leaf)BuildImage($"\"source\": \"art/cat.png\", \"fit\": \"{word}\"", Fixtures);
            n.Content.ShouldBeOfType<Content.Image>().Fit.ShouldBe(fit);
        }
        ((Content.Image)((Node.Leaf)BuildImage("\"source\": \"art/cat.png\"", Fixtures)).Content).Fit.ShouldBe(ImageFit.Contain);
    }

    [Fact]
    public void ABrokenPictureIsAPlaceholderBoxOfTheGivenSize()
    {
        var n = (Node.Leaf)BuildImage("\"source\": \"art/nope.png\", \"width\": 90, \"height\": 30", Fixtures);
        n.Content.ShouldBeOfType<Content.Box>();
        n.Width.ShouldBe(Sizing.Fixed(90f));
        n.Height.ShouldBe(Sizing.Fixed(30f));
    }

    [Fact]
    public void NoFolderIsAPlaceholderToo()
        => BuildImage("\"source\": \"art/cat.png\"", null).ShouldBeOfType<Node.Leaf>().Content.ShouldBeOfType<Content.Box>();

    [Fact]
    public void FitGeometry()
    {
        var box = new RectF32(10, 20, 80, 80);
        // A 2:1 picture in a square.
        ImagePlacement.Place(ImageFit.Contain, 48, 24, box).ShouldBe(new RectF32(10, 40, 80, 40));
        ImagePlacement.Place(ImageFit.Cover, 48, 24, box).ShouldBe(new RectF32(-30, 20, 160, 80));
        ImagePlacement.Place(ImageFit.Stretch, 48, 24, box).ShouldBe(box);
        // A tall picture in a wide box: contain pillarboxes, cover letterboxes off the top and bottom.
        ImagePlacement.Place(ImageFit.Contain, 10, 20, new RectF32(0, 0, 100, 40)).ShouldBe(new RectF32(40, 0, 20, 40));
        ImagePlacement.Place(ImageFit.Cover, 10, 20, new RectF32(0, 0, 100, 40)).ShouldBe(new RectF32(0, -80, 100, 200));
        ImagePlacement.Place(ImageFit.Contain, 0, 20, box).Width.ShouldBe(0f);
    }

    [Fact]
    public void TheEngineMeasuresAnImageAtItsOwnSize()
    {
        var node = new Node.Leaf(new Content.Image(Fixtures.Get("art/cat.png").Picture!));
        var arranged = Engine.Arrange(new Node.Stack([node], Axis.Horizontal) { Width = Sizing.Auto, Height = Sizing.Auto },
            new Rect<float>(0, 0, 500, 500), new UnitCtx());
        var leaf = arranged.Single(a => a.Node is Node.Leaf);
        leaf.Bounds.Width.ShouldBe(48f);
        leaf.Bounds.Height.ShouldBe(24f);
    }

    private sealed class UnitCtx : IMeasureContext<float>
    {
        public Size<float> MeasureText(ReadOnlySpan<char> text, float fontSize) => new(text.Length * fontSize * 0.5f, fontSize);
        public float ToSurface(float designUnits) => designUnits;
        public float ToSurfaceX(float designUnits) => designUnits;
        public float ToSurfaceY(float designUnits) => designUnits;
    }

    // ---- tooltip and action ----

    [Fact]
    public void TheTooltipIsTheNodesTooltip()
        => BuildImage("\"source\": \"art/cat.png\", \"tooltip\": \"a cat\"", Fixtures).Tooltip.ShouldBe("a cat");

    [Fact]
    public void AGotoOnAnImageMovesThePlayer()
    {
        var doc = Load("""
            { "width": 200, "height": 120, "entry": "a", "screens": [
              { "id": "a", "root": { "kind": "image", "source": "art/cat.png", "key": "pic", "action": "goto:b" } },
              { "id": "b", "root": { "kind": "text", "text": "second" } } ] }
            """);
        var player = new PrototypePlayer<RgbaImage>(new RgbaImageRenderer(200, 120), doc, PrototypeKit.Theme, FontPath) { Assets = Fixtures };
        var router = new InputRouter(player.Ui, new BackgroundTaskTracker(), () => { }) { Widgets = () => [player] };
        player.Render(new RectF32(0, 0, 200, 120));
        var region = player.GetRegisteredRegions().Single(r => r.Result is HitResult.ButtonHit { Action: "pic" });
        var x = region.X + region.Width / 2f;
        var y = region.Y + region.Height / 2f;
        router.Handle(new InputEvent.MouseDown(x, y, MouseButton.Left, InputModifier.None, 1));
        router.Handle(new InputEvent.MouseUp(x, y, MouseButton.Left));
        player.CurrentScreen.Id.ShouldBe("b");
    }

    // ---- drawing ----

    private static RgbaImage Draw(string json, UiTheme theme, PrototypeAssets? assets, uint w = 200, uint h = 120)
        => Prototype.Render(Load(json), (w, h), new PrototypeFaces { Regular = FontPath }, theme, assets).Single().Image;

    private static RGBAColor32 At(RgbaImage img, int x, int y)
    {
        var i = (y * img.Width + x) * 4;
        return new RGBAColor32(img.Pixels[i], img.Pixels[i + 1], img.Pixels[i + 2], img.Pixels[i + 3]);
    }

    [Fact]
    public void AnApngDrawsItsFirstFrame()
    {
        // 160 x 80 at (16, 16): the first frame is solid red.
        var img = Draw(OneImage("\"source\": \"art/blink.apng.png\", \"width\": 160"), Prototype.DefaultTheme, Fixtures);
        At(img, 96, 56).ShouldBe(new RGBAColor32(255, 0, 0, 255));
        At(img, 20, 20).ShouldBe(new RGBAColor32(255, 0, 0, 255));
    }

    // ---- playing an APNG on the host's motion clock ----

    private const string TwoScreensJson = """
        { "width": 100, "height": 60, "entry": "a", "screens": [
          { "id": "a", "root": { "kind": "vstack", "background": "ContentBg", "children": [
            { "kind": "image", "source": "blink.png", "width": 100, "height": 50, "action": "goto:b" } ] } },
          { "id": "b", "root": { "kind": "vstack", "background": "ContentBg", "children": [
            { "kind": "text", "text": "Other" } ] } } ] }
        """;

    // Three frames (red, green, blue) of 100 ms each; plays 0 is for ever.
    private PrototypePlayer<RgbaImage> Player(uint plays, out RgbaImageRenderer renderer)
    {
        var frames = new[] { PrototypeImageFixtures.Solid(32, 16, 255, 0, 0), PrototypeImageFixtures.Solid(32, 16, 0, 255, 0), PrototypeImageFixtures.Solid(32, 16, 0, 0, 255) };
        File.WriteAllBytes(Path.Combine(_scratch, "blink.png"), PrototypeImageFixtures.Apng(32, 16, frames, plays));
        renderer = new RgbaImageRenderer(100, 60);
        return new PrototypePlayer<RgbaImage>(renderer, Load(TwoScreensJson), Prototype.DefaultTheme, FontPath) { Assets = new PrototypeAssets(_scratch) };
    }

    // Paints one frame with the clock at the given milliseconds; returns the colour at the picture's middle and IsMoving.
    private static (RGBAColor32 Colour, bool Moving) Frame(PrototypePlayer<RgbaImage> player, RgbaImageRenderer renderer, long ms)
    {
        player.Ui.MotionMilliseconds = ms;
        player.Render(new RectF32(0, 0, 100, 60));
        return (At(renderer.Surface, 50, 25), player.Ui.IsMoving);
    }

    [Fact]
    public void AnApngAdvancesAtEachFramesDelayOnTheHostsClock()
    {
        var player = Player(0, out var renderer);
        Frame(player, renderer, 1000).Colour.ShouldBe(new RGBAColor32(255, 0, 0, 255)); // entered at 1000: frame 0
        Frame(player, renderer, 1099).Colour.ShouldBe(new RGBAColor32(255, 0, 0, 255));
        Frame(player, renderer, 1100).Colour.ShouldBe(new RGBAColor32(0, 255, 0, 255));
        Frame(player, renderer, 1250).Colour.ShouldBe(new RGBAColor32(0, 0, 255, 255));
        var (colour, moving) = Frame(player, renderer, 1300); // loops for ever
        colour.ShouldBe(new RGBAColor32(255, 0, 0, 255));
        moving.ShouldBeTrue();
    }

    [Fact]
    public void ACountedApngHoldsItsLastFrameAndAsksForNoMoreFrames()
    {
        var player = Player(2, out var renderer);
        Frame(player, renderer, 0).Moving.ShouldBeTrue();
        Frame(player, renderer, 599).Moving.ShouldBeTrue(); // still inside the second play
        var (colour, moving) = Frame(player, renderer, 600);
        colour.ShouldBe(new RGBAColor32(0, 0, 255, 255));
        moving.ShouldBeFalse();
        Frame(player, renderer, 5000).Colour.ShouldBe(new RGBAColor32(0, 0, 255, 255));
    }

    [Fact]
    public void LeavingTheScreenStopsTheAnimationAndReEnteringRestartsIt()
    {
        var player = Player(0, out var renderer);
        Frame(player, renderer, 0);
        Frame(player, renderer, 150).Colour.ShouldBe(new RGBAColor32(0, 255, 0, 255));
        player.Goto("b").ShouldBeTrue();
        Frame(player, renderer, 400).Moving.ShouldBeFalse(); // another screen: nothing moves
        Frame(player, renderer, 900).Moving.ShouldBeFalse();
        player.Goto("a").ShouldBeTrue();
        var (colour, moving) = Frame(player, renderer, 1000); // re-entered: back to frame 0 at that moment
        colour.ShouldBe(new RGBAColor32(255, 0, 0, 255));
        moving.ShouldBeTrue();
        Frame(player, renderer, 1120).Colour.ShouldBe(new RGBAColor32(0, 255, 0, 255));
    }

    [Fact]
    public void RenderAtClockZeroDrawsFrameZero()
    {
        var player = Player(0, out var renderer);
        Frame(player, renderer, 0).Colour.ShouldBe(new RGBAColor32(255, 0, 0, 255));
    }

    [Fact]
    public void APngDrawsItsPixelsAndALetterboxedContainLeavesTheBackground()
    {
        var img = Draw(OneImage("\"source\": \"art/cat.png\", \"width\": 160"), Prototype.DefaultTheme, Fixtures);
        At(img, 40, 56).ShouldBe(new RGBAColor32(0, 160, 80, 255));
        At(img, 150, 56).ShouldBe(new RGBAColor32(240, 140, 0, 255));
        // The transparent corner shows what is behind: the screen's ContentBg.
        At(img, 17, 17).ShouldBe(Prototype.DefaultTheme.Palette.ContentBg);
    }

    [Fact]
    public void AnSvgIsRasterisedAtTheDrawnSize()
    {
        var img = Draw(OneImage("\"source\": \"art/cat.svg\", \"width\": 160"), Prototype.DefaultTheme, Fixtures);
        At(img, 96, 56).ShouldBe(new RGBAColor32(255, 255, 255, 255));
        At(img, 20, 20).ShouldBe(new RGBAColor32(0x30, 0x60, 0xc0, 255));
    }

    [Fact]
    public void ContainLetterboxesAndCoverFillsTheBox()
    {
        string Box(string fit) => $$"""
            { "width": 120, "height": 120, "entry": "s", "screens": [ { "id": "s", "root": { "kind": "vstack", "background": "ContentBg", "children": [
              { "kind": "image", "source": "art/blink.apng.png", "width": 120, "height": 120, "fit": "{{fit}}" } ] } } ] }
            """;
        var bg = Prototype.DefaultTheme.Palette.ContentBg;
        // The 2:1 picture in a 120 x 120 box: contain is 120 x 60, centred, so the top strip is bare.
        var contain = Draw(Box("contain"), Prototype.DefaultTheme, Fixtures, 120, 120);
        At(contain, 60, 10).ShouldBe(bg);
        At(contain, 60, 60).ShouldBe(new RGBAColor32(255, 0, 0, 255));
        var cover = Draw(Box("cover"), Prototype.DefaultTheme, Fixtures, 120, 120);
        At(cover, 60, 10).ShouldBe(new RGBAColor32(255, 0, 0, 255));
        var stretch = Draw(Box("stretch"), Prototype.DefaultTheme, Fixtures, 120, 120);
        At(stretch, 60, 10).ShouldBe(new RGBAColor32(255, 0, 0, 255));
    }

    [Fact]
    public void CoverDoesNotPaintOutsideItsBox()
    {
        // The cover picture overflows its 60 x 60 box sideways; the pixels to its right stay the background.
        var json = """
            { "width": 200, "height": 100, "entry": "s", "screens": [ { "id": "s", "root": { "kind": "hstack", "background": "ContentBg", "children": [
              { "kind": "image", "source": "art/blink.apng.png", "width": 60, "height": 60, "fit": "cover" } ] } } ] }
            """;
        var img = Draw(json, Prototype.DefaultTheme, Fixtures, 200, 100);
        At(img, 59, 30).ShouldBe(new RGBAColor32(255, 0, 0, 255));
        At(img, 61, 30).ShouldBe(Prototype.DefaultTheme.Palette.ContentBg);
    }

    [Fact]
    public void ABrokenPictureDrawsAPlaceholderInPaletteColoursAndNeverThrows()
    {
        var json = OneImage("\"source\": \"art/nope.png\", \"width\": 100, \"height\": 50");
        var theme = Prototype.DefaultTheme;
        var img = Draw(json, theme, Fixtures);
        At(img, 60, 40).ShouldBe(theme.Palette.HeaderBg);
        At(img, 15, 40).ShouldBe(theme.Palette.ContentBg);
        At(img, 16, 40).ShouldBe(theme.Palette.Separator, "its frame is drawn round it");
        Draw(json, theme, null).ShouldNotBeNull();
    }

    // ---- baselines ----

    private const string FitsJson = """
        { "width": 280, "height": 96, "entry": "s", "screens": [ { "id": "s", "root": { "kind": "hstack", "gap": 8, "padding": 8, "background": "ContentBg", "children": [
          { "kind": "image", "source": "art/cat.png", "width": 80, "height": 80, "fit": "contain", "border": "Separator" },
          { "kind": "image", "source": "art/cat.png", "width": 80, "height": 80, "fit": "cover", "border": "Separator" },
          { "kind": "image", "source": "art/cat.png", "width": 80, "height": 80, "fit": "stretch", "border": "Separator" } ] } } ] }
        """;

    [Theory]
    [InlineData("svg", "art/cat.svg", false)]
    [InlineData("png", "art/cat.png", false)]
    [InlineData("apng", "art/blink.apng.png", false)]
    [InlineData("svg", "art/cat.svg", true)]
    [InlineData("png", "art/cat.png", true)]
    [InlineData("apng", "art/blink.apng.png", true)]
    public void ImageMatchesItsBaseline(string name, string source, bool light)
    {
        var img = Draw(OneImage($"\"source\": \"{source}\", \"width\": 168, \"border\": \"Separator\""), light ? Light : Prototype.DefaultTheme, Fixtures, 200, 120);
        CompareBaseline(img, $"prototype_image_{name}_{(light ? "light" : "dark")}.png");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FitsMatchTheirBaseline(bool light)
    {
        var img = Draw(FitsJson, light ? Light : Prototype.DefaultTheme, Fixtures, 280, 96);
        CompareBaseline(img, $"prototype_image_fits_{(light ? "light" : "dark")}.png");
    }

    private static void CompareBaseline(RgbaImage img, string name)
    {
        var baselinePath = Path.Combine(BaselineDir, name);
        if (Update)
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

    // ---- limits on what a picture costs ----

    /// <summary>A drawing that records the size it was asked to rasterise at.</summary>
    private sealed class RecordingPicture : PictureSource
    {
        public readonly List<(int W, int H)> Asked = [];
        public override float Width => 10f;
        public override float Height => 10f;
        public override RgbaImage Pixels(int width, int height)
        {
            Asked.Add((width, height));
            return new RgbaImage(width, height);
        }
    }

    [Fact]
    public void AHugeDeclaredPictureIsRasterisedNoLargerThanFourSurfaces()
    {
        // 100000 x 50000 declared, on a 200 x 120 surface: the drawing is asked for at most four times the surface's
        // longer side (200 x 4 = 800), with its proportions, and the blit walks only what the surface shows.
        var picture = new RecordingPicture();
        var renderer = new DeclarationStubRenderer(200, 120);
        var widget = new DeclarationWidget(renderer);
        var node = new Node.Leaf(new Content.Image(picture, ImageFit.Stretch)).WFixed(100000f).HFixed(50000f);
        widget.Render(Builder.VStack(node), new RectF32(0, 0, 200, 120));
        var (w, h) = picture.Asked.ShouldHaveSingleItem();
        w.ShouldBe(800);
        h.ShouldBe(400);
    }

    [Theory]
    [InlineData(100, 50, 200, 100, 50)]
    [InlineData(100000, 50000, 200, 200, 100)]
    [InlineData(10, 4000, 400, 1, 400)]
    public void TheRasterSizeKeepsTheProportionsUnderTheCap(int w, int h, long cap, int wantW, int wantH)
        => PixelWidgetBase<RgbaImage>.RasterSize(w, h, cap).ShouldBe((wantW, wantH));

    [Fact]
    public void ThePlayCountIsReadFromTheAcTLChunkWithoutASecondDecode()
    {
        var frames = new[] { PrototypeImageFixtures.Solid(4, 4, 255, 0, 0), PrototypeImageFixtures.Solid(4, 4, 0, 255, 0) };
        PrototypeAssets.PlayCount(PrototypeImageFixtures.Apng(4, 4, frames, 3)).ShouldBe(3u);
        PrototypeAssets.PlayCount(PrototypeImageFixtures.Apng(4, 4, frames, 0)).ShouldBe(0u);
        PrototypeAssets.PlayCount(PrototypeImageFixtures.StillPng()).ShouldBe(0u, "no acTL before IDAT: for ever");
        PrototypeAssets.PlayCount(PrototypeImageFixtures.Apng(4, 4, frames, 3).AsSpan(0, 20)).ShouldBe(0u, "a cut file");

        File.WriteAllBytes(Path.Combine(_scratch, "twice.png"), PrototypeImageFixtures.Apng(4, 4, frames, 3));
        var animated = new PrototypeAssets(_scratch).Get("twice.png").Picture.ShouldBeOfType<AnimatedPicture>();
        animated.PlayCount.ShouldBe(3u);
        animated.FrameCount.ShouldBe(2);
    }
}
