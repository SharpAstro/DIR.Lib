using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Numerics;

namespace DIR.Lib.Layout;

/// <summary>A pixel context's one-face measure, for the text inputs and editors, which never draw through <c>EmojiRuns</c>.</summary>
internal interface IOneFaceMeasure
{
    /// <summary>The run's size in the text face (and a fallback split), never split across a declared emoji face.</summary>
    Size<float> MeasureTextInTextFace(ReadOnlySpan<char> text, float fontSize);
}

/// <summary>
/// The single surface-specific input to layout: turn a piece of text or a design-unit scalar into a
/// concrete extent in the surface's coordinate units <typeparamref name="T"/>. Pixels supply glyph
/// metrics (<see cref="Renderer{TSurface}.MeasureText"/>) and a <c>x dpiScale</c> mapping; a terminal
/// supplies char-count and a cell mapping. Arrange and the tree are otherwise fully shared.
/// </summary>
public interface IMeasureContext<T> where T : INumber<T>
{
    /// <summary>Intrinsic size of a text run (glyph metrics for pixels, char count x 1 for cells).</summary>
    Size<T> MeasureText(ReadOnlySpan<char> text, float fontSize);

    /// <summary>
    /// Intrinsic size of a text run in a given face and weight (<see cref="Content.Text.Face"/>,
    /// <see cref="Content.Text.Weight"/>). The default ignores both, so an existing context (a cell surface, whose
    /// bold and monospace cost no width) measures as before; a pixel context measures against the face it will draw.
    /// </summary>
    Size<T> MeasureText(ReadOnlySpan<char> text, float fontSize, TextFace face, TextWeight weight)
        => MeasureText(text, fontSize);

    /// <summary>Map a design-unit scalar (the pixel-base values on <see cref="Sizing"/>/<see cref="Node.Padding"/>)
    /// into surface units, with no axis in mind: pixels x DPI, or rounded character cells. Still the base
    /// mapping and the only one an isotropic surface needs -- <see cref="ToSurfaceX"/> and
    /// <see cref="ToSurfaceY"/> default to it, so an existing context stays correct unchanged.</summary>
    T ToSurface(float designUnits);

    /// <summary>
    /// Map a design-unit scalar along the HORIZONTAL axis.
    /// <para>
    /// Separate from <see cref="ToSurfaceY"/> because a surface unit is not always square, and where it is
    /// not, one scalar cannot describe it. A terminal cell is roughly 8x16 pixels, so a design unit that is
    /// one pixel on a GPU surface is an EIGHTH of a cell across and a SIXTEENTH down. That is what lets a
    /// tree authored for one surface arrange correctly on the other, rather than a 250-unit card becoming
    /// 250 columns wide.
    /// </para>
    /// <para>
    /// Note this is NOT <c>ContentTransform</c>'s job. That maps content pixels to device pixels (DPI x app
    /// rotation x letterbox) and is deliberately uniform-scale, because uniform scale is what keeps
    /// axis-aligned rects axis-aligned and glyph sampling clean. This is the layer above it: design units to
    /// surface units, where the surface unit itself may not be square.
    /// </para>
    /// </summary>
    T ToSurfaceX(float designUnits) => ToSurface(designUnits);

    /// <summary>Map a design-unit scalar along the VERTICAL axis. See <see cref="ToSurfaceX"/>.</summary>
    T ToSurfaceY(float designUnits) => ToSurface(designUnits);

    /// <summary>
    /// Map one authored Fixed extent or padding to surface units, with the node it belongs to in view.
    /// <para>
    /// The engine calls this, in measure and in arrange alike, for every <see cref="SizeKind.Fixed"/> extent
    /// (a node's width and height, the narrowing its children are measured in, a stack's Fixed main and cross,
    /// a Fixed grid column, a wrap child's main and cross, a dock strip) and every padding
    /// (<see cref="Node.Padding"/>, <see cref="Node.PadDown"/>). Gaps, margins, Box and Icon content, split
    /// dividers, Min/Max clamps and anchored offsets still go through <see cref="ToSurfaceX"/> /
    /// <see cref="ToSurfaceY"/> directly, because they belong to no single node's content.
    /// </para>
    /// <para>
    /// <see cref="ExtentRequest"/> says which it is (<see cref="ExtentRequest.Kind"/>), along which axis, and what
    /// the node holds (<see cref="ExtentRequest.HasContent"/>, <see cref="ExtentRequest.ContentLines"/>,
    /// <see cref="ExtentRequest.HasFill"/>). A cell surface uses that to keep a one-line row one row tall whatever
    /// pixel height it was authored at, round padding down, collapse an empty spacer to nothing, and keep a
    /// filled bar thinner than a cell as one row.
    /// </para>
    /// <para>
    /// The default is today's mapping, <see cref="ToSurfaceX"/> or <see cref="ToSurfaceY"/> of
    /// <see cref="ExtentRequest.Value"/> by axis, so an existing context arranges byte-identically. An override's
    /// answer must depend only on the request and on what <see cref="MeasureKey"/> names, since a measure is kept
    /// across calls under that key.
    /// </para>
    /// </summary>
    T MapExtent(in ExtentRequest request)
    {
        var mapped = request.Axis == Axis.Horizontal ? ToSurfaceX(request.Value) : ToSurfaceY(request.Value);

        // A border never rounds away: one surface unit at least. A cell context answers one cell per side;
        // Console.Lib's overrides this in its own flight.
        if (request.Kind != ExtentKind.Border || request.Value <= 0f) return mapped;

        // And it is a whole number of surface units: the painter strokes it in whole pixels, so a fractional reservation
        // (1.5 at 150%) left the children's fills over the stroke's last row, a ring 1 px thick where it was drawn 2 (#392).
        mapped = T.CreateTruncating(MathF.Round(float.CreateTruncating(mapped)));
        return mapped < T.One ? T.One : mapped;
    }

    /// <summary>
    /// A value that names everything this context's measures depend on: the metrics behind
    /// <see cref="MeasureText(ReadOnlySpan{char}, float)"/> and the <see cref="ToSurface"/> family (scale, font, fallback). Two contexts whose keys
    /// are <see cref="object.Equals(object?)"/> must measure every node identically. The engine keeps a pure subtree's
    /// measure across calls (keyed by node reference and available size) only while the key is equal.
    /// <para>
    /// <c>null</c>, the default, keeps NOTHING across calls: the context cannot say what its measures depend on, so
    /// none of them is trusted a second time. Within one <see cref="Engine.Measure{T}"/> or
    /// <see cref="Engine.Arrange{T}"/> call a child is still measured once per available size either way.
    /// </para>
    /// </summary>
    object? MeasureKey => null;

    /// <summary>
    /// True when this context lays out a character-cell grid (a terminal). It selects <see cref="Node.CellForm"/>:
    /// a node that declares one is replaced by it whole, in measure and arrange alike. The default is false, so every
    /// existing context arranges as before; Console.Lib's cell context answers true. A context that answers true
    /// must name that in its <see cref="MeasureKey"/> if it shares one with a pixel context, since a kept measure
    /// depends on the form chosen.
    /// </summary>
    bool IsCellGrid => false;
}

/// <summary>
/// Two-pass measure/arrange engine over a declarative <see cref="Node"/> tree. Generic over the
/// coordinate numeric <c>T</c> (<c>float</c> pixels / <c>int</c> cells) reusing
/// <see cref="Rect{T}"/> + <see cref="DockLayout{T}"/>. <see cref="Arrange{T}"/> returns a flat pre-order
/// list of <see cref="ArrangedNode{T}"/> that a per-surface painter walks to draw + auto-bind clicks.
/// </summary>
public static class Engine
{
    /// <summary>
    /// How far in atoms a scrolled stack's content may exceed its viewport and still count as held by it: float
    /// sums of fractional rows land a hair either side of the viewport they were sized to. The controller's own
    /// <c>AtomFitEpsilon</c>, so the two ends of the count agree.
    /// </summary>
    private const float ScrollFitEpsilon = 1e-3f;

    /// <summary>Whether what takes <paramref name="main"/> fits <paramref name="room"/>, but for what rounding took off the room (<see cref="TextFit.RoomSlack"/>,
    /// which is nothing on a cell grid).</summary>
    private static bool Fits<T>(T main, T room) where T : INumber<T> => main <= room + T.CreateTruncating(TextFit.RoomSlack);

    /// <summary>
    /// Measures a node's intrinsic (content-driven) size against <paramref name="available"/>. Exposed for
    /// tests and Auto-sizing callers; <see cref="Arrange{T}"/> uses it internally for <c>Auto</c> children.
    /// </summary>
    public static Size<T> Measure<T>(Node node, Size<T> available, IMeasureContext<T> ctx)
        where T : INumber<T>
    {
        MeasureMemo<T>.Enter();
        try
        {
            // A leaf other than a text editor measures from its content alone, so the room it is offered is not part of
            // its identity: the same text in nested stacks is offered a different room at each level.
            // (Unless it declares a narrow form: which form it takes depends on the room.)
            var at = node is Node.Leaf { Content: not Content.TextEditor, NarrowForm: null, CellForm: null } ? default : available;
            if (MeasureMemo<T>.TryGet(node, at, ctx, out var known, out var key))
            {
                return known;
            }

            var size = MeasureUncached(node, available, ctx);
            MeasureMemo<T>.Store(node, at, ctx, key, size);
            return size;
        }
        finally
        {
            MeasureMemo<T>.Exit();
        }
    }

    /// <summary>True when the controller draws a bar on the stack's own axis, the case that reserves a column.</summary>
    private static bool ScrollBarMeasured(ListScrollController scroll, Axis axis)
        => scroll.Mode != ScrollBarMode.None && (scroll.Axis == ScrollAxis.Vertical) == (axis == Axis.Vertical);

    /// <summary>The bar's width in surface units on the cross axis, from the same DesignScale ArrangeStack hands the controller (the controller's bar width is the X scale on either axis).</summary>
    private static float ScrollBarColumn<T>(IMeasureContext<T> ctx)
        where T : INumber<T>
    {
        var scale = new DesignScale(float.CreateChecked(ctx.ToSurfaceX(1f)), float.CreateChecked(ctx.ToSurfaceY(1f)));
        return scale.ToSurface(ListScrollController.ScrollBarBaseWidthPx);
    }

    /// <summary>
    /// The one place <see cref="Node.CellForm"/> and <see cref="Node.NarrowForm"/> are decided, for Measure and Arrange alike: true (and the narrow
    /// node) when the node's full form, measured with no limit on the width, is wider than <paramref name="width"/>.
    /// Note: this is reached from MeasureUncached and ArrangeNode and, through FormAt and MainForm, from the vertical-stack
    /// main-extent resolution, MeasureStack's per-child MainForm, the wrap's cross form and ArrangeWrap's line loop. The full
    /// form's body is measured at an unlimited width and is not memoised at the node's own level, so a narrow-form child costs
    /// several full-form measures per pass (its children's measures are memoised); fine at today's sizes, worth revisiting if
    /// segmented controls grow large.
    /// </summary>
    private static bool TryNarrow<T>(Node node, T width, T height, IMeasureContext<T> ctx, out Node narrow)
        where T : INumber<T>
    {
        narrow = node;

        // The cell form comes first and replaces the node whole on a cell grid; the form it carries may have its own
        // NarrowForm, which is then decided on the cell form's width as for any node.
        var swapped = false;
        if (node.CellForm is { } cell && ctx.IsCellGrid)
        {
            node = cell;
            narrow = cell;
            swapped = true;
        }

        if (node.NarrowForm is not { } form)
        {
            return swapped;
        }

        var natural = MeasureBody(node, new Size<T>(T.CreateSaturating(1_000_000), height), ctx).Width;
        if (Fits(natural, width))
        {
            return swapped;
        }

        narrow = form;
        return true;
    }

    private static Size<T> MeasureUncached<T>(Node node, Size<T> available, IMeasureContext<T> ctx)
        where T : INumber<T>
        => TryNarrow(node, available.Width, available.Height, ctx, out var narrow)
            ? MeasureBody(narrow, available, ctx)
            : MeasureBody(node, available, ctx);

    private static Size<T> MeasureBody<T>(Node node, Size<T> available, IMeasureContext<T> ctx)
        where T : INumber<T>
    {
        // Inner padding is measured as arrange lays it out: the children get the room inside it. They were measured
        // in the whole of it, so wrapped text inside a padded box measured with twice the padding more width than it
        // was arranged in, came out a line short, and ran out of its box (pilot's flight page cut its last report).
        // Children are measured at the extent this node will have: a Fixed extent, or the room up to a Max. Measured at the
        // whole available extent and only then overridden, a wrapping child counted the lines it would take at window width.
        available = new Size<T>(NarrowTo(available.Width, node, node.Width, ctx, Axis.Horizontal), NarrowTo(available.Height, node, node.Height, ctx, Axis.Vertical));

        // The border is reserved outside the padding, per side, for every node kind (a Dock or Split too: it
        // fills what is left inside). Arrange insets by the same Extent calls, so the two agree. The measure always
        // counts the whole border, so a node given the rows for its ring gets one; a cell grid's give-back of a ring its
        // rect cannot hold (ArrangedBorderInsets) is the arrangement's decision, made on the rect it is given.
        var border = BorderInsets(ctx, node);
        if (border.Any)
        {
            available = new Size<T>(T.Max(T.Zero, available.Width - border.Left - border.Right), T.Max(T.Zero, available.Height - border.Top - border.Bottom));
        }

        var padded = node is not Node.Dock and not Node.Split && (node.Padding != 0f || node.PadDown != 0f);
        var padX = padded ? Extent(ctx, node, node.Padding, Axis.Horizontal, ExtentKind.Padding) : T.Zero;
        var padY = padded ? Extent(ctx, node, node.PadDown, Axis.Vertical, ExtentKind.Padding) : T.Zero;
        if (padded)
        {
            available = new Size<T>(T.Max(T.Zero, available.Width - padX - padX), T.Max(T.Zero, available.Height - padY - padY));
        }

        var intrinsic = node switch
        {
            Node.Leaf { Content: Content.TextEditor editor } => MeasureTextEditor(editor, node, available, ctx),
            Node.Leaf leaf => MeasureContent(leaf.Content, ctx),
            Node.Stack stack => MeasureStack(stack, available, ctx),
            Node.Grid grid => MeasureGrid(grid, available, ctx),
            Node.Wrap wrap => MeasureWrap(wrap, available, ctx),
            Node.Overlay overlay => Union(
                Measure(overlay.Base, available, ctx),
                Measure(overlay.Top, available, ctx)),
            // A Dock or Split fills its bounds; both expect explicit bounds rather than shrink-to-content.
            Node.Dock => available,
            Node.Split => available,
            // An Anchored measures to its CHILD, not to the space it floats in: nesting one inside a stack
            // should reserve the panel, not the canvas. It still arranges its child at an offset inside
            // whatever rect it is given, so at the top of an Overlay it floats over the full area.
            Node.Anchored anchored => MeasureAnchored(anchored, available, ctx),
            _ => Size<T>.Zero,
        };

        // Inner padding grows the intrinsic box (except a Dock / Split, which are already "fill").
        // One design-unit scalar per axis, two surface extents: on an anisotropic surface the same inset is a
        // different number of units across than it is down.
        if (padded)
        {
            intrinsic = new Size<T>(intrinsic.Width + padX + padX, intrinsic.Height + padY + padY);
        }

        if (border.Any)
        {
            intrinsic = new Size<T>(intrinsic.Width + border.Left + border.Right, intrinsic.Height + border.Top + border.Bottom);
        }

        // A scrolled stack whose controller draws a bar on the stack's axis measures the bar column too, less
        // the trailing padding that already covers it: ArrangeStack reserves exactly that column from the
        // rows' cross extent, so a measure without it arranged the widest row narrower than it measured.
        // Always, not only on overflow: the measure cannot know the viewport's height.
        if (node is Node.Stack { Scroll: { } barScroll } barStack && ScrollBarMeasured(barScroll, barStack.Axis))
        {
            var bar = T.CreateChecked(ScrollBarColumn(ctx));
            var trailing = barStack.Axis == Axis.Vertical ? padX : padY;
            var extra = T.Max(T.Zero, bar - trailing);
            intrinsic = barStack.Axis == Axis.Vertical
                ? new Size<T>(intrinsic.Width + extra, intrinsic.Height)
                : new Size<T>(intrinsic.Width, intrinsic.Height + extra);
        }

        // Explicit Fixed sizing on the node overrides the intrinsic extent on that axis;
        // Auto/Star intrinsics honour the Sizing's Min/Max clamps.
        var w = node.Width.IsFixed ? Extent(ctx, node, node.Width.Value, Axis.Horizontal, ExtentKind.Fixed) : Clamp(intrinsic.Width, node.Width, ctx, Axis.Horizontal);
        var h = node.Height.IsFixed ? Extent(ctx, node, node.Height.Value, Axis.Vertical, ExtentKind.Fixed) : Clamp(intrinsic.Height, node.Height, ctx, Axis.Vertical);
        return new Size<T>(w, h);
    }

    /// <summary>
    /// Arranges <paramref name="root"/> into <paramref name="bounds"/>, returning every node placed at an
    /// absolute rect, in pre-order (parent before children; Overlay base-subtree before top-subtree) so a
    /// painter drawing in list order gets correct z-stacking.
    /// <para>
    /// <b><paramref name="root"/> is placed at <paramref name="bounds"/> verbatim; its own
    /// <see cref="Node.Width"/>/<see cref="Node.Height"/> are never read.</b> Sizing is a parent-to-child
    /// protocol -- a node's Width/Height instructs its PARENT, and the root has none, so the caller owns the
    /// outer rect outright. Only <see cref="Node.Padding"/> is honoured on the root, because it insets the
    /// child rect rather than the node's own. Two consequences worth knowing: a root does not need
    /// <c>WStar()</c>/<c>HStar()</c> to fill what it was given (its <c>Bg</c> covers the whole rect even
    /// though a Stack's default Width is <see cref="Sizing.Auto"/>), and the "an Auto container whose
    /// children are all Star measures to near-zero and arranges to nothing" hazard applies to NESTED
    /// containers only, since it needs a parent to measure it.
    /// </para>
    /// </summary>
    public static ImmutableArray<ArrangedNode<T>> Arrange<T>(Node root, Rect<T> bounds, IMeasureContext<T> ctx)
        where T : INumber<T>
    {
        var builder = ImmutableArray.CreateBuilder<ArrangedNode<T>>();
        MeasureMemo<T>.Enter();
        try
        {
            ArrangeNode(root, bounds, ctx, builder, 0);
        }
        finally
        {
            MeasureMemo<T>.Exit();
        }

        return builder.ToImmutable();
    }

    private static void ArrangeNode<T>(Node node, Rect<T> rect, IMeasureContext<T> ctx,
        ImmutableArray<ArrangedNode<T>>.Builder output, int depth) where T : INumber<T>
    {
        if (TryNarrow(node, rect.Width, rect.Height, ctx, out var narrowForm))
        {
            node = narrowForm;
        }

        // A border that its rect cannot hold around one cell of content (a cell grid only) gives its room back.
        var arrangeBorder = ArrangedBorderInsets(ctx, node, rect.Width, rect.Height, out var borderDropped);
        output.Add(new ArrangedNode<T>(node, rect) { Depth = depth, BorderDropped = borderDropped });

        if (node.OnArranged is { } arranged)
        {
            // Surface units per design unit, probed over a long run so a cell surface, which rounds a single
            // design unit, still gives its true ratio.
            const float probe = 4096f;
            var perUnit = float.CreateSaturating(ctx.ToSurfaceX(probe)) / probe;
            if (perUnit > 0f)
            {
                arranged(float.CreateSaturating(rect.Width) / perUnit);
            }
        }

        var arrangePadded = node.Padding != 0f || node.PadDown != 0f;
        var inner = rect;
        if (arrangeBorder.Any)
        {
            inner = new Rect<T>(inner.X + arrangeBorder.Left, inner.Y + arrangeBorder.Top,
                Max(T.Zero, inner.Width - arrangeBorder.Left - arrangeBorder.Right),
                Max(T.Zero, inner.Height - arrangeBorder.Top - arrangeBorder.Bottom));
        }

        if (arrangePadded)
        {
            inner = Inset(inner, Extent(ctx, node, node.Padding, Axis.Horizontal, ExtentKind.Padding), Extent(ctx, node, node.PadDown, Axis.Vertical, ExtentKind.Padding));
        }

        var childDepth = depth + 1;
        switch (node)
        {
            case Node.Leaf:
                break;
            case Node.Stack stack:
                ArrangeStack(stack, rect, inner, ctx, output, childDepth);
                break;
            case Node.Dock dock:
                ArrangeDock(dock, inner, ctx, output, childDepth);
                break;
            case Node.Grid grid:
                ArrangeGrid(grid, inner, ctx, output, childDepth);
                break;
            case Node.Wrap wrap:
                ArrangeWrap(wrap, inner, ctx, output, childDepth);
                break;
            case Node.Overlay overlay:
                ArrangeNode(overlay.Base, inner, ctx, output, childDepth); // base first
                ArrangeNode(overlay.Top, inner, ctx, output, childDepth);  // top on top
                break;
            case Node.Split split:
                ArrangeSplit(split, inner, ctx, output, childDepth);
                break;
            case Node.Anchored anchored:
                ArrangeAnchored(anchored, inner, ctx, output, childDepth);
                break;
        }
    }

    /// <summary>
    /// Places a floating child at its measured size, pinned to an edge of <paramref name="inner"/> or free,
    /// and clamped inside it.
    /// </summary>
    /// <remarks>
    /// The clamp's upper bound is guarded with a Max against its own lower bound, because a child LARGER
    /// than the rect it floats in inverts the range — and a clamp with a max below its min is either an
    /// exception or, worse, a silent jump to the wrong edge. A panel wider than the space left for it is
    /// ordinary: a window dragged narrow, or a sidebar opening under it.
    /// </remarks>
    private static void ArrangeAnchored<T>(Node.Anchored anchored, Rect<T> inner, IMeasureContext<T> ctx,
        ImmutableArray<ArrangedNode<T>>.Builder output, int depth) where T : INumber<T>
    {
        var margin = ctx.ToSurface(anchored.Margin);
        var two = T.CreateTruncating(2);

        // The child is measured at the width it will be given, not at the whole of inner: wrapping content counts its
        // lines at that width, so a box measured wider than it is then capped to hangs its last lines out underneath.
        // That width is inner less two margins, and at most MaxWidth. Against an anchor placed to its left or right the
        // child is MEASURED at the room on that side (the roomier side when it may flip) so its text wraps to it, but the
        // room is not a cap: with no usable room the child keeps the width it had before and the clamp below brings it
        // back on screen, as it always did.
        var maxWidth = Max(T.Zero, inner.Width - two * margin);
        if (anchored.MaxWidth > 0f)
        {
            maxWidth = Min(maxWidth, ctx.ToSurfaceX(anchored.MaxWidth));
        }

        var measureWidth = maxWidth;
        if (anchored.Anchor is { } room && anchored.Side is DockSide.Left or DockSide.Right)
        {
            var left = inner.X + margin;
            var right = inner.X + inner.Width - margin;
            var roomLeft = Max(T.Zero, T.CreateTruncating(room.X) - margin - left);
            var roomRight = Max(T.Zero, right - (T.CreateTruncating(room.X) + T.CreateTruncating(room.Width) + margin));
            var named = anchored.Side == DockSide.Left ? roomLeft : roomRight;
            var other = anchored.Side == DockSide.Left ? roomRight : roomLeft;
            var sideRoom = anchored.FlipWhenCramped ? Max(named, other) : named;
            if (sideRoom > two * margin)
            {
                measureWidth = Min(maxWidth, sideRoom);
            }
        }

        var size = Measure(anchored.Child, new Size<T>(measureWidth, inner.Height), ctx);
        // Never larger than the space it floats in, less its margins: a menu of long entries on a small window is cut to
        // the window, its text trimmed, rather than laid out past an edge the clamp below could not then bring it back from.
        size = new Size<T>(Min(size.Width, maxWidth), Min(size.Height, Max(T.Zero, inner.Height - two * margin)));
        // With OffsetsPerAxis each offset maps on the axis it runs along, so a free child authored in design units lands
        // where it should on a surface whose unit is not square (a terminal cell). Without it both stay on the axis-less
        // ToSurface, as before, so an existing tree arranges unchanged.
        var alongAxis = anchored.Side is DockSide.Left or DockSide.Right ? Axis.Vertical : Axis.Horizontal;
        var along = anchored.OffsetsPerAxis ? ToSurfaceOn(ctx, anchored.OffsetAlong, alongAxis) : ctx.ToSurface(anchored.OffsetAlong);
        var across = anchored.OffsetsPerAxis ? ToSurfaceOn(ctx, anchored.OffsetAcross, Axis.Vertical) : ctx.ToSurface(anchored.OffsetAcross);

        // A pinned side fixes one coordinate at the margin and keeps the offset on the other; free keeps
        // both. Left/Right pin X and run the offset down; Top/Bottom pin Y and run it across.
        //
        // With an Anchor the child is placed against THAT rect instead, and a side then means OUTSIDE the
        // named edge rather than inside it: an anchor is a thing on screen the child must sit beside and not
        // cover, where the parent is a region the child sits within. The clamp below still uses `inner`
        // either way, which is the combination that keeps a menu under the rightmost button in a bar both
        // below its button and on screen.
        var placedSide = anchored.Anchor is { } anchorRect
            ? (anchored.FlipWhenCramped ? Roomier(anchorRect, anchored.Side, size, margin, inner) : anchored.Side)
            : anchored.Side;
        // Against an anchor placed above or below it, the child is capped to the room the anchor leaves on that side, so
        // a tall menu is cut there (its content scrolls or trims) instead of being drawn off the surface or shoved back
        // over the anchor by the clamp. A child that fits is untouched; with no usable room (under two margins) it keeps its size and the clamp holds it.
        if (anchored.Anchor is { } capAnchor && placedSide is DockSide.Top or DockSide.Bottom)
        {
            var capY = T.CreateTruncating(capAnchor.Y);
            var capH = T.CreateTruncating(capAnchor.Height);
            var roomAbove = Max(T.Zero, capY - margin - (inner.Y + margin));
            var roomBelow = Max(T.Zero, inner.Y + inner.Height - margin - (capY + capH + margin));
            if (anchored.FlipWhenCramped && size.Height > (placedSide == DockSide.Bottom ? roomBelow : roomAbove)
                && (placedSide == DockSide.Bottom ? roomAbove > roomBelow : roomBelow > roomAbove))
            {
                placedSide = placedSide == DockSide.Bottom ? DockSide.Top : DockSide.Bottom;
            }

            var sideRoom = placedSide == DockSide.Bottom ? roomBelow : roomAbove;
            if (sideRoom > two * margin && size.Height > sideRoom)
            {
                size = new Size<T>(size.Width, sideRoom);
            }
        }

        var (x, y) = anchored.Anchor is { } a
            ? PlaceAgainstAnchor(a, placedSide,
                size, margin, along, across, anchored.CenterAlong)
            : anchored.Side switch
            {
                DockSide.Left => (inner.X + margin, inner.Y + along),
                DockSide.Right => (inner.X + inner.Width - margin - size.Width, inner.Y + along),
                DockSide.Top => (inner.X + along, inner.Y + margin),
                DockSide.Bottom => (inner.X + along, inner.Y + inner.Height - margin - size.Height),
                _ => (inner.X + along, inner.Y + across),
            };

        if (anchored.Clamp)
        {
            var minX = inner.X + margin;
            var minY = inner.Y + margin;
            x = Min(Max(x, minX), Max(minX, inner.X + inner.Width - margin - size.Width));
            y = Min(Max(y, minY), Max(minY, inner.Y + inner.Height - margin - size.Height));
        }

        ArrangeNode(anchored.Child, new Rect<T>(x, y, size.Width, size.Height), ctx, output, depth);
    }

    /// <summary>
    /// Where a child sits relative to an anchor rect: just outside the named edge, with the offset running
    /// along that edge, and free placement from the anchor's own origin when no side is named.
    /// </summary>
    /// <remarks>
    /// The anchor is in SURFACE units, not design units, because it is always a rect something else was
    /// already arranged or painted into: a button's rect, a row's rect. Converting it per axis would be
    /// wrong for the same reason converting a pointer position would be.
    /// </remarks>
    private static (T X, T Y) PlaceAgainstAnchor<T>(RectF32 anchor, DockSide? side, Size<T> size,
        T margin, T along, T across, bool center = false) where T : INumber<T>
    {
        var ax = T.CreateTruncating(anchor.X);
        var ay = T.CreateTruncating(anchor.Y);
        var aw = T.CreateTruncating(anchor.Width);
        var ah = T.CreateTruncating(anchor.Height);

        // Centred, the child's start along the edge is half the difference in, which is negative for a child
        // wider than its anchor: it overhangs both ends equally, and the clamp then keeps it on screen.
        var two = T.CreateTruncating(2);
        var alongX = center ? ((aw - size.Width) / two) + along : along;
        var alongY = center ? ((ah - size.Height) / two) + along : along;

        return side switch
        {
            DockSide.Left => (ax - margin - size.Width, ay + alongY),
            DockSide.Right => (ax + aw + margin, ay + alongY),
            DockSide.Top => (ax + alongX, ay - margin - size.Height),
            DockSide.Bottom => (ax + alongX, ay + ah + margin),
            _ => (ax + along, ay + across),
        };
    }

    /// <summary>
    /// <paramref name="side"/>, or its opposite when the child would run past <paramref name="inner"/> on
    /// <paramref name="side"/> and fits on the opposite one (<see cref="Node.Anchored.FlipWhenCramped"/>).
    /// </summary>
    private static DockSide? Roomier<T>(RectF32 anchor, DockSide? side, Size<T> size, T margin, Rect<T> inner)
        where T : INumber<T>
    {
        var ax = T.CreateTruncating(anchor.X);
        var ay = T.CreateTruncating(anchor.Y);
        var aw = T.CreateTruncating(anchor.Width);
        var ah = T.CreateTruncating(anchor.Height);
        var (left, top) = (inner.X + margin, inner.Y + margin);
        var (right, bottom) = (inner.X + inner.Width - margin, inner.Y + inner.Height - margin);

        // Room for the child just outside each edge of the anchor, against the inset rect the clamp uses.
        var fitsBelow = ay + ah + margin + size.Height <= bottom;
        var fitsAbove = ay - margin - size.Height >= top;
        var fitsRight = ax + aw + margin + size.Width <= right;
        var fitsLeft = ax - margin - size.Width >= left;

        return side switch
        {
            DockSide.Bottom when !fitsBelow && fitsAbove => DockSide.Top,
            DockSide.Top when !fitsAbove && fitsBelow => DockSide.Bottom,
            DockSide.Right when !fitsRight && fitsLeft => DockSide.Left,
            DockSide.Left when !fitsLeft && fitsRight => DockSide.Right,
            _ => side,
        };
    }

    private static void ArrangeSplit<T>(Node.Split split, Rect<T> inner, IMeasureContext<T> ctx,
        ImmutableArray<ArrangedNode<T>>.Builder output, int depth) where T : INumber<T>
    {
        var horizontal = split.Axis == Axis.Horizontal;
        var mainAvail = horizontal ? inner.Width : inner.Height;
        var divider = ToSurfaceOn(ctx, split.DividerThickness, split.Axis);

        // FirstExtent is consumer-owned; clamp so the divider + both panes always fit the bounds.
        // The second pane keeps its declared minimum while the room allows: the first pane gives way.
        var secondMin = split.MinSecondExtent > 0f ? ToSurfaceOn(ctx, split.MinSecondExtent, split.Axis) : T.Zero;
        var maxFirst = Max(T.Zero, mainAvail - divider - secondMin);
        var first = Min(Max(ToSurfaceOn(ctx, split.FirstExtent, split.Axis), T.Zero), maxFirst);
        var second = Max(T.Zero, mainAvail - divider - first);

        Rect<T> firstRect, dividerRect, secondRect;
        if (horizontal)
        {
            firstRect = new Rect<T>(inner.X, inner.Y, first, inner.Height);
            dividerRect = new Rect<T>(inner.X + first, inner.Y, divider, inner.Height);
            secondRect = new Rect<T>(inner.X + first + divider, inner.Y, second, inner.Height);
        }
        else
        {
            firstRect = new Rect<T>(inner.X, inner.Y, inner.Width, first);
            dividerRect = new Rect<T>(inner.X, inner.Y + first, inner.Width, divider);
            secondRect = new Rect<T>(inner.X, inner.Y + first + divider, inner.Width, second);
        }

        ArrangeNode(split.First, firstRect, ctx, output, depth);

        // Synthesize the divider as its own draw==hit node: the painter fills DividerColor and binds
        // DividerHit to the SAME arranged rect, so the grab region cannot drift from the drawn bar.
        // Emitted only when there is something to draw or hit (otherwise the divider is a pure gap).
        var hit = split.DividerHit ?? (split.OnResize is null ? null : new HitResult.ChromeHit());
        var onPress = split.OnResize is { } onResize ? ResizeDrag(onResize, first, maxFirst, split.Axis, ctx) : null;
        var cursor = onPress is null ? (CursorKind?)null : horizontal ? CursorKind.ResizeEW : CursorKind.ResizeNS;

        // A grab band wider than the drawn divider is its own node, placed over both panes' edges, so it is emitted
        // AFTER the second pane: a later node wins the hit, and the band must win it over what the panes put there.
        var grab = hit is null ? T.Zero : Max(ToSurfaceOn(ctx, split.GrabThickness, split.Axis), divider);
        var separateGrab = grab > divider;
        if (split.DividerColor is not null || hit is not null)
        {
            var dividerNode = new Node.Leaf(new Content.Box(0f, 0f))
            {
                Background = split.DividerColor,
                Hit = separateGrab ? null : hit,
                OnPress = separateGrab ? null : onPress,
                Cursor = separateGrab ? null : cursor,
            };
            output.Add(new ArrangedNode<T>(dividerNode, dividerRect) { Depth = depth });
        }

        ArrangeNode(split.Second, secondRect, ctx, output, depth);

        if (separateGrab)
        {
            var two = T.One + T.One;
            var mainStart = (horizontal ? inner.X : inner.Y) + first + divider / two - grab / two;
            var mainMin = horizontal ? inner.X : inner.Y;
            var start = Max(mainStart, mainMin);
            var end = Min(mainStart + grab, mainMin + mainAvail);
            var grabRect = horizontal
                ? new Rect<T>(start, inner.Y, Max(T.Zero, end - start), inner.Height)
                : new Rect<T>(inner.X, start, inner.Width, Max(T.Zero, end - start));
            var grabNode = new Node.Leaf(new Content.Box(0f, 0f)) { Hit = hit, OnPress = onPress, Cursor = cursor };
            output.Add(new ArrangedNode<T>(grabNode, grabRect) { Depth = depth });
        }
    }

    /// <summary>
    /// The press of a divider that drags itself (<see cref="Node.Split.OnResize"/>): the drag is relative to the press,
    /// so wherever in the grab band it landed moves nothing until the pointer does, and every extent reported is in
    /// design units, clamped to what the split can lay out.
    /// </summary>
    private static Func<PointerPress, DragCapture?> ResizeDrag<T>(Action<SplitResize> onResize, T first, T maxFirst,
        Axis axis, IMeasureContext<T> ctx) where T : INumber<T>
    {
        // Surface units per design unit along the axis, probed over a long run so a cell surface, which rounds a
        // single design unit, still gives its true ratio.
        const float probe = 4096f;
        var perUnit = float.CreateSaturating(ToSurfaceOn(ctx, probe, axis)) / probe;
        var startExtent = perUnit > 0f ? float.CreateSaturating(first) / perUnit : 0f;
        var maxExtent = perUnit > 0f ? float.CreateSaturating(maxFirst) / perUnit : 0f;
        var horizontal = axis == Axis.Horizontal;

        return press =>
        {
            var origin = horizontal ? press.X : press.Y;
            onResize(new SplitResize(startExtent, Ended: false));
            return new DragCapture(
                move => onResize(new SplitResize(ExtentAt(move), Ended: false)),
                release => onResize(new SplitResize(ExtentAt(release), Ended: true)));

            float ExtentAt(in PointerMove at) => perUnit > 0f
                ? Math.Clamp(startExtent + ((horizontal ? at.X : at.Y) - origin) / perUnit, 0f, maxExtent)
                : startExtent;
        };
    }

    /// <summary>
    /// The kept state of a scrolled stack, or null (and nothing kept) when the stack cannot use it: a context with no
    /// <see cref="IMeasureContext{T}.MeasureKey"/>, or a child whose main depends on its siblings (a Star main, a
    /// collapse threshold, a separator), which takes the ordinary resolve.
    /// </summary>
    private static StackKeep<T>? KeepFor<T>(ListScrollController scroll, ImmutableArray<Node> children, Axis axis,
        IMeasureContext<T> ctx) where T : INumber<T>
    {
        var eligible = ctx.MeasureKey is not null;
        for (var i = 0; eligible && i < children.Length; i++)
        {
            var child = children[i];
            eligible = !child.Separator && child.CollapseThreshold <= 0f && !MainSizing(axis, child, ctx).IsStar
                && !(axis == Axis.Vertical && child.NarrowForm is { Height.IsStar: true });
        }

        if (!eligible)
        {
            scroll.KeptExtents = null;
            return null;
        }

        if (scroll.KeptExtents is StackKeep<T> keep)
        {
            return keep;
        }

        keep = new StackKeep<T>();
        scroll.KeptExtents = keep;
        return keep;
    }

    /// <summary>
    /// Resolves, for one pass, the children whose node is not the one the pass kept: what <see cref="ResolveStackMains"/>
    /// gives a Fixed or Auto child, or, for the measure pass, what <see cref="MeasureStack"/> takes from it. A child
    /// with an unchanged node does no measure at all. Only pure subtrees are kept, as the measure memo keeps them.
    /// </summary>
    private static void ResolveKept<T>(ImmutableArray<Node> children, Axis axis, Size<T> availSize,
        IMeasureContext<T> ctx, StackKeep<T>.Pass pass, bool forMeasure = false) where T : INumber<T>
    {
        var crossAvail = CrossOf(axis, availSize);
        for (var i = 0; i < children.Length; i++)
        {
            var child = children[i];
            if (ReferenceEquals(pass.Nodes[i], child))
            {
                continue;
            }

            var form = MainForm(child, axis, availSize, ctx);
            var sizing = SizingOn(axis, form);
            if (forMeasure)
            {
                // As MeasureStack takes a child unkept: a Fixed child measured at its extent, an Auto one at the whole
                // main and again at its clamped main when that differs.
                Size<T> size;
                T measureMain;
                if (sizing.IsFixed)
                {
                    size = Measure(child, Compose(axis, Extent(ctx, form, sizing.Value, axis, ExtentKind.Fixed), crossAvail), ctx);
                    measureMain = MainOf(axis, size);
                }
                else
                {
                    var content = Measure(child, availSize, ctx);
                    measureMain = MainOf(axis, content);
                    var clamped = Clamp(measureMain, sizing, ctx, axis);
                    size = clamped == measureMain ? content : Measure(child, Compose(axis, clamped, crossAvail), ctx);
                }

                pass.MeasureMain[i] = measureMain;
                pass.MeasureCross[i] = CrossOf(axis, size);
                pass.Nodes[i] = MeasurePurity.IsPure(child) ? child : null;
                continue;
            }

            var main = sizing.IsFixed
                ? Extent(ctx, form, sizing.Value, axis, ExtentKind.Fixed)
                : Clamp(MainOf(axis, Measure(child, availSize, ctx)), sizing, ctx, axis);

            pass.Mains[i] = main;
            pass.Nodes[i] = MeasurePurity.IsPure(child) ? child : null;
        }
    }

    private static void ArrangeStack<T>(Node.Stack stack, Rect<T> rect, Rect<T> inner, IMeasureContext<T> ctx,
        ImmutableArray<ArrangedNode<T>>.Builder output, int depth) where T : INumber<T>
    {
        var children = stack.Children;
        var n = children.Length;
        if (n == 0)
        {
            return;
        }

        var axis = stack.Axis;
        var gap = ToSurfaceOn(ctx, stack.Gap, axis);
        var scroll = stack.Scroll;

        // From here `rect` is the stack's VIEWPORT: the arranged rect inside its border. The stroke is not
        // scrolled content, so the clip, the scroll extent, the bar column and the rows all stay inside it;
        // only the padding is counted as scrolled padding. Without a border it is the arranged rect itself, and so
        // is an axis whose border ArrangeNode gave back (the same call on the same rect).
        var borderInset = ArrangedBorderInsets(ctx, stack, rect.Width, rect.Height, out _);
        if (borderInset.Any)
        {
            rect = new Rect<T>(rect.X + borderInset.Left, rect.Y + borderInset.Top,
                Max(T.Zero, rect.Width - borderInset.Left - borderInset.Right),
                Max(T.Zero, rect.Height - borderInset.Top - borderInset.Bottom));
        }

        // The measure of such a stack includes this same bar column (MeasureUncached, 11.66), so the rows
        // measured at the natural width are arranged at least that wide here.
        // A scrolled stack whose bar shows gives its children the controller's content area: the viewport
        // less the bar column (as the virtual list does), so a Star row or an end-aligned leaf ends left of
        // the bar rather than under it. The rows must be RESOLVED at that narrower cross extent, not only
        // arranged at it: a wrapping row measured at the full width counts fewer lines than it lays out in
        // beside the bar, and its last lines were drawn over the next row while the scroll extent came out
        // short by as much (11.44). Whether the bar shows depends on the rows' total, so the first pass
        // resolves at the full extent and, when the bar shows, a second pass resolves at the reserved one.
        // The second pass can only make the rows taller (less width never takes a line away), so the bar
        // still shows after it: two passes at most, and no flicker between frames.
        // SetExtent is idempotent for a FIXED extent, but the two passes state different ones: pass 1's
        // clamp cuts the offset to its shorter MaxOffset, and pass 2 would then only raise the bound, never
        // the offset, so scrolling to the end stopped short of it (11.46, #192). The offset the controller
        // held on entry is therefore put back before pass 2's SetExtent, which clamps it to the final one.
        // It is read in pass 1 only, just before its SetExtent: whether a pass 2 follows is not known until
        // pass 1 has resolved the rows, so a scrolled single-pass stack reads it for nothing (one float),
        // but an unscrolled stack never does.
        var offsetOnEntry = 0f;
        var reserve = T.Zero;
        // A scrolled stack whose children's mains depend on nothing but themselves keeps those mains on its controller,
        // so a repeat frame resolves only the children whose node changed (#338). The arrays are the kept ones then.
        var keep = scroll is null ? null : KeepFor(scroll, children, axis, ctx);
        var key = keep is null ? null : ctx.MeasureKey;
        var included = keep is null ? new bool[n] : keep.AllIncluded(n);
        var mains = keep is null ? new T[n] : [];
        var measured = keep is null ? new Size<T>?[n] : null;
        var includedCount = n;
        T crossAvail;
        T rows = T.Zero;
        T padStart = T.Zero;
        var atom = 1f;
        while (true)
        {
            var availSize = axis == Axis.Vertical
                ? new Size<T>(Max(T.Zero, inner.Width - reserve), inner.Height)
                : new Size<T>(inner.Width, Max(T.Zero, inner.Height - reserve));
            var mainAvail = MainOf(axis, availSize);
            crossAvail = CrossOf(axis, availSize);

            // A SCROLLED stack lays its children out at their full extent along the axis and slides them by
            // the controller's offset: the rect it was given is its viewport, not the room its children get.
            // The room is the larger of the two, so a list shorter than its viewport still hands its Star
            // children the slack, and a longer one is laid out as if the viewport were as tall as it is.
            // The kept path has no Star main, so no layout main is read: only the ordinary resolve needs one.
            var layoutMain = mainAvail;
            if (keep is not null)
            {
                var pass = reserve > T.Zero ? keep.Second : keep.First;
                pass.Bind(n, availSize, key!, axis);
                ResolveKept(children, axis, availSize, ctx, pass);
                mains = pass.Mains;
            }
            else
            {
                layoutMain = scroll is null
                    ? mainAvail
                    : Max(mainAvail, MainOf(axis, MeasureStack(stack, availSize, ctx)));
            }

            // Collapse loop: resolve every child's main extent, then drop any child whose CollapseThreshold
            // undercuts its resolved extent and re-resolve so the freed space (extent + gap) redistributes.
            // Survivor extents only ever grow when a sibling collapses (Fixed/Auto are space-independent,
            // Star shares grow with the leftover), so no survivor can newly violate; each extra pass removes
            // at least one child, terminating in <= n passes (one, in practice).
            if (keep is null)
            {
                Array.Fill(included, true);
                Array.Clear(measured!);
                includedCount = n;
            }

            while (keep is null)
            {
                includedCount = ApplySeparators(children, included, includedCount);
                if (includedCount == 0)
                {
                    return; // only separators were left
                }

                ResolveStackMains(children, included, includedCount, axis, layoutMain, gap, availSize, ctx, mains, measured);

                var anyCollapsed = false;
                for (var i = 0; i < n; i++)
                {
                    if (included[i] && !children[i].Separator && children[i].CollapseThreshold > 0f
                        && mains[i] < ToSurfaceOn(ctx, children[i].CollapseThreshold, axis))
                    {
                        included[i] = false;
                        includedCount--;
                        anyCollapsed = true;
                    }
                }

                if (!anyCollapsed)
                {
                    break;
                }

                if (includedCount == 0)
                {
                    return; // every child collapsed -- nothing to arrange
                }
            }

            if (scroll is null)
            {
                break;
            }

            // The controller is told what it scrolls OVER here, because only the arrange knows it: the
            // viewport is the rect this stack was given and the content is what its children resolved
            // to. One surface unit per atom, so the offset is a plain distance along the axis and a
            // drag moves the rows by exactly what it says. SetExtent is documented as idempotent and
            // raises nothing, which is what makes it safe to call from a layout pass (twice, when the
            // bar's reserve re-resolves the rows, with the entry offset restored between the two).
            rows = gap * T.CreateChecked(Math.Max(0, includedCount - 1));
            for (var i = 0; i < n; i++)
            {
                if (included[i])
                {
                    rows += mains[i];
                }
            }

            // The viewport is the stack's OWN rect, padding and all, and what it scrolls over is the rows
            // with that padding at both ends: the box model CSS gives an overflowing element. It was the
            // inner rect, while the painter binds the arranged rect (it has nothing else), and the two
            // disagreed by the padding: the paint's clamp held the offset a whole padding short of the
            // end, the arrange slid the rows a padding further down than the clip, and the last half-row
            // of a padded list could never be scrolled into view.
            padStart = axis == Axis.Vertical ? inner.Y - rect.Y : inner.X - rect.X;
            // Unbordered, the end padding is the start padding as it always was (a degenerate stack smaller
            // than twice its padding clamps `inner`, which would make the end shorter).
            var padEndMain = !borderInset.Any
                ? padStart
                : axis == Axis.Vertical
                    ? (rect.Y + rect.Height) - (inner.Y + inner.Height)
                    : (rect.X + rect.Width) - (inner.X + inner.Width);
            var total = rows + padStart + padEndMain;

            // An atom is a row where the list says so (AtomDesignUnits) and one surface unit otherwise.
            atom = scroll.AtomDesignUnits > 0f
                ? MathF.Max(1f, float.CreateChecked(ToSurfaceOn(ctx, scroll.AtomDesignUnits, axis)))
                : 1f;
            if (reserve > T.Zero)
            {
                scroll.RestoreOffsetForNextExtent(offsetOnEntry);
            }
            else
            {
                offsetOnEntry = scroll.Offset;
            }

            // Content the viewport holds is counted as the viewport's own atoms. The controller counts what it
            // shows rounded DOWN and the content rounded UP, so rows that are not whole surface units, given
            // exactly the room they take, came out an atom over what shows: an offset of one, and a bar drawn
            // beside a list with nothing to scroll.
            var contentAtoms = float.CreateChecked(total) / atom;
            var viewportAtoms = float.CreateChecked(axis == Axis.Vertical ? rect.Height : rect.Width) / atom;
            var totalAtoms = contentAtoms <= viewportAtoms + ScrollFitEpsilon
                ? (int)MathF.Floor(viewportAtoms + ScrollFitEpsilon)
                : (int)MathF.Ceiling(contentAtoms);
            scroll.SetExtent(
                new RectF32(float.CreateChecked(rect.X), float.CreateChecked(rect.Y),
                    float.CreateChecked(rect.Width), float.CreateChecked(rect.Height)),
                atomExtentPx: atom,
                totalAtoms: totalAtoms,
                new DesignScale(float.CreateChecked(ctx.ToSurfaceX(1f)), float.CreateChecked(ctx.ToSurfaceY(1f))));

            if (reserve > T.Zero)
            {
                break; // the second pass: resolved at the reserved extent, and the bar still shows
            }

            // The bar is drawn in the viewport's trailing cross column, so the reserve is that column less
            // the trailing padding the stack already has (the bar sits on the rect's edge, so padding at
            // least as wide as the bar needs no further reserve). No bar, or a controller on the other
            // axis, and the first pass stands.
            var crossFull = float.CreateChecked(axis == Axis.Vertical ? rect.Width : rect.Height);
            var barColumn = crossFull - scroll.ContentCrossExtentPx;
            if (barColumn <= 0f || (scroll.Axis == ScrollAxis.Vertical) != (axis == Axis.Vertical))
            {
                break;
            }

            var padEnd = axis == Axis.Vertical
                ? (rect.X + rect.Width) - (inner.X + inner.Width)
                : (rect.Y + rect.Height) - (inner.Y + inner.Height);
            reserve = T.CreateChecked(barColumn) - padEnd;
            if (reserve <= T.Zero)
            {
                break;
            }
        }

        // Final pass: resolve cross-axis size + position each surviving child along the main axis.
        var cursor = axis == Axis.Vertical ? inner.Y : inner.X;

        // The stretch of the main axis a SCROLLED stack arranges its children in: the viewport, and a viewport's extent
        // of margin on each side. Only read when the stack scrolls; a stack that does not arranges every child.
        var arrangeFrom = T.Zero;
        var arrangeTo = T.Zero;

        if (scroll is not null)
        {
            // What the controller cannot work out from an atom of one surface unit: how far a wheel notch
            // should go (a ROW, as WheelStepAtoms means on a list that counts rows, not a pixel), and the
            // padding a row brought into view by the keyboard should clear.
            var linePx = includedCount > 0
                ? float.CreateChecked(rows + gap) / includedCount
                : 0f;

            // ...but never so far that one notch moves more than a third of the viewport. One tall child
            // (an Overlay, a Wrap) made the mean pitch the whole content, so a notch moved
            // WheelStepAtoms times the content and a single click went from the top to the bottom. A list
            // of ordinary rows has a pitch well under the cap and is unchanged.
            if (scroll.WheelStepAtoms > 0f)
            {
                var viewportMain = float.CreateChecked(axis == Axis.Vertical ? rect.Height : rect.Width);
                linePx = MathF.Min(linePx, viewportMain / (scroll.WheelStepAtoms * 3f));
            }

            scroll.LineExtentPx = linePx;
            scroll.ContentInsetPx = float.CreateChecked(padStart);

            // Slid, not clipped: Arrange has no surface to clip on, and a cell painter and a pixel painter clip
            // differently, so it is the PAINTER that clips what lands outside the viewport and declines to register
            // what cannot be seen. Arrange still leaves out the children that are nowhere near it. A long list
            // (pilot's chat is 300 rows and more) was laid out in full every frame for the sake of the few rows
            // shown, so a child is arranged only when it touches the viewport widened by a viewport's extent on
            // each side; the rest are stepped over by the main extent already resolved above, which the scroll
            // extent counted, so the rows after them land where they always did.
            //
            // The margin is what the keyboard needs, and it is a viewport and not a row because it is a distance in
            // surface units that holds for rows of any height. A row the paint clips out is still a row of its list
            // that the arrows can step onto (MoveListCursor, ListCursor.Step), and the step lands on the nearest
            // ARRANGED row: stepping off the last row in view needs the next one to have been arranged, and the
            // reveal that follows scrolls it into view, so the margin refills as the list is walked.
            cursor -= T.CreateTruncating(scroll.Offset * atom);

            var viewStart = axis == Axis.Vertical ? rect.Y : rect.X;
            var viewExtent = axis == Axis.Vertical ? rect.Height : rect.Width;
            arrangeFrom = viewStart - viewExtent;
            arrangeTo = viewStart + viewExtent + viewExtent;
        }

        for (var i = 0; i < n; i++)
        {
            if (!included[i])
            {
                continue;
            }

            // Out of reach of the viewport and its margin: only the cursor moves. No cross extent is worked out for it,
            // since nothing about it is placed, and none of its subtree is arranged.
            if (scroll is not null && (cursor + mains[i] < arrangeFrom || cursor > arrangeTo))
            {
                cursor += mains[i] + gap;
                continue;
            }

            var crossForm = FormAt(children[i], CrossAxis(axis), mains[i], crossAvail, ctx);
            var crossSizing = SizingOn(CrossAxis(axis), crossForm);
            var cross = crossSizing.Kind switch
            {
                SizeKind.Fixed => Extent(ctx, crossForm, crossSizing.Value, CrossAxis(axis), ExtentKind.Fixed),
                SizeKind.Star when !crossSizing.UpToContent => crossAvail,     // stretch to fill cross axis
                // Auto, and a content-capped Star: its content at the main extent it was given, never more than the
                // axis holds. Measured at the stack's whole main, a wrapping text asked for fewer lines than it takes.
                // The resolve already measured it at the whole main; when that is the main it was given, that is the answer.
                _ => Min(crossAvail, CrossOf(axis, measured?[i] is { } known && MainOf(axis, known) == mains[i]
                    ? known
                    : Measure(children[i], Compose(axis, mains[i], crossAvail), ctx))),
            };
            cross = Clamp(cross, crossSizing, ctx, CrossAxis(axis));

            // Cross-axis placement. A Star child already fills the axis, so its offset is zero whatever the
            // alignment says; everything else is nudged by the slack. The engine owns this because it is the
            // only party that knows both extents -- a call site computing it needs the parent's inner size,
            // which is exactly the arithmetic the layout pass exists to remove.
            var slack = crossAvail - cross;
            var crossOffset = stack.CrossAlign switch
            {
                CrossAlign.Center => slack / (T.One + T.One),
                CrossAlign.End => slack,
                _ => T.Zero,
            };
            if (crossOffset < T.Zero)
            {
                crossOffset = T.Zero;
            }

            var childRect = axis == Axis.Vertical
                ? new Rect<T>(inner.X + crossOffset, cursor, cross, mains[i])
                : new Rect<T>(cursor, inner.Y + crossOffset, mains[i], cross);
            ArrangeNode(children[i], childRect, ctx, output, depth);

            cursor += mains[i] + gap;
        }
    }

    /// <summary>
    /// Decides which <see cref="Node.Separator"/> children are drawn, given which of the others survived the
    /// collapse. A separator is kept only between two surviving non-separators, and only one of a run, so a
    /// dropped column takes ONE gap with it (and the first or last column's single neighbour gap), as a stack's
    /// own <c>Gap</c> does. Non-separator flags are untouched. Returns the number of included children.
    /// </summary>
    private static int ApplySeparators(ImmutableArray<Node> children, bool[] included, int includedCount)
    {
        var any = false;
        for (var i = 0; i < children.Length; i++)
        {
            if (children[i].Separator)
            {
                any = true;
                break;
            }
        }

        if (!any)
        {
            return includedCount;
        }

        var lastReal = -1;
        for (var i = children.Length - 1; i >= 0; i--)
        {
            if (!children[i].Separator && included[i])
            {
                lastReal = i;
                break;
            }
        }

        var seenReal = false;
        var previousWasSeparator = false;
        var count = 0;
        for (var i = 0; i < children.Length; i++)
        {
            if (children[i].Separator)
            {
                var keep = seenReal && i < lastReal && !previousWasSeparator;
                included[i] = keep;
                previousWasSeparator = keep || previousWasSeparator;
            }
            else if (included[i])
            {
                seenReal = true;
                previousWasSeparator = false;
            }

            if (included[i])
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>
    /// Passes 1+2 of the stack arrange over the non-collapsed subset: Fixed mains resolve directly and
    /// Auto mains measure (clamped), then Star children split the leftover by weight with their Min/Max
    /// clamps honoured (<see cref="DistributeStars"/>). Content-capped Stars
    /// (<see cref="Sizing.UpToContent"/>) are served first, out of what the plain Stars' floors leave
    /// (<see cref="DistributeContentCappedStars"/>), and the plain Stars share whatever they do not take.
    /// When <paramref name="measured"/> is given, the measure taken at <paramref name="availSize"/> of each Auto and
    /// content-capped child is left in it, so a caller that needs that measure again reads it instead of repeating it:
    /// a repeat recurses into the child's whole subtree, and nested stacks made that exponential.
    /// </summary>
    private static void ResolveStackMains<T>(ImmutableArray<Node> children, bool[] included, int includedCount,
        Axis axis, T mainAvail, T gap, Size<T> availSize, IMeasureContext<T> ctx, T[] mains,
        Size<T>?[]? measured = null) where T : INumber<T>
    {
        var n = children.Length;
        var starIndices = new List<int>();
        var starWeights = new List<float>();
        List<int>? cappedIndices = null;
        List<float>? cappedWeights = null;
        List<T>? cappedContent = null;
        var usedMain = T.Zero;
        var forms = MainForms(children, axis, availSize, ctx);
        for (var i = 0; i < n; i++)
        {
            if (!included[i])
            {
                mains[i] = T.Zero;
                continue;
            }

            var sizing = SizingOn(axis, forms[i]);
            if (sizing.IsStar && sizing.UpToContent)
            {
                // Its cap is what an Auto child here would get: the measure, Min/Max clamps included.
                (cappedIndices ??= []).Add(i);
                (cappedWeights ??= []).Add(sizing.Value);
                var contentSize = Measure(children[i], availSize, ctx);
                if (measured is not null)
                {
                    measured[i] = contentSize;
                }

                (cappedContent ??= []).Add(Clamp(MainOf(axis, contentSize), sizing, ctx, axis));
                continue;
            }

            if (sizing.IsStar)
            {
                starIndices.Add(i);
                starWeights.Add(sizing.Value);
                continue;
            }

            T size;
            if (sizing.IsFixed)
            {
                size = Extent(ctx, forms[i], sizing.Value, axis, ExtentKind.Fixed);
            }
            else
            {
                var autoSize = Measure(children[i], availSize, ctx);
                if (measured is not null)
                {
                    measured[i] = autoSize;
                }

                size = Clamp(MainOf(axis, autoSize), sizing, ctx, axis);
            }

            mains[i] = size;
            usedMain += size;
        }

        if (starIndices.Count == 0 && cappedIndices is null)
        {
            return;
        }

        var gaps = gap * T.CreateChecked(Math.Max(0, includedCount - 1));
        var leftover = Max(T.Zero, mainAvail - usedMain - gaps);

        if (cappedIndices is not null)
        {
            // The plain Stars' floors are theirs whatever happens, so they come off the top; the
            // content-capped Stars are served from the rest, and what they leave goes to the plain Stars.
            var plainFloors = T.Zero;
            foreach (var i in starIndices)
            {
                var min = SizingOn(axis, forms[i]).Min;
                if (min > 0f)
                {
                    plainFloors += ToSurfaceOn(ctx, min, axis);
                }
            }

            var taken = DistributeContentCappedStars(Max(T.Zero, leftover - plainFloors), forms, axis,
                cappedIndices, cappedWeights!, cappedContent!, ctx, mains);
            leftover = Max(T.Zero, leftover - taken);
        }

        if (starIndices.Count > 0)
        {
            DistributeStars(leftover, forms, axis, starIndices, starWeights, ctx, mains);
        }
    }

    /// <summary>
    /// Splits <paramref name="pool"/> among the content-capped Stars by weight, each held to
    /// [its <see cref="Sizing.Min"/>, its <paramref name="content"/>], and returns what they took. With room
    /// every one sits at its content and the surplus is left for the caller; short, they shrink by weight and
    /// the one whose share exceeds its content hands the excess back to the others (water-filling). Each pass
    /// freezes only the violators on the side of the net violation -- floors when the shares undershoot, caps
    /// when they overshoot -- so freezing one never invalidates another, and each pass freezes at least one
    /// Star: at most count passes. Floors that do not fit hold and overflow, as a min-clamped Star does.
    /// </summary>
    private static T DistributeContentCappedStars<T>(T pool, ImmutableArray<Node> forms, Axis axis,
        List<int> indices, List<float> weights, List<T> content, IMeasureContext<T> ctx, T[] mains)
        where T : INumber<T>
    {
        var count = indices.Count;
        var floors = new T[count];
        for (var s = 0; s < count; s++)
        {
            var min = SizingOn(axis, forms[indices[s]]).Min;
            // A floor above the content is the content: Min/Max were already applied to the measure.
            floors[s] = min > 0f ? Min(ToSurfaceOn(ctx, min, axis), content[s]) : T.Zero;
        }

        var frozen = new bool[count];
        var remaining = pool;
        var taken = T.Zero;
        var activeSlots = new List<int>(count);
        var activeWeights = new List<float>(count);
        while (true)
        {
            activeSlots.Clear();
            activeWeights.Clear();
            for (var s = 0; s < count; s++)
            {
                if (!frozen[s])
                {
                    activeSlots.Add(s);
                    activeWeights.Add(weights[s]);
                }
            }

            if (activeSlots.Count == 0)
            {
                return taken;
            }

            var shares = DistributeByWeight(remaining, activeWeights);
            var net = T.Zero;
            for (var a = 0; a < activeSlots.Count; a++)
            {
                var s = activeSlots[a];
                net += Min(Max(shares[a], floors[s]), content[s]) - shares[a];
            }

            if (net == T.Zero)
            {
                // Nothing to give back or claw back: every share stands, clamped (a tie of a floor and a
                // cap violation cancelling out freezes both at their bounds, which is also exact).
                for (var a = 0; a < activeSlots.Count; a++)
                {
                    var s = activeSlots[a];
                    var main = Min(Max(shares[a], floors[s]), content[s]);
                    mains[indices[s]] = main;
                    taken += main;
                }

                return taken;
            }

            for (var a = 0; a < activeSlots.Count; a++)
            {
                var s = activeSlots[a];
                var violates = net > T.Zero ? shares[a] < floors[s] : shares[a] > content[s];
                if (violates)
                {
                    var main = net > T.Zero ? floors[s] : content[s];
                    mains[indices[s]] = main;
                    frozen[s] = true;
                    taken += main;
                    remaining = Max(T.Zero, remaining - main);
                }
            }
        }
    }

    /// <summary>
    /// Splits <paramref name="leftover"/> among the Star children. Unclamped stars go through the exact
    /// <see cref="DistributeByWeight"/> split; when any star carries a Min/Max clamp, violators freeze at
    /// their bound and the remaining space redistributes among the rest -- so a capped star's surplus flows
    /// to its siblings, and a min-clamped star holds its floor even when that overflows the container
    /// (visible overflow beats invisible zero-extent content). When every star has frozen and space is still
    /// left, it goes to the stars frozen at their floor, up to their Max: they were frozen in a pass that also
    /// capped their siblings, and what the caps gave back would otherwise reach no one.
    /// </summary>
    /// <remarks>
    /// Not CSS flexbox's rule (freeze only the winning kind per pass), on purpose: that one, in 11.58.6221, let a
    /// floor freeze first and split what was left among capped stars below their caps, so a table's optional
    /// columns (stars capped at their width, collapsing below it) dropped where they used to keep their width.
    /// Freezing every violator keeps a capped star at its cap; only the space nobody was given moves.
    /// </remarks>
    private static void DistributeStars<T>(T leftover, ImmutableArray<Node> forms, Axis axis,
        List<int> starIndices, List<float> starWeights, IMeasureContext<T> ctx, T[] mains) where T : INumber<T>
    {
        var count = starIndices.Count;
        var anyClamp = false;
        for (var s = 0; s < count; s++)
        {
            if (SizingOn(axis, forms[starIndices[s]]).HasClamp)
            {
                anyClamp = true;
                break;
            }
        }

        if (!anyClamp)
        {
            var shares = DistributeByWeight(leftover, starWeights);
            for (var s = 0; s < count; s++)
            {
                mains[starIndices[s]] = shares[s];
            }

            return;
        }

        // Iterative freeze: distribute over the active subset, pin every clamp violator at its bound,
        // then redistribute what is left among the rest. Each pass freezes >= 1 star, so <= count passes.
        var frozen = new bool[count];
        var atFloor = new bool[count];
        var remaining = leftover;
        var activeSlots = new List<int>(count);
        var activeWeights = new List<float>(count);
        while (true)
        {
            activeSlots.Clear();
            activeWeights.Clear();
            for (var s = 0; s < count; s++)
            {
                if (!frozen[s])
                {
                    activeSlots.Add(s);
                    activeWeights.Add(starWeights[s]);
                }
            }

            if (activeSlots.Count == 0)
            {
                GiveLeftoverToFloors(remaining, forms, axis, starIndices, starWeights, atFloor, ctx, mains);
                return;
            }

            var shares = DistributeByWeight(remaining, activeWeights);
            var anyFrozen = false;
            for (var a = 0; a < activeSlots.Count; a++)
            {
                var s = activeSlots[a];
                var clamped = Clamp(shares[a], SizingOn(axis, forms[starIndices[s]]), ctx, axis);
                if (clamped != shares[a])
                {
                    mains[starIndices[s]] = clamped;
                    frozen[s] = true;
                    atFloor[s] = clamped > shares[a];
                    remaining = Max(T.Zero, remaining - clamped);
                    anyFrozen = true;
                }
            }

            if (!anyFrozen)
            {
                for (var a = 0; a < activeSlots.Count; a++)
                {
                    mains[starIndices[activeSlots[a]]] = shares[a];
                }

                return;
            }
        }
    }

    // Every star has frozen and space is left: what the caps gave back goes to the stars frozen at their floor, by
    // weight, each held to its Max (a star at its Max takes no more, and what it leaves goes round the others).
    private static void GiveLeftoverToFloors<T>(T remaining, ImmutableArray<Node> forms, Axis axis,
        List<int> starIndices, List<float> starWeights, bool[] atFloor, IMeasureContext<T> ctx, T[] mains) where T : INumber<T>
    {
        var growing = new List<int>();
        for (var s = 0; s < atFloor.Length; s++)
        {
            if (atFloor[s])
            {
                growing.Add(s);
            }
        }

        while (remaining > T.Zero && growing.Count > 0)
        {
            var weights = new List<float>(growing.Count);
            foreach (var s in growing)
            {
                weights.Add(starWeights[s]);
            }

            var shares = DistributeByWeight(remaining, weights);
            var capped = new List<int>();
            for (var g = 0; g < growing.Count; g++)
            {
                var index = starIndices[growing[g]];
                var grown = mains[index] + shares[g];
                var held = Clamp(grown, SizingOn(axis, forms[index]), ctx, axis);
                remaining -= held - mains[index];
                mains[index] = held;
                if (held < grown)
                {
                    capped.Add(growing[g]);
                }
            }

            if (capped.Count == 0)
            {
                return;
            }

            growing.RemoveAll(capped.Contains);
        }
    }

    private static void ArrangeDock<T>(Node.Dock dock, Rect<T> inner, IMeasureContext<T> ctx,
        ImmutableArray<ArrangedNode<T>>.Builder output, int depth) where T : INumber<T>
    {
        var layout = new DockLayout<T>(inner);
        foreach (var dc in dock.Docked)
        {
            var remaining = layout.Fill();
            var alongAxis = dc.Side is DockSide.Top or DockSide.Bottom; // vertical strip => measure height

            var stripAxis = alongAxis ? Axis.Vertical : Axis.Horizontal;

            T size;
            if (dc.Size.IsFixed)
            {
                size = Extent(ctx, dc.Child, dc.Size.Value, stripAxis, ExtentKind.Fixed);
            }
            else
            {
                // Auto (or Star, which a dock strip treats as Auto): measure along the dock axis,
                // honouring the strip Sizing's own Min/Max clamps.
                var measured = Measure(dc.Child, new Size<T>(remaining.Width, remaining.Height), ctx);
                size = Clamp(alongAxis ? measured.Height : measured.Width, dc.Size, ctx, stripAxis);
            }

            var r = layout.Dock(ToDockStyle(dc.Side), size);
            ArrangeNode(dc.Child, r, ctx, output, depth);
        }

        ArrangeNode(dock.Fill, layout.Fill(), ctx, output, depth);
    }

    private static void ArrangeGrid<T>(Node.Grid grid, Rect<T> inner, IMeasureContext<T> ctx,
        ImmutableArray<ArrangedNode<T>>.Builder output, int depth) where T : INumber<T>
    {
        var columns = grid.Columns;
        var cells = grid.Cells;
        if (columns <= 0 || cells.Length == 0)
        {
            return;
        }

        var rows = (cells.Length + columns - 1) / columns;
        var colGap = ctx.ToSurfaceX(grid.ColumnGap);
        var rowGap = ctx.ToSurfaceY(grid.RowGap);
        var totalColGap = colGap * T.CreateChecked(Math.Max(0, columns - 1));
        var totalRowGap = rowGap * T.CreateChecked(Math.Max(0, rows - 1));

        // Columns: an even split (the remainder distributed so cells exactly tile the width), or each
        // column's own sizing where the grid states one.
        var colWidths = GridColumnWidths(grid, columns, rows,
            Max(T.Zero, inner.Width - totalColGap), inner.Height, ctx);

        // Rows: an even split of the height by default, or each row's own content height with AutoRows. The
        // content case measures against the COLUMN width, not the whole inner width, so a cell that wraps or
        // grows as it narrows reports the height it will actually be arranged at.
        var rowHeights = grid.AutoRows
            ? AutoRowHeights(grid, columns, rows, colWidths, inner.Height, ctx)
            : DistributeByWeight(Max(T.Zero, inner.Height - totalRowGap), EqualWeights(rows));

        for (var idx = 0; idx < cells.Length; idx++)
        {
            var col = idx % columns;
            var row = idx / columns;

            var x = inner.X;
            for (var k = 0; k < col; k++)
            {
                x += colWidths[k] + colGap;
            }

            var y = inner.Y;
            for (var k = 0; k < row; k++)
            {
                y += rowHeights[k] + rowGap;
            }

            ArrangeNode(cells[idx], new Rect<T>(x, y, colWidths[col], rowHeights[row]), ctx, output, depth);
        }
    }

    private static void ArrangeWrap<T>(Node.Wrap wrap, Rect<T> inner, IMeasureContext<T> ctx,
        ImmutableArray<ArrangedNode<T>>.Builder output, int depth) where T : INumber<T>
    {
        var children = wrap.Children;
        var n = children.Length;
        var trailing = wrap.FirstLineTrailing;
        if (n == 0 && trailing is null)
        {
            return;
        }

        // ArrangeNode added the wrap's own entry just before calling here.
        var wrapIndex = output.Count - 1;
        var axis = wrap.Axis;
        var gap = ToSurfaceOn(ctx, wrap.Gap, axis);
        var lineGap = ToSurfaceOn(ctx, wrap.LineGap, CrossAxis(axis));
        var availSize = new Size<T>(inner.Width, inner.Height);
        var mainAvail = MainOf(axis, availSize);
        // The first line alone stops short, so a run can flow BENEATH a corner item and still use the
        // whole extent once it has. The measured trailing node takes its main extent and the gap before
        // it off the first line's item room. That room is clamped at zero: a reserve or trailing node wider
        // than the container would otherwise make the limit negative and push every child onto line two.
        var (trailMain, trailCross) = trailing is null
            ? (T.Zero, T.Zero)
            : ResolveWrapChild(trailing, axis, availSize, ctx);
        var firstLineAvail = Max(T.Zero, mainAvail - ToSurfaceOn(ctx, wrap.FirstLineReserve, axis)
            - (trailing is null ? T.Zero : trailMain + gap));

        // Resolve every child's main + natural cross extent up front (see ResolveWrapChild).
        var childMains = new T[n];
        var childCrosses = new T[n];
        var clamped = new Node?[n];
        for (var i = 0; i < n; i++)
        {
            (childMains[i], childCrosses[i]) = ResolveWrapChild(children[i], axis, availSize, ctx);
        }

        // Flush at the inner rect's main end, on the line's cross extent (a Star cross stretches like an item).
        // A node wider than the container starts at the main origin and overflows at the end, never before it.
        void PlaceTrailing(T lineCrossExtent, T crossPos)
        {
            var t = trailing!;
            var tCrossSizing = SizingOn(CrossAxis(axis), FormAt(t, CrossAxis(axis), trailMain, lineCrossExtent, ctx));
            var tc = tCrossSizing.IsStar ? Clamp(lineCrossExtent, tCrossSizing, ctx, CrossAxis(axis)) : trailCross;
            var mainOrigin0 = axis == Axis.Horizontal ? inner.X : inner.Y;
            var mainPos = Max(mainOrigin0, mainOrigin0 + mainAvail - trailMain);
            var r = axis == Axis.Horizontal
                ? new Rect<T>(mainPos, crossPos, trailMain, tc)
                : new Rect<T>(crossPos, mainPos, tc, trailMain);
            ArrangeNode(t, r, ctx, output, depth);
        }

        // Flow line by line: a child that would overflow a non-empty line starts the next one (a child
        // wider than the whole extent gets a line of its own and overflows visibly).
        var lineStart = 0;
        var lineIndex = 0;
        var crossCursor = axis == Axis.Horizontal ? inner.Y : inner.X;
        var lineBars = wrap.LineBar is null ? null : ImmutableArray.CreateBuilder<Rect<T>>();
        var lineJoints = wrap.LineBar is { DividerWidth: > 0f } && axis == Axis.Horizontal ? ImmutableArray.CreateBuilder<Rect<T>>() : null;
        // Narrow rule: when the first item does not fit beside the trailing node, line 1 holds only the
        // trailing node and the items start on line 2. (Without a trailing node the first child always
        // takes line 1, however wide it is.)
        if (trailing is not null && (n == 0 || !Fits(childMains[0], firstLineAvail)))
        {
            PlaceTrailing(trailCross, crossCursor);
            crossCursor += trailCross + lineGap;
            lineIndex = 1;
            if (wrap.MaxLines > 0 && lineIndex >= wrap.MaxLines)
            {
                if (n > 0)
                {
                    output[wrapIndex] = output[wrapIndex] with { Truncated = true };
                }

                return;
            }
        }

        while (lineStart < n)
        {
            var lineEnd = lineStart; // exclusive
            var used = T.Zero;
            var lineCross = lineIndex == 0 ? trailCross : T.Zero;
            var lineAvail = lineIndex == 0 ? firstLineAvail : mainAvail;
            // A leaf cut to the line's room ends its line: nothing is drawn after an ellipsis.
            var lineFull = false;
            while (lineEnd < n && !lineFull)
            {
                // A line never opens with separation: neither the container's gap nor the child's own
                // leading gap applies to the child that starts one.
                var lead = lineEnd == lineStart
                    ? T.Zero
                    : gap + ToSurfaceOn(ctx, children[lineEnd].LeadingGap, axis);
                if (lineEnd == lineStart && wrap.Ellipsis && !Fits(childMains[lineEnd], lineAvail)
                    && children[lineEnd] is Node.Leaf { Content: Content.Text wide } wideLeaf)
                {
                    // A text leaf wider than the whole line it opens ends in an ellipsis at the line's room.
                    var (wideText, wideMain) = EllipsizeWrapText(wide, childMains[lineEnd], lineAvail, axis, ctx);
                    clamped[lineEnd] = wideLeaf with { Content = wide with { Value = wideText, WidthSample = null } };
                    childMains[lineEnd] = wideMain;
                    // Always full, though MeasureWrap tests cut != main: when the cut changed nothing the leaf is still
                    // wider than the line, so used + extra does not fit and already sends the next child to a new line.
                    lineFull = true;
                }

                var extra = lead + childMains[lineEnd];
                if (lineEnd > lineStart && !Fits(used + extra, lineAvail))
                {
                    break;
                }

                used += extra;
                lineCross = Max(lineCross, childCrosses[lineEnd]);
                lineEnd++;
            }

            var mainOrigin = axis == Axis.Horizontal ? inner.X : inner.Y;
            var mainCursor = mainOrigin;
            // The cap cuts after this line with children left over: that is where the wrap is truncated.
            var cutHere = wrap.MaxLines > 0 && lineIndex + 1 >= wrap.MaxLines && lineEnd < n;
            if (cutHere)
            {
                output[wrapIndex] = output[wrapIndex] with { Truncated = true };
            }

            var barMainStart = T.Zero;
            var barMainEnd = T.Zero;
            for (var i = lineStart; i < lineEnd; i++)
            {
                // A Star cross stretches to the line's extent; everything else keeps its natural cross.
                var crossSizing = SizingOn(CrossAxis(axis), FormAt(children[i], CrossAxis(axis), childMains[i], lineCross, ctx));
                var cross = crossSizing.IsStar ? Clamp(lineCross, crossSizing, ctx, CrossAxis(axis)) : childCrosses[i];
                var child = clamped[i] ?? children[i];
                var childMain = childMains[i];
                if (clamped[i] is null && cutHere && wrap.Ellipsis && i == lineEnd - 1 && child is Node.Leaf { Content: Content.Text text } leaf)
                {
                    var room = mainOrigin + lineAvail - mainCursor;
                    var (cutText, cutMain) = EllipsizeWrapText(text, childMain, room, axis, ctx);
                    child = leaf with { Content = text with { Value = cutText, WidthSample = null } };
                    childMain = cutMain;
                }

                var childRect = axis == Axis.Horizontal
                    ? new Rect<T>(mainCursor, crossCursor, childMain, cross)
                    : new Rect<T>(crossCursor, mainCursor, cross, childMain);
                ArrangeNode(child, childRect, ctx, output, depth);
                if (i == lineStart)
                {
                    barMainStart = mainCursor;
                }
                else
                {
                    lineJoints?.Add(new Rect<T>(barMainEnd, crossCursor, T.Zero, lineCross));
                }

                barMainEnd = mainCursor + childMain;
                mainCursor += childMains[i] + gap;
                if (i + 1 < lineEnd)
                {
                    mainCursor += ToSurfaceOn(ctx, children[i + 1].LeadingGap, axis);
                }
            }

            if (lineIndex == 0 && trailing is not null)
            {
                PlaceTrailing(lineCross, crossCursor);
            }

            lineBars?.Add(axis == Axis.Horizontal
                ? new Rect<T>(barMainStart, crossCursor, barMainEnd - barMainStart, lineCross)
                : new Rect<T>(crossCursor, barMainStart, lineCross, barMainEnd - barMainStart));
            crossCursor += lineCross + lineGap;
            lineStart = lineEnd;
            lineIndex++;

            // Out of lines. Everything after this point is dropped -- not arranged, so not painted and
            // not registered, which is the difference between an absent control and one that is
            // invisible but still eating the clicks aimed at what covers it.
            if (wrap.MaxLines > 0 && lineIndex >= wrap.MaxLines)
            {
                break;
            }
        }

        if (lineBars is { Count: > 0 })
        {
            output[wrapIndex] = output[wrapIndex] with
            {
                Lines = new WrapLines<T>(lineBars.ToImmutable(),
                    lineJoints is { Count: > 0 } ? lineJoints.ToImmutable() : default),
            };
        }
    }

    /// <summary>
    /// The text of a capped wrap's last kept leaf with its tail replaced by an ellipsis, and the main extent
    /// the leaf then takes. Cuts characters from the end until the run (plus whatever the leaf adds around its
    /// text, such as padding) fits <paramref name="room"/>; when even the bare ellipsis does not, it is the
    /// bare ellipsis.
    /// </summary>
    private static (string Text, T Main) EllipsizeWrapText<T>(Content.Text text, T oldMain, T room, Axis axis,
        IMeasureContext<T> ctx) where T : INumber<T>
    {
        var value = text.Value.TrimEnd();
        var oldText = ctx.MeasureText((text.WidthSample ?? text.Value).AsSpan(), text.FontSize, text.Face, text.Weight);
        var overhead = oldMain - MainOf(axis, oldText);
        string Cut(int len) => string.Concat(value.AsSpan(0, len), "…");
        T MainFor(int len) => MainOf(axis, ctx.MeasureText(Cut(len).AsSpan(), text.FontSize, text.Face, text.Weight)) + overhead;

        var kept = TextFit.LongestFit(value.Length, len => MainFor(len) <= room);
        return (Cut(kept), MainFor(kept));
    }

    // --- Measure helpers ---

    private static Size<T> MeasureContent<T>(Content content, IMeasureContext<T> ctx) where T : INumber<T>
        => content switch
        {
            Content.Text text => ctx.MeasureText((text.WidthSample ?? text.Value).AsSpan(), text.FontSize, text.Face, text.Weight),
            Content.Box box => new Size<T>(ctx.ToSurfaceX(box.Width), ctx.ToSurfaceY(box.Height)),
            // Square in DESIGN units, so it converts per axis like a Box rather than measuring as text --
            // an icon has no glyph metrics to ask about, and on a cell surface a per-axis conversion is what
            // turns one design square into the cell it actually occupies.
            // On a cell grid a pictogram paints in one cell row (ExtentFacts counts it as one line), so its height never exceeds one row:
            // under a 1 x 1 unit context (Console.Lib's CellAuthored) a 12-unit icon would otherwise be a 12-row square (#386).
            Content.Icon icon => new Size<T>(ctx.ToSurfaceX(icon.Size), ctx.IsCellGrid ? T.Min(ctx.ToSurfaceY(icon.Size), T.One) : ctx.ToSurfaceY(icon.Size)),
            Content.Image image => new Size<T>(ctx.ToSurfaceX(image.Source.Width), ctx.ToSurfaceY(image.Source.Height)),
            Content.TextInput field => MeasureTextInput(field, ctx),
            // Zero-width intrinsic: a slider has no content to size itself from, unlike Box/Icon, which is
            // exactly why Builder.Slider sets Star width rather than leaving the node-level Auto default.
            // Height alone carries an intrinsic, so a slider placed with no row height still occupies the
            // track it draws instead of collapsing to nothing.
            Content.Slider => new Size<T>(T.Zero, ctx.ToSurfaceY(Content.Slider.TrackHeight)),
            Content.Fill fill => new Size<T>(ctx.ToSurfaceX(fill.MinWidth), ctx.ToSurfaceY(fill.MinHeight)),
            _ => Size<T>.Zero,
        };

    /// <summary>
    /// A field's intrinsic size: room for its width sample BETWEEN the two insets the renderer leaves, one
    /// line tall.
    /// <para>
    /// The sample is <see cref="Content.TextInput.WidthSample"/> or the placeholder, deliberately never the
    /// live text -- see that property for why. Height is the measured line and nothing more, so the field is
    /// exactly one line box tall on a pixel surface (the context measures text to its face's line box, not
    /// its ink) and exactly one row on a cell one; a field wanting breathing room takes it from its row's
    /// height, which is where every real call site sets it.
    /// </para>
    /// </summary>
    private static Size<T> MeasureTextInput<T>(Content.TextInput field, IMeasureContext<T> ctx)
        where T : INumber<T>
    {
        var sample = field.WidthSample ?? field.State.Placeholder;
        var text = MeasureFieldText(ctx, sample.AsSpan(), field.FontSize);
        var insets = ctx.ToSurfaceX(
            TextInputRenderer.HorizontalPadding(field.FontSize) * 2f
            + TextInputRenderer.LeadingRoom(field.FontSize, field.LeadingIcon is not null));
        return new Size<T>(text.Width + insets, text.Height);
    }

    /// <summary>
    /// A text input's or editor's text measure: they draw and wrap in the text face alone, so a context that can split a
    /// run across an emoji face (<see cref="IOneFaceMeasure"/>) is asked not to.
    /// </summary>
    private static Size<T> MeasureFieldText<T>(IMeasureContext<T> ctx, ReadOnlySpan<char> text, float fontSize)
        where T : INumber<T>
    {
        if (ctx is IOneFaceMeasure one)
        {
            var size = one.MeasureTextInTextFace(text, fontSize);
            return new Size<T>(T.CreateChecked(size.Width), T.CreateChecked(size.Height));
        }
        return ctx.MeasureText(text, fontSize);
    }

    /// <summary>
    /// A multi-line editor's intrinsic size: the width a field has (room for its sample between the insets), and a
    /// height of as many wrapped lines as the text takes at the width it is offered, within the state's min and
    /// max, plus the vertical padding. Grow, then scroll.
    /// <para>
    /// The wrap width is the node's own when it is fixed, else the room <paramref name="available"/> offers -- the
    /// best the measure pass knows before the parent has decided. A parent that then arranges the box narrower
    /// than that wraps to more lines than were measured, and the box scrolls inside the height it was given
    /// rather than overflowing it. An empty box measures its placeholder, so focusing it (which hides the
    /// placeholder) does not change its height under the pointer.
    /// </para>
    /// </summary>
    private static Size<T> MeasureTextEditor<T>(Content.TextEditor editor, Node node, Size<T> available, IMeasureContext<T> ctx)
        where T : INumber<T>
    {
        var state = editor.State;
        var fontSize = editor.FontSize;
        var sample = MeasureFieldText(ctx, (editor.WidthSample ?? state.Placeholder).AsSpan(), fontSize);
        // The paint insets by WHOLE pixels (the paddings are truncated there), so the measure truncates the same
        // way: a fractional inset here wraps to a width the paint does not have, and the box comes out a line off.
        var insetX = ctx.ToSurfaceX(TextEditorRenderer.HorizontalPadding(fontSize));
        var insetY = ctx.ToSurfaceY(TextEditorRenderer.VerticalPadding(fontSize));
        insetX = T.CreateChecked(MathF.Floor(float.CreateChecked(insetX))) * T.CreateChecked(2);
        insetY = T.CreateChecked(MathF.Floor(float.CreateChecked(insetY))) * T.CreateChecked(2);

        // One line is what the context says a line is tall; every line of the box is that tall.
        var line = MeasureFieldText(ctx, "Ag".AsSpan(), fontSize).Height;
        var lineHeight = float.CreateChecked(line);
        var width = node.Width.IsFixed ? Extent(ctx, node, node.Width.Value, Axis.Horizontal, ExtentKind.Fixed) : available.Width;
        var wrapWidth = float.CreateChecked(width - insetX);

        var lines = 1;
        if (lineHeight > 0f)
        {
            // The buffer itself, not its string: a large document is laid out lazily, so a box bounded by MaxLines wraps at
            // most that many lines here, whatever the document's length.
            TextMeasure measure = span => float.CreateChecked(MeasureFieldText(ctx, span, fontSize).Width);
            var layout = state.Buffer.Length > 0
                ? new TextEditorLayout(state.Buffer, wrapWidth, measure, lineHeight)
                : new TextEditorLayout(state.Placeholder, wrapWidth, measure, lineHeight);
            lines = layout.VisibleLines(state.MinLines, state.MaxLines);
        }

        // Whole pixels tall, rounded up, so the paint's text area (the box less its integer paddings) holds every
        // line the measure counted instead of coming up a fraction short and growing a scroll thumb.
        var height = float.CreateChecked(T.CreateChecked(lines) * line + insetY);
        return new Size<T>(sample.Width + insetX, T.CreateChecked(MathF.Ceiling(height)));
    }

    private static Size<T> MeasureStack<T>(Node.Stack stack, Size<T> available, IMeasureContext<T> ctx)
        where T : INumber<T>
    {
        var axis = stack.Axis;
        var n = stack.Children.Length;
        var main = T.Zero;
        var cross = T.Zero;

        // The main extent each child will be GIVEN at arrange, resolved as the arrange does, so a child's cross
        // extent is measured at that and not at the stack's whole main. Measured at the whole, a wrapping text
        // beside a fixed label in a row asked for the height of the lines it would take at the row's full width,
        // fewer than it took in its column, and its last line was drawn over the row below (pilot's chat, SE1,
        // 2026-10-28). Collapse thresholds are left out: a collapsed sibling only widens the others.
        // Each child is measured once where it can be: the resolve measures Auto and content-capped children at the whole
        // main (to learn their main), and that measure is kept; a child given exactly that main needs no second one.
        if (stack.Scroll is { } scroll && KeepFor(scroll, stack.Children, axis, ctx) is { } keep)
        {
            // A scrolled stack of self-contained rows keeps what each contributes, so a parent that measures it every
            // frame asks about the rows whose node changed only (#338).
            var pass = keep.Measure;
            pass.Bind(n, available, ctx.MeasureKey!, axis, measuring: true);
            ResolveKept(stack.Children, axis, available, ctx, pass, forMeasure: true);
            for (var i = 0; i < n; i++)
            {
                main += pass.MeasureMain[i];
                cross = Max(cross, pass.MeasureCross[i]);
            }

            return Compose(axis, main + ToSurfaceOn(ctx, stack.Gap, axis) * T.CreateChecked(Math.Max(0, n - 1)), cross);
        }

        var mains = new T[n];
        var measured = new Size<T>?[n];
        if (n > 0)
        {
            var included = new bool[n];
            Array.Fill(included, true);
            ResolveStackMains(stack.Children, included, n, axis, MainOf(axis, available),
                ToSurfaceOn(ctx, stack.Gap, axis), available, ctx, mains, measured);
        }

        for (var i = 0; i < n; i++)
        {
            var child = stack.Children[i];
            var size = measured[i] is { } known && MainOf(axis, known) == mains[i]
                ? known
                : Measure(child, Compose(axis, mains[i], CrossOf(axis, available)), ctx);

            // Star main contributes nothing to the natural size — it only claims leftover at arrange time.
            // A content-capped Star does: its content is the size it asks for while there is room.
            var mainSizing = SizingOn(axis, MainForm(child, axis, available, ctx));
            if (!mainSizing.IsStar || mainSizing.UpToContent)
            {
                main += MainOf(axis, measured[i] ?? size);
            }

            cross = Max(cross, CrossOf(axis, size));
        }

        main += ToSurfaceOn(ctx, stack.Gap, axis) * T.CreateChecked(Math.Max(0, n - 1));
        return Compose(axis, main, cross);
    }

    /// <summary>
    /// Each row's height taken from its own tallest cell (<see cref="Node.Grid.AutoRows"/>). A cell whose
    /// height is <c>Star</c> has no intrinsic height of its own, so it contributes nothing and a row of only
    /// Star cells collapses to zero -- Star means "share what the parent gives me", which in a content-sized
    /// row is nothing. Give such a cell a Fixed height, or leave AutoRows off.
    /// </summary>
    /// <summary>
    /// The width of each column, shared by <see cref="ArrangeGrid"/> and <see cref="MeasureGrid"/> so the
    /// two can never disagree about where a column starts.
    /// </summary>
    /// <remarks>
    /// <para>
    /// With no <see cref="Node.Grid.ColumnSizing"/> this is the even split the grid has always done, down
    /// to the same remainder distribution -- an untouched grid arranges byte-identically.
    /// </para>
    /// <para>
    /// With one: <c>Fixed</c> takes its stated extent, <c>Auto</c> takes its own column's widest cell,
    /// and <c>Star</c> shares what those leave, by weight.
    /// </para>
    /// <para>
    /// An Auto column is measured against the grid's whole available width, exactly as an Auto child of
    /// a <see cref="ArrangeStack"/> is: what is left after its Fixed siblings is not what a cell can be
    /// asked to fit into, only what it will be GIVEN, and the two are different questions. So a column
    /// whose content overruns keeps its content's width and the overrun is visible at the grid's edge --
    /// the same "holds its floor and overflows visibly" the <see cref="Sizing"/> clamps describe, and a
    /// caller who wants a cap states <c>Max</c>. The leftover for the stars is floored at zero, so such a
    /// grid starves them rather than handing one a negative width.
    /// </para>
    /// </remarks>
    private static T[] GridColumnWidths<T>(Node.Grid grid, int columns, int rows, T availableWidth,
        T availableHeight, IMeasureContext<T> ctx) where T : INumber<T>
    {
        var sizing = grid.ColumnSizing;
        if (sizing.IsDefaultOrEmpty)
        {
            return DistributeByWeight(availableWidth, EqualWeights(columns));
        }

        var widths = new T[columns];
        var starWeights = new float[columns];
        var anyStar = false;
        var spent = T.Zero;

        for (var col = 0; col < columns; col++)
        {
            // Columns past the stated ones are Star(1): the common table states its label column and
            // means "the rest" for everything after it.
            var size = col < sizing.Length ? sizing[col] : Sizing.Star();
            switch (size.Kind)
            {
                case SizeKind.Fixed:
                    widths[col] = Clamp(ColumnExtent(ctx, grid, col, columns, size.Value), size, ctx, Axis.Horizontal);
                    spent += widths[col];
                    break;
                case SizeKind.Auto:
                    var widest = T.Zero;
                    for (var row = 0; row < rows; row++)
                    {
                        var idx = row * columns + col;
                        if (idx >= grid.Cells.Length)
                        {
                            break;
                        }
                        widest = Max(widest,
                            Measure(grid.Cells[idx], new Size<T>(availableWidth, availableHeight), ctx).Width);
                    }
                    widths[col] = Clamp(widest, size, ctx, Axis.Horizontal);
                    spent += widths[col];
                    break;
                default:
                    starWeights[col] = size.Value > 0f ? size.Value : 1f;
                    anyStar = true;
                    break;
            }
        }

        if (anyStar)
        {
            var shares = DistributeByWeight(Max(T.Zero, availableWidth - spent), starWeights);
            for (var col = 0; col < columns; col++)
            {
                if (starWeights[col] > 0f)
                {
                    widths[col] = Clamp(shares[col],
                        col < sizing.Length ? sizing[col] : Sizing.Star(), ctx, Axis.Horizontal);
                }
            }
        }

        return widths;
    }

    private static T[] AutoRowHeights<T>(Node.Grid grid, int columns, int rows, T[] colWidths,
        T availableHeight, IMeasureContext<T> ctx) where T : INumber<T>
    {
        var heights = new T[rows];
        for (var idx = 0; idx < grid.Cells.Length; idx++)
        {
            var col = idx % columns;
            var row = idx / columns;
            var cellAvailable = new Size<T>(colWidths[col], availableHeight);
            heights[row] = Max(heights[row], Measure(grid.Cells[idx], cellAvailable, ctx).Height);
        }
        return heights;
    }

    private static Size<T> MeasureGrid<T>(Node.Grid grid, Size<T> available, IMeasureContext<T> ctx)
        where T : INumber<T>
    {
        var columns = grid.Columns;
        if (columns <= 0 || grid.Cells.Length == 0)
        {
            return Size<T>.Zero;
        }

        var rows = (grid.Cells.Length + columns - 1) / columns;
        var colGap = ctx.ToSurfaceX(grid.ColumnGap);
        var rowGap = ctx.ToSurfaceY(grid.RowGap);
        var totalColGap = colGap * T.CreateChecked(Math.Max(0, columns - 1));
        var totalRowGap = rowGap * T.CreateChecked(Math.Max(0, rows - 1));

        if (grid.AutoRows)
        {
            // Intrinsic height = the sum of the rows, so an Auto-height grid in a stack reports exactly what
            // its content needs and adding a cell adds a row rather than shrinking the existing ones. Rows
            // are measured against the same column widths Arrange will use, so the two agree.
            var colWidths = GridColumnWidths(grid, columns, rows,
                Max(T.Zero, available.Width - totalColGap), available.Height, ctx);
            var rowHeights = AutoRowHeights(grid, columns, rows, colWidths, available.Height, ctx);
            var summed = totalRowGap;
            foreach (var rowHeight in rowHeights)
            {
                summed += rowHeight;
            }
            return new Size<T>(available.Width, summed);
        }

        var maxW = T.Zero;
        var maxH = T.Zero;
        foreach (var cell in grid.Cells)
        {
            var size = Measure(cell, available, ctx);
            maxW = Max(maxW, size.Width);
            maxH = Max(maxH, size.Height);
        }

        // Intrinsic width: the widest cell in every column with an even split, since that is what an even
        // split has to give each of them; the sum of the resolved columns where the grid sizes them, since
        // then they differ and "the widest one, N times" is simply the wrong number.
        var w = totalColGap;
        if (grid.ColumnSizing.IsDefaultOrEmpty)
        {
            w += maxW * T.CreateChecked(columns);
        }
        else
        {
            foreach (var colWidth in GridColumnWidths(grid, columns, rows,
                Max(T.Zero, available.Width - totalColGap), available.Height, ctx))
            {
                w += colWidth;
            }
        }

        var h = maxH * T.CreateChecked(rows) + totalRowGap;
        return new Size<T>(w, h);
    }

    /// <summary>A wrap child's main extent (Fixed explicit; Auto/Star measured -- a Star main is
    /// meaningless in a flow -- with clamps honoured) and its natural cross extent. Shared by
    /// <see cref="ArrangeWrap"/> and <see cref="MeasureWrap"/> so the two can never disagree on
    /// where a line breaks.</summary>
    private static (T Main, T Cross) ResolveWrapChild<T>(Node child, Axis axis, Size<T> available,
        IMeasureContext<T> ctx) where T : INumber<T>
    {
        var measured = Measure(child, available, ctx);
        var mainForm = MainForm(child, axis, available, ctx);
        var mainSizing = SizingOn(axis, mainForm);
        var main = mainSizing.IsFixed
            ? Extent(ctx, mainForm, mainSizing.Value, axis, ExtentKind.Fixed)
            : Clamp(MainOf(axis, measured), mainSizing, ctx, axis);
        var crossForm = FormAt(child, CrossAxis(axis), main, CrossOf(axis, available), ctx);
        var crossSizing = SizingOn(CrossAxis(axis), crossForm);
        var cross = crossSizing.IsFixed
            ? Extent(ctx, crossForm, crossSizing.Value, CrossAxis(axis), ExtentKind.Fixed)
            : Clamp(CrossOf(axis, measured), crossSizing, ctx, CrossAxis(axis));
        return (main, cross);
    }

    /// <summary>The main extent a wrap child takes when it opens a line of room <paramref name="lineAvail"/>: in
    /// an Ellipsis wrap a text leaf wider than that is cut to it (see <see cref="Node.Wrap.Ellipsis"/>), the
    /// same cut <see cref="ArrangeWrap"/> lays out.</summary>
    private static T ClampWrapMain<T>(Node.Wrap wrap, Node child, T main, T lineAvail, Axis axis,
        IMeasureContext<T> ctx) where T : INumber<T>
        => wrap.Ellipsis && !Fits(main, lineAvail) && child is Node.Leaf { Content: Content.Text text }
            ? EllipsizeWrapText(text, main, lineAvail, axis, ctx).Main
            : main;

    private static Size<T> MeasureWrap<T>(Node.Wrap wrap, Size<T> available, IMeasureContext<T> ctx)
        where T : INumber<T>
    {
        var children = wrap.Children;
        var n = children.Length;
        var trailing = wrap.FirstLineTrailing;
        if (n == 0 && trailing is null)
        {
            return Size<T>.Zero;
        }

        var axis = wrap.Axis;
        var gap = ToSurfaceOn(ctx, wrap.Gap, axis);
        var lineGap = ToSurfaceOn(ctx, wrap.LineGap, CrossAxis(axis));
        var mainAvail = MainOf(axis, available);
        var (trailMain, trailCross) = trailing is null
            ? (T.Zero, T.Zero)
            : ResolveWrapChild(trailing, axis, available, ctx);
        var firstLineAvail = Max(T.Zero, mainAvail - ToSurfaceOn(ctx, wrap.FirstLineReserve, axis)
            - (trailing is null ? T.Zero : trailMain + gap));
        if (n == 0)
        {
            return Compose(axis, trailMain, trailCross);
        }

        // Line 1's main: its items, then the gap and the trailing node when there is one.
        T Line1Main(T items, int count) => trailing is null ? items : items + (count > 0 ? gap : T.Zero) + trailMain;

        // Same line flow as ArrangeWrap: intrinsic main = the longest line, intrinsic cross = the sum of
        // line extents -- so an Auto-height wrap grows taller as its container narrows. The first line's
        // reserve is honoured HERE too: a measure that broke lines differently from the arrange would
        // report a box the paint does not fit in, which is the whole class of bug the tree removes.
        var maxLineMain = T.Zero;
        var totalCross = T.Zero;
        var used = T.Zero;
        var lineCross = T.Zero;
        var itemsInLine = 0;
        var lines = 1;
        lineCross = trailCross;
        // Narrow rule, as in ArrangeWrap: line 1 holds only the trailing node, items start on line 2.
        var skipFirst = trailing is not null
            && !Fits(ResolveWrapChild(children[0], axis, available, ctx).Main, firstLineAvail);
        if (skipFirst)
        {
            maxLineMain = trailMain;
            totalCross = trailCross;
            lineCross = T.Zero;
            lines = 2;
        }

        // A leaf cut to its line's room ends that line, as in ArrangeWrap: the next child starts a new one.
        var lineFull = false;
        for (var i = 0; i < n; i++)
        {
            var (main, cross) = ResolveWrapChild(children[i], axis, available, ctx);
            if (itemsInLine == 0)
            {
                var cut = ClampWrapMain(wrap, children[i], main, lines == 1 ? firstLineAvail : mainAvail, axis, ctx);
                lineFull = cut != main;
                main = cut;
            }

            var extra = itemsInLine == 0
                ? main
                : gap + ToSurfaceOn(ctx, children[i].LeadingGap, axis) + main;
            if (itemsInLine > 0 && (lineFull || !Fits(used + extra, lines == 1 ? firstLineAvail : mainAvail)))
            {
                maxLineMain = Max(maxLineMain, lines == 1 ? Line1Main(used, itemsInLine) : used);
                totalCross += lineCross;
                lines++;
                var cutNext = ClampWrapMain(wrap, children[i], main, mainAvail, axis, ctx);
                lineFull = cutNext != main;
                main = cutNext;
                used = main;
                lineCross = cross;
                itemsInLine = 1;
                continue;
            }

            used += extra;
            lineCross = Max(lineCross, cross);
            itemsInLine++;
        }

        maxLineMain = Max(maxLineMain, lines == 1 ? Line1Main(used, itemsInLine) : used);
        // A capped flow reports the box it will actually paint, not the one it would need uncapped --
        // otherwise the caller reserves a band for rows the arrange then drops.
        if (wrap.MaxLines > 0 && lines > wrap.MaxLines)
        {
            lines = wrap.MaxLines;
            totalCross = skipFirst ? trailCross : T.Zero;
            var counted = skipFirst ? 1 : 0;
            var lineTop = skipFirst ? T.Zero : trailCross;
            var inLine = 0;
            var usedInLine = T.Zero;
            var full = false;
            for (var i = 0; i < n && counted < lines; i++)
            {
                var (main, cross) = ResolveWrapChild(children[i], axis, available, ctx);
                if (inLine == 0)
                {
                    var cut = ClampWrapMain(wrap, children[i], main, counted == 0 ? firstLineAvail : mainAvail, axis, ctx);
                    full = cut != main;
                    main = cut;
                }

                var extra = inLine == 0
                    ? main
                    : gap + ToSurfaceOn(ctx, children[i].LeadingGap, axis) + main;
                if (inLine > 0 && (full || !Fits(usedInLine + extra, counted == 0 ? firstLineAvail : mainAvail)))
                {
                    totalCross += lineTop;
                    counted++;
                    var cutNext = ClampWrapMain(wrap, children[i], main, mainAvail, axis, ctx);
                    full = cutNext != main;
                    main = cutNext;
                    usedInLine = main;
                    lineTop = cross;
                    inLine = 1;
                    continue;
                }

                usedInLine += extra;
                lineTop = Max(lineTop, cross);
                inLine++;
            }

            if (counted < lines)
            {
                totalCross += lineTop;
            }

            totalCross += lineGap * T.CreateChecked(lines - 1);
            return Compose(axis, maxLineMain, totalCross);
        }

        totalCross += lineCross + lineGap * T.CreateChecked(lines - 1);
        return Compose(axis, maxLineMain, totalCross);
    }

    // --- Star / even split, exact for both fractional (float) and integral (int) coordinates ---

    /// <summary>
    /// Splits <paramref name="total"/> among <paramref name="weights"/>. Uses cumulative-target rounding so
    /// the parts sum <i>exactly</i> to <paramref name="total"/>: for fractional <typeparamref name="T"/> the
    /// split is exact; for integral <typeparamref name="T"/> the remainder lands deterministically on the
    /// later items (no cells lost or gained).
    /// </summary>
    private static T[] DistributeByWeight<T>(T total, IReadOnlyList<float> weights) where T : INumber<T>
    {
        var count = weights.Count;
        var result = new T[count];
        if (count == 0)
        {
            return result;
        }

        double weightSum = 0;
        for (var i = 0; i < count; i++)
        {
            weightSum += weights[i];
        }

        if (weightSum <= 0)
        {
            return result; // all zero
        }

        var fractional = IsFractional<T>();
        var totalD = double.CreateChecked(total);
        var cumulativeWeight = 0d;
        var assigned = T.Zero;
        for (var i = 0; i < count; i++)
        {
            cumulativeWeight += weights[i];
            var targetD = totalD * cumulativeWeight / weightSum;
            var target = T.CreateChecked(fractional ? targetD : Math.Floor(targetD));
            result[i] = target - assigned;
            assigned = target;
        }

        return result;
    }

    private static float[] EqualWeights(int n)
    {
        var w = new float[n];
        for (var i = 0; i < n; i++)
        {
            w[i] = 1f;
        }

        return w;
    }

    /// <summary>True when <typeparamref name="T"/> can represent sub-unit values (float/double) vs. integral (int).</summary>
    private static bool IsFractional<T>() where T : INumber<T> => T.One / (T.One + T.One) > T.Zero;

    // --- Axis + geometry helpers ---

    /// <summary>
    /// The form a parent reads a child's sizing from: the child's <see cref="Node.CellForm"/> on a cell grid, else the child.
    /// A parent hands a child its extent before the form is swapped in, so it must read the extent of the form that will be drawn.
    /// </summary>
    private static Node SizedForm<T>(Node node, IMeasureContext<T> ctx) where T : INumber<T>
        => node.CellForm is { } cell && ctx.IsCellGrid ? cell : node;

    /// <summary>
    /// The form a parent reads a child's extent on <paramref name="read"/> from. For the HEIGHT that is the form <see cref="TryNarrow"/>
    /// picks at the width the child is given, the one that will be drawn: a bar that wraps onto two rows is as high as both, and read off
    /// its one-row form it was placed as if it were half of it, over the next line (#422). For the width it is <see cref="SizedForm"/>:
    /// the width decides the form, so the form cannot decide the width.
    /// </summary>
    private static Node FormAt<T>(Node node, Axis read, T width, T height, IMeasureContext<T> ctx) where T : INumber<T>
        => read == Axis.Vertical && TryNarrow(node, width, height, ctx, out var form) ? form : SizedForm(node, ctx);

    /// <summary>The form a stack's child is read by along the stack's own axis (<see cref="FormAt"/>): in a column, at the width the column gives it.</summary>
    private static Node MainForm<T>(Node child, Axis axis, Size<T> available, IMeasureContext<T> ctx) where T : INumber<T>
    {
        if (axis != Axis.Vertical || (child.NarrowForm is null && child.CellForm is null))
        {
            return SizedForm(child, ctx);
        }

        var sized = SizedForm(child, ctx);
        var width = sized.Width.IsFixed
            ? Extent(ctx, sized, sized.Width.Value, Axis.Horizontal, ExtentKind.Fixed)
            : Clamp(available.Width, sized.Width, ctx, Axis.Horizontal);
        return FormAt(child, Axis.Vertical, width, available.Height, ctx);
    }

    /// <summary>Every child's <see cref="MainForm"/>; the children themselves, with nothing allocated, where none has another form.</summary>
    private static ImmutableArray<Node> MainForms<T>(ImmutableArray<Node> children, Axis axis, Size<T> available, IMeasureContext<T> ctx) where T : INumber<T>
    {
        ImmutableArray<Node>.Builder? forms = null;
        for (var i = 0; i < children.Length; i++)
        {
            var form = MainForm(children[i], axis, available, ctx);
            if (!ReferenceEquals(form, children[i]))
            {
                forms ??= children.ToBuilder();
                forms[i] = form;
            }
        }

        return forms?.MoveToImmutable() ?? children;
    }

    /// <summary>The sizing of a form already chosen (<see cref="FormAt"/>) on one axis.</summary>
    private static Sizing SizingOn(Axis axis, Node form) => axis == Axis.Vertical ? form.Height : form.Width;

    private static Sizing MainSizing<T>(Axis axis, Node node, IMeasureContext<T> ctx) where T : INumber<T>
    {
        node = SizedForm(node, ctx);
        return axis == Axis.Vertical ? node.Height : node.Width;
    }

    private static T MainOf<T>(Axis axis, Size<T> size) where T : INumber<T>
        => axis == Axis.Vertical ? size.Height : size.Width;

    private static T CrossOf<T>(Axis axis, Size<T> size) where T : INumber<T>
        => axis == Axis.Vertical ? size.Width : size.Height;

    private static Size<T> Compose<T>(Axis axis, T main, T cross) where T : INumber<T>
        => axis == Axis.Vertical ? new Size<T>(cross, main) : new Size<T>(main, cross);

    private static Size<T> Union<T>(Size<T> a, Size<T> b) where T : INumber<T>
        => new(Max(a.Width, b.Width), Max(a.Height, b.Height));

    /// <summary>The surface extent reserved on each side by a node's <see cref="Node.BorderStyle"/>, through
    /// <see cref="IMeasureContext{T}.MapExtent"/> as <see cref="ExtentKind.Border"/>. All zero without a border.</summary>
    internal readonly record struct BorderInset<T>(T Left, T Right, T Top, T Bottom) where T : INumber<T>
    {
        public bool Any => Left != T.Zero || Right != T.Zero || Top != T.Zero || Bottom != T.Zero;
    }

    internal static BorderInset<T> BorderInsets<T>(IMeasureContext<T> ctx, Node node) where T : INumber<T>
        => node.BorderStyle is { Overlaid: true } && !ctx.IsCellGrid ? default : StrokeInsets(ctx, node);

    /// <summary>The extent a node's border is stroked in on each side: what <see cref="BorderInsets{T}"/> reserves, and what
    /// an <see cref="BorderStyle.Overlaid"/> border is drawn in without reserving it.</summary>
    internal static BorderInset<T> StrokeInsets<T>(IMeasureContext<T> ctx, Node node) where T : INumber<T>
    {
        if (node.BorderStyle is not { Width: > 0f } style || style.Sides == BorderSides.None)
        {
            return default;
        }

        var x = style.Sides.HasFlag(BorderSides.Left) || style.Sides.HasFlag(BorderSides.Right)
            ? Extent(ctx, node, style.Width, Axis.Horizontal, ExtentKind.Border) : T.Zero;
        var y = style.Sides.HasFlag(BorderSides.Top) || style.Sides.HasFlag(BorderSides.Bottom)
            ? Extent(ctx, node, style.Width, Axis.Vertical, ExtentKind.Border) : T.Zero;
        return new BorderInset<T>(
            style.Sides.HasFlag(BorderSides.Left) ? x : T.Zero,
            style.Sides.HasFlag(BorderSides.Right) ? x : T.Zero,
            style.Sides.HasFlag(BorderSides.Top) ? y : T.Zero,
            style.Sides.HasFlag(BorderSides.Bottom) ? y : T.Zero);
    }

    /// <summary>
    /// The border insets a node is arranged with in a rect <paramref name="width"/> by <paramref name="height"/>
    /// surface units. On a character-cell grid (<see cref="IMeasureContext{T}.IsCellGrid"/>) an axis whose extent
    /// cannot hold the border's lines around one cell of content gives that room back to the children: a one-row
    /// <see cref="Builder.Button(string, ButtonKind, Action, UiTheme, IconKind?, bool, string?, string?, HitResult?, float?, bool)"/> reserved its only row for the ring and arranged its label in none (#358).
    /// <paramref name="dropped"/> is then true, and a painter draws no border for the node
    /// (<see cref="ArrangedNode{T}.BorderDropped"/>), the outcome Console.Lib's rule gives a bordered leaf. The other
    /// axis keeps its reservation, so a label keeps the room either side of it that the measure counted. Anywhere
    /// else, and for an extent of zero, this is <see cref="BorderInsets{T}"/>.
    /// </summary>
    internal static BorderInset<T> ArrangedBorderInsets<T>(IMeasureContext<T> ctx, Node node, T width, T height, out bool dropped)
        where T : INumber<T>
    {
        var inset = BorderInsets(ctx, node);
        dropped = false;
        if (!inset.Any || !ctx.IsCellGrid)
        {
            return inset;
        }

        if (inset.Top + inset.Bottom > T.Zero && height >= T.One && height - inset.Top - inset.Bottom < T.One)
        {
            inset = inset with { Top = T.Zero, Bottom = T.Zero };
            dropped = true;
        }

        if (inset.Left + inset.Right > T.Zero && width >= T.One && width - inset.Left - inset.Right < T.One)
        {
            inset = inset with { Left = T.Zero, Right = T.Zero };
            dropped = true;
        }

        return inset;
    }

    private static Rect<T> Inset<T>(Rect<T> r, T padX, T padY) where T : INumber<T>
        => padX == T.Zero && padY == T.Zero
            ? r
            : new Rect<T>(r.X + padX, r.Y + padY,
                Max(T.Zero, r.Width - padX - padX), Max(T.Zero, r.Height - padY - padY));

    /// <summary>The axis at right angles to <paramref name="axis"/>.</summary>
    private static Axis CrossAxis(Axis axis) => axis == Axis.Horizontal ? Axis.Vertical : Axis.Horizontal;

    /// <summary>
    /// Maps a design-unit scalar along <paramref name="axis"/>. Every design unit in the tree resolves
    /// through here or through an explicit X/Y call, so an anisotropic surface never has to guess which
    /// direction a number was meant for.
    /// </summary>
    private static T ToSurfaceOn<T>(IMeasureContext<T> ctx, float designUnits, Axis axis) where T : INumber<T>
        => axis == Axis.Horizontal ? ctx.ToSurfaceX(designUnits) : ctx.ToSurfaceY(designUnits);

    /// <summary>The extent a node's children are measured within: its Fixed extent, else <paramref name="available"/>
    /// held to the Max when it has one.</summary>
    private static T NarrowTo<T>(T available, Node node, Sizing sizing, IMeasureContext<T> ctx, Axis axis) where T : INumber<T>
    {
        if (sizing.IsFixed)
        {
            return Extent(ctx, node, sizing.Value, axis, ExtentKind.Fixed);
        }

        return sizing.Max > 0f ? Min(available, ToSurfaceOn(ctx, sizing.Max, axis)) : available;
    }

    /// <summary>One Fixed extent or padding of <paramref name="node"/>, through <see cref="IMeasureContext{T}.MapExtent"/>.
    /// Measure and arrange both come here, so they cannot disagree. The node's facts are cached per node reference,
    /// except under a text editor, whose line count follows its state (<see cref="ExtentFacts.Of"/>).</summary>
    private static T Extent<T>(IMeasureContext<T> ctx, Node node, float value, Axis axis, ExtentKind kind)
        where T : INumber<T>
    {
        var facts = ExtentFacts.Of(node);
        return ctx.MapExtent(new ExtentRequest
        {
            Value = value,
            Axis = axis,
            Kind = kind,
            HasContent = facts.HasContent,
            ContentLines = facts.Lines,
            HasFill = facts.HasFill,
        });
    }

    /// <summary>A Fixed grid column's width: the request describes what the column's cells hold together.</summary>
    private static T ColumnExtent<T>(IMeasureContext<T> ctx, Node.Grid grid, int col, int columns, float value)
        where T : INumber<T>
    {
        var has = false;
        var lines = 0;
        var fill = false;
        for (var i = col; i < grid.Cells.Length; i += columns)
        {
            var f = ExtentFacts.Of(grid.Cells[i]);
            fill |= f.HasFill;
            if (f.HasContent)
            {
                has = true;
                lines = Math.Max(lines, f.Lines);
            }
        }

        return ctx.MapExtent(new ExtentRequest
        {
            Value = value,
            Axis = Axis.Horizontal,
            Kind = ExtentKind.Fixed,
            HasContent = has,
            ContentLines = lines,
            HasFill = fill,
        });
    }

    private static Size<T> MeasureAnchored<T>(Node.Anchored anchored, Size<T> available, IMeasureContext<T> ctx)
        where T : INumber<T>
    {
        if (anchored.MaxWidth <= 0f)
        {
            return Measure(anchored.Child, available, ctx);
        }

        var cap = ctx.ToSurfaceX(anchored.MaxWidth);
        var size = Measure(anchored.Child, new Size<T>(Min(available.Width, cap), available.Height), ctx);
        return new Size<T>(Min(size.Width, cap), size.Height);
    }

    /// <summary>Applies a <see cref="Sizing"/>'s design-unit Min/Max clamps to a resolved extent.
    /// No-op for Fixed (explicit wins) and for unset bounds (0 = unclamped sentinel).</summary>
    private static T Clamp<T>(T extent, Sizing sizing, IMeasureContext<T> ctx, Axis axis) where T : INumber<T>
    {
        if (sizing.IsFixed)
        {
            return extent;
        }

        if (sizing.Min > 0f)
        {
            extent = Max(extent, ToSurfaceOn(ctx, sizing.Min, axis));
        }

        if (sizing.Max > 0f)
        {
            extent = Min(extent, ToSurfaceOn(ctx, sizing.Max, axis));
        }

        return extent;
    }

    private static T Max<T>(T a, T b) where T : INumber<T> => a > b ? a : b;

    private static T Min<T>(T a, T b) where T : INumber<T> => a < b ? a : b;

    private static DockStyle ToDockStyle(DockSide side) => side switch
    {
        DockSide.Top => DockStyle.Top,
        DockSide.Bottom => DockStyle.Bottom,
        DockSide.Left => DockStyle.Left,
        _ => DockStyle.Right,
    };
}
