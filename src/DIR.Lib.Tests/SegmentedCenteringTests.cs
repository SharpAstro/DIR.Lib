using System;
using System.Collections.Generic;
using System.Linq;
using DIR.Lib.Layout;
using Shouldly;
using Xunit;

namespace DIR.Lib.Tests;

/// <summary>
/// #428: a Segmented segment with an icon and a word draws both on the middle of its height. Proven on the arranged nodes
/// with a context whose text (17 high) is taller than its icon (14), so a mark and a word that merely share a top edge
/// cannot pass. The one-row, the wrapped and the cell form, Segmented and SegmentedMany, both looks, locked.
/// </summary>
public class SegmentedCenteringTests
{
    private enum M { A, B, C }

    private sealed class FloatCtx : IMeasureContext<float>
    {
        public Size<float> MeasureText(ReadOnlySpan<char> text, float fontSize) => new(text.Length * 8f, 17f);
        public float ToSurface(float designUnits) => designUnits;
        public float ToSurfaceX(float designUnits) => designUnits;
        public float ToSurfaceY(float designUnits) => designUnits;
    }

    private sealed class CellCtx : IMeasureContext<int>
    {
        public Size<int> MeasureText(ReadOnlySpan<char> text, float fontSize) => new(text.Length, 1);
        public int ToSurface(float designUnits) => ToSurfaceX(designUnits);
        public int ToSurfaceX(float designUnits) => (int)MathF.Round(designUnits / 8f);
        public int ToSurfaceY(float designUnits) => (int)MathF.Round(designUnits / 16f);
        public bool IsCellGrid => true;
    }

    private static readonly FloatCtx Float = new();
    private static readonly CellCtx Cells = new();

    private static UiTheme Theme => new() { Palette = NotificationsRenderTests.Dark, Metrics = new UiMetrics(14f, 6f, 28f, 24f, 28f) };

    private static ButtonGroupOption<M>[] Options =>
    [
        new(M.A, "In play", IconKind.OpenInPage),
        new(M.B, "Everything", IconKind.CompareOverlay),
        new(M.C, "Mine", IconKind.CompareSlider),
    ];

    public enum Kind { Single, Many }

    private static Node Build(Kind kind, SegmentedLook look, bool wrap, string? locked)
    {
        var cursor = new ListCursor();
        return kind == Kind.Single
            ? Builder.Segmented<M>(Options, M.B, _ => { }, Theme, cursor, "m", look, wrap, locked, false, 12f)
            : Builder.SegmentedMany<M>(Options, new HashSet<M> { M.B }, (_, _) => { }, Theme, cursor, "m", look, wrap, locked, false, 12f);
    }

    public static TheoryData<Kind, SegmentedLook, bool, string?> Cases()
    {
        var d = new TheoryData<Kind, SegmentedLook, bool, string?>();
        foreach (var k in Enum.GetValues<Kind>())
            foreach (var l in Enum.GetValues<SegmentedLook>())
                foreach (var wrap in new[] { false, true })
                    foreach (var locked in new string?[] { null, "Locked" })
                        d.Add(k, l, wrap, locked);
        return d;
    }

    // The arranged list is in paint order (parents first), so a leaf's ancestor `up` levels above is the nearest
    // earlier node of that depth.
    private static ArrangedNode<T> Ancestor<T>(List<ArrangedNode<T>> a, int index, int up) where T : struct, System.Numerics.INumber<T>
    {
        for (var i = index - 1; i >= 0; i--)
            if (a[i].Depth == a[index].Depth - up) return a[i];
        throw new InvalidOperationException("no ancestor");
    }

    private static float Mid(Rect<float> r) => r.Y + r.Height / 2f;

    private static void ShouldBeCentred(List<ArrangedNode<float>> a, int expectedMarkAndWord, int expectedMarksAlone)
    {
        var withWord = 0;
        var alone = 0;
        for (var i = 0; i < a.Count; i++)
        {
            if (a[i].Node is not Node.Leaf { Content: Content.Icon }) continue;
            var paired = i + 1 < a.Count && a[i + 1].Node is Node.Leaf { Content: Content.Text } && a[i + 1].Depth == a[i].Depth;
            var segment = Ancestor(a, i, paired ? 2 : 1);
            Mid(a[i].Bounds).ShouldBe(Mid(segment.Bounds), 0.01f, "the mark is on the segment's middle");
            if (paired)
            {
                Mid(a[i + 1].Bounds).ShouldBe(Mid(segment.Bounds), 0.01f, "the word is on the segment's middle");
                withWord++;
            }
            else alone++;
        }
        withWord.ShouldBe(expectedMarkAndWord);
        alone.ShouldBe(expectedMarksAlone);
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Mark_and_word_sit_on_the_middle_of_the_segment(Kind kind, SegmentedLook look, bool wrap, string? locked)
    {
        var tree = Builder.HStack(Build(kind, look, wrap, locked));
        // A width that holds the words (one row), or that wraps them onto rows (wrap: true is given room to break).
        var a = Engine.Arrange(tree, new Rect<float>(0, 0, wrap ? 150f : 900f, 140f), Float).ToList();
        ShouldBeCentred(a, 3, 0);
        // The bar really wrapped (marks on more than one row) in the wrapped case, and stayed on one row otherwise.
        var rows = a.Where(n => n.Node is Node.Leaf { Content: Content.Icon }).Select(n => n.Bounds.Y).Distinct().Count();
        if (wrap) rows.ShouldBeGreaterThan(1, "the wrapped bar broke onto more than one row");
        else rows.ShouldBe(1, "the one-row bar stays on one row");
    }

    [Theory]
    [InlineData(Kind.Single, SegmentedLook.Neutral)]
    [InlineData(Kind.Single, SegmentedLook.Accent)]
    [InlineData(Kind.Many, SegmentedLook.Neutral)]
    [InlineData(Kind.Many, SegmentedLook.Accent)]
    public void The_narrow_form_marks_alone_stay_centred(Kind kind, SegmentedLook look)
    {
        var tree = Builder.HStack(Build(kind, look, false, null));
        var full = Engine.Measure(tree, new Size<float>(100_000f, 40f), Float).Width;
        var a = Engine.Arrange(tree, new Rect<float>(0, 0, full - 1f, 40f), Float).ToList();
        ShouldBeCentred(a, 0, 3);
    }

    [Theory]
    [InlineData(Kind.Single, false)]
    [InlineData(Kind.Single, true)]
    [InlineData(Kind.Many, false)]
    [InlineData(Kind.Many, true)]
    public void On_a_cell_grid_mark_and_word_share_the_segments_one_row(Kind kind, bool wrap)
    {
        var tree = Builder.HStack(Build(kind, SegmentedLook.Neutral, wrap, null));
        foreach (var width in new[] { 80, 22 })
        {
            var a = Engine.Arrange(tree, new Rect<int>(0, 0, width, 6), Cells).ToList();
            var marks = a.Where(n => n.Node is Node.Leaf { Content: Content.Icon }).ToList();
            var words = a.Where(n => n.Node is Node.Leaf { Content: Content.Text }).ToList();
            marks.ShouldNotBeEmpty();
            var paired = 0;
            for (var i = 0; i < a.Count; i++)
            {
                if (a[i].Node is not Node.Leaf { Content: Content.Icon }) continue;
                // A word is compared with ITS OWN segment's mark (the next leaf of the same depth), never any mark.
                if (i + 1 < a.Count && a[i + 1].Node is Node.Leaf { Content: Content.Text } && a[i + 1].Depth == a[i].Depth)
                {
                    a[i + 1].Bounds.Y.ShouldBe(a[i].Bounds.Y, "the word shares its own segment's row");
                    paired++;
                }
            }
            if (width == 80) paired.ShouldBe(marks.Count, "every segment holds a mark and its word at this width");
            foreach (var word in words) word.Bounds.Height.ShouldBe(1);
            marks.ShouldAllBe(m => m.Bounds.Height == 1);
        }
    }
}
