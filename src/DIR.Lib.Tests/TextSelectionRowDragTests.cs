using Shouldly;

namespace DIR.Lib.Tests;

/// <summary>
/// A selection that begins as a drag on a clickable row's text (#426): the press stays the row's and only arms the selection, which
/// starts once the pointer has moved 4 px. Driven on the component directly, in memory, with the row and inert answers given.
/// </summary>
public class TextSelectionRowDragTests
{
    private static readonly string Font = Path.Combine(AppContext.BaseDirectory, "Fonts", "DejaVuSans.ttf");
    private static readonly Func<float, float, bool> Inert = (_, _) => true;
    private static readonly Func<float, float, bool> OnRow = (_, _) => true;

    private static SelectableTextRegion Region(float x, float y, string text) =>
        new(x, y, 300f, 17f, text, Font, 14f, default, TextAlign.Near, TextAlign.Center);

    private static TextSelection<RgbaImage> Frame(params SelectableTextRegion[] regions)
    {
        var selection = new TextSelection<RgbaImage>(new RecordingRgbaRenderer(800, 200));
        selection.Frame(regions, default);
        return selection;
    }

    private static InputEvent.MouseDown Press(float x, float y, int clicks = 1) => new(x, y, MouseButton.Left, InputModifier.None, clicks);

    [Fact]
    public void AnArmedPressReturnsFalseAndIsPending()
    {
        var s = Frame(Region(100f, 40f, "hello world"));

        s.HandleInput(Press(110f, 48f), Inert, OnRow).ShouldBeFalse();

        s.Pending.ShouldBeTrue();
        s.Dragging.ShouldBeFalse();
        s.HasSelection.ShouldBeFalse();
    }

    [Fact]
    public void UnderFourPixelsNothingStartsAndAtFourThePressIsTheAnchor()
    {
        var s = Frame(Region(100f, 40f, "hello world"));
        s.HandleInput(Press(101f, 48f), Inert, OnRow);

        s.HandleInput(new InputEvent.MouseMove(103f, 48f, MouseButton.Left), Inert, OnRow).ShouldBeFalse();
        s.Pending.ShouldBeTrue();
        s.Dragging.ShouldBeFalse();

        s.HandleInput(new InputEvent.MouseMove(150f, 48f, MouseButton.None), Inert, OnRow).ShouldBeTrue();
        s.Pending.ShouldBeFalse();
        s.Dragging.ShouldBeTrue();
        s.HandleInput(new InputEvent.MouseUp(150f, 48f, MouseButton.Left), Inert, OnRow).ShouldBeTrue();
        s.Text.ShouldNotBeNull().ShouldStartWith("hel");
    }

    [Fact]
    public void TheThresholdIsFourPixelsExactly()
    {
        var s = Frame(Region(100f, 40f, "hello world"));
        s.HandleInput(Press(101f, 48f), Inert, OnRow);

        s.HandleInput(new InputEvent.MouseMove(104.9f, 48f, MouseButton.Left), Inert, OnRow).ShouldBeFalse();
        s.Pending.ShouldBeTrue();
        s.Dragging.ShouldBeFalse();

        s.HandleInput(new InputEvent.MouseMove(105f, 48f, MouseButton.Left), Inert, OnRow).ShouldBeTrue();
        s.Pending.ShouldBeFalse();
        s.Dragging.ShouldBeTrue();
    }

    [Fact]
    public void ThePlacePressedIsLookedUpInTheFrameCurrentAtTheMove()
    {
        var s = Frame(Region(100f, 40f, "hello world"));
        s.HandleInput(Press(101f, 48f), Inert, OnRow);
        // The page was redrawn between press and move: the text moved down a row.
        s.Frame([Region(100f, 100f, "hello world"), Region(100f, 40f, "other line")], default);

        s.HandleInput(new InputEvent.MouseMove(160f, 48f, MouseButton.Left), Inert, OnRow).ShouldBeTrue();

        s.Dragging.ShouldBeTrue();
        s.HandleInput(new InputEvent.MouseUp(160f, 48f, MouseButton.Left), Inert, OnRow);
        // The anchor is found in the current frame, where "other line" now is.
        s.Text.ShouldNotBeNull().ShouldStartWith("oth");
    }

    [Fact]
    public void WithTheTextGoneTheMoveSelectsNothingAndDisarms()
    {
        var s = Frame(Region(100f, 40f, "hello world"));
        s.HandleInput(Press(110f, 48f), Inert, OnRow);
        s.Frame([], default);

        s.HandleInput(new InputEvent.MouseMove(160f, 48f, MouseButton.Left), Inert, OnRow).ShouldBeFalse();

        s.Pending.ShouldBeFalse();
        s.Dragging.ShouldBeFalse();
        s.HasSelection.ShouldBeFalse();
    }

    [Fact]
    public void ClearKeepsTheArmedPressAndCancelDropsIt()
    {
        var s = Frame(Region(100f, 40f, "hello world"));
        s.HandleInput(Press(110f, 48f), Inert, OnRow);

        s.Clear();
        s.Pending.ShouldBeTrue("the row's own click clears the selection on the press that armed it");

        s.Cancel();
        s.Pending.ShouldBeFalse();
        s.HandleInput(new InputEvent.MouseMove(200f, 48f, MouseButton.Left), Inert, OnRow).ShouldBeFalse();
        s.HasSelection.ShouldBeFalse();
    }

    [Fact]
    public void AFrameThatDropsTheSelectionKeepsTheArmedPress()
    {
        var s = Frame(Region(100f, 40f, "hello world"));
        s.HandleInput(Press(101f, 48f), Inert);
        s.HandleInput(new InputEvent.MouseMove(150f, 48f, MouseButton.Left), Inert);
        s.HandleInput(new InputEvent.MouseUp(150f, 48f, MouseButton.Left), Inert);
        s.HasSelection.ShouldBeTrue();
        s.HandleInput(Press(101f, 48f), Inert, OnRow);

        s.Frame([Region(100f, 40f, "different text")], default);

        s.Pending.ShouldBeTrue();
    }

    [Fact]
    public void AReleaseBeforeADragSelectsNothingAndReturnsFalse()
    {
        var s = Frame(Region(100f, 40f, "hello world"));
        s.HandleInput(Press(110f, 48f), Inert, OnRow);

        s.HandleInput(new InputEvent.MouseUp(110f, 48f, MouseButton.Left), Inert, OnRow).ShouldBeFalse();

        s.Pending.ShouldBeFalse();
        s.HasSelection.ShouldBeFalse();
    }

    [Fact]
    public void ADoubleClickOnARowStillSelectsTheWord()
    {
        var s = Frame(Region(100f, 40f, "hello world"));

        s.HandleInput(Press(105f, 48f, clicks: 2), Inert, OnRow).ShouldBeTrue();

        s.Pending.ShouldBeFalse();
        s.Text.ShouldBe("hello");
    }

    [Theory]
    [InlineData(80f, 48f)]   // in the margin beside the line
    [InlineData(150f, 42f)]  // inside the line's rect
    [InlineData(150f, 58.5f)] // in the leading just below it
    public void APressInTheMarginAndInTheLeadingArmsToo(float x, float y)
    {
        var s = Frame(Region(100f, 40f, "hello world"));

        s.HandleInput(Press(x, y), Inert, OnRow).ShouldBeFalse();

        s.Pending.ShouldBeTrue();
    }

    [Fact]
    public void ThePressOnNoTextNeverArms()
    {
        var s = Frame(Region(100f, 40f, "hello world"));

        s.HandleInput(Press(700f, 190f), Inert, OnRow).ShouldBeFalse();

        s.Pending.ShouldBeFalse();
    }

    [Fact]
    public void TheTwoArgumentOverloadNeverArms()
    {
        var s = Frame(Region(100f, 40f, "hello world"));

        s.HandleInput(Press(110f, 48f), Inert).ShouldBeTrue("a plain press starts the drag at once");

        s.Pending.ShouldBeFalse();
        s.Dragging.ShouldBeTrue();
    }

    [Fact]
    public void BothHandleInputOverloadsArePresentByNameAndArity()
    {
        var overloads = typeof(TextSelection<RgbaImage>).GetMethods().Where(m => m.Name == "HandleInput").Select(m => m.GetParameters().Length).Order().ToArray();

        overloads.ShouldBe([2, 3]);
        typeof(TextSelection<RgbaImage>).GetMethod("Cancel", Type.EmptyTypes).ShouldNotBeNull();
        typeof(TextSelection<RgbaImage>).GetProperty("Pending")?.PropertyType.ShouldBe(typeof(bool));
    }
}
