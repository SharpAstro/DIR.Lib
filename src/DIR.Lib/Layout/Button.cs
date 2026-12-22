using System;
using System.Collections.Generic;

namespace DIR.Lib.Layout;

/// <summary>Which themed look a <see cref="Builder.Button(string, ButtonKind, Action, UiTheme, IconKind?, bool, string?, string?, HitResult?, float?, bool)"/> takes from <see cref="UiTheme.Controls"/>.</summary>
public enum ButtonKind
{
    /// <summary>The one primary action: accent fill.</summary>
    Accent,
    /// <summary>The ordinary button: neutral fill and edge.</summary>
    Standard,
    /// <summary>A quiet button: no fill at rest.</summary>
    Subtle,
    /// <summary>A destroying action at rest: the standard button with its label in <see cref="UiPalette.Error"/>.</summary>
    /// <remarks>Appended last so the values of the earlier members do not move.</remarks>
    Destructive,
    /// <summary>A passed status pill: <see cref="UiPalette.Success"/> tinted, pill-round.</summary>
    Pass,
    /// <summary>A pending status pill: <see cref="UiPalette.Warn"/> tinted, pill-round.</summary>
    Pending,
    /// <summary>A failed status pill: <see cref="UiPalette.Error"/> tinted, pill-round.</summary>
    Fail,
    /// <summary>A lit chosen pill: the accent fill, pill-round.</summary>
    Lit,
}

public static partial class Builder
{
    // Fraction of the way from the ink to the ground when a style names no disabled ink.
    internal const float DisabledInkMix = 0.5f;

    // A label longer than this (characters) is shown whole as the tooltip when the caller names none, since it may end in an ellipsis.
    // A shorter label cut in a very narrow room has no hover text unless the caller gives a tooltip.
    internal const int LongLabelTooltipLength = 32;

    /// <summary>The disclosure mark of a button that opens something: the small chevron at the text's size (design language), not the large filled caret icon.</summary>
    internal const string OpensChevron = "›";

    /// <summary>
    /// A themed text button, drawn from <see cref="UiTheme.Controls"/> alone (fills, edge, radius, padding, ink), at
    /// <see cref="UiMetrics.ButtonHeight"/>. Hover, pressed and keyboard focus are declared fills
    /// (<see cref="Node.BgHover"/>, <see cref="Node.BgPressed"/>, <see cref="Node.FocusRing"/>), so the look follows the
    /// pointer with no state of the caller's. <paramref name="opens"/> adds a trailing small chevron, a `›` text leaf in the button's ink
    /// ("this opens something behind it"; design-language.md section 4. Until 11.104 it was the <see cref="IconKind.CaretRight"/> icon, so a cell host now draws `›` where it drew `▶`). A <paramref name="disabledReason"/> makes the button flat (no hover, no pressed), dims
    /// the ink, takes no press and shows the reason as its tooltip with the not-allowed cursor.
    /// </summary>
    /// <remarks>Keyboard focus shows only for a button in a declared list (<see cref="Node.ListOf(ListCursor, string)"/>) whose <paramref name="hit"/>
    /// is that list's <see cref="HitResult.ListItemHit"/>: focus resolves through the list cursor, not the default hit.
    /// The hit identity is <c>ButtonHit(label)</c> unless <paramref name="hit"/> says otherwise: pass one when two buttons share a label in a frame.
    /// <para><paramref name="width"/> (design units) gives the button exactly that width, with the label, its icon and the opens chevron centred
    /// in it; a label wider than the room ends in an ellipsis, and a label over 32 characters is its own tooltip when none is given.
    /// <paramref name="fill"/> takes the width the parent gives instead (the label centred in it); a <paramref name="width"/> wins over it.
    /// With neither, the button is as wide as its content, as before. A <paramref name="width"/> that is not finite or is negative throws
    /// <see cref="ArgumentOutOfRangeException"/>. Known limit: the ellipsis needs room, so a width that cannot hold the padding, the icon and the
    /// opens chevron leaves the label no room and none of it shows (the button keeps its width).</para></remarks>
    public static Node Button(string label, ButtonKind kind, Action onClick, UiTheme theme,
        IconKind? icon = null, bool opens = false, string? disabledReason = null, string? tooltip = null, HitResult? hit = null,
        float? width = null, bool fill = false)
        => FillWidth(ButtonCore(label, kind, onClick, theme, icon, opens, disabledReason, tooltip, hit, width, fill), width, fill);

    /// <summary>The 11.138 signature, kept for binary compatibility. Use the overload with <c>width</c> and <c>fill</c>.</summary>
    [System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
    public static Node Button(string label, ButtonKind kind, Action onClick, UiTheme theme,
        IconKind? icon, bool opens, string? disabledReason, string? tooltip, HitResult? hit)
        => Button(label, kind, onClick, theme, icon, opens, disabledReason, tooltip, hit, null, false);

    /// <summary>
    /// A button drawn from a <see cref="ButtonStyle"/> the caller holds (for example <see cref="ButtonStyle.Tinted"/>) instead of one of
    /// the theme's kinds; otherwise as the <see cref="ButtonKind"/> overload, including <paramref name="width"/> and <paramref name="fill"/>.
    /// </summary>
    public static Node Button(string label, ButtonStyle style, Action onClick, UiTheme theme,
        IconKind? icon = null, bool opens = false, string? disabledReason = null, string? tooltip = null, HitResult? hit = null,
        float? width = null, bool fill = false)
    {
        ArgumentNullException.ThrowIfNull(style);
        return FillWidth(ButtonCore(label, style, onClick, theme, icon, opens, disabledReason, tooltip, hit, width, fill), width, fill);
    }

    /// <summary>The 11.138 signature, kept for binary compatibility. Use the overload with <c>width</c> and <c>fill</c>.</summary>
    [System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
    public static Node Button(string label, ButtonStyle style, Action onClick, UiTheme theme,
        IconKind? icon, bool opens, string? disabledReason, string? tooltip, HitResult? hit)
        => Button(label, style, onClick, theme, icon, opens, disabledReason, tooltip, hit, null, false);

    // fill with no width: the button takes the parent's width (WStar) and ButtonCore centres the label in it. A width wins over fill.
    private static Node FillWidth(Node button, float? width, bool fill) => fill && width is null ? button.WStar() : button;

    internal static Node ButtonCore(string label, ButtonKind kind, Action onClick, UiTheme theme,
        IconKind? icon, bool opens, string? disabledReason, string? tooltip, HitResult? hit, float? fixedWidth, bool fill = false)
    {
        ArgumentNullException.ThrowIfNull(theme);
        var controls = theme.Controls;
        var style = kind switch
        {
            ButtonKind.Accent => controls.Accent,
            ButtonKind.Standard => controls.Standard,
            ButtonKind.Destructive => controls.DestructiveOrDerived,
            ButtonKind.Pass => controls.PassOrDerived,
            ButtonKind.Pending => controls.PendingOrDerived,
            ButtonKind.Fail => controls.FailOrDerived,
            ButtonKind.Lit => controls.LitOrDerived,
            _ => controls.Subtle,
        };
        return ButtonCore(label, style, onClick, theme, icon, opens, disabledReason, tooltip, hit, fixedWidth, fill);
    }

    // The button itself; a fixed width (design units) centres the label in it instead of sizing the button to the label.
    internal static Node ButtonCore(string label, ButtonStyle style, Action onClick, UiTheme theme,
        IconKind? icon, bool opens, string? disabledReason, string? tooltip, HitResult? hit, float? fixedWidth, bool fill = false)
    {
        ArgumentNullException.ThrowIfNull(label);
        ArgumentNullException.ThrowIfNull(onClick);
        ArgumentNullException.ThrowIfNull(theme);
        if (fixedWidth is { } w && (!float.IsFinite(w) || w < 0f))
            throw new ArgumentOutOfRangeException(nameof(fixedWidth), w, "width must be a finite, non-negative number of design units.");
        var enabled = disabledReason is null;
        var ink = enabled ? style.Ink : style.DisabledInk ?? RGBAColor32.Mix(style.Ink, theme.Palette.PanelBg, DisabledInkMix);
        var fontSize = theme.Metrics.BaseFontSize;

        var parts = new List<Node>(3);
        if (icon is { } kindOfIcon) parts.Add(Icon(kindOfIcon, fontSize, ink));
        // One line: a label wider than the room ends in an ellipsis (Wrap.Ellipsis) instead of being cut by the button's edge.
        parts.Add(WrapH(Text(label, fontSize, ink, TextAlign.Near, TextAlign.Center).WAuto()).WithMaxLines(1, true));
        if (opens) parts.Add(Text(OpensChevron, fontSize, ink, TextAlign.Near, TextAlign.Center));

        // IconWordGap is the one size not taken from the theme: the icon-to-word gap Segmented and IconToggle share, kept
        // in one constant so the three controls agree. Moving it to UiMetrics is for all three at once, not this button.
        // fill: no width of its own, but the label is centred in whatever width the parent gives (BusyButton's measured width).
        if (fixedWidth is not null || fill)
        {
            parts.Insert(0, Spacer().WStar());
            parts.Add(Spacer().WStar());
        }
        // The centring spacers are not content: with a bare label they take no gap, or a measured button would be two gaps wider
        // than its label and padding (BusyButton's other states are not).
        var gap = (fixedWidth is not null || fill) && icon is null && !opens ? 0f : IconWordGap;
        var cell = HStack([.. parts]).WithGap(gap).CrossCenter()
            .Pad(style.PaddingX, 0f).HFixed(theme.Metrics.ButtonHeight).Radius(style.Radius);
        if (fixedWidth is { } fixedW) cell = cell.WFixed(fixedW);
        if (style.RestFill is { } rest) cell = cell.Bg(rest);
        if (style.Edge is { } edge) cell = cell.Border(edge, style.EdgeWidth, style.Radius);

        cell = cell.Clickable(hit ?? new HitResult.ButtonHit(label), enabled ? _ => onClick() : null);
        if (disabledReason is { } why) return cell.DisabledInItsInk(why);

        // A long label may end in an ellipsis, so it is the tooltip unless the caller gave one.
        tooltip ??= label.Length > LongLabelTooltipLength ? label : null;
        cell = cell.BgHover(style.HoverFill).WithFocusRing(theme.Palette.Focus, theme.Metrics.FocusRingWidth, theme.Metrics.FocusRingGap).BgPressed(style.PressedFill)
            .WithCursor(CursorKind.Pointer);
        return tooltip is null ? cell : cell.WithTooltip(tooltip);
    }
}
