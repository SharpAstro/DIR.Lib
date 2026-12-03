using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DIR.Lib.Notifications;
using SharpAstro.Png;
using Shouldly;
using Xunit;

namespace DIR.Lib.Tests;

/// <summary>
/// The bar's edge handle, its three tints and its three states (#280 items 1 to 3): collapsed, open over the page (a
/// press outside collapses it) and docked (page Star, bar fixed), with a pin in the header. Arranged by a float and by an
/// int cell context, routed through a real <see cref="InputRouter"/>, contrast-checked in four palettes, and drawn in
/// pixels. The handle is opt in (<see cref="NotificationsStyle.EdgeHandle"/>), so a host on the old API gets the old tree.
/// </summary>
public class NotificationsEdgeHandleTests
{
    private const float W = 1000f;
    private const float H = 640f;
    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private static readonly UiTheme ThemeOf = new()
    {
        Palette = NotificationsRenderTests.Dark,
        Metrics = new UiMetrics(14f, 6f, 28f, 24f, 28f),
    };

    private static readonly NotificationsColors Colors = NotificationsColors.From(NotificationsRenderTests.Dark);
    private static readonly NotificationsStyle Plain = new() { StripWidth = 0f, EdgeHandle = true, Theme = ThemeOf };
    private static readonly Layout.Node Page = Layout.Builder.Spacer().Stretch();

    private sealed class FloatCtx : Layout.IMeasureContext<float>
    {
        public Layout.Size<float> MeasureText(ReadOnlySpan<char> text, float fontSize) => new(text.Length * fontSize * 0.55f, fontSize * 1.2f);
        public float ToSurface(float designUnits) => designUnits;
    }

    private sealed class CellCtx : Layout.IMeasureContext<int>
    {
        public Layout.Size<int> MeasureText(ReadOnlySpan<char> text, float fontSize) => new(text.Length, 1);
        public int ToSurface(float designUnits) => (int)MathF.Round(designUnits);
        public int ToSurfaceX(float designUnits) => (int)MathF.Round(designUnits / 8f);
        public int ToSurfaceY(float designUnits) => (int)MathF.Round(designUnits / 16f);
        public object? MeasureKey => "edge-handle-cell";

        public int MapExtent(in Layout.ExtentRequest r)
        {
            var unit = r.Axis == Layout.Axis.Horizontal ? 8f : 16f;
            if (r.Kind == Layout.ExtentKind.Padding)
            {
                return !r.HasContent && !r.HasFill ? 0 : (int)MathF.Floor(r.Value / unit);
            }

            var rounded = (int)MathF.Round(r.Value / unit);
            return !r.HasContent && !r.HasFill ? 0 : r.HasFill && r.Value > 0f ? Math.Max(1, rounded) : rounded;
        }
    }

    private readonly record struct Placed(Layout.Node Node, RectF32 Rect);

    private static List<Placed> Arrange(Layout.Node root, bool cells)
        => cells
            ? [.. Layout.Engine.Arrange(root, new Rect<int>(0, 0, (int)(W / 8), (int)(H / 16)), new CellCtx())
                .Select(a => new Placed(a.Node, new RectF32(a.Bounds.X * 8f, a.Bounds.Y * 16f, a.Bounds.Width * 8f, a.Bounds.Height * 16f)))]
            : [.. Layout.Engine.Arrange(root, new Rect<float>(0, 0, W, H), new FloatCtx())
                .Select(a => new Placed(a.Node, new RectF32(a.Bounds.X, a.Bounds.Y, a.Bounds.Width, a.Bounds.Height)))];

    private static Layout.Node Tree(NotificationFeed feed, NotificationsState state, NotificationsStyle? style = null)
        => NotificationsLayout.Build(Page, feed, state, Colors, style ?? Plain);

    private static RectF32 Part(List<Placed> all, NotificationPart part)
        => all.First(p => p.Node.Hit is NotificationHit h && h.Part == part).Rect;

    private static float Tol(bool cells) => cells ? 16f : 0.5f;

    private static Notification Stay() => new() { Title = "s", Severity = NotificationSeverity.Warn, Kind = NotificationKind.Staying };

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CollapsedHandleIsAtTheRightEdge_CentredAndTakesNoRoom(bool cells)
    {
        var all = Arrange(Tree(new NotificationFeed(), new NotificationsState()), cells);
        var handle = Part(all, NotificationPart.Handle);
        handle.Right.ShouldBe(W, Tol(cells));
        handle.Width.ShouldBe(26f, Tol(cells));
        handle.Height.ShouldBe(80f, Tol(cells));
        (handle.Y + handle.Height / 2f).ShouldBe(H / 2f, Tol(cells));
        all.First(p => ReferenceEquals(p.Node, Page)).Rect.Width.ShouldBe(W, Tol(cells), "an overlay: the page keeps the whole window");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OpenOverHandleSitsOnTheBarsLeftEdge_AndThePageIsNotResized(bool cells)
    {
        var all = Arrange(Tree(new NotificationFeed(), new NotificationsState { Open = true }), cells);
        var handle = Part(all, NotificationPart.Handle);
        handle.Right.ShouldBe(W - Plain.BarWidth, Tol(cells));
        all.First(p => ReferenceEquals(p.Node, Page)).Rect.Width.ShouldBe(W, Tol(cells));
        Part(all, NotificationPart.Pin).Right.ShouldBeLessThanOrEqualTo(W + Tol(cells));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DockedArrangesThePageAsAStarBesideTheFixedBar(bool cells)
    {
        var all = Arrange(Tree(new NotificationFeed(), new NotificationsState { Open = true, Mode = NotificationBarMode.Docked }), cells);
        var page = all.First(p => ReferenceEquals(p.Node, Page)).Rect;
        page.Width.ShouldBe(W - Plain.BarWidth, Tol(cells));
        Part(all, NotificationPart.Clear).Right.ShouldBeGreaterThan(page.Right);
        Part(all, NotificationPart.Handle).Right.ShouldBe(page.Right, Tol(cells), "the handle floats over the seam");
    }

    [Fact]
    public void DefaultStyleDrawsNoHandleAndNoPin()
    {
        var all = Arrange(NotificationsLayout.Build(Page, new NotificationFeed(), new NotificationsState { Open = true }, Colors, new NotificationsStyle()), false);
        all.Any(p => p.Node.Hit is NotificationHit { Part: NotificationPart.Handle or NotificationPart.Pin }).ShouldBeFalse();
    }

    [Fact]
    public void TintFollowsTheFeed_NewHeldUntilOpen()
    {
        var feed = new NotificationFeed();
        var state = new NotificationsState();
        state.Observe(feed);
        NotificationsLayout.HandleTint(feed, state).ShouldBe(NotificationsHandleTint.Neutral);

        feed.Post(new Notification { Title = "f", Kind = NotificationKind.Fading }, T0);
        state.Observe(feed);
        NotificationsLayout.HandleTint(feed, state).ShouldBe(NotificationsHandleTint.New);

        var staying = feed.Post(Stay(), T0);
        NotificationsLayout.HandleTint(feed, state).ShouldBe(NotificationsHandleTint.NeedsYou);

        state.Open = true;
        state.Observe(feed);
        state.NewWhileCollapsed.ShouldBeFalse("opening clears new");
        state.Open = false;
        feed.Dismiss(staying.Id);
        NotificationsLayout.HandleTint(feed, state).ShouldBe(NotificationsHandleTint.Neutral);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ToastsAreNeverCoveredByTheHandle(bool cells)
    {
        var feed = new NotificationFeed();
        for (var i = 0; i < 4; i++)
        {
            feed.Post(new Notification { Title = $"Toast {i}", Text = "A message that wraps onto a second line of the toast card so it is tall", Source = "Mount", Kind = NotificationKind.Fading }, T0);
        }

        var all = Arrange(Tree(feed, new NotificationsState()), cells);
        var handleIndex = all.FindIndex(p => p.Node.Hit is NotificationHit { Part: NotificationPart.Handle });
        var handle = all[handleIndex].Rect;
        var closes = all.Select((p, i) => (p, i)).Where(x => x.p.Node.Hit is NotificationHit { Part: NotificationPart.Close }).ToList();
        closes.Count.ShouldBeGreaterThanOrEqualTo(3);
        foreach (var (p, i) in closes)
        {
            // Painted later is on top, so a press in the overlap reaches the toast's Close, not the handle.
            i.ShouldBeGreaterThan(handleIndex, "every Close is painted over the handle");
        }

        // Every toast card (a surface) that reaches the handle is painted over it too.
        var cards = all.Select((p, i) => (p, i))
            .Where(x => x.i != handleIndex && x.p.Node.IsSurface && x.p.Rect.X < handle.Right && x.p.Rect.Right > handle.X
                && x.p.Rect.Y < handle.Bottom && x.p.Rect.Bottom > handle.Y)
            .ToList();
        cards.Count.ShouldBeGreaterThan(0, "the stack and the handle do overlap, so the paint order is what is pinned");
        cards.ShouldAllBe(x => x.i > handleIndex);
    }

    [Fact]
    public void AFeedAlreadyHoldingNotificationsIsNotNewOnTheFirstObserve()
    {
        var feed = new NotificationFeed();
        feed.Post(new Notification { Title = "restored", Kind = NotificationKind.Fading }, T0);
        var state = new NotificationsState();
        state.Observe(feed);
        state.NewWhileCollapsed.ShouldBeFalse();
        feed.Post(new Notification { Title = "fresh", Kind = NotificationKind.Fading }, T0);
        state.Observe(feed);
        state.NewWhileCollapsed.ShouldBeTrue();
    }

    [Fact]
    public void AHostsToastInkDoesNotChangeTheHandleChevron()
    {
        var plain = NotificationsColors.From(NotificationsRenderTests.Dark);
        var inked = plain with { ToastInk = new RGBAColor32(0xff, 0xff, 0xff, 0xff) };
        foreach (var tint in Enum.GetValues<NotificationsHandleTint>())
        {
            inked.HandleColors(tint).Ink.ShouldBe(plain.HandleColors(tint).Ink);
        }
    }

    public static TheoryData<string> Palettes => new() { "night", "dark", "light", "onehue" };

    private static NotificationsColors ColorsOf(string name) => name switch
    {
        "night" => NotificationsRenderTests.NightColors(),
        "light" => NotificationsColors.From(NotificationsRenderTests.Light),
        "onehue" => NotificationsColors.From(NotificationsRenderTests.OneHue),
        _ => NotificationsColors.From(NotificationsRenderTests.Dark),
    };

    [Theory]
    [MemberData(nameof(Palettes))]
    public void HandleFillReachesThreeToOneOnThePage_AndTheChevronOnTheFill(string palette)
    {
        var c = ColorsOf(palette);
        foreach (var tint in Enum.GetValues<NotificationsHandleTint>())
        {
            var (fill, ink) = c.HandleColors(tint);
            RGBAColor32.ContrastRatio(fill, c.Page).ShouldBeGreaterThanOrEqualTo(3f, $"{palette} {tint} fill on the page");
            RGBAColor32.ContrastRatio(ink, fill).ShouldBeGreaterThanOrEqualTo(3f, $"{palette} {tint} chevron on the fill");
        }
    }

    [Fact]
    public void TheThreeTintsDifferInTheDarkPalette()
    {
        var c = ColorsOf("dark");
        Enum.GetValues<NotificationsHandleTint>().Select(t => c.HandleColors(t).Fill).Distinct().Count().ShouldBe(3);
    }

    // ---- routed through a real InputRouter ----

    private sealed class Harness
    {
        private readonly DeclarationWidget _widget;
        private readonly RectF32 _window = new(0, 0, W, H);
        public int PageClicks;

        public Harness()
        {
            _widget = new DeclarationWidget(new DeclarationStubRenderer((uint)W, (uint)H));
            Router = new InputRouter(_widget.Ui, new BackgroundTaskTracker(), () => { })
            {
                Widgets = () => [_widget],
                Unhandled = _ => false,
            };
        }

        public NotificationFeed Feed { get; } = new();
        public NotificationsState State { get; } = new();
        public InputRouter Router { get; }

        public void Paint()
        {
            var page = Layout.Builder.Spacer().Stretch().Clickable(new HitResult.ButtonHit("page"), _ => PageClicks++);
            _widget.Render(NotificationsLayout.Build(page, Feed, State, Colors, Plain), _window);
            Router.AfterPaint();
        }

        public RectF32 Rect(NotificationPart part)
        {
            var list = new List<ClickableRegion>();
            _widget.CollectPaintedRegions(list);
            var r = list.First(x => x.Result is NotificationHit h && h.Part == part);
            return new RectF32(r.X, r.Y, r.Width, r.Height);
        }

        public void PressAt(float x, float y)
        {
            Router.Handle(new InputEvent.MouseDown(x, y, MouseButton.Left, InputModifier.None, 1));
            Router.Handle(new InputEvent.MouseUp(x, y, MouseButton.Left, InputModifier.None));
            Paint();
        }

        public void PressOn(NotificationPart part)
        {
            var r = Rect(part);
            PressAt(r.X + r.Width / 2f, r.Y + r.Height / 2f);
        }
    }

    [Fact]
    public void PressingTheHandleTogglesTheBar()
    {
        var h = new Harness();
        h.Paint();
        h.PressOn(NotificationPart.Handle);
        h.State.Open.ShouldBeTrue();
        h.PressOn(NotificationPart.Handle);
        h.State.Open.ShouldBeFalse();
    }

    [Fact]
    public void ThePinSwitchesBetweenOverAndDocked_AndTheBarStaysOpen()
    {
        var h = new Harness();
        h.State.Open = true;
        h.Paint();
        h.PressOn(NotificationPart.Pin);
        h.State.Mode.ShouldBe(NotificationBarMode.Docked);
        h.State.Open.ShouldBeTrue();
        h.PressOn(NotificationPart.Pin);
        h.State.Mode.ShouldBe(NotificationBarMode.Over);
    }

    [Fact]
    public void APressOutsideAnOverBarCollapsesIt_AndThePageGetsNothing()
    {
        var h = new Harness();
        h.State.Open = true;
        h.Paint();
        h.PressAt(100f, 300f);
        h.State.Open.ShouldBeFalse();
        h.PageClicks.ShouldBe(0);
    }

    [Fact]
    public void APressOnTheDockedPageLeavesTheBarOpen_AndReachesThePage()
    {
        var h = new Harness();
        h.State.Open = true;
        h.State.Mode = NotificationBarMode.Docked;
        h.Paint();
        h.PressAt(100f, 300f);
        h.State.Open.ShouldBeTrue();
        h.PageClicks.ShouldBe(1);
    }

    // ---- pixels ----

    private static readonly string FontPath = Path.Combine(AppContext.BaseDirectory, "Fonts", "DejaVuSans.ttf");
    private static readonly string BaselineDir = Path.Combine(AppContext.BaseDirectory, "Baselines");
    private static readonly string SourceBaselineDir = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "Baselines");
    private static readonly bool UpdateBaselines = Environment.GetEnvironmentVariable("DIR_LIB_UPDATE_BASELINES") == "1";

    private sealed class PixelWidget(Renderer<RgbaImage> renderer) : PixelWidgetBase<RgbaImage>(renderer)
    {
        public void Render(Layout.Node root, RectF32 bounds)
        {
            BeginFrame();
            RenderLayout(root, bounds, FontPath, DesignScale.One);
        }
    }

    private static RgbaImage Draw(NotificationsColors colors, NotificationFeed feed, NotificationsState state)
    {
        const float w = 480f, h = 320f;
        var palette = NotificationsRenderTests.Dark;
        var tree = NotificationsLayout.Build(Layout.Builder.Box(0, 0).Stretch().Bg(palette.ContentBg), feed, state, colors, Plain);
        var renderer = new RgbaImageRenderer((uint)w, (uint)h);
        renderer.Surface.Clear(palette.ContentBg);
        new PixelWidget(renderer) { FontPath = FontPath }.Render(tree, new RectF32(0, 0, w, h));
        return renderer.Surface;
    }

    [Theory]
    [InlineData(NotificationsHandleTint.Neutral)]
    [InlineData(NotificationsHandleTint.New)]
    [InlineData(NotificationsHandleTint.NeedsYou)]
    public void HandleTintsInTheDarkPalette(NotificationsHandleTint tint)
    {
        var state = new NotificationsState();
        var feed = new NotificationFeed();
        state.Observe(feed);
        if (tint == NotificationsHandleTint.New)
        {
            feed.Post(new Notification { Title = "Saved", Kind = NotificationKind.Fading }, T0);
            state.Observe(feed);
            feed.Advance(T0.AddMinutes(5));
        }
        else if (tint == NotificationsHandleTint.NeedsYou)
        {
            feed.Post(Stay(), T0);
            state.Observe(feed);
        }

        NotificationsLayout.HandleTint(feed, state).ShouldBe(tint);
        // Toasts are in the capture too (they sit bottom right, clear of the centred handle).
        CompareBaseline(Draw(Colors, feed, state), $"notifications_handle_{tint.ToString().ToLowerInvariant()}.png");
    }

    [Fact]
    public void DockedBarWithItsPinPressed()
    {
        var state = new NotificationsState { Open = true, Mode = NotificationBarMode.Docked };
        var feed = new NotificationFeed();
        feed.Post(new Notification { Title = "Guiding RMS above 1.5 arcsec", Text = "Wind gusts are shaking the mount.", Severity = NotificationSeverity.Warn, Kind = NotificationKind.Staying, Source = "guider" }, T0);
        CompareBaseline(Draw(Colors, feed, state), "notifications_bar_docked.png");
    }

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
