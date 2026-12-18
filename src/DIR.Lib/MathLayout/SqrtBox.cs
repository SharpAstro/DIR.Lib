using System.Text;

namespace DIR.Lib.MathLayout;

/// <summary>
/// Square-root construction over a radicand box. Three rendering paths,
/// tried in order at construction time:
///
/// <list type="bullet">
///   <item><b>MATH-stretchy (best)</b> — when the loaded font ships an
///   OpenType MATH table with a vertical-stretch construction for U+221A
///   (the radical sign). Pulls the radical glyph (hook + vinculum-start) at
///   the right size via <see cref="StretchyVerticalBox"/>, then extends the
///   vinculum rightward across the radicand as the glyph's own flag
///   continued (see <see cref="DrawVinculum"/>). The font's
///   <see cref="BoxStyle.RadicalRuleThickness"/> sets the gap above the
///   radicand. Taken by STIX Two Math, Latin Modern Math, Cambria Math etc.
///   for tall radicands, where a size variant fits within 10% or the
///   assembly is needed.</item>
///
///   <item><b>Scaled base glyph (good)</b> — when the font has the U+221A
///   glyph but no MATH stretch coverage (e.g. DejaVu Sans), or when the
///   MATH size variant would overshoot the radicand by more than 10% (STIX
///   Two Math for most everyday radicands). The √ is re-rasterized at a
///   font size scaled so the glyph height roughly matches the radicand;
///   the vinculum continues the glyph's flag the same way. Bitmap-scaling
///   the font's own radical glyph beats hand-drawn lines for any moderate
///   stretch ratio.</item>
///
///   <item><b>Parametric fallback (last resort)</b> — when neither MATH nor
///   the base glyph is available, the radical is drawn as two straight
///   strokes (steep upstroke into the top corner, plus a left-shoulder
///   stroke down to the bottom tip) with the vinculum continuing right
///   across the radicand.</item>
/// </list>
///
/// Layout in all three paths: vinculum sits a small gap above the
/// radicand's top (whole pixel rows of it on the glyph paths, with at least
/// one clear row above the radicand's ink; see <see cref="JoinAt"/>); the
/// radical sits to the radicand's left and reaches
/// down to roughly <c>baselineY + radicand.Depth</c> so any descender
/// inside the radicand still fits.
///
/// <para>The box does not always hold the radical's ink. Where the
/// radicand's own ink starts a row or two above its layout height (text
/// below about 12 px), <see cref="JoinAt"/> raises the bar to keep a clear
/// row over it, into a row of headroom the layout reserves for that; where
/// it needs more (ink two rows high under a gap of less than a pixel), the
/// bar sits above <see cref="Height"/>: by at most one row across
/// RadicalJoinTests' sweep. On path 1 the depth counts the glyph alone, and
/// the glyph is at least as tall as it asks for (a MATH assembly grows to
/// the request, short of it only at its copy cap, past 30 em), so the
/// radicand does not hang below <see cref="Depth"/>.</para>
///
/// <para>An optional <c>index</c> box (the small "n" in <c>ⁿ√x</c>) is
/// rendered tucked into the radical's hook, raised by
/// <c>RadicalDegreeBottomRaisePercent</c> of the radical's
/// total height when MATH metrics are available, with horizontal positioning
/// driven by <c>RadicalKernBeforeDegree</c> / <c>RadicalKernAfterDegree</c>.
/// Falls back to TeX-style heuristics (60% raise, ~half-radical-width
/// negative kern) when the font ships no MATH table. On the glyph paths the
/// index is then moved, by whole pixels, up (never past the vinculum) or
/// left until a clear pixel separates its ink from the glyph's, and a move
/// left widens the box by what it takes (see the constructor). Pass
/// <c>null</c> for a plain square root.</para>
/// </summary>
public sealed class SqrtBox : Box
{
    private const int RadicalCodepoint = 0x221A; // U+221A √

    private readonly Box _radicand;
    private readonly Box? _index;
    private readonly float _hookWidth;
    private readonly float _gap;

    /// <summary>The gap between the bar and the radicand's top as whole pixel
    /// rows, on the glyph paths: <see cref="_gap"/> rounded up, and at least
    /// one. See <see cref="JoinAt"/>.</summary>
    private readonly int _gapRows;

    /// <summary>The row the layout reserves on top of <see cref="_gap"/> for
    /// <see cref="_gapRows"/>: one, or none when the gap is whole already.</summary>
    private readonly int _gapRowReserve;

    /// <summary>A row of headroom over the glyph, on the glyph paths where
    /// <see cref="JoinAt"/> may raise the bar past it: one where the gap takes
    /// at most two whole rows, none elsewhere. See the constructor.</summary>
    private readonly int _raiseRowReserve;
    private readonly float _ruleThickness;
    private readonly float _fontSize;

    /// <summary>X offset (relative to <c>penX</c>) where the index draws.
    /// Zero when there's no index. May be negative-equivalent (i.e. small)
    /// since the index sits to the left of the radical glyph.</summary>
    private readonly float _indexX;

    /// <summary>How far the radical (and everything after) shifts right to
    /// accommodate the index. From the font's kerns it is
    /// <c>max(0, kernBefore + index.Width + kernAfter)</c>: zero when the
    /// negative <c>kernAfter</c> swallows the index entirely into the hook
    /// area, otherwise the leftover that pokes out the left side. On the glyph
    /// paths it then grows by however far the index's move clear of the glyph
    /// takes its ink past the box's left edge (see
    /// <see cref="IndexMoveClearOfGlyph"/>), so the box still holds it.</summary>
    private readonly float _radicalShiftX;

    /// <summary>Distance above <c>baselineY</c> where the index's own
    /// baseline sits. Computed so the index's bottom edge lands at
    /// <c>raisePct · radicalTotalHeight</c> above the radical's bottom
    /// (which is itself at <c>baselineY + radicand.Depth</c>).</summary>
    private readonly float _indexBaselineLift;

    /// <summary>On the glyph paths, where the index's pen and baseline sit
    /// relative to the glyph's top-left pixel (<see cref="RadicalJoin.GlyphX"/>,
    /// <see cref="RadicalJoin.GlyphY"/>). Draw places the index from there, so
    /// index and glyph rasterize the same way at every pen position and the
    /// clear pixel <see cref="IndexMoveClearOfGlyph"/> found holds wherever the
    /// box is drawn.</summary>
    private readonly float _indexGlyphX;

    /// <summary>See <see cref="_indexGlyphX"/>.</summary>
    private readonly float _indexGlyphY;

    /// <summary>Box height (above baseline) including any index extension —
    /// <c>max(radicand.Height + gap + vinculumThickness, indexTopAboveBaseline)</c>.</summary>
    private readonly float _heightWithIndex;

    /// <summary>The radical's own top distance above the baseline. In path
    /// 1 this is the actual bitmap-flag-top position (computed by anchoring
    /// the bitmap's bottom to the radicand's bottom, so the V's tip stays
    /// near the radicand instead of dangling below). In paths 2/3 this is
    /// <c>radicand.Height + gap + vinculumThickness</c>. Equals
    /// <see cref="Height"/> when there's no index, but can be smaller when
    /// the index is what dominates the box's top extent. Used by the draw
    /// paths to place the radical glyph and its vinculum, since those should
    /// always anchor to the radical's actual top, not the box's outer top.</summary>
    private readonly float _radicalH;

    /// <summary>Path-1 only: depth (pixels below baseline) where the radical
    /// glyph bitmap's bottom edge sits. Equals
    /// <c>radicand.Depth + RadicalExtraDescender</c> by construction so the
    /// V's tip lands just below the radicand's bottom — the
    /// "bottom-anchored" placement that proper math typography expects for
    /// asymmetric stretchy delimiters. Zero in paths 2/3 (where the radical
    /// is positioned by other means).</summary>
    private readonly float _radicalGlyphDepth;

    /// <summary>MATH-stretchy radical glyph; non-null when path 1 wins.</summary>
    private readonly StretchyVerticalBox? _radicalFont;

    /// <summary>Scaled base √ glyph; non-default when path 2 wins (font has
    /// a U+221A glyph but no MATH stretch coverage). Default RgbaGlyphBitmap
    /// (Rgba == null) means we'll fall through to the parametric path.</summary>
    private readonly RgbaGlyphBitmap _radicalScaled;

    /// <summary>Scale factor applied to the base √ glyph in path 2.</summary>
    private readonly float _radicalScaledFactor;

    /// <summary>The radical glyph as paths 1 and 2 draw it: the rasterized
    /// bitmap with the flag's antialiased right end filled in, so the flag
    /// runs at full coverage to the bitmap's right edge and the vinculum
    /// carries on from there (see <see cref="JoinFlag"/>).</summary>
    private readonly RgbaGlyphBitmap _joinedRadical;

    /// <summary>Top row of the glyph's "flag" (the horizontal stroke at the
    /// top-right where the vinculum continues), in pixels from the bitmap's
    /// top edge. Taken from the outline, not scanned: the radical is
    /// rasterized with its top snapped to a pixel row, and the flag is the
    /// top of the glyph, so this is the row the outline's top begins at.</summary>
    private readonly int _flagTopRow;

    /// <summary>The flag's own column, row by row from <see cref="_flagTopRow"/>:
    /// the alpha of its rightmost full-coverage column. The vinculum is this
    /// column repeated, not a rule of some thickness of its own. A rule
    /// matched to the V's diagonal (what this used to do, on the grounds
    /// that the flag is a heavier cap the long bar should not copy) meets
    /// the flag with a step: a bar thinner or thicker than the flag, or an
    /// opaque row against the flag's antialiased one, reads at the join as
    /// the two being out of line, which is what was reported. Repeating the
    /// flag's column makes the bar the flag's own stroke, so the two share
    /// a top edge, a bottom edge and a weight, and nothing marks the join.</summary>
    private readonly byte[] _flagProfile = [];

    /// <summary>The flag's rightmost full-coverage column, in bitmap pixels:
    /// the column <see cref="_flagProfile"/> is read from. Everything right
    /// of it, in the bitmap and beyond, is drawn with that profile.</summary>
    private readonly int _flagLastFullCol;

    /// <summary>Whether <see cref="MeasureFlag"/>'s scan down the flag's last
    /// full column ran past the rows the flag's own stroke touches, so the
    /// band was cut back to those rows.</summary>
    private readonly bool _strokeCapTrimmedBand;

    public SqrtBox(Box radicand, BoxStyle style)
        : this(radicand, null, style)
    { }

    public SqrtBox(Box radicand, Box? index, BoxStyle style)
    {
        _radicand = radicand;
        _index = index;
        _hookWidth = style.FontSize * 0.45f;
        _gap = style.FontSize * 0.12f;
        _gapRows = Math.Max(1, (int)MathF.Ceiling(_gap - RowSlack));
        _gapRowReserve = _gapRows - (int)MathF.Floor(_gap + RowSlack);
        _ruleThickness = style.RadicalRuleThickness;
        _fontSize = style.FontSize;

        // Required radical height = radicand TotalHeight + gap above + a sliver
        // of vinculum thickness. The MATH glyph centres itself on the math
        // axis, so we ask for the full vertical extent the radical needs to
        // reach: from radicand bottom (baseline + Depth) up past radicand top
        // (baseline - Height) plus the gap.
        var requiredHeight = radicand.TotalHeight + _gap * 2f + _ruleThickness;

        // Path 1 (MATH-stretchy variant or assembly) is the right choice
        // for LARGE stretches — the font's hand-designed bigger variants
        // beat naive scaling. But fonts often ship a coarse variant ladder
        // (e.g. natural / 1.5× / 2× / 3×), so for moderate stretches the
        // smallest variant ≥ requiredHeight can overshoot dramatically —
        // the picked V dangles way below the radicand even with top-anchor
        // placement (since the V tail naturally extends with the variant's
        // own size). We detect overshoot and fall through to path 2 (re-
        // rasterise the natural glyph at a slightly bigger font size),
        // which gives a snug, crisp fit. Threshold tuned to ~1.1 — accept
        // only up to 10% overshoot before preferring scaled-glyph path.
        //
        // Both glyph paths rasterize the radical with its top snapped to a
        // pixel row (an opt-in in ManagedFontRasterizer: nothing else asks for
        // it). The flag is the glyph's top, so its top edge is then a crisp,
        // fully covered row the vinculum can share; unsnapped, it lands
        // wherever the outline puts it and its first row is a partial one.
        // The snap moves the glyph within its own bitmap, and every placement
        // below anchors on the flag's top row in that bitmap, so the radical's
        // height and depth follow the shifted glyph rather than drifting.
        //
        // The cap is tested on the UNSNAPPED glyph: the snap can drop a row,
        // and a radical one row over the cap would otherwise flip from path 2
        // to path 1 (STIX Two Math \sqrt{\left(\frac{a}{b}\right)} at 72 px:
        // 172 rows unsnapped, 171 snapped, against a cap of 171.03; the
        // variant's tail then hangs 21 px deeper). The snapped glyph is built
        // only once path 1 has been chosen.
        const float pathOneOvershootCap = 1.1f;
        var unsnapped = new StretchyVerticalBox(RadicalCodepoint, requiredHeight, style);
        var pathOneOk = unsnapped.IsAvailable
                        && unsnapped.Bitmap.Height <= requiredHeight * pathOneOvershootCap;
        if (pathOneOk)
        {
            var radical = new StretchyVerticalBox(RadicalCodepoint, requiredHeight, style, snapTopEdge: true);
            _radicalFont = radical;
            (_flagTopRow, _flagProfile, _flagLastFullCol, _strokeCapTrimmedBand, var thickFrom) = MeasureFlag(radical.Bitmap, radical.TopSnap);
            _joinedRadical = JoinFlag(radical.Bitmap, _flagTopRow, _flagProfile, _flagLastFullCol, thickFrom);
        }
        else
        {
            // Path 2: scale the base √ glyph to match requiredHeight. Glyph
            // height is roughly proportional to font size, so we render once at
            // the natural size to measure, then re-render at
            // <c>fontSize * (requiredHeight / nativeHeight)</c>. We allow scale
            // < 1 (shrink below natural size) for small radicands — the
            // natural √ glyph at fontSize=96 is ~115 px tall, way bigger than
            // a single-letter radicand of ~50 px, so leaving it at scale=1
            // produces the visibly-oversized V seen in 4th-root and similar
            // scenes. MathJax shrinks the radical analogously. Floor at 0.5
            // so we never disappear; the typical case lands around 0.7.
            var rune = new Rune(RadicalCodepoint);
            var rasterizer = BoxStyle.SharedRasterizer;
            var native = rasterizer.RasterizeGlyph(style.FontPath, style.FontSize, rune);
            if (native.Rgba is not null && native.Height > 0)
            {
                var scale = MathF.Max(0.5f, requiredHeight / native.Height);
                _radicalScaled = rasterizer.RasterizeGlyphTopSnapped(style.FontPath, style.FontSize * scale, rune, out var snap);
                _radicalScaledFactor = scale;
                (_flagTopRow, _flagProfile, _flagLastFullCol, _strokeCapTrimmedBand, var thickFrom) = MeasureFlag(_radicalScaled, snap);
                _joinedRadical = JoinFlag(_radicalScaled, _flagTopRow, _flagProfile, _flagLastFullCol, thickFrom);
            }
        }

        // Radical metrics. The radical is asymmetric (flag at top, tip at
        // bottom). We TOP-anchor: the flag-top row of the bitmap lands at
        // (radicand.Height + gap + ruleThickness) above the baseline, so the
        // vinculum hugs the radicand's top with a small visible gap above it.
        // Any extra height in the picked stretchy variant lets the V's tip
        // dangle below the radicand's bottom — that's what TeX and MathJax
        // do; the alternative (bottom-anchor) leaves a visibly large gap
        // above the radicand when the variant overshoots requiredHeight.
        //
        // On the glyph paths the gap is drawn as whole pixel rows: at least
        // _gapRows (the gap rounded up) between the bar and the row the
        // radicand's top starts in, and at least one clear row above the
        // radicand's ink (see JoinAt). Rounded up, the gap can take up to a
        // row more than its float, so the layout reserves the gap plus that
        // row (_gapRowReserve: one, or none when the gap is whole already);
        // Draw floors that as before, so the glyph lands at or above where
        // the layout puts it, and raises the bar only past what the floor
        // left. It is a whole row, not ceil(gap) - gap, so the radicand
        // keeps the subpixel phase it had: the row its own antialiased top
        // starts on follows that phase, and moving it by a fraction of a
        // pixel moved the radicand's ink up a row at 22 points of
        // RadicalJoinTests' sweep, which cost the very row this adds.
        //
        // The draw also raises the bar past the floor where the radicand's
        // own ink would leave no clear row under it: text is rasterized at
        // the rounded font size and placed on a truncated baseline, so its
        // antialiased top can start a row or two above its layout height.
        // The bar is already _gapRows whole rows above the radicand's top
        // row, so for ink starting two rows high (the most the sweep sees)
        // the raise is at most 3 - _gapRows rows: it can only happen where
        // the gap takes at most two whole rows, up to 2 px, and there the
        // box reserves a row of headroom over the glyph for it
        // (_raiseRowReserve): a fraction's rule or the canvas's edge above
        // the radical then has room for it. The glyph itself is placed as
        // before, so its depth and every row under the bar are unchanged. A
        // second row would grow the radical 3 px over fe09d4a, past
        // RadicalJoinTests' 2 px drift limit, so a radicand whose ink starts
        // two rows high under a gap of less than a pixel (STIX Two Math
        // \sqrt{2} at 7.6 px) still puts the bar a row above the box.
        _raiseRowReserve = (_radicalFont is not null || HasScaledGlyph) && _gapRows <= 2 ? 1 : 0;
        float radicalD;
        // The depth the radical would have without the reserved gap row,
        // which the index's lift is figured on (see below).
        float depthWithoutReserve;
        if (_radicalFont is not null)
        {
            // flag-top-Y = baselineY − radicand.Height − gap − reserve − ruleThickness
            // bitmap-top-Y = flag-top-Y − flagTopRow
            // _radicalH (= baselineY − bitmap-top-Y) =
            //     radicand.Height + gap + ruleThickness + flagTopRow + reserve
            // _radicalGlyphDepth (= bitmap-bottom-Y − baselineY) =
            //     bitmap.Height − _radicalH
            // The thickness reserved is the font's rule or the rows the bar
            // is drawn on, whichever is more, as path 2 reserves them: the
            // bar is the flag's own column, and where that is thicker than
            // the rule (DejaVu Sans \sqrt{x} at 20 px: three rows against
            // one) reserving only the rule puts the bar in the gap and the
            // radicand's top against it.
            var bitmapHeight = _radicalFont.Bitmap.Height;
            _radicalH = radicand.Height + _gap + MathF.Max(_ruleThickness, VinculumThickness) + _flagTopRow + _gapRowReserve;
            // Draw uses (baselineY + _radicalGlyphDepth − bitmap.Height) for
            // glyph top, so this MUST equal (bitmap.Height − _radicalH) to
            // keep top-anchor invariant. If the picked variant overshoots,
            // the V's tip dangles deep below baseline — that's deliberate.
            _radicalGlyphDepth = bitmapHeight - _radicalH;
            // The depth counts the glyph alone. The glyph is at least the
            // request (a MATH assembly grows to it, short only at its copy
            // cap), so it reaches below the radicand; the assembly used to
            // stop short and leave STIX Two Math's
            // \sqrt{\frac{\frac{a}{b}}{\frac{c}{d}}} hanging below it. The
            // reserved row lifts the glyph against the baseline, which takes
            // the row off the glyph's depth; it must not hang the radicand a
            // row further below the box, so where the radicand is the deeper
            // the depth keeps that row, as far as the radicand reaches.
            radicalD = MathF.Max(_radicalGlyphDepth, MathF.Min(radicand.Depth, _radicalGlyphDepth + _gapRowReserve));
            depthWithoutReserve = _radicalGlyphDepth + _gapRowReserve;
        }
        else if (HasScaledGlyph)
        {
            // Path 2 (scaled glyph): the bitmap's flag-top row lands at
            // glyphTop + flagTopRow (see GlyphTop). For the vinculum to
            // sit a `gap` above the radicand-top, the flag's top
            // must be radicand.Height + gap + VinculumThickness above the
            // baseline, plus the reserved row, and the glyph's top
            // flagTopRow above that (zero whenever the snap applied). So
            // _radicalH = that:
            _radicalH = radicand.Height + _gap + VinculumThickness + _flagTopRow + _gapRowReserve;
            // The V-tip is at glyphTop + scaled.Height = baselineY −
            // _radicalH + scaled.Height below baseline. Reporting that
            // depth lets a parent FracBox leave room for the V tail —
            // without it, a fraction's bar can clip through the V's
            // bottom (the visible bug in `\frac{\sqrt{\pi}}{2}`).
            radicalD = MathF.Max(radicand.Depth, _radicalScaled.Height - _radicalH);
            depthWithoutReserve = MathF.Max(radicand.Depth, _radicalScaled.Height - (_radicalH - _gapRowReserve));
        }
        else
        {
            // Path 3 (parametric): V is hand-drawn between vinculumY and
            // baselineY + radicand.Depth — it doesn't extend below the
            // radicand, so depth = radicand.Depth.
            _radicalH = radicand.Height + _gap + VinculumThickness;
            radicalD = radicand.Depth;
            depthWithoutReserve = radicalD;
        }
        if (index is not null)
        {
            float kernBefore, kernAfter, raisePct;
            var info = BoxStyle.SharedRasterizer.GetMathConstants(style.FontPath);
            if (info is not null)
            {
                var c = info.Value.constants;
                var u = info.Value.unitsPerEm;
                kernBefore = c.RadicalKernBeforeDegree * style.FontSize / u;
                kernAfter  = c.RadicalKernAfterDegree  * style.FontSize / u;
                raisePct   = c.RadicalDegreeBottomRaisePercent / 100f;
                // Some fonts ship MATH RadicalKern values that produce a
                // degree position WAY off from the V's upper-left "hook"
                // area where it visually belongs. DejaVu Sans is a known
                // offender: kernBefore≈27 px, kernAfter≈-53 px at
                // FontSize=96, which lands the 4 over the V's right half
                // (between the V and the radicand) instead of in the
                // upper-left. We test the values against a reasonableness
                // bound — kernBefore should be a small left margin, not a
                // full-em push — and snap to the spec-typical ratios when
                // they're out of range. This is a capability/value-range
                // test, not a font-name test: any font whose MATH values
                // happen to fit the bound gets used as-is.
                var maxKernBefore = style.FontSize * 0.1f;
                if (kernBefore > maxKernBefore || -kernAfter > RadicalWidth * 0.8f)
                {
                    kernBefore = 0f;
                    kernAfter  = -RadicalWidth * 0.6f;
                }
            }
            else
            {
                // No MATH table at all: pure fallback. Same shape as the
                // MATH-clamped path above — keep the index left-tucked.
                kernBefore = 0f;
                kernAfter  = -RadicalWidth * 0.6f;
                raisePct   = 0.5f;
            }

            // OpenType MATH index/degree positioning. Reading left to right:
            //   [box.left] [kernBefore] [index] [kernAfter] [radical]
            // kernAfter is typically negative — the radical's left edge sits
            // *behind* the index's right edge so the index visually tucks
            // into the radical's hook. The natural position of radical.left
            // = kernBefore + index.Width + kernAfter; if that's negative,
            // radical.left would be outside the box, so we clamp to 0 and
            // push the index right enough to keep the same overlap relation.
            //   index.right − radical.left = −kernAfter (always)
            // ⇒ index.left = radical.left − kernAfter − index.Width
            // For wide indices this collapses back to index.left = kernBefore;
            // for the typical narrow degree (e.g. "4"), it correctly seats
            // the index over the radical's hook instead of leaving the
            // radical floating to the index's *left* (the previous formula
            // mistakenly placed the radical at x=0 with the index at
            // x=kernBefore, so the radical sat under the index's left edge).
            _radicalShiftX = MathF.Max(0f, kernBefore + index.Width + kernAfter);
            _indexX = _radicalShiftX - kernAfter - index.Width;

            // Index bottom should be raisePct of total radical height above
            // the radical's bottom. Convert to "lift above box baseline":
            //   indexBottomLift = raisePct·(H+D) − D
            //   indexBaselineLift = indexBottomLift + index.Depth
            // Figured on the radical without the reserved gap row, which
            // lifts the glyph a whole row against the baseline, and then
            // lifted by that row too: the index moves with the glyph rather
            // than by raisePct of the row, which where the radicand sets the
            // depth left the V's arm a pixel nearer it.
            var glyphReserve = _radicalFont is not null || HasScaledGlyph ? _gapRowReserve : 0;
            var totalH = _radicalH - glyphReserve + depthWithoutReserve;
            var indexBottomLift = raisePct * totalH - depthWithoutReserve;
            _indexBaselineLift = indexBottomLift + index.Depth + glyphReserve;

            // Cap the lift so the index's top edge sits at-or-below the
            // ACTUAL vinculum (which is at _radicalH − flagTopRow above
            // baseline for paths 1/2 — the bitmap's flag-top row sits
            // flagTopRow pixels below the bitmap's top edge). Without
            // this cap, fonts with no MATH table get the heuristic 60%
            // raise + standard index sizing, and the index's top pokes
            // ABOVE the vinculum line — visible in DejaVu's ⁴√x where
            // the "4" crossed the bar. Using `_radicalH` directly was
            // wrong because that's the bitmap top, not the vinculum top;
            // it left a flagTopRow-px gap where the index could still
            // visibly overshoot. The cap is a no-op for fonts whose MATH
            // constants already keep the index inside the V.
            var vinculumTopAboveBaseline = _radicalH - _flagTopRow;
            var maxBaselineLift = vinculumTopAboveBaseline - index.Height;
            if (_indexBaselineLift > maxBaselineLift)
                _indexBaselineLift = maxBaselineLift;

            // On the glyph paths the index is then placed against the glyph's
            // own pixels, so it never touches them. The kerns and the raise
            // above are the font's, and they put a script-script index right
            // on the radical's hook: at the sizes a terminal draws math at
            // the index is 2 to 4 px tall and its ink merged into the hook's
            // (against a442e91, 918 of 1429 points of RadicalJoinTests' index
            // sweep touched). The index is drawn at a fixed offset from the
            // glyph's top-left pixel (see Draw), so the two rasterize the same
            // way at every pen position and the clearance can be found here,
            // once: IndexMoveClearOfGlyph moves the index up or left, by the
            // fewest whole pixels, until a clear pixel separates its ink from
            // the glyph's. A move left widens the box by what the index then
            // takes to the left of the glyph, so the index stays inside it.
            if (_radicalFont is not null || HasScaledGlyph)
            {
                var glyphTopAbove = -GlyphTop(0f);
                var ox = _indexX - _radicalShiftX;
                var oy = glyphTopAbove - _indexBaselineLift;
                var (dx, dy, inkLeft) = IndexMoveClearOfGlyph(index, ox, oy, style);
                _indexGlyphX = ox + dx;
                _indexGlyphY = oy + dy;
                _radicalShiftX = MathF.Max(MathF.Max(0f, kernBefore - _indexGlyphX), -(inkLeft ?? 0));
                _indexX = _radicalShiftX + _indexGlyphX;
                _indexBaselineLift = glyphTopAbove - _indexGlyphY;
            }

            var indexTopLift = _indexBaselineLift + index.Height;
            _heightWithIndex = MathF.Max(_radicalH + _raiseRowReserve, indexTopLift);
        }
        else
        {
            _heightWithIndex = _radicalH + _raiseRowReserve;
        }
        _depthValue = radicalD;
    }

    /// <summary>Box depth — pixels below baseline where the radical glyph's
    /// bottom (V-tip) lands. For path 1 this is the bottom-anchored bitmap's
    /// excursion; for path 2 it's how far the scaled glyph's bitmap extends
    /// below the baseline (often a few pixels past the radicand's own depth);
    /// for path 3 it equals radicand.Depth. Reporting the V-tip's true
    /// position lets parent FracBox / HBox containers leave room — otherwise
    /// a fraction bar can cut through a deep V tail.</summary>
    private readonly float _depthValue;

    /// <summary>How far, in alpha, a column's top row may fall short of the
    /// top row's maximum and still count as the flag at full coverage.</summary>
    private const int FlagProfileTolerance = 8;

    /// <summary>The faintest trailing row the flag's band keeps. At small sizes
    /// the flag's column ends in antialiasing tail rows (STIX Two Math
    /// <c>\sqrt{2}</c> at 10 px: 158, 112, 46, 1), and each row kept is a row
    /// the vinculum is drawn on and the layout reserves, so a near-invisible
    /// tail pushes the radical a whole pixel taller. Trailing rows fainter than
    /// this are left out of both; the top row never is. It must stay at or
    /// below 32, where a dropped row would start to show as a thinner bar.</summary>
    private const int FlagTailMinAlpha = 16;

    /// <summary>The least alpha a one-row band's row may have and still count
    /// as covering its row; under it the flag's stroke is thinner than a pixel
    /// and is drawn one pixel thick (see <see cref="MeasureFlag"/>).</summary>
    private const int FlagFullCoverage = 240;

    /// <summary>
    /// Find the radical's flag in its rasterized glyph: the row its top
    /// begins at, its alpha profile down that row band, and the rightmost
    /// column that still has that profile (the flag at full coverage, before
    /// its antialiased right end).
    /// <para>
    /// <paramref name="snap"/> carries where the outline's top lands, from
    /// the snapped rasterization; the flag's top is the glyph's top, so that
    /// is the flag's top row and nothing is scanned for it. Its row is -1
    /// only when the glyph could not be snapped (a colour glyph), and the
    /// first inked row is used instead.
    /// </para>
    /// <para>
    /// The last full column is the rightmost one whose top-row alpha is on
    /// the top row's plateau: right of it is only the antialiased right end.
    /// The flag's right end is square (checked for STIX Two Math and DejaVu
    /// Sans), so that column is full on every row of the band, and it is the
    /// column furthest from the V's diagonal, which on a narrow glyph (a
    /// small size, or a MATH size variant) reaches almost to the right edge
    /// a few rows down. The band runs down that column while it has ink, so
    /// a partially covered bottom row belongs to it, but never past the rows
    /// the flag's own stroke touches, which <paramref name="snap"/> measured on
    /// the outline. At sextant and half-block sizes the flag is no wider than
    /// the stem (STIX Two Math below about 12 px), so that column is the
    /// stem's and its ink runs 19 to 31 rows down; or the stroke is under a
    /// pixel and the column crosses the flag's end and the curve beneath it
    /// over four soft rows. Either way the band is the stroke's rows of that
    /// column: one row, at those sizes, as the old one-row rule drew.
    /// </para>
    /// <para>
    /// A stroke thinner than a pixel cannot cover the row its snapped top
    /// starts, so where the band is one row under <see cref="FlagFullCoverage"/>
    /// (STIX Two Math and DejaVu Sans below about 19 px, where the flag is
    /// under 0.9 px thick) that row is drawn at full coverage: the profile's
    /// row, and the flag's top row from the first column of its plateau
    /// (returned as <c>ThickFromCol</c>, -1 when nothing is thickened), which
    /// <see cref="JoinFlag"/> fills in. The flag and the bar are then one
    /// opaque row, as the old rule was at those sizes and as every rule is at
    /// least a pixel (<see cref="BoxStyle.RadicalRuleThickness"/>), rather
    /// than a grey one; the layout is unchanged, since the band is still one
    /// row.
    /// </para>
    /// </summary>
    private static (int TopRow, byte[] Profile, int LastFullCol, bool CapTrimmed, int ThickFromCol) MeasureFlag(RgbaGlyphBitmap bm, ManagedFontRasterizer.TopSnap snap)
    {
        if (bm.Rgba is null || bm.Width <= 0 || bm.Height <= 0)
            return (0, [], bm.Width - 1, false, -1);

        var w = bm.Width;
        var h = bm.Height;
        var data = bm.Rgba;
        byte Alpha(int col, int row) => data[(row * w + col) * 4 + 3];
        int RowMax(int row)
        {
            var max = 0;
            for (var col = 0; col < w; col++) max = Math.Max(max, Alpha(col, row));
            return max;
        }

        var top = Math.Max(0, snap.InkTopRow);
        while (top < h && RowMax(top) == 0) top++;
        if (top == h) return (0, [], w - 1, false, -1);

        var topMax = RowMax(top);
        var last = w - 1;
        while (last > 0 && Alpha(last, top) < topMax - FlagProfileTolerance) last--;

        var bottom = top;
        while (bottom < h && Alpha(last, bottom) > 0) bottom++;
        var capTrimmed = snap.TopStrokeRows > 0 && bottom - top > snap.TopStrokeRows;
        if (capTrimmed) bottom = top + snap.TopStrokeRows;
        while (bottom - 1 > top && Alpha(last, bottom - 1) < FlagTailMinAlpha) bottom--;

        var profile = new byte[bottom - top];
        for (var y = top; y < bottom; y++) profile[y - top] = Alpha(last, y);

        var thickFrom = -1;
        if (profile.Length == 1 && profile[0] < FlagFullCoverage)
        {
            thickFrom = last;
            while (thickFrom > 0 && Alpha(thickFrom - 1, top) >= topMax - FlagProfileTolerance) thickFrom--;
            profile[0] = 255;
        }
        return (top, profile, last, capTrimmed, thickFrom);
    }

    /// <summary>
    /// The radical bitmap with its flag's right end filled in: every column
    /// right of the flag's last full-coverage column gets that column's
    /// pixels down the flag's band, so the flag runs at full coverage to the
    /// bitmap's right edge, where the vinculum (the same column, repeated)
    /// takes over. Filling the end inside the bitmap, rather than drawing the
    /// bar over it, writes each pixel of the join once: blending the bar over
    /// the antialiased end would darken it past the flag's own coverage.
    /// A flag thinner than a pixel first gets its top row, from
    /// <paramref name="thickFromCol"/> to the last full column, at the
    /// profile's full coverage (see <see cref="MeasureFlag"/>).
    /// </summary>
    private static RgbaGlyphBitmap JoinFlag(RgbaGlyphBitmap bm, int topRow, byte[] profile, int lastFullCol, int thickFromCol)
    {
        if (bm.Rgba is null || profile.Length == 0 || (lastFullCol >= bm.Width - 1 && thickFromCol < 0)) return bm;
        var w = bm.Width;
        var rgba = (byte[])bm.Rgba.Clone();
        if (thickFromCol >= 0)
        {
            for (var col = thickFromCol; col <= lastFullCol; col++)
                rgba[(topRow * w + col) * 4 + 3] = profile[0];
        }
        for (var y = topRow; y < topRow + profile.Length; y++)
        {
            var src = (y * w + lastFullCol) * 4;
            for (var col = lastFullCol + 1; col < w; col++)
                Array.Copy(rgba, src, rgba, (y * w + col) * 4, 4);
        }
        return bm with { Rgba = rgba };
    }

    private bool HasScaledGlyph => _radicalScaled.Rgba is not null && _radicalScaled.Width > 0;

    /// <summary>Which of the three rendering paths drew the radical (see the
    /// class summary): 1 MATH-stretchy, 2 scaled base glyph, 3 parametric.</summary>
    internal int Path => _radicalFont is not null ? 1 : HasScaledGlyph ? 2 : 3;

    /// <summary>The pixels-per-em the radical's glyph was rasterized at: the
    /// box's font size on path 1, that size times the scale on path 2.</summary>
    internal float RadicalGlyphSize => _radicalFont is not null ? _fontSize : _fontSize * _radicalScaledFactor;

    /// <summary>Whether the cap at the flag's own stroke trimmed the band: the
    /// scan down the flag's last full column ran past the rows the stroke
    /// touches (into the stem, or the curve under a sub-pixel flag), so the
    /// bar, and the rows the layout reserves for it, are fewer than it found.</summary>
    internal bool StrokeCapTrimmedBand => _strokeCapTrimmedBand;

    /// <summary>Width of whichever radical-rendering path is active.</summary>
    private float RadicalWidth =>
        _radicalFont is not null ? _radicalFont.Width :
        HasScaledGlyph ? _radicalScaled.Width :
        _hookWidth;

    /// <summary>Vinculum thickness for the active path's layout. Paths 1 and 2
    /// draw the vinculum as the flag's own column repeated (see
    /// <see cref="_flagProfile"/> for why not the V's diagonal), and the
    /// layout counts every pixel row that bar touches, its partially covered
    /// bottom row included. Counting the coverage instead, or rounding it,
    /// lets that bottom row sit in the gap: at 24 px the radicand's own
    /// antialiased top then lands on the row directly under it, and the two
    /// touch. Whole rows also keep the radical's height an integer away from
    /// the integer-row rule this replaced, so its floored placement moves
    /// by whole rows and the flag still starts on its snapped row. Path 3
    /// (parametric) has no glyph to take it from, so it falls back to
    /// <see cref="BoxStyle.RadicalRuleThickness"/>.</summary>
    private float VinculumThickness =>
        _flagProfile.Length > 0 ? _flagProfile.Length : _ruleThickness;

    public override float Width => _radicalShiftX + RadicalWidth + _radicand.Width + _gap;
    public override float Height => _heightWithIndex;
    public override float Depth => _depthValue;

    public override void Draw(RgbaImageRenderer renderer, float penX, float baselineY, BoxStyle style)
    {
        // Everything radical-side shifts right by _radicalShiftX (zero in the
        // no-index case), which JoinAt and RadicandX fold in.
        var join = JoinAt(penX, baselineY, style);
        if (_index is not null)
        {
            // Index draws first, at its raised position. The index uses its
            // own (caller-supplied) BoxStyle — typically the parent style's
            // Smaller().Smaller() — so the small "n" is rasterized at the
            // appropriate em size; we just place the box. Where the radicand's
            // ink raised the glyph, the index rises with it, so the V's arm
            // keeps its distance from the index. On the glyph paths it is
            // placed from the glyph's top-left pixel, at the offset the
            // constructor found clear of the glyph's ink.
            if (join is not null)
                _index.Draw(renderer, join.GlyphX + _indexGlyphX, join.GlyphY + _indexGlyphY, style);
            else
                _index.Draw(renderer, penX + _indexX, baselineY - _indexBaselineLift, style);
        }

        if (join is not null)
        {
            DrawWithGlyph(renderer, join, RadicandX(penX), baselineY, style);
            return;
        }
        DrawParametric(renderer, penX + _radicalShiftX, baselineY, style);
    }

    /// <summary>
    /// Where <see cref="Draw"/> puts the radical's glyph, its flag and the
    /// vinculum continuing it, for the box drawn at <paramref name="penX"/>
    /// and <paramref name="baselineY"/> with <paramref name="style"/>, in
    /// surface pixels; null on the parametric path, which has no flag. Draw
    /// takes its geometry from here and records nothing, so a test that asks
    /// for the join at the pen a scene drew the box at gets the numbers Draw
    /// drew with, and finds the join from the layout's own numbers instead of
    /// searching the image.
    /// <para>
    /// The bar's rows are decided here in whole rows, and the glyph always
    /// goes with them: its top is the bar's top less the flag's top row, so
    /// wherever the bar is raised, the glyph is raised with it and the two stay
    /// joined. They start where the layout puts the glyph, floored as every
    /// box's pixels are, so the glyph never lands below its own box; but the
    /// floor of a float alone left whether a row of the gap stayed clear to the
    /// float phase (STIX Two Math <c>\sqrt{\frac{a}{b}}</c> at 22.2 px kept 2
    /// clear rows of a 2.66 px gap where 3 fit). So bar and glyph are raised,
    /// where they have to be, until the row under the bar is
    /// <see cref="_gapRows"/> whole rows above the row the radicand's layout
    /// height starts in; the layout reserved that row (see
    /// <see cref="_gapRowReserve"/>), so this raise only ever undoes float
    /// noise. The radicand's own ink can start a row or two above that row too
    /// (an antialiased top above its layout height, at sizes below 12 px), so
    /// bar and glyph go higher still where the bar would otherwise leave no
    /// clear row, into the headroom the layout reserves for it (see
    /// <see cref="_raiseRowReserve"/>) and, past that, above the box:
    /// <see cref="RadicandInkTop"/> finds the radicand's top inked row under
    /// the bar by drawing it, which is why this takes the style. An index rises
    /// with the glyph by the rows the radicand's ink raised it
    /// (<see cref="RadicalJoin.InkRaise"/>; see <see cref="Draw"/>).
    /// </para>
    /// </summary>
    internal RadicalJoin? JoinAt(float penX, float baselineY, BoxStyle style)
    {
        if (Path == 3) return null;
        var x0 = (int)MathF.Floor(penX + _radicalShiftX);
        var barLeft = x0 + _joinedRadical.Width;
        var barRight = Math.Max(barLeft, (int)MathF.Ceiling(RadicandX(penX) + _radicand.Width + _gap));
        var placed = Math.Min(
            (int)MathF.Floor(GlyphTop(baselineY) + RowSlack) + _flagTopRow + _flagProfile.Length,
            (int)MathF.Floor(baselineY - _radicand.Height) - _gapRows);
        var below = placed;
        if (RadicandInkTop(RadicandX(penX), baselineY, barLeft, barRight, below, style) is { } inkTop)
            below = inkTop - 1;
        var flagTopY = below - _flagProfile.Length;
        return new RadicalJoin(x0, flagTopY - _flagTopRow, flagTopY, _flagProfile.Length, x0 + _flagLastFullCol, barLeft, barRight,
            _joinedRadical.Height, placed - below);
    }

    /// <summary>How far a float may fall short of, or run past, a whole row and
    /// still count as on it, so float noise never decides a row: 0.12 em at
    /// 25 px is 3 px, which must not come out as 3.0000002 and take a fourth
    /// row; and a radical drawn at the baseline its own height put it at
    /// (<see cref="BoxRasterizer.RenderToRgba"/> does) has its glyph's top on a
    /// row boundary, where <c>margin + h - h</c> can floor to the row above.</summary>
    private const float RowSlack = 1e-3f;

    /// <summary>Scratch renderers for <see cref="RadicandInkTop"/>, one per
    /// measurement in flight (a radicand holding a radical measures its own
    /// radicand while the outer one is being measured). Pooled so each keeps
    /// its own glyph table; its fonts and glyph rasters are the shared
    /// rasterizer's (<see cref="BoxStyle.SharedRasterizer"/>). The table is
    /// bounded, since the pool outlives every render: see
    /// <see cref="InkScratchSizesKept"/>.</summary>
    private static readonly System.Collections.Concurrent.ConcurrentBag<InkScratchRenderer> InkScratch = new();

    /// <summary>
    /// The most font sizes a pooled scratch renderer has measured radicands
    /// at. A renderer's glyph cache keeps every glyph it has drawn, keyed by
    /// font, rounded size and rune, and the pool keeps its renderers for the
    /// process's life (RenderToRgba disposes its own after every render), so a
    /// radical drawn at ever new sizes would grow it without end: measured at
    /// 1000 STIX Two Math sizes, <c>\sqrt{abcdefghijklm}</c> left 379 KiB in the
    /// pool against fe09d4a's 30 KiB. A scratch renderer that has measured at
    /// more sizes than this (font and rounded size, as its glyph cache keys
    /// them) is disposed, which clears its glyph table, and dropped rather than
    /// pooled, so a pooled renderer keeps the glyphs of at most this many
    /// radical sizes, and the pool holds no more renderers than measurements
    /// were ever in flight at once. A text at a handful of sizes keeps its
    /// renderer; one at ever new sizes starts a new table each time a renderer
    /// passes this many, its glyphs still served by the shared rasterizer.
    /// </summary>
    internal const int InkScratchSizesKept = 8;

    /// <summary>A pooled scratch renderer and the font sizes it has measured
    /// radicands at.</summary>
    private sealed class InkScratchRenderer
    {
        // Lent the shared rasterizer, as RenderToRgba's renderer is, so the
        // radicand's glyphs come from the rasters the real draw uses and a
        // renderer dropped from the pool takes no parsed font with it.
        public readonly RgbaImageRenderer Renderer = new(1, 1, BoxStyle.SharedRasterizer);
        public readonly HashSet<(string FontPath, float Size)> Sizes = [];
    }

    /// <summary>
    /// The topmost pixel row the radicand inks, drawn at <paramref name="radicandX"/>
    /// and <paramref name="baselineY"/>, within columns [<paramref name="x0"/>,
    /// <paramref name="x1"/>), if that row is at or above <paramref name="bottomRow"/>;
    /// null when the radicand inks nothing there.
    /// <para>
    /// What is measured does not depend on <paramref name="bottomRow"/>, which
    /// <see cref="JoinAt"/> keeps at least a row above the radicand's top row:
    /// the radicand's ink above that row, kept per position in
    /// <see cref="_inkTops"/>, and the bottom row applied to it after. Measuring
    /// draws the radicand, and a radicand that holds a radical is drawn twice at
    /// the same place, inside this measurement and for real; the second draw
    /// finds its own measurement kept, so a nesting n deep draws its innermost
    /// radicand n + 1 times rather than 2^n.
    /// </para>
    /// </summary>
    private int? RadicandInkTop(float radicandX, float baselineY, int x0, int x1, int bottomRow, BoxStyle style)
    {
        if (x1 <= x0) return null;
        // A whole-pixel shift moves the ink by the same whole pixels, so the
        // measurement is kept by sub-pixel phase, relative to the pixel the
        // radicand's pen and baseline fall in.
        if (BypassInkMemo.Value)
            return MeasureInkTop(radicandX, baselineY, x0, x1, style) is { } measured && measured <= bottomRow ? measured : null;
        var originX = (int)MathF.Floor(radicandX);
        var originY = (int)MathF.Floor(baselineY);
        var key = new InkKey(radicandX - originX, baselineY - originY, x0 - originX, x1 - originX, style.FontPath, style.FontSize);
        if (!_inkTops.TryGetValue(key, out var top))
        {
            top = MeasureInkTop(radicandX, baselineY, x0, x1, style) is { } row ? row - originY : NoInk;
            if (_inkTops.Count >= InkTopsKept) _inkTops.Clear();
            _inkTops[key] = top;
        }
        return top != NoInk && originY + top <= bottomRow ? originY + top : null;
    }

    /// <summary>
    /// The radicand's topmost inked row within columns [<paramref name="x0"/>,
    /// <paramref name="x1"/>), above the row its layout height starts in; null
    /// when it inks nothing there. The radicand is drawn into a scratch surface
    /// whose content transform is an integer translation, so it computes every
    /// position exactly as the real draw does and only its pixel writes move:
    /// the rows found are the rows the real draw inks.
    /// </summary>
    private int? MeasureInkTop(float radicandX, float baselineY, int x0, int x1, BoxStyle style)
    {
        // Any coverage counts as ink, whatever the foreground's own alpha.
        var measure = style with { Foreground = new RGBAColor32(0, 0, 0, 255) };
        var lastRow = (int)MathF.Floor(baselineY - _radicand.Height) - 1;
        var maxRows = (int)MathF.Ceiling(_radicand.TotalHeight + _fontSize) + 4;
        if (!InkScratch.TryTake(out var pooled)) pooled = new InkScratchRenderer();
        pooled.Sizes.Add((style.FontPath, MathF.Round(_fontSize)));
        var scratch = pooled.Renderer;
        try
        {
            for (var rows = 8; ; rows *= 2)
            {
                var top = lastRow - rows + 1;
                scratch.Resize((uint)(x1 - x0), (uint)rows);
                scratch.ContentTransform = new ContentTransform(Rotation90.None, 1f, -x0, -top);
                _radicand.Draw(scratch, radicandX, baselineY, measure);
                var first = FirstInkedRow(scratch.Surface);
                // Ink on the window's top row may go on above it: look again, taller.
                if (first != 0 || rows >= maxRows) return first < 0 ? null : top + first;
            }
        }
        finally
        {
            scratch.ContentTransform = ContentTransform.Identity;
            if (pooled.Sizes.Count > InkScratchSizesKept) scratch.Dispose();
            else InkScratch.Add(pooled);
        }
    }

    /// <summary>
    /// How far the index, its pen and baseline at (<paramref name="ox"/>,
    /// <paramref name="oy"/>) from the glyph's top-left pixel, must move, in
    /// whole pixels, for a clear pixel to lie between its ink and the glyph's
    /// (diagonal neighbours counting as touching), and where its leftmost ink
    /// then is, in the same frame (null for an index with no ink, which is
    /// not moved). The fewest pixels win, and of those the
    /// fewest to the left, since a move left widens the box; a move up stops
    /// where the index's top would rise above the row over the bar's top
    /// (see <see cref="IndexRowsAboveBar"/>), an index whose top starts
    /// above that row is first moved down to it, and the index never moves
    /// right, towards the stem. Moving left past the glyph always clears
    /// it, so a move is always found.
    /// <para>
    /// The index is drawn into a scratch surface at the offset Draw will use
    /// and the glyph is <see cref="_joinedRadical"/> as Draw blits it, so the
    /// pixels compared are the pixels drawn. The index draws with
    /// <paramref name="style"/>'s font, as Draw passes it.
    /// </para>
    /// </summary>
    private (int Dx, int Dy, int? InkLeft) IndexMoveClearOfGlyph(Box index, float ox, float oy, BoxStyle style)
    {
        var glyph = _joinedRadical;
        // Room around the index's box for ink its metrics do not hold (a
        // text run is placed by the face's ascent, not its ink), so the
        // window starts well clear of it on every side.
        var pad = (int)MathF.Ceiling(_fontSize + index.TotalHeight + index.Width) + 2;
        var left = (int)MathF.Floor(MathF.Min(0f, ox)) - pad;
        var top = (int)MathF.Floor(MathF.Min(0f, oy - index.Height)) - pad;
        var right = (int)MathF.Ceiling(MathF.Max(glyph.Width, ox + index.Width)) + pad;
        var bottom = (int)MathF.Ceiling(MathF.Max(glyph.Height, oy + index.Depth)) + pad;

        var ink = new List<(int X, int Y)>();
        var measure = style with { Foreground = new RGBAColor32(0, 0, 0, 255) };
        if (!InkScratch.TryTake(out var pooled)) pooled = new InkScratchRenderer();
        pooled.Sizes.Add((style.FontPath, MathF.Round(_fontSize)));
        var scratch = pooled.Renderer;
        try
        {
            // The index is drawn at (ox - left, oy - top), the window's own
            // pixels, rather than at (ox, oy) under a content transform: a
            // text run truncates its glyphs' positions, and truncation rounds
            // a negative coordinate (an index above or left of the glyph's
            // top-left pixel) the other way from a positive one, which put
            // the index a row higher on the canvas than it was measured. In
            // the window, as on the canvas, every coordinate is positive, and
            // a whole-pixel shift between the two moves the ink by exactly
            // that shift.
            scratch.Resize((uint)(right - left), (uint)(bottom - top));
            scratch.ContentTransform = ContentTransform.Identity;
            index.Draw(scratch, ox - left, oy - top, measure);
            var surface = scratch.Surface;
            for (var y = 0; y < surface.Height; y++)
                for (var x = 0; x < surface.Width; x++)
                    if (surface.Pixels[(y * surface.Width + x) * 4 + 3] != 0) ink.Add((x + left, y + top));
        }
        finally
        {
            scratch.ContentTransform = ContentTransform.Identity;
            if (pooled.Sizes.Count > InkScratchSizesKept) scratch.Dispose();
            else InkScratch.Add(pooled);
        }
        if (ink.Count == 0) return (0, 0, null);

        // The radical's ink: the glyph, and the bar's band carried on to its
        // right, where an index wider than the hook could reach.
        bool RadicalInk(int x, int y) =>
            y >= 0 && y < glyph.Height && x >= 0 &&
            (x < glyph.Width ? glyph.Rgba[(y * glyph.Width + x) * 4 + 3] != 0
                             : y >= _flagTopRow && y < _flagTopRow + _flagProfile.Length);
        bool ClearAt(int dx, int dy)
        {
            foreach (var (x, y) in ink)
                for (var ny = y + dy - 1; ny <= y + dy + 1; ny++)
                    for (var nx = x + dx - 1; nx <= x + dx + 1; nx++)
                        if (RadicalInk(nx, ny)) return false;
            return true;
        }

        int inkLeft = int.MaxValue, inkRight = int.MinValue, inkTop = int.MaxValue;
        foreach (var (x, y) in ink)
        {
            inkLeft = Math.Min(inkLeft, x);
            inkRight = Math.Max(inkRight, x);
            inkTop = Math.Min(inkTop, y);
        }
        // The highest the index's top may go is the pixel form of the
        // constructor's cap, and it holds for an index that starts higher
        // too: the cap put the index's box top at the vinculum's in float,
        // but a text run floors its rectangle's top and truncates each
        // glyph's, so its ink can start a row above where its box says, and
        // its antialiased top a row above that (before this move the index's
        // ink started two rows over the bar at 60 of RadicalJoinTests' 1429
        // index points). Such an index moves down to it (rise is then
        // negative), and no further.
        var rise = inkTop - (_flagTopRow - IndexRowsAboveBar);
        var down = Math.Max(0, -rise);
        var maxUp = Math.Max(0, rise);
        // Every index pixel two columns left of the glyph is clear of it.
        var maxLeft = Math.Max(0, inkRight + 2);
        for (var cost = 0; cost <= maxLeft + maxUp; cost++)
            for (var leftMove = Math.Max(0, cost - maxUp); leftMove <= Math.Min(cost, maxLeft); leftMove++)
                if (ClearAt(-leftMove, down - (cost - leftMove)))
                    return (-leftMove, down - (cost - leftMove), inkLeft - leftMove);
        return (-maxLeft, down, inkLeft - maxLeft);
    }

    /// <summary>How many rows above the bar's top row the index's ink may
    /// start, when <see cref="IndexMoveClearOfGlyph"/> moves it up: one, the
    /// row the layout's cap already allows (the cap puts the index's box top
    /// at the vinculum's, and a text run's ink can start a row above its
    /// box). No further, so the index does not rise past the vinculum.</summary>
    private const int IndexRowsAboveBar = 1;

    /// <summary>What <see cref="MeasureInkTop"/> found, per <see cref="InkKey"/>: the
    /// radicand's top inked row relative to the baseline's pixel row, or
    /// <see cref="NoInk"/>. Boxes may be shared between threads.</summary>
    private readonly System.Collections.Concurrent.ConcurrentDictionary<InkKey, int> _inkTops = new();

    /// <summary>How many positions <see cref="_inkTops"/> keeps before it starts
    /// over: a box drawn at ever new sub-pixel positions must not grow it without
    /// end.</summary>
    private const int InkTopsKept = 64;

    private const int NoInk = int.MinValue;

    /// <summary>A test's switch: while it is true on the current flow,
    /// <see cref="RadicandInkTop"/> measures every time and keeps nothing, as
    /// before <see cref="_inkTops"/> was kept, so a test can compare the two
    /// draws byte for byte. An <see cref="AsyncLocal{T}"/>, so a test that sets
    /// it changes nothing for tests running beside it.</summary>
    internal static readonly AsyncLocal<bool> BypassInkMemo = new();

    /// <summary>Where the radicand was measured: the sub-pixel phase of its pen
    /// and baseline, the columns measured relative to the pen's pixel, and the
    /// font the draw passed, which a radicand's text is drawn with.</summary>
    private readonly record struct InkKey(float PhaseX, float PhaseY, int Left, int Right, string FontPath, float FontSize);

    /// <summary>The first row of <paramref name="image"/> with any alpha, or -1.</summary>
    private static int FirstInkedRow(RgbaImage image)
    {
        var px = image.Pixels;
        for (var y = 0; y < image.Height; y++)
            for (var i = y * image.Width * 4 + 3; i < (y + 1) * image.Width * 4; i += 4)
                if (px[i] != 0) return y;
        return -1;
    }

    /// <summary>The radical glyph's top-left corner, the flag's top row and
    /// band height, its rightmost full-coverage column, the vinculum's first
    /// column (the glyph's right edge) and one past its last, the glyph's
    /// height in rows, all in surface pixels, and how many rows the radicand's
    /// ink raised bar and glyph past where the whole-row gap put them.</summary>
    internal sealed record RadicalJoin(int GlyphX, int GlyphY, int FlagTopY, int FlagRows, int FlagLastFullX, int BarStartX, int BarEndX, int GlyphRows,
        int InkRaise);

    /// <summary>The radicand's pen position for the box drawn at
    /// <paramref name="penX"/>: past the index's shift and the radical.</summary>
    private float RadicandX(float penX) => penX + _radicalShiftX + RadicalWidth;

    /// <summary>The radical glyph's top edge as the layout places it, for the
    /// box's baseline at <paramref name="baselineY"/>, on paths 1 and 2.</summary>
    private float GlyphTop(float baselineY)
    {
        // Path 1 is bottom-anchored: the bitmap's bottom edge lands at
        // baselineY + _radicalGlyphDepth (= radicand.Depth +
        // extraDescender). That keeps the V's tip just below the radicand
        // even when the picked variant overshoots requiredHeight.
        if (_radicalFont is not null)
            return baselineY + _radicalGlyphDepth - _joinedRadical.Height;
        // Path 2 anchors to the radical's own top (_radicalH), not the box's
        // outer Height: the latter includes any index lift and would float
        // the radical glyph upward when an index extends above.
        return baselineY - _radicalH;
    }

    /// <summary>
    /// Paths 1 and 2: blit the radical glyph, its flag's end filled in (see
    /// <see cref="JoinFlag"/>), where <paramref name="join"/> puts it, draw
    /// the radicand to its right, and extend the vinculum across the
    /// radicand as the glyph's own top stroke continued (see
    /// <see cref="DrawVinculum"/>): its top row comes from the snapped
    /// outline and its profile from the flag's last full-coverage column
    /// (see <see cref="MeasureFlag"/>), so the bar joins the flag without a
    /// step or gap. On path 2 (a font with a √ glyph but no MATH stretch
    /// coverage, e.g. DejaVu Sans) the glyph's own bottom-hook tip lands
    /// somewhere near the radicand's bottom; exact alignment depends on the
    /// font's glyph design, but the result is much closer to a real radical
    /// than the parametric V.
    /// </summary>
    private void DrawWithGlyph(RgbaImageRenderer renderer, RadicalJoin join, float radicandX, float baselineY, BoxStyle style)
    {
        renderer.DrawGlyphBitmap(join.GlyphX, join.GlyphY, _joinedRadical, style.Foreground);
        _radicand.Draw(renderer, radicandX, baselineY, style);
        DrawVinculum(renderer, join, style);
    }

    /// <summary>
    /// The vinculum of paths 1 and 2: the flag's column repeated, row by row,
    /// from the glyph's right edge (where the filled-in flag ends) to past
    /// the radicand. Each row is the flag's own coverage on that row, so the
    /// bar has the flag's top edge, bottom edge and weight.
    /// </summary>
    private void DrawVinculum(RgbaImageRenderer renderer, RadicalJoin join, BoxStyle style)
    {
        var fg = style.Foreground;
        for (var r = 0; r < _flagProfile.Length; r++)
        {
            // The same tint the glyph blit applies to its own alpha, so a bar
            // row and the flag row beside it come out identical.
            var a = (byte)((_flagProfile[r] * fg.Alpha + 127) / 255);
            if (a == 0) continue;
            renderer.FillRectangle(
                new RectInt(new PointInt(join.BarEndX, join.FlagTopY + r + 1), new PointInt(join.BarStartX, join.FlagTopY + r)),
                new RGBAColor32(fg.Red, fg.Green, fg.Blue, a));
        }
    }

    /// <summary>
    /// Parametric fallback for fonts with no MATH coverage of '√': two
    /// straight strokes forming a check-mark shape, plus the vinculum.
    /// </summary>
    private void DrawParametric(RgbaImageRenderer renderer, float penX, float baselineY, BoxStyle style)
    {
        float radicandX = penX + _hookWidth;
        float radicandTop = baselineY - _radicand.Height;
        float radicandBottom = baselineY + _radicand.Depth;
        float vinculumY = radicandTop - _gap;

        // Radicand.
        _radicand.Draw(renderer, radicandX, baselineY, style);

        // Vinculum: horizontal rule across the top of the radicand. The
        // right edge anchors to the radicand (not "penX + Width") so we
        // don't double-count the index shift — penX here is already the
        // post-shift radicalPenX.
        var vincRight = (int)MathF.Ceiling(radicandX + _radicand.Width + _gap);
        var vinc = new RectInt(
            new PointInt(vincRight, (int)MathF.Ceiling(vinculumY + _ruleThickness / 2f)),
            new PointInt((int)MathF.Floor(penX + _hookWidth - _ruleThickness / 2f), (int)MathF.Floor(vinculumY - _ruleThickness / 2f)));
        renderer.FillRectangle(vinc, style.Foreground);

        // Hook: two straight strokes forming a check-mark shape.
        // Top point of the hook = (penX + hookWidth, vinculumY).
        // Bottom-tip = ~one-third down from baseline (visual sweet spot).
        // Left-shoulder = (penX, vinculumY + 0.4*hookHeight).
        float hookTopX = penX + _hookWidth;
        float hookTopY = vinculumY;
        float hookTipX = penX + _hookWidth * 0.45f;
        float hookTipY = radicandBottom;
        float hookLeftX = penX;
        float hookLeftY = vinculumY + (radicandBottom - vinculumY) * 0.35f;

        int thickness = (int)MathF.Max(1f, _ruleThickness);
        renderer.DrawLine(hookTopX, hookTopY, hookTipX, hookTipY, style.Foreground, thickness);
        renderer.DrawLine(hookTipX, hookTipY, hookLeftX, hookLeftY, style.Foreground, thickness);
    }
}
