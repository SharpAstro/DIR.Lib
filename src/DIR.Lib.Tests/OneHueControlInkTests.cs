using Shouldly;

namespace DIR.Lib.Tests;

/// <summary>
/// The neutral control roles on a one-hue palette (pilot's Night, red on black): <see cref="UiPalette.ControlText"/>, the
/// fills stepped toward the ink's hue, the edge, and the Destructive ink (DIR.Lib #397). A multi-hue palette must give the
/// colours it gave before, stated here as literals taken from main.
/// </summary>
public sealed class OneHueControlInkTests
{
    private static RGBAColor32 C(byte r, byte g, byte b) => new(r, g, b, 0xff);

    // Modelled on pilot's Night: BodyText c80000 reads only about 3.4:1 even on black.
    private static UiPalette Night() => new()
    {
        ContentBg = C(0, 0, 0), PanelBg = C(0x0a, 0, 0), HeaderBg = C(0x14, 0, 0), Separator = C(0x40, 0, 0),
        BodyText = C(0xc8, 0, 0), DimText = C(0x90, 0, 0), Accent = C(0xc8, 0, 0), Selection = C(0x50, 0, 0),
        Info = C(0xc8, 0, 0), Warn = C(0xc8, 0, 0), Error = C(0xc8, 0, 0),
    };

    private static UiPalette MultiHueDark() => new()
    {
        ContentBg = C(0x10, 0x13, 0x18), PanelBg = C(0x17, 0x1b, 0x22), HeaderBg = C(0x1e, 0x23, 0x2c), Separator = C(0x2a, 0x30, 0x39),
        BodyText = C(0xe2, 0xe6, 0xec), DimText = C(0x8b, 0x93, 0x9f), Accent = C(0x7c, 0xc4, 0xff), Selection = C(0x3c, 0x44, 0x4f),
        Info = C(0x7c, 0xc4, 0xff), Warn = C(0xe8, 0xa3, 0x3c), Error = C(0xff, 0x7a, 0x70),
    };

    private static UiPalette Light() => new()
    {
        ContentBg = C(0xf5, 0xf6, 0xf8), PanelBg = C(0xff, 0xff, 0xff), HeaderBg = C(0xe8, 0xea, 0xee), Separator = C(0xd0, 0xd4, 0xda),
        BodyText = C(0x20, 0x24, 0x2c), DimText = C(0x5a, 0x62, 0x6e), Accent = C(0x1a, 0x6f, 0xd0), Selection = C(0xc8, 0xdc, 0xf5),
        Info = C(0x1a, 0x6f, 0xd0), Warn = C(0xb3, 0x6b, 0x00), Error = C(0xc6, 0x28, 0x28), Success = C(0x1e, 0x8e, 0x3e),
    };

    private static string Hex(RGBAColor32 c) => $"{c.Red:x2}{c.Green:x2}{c.Blue:x2}";

    private static string Roles(UiPalette p)
        => $"{Hex(p.ControlFill)} {Hex(p.ControlFillHover)} {Hex(p.ControlFillPressed)} {Hex(p.ControlEdge)} {Hex(p.ControlText)}";

    private static float Least(RGBAColor32 ink, ButtonStyle s)
        => MathF.Min(RGBAColor32.ContrastRatio(ink, s.RestFill ?? s.HoverFill),
            MathF.Min(RGBAColor32.ContrastRatio(ink, s.HoverFill), RGBAColor32.ContrastRatio(ink, s.PressedFill)));

    private static bool InOneHue(RGBAColor32 c) => c.Green == 0 || (c.Red >= c.Green && c.Red >= c.Blue && c.Green == c.Blue);

    [Fact]
    public void NightControlsReadFourPointFiveOnRestHoverAndPressed()
    {
        var p = Night();
        p.IsOneHue.ShouldBeTrue();
        var styles = ControlStyles.For(p, new UiMetrics());

        Least(styles.Standard.Ink, styles.Standard).ShouldBeGreaterThanOrEqualTo(4.5f);
        Least(styles.Subtle.Ink, styles.Standard).ShouldBeGreaterThanOrEqualTo(4.5f);
        Least(styles.DestructiveOrDerived.Ink, styles.DestructiveOrDerived).ShouldBeGreaterThanOrEqualTo(4.5f);
        var chip = styles.ChipOrDerived;
        RGBAColor32.ContrastRatio(chip.OffInk, chip.OffFill).ShouldBeGreaterThanOrEqualTo(4.5f);
        RGBAColor32.ContrastRatio(chip.OffInk, chip.OffHoverFill).ShouldBeGreaterThanOrEqualTo(4.5f);
        RGBAColor32.ContrastRatio(chip.OffInk, chip.OffPressedFill).ShouldBeGreaterThanOrEqualTo(4.5f);
        RGBAColor32.ContrastRatio(p.ControlEdge, p.PanelBg).ShouldBeGreaterThanOrEqualTo(3f);
    }

    [Fact]
    public void NightFillsEdgeAndInkStayInTheOneHue()
    {
        var p = Night();
        foreach (var c in new[] { p.ControlFill, p.ControlFillHover, p.ControlFillPressed, p.ControlEdge, p.ControlText })
        {
            InOneHue(c).ShouldBeTrue(Hex(c));
        }
        p.ControlText.ShouldBe(C(0xff, 0, 0));
        // Fills step toward the hue, further for hover and pressed.
        p.ControlFillHover.Red.ShouldBeGreaterThan(p.ControlFill.Red);
        p.ControlFillPressed.Red.ShouldBeGreaterThan(p.ControlFillHover.Red);
        ControlStyles.For(p, new UiMetrics()).DestructiveOrDerived.Ink.ShouldBe(C(0xff, 0, 0));
    }

    [Fact]
    public void AStatedControlTextWins()
        => (Night() with { ControlText = C(1, 2, 3) }).ControlText.ShouldBe(C(1, 2, 3));

    [Fact]
    public void MultiHueDarkAndLightPalettesDeriveAsBefore()
    {
        // fill hover pressed edge ink, taken from main before the one-hue rule.
        Roles(MultiHueDark()).ShouldBe("25292f 32363b 3e4247 6f7176 e2e6ec");
        Roles(Light()).ShouldBe("f0f0f0 e2e2e2 d4d4d4 919191 20242c");
        ControlStyles.For(MultiHueDark(), new UiMetrics()).Standard.Ink.ShouldBe(MultiHueDark().BodyText);
        ControlStyles.For(Light(), new UiMetrics()).Standard.Ink.ShouldBe(Light().BodyText);
    }

    [Fact]
    public void MultiHuePaletteWhoseBodyTextMissesOnAFillKeepsBodyText()
    {
        // #666666 on d4d4d4 is about 3.9:1: it misses 4.5:1 on the pressed fill, and must still be used as is.
        var p = Light() with { BodyText = C(0x66, 0x66, 0x66) };
        RGBAColor32.ContrastRatio(p.BodyText, p.ControlFillPressed).ShouldBeLessThan(4.5f);
        p.ControlText.ShouldBe(p.BodyText);
        ControlStyles.For(p, new UiMetrics()).Standard.Ink.ShouldBe(p.BodyText);
        ControlStyles.For(p, new UiMetrics()).Subtle.Ink.ShouldBe(p.BodyText);
    }

    [Fact]
    public void NightStatingOneFillKeepsTheHueEdgeAndTheOtherFillsStayStepped()
    {
        var p = Night() with { ControlFill = C(0x20, 0, 0) };
        InOneHue(p.ControlEdge).ShouldBeTrue(Hex(p.ControlEdge));
        p.ControlEdge.ShouldBe(Night().ControlEdge);
        RGBAColor32.ContrastRatio(p.ControlEdge, p.PanelBg).ShouldBeGreaterThanOrEqualTo(3f);
    }

    [Fact]
    public void NightBacksOffTheFillsWhenEvenTheBrightHueMissesOnTheStrongestFill()
    {
        // On a black PanelBg pure red already reads on every fill at full scale, so the back-off never runs. A PanelBg of
        // 14_00_00 makes ff0000 miss 4.5:1 on the strongest fill (3e0000, 4.36:1) until the fills are scaled to 0.8.
        var p = Night() with { BodyText = C(0x70, 0, 0), PanelBg = C(0x14, 0, 0) };
        p.IsOneHue.ShouldBeTrue();
        var red = C(0xff, 0, 0);
        RGBAColor32.ContrastRatio(red, RGBAColor32.Mix(p.PanelBg, red, 0.18f)).ShouldBeLessThan(4.5f);

        p.ControlFillPressed.Red.ShouldBeLessThan(RGBAColor32.Mix(p.PanelBg, red, 0.18f).Red);
        p.ControlFillPressed.Red.ShouldBeGreaterThan(p.ControlFillHover.Red);
        p.ControlFillHover.Red.ShouldBeGreaterThan(p.ControlFill.Red);
        foreach (var c in new[] { p.ControlFill, p.ControlFillHover, p.ControlFillPressed, p.ControlEdge, p.ControlText })
        {
            InOneHue(c).ShouldBeTrue(Hex(c));
        }
        foreach (var fill in new[] { p.ControlFill, p.ControlFillHover, p.ControlFillPressed })
        {
            RGBAColor32.ContrastRatio(p.ControlText, fill).ShouldBeGreaterThanOrEqualTo(4.5f, Hex(fill));
        }
        RGBAColor32.ContrastRatio(p.ControlEdge, p.PanelBg).ShouldBeGreaterThanOrEqualTo(3f);
    }

    [Fact]
    public void NightSwitchOffKnobEdgeAndLabelReadAndStayInTheHue()
    {
        var p = Night();
        var sw = ControlStyles.For(p, new UiMetrics()).SwitchOrDerived;

        RGBAColor32.ContrastRatio(sw.OffKnob, sw.OffFill).ShouldBeGreaterThanOrEqualTo(3f);
        RGBAColor32.ContrastRatio(sw.OffKnob, sw.OffHoverFill).ShouldBeGreaterThanOrEqualTo(3f);
        RGBAColor32.ContrastRatio(sw.OffHoverKnobOrDerived, sw.OffHoverFill).ShouldBeGreaterThanOrEqualTo(3f);
        RGBAColor32.ContrastRatio(sw.OffEdge!.Value, p.PanelBg).ShouldBeGreaterThanOrEqualTo(3f);
        RGBAColor32.ContrastRatio(sw.LabelInk, p.PanelBg).ShouldBeGreaterThanOrEqualTo(4.5f);
        sw.OffKnobEdge.ShouldBeNull();
        sw.LabelInk.ShouldBe(p.ControlText);
        // DimText (900000) misses 3:1 on the off track, so the disabled ink is the control ink dimmed toward it.
        RGBAColor32.ContrastRatio(sw.DisabledInkOrDerived, sw.OffFill).ShouldBeGreaterThanOrEqualTo(3f);
        RGBAColor32.ContrastRatio(sw.DisabledInkOrDerived, p.PanelBg).ShouldBeGreaterThanOrEqualTo(3f);
        foreach (var c in new[] { sw.OffKnob, sw.OffHoverKnobOrDerived, sw.OffEdge.Value, sw.LabelInk, sw.DisabledInkOrDerived, sw.OffFill, sw.OffHoverFill })
        {
            InOneHue(c).ShouldBeTrue(Hex(c));
        }
    }
}
