using System;
using System.Collections.Generic;

namespace DIR.Lib
{
    /// <summary>
    /// What <see cref="InputRouter"/> reaches a widget's text selection through. Not an <see cref="IPixelWidget"/>
    /// member (that would break every implementer): the router asks with <c>is</c>, so a widget that never opted in
    /// is not touched.
    /// </summary>
    public interface ITextSelectionHost
    {
        /// <summary>
        /// Whether the widget laid a selection over its page (see <c>PixelWidgetBase.WithSelection</c>) AND lets the router drive it
        /// (<c>PixelWidgetBase.SelectionRouted</c>). False: the router never presses, moves, copies, clears or shows an I-beam for it.
        /// </summary>
        bool SelectionEnabled { get; }

        /// <summary>Whether a drag is in progress.</summary>
        bool SelectionDragging { get; }

        /// <summary>The selected text, or null with none.</summary>
        string? SelectedText { get; }

        /// <summary>Whether the point is over the selected text.</summary>
        bool SelectionContains(float x, float y);

        /// <summary>Lets go of the selection.</summary>
        void ClearSelection();

        /// <summary>
        /// Feeds a left press, move or release to the selection. <paramref name="inert"/> says whether the point is over
        /// nothing that acts on a press. True for what it took.
        /// </summary>
        bool HandleSelectionInput(InputEvent evt, Func<float, float, bool> inert);

        /// <summary>
        /// Whether a left press at the point would start a selection (on its text, beside it on the line, or in the leading just above or below it), for the I-beam. A default
        /// so an implementer written before it still builds; it then never shows one.
        /// </summary>
        bool SelectionStartsAt(float x, float y) => false;
    }

    public abstract partial class PixelWidgetBase<TSurface> : ITextSelectionHost
    {
        /// <summary>The Fill leaf laid over a page by <see cref="WithSelection"/>; <see cref="PaintLayout(System.Collections.Immutable.ImmutableArray{Layout.ArrangedNode{float}}, PixelMeasureContext{TSurface}, Action{Layout.Content.Fill, RectF32}?)"/> paints it itself.</summary>
        public const string SelectionKey = "dir-text-selection";

        private TextSelection<TSurface>? _selection;
        private bool _selectionOptedIn;

        /// <summary>The selection over the page's text, made on first use (it measures through the renderer).</summary>
        public TextSelection<TSurface> Selection => _selection ??= new TextSelection<TSurface>(Renderer);

        /// <summary>
        /// The palette the selection reads its colours from (<see cref="UiPalette.Selection"/> behind,
        /// <see cref="UiPalette.SelectionText"/> on it). Null falls back to a neutral blue bar with white glyphs.
        /// </summary>
        public UiPalette? SelectionPalette { get; set; }

        /// <summary>The highlight bar's colour; override to state it without a palette.</summary>
        protected virtual RGBAColor32 SelectionBackground => SelectionPalette?.Selection ?? new RGBAColor32(51, 102, 204, 255);

        /// <summary>The glyph colour drawn on the bar; override to state it without a palette.</summary>
        protected virtual RGBAColor32 SelectionForeground => SelectionPalette?.SelectionText ?? new RGBAColor32(255, 255, 255, 255);

        /// <summary>The rect a scrolled part of the page shows through (empty when nothing scrolls), so the highlight is cut at its edge.</summary>
        protected virtual RectF32 SelectionViewport => default;

        /// <summary>
        /// Whether <see cref="InputRouter"/> drives the selection (press, drag, Ctrl+C, right-click, clearing, the I-beam). True by
        /// default. A widget that overrides it to false still gets <see cref="WithSelection"/>'s leaf, <see cref="Selection"/>, the
        /// viewport, the colours and the painting, and routes the input itself (for instance with row drags, see
        /// <see cref="TextSelection{TSurface}.HandleInput(InputEvent, Func{float, float, bool}, Func{float, float, bool}?)"/>);
        /// the router then never looks at its selection.
        /// </summary>
        protected virtual bool SelectionRouted => true;

        /// <summary>
        /// Opt in: <paramref name="page"/> with a Fill leaf laid over it, where the widget paints the selection itself, after
        /// the page's text and before anything laid over the page (a menu still covers the highlight). A router with a
        /// <see cref="InputRouter.SetClipboardText"/> then drags, copies and clears it with no further code, unless the widget
        /// overrides <see cref="SelectionRouted"/> to false and routes the input itself. A press starts a selection only inside the
        /// rect of the returned node (the Overlay, which is <paramref name="page"/>'s rect when the page fills it): what is laid outside
        /// it (a rail, a side panel) is never selected from, however near its text. One call per tree: the limit is the leaf's rect, so a
        /// second <c>WithSelection</c> in the same tree would replace the first one's limit and share its selection.
        /// </summary>
        protected Layout.Node WithSelection(Layout.Node page)
        {
            _selectionOptedIn = true;
            return Layout.Builder.Overlay(page, Layout.Builder.Fill(key: SelectionKey).Stretch());
        }

        /// <inheritdoc/>
        bool ITextSelectionHost.SelectionEnabled => _selectionOptedIn && SelectionRouted;

        /// <inheritdoc/>
        bool ITextSelectionHost.SelectionDragging => _selection?.Dragging ?? false;

        /// <inheritdoc/>
        string? ITextSelectionHost.SelectedText => _selection?.Text;

        /// <inheritdoc/>
        bool ITextSelectionHost.SelectionContains(float x, float y) => _selection?.Contains(x, y) ?? false;

        /// <inheritdoc/>
        void ITextSelectionHost.ClearSelection() => _selection?.Clear();

        /// <inheritdoc/>
        bool ITextSelectionHost.HandleSelectionInput(InputEvent evt, Func<float, float, bool> inert)
            => _selectionOptedIn && SelectionRouted && Selection.HandleInput(evt, inert);

        /// <inheritdoc/>
        bool ITextSelectionHost.SelectionStartsAt(float x, float y) => _selectionOptedIn && SelectionRouted && RegionsAreCurrent && Selection.StartsAt(x, y);

        // Called by PaintLayout for the reserved leaf, in the rect it was arranged to (the node WithSelection laid it over, so a press
        // outside that starts nothing); paints with the resolver the page was measured with.
        private void PaintSelection(PixelMeasureContext<TSurface> ctx, RectF32 area)
        {
            Selection.Frame(SelectableTextRegions, SelectionViewport, area);
            Selection.Paint(
                (text, region, x, y, width, height, color) =>
                    DrawText(text, region.FontPath, ctx.Fallback, ctx.StatedEmojiFontPath ?? EmojiFontPath, x, y, width, height, region.FontSize, color, TextAlign.Near, region.VerticalAlign),
                SelectionBackground, SelectionForeground);
        }
    }
}
