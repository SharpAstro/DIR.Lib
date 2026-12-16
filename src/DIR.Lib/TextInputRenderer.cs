using System;
using DIR.Lib;

namespace DIR.Lib;

/// <summary>
/// Renders a single-line text input field onto any <see cref="Renderer{TSurface}"/>.
/// Works with VkRenderer (GPU) and RgbaImageRenderer (TUI).
/// </summary>
public static class TextInputRenderer
{
    /// <summary>
    /// The palette every field draws with. Defaults to the scheme this renderer has always used, so a
    /// consumer that sets nothing is unchanged.
    /// </summary>
    /// <remarks>
    /// Set it once when the theme MOVES, not per frame, the same contract <see cref="TabBar{TSurface}.Colors"/>
    /// carries: <see cref="TextInputColors.FromPalette"/> derives eight colours, and doing that per
    /// draw would rebuild them for every field on screen every frame.
    /// <para>
    /// A static because a text field is drawn from a dozen call sites across a consumer's tabs and an
    /// app has one input style, not one per caller — but it is the DEFAULT, not the only answer. A
    /// field that genuinely differs (one inlaid in a 33px toolbar chip, which cannot afford the fill,
    /// the border and a full-strength selection on top of each other) passes its own palette to the
    /// call. Before that was possible the only way through was to assign this static, draw, and assign
    /// it back — a global mutated around one draw, which is a race the moment anything else paints.
    /// </para>
    /// </remarks>
    public static TextInputColors Colors { get; set; } = new TextInputColors();

    /// <summary>
    /// The inset between the field's left/right edge and its text, in the units
    /// <paramref name="fontSize"/> is given in.
    /// <para>
    /// Stated once and read by both halves, because <see cref="Layout.Content.TextInput"/> made the two
    /// halves separate: the layout engine has to reserve room for the inset when it measures the field, and
    /// <see cref="Render"/> has to leave exactly that much when it draws. A literal in each is the shape
    /// where a later tweak to one silently mis-sizes the other -- the sample text fitting the box in the
    /// measure pass and being clipped in the paint.
    /// </para>
    /// </summary>
    public static float HorizontalPadding(float fontSize) => fontSize * 0.4f;

    /// <summary>
    /// The extra leading inset a field needs when it carries a
    /// <see cref="Layout.Content.TextInput.LeadingIcon"/>: the mark itself, plus the gap between it and the
    /// text. Zero without one, so a plain field measures and paints byte-identically to before.
    /// </summary>
    /// <remarks>
    /// Here, beside <see cref="HorizontalPadding"/>, and for the same reason that one is: the measure pass
    /// has to reserve this room and <see cref="Render"/> has to leave exactly it, and a literal in each is
    /// the shape where a later tweak to one silently mis-sizes the other.
    /// <para>
    /// The gap is a little under the side padding, so the mark sits closer to the text it labels than to
    /// the field's own edge.
    /// </para>
    /// </remarks>
    public static float LeadingRoom(float fontSize, bool hasLeadingIcon)
        => hasLeadingIcon ? fontSize * (LeadingIconRatio + 0.28f) : 0f;

    /// <summary>
    /// Fraction of the font size the leading mark takes: a <b>cap height</b>, where an unsized
    /// <see cref="Layout.Content.Icon"/> beside a run takes an x-height
    /// (<see cref="Layout.Content.Icon.TextSizeRatio"/>).
    /// <para>
    /// The two are deliberately different, because the two marks do different jobs. A caret next to a label
    /// MODIFIES that label — it is punctuation on the end of a phrase, and matching the lowercase body is
    /// what makes it read as part of it. A field's leading mark is a PEER of the text: it is the first thing
    /// looked at, it has to carry from across a window, and it is what says the box is a query box at all.
    /// At an x-height it measures correct and reads as a speck, which is what trying the smaller ratio here
    /// first showed.
    /// </para>
    /// <para>
    /// Cap height is safe here where it would not be for a filled caret, because the kinds that make sense
    /// as a field affordance are outlined — a ring weighs far less than a solid triangle of the same box.
    /// </para>
    /// </summary>
    public const float LeadingIconRatio = 0.72f;

    /// <summary>The mark's own size inside the room <see cref="LeadingRoom"/> reserves.</summary>
    public static float LeadingIconSize(float fontSize) => fontSize * LeadingIconRatio;

    /// <summary>
    /// How wide the caret is drawn, and therefore how much room the scroll has to leave for it at the
    /// right-hand edge. Stated once rather than as a literal in the caret's rect, because the scroll has
    /// to reserve exactly what the caret occupies: reserving less puts the caret half outside the field at
    /// the end of an over-long value, which is the one position it is most often in.
    /// </summary>
    private const int CaretWidthPx = 2;

    /// <summary>
    /// Where the field's first glyph lands, given the field's own left edge. The third reader of the
    /// insets above, after the measure pass and the paint: <see cref="CaretIndexAt"/> has to start from
    /// exactly the origin <see cref="Render"/> drew from, or a click resolves to a different character
    /// than the caret was painted at -- off by the padding, which at a normal font size is most of a
    /// character.
    /// </summary>
    public static int TextOriginX(int x, float fontSize, float leadingRoom)
        => x + (int)HorizontalPadding(fontSize) + (int)MathF.Round(leadingRoom);

    /// <summary>
    /// Which character boundary a pointer at <paramref name="pointerX"/> lands on: the inverse of the
    /// measurement <see cref="Render"/> places the caret with, so a click puts the caret under the
    /// pointer and a drag selects exactly the glyphs it crossed.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Measured through the same chain the text was drawn with</b>, for the reason the forward
    /// direction is: with a fallback in play the primary face reports zero advance for a glyph it lacks,
    /// so a mapping done through the primary alone collapses every position past the first CJK character
    /// onto one index.
    /// </para>
    /// <para>
    /// <b>Prefix widths, not a sum of advances.</b> A shaped run is not the concatenation of its glyphs
    /// -- kerning and ligatures move the boundaries -- so the only honest question is how wide the text
    /// UP TO a boundary is, which is what the caret is positioned by. That makes the widths monotonic in
    /// the boundary index, which is what lets this binary search them instead of walking: a click costs
    /// about log2(n) measures, against n for a scan, and it is the same measure the paint already does
    /// once a frame.
    /// </para>
    /// <para>
    /// Answers against the committed <see cref="TextInputState.Text"/>, never the preedit. While an input
    /// method is composing, the caret inside the composition belongs to the IME, and moving the field's
    /// own caret to a pointer would place it among characters the field does not yet own.
    /// </para>
    /// </remarks>
    /// <param name="x">The field's left edge -- the same one handed to <see cref="Render"/>, not the text origin.</param>
    /// <param name="pointerX">Pointer position in the same space as <paramref name="x"/>.</param>
    /// <returns>A boundary in <c>[0, Text.Length]</c>, never inside a surrogate pair.</returns>
    public static int CaretIndexAt<TSurface>(
        Renderer<TSurface> renderer,
        TextInputState state,
        int x,
        string fontFamily, float fontSize,
        float pointerX,
        FontFallbackResolver? fallback = null,
        float leadingRoom = 0f)
    {
        // What was DRAWN, which for a masked field is its bullets: the widths searched below have to be the
        // widths the paint laid out, or a click on a password lands where the typed characters would be.
        var text = state.DrawnText;
        if (text.Length == 0 || string.IsNullOrEmpty(fontFamily))
        {
            return 0;
        }

        // The field's own scroll goes back on before the widths are searched: the paint drew boundary i at
        // (origin - offset + width(i)), so the pointer has to be moved into the same unscrolled frame the
        // widths are measured in. Rounded exactly as the paint rounds it, or a click on a scrolled field
        // lands a pixel out at the far end of a long value -- which is a character at a small size.
        var target = pointerX - TextOriginX(x, fontSize, leadingRoom) + (int)MathF.Round(state.ScrollOffsetPx);
        if (target <= 0f)
        {
            return 0;
        }

        float WidthOf(int chars) => fallback is not null
            ? fallback.Measure(renderer, text[..chars], fontSize).Width
            : renderer.MeasureText(text.AsSpan(0, chars), fontFamily, fontSize).Width;

        // The last boundary whose text still ends left of the pointer.
        var lo = 0;
        var hi = text.Length;
        while (lo < hi)
        {
            var mid = (lo + hi + 1) / 2;
            if (WidthOf(mid) <= target) lo = mid; else hi = mid - 1;
        }

        // A caret goes to the NEARER boundary, not the one before: clicking the right half of a character
        // means "after it", which is how every other text box behaves and what makes click-then-type land
        // where it looks like it will.
        var index = lo;
        if (lo < text.Length && WidthOf(lo + 1) - target < target - WidthOf(lo))
        {
            index = lo + 1;
        }

        // A surrogate pair is one glyph and has no boundary through the middle of it. The measurement
        // cannot say so -- a lone high surrogate has no advance of its own -- so the pair is stepped off
        // here rather than left to produce an index that splits a character on the next keystroke.
        if (index > 0 && index < text.Length
            && char.IsLowSurrogate(text[index]) && char.IsHighSurrogate(text[index - 1]))
        {
            index = target - WidthOf(index - 1) < WidthOf(index + 1) - target ? index - 1 : index + 1;
        }

        return index;
    }

    /// <summary>
    /// Renders a text input field at the specified position.
    /// </summary>
    /// <param name="renderer">Target renderer.</param>
    /// <param name="state">Text input state.</param>
    /// <param name="x">Left edge in pixels.</param>
    /// <param name="y">Top edge in pixels.</param>
    /// <param name="width">Field width in pixels.</param>
    /// <param name="height">Field height in pixels.</param>
    /// <param name="fontFamily">Font path for text rendering.</param>
    /// <param name="fontSize">Font size in pixels.</param>
    /// <param name="caretVisible">Whether the caret is in the ON half of its blink,
    /// <see cref="CaretBlink.IsVisible"/>. Ignored while composing, when the caret does not blink.</param>
    /// <param name="colors">Palette for THIS field, or null for the shared <see cref="Colors"/>.</param>
    /// <returns>
    /// The caret's rect in surface pixels, or <c>default</c> when the field is not active or no font is
    /// configured. A host feeds this to its platform's "where is the caret" call
    /// (<c>SDL_SetTextInputArea</c>) so an input method can place its candidate window beside the text
    /// instead of over it -- there is no other way for the platform to know, and without it a CJK IME
    /// has nothing to anchor to.
    /// </returns>
    /// <param name="fallback">
    /// Per-script fallback chain, or null to draw with <paramref name="fontFamily"/> alone.
    /// <b>Without it a field can only display what its primary face covers</b>: the layout painter's
    /// coverage-run splitting stops at the field's edge, because everything inside is drawn here rather
    /// than as a text leaf. That is what made a field holding correct CJK text look empty -- the
    /// characters were there, the face had no glyphs for them, and nothing said so.
    /// </param>
    public static RectInt Render<TSurface>(
        Renderer<TSurface> renderer,
        TextInputState state,
        int x, int y, int width, int height,
        string fontFamily, float fontSize,
        bool caretVisible = true,
        TextInputColors? colors = null,
        FontFallbackResolver? fallback = null,
        float leadingRoom = 0f)
    {
        colors ??= Colors;
        var bgColor = state.IsActive ? colors.BackgroundActive : colors.Background;
        var borderColor = state.IsActive ? colors.BorderActive : colors.Border;

        // Background
        renderer.FillRectangle(
            new RectInt(new PointInt(x + width, y + height), new PointInt(x, y)),
            bgColor);

        // Border
        renderer.DrawRectangle(
            new RectInt(new PointInt(x + width, y + height), new PointInt(x, y)),
            borderColor, 1);

        // Text or placeholder. The leading room is taken out of the TEXT, not out of the box: background
        // and border above already span the full rect, so a leading mark sits inside the field rather than
        // pushing it along. Everything below -- caret, selection, preedit, the XOf measurements -- is
        // expressed against textX/textW, so insetting those two is the whole change.
        var padding = (int)HorizontalPadding(fontSize);
        var lead = (int)MathF.Round(leadingRoom);
        var textX = TextOriginX(x, fontSize, leadingRoom);
        var textY = y;
        var textW = width - padding * 2 - lead;
        var textH = height;

        // No font: draw the box and stop, rather than throwing. This is the same contract the layout text
        // helpers on PixelWidgetBase carry (an unconfigured widget draws no text), and it stopped being
        // merely nice-to-have when Layout.Content.TextInput started routing fields through here: a headless
        // render is how the layout tests check what was drawn, and a tree with a label in it would render
        // while the same tree with a FIELD in it threw. Every path below either draws or measures glyphs, so
        // the guard covers the caret and the selection too -- their positions are glyph measurements.
        if (string.IsNullOrEmpty(fontFamily))
        {
            return default;
        }

        // The preedit is drawn INSIDE the field at the caret, because that is where the characters will
        // land once the IME commits. It is deliberately not part of state.Text: the input method owns
        // those characters until it commits them, and merging them early would let a cancelled
        // composition survive in the field.
        // A masked field draws bullets in place of its value, and in place of a preedit too, which is as
        // much of the password as what is already committed.
        var composing = state.IsActive && state.IsComposing;
        var drawn = state.DrawnText;
        var visibleText = composing
            ? string.Concat(drawn[..state.CursorPos],
                state.IsMasked ? new string(TextInputState.MaskChar, state.Composition.Length) : state.Composition,
                drawn[state.CursorPos..])
            : drawn;

        var displayText = visibleText.Length > 0 ? visibleText : (state.IsActive ? "" : state.Placeholder);
        var textColor = visibleText.Length > 0 ? colors.Text : colors.Placeholder;

        // While composing, the caret belongs to the IME's position inside the preedit, not to the
        // field's own CursorPos. Resolved here rather than beside the caret's own drawing because the
        // scroll below is decided BY it: which part of the value is on screen is "wherever the caret is".
        var caretChars = composing ? state.CursorPos + state.CompositionCursor : state.CursorPos;

        // How far the value is slid to the left so the caret stays in the box. A value longer than its
        // field used to be drawn from its first character and left to run off the right-hand edge, so
        // typing past the width of the field put the caret outside it and the characters over whatever was
        // painted next door. Holding the CARET in view and sliding the value under it is what every text
        // box does instead, and it is one number -- which lives on the field (see
        // TextInputState.ScrollOffsetPx) because several fields are on screen at once and the offset has to
        // survive between frames.
        //
        // Maintained only while focused: an unfocused field has no caret to chase. It still has to know
        // whether its value (or its placeholder) fits, or a long one is drawn over whatever is beside the
        // field (#421). Asking every field on screen to measure that once a frame is a cost paid by the
        // fields that never needed it, so the answer is kept on the field until its text, face or size moves.
        var overflows = false;
        string? idleCutText = null;
        if (!state.IsActive || textW <= 0)
        {
            state.ScrollOffsetPx = 0f;
            overflows = displayText.Length > 0 && textW <= 0;
            if (displayText.Length > 0 && textW > 0 && IdleWidth() is { Cut: { } cut })
            {
                // Never cut silently: the value ends in an ellipsis and the whole of it is the field's hover text.
                // A masked field's value is bullets, so it has nothing to give on hover.
                overflows = true;
                idleCutText = state.IsMasked ? null : displayText;
                displayText = cut;
            }
        }
        else
        {
            var fullWidth = WidthUpTo(visibleText.Length);
            overflows = fullWidth > textW;
            if (!overflows)
            {
                // It fits. Never hold a value off its own left edge -- a field that has just been cleared
                // or shortened would otherwise keep showing the empty space the deleted characters left.
                state.ScrollOffsetPx = 0f;
            }
            else
            {
                var caretWidth = WidthUpTo(caretChars);
                var offset = state.ScrollOffsetPx;
                if (caretWidth < offset)
                {
                    offset = caretWidth;                                // the caret fell off the left edge
                }
                else if (caretWidth - offset > textW - CaretWidthPx)
                {
                    offset = caretWidth - textW + CaretWidthPx;         // ... or off the right one
                }

                // Clamped so a shrinking value drags the window back with it instead of leaving the field
                // scrolled past its own end, showing blank.
                state.ScrollOffsetPx = Math.Clamp(offset, 0f, fullWidth - textW);
            }
        }

        state.IdleCutText = idleCutText;
        var scroll = (int)MathF.Round(state.ScrollOffsetPx);

        // Clipped only while the value does not fit, so a field that fitted before draws byte-identically.
        // It is not optional once it does not fit: DrawText draws from wherever it is told without stopping
        // (left of the text box in a scrolled field), so an unclipped one paints over its own border and out
        // across whatever sits beside it.
        var clipped = overflows;
        if (clipped)
        {
            // A field with no room (textW <= 0) clips to nothing, on purpose: it shows no text, selection or caret, rather
            // than painting over what is beside it.
            renderer.PushClip(new RectInt(new PointInt(textX + Math.Max(textW, 0), y + height), new PointInt(textX, y)));
        }

        // Selection highlight, painted BEFORE the glyphs. Painted after them it is a fill OVER the run,
        // and at alpha 180 the selected characters simply vanish; a field that opens with its contents
        // selected (the sky atlas F3 box, whose OpenSearch does Activate then SelectAll) then reads as an
        // empty box with a coloured block in it. No highlight colour can fix that, because the ink is
        // underneath it. Suppressed while composing: the selection indices address state.Text, which is
        // not what is on screen, so it would highlight the wrong characters.
        //
        // XOf is declared below and captures only values assigned above this point, which is what makes
        // calling it here legal and correct.
        if (state.IsActive && state.HasSelection && !composing)
        {
            var selY = y + (int)(height * 0.1f);
            var selH = (int)(height * 0.8f);

            renderer.FillRectangle(
                new RectInt(new PointInt(XOf(state.SelectionEnd), selY + selH), new PointInt(XOf(state.SelectionStart), selY)),
                colors.Selection);
        }

        if (displayText.Length > 0)
        {
            // The rect's LEFT edge carries the scroll and its right edge does not, so the run starts where
            // the offset says and still has the whole box to run into. Narrowing both edges together would
            // scroll the text and then cut it off at the same width it already did not fit in.
            var layoutRect = new RectInt(
                new PointInt(textX + textW, textY + textH),
                new PointInt(textX - scroll, textY));

            if (fallback is not null)
            {
                fallback.Draw(renderer, displayText, fontSize, textColor, layoutRect, TextAlign.Near, TextAlign.Center);
            }
            else
            {
                renderer.DrawText(
                    displayText.AsSpan(),
                    fontFamily,
                    fontSize,
                    textColor,
                    layoutRect,
                    TextAlign.Near,
                    TextAlign.Center);
            }
        }

        // Measured through the SAME chain the text was drawn with, or the caret and selection would be
        // positioned for a face that did not render it -- with a fallback in play the primary reports zero
        // advance for a glyph it lacks, so every measurement past the first CJK character would be short.
        float WidthUpTo(int chars) => fallback is not null
            ? fallback.Measure(renderer, visibleText[..chars], fontSize).Width
            : renderer.MeasureText(visibleText[..chars].AsSpan(), fontFamily, fontSize).Width;

        // What an unfocused field shows: its width, and when that does not fit the room the longest prefix that does,
        // ending in an ellipsis. Measured when the text, face, size or room changed and read back otherwise.
        (float Width, string? Cut) IdleWidth()
        {
            if (state.IdleWidth is { } kept && kept.Text == displayText && kept.FontFamily == fontFamily && kept.FontSize == fontSize
                && ReferenceEquals(kept.Fallback, fallback) && kept.TextW == textW)
            {
                return (kept.Width, kept.Cut);
            }

            float Measure(string t) => fallback is not null
                ? fallback.Measure(renderer, t, fontSize).Width
                : renderer.MeasureText(t.AsSpan(), fontFamily, fontSize).Width;

            var width = Measure(displayText);
            string? cutText = null;
            if (width > textW)
            {
                const string Ellipsis = "\u2026";
                int lo = 0, hi = displayText.Length - 1;
                while (lo < hi)
                {
                    var mid = (lo + hi + 1) / 2;
                    if (Measure(string.Concat(displayText.AsSpan(0, mid), Ellipsis)) <= textW)
                    {
                        lo = mid;
                    }
                    else
                    {
                        hi = mid - 1;
                    }
                }
                cutText = string.Concat(displayText.AsSpan(0, lo), Ellipsis);
            }
            state.IdleWidth = (displayText, fontFamily, fontSize, fallback, textW, width, cutText);
            return (width, cutText);
        }

        // Where boundary `chars` lands ON SCREEN: the measurement above, moved by the scroll the paint
        // applied. Everything positional goes through here -- selection, preedit underline, caret -- so
        // there is one place the offset is subtracted and nothing can be drawn in the unscrolled frame.
        int XOf(int chars) => textX - scroll + (int)WidthUpTo(chars);

        if (!state.IsActive)
        {
            // A push and a pop belong to each other, and an unbalanced stack does not fail here -- it clips
            // everything drawn after this field, which reads as the NEXT widget being broken.
            if (clipped)
            {
                renderer.PopClip();
            }
            return default;
        }

        // Underline the composition, the near-universal convention for "the input method still owns
        // this". Drawn in the text colour rather than a new palette entry, since it IS that text's own
        // decoration and a separate colour would be one more thing every theme has to state.
        if (composing)
        {
            var underlineY = y + (int)(height * 0.78f);
            renderer.FillRectangle(
                new RectInt(
                    new PointInt(XOf(state.CursorPos + state.Composition.Length), underlineY + Math.Max(1, (int)(fontSize * 0.06f))),
                    new PointInt(XOf(state.CursorPos), underlineY)),
                textColor);
        }

        var caretX = XOf(caretChars);
        var caretY = y + (int)(height * 0.15f);
        var caretH = (int)(height * 0.7f);
        var caretRect = new RectInt(
            new PointInt(caretX + CaretWidthPx, caretY + caretH), new PointInt(caretX, caretY));

        // The caret stops blinking while composing: it is tracking the input method, and a blink there
        // reads as the field being unresponsive rather than as a text cursor.
        if (composing || caretVisible)
        {
            renderer.FillRectangle(caretRect, colors.Cursor);
        }

        if (clipped)
        {
            renderer.PopClip();
        }

        return caretRect;
    }

    /// <summary>
    /// Hit-tests whether a click is inside the text field.
    /// </summary>
    public static bool HitTest(int clickX, int clickY, int fieldX, int fieldY, int fieldWidth, int fieldHeight)
    {
        return clickX >= fieldX && clickX < fieldX + fieldWidth
            && clickY >= fieldY && clickY < fieldY + fieldHeight;
    }
}
