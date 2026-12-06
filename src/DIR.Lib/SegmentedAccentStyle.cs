using System;

namespace DIR.Lib;

/// <summary>Which look a <c>Builder.Segmented</c> takes.</summary>
public enum SegmentedLook
{
    /// <summary>DSN-1 v4's neutral track and raised pill. The default of every <c>Segmented</c> overload without a look, so every existing caller (tianwen, pilot, the prototype <c>segmented</c> kind) renders as before.</summary>
    Neutral,

    /// <summary>The chosen segment filled with <see cref="UiPalette.Accent"/>, the others a tint of it, split by thin dividers inside a fully round bar.</summary>
    Accent,
}

/// <summary>
/// The colours of the accent <see cref="SegmentedLook"/>: the chosen segment in the accent with the ink that reads on it,
/// the unchosen ones in a tint of the accent over the control plate (rest, hover, pressed) with ink at 4.5:1 on every one
/// of those fills, a divider and an edge at 3:1. Palette roles only, never a literal; where a palette misses a
/// contrast the tint, divider or edge is moved in steps until it meets it.
/// </summary>
public sealed record SegmentedAccentStyle
{
    /// <summary>Fill of the chosen segment.</summary>
    public required RGBAColor32 ChosenFill { get; init; }

    /// <summary>Text and icon on <see cref="ChosenFill"/> (<see cref="UiPalette.InkOn"/> of it).</summary>
    public required RGBAColor32 ChosenInk { get; init; }

    /// <summary>Fill of an unchosen segment at rest.</summary>
    public required RGBAColor32 TintFill { get; init; }

    /// <summary>Fill of an unchosen segment under the pointer.</summary>
    public required RGBAColor32 TintHoverFill { get; init; }

    /// <summary>Fill of an unchosen segment while held down.</summary>
    public required RGBAColor32 TintPressedFill { get; init; }

    /// <summary>Text and icon on the tint fills, 4.5:1 on each.</summary>
    public required RGBAColor32 TintInk { get; init; }

    /// <summary>Text and icon of a Dim unchosen segment (<see cref="Layout.ButtonGroupOption{T}.Dim"/>), or null to derive it
    /// (<see cref="TintDimInkOrDerived"/>). Init-only and optional, so a style written against 11.127 compiles.</summary>
    public RGBAColor32? TintDimInk { get; init; }

    /// <summary><see cref="TintDimInk"/>, else <see cref="TintInk"/> moved toward <see cref="TintFill"/> in tenths, stopping at the
    /// last step that still keeps 4.5:1 on the rest, hover and pressed fills.</summary>
    public RGBAColor32 TintDimInkOrDerived
        => TintDimInk ?? DimInk(TintInk, TintFill, 10, TintFill, TintHoverFill, TintPressedFill);

    /// <summary>The one move-in-tenths rule: <paramref name="ink"/> toward <paramref name="toward"/>, to the last step
    /// (of <paramref name="steps"/>) that keeps 4.5:1 on every one of <paramref name="fills"/>, or on a fill where <paramref name="ink"/> already
    /// reads below 4.5:1, never less than it does today; the ink itself when no step does.</summary>
    internal static RGBAColor32 DimInk(RGBAColor32 ink, RGBAColor32 toward, int steps, params RGBAColor32[] fills)
    {
        var best = ink;
        for (var step = 1; step <= steps; step++)
        {
            var c = RGBAColor32.Mix(ink, toward, step / (float)steps);
            var ok = true;
            foreach (var f in fills)
            {
                var floor = Math.Min(4.5f, RGBAColor32.ContrastRatio(ink, f));
                if (RGBAColor32.ContrastRatio(c, f) < floor) { ok = false; break; }
            }

            if (!ok) break;
            best = c;
        }

        return best;
    }

    /// <summary>The thin line between unchosen neighbours, 3:1 on <see cref="TintFill"/>.</summary>
    public required RGBAColor32 Divider { get; init; }

    /// <summary>The bar's edge ring, 3:1 on the page behind it.</summary>
    public required RGBAColor32 Edge { get; init; }

    /// <summary>Width of the divider and of the edge, design units.</summary>
    public float LineWidth { get; init; } = 1f;

    private const float TintStart = 0.24f;
    private const float TintDecay = 0.04f;
    private const float HoverExtra = 0.08f;
    private const float PressedExtra = 0.16f;

    /// <summary>Derives the style from <paramref name="palette"/>: the tint over <see cref="UiPalette.HeaderBg"/>, the edge measured against <see cref="UiPalette.ContentBg"/>.</summary>
    public static SegmentedAccentStyle For(UiPalette palette)
        => Build(palette.Accent, palette.InkOn(palette.Accent), palette.HeaderBg, palette.ContentBg, palette.BodyText, palette.ContentBg);

    /// <summary>Derives the style from the button styles when no palette is at hand (a hand-built <see cref="ControlStyles"/>): the plate is the standard fill.</summary>
    public static SegmentedAccentStyle From(ButtonStyle accent, ButtonStyle standard)
    {
        var plate = standard.RestFill ?? standard.HoverFill;
        return Build(accent.RestFill ?? accent.HoverFill, accent.Ink, plate, plate, standard.Ink, accent.Ink);
    }

    private static SegmentedAccentStyle Build(RGBAColor32 accent, RGBAColor32 chosenInk, RGBAColor32 plate, RGBAColor32 page,
        RGBAColor32 inkA, RGBAColor32 inkB)
    {
        // The ink is whichever of the two roles reads better; the tint backs off until the strongest (pressed) fill still has 4.5:1.
        RGBAColor32 Ink(RGBAColor32 fill)
            => RGBAColor32.ContrastRatio(inkA, fill) >= RGBAColor32.ContrastRatio(inkB, fill) ? inkA : inkB;

        var fraction = TintStart;
        RGBAColor32 ink;
        while (true)
        {
            var rest = RGBAColor32.Mix(plate, accent, fraction);
            var hover = RGBAColor32.Mix(plate, accent, fraction + HoverExtra);
            var pressed = RGBAColor32.Mix(plate, accent, fraction + PressedExtra);
            ink = Ink(pressed);
            if (fraction <= 0f
                || (RGBAColor32.ContrastRatio(ink, rest) >= 4.5f && RGBAColor32.ContrastRatio(ink, hover) >= 4.5f
                    && RGBAColor32.ContrastRatio(ink, pressed) >= 4.5f)) break;
            fraction = Math.Max(0f, fraction - TintDecay);
        }

        var tint = RGBAColor32.Mix(plate, accent, fraction);

        // Divider and edge: the accent moved toward the ink until it reaches 3:1 on what it is drawn on.
        var divider = MoveUntil(accent, ink, tint, 3f);
        var edge = MoveUntil(accent, inkA, page, 3f);
        return new SegmentedAccentStyle
        {
            ChosenFill = accent,
            ChosenInk = chosenInk,
            TintFill = tint,
            TintHoverFill = RGBAColor32.Mix(plate, accent, fraction + HoverExtra),
            TintPressedFill = RGBAColor32.Mix(plate, accent, fraction + PressedExtra),
            TintInk = ink,
            Divider = divider,
            Edge = edge,
        };
    }

    private static RGBAColor32 MoveUntil(RGBAColor32 from, RGBAColor32 toward, RGBAColor32 on, float ratio)
    {
        var c = from;
        for (var step = 1; step <= 10 && RGBAColor32.ContrastRatio(c, on) < ratio; step++)
        {
            c = RGBAColor32.Mix(from, toward, step / 10f);
        }

        return c;
    }
}
