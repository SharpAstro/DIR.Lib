using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DIR.Lib;
using DIR.Lib.Layout;
using DIR.Lib.Notifications;
using SharpAstro.Png;
using Shouldly;
using Xunit;

namespace DIR.Lib.Tests;

/// <summary>
/// <see cref="TabItem{T}.Tint"/> and <see cref="TabItem{T}.Badge"/>: a tab that carries a mark and a count (the one bell of
/// a rail or strip, #280 item 4), drawn from palette roles, contrast-checked in four palettes, and drawn in pixels.
/// </summary>
public class TabItemTintTests
{
    private static readonly bool UpdateBaselines = Environment.GetEnvironmentVariable("DIR_LIB_UPDATE_BASELINES") == "1";
    private static readonly string FontPath = Path.Combine(AppContext.BaseDirectory, "Fonts", "DejaVuSans.ttf");
    private static readonly string BaselineDir = Path.Combine(AppContext.BaseDirectory, "Baselines");
    private static readonly string SourceBaselineDir = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "Baselines");

    private static readonly TabStripMetrics Metrics = new(
        Thickness: 30f, FontSize: 12f, Pad: 10f, Border: 1f,
        IconBox: 18f, CloseBox: 16f, MinTabExtent: 80f, MaxTabExtent: 240f);

    private static float Measure(string s) => s.Length * 7f;

    private static TabStrip Build(IReadOnlyList<TabItem<int>> items, TabBarColors? colors = null, int active = 0)
        => TabStripTree.Build(items, active, null, null, 1000f, Measure,
            new TabStripOptions { Metrics = Metrics, Colors = colors ?? new TabBarColors() });

    private static IEnumerable<Node> Children(Node node) => node switch
    {
        Node.Stack s => s.Children,
        Node.Wrap w => w.Children,
        Node.Grid g => g.Cells,
        Node.Overlay o => [o.Base, o.Top],
        Node.Anchored a => [a.Child],
        Node.Split sp => [sp.First, sp.Second],
        _ => [],
    };

    private static List<Node> All(Node root)
    {
        var all = new List<Node>();
        void Walk(Node n)
        {
            all.Add(n);
            foreach (var c in Children(n))
            {
                Walk(c);
            }
        }

        Walk(root);
        return all;
    }

    private static List<string> Texts(TabStrip strip)
        => [.. All(strip.Root).OfType<Node.Leaf>().Select(l => l.Content).OfType<Content.Text>().Select(t => t.Value)];

    private static Node Cell(TabStrip strip, int index) => All(strip.Root).First(
        n => n.Hit is HitResult.ListItemHit { ListId: TabBarRegions.Tabs or TabBarRegions.DisabledTabs } h && h.Index == index);

    private static readonly (string Name, UiPalette Palette)[] Palettes =
    [
        ("dark", NotificationsRenderTests.Dark),
        ("light", NotificationsRenderTests.Light),
        ("onehue", NotificationsRenderTests.OneHue),
        ("night", NotificationsRenderTests.Night),
    ];

    [Fact]
    public void DefaultItemIsUnchanged()
    {
        default(TabItem<int>).Tint.ShouldBe(TabTint.None);
        default(TabItem<int>).Badge.ShouldBeNull();
        new TabItem<int>("A", 1).ShouldBe(new TabItem<int>("A", 1) { Tint = TabTint.None, Badge = null });

        var plain = Build([new TabItem<int>("Alpha", 1), new TabItem<int>("Beta", 2)]);
        var same = Build([new TabItem<int>("Alpha", 1) { Tint = TabTint.None }, new TabItem<int>("Beta", 2) { Badge = 0 }]);
        All(plain.Root).Count.ShouldBe(All(same.Root).Count, "a zero badge and no tint add nothing");
        Cell(plain, 0).Width.ShouldBe(Cell(same, 0).Width);
    }

    [Fact]
    public void OldSourceKeepsCompilingWithDefaultMembers()
    {
        ITabStripSource source = new LegacySource();
        source.Tint(0).ShouldBe(TabTint.None);
        source.Badge(0).ShouldBeNull();
    }

    private readonly struct LegacySource : ITabStripSource
    {
        public int Count => 1;
        public string Label(int index) => "x";
        public string? Icon(int index) => null;
        public bool Enabled(int index) => true;
    }

    [Fact]
    public void TintAddsAnEdgeAndBadgeAddsAPillWithItsCount()
    {
        var plain = Build([new TabItem<int>("Alerts", 1)]);
        var tinted = Build([new TabItem<int>("Alerts", 1) { Tint = TabTint.NeedsYou, Badge = 3 }]);

        var colors = new TabBarColors();
        var mark = colors.TintMark(TabTint.NeedsYou, colors.ActiveBackground);
        All(tinted.Root).Count(n => n.Background == mark).ShouldBeGreaterThanOrEqualTo(2, "the edge band and the pill");
        Texts(tinted).ShouldContain("3");
        Texts(plain).ShouldNotContain("3");
        All(tinted.Root).Count.ShouldBeGreaterThan(All(plain.Root).Count);
    }

    [Fact]
    public void ABadgeOfNinetyNineOrMoreReadsNinetyNinePlus()
        => Texts(Build([new TabItem<int>("Alerts", 1) { Badge = 250 }])).ShouldContain("99+");

    [Fact]
    public void ABadgeWidensTheTabByItsPill()
    {
        var plain = Cell(Build([new TabItem<int>("Alerts", 1)]), 0);
        var badged = Cell(Build([new TabItem<int>("Alerts", 1) { Badge = 12 }]), 0);
        (badged.Width.Value - plain.Width.Value).ShouldBeGreaterThan(Measure("12"));
    }

    [Fact]
    public void AUniformRailCellDrawsTheEdgeButHasNoRoomForThePill()
    {
        var options = new TabStripOptions { Sizing = TabSizing.Uniform, Side = TabStripSide.Left, Metrics = Metrics };
        var strip = TabStripTree.Build<int>([new TabItem<int>("A", 1) { Tint = TabTint.New, Badge = 4 }], 0, null, null, 500f, Measure, options);
        Texts(strip).ShouldNotContain("4");
        All(strip.Root).ShouldContain(n => n.Background == options.Colors.TintMark(TabTint.New, options.Colors.ActiveBackground));
    }

    [Fact]
    public void TintAndBadgeSurviveTheSourceSnapshot()
    {
        var a = new TabItemsSource<int>([new TabItem<int>("A", 1) { Tint = TabTint.New, Badge = 1 }]);
        var b = new TabItemsSource<int>([new TabItem<int>("A", 1) { Tint = TabTint.NeedsYou, Badge = 1 }]);
        a.Holds(a.Snapshot()!).ShouldBeTrue();
        b.Holds(a.Snapshot()!).ShouldBeFalse("a changed tint rebuilds a kept strip");
    }

    [Fact]
    public void TintsComeFromThePaletteRoles_SoNightStaysRed()
    {
        foreach (var (name, palette) in Palettes)
        {
            var colors = TabBarColors.FromPalette(palette);
            colors.NewTint.ShouldBe(palette.Accent, name);
            colors.NeedsYouTint.ShouldBe(palette.Warn, name);
        }

        var night = TabBarColors.FromPalette(NotificationsRenderTests.Night);
        foreach (var plate in new[] { night.InactiveBackground, night.ActiveBackground })
        {
            foreach (var tint in new[] { TabTint.New, TabTint.NeedsYou })
            {
                var m = night.TintMark(tint, plate);
                ((int)m.Green).ShouldBeLessThanOrEqualTo(m.Red, $"night {tint} mark has no green cast");
                ((int)m.Blue).ShouldBeLessThanOrEqualTo(m.Red, $"night {tint} mark has no blue cast");
            }
        }
    }

    [Fact]
    public void ContrastInEveryPalette()
    {
        foreach (var (name, palette) in Palettes)
        {
            var colors = TabBarColors.FromPalette(palette);
            foreach (var plate in new[] { colors.InactiveBackground, colors.ActiveBackground, colors.HoverBackground ?? colors.ActiveBackground })
            {
                foreach (var tint in new[] { TabTint.New, TabTint.NeedsYou })
                {
                    var mark = colors.TintMark(tint, plate);
                    RGBAColor32.ContrastRatio(mark, plate).ShouldBeGreaterThanOrEqualTo(3f, $"{name} {tint} mark on its plate");
                    RGBAColor32.ContrastRatio(TabBarColors.BadgeInk(mark), mark).ShouldBeGreaterThanOrEqualTo(4.5f, $"{name} {tint} badge digits");
                }
            }
        }
    }

    [Fact]
    public void BellTabFollowsTheHandleRuleAndCount()
    {
        var feed = new NotificationFeed();
        var state = new NotificationsState();
        NotificationsLayout.BellTab(feed, state).ShouldBe((TabTint.None, (int?)null));

        feed.Post(new Notification { Title = "s", Severity = NotificationSeverity.Warn, Kind = NotificationKind.Staying }, DateTimeOffset.UnixEpoch);
        var (tint, badge) = NotificationsLayout.BellTab(feed, state);
        tint.ShouldBe(TabTint.NeedsYou);
        badge.ShouldBe(1);
    }

    [Fact]
    public void StripWidthZeroReturnsThePageWithNoDockToUnwrap()
    {
        var page = Builder.Spacer().Stretch();
        var colors = NotificationsColors.From(NotificationsRenderTests.Dark);
        var built = NotificationsLayout.Build(page, new NotificationFeed(), new NotificationsState(), colors, new NotificationsStyle { StripWidth = 0f });
        built.ShouldNotBeOfType<Node.Dock>();
        built.ShouldBeSameAs(page);
        NotificationsLayout.Build(page, new NotificationFeed(), new NotificationsState(), colors, new NotificationsStyle())
            .ShouldBeOfType<Node.Dock>();
    }

    private sealed class Widget(Renderer<RgbaImage> renderer) : PixelWidgetBase<RgbaImage>(renderer)
    {
        public Node Tree { get; set; } = Builder.Box(0, 0);

        public void Render(float width, float height)
        {
            BeginFrame();
            RenderLayout(Tree, new RectF32(0, 0, width, height), FontPath, DesignScale.One);
        }
    }

    private static RgbaImage Draw(UiPalette palette)
    {
        const int width = 560, height = 80;
        var colors = TabBarColors.FromPalette(palette);
        var strip = Build(
        [
            new TabItem<int>("Equipment", 1),
            new TabItem<int>("Notifications", 2) { Tint = TabTint.NeedsYou, Badge = 3 },
            new TabItem<int>("Sessions", 3) { Tint = TabTint.New, Badge = 120 },
        ], colors, active: 0);
        var renderer = new RgbaImageRenderer(width, height);
        renderer.Surface.Clear(palette.ContentBg);
        var widget = new Widget(renderer) { FontPath = FontPath };
        widget.Tree = Builder.VStack(Builder.Spacer().HFixed(10f), strip.Root.HFixed(Metrics.Thickness), Builder.Spacer().HStar()).Stretch();
        widget.Render(width, height);
        return renderer.Surface;
    }

    [Theory]
    [InlineData("dark")]
    [InlineData("light")]
    [InlineData("night")]
    public void TintedBadgedStrip(string name)
        => CompareBaseline(Draw(Palettes.First(p => p.Name == name).Palette), $"tab_tint_badge_{name}.png");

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
