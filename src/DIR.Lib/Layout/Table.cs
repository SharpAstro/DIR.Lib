using System;

namespace DIR.Lib.Layout;

/// <summary>
/// One column of a table built with <see cref="Builder.TableHeader(ReadOnlySpan{TableColumn}, TableSort?, Action{TableSort}?, in TableStyle, float, string)"/>
/// and <see cref="Builder.TableRow(ReadOnlySpan{TableColumn}, ReadOnlySpan{Node}, in TableStyle)"/>.
/// The same span of columns is handed to both, which is the whole point: a header and its rows that each
/// state their own widths drift the first time one of them is edited, and the drift is a column whose
/// title no longer sits over its values.
/// </summary>
/// <param name="Header">The column's title.</param>
/// <param name="Width">Its width: <see cref="Sizing.Fixed"/> for a value column, <see cref="Sizing.Star"/>
/// for the one that takes the slack (a path, a name).</param>
/// <param name="Align">Where its header and its cells sit: <see cref="TextAlign.Far"/> for numbers, so the
/// digits line up.</param>
public readonly record struct TableColumn(string Header, Sizing Width, TextAlign Align = TextAlign.Near)
{
    /// <summary>Whether a press on the header sorts by this column. A column that cannot be sorted still
    /// swallows the press, so it never falls through to whatever the header sits on.</summary>
    public bool Sortable { get; init; } = true;

    /// <summary>The direction a FIRST press on this column sorts in. Descending suits a size or a date, where
    /// the reader is looking for the biggest or newest; ascending suits a name.</summary>
    public bool DescendingFirst { get; init; }

    /// <summary>Hover text for the header cell.</summary>
    public string? Tooltip { get; init; }

    /// <summary>The narrowest this column may be dragged to, design units, or null for
    /// <see cref="TableColumnWidths.DefaultMinWidth"/>. Init-only rather than a constructor parameter, so the
    /// primary constructor every compiled caller binds to is unchanged.</summary>
    public float? MinWidth { get; init; }

    /// <summary>The widest this column may be dragged to, design units, or null for no limit. A consumer that
    /// drops a column once it cannot have its width states here what the page has for it, so a drag never takes
    /// the column, and the divider with it, off the page. A drag never widens a column past it, whoever takes
    /// the difference: the star that takes the slack, or the neighbour it trades width with.</summary>
    public float? MaxWidth { get; init; }

    /// <summary>Whether a divider may resize this column. False for one whose width is not the reader's to
    /// choose (a column of buttons): a divider that stands on its edge is then no grip.</summary>
    public bool Resizable { get; init; } = true;

    /// <summary>Drop this column below a width, design units (0, the default, never drops): the declarative
    /// form of <see cref="Node.CollapseBelow"/> for a column. When its resolved width is under this, the title,
    /// the row cells, the gap beside it and the divider in that gap all leave together, in the header and in
    /// every <see cref="Builder.TableRow(ReadOnlySpan{TableColumn}, ReadOnlySpan{Node}, in TableStyle)"/>, so the
    /// remaining dividers stay over the remaining gaps in any measure context. Init-only, so the primary
    /// constructor is unchanged.</summary>
    public float DropBelow { get; init; }

    /// <summary>Whether the divider between this column and the next is a grip. False leaves the gap as plain
    /// space (no <see cref="HitResult.ButtonHit"/>, no resize cursor) while both columns still follow the
    /// widths; <see cref="Resizable"/> false is the stronger statement that the column's width is not the
    /// reader's to choose.</summary>
    public bool GripAfter { get; init; } = true;
}

/// <summary>
/// The widths of a table's columns once a reader has dragged them (a <see cref="Sizing.Fixed"/> column's width,
/// a capped <see cref="Sizing.Star"/> column's cap): consumer-owned
/// state, like <see cref="TableSort"/>, handed to BOTH <see cref="Builder.TableHeader(ReadOnlySpan{TableColumn}, TableSort?, Action{TableSort}?, in TableStyle, TableColumnWidths, DesignScale, float, string)"/>
/// and <see cref="Builder.TableRow(ReadOnlySpan{TableColumn}, ReadOnlySpan{Node}, in TableStyle, TableColumnWidths)"/>
/// so a title and its values read the same number and cannot drift.
/// </summary>
/// <remarks>
/// A column nobody has dragged keeps the <see cref="Sizing"/> its <see cref="TableColumn"/> declares, so an
/// untouched object lays a table out exactly as one built without it. A <see cref="Sizing.Star"/> column with
/// no cap is never overridden: it stays the one that takes the slack. A star with a cap (its
/// <see cref="Sizing.Max"/>) is as wide as its cap while the table has the room, so a drag moves the cap.
/// <para>
/// <b>A divider follows the pointer.</b> Two neighbours that each have a width of their own (fixed, or a capped
/// star) trade it across the divider between them: one grows by what the other gives up, so the divider moves
/// with the pointer wherever the table's slack is and whether or not there is any. Beside the star that takes
/// the slack only the other side is resized, and the star takes the difference. A divider with nothing to
/// resize on one side, and no slack star on it either, offers no grip (<see cref="CanDrag"/>).
/// </para>
/// </remarks>
public sealed class TableColumnWidths
{
    private float?[] _overrides = [];

    /// <summary>The narrowest a column may be when it states no <see cref="TableColumn.MinWidth"/>, design units.</summary>
    public float DefaultMinWidth { get; init; } = 24f;

    /// <summary>The divider (the index of the column on its left) whose grip drag is live, else null. Set when the grip's press
    /// starts a drag and cleared on its release; the header draws that divider's rule in <see cref="TableStyle.DividerHover"/>
    /// while it is set, so the rule stays lit when the pointer leaves the gap because a column reached its limit.</summary>
    public int? DraggingDivider { get; internal set; }

    /// <summary>Invoked whenever a drag changed a width, so a host can ask for a frame.</summary>
    public Action? Changed { get; set; }

    /// <summary>
    /// How wide column <c>i</c> must be to show its widest cell, design units, or null when the consumer cannot
    /// say. The consumer knows its rows and the header does not, so a double-click on a divider asks here and
    /// sizes the FIXED column on the divider's left to the answer (never below its minimum). Left null, a
    /// double-click does nothing and a second press drags like the first.
    /// </summary>
    /// <remarks>
    /// <b>It must be cheap</b>: it is called once per double-click, on the input thread, and a consumer
    /// typically answers from a widest value it already cached while building its rows rather than measuring
    /// every row again. A star column is never fitted (it would turn fixed and stop taking the slack), so a
    /// double-click on the divider right of a star column does nothing; the fixed column on its right is not
    /// fitted in its place, because that divider is the star's, not the neighbour's.
    /// </remarks>
    public Func<int, float?>? FitWidth { get; set; }

    /// <summary>
    /// Sizes the fixed column <paramref name="divider"/> to <see cref="FitWidth"/>'s answer, held at or above
    /// its minimum. Only that column moves: its neighbour keeps its width and the star column takes the
    /// difference. Returns whether a width changed; false without a callback, with an unknown answer, or when
    /// the column is a star or has collapsed (the last arrange did not draw it, see <see cref="CanDrag"/>).
    /// </summary>
    public bool Fit(ReadOnlySpan<TableColumn> columns, int divider)
    {
        if (FitWidth is not { } fit || (uint)divider >= (uint)columns.Length || divider + 1 >= columns.Length
            || IsCollapsed(divider) || !columns[divider].Width.IsFixed || fit(divider) is not { } wanted || float.IsNaN(wanted))
        {
            return false;
        }

        var changed = Set(divider, Math.Max(MinWidthOf(columns[divider]), wanted));
        if (changed)
        {
            Changed?.Invoke();
        }

        return changed;
    }

    /// <summary>The smallest <paramref name="spec"/> may be, design units.</summary>
    public float MinWidthOf(in TableColumn spec) => Math.Max(0f, spec.MinWidth ?? DefaultMinWidth);

    /// <summary>
    /// How column <paramref name="index"/> is sized: its declared <see cref="TableColumn.Width"/>, unless it has
    /// been dragged. A dragged fixed column has the dragged width, held at or above its minimum; a dragged
    /// capped star keeps its weight and has the dragged width as its cap.
    /// </summary>
    public Sizing SizingOf(int index, in TableColumn spec)
    {
        if ((uint)index >= (uint)_overrides.Length || _overrides[index] is not { } w)
        {
            return spec.Width;
        }

        if (spec.Width.IsFixed)
        {
            return Sizing.Fixed(Math.Max(w, Math.Min(MinWidthOf(spec), spec.Width.Value)));
        }

        if (IsCapped(spec.Width))
        {
            // Not forced up to the minimum: a star drawn below it (a table narrower than the caps) can be dragged
            // no narrower, but a drag must never WIDEN it either.
            // (A cap of 0 would mean "no cap", so it stays above it.)
            var cap = Math.Max(w, 1f);
            // A star a drag WIDENED is pinned at its width: left to take a share it would stay at the share of a
            // narrow table, and the divider would lag the pointer.
            var floor = index < _pinned.Length && _pinned[index] ? cap : Math.Min(spec.Width.Min, cap);
            return Sizing.Star(spec.Width.Value, floor, cap);
        }

        return spec.Width;
    }

    // A star with a cap: as wide as the cap while the table has the room, so the cap is what a drag moves.
    private static bool IsCapped(Sizing sizing) => sizing.IsStar && sizing.Max > 0f;

    private bool[] _pinned = [];
    private float[] _drawn = [];

    /// <summary>Records how wide column <paramref name="index"/> was last drawn, design units. The header's
    /// grip row reports it on every arrange, so a drag of a capped star starts from what is drawn.</summary>
    internal void NoteDrawn(int index, float width)
    {
        if (index >= _drawn.Length)
        {
            Array.Resize(ref _drawn, index + 1);
        }

        _drawn[index] = width;
        if (index < _collapsed.Length)
        {
            _collapsed[index] = false;
        }
    }

    private bool[] _collapsed = [];

    /// <summary>The grip row's own arrange, which runs before its cells': marks all <paramref name="count"/>
    /// columns collapsed, and each cell the arrange then reaches (<see cref="NoteDrawn"/>) drawn again.</summary>
    internal void BeginArrange(int count)
    {
        if (_collapsed.Length != count)
        {
            _collapsed = new bool[count];
        }

        Array.Fill(_collapsed, true);
    }

    private bool IsCollapsed(int index) => index < _collapsed.Length && _collapsed[index];

    // The width a drag starts from: a fixed column's width, a capped star's drawn width (its cap while the table has
    // the room for it, less when the table is narrower than the caps), null for the star that takes the slack.
    private float? DraggedFrom(int index, in TableColumn spec, Sizing sizing)
    {
        if (!spec.Resizable)
        {
            return null;
        }

        if (sizing.IsFixed)
        {
            return sizing.Value;
        }

        if (!IsCapped(sizing))
        {
            return null;
        }

        return index < _drawn.Length && _drawn[index] > 0f ? Math.Min(sizing.Max, _drawn[index]) : sizing.Max;
    }

    /// <summary>
    /// Whether a drag of the divider after column <paramref name="divider"/> resizes anything: false between two
    /// stars that take the slack, and where one side cannot be resized (<see cref="TableColumn.Resizable"/>) and is
    /// no slack star either. The header gives such a divider no grip and no resize cursor. It is also false beside a
    /// collapsed column: one the last arrange did not draw (a Stack dropped its grip cell, as a CollapseBelow does), so
    /// a drag cannot bring a hidden column back. Before any arrange no column counts as collapsed.
    /// </summary>
    public bool CanDrag(ReadOnlySpan<TableColumn> columns, int divider)
    {
        var (left, right) = Sides(columns, divider);
        return left is not null || right is not null;
    }

    // The width each side of the divider is dragged from; null for a side the drag leaves alone.
    private (float? Left, float? Right) Sides(ReadOnlySpan<TableColumn> columns, int divider)
    {
        if (divider < 0 || divider + 1 >= columns.Length || IsCollapsed(divider) || IsCollapsed(divider + 1))
        {
            return (null, null);
        }

        var leftSizing = SizingOf(divider, columns[divider]);
        var rightSizing = SizingOf(divider + 1, columns[divider + 1]);
        var left = DraggedFrom(divider, columns[divider], leftSizing);
        var right = DraggedFrom(divider + 1, columns[divider + 1], rightSizing);
        if (left is not null && right is not null)
        {
            return (left, right);
        }

        // One side only: it is resized where the other is the star that takes the difference. Beside a column that
        // is neither (one that is not resizable) the divider would stand still or push it, so it moves nothing.
        return (IsSlack(rightSizing) ? left : null, IsSlack(leftSizing) ? right : null);
    }

    // A star with no cap: it takes what the others leave.
    private static bool IsSlack(Sizing sizing) => sizing.IsStar && sizing.Max <= 0f;

    /// <summary>
    /// The pure resize rule. Dragging the divider between a left and a right column by
    /// <paramref name="delta"/> design units (positive = right) grows the left and shrinks the right when both
    /// have a width of their own; beside the star that takes the slack only the other side moves (the star takes
    /// the difference); two such stars move nothing. Neither fixed column goes below its minimum, however far the delta runs.
    /// </summary>
    /// <param name="leftStart">The left column's width, or null when it is not fixed.</param>
    /// <param name="rightStart">The right column's width, or null when it is not fixed.</param>
    /// <returns>The new width of each fixed side; null for a side that is not fixed.</returns>
    public static (float? Left, float? Right) Resolve(float? leftStart, float? rightStart, float leftMin,
        float rightMin, float delta)
    {
        // A column already under its minimum (a declared width below it) can still not shrink further, but
        // it is not forced up either: the room to shrink is never negative.
        var shrinkLeft = leftStart is { } l ? Math.Max(0f, l - leftMin) : 0f;
        var shrinkRight = rightStart is { } r ? Math.Max(0f, r - rightMin) : 0f;
        switch (leftStart, rightStart)
        {
            case ({ } l2, { } r2):
                var d = Math.Clamp(delta, -shrinkLeft, shrinkRight);
                return (l2 + d, r2 - d);
            case ({ } l3, null):
                return (l3 + Math.Max(delta, -shrinkLeft), null);
            case (null, { } r3):
                return (null, r3 - Math.Min(delta, shrinkRight));
            default:
                return (null, null);
        }
    }

    /// <summary>
    /// Begins a drag of the divider after column <paramref name="divider"/>: remembers the widths NOW, so every
    /// move is measured from the press and a pointer that wanders back lands where it started instead of
    /// accumulating. Null when <paramref name="divider"/> has no column on one side. Which sides it resizes is
    /// the class remarks' rule.
    /// </summary>
    public ResizeGesture? Begin(ReadOnlySpan<TableColumn> columns, int divider)
    {
        if (divider < 0 || divider + 1 >= columns.Length || IsCollapsed(divider) || IsCollapsed(divider + 1))
        {
            return null;
        }

        var left = columns[divider];
        var right = columns[divider + 1];
        var (leftStart, rightStart) = Sides(columns, divider);
        return new ResizeGesture(this, divider, leftStart, rightStart, MinWidthOf(left), MinWidthOf(right),
            left.MaxWidth, right.MaxWidth);
    }

    /// <summary>A divider drag in progress; <see cref="Apply"/> may be called on every move.</summary>
    public sealed class ResizeGesture
    {
        private readonly TableColumnWidths _owner;
        private readonly int _divider;
        private readonly float? _leftStart, _rightStart;
        private readonly float _leftMin, _rightMin;
        private readonly float? _leftMax, _rightMax;

        internal ResizeGesture(TableColumnWidths owner, int divider, float? leftStart, float? rightStart,
            float leftMin, float rightMin, float? leftMax, float? rightMax)
        {
            _owner = owner;
            _divider = divider;
            _leftStart = leftStart;
            _rightStart = rightStart;
            _leftMin = leftMin;
            _rightMin = rightMin;
            _leftMax = leftMax;
            _rightMax = rightMax;
            _leftPrior = owner.Prior(divider);
            _rightPrior = owner.Prior(divider + 1);
        }

        private readonly (float? Width, bool Pinned) _leftPrior, _rightPrior;

        private bool Put(int index, float? width, float? start, (float? Width, bool Pinned) prior)
        {
            if (width is not { } w)
            {
                return false;
            }

            return w == start ? _owner.Reinstate(index, prior) : _owner.Set(index, w, w > start || prior.Pinned);
        }

        /// <summary>Sets the two widths to what <paramref name="delta"/> design units from the press makes of them.</summary>
        public void Apply(float delta)
        {
            // A drag never widens a column past its MaxWidth, whoever takes the difference (the slack star, or the
            // neighbour it trades with). A side already at or past its MaxWidth is not widened.
            if (_leftStart is { } l && _leftMax is { } leftMax)
            {
                delta = Math.Min(delta, Math.Max(0f, leftMax - l));
            }

            if (_rightStart is { } r && _rightMax is { } rightMax)
            {
                delta = Math.Max(delta, -Math.Max(0f, rightMax - r));
            }

            var (left, right) = Resolve(_leftStart, _rightStart, _leftMin, _rightMin, delta);
            // A side whose width did not change is left as it is: writing its drawn width would cap a star at
            // what a narrow table happened to give it.
            // Back at the start, it is as it was before the press.
            var changed = Put(_divider, left, _leftStart, _leftPrior);
            changed |= Put(_divider + 1, right, _rightStart, _rightPrior);
            if (changed)
            {
                _owner.Changed?.Invoke();
            }
        }
    }

    private (float? Width, bool Pinned) Prior(int index)
        => (index < _overrides.Length ? _overrides[index] : null, index < _pinned.Length && _pinned[index]);

    private bool Reinstate(int index, (float? Width, bool Pinned) prior)
    {
        if (index >= _overrides.Length)
        {
            if (prior.Width is null)
            {
                return false;
            }

            Array.Resize(ref _overrides, index + 1);
        }

        if (index >= _pinned.Length)
        {
            Array.Resize(ref _pinned, index + 1);
        }

        var changed = _overrides[index] != prior.Width || _pinned[index] != prior.Pinned;
        _overrides[index] = prior.Width;
        _pinned[index] = prior.Pinned;
        return changed;
    }

    // widened: the drag made the column wider than it started, which pins a capped star there (SizingOf).
    private bool Set(int index, float? width, bool widened = false)
    {
        if (width is not { } w)
        {
            return false;
        }

        if (index >= _overrides.Length)
        {
            Array.Resize(ref _overrides, index + 1);
        }

        if (index >= _pinned.Length)
        {
            Array.Resize(ref _pinned, index + 1);
        }

        var changed = _overrides[index] != w || _pinned[index] != widened;
        _overrides[index] = w;
        _pinned[index] = widened;
        return changed;
    }

    /// <summary>
    /// What a table's column widths come to, as plain data a consumer can persist: one entry per column, null
    /// where the column was never dragged (it keeps its declared sizing, so a changed declaration still
    /// applies).
    /// </summary>
    /// <param name="Widths">Design units, by column index.</param>
    public sealed record Saved(float?[] Widths)
    {
        /// <summary>
        /// Which columns a drag widened past their start, by column index (null in a record saved before this
        /// existed). A capped star pinned that way keeps its width in a table narrower than its caps, so a
        /// restore needs it. Init-only, so the record's constructor and <c>Deconstruct</c> keep their arity.
        /// </summary>
        public bool[]? Pinned { get; init; }
    }

    /// <summary>The widths as a <see cref="Saved"/> record; <see cref="Restore"/> is its inverse.</summary>
    public Saved Save() => new((float?[])_overrides.Clone()) { Pinned = (bool[])_pinned.Clone() };

    /// <summary>
    /// Replaces the widths with <paramref name="saved"/>. Tolerant of a table whose columns changed since: entries
    /// past the current column count are never read, and a column the record has no entry for keeps its declared
    /// width, so a restore never throws or shifts a column that was not in it.
    /// </summary>
    public void Restore(Saved saved)
    {
        ArgumentNullException.ThrowIfNull(saved);
        _overrides = (float?[])saved.Widths.Clone();
        _pinned = saved.Pinned is { } pinned ? (bool[])pinned.Clone() : [];
        Changed?.Invoke();
    }

    /// <summary>A new object holding <paramref name="saved"/>'s widths.</summary>
    public static TableColumnWidths From(Saved saved)
    {
        var widths = new TableColumnWidths();
        widths.Restore(saved);
        return widths;
    }
}

/// <summary>Which column a table is sorted by, and which way. Consumer-owned state, like a split's extent:
/// <see cref="Builder.TableHeader(ReadOnlySpan{TableColumn}, TableSort?, Action{TableSort}?, in TableStyle, float, string)"/>
/// shows it and reports the next one, and the consumer sorts its rows.</summary>
public readonly record struct TableSort(int Column, bool Descending)
{
    /// <summary>
    /// The sort a press on <paramref name="column"/> asks for: the same column flips direction, another column
    /// starts in its own <see cref="TableColumn.DescendingFirst"/> direction.
    /// </summary>
    public static TableSort Next(TableSort? current, int column, in TableColumn spec)
        => current is { } c && c.Column == column
            ? c with { Descending = !c.Descending }
            : new TableSort(column, spec.DescendingFirst);
}

/// <summary>How a table header looks. Stated once per table, like <see cref="ButtonGroupStyle"/>.</summary>
/// <param name="HeaderFill">The header row's background.</param>
/// <param name="HeaderText">Header titles.</param>
/// <param name="HoverFill">A sortable header cell under the pointer.</param>
/// <param name="SortIndicator">The caret beside the sorted column's title.</param>
public readonly record struct TableStyle(
    RGBAColor32 HeaderFill,
    RGBAColor32 HeaderText,
    RGBAColor32 HoverFill,
    RGBAColor32 SortIndicator)
{
    /// <summary>Space between columns, design units. Header and rows use the same gap, so they line up.</summary>
    public float Gap { get; init; } = 8f;

    /// <summary>Horizontal padding at both ends of the row, design units.</summary>
    public float PadX { get; init; } = 6f;

    /// <summary>The rule drawn in the gap of a column grip that can drag (#215), one surface pixel wide and centred in
    /// the gap over the header's height. Null derives a faint one from <see cref="HeaderText"/>.</summary>
    public RGBAColor32? DividerLine { get; init; }

    /// <summary>The rule while the pointer is over its grip. Null derives a brighter one from <see cref="HeaderText"/>.</summary>
    public RGBAColor32? DividerHover { get; init; }

    // 0xA0 of HeaderText keeps the idle rule above 3:1 against the header fill on the dark and light palettes (a control
    // edge, WCAG AA); a host passing DividerLine owns the contrast of its own colour.
    internal RGBAColor32 DividerLineOrDerived => DividerLine ?? HeaderText.WithAlpha(0xA0);

    internal RGBAColor32 DividerHoverOrDerived => DividerHover ?? HeaderText.WithAlpha(0xE0);
}
