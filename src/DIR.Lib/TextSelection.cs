using System.Text;

namespace DIR.Lib;

/// <summary>
/// Drags the mouse over the text a page marked selectable (see <see cref="SelectableTextRegion"/>) and keeps what it covered: the one selection
/// component for a raster host, where <see cref="PixelWidgetBase{TSurface}"/> only RECORDS <see cref="SelectableTextRegion"/>s (the web
/// host overlays real spans, a terminal its own drag-select) and the glyphs are the host's own. A view lays a Fill leaf over its
/// page, calls <see cref="Frame(ReadOnlySpan{SelectableTextRegion}, RectF32)"/> and <see cref="Paint"/> from that leaf, and gives <see cref="HandleInput(InputEvent, Func{float, float, bool})"/> its pointer events
/// ahead of the router; the copy is the view's own (<see cref="Text"/> to its <c>CopyText</c>), so any host can use
/// the same component beside its own menus.
/// <para>
/// A selection is a range of positions (a region of the frame in paint order, and a character in it), so it follows its text when
/// the page scrolls. A frame whose regions no longer hold the text it was made on (the page changed under it) clears it.
/// </para>
/// </summary>
public sealed class TextSelection<TSurface>(Renderer<TSurface> renderer)
{
    /// <summary>A place in the text: the region (in the frame's paint order) and the character before which it sits.</summary>
    private readonly record struct Spot(int Region, int Char) : IComparable<Spot>
    {
        public int CompareTo(Spot other) => Region != other.Region ? Region.CompareTo(other.Region) : Char.CompareTo(other.Char);
    }

    private readonly List<SelectableTextRegion> _frame = [];
    private RectF32 _viewport;
    // The part of the page the selection was laid over (WithSelection's node), or empty for no limit: a press outside it starts nothing.
    private RectF32 _area;
    private Spot? _anchor;
    private string _anchorText = "";
    private Spot? _caret;
    private string _caretText = "";
    private bool _dragging;

    // A press on a clickable row's text, armed but not taken: it becomes the anchor of a drag once the pointer moves DragThreshold.
    private bool _pending;
    private (float X, float Y) _pendingAt;

    // How far, in pixels, the pointer moves with the button held before a drag begun on a row's text takes over from the row's click.
    private const float DragThreshold = 4f;

    /// <summary>The pointer's last place over the page, for the "Copied" notice to appear by.</summary>
    public (float X, float Y) Pointer { get; private set; }

    /// <summary>Whether a drag is in progress: the press that started it has not been let go.</summary>
    public bool Dragging => _dragging;

    /// <summary>Whether any text is selected (a press with no drag selects nothing).</summary>
    public bool HasSelection => _anchor is { } a && _caret is { } c && a != c && Range() is not null;

    /// <summary>
    /// Whether a press on a clickable row's text is armed (see the three-argument <see cref="HandleInput(InputEvent, Func{float, float, bool}, Func{float, float, bool}?)"/>):
    /// neither a drag yet nor released.
    /// </summary>
    public bool Pending => _pending;

    /// <summary>
    /// Lets go of the selection. An armed press (<see cref="Pending"/>) is KEPT: the row's own click may clear the selection on the
    /// same press that armed it, and the armed drag must survive that. An armed press ends only at the next left press, at its
    /// release, at a move of 4 px (which starts the drag) or at <see cref="Cancel"/>; a <see cref="Frame(ReadOnlySpan{SelectableTextRegion}, RectF32)"/> that drops the
    /// selection keeps it too.
    /// </summary>
    public void Clear()
    {
        _anchor = _caret = null;
        _dragging = false;
    }

    /// <summary>
    /// Lets go of the selection AND of an armed press (the page was left, or the panel closed). <see cref="Clear"/> keeps the armed
    /// press.
    /// </summary>
    public void Cancel()
    {
        Clear();
        _pending = false;
    }

    /// <summary>
    /// Takes the frame being painted: its regions, in paint order, and the rect a scrolled part of the page shows through (empty
    /// when nothing scrolls). Call it from the page's Fill leaf, which is painted after the text and before any menu laid over
    /// it. A frame that no longer holds the selected text drops the selection, unless the same text sits nearby.
    /// </summary>
    public void Frame(ReadOnlySpan<SelectableTextRegion> regions, RectF32 viewport) => Frame(regions, viewport, default);

    /// <summary>
    /// As <see cref="Frame(ReadOnlySpan{SelectableTextRegion}, RectF32)"/>, plus <paramref name="area"/>: the rect of the part of the page
    /// the selection was laid over (<see cref="PixelWidgetBase{TSurface}"/>'s WithSelection node, as its Fill leaf was arranged). A press
    /// outside it starts nothing, however near a line it lies: beside the page is another widget (a rail, a side panel) whose press it
    /// is. Empty sets no limit, as the two-argument overload does.
    /// </summary>
    internal void Frame(ReadOnlySpan<SelectableTextRegion> regions, RectF32 viewport, RectF32 area)
    {
        _frame.Clear();
        _frame.AddRange(regions);
        _viewport = viewport;
        _area = area;
        _byTop = _byBottom = null;
        if (_anchor is { } a && _caret is { } c)
        {
            var anchor = Relocate(a, _anchorText);
            var caret = Relocate(c, _caretText);
            if (anchor is null || caret is null)
            {
                Clear();
            }
            else
            {
                _anchor = anchor;
                _caret = caret;
            }
        }
    }

    // The spot where the same text now is, searching outward from where it was: a page that gains a line above keeps its selection.
    private Spot? Relocate(Spot spot, string text)
    {
        bool Holds(int i) => i >= 0 && i < _frame.Count && _frame[i].Text == text;
        if (Holds(spot.Region))
        {
            return spot;
        }
        for (var distance = 1; distance < _frame.Count; distance++)
        {
            if (Holds(spot.Region - distance))
            {
                return spot with { Region = spot.Region - distance };
            }
            if (Holds(spot.Region + distance))
            {
                return spot with { Region = spot.Region + distance };
            }
        }
        return null;
    }

    // A region's rect as it shows: a region that straddles the scrolled part's edge is cut to it, one wholly outside or inside is not.
    private RectF32 Shown(int i)
    {
        var r = _frame[i];
        var rect = new RectF32(r.X, r.Y, r.Width, r.Height);
        if (_viewport is not { Width: > 0, Height: > 0 } v)
        {
            return rect;
        }
        var left = MathF.Max(rect.X, v.X);
        var top = MathF.Max(rect.Y, v.Y);
        var right = MathF.Min(rect.X + rect.Width, v.X + v.Width);
        var bottom = MathF.Min(rect.Y + rect.Height, v.Y + v.Height);
        var inside = rect.X >= v.X && rect.Y >= v.Y && rect.X + rect.Width <= v.X + v.Width && rect.Y + rect.Height <= v.Y + v.Height;
        // Wholly outside (the page's own head and foot, which never scroll) or wholly inside shows as it is; only a straddler is cut.
        return inside || right <= left || bottom <= top ? rect : new RectF32(left, top, right - left, bottom - top);
    }

    // With the faces the region was drawn in, or a fallback's characters would measure as the primary's missing glyph.
    private float Measure(string text, int length, SelectableTextRegion r) =>
        length <= 0 ? 0f : TextFit.Measure(renderer, text.AsSpan(0, length), r.FontPath, r.FontFallback, r.EmojiFontPath, r.FontSize);

    // The x the region's text starts at: its rect's left edge, or where its alignment puts it when the text is narrower.
    private float Origin(SelectableTextRegion r) => r.HorizontalAlign switch
    {
        TextAlign.Center => r.X + MathF.Max(0f, r.Width - Measure(r.Text, r.Text.Length, r)) / 2f,
        TextAlign.Far => r.X + MathF.Max(0f, r.Width - Measure(r.Text, r.Text.Length, r)),
        _ => r.X,
    };

    // The character boundary nearest x, by the widths the renderer draws the text at; never between the halves of a surrogate pair.
    private int CharAt(SelectableTextRegion r, float x)
    {
        var local = x - Origin(r);
        if (local <= 0f)
        {
            return 0;
        }
        var length = r.Text.Length;
        if (local >= Measure(r.Text, length, r))
        {
            return length;
        }
        int lo = 0, hi = length;
        while (hi - lo > 1)
        {
            var mid = (lo + hi) / 2;
            if (Measure(r.Text, mid, r) <= local)
            {
                lo = mid;
            }
            else
            {
                hi = mid;
            }
        }
        var before = Measure(r.Text, lo, r);
        var after = Measure(r.Text, hi, r);
        var at = local - before < after - local ? lo : hi;
        return at > 0 && at < length && char.IsLowSurrogate(r.Text[at]) ? at + 1 : at;
    }

    // The topmost region whose shown rect holds the point, or -1.
    private int RegionAt(float x, float y)
    {
        for (var i = _frame.Count - 1; i >= 0; i--)
        {
            var rect = Shown(i);
            if (x >= rect.X && x < rect.X + rect.Width && y >= rect.Y && y < rect.Y + rect.Height)
            {
                return i;
            }
        }
        return -1;
    }

    /// <summary>
    /// Whether a left press at the point would start a selection, which is what <see cref="HandleInput(InputEvent, Func{float, float, bool})"/> decides with the same
    /// rule: on the text; beside it on its line (five letters of its size, at least 24 px, to the left or right); or in the leading
    /// just above or below a line (up to half the gap to the nearest text on that side that shares its columns, 4 px with none
    /// there), the same reach left and right. Never across another region on the press's row, and never outside the part of the page
    /// the selection was laid over (WithSelection's node), so the reach stops at the widget's edge. The router shows the I-beam there
    /// (when nothing that acts on a press is under the point), so the reach of a press is seen before it is tried.
    /// </summary>
    public bool StartsAt(float x, float y) => PressAt(x, y) is not null;

    // How far a press above or below a line, with no text on that side sharing its columns, still starts a selection at it.
    private const float LoneLeading = 4f;

    // How far beside a region a press still starts a selection in it: five letters at its size, never under 24 pixels. A letter and a
    // half (18 px at 12 pt) was too narrow to hit on purpose (the owner, 2026-11-10); the nearest region on the row still wins, and a
    // press on a button or link is still the router's.
    private static float BesideSlop(SelectableTextRegion r) => MathF.Max(24f, r.FontSize * 5f);

    // The shown rects of the non-empty regions, sorted two ways, built on first use after a frame: by top and by bottom, so the
    // nearest text above or below a region is found without a scan of the whole frame (CursorAt asks on every pointer move).
    private int[]? _byTop;
    private float[] _tops = [];
    private int[]? _byBottom;
    private float[] _bottoms = [];

    private (int[] ByTop, int[] ByBottom) EnsureIndex()
    {
        if (_byTop is { } builtTop && _byBottom is { } builtBottom)
        {
            return (builtTop, builtBottom);
        }
        var live = new List<int>(_frame.Count);
        var tops = new List<float>(_frame.Count);
        var bottoms = new List<float>(_frame.Count);
        for (var i = 0; i < _frame.Count; i++)
        {
            var rect = Shown(i);
            if (rect.Width > 0f && rect.Height > 0f)
            {
                live.Add(i);
                tops.Add(rect.Y);
                bottoms.Add(rect.Y + rect.Height);
            }
        }
        _tops = [.. tops];
        _bottoms = [.. bottoms];
        var byTop = live.ToArray();
        var byBottom = live.ToArray();
        Array.Sort(_tops, byTop);
        Array.Sort(_bottoms, byBottom);
        _byTop = byTop;
        _byBottom = byBottom;
        return (byTop, byBottom);
    }

    private static bool SharesColumns(RectF32 a, RectF32 b) => b.X < a.X + a.Width && b.X + b.Width > a.X;

    // The gap between region i and the nearest text above (or below) it that shares its columns, or null with none there.
    private float? GapAround(int i, bool above)
    {
        var (byTop, byBottom) = EnsureIndex();
        var rect = Shown(i);
        const float Tolerance = 0.01f;
        if (above)
        {
            // The sorted bottoms at or above this region's top, nearest first.
            for (var k = Bound(_bottoms, rect.Y + Tolerance, inclusive: true) - 1; k >= 0; k--)
            {
                var j = byBottom[k];
                if (j != i && SharesColumns(rect, Shown(j)))
                {
                    return MathF.Max(0f, rect.Y - _bottoms[k]);
                }
            }
            return null;
        }
        var bottom = rect.Y + rect.Height;
        for (var k = Bound(_tops, bottom - Tolerance, inclusive: false); k < _tops.Length; k++)
        {
            var j = byTop[k];
            if (j != i && SharesColumns(rect, Shown(j)))
            {
                return MathF.Max(0f, _tops[k] - bottom);
            }
        }
        return null;
    }

    // The first position in the sorted keys that is at least value (greater than it, when inclusive).
    private static int Bound(float[] keys, float value, bool inclusive)
    {
        int lo = 0, hi = keys.Length;
        while (lo < hi)
        {
            var mid = (lo + hi) / 2;
            if (inclusive ? keys[mid] <= value : keys[mid] < value)
            {
                lo = mid + 1;
            }
            else
            {
                hi = mid;
            }
        }
        return lo;
    }

    // Whether another region lies on the press's row between the press and region i: the stretch from the press to i's near edge.
    private bool Blocked(int i, float x, float y)
    {
        var rect = Shown(i);
        var left = x < rect.X;
        for (var j = 0; j < _frame.Count; j++)
        {
            var o = Shown(j);
            if (j == i || o.Width <= 0f || o.Height <= 0f || y < o.Y || y >= o.Y + o.Height)
            {
                continue;
            }
            if (left ? o.X < rect.X && o.X + o.Width > x : o.X < x && o.X + o.Width > rect.X + rect.Width)
            {
                return true;
            }
        }
        return false;
    }

    // Where a press at the point starts a selection, or null on no text: in a region, its character; level with a line, the nearest
    // one within BesideSlop to its left or right; above or below a line, the nearest one the press lies in the leading of (half the
    // gap to the nearest text on that side that shares its columns, LoneLeading with none) within the same reach, never across
    // another region on the press's row, nor outside the area the selection was laid over. Of the lines that answer, the one nearest
    // the press wins (a run straight above and a run level beside it can both answer). One rule for HandleInput and StartsAt, so the
    // I-beam and the press agree.
    private Spot? PressAt(float x, float y)
    {
        // Five letters beside a line reach past the page's edge from its first column, into a rail or a panel beside it that has no
        // region of its own there to say so (pilot's nav rail, 2026-12-18): the press is that widget's, never this selection's.
        if (_area is { Width: > 0, Height: > 0 } area && !(x >= area.X && x < area.X + area.Width && y >= area.Y && y < area.Y + area.Height))
        {
            return null;
        }
        if (RegionAt(x, y) is var hit and >= 0)
        {
            return new Spot(hit, CharAt(_frame[hit], x));
        }
        var answers = new List<(float Distance, int Region, bool Straight)>();
        var nearestStraight = float.MaxValue;
        for (var i = 0; i < _frame.Count; i++)
        {
            var rect = Shown(i);
            if (rect.Width <= 0f || rect.Height <= 0f)
            {
                continue;
            }
            var dx = x < rect.X ? rect.X - x : x >= rect.X + rect.Width ? x - rect.X - rect.Width : 0f;
            if (dx > BesideSlop(_frame[i]))
            {
                continue;
            }
            var above = y < rect.Y;
            var dy = above ? rect.Y - y : y >= rect.Y + rect.Height ? y - rect.Y - rect.Height : 0f;
            var straight = dx == 0f;
            // A run straight above or below that already answers closer rules out the farther ones before they cost a lookup.
            if (dy > 0f && (dy > nearestStraight || dy > (GapAround(i, above) is { } gap ? gap / 2f : LoneLeading)))
            {
                continue;
            }
            if (straight)
            {
                nearestStraight = MathF.Min(nearestStraight, dy);
            }
            answers.Add((dx * dx + dy * dy, i, straight));
        }
        // Nearest first; the later region wins a tie, since it is the one painted over.
        answers.Sort(static (a, b) => a.Distance != b.Distance ? a.Distance.CompareTo(b.Distance) : b.Region.CompareTo(a.Region));
        foreach (var (_, region, straight) in answers)
        {
            if (straight || !Blocked(region, x, y))
            {
                return new Spot(region, CharAt(_frame[region], x));
            }
        }
        return null;
    }

    // Where a drag at the point has got to: in a region, its character; between lines or words, the nearest one's nearest end;
    // above or below all the text, the first or last character.
    private Spot? Nearest(float x, float y)
    {
        var best = -1;
        float bestDy = float.MaxValue, bestDx = float.MaxValue, top = float.MaxValue, bottom = float.MinValue;
        int first = -1, last = -1;
        for (var i = 0; i < _frame.Count; i++)
        {
            var rect = Shown(i);
            if (rect.Width <= 0f || rect.Height <= 0f)
            {
                continue;
            }
            first = first < 0 ? i : first;
            last = i;
            top = MathF.Min(top, rect.Y);
            bottom = MathF.Max(bottom, rect.Y + rect.Height);
            var dy = y < rect.Y ? rect.Y - y : y > rect.Y + rect.Height ? y - rect.Y - rect.Height : 0f;
            var dx = x < rect.X ? rect.X - x : x > rect.X + rect.Width ? x - rect.X - rect.Width : 0f;
            // The later region wins a tie: it is the one painted over.
            if (dy < bestDy || (dy == bestDy && dx <= bestDx))
            {
                (best, bestDy, bestDx) = (i, dy, dx);
            }
        }
        if (best < 0)
        {
            return null;
        }
        if (y < top)
        {
            return new Spot(first, 0);
        }
        if (y > bottom)
        {
            return new Spot(last, _frame[last].Text.Length);
        }
        return new Spot(best, CharAt(_frame[best], x));
    }

    // The range in order, or null when a spot no longer names a character of the frame.
    private (Spot From, Spot To)? Range()
    {
        if (_anchor is not { } a || _caret is not { } c)
        {
            return null;
        }
        var (from, to) = a.CompareTo(c) <= 0 ? (a, c) : (c, a);
        return from.Region >= 0 && to.Region < _frame.Count && from.Char <= _frame[from.Region].Text.Length && to.Char <= _frame[to.Region].Text.Length
            ? (from, to)
            : null;
    }

    // The characters of region i the selection covers.
    private (int From, int To) Covered(int i, (Spot From, Spot To) range) =>
        (i == range.From.Region ? range.From.Char : 0, i == range.To.Region ? range.To.Char : _frame[i].Text.Length);

    /// <summary>
    /// The selected text, or null with none: the regions in paint order, a line break where the next region starts a new row, a
    /// space where a visible gap lies between two on one row that neither ends or begins in one.
    /// </summary>
    public string? Text
    {
        get
        {
            if (!HasSelection || Range() is not { } range)
            {
                return null;
            }
            var text = new StringBuilder();
            SelectableTextRegion? previous = null;
            for (var i = range.From.Region; i <= range.To.Region; i++)
            {
                var (from, to) = Covered(i, range);
                if (to <= from)
                {
                    continue;
                }
                var r = _frame[i];
                var piece = r.Text[from..to];
                if (previous is { } p)
                {
                    var sameRow = MathF.Abs(r.Y + r.Height / 2f - (p.Y + p.Height / 2f)) <= MathF.Min(p.Height, r.Height) / 2f;
                    if (!sameRow)
                    {
                        while (text.Length > 0 && text[^1] == ' ')
                        {
                            text.Length--;
                        }
                        text.Append('\n');
                    }
                    // The gap is measured from where the previous text ends, not from its rect (a list's marker has the column's).
                    else if (Origin(r) - (Origin(p) + Measure(p.Text, p.Text.Length, p)) > r.FontSize * 0.2f && text.Length > 0 && !char.IsWhiteSpace(text[^1]) && !char.IsWhiteSpace(piece[0]))
                    {
                        text.Append(' ');
                    }
                }
                text.Append(piece);
                previous = r;
            }
            var said = text.ToString().TrimEnd();
            return said.Length == 0 ? null : said;
        }
    }

    // The rect the characters from..to of region i are highlighted over: as wide as they measure, as tall as a line of them.
    private RectF32 Bar(int i, int from, int to)
    {
        var r = _frame[i];
        var origin = Origin(r);
        var left = origin + Measure(r.Text, from, r);
        var right = origin + Measure(r.Text, to, r);
        var line = renderer.MeasureText(r.Text.AsSpan(from, to - from), r.FontPath, r.FontSize).Height;
        line = MathF.Min(line, r.Height);
        var top = r.VerticalAlign switch
        {
            TextAlign.Near => r.Y,
            TextAlign.Far => r.Y + r.Height - line,
            _ => r.Y + (r.Height - line) / 2f,
        };
        return new RectF32(left, top, right - left, line);
    }

    /// <summary>One visual line of the selection: the band it is highlighted over and the covered stretches on it, in paint order.</summary>
    private sealed class Line((int Region, int From, int To, RectF32 Bar) first, RectF32 band, bool cut)
    {
        public RectF32 Band { get; set; } = band;
        public bool Cut { get; set; } = cut;
        public List<(int Region, int From, int To, RectF32 Bar)> Parts { get; } = [first];
    }

    // Two bars are on one line when they overlap vertically by more than a float error: lines that touch at fractional offsets (a
    // page at 150 %) overlap by a hair and are still two lines.
    private const float LineOverlap = 0.5f;

    // The covered regions grouped into visual lines by overlapping vertical extents (the bars', as the glyphs sit). Each line's band
    // runs from its first covered glyph's left edge to its last one's right edge, top of its tallest bar to the bottom of its
    // tallest; neighbouring lines less than a line height apart are then stretched to meet at the middle of the leading between
    // them, so no gap shows, and a wider gap (a paragraph or message break) stays open. Paint and Contains both read this.
    private List<Line> Lines((Spot From, Spot To) range)
    {
        // Regions come in paint order, which is not reading order (a row's stamp paints last at the row's top), so a region joins
        // whichever existing line it overlaps vertically, looked for from the newest line back (a frame of thousands of runs
        // finds its line at once). A region whose shown rect is empty (a collapsed column) takes no part, as in PressAt and Nearest.
        var lines = new List<Line>();
        for (var i = range.From.Region; i <= range.To.Region; i++)
        {
            var (from, to) = Covered(i, range);
            var shown = Shown(i);
            if (to <= from || shown.Width <= 0f || shown.Height <= 0f)
            {
                continue;
            }
            var bar = Bar(i, from, to);
            var r = _frame[i];
            var cut = shown.X != r.X || shown.Y != r.Y || shown.Width != r.Width || shown.Height != r.Height;
            var at = -1;
            for (var k = lines.Count - 1; k >= 0; k--)
            {
                var b = lines[k].Band;
                if (MathF.Min(bar.Y + bar.Height, b.Y + b.Height) - MathF.Max(bar.Y, b.Y) > LineOverlap)
                {
                    at = k;
                    break;
                }
            }
            if (at < 0)
            {
                lines.Add(new Line((i, from, to, bar), bar, cut));
                continue;
            }
            var line = lines[at];
            line.Parts.Add((i, from, to, bar));
            var top = MathF.Min(line.Band.Y, bar.Y);
            var bottom = MathF.Max(line.Band.Y + line.Band.Height, bar.Y + bar.Height);
            var left = MathF.Min(line.Band.X, bar.X);
            var right = MathF.Max(line.Band.X + line.Band.Width, bar.X + bar.Width);
            line.Band = new RectF32(left, top, right - left, bottom - top);
            line.Cut |= cut;
        }
        lines.Sort(static (a, b) => a.Band.Y.CompareTo(b.Band.Y));
        // Each line meets the nearest line below it that shares its columns (another column's line sorting between them is no
        // neighbour). The seam fills only the leading between two lines of one block (a wrapped paragraph, a list's items, a
        // table's rows): the bars are a glyph line tall, so the leading left between them is a few pixels, well under one line's
        // height. A gap wider than a line is a paragraph or message break and is left open; overlapping lines stay as they are.
        var tops = new float[lines.Count];
        var bottoms = new float[lines.Count];
        for (var k = 0; k < lines.Count; k++)
        {
            tops[k] = lines[k].Band.Y;
            bottoms[k] = lines[k].Band.Y + lines[k].Band.Height;
        }
        for (var k = 0; k < lines.Count; k++)
        {
            var above = lines[k].Band;
            var aboveBottom = above.Y + above.Height;
            for (var n = k + 1; n < lines.Count; n++)
            {
                var below = lines[n].Band;
                if (!SharesColumns(above, below))
                {
                    continue;
                }
                var gap = below.Y - aboveBottom;
                if (gap > 0f && gap <= MathF.Max(above.Height, below.Height))
                {
                    var mid = aboveBottom + gap / 2f;
                    bottoms[k] = MathF.Max(bottoms[k], mid);
                    tops[n] = MathF.Min(tops[n], mid);
                }
                break;
            }
        }
        for (var k = 0; k < lines.Count; k++)
        {
            var b = lines[k].Band;
            lines[k].Band = new RectF32(b.X, tops[k], b.Width, bottoms[k] - tops[k]);
        }
        return lines;
    }

    /// <summary>
    /// Whether the point is over selected text, the gaps between the words of a selected line and the seam between two lines
    /// included (it answers for the bands <see cref="Paint"/> fills): where a right-click offers Copy. A line cut by the viewport
    /// holds only the part inside it.
    /// </summary>
    public bool Contains(float x, float y)
    {
        if (!HasSelection || Range() is not { } range)
        {
            return false;
        }
        foreach (var line in Lines(range))
        {
            var b = line.Band;
            if (x >= b.X && x < b.X + b.Width && y >= b.Y && y < b.Y + b.Height
                && (!line.Cut || _viewport is not { Width: > 0, Height: > 0 } v || (x >= v.X && x < v.X + v.Width && y >= v.Y && y < v.Y + v.Height)))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// The text of one region drawn at a place: the view's own text drawing, which knows the fallback fonts the page was painted
    /// with. Left-aligned, <paramref name="region"/>'s font, size and vertical alignment.
    /// </summary>
    public delegate void DrawGlyphs(ReadOnlySpan<char> text, SelectableTextRegion region, float x, float y, float width, float height, RGBAColor32 color);

    /// <summary>
    /// Paints the selection over the page: ONE band in <paramref name="background"/> per visual line (from its first covered glyph
    /// to its last, so no patch per word and no gap between words), then the covered glyphs drawn again on it in
    /// <paramref name="foreground"/>, so the text sits ON the highlight and is read against it (a translucent wash would be read
    /// against the panel and the glyph's own colour, which the palette does not promise). Every band is filled before any glyph is
    /// drawn, so a band never covers the glyphs of a line it overlaps (a centred cell beside a two-line one). A line holding a
    /// region cut by the viewport is clipped to it.
    /// </summary>
    public void Paint(DrawGlyphs draw, RGBAColor32 background, RGBAColor32 foreground)
    {
        if (!HasSelection || Range() is not { } range)
        {
            return;
        }
        var lines = Lines(range);
        foreach (var line in lines)
        {
            var clip = line.Cut && _viewport is { Width: > 0, Height: > 0 };
            if (clip)
            {
                renderer.PushClip(Rect(_viewport));
            }
            renderer.FillRectangle(Rect(line.Band), background);
            if (clip)
            {
                renderer.PopClip();
            }
        }
        foreach (var line in lines)
        {
            var clip = line.Cut && _viewport is { Width: > 0, Height: > 0 };
            if (clip)
            {
                renderer.PushClip(Rect(_viewport));
            }
            foreach (var (i, from, to, bar) in line.Parts)
            {
                var r = _frame[i];
                draw(r.Text.AsSpan(from, to - from), r, bar.X, r.Y, bar.Width + 2f, r.Height, foreground);
            }
            if (clip)
            {
                renderer.PopClip();
            }
        }
    }

    private static RectInt Rect(RectF32 r) =>
        new(new PointInt((int)MathF.Ceiling(r.X + r.Width), (int)MathF.Ceiling(r.Y + r.Height)), new PointInt((int)MathF.Floor(r.X), (int)MathF.Floor(r.Y)));

    /// <summary>
    /// A left press over selectable text starts a selection (two presses select the word), a move with it held extends it, its
    /// release ends the drag; a left press anywhere else lets the selection go. True for what it took. <paramref name="inert"/>
    /// says whether the point is over nothing that acts on a press (a button, a link, a field, a scrollbar): a press on one of those
    /// is the router's, and starts no selection. This overload never arms a press on a row.
    /// </summary>
    public bool HandleInput(InputEvent evt, Func<float, float, bool> inert) => HandleInput(evt, inert, null);

    /// <summary>
    /// As the two-argument overload, plus a row drag: <paramref name="row"/> says whether the point is on a clickable row. Where it
    /// is true and a single left press would start a selection, the press returns false (the row keeps its click) and is armed
    /// (<see cref="Pending"/>); the selection starts at the place pressed, looked up in the frame current THEN, once the pointer has
    /// moved 4 px (a move whose button is None counts as held, since a host may not track it). A left release before that selects
    /// nothing and returns false. A double click selects the word as before. A separate overload, never an optional parameter,
    /// so the published two-argument signature is unchanged. <paramref name="row"/> is asked BEFORE <paramref name="inert"/>, so
    /// a button inside a row arms a press unless <paramref name="row"/> leaves it out.
    /// </summary>
    public bool HandleInput(InputEvent evt, Func<float, float, bool> inert, Func<float, float, bool>? row)
    {
        switch (evt)
        {
            case InputEvent.MouseMove { X: var mx, Y: var my }:
                Pointer = (mx, my);
                if (!_dragging && _pending)
                {
                    var dx = mx - _pendingAt.X;
                    var dy = my - _pendingAt.Y;
                    if (dx * dx + dy * dy < DragThreshold * DragThreshold)
                    {
                        return false;
                    }
                    _pending = false;
                    // The spot is found now, in this frame: the row's click may have redrawn the page since the press.
                    if (PressAt(_pendingAt.X, _pendingAt.Y) is not { } armed)
                    {
                        return false;
                    }
                    _anchor = _caret = armed;
                    _anchorText = _caretText = _frame[armed.Region].Text;
                    _dragging = true;
                }
                if (!_dragging)
                {
                    return false;
                }
                if (Nearest(mx, my) is { } caret)
                {
                    SetCaret(caret);
                }
                return true;
            case InputEvent.MouseDown { Button: MouseButton.Left, X: var x, Y: var y, ClickCount: var clicks }:
                Pointer = (x, y);
                Clear();
                _pending = false;
                // On the text, beside it on its line, or in the leading above or below it (PressAt, the rule StartsAt answers by).
                var pressed = PressAt(x, y);
                if (pressed is not null && row is not null && clicks < 2 && row(x, y))
                {
                    // A clickable row's text: the press stays the router's, the selection only arms.
                    _pending = true;
                    _pendingAt = (x, y);
                    return false;
                }
                if (pressed is { } spot && inert(x, y))
                {
                    var at = spot.Region;
                    if (clicks >= 2)
                    {
                        (_anchor, _caret) = Word(spot);
                        _anchorText = _caretText = _frame[at].Text;
                    }
                    else
                    {
                        _anchor = _caret = spot;
                        _anchorText = _caretText = _frame[at].Text;
                        _dragging = true;
                    }
                    return true;
                }
                return false;
            case InputEvent.MouseUp { Button: MouseButton.Left } when !_dragging && _pending:
                // A press and release with no drag: the row's, and nothing is selected.
                _pending = false;
                return false;
            case InputEvent.MouseUp { Button: MouseButton.Left } when _dragging:
                _dragging = false;
                if (_anchor == _caret)
                {
                    // A press that went nowhere selects nothing.
                    Clear();
                }
                return true;
            default:
                return false;
        }
    }

    private void SetCaret(Spot caret)
    {
        _caret = caret;
        _caretText = _frame[caret.Region].Text;
    }

    // The word the spot is in: the run of characters round it that are not white space.
    private (Spot, Spot) Word(Spot spot)
    {
        var text = _frame[spot.Region].Text;
        int from = Math.Min(spot.Char, text.Length), to = from;
        while (from > 0 && !char.IsWhiteSpace(text[from - 1]))
        {
            from--;
        }
        while (to < text.Length && !char.IsWhiteSpace(text[to]))
        {
            to++;
        }
        return (spot with { Char = from }, spot with { Char = to });
    }
}
