using System;

namespace DIR.Lib;

/// <summary>
/// A row drag: a left press lifts a row, each move says where the pointer is, the release is the drop.
/// Lifted from pilot's <c>Pilot.Ui.RowDrag</c> (DIR.Lib#443), beside <see cref="DragCapture"/>.
/// </summary>
/// <remarks>
/// The capture is spent after the release. When a cancel is given, Escape through <see cref="InputRouter"/> calls
/// it instead of the drop and swallows the release of that drag's button.
/// </remarks>
public static class RowDrag
{
    /// <summary>
    /// Begins a row drag from a press. Returns <see langword="null"/> and runs nothing unless the press is the
    /// left button and <paramref name="allowed"/>; otherwise runs <paramref name="lifted"/> once, at once, and
    /// returns the capture that sends each move to <paramref name="moved"/> and the release to
    /// <paramref name="dropped"/>.
    /// </summary>
    /// <param name="press">The press the row was lifted by.</param>
    /// <param name="allowed">Whether this row may be dragged now.</param>
    /// <param name="lifted">Runs once when the row is lifted.</param>
    /// <param name="moved">Every move, with where the pointer is.</param>
    /// <param name="dropped">The release, with where the pointer is.</param>
    /// <param name="cancelled">Optional: calls the drag off (Escape); the row goes back and there is no drop.</param>
    public static DragCapture? Begin(
        PointerPress press,
        bool allowed,
        Action lifted,
        Action<PointerMove> moved,
        Action<PointerMove> dropped,
        Action? cancelled = null)
    {
        if (press.Button != MouseButton.Left || !allowed)
        {
            return null;
        }

        lifted();
        return new DragCapture(moved, dropped) { OnCancel = cancelled };
    }

    /// <summary>
    /// The scroll direction for a pointer near a scroll viewport's top or bottom edge: -1 within
    /// <paramref name="edge"/> of the top, +1 within it of the bottom, else 0 (also 0 outside the viewport).
    /// The top band wins where the bands overlap on a short viewport.
    /// </summary>
    /// <remarks>
    /// The host applies it on each move, for example
    /// <c>scroll.HandleInput(new InputEvent.Scroll(-step * notches, move.X, move.Y))</c>, so the moves drive the
    /// scroll and no timer runs.
    /// </remarks>
    public static int EdgeStep(RectF32 viewport, float x, float y, float edge)
    {
        if (!viewport.Contains(x, y))
        {
            return 0;
        }

        if (y < viewport.Y + edge)
        {
            return -1;
        }

        return y > viewport.Y + viewport.Height - edge ? 1 : 0;
    }
}
