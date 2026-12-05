using DIR.Lib.Html;
using DIR.Lib.Layout;
using DIR.Lib.Prototyping;
using Shouldly;

namespace DIR.Lib.Tests;

/// <summary>
/// The imaging design of #376 (<c>Fixtures/Html/imaging.html</c>, written as a designer writes it): in its Camera screen
/// a field row in the content column is as wide as the column (CSS stretch), so <c>justify-content:end</c> on the action
/// row puts Start capture at the column's inner right edge with Cancel to its left. No window, only arranged rects.
/// </summary>
public sealed class HtmlImagingFixtureTests
{
    private sealed class FloatCtx : IMeasureContext<float>
    {
        public Size<float> MeasureText(ReadOnlySpan<char> text, float fontSize) => new(text.Length * 8f, 14f);
        public float ToSurface(float designUnits) => designUnits;
        public float ToSurfaceX(float designUnits) => designUnits;
        public float ToSurfaceY(float designUnits) => designUnits;
    }

    private const float ColumnPadding = 16f;

    private static readonly string FixtureDir = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Html");

    private static string? Sheet(string href) => File.Exists(Path.Combine(FixtureDir, href)) ? File.ReadAllText(Path.Combine(FixtureDir, href)) : null;

    private static (Node Root, System.Collections.Immutable.ImmutableArray<ArrangedNode<float>> Arranged) CameraScreen()
    {
        var result = Prototype.LoadHtml(File.ReadAllText(Path.Combine(FixtureDir, "imaging.html")), Sheet);
        result.Problems.ShouldBeEmpty(string.Join("; ", result.Problems));
        var doc = result.Document!;
        var camera = doc.Screens.First(s => s.Id == "camera");
        var root = new PrototypeTreeBuilder(PrototypeKit.Theme, new PrototypeState()).Build(camera);
        return (root, Engine.Arrange(root.Stretch(), new Rect<float>(0, 0, doc.Width, doc.Height), new FloatCtx()));
    }

    private static Rect<float> BoundsOf(System.Collections.Immutable.ImmutableArray<ArrangedNode<float>> arranged, Node node)
        => arranged.First(a => ReferenceEquals(a.Node, node)).Bounds;

    [Fact]
    public void EveryFieldRowAndTheActionRowAreAsWideAsTheContentColumn()
    {
        var (root, arranged) = CameraScreen();
        var column = arranged.Select(a => a.Node).OfType<Node.Stack>().First(s => s.Axis == Axis.Vertical && s.Children.Length == 7);
        var inner = BoundsOf(arranged, column).Width - 2 * ColumnPadding;
        inner.ShouldBeGreaterThan(300f);

        // children: the h2, five .field rows, the .actions row
        var rows = column.Children.Skip(1).ToList();
        rows.Count.ShouldBe(6);
        foreach (var row in rows)
        {
            row.ShouldBeOfType<Node.Stack>().Axis.ShouldBe(Axis.Horizontal);
            BoundsOf(arranged, row).Width.ShouldBe(inner, 0.5f);
        }
    }

    [Fact]
    public void StartCaptureSitsAtTheColumnsInnerRightEdgeWithCancelLeftOfIt()
    {
        var (root, arranged) = CameraScreen();
        var column = arranged.Select(a => a.Node).OfType<Node.Stack>().First(s => s.Axis == Axis.Vertical && s.Children.Length == 7);
        var columnBounds = BoundsOf(arranged, column);
        var actions = (Node.Stack)column.Children[^1];
        // justify-content:end puts a spacer first, then Cancel, then Start capture
        actions.Children.Length.ShouldBe(3);

        var cancel = BoundsOf(arranged, actions.Children[1]);
        var start = BoundsOf(arranged, actions.Children[2]);
        arranged.Any(a => a.Node.Id == "start").ShouldBeTrue();

        (start.X + start.Width).ShouldBe(columnBounds.X + columnBounds.Width - ColumnPadding, 0.5f);
        (cancel.X + cancel.Width).ShouldBeLessThanOrEqualTo(start.X);
        cancel.X.ShouldBeGreaterThan(columnBounds.X + ColumnPadding + 50f);
    }
}
