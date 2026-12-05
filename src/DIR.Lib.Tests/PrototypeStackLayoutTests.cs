using DIR.Lib.Layout;
using DIR.Lib.Prototyping;
using Shouldly;

namespace DIR.Lib.Tests;

/// <summary>paddingY, and align and justify on vstack and hstack: the arranged rects of small documents, no window.</summary>
public sealed class PrototypeStackLayoutTests
{
    private sealed class FloatCtx : IMeasureContext<float>
    {
        public Size<float> MeasureText(ReadOnlySpan<char> text, float fontSize) => new(text.Length * 8f, 14f);
        public float ToSurface(float designUnits) => designUnits;
        public float ToSurfaceX(float designUnits) => designUnits;
        public float ToSurfaceY(float designUnits) => designUnits;
    }

    private const string A = """{ "kind": "box", "width": 20, "height": 10 }""";
    private const string B = """{ "kind": "box", "width": 30, "height": 20 }""";

    /// <summary>The rects of the children that have a fixed width and height (spacers have neither), in tree order,
    /// as x, y, width, height, with the stack stretched over a 200 x 100 area.</summary>
    private static float[][] Rects(string stackProps, string children)
    {
        var json = $$"""{ {{stackProps}}, "children": [ {{children}} ] }""";
        var root = PrototypeKit.Build(json).Stretch();
        var arranged = Engine.Arrange(root, new Rect<float>(0, 0, 200f, 100f), new FloatCtx());
        return [.. arranged
            .Where(a => a.Node is Node.Leaf && a.Node.Width.Kind == SizeKind.Fixed && a.Node.Height.Kind == SizeKind.Fixed)
            .Select(a => new[] { a.Bounds.X, a.Bounds.Y, a.Bounds.Width, a.Bounds.Height })];
    }

    private static void ShouldBe(float[][] rects, params float[][] expected)
    {
        rects.Length.ShouldBe(expected.Length);
        for (var i = 0; i < expected.Length; i++) rects[i].ShouldBe(expected[i], $"child {i}");
    }

    [Theory]
    [InlineData("", 45f, 40f)]
    [InlineData(""", "align": "start" """, 0f, 0f)]
    [InlineData(""", "align": "center" """, 45f, 40f)]
    [InlineData(""", "align": "end" """, 90f, 80f)]
    public void HStackAlignIsAcrossTheRow(string extra, float yA, float yB)
        => ShouldBe(Rects($"\"kind\": \"hstack\"{extra}", $"{A},{B}"), [0f, yA, 20f, 10f], [20f, yB, 30f, 20f]);

    [Theory]
    [InlineData("", 0f, 0f)]
    [InlineData(""", "align": "start" """, 0f, 0f)]
    [InlineData(""", "align": "center" """, 90f, 85f)]
    [InlineData(""", "align": "end" """, 180f, 170f)]
    public void VStackAlignIsAcrossTheColumn(string extra, float xA, float xB)
        => ShouldBe(Rects($"\"kind\": \"vstack\"{extra}", $"{A},{B}"), [xA, 0f, 20f, 10f], [xB, 10f, 30f, 20f]);

    [Theory]
    [InlineData("start", 0, 0f, 20f)]
    [InlineData("end", 0, 150f, 170f)]
    [InlineData("center", 0, 75f, 95f)]
    [InlineData("spaceBetween", 0, 0f, 170f)]
    [InlineData("start", 4, 0f, 24f)]
    [InlineData("end", 4, 146f, 170f)]
    [InlineData("center", 4, 73f, 97f)]
    [InlineData("spaceBetween", 4, 0f, 170f)]
    public void HStackJustifyIsAlongTheRow(string justify, int gap, float xA, float xB)
        => ShouldBe(Rects($"\"kind\": \"hstack\", \"align\": \"start\", \"gap\": {gap}, \"justify\": \"{justify}\"", $"{A},{B}"),
            [xA, 0f, 20f, 10f], [xB, 0f, 30f, 20f]);

    [Theory]
    [InlineData("start", 0, 0f, 10f)]
    [InlineData("end", 0, 70f, 80f)]
    [InlineData("center", 0, 35f, 45f)]
    [InlineData("spaceBetween", 0, 0f, 80f)]
    [InlineData("start", 4, 0f, 14f)]
    [InlineData("end", 4, 66f, 80f)]
    [InlineData("center", 4, 33f, 47f)]
    [InlineData("spaceBetween", 4, 0f, 80f)]
    public void VStackJustifyIsDownTheColumn(string justify, int gap, float yA, float yB)
        => ShouldBe(Rects($"\"kind\": \"vstack\", \"gap\": {gap}, \"justify\": \"{justify}\"", $"{A},{B}"),
            [0f, yA, 20f, 10f], [0f, yB, 30f, 20f]);

    [Fact]
    public void AStarChildAlongTheAxisTakesTheFreeSpaceAndJustifyHasNoEffect()
    {
        const string star = """{ "kind": "box", "width": "star", "height": 10 }""";
        foreach (var justify in new[] { "start", "end", "center", "spaceBetween" })
        {
            var tree = PrototypeKit.Build($$"""{ "kind": "hstack", "justify": "{{justify}}", "children": [ {{A}}, {{star}} ] }""");
            tree.ShouldBeOfType<Node.Stack>().Children.Length.ShouldBe(2);
            var arranged = Engine.Arrange(tree.Stretch(), new Rect<float>(0, 0, 200f, 100f), new FloatCtx())
                .Where(a => a.Node is Node.Leaf).ToList();
            arranged[0].Bounds.X.ShouldBe(0f);
            arranged[1].Bounds.X.ShouldBe(20f);
            arranged[1].Bounds.Width.ShouldBe(180f);
        }
        PrototypeKit.Build($$"""{ "kind": "vstack", "justify": "end", "children": [ {{A}}, {"kind": "box", "width": 5, "height": "star"} ] }""")
            .ShouldBeOfType<Node.Stack>().Children.Length.ShouldBe(2);
    }

    [Fact]
    public void JustifySpacersAreAddedOnlyWhereTheyAreNeeded()
    {
        int Count(string justify) => PrototypeKit.Build($$"""{ "kind": "hstack", "justify": "{{justify}}", "children": [ {{A}}, {{B}}, {{A}} ] }""")
            .ShouldBeOfType<Node.Stack>().Children.Length;
        Count("start").ShouldBe(3);
        Count("end").ShouldBe(4);
        Count("center").ShouldBe(5);
        Count("spaceBetween").ShouldBe(5);
    }

    [Fact]
    public void PaddingYOverridesPaddingDownTheVertical()
    {
        ShouldBe(Rects("\"kind\": \"hstack\", \"align\": \"start\", \"paddingY\": 7", A), [0f, 7f, 20f, 10f]);
        ShouldBe(Rects("\"kind\": \"hstack\", \"align\": \"start\", \"padding\": 5, \"paddingY\": 7", A), [5f, 7f, 20f, 10f]);
        ShouldBe(Rects("\"kind\": \"hstack\", \"align\": \"start\", \"padding\": 5", A), [5f, 5f, 20f, 10f]);
        PrototypeKit.Build("""{ "kind": "vstack", "paddingY": 3 }""").PaddingY.ShouldBe(3f);
        PrototypeKit.Build("""{ "kind": "vstack", "padding": 3 }""").PaddingY.ShouldBeNull();
    }

    private static string[] Problems(string root)
        => [.. Prototype.Load($$"""{ "width": 360, "height": 640, "entry": "a", "screens": [ { "id": "a", "root": {{root}} } ] }""")
            .Problems.Select(p => p.ToString())];

    [Fact]
    public void ANegativePaddingYAndAnUnknownJustifyWordAreLoadProblemsAtTheirPaths()
    {
        Problems("""{ "kind": "vstack", "paddingY": -1 }""").ShouldHaveSingleItem().ShouldStartWith("$.screens[0].root.paddingY");
        Problems("""{ "kind": "hstack", "justify": "around" }""").ShouldHaveSingleItem().ShouldStartWith("$.screens[0].root.justify");
        Problems("""{ "kind": "vstack", "align": "stretch" }""").ShouldHaveSingleItem().ShouldStartWith("$.screens[0].root.align");
        Problems("""{ "kind": "hstack", "align": "end", "justify": "spaceBetween", "paddingY": 2 }""").ShouldBeEmpty();
    }
}
