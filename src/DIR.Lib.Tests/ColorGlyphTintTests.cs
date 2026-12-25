using System;
using System.IO;
using Shouldly;
using Xunit;

namespace DIR.Lib.Tests;

/// <summary>
/// <see cref="Renderer{TSurface}.ColorGlyphTint"/> (SharpAstro/.github#33): with a tint set, the CPU renderer draws a colour glyph in the tint's
/// colours only, through <c>DrawText</c> and <c>DrawGlyphBitmap</c> alike, still faded with the text; without one it keeps its own colours;
/// and text that is not a colour glyph is drawn in its own ink either way.
/// </summary>
public class ColorGlyphTintTests
{
    private static readonly RGBAColor32 Black = new(0, 0, 0, 255);

    // A night palette in reds only, as pilot's.
    private static readonly GlyphTint Night = new(new RGBAColor32(0x40, 0, 0), new RGBAColor32(0xf0, 0, 0));

    private static string EmojiFont => Path.Combine(AppContext.BaseDirectory, "Fonts", "Noto-COLRv1.ttf");

    private static string TextFont => Path.Combine(AppContext.BaseDirectory, "Fonts", "DejaVuSans.ttf");

    // U+1F504, the arrows going round on a blue tile: the glyph a silhouette made a plain square in the samples.
    private const string Arrows = "\U0001F504";

    private static RgbaImageRenderer Draw(string text, string font, RGBAColor32 ink, GlyphTint? tint, RGBAColor32? ground = null)
    {
        var renderer = new RgbaImageRenderer(64, 64) { ColorGlyphTint = tint };
        renderer.Surface.Clear(ground ?? Black);
        renderer.DrawText(text, font, 32f, ink, new RectInt(new PointInt(64, 64), new PointInt(0, 0)), TextAlign.Near, TextAlign.Near);
        return renderer;
    }

    private static (long Red, long Green, long Blue) Sums(RgbaImageRenderer renderer)
    {
        long r = 0, g = 0, b = 0;
        var pixels = renderer.Surface.Pixels;
        for (var i = 0; i < pixels.Length; i += 4)
        {
            r += pixels[i];
            g += pixels[i + 1];
            b += pixels[i + 2];
        }
        return (r, g, b);
    }

    [Fact]
    public void WithATintAColourGlyphIsDrawnInItsColoursOnly()
    {
        File.Exists(EmojiFont).ShouldBeTrue("the Noto COLRv1 fixture is copied to the test output");

        using var own = Draw(Arrows, EmojiFont, new RGBAColor32(255, 255, 255), tint: null);
        using var night = Draw(Arrows, EmojiFont, new RGBAColor32(255, 255, 255), Night);

        Sums(own).Blue.ShouldBeGreaterThan(0, "without a tint the tile is blue");
        var (red, green, blue) = Sums(night);
        red.ShouldBeGreaterThan(0, "drawn at all");
        (green, blue).ShouldBe((0L, 0L), "under the night tint nothing but red is drawn");
    }

    [Fact]
    public void ATintedColourGlyphStillFadesWithTheText()
    {
        using var full = Draw(Arrows, EmojiFont, new RGBAColor32(255, 255, 255, 255), Night);
        using var half = Draw(Arrows, EmojiFont, new RGBAColor32(255, 255, 255, 128), Night);

        ((double)Sums(half).Red / Sums(full).Red).ShouldBe(128.0 / 255.0, 0.02);
    }

    /// <summary>
    /// The sun and the snowflake of tianwen's planner, each of a few shades close together, are as readable on black in its night tint as an icon has to be. With
    /// SharpAstro.Fonts 3.3 both came out near black: the tint drew their darker half in its dark end, which the rim of earlier versions had kept it from
    /// (SharpAstro/Fonts.Lib#58).
    /// </summary>
    [Theory]
    [InlineData("\u2600")]
    [InlineData("\u2744")]
    public void AGlyphOfAFewShadesIsReadInANightTint(string text)
    {
        using var own = Draw(text, EmojiFont, new RGBAColor32(255, 255, 255), tint: null);
        using var night = Draw(text, EmojiFont, new RGBAColor32(255, 255, 255), new GlyphTint(Black, new RGBAColor32(0xff, 0x6a, 0)));

        // In their own colours both are light on black all over, so what is read there is the glyph. Of the sun 0.87 was read at night with Fonts 3.2, 0.03 with 3.3 and
        // 0.87 with 3.4, of the snowflake 0.52, 0.09 and 0.44, each over that version's own count of the glyph.
        var glyph = PixelsThatStandOff(own, Black, 3);
        glyph.ShouldBeGreaterThan(200, "drawn at all");
        ((double)PixelsThatStandOff(night, Black, 3) / glyph).ShouldBeGreaterThan(0.4, "it is still read at night");
    }

    /// <summary>
    /// The house and the target of tianwen's side bar keep their outline on its selected row at night. With SharpAstro.Fonts 3.4 the red roof of the one and the outer
    /// ring of the other were as dark as the row: the tint drew a glyph's darkest pixels in its dark end, whatever they were (SharpAstro/Fonts.Lib#59).
    /// </summary>
    [Theory]
    [InlineData("\U0001F3E0")]
    [InlineData("\U0001F3AF")]
    public void AGlyphKeepsItsOutlineOnALitRowInANightTint(string text)
    {
        var row = new RGBAColor32(0x3a, 0x10, 0);
        using var own = Draw(text, EmojiFont, new RGBAColor32(255, 255, 255), tint: null, row);
        using var night = Draw(text, EmojiFont, new RGBAColor32(255, 255, 255), new GlyphTint(Black, new RGBAColor32(0xff, 0x6a, 0)), row);

        var glyph = PixelsThatStandOff(own, row, 1.5);
        glyph.ShouldBeGreaterThan(400, "drawn at all");
        ((double)PixelsThatStandOff(night, row, 1.5) / glyph).ShouldBeGreaterThan(0.8, "all of it is told apart from the row at night too");
    }

    // How many pixels have this contrast to the ground: 3:1 is what a part of an icon needs to be read, 1.5:1 to be told apart.
    private static int PixelsThatStandOff(RgbaImageRenderer renderer, RGBAColor32 ground, double contrast)
    {
        var pixels = renderer.Surface.Pixels;
        var count = 0;
        for (var i = 0; i < pixels.Length; i += 4)
        {
            if (RGBAColor32.ContrastRatio(new RGBAColor32(pixels[i], pixels[i + 1], pixels[i + 2]), ground) >= contrast)
            {
                count++;
            }
        }
        return count;
    }

    [Fact]
    public void TextThatIsNotAColourGlyphKeepsItsInkUnderATint()
    {
        var ink = new RGBAColor32(0x20, 0xc0, 0x60);

        using var plain = Draw("Ag", TextFont, ink, tint: null);
        using var tinted = Draw("Ag", TextFont, ink, Night);

        tinted.Surface.Pixels.ShouldBe(plain.Surface.Pixels);
    }

    /// <summary>
    /// SharpAstro/.github#35: a palette carries its tint and <see cref="Renderer{TSurface}.UsePalette(UiPalette)"/> hands it to the renderer,
    /// so an app states its night colours in the palette and sets no tint itself; a palette without one turns a tint off again.
    /// </summary>
    [Fact]
    public void UsePaletteDrawsAColourGlyphAsThePaletteSays()
    {
        var day = Prototyping.Prototype.DefaultTheme.Palette;
        var night = day with { ColorGlyphTint = Night };
        day.ColorGlyphTint.ShouldBeNull("a palette has no tint unless it states one");

        using var own = Draw(Arrows, EmojiFont, new RGBAColor32(255, 255, 255), tint: null);
        using var renderer = new RgbaImageRenderer(64, 64);
        void Frame(UiPalette palette)
        {
            renderer.UsePalette(palette);
            renderer.Surface.Clear(Black);
            renderer.DrawText(Arrows, EmojiFont, 32f, new RGBAColor32(255, 255, 255), new RectInt(new PointInt(64, 64), new PointInt(0, 0)), TextAlign.Near, TextAlign.Near);
        }

        Frame(night);
        renderer.ColorGlyphTint.ShouldBe(Night);
        var (red, green, blue) = Sums(renderer);
        red.ShouldBeGreaterThan(0, "drawn at all");
        (green, blue).ShouldBe((0L, 0L), "the night palette's tint leaves nothing but red");

        Frame(day);
        renderer.ColorGlyphTint.ShouldBeNull();
        renderer.Surface.Pixels.ShouldBe(own.Surface.Pixels, "a palette without a tint draws the glyph in its own colours again");
    }

    [Fact]
    public void DrawGlyphBitmapTintsAColourGlyphToo()
    {
        var glyph = new RgbaGlyphBitmap([0, 0, 0, 255, 255, 255, 255, 255], 2, 1, 0, 1, 2f, IsColored: true);
        using var renderer = new RgbaImageRenderer(2, 1) { ColorGlyphTint = Night };
        renderer.Surface.Clear(Black);

        renderer.DrawGlyphBitmap(0, 0, glyph, new RGBAColor32(255, 255, 255));

        // Black is drawn in the tint's dark end, white in its bright one.
        renderer.Surface.Pixels.ShouldBe(new byte[] { 0x40, 0, 0, 255, 0xf0, 0, 0, 255 });
    }
}
