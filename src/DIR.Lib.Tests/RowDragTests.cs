using Shouldly;

namespace DIR.Lib.Tests;

public sealed class RowDragTests
{
    private static PointerPress Press(MouseButton button) => new(5f, 6f, button, InputModifier.None, 1);

    [Fact]
    public void LeftPressLiftsOnceAndCaptureReachesMovedAndDropped()
    {
        var lifted = 0;
        var moves = new List<PointerMove>();
        var drops = new List<PointerMove>();

        var capture = RowDrag.Begin(Press(MouseButton.Left), true, () => lifted++, moves.Add, drops.Add);

        capture.ShouldNotBeNull();
        lifted.ShouldBe(1);
        capture.Move(new PointerMove(1f, 2f, MouseButton.Left, InputModifier.None));
        capture.Release(new PointerMove(3f, 4f, MouseButton.Left, InputModifier.None));
        moves.ShouldBe([new PointerMove(1f, 2f, MouseButton.Left, InputModifier.None)]);
        drops.ShouldBe([new PointerMove(3f, 4f, MouseButton.Left, InputModifier.None)]);
        lifted.ShouldBe(1);
    }

    [Theory]
    [InlineData(MouseButton.Right, true)]
    [InlineData(MouseButton.Middle, true)]
    [InlineData(MouseButton.Left, false)]
    public void ADeclinedPressReturnsNullAndRunsNothing(MouseButton button, bool allowed)
    {
        var calls = 0;

        var capture = RowDrag.Begin(Press(button), allowed, () => calls++, _ => calls++, _ => calls++, () => calls++);

        capture.ShouldBeNull();
        calls.ShouldBe(0);
    }

    [Fact]
    public void CancelledMakesTheCaptureCancellable()
    {
        var cancels = 0;

        var capture = RowDrag.Begin(Press(MouseButton.Left), true, () => { }, _ => { }, _ => { }, () => cancels++);

        capture.ShouldNotBeNull();
        capture.CanCancel.ShouldBeTrue();
        capture.Cancel();
        cancels.ShouldBe(1);
    }

    [Fact]
    public void NoCancelledMeansNotCancellable()
    {
        var capture = RowDrag.Begin(Press(MouseButton.Left), true, () => { }, _ => { }, _ => { });

        capture.ShouldNotBeNull();
        capture.CanCancel.ShouldBeFalse();
    }

    private static readonly RectF32 Viewport = new(10f, 100f, 200f, 300f);

    [Theory]
    [InlineData(50f, 105f, -1)]
    [InlineData(50f, 395f, 1)]
    [InlineData(50f, 250f, 0)]
    [InlineData(50f, 130f, 0)] // exactly Y + edge
    [InlineData(5f, 105f, 0)] // left of the viewport
    [InlineData(250f, 105f, 0)] // right
    [InlineData(50f, 95f, 0)] // above
    [InlineData(50f, 405f, 0)] // below
    public void EdgeStepByPosition(float x, float y, int expected)
    {
        RowDrag.EdgeStep(Viewport, x, y, 30f).ShouldBe(expected);
    }

    [Fact]
    public void OnAViewportShorterThanTwoBandsTheTopBandWins()
    {
        var shortViewport = new RectF32(0f, 0f, 100f, 40f);

        RowDrag.EdgeStep(shortViewport, 50f, 20f, 30f).ShouldBe(-1);
    }
}
