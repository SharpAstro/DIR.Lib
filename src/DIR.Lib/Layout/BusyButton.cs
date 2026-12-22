using System;

namespace DIR.Lib.Layout;

/// <summary>Where a <see cref="Builder.BusyButton(string, string, BusyState, string?, Action?, Action, UiTheme, string, string, string?, float?, HitResult?, HitResult?, string?)"/>'s task is.</summary>
public enum BusyPhase
{
    /// <summary>Nothing running: the button rests and a press starts the task.</summary>
    Rest,
    /// <summary>Running: the spinner and the busy label, and a Stop segment when the task can be stopped.</summary>
    Busy,
    /// <summary>Stop was pressed and the task has not let go yet: the segment is folded away.</summary>
    Stopping,
    /// <summary>Finished: a tick and the done label in Success (moved toward the control ink where the button's fill needs it), with the result beside it.</summary>
    Done,
    /// <summary>Failed: the button rests again and the reason is beside it in Error.</summary>
    Failed,
}

/// <summary>
/// The state a <see cref="Builder.BusyButton(string, string, BusyState, string?, Action?, Action, UiTheme, string, string, string?, float?, HitResult?, HitResult?, string?)"/> is drawn in. The caller owns the task and passes the state it is in on each
/// build; nothing here is a timer, so holding <see cref="Done"/> for three seconds is the caller's (see
/// <see cref="HoldsDone"/>, which takes the clock as an argument).
/// </summary>
public sealed record BusyState
{
    /// <summary>Where the task is.</summary>
    public BusyPhase Phase { get; init; }

    /// <summary>True when a running task has gone past its estimate: the estimate text turns Warn.</summary>
    public bool PastEstimate { get; init; }

    /// <summary>The result beside a done button, or the reason beside a failed one.</summary>
    public string? Text { get; init; }

    /// <summary>The button at rest.</summary>
    public static BusyState Rest { get; } = new();

    /// <summary>The task is running.</summary>
    public static BusyState Busy { get; } = new() { Phase = BusyPhase.Busy };

    /// <summary>The task is running past its estimate.</summary>
    public static BusyState Overdue { get; } = new() { Phase = BusyPhase.Busy, PastEstimate = true };

    /// <summary>Stop was pressed; the task has not let go yet.</summary>
    public static BusyState Stopping { get; } = new() { Phase = BusyPhase.Stopping };

    /// <summary>The task finished, with <paramref name="result"/> shown beside the button.</summary>
    public static BusyState Done(string? result = null) => new() { Phase = BusyPhase.Done, Text = result };

    /// <summary>The task failed for <paramref name="reason"/>, shown beside the button in Error.</summary>
    public static BusyState Failed(string reason) => new() { Phase = BusyPhase.Failed, Text = reason };

    /// <summary>How long a done button is held before it rests, in seconds.</summary>
    public const double DoneHoldSeconds = 3.0;

    /// <summary>
    /// Whether a done state reached at <paramref name="doneAt"/> is still held at <paramref name="now"/> (both on the caller's
    /// monotonic clock, in milliseconds). The caller rests the button when this turns false; there is no timer here.
    /// </summary>
    public static bool HoldsDone(long doneAt, long now) => now - doneAt < (long)(DoneHoldSeconds * 1000.0);
}

public static partial class Builder
{
    // The Stop segment's width, the busy part's default width, the spinner's size and the gaps, in design units.
    private const float BusyStopWidth = 34f;
    private const float BusyStopSquare = 9f;
    private const float BusyDefaultWidth = 140f;
    private const float BusySpinnerSize = 14f;
    private const float SpinnerRingWidth = 2f;
    private const float BusyGap = 8f;
    private const float BusyEstimateGap = 10f;
    private const float BusyEstimateScale = 12f / 14f;
    private const float BusyStopHover = 0.28f;
    private const float BusyMarkMinContrast = 3f;

    /// <summary>The 11.113 signature, kept for binary compatibility: a fixed <paramref name="width"/>. Use the overload with a nullable width.</summary>
    [System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
    public static Node BusyButton(string label, string busyLabel, BusyState state, string? estimate, Action? onStop,
        Action onStart, UiTheme theme, string stoppingLabel, string doneLabel, string? stopTooltip,
        float width, HitResult? hit, HitResult? stopHit)
        => BusyButton(label, busyLabel, state, estimate, onStop, onStart, theme, stoppingLabel, doneLabel, stopTooltip,
            (float?)width, hit, stopHit, null);


    /// <summary>
    /// A button for a long-running task, from the theme's roles alone. At rest it is a Standard button that calls
    /// <paramref name="onStart"/>. Busy, the busy part keeps the rest button's place and exact size (<paramref name="width"/> design
    /// units, the same at every state), shows a spinner (the accent arc over a <see cref="UiPalette.SeparatorStrong"/> ring) before
    /// <paramref name="busyLabel"/> in <see cref="UiPalette.DimText"/> (moved toward the Standard button's ink where that is under 4.5:1
    /// on the button's fill, as in the red night palettes), and takes no press. When the task can be stopped
    /// (<paramref name="onStop"/> is not null) a Stop segment grows out of its LEFT edge, joined to it by a hairline inside one
    /// rounded edge, neutral at rest and Error on hover, its press calling <paramref name="onStop"/>. Growing left means the pointer
    /// that pressed the button is still over the busy part, so a double-click cannot stop what it just started.
    /// </summary>
    /// <remarks>
    /// <para><see cref="BusyPhase.Stopping"/> folds the segment away and reads <paramref name="stoppingLabel"/>; a null
    /// <paramref name="onStop"/> never grows one. <paramref name="estimate"/> (words, or "step 4 of 9") sits to the left of the whole
    /// control in DimText, in Warn once <see cref="BusyState.PastEstimate"/>. Done shows a Success tick and edge with
    /// <paramref name="doneLabel"/> and the state's result beside it; failed is the rest button with the state's reason beside it in
    /// Error. Build it in a row that keeps the button on the right, so the segment and the text grow leftwards.</para>
    /// <para>The Stop segment's hit is <paramref name="stopHit"/>, else <paramref name="hit"/>'s action with "/stop" after it
    /// when <paramref name="hit"/> is a <see cref="HitResult.ButtonHit"/>, else the label's; so two buttons with one label and
    /// their own hits never share a Stop.</para>
    /// <para>The spinner moves with <see cref="WindowUiSettings.MotionMilliseconds"/>; the host keeps frames coming while
    /// <see cref="WindowUiSettings.IsMoving"/> is up.</para>
    /// <para>With <paramref name="width"/> null the button is as wide as the engine's measure of its widest state (the rest label; the spinner and the busy label; the spinner and the stopping label; the tick and the done label, each with the Standard padding), never less than 140 design units, and every state takes that one width. An explicit <paramref name="width"/> wins. <paramref name="disabledReason"/> applies at Rest and Failed only: the button is flat, dimmed, takes no press and shows the reason as its tooltip, as <see cref="Builder.Button(string, ButtonKind, Action, UiTheme, IconKind?, bool, string?, string?, HitResult?, float?, bool)"/>'s does; it is ignored at Busy, Stopping and Done.</para>
    /// </remarks>
    public static Node BusyButton(string label, string busyLabel, BusyState state, string? estimate, Action? onStop,
        Action onStart, UiTheme theme, string stoppingLabel = "Stopping…", string doneLabel = "Done", string? stopTooltip = null,
        float? width = null, HitResult? hit = null, HitResult? stopHit = null, string? disabledReason = null)
    {
        ArgumentNullException.ThrowIfNull(label);
        ArgumentNullException.ThrowIfNull(busyLabel);
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(onStart);
        ArgumentNullException.ThrowIfNull(theme);
        var palette = theme.Palette;
        var metrics = theme.Metrics;
        var standard = theme.Controls.Standard;
        var height = metrics.ButtonHeight;
        var fontSize = metrics.BaseFontSize;
        var radius = standard.Radius;
        var edgeColour = standard.Edge ?? palette.SeparatorStrong;
        var ground = standard.RestFill ?? palette.PanelBg;

        // No width given: every state is laid over one sizer that holds the widest state's content, so the engine measures it.
        // The sizer text is empty and carries the measure in WidthSample, so no host paints it; its marks are empty boxes: it takes room and paints and hits nothing.
        Node Sized(Node visual)
        {
            if (width is not null) return visual;
            Node Part(Node lead, string text) => HStack(lead, Text("", fontSize, null, TextAlign.Near, TextAlign.Center, widthSample: text))
                .WithGap(BusyGap).Pad(standard.PaddingX + standard.EdgeWidth, 0f).HFixed(height);
            var spin = Spacer().WFixed(BusySpinnerSize).HFixed(BusySpinnerSize);
            var tick = Spacer().WFixed(fontSize).HFixed(fontSize);
            var sizer = Overlay(Spacer().WFixed(BusyDefaultWidth).HFixed(height),
                Overlay(Part(Spacer().WFixed(0f), label).WithGap(0f),
                    Overlay(Part(spin, busyLabel), Overlay(Part(spin, stoppingLabel), Part(tick, doneLabel)))));
            return Overlay(sizer, visual.WStar());
        }

        Node RestButton() => ButtonCore(label, ButtonKind.Standard, onStart, theme, null, false, disabledReason, null, hit, width, width is null);

        Node Beside(string? text, RGBAColor32 ink) => text is null
            ? Spacer().WStar()
            : Text(text, fontSize * BusyEstimateScale, ink, TextAlign.Far, TextAlign.Center).WStar().HFixed(height);

        Node Row(Node left, Node control) => HStack(left, control).WithGap(BusyEstimateGap).CrossCenter().WStar().HFixed(height);

        switch (state.Phase)
        {
            case BusyPhase.Rest:
                return Row(Spacer().WStar(), Sized(RestButton()));

            case BusyPhase.Failed:
                return Row(Beside(state.Text, palette.Error), Sized(RestButton()));

            case BusyPhase.Done:
            {
                var doneInk = ControlStyles.WordsOn(standard.Ink, palette.Success, ground);
                var part = HStack(Icon(IconKind.Check, fontSize, doneInk), Text(doneLabel, fontSize, doneInk, TextAlign.Near, TextAlign.Center))
                    .WithGap(BusyGap).CrossCenter().Pad(standard.PaddingX, 0f).HFixed(height).Radius(radius);
                if (width is { } doneWidth) part = part.WFixed(doneWidth);
                if (standard.RestFill is { } fill) part = part.Bg(fill);
                part = part.Border(palette.Success, standard.EdgeWidth, radius);
                return Row(Beside(state.Text, palette.BodyText), Sized(part));
            }
        }

        var stopping = state.Phase == BusyPhase.Stopping;
        var busyInk = ControlStyles.WordsOn(standard.Ink, palette.DimText, ground);
        var busyPart = HStack(Spinner(theme, BusySpinnerSize, stopping), Text(stopping ? stoppingLabel : busyLabel, fontSize, busyInk, TextAlign.Near, TextAlign.Center))
            .WithGap(BusyGap).CrossCenter().Pad(standard.PaddingX, 0f).HFixed(height)
            // A press on the busy part is swallowed and starts nothing.
            .Clickable(new HitResult.ChromeHit(), null, CursorKind.Default);
        if (width is { } busyWidth) busyPart = busyPart.WFixed(busyWidth);
        busyPart = Sized(busyPart);

        var parts = new System.Collections.Generic.List<Node>(3);
        if (onStop is not null && !stopping)
        {
            // The square itself turns Error while the pointer is over the segment (DSN-1 busy's "Hover on Stop").
            // Each colour is kept where it reads 3:1 on what the square stands on, else moved toward the button's own ink: a host may
            // restyle the button with a fill of the other lightness.
            var hoverFill = RGBAColor32.Mix(standard.RestFill ?? palette.HeaderBg, palette.Error, BusyStopHover);
            RGBAColor32 Mark(RGBAColor32 colour, RGBAColor32 fill)
                => RGBAColor32.ContrastRatio(colour, fill) >= BusyMarkMinContrast ? colour : ControlStyles.WordsOn(standard.Ink, colour, fill);
            var square = Spacer().WFixed(BusyStopSquare).HFixed(BusyStopSquare)
                .Bg(Mark(palette.BodyText, ground)).BgHoverWithHit(Mark(palette.Error, hoverFill)).Radius(2f);
            var stopId = stopHit ?? new HitResult.ButtonHit((hit is HitResult.ButtonHit own ? own.Action : label) + "/stop");
            var stop = HStack(Spacer().WStar(), square, Spacer().WStar()).CrossCenter()
                .WFixed(BusyStopWidth).HFixed(height).Radius(radius)
                .Clickable(stopId, _ => onStop())
                .BgHover(hoverFill)
                .WithFocusRing(palette.Focus, metrics.FocusRingWidth, metrics.FocusRingGap)
                .WithTooltip(stopTooltip ?? "Stop")
                .WithCursor(CursorKind.Pointer);
            parts.Add(stop);
            parts.Add(Spacer().WFixed(standard.EdgeWidth).HFixed(height).Bg(edgeColour));
        }
        parts.Add(busyPart);

        // One rest fill under every part and one edge over them: the Stop segment and the busy part read as one control.
        var row = HStack([.. parts]).CrossCenter().HFixed(height).Radius(radius);
        if (standard.RestFill is { } rest) row = row.Bg(rest);
        var control = Overlay(row, Spacer().Stretch().Radius(radius).Border(edgeColour, standard.EdgeWidth, radius));
        return Row(Beside(estimate, state.PastEstimate ? palette.Warn : palette.DimText), control);
    }

    /// <summary>
    /// The busy mark on its own, the one <see cref="Builder.BusyButton(string, string, BusyState, string?, Action?, Action, UiTheme, string, string, string?, float?, HitResult?, HitResult?, string?)"/> draws: the accent arc turning on a
    /// <see cref="UiPalette.SeparatorStrong"/> ring, <paramref name="size"/> design units square. For a task's progress shown
    /// outside its button, such as the step that is running in a list of a task's steps. <paramref name="stopping"/> draws the
    /// arc in <see cref="UiPalette.DimText"/>, as a stopping busy button does.
    /// </summary>
    /// <remarks>Like the busy button's, it moves with <see cref="WindowUiSettings.MotionMilliseconds"/> and raises
    /// <see cref="WindowUiSettings.IsMoving"/> while it is painted, so the host keeps frames coming. <see cref="StepMark"/> draws
    /// it for a running step, and its ring alone for a step still to come.</remarks>
    public static Node Spinner(UiTheme theme, float size = BusySpinnerSize, bool stopping = false)
    {
        ArgumentNullException.ThrowIfNull(theme);
        var palette = theme.Palette;
        return Overlay(SpinnerRing(palette, size), Icon(IconKind.Spinner, size, stopping ? palette.DimText : palette.Accent))
            .WFixed(size).HFixed(size);
    }

    /// <summary>The ring a spinner's arc turns on, <paramref name="size"/> design units square.</summary>
    private static Node SpinnerRing(UiPalette palette, float size)
        => Spacer().WFixed(size).HFixed(size).Border(palette.SeparatorStrong, SpinnerRingWidth, size / 2f);
}
