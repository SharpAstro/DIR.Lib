using System;
using Shouldly;
using Xunit;

namespace DIR.Lib.Tests;

/// <summary>
/// An idle field whose value is cut ends in an ellipsis and offers the whole value as hover text: painted through a
/// widget, the region it registers carries the text and the router resolves it as the tooltip.
/// </summary>
public class TextInputCutTooltipTests
{
    private const string LongValue = "the quick brown fox jumps over a lazy dog, and then some more";

    private sealed class ManualClock : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan by) => _now += by;
    }

    private static (InputRouter Router, ManualClock Clock) Paint(TextInputState state, float width)
    {
        // The stub measures half the font size per character: 7 px at 14, so 120 px holds about 17 of the 61 characters.
        var widget = new DeclarationWidget(new DeclarationStubRenderer(300, 40));
        var clock = new ManualClock();
        var router = new InputRouter(widget.Ui, new BackgroundTaskTracker(), () => { })
        {
            Widgets = () => [widget],
            Clock = clock,
        };
        widget.Render(Layout.Builder.TextInput(state, 14f).WFixed(width).RowH(24f), new RectF32(0, 0, 300, 40));
        router.AfterPaint();
        return (router, clock);
    }

    private static TooltipRequest? TooltipAfterRest(InputRouter router, ManualClock clock)
    {
        router.Handle(new InputEvent.MouseMove(20f, 10f, MouseButton.None));
        clock.Advance(TimeSpan.FromSeconds(1));
        return router.Tooltip;
    }

    [Fact]
    public void ACutIdleFieldResolvesTheWholeValueAsItsTooltip()
    {
        var state = new TextInputState { Text = LongValue };
        var (router, clock) = Paint(state, 120f);

        state.IdleCutText.ShouldBe(LongValue);
        TooltipAfterRest(router, clock).ShouldNotBeNull().Text.ShouldBe(LongValue);
    }

    [Fact]
    public void AnIdleFieldThatFitsOffersNoTooltip()
    {
        var state = new TextInputState { Text = "short" };
        var (router, clock) = Paint(state, 120f);

        TooltipAfterRest(router, clock).ShouldBeNull();
    }
}
