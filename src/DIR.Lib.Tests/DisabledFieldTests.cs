using System;
using System.Collections.Generic;
using System.Linq;
using Shouldly;
using Xunit;

namespace DIR.Lib.Tests;

/// <summary>
/// A text field or editor inside a disabled node: drawn dimmed, and no field to the router.
/// <para>
/// Everything else in a disabled node gave up its handlers, and a field has none: what makes it a field is the hit the
/// painter registers while drawing it. So it kept its I-beam, took the press and the Tab, and took what was typed, in a
/// form whose every other control said it was not to be used.
/// </para>
/// </summary>
public class DisabledFieldTests
{
    private const string Why = "Not while a run is on";
    private const float RowHeight = 30f;

    private static readonly RGBAColor32 Panel = new(20, 20, 20, 255);

    private static readonly TextInputColors Colors = new()
    {
        Background = new(100, 0, 0, 255),
        BackgroundActive = new(0, 100, 0, 255),
        Border = new(100, 0, 0, 255),
        BorderActive = new(0, 100, 0, 255),
        Text = new(240, 240, 240, 255),
        Placeholder = new(120, 120, 120, 255),
    };

    private sealed class ManualClock : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan by) => _now += by;
    }

    /// <summary>One widget and its router, painting rows of <see cref="RowHeight"/> from the top.</summary>
    private sealed class Form
    {
        private readonly ManualClock _clock = new();

        public Form()
        {
            Renderer = new DeclarationStubRenderer(300, 90);
            Widget = new DeclarationWidget(Renderer);
            Router = new InputRouter(Widget.Ui, new BackgroundTaskTracker(), static () => { })
            {
                Widgets = () => [Widget],
                Unhandled = evt =>
                {
                    Passed.Add(evt);
                    return false;
                },
                Clock = _clock,
            };
        }

        public DeclarationStubRenderer Renderer { get; }

        public DeclarationWidget Widget { get; }

        public InputRouter Router { get; }

        public List<InputEvent> Passed { get; } = [];

        public TextInputState? Focused => Widget.Ui.Focus.Current;

        public void Paint(params Layout.Node[] rows)
        {
            Widget.Render(Layout.Builder.VStack(rows).Stretch().Bg(Panel), new RectF32(0, 0, 300, 90));
            Router.AfterPaint();
        }

        public bool PressRow(int row)
            => Router.Handle(new InputEvent.MouseDown(50f, (row + 0.5f) * RowHeight, MouseButton.Left, InputModifier.None, 1));

        public bool Key(InputKey key, InputModifier mods = InputModifier.None) => Router.Handle(new InputEvent.KeyDown(key, mods));

        public bool Type(string text) => Router.Handle(new InputEvent.TextInput(text));

        public string? HoverTextOfRow(int row)
        {
            Router.Handle(new InputEvent.MouseMove(50f, (row + 0.5f) * RowHeight, MouseButton.None));
            _clock.Advance(Router.TooltipDelay);
            return Router.Tooltip?.Text;
        }

        public RGBAColor32 PixelAt(int x, int y)
        {
            var image = Renderer.Surface;
            var i = ((y * image.Width) + x) * 4;
            return new RGBAColor32(image.Pixels[i], image.Pixels[i + 1], image.Pixels[i + 2], image.Pixels[i + 3]);
        }
    }

    /// <summary>A field or an editor, disabled by its own reason or by the row it stands in.</summary>
    public static TheoryData<bool, bool> EveryWay => new()
    {
        { false, false },
        { false, true },
        { true, false },
        { true, true },
    };

    private static TextInputState State(bool isEditor, string text = "")
        => isEditor ? new TextEditorState { Text = text } : new TextInputState { Text = text };

    private static Layout.Node Row(TextInputState state, bool disabled = false, bool byItsRow = false, bool focusOnOpen = false)
    {
        var edit = (state is TextEditorState editor
            ? Layout.Builder.TextEditor(editor, 14f, colors: Colors, focusOnOpen: focusOnOpen)
            : Layout.Builder.TextInput(state, 14f, Colors, focusOnOpen: focusOnOpen)).Stretch();
        if (disabled && !byItsRow)
        {
            edit = edit.Disabled(Why);
        }

        var row = Layout.Builder.HStack(edit).RowH(RowHeight);
        return disabled && byItsRow ? row.Disabled(Why) : row;
    }

    [Theory]
    [MemberData(nameof(EveryWay))]
    public void APressOnItIsSwallowedAndGivesItNoKeyboard(bool isEditor, bool byItsRow)
    {
        var form = new Form();
        var state = State(isEditor, "42");
        form.Paint(Row(state, disabled: true, byItsRow));

        form.PressRow(0).ShouldBeTrue();

        form.Focused.ShouldBeNull();
        form.Passed.ShouldBeEmpty("a press that got through would be the page's behind it");
        form.Type("7");
        state.Text.ShouldBe("42");
    }

    [Theory]
    [MemberData(nameof(EveryWay))]
    public void TabStepsOverIt(bool isEditor, bool byItsRow)
    {
        var form = new Form();
        TextInputState first = new(), last = new();
        form.Paint(Row(first), Row(State(isEditor), disabled: true, byItsRow), Row(last));
        form.PressRow(0);
        form.Focused.ShouldBeSameAs(first, "premise: the enabled field takes the press");

        form.Key(InputKey.Tab);
        form.Focused.ShouldBeSameAs(last);

        form.Key(InputKey.Tab);
        form.Focused.ShouldBeSameAs(first, "and round again, past it");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ItsShortcutDoesNotReachIt(bool byItsRow)
    {
        var form = new Form();
        var state = new TextInputState();
        Layout.Node Search(bool disabled)
        {
            var field = Layout.Builder.TextInput(state, 14f, Colors).Stretch().WithShortcut(InputKey.F3);
            var row = Layout.Builder.HStack(disabled && !byItsRow ? field.Disabled(Why) : field).RowH(RowHeight);
            return disabled && byItsRow ? row.Disabled(Why) : row;
        }

        form.Paint(Search(disabled: true));
        form.Key(InputKey.F3).ShouldBeFalse();
        form.Focused.ShouldBeNull();

        form.Paint(Search(disabled: false));
        form.Key(InputKey.F3).ShouldBeTrue();
        form.Focused.ShouldBeSameAs(state);
    }

    /// <summary>The same for any node: a key that ran what the press on it may not would be the way around the reason.</summary>
    [Fact]
    public void AShortcutInsideADisabledPanelDoesNotFire()
    {
        var form = new Form();
        var ran = 0;
        Layout.Node Go() => Layout.Builder.HStack(
                Layout.Builder.Box(50f, 20f).Clickable(new HitResult.ButtonHit("go"), _ => ran++).WithShortcut(InputKey.G, InputModifier.Ctrl))
            .RowH(RowHeight);

        form.Paint(Go().Disabled(Why));
        form.Key(InputKey.G, InputModifier.Ctrl).ShouldBeFalse();
        ran.ShouldBe(0);

        form.Paint(Layout.Builder.Spacer().RowH(RowHeight).Disabled(Why), Go());
        form.Key(InputKey.G, InputModifier.Ctrl).ShouldBeTrue("the panel above it is disabled, not this one");
        ran.ShouldBe(1);
    }

    [Theory]
    [MemberData(nameof(EveryWay))]
    public void OneThatHadTheKeyboardWhenItWasDisabledGivesItUp(bool isEditor, bool byItsRow)
    {
        var form = new Form();
        var state = State(isEditor);
        form.Paint(Row(state));
        form.PressRow(0);
        form.Type("1");
        (form.Focused, state.Text).ShouldBe((state, "1"), "premise: it is being typed in");

        form.Paint(Row(state, disabled: true, byItsRow));

        form.Focused.ShouldBeNull();
        state.IsActive.ShouldBeFalse();
        form.Type("2");
        state.Text.ShouldBe("1");
    }

    [Theory]
    [MemberData(nameof(EveryWay))]
    public void OneThatAsksForTheKeyboardAsItOpensGetsItOnceItIsEnabled(bool isEditor, bool byItsRow)
    {
        var form = new Form();
        var state = State(isEditor);
        form.Paint(Row(state, disabled: true, byItsRow, focusOnOpen: true));
        form.Focused.ShouldBeNull();

        form.Paint(Row(state, focusOnOpen: true));
        form.Focused.ShouldBeSameAs(state);
    }

    [Theory]
    [MemberData(nameof(EveryWay))]
    public void OneThatAlreadyHadTheKeyboardAsItOpenedIsNotGivenItAgainOnceEnabled(bool isEditor, bool byItsRow)
    {
        var form = new Form();
        var state = State(isEditor);
        form.Paint(Row(state, focusOnOpen: true));
        form.Focused.ShouldBeSameAs(state, "premise: its request was answered");
        form.PressRow(2);
        form.Focused.ShouldBeNull("premise: the reader left it");
        form.Paint(Row(state, focusOnOpen: true));

        form.Paint(Row(state, disabled: true, byItsRow, focusOnOpen: true));
        form.Paint(Row(state, focusOnOpen: true));

        form.Focused.ShouldBeNull("it never left the screen, so it has not opened again");
    }

    [Theory]
    [MemberData(nameof(EveryWay))]
    public void OneThatLeftTheScreenWhileDisabledAsksAgain(bool isEditor, bool byItsRow)
    {
        var form = new Form();
        var state = State(isEditor);
        form.Paint(Row(state, focusOnOpen: true));
        form.Paint(Row(state, disabled: true, byItsRow, focusOnOpen: true));
        form.Paint(Layout.Builder.Spacer().RowH(RowHeight));

        form.Paint(Row(state, focusOnOpen: true));

        form.Focused.ShouldBeSameAs(state);
    }

    [Theory]
    [MemberData(nameof(EveryWay))]
    public void HoveringItSaysWhyAndTheCursorSaysNo(bool isEditor, bool byItsRow)
    {
        var form = new Form();
        form.Paint(Row(State(isEditor, "42"), disabled: true, byItsRow));

        form.HoverTextOfRow(0).ShouldBe(Why);
        form.Router.CursorAt(50f, 15f).ShouldBe(CursorKind.NotAllowed);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AValueTooLongForItIsGivenWholeOnHoverWithTheReasonUnderIt(bool byItsRow)
    {
        // The stub measures 7 px a character at 14, so 300 px hold about 41 of them.
        const string value = "D:/Astro-Organized/2026-11-02/10P_Tempel_2/IDAS LPS-D3/60s gain 100";
        var form = new Form();
        form.Paint(Row(new TextInputState { Text = value }, disabled: true, byItsRow));

        form.HoverTextOfRow(0).ShouldBe($"{value}\n{Why}");
    }

    /// <summary>The field's own region lies over its nodes', so the two must give one reason.</summary>
    [Theory]
    [InlineData("42", "Its own", false)]
    [InlineData("42", "The group's", true)]
    [InlineData("D:/Astro-Organized/2026-11-02/10P_Tempel_2/IDAS LPS-D3/60s gain 100", "Its own", false)]
    [InlineData("D:/Astro-Organized/2026-11-02/10P_Tempel_2/IDAS LPS-D3/60s gain 100", "The group's", true)]
    public void AShortAndACutValueGiveTheSameReasonTheNearestOne(string value, string nearest, bool fromAGroup)
    {
        var form = new Form();
        var field = Layout.Builder.TextInput(new TextInputState { Text = value }, 14f, Colors).Stretch();
        var inner = fromAGroup
            ? Layout.Builder.HStack(field).Stretch().Disabled(nearest)
            : field.Disabled(nearest);
        form.Paint(Layout.Builder.HStack(inner).RowH(RowHeight).Disabled("The row's"));

        form.HoverTextOfRow(0).ShouldBe(value.Length > 2 ? $"{value}\n{nearest}" : nearest);
    }

    /// <summary>A layout painted from inside a Fill leaf is no part of the tree the field stands in.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData("The nested one's")]
    public void ALayoutPaintedByAFillBesideItDoesNotChangeItsReason(string? nestedTooltip)
    {
        const string value = "D:/Astro-Organized/2026-11-02/10P_Tempel_2/IDAS LPS-D3/60s gain 100";
        var form = new Form();
        var fill = Layout.Builder.Fill().WFixed(40f).HStar();
        var field = Layout.Builder.TextInput(new TextInputState { Text = value }, 14f, Colors).Stretch();
        var nested = Layout.Builder.Spacer().Stretch();
        if (nestedTooltip is not null)
        {
            nested = nested.WithTooltip(nestedTooltip);
        }

        form.Widget.Render(Layout.Builder.VStack(Layout.Builder.HStack(fill, field).RowH(RowHeight).Disabled(Why)).Stretch(),
            new RectF32(0, 0, 300, 90), nested);
        form.Router.AfterPaint();

        form.HoverTextOfRow(0).ShouldBe($"{value}\n{Why}");
    }

    [Theory]
    [MemberData(nameof(EveryWay))]
    public void ItIsDrawnDimmedAndAtRest(bool isEditor, bool byItsRow)
    {
        var form = new Form();
        var state = State(isEditor, "42");
        form.Paint(Row(state));
        form.PressRow(0);
        form.Paint(Row(state));
        form.PixelAt(290, 15).ShouldBe(Colors.BackgroundActive, "premise: the focused field's own fill");

        // Disabled while it has the keyboard: this frame still finds it focused, and must not draw it so.
        form.Paint(Row(state, disabled: true, byItsRow));

        // Halfway from its fill to the panel behind it, and the text halfway to that.
        var box = new RGBAColor32(60, 10, 10, 255);
        form.PixelAt(290, 15).ShouldBe(box);
        form.PixelAt(0, 0).ShouldBe(box, "its border, the same colour here");
        form.Renderer.LastTextColor.ShouldBe(new RGBAColor32(150, 125, 125, 255));
    }

    [Fact]
    public void ItsColoursAreHalfWayToWhatEachIsDrawnOnAndShowNoFocus()
    {
        var dimmed = Colors.DisabledOver(Panel);

        dimmed.Background.ShouldBe(new RGBAColor32(60, 10, 10, 255), "half way to the panel");
        dimmed.Text.ShouldBe(new RGBAColor32(150, 125, 125, 255), "half way to the box it is written in, not to the panel");
        dimmed.Placeholder.ShouldBe(new RGBAColor32(90, 65, 65, 255));
        (dimmed.BackgroundActive, dimmed.BorderActive).ShouldBe((dimmed.Background, dimmed.Border));
        (dimmed.Cursor, dimmed.Selection).ShouldBe((dimmed.Background, dimmed.Background));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ALongTextInADisabledEditorStillTurnsWithTheWheel(bool byItsRow)
    {
        var form = new Form();
        var state = new TextEditorState { Text = string.Join('\n', Enumerable.Range(1, 40)) };
        form.Paint(Row(state, disabled: true, byItsRow));

        form.Widget.ScrollTargetAt(50f, 15f).ShouldNotBeNull("the rest of the text is read by scrolling it");
    }

    [Fact]
    public void TheFieldBesideItKeepsTheKeyboard()
    {
        // The dimming is resolved by depth, so one that never ended would reach the rows under it.
        var form = new Form();
        var typing = new TextInputState();
        var beside = new TextInputState();
        form.Paint(Row(beside), Row(typing));
        form.PressRow(1);

        form.Paint(Row(beside, disabled: true, byItsRow: true), Row(typing));

        form.Focused.ShouldBeSameAs(typing);
        form.Widget.GetRegisteredTextInputs().ShouldBe([typing]);
        form.Type("5");
        typing.Text.ShouldBe("5");
    }
}
