using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using DIR.Lib.Layout;
using Shouldly;
using Xunit;

namespace DIR.Lib.Tests;

/// <summary>
/// #410: <see cref="Builder.Button(string, ButtonKind, Action, UiTheme, IconKind?, bool, string?, string?, HitResult?, float?, bool)"/> and the
/// <see cref="ButtonStyle"/> overload take a fixed <c>width</c> (or <c>fill</c>) and centre the label, its icon and the opens chevron in it,
/// in a pixel context measuring DejaVu Sans and in a cell context modelled on Console.Lib's <c>CellMeasureContext.PixelAuthored</c>.
/// </summary>
public class ButtonWidthTests
{
    private static readonly string FontPath = Path.Combine(AppContext.BaseDirectory, "Fonts", "DejaVuSans.ttf");
    private static readonly UiTheme Theme = new() { Palette = NotificationsRenderTests.Dark, Metrics = new UiMetrics(14f, 6f, 28f, 24f, 28f) };

    // Console.Lib's CellMeasureContext.PixelAuthored: 8 x 16 units a cell, a one-row button, a border one cell.
    private sealed class CellCtx : IMeasureContext<int>
    {
        public Size<int> MeasureText(ReadOnlySpan<char> text, float fontSize) => new(text.Length, 1);
        public int ToSurface(float designUnits) => ToSurfaceX(designUnits);
        public int ToSurfaceX(float designUnits) => (int)MathF.Round(designUnits / 8f);
        public int ToSurfaceY(float designUnits) => (int)MathF.Round(designUnits / 16f);
        public bool IsCellGrid => true;

        public int MapExtent(in ExtentRequest r)
        {
            if (r.Kind == ExtentKind.Border) return r.Value > 0f ? 1 : 0;
            if (r.Axis == Axis.Horizontal)
            {
                var cols = ToSurfaceX(r.Value);
                return r.Kind == ExtentKind.Padding ? Math.Min(1, cols) : cols;
            }

            var rows = (int)MathF.Floor(r.Value / 16f);
            if (r.Kind == ExtentKind.Padding) return rows;
            if (r.HasContent) return Math.Max(r.ContentLines, rows);
            return r.HasFill && r.Value > 0f ? Math.Max(1, rows) : rows;
        }
    }

    private static readonly CellCtx Cells = new();

    private static (List<ArrangedNode<float>> All, ArrangedNode<float> Button) Pixels(Node button, float rowWidth = 400f)
    {
        var renderer = new RgbaImageRenderer(600, 100);
        var ctx = new PixelMeasureContext<RgbaImage>(renderer, FontPath);
        var all = Engine.Arrange(Builder.HStack(button).Stretch(), new Rect<float>(0, 0, rowWidth, 60f), ctx).ToList();
        return (all, all.First(n => n.Node.Hit is not null));
    }

    private static (List<ArrangedNode<int>> All, ArrangedNode<int> Button) CellGrid(Node button, int rowWidth = 50)
    {
        var all = Engine.Arrange(Builder.HStack(button).Stretch(), new Rect<int>(0, 0, rowWidth, 3), Cells).ToList();
        return (all, all.First(n => n.Node.Hit is not null));
    }

    private static bool IsContent<T>(ArrangedNode<T> a) where T : System.Numerics.INumber<T>
        => a.Node is Node.Leaf { Content: Content.Text or Content.Icon };

    private static string TextOf<T>(ArrangedNode<T> a) where T : System.Numerics.INumber<T>
        => ((Content.Text)((Node.Leaf)a.Node).Content).Value;

    private static RGBAColor32 InkOf<T>(ArrangedNode<T> a) where T : System.Numerics.INumber<T>
        => ((Content.Text)((Node.Leaf)a.Node).Content).Color;

    // Gaps between the button's edges and the drawn content (label, icon, chevron).
    private static (float Left, float Right) Margins(List<ArrangedNode<float>> all, ArrangedNode<float> button)
    {
        var inner = all.Where(n => IsContent(n) && n.Bounds.X >= button.Bounds.X && n.Bounds.X < button.Bounds.X + button.Bounds.Width).ToList();
        return (inner.Min(n => n.Bounds.X) - button.Bounds.X, button.Bounds.X + button.Bounds.Width - inner.Max(n => n.Bounds.X + n.Bounds.Width));
    }

    private static (int Left, int Right) Margins(List<ArrangedNode<int>> all, ArrangedNode<int> button)
    {
        var inner = all.Where(n => IsContent(n) && n.Bounds.X >= button.Bounds.X && n.Bounds.X < button.Bounds.X + button.Bounds.Width).ToList();
        return (inner.Min(n => n.Bounds.X) - button.Bounds.X, button.Bounds.X + button.Bounds.Width - inner.Max(n => n.Bounds.X + n.Bounds.Width));
    }

    private static Node Make(bool style, string label, float? width, bool fill = false, IconKind? icon = null, bool opens = false, string? disabled = null)
        => style
            ? Builder.Button(label, Theme.Controls.Standard, () => { }, Theme, icon, opens, disabled, null, null, width, fill)
            : Builder.Button(label, ButtonKind.Standard, () => { }, Theme, icon, opens, disabled, null, null, width, fill);

    public static TheoryData<bool, float, bool> Cases()
    {
        var d = new TheoryData<bool, float, bool>();
        foreach (var style in new[] { false, true })
        {
            // The label alone at 100 and 160; icon, label and chevron need about 90 units of room beside the padding, so they take 140 and 200.
            foreach (var w in new[] { 100f, 160f }) d.Add(style, w, false);
            foreach (var w in new[] { 140f, 200f }) d.Add(style, w, true);
        }
        return d;
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void The_label_is_centred_in_a_pixel_context(bool style, float width, bool withIcon)
    {
        var (all, button) = Pixels(Make(style, "Refresh", width, icon: withIcon ? IconKind.Refresh : null, opens: withIcon));
        button.Bounds.Width.ShouldBe(width, 0.01f);
        var (l, r) = Margins(all, button);
        Math.Abs(l - r).ShouldBeLessThanOrEqualTo(1f, $"left {l}, right {r}");
        l.ShouldBeGreaterThan(0f);
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void The_label_is_centred_in_a_cell_context(bool style, float width, bool withIcon)
    {
        var (all, button) = CellGrid(Make(style, "Refresh", width, icon: withIcon ? IconKind.Refresh : null, opens: withIcon));
        button.Bounds.Width.ShouldBe((int)MathF.Round(width / 8f));
        var (l, r) = Margins(all, button);
        Math.Abs(l - r).ShouldBeLessThanOrEqualTo(1, $"left {l}, right {r}");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_label_longer_than_the_width_ends_in_an_ellipsis_and_the_button_keeps_its_width(bool style)
    {
        const string Long = "Refreshing the whole pull request list now";
        var (all, button) = Pixels(Make(style, Long, 100f));
        button.Bounds.Width.ShouldBe(100f, 0.01f);
        var text = all.Single(n => n.Node is Node.Leaf { Content: Content.Text });
        TextOf(text).ShouldEndWith("…");
        (text.Bounds.X + text.Bounds.Width).ShouldBeLessThanOrEqualTo(button.Bounds.X + button.Bounds.Width + 0.01f);

        var (cellAll, cellButton) = CellGrid(Make(style, Long, 100f));
        cellButton.Bounds.Width.ShouldBe(12);
        var cellText = cellAll.Single(n => n.Node is Node.Leaf { Content: Content.Text });
        TextOf(cellText).ShouldEndWith("…");
        (cellText.Bounds.X + cellText.Bounds.Width).ShouldBeLessThanOrEqualTo(cellButton.Bounds.X + cellButton.Bounds.Width);
    }

    [Theory]
    [InlineData(false, -1f)]
    [InlineData(true, -1f)]
    [InlineData(false, float.NaN)]
    [InlineData(true, float.PositiveInfinity)]
    public void A_width_that_is_negative_or_not_finite_throws(bool style, float width)
        => Should.Throw<ArgumentOutOfRangeException>(() => Make(style, "Refresh", width));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_disabled_fixed_width_button_is_centred_dimmed_and_takes_no_press(bool style)
    {
        var enabled = Pixels(Make(style, "Refresh", 160f));
        var (all, button) = Pixels(Make(style, "Refresh", 160f, disabled: "Busy"));
        button.Bounds.Width.ShouldBe(160f, 0.01f);
        var (l, r) = Margins(all, button);
        Math.Abs(l - r).ShouldBeLessThanOrEqualTo(1f);
        button.Node.OnClick.ShouldBeNull();
        button.Node.DisabledReason.ShouldBe("Busy");
        var label = all.Single(n => n.Node is Node.Leaf { Content: Content.Text });
        var enabledLabel = enabled.All.Single(n => n.Node is Node.Leaf { Content: Content.Text });
        InkOf(label).ShouldNotBe(InkOf(enabledLabel));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Fill_takes_the_parents_width_with_the_label_centred_and_width_wins(bool style)
    {
        var (all, button) = Pixels(Make(style, "Refresh", null, fill: true), 240f);
        button.Bounds.Width.ShouldBe(240f, 0.01f);
        var (l, r) = Margins(all, button);
        Math.Abs(l - r).ShouldBeLessThanOrEqualTo(1f);

        var (_, both) = Pixels(Make(style, "Refresh", 100f, fill: true), 240f);
        both.Bounds.Width.ShouldBe(100f, 0.01f);
    }

    [Fact]
    public void Without_width_or_fill_the_button_is_as_wide_as_its_content()
    {
        var (_, plain) = Pixels(Builder.Button("Refresh", ButtonKind.Standard, () => { }, Theme));
        plain.Bounds.Width.ShouldBeLessThan(120f);
    }

    [Fact]
    public void The_11_138_signatures_are_still_in_the_assembly_and_hidden()
    {
        foreach (var second in new[] { typeof(ButtonKind), typeof(ButtonStyle) })
        {
            var old = typeof(Builder).GetMethods().Single(m => m.Name == "Button" && m.GetParameters().Length == 9 && m.GetParameters()[1].ParameterType == second);
            old.GetParameters().ShouldAllBe(p => !p.HasDefaultValue);
            var browsable = (EditorBrowsableAttribute?)Attribute.GetCustomAttribute(old, typeof(EditorBrowsableAttribute));
            browsable.ShouldNotBeNull();
            browsable.State.ShouldBe(EditorBrowsableState.Never);
            typeof(Builder).GetMethods().Any(m => m.Name == "Button" && m.GetParameters().Length == 11 && m.GetParameters()[1].ParameterType == second).ShouldBeTrue();
        }
    }
}
