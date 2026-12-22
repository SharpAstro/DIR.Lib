using System;
using System.Collections.Generic;
using System.Linq;

namespace DIR.Lib.Layout;

public static partial class Builder
{
    /// <summary>Space between the segments of a <see cref="Builder.Segmented{T}(ReadOnlySpan{ButtonGroupOption{T}}, T, Action{T}, UiTheme, ListCursor, string, float)"/>, and between its edge and them, design units.</summary>
    internal const float SegmentedInset = 2f;

    /// <summary>Side padding of a segment on a character-cell grid, design units. Assumes 8 design units per column (Console.Lib's PixelAuthored mapping floors it to one column), so it reads as one column a side; a context with another column width needs a matching value.</summary>
    internal const float SegmentCellPadding = 8f;

    /// <summary>Corner radius of one segment inside a <see cref="Builder.Segmented{T}(ReadOnlySpan{ButtonGroupOption{T}}, T, Action{T}, UiTheme, ListCursor, string, float)"/>, design units.</summary>
    internal const float SegmentRadius = 7f;

    /// <summary>Gap between an icon and its word in a segment or an icon toggle, design units.</summary>
    internal const float IconWordGap = 6f;

    /// <summary>Corner radius of the track of a <see cref="Builder.Segmented{T}(ReadOnlySpan{ButtonGroupOption{T}}, T, Action{T}, UiTheme, ListCursor, string, float)"/>, design units (the screen's 9 on a 30-unit control).</summary>
    internal const float SegmentTrackRadius = 9f;

    /// <summary>
    /// A themed segmented control: one of <paramref name="options"/> is <paramref name="selected"/>; each segment shows its
    /// icon AND its word, and a press on another hands its value to <paramref name="onSelect"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Built from the theme alone, as DSN-1 v4 draws it.</b> One rounded track (<see cref="UiPalette.HeaderBg"/>, radius
    /// 9) holds the segments; the chosen one is a raised neutral pill (<see cref="UiPalette.SeparatorStrong"/>, radius 7) in
    /// <see cref="UiPalette.BodyText"/>, never the accent; the others are <see cref="UiPalette.DimText"/> (lifted to 4.5:1 on the track on a dark one-hue palette, #430) with no rest fill
    /// and a faint pill (<see cref="UiPalette.Separator"/>) under the pointer. Its height is
    /// <see cref="UiMetrics.ButtonHeight"/>, so it shares a row with buttons.
    /// </para>
    /// <para>
    /// <b>The words drop together, by measurement.</b> The control is the full form (icon and word) with an icon-only
    /// <see cref="Node.NarrowForm"/> that replaces it whole when the full form does not fit the room it is given, so
    /// no host guesses a width. In the narrow form each segment's word is its tooltip. By default the control is as
    /// wide as its content; a sizing set on the result applies to the full form only.
    /// </para>
    /// <para>
    /// <b>On a character-cell grid</b> (<see cref="IMeasureContext{T}.IsCellGrid"/>) the control takes its
    /// <see cref="Node.CellForm"/>: one row of bare segments, with no track, inset, border or radius on the container, each segment
    /// carrying its own fill (chosen <see cref="UiPalette.SeparatorStrong"/>, the others <see cref="UiPalette.HeaderBg"/>, hover
    /// <see cref="UiPalette.Separator"/>), with an icon-only narrow form of its own. A parent reads the sizing of that form on a cell
    /// grid, and a sizing set on the result applies to the pixel form only.
    /// </para>
    /// <para>
    /// <b>Keys.</b> When at least one enabled segment has no <see cref="ButtonGroupOption{T}.Hit"/> of its own, the control declares
    /// a horizontal list (<see cref="DeclaredList.Horizontal"/>); a bar whose enabled segments all state their own hit declares none,
    /// so it does not take the page's Up and Down. With a list: with the control
    /// focused or last pressed, Left and Right move the choice to the next enabled segment, as a press would, and the
    /// track is ringed with <see cref="UiPalette.Focus"/> while its list holds the keyboard
    /// (<see cref="WindowUiSettings.KeyboardListId"/>). A segment's <see cref="ButtonGroupOption{T}.Shortcut"/> chooses
    /// it. A disabled segment takes no press, is stepped over, and shows <see cref="ButtonGroupOption{T}.DisabledReason"/>
    /// as its tooltip. A null <paramref name="onSelect"/> makes the control a display that registers nothing, as
    /// <see cref="ButtonGroup{T}"/> does.
    /// </para>
    /// <para>
    /// Building it syncs <paramref name="cursor"/> to the chosen segment, so the first arrow steps off what the reader
    /// sees. Each segment is a <see cref="HitResult.ListItemHit"/> of <paramref name="listId"/> unless the option states its
    /// own <see cref="ButtonGroupOption{T}.Hit"/> (then it is not on the arrow walk).
    /// </para>
    /// <para>
    /// A <c>lockedReason</c> dims the whole control (flat track, edge, muted pill), takes no press, key or
    /// shortcut, and shows the reason as every segment's tooltip.
    /// </para>
    /// </remarks>
    /// <param name="listId">The id of the control's declared list; unique on a frame that has other lists.</param>
    /// <param name="cursor">The keyboard's place in the control. Keep one per control.</param>
    /// <param name="fontSize">Word and icon size, design units.</param>
    public static Node Segmented<T>(ReadOnlySpan<ButtonGroupOption<T>> options, T selected, Action<T>? onSelect,
        UiTheme theme, ListCursor cursor, string listId, float fontSize = 14f)
        => Segmented(options, selected, onSelect, theme, cursor, listId, (string?)null, fontSize);

    /// <inheritdoc cref="Segmented{T}(ReadOnlySpan{ButtonGroupOption{T}}, T, Action{T}?, UiTheme, ListCursor, string, float)"/>
    /// <param name="lockedReason">When not null the control is locked: dimmed, no press, and this is its tooltip.</param>
    public static Node Segmented<T>(ReadOnlySpan<ButtonGroupOption<T>> options, T selected, Action<T>? onSelect,
        UiTheme theme, ListCursor cursor, string listId, string? lockedReason, float fontSize = 14f)
        => Segmented(options, selected, onSelect, theme, cursor, listId, lockedReason, fillTrack: false, fontSize);

    /// <summary>
    /// <see cref="Segmented{T}(ReadOnlySpan{ButtonGroupOption{T}}, T, Action{T}?, UiTheme, ListCursor, string, float)"/> in a chosen
    /// <paramref name="look"/>. <see cref="SegmentedLook.Neutral"/> is the DSN-1 v4 look and draws exactly as the overloads without
    /// a look do. <see cref="SegmentedLook.Accent"/> (#380) fills the chosen segment with <see cref="UiPalette.Accent"/> and its
    /// <see cref="UiPalette.InkOn"/> ink, gives the unchosen ones a tint of the accent with ink at 4.5:1, splits unchosen
    /// neighbours with a thin divider, and rounds the bar and its segments fully (radius half of <see cref="UiMetrics.ButtonHeight"/>),
    /// in the colours of <see cref="ControlStyles.SegmentedAccentOrDerived"/>. On a cell grid it stays one row, the chosen segment in
    /// the accent. A <paramref name="lockedReason"/> draws the neutral locked look in either.
    /// </summary>
    /// <remarks>
    /// <b>Neutral stays the default</b> because tianwen's screens and pilot's DesignRenderParityTests render the neutral look and must not
    /// change; the accent form is opt-in, and this overload takes the look as a required parameter so existing calls keep binding to the old ones.
    /// </remarks>
    /// <param name="look">The look to draw.</param>
    public static Node Segmented<T>(ReadOnlySpan<ButtonGroupOption<T>> options, T selected, Action<T>? onSelect,
        UiTheme theme, ListCursor cursor, string listId, SegmentedLook look, string? lockedReason = null, bool fillTrack = false, float fontSize = 14f)
        => SegmentedCore(options, selected, onSelect, theme, cursor, listId, lockedReason, fillTrack, fontSize, look);

    /// <summary>
    /// <see cref="Segmented{T}(ReadOnlySpan{ButtonGroupOption{T}}, T, Action{T}?, UiTheme, ListCursor, string, SegmentedLook, string?, bool, float)"/>
    /// with the opt-in wrap (#389). With <paramref name="wrap"/> true, a bar whose full form does not fit its room breaks onto rows,
    /// each as many whole segments as fit, each row a joined bar (a <see cref="Node.Wrap.LineBar"/>), never wider than the room
    /// while each segment fits the room alone. A single segment wider than the room (an unbreakable word) keeps its own width and
    /// overflows it: a segment is never cut.
    /// </summary>
    /// <remarks>
    /// The engine takes one level of <see cref="Node.NarrowForm"/>, so with wrap the wrapped form IS the narrow form: the icon-only
    /// form is not offered and every word is kept. A bar that fits stays one row and arranges as without wrap. The wrapped form
    /// ignores <c>fillTrack</c>. On a cell grid the cell form wraps the same way onto one-cell rows. A new overload, because adding a
    /// defaulted parameter to the existing ones would be a binary break.
    /// </remarks>
    /// <param name="wrap">True to wrap onto rows when the full form does not fit.</param>
    public static Node Segmented<T>(ReadOnlySpan<ButtonGroupOption<T>> options, T selected, Action<T>? onSelect,
        UiTheme theme, ListCursor cursor, string listId, SegmentedLook look, bool wrap, string? lockedReason = null, bool fillTrack = false, float fontSize = 14f)
        => SegmentedCore(options, selected, onSelect, theme, cursor, listId, lockedReason, fillTrack, fontSize, look, wrap: wrap);

    /// <inheritdoc cref="Segmented{T}(ReadOnlySpan{ButtonGroupOption{T}}, T, Action{T}?, UiTheme, ListCursor, string, float)"/>
    /// <param name="lockedReason">When not null the control is locked: dimmed, no press, and this is its tooltip.</param>
    /// <param name="fillTrack">When true the segments share the track equally, so a control given more width than its
    /// content (a star or fixed width set on it) fills it, as the screen draws tianwen's rows; when false each segment is
    /// as wide as its content.</param>
    public static Node Segmented<T>(ReadOnlySpan<ButtonGroupOption<T>> options, T selected, Action<T>? onSelect,
        UiTheme theme, ListCursor cursor, string listId, string? lockedReason, bool fillTrack, float fontSize = 14f)
        => SegmentedCore(options, selected, onSelect, theme, cursor, listId, lockedReason, fillTrack, fontSize, SegmentedLook.Neutral);

    /// <summary>
    /// The multi-select form of <see cref="Segmented{T}(ReadOnlySpan{ButtonGroupOption{T}}, T, Action{T}?, UiTheme, ListCursor, string, SegmentedLook, string?, bool, float)"/>
    /// (#380): a SET of <paramref name="chosen"/> values, and a press handed its <see cref="InputModifier"/>, so a plain click picks
    /// one and Shift or Ctrl adds or removes, as <see cref="Chip(string, bool, Action{InputModifier}, UiTheme, IconKind?, string?, string?, HitResult?)"/> does.
    /// </summary>
    /// <remarks>
    /// <para>The caller holds the set; the control only reports presses. <see cref="SegmentedSelection.Next{T}"/> computes the next set
    /// from a press. Every enabled segment takes a press, chosen ones too (a toggle off). Chosen segments next to each other are drawn as
    /// one run: one rounded fill with no divider or gap between them and square inner corners, round outer ends (the whole bar's radius
    /// in <see cref="SegmentedLook.Accent"/>, the pill radius in Neutral).</para>
    /// <para>The list is horizontal WITHOUT select-on-step: Left and Right only move the keyboard, Enter or Space presses the segment
    /// under it (with the keys' modifiers). A segment's own <see cref="ButtonGroupOption{T}.Shortcut"/> is not declared (it would
    /// toggle). Words, narrow form, cell form (one row), disabled and locked segments behave as in the single-select control.</para>
    /// </remarks>
    /// <param name="chosen">The chosen values.</param>
    /// <param name="onPress">Called with the pressed value and the press's modifiers; null makes the control a display.</param>
    public static Node SegmentedMany<T>(ReadOnlySpan<ButtonGroupOption<T>> options, IReadOnlySet<T> chosen, Action<T, InputModifier>? onPress,
        UiTheme theme, ListCursor cursor, string listId, SegmentedLook look = SegmentedLook.Neutral, string? lockedReason = null,
        bool fillTrack = false, float fontSize = 14f)
    {
        ArgumentNullException.ThrowIfNull(chosen);
        return SegmentedCore(options, default, null, theme, cursor, listId, lockedReason, fillTrack, fontSize, look, chosen, onPress);
    }

    /// <summary>
    /// <see cref="SegmentedMany{T}(ReadOnlySpan{ButtonGroupOption{T}}, IReadOnlySet{T}, Action{T, InputModifier}?, UiTheme, ListCursor, string, SegmentedLook, string?, bool, float)"/>
    /// with the opt-in wrap (see <see cref="Segmented{T}(ReadOnlySpan{ButtonGroupOption{T}}, T, Action{T}?, UiTheme, ListCursor, string, SegmentedLook, bool, string?, bool, float)"/>).
    /// A chosen run splits at a row break: in the wrapped form every chosen segment carries its own fill.
    /// </summary>
    /// <param name="wrap">True to wrap onto rows when the full form does not fit.</param>
    public static Node SegmentedMany<T>(ReadOnlySpan<ButtonGroupOption<T>> options, IReadOnlySet<T> chosen, Action<T, InputModifier>? onPress,
        UiTheme theme, ListCursor cursor, string listId, SegmentedLook look, bool wrap, string? lockedReason = null,
        bool fillTrack = false, float fontSize = 14f)
    {
        ArgumentNullException.ThrowIfNull(chosen);
        return SegmentedCore(options, default, null, theme, cursor, listId, lockedReason, fillTrack, fontSize, look, chosen, onPress, wrap);
    }

    // An ink under 3:1 on the fill (DimText on a red night palette) cannot be dimmed into a readable one: the control ink takes over.
    private static RGBAColor32 DisabledSegmentInk(UiPalette palette, RGBAColor32 fill, RGBAColor32 ink)
        => ButtonStyle.TintedDisabledInk(
            RGBAColor32.ContrastRatio(ink, fill) >= ButtonStyle.TintedDisabledMinContrast ? ink : palette.ControlText, fill);

    private static Node SegmentedCore<T>(ReadOnlySpan<ButtonGroupOption<T>> options, T? selected, Action<T>? onSelect,
        UiTheme theme, ListCursor cursor, string listId, string? lockedReason, bool fillTrack, float fontSize, SegmentedLook look,
        IReadOnlySet<T>? chosen = null, Action<T, InputModifier>? onPress = null, bool wrap = false)
    {
        ArgumentNullException.ThrowIfNull(theme);
        ArgumentNullException.ThrowIfNull(cursor);
        var locked = lockedReason is not null;
        var palette = theme.Palette;
        var accentOn = look == SegmentedLook.Accent && !locked;
        var accent = theme.Controls.SegmentedAccentOrDerived;
        var pillRadius = theme.Metrics.ButtonHeight / 2f;
        var comparer = EqualityComparer<T>.Default;
        // Derived once per build: it is a handful of contrast measures, and hosts build every frame.
        // Neutral: DimText moved toward the track in fortieths (a tenth overshoots 4.5:1 on a track DimText only just clears), to the last step that keeps 4.5:1 on the rest fill (HeaderBg).
        // The hover fill (Separator) is not held to it: the palette's own DimText already misses 4.5:1 there.
        // The unchosen ink is UiPalette.ControlDimText: DimText, lifted to 4.5:1 on a dark one-hue palette (#430).
        var unchosenInk = palette.ControlDimText;
        // Where the ink was lifted (a dark one-hue palette, same helper), chosen and unchosen share one ink and differ only by a ~1.1:1 pill,
        // so the chosen segment or run gets a 3:1 edge on the track, laid OVER it (a border on the segment itself would change its size). Pixel forms only.
        // A locked bar is the neutral track too, so it is ringed the same way.
        var chosenEdge = !accentOn ? palette.ControlChosenEdge : null;
        // A locked word is dim but read, at 3:1 on what it stands on: unchosen on the flat PanelBg track, chosen on the Separator
        // pill, where DimText falls short on some palettes (pilot's Night) and the control ink takes over.
        var lockedInk = ButtonStyle.TintedDisabledInk(unchosenInk, palette.PanelBg);
        var lockedChosenInk = RGBAColor32.ContrastRatio(palette.DimText, palette.Separator) >= ButtonStyle.TintedDisabledMinContrast
            ? palette.DimText : palette.ControlText;
        var dimInk = accentOn ? accent.TintDimInkOrDerived
            : SegmentedAccentStyle.DimInk(unchosenInk, palette.HeaderBg, 40, palette.HeaderBg);

        var count = options.Length;
        var many = chosen is not null;
        var interactive = many ? onPress is not null : onSelect is not null;
        var selectedIndex = -1;
        var isChosen = new bool[options.Length];
        for (var i = 0; i < options.Length; i++)
        {
            if (chosen is not null ? chosen.Contains(options[i].Value) : comparer.Equals(options[i].Value, selected))
            {
                isChosen[i] = true;
                if (selectedIndex < 0) selectedIndex = i;
                if (!many) break;
            }
        }

        // An option with its own Hit is not on the arrow walk, so the cursor is not synced to its index.
        // Multi-select: the keyboard is not the choice, and each segment paints its own focus ring where the cursor is, so the
        // cursor is never opened here (a ring would show on a control nobody has touched); the first key opens it.
        if (!many && interactive && !locked && selectedIndex >= 0 && options[selectedIndex].Hit is null)
        {
            cursor.Open(listId, selectedIndex);
        }

        // The arrow walk can reach a row only when an enabled option has no Hit of its own. Without one, the bar declares no list
        // (and no bar focus ring), so it does not take the page's Up and Down (#389).
        var declaresList = false;
        for (var i = 0; i < options.Length; i++)
        {
            if (options[i].DisabledReason is null && options[i].Hit is null) { declaresList = true; break; }
        }

        var wide = new Node[options.Length];
        var narrow = new Node[options.Length];
        var cellWide = new Node[options.Length];
        var cellNarrow = new Node[options.Length];
        for (var i = 0; i < options.Length; i++)
        {
            wide[i] = Segment(options[i], i, withWord: true, cells: false);
            narrow[i] = wrap ? Segment(options[i], i, withWord: true, cells: false, wrapped: true) : Segment(options[i], i, withWord: false, cells: false);
            cellWide[i] = Segment(options[i], i, withWord: true, cells: true);
            cellNarrow[i] = Segment(options[i], i, withWord: false, cells: true);
        }

        if (wrap)
        {
            // The wrapped form IS the narrow form (the engine takes one level), so words are kept.
            return Container(wide).OrWhenNarrow(WrappedContainer(narrow))
                .OrInCells(CellContainer(cellWide).OrWhenNarrow(CellWrapped(cellWide)));
        }

        // On a character-cell grid the track cannot be drawn (a one-row filled container is a SolidStrip and the
        // inset and border leave the segments no row), so the cell form is bare segments, each with its own fill.
        return Container(wide).OrWhenNarrow(Container(narrow))
            .OrInCells(CellContainer(cellWide).OrWhenNarrow(CellContainer(cellNarrow)));

        // Cells: the same segments (each with its own fill) flowing onto one-cell rows.
        Node CellWrapped(Node[] segments)
        {
            var rows = WrapH(segments);
            if (!interactive || locked) return rows;
            return Keyed(rows);
        }

        // Pixel: each segment (never a run) in an item of the row's height, flowing onto rows ButtonHeight high, SegmentedInset
        // apart, with the bar drawn behind each row by the Wrap's line bar. The item's padding keeps the segment inside the bar's
        // edge (Accent: the ring width a side, so the segment's inner radius is concentric with the round end; Neutral: the
        // track's inset, half either side as the neighbour supplies the other half).
        Node WrappedContainer(Node[] segments)
        {
            var metrics = theme.Metrics;
            Node[] items;
            WrapLineBarStyle bar;
            if (accentOn)
            {
                // The room for the ring is a clear border, not padding: a border is reserved in whole pixels (as it is stroked), where
                // padding of 1 unit is 1.5 px at 150% and left the segment's fill over the ring's second row (#392).
                items = [.. segments.Select(x => HStack(x).Border(default(RGBAColor32) /* transparent on purpose */, accent.LineWidth).HFixed(metrics.ButtonHeight))];
                bar = new WrapLineBarStyle
                {
                    Fill = accent.TintFill, Edge = accent.Edge, EdgeWidth = accent.LineWidth, Radius = pillRadius,
                    Divider = accent.Edge, DividerWidth = accent.LineWidth,
                };
            }
            else
            {
                var across = SegmentedInset / 2f;
                var down = locked ? SegmentedInset - 1f : SegmentedInset;
                items = [.. segments.Select((x, i) => HStack(isChosen[i] ? Edged(x) : x).Pad(across, down).HFixed(metrics.ButtonHeight))];
                // The item's padding is half the inset (the neighbour supplies the other half), so the bar is drawn that much
                // LONGER at each row end: the row end is then SegmentedInset from the first segment, as on the one-row track (R1.4).
                // The wrap pads the same amount on its main axis, so the grown bar stays inside the room offered.
                bar = locked
                    ? new WrapLineBarStyle { Fill = palette.PanelBg, Edge = palette.Separator, EdgeWidth = 1f, Radius = SegmentTrackRadius, EndOutset = across }
                    : new WrapLineBarStyle { Fill = palette.HeaderBg, Radius = SegmentTrackRadius, EndOutset = across };
            }

            var rows = WrapH(items).WithGap(0f).WithLineGap(SegmentedInset).WithLineBar(bar);
            if (!accentOn) rows = rows.Pad(SegmentedInset / 2f, 0f);
            if (!interactive || locked) return rows;
            return Keyed(rows);
        }

        Node CellContainer(Node[] segments)
        {
            var row = HStack(segments);
            if (!interactive || locked) return row;
            return Keyed(row);
        }

        // The list that owns the segments. The single-select bar rings itself while it holds the keyboard; the multi-select
        // one does not, since each of its segments rings itself under the cursor (as a Chip in a ChipRow does), and a ring
        // on the bar as well would show two at once.
        Node Keyed(Node container)
        {
            if (!declaresList) return container;
            if (!many)
            {
                container = container.WithFocusRing(palette.Focus, theme.Metrics.FocusRingWidth, theme.Metrics.FocusRingGap);
            }

            return container.ListOf(cursor, listId, horizontal: true, selectOnStep: !many, activateOnSpace: many);
        }

        Node Container(Node[] segments)
        {
            var metrics = theme.Metrics;
            if (accentOn)
            {
                // Fully round bar: the segments fill it edge to edge inside a one-unit ring (no inset, no gap), split by ring-coloured
                // dividers; only the first and last segment are rounded, with the bar's inner radius, so a fill at an end is not clipped.
                var bar = HStack(WithDividers(segments)).Bg(accent.TintFill)
                    .Border(accent.Edge, accent.LineWidth, pillRadius).Radius(pillRadius).HFixed(metrics.ButtonHeight);
                if (!interactive) return bar;
                return Keyed(bar);
            }

            var row = HStack(Runs(segments)).WithGap(SegmentedInset)
                .Pad(locked ? SegmentedInset - 1f : SegmentedInset)
                .Bg(locked ? palette.PanelBg : palette.HeaderBg)
                .Radius(SegmentTrackRadius)
                .HFixed(metrics.ButtonHeight);
            if (locked) row = row.Border(palette.Separator, 1f, SegmentTrackRadius);
            if (!interactive || locked) return row;
            return Keyed(row);
        }

        // Multi-select: chosen neighbours become ONE rounded run (a container holding the fill), so there is no gap or divider
        // between them and the inner corners are square by construction; the outer ends keep the segment radius. The
        // single-select control has at most one chosen segment, which keeps its own fill, so its tree is unchanged.
        // Returns the items (segments and runs) with the index of each item's first segment.
        List<(Node Node, int First, int Last)> RunItems(Node[] segments)
        {
            var items = new List<(Node, int, int)>(segments.Length);
            for (var i = 0; i < segments.Length; i++)
            {
                if (!isChosen[i]) { items.Add((segments[i], i, i)); continue; }
                if (!many) { items.Add((Edged(segments[i]), i, i)); continue; }
                var end = i;
                while (end + 1 < segments.Length && isChosen[end + 1]) end++;
                var run = HStack(segments[i..(end + 1)]).HStar()
                    .Bg(locked ? palette.Separator : accentOn ? accent.ChosenFill : palette.SeparatorStrong)
                    .Radius(accentOn ? 0f : SegmentRadius);
                if (fillTrack) run = run.WStar();
                items.Add((Edged(run), i, end));
                i = end;
            }

            return items;
        }

        // The chosen edge: a transparent-filled, bordered spacer over the node in an Overlay, the way RoundEnds lays its patch, so nothing measures differently.
        Node Edged(Node chosenNode)
        {
            if (chosenEdge is not { } edge) return chosenNode;
            var ring = Spacer().WStar().HStar().Border(edge, 1f, SegmentRadius);
            var over = Overlay(chosenNode, ring).HStar();
            return fillTrack ? over.WStar() : over;
        }

        Node[] Runs(Node[] segments) => [.. RunItems(segments).Select(x => x.Node)];

        // Accent form: a 1 px divider in the bar's ring colour between every two items (chosen neighbours are one run, so none inside
        // it), full height so the segments read as joined edge to edge. The first and last item are rounded on their outer side.
        Node[] WithDividers(Node[] segments)
        {
            var result = new List<Node>(segments.Length * 2);
            var runItems = RunItems(segments);
            for (var i = 0; i < runItems.Count; i++)
            {
                if (i > 0)
                {
                    result.Add(Spacer().WFixed(accent.LineWidth).HStar().Bg(accent.Edge));
                }

                var item = runItems[i];
                var fill = isChosen[item.First] ? accent.ChosenFill : accent.TintFill;
                result.Add(RoundEnds(item.Node, i == 0, i == runItems.Count - 1, fill));
            }

            return [.. result];
        }

        // There is no per-corner radius, so an end item takes the full inner radius and a square patch of the same fill is laid under
        // its inner half, which leaves only the outer corners round.
        Node RoundEnds(Node item, bool first, bool last, RGBAColor32 fill)
        {
            if (!first && !last) return item;
            var rounded = item.Radius(EndRadius(first ? 0 : count - 1));
            if (first && last) return rounded;
            var patch = first
                ? HStack(Spacer().WStar().HStar(), Spacer().WStar().HStar().Bg(fill))
                : HStack(Spacer().WStar().HStar().Bg(fill), Spacer().WStar().HStar());
            patch = fillTrack ? patch.WStar().HStar() : patch.HStar();
            var wrapped = Overlay(patch, rounded).HStar();
            return fillTrack ? wrapped.WStar() : wrapped;
        }

        // In the accent form a segment is square; the first and last are rounded by RoundEnds, and again on the segment so a hover fill inside a run stays in the curve.
        float EndRadius(int index) => index == 0 || index == count - 1 ? Math.Max(0f, pillRadius - accent.LineWidth) : 0f;

        Node Segment(ButtonGroupOption<T> option, int index, bool withWord, bool cells, bool wrapped = false)
        {
            var isSelected = isChosen[index];
            var enabled = option.DisabledReason is null;
            var ink = locked ? (isSelected ? lockedChosenInk : lockedInk)
                : accentOn ? (isSelected ? accent.ChosenInk : accent.TintInk)
                : isSelected ? palette.BodyText : unchosenInk;
            // One disabled segment of an unlocked bar states its ink too, so the painter does not dim it a second time: dimmed
            // toward the fill it stands on, at 3:1 or more on it.
            var statesDisabledInk = interactive && !enabled && !locked && option.Ink is null;
            if (statesDisabledInk)
            {
                ink = accentOn
                    ? ButtonStyle.TintedDisabledInk(ink, isSelected ? accent.ChosenFill : accent.TintFill)
                    : DisabledSegmentInk(palette, isSelected ? palette.SeparatorStrong : palette.HeaderBg, ink);
            }

            if (option.Ink is { } ownInk) ink = ownInk;
            else if (option.Dim && !isSelected && !locked && !statesDisabledInk) ink = dimInk;

            Node face;
            if (option.Icon is { } icon)
            {
                var mark = Icon(icon, fontSize, ink);
                face = withWord && option.Label is { Length: > 0 } word
                    ? HStack(mark, Text(word, fontSize, ink, TextAlign.Near, TextAlign.Center)).WithGap(IconWordGap).CrossCenter()
                    : mark;
            }
            else
            {
                face = Text(option.Label ?? string.Empty, fontSize, ink, TextAlign.Center, TextAlign.Center);
            }

            // Cells: one row, one column of padding a side, no radius, and a fill of its own on every segment.
            var cell = cells ? face.Pad(SegmentCellPadding, 0f) : face.Pad(withWord ? 10f : 8f, 0f).HStar().Radius(accentOn ? (wrapped ? Math.Max(0f, pillRadius - accent.LineWidth) : EndRadius(index)) : SegmentRadius);
            if (fillTrack) cell = cell.WStar();
            if (isSelected && many && !cells && !wrapped)
            {
                // The fill sits on the run that holds this segment (RunItems), so neighbours join. A chosen segment takes
                // a press (toggle off), so it gets a hover and pressed fill of its own, a step toward its ink.
                if (interactive && enabled && !locked)
                {
                    var fill = accentOn ? accent.ChosenFill : palette.SeparatorStrong;
                    var toward = accentOn ? accent.ChosenInk : palette.BodyText;
                    cell = cell.BgHover(RGBAColor32.Mix(fill, toward, 0.10f)).BgPressed(RGBAColor32.Mix(fill, toward, 0.18f));
                }
            }
            else if (isSelected)
            {
                var chosenFill = locked ? palette.Separator : accentOn ? accent.ChosenFill : palette.SeparatorStrong;
                cell = cell.Bg(chosenFill);
                // A chosen segment of a multi-select bar takes a press (a toggle off) in the wrapped and the cell form too, so it
                // lights under the pointer a step toward its ink, as in a run (R1.1).
                if (many && interactive && enabled && !locked)
                {
                    var toward = accentOn ? accent.ChosenInk : palette.BodyText;
                    cell = cell.BgHover(RGBAColor32.Mix(chosenFill, toward, 0.10f)).BgPressed(RGBAColor32.Mix(chosenFill, toward, 0.18f));
                }
            }
            else if (accentOn)
            {
                if (cells) cell = cell.Bg(accent.TintFill);
                if (interactive && enabled) cell = cell.BgHover(accent.TintHoverFill).BgPressed(accent.TintPressedFill);
            }
            else if (cells)
            {
                cell = cell.Bg(locked ? palette.PanelBg : palette.HeaderBg);
                if (interactive && enabled && !locked) cell = cell.BgHover(palette.Separator);
            }
            else if (interactive && enabled && !locked)
            {
                cell = cell.BgHover(palette.Separator);
            }

            if (!interactive) return cell;

            var value = option.Value;
            var hit = option.Hit ?? new HitResult.ListItemHit(listId, index);
            Action<InputModifier>? press = !enabled || locked ? null
                : many ? (onPress is { } pressMany ? m => pressMany(value, m) : null)
                : !isSelected && onSelect is { } select ? _ => select(value) : null;
            cell = cell.Clickable(hit, press);
            // Multi-select: the cursor moves apart from the choice, so the segment under it declares its own ring (as a Chip does).
            if (many && enabled && !locked && declaresList)
            {
                cell = cell.WithFocusRing(palette.Focus, theme.Metrics.FocusRingWidth, theme.Metrics.FocusRingGap);
            }

            if (lockedReason is { } held)
            {
                // The locked inks above are what is drawn; an ink the caller gave the segment is dimmed as any disabled text is.
                cell = option.Ink is null ? cell.DisabledInItsInk(held) : cell.Disabled(held);
            }
            else if (!enabled)
            {
                var why = option.DisabledReason ?? string.Empty;
                cell = statesDisabledInk ? cell.DisabledInItsInk(why) : cell.Disabled(why);
            }
            else
            {
                cell = cell.WithCursor(CursorKind.Pointer);
                if (option.Shortcut is { } chord && !isSelected && !many)
                {
                    cell = cell.WithShortcut(chord);
                }

                var tip = option.Tooltip is { Length: > 0 } t ? t : null;
                if (!withWord && option.Label is { Length: > 0 } name)
                {
                    tip = tip is null ? name : name + ": " + tip;
                }

                if (tip is not null)
                {
                    cell = cell.WithTooltip(tip);
                }
            }

            return cell;
        }
    }
}
