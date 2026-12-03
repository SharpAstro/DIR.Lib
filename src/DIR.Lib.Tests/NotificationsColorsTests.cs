using System;
using System.Collections.Generic;
using System.Linq;
using DIR.Lib.Notifications;
using Shouldly;

namespace DIR.Lib.Tests;

/// <summary>The tint roles of <see cref="NotificationsColors"/> and how a <see cref="UiTheme"/> fills them.</summary>
public sealed class NotificationsColorsTests
{
    private static RGBAColor32 C(byte r, byte g, byte b) => new(r, g, b, 0xff);

    private static UiPalette MultiHue() => new()
    {
        ContentBg = C(0x10, 0x13, 0x18),
        PanelBg = C(0x17, 0x1b, 0x22),
        HeaderBg = C(0x1e, 0x23, 0x2c),
        Separator = C(0x2a, 0x30, 0x39),
        BodyText = C(0xe2, 0xe6, 0xec),
        DimText = C(0x8b, 0x93, 0x9f),
        Accent = C(0x7c, 0xc4, 0xff),
        Selection = C(0x3c, 0x44, 0x4f),
        Info = C(0x7c, 0xc4, 0xff),
        Warn = C(0xe8, 0xa3, 0x3c),
        Error = C(0xff, 0x7a, 0x70),
        Success = C(0x5c, 0xd0, 0x7a),
    };

    private static UiPalette NightRed() => new()
    {
        ContentBg = C(0, 0, 0),
        PanelBg = C(0x10, 0, 0),
        HeaderBg = C(0x18, 0, 0),
        Separator = C(0x40, 0, 0),
        BodyText = C(0xc0, 0x20, 0x20),
        DimText = C(0x80, 0x10, 0x10),
        Accent = C(0xff, 0x30, 0x30),
        Selection = C(0x50, 0, 0),
        Info = C(0xc0, 0x20, 0x20),
        Warn = C(0xff, 0x40, 0x30),
        Error = C(0xff, 0x20, 0x20),
    };

    private static UiMetrics Metrics(float radius = 6f) => new UiMetrics(14, 8, 28, 24, 28) with { CornerRadius = radius };

    [Fact]
    public void FromThemeFillsEveryRole()
    {
        var p = MultiHue() with { RaisedBg = C(0x22, 0x28, 0x31), Edge = C(0x55, 0x5d, 0x68) };
        var shadow = new DIR.Lib.Layout.ShadowStyle { OffsetY = 4, Blur = 12, Color = new RGBAColor32(0, 0, 0, 100) };
        var c = NotificationsColors.From(new UiTheme { Palette = p, Metrics = Metrics(10) with { Shadow = shadow } });

        c.Info.ShouldBe(p.Info);
        c.Warn.ShouldBe(p.Warn);
        c.Error.ShouldBe(p.Error);
        c.Success.ShouldBe(p.Success);
        c.Surface.ShouldBe(p.HeaderBg);
        c.Card.ShouldBe(p.PanelBg);
        c.Text.ShouldBe(p.BodyText);
        c.Dim.ShouldBe(p.DimText);
        c.Separator.ShouldBe(p.Separator);
        c.Raised.ShouldBe(p.RaisedBg);
        c.Edge.ShouldBe(p.Edge);
        c.CornerRadius.ShouldBe(10f);
        c.Shadow.ShouldBe(shadow);
        c.OneHue.ShouldBeFalse();
        c.ToastShadow.ShouldBe(shadow);
    }

    [Fact]
    public void FromPaletteAloneKeepsWorking()
    {
        var c = NotificationsColors.From(MultiHue());
        c.Raised.ShouldBe(C(0x17, 0x1b, 0x22));
        c.CornerRadius.ShouldBe(6f);
    }

    [Fact]
    public void AnInitializerWrittenFor1186StillCompilesAndDefaultsTheNewRoles()
    {
        var c = new NotificationsColors
        {
            Info = C(1, 2, 3), Warn = C(4, 5, 6), Error = C(7, 8, 9), Success = C(10, 11, 12),
            Surface = C(20, 20, 20), Card = C(30, 30, 30), Text = C(250, 250, 250), Dim = C(120, 120, 120),
            Separator = C(60, 60, 60), Track = C(70, 70, 70),
        };
        c.Raised.ShouldBe(c.Card);
        c.Edge.ShouldBe(c.Separator);
        c.OneHue.ShouldBeFalse();
        c.OnSeverity.ShouldBeNull();
    }

    [Fact]
    public void TintedFillAndEdgeMixTheSeverityIntoRaised()
    {
        var c = NotificationsColors.From(MultiHue());
        c.TintedFill(NotificationSeverity.Error).ShouldBe(RGBAColor32.Mix(c.Raised, c.Error, 0.15f));
        c.TintedEdge(NotificationSeverity.Warn).ShouldBe(c.Warn);
        c.TintedFill(NotificationSeverity.Error).ShouldNotBe(c.Raised);
    }

    [Fact]
    public void OneHuePaletteFallsBackToPlainRaisedAnEdgeAt3To1AndNoShadow()
    {
        var c = NotificationsColors.From(NightRed());
        c.OneHue.ShouldBeTrue();
        foreach (var s in new[] { NotificationSeverity.Info, NotificationSeverity.Warn, NotificationSeverity.Error, NotificationSeverity.Success })
        {
            c.TintedFill(s).ShouldBe(c.Raised);
            c.TintedEdge(s).ShouldBe(c.EdgeOnPage());
            RGBAColor32.ContrastRatio(c.TintedEdge(s), c.Page).ShouldBeGreaterThanOrEqualTo(3f);
        }
        c.ToastShadow.ShouldBeNull();
    }

    [Fact]
    public void AMultiHueEdgeThatMissesThreeToOneAgainstThePageIsMovedTowardText()
    {
        var c = NotificationsColors.From(NightRed()) with { OneHue = false };
        var yellow = c with { Page = c.Warn, Text = new RGBAColor32(0, 0, 0, 255) };
        RGBAColor32.ContrastRatio(yellow.Warn, yellow.Page).ShouldBeLessThan(3f);
        var edge = yellow.TintedEdge(NotificationSeverity.Warn);
        edge.ShouldNotBe(yellow.Warn);
        RGBAColor32.ContrastRatio(edge, yellow.Page).ShouldBeGreaterThanOrEqualTo(3f);
    }

    [Fact]
    public void AFullyTransparentShadowIsNone()
    {
        var c = NotificationsColors.From(MultiHue()) with { Shadow = new DIR.Lib.Layout.ShadowStyle { Color = new RGBAColor32(0, 0, 0, 0) } };
        c.ToastShadow.ShouldBeNull();
    }

    [Fact]
    public void InkOnFilledSeverityContrastsAndAStatedOneWins()
    {
        var c = NotificationsColors.From(MultiHue());
        foreach (var s in new[] { NotificationSeverity.Info, NotificationSeverity.Warn, NotificationSeverity.Error, NotificationSeverity.Success })
            RGBAColor32.ContrastRatio(c.InkOn(s), c.Of(s)).ShouldBeGreaterThanOrEqualTo(4.5f);
        var ink = C(9, 9, 9);
        (c with { OnSeverity = ink }).InkOn(NotificationSeverity.Info).ShouldBe(ink);
    }

    private static readonly NotificationSeverity[] AllSeverities =
        [NotificationSeverity.Info, NotificationSeverity.Warn, NotificationSeverity.Error, NotificationSeverity.Success];

    public static TheoryData<string> PaletteNames => new() { "night", "dark", "light", "onehue" };

    private static NotificationsColors ColorsOf(string name) => name switch
    {
        "night" => NotificationsRenderTests.NightColors(),
        "dark" => NotificationsColors.From(NotificationsRenderTests.Dark),
        "light" => NotificationsColors.From(NotificationsRenderTests.Light),
        _ => NotificationsColors.From(NotificationsRenderTests.OneHue),
    };

    [Theory]
    [MemberData(nameof(PaletteNames))]
    public void TitleMessageSourceAndPlainButtonReach4Point5AndTheCloseCross3AgainstTheFillDrawn(string palette)
    {
        var c = ColorsOf(palette);
        foreach (var s in AllSeverities)
        {
            var fill = c.TintedFill(s);
            RGBAColor32.ContrastRatio(c.TextOn(fill), fill).ShouldBeGreaterThanOrEqualTo(4.5f, $"{palette} title {s}");
            RGBAColor32.ContrastRatio(c.BodyOn(fill), fill).ShouldBeGreaterThanOrEqualTo(4.5f, $"{palette} body {s}");
            RGBAColor32.ContrastRatio(c.DimOn(fill), fill).ShouldBeGreaterThanOrEqualTo(4.5f, $"{palette} source {s}");
            RGBAColor32.ContrastRatio(c.CrossOn(fill), fill).ShouldBeGreaterThanOrEqualTo(3f, $"{palette} close {s}");
            RGBAColor32.ContrastRatio(c.TextOn(c.Card), c.Card).ShouldBeGreaterThanOrEqualTo(4.5f, $"{palette} row ink");
        }
    }

    [Fact]
    public void TheNightPalettesPlainBlackMissesSoTheInkMovesAndStaysRed()
    {
        var c = NotificationsRenderTests.NightColors();
        RGBAColor32.ContrastRatio(c.Text, c.Raised).ShouldBeLessThan(4.5f);
        var fill = c.TintedFill(NotificationSeverity.Error);
        var ink = c.TextOn(fill);
        ink.ShouldNotBe(c.Text);
        ink.Red.ShouldBeGreaterThan(ink.Green);
    }

    [Fact]
    public void ATintBacksOffOnlyWhereTheInkThenKeepsAA()
    {
        var c = NotificationsColors.From(NotificationsRenderTests.Dark) with { TintAmount = 0.9f };
        var fill = c.TintedFill(NotificationSeverity.Warn);
        RGBAColor32.ContrastRatio(c.Text, fill).ShouldBeGreaterThanOrEqualTo(4.5f);
        fill.ShouldNotBe(RGBAColor32.Mix(c.Raised, c.Warn, 0.9f));
        var plain = NotificationsColors.From(NotificationsRenderTests.Dark);
        plain.TintedFill(NotificationSeverity.Warn).ShouldBe(RGBAColor32.Mix(plain.Raised, plain.Warn, 0.15f));
    }

    [Fact]
    public void AHostsToastInkIsWhatIsDrawn()
    {
        var ink = C(1, 2, 3);
        var c = NotificationsRenderTests.NightColors() with { ToastInk = ink };
        var fill = c.TintedFill(NotificationSeverity.Info);
        c.TextOn(fill).ShouldBe(ink);
        c.BodyOn(fill).ShouldBe(ink);
        c.CrossOn(fill).ShouldBe(ink);
    }

    // ---- the ink drawn, read from the arranged toasts (R1.5) ----

    private sealed class FloatCtx : DIR.Lib.Layout.IMeasureContext<float>
    {
        public DIR.Lib.Layout.Size<float> MeasureText(ReadOnlySpan<char> text, float fontSize) => new(text.Length * fontSize * 0.55f, fontSize * 1.2f);
        public float ToSurface(float designUnits) => designUnits;
    }

    private static readonly DateTimeOffset At0 = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    /// <summary>A staying toast (action, plain Dismiss, message, source) and a fading one (Close cross), both of the given severity (Error by default).</summary>
    private static NotificationFeed TwoToasts(NotificationSeverity severity = NotificationSeverity.Error)
    {
        var feed = new NotificationFeed { MaxToasts = 5 };
        feed.Post(new Notification { Title = "Camera lost", Text = "Reconnect to resume.", Source = "camera", Severity = severity,
            Kind = NotificationKind.Staying, ActionLabel = "Reconnect", Action = () => { } }, At0);
        feed.Post(new Notification { Title = "Focus failed", Text = "Star too faint.", Source = "focuser", Severity = severity,
            Kind = NotificationKind.Fading }, At0);
        feed.Advance(At0);
        return feed;
    }

    /// <summary>Each text and icon leaf drawn inside a toast card, with the fill actually under it: the nearest node painted
    /// before it that has a Background and holds its rect (the card, or a filled button on it).</summary>
    private static List<(DIR.Lib.Layout.Content Content, RGBAColor32 Under)> InkOnToasts(NotificationsColors c, NotificationSeverity severity = NotificationSeverity.Error)
    {
        var tree = NotificationsLayout.Build(DIR.Lib.Layout.Builder.Spacer().Stretch(), TwoToasts(severity), new NotificationsState(), c,
            new NotificationsStyle { MaxToasts = 5 });
        var all = DIR.Lib.Layout.Engine.Arrange(tree, new Rect<float>(0, 0, 1000, 700), new FloatCtx()).ToList();
        static bool Holds(Rect<float> o, Rect<float> i)
            => i.X >= o.X - 0.01f && i.Y >= o.Y - 0.01f && i.X + i.Width <= o.X + o.Width + 0.01f && i.Y + i.Height <= o.Y + o.Height + 0.01f;
        var fills = AllSeverities.Select(c.TintedFill).ToHashSet();
        var cards = all.Where(a => a.Node.IsSurface && a.Node.Background is { } b && fills.Contains(b)).ToList();
        cards.Count.ShouldBe(2, "one card per toast");

        var found = new List<(DIR.Lib.Layout.Content, RGBAColor32)>();
        for (var i = 0; i < all.Count; i++)
        {
            if (all[i].Node is not DIR.Lib.Layout.Node.Leaf { Content: DIR.Lib.Layout.Content.Text or DIR.Lib.Layout.Content.Icon } leaf
                || !cards.Any(k => Holds(k.Bounds, all[i].Bounds)))
            {
                continue;
            }

            var under = Enumerable.Range(0, i).Reverse().Select(j => all[j])
                .First(a => a.Node.Background is not null && Holds(a.Bounds, all[i].Bounds)).Node.Background!.Value;
            found.Add((leaf.Content, under));
        }

        return found;
    }

    private static string TextOf(DIR.Lib.Layout.Content content) => content is DIR.Lib.Layout.Content.Text t ? t.Value : "";

    public static TheoryData<string, NotificationSeverity> PaletteBySeverity()
    {
        var data = new TheoryData<string, NotificationSeverity>();
        foreach (var p in new[] { "night", "dark", "light", "onehue" })
            foreach (var s in AllSeverities)
                data.Add(p, s);
        return data;
    }

    [Theory]
    [MemberData(nameof(PaletteBySeverity))]
    public void TheInkDrawnOnEachToastReachesAAAgainstTheCardsFill(string palette, NotificationSeverity severity)
    {
        var c = ColorsOf(palette);
        var found = InkOnToasts(c, severity);
        var texts = found.Select(f => TextOf(f.Content)).ToList();
        foreach (var expected in new[] { "Camera lost", "camera", "Reconnect", "Dismiss", "Focus failed", "focuser" })
            texts.ShouldContain(expected, $"{palette}: {expected} is drawn on a card");
        texts.ShouldContain(t => t.Contains("resume", StringComparison.Ordinal), $"{palette}: the message is drawn");
        found.Select(f => f.Content).OfType<DIR.Lib.Layout.Content.Icon>().Any(i => i.Kind == DIR.Lib.Layout.IconKind.Close)
            .ShouldBeTrue($"{palette}: the Close cross is drawn");

        foreach (var (content, under) in found)
        {
            switch (content)
            {
                case DIR.Lib.Layout.Content.Text t:
                    RGBAColor32.ContrastRatio(t.Color, under).ShouldBeGreaterThanOrEqualTo(4.5f, $"{palette} \"{t.Value}\" on {under}");
                    break;
                case DIR.Lib.Layout.Content.Icon ic:
                    RGBAColor32.ContrastRatio(ic.Color, under).ShouldBeGreaterThanOrEqualTo(3f, $"{palette} {ic.Kind} on {under}");
                    break;
            }
        }
    }

    [Fact]
    public void AHostsToastInkIsTheColourOnTheTitleMessagePlainButtonAndCrossDrawn()
    {
        var ink = C(1, 2, 3);
        var found = InkOnToasts(NotificationsRenderTests.NightColors() with { ToastInk = ink });
        RGBAColor32 TextInk(Func<string, bool> match) => found.Select(f => f.Content).OfType<DIR.Lib.Layout.Content.Text>().First(t => match(t.Value)).Color;

        TextInk(v => v == "Camera lost").ShouldBe(ink, "staying title");
        TextInk(v => v == "Focus failed").ShouldBe(ink, "fading title");
        TextInk(v => v.Contains("resume", StringComparison.Ordinal)).ShouldBe(ink, "message");
        TextInk(v => v == "Dismiss").ShouldBe(ink, "plain button");
        // Night's Dim misses AA on every fill, so DimOn falls back to TextOn (the host ink); a palette whose Dim
        // reaches 4.5:1 shows the rule: the source keeps its own dim ink (R1.6).
        var dark = InkOnToasts(NotificationsColors.From(NotificationsRenderTests.Dark) with { ToastInk = ink });
        dark.Select(f => f.Content).OfType<DIR.Lib.Layout.Content.Text>().First(t => t.Value == "camera").Color
            .ShouldNotBe(ink, "the source keeps its dim ink (R1.6)");
        found.Select(f => f.Content).OfType<DIR.Lib.Layout.Content.Icon>().Single(i => i.Kind == DIR.Lib.Layout.IconKind.Close).Color
            .ShouldBe(ink, "Close cross");
    }

    [Fact]
    public void UiMetricsDefaultsSurviveDefaultStruct()
    {
        var m = default(UiMetrics);
        m.CornerRadius.ShouldBe(6f);
        m.Shadow.ShouldBe(UiMetrics.DefaultShadow);
        UiMetrics.DefaultShadow.OffsetX.ShouldBe(0f);
        UiMetrics.DefaultShadow.OffsetY.ShouldBe(1f);
        UiMetrics.DefaultShadow.Blur.ShouldBe(2f);
        UiMetrics.DefaultShadow.Color.Alpha.ShouldBe((byte)140);
    }
}
