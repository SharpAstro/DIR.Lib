using System;

namespace DIR.Lib.Layout;

/// <summary>Where one step of a task is, as <see cref="Builder.StepMark"/> draws it.</summary>
public enum StepPhase
{
    /// <summary>No mark, its room kept: the step is listed but no run is going (a program shown before it runs).</summary>
    None,
    /// <summary>Not reached yet by the run going: the spinner's ring, empty.</summary>
    Pending,
    /// <summary>Running: the spinner, an accent arc turning on its ring.</summary>
    Running,
    /// <summary>Running while the task is being stopped: the spinner with its arc dimmed, as a stopping busy button's.</summary>
    Stopping,
    /// <summary>Finished: a tick in Success.</summary>
    Done,
    /// <summary>Failed, or refused before it could run: a warning mark in Error.</summary>
    Failed,
    /// <summary>Left out of the run (switched off, or not needed): a dash in DimText.</summary>
    Skipped,
}

/// <summary>One row of a <see cref="Builder.StepList"/>: what the step is called and where it is.</summary>
/// <param name="Label">The step's name, drawn after its number when the list numbers its steps.</param>
/// <param name="Phase">Where the step is.</param>
/// <remarks>A later field is an init-only property, never a constructor parameter (a binary break; see CLAUDE.md).</remarks>
public readonly record struct StepListItem(string Label, StepPhase Phase);

public static partial class Builder
{
    private const float StepGap = 6f;

    /// <summary>
    /// How much of a mark's box a tick, a warning or a dash inks. Every icon inks the full square it is given, while the ring and
    /// the spinner are a circle in theirs: at the full box a tick reached the step's number and outweighed the ring beside it.
    /// </summary>
    private const float StepGlyphScale = 0.75f;

    /// <summary>
    /// The mark for a step in <paramref name="phase"/>, <paramref name="size"/> design units square: nothing (its room kept), the
    /// spinner's empty ring, <see cref="Spinner"/>, a Success tick, an Error warning or a DimText dash. One mark for every step
    /// list and tree that says where a task's steps are, so a pending step, a running one and a finished one read the same in
    /// each: the ring a step waits with is the ring its spinner turns on.
    /// </summary>
    /// <remarks>A running or stopping mark moves (it is the spinner), so the host keeps frames coming while it is painted.</remarks>
    public static Node StepMark(StepPhase phase, UiTheme theme, float size)
    {
        ArgumentNullException.ThrowIfNull(theme);
        var palette = theme.Palette;
        var mark = phase switch
        {
            StepPhase.Pending => SpinnerRing(palette, size),
            StepPhase.Running => Spinner(theme, size),
            StepPhase.Stopping => Spinner(theme, size, stopping: true),
            StepPhase.Done => StepGlyph(IconKind.Check, size, palette.Success),
            StepPhase.Failed => StepGlyph(IconKind.Warning, size, palette.Error),
            StepPhase.Skipped => StepGlyph(IconKind.Minus, size, palette.DimText),
            _ => Spacer(),
        };
        return mark.WFixed(size).HFixed(size);
    }

    /// <summary>A glyph mark, <see cref="StepGlyphScale"/> of the box and centred in it.</summary>
    private static Node StepGlyph(IconKind kind, float size, RGBAColor32 ink)
    {
        var inner = size * StepGlyphScale;
        return HStack(Spacer().WStar(), Icon(kind, inner, ink).WFixed(inner).HFixed(inner), Spacer().WStar()).CrossCenter();
    }

    /// <summary>
    /// A task's steps one to a row, each after its <see cref="StepMark"/> and, when <paramref name="numbered"/>, its number
    /// ("3. remove-stars"), in <paramref name="fontSize"/>. The running step's name is in BodyText and the others' in DimText, so
    /// the eye finds the step under way; the marks say the rest. Every row keeps its mark's room whatever the phase, so the
    /// names stand still as a run starts, moves on and ends.
    /// </summary>
    /// <remarks>
    /// Rows have no gap between them, like the rows of a panel's own stack. The list takes no press. A host that repaints only
    /// what moves declares the list's rect for a frame drawn for the spinner.
    /// </remarks>
    public static Node StepList(ReadOnlySpan<StepListItem> steps, UiTheme theme, float fontSize, bool numbered = true)
    {
        ArgumentNullException.ThrowIfNull(theme);
        var palette = theme.Palette;
        var rows = new Node[steps.Length];
        for (var i = 0; i < steps.Length; i++)
        {
            var step = steps[i];
            var underWay = step.Phase is StepPhase.Running or StepPhase.Stopping;
            var label = numbered ? $"{i + 1}. {step.Label}" : step.Label;
            rows[i] = HStack(StepMark(step.Phase, theme, fontSize),
                    Text(label, fontSize, underWay ? palette.BodyText : palette.DimText, TextAlign.Near, TextAlign.Center).WithTooltip(label).WStar())
                .WithGap(StepGap).CrossCenter().WStar();
        }
        return VStack(rows).WStar();
    }
}
