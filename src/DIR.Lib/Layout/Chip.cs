using System;
using System.Collections.Generic;

namespace DIR.Lib.Layout;

public static partial class Builder
{
    /// <summary>
    /// A themed filter chip, drawn from <see cref="ControlStyles.ChipOrDerived"/> alone, at
    /// <see cref="UiMetrics.ButtonHeight"/> and fully round unless the style names a radius. On is filled with the accent
    /// and has no ring; off is the neutral control fill with the control edge ring. Hover, pressed and keyboard focus are
    /// declared fills. <paramref name="onClick"/> receives the <see cref="InputModifier"/> of the press, so a host can select
    /// one chip on a plain click and extend the selection with Shift or Ctrl. A <paramref name="disabledReason"/> makes the
    /// chip flat and neutral (off fill and ring, even when on, so the dimmed ink keeps 4.5:1), dims the ink, takes no press and shows the reason as its tooltip.
    /// </summary>
    /// <remarks>The hit identity is <c>ButtonHit(label)</c> unless <paramref name="hit"/> says otherwise. Keyboard focus shows
    /// only for a chip in a <see cref="ChipRow"/> whose hit is that list's <see cref="HitResult.ListItemHit"/>.</remarks>
    public static Node Chip(string label, bool on, Action<InputModifier> onClick, UiTheme theme,
        IconKind? icon = null, string? disabledReason = null, string? tooltip = null, HitResult? hit = null)
    {
        ArgumentNullException.ThrowIfNull(label);
        ArgumentNullException.ThrowIfNull(onClick);
        ArgumentNullException.ThrowIfNull(theme);
        var style = theme.Controls.ChipOrDerived;
        var enabled = disabledReason is null;
        var radius = style.Radius ?? theme.Metrics.ButtonHeight / 2f;
        // A disabled chip is flat and neutral whether on or off: the dimmed ink cannot reach 4.5:1 on the accent, so the
        // accent fill is dropped rather than the contrast.
        var lit = on && enabled;
        var ink = lit ? style.OnInk : style.OffInk;
        if (!enabled) ink = style.DisabledInk ?? RGBAColor32.Mix(ink, theme.Palette.PanelBg, DisabledInkMix);
        var fontSize = theme.Metrics.BaseFontSize;

        var parts = new List<Node>(2);
        if (icon is { } kindOfIcon) parts.Add(Icon(kindOfIcon, fontSize, ink));
        parts.Add(Text(label, fontSize, ink, TextAlign.Near, TextAlign.Center));

        var cell = HStack([.. parts]).WithGap(IconWordGap).CrossCenter()
            .Pad(style.PaddingX, 0f).HFixed(theme.Metrics.ButtonHeight).Radius(radius)
            .Bg(lit ? style.OnFill : style.OffFill);
        if (!lit && style.OffEdge is { } edge) cell = cell.Border(edge, style.EdgeWidth, radius);

        cell = cell.Clickable(hit ?? new HitResult.ButtonHit(label), enabled ? onClick : null);
        if (disabledReason is { } why) return cell.DisabledInItsInk(why);

        var hover = on ? style.OnHoverFill : style.OffHoverFill;
        var pressed = on ? style.OnPressedFill : style.OffPressedFill;
        cell = cell.BgHover(hover).WithFocusRing(theme.Palette.Focus, theme.Metrics.FocusRingWidth, theme.Metrics.FocusRingGap).BgPressed(pressed).WithCursor(CursorKind.Pointer);
        return tooltip is null ? cell : cell.WithTooltip(tooltip);
    }

    /// <summary>
    /// A removable chip: the label and a trailing close mark as one control with TWO hits. The body is
    /// <c>ButtonHit(label)</c> (or <paramref name="hit"/>) and runs <paramref name="onClick"/>; a null
    /// <paramref name="onClick"/> leaves the label with no hit. The mark is <c>ButtonHit(label + ":remove")</c> (or
    /// <paramref name="removeHit"/>), the only part that calls <paramref name="onRemove"/>, with its own round hover and
    /// pressed fill, the pointer cursor and the tooltip "Remove <paramref name="label"/>". Colours and sizes come from
    /// <see cref="ControlStyles.ChipOrDerived"/> (the off look), so a night palette needs nothing here.
    /// </summary>
    /// <remarks>
    /// The cross is not reachable by keyboard; only the body takes the list cursor and its focus ring.
    /// A label wider than <paramref name="maxWidth"/> (or than the room) ends in an ellipsis through a one-line
    /// <see cref="Node.Wrap.Ellipsis"/> wrap, never a cut string; when <paramref name="maxWidth"/> is set the chip's tooltip
    /// is the whole label unless <paramref name="tooltip"/> says otherwise. A <paramref name="disabledReason"/> makes both
    /// parts flat and press-less and shows the reason.
    /// </remarks>
    public static Node RemovableChip(string label, Action onRemove, UiTheme theme, Action<InputModifier>? onClick = null,
        string? disabledReason = null, string? tooltip = null, HitResult? hit = null, HitResult? removeHit = null,
        float? maxWidth = null)
    {
        ArgumentNullException.ThrowIfNull(label);
        ArgumentNullException.ThrowIfNull(onRemove);
        ArgumentNullException.ThrowIfNull(theme);
        var style = theme.Controls.ChipOrDerived;
        var enabled = disabledReason is null;
        var height = theme.Metrics.ButtonHeight;
        var radius = style.Radius ?? height / 2f;
        var ink = style.OffInk;
        if (!enabled) ink = style.DisabledInk ?? RGBAColor32.Mix(ink, theme.Palette.PanelBg, DisabledInkMix);
        var fontSize = theme.Metrics.BaseFontSize;

        var side = height * style.RemoveMarkScaleOrDerived;
        var mark = Icon(IconKind.Close, side * 0.6f, ink).WFixed(side).HFixed(side).Radius(side / 2f)
            .Clickable(removeHit ?? new HitResult.ButtonHit(label + ":remove"), enabled ? _ => onRemove() : null);
        if (disabledReason is not { } markReason)
        {
            mark = mark.BgHover(style.RemoveHoverFillOrDerived).BgPressed(style.RemovePressedFillOrDerived)
                .WithCursor(CursorKind.Pointer).WithTooltip("Remove " + label);
        }
        else
        {
            mark = mark.DisabledInItsInk(markReason);
        }

        // The chip is two parts side by side: the body (lead-in and label), which alone carries the body's hit, hover and
        // pressed fills, cursor and focus ring, and the cross. So a label with no click never lights, and the cross
        // never lights the body. The widths add up to the single-node form: PaddingX each side, a gap before and after
        // the label, the cross inset from the trailing edge.
        var leadWidth = style.PaddingX + IconWordGap;
        // The label's own cap: maxWidth less everything else in the row, so the one-line Ellipsis wrap is what ends it.
        var text = WrapH(Text(label, fontSize, ink, TextAlign.Near, TextAlign.Center).WAuto())
            .WithMaxLines(1, true);
        if (maxWidth is { } room)
            text = text.WClamp(0f, MathF.Max(0f, room - leadWidth - IconWordGap - side - ChipStyle.RemoveMarkInset));
        var body = HStack(Spacer().WFixed(leadWidth).HStar(), text, Spacer().WFixed(IconWordGap).HStar())
            .CrossCenter().HFixed(height).Radius(radius);
        if (onClick is not null)
        {
            body = body.Clickable(hit ?? new HitResult.ButtonHit(label), enabled ? onClick : null);
            if (enabled)
            {
                body = body.BgHover(style.OffHoverFill).BgPressed(style.OffPressedFill)
                    .WithCursor(CursorKind.Pointer)
                    .WithFocusRing(theme.Palette.Focus, theme.Metrics.FocusRingWidth, theme.Metrics.FocusRingGap);
            }
        }
        var cell = HStack(body, mark, Spacer().WFixed(ChipStyle.RemoveMarkInset).HStar()).CrossCenter()
            .HFixed(height).Radius(radius).Bg(style.OffFill);
        if (maxWidth is { } cap) cell = cell.WClamp(0f, cap);
        if (style.OffEdge is { } edge) cell = cell.Border(edge, style.EdgeWidth, radius);

        if (disabledReason is { } why) return cell.DisabledInItsInk(why);
        var shown = tooltip ?? (maxWidth is null ? null : label);
        return shown is null ? cell : cell.WithTooltip(shown);
    }

    /// <summary>
    /// Lays <paramref name="chips"/> out in a row and declares them a horizontal list on <paramref name="cursor"/>, so
    /// Left and Right move the keyboard between chips. A step never toggles a chip (<c>selectOnStep</c> stays false); Enter
    /// presses the chip under the cursor. Give each chip <c>new HitResult.ListItemHit(listId, index)</c> as its hit.
    /// </summary>
    public static Node ChipRow(ListCursor cursor, string listId, UiTheme theme, params Node[] chips)
    {
        ArgumentNullException.ThrowIfNull(cursor);
        ArgumentNullException.ThrowIfNull(listId);
        ArgumentNullException.ThrowIfNull(theme);
        ArgumentNullException.ThrowIfNull(chips);
        return HStack(chips).WithGap(theme.Metrics.Padding).CrossCenter()
            .ListOf(cursor, listId, horizontal: true, selectOnStep: false);
    }
}
