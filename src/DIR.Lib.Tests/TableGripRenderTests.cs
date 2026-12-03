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
/// The rule a table header's column grip draws (#215): one SURFACE pixel wide, centred in the gap, only where a drag
/// works. Pixel baselines table_grip_{dark,light}_{100,150}.png; the gap after the second column has GripAfter false
/// and draws nothing.
/// </summary>
public class TableGripRenderTests
{
    private static readonly bool UpdateBaselines = Environment.GetEnvironmentVariable("DIR_LIB_UPDATE_BASELINES") == "1";
    private static readonly string FontPath = Path.Combine(AppContext.BaseDirectory, "Fonts", "DejaVuSans.ttf");
    private static readonly string BaselineDir = Path.Combine(AppContext.BaseDirectory, "Baselines");
    private static readonly string SourceBaselineDir = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "Baselines");

    private static readonly RGBAColor32 DarkFill = new(0x1e, 0x23, 0x2c, 0xff);
    private static readonly RGBAColor32 LightFill = new(0xe9, 0xed, 0xf1, 0xff);

    private static readonly TableStyle Dark = new(DarkFill, new(0xe6, 0xe9, 0xee, 0xff), new(0x2a, 0x30, 0x39, 0xff), new(0xff, 0x5e, 0x00, 0xff));
    private static readonly TableStyle Light = new(LightFill, new(0x1c, 0x20, 0x26, 0xff), new(0xd8, 0xde, 0xe5, 0xff), new(0xb8, 0x3c, 0x00, 0xff));

    private static readonly TableColumn[] Columns =
    [
        new("Name", Sizing.Fixed(80f)),
        new("Kind", Sizing.Fixed(60f)) { GripAfter = false },
        new("Path", Sizing.Star()),
    ];

    // Header columns in design units: pad 6, col 0 to 86, gap 86..94 (grip), col 1 to 154, gap 154..162 (no grip).
    private const float GripGapStart = 86f;
    private const float NoGripGapStart = 154f;
    private const float GapWidth = 8f;

    private sealed class Widget(Renderer<RgbaImage> renderer) : PixelWidgetBase<RgbaImage>(renderer)
    {
        public void Render(Node tree, float w, float h, float scale, (float X, float Y)? pointer = null)
        {
            BeginFrame();
            Pointer = pointer;
            RenderLayout(tree, new RectF32(0, 0, w, h), FontPath, new DesignScale(scale));
        }
    }

    private static RgbaImage Draw(TableStyle style, RGBAColor32 fill, float scale, (float X, float Y)? pointer = null, int? dragging = null)
    {
        var w = (uint)MathF.Round(260f * scale);
        var h = (uint)MathF.Round(30f * scale);
        var renderer = new RgbaImageRenderer(w, h);
        renderer.Surface.Clear(fill);
        var widget = new Widget(renderer) { FontPath = FontPath };
        var widths = new TableColumnWidths { DraggingDivider = dragging };
        var s = new DesignScale(scale);
        // Twice: the grips exist once the columns have reported themselves drawn.
        for (var i = 0; i < 2; i++)
        {
            widget.Render(Builder.TableHeader(Columns, null, _ => { }, style, widths, s).RowH(30f).Stretch(), w, h, scale, pointer);
        }

        return renderer.Surface;
    }

    /// <summary>The columns of row <paramref name="y"/>, inside [from, to), that differ from the header fill.</summary>
    private static int[] Marked(RgbaImage img, RGBAColor32 fill, float from, float to, float scale, int y)
    {
        var found = new List<int>();
        for (var x = (int)MathF.Floor(from * scale); x < (int)MathF.Ceiling(to * scale); x++)
        {
            var i = (y * (int)img.Width + x) * 4;
            if (img.Pixels[i] != fill.Red || img.Pixels[i + 1] != fill.Green || img.Pixels[i + 2] != fill.Blue) found.Add(x);
        }

        return [.. found];
    }

    private static RGBAColor32 At(RgbaImage img, int x, int y)
    {
        var i = (y * (int)img.Width + x) * 4;
        return new RGBAColor32(img.Pixels[i], img.Pixels[i + 1], img.Pixels[i + 2], 0xff);
    }

    /// <summary>
    /// The rule in [from, to): on EVERY row of the header (the whole image is the header), exactly one column differs
    /// from the fill, the same column and the same colour on each, so a rule that starts late or stops short fails.
    /// Returns that column and its colour.
    /// </summary>
    private static (int X, RGBAColor32 Colour) RuleColumn(RgbaImage img, RGBAColor32 fill, float from, float to, float scale)
    {
        var first = Marked(img, fill, from, to, scale, 0);
        first.Length.ShouldBe(1, "one pixel column on row 0, not one design unit");
        var colour = At(img, first[0], 0);
        for (var y = 1; y < (int)img.Height; y++)
        {
            Marked(img, fill, from, to, scale, y).ShouldBe(first, $"the rule's column on row {y}");
            At(img, first[0], y).ShouldBe(colour, $"the rule's colour on row {y}");
        }

        return (first[0], colour);
    }

    /// <summary>No row of the header marks any column in [from, to).</summary>
    private static void Blank(RgbaImage img, RGBAColor32 fill, float from, float to, float scale)
    {
        for (var y = 0; y < (int)img.Height; y++)
        {
            Marked(img, fill, from, to, scale, y).ShouldBeEmpty($"no grip, no rule (row {y})");
        }
    }

    [Theory]
    [InlineData(1f, true)]
    [InlineData(1.5f, true)]
    [InlineData(1f, false)]
    [InlineData(1.5f, false)]
    public void Grip_rule_is_one_surface_pixel_and_a_gripless_gap_draws_nothing(float scale, bool dark)
    {
        var fill = dark ? DarkFill : LightFill;
        var img = Draw(dark ? Dark : Light, fill, scale);

        RuleColumn(img, fill, GripGapStart, GripGapStart + GapWidth, scale);
        Blank(img, fill, NoGripGapStart, NoGripGapStart + GapWidth, scale);
        CompareBaseline(img, $"table_grip_{(dark ? "dark" : "light")}_{(int)(scale * 100)}.png");
    }

    private static RGBAColor32 RuleColour(RgbaImage img, float from, float to, RGBAColor32 fill)
        => RuleColumn(img, fill, from, to, 1f).Colour;

    private static RGBAColor32 Over(RGBAColor32 ink, byte alpha, RGBAColor32 fill)
        => new((byte)(fill.Red + (ink.Red - fill.Red) * alpha / 255), (byte)(fill.Green + (ink.Green - fill.Green) * alpha / 255),
            (byte)(fill.Blue + (ink.Blue - fill.Blue) * alpha / 255), 0xff);

    private static void Near(RGBAColor32 actual, RGBAColor32 expected)
    {
        Math.Abs(actual.Red - expected.Red).ShouldBeLessThanOrEqualTo(3);
        Math.Abs(actual.Green - expected.Green).ShouldBeLessThanOrEqualTo(3);
        Math.Abs(actual.Blue - expected.Blue).ShouldBeLessThanOrEqualTo(3);
    }

    [Fact]
    public void The_rule_brightens_under_the_pointer_and_while_its_divider_is_dragged_and_a_gripless_gap_stays_blank()
    {
        var idle = Over(Dark.HeaderText, 0xA0, DarkFill);
        var lit = Over(Dark.HeaderText, 0xE0, DarkFill);
        Near(RuleColour(Draw(Dark, DarkFill, 1f), GripGapStart, GripGapStart + GapWidth, DarkFill), idle);
        Near(RuleColour(Draw(Dark, DarkFill, 1f, pointer: (90f, 15f)), GripGapStart, GripGapStart + GapWidth, DarkFill), lit);
        // The pointer has left the gap (a column hit its limit) but the drag is live.
        Near(RuleColour(Draw(Dark, DarkFill, 1f, pointer: (200f, 15f), dragging: 0), GripGapStart, GripGapStart + GapWidth, DarkFill), lit);
        // A drag of another divider does not light this one, and the pointer over a gripless gap draws nothing.
        Near(RuleColour(Draw(Dark, DarkFill, 1f, dragging: 1), GripGapStart, GripGapStart + GapWidth, DarkFill), idle);
        Blank(Draw(Dark, DarkFill, 1f, pointer: (158f, 15f)), DarkFill, NoGripGapStart, NoGripGapStart + GapWidth, 1f);
    }

    [Fact]
    public void The_idle_rule_reaches_3_to_1_against_the_header_fill_in_dark_and_light()
    {
        foreach (var (style, fill) in new[] { (Dark, DarkFill), (Light, LightFill) })
        {
            var rule = RuleColour(Draw(style, fill, 1f), GripGapStart, GripGapStart + GapWidth, fill);
            (Luminance(Lighter(rule, fill)) + 0.05f).ShouldBeGreaterThanOrEqualTo(3f * (Luminance(Darker(rule, fill)) + 0.05f));
        }
    }

    private static RGBAColor32 Lighter(RGBAColor32 a, RGBAColor32 b) => Luminance(a) >= Luminance(b) ? a : b;
    private static RGBAColor32 Darker(RGBAColor32 a, RGBAColor32 b) => Luminance(a) >= Luminance(b) ? b : a;

    private static float Luminance(RGBAColor32 c)
    {
        static float L(byte v) { var x = v / 255f; return x <= 0.03928f ? x / 12.92f : MathF.Pow((x + 0.055f) / 1.055f, 2.4f); }
        return 0.2126f * L(c.Red) + 0.7152f * L(c.Green) + 0.0722f * L(c.Blue);
    }

    private sealed class FloatCtx : IMeasureContext<float>
    {
        public Size<float> MeasureText(ReadOnlySpan<char> text, float fontSize) => new(text.Length * 8f, 14f);
        public float ToSurface(float designUnits) => designUnits;
        public float ToSurfaceX(float designUnits) => designUnits;
        public float ToSurfaceY(float designUnits) => designUnits;
    }

    [Fact]
    public void Entering_the_grip_changes_the_damage_signature_and_entering_a_gripless_gap_does_not()
    {
        var widths = new TableColumnWidths();
        System.Collections.Generic.List<ArrangedNode<float>> arranged = [];
        for (var i = 0; i < 2; i++)
        {
            arranged = [.. Engine.Arrange(Builder.TableHeader(Columns, null, _ => { }, Dark, widths, DesignScale.One).RowH(30f).Stretch(),
                new Rect<float>(0, 0, 260f, 30f), new FloatCtx())];
        }

        var grip = arranged.Single(n => n.Node.Hit is HitResult.ButtonHit { Action: var a } && a.EndsWith("divider:0", StringComparison.Ordinal));
        LayoutDamage.Signature(grip, (90f, 15f)).ShouldNotBe(LayoutDamage.Signature(grip, (200f, 15f)));
        LayoutDamage.Signature(grip, (200f, 15f)).ShouldBe(LayoutDamage.Signature(grip, null));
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
