# Changelog

Release notes for DIR.Lib and DIR.Lib.Shaping, one entry per `Major.Minor`, newest first.

The version NUMBER is not here: it lives in `src/Directory.Build.props` (`VersionMajorMinor`), and the
build job reads that property back rather than restating it, so a package can never declare a version
this file disagrees with. Bump it there and add the entry here, in the same commit.

Breaking changes carry their migration steps in [MIGRATION.md](MIGRATION.md); this file says what
changed and why.

## 14.17

Letters stored on disk are made anew once in a host that takes SharpAstro.Fonts 3.11 or 3.12. No API change.

- **`SdfGlyphDiskCache` writes format 9 when the SharpAstro.Fonts it runs with is 3.11 or newer.** Since that version a
  TrueType letter stands where its left side bearing puts it, and a letter stored before keeps its old place: the bullet of
  Windows' Symbol 0.05 em too far left, and the pieces of its large brackets beside one another. An older file reads as
  empty and is written anew, so each letter is made once more on its first use.
- **It writes format 10 when that library is 3.12 or newer.** Since that version a part of a composite glyph that is turned by a quarter is turned the
  right way. A stored one is turned the other way and stands beside its place: the arrows up and down and the pointing hands of Wingdings, and 60 signs
  of Wingdings 3.
- A host that stays with an older SharpAstro.Fonts keeps format 8 and its files. This package still asks for 3.7.
- A `.sdfg` baked for a host that only reads it must be baked again when that host moves to 3.11 or 3.12.

## 14.16

`SdfFontAtlas` can be asked whether a glyph's picture is already there. Additive (closes SharpAstro/DIR.Lib#462).

- `HasGlyph` (by rune) and `HasGlyphByGid` (by glyph id or Type1 name) answer true for a glyph in a page or recorded
  blank, whether it was made here or read from the `.sdfg` disk cache, and false for one missing, queued, refused or
  recycled.
- Asking never makes or queues a picture, on a synchronous atlas too, where `GetGlyph` with `rasterizeOnMiss: false`
  still does. WebGl.Renderer needs it to spread the pictures of new characters over frames without holding back the
  glyphs it did not fetch itself (a pre-baked `.sdfg`, `PrimeFonts` or a direct atlas call).

## 14.15

The first Chinese character costs a few MB of memory, not about 45. Additive (closes SharpAstro/DIR.Lib#456).

- `FontFallbackResolver` and `SceneFonts` take their faces from the shared ones of SharpAstro.Fonts
  (`OpenTypeFont.LoadSharedById`), so a font file is mapped and opened once in a process, whoever looks a character up in
  it or draws it. Before, each of them and the rasterizer read the whole file into memory.
- Measured (managed heap, one `U+4E2D` in `msyh.ttc`, 19.7 MB, with DejaVu Sans as primary): 21.1 MB after the lookup and
  41.4 MB after drawing it before; 0.66 MB and 0.70 MB now. The drawn pixels are the same to the byte.
- A mapped file stays mapped while the process runs. A host that rewrites a font in place must instead write a new file:
  on Windows the old one cannot be overwritten (it can be deleted or renamed away and written anew), and on Linux and
  macOS a file cut short under a running process ends it.
- Takes SharpAstro.Fonts and SharpAstro.Fonts.Shaping 3.7, so a consumer that pins SharpAstro.Fonts below 3.7 moves its
  pin.

## 14.14

Chinese and Japanese lines wrap between their characters. Additive (SharpAstro/DIR.Lib#457).

- A line of these scripts may now break before or after a character of theirs in the layout's Markdown paragraph (and so in its lists,
  quotes and table cells), the tooltip's paragraph, and the wrapped text of notifications and confirm strips, on pixels and on cells.
  Until now a whole sentence was one word, so it ran out of its box or was cut with an ellipsis. No line begins with a mark that closes
  or goes on with what is before it (a slash, a hyphen and a wave dash included), none ends with a mark that opens what comes after, and a straight quote is parted from neither side. Hangul is not affected, since Korean puts
  spaces between its words.
- **`DIR.Lib.UnspacedText`** is the rule as a public class (`In`, `Pieces`, `MayBreak`) for a view that wraps its own text.
- A sentence of these scripts is now several text leaves of up to about four characters each, where it was one. A test that looks for
  the whole sentence in one leaf needs to join them.
- Text without these scripts is laid out as before.
- A selection measures each run with the fallback resolver and emoji face it was drawn with (`SelectableTextRegion.FontFallback` and
  `EmojiFontPath`, init-only). Before, a character the run's own face lacks was measured as its missing glyph, so a copy of wrapped
  Chinese had spaces inside it and a drag did not land on the glyphs; a selectable "🗼 Ask" also got a highlight shorter than its text.

## 14.13

Text is measured without waiting for the pixels of its glyphs. Additive (SharpAstro/SdlVulkan.Renderer#256).

- **`SdfFontAtlas.MeasureGlyph`** and `MeasureGlyphByGid` say how big a glyph is at the atlas's raster size and how far it moves the
  pen, the same to the bit as its `GlyphInfo` once it is in the atlas, in microseconds. A renderer had that only from `GetGlyph`, which
  makes the pixels first: 8 ms on the render thread for every Chinese character it had not shown yet, so an answer with 40 of them held
  pilot's window for a third of a second.
- A measured glyph that the atlas lacks is put in line for the background. A synchronous host has none, so there it waits for the draw.
- **A glyph that a draw misses goes ahead of those that were only measured**, and `PreRasterizeBatch` takes one that waits out of the line. A
  long text is measured whole and shown in part. A conversation of 1,200 different Chinese characters, opened at its end, held pilot's chat page
  for 18 s on a busy laptop. Now what shows is there after 1.2 s and the rest after 6.5 (medians of seven runs); first come, first served
  left the reader gaps for 4.5 s.
- A glyph given up after three failed attempts keeps the advance it was measured with, so the text after it stays where it is.
- Glyphs made one at a time, for a measure or a draw that missed one, take at most half the cores. `PreRasterizeBatch` takes all of them, as
  before.
- Takes `SharpAstro.Fonts` 3.6.

## 14.12

A tab costs no font. No API change (the first box of #456).

- **`FontFallbackResolver` asks the primary alone for a control character.** A control character is not text to draw, and most faces
  have no glyph for one, so a tab in a text with any character past ASCII was looked for in every face of the chain, and each was read
  whole from disk. In pilot, whose chain ends in the machine's Chinese, Japanese and Korean faces, one tab in a tool's output cost 85
  MB and 52 ms with no such text on the screen. A line of ASCII alone was spared until a narrow column cut it: the ellipsis is past
  ASCII.
- Drawings are as they were: the primary draws a control character, as it draws any character that no face covers. The one exception is a
  chain with a fallback that maps a control character to a glyph, drawn or empty: that character is the primary's now too. Some
  faces map the carriage return, NUL or delete to an empty glyph, and a few (Batang and New Gulim among them) map a tab or an
  escape to a visible one, which is no longer drawn.

## 14.11

A colour glyph in a night tint keeps its outline. No API change: it is `SharpAstro.Fonts` 3.5 (SharpAstro/Fonts.Lib#59).

- **Under `Renderer.ColorGlyphTint`** a glyph's darkest pixels were drawn in the tint's dark end, whatever they were. With 14.10 a white house
  lost its red roof by that and a target its outer ring: on a lit row both were as dark as the row. Black is still drawn there in a glyph a
  quarter of which is bright, and otherwise only the darkest few (at most 15 % of the solid pixels) of a much brighter
  glyph can be. Nothing is darker than with 14.10. All emoji together give 4 % more light, and the parts inside a glyph lie a little closer
  together: the arrows of 🔄 have 3.1:1 to their tile in tianwen's night, where it was 3.4:1.
- A glyph drawn without a tint is as it was. A consumer that compares drawings of tinted emoji has to renew those; no baseline here is one.

## 14.10

A colour glyph has no rim, and one in a night tint is readable whatever its colours. No API change: it is `SharpAstro.Fonts` 3.4
(SharpAstro/Fonts.Lib#56, SharpAstro/Fonts.Lib#58).

- The soft edge of nearly every emoji was too dark, or tinted, because its colour was multiplied by its coverage twice (COLR) or mixed
  with the colour that its picture's empty pixels happen to hold (CBDT). It has the glyph's own colour now. The smaller the glyph the more
  of it is edge: the tower on a 14-pixel button was a dull red on a light page and is a bright one.
- **Under `Renderer.ColorGlyphTint` the whole face of a glyph can change**, not its edge alone. The tint placed each pixel between its two
  colours by the glyph's own darkest and brightest one, and the rim had been the darkest. A glyph that is dark, or of a few shades, is
  drawn brighter now: a quarter of the solid pixels of every emoji have a colour with 3:1 on black in the nights of pilot and tianwen,
  which 21 to 38 % of them did not have. That is each pixel's colour at full strength: its coverage is not counted, so a glyph as drawn,
  its partly covered pixels mixed with the black, can have less. All emoji together give 11 to 26 % more light than before, which a night
  palette that counts its light should know. The cost: a small symbol on a tile (⏸, ▶, 🆔)
  stands off the tile less than it did, 1.5:1 now in pilot's night and 1.9:1 in tianwen's.
- It is a minor version and not a patch because pictures change, by up to 64 levels at the edges, and by more in a tint: a consumer that
  compares drawings with emoji in them has to renew those.
- Baselines: `color_noto_emoji.png`, `color_noto_emoji_dice.png`, `color_tianwen_sidebar.png`, `color_weather_emoji.png`,
  `color_xiangqi.png`, `emoji_label_dark.png`, `emoji_label_light.png` and the five `milky_way_icon_*.png`.

## 14.9

The edge of a chosen segment can be wider than one unit. Additive: one init-only property.

- **`ButtonGroupStyle.SelectedEdgeWidth`** (1 by default, so 14.8's edge is unchanged) is the width of `SelectedEdge` in design
  units. A standard button has an edge of one unit too (`UiMetrics.ControlEdgeWidth`), and on a red night palette the two
  colours are only 2:1 apart, so in a row of both the chosen segment differed from a button by a shade of orange. An edge of
  two units says it by its form. It is laid over the fill as before, so nothing moves with the choice at any width.

**Fix, in a 14.9 patch: a field keeps its lower edge between two pixels.** Fills, borders and clips cut each edge of a rect
down to its pixel, but a text field and an editor took their corner and their size to the nearest one. In a row that starts
at 484.6, which a page that shares its height out makes at most window sizes, the field stood a pixel under its row and the
ground of the next row covered its lower edge. Both stand on their row's pixels now, and so do their press areas and a field's leading icon. Only a
field between two pixels moves, and by one pixel.

**Fix, in a 14.9 patch: a label is not cut in a box that was made for it.** A box as wide as its text has a padding added to that width and taken off again,
and the sum can come back a few millionths of a pixel short. The text then counted as too wide and ended in an ellipsis: 102 of 2,412 button labels over
display sizes from 100 % to 300 %, "Cancel" as "Can…" at 120 %, and as many plain texts. A run may now measure a hundredth of a pixel past its room, in the
engine's wrap (a button's label, a paragraph's words), in `TextFit`, and in the choice of a narrow form (a `Segmented` or `IconToggle` in a box made for
its words keeps them). A cell grid is unchanged: cells add up.

## 14.8

A chosen segment can be shown by an edge, and a text field with the keyboard is drawn in the palette's focus colour.
Additive: one init-only property.

- **`ButtonGroupStyle.SelectedEdge`** (`RGBAColor32?`, null by default) draws a one-unit edge round the chosen segment of a
  `Builder.ButtonGroup`, at the style's `CornerRadius`. It is for a palette that cannot say "chosen" with a bright fill: on
  tianwen's red night palette a wash of the accent leaves its words at 2.9:1 at best and the full accent is a bright patch
  in the dark, where a dark fill with the accent as its edge and its words reads at 6.8:1. The edge is laid over the fill
  and takes no room, so no word and no press area moves with the choice, and a group sized to its widest option does not
  grow. A cell grid draws none, since a border there costs the label a column either side. A group that states no edge
  builds the tree it always did.
- **`TextInputColors.FromPalette`** takes the focused border and the caret from `UiPalette.Focus` and no longer from
  `Accent`: they say where the keyboard is, as the ring of every other control does. `Focus` is the accent unless a palette
  states its own, so nothing changes for a palette that does not. One that shows a choice by an edge in its accent should
  state one, or a chosen control and a focused one look alike.
- Baseline: `button_group_chosen_edge.png`.

## 14.7

A text field inside a disabled node is disabled with it. Additive: three init-only properties and a method.

- A `Content.TextInput` or `Content.TextEditor` under `.Disabled(reason)`, its own or a container's, was drawn as if it
  could be used and could be: it kept the I-beam, took the press, Tab, its shortcut and `FocusOnOpen`, and then whatever
  was typed. It is now drawn dimmed and at rest, and is no field to `InputRouter`: nothing gives it the keyboard, one that
  had the keyboard when it was disabled gives it up after that frame, and hovering it shows the reason with the
  `NotAllowed` cursor. A value too long for its field is still given whole on hover, with the reason on the line under it,
  and a long text in an editor still turns with the wheel.
- A field whose `FocusOnOpen` was already answered does not take the keyboard again when it is enabled: it never left
  the screen. `ClickableRegion.DisabledField` (init-only) names the field a disabled region draws; a surface that draws a
  disabled field sets it.
- A `Shortcut` on a node inside a disabled container no longer fires. Before, only the node's own reason stopped it.
- `ArrangedNode<T>.IsDisabled` (init-only) says on a captured node whether it is disabled by its own reason or by a node it
  stands in. `LayoutDamage.PaintSignature.Disabled` (init-only) makes becoming disabled a change of everything the node
  holds, which the damage diff missed.
- `TextInputColors.DisabledOver(behind)` gives a field's colours in a disabled node, so every painter dims it alike.
- Consumer note: a cell surface that captures its own nodes (Console.Lib) marks them the same way for its shortcuts,
  leaves its disabled fields out of what it registers, and draws them in those colours.

**Fix, in a 14.7 patch: the border of a coloured box is drawn.** The pixel painter laid a `Content.Box`'s own colour over
the border its node declares, so `Box(w, h, colour).Border(...)` had none and nothing said so. An off `Builder.Switch` of
a `SwitchSize` in a light palette therefore had no outline round its knob, which is 1.07:1 on its track without one, and a
prototype's missing picture had no frame. The colour now goes on under the border, as a background does and as a cell
surface always drew it. It still covers the background and so a hover fill: a box that changes under the pointer states
its colour with `Bg`. The switch's knob does, so an off one now lightens with its track, as its style always said.

**Fix, in a 14.7 patch: a switch's knob is one size.** An outlined knob is as big as a plain one (it was 2 units bigger),
and the off knob is round (the track's edge took room from it, so it was drawn squashed), at every display scale: on a
pixel surface the switch's two outlines now take no layout room, where a whole-pixel border had cost more at 150% than the
padding it stood for. Only the pictures with a switch in them changed, and in those only the knob.

**Fix, in a 14.7 patch: a disabled control is drawn in the ink its style states.** The pixel painter dims what a caller
disables half way to its background, and it did so to the library's own controls too, on top of the ink their style had
already dimmed. An ink chosen to read at 3:1 or 4.5:1 reached the screen at 1.7:1 to 2.3:1. These are now drawn in the ink they state: a `Button` of every kind (the `BusyButton`
at rest with it), a `Chip`, a `RemovableChip`, a `SplitButton`, a `ToggleTile`, a labelled `Switch`, a locked `Segmented`
and a single disabled segment of a `Segmented`, which reads 3:1 or more on the fill it stands on.
Everything else in a disabled node is dimmed as before: a caller's own text and marks, an `IconToggle`, a `Checkbox`, a
dropdown row, a `SettingRow`, a segment's own `Ink`, and the `NavigationStrip`, whose colours are the host's. A cell surface
dims no text, so this change to the painter does nothing there. It draws the ink a control declares, though, so the changes to
declared inks show there too: a single disabled `Segmented` segment, and the three fixes below (a locked `Segmented`, the red
night themes and a disabled accent button).

**Fix, in a 14.7 patch: Cancel on a `ConfirmStrip` can be read.** It was written in the dim ink, which is made for a panel, on
the strip's tint: 4.0 to 4.2:1 in a dark palette, 4.3:1 under the pointer, about 3:1 in a red night one. It is in the control
ink (`UiPalette.ControlText`) now, as are the strip's question and the Cancel of `ConfirmChoices`, which were in the body text:
4.2 to 4.3:1 on the tint in a red night. The control ink is the body text on every palette but a dim one-hue one. Where even that
ink misses 4.5:1 on the tint (4.4:1 in a red night already at full brightness), the tint is made fainter until it reads.

**Fix, in a 14.7 patch: a `BusyButton`'s words can be read in every palette.** While it worked its label was in the dim ink, 1.6
to 3.4:1 on the button in the red night palettes, and the done label's Success was 4.3:1 in a light one. Each is moved toward the
control ink only as far as 4.5:1 needs, as the destroying button's Error always was; where it was read before, nothing changed.
The Stop square is moved the same way where it misses 3:1, and only until it reaches that, as on a Standard button restyled with a fill of the other lightness
(about 1.25:1 on a white one in a dark palette).

**Fix, in a 14.7 patch: the words of a locked `Segmented` can be read.** Its two greys were as low as 1.1:1. Every locked
word now reads 3:1 or more on what it stands on: an unchosen one in its own ink dimmed toward the track, the chosen one in
the dim ink, or in the control ink where the dim one falls short on the pill. A dark one-hue palette rings the locked chosen
segment as it rings the live one.

**Fix, in a 14.7 patch: disabled controls can be read in the red night themes.** The ink a disabled Standard or Subtle
button, chip, split button, tile and labelled switch stated was the palette's dim one, 1.6:1 to 2.3:1 there. Where it misses
3:1 on the fill, it is now the control ink dimmed toward that fill. Other palettes are unchanged.

**Fix, in a 14.7 patch: a disabled accent button can be read.** The ink it stated was the palette's dim one, made for a panel:
on the accent it was between 1.0:1 and 2.3:1 in five of the six test palettes, so a disabled primary button was a coloured
bar with nothing on it. It now takes the ink a disabled `Lit` pill has, dimmer than the button's own and at least 3:1 on the
fill. A chip, a tile and a split button that are on need nothing: disabled, they drop the accent.

**Fix, in a 14.7 patch: a finished tree is let go, and with it its renderer.** What the engine works out about a node (its last
measures, whether they may be kept, what it holds) was kept in static tables that named the node, for up to twenty seconds past its
last read, or until its host drew again. With a tree they held all its handlers capture and the renderer that had measured it: a
program that draws one window after another held 75 finished pictures at once (389 MB). The facts are now on the node itself and go
with it, and a kept measure names its renderer by an identity instead of holding it. Laying out is faster too, with no table to
lock: a tree of 3,500 nodes built anew each frame takes 7.3 ms where it took 10.6, a kept one 0.35 where it took 0.65, and 7 MB stay
held afterwards where 55 did. Nothing public changes, and a measured node still equals its unmeasured twin.

## 14.6

Additive: a new type, and an init-only property on a class.

- `DragCapture.OnCancel` (init-only, so the two-argument constructor keeps its identity), `CanCancel` and `Cancel()`:
  a drag in flight can be called off. `InputRouter` cancels a cancellable capture on Escape ahead of popovers and modals
  and swallows the release of that drag's button, so it reaches neither the capture nor `Unhandled`. A capture without
  `OnCancel` routes as before. The swallow ends with that button's next press or release (a press of another button
  keeps it), and the OS auto-repeat of the cancelling Escape is swallowed too, so holding Escape does not also close
  the popover or modal the drag sat in.
- `RowDrag.Begin` and `RowDrag.EdgeStep`, lifted from pilot's `Pilot.Ui.RowDrag` (DIR.Lib#443). `Begin` lifts a row on a
  left press (when allowed) and returns a `DragCapture` for the moves and the drop, with an optional cancel that rides
  `OnCancel`; `EdgeStep` gives -1, 0 or +1 for a pointer near a scroll viewport's top or bottom edge, driven by the
  moves with no timer.
- Consumer note: pilot deletes its own `Pilot.Ui.RowDrag` when it pins 14.6, since inside namespace `Pilot.Ui` its copy
  shadows `DIR.Lib.RowDrag` without a compile error.

## 14.5

Dependencies only. SharpAstro.Fonts 3.2 (and Fonts.Shaping, which ships the same number), whose `SmoothRasterizer` is an
adapter over SharpAstro.Raster's `PolygonRasterizer` (SharpAstro/Fonts.Lib#54), and the Codecs packages at 4.7, which that
needs.

- Text, colour glyphs and icons are drawn by the sweep the vector pages use. Glyph bitmaps keep their size and placement;
  Fonts.Lib measured 8 of 654,468 covered pixels one level off over 3,014 glyphs, and none more. Glyph rasterization takes
  0.92 of the old time at 12 px per em and 0.66 at 96.
- **The Codecs floor rises to 4.7** (SharpAstro.Raster, Png, Svg). A consumer that pins any of them below 4.7 raises the pin
  in the same change as this bump, or restore fails on a package downgrade (NU1605 for a direct pin, NU1109 under
  transitive pinning).

## 14.4

Additive. A symbol that a bold or mono face lacks (pause, hourglass, raised hand under DejaVu Sans Bold) is drawn from
the face that has it instead of as nothing (DIR.Lib#440, pilot PIL1966 R1.2).

- `FontFallbackResolver.ForFace(path)`: the resolver for runs in another face (that face, then the regular face, then the
  fallbacks), cached per path and idempotent.
- A bold or mono run is measured (`PixelMeasureContext`), fitted (`TextFit`), drawn (layout painter) and underlined through
  `Fallback.ForFace(runPath)`, so the arranged rect holds what is drawn. A regular-face run is unchanged.
- A hand-placed run in another face (`DrawText`, `DrawSelectableText`, `FitFontSize(text, fontPath, ...)`) keeps that face
  as its primary.
- The hover underline follows a resolver split, so it is as wide as the drawn runs.
- Not changed: the width helpers `MeasureWithEmoji`, `MeasureButtonWidth` and `MeasureValueColumnWidth` still measure a
  resolver-split run in one face, for regular and bold alike.

## 14.3

**A palette carries its colour glyph tint, and one call hands it to a renderer** (SharpAstro/.github#35). Additive.

- `UiPalette.ColorGlyphTint` (`GlyphTint?`, null by default): the two colours a palette of one hue (a night view) redraws colour
  emoji between. A light or dark palette leaves it null and emoji keep their own colours.
- `Renderer.UsePalette(UiPalette)`: sets `ColorGlyphTint` from the palette. It is the one line an app writes where it picks the
  palette of a frame, so the tint is declared once, in the palette, and no app wires it itself. pilot set its night tint in its own
  code in 14.1's first consumer (SharpAstro/pilot#1997); pilot (SharpAstro/pilot#2001) and tianwen (SharpAstro/tianwen#2848) move
  to this. Nothing changes for a palette that states no tint.

## 14.2

**One line and one ellipse outline: `Renderer`'s defaults draw through SharpAstro.Raster's `ShapeSpans`, and the CPU
renderer's ellipses take Raster 4.4's pixel-centre rule.** No API change; ellipse pixels move.

- `Renderer.DrawLine` and `Renderer.DrawEllipse(in RectInt, ...)`, the defaults a backend gets when it only fills
  rectangles, cut the shape with `ShapeSpans.Line` and `ShapeSpans.EllipseOutline` (SharpAstro.Raster 4.4) and fill
  each span through `FillRectangle`. They held their own copy of the same code (the line, the midpoint outline and the
  scanline ring, 270 lines), which `RgbaImage` already had; now a rectangles-only backend draws `RgbaImage`'s pixels
  by construction (`RendererDefaultsTests`, on a plain, a clipped and a quarter-turned image). Lines draw as before.
- Raster 4.4 draws an ellipse by one rule: a pixel is in the ellipse inscribed in the box when its centre is, and an
  outline of stroke w is the ellipse grown by w/2 less the one shrunk by w/2. The code DIR.Lib had (and Raster took
  over unchanged) was half a pixel off: a fill sat half a pixel right, a 1 px outline reached a column and a row past
  an even box and drew eight pixels twice, a ring was lopsided on an odd box and an odd stroke a pixel thin. So
  `RgbaImageRenderer.FillEllipse` and `DrawEllipse`, `PixelWidgetBase.FillCircle` and its kin on the CPU, and the
  slider's round thumb draw a little differently, and a consumer's CPU captures of them move. GPU backends draw their
  ellipses themselves and do not move.
- Pins: `SharpAstro.Raster`, `.Svg` and `.Png` 4.4 (one Codecs minor; Svg and Png did not change).
- CI keeps the pictures of mismatched reference images (`**/*.actual.png`, artifact `baseline-actuals`), so a change
  that moves pixels on purpose is looked at and re-taken from CI's own pictures. Most baseline tests write the
  `.actual.png`; five baseline helpers only assert (RemovableChipTests, HtmlFixtureTests, PrototypeShowcaseTests,
  SegmentedWrapTests, VectorIconRenderTests), as does the byte pin
  `PrototypeImageTests.TheCommittedFixturesAreWhatTheGeneratorMakes`, and they leave nothing for the artifact.

## 14.1

**`Renderer.ColorGlyphTint`: a colour glyph redrawn in a palette of one hue** (SharpAstro/.github#33), for a night view in
reds only. Null, the default, draws a colour glyph in its own colours as before. Set to a `GlyphTint(Dark, Bright)`
(SharpAstro.Fonts 3.1), a colour glyph (COLR, SVG or CBDT) is drawn between those two colours: each pixel's luma, stretched
over the glyph's own range, places it; its alpha is its own, and it still fades with the text. `RgbaImageRenderer` applies
it in `DrawText` and `DrawGlyphBitmap`; text that is not a colour glyph is drawn in its own ink whatever the tint says. The
recolour is kept per glyph and tint, so a palette switch costs one recolour per glyph drawn. The GPU renderers take it up
in their own releases (SdlVulkan.Renderer's atlas next). Takes SharpAstro.Fonts 3.1. Additive.

## 14.0

**One colour type underneath: SharpAstro.Codecs 4.0 and SharpAstro.Fonts 3.0.** DIR.Lib's own API does not change.
Codecs 4.0 moves `RGBAColor32` into `SharpAstro.Codecs.Abstractions` (namespace still `SharpAstro.Raster`) and
removes the vector scene's `Rgba32`, so the UI's colours and the scene's are one type, and an SVG icon's
`currentColor` is a UI colour as it is (SharpAstro/Codecs#124). Fonts.Lib 3.0 follows (its COLR, CPAL and SVG glyph
APIs take and give `RGBAColor32`). Major because those packages' majors reach a consumer through DIR.Lib; MIGRATION.md
says what a consumer that named `Rgba32` renames.

- Pins: `SharpAstro.Raster`, `.Svg` and `.Png` 4.0, `SharpAstro.Fonts` and `SharpAstro.Fonts.Shaping` 3.0.
- No pixel moves: the render and baseline tests hold unchanged. `VectorIconRenderTests` no longer converts between
  the two colour types, there being one.
- DIR.Lib 13.0 keeps running beside Raster 4.0 (Raster forwards `RGBAColor32`), so a consumer can take 14.0 when it
  is ready.
## 13.1

- **A press starts a text selection only inside the node `WithSelection` laid it over.** For `PixelWidgetBase` hosts that use `WithSelection`,
  `TextSelection.Frame` now keeps the rect of the leaf `WithSelection` arranged (through an internal overload; the public
  two-argument `Frame` passes none, so a host driving `TextSelection<TSurface>` itself sees no change), and a press outside it starts nothing; before, a press beside the text but
  outside that node (a sibling's chrome, a margin) could begin a selection. A drag begun inside still follows the pointer
  out of the node, and a `Frame` given no area clears the limit. One `WithSelection` call per tree: a second would
  replace the rect and share the selection. Behaviour change for `PixelWidgetBase` hosts that relied on a press anywhere starting one.

## 13.0

**The raster and glyph types move out of DIR.Lib.** `RgbaImage`, `RGBAColor32`, `ContentTransform`, `Rotation90`,
`CoverageMask` and `PolygonRasterizer` now live in the new `SharpAstro.Raster` package (3.46, namespace
`SharpAstro.Raster`), and `ManagedFontRasterizer` with `RasterizerFootprint`, `GlyphIdentity`, `FontFaceId`,
`BoundedCache`, `SdfGlyphBitmap`, `MtsdfGlyphBitmap` and `GlyphMapHint` live in `SharpAstro.Fonts` 2.1 (namespace
`SharpAstro.Fonts.Rendering`; `GlyphMapHint` in `SharpAstro.Fonts.Tables.Cmap`). `GlyphBitmap` is
`RgbaGlyphBitmap` there. A PDF page renderer and TianWen.Lib can now use them without DIR.Lib's UI toolkit
(SharpAstro/Codecs#121, SharpAstro/Fonts.Lib#49, #432). Breaking: the types leave DIR.Lib's namespace with no
forwarding, so a consumer ports as MIGRATION.md says.

- Pins: `SharpAstro.Raster` 3.46 (new), `SharpAstro.Svg` and `SharpAstro.Png` 3.46, `SharpAstro.Fonts` and
  `SharpAstro.Fonts.Shaping` 2.1.
- `UseLocalSharpAstroRaster` builds against the sibling Codecs source when it is present, as the Svg and Png switches do.
- `RgbaImageRenderer` draws its lines and ellipses through `RgbaImage`'s own primitives, so each has one
  implementation. The polyline and dash methods still loop over the virtual `DrawLine`, so a subclass sees every segment. A line, ellipse or thick ellipse ring is drawn by RgbaImage directly: `DrawEllipse` and `FillEllipse` no longer pass through the virtual `FillRectangle`, so a subclass overriding it no longer sees the ring spans (the pixels are the same).
- No pixel moves: the render and baseline tests hold unchanged. The tests of the moved types went with them
  (`BoundedCache`, `FontFaceId`, cmap, glyph outline, MTSDF, Type 1 and subset-font tests to SharpAstro.Fonts.Tests; the
  raster, coverage and polygon tests to SharpAstro.Raster's), and `RgbaImageContentTransformTests` keeps the three
  renderer tests only DIR.Lib has.

Packages built on DIR.Lib 12.x (Console.Lib, SdlVulkan.Renderer, WebGl.Renderer, the Canon SDK) do not load beside 13.0;
their 13.0 releases follow. See [MIGRATION.md](MIGRATION.md).

## 12.8

**A CPU fill pays for its own pixels, not the surface's.** `PolygonRasterizer` cleared and handed over every row it
swept across the whole surface width, and `CoverageMask.FlushTo` walked every dirty row across the whole width too, so a
small fill on a wide surface cost two full-width passes per row it covered. A drawing of thousands of small fills spent
most of its time there: 40% of a 1,448 px wide page of 2,400 fills went into that walk. Additive; no pixel moves.

- A sweep row clears and hands over only the columns its spans wrote. `CoverageMask.MaxRow(y, x0, values)` takes a row
  that starts at a column; `MaxRow(y, values)` is that from column 0.
- The mask keeps the columns it was given as well as the rows, and composites and clears only that rectangle, a row at a
  time (`RgbaImage.BlendCoverageRow`, internal: the clip and the mapping settled once per row, and a pixel at full alpha
  written rather than blended, which compositing makes the same).
- The crossings of a sub-scanline are insertion-sorted and the edges sorted with a struct comparer, where both went
  through a comparison delegate. The order among equal values does not reach a pixel: the span between equal crossings
  is empty, and the winding past a run of them is the same in any order.
- **A transparent `FlushTo` now clears what was gathered.** It returned before clearing, so the next operation
  composited the transparent one's coverage in its own colour.

Measured on a PDF page renderer built on these, drawing at 2048 px, steady state, medians of three alternating rounds of
20: an architectural sheet 1,354 to 362 ms, a hatched detail sheet 285 to 75 ms, a vector cover 73 to 28 ms, a plan page 80 to
45 ms. `CoverageSweepEquivalenceTests` holds random fills on a plain, a clipped and a quarter-turned image to the sweep
and flush as they were, byte for byte.

## 12.7

- **Segmented: an unchosen segment reads, and the chosen one shows, on a dark one-hue palette (#430).** On pilot's Night
  (red on black) a Neutral `Segmented` or `SegmentedMany` drew an unchosen mark and word in `DimText`, 700000 on the
  140000 track, 1.6:1. They now use `UiPalette.ControlDimText` (internal): `DimText` moved toward `ControlText` in tenths
  to the first step that reads 4.5:1 on the track and on the hover fill, in every pixel and cell form. With one ink for
  both, the choice would show only by a 1.1:1 pill, so the chosen segment (or chosen run of `SegmentedMany`; each chosen
  segment in the wrapped form) also gets a 1 px edge (`UiPalette.ControlChosenEdge`: `ControlEdge` where it reads 3:1 on
  the track, else moved toward `ControlText` in tenths), laid over it as an `Overlay` layer so no segment moves or
  resizes. Every multi-hue palette, and a one-hue palette whose `DimText` already reads 4.5:1, draws exactly as before
  (no new node). Locked and Accent bars are unchanged. Limit: the cell form gets the lifted ink but no edge, since a
  border takes a column a side on a cell grid. Consumers' Night captures change (pilot's DesignsView frame toolbar, any
  tianwen night-red Neutral Segmented).

## 12.6

- **Segmented: a segment's icon and word are centred in its height (#428).** The icon and the word of a segment sat in a
  row that was not cross-centred, so the content rode 4 to 5 px above the middle at `ButtonHeight` 28 and the word nearly
  touched the fill's top edge. The row is now `CrossCenter()`ed, as `IconToggle`, `Chip` and `Button` already were. It
  holds in the one-row, wrapped and cell forms, for `Segmented` and `SegmentedMany`, both looks, locked or not. Icon-and-word
  segments therefore move down, and a consumer's captures of them change; word-only and icon-only segments do not. No API
  change. `SegmentedCenteringTests` pins it on the arranged nodes.

## 12.5

`TextSelection` takes pilot's selection behaviour so pilot can drop its copy (#426). Additive: no signature changed.

1. **One highlight band per visual line.** The highlight runs from a line's first covered glyph to its last, so no patch
   per word and no gap between words; `Contains` answers for the same bands. A widget that changes nothing now sees bands
   per line.
2. **A press in the leading selects.** A left press just above or below a line (up to half the gap to the nearest text on
   that side that shares its columns, 4 px with none) starts a selection at that line, the same reach left and right as
   the existing reach beside a line. A widget that changes nothing now sees this too, and the I-beam shows there.
3. **Row drags.** New overload `TextSelection<TSurface>.HandleInput(InputEvent, Func<float, float, bool> inert,
   Func<float, float, bool>? row)` beside the unchanged two-argument one (a separate overload, so the published signature
   stays). Where `row(x, y)` is true and a single left press would start a selection, the press returns false (the row keeps
   its click) and is armed; the selection starts at the place pressed, looked up in the current frame, once the pointer has
   moved 4 px. A release before that selects nothing. New `Pending` (an armed press, neither a drag nor released) and
   `Cancel()` (lets go of the selection and of an armed press). `Clear()` keeps the armed press, because the row's own
   click may clear the selection on that same press; so does a `Frame` that drops the selection.
4. **A widget can route its own selection.** New `PixelWidgetBase.SelectionRouted` (protected virtual, true). A widget
   overriding it to false keeps `WithSelection`'s leaf, `Selection`, the viewport, colours and painting, while
   `InputRouter` never presses, moves, copies, clears or shows an I-beam for its selection. `InputRouter` now also asks
   `SelectionEnabled` when deciding whether any selection exists, so an unrouted widget's selection no longer swallows the
   click under the text of a routed one.

## 12.4

A label with an emoji is measured in the faces it is drawn in (#424). A widget that sets only `EmojiFontPath` (no
`FontFallback`) drew the emoji of a label from that face, but layout measured the whole run in the text face, where the
emoji has no advance, so a `Builder.Button("🗼 Ask", ...)` came out narrower than its words (37.8 arranged against 62.1
drawn at 150 %). The split now lives in one internal class, `EmojiRuns`, and answers measure, ellipsis cut, hover
underline and paint alike: `PixelMeasureContext.MeasureText`, the `TextFit` fit and cut (the cut memo now keys on the
emoji face), the Content.Text painter, and the width helpers (`FitFontSize`, `MeasureButtonWidth`,
`MeasureValueColumnWidth`, tab titles, the menu panel, `PrototypePlayer` labels).

What consumers see: a label with an emoji is now wider (as wide as it draws) wherever only `EmojiFontPath` is set. Bold
and mono text had the same fault with `FontFallback` set too, so it is wider there as well. Text with no emoji, a null
`EmojiFontPath` and a run split by `FontFallback` by coverage measure exactly as before. No public API change, and
pilot can drop its Flights page workaround.

## 12.3

Two places where a control was drawn over its neighbour. No API change; a layout that was right stays as it was.

- **A child in its narrow form is placed by the height it draws (#422).** A parent read a child's height off its full form, also when the
  room it gave the child made it draw its `NarrowForm`. A segmented bar with `wrap: true` in a centred `HStack` was placed as if it were one row
  high, so its second row came out over the line below, and in a `VStack` the next child started under the first row. Now an `HStack`, a
  `VStack` and a wrap read the height of the form drawn at the width the child is given. The width is still read off the full form (or
  the `CellForm` on a cell grid), since the width is what decides the form.
- **A text field without the keyboard keeps its text inside the box (#421).** Only a focused field clipped, so a value or a placeholder
  longer than its field ran out over whatever was beside it. It now ends in an ellipsis where it is cut, showing its start, and the field offers the whole text as its hover text (a masked field offers none, its value being bullets). The width is measured when the text, the face, the size or the room changes, not once a frame. A field with no room at all (its box no wider than its padding) draws no text, selection or caret, rather than painting over its neighbour. Console.Lib's cell painter follows in its own flight.

## 12.2

- **Bare addresses are links (#419).** `MarkdownInlineVisitor.Parse` turns a bare `http://`, `https://` or `www.` address
  in Markdown text into an `MdLink` (GFM extended autolinks), so an app no longer rewrites its Markdown first. The rules,
  in short: the address starts after the start of the text or any character but a letter, digit or one of `/ . - # @ % = & <`
  (so `<https://x>` stays text); the host is segments of ASCII letters, digits, `-` and `_` joined by periods, with no `_` in the
  last two (`www.` needs one more segment, `http://localhost:8080` needs none); the address runs to whitespace, `<`, `>`, a
  backtick or an unmatched `]`, and then loses trailing `. , ; : ! ? * _ ~ ' "`, a trailing backslash, an entity such as
  `&amp;`, and a `)` only while the address has more `)` than `(`. Never inside code, math, or a link or image label.
  The grammar is unchanged and the pairing pass stays linear.
- **`MdLink.IsAutolink`** (init-only, false by default, so the constructor and `Deconstruct` keep their shape): true for such
  a link; its label is the address as written and its `Url` the same, with `http://` put in front for `www.`.
- **Pointer cursor.** Every Markdown link leaf that has an `OnLink` now shows `CursorKind.Pointer`; one with no `OnLink`
  keeps no hit and no cursor.
- **For consumers.** Every `Builder.Markdown` surface gains links with no change. Console.Lib prints ` (url)` after a link,
  so it should skip that for `IsAutolink` (its own flight). pilot's `ChatLinks` links are unchanged, since a rewritten
  address sits in a link label.

## 12.1

- `SharpAstro.DIR` (and the `SharpAstro.DIR.*` packages) take `SharpAstro.Png` and `SharpAstro.Svg` 3.45 (were 3.42), so the library is tested against the decoders its consumers load. 3.43 to 3.45 are the Codecs releases for JPEG CMYK samples (`JpegDecoder.DecodeCmykTo`), JBIG2 one-symbol dictionaries and the JPEG 2000 progression orders (RLCP, RPCL, PCRL, CPRL), and a faster 9/7 decode. They changed no PNG, APNG or SVG decoding, so nothing here changes and no baseline moved.
- The packed dependency floor is the version the floating `3.45.*` pin resolved to at pack time, 3.45.2541 for both `SharpAstro.Png` and `SharpAstro.Svg`, not 3.45.0. A consumer pinning either below 3.45.2541 (an earlier 3.45 build such as 3.45.2501 included) gets NU1605 on restore; raise the pin to 3.45.2541 or later.
- The consumers get the 3.45 floor when they take 12.1: `SharpAstro.Console` (6.0.3641), `SharpAstro.SdlVulkan` (8.0.6651) and `SharpAstro.WebGl` (2.1.801), each of which requires `SharpAstro.DIR` 12.0.14821 or later, and the apps tianwen and pilot. None is changed here.

## 12.0

**The packages move under the `SharpAstro.` prefix** (SharpAstro/.github#20). Only the package ids change: the
assemblies, the csproj files and every namespace (`DIR.Lib`, `DIR.Lib.Layout`, ...) are the same, and the code is
11.140's. `DIR.Lib` is now `SharpAstro.DIR`, and `DIR.Lib.Debug`, `.Html`, `.IconBaker`, `.Shaping` and `.Testing`
are `SharpAstro.DIR.Debug`, `.Html`, `.IconBaker`, `.Shaping` and `.Testing`. The old ids are deprecated on nuget.org
in favour of the new ones. It is a major release because a graph holding an old id beside a package that depends
on the new one restores the same assembly twice; [MIGRATION.md](MIGRATION.md) has the port.

## 11.140

A behaviour fix, additive (#408): a hover inside an open popover no longer raises the tooltip of a region the
popover covers when the popover's own row states none. The popover's backdrop (`ClickableRegion.Dismisses`,
`Node.DismissesPopover`) now ends `InputRouter`'s tooltip lookup, and its hover-node lookup (the one that
decides whether to ask for a frame), exactly as a surface does. The content registers after the backdrop, so a
popover row's own tooltip still wins, and the pointer claim still covers a hand-made popover with no backdrop.
No API change. Pinned by `InputRouterTests` (a run under a popover row with no tooltip, a row with its own
tooltip, a region in a widget beneath, the run's tooltip due again after the popover closes, a move over a
covered hover node asking for no frame, and an outer popover row under an inner popover's backdrop staying
silent). A popover nested in another popover's content (a dropdown in a popover) ends the router's tooltip
and hover walks at its own backdrop, as a click does. The painter's hover fill (`HoverMayAnswer`) is left as it
was: it keeps the first popover's content as its claim, so an outer row under the inner backdrop still lights
on the painter's next paint while the router no longer asks for a frame for it, and that highlight can lag
one frame. Consumers (Console.Lib, SdlVulkan.Renderer, WebGl.Renderer, tianwen, pilot) only stop seeing
covered tooltips inside an open popover. `DrawboardLtd/vulkan-pdf-viewer` can drop its hand guard
`ComparePanel.CardTooltip` in a viewer flight once the package is out.

## 11.139

`Builder.Button` takes a fixed `width` that centres its label (#410). Additive.

- Both overloads (`ButtonKind` and `ButtonStyle`) take an optional `float? width` (design units) and `bool fill`. `width` gives the button exactly that width with the label, its icon and the opens chevron centred, and a label too long for it ends in an ellipsis (known limit: a width too small for the padding, icon and chevron leaves the label no room, so none of it shows). A `width` that is not finite or is negative throws `ArgumentOutOfRangeException`. `fill` takes the parent's width with the label centred; a `width` wins over it. Both are exposed because a form's column of equal buttons and a button in a stretching row are the same need, and `ButtonCore` already carried both. `.WFixed(w)` on the returned node still works but leaves the label at the start, which is what #410 reported.
- The two 9-parameter signatures stay in the assembly as `[EditorBrowsable(Never)]` forwarders, so a consumer compiled against 11.138 binds unchanged.
- `ButtonWidthTests` pins centring, the ellipsis, the disabled state and the kept signatures; `ButtonWidthRenderTests` pins the before and after captures `button_width_dark.png` and `button_width_light.png`.
- Pilot's three hand-widened buttons (in `PullRequestsView.Drawing.cs`, `AboutCard.cs` and `SummaryCard.cs`) move to it in a pilot flight once the preview package exists.

## 11.138

A code block with `MarkdownStyle.OnCopy` keeps no Copy reserve column on a character-cell grid (#406). Additive.

- On a cell grid the reserve column (`WFixed(CopyReserve)`) takes a cell form that takes no column (`OrInCells(Spacer().WFixed(0))`), so a block's lines arrange exactly as wide as with `OnCopy` null. The 11.137 follow-up line named only the missing marker; the reserve also cost a terminal block about `CopyReserve` / units-per-column columns on its right. The pixel form, `HoverRow` and every pixel baseline are unchanged. Unblocks Console.Lib #125 (CON125).
- `MarkdownCopyButtonTests.OnACellGridTheCopyReserveTakesNoColumn` pins it with an `IsCellGrid` int context.

## 11.137

Markdown code blocks get a Copy button (#404). Additive.

- `MarkdownStyle.OnCopy` (init-only `Action<string>?`): when set, each fenced code block in `Builder.Markdown` draws a Copy
  button (`IconKind.Copy`, tooltip "Copy") at its top right, inside the block, shown only while the pointer is inside the
  block. A press calls `OnCopy` with the fenced text exactly: lines joined with
  `\n`, no fence lines, no language tag. Null changes nothing. The block keeps a fixed right reserve (`CopyReserve`), so a
  long line is cut before it and showing the button moves nothing. The button is as wide as "Copied" needs
  (`CopyButtonWidth`). The button is mouse-only: it is revealed by the pointer and sits in no declared list, so there is
  no keyboard reach yet (that needs a focus model).
- `Node.IsHoverRow` / `HoverRow()`: a container with no hit, hover fill or selection is a row for `RevealsOnRowHover`, so a
  child can be revealed while the pointer is inside it. Not Markdown-specific.
- Copied state: after a press the icon is replaced by "Copied" in the same rect for 1.5 s (`MarkdownStyle.CopiedMilliseconds`),
  4.5:1 on the block and on the hover fill (`CopiedInk`). General mechanism: init-only `Node.PressConfirm` (set with
  `ConfirmPress(form, ms)`) on a leaf with a hit, with the press kept per painted instance (the hit and its ordinal in the paint, so identical blocks are two) by
  `WindowUiSettings.NotePressed` / `NotePressConfirm`, timed from the first paint after the press on
  `MotionMilliseconds`, like `NoteKnob`. No timer and no thread: `IsMoving` is up only while it
  shows, a later cycle on an unmoved clock ends it at once, and it stays shown if the pointer leaves the block.
- Follow-ups outside this repo: Console.Lib's cell painter draws no marker (the button has an empty `CellForm`); pilot sets
  `OnCopy = CopyText` through PIL1744's pin bump.

## 11.136

Additive (#402). `SwitchStyle.For` keeps the lighter on knob only while it reaches 1.8:1 on the accent (`OnKnobMinContrast`),
else it takes the darker of body text and page. A bright accent (#1CF2D8, 1.4:1 with white) now gets a dark knob; tianwen's
orange (about 2.9:1) keeps the white one, and every palette already in the tests keeps its knob. The hover fill and the
off knob that follow the on knob follow the chosen one.
On a dark palette the hovered off knob stays the lighter colour (the off track is dark), so only the on knob changes there;
on a light palette the off knob and its hover follow the darker on knob, which reads on the light off track (3:1, pinned by a
test). `OnKnobMinContrast` is pinned at its boundary by a grey-accent walk. Consumers (Console.Lib, SdlVulkan.Renderer,
WebGl.Renderer, tianwen, pilot) read the same `SwitchStyle` and need no change; none was built here. Pilot's AutopilotSwitch and NightSwitch pick it up through a preview pin.

## 11.135

Additive (#397). The new `UiPalette.ControlText` role (init-only) is the ink of the neutral controls. On a dark one-hue
palette (a chromatic `BodyText`, e.g. red on black) the control fills and edge are stepped toward the ink's hue and the
ink reads 4.5:1 on rest, hover and pressed; the DSN-1 v4 switch draws its off knob, hover knob and off edge in that hue
(3:1 on the off track and the panel) with the label in the control ink and no grey. Multi-hue palettes derive exactly as
before: `ControlText` is `BodyText` unchanged on every palette that is not a dark one-hue one, even when `BodyText` misses 4.5:1 on a fill.
Pilot may drop both Night blocks in `UiThemes.Build`, with one limit: the neutral Segmented chosen label, the off `IconToggle`,
the `ConfirmStrip` Cancel label and the switch `stateLabel` still draw `BodyText`, not `ControlText`, so keep whatever Night
override those need. `TintedButtonRenderTests` baselines `tinted_button_onehue_wide.png` and `tinted_button_onehue_narrow.png`
are regenerated (the Standard buttons now have a red edge and fill, not grey).

## 11.134

Additive (#396): status pills and a lit chosen pill from `Builder.Button`.

- `ButtonStyle.Tinted(fill, hover, palette, metrics, pressed?)`: a host-given fill and hover, pill-round, with the ink moved toward black or white until it reads 4.5:1 on rest, hover and pressed; its disabled ink is the ink mixed toward the fill, backed off in tenths so it keeps 3:1 on the rest fill (the same rule gives `Lit` its disabled ink), so a disabled pill is dim, never unreadable.
- `Builder.Button(label, ButtonStyle, ...)`: an overload taking a style the caller holds.
- `ButtonKind.Pass`, `Pending`, `Fail` (Success, Warn, Error tints) and `Lit` (accent, pill-round), appended; `ControlStyles.Pass`, `Pending`, `Fail`, `Lit` with `*OrDerived` accessors, set by `For`.
- A button label wider than its room now ends in an ellipsis (one-line `Wrap.Ellipsis`) instead of being cut by the edge, and a label over 32 characters is the tooltip when none is given.
- Tree shape: every `Builder.Button` label is now inside a one-line `Wrap`, one node level deeper than before, so a consumer test that reads a button's label as a direct child of the button stack must look through the Wrap (Console.Lib, tianwen and pilot, when you move your pin). The ellipsis covers a one-line pill only; pilot's wrapped multi-line `ChoicePill` form stays its own. A label of 32 characters or fewer that is cut in a very narrow room has no tooltip unless the caller gives one.
- Prototype: button `style` accepts `pass`, `pending`, `fail` and `lit` (`prototype-format.md`).
- `TintedButtonRenderTests` pins six baselines (dark, light, one-hue; wide and narrow).

## 11.133

- **New package `DIR.Lib.Testing`: the hand-made text button scan, shared (#395).** `HandMadeTextButtonScan` (namespace
  `DIR.Lib.Testing`) finds a text button made by hand, a `Builder.Text` leaf made clickable with `.Clickable(`, `.Follows(` or
  `.Pressable(` instead of `Builder.Button`. It is the union of tianwen's `EveryTextButtonIsABuilderButtonTests` scanner and
  pilot's PIL1288 copy: the three markers, the walk back to the chain root, and the walk through a local variable the leaf was
  assigned to. It reads source text only, so it finds a button written in source and does not see one built at run time or in a
  generated file.
- API: `FindHandMadeTextButtons` (a source text, optionally with its own markers) returning `Site`s, `DefaultMarkers`,
  `SourceFiles` (the files of the named projects under a source root), `CountSites`, `Tally`, and the two list comparisons
  `Unlisted` (a site not on the allowed list) and `Stale` (an allowed entry that no longer matches).
- The package has no dependency: no xunit, no Shouldly, no `DIR.Lib`. `TestingPackageTests` opens the nupkg and pins
  `lib/net10.0/DIR.Lib.Testing.dll`, its XML docs and an empty dependency list.
- Adoption, one consumer flight each (named here, not done here): tianwen's `EveryTextButtonIsABuilderButtonTests` and pilot's
  (PIL1288) delete their scanners, reference `DIR.Lib.Testing`, and keep only their `NotAButtonSites` list, their projects and
  their source root. For tianwen: the shared scan also follows `.Follows(`, `.Pressable(` and locals, so its list may need new
  entries on adoption: one is known, the `Move` helper in `TianWen.UI.Abstractions/MountJogControls.cs`, a `Builder.Text` leaf made
  `.Pressable(new HitResult.ButtonHit($"{idPrefix}MountMove{glyph}"), ...)`, which its list does not carry. A consumer that must
  keep its old marker set passes it to `CountSites(files, markers)`.

## 11.132

- **`Builder.RemovableChip` (#394):** a chip that owns its close mark as a second hit (the body and the close are separate hits, so
  a press on the cross removes and a press on the label does not), elides a long label with the whole text on hover, and takes
  every colour from `ChipStyle` and palette roles, so a night palette works. `RemovableChipTests` pins it.
- **`SwitchSize.Row`:** a sized `Builder.Switch` whose outer box, ring room included, is exactly `UiMetrics.ButtonHeight` high, so
  it shares top, bottom and middle with a Standard `Button` beside it (Regular is 30 high at the defaults, taller than a 28 row).
  The track is ButtonHeight less the ring room both sides (20), its width keeps the 40 to 22 proportion (36), the knob is 16; asking
  and focus never move the layout. Appended, so Regular and Small keep their numbers and baselines; the prototype `switchSize`
  accepts `row`. `SwitchControlTests` pins it beside a Button (`switch_row_height.png`).
- Per-segment ink for an accent `Segmented` is `ButtonGroupOption.Ink` from 11.130.
- Additive. Pilot (PIL1288) adopts it in its own flight. Console.Lib's cell painter needs nothing new (no new `IconKind`).

## 11.131

- **Segmented accent bar: the ring is one whole-pixel width all round (#392).** At a fractional scale (125%, 150%) the border
  reserved a fractional extent but is stroked in whole pixels, so the segments' fills covered the stroke's second row: the ring
  read 1 px on the top edge and 2 px elsewhere, and a hover fill stopped short of the ring it was meant to sit inside. The
  engine's default `MapExtent` now reserves a border in whole surface units (one at least), so the ring is one stroke the
  segments, the run fill, the round-end patches, the dividers and the hover and pressed fills all sit inside. The wrapped accent
  form, which padded its items by the (fractional) line width, takes a clear border of that width instead.
- `SegmentedAccentRingTests` reads the ring width along the top and bottom of every segment and at both round ends, and each
  divider's meeting with the ring, at scale 1.0, 1.25 and 1.5 in dark and light, for `Segmented` and `SegmentedMany`, at rest and
  hovered, and the wrapped form's rows. No baseline moves.
- Additive fix, no API change. Consumer: pilot #1713. Console.Lib cells are unaffected (a cell grid has no fractional extent).

## 11.130

`ButtonGroupOption<T>` takes an init-only `Ink` and `Dim`, so a host can draw one segment dimmer without disabling it (DIR.Lib #385; pilot #1713 is the consumer: a `SegmentedMany` in the Accent look dims the segment of an unreachable node, and the words still carry the meaning). Additive, and the record's constructor and `Deconstruct` keep their shape.

`Ink` is the text and icon colour of that segment, drawn as stated (the caller owns its contrast) and winning over `Dim`. `Dim` keeps the segment pressable, with no disabled cursor and no `DisabledReason`, and draws an unchosen segment's ink dimmer; a chosen segment keeps its chosen ink. The dim ink is `SegmentedAccentStyle.TintDimInkOrDerived` in the Accent look (an optional init-only `TintDimInk` overrides it), derived by moving the tint ink toward its fill in tenths and stopping at the last step that keeps 4.5:1 on the rest, hover and pressed fills; the Neutral look moves `DimText` toward the track in fortieths and stops at the last step that keeps 4.5:1 on the rest fill only (the 4.5:1 guarantee on rest, hover and pressed is the Accent look's; Neutral hover reads lower, because the palette's own `DimText` already misses 4.5:1 on `Separator`). `Ink` also wins on a locked bar. `Segmented` and `SegmentedMany` honour both in every look and form (pixel, wrapped, cell); `Builder.ButtonGroup` honours `Ink` only. Colour never carries meaning alone, so the label or tooltip must still say why the choice is dim.

Console.Lib cells need nothing new: the ink is an ordinary per-segment colour in the tree.

## 11.129

Opt-in wrap for `Segmented` and `SegmentedMany`, for pilot #1713 (DIR.Lib #389). The wrap changes nothing for a caller that does not opt in, and every existing baseline is unchanged. Two behaviours change for every caller, described next.

An enabled segment of a `Segmented` or `SegmentedMany` bar now shows the pointer cursor. The horizontal list and the bar's focus ring are declared only when an enabled segment has no hit of its own, so a bar whose segments all carry their own hit no longer offers a list that no row can reach, and no longer takes the page's Up and Down.

`Node.Wrap` takes a `LineBar` (`WrapLineBarStyle`): a fill, edge and optional divider drawn behind each arranged line, so every row of a wrapped group reads as one joined bar. The arranged bars are reported on `ArrangedNode.LineBars` and the dividers' places on `ArrangedNode.LineJoints`; a divider falls only between two neighbours on one line, never at a line's start or end. `WrapLineBarStyle.EndOutset` grows the drawn bar outward at each row end (the wrap pads that much itself, so the bar stays inside the room), and what is drawn over a bar dims toward the bar's fill, not the page. The arranged lines are held behind one reference on `ArrangedNode` (8 bytes on every entry, not 16); `LineBars` and `LineJoints` read through it.

`Builder.Segmented` and `Builder.SegmentedMany` have new overloads with a required `bool wrap`; the old overloads keep their exact signatures. When the full form does not fit, the segments break onto rows, each row a joined bar drawn with the Wrap line bar and never wider than the room (while each segment fits the room alone: one wider than the room keeps its width and overflows, a segment is never cut), on a pixel surface and on a cell grid alike. A chosen segment of a wrapped `SegmentedMany` lights under the pointer and when pressed, as one in a run does, and the wrapped Neutral bar's row ends sit as far from the end segments as the one-row track's (SegmentedInset). The wrapped form is the narrow form: it keeps the words, and the icon-only form is not offered. A chosen run in `SegmentedMany` splits at a row break.

- **Dropdown menu width**: a menu opened under a button is as wide as its widest entry and never narrower than the button (it was fixed at the button's width, so a long entry was cut with an ellipsis). A point anchor (a context menu) is unchanged, and the menu is still capped to the window.

Not checked here: Console.Lib's cell painter draws no Wrap line bar yet, and pilot #1713 pins this release and passes `wrap: true`.

## 11.128

One behaviour change, on cell grids only: an icon is at most one row high where the measure context's `IsCellGrid` is true. The pixel
form of every control and every pixel baseline are unchanged.

- **Icons on a cell grid measure one row high (behaviour change for cell layouts).** On a context whose `IsCellGrid` is true, the
  engine measures a `Content.Icon` as `ToSurfaceX(size)` wide and `min(ToSurfaceY(size), 1)` high (`Engine.cs`, the icon case of the
  content measure). A pictogram paints in one cell row, so a taller measure only left empty rows under it. Before, it converted its
  design size on both axes. Consumers with cell layouts (Console.Lib, tianwen, pilot) see it as follows: under Console.Lib's
  `PixelAuthored` (8 x 16 units a cell) an icon with a design size over 24 units, two rows or more before, is now one row; under
  `CellAuthored` (1 x 1) every icon taller than 1 unit is now one row (a 12-unit icon was a 12-row square). A cell layout that sized
  a row around a tall icon gets shorter by those rows. Pixel contexts (`IsCellGrid` false) measure icons as before.
- **#386 (pilot #1713): the Segmented cell form is pinned to one row under Console.Lib's two contexts.** `SegmentedCellContextTests`
  models `CellMeasureContext.PixelAuthored` (8 x 16, `KeepsRowPerLine`, including the `HasFill` and vertical `HasContent` rules of its
  `MapExtent`) and `CellAuthored` (1 x 1, plain rounding), and arranges `Segmented` and `SegmentedMany` (Neutral and Accent, enabled,
  locked and display, wide and narrow, word and icon options, and one node under both contexts in turn) in a 100x5 and a narrow rect.
  Every control and segment is one row high, each word and `ListItemHit` has a non-empty rect, and no pixel-form `Overlay` or accent
  divider is arranged. The icon options are what found the icon change above: without it an icon segment was 12 rows high under
  `CellAuthored`.
- **Diagnosis of pilot #1713's trace.** The reported tree (`Overlay` nodes, a 23-wide bar, segments 0 rows high) is the PIXEL accent
  form, which only a context whose `IsCellGrid` is false arranges. With `IsCellGrid` true the cell form is taken and arranges one row
  high (verified against 11.127 source), and the layout memo cannot carry a measure from one context to the other, since neither
  context names a `MeasureKey`. `A_context_that_is_not_a_cell_grid_arranges_the_pixel_form_zero_rows_high_the_issue_trace` reproduces
  the trace exactly. So the cause is on the consumer's side: pilot must check the DIR.Lib version its restored Console.Lib was built
  against (an `IsCellGrid` override needs 11.116 or later) and that its context, or any wrapper of it, answers `IsCellGrid` true.
  The Segmented builder itself is unchanged.

## 11.127

Additive. `Builder.Segmented` gains an opt-in accent look and a multi-select form (#380). The neutral DSN-1 v4 look stays the default: tianwen's screens and pilot's DesignRenderParityTests render it, so every existing call, overload and baseline is unchanged and the new look is chosen by a `SegmentedLook` argument.

- **Accent look** (`SegmentedLook.Accent`): the chosen segment in `UiPalette.Accent` with `InkOn` ink, the others a tint of the accent with 4.5:1 ink, segments joined edge to edge inside a fully round bar, split by a 1 px divider in the bar's ring colour (only the first and last segment are rounded, on their outer side). One row on a cell grid.
- **`Builder.SegmentedMany`** (either look): a set of chosen values and an `Action<T, InputModifier>`, so a plain click picks one and Shift or Ctrl adds or removes, as `Chip` does; `SegmentedSelection.Next` computes the next set. Chosen neighbours draw as one run (one fill, no gap or divider, square inner corners). Left and Right only move the keyboard; Enter and Space press the segment under it.
- **`DeclaredList.ActivateOnSpace`** (init-only, opt-in) and a `Node.ListOf(cursor, id, horizontal, selectOnStep, activateOnSpace)` overload: a bare Space with no text field focused presses the cursor's row as Enter does, but only for a list that asked. Only `SegmentedMany` asks; every other declared list (a `ConfirmStrip`, a list page) keeps Space for its host, so Space never confirms a destructive strip.
- The multi-select form paints a focus ring on the segment under the keyboard (the cursor moves apart from the choice), and a chosen segment has a hover and pressed fill. The accent divider is centred on the bar.

## 11.126

Additive. HTML for UI reads tables and tab strips, and the subset's guide ships inside `DIR.Lib.Html`.

- `HtmlGuide` (new, public, in `DIR.Lib.Html`): `Text` is `html-for-ui.md` as it shipped (an embedded resource, LF line ends), `Section(heading)` one of its `##` sections, and `BrowserDifferences` its "Where it differs from a browser" list. A host that quotes the subset to an author reads it from the package it builds with; pilot's designer brief kept a hand copy of that list, which still said 11.124 while pilot built with 11.125 (no content-box rule, no range-bind note). `HtmlForUiDocTests` holds the shipped text equal to the page.
- Tables: `<table>` translates to the prototype `table` kind. The header row (a `thead` holding one `tr` of `th`, or the table's first `tr` when all its cells are `th`) gives `columns` from the `th` texts and `columnWidths` from their `width` (a px length is fixed, none or `auto` shares the rest as `star`; left out when no `th` states one), as a browser's `table-layout:fixed; width:100%` table lays it out. Every other `tr` (in a `tbody`, or directly) is a `tableRow` taking `data-action`, `data-double-action` and `data-selected-when`; each `td` is read as a `div` in block flow. `thead`, `tbody` and the header row make no node: an attribute or a declared property on one is a problem, except the text properties a `tbody` passes to its cells. A missing header, a `th` with anything but `width`, a percentage column, a cell past the last column, a `th` in a body row, `colspan`/`rowspan`, `display`, `width` or `height` on a `td`, `width` or `padding` on a `tr`, layout properties on the table or its rows, and `caption`/`colgroup`/`col`/`tfoot` are problems at their line and column. A `tr`'s `height` is its row's height. `table` is block-level for the stretch rule.
- Tabs: a radiogroup with `data-style="tabs"` translates to the prototype `tabs` kind (`options` from the labels, `bind` the shared name, a `Choice` bind for the generator). A `data-style` other than `segmented` or `tabs` stays a problem.
- `html-for-ui.md`: new Elements rows (`table`, `thead`, `tbody`, `tr`, `th`, `td`), a Tables section, the tabs control, two "Where it differs from a browser" bullets (a table's fixed layout and theme look; a tab strip's state is its label), and "Still out" now names `tree`, `split`, `busyButton` and content-sized or weighted table columns.
- New fixture `tables` (`Fixtures/Html/tables.html` and the hand-written `tables.json`, pixel-identical); new baselines `html_tables_main_dark.png` and `html_tables_main_light.png`. No existing baseline changed.
- A declaration from a rule whose selector is `*` alone (a reset; `.x > *` and `* *` are not) is marked `Universal` by the cascade and is not reported where it has nothing to land on (`thead`, `tbody`, the header `tr`, `th`, a body `tr`'s width and padding, the table layout properties on a table, row group or row, a cell's `display`, `width` and `height` (a universal size is dropped, not emitted on the cell), and a body `tr`'s width (dropped, as CSS ignores it; a universal `height` on a `tr` stays, and the table itself keeps a universal width or height), `:hover` declarations, and a themed control's, tabs', fill's or icon's no-effect properties), and `box-sizing` is never reported on table parts, so `* { box-sizing: border-box; padding: 0; }` over a table is no problem. A rule that names the element, a class, an id or the style attribute is still reported.
- Consumer effect: none until a host writes tables or tabs in HTML. pilot's designer brief moves its browser-differences list to `HtmlGuide.BrowserDifferences` and drops `table` and `tabs` from the kinds that still need a JSON screen.

## 11.125

Additive in the API; HTML translated by `DIR.Lib.Html` lays out larger where a width or height meets padding or a border, and a range with no value starts halfway, as a browser draws them. #378.

- Content-box sizing: an authored `width` or `height` length sizes the content box, as CSS's default does. The translator adds the padding on both sides of the axis and the drawn border width (1 for a colour with no width, 0 for none) unless `box-sizing: border-box` applies; a dock side's size follows. `auto`, `100%`/star, `flex-grow`, the body's size, `img`/`canvas` attributes and the translator's own control widths stay as written.
- `button`, `select`, `progress` and a checkbox or radio `input` default to `border-box`, as a browser's own stylesheet draws them (checked in headless Edge: a 100px button with padding draws 100 wide); a text `input` and a range stay content-box, as Edge draws them (`width:200px;padding:4px 8px;border:1px solid` draws 218). An explicit `box-sizing: content-box` on a border-box control still folds.
- `box-sizing` joins the CSS subset (not inherited; a bad value is a problem at the value). The universal selector `*` is accepted alone, in a compound and with combinators, at specificity 0, so the usual `* { box-sizing: border-box; }` reset works; `a*` and pseudo-elements stay problems.
- The prototype `slider` kind takes an optional number `value`: the position shown while its bound state is unset (never written into the state), clamped into min..max. JSON without it draws as before (at min).
- A range in HTML gets HTML's defaults: the translator emits `min` 0 and `max` 100 when absent, accepts a `value` within min..max (else a problem at the value) and emits it, else the midpoint.
- Fixture decisions: imaging twin side size 150 to 174 (as Edge draws it; the column starts at 190), the gain range carries `value` 120, and `HtmlImagingFixtureTests` asserts the 174; `dsn1-v2.html`, `dsn5-v1/grid.html` and `dsn5-v1/home.html` gain the `* { box-sizing: border-box; }` reset because their JSON is the original design (JSON untouched, still pixel-identical); `toolbar.css` `.bar` gains `box-sizing: border-box` (baselines unchanged); `layout.json` takes the browser's sizes (dock top 44, left 102, bottom 42; open dialog 266x116); `controls.json` gains `"value": 5` for the range's midpoint.
- Baselines changed: `html_imaging_camera_dark/light`, `html_imaging_session_dark/light`, `html_layout_dock_dark/light`, `html_layout_open_dark/light`, `html_controls_main_dark/light`.
- Consumer effect: HTML translated by DIR.Lib.Html lays out larger where a width or height meets padding or a border, and a range starts halfway (pilot's designer, PIL1703).

## 11.124

Additive in the API; HTML translated by `DIR.Lib.Html` lays out differently from 11.123 (a form in a column now draws as a browser draws it). #376: a designer's form draws as a browser does.

- Stretch: a child of a flex column, and a block-level child of block flow, with no `width` and no `align-items` saying otherwise, stretches across its parent (`width: star`), as CSS does. A field row is as wide as its column, so `justify-content:end` right-aligns its children. Links, icons, images, switches, checkboxes, button groups and segmented controls keep their own width.
- Intrinsic control widths: a control with no CSS width and no `flex-grow` gets Edge's default at 14 px: 130 for a range, 170 for a text input, 160 for a progress, `auto` for a select (widest option plus the caret).
- A `<label for>` at a `select` or a `progress` stays visible text where it is written, instead of becoming the control's caption.
- A dropdown with no state value shows its first option (a builder change, so hand-written JSON prototypes with no `label` change too; the bound state stays empty until the user chooses). The translator gives a select `width: auto` unless stated; in the JSON format a dropdown with no `width` still fills. A stretched `textInput`, `slider`, `progress` or `dropdown` keeps its intrinsic width (`minWidth` 170, 130, 160, widest option) as the floor of what a content-sized parent measures.
- An icon with no declared or inherited font-size is drawn at 14, the inherited text size.
- Fixture: `Fixtures/Html/imaging.html`, `imaging.css` and the hand-written `imaging.json` (a Camera form and a Session grid of cards), with `html_imaging_camera_dark.png`, `html_imaging_camera_light.png`, `html_imaging_session_dark.png` and `html_imaging_session_light.png`; `HtmlImagingFixtureTests` asserts the arrangement and that `Prototype.Check` reports no findings.
- Twins and baselines changed by the stretch rule: `layout.json`, `leaves.json`, `form.json`, `controls.json`; `html_layout_main_*`, `html_leaves_main_*`, `html_leaves_other_*`, `html_form_main_*` and `html_controls_main_*` (dark and light).
- Docs: `html-for-ui.md` states the stretch, intrinsic width, label and icon rules and the "Where it differs from a browser" list.

## 11.123

Additive. #374: HTML for UI widens the subset to the vocabulary the designs use.

- `DIR.Lib.Html` reads the leaf forms (`spacer`, `box`, `fill`, `icon`, `markdown`), the attributes any element takes (`data-action`, `data-double-action`, `data-when`, `data-selected-when`, `title`), the container forms (`grid`, `wrap`, `dock`, `overlay`, `modal`) and the controls (`select` as dropdown, range as slider, `progress`, a radiogroup as buttonGroup or segmented, a `role=switch` checkbox as switch), each lowering to existing prototype JSON with its misuse a problem at its line and column. `width` and `height` of `100%` are `star`.
- `HtmlPrototype.TranslateScreen(html, id, stylesheet?)`: one screen per file. It returns the screen's `{id, title, root}` with a source map keyed from `$`, needs no body width or height, and leaves a `goto:` to the host's `Prototype.Load`.
- `HtmlBindKind` gains the kinds for a choice (select, radio group) and a number (range) beside the checkbox, text and switch kinds, and the #370 generator types each bind: `bool` for a switch, `string` for a select and a radio group, `double` for a range.
- Tests: `HtmlScreenTests`, and `HtmlDesignTests` over DSN-1 v2 and DSN-5 v1 (JSON copied unchanged from the designs folder), each screen rendering pixel-identically from HTML and JSON in dark and light.
- Docs: `html-for-ui.md` lists every form and what is still out (tabs, tree, treeRow, table, tableRow, split, busyButton, margins, floats, other positioning, media queries, animation).
- One output changed shape, with rendering unchanged: an empty `div` was a `vstack` with no children in 11.122 and is now a `spacer` (a `box` with a `background-color`); an empty `div` that declares `display:flex` or `display:grid` stays that container. Nothing else existing changed shape.

## 11.122

Additive. #370: HTML for UI at build time. A `*.html` file listed as an AdditionalFile becomes a typed partial class.

- `DIR.Lib.Html`: `HtmlTranslation` exposes `Screens`, `Calls` and `Binds` (each with its `HtmlSourcePosition`), the names generated code is typed from. The translator itself now reports the checks the loader makes of its output (a link to no screen, a screen id used twice, an `id` used twice on one screen), so a build-time translation that passes cannot be rejected by `Prototype.Load` at run time.
- `PrototypeState.ValueChanged` (the name of the value that changed) and a `PrototypePlayer` constructor that plays over a `PrototypeState` the caller owns, so several players can share one state.
- `DIR.Lib.SourceGenerators` gains `HtmlUiGenerator`: for each `*.html` AdditionalFile it emits `<Namespace>.<Class>.g.cs`, a partial class in the project's root namespace (the AdditionalFiles metadata `Namespace` and `ClassName` override both) holding the prototype JSON, `Document`, a `Play` method returning a `PrototypePlayer<TSurface>`, a `<Name>Clicked` event per call, a typed property and `<Name>Changed` event per bound name over a `State` the instance owns, and the screen ids as `Screens` constants. Every problem is an error diagnostic `DIRHTML001` to `DIRHTML005` at the HTML or linked stylesheet's line and column. Inert without `*.html` AdditionalFiles.
- Packaging: the DIR.Lib package (and the Debug twin) carries `DIR.Lib.Html.dll` (netstandard2.0) in `analyzers/dotnet/cs` beside the generator, and its `buildTransitive` targets declare `CompilerVisibleItemMetadata` for AdditionalFiles `Namespace` and `ClassName`. Every consumer's compiler now loads the generator and `DIR.Lib.Html`.
- Docs: an "At build time" section in `html-for-ui.md` with the diagnostics table, held to the generator's descriptors by `HtmlForUiDocTests`.
- Tests and CI: `HtmlUiPackageTests`; `tools/html-ui-check` is a consumer built against the packed nupkg, run by a new CI step after Test.

## 11.121

Additive. #369: HTML for UI. A prototype can be written as HTML and CSS.

- New package `DIR.Lib.Html` (netstandard2.0 and net10.0, no dependencies, AOT safe): an HTML tokenizer, a CSS parser, selectors with specificity, the cascade (style elements, linked sheets through a callback, `style` attributes, inheritance) and `HtmlPrototype.Translate(html, stylesheet?)`, which turns the subset of `html-for-ui.md` into prototype JSON, or problems at their line and column, with a map from JSON paths back to the source. `DIR.Lib` and `DIR.Lib.Debug` depend on it at the same version.
- `Prototype.LoadHtml(html, stylesheet?)` returns what `Prototype.Load` returns; the translator's problems and the loader's are both placed at their HTML line and column.
- `PrototypeProblem` gains init-only `Line`, `Column` (1-based, 0 when there is no source position) and `File` (null for the HTML, the href of a linked sheet). `ToString` prefixes `file:line:col` only when `Line` is above 0, and `ProblemsToJson` leaves the new fields out when they are unset, so `Load`'s problems print and serialise as before.
- Prototype format: `paddingY` (common), and `align` and `justify` on `vstack` and `hstack`, lowered from existing builder pieces with no engine change.
- New page `html-for-ui.md` listing the subset, linked from `prototype-format.md` and held to the translator's tables by `HtmlForUiDocTests`.
- Tests: `HtmlFixtureTests` (a form, two linked screens and a flex toolbar with a linked sheet translate and load clean, render against eight new `html_*` baselines in a dark and a light palette, and render the same pixels as their hand-written JSON), `PrototypeLoadHtmlTests`, `HtmlForUiDocTests`.
- CI: the DIR.Lib.Debug twin check restores `DIR.Lib.Html` from the Release build's output folder, since nuget.org does not hold the stamped version until the publish step.

## 11.120

Additive. Closes #368; #369 and #370 build on it.

- Prototype node ids: `PrototypeNode.Id` (letters, digits, '-' and '_', unique within its screen, checked by the loader), `Layout.Node.Id` with `WithId`, and `ButtonHit(id)` as the hit of a clickable node that has one.
- `call:<name>` actions: `PrototypeActionKind.Call` (appended), `PrototypeCall` (`Name`, `NodeId`, `ScreenId`, init-only), `PrototypeTreeBuilder.Called` and `PrototypePlayer.Called`. A call only reports: no state is written and no screen changes. It is taken by `action`, `doubleAction`, `trailingAction`, Enter on a tree or table row and a modal's scrim; a node with an id and no `call:` action calls nothing. The loader reports an empty or malformed name at the action's path.
- Tests: `PrototypeCallTests`, and `PrototypeFormatDocTests` holds every `PrototypeActionKind` to the action bullet of the doc both ways.

## 11.119

Additive. #270 parts 1 to 4 (the buffer, undo as edits, the editor on the buffer, layout of what is on show); part 5, Console.Lib's `TextArea` drawing the same state, is that repo's next release.

- New `TextBuffer`: a piece tree. Pieces of the loaded text and of an append-only typed buffer sit in a treap (a balanced binary tree with random priorities), each node keeping its subtree's length and line-break count. `Length`, `LineCount`, `Version`, the indexer, `LineOf`, `LineStart`, `LineEnd`, `LineLength`, `GetLine`, `GetText`, `CopyTo`, `IndexOf` / `LastIndexOf` (ordinal), `Insert` / `Delete` / `Replace`, `Reset`, `Normalize`. Line breaks are `'\n'` only (CRLF and a lone CR are turned into it). A run of typing extends one piece, so a keystroke allocates only the typed buffer's amortised growth. Chosen by measurement against a gap buffer and one string; the figures are in #270 and `tools/text-buffer-bench` reproduces them.
- `TextBuffer.Changed` names every edit (`TextChange(Offset, RemovedLength, Inserted, Version)`, `Reset` included), so a host follows a document without diffing it. `TextBuffer.AddMark` gives a `TextMark` that keeps its place across edits, with a `MarkSide` for an insert exactly at it.
- `TextEditorState` holds its text in `TextEditorState.Buffer`. `Text` keeps its signature and is built from the buffer on the first read after an edit. Undo keeps edits (the range replaced and the text that was there), coalesced as before, so 200 steps in a 100 thousand line document hold about 45 KB instead of 200 copies.
- Behaviour changes for a host that assigns `Text`: line breaks are normalised to `'\n'` as typed and pasted text already was, and once there is history to undo past it the assignment is an undo step of its own holding only the part that changed. Before there is history it seeds the editor silently, as before.
- New on `TextEditorState`: `AddReadOnlyRange` / `RemoveReadOnlyRange` / `ReadOnlyRanges` / `IsReadOnly` and the `EditRefused` event (an edit that would change a read-only range is refused, and typing at either edge goes outside it); `FindNext` / `FindPrevious` / `ReplaceNext` / `ReplaceAll` (one undo step that leaves read-only text alone); `ReplaceRange`, an undoable edit a host makes on the user's behalf.
- `TextEditorLayout(TextBuffer, ...)`: a buffer past `EagerLineLimit` (512) lines or `EagerLengthLimit` (32K) units is wrapped a logical line at a time as it is asked about, and every line not yet wrapped counts as one row (`IsComplete`). A layout of a string or a small buffer wraps whole, exactly as before. New `LineAt`, `TextLength`, `GetText`, `WithBuffer`; `Lines` and `Text` still work and read the whole. A layout of a buffer refuses to read a version newer than the one it was made for; `TextEditorState.VisualLayout` always gives the current one. The paint wraps only the rows it draws, splicing an input method's preedit into what it reads instead of copying the text.
- `TextInputInteraction` tells an edit by the text's version instead of comparing strings, and copy and cut read the selection from the buffer, so no keystroke builds an editor's whole string. The layout engine measures an editor and counts its lines from the buffer: a box bounded by `MaxLines` wraps at most that many lines.
- Figures (`tools/text-buffer-bench`, win-x64, Release): typing in the middle of the editor in a box of 40 lines costs about 2 to 5.5 µs and 2,331 bytes a keystroke at 1 thousand, 100 thousand and 1 million lines alike; the same keystroke cost 1.5 ms and 8 MB at 100 thousand lines before.
- Tests: `TextBufferTests` (every edit shape, CRLF, offset to line both ways, a property test of 5 seeds x 1500 random edits against a plain string, marks, search across reads, the change event, typing allocation); `TextEditorDocumentTests` (typing allocation at 1 thousand and 100 thousand lines, 200 undo steps under 1 MB, undo and redo against random edits, a host's assignment, marks across it, read-only ranges, find and replace, the change event); `TextEditorLayoutLazyTests` (wraps only what is asked, equals the string layout once complete, refuses a stale buffer, the spliced preedit). Every existing `TextInputState`, `TextEditorState`, layout and render test passes unchanged.

Consumer follow-up: Console.Lib's `TextArea` draws a `TextEditorState` (its `TextAreaState` is superseded).

## 11.118

Additive. Closes #358 (and its deferral cards #359, #360).

- A bordered node whose rect cannot hold its border around one cell of content gives the border's room to its children on a character-cell grid (`IMeasureContext<T>.IsCellGrid`), per axis: the rows of a Top/Bottom ring when the node is fewer than three rows (one with a single side), the columns of a Left/Right one when it is too narrow. The case: `Builder.Button` at a 28-unit button height is one row in a pixel-authored terminal tree, the ring was a cell a side, and its label was arranged in zero rows, so only `╭──────╮` was drawn. An off `Builder.Chip` is the same. The other axis keeps its reservation, so a one-row button's label keeps the columns either side that the measure counted.
- New init-only `ArrangedNode<T>.BorderDropped` (constructor and `Deconstruct` unchanged): true on such a node, and a painter draws no border for it while keeping its fill and hover fill, the outcome Console.Lib 5.44 gives a bordered leaf. The pixel painter and `LayoutDamage` honour it; a scrolled node's viewport follows the same insets.
- The measure is unchanged: it counts the whole border, so an Auto node given the rows for its ring still gets one. The decision is the arrangement's, made on the rect it is given.
- A pixel context, and a cell context that does not say `IsCellGrid`, arrange exactly as before (every baseline is unchanged).
- Tests: `LayoutBorderGiveBackTests` (one-row Button and off Chip on a pixel-authored cell grid, cell-authored stacks of one and two rows, a Top rule alone, a too-narrow stack, a ring with room, an Auto stack's measure, a cell context without `IsCellGrid`, pixel unchanged).

Consumer follow-up: Console.Lib's `CellMeasureContext` answers `IsCellGrid` true (which also turns on 11.116's segmented cell form) and `CellLayout` skips a `BorderDropped` node's ring; its `AStandardButtonOnOneRowStillDrawsOnlyItsRingKnownLimit` flips.

## 11.117

Additive. Closes #306 and #271; #328 part 1 and 2.

- A prototype `targets` entry may be a name alone (no width, no height): it loads as a target with no size (`PrototypeTarget.HasSize` false) for the host to resolve (pilot's `DesignTargets.Resolve` gives `phone` its built-in size), and the player draws such a target at the document's own size (#306).
- `PrototypePlayer.Render` clips to its fitted rect, both the drawing and the hit areas, so a screen wider than its target paints nothing and answers no press outside the rect (#271).
- The prototype `image` kind (#328): `source` (a path relative to the document's folder, `.svg` or `.png`, an animated PNG included), `width`, `height`, `fit` (contain, cover, stretch), `tooltip` and `action`. `PrototypeAssets` reads, limits (2 MB, 2048 px a side) and keeps the pictures by full path, `Prototype.CheckImages` reports a bad source at its JSON path, and a picture that cannot be had draws a neutral placeholder. New: `Renderer<TSurface>.DrawImage`, `Layout.Content.Image`, `PictureSource` (`BitmapPicture`, `VectorPicture`, `AnimatedPicture`), `ImageFit`, and a direct `SharpAstro.Png` reference (3.42.*; a consumer pinning `SharpAstro.Png` below 3.42 gets NU1605 on restore). Consumer follow-up: `SdlVulkan.Renderer` and `WebGl.Renderer` override `Renderer.DrawImage`; Console.Lib cells paint no `Content.Image`.
- `PrototypePlayer` plays an APNG's frames with their own delays and loop count on the host's clock (`WindowUiSettings.MotionMilliseconds`), restarting at frame 0 whenever its screen is entered. It raises `IsMoving` only while a frame is still to come, so an idle window or a finished animation asks for no frames; nothing polls or sleeps. `Render` and `Check` run at clock 0 and draw frame 0.

## 11.116

Additive. Closes #299 and #301 together with Console.Lib's `IsCellGrid` change.

- `Layout.IconKind.InPlay` (a play triangle) and `Everything` (a stack of layers) are appended after `Night`, each an embedded 16-unit SVG with a cell glyph; `Canvas` is the one 11.115 added. New baseline: `iconset_filters_sheet.png`.
- `Node.CellForm` (set with `OrInCells`) and the default interface member `IMeasureContext<T>.IsCellGrid` (false): the engine swaps the cell form in whole, in measure and arrange, float and int, when the context says it is a cell grid. Every existing context arranges as before. On a cell grid a parent reads the cell form's own `Width`/`Height`, so a sizing set on the declared node (`.WStar()`, `.HFixed(...)`) applies to the pixel form only.
- `Builder.Segmented` carries a cell form on every overload: one row of bare segments, no inset, track border or radius, each segment its own fill (chosen `SeparatorStrong`, others `HeaderBg`, hover `Separator`; locked as the pixel form), every word drawn and every segment its own hit. Its narrow form is icon-only. The pixel form is unchanged.

## 11.115

Additive. Fifteen new `Layout.IconKind` members are appended after `Spinner` (no existing value moves), each an embedded 16-unit SVG drawn by the existing `IconSet` path, with a cell glyph in `IconGlyphs.For`:

- Desktop, Laptop, Tablet, Phone and Terminal (frame sizes, #300), Rotate and Pointer (#307).
- Copy, Help, Refresh, Link (pilot's Connect), OpenInWindow, Log, Canvas and Night (row actions, #151). `Close` already exists and is reused.

Refresh is kept apart from Rotate, OpenInWindow from OpenInPage, and Night (a moon with a star) from ThemeDark; `IconSetTests` pins each pair. New baselines: `iconset_devices_sheet.png` and `iconset_actions_sheet.png`.

Consumer follow-up: Console.Lib's cell glyph mapping and its `EveryIconKindHasAGlyph` must name every new kind; pilot adopts the marks.

## 11.114

**BusyButton sizes itself and can rest disabled (#352).** Additive; the 11.113 signature stays in the assembly as an overload that forwards.
- `Builder.BusyButton` with no `width` is as wide as the engine measures its widest state (rest label; spinner and busy label; spinner and stopping label; tick and done label, each with the Standard padding), never under 140 design units, and every state takes that one width. An explicit `width` still wins. The new overload takes `float? width = null` and `string? disabledReason = null`.
- `disabledReason` at Rest and Failed gives the flat, dimmed, press-less button with the reason as tooltip, as `Builder.Button`; it is ignored at Busy, Stopping and Done.
- The width sizer is built from empty text runs carrying the other states' words in `Content.Text.WidthSample`, so no host (pixel or cell) paints a hidden label; `BusyButtonTests` pins that every painted word is one the state draws.
- Tests: `BusyButtonTests` (equal measured width of every state at two font sizes, an explicit width wins, the disabled rest and failed).
- `InputKey.Menu` (#162): the Menu / Application key (VK_APPS, SDL Scancode.Application), appended after `Grave` so every existing value is unchanged. Shift+F10 is the other context-menu key. Hosts map it themselves (Console.Lib and SdlVulkan.Renderer are follow-ups).
- Table column grips can be seen (#215): init-only `TableStyle.DividerLine` and `DividerHover` (null derives a rule from `HeaderText`: 0xA0 alpha idle, above 3:1 on the dark and light header fills; a host passing `DividerLine` owns its contrast; 0xE0 alpha on hover). Every grip that can drag (`GripAfter` and a draggable pair) draws a rule one SURFACE pixel wide (its design width is the inverse of the arranged scale), centred in the gap over the header's height, brightening while the pointer is over the grip and while that divider's drag is live (`TableColumnWidths.DraggingDivider`, set on the press that starts a drag and cleared on release); the grip declares a transparent hover fill so entering and leaving it changes `LayoutDamage`'s signature and a repaint-gated host redraws; a gap with no grip draws nothing. The grip's hit, cursor, `OnArranged` and double-click fit are unchanged, and `GroupedTreeTable` gets it through the same header. A cell host gives the rule its ordinary Fixed-extent mapping (Console.Lib should look at the grip: a 1/scale Fixed rule can fill the whole gap). Tests: `TableGripRenderTests`. Consumer follow-up: pilot's `ListTable` passes its theme's colours.
- `Builder.Markdown` draws code fence lines and inline code spans in `TextFace.Mono` (#152); ordinary text and math stay in the UI face.
- `Node.Split.MinSecondExtent` (init-only, design units, mapped like `FirstExtent`; `WithMinSecondExtent(min)` sets it) (#237): the second pane keeps that minimum and the first pane gives way, in the arrange and in the divider drag's limit alike, never below zero. A split smaller than divider plus minimum gives the second pane what is left. No constructor change. Consumer follow-up: tianwen's `ImageRendererBase.FileListExtentThatLeavesTheInfoPanelItsWidth` can drop its hand clamp.
- A popover (an `Anchored` with an anchor, placed Top or Bottom) is capped to the room the anchor leaves on its placed side (the roomier side when it may flip), so a tall menu is cut there instead of drawn off the surface. Content that fits is laid out as before. Tests: `LayoutSplitResizeTests`, `LayoutPopoverTests`.
- Measure memo tidy-ups from the DIR170 review (#195): `LayoutScrollCullTests` pins the second frame of a keyed list whose scroll bar shows (top, middle, end); the per-thread per-call table is dropped, not just cleared, at the end of a pass that grew it past 4096 entries, so one huge pass does not keep that capacity for the thread's life; `PixelMeasureContext.MeasureKey`'s doc says it holds the renderer and fallback resolver strongly for the life of a cached node.

**Toast ink reaches AA on the tinted fill actually drawn, in every palette including a dark red night one (#304, #305), and the notifications bell can live on a tab (#309, #322, #280).** Additive, no binary break (init-only members, a new `PlainButton` overload).
- New `NotificationsColors.TintAmount` (default 0.15) and `ToastInk` (default null, a host's own ink, drawn as stated). `TintedFill` backs the tint off toward `Raised` in tenths where that lets the ink keep 4.5:1 unchanged.
- New `TextOn(fill)`, `BodyOn(fill)` and `CrossOn(fill)`: `Text` (or `Body`) when it reaches 4.5:1 (the cross 3:1) on the fill, else moved toward whichever of black or white contrasts more, in tenths, so a red ink stays as red as AA allows. `DimOn` falls back to `TextOn` when even `Text` misses. A night palette (`Text` 200,0,0) misses 4.5:1 even on black, so the ink moves; lowering the tint alone could not reach AA.
- The toast title, message, source, time, plain buttons and the Close cross, and the rows of the list (on `Card`), draw through these. New overload `NotificationsLayout.PlainButton(label, colors, style, hit, run, fill)` for a host's own plain buttons on a tinted card; the old one is unchanged.
- New init-only `Notification.HostDismiss` (default false, #309): the library draws no Dismiss in the toast or the page row when the host's own `Row` carries one; with no other button, no empty button row is added.
- A toast's button row that does not fit one line now takes a narrow form (`OrWhenNarrow`, #322): the wrap spans the body from its left edge, so every line starts there. A row that fits on one line stays right-aligned, unchanged.
- Tests: `NotificationsColorsTests` (night, dark, light and one-hue, every severity, against `TintedFill` as drawn); new night baselines `notifications_toast_look_night.png` and `_night_narrow.png`.
- Edge handle and bar modes (#280 items 1 to 3), opt in so a host on today's API gets today's tree: init-only `NotificationsStyle.EdgeHandle` (default false), `HandleWidth` 26, `HandleHeight` 80, `HandleIconSize`, and `Theme` (the header pin is an `IconToggle` drawn from it; null leaves the pin out). On, `Build` adds a floating overlay tab (no layout room) at the window's right edge, vertically centred, `CaretLeft` while collapsed and `CaretRight` on the open bar's left edge, with a tooltip and the toggle key (when `StripWidth` is 0). Its hit is `NotificationHit(NotificationPart.Handle)`, which a page-wide sweep reads as a floating overlay; `NotificationPart.Pin` is the header pin.
- New `NotificationsHandleTint` (Neutral, New, NeedsYou), `NotificationsLayout.HandleTint(feed, state)` and `NotificationsColors.HandleColors(tint)`: fill from `Surface`, `Accent` or `Warn`, moved toward `Text` until it reaches 3:1 on `Page`, the chevron 3:1 on that fill. New init-only `NotificationsColors.Accent` (default `Info`; `From(UiPalette)` takes `UiPalette.Accent`).
- New `NotificationsState.Mode` (`NotificationBarMode` Over or Docked), `TogglePin()`, `NewWhileCollapsed` (held, cleared on open) and `Observe(feed)` (call once per frame), and `NotificationFeed.PostedCount`. Over, the open bar is a declared modal: a press outside collapses it. Docked, the page is a Star and the bar is fixed at `BarWidth`.
- Tests: `NotificationsEdgeHandleTests` (float and cell arrange, routed presses, tints, contrast in night, dark, light and one-hue); new baselines `notifications_handle_neutral.png`, `_new.png`, `_needsyou.png` and `notifications_bar_docked.png`.
- A tab carries a tint and a count (#280 item 4): init-only `TabItem.Tint` (`TabTint` None, New, NeedsYou; default None) and `TabItem.Badge` (`int?`; 99 and over read "99+", zero draws nothing), so `default(TabItem)`, its constructor and `Deconstruct` are unchanged. `ITabStripSource` gains default members `Tint(index)` and `Badge(index)` (an outside implementer compiles and loads as before); `TabItemsSource` answers them, and a changed tint or count rebuilds a kept strip. `TabStripTree` draws the tint as a band on the tab's inner cross edge (the accent keeps the outer one) and the badge as a pill after the label in the tint colour (the accent when only a badge is set), widening the tab; a uniform rail cell draws the band and no pill, and a cell surface (no border) draws the pill. New `TabBarColors.NewTint` / `NeedsYouTint` (default the accent and amber; `FromPalette` takes `UiPalette.Accent` and `Warn`, the roles the handle uses, so night stays red), `TintMark(tint, plate)` (moved toward white or black in tenths until 3:1 on the plate, every palette) and `BadgeInk(fill)` (black or white, at least 4.5:1).
- New `NotificationsLayout.BellTab(feed, state)` gives the tint and count for a host's tab from the feed (the `HandleTint` rule and `BellCount`), so a rail or strip carries the one bell; `StripWidth` 0 already returns the page with no `Dock` (now pinned by a test). Tests: `TabItemTintTests`; baselines `tab_tint_badge_dark.png`, `_light.png` and `_night.png`. Fixes in review: the collapsed handle is laid under the toasts so a toast's edge and Close cross win the press; `HandleColors` ink no longer follows `ToastInk`; `Observe` learns a restored feed on its first call instead of calling it new; `ToastInk` covers title, message, plain buttons and cross, while the source and time lines keep `Dim`. Closes #304, #305, #309, #322, #280.

## 11.113

**A task's steps, each marked where it is: `Builder.StepList`, `Builder.StepMark` and `Builder.Spinner`.** Additive, no binary break.
- New `Builder.Spinner(theme, size = 14, stopping = false)`: the accent arc turning on a `SeparatorStrong` ring, `size` design units square, the arc in `DimText` when stopping. It is the mark `Builder.BusyButton` draws, which now builds its spinner through it, so the two cannot drift. Like the busy button's, it moves with the motion clock and raises `IsMoving` while painted.
- New `StepPhase` (None, Pending, Running, Stopping, Done, Failed, Skipped) and `Builder.StepMark(phase, theme, size)`: nothing with its room kept, the spinner's empty ring, the spinner, the dimmed spinner, a Success tick, an Error warning, a DimText dash. One mark for every list or tree that says where a task's steps are; the ring a step waits with is the ring its spinner turns on. The tick, the warning and the dash ink three quarters of the box, centred, so they weigh what the ring does.
- New `StepListItem(Label, Phase)` and `Builder.StepList(steps, theme, fontSize, numbered = true)`: the steps one to a row, each after its mark and its number, the step under way in BodyText and the rest in DimText. Every row keeps its mark's room, so the names stand still as a run starts, moves on and ends. A name cut to its row carries its whole numbered label as a tooltip. A later field of `StepListItem` is an init-only property.
- Nothing a consumer already draws changes: the busy button's tree and its pixel baseline are as before.
- Tests: `BusyButtonTests.A_spinner_alone_is_the_busy_buttons_mark_at_the_size_asked`; `StepListTests` (each phase's mark and ink and the glyphs' centred three quarters, the pending ring is the spinner's, the names stand still across phases, numbers and inks of the rows, exact row positions with no gap, the tooltip). Pixel baselines `step_marks_dark.png` and `step_marks_light.png`: every phase's mark at 16 and 24 units, with no text, so a font's hinting does not move them.

Left to consumer flights: tianwen pins 11.113 for its Enhance popover's step list. A step tree with its own marks (tianwen's workbench) can take `StepMark`; its "stale" and "derived" states have no phase yet.

## 11.112

**pilot #1071: an inset button-group face keeps its label's row.** No binary break.
- Fix: `Builder.ButtonGroup` with `InsetFraction < 1` split each segment 1/8, 3/4, 1/8 by star weight. On a grid of whole rows (a terminal) a one-row segment floors those to 0, 0 and 1, so the bottom spacer took the row and the face got none: pilot-tui's Flights view switch drew blank cells that still took clicks. The face's star band now carries a Min of the label's font size, so the engine's clamp gives it the row. Where the band is taller than the label already (a GUI pill, or a terminal segment of several rows) nothing moves. The opposite case does move: a GUI pill whose band is SHORTER than the font size (0.7 of an 18-unit row at 14) now grows to the label's height, so a pill can get taller. The floor is in design units and is the star's Min clamp, which goes through `ToSurfaceX`/`ToSurfaceY` (plain rounding), not `MapExtent`, so a tree authored in cells (one design unit a cell) must pass a `fontSize` in rows, and a `fontSize` that maps to 0 surface units under a pixel-authored cell context has no floor.
- Tests: `LayoutButtonGroupTests` (a one-row inset segment on a cell grid gives its label the row at 0.75 and 0.6; a four-row one keeps its inset; the 30-unit pixel pill is still 18 units; icon faces on a one-row grid; a short pill grows to its label).

Left to consumer flights: pilot pins 11.112 and checks its Flights view switch at `PixelAuthored` (one row high at 160x44 and 250x50).

## 11.111

**#349: a hovered focus row keeps its selection.** Additive, no binary break (init-only properties only).
- New `Node.FocusHoverBackground` (init-only) with fluent `BgFocusHover(color)`. The painter now resolves the fill in this order: pressed, then focus and hover together (`FocusHoverBackground`, else `FocusBackground`), then hover, then focus, then `Background`. `LayoutDamage` signs and damages it consistently.
- New `GroupedTreeTableStyle.FocusHoverFill` (init-only `RGBAColor32?`). When set it is declared on every row as `BgFocusHover`; when null no focus-hover fill is declared, and a hovered cursor row paints `FocusFill` through the painter's fallback.
- Behaviour change for consumers: a row that declares both a hover fill and a focus fill used to show the hover fill when the pointer was over the cursor's row, so the selection vanished under the pointer. It now shows the focus fill (or `FocusHoverBackground` when declared) whenever both apply.
- Tests: `FocusHoverBackgroundTests`, and a hovered cursor row in `LayoutGroupedTreeTableTests`.

Left to consumer flights: Console.Lib's `CellLayout` must resolve the same order; SdlVulkan.Renderer needs a pin bump and a capture only; tianwen's lists should be checked.

## 11.110

**#347: a modal whose Top took its narrow form is still modal.** Additive.
- Fix: a `Builder.Modal` whose Top took its `NarrowForm` is still modal. The painter claimed the modal only where the arranged node was Top by reference, but the engine arranges `Top.NarrowForm` in its place, so `Builder.ConfirmChoices` in its narrow form (11.109) consumed and dismissed nothing on a press outside the strip or on Escape. New `Node.IsArrangedFormOf(declared)`: true for the declared node or its `NarrowForm`, by reference, one level, the way any surface matches an arranged node against a declared one. The painter uses it; the full forms and every baseline are unchanged.
- Tests: `ConfirmStripNarrowTests` (narrow `ConfirmChoices` below a clickable row: outside presses and Escape close it, its own chrome keeps it asking) and `ModalRoutingTests` (a generic modal with a narrow Top).

Left to consumer flights: Console.Lib's `CellInputSurface.cs` (about line 183) has the same `ReferenceEquals(node, modalOverlay.Top)` match and should call `Node.IsArrangedFormOf` once it pins 11.110. tianwen (TIA2608) pins 11.110, and its `EquipmentSwitchTests` "elsewhere" case should then pass.

## 11.109

**#345: a confirm strip no longer draws its question over its own buttons in a narrow room.** Additive.
- **The layout painter draws nothing for a text run the engine gave no room.** A content-capped Star text leaf (`WStarUpToContent`, which counts in its parent's natural width, so a zero is a squeeze) arranged 0 or less wide draws nothing under End, Start, Middle and Shrink. A plain `WStar` leaf at zero (`Builder.Checkbox`'s label in an Auto-width parent, which the engine arranges 0 wide though nothing squeezed it) is still drawn whole, as before. And, for any positive width, under End, Start and Middle a cut that leaves only the bare ellipsis draws nothing when that ellipsis is wider than the rect. Before, a width of 0 meant unconstrained and the whole run was drawn, and a few pixels gave an ellipsis wider than the rect; both spilled onto the neighbouring button. `TextTrim.None` still overhangs, a single character at a positive width is drawn whole, and `AZeroWidthRect_LeavesTheRunAlone` is reversed to `AZeroWidthRect_DrawsNoRun`, because a zero-width rect is a node with no room, not a request for the whole run. The public `TextFit.ForWidth`, `TrimToWidth`, `FitFontSize` and `FontFallbackResolver.FitEllipsis` keep their documented behaviour (zero is unconstrained) for direct callers such as `TabBar`.
- **`Builder.ConfirmStrip` and `Builder.ConfirmChoices` take a narrow form** (`Node.NarrowForm`) whenever the room is narrower than the WHOLE question plus the buttons, and are exactly as before where the question fits whole. The question is never cut: it wraps over at most three lines (an ellipsis and the whole question as tooltip past that), above a right-aligned row of the buttons that wraps onto further rows, Cancel last. The same hits (`ListItemHit` indices), horizontal declared list, modal, double-click guard and focus ring apply in both forms. The narrow form is taller (Auto height), so a host gives the strip a row that can grow. No signature changed. The word-wrapping helper is now one internal `WrappedWords` shared with the notification rows, whose trees are unchanged.
- **Tests and baseline.** `ConfirmStripNarrowTests`: geometry with a float and a cell context, input through `InputRouter`, and `Wireframe.Check` at the two tianwen scenarios; new baseline `confirm_narrow_dark.png`. No existing baseline moved (`prototype_sample_form_360x640.png` included). `ConfirmStripTests`' choices rigs are 900 wide now, because the camera question no longer fits the old 400 and would take the narrow form.
- **Left to consumer flights:** tianwen drops `WireframeSweepTests.NarrowestHeld` for "equipment, an unsafe off asks" and "equipment, remove asks" once it pins 11.109. Console.Lib's cell painter keeps its own cut.

## 11.108

**#338: a scrolled list of ~300 rows cost ~95 ms to arrange and draw; a host can now keep its rows.** Additive.
- **Paint already drew only what touches the viewport.** `PaintLayout` skips, registers and captures only nodes that intersect the scroll clip; `ScrolledListPaintCullTests` pins it, so a frame's draw cost is the visible rows' cost whatever the list's length (a full screen of Markdown painted in 5 to 11 ms flat at 30, 300 and 3000 rows).
- **A repeat arrange measures only changed rows.** A scrolled stack keeps each child's resolved main extent on its `ListScrollController`, keyed by node reference, the available size and the context's `MeasureKey`, so unchanged rows take no measure-memo lookup and no per-pass arrays are allocated; a parent that measures the stack is served from the same kept extents. Before: arrange grew 1.9, 3.3, 17 and 50 ms at 30, 300, 3000 rows with 330 KB a frame at 300 rows and 525 KB at 3000. After: the lookups and allocation follow the arranged window (`ScrolledStackKeptExtentsTests`).
- **`KeptRows<TId, TKey>`** keeps each row's `Layout.Node` while its key stands (`Row`, `EndFrame`, `Forget`, `Builds`), so a host that rebuilds its tree every frame still hits the memo and the kept extents. Rebuilt rows measured 385 to 423 ms and 42,800 `MeasureText` calls a frame at 300 Markdown rows, against 3 to 4 ms kept. The key is everything the build reads, including the theme generation.

## 11.107

**Text-stack footprint counters and host-settable caps, for a tiny always-resident app.** Additive; every default is unchanged, so an app that sets nothing behaves as before.
- **Counters** (allocation-free reads): `RgbaImageRenderer.GlyphCache` (`GlyphCacheFootprint`: entries, bitmap bytes), `ManagedFontRasterizer.Footprint` (`RasterizerFootprint`: fonts, Type1 fonts, glyph rasters, identity memo entries) and `SdfFontAtlas.Footprint` (`AtlasFootprint`: pages, page edge, staging bytes, glyphs). `TextFootprintTests` pins them against a buddy-sized text set.
- **Caps**: `RgbaImageRenderer.GlyphCacheMaxEntries` (default 65536) and `GlyphCacheMaxBytes` (default 256 MiB) bound the glyph cache; `ManagedFontRasterizer.IdentityMemoMaxEntries` (default 1048576) bounds the identity memo. Past a cap the oldest generation is dropped and a dropped glyph is rasterized again to the same pixels (tests compare a capped run with an uncapped one byte for byte). Misses are still never memoized. Setting a limit empties its cache. No record constructor changed.
- **Tiny-app recipe** (doc comment of `SdfFontAtlas.DefaultInitialAtlasDim`): `initialPageDim: 512`, `maxPages: 4`. The first page stages 1 MiB against 4 MiB at the 1024 default (3 MiB saved), and four pages top out at 4 MiB against 64 MiB for 16 default pages. Passing them is the host's to do. Measured for the buddy set (56 distinct glyphs): one 512 page holds it, 256 takes three pages (768 KiB).
- **Known gap: loaded fonts are counted, not weighed.** `RasterizerFootprint.Fonts` has no byte figure, so a file-loaded face (DejaVuSans is about 750 KB) is not in the numbers, and is likely the second-largest holder for a tiny app after atlas staging.
- **`GlyphCacheMaxBytes` has a minimum** of 192 bytes (twice the per-entry overhead); below it the setter throws `ArgumentOutOfRangeException`.
- **`RegisterPdfEncoding` now clears the whole identity memo**, not only that font's keys (the bounded cache has no per-key remove). Results are the same; a PDF host that registers encodings lazily, font by font, re-resolves the other fonts' glyphs after each registration.

## 11.106

**`Builder.ButtonGroup` can size every segment to the widest option.** Additive.
- **`ButtonGroupStyle.EqualToWidest`, `ButtonGroupStyle.SegmentPadding` and `ButtonGroupOption<T>.WidthSample`**, all init-only, so no constructor changes shape. With `EqualToWidest` every segment is as wide as the widest option's measured content (its `WidthSample`, else its label, else its icon) plus `SegmentPadding` either side, so the group has an intrinsic width that the engine measures and arranges alike on a float and a cell surface. A disabled option counts toward the widest. `WidthSample` is for a segment whose word changes, so the group never moves; the label is still what is drawn.
- `SegmentPadding` also applies outside `EqualToWidest`: a default (Star) group with a padding keeps its Star segments and the label gets that much less room each side.
- **A set `SegmentWidth` wins** over `EqualToWidest`. An equal-to-widest group is a one-row `Grid` at Auto width; every other group builds the same tree as before.
- **Baseline**: `button_group_equal_to_widest.png` (the words Off / Errors and safety / All warnings, full height with the first chosen, and inset 0.7 with radius 4 and the middle chosen), pinned by `ButtonGroupRenderTests`.
- **Left to consumer flights**: tianwen's `SkyMapTab.BuildModeSwitch`, the transport bar's view switch (its changing stage words through `WidthSample`) and `NotificationsTab.AlertChoiceFit` drop their `Engine.Measure` and the `SegmentWidth` they thread through. The alert choice keeps its own shrink-when-narrow rule, which `EqualToWidest` does not do.

## 11.105

**DSN-1 v4, Apple-style switches: a switch, a confirm in place, a busy button, a restyled segmented control, and the two screens that compose them.** Additive, with two deliberate restyles of public controls (`Builder.Segmented`, and the 11.104 `Builder.Switch` in the v4 colours).
- **`Builder.Switch` takes DSN-1 v4, as one switch** (`SwitchSize` Regular 40x22 and Small 30x16): 11.104 shipped `Builder.Switch` while this flight was out, so v4 is folded into it rather than shipped beside it. The 11.104 overload keeps its signature, geometry and label-in-the-hit; a new overload taking a required `SwitchSize` draws the sized switch with a state label (not a hit), locked (dimmed, value kept, reason as tooltip), changing (knob in the middle, no press), refused (an `Error` edge and the reason) and asking (a `Warn` ring). `SwitchStyle` keeps its 11.104 members and gains init-only optional ones (`OffHoverKnob`, `OffKnobEdge`, `LockedOnFill`, `LockedOnKnob`, `LockedOffFill`, `LockedOffEdge`, `LockedOffKnob`, `RefusedEdge`, `AskingRing`, each with an `*OrDerived` accessor). **The 11.104 switch is restyled on purpose**: `ControlStyles.For` now gives it the v4 colours from palette roles (on the `Accent` track, off a `HeaderBg` track with a `SeparatorStrong` edge and a `DimText` knob in a dark palette, the off knob lightening under the pointer, a light palette outlining it), so its baselines `switch_states_dark.png` and `switch_states_light.png` change; `SwitchStyle.From` (no palette) is unchanged. The v4 look replaces the 11.104 rule that a knob reads at 3:1 on its track (white on tianwen's orange is about 2.9:1, as the design draws it): on and off are told apart by the knob's side and the track's fill, and `SwitchTests` now pins the v4 roles instead (`A_palette_theme_draws_the_DSN1_v4_roles_and_on_and_off_differ_by_more_than_the_knob`). The showcase baselines (`prototype_showcase_*_560x480.png`, twelve) change with it. Both overloads slide the knob on a press and back when refused; a knob lands on its new side when a later paint finds `MotionMilliseconds` unmoved, so a host that has not wired the clock never shows the wrong value.
- **`Node.HitHoverBackground`** (`BgHoverWithHit`, init-only): a fill a part of a control takes while the pointer is over the nearest enclosing hit, so the switch's knob and the busy button's Stop square light with their whole control.
- **Motion clock and `IconKind.Spinner`**: `WindowUiSettings.MotionMilliseconds`, `ReducedMotion` and `IsMoving`, set once per frame by the host beside `CaretPhase` (`MotionClock.MillisecondsAt(TimeProvider)`). The spinner is an arc that turns (slower under reduced motion) and the knob's slide reads the same clock. `LayoutDamage.PaintSignature` carries no motion: a host that gates repaint on empty damage must still repaint while `IsMoving` is true, or the spinner never turns and the knob never slides.
- **`Builder.ConfirmStrip`, `Builder.ConfirmChoices`, `ButtonKind.Destructive`**: a button that on its first press turns, in its own place, into a question with the confirming button after it and Cancel last; the caller-held `ConfirmState` owns the asking state, Escape, the press elsewhere, keyboard focus on the confirming button and the double-click rule. `ConfirmStrip` takes an optional `width`: given one, the question takes the room left over, so the gap opens between it and the confirming button as the confirm screen draws it. The confirming button keeps its focus ring while asking, on purpose: it holds the keyboard (Enter confirms) and a ring is how every themed control shows that; the design's still render has no keyboard to show. `ConfirmChoices` is the form placed under a row (Warm, then off; Off now; Cancel). A destroying action rests with its label in `Error`. An asking strip closes the modal claim where Top's subtree ends (`ModalClaim.RegionEnd` / `NodeEnd`, init-only), so rows painted after it take no press and a press on them only closes the question.
- **`Builder.BusyButton`** (`BusyState`, `BusyPhase`): rest; busy with a Stop segment joined to its left edge; hover on Stop (the square itself turns `Error`); counted in steps; past its estimate; stopping; cannot be stopped; done (with the caller's `doneLabel`, "Solved" in the fixture); failed. The Stop segment's hit is the optional `stopHit`, else the caller's `hit` action with "/stop" after it, so two buttons with one label never share a Stop; the prototype builder keys each by its `key` or its path.
- **`Builder.Segmented` is restyled on purpose**: one rounded `HeaderBg` track, the chosen option a raised `SeparatorStrong` pill in `BodyText`, the others `DimText`, a faint pill on hover, locked dimming the whole control, and keyboard focus ringing the track. The accent is left for "on" and the primary action. The signature stays for binary compatibility; overloads add `lockedReason` and `fillTrack` (the segments share the track equally, as tianwen's rows draw it). The track's focus ring also shows after a mouse press until a press elsewhere (the list's "last pressed" rule), so every click on a restyled consumer group rings it. `ButtonGroup` is untouched.
- **`InputRouter.AfterPaint`** walks the painted nodes for declared lists only when a widget painted since the last call or the widget list changed; an idle call reuses the last walk (a press refreshes it as before). After a paint it is one pass over the painted nodes, the only way to learn which lists the new frame holds.
- **`Builder.SettingRow` given no `onClick` and a `SettingTrailing.Of` node** registers no hit and takes no hover, pressed or focus fill, so only the trailing control is the hit ("only the switch flips the preference"). A row with an `onClick` behaves as before. A consumer's row with no `onClick` no longer lights under the pointer.
- **Prototype kinds**: `segmented` and `busyButton` are new, and the 11.104 `switch` kind takes `switchSize` (rather than `size`, which is the dock extent), `stateLabel`, `locked` and `changing`; any of them draws the sized switch, and without them it is the 11.104 switch with `label` in its hit. Documented in `prototype-format.md`. The loader's message for a `bind` on a kind that has none names `segmented` too.
- **Fixtures**: the settings and equipment screens are composed as one card per group with hairlines between rows, and the confirm fixture's Rest and Hover cards draw an 84-unit button as the prototype tree declares, where the still render fills the card at 126 (a deliberate difference); the segments, switch, confirm and busy fixtures use tianwen's Dark palette (an accent-orange focus ring).
- **Baselines added**: `switch_v4_states_dark.png`, `switch_v4_sizes_themes.png`, `confirm_states_dark.png`, `confirm_camera_choices.png`, `busy_states_dark.png`, `segmented_states.png`, `segmented_tianwen_rows.png` (selecting Linear, Off and Dark as the render does), `screen_settings_dark.png`, `screen_settings_locked_dark.png`, `screen_equipment_dark.png`. **Changed**: `segmented_wide.png`, `segmented_narrow.png` (the Segmented restyle), `switch_states_dark.png`, `switch_states_light.png` (the 11.104 switch in v4 colours).
- **Left to consumer flights**: tianwen's adoption (`ConfigFieldKind.BoolToggle` and the polar rows, the equipment connect, its steppers and Start session, Remove, Sun Goto, Abort and the cooled camera's Off through `ConfirmStrip`, plate solve, autofocus and catalogue update through `BusyButton`, the stretch, recenter and theme groups through `Segmented`); Console.Lib's glyph for `IconKind.Spinner` (`EveryIconKindHasAGlyph`); and each host setting `WindowUiSettings.MotionMilliseconds` and asking for a frame while `IsMoving`.

## 11.104

**The prototype vocabulary for the workbench design (#330), and the controls under it.** Additive.
- **`Builder.Switch`**: the themed on/off switch (#156), a track and knob with the accent track when on, drawn from
  `UiTheme.Controls` alone.
- **Text weight and face**: `Content.Text` takes a `Weight` (bold) and a `Face` (monospace, the DIR.Lib half of #152).
- **Hover-reveal**: a node can show only while its row is hovered or selected (a tree row's run button).
- **Prototype kinds and properties**: `button` by `style` (accent, standard, subtle, link), `switch`, `tree` and
  `treeRow` (depth, mark, note, hover-revealed trailing action, selection), `tabs` (selected tab underlined in the
  accent), `table` and `tableRow` (a header, columns that line up, row hover); `hoverBackground`, `revealOnHover`,
  `selectedWhen`, `doubleAction` (double-click and Enter), and text `weight`, `face` and `style` (body, heading, label).
- **Faces reach the prototype**: `PrototypeFaces` (body, bold, mono, bold mono) with new `Prototype.Check`, `Prototype.Render`
  overloads and a `PrototypePlayer<TSurface>` constructor taking a `PrototypeFaces` (no optional parameter was added to an existing method). With no font path the platform
  faces are used; see `prototype-format.md`. Before this a bold run and a mono run drew in the body face in every prototype
  render.
- **Enter reaches tree and table rows**: both are declared lists (a `ListCursor` per container, `ListItemHit` rows, a focus
  ring), so Up, Down and Enter work; Enter runs a row's `doubleAction`, else its action. A node with a `doubleAction` and
  no `action` now registers a hit, so its double-click works. Tree row hit ids carry the tree's path, so two trees that
  share a key no longer share an id, and a tab no longer repeats its label as a tooltip.
- **Behaviour changes for existing callers**: `Builder.Button(opens: true)` draws a `›` text leaf instead of the
  `IconKind.CaretRight` icon (cell hosts now draw `›` where they drew `▶`), and a prototype `hstack` centres its
  children vertically. `Prototype.Check`, `Prototype.Render` and a `PrototypePlayer<TSurface>` with no font path now draw the body
  in `PrototypeFaces.Platform()` (Arial, else the system face) where they drew in the platform monospace face, so text
  widths in an existing check run move. A tree row's name is one line that ends in an ellipsis when the row is too narrow,
  with the whole name as the row's tooltip, where a long name was clipped at the row's edge.
- `PrototypeShowcaseTests` loads one workbench-like prototype using all of it, checks it at every target and pins
  baselines of rest, hover, row hover, pressed and selected on a dark and a light palette.

## 11.103

**Less render-thread garbage from a painted layout.** Traced in the PDF viewer while panning (26 s, render thread):
- **A trimmed run builds no strings while it searches, and an unchanged one none at all.** `TextFit.TrimToWidth`
  builds each candidate in a buffer kept per thread and measures it as a span (it was a string per candidate and a
  closure per call: 2 MB from the viewer's tab titles), and remembers its last sixteen answers per thread, keyed by
  the text's reference, the face, the resolver, the size, the width and the trim, so a tab title cut the same way
  every frame is neither searched nor allocated again. `FontFallbackResolver.FitEllipsis` and
  `TextFit.TrimMiddleToWidth` are now that one implementation (`TextTrim.End` with the resolver's primary face, and
  `TextTrim.Middle`), so the three cannot cut differently. Same answers as before.
- **`PaintLayout` keeps its four depth stacks between paints** (links, hit scopes, backgrounds, scrolls), taken off
  the widget while in use so a nested paint gets its own: 0.8 MB.
- **`IPixelWidget.CollectRegisteredTextInputs(List<TextInputState>)`** appends a widget's painted fields to the
  caller's list, and `InputRouter.AfterPaint` uses it: a list per widget per frame was 0.8 MB. `GetRegisteredTextInputs`
  stays (it is that, into a new list); the interface member has a default body, so an implementer outside DIR.Lib
  builds unchanged. A composite now overrides the collect form instead.

Two cref warnings fixed (`FontFallbackResolver`'s `Measure`, `KeptLayout`'s `TabBar`).

## 11.102

- `KeptLayout<TKey>`: a widget's arranged tree, kept from one frame to the next while what it was built from stands (the widget's own key, and the bounds, scale, font and theme generation, asked for by name so none is left out). A kept tree is still painted every frame, so its regions and hover stay live; only the build, measure and arrange are skipped. Moved here from TianWen, where it took a pan's paints under 150 KB a frame; the Drawboard PDF viewer's hint bar and tool palette were rebuilt every frame of a pan for about 4.5 MB a second. `TabBar` keeps its strip the same way. `Builds` counts the builds, the observable for "a frame that changes nothing builds nothing". The theme generation is the caller's: a number its theme bumps whenever any colour changes (TianWen's was `GuiTheme.PaletteGeneration`). Additive.

## 11.101

- Takes `SharpAstro.Svg` 3.42 (was 3.41), the Codecs release the rest of the family ships at (it adds `JpegDecoder.DecodeGrayTo`). Svg itself did not change, so nothing here does; the bump keeps a consumer that pins the codecs at 3.42 from resolving Svg and Vector a minor apart.

## 11.100

Allocation and rebuild work for a GUI's render thread, traced in TianWen's atlas (2026-11-25). Additive: two default
interface members, a property and an overload.

- `ITabStripSource.Snapshot()` and `ITabStripSource.Holds(object)` (default interface members: null and false). A
  source that can say what it holds lets `TabBar` compare one frame's source with the last. `TabItemsSource<T>` (its
  items by record equality) and `TabTitlesSource` implement them; a source that does not is built every frame, as before.
- `TabBar` keeps the strip's arranged tree while its bounds, active tab, pointer, side, sizing, metrics, colours, close
  option, font and source are what they were, where it built the tree on every frame. `TabBar.StripBuilds` counts the
  builds, the one way to tell a kept frame from a rebuilt one.
- `FontFallbackResolver.Measure` over a `ReadOnlySpan<char>`, which allocates nothing: a text the primary face covers is
  measured as one run, any other is split into a per-thread list. The string overload calls it, and
  `TextFit`'s fallback path measures its span without making a string.
- `SdfFontAtlas` no longer allocates a closure on every glyph it is asked for (the background font load had captured
  its parameters in the method every glyph goes through).

## 11.99

- Takes `SharpAstro.Svg` 3.41 (was 3.40), the Codecs release the rest of the family ships at. Svg itself did not change, so nothing here does; the bump keeps a consumer that pins the codecs at 3.41 from resolving Svg and Vector a minor apart.

## 11.98

- `Node.FocusRing` (`FocusRingStyle`, set with `WithFocusRing`): a declared stroke drawn outside a node's rounded edge while the list cursor is on its hit. It takes no layout space, it is in the damage signature, and `DamageRect` grows by the ring's width. Cells draw no ring yet; Console.Lib's cell painter is its own flight (SharpAstro/Console.Lib#107).
- `FocusRingStyle.Offset` (init-only, design units, default 0, also the third argument of `WithFocusRing`): a gap between the edge and the ring, so what is behind the node shows through. Without it the ring of an accent-filled control (an Accent button, an on chip or tile) is the fill's own colour and cannot be seen. The ring's radius and `DamageRect` follow the offset. Like the shadow's extent, the damage growth is in design units; at a larger scale the pixel ring is wider than the growth.
- `FocusRingStyle.Sides` (init-only, default all): the sides of the ring that are drawn. A part against a neighbour (a split button's two halves) leaves out the side that faces it. The ring keeps its rounded corners: it is drawn whole and clipped on each omitted side to the node's own edge, so the open end is flat at the neighbour.
- `UiMetrics.FocusRingGap` (init-only, default 2, survives `default(UiMetrics)`): the offset the themed controls declare.
- `UiMetrics.FocusRingWidth` (init-only, default 2, survives `default(UiMetrics)`).
- `Button`, `Chip`, `SplitButton` and `ToggleTile` show focus as a 2-unit ring in `UiPalette.Focus` instead of painting the hover fill under the list cursor. List rows (`GroupedTreeTable`, menus) keep `BgFocus`. Settles DIR312:R1.13.

## 11.97

Theme-driven Slider, Dropdown and Setting row (#314, step 3), additive. Every new member is an overload, a type or an
init-only property, so no existing signature or constructor changes and the old look stays as it was.

- `SliderStyle` and `DropdownStyle` and `SettingRowStyle`, with `ControlStyles.Slider`, `ControlStyles.Dropdown` and
  `ControlStyles.SettingRow` (init-only, not required) and their `SliderOrDerived`, `DropdownOrDerived` and
  `SettingRowOrDerived` fallbacks, which derive from Accent and Standard when a style is unset. `ControlStyles.For` sets all three.
- `Builder.Slider(state, theme, ...)`: the themed overload. The track fills with the accent up to the thumb over a control-fill
  track and the thumb is round with an accent centre and a ring. It rides on the init-only `Content.Slider.RoundThumb`,
  `ThumbRing` and `FillColor` properties; explicit colour arguments still win.
- `Builder.Dropdown(anchor, state, theme, ...)`: the themed menu overload, a raised surface with a shadow and hover rows.
- `Builder.DropdownBox(label, state, theme, ...)`: the closed box (control fill, edge ring, control radius, a trailing
  `CaretDown` that turns to `CaretUp` while the menu is open).
- `Builder.SettingRow(title, subtitle, trailing, theme, onClick, disabledReason, hit)` and `SettingTrailing`
  (`Chevron`, `Expand(open)`, `External`, `Of(node)`): a whole card row on the panel with the control radius, a hover fill and
  the whole row as one hit; a trailing node keeps its own hit and press. Title and subtitle end in an ellipsis with the whole
  text as tooltip.

The old `Builder.Slider` and `Builder.Dropdown` overloads look exactly as before. Console.Lib's cell painter and the other
consumers are not built here.

## 11.96

Theme-driven choice controls (#313, step 2), additive. New public members:

- `ChipStyle` and `ControlStyles.Chip` (plus `ControlStyles.ChipOrDerived`): the filter chip look, a round pill that is
  filled with the accent and ringless when on, the neutral fill with the control edge ring when off.
- `Builder.Chip(label, on, onClick, theme, icon, disabledReason, tooltip, hit)` and its row helper
  `Builder.ChipRow(cursor, listId, theme, chips)`, a horizontal list that Left/Right step.
- `Builder.SplitButton(label, on, onPrimary, onDetails, theme, icon, tooltip, detailsTooltip, disabledReason, hit,
  detailsHit)`: two separate hits with a thin divider, the left part toggling or acting and the right a `CaretRight`
  that opens details, each with its own hover, pressed fill and tooltip. It is styled from the Accent and Standard
  styles, so it adds no style type of its own.
- `ToggleTileStyle` and `ControlStyles.Tile` (plus `ControlStyles.TileOrDerived`): the tile's fills, ring, radius, side
  (`SideScale` times `UiMetrics.ButtonHeight`), label gap and label ink.
- `Builder.ToggleTile(icon, label, on, onToggle, theme, opens, disabledReason, tooltip, hit)`: an icon tile (Accent when
  on, Standard when off) with its label under it, ending in an ellipsis at the tile's width (`TextTrim.End`), with the whole label as the
  caption's tooltip (a caller's `tooltip` describes the tile), so a long label never squeezes the icon; the tile and its label are one hit.

The new `ControlStyles` members (`Chip`, `Tile`) are init-only and not required, so an existing
`new ControlStyles { Accent, Standard, Subtle, Hyperlink }` still compiles and gets derived styles. The split button shows its rest fill under both parts (no notch beside the divider) and its caret part defaults to the
tooltip `label + " options"`; the tile's label gap is `PaddingX / 2` set or derived. The tree shape is unchanged. Console.Lib's cell
painter and the other consumers are not built here.

## 11.95

Notifications keep long text on the page, and a host can build the list frame alone (#275), additive. A word wider
than its line never runs past the row: `NotificationsLayout.Wrapped` splits a word of 16 characters or more after `\`, `/`, `|`, `,`, `;`, `=`, `&`, `-`, `_` or `.` (never at a `.` or `,` inside a number such as `11.95`; shorter words such as `2.1` stay whole), and a
capped wrap with `Ellipsis` ends any text leaf still wider than its line in an ellipsis (the whole text stays the
hover), and that cut leaf ends its line, so no narrow leaf sits after the ellipsis. That engine rule reaches every capped `Ellipsis` wrap, not only notifications: an over-wide piece is now cut
with an ellipsis instead of clipped (pilot's `WrappedProse` comment that the engine ends a capped wrap in an ellipsis
only when it drops a child is stale; a follow-up for pilot). New public `NotificationsLayout.BuildList(feed, state, colors, style)` returns the bar's header with Clear and
its scrolled list as wide and tall as it is given, and is not a surface (a page of its own covers nothing); the open
bar is built from the same frame and arranges as before. `Build` leaves the strip out when
`NotificationsStyle.StripWidth` is 0 or less (no bell, no count, no shortcut node); the `ToggleKey` shortcut lives on
the strip, so a strip-less host binds its own. The cell snapshots of notification text change where a long word now
splits.

## 11.94

A staying toast's buttons wrap instead of running past the card (#318), additive. `Notification.Buttons` now sit in an
Auto-width `WrapH` behind the star spacer: while they fit they stay right-aligned on one row as before (pixel baselines
unchanged), and past the card they wrap onto further rows. The arranged tree of every staying toast gains that Wrap
node, so a consumer's cell snapshot differs by the Wrap node and the spacer taking the old gap. A single button wider
than the whole card still gets its own row and overflows, as `ArrangeWrap` documents.

## 11.93

Theme-driven buttons and links (#312, step 1), additive. New public members:

- `UiPalette.ControlFill`, `ControlFillHover`, `ControlFillPressed`, `ControlEdge`: the neutral control roles, derived
  from the existing palette so every palette and theme looks as it did.
- `UiMetrics.ControlRadius` (init-only, default 4), `UiMetrics.ControlEdgeWidth` (default 1) and `UiMetrics.LinkArrowGap`
  (default 2); `ButtonStyle.EdgeWidth` and `HyperlinkStyle.ArrowGap` take them.
- `ControlStyles`, `ButtonStyle` and `HyperlinkStyle` records, and `UiTheme.Controls` (derived per instance by
  `ControlStyles.For`; restyle one kind with a `with`).
- `Layout.Node.PressedBackground`, set with `BgPressed`: painted while the primary button is held on the node.
- `Layout.Content.Text.UnderlineOnHover`, set with `Node.UnderlineOnHover()`: shown while the pointer is in the nearest
  node with a hit that holds the text, so hovering an external link's arrow underlines its text (painter and
  `LayoutDamage` alike).
- `LayoutDamage.Signature(node, pointer, pressOrigin)` and `LayoutDamage.Compute(..., previousPress, currentPress, ...)`:
  the press-aware overloads, so a host's damage repaint sees a pressed fill come and go.
- `Layout.ButtonKind` (Accent, Standard, Subtle) and `Builder.Button(label, kind, onClick, theme, icon, opens,
  disabledReason, tooltip, hit)`: height `ButtonHeight`, everything else from `UiTheme.Controls`; `opens` adds a
  `CaretRight` (a right-pointing caret, the family having no chevron); a disabled button is flat, takes no press and shows its reason.
- `Builder.Hyperlink(label, onClick, theme, external, hit)`: link colour (the accent, stepped towards `BodyText` until it
  reads at 4.5:1 on both `PanelBg` and `ContentBg`), underline on hover, hand cursor, a trailing north-east
  arrow when `external`; its hit is a `ButtonHit` named by the label unless `hit` says otherwise.

Console.Lib's cell painter and the other consumers are not built here; the new Node members are inert for a painter that
ignores them.

## 11.92

Fix, additive, no API change. A widget listed in `InputRouter.Widgets` that did not paint a cycle now stops counting
in `InputRouter.AfterPaint` (decided per settings object, so a wrapper that forwards `Ui` counts as the inner
widget): its settings are no longer asked whether the pointer claim settled, and the surfaces it
painted last are no longer laid over the widgets painted before it. A host that kept a toast in a widget with its own
settings saw endless redraws, and a row dark beneath the toast's old rect, once that widget stopped painting. Consumers
need no change.

## 11.91

A staying `Notification` carries the host's own buttons in its button row (#302). The new init-only
`Notification.Buttons` (`Func<IReadOnlyList<Layout.Node>>?`) is evaluated every build like `Row`, so a host can
show a working or done state, and its buttons are drawn after the action and before Dismiss. Built with
`NotificationsLayout.PrimaryButton` and `PlainButton`, they share one height, padding, radius and middle with
Dismiss, where a host's own row above it did not. Dismiss is filled only when it stands alone; beside an action
or any host button it is plain. Additive: an init-only property, no constructor change.

## 11.90

**Fix: the arrows could not get past a run of disabled rows taller than a scrolled list's viewport.** (additive)

- A scrolled stack lays out only the rows within a viewport's extent of its viewport (`Engine.ArrangeStack`; pilot's
  chat is 300 rows and more), and the arrows step onto the nearest laid-out row that is enabled. A run of disabled rows
  taller than that margin holds no such row, and the rows after it are not in the frame at all, so Down (or Up) was
  refused as if the list had ended: with five disabled 20 unit rows in a 50 unit viewport the key did nothing.
- **`IPixelWidget.RevealListEdge(cursor, delta)`** (a default interface method that answers false, so an implementer
  compiles and runs unchanged). When no row can take the cursor, `PixelWidgetBase.MoveListCursor` and `InputRouter`'s
  declared-list step ask the surface to bring the farthest row it holds in that direction into view. If the list
  moved, the key is taken: the next paint lays out the rows after it and the next press continues, so a long run
  scrolls by under repeated presses and the cursor lands on the first enabled row beyond it. If it did not move, that
  row was already in view and the key is refused, as at any end of a list.
- `PixelWidgetBase` implements it from the scrolled rows the last paint noted, and `CompositeWidget` passes the question
  to its children as it passes `CollectClippedListRows` and `RevealListRow`, so a list painted by a child of a composed
  frame is reached too. Console.Lib's cell surface shares the engine and so the defect; it gets the same method in its
  next release.

## 11.89

**A segmented control and an icon toggle button, with words that drop when the row is narrow.**
(additive; issue #290)

- **`Node.NarrowForm`** (`OrWhenNarrow(node)`): a node declares the form it takes when its full form does not fit the room
  it is given. The engine MEASURES the full form and swaps in the narrow one whole, identically in measure and arrange,
  for float and int (cell) measure contexts.
- **`Builder.Segmented`**: a themed one-of-few control built from `UiTheme` only. Each segment is icon and word, and every
  word drops at once when the control does not fit. Left/Right move the choice when it has the keyboard, segments take
  shortcuts, and a disabled segment says why. The chosen segment's ink comes from the new `UiPalette.InkOn(fill)`.
- **`Builder.IconToggle` and `Builder.IconAction`**: a square icon button from the SVG set. Pressed, a toggle fills with the
  accent and takes the filled form of its icon; its words are its tooltip, and an optional word beside the icon drops by
  the same narrow-form rule. `IconAction` is the same button with no pressed state (OpenInPage).
- **Horizontal declared list**: `DeclaredList.Horizontal` and `SelectOnStep` (init-only), and a `Node.ListOf(cursor, id,
  horizontal, selectOnStep)` overload. `InputRouter` steps a horizontal list with Left/Right, and with `SelectOnStep` acts
  on the row each step lands on.
- **`IconSet.FilledForm(kind)`**: Pin maps to PinFilled; a kind with no filled drawing maps to itself.

Console.Lib needs a follow-up for the cell look of these controls. No existing public member changed shape.

## 11.88

**Toasts look like toasts: tinted by severity, with an edge, a key shadow and a severity icon.**
(additive; issue #289)

- **`Layout.Node.Shadow`**: a declared drop shadow (`Shadow(ShadowStyle)`, or `Elevated(level)` for a stock shadow by
  elevation) painted under a node's rounded rect. Cells draw none and it takes no cells, so a cell arrange is the same
  with or without it. The painter draws it through the new public virtual `Renderer.DrawShadow`, whose default stacks
  rounded fills (one per pixel of blur): a GPU renderer (SdlVulkan.Renderer, WebGl.Renderer) should override it.
- **An SVG icon set** (`IconSet`: twelve embedded outlines on one 16-unit grid, drawn in the caller's ink) and new
  `IconKind` members (including `Info`, `Warning`, `Error`, `Close`), each with one character in `IconGlyphs` for
  cells. Console.Lib must spell the new members in its own `EveryIconKindHasAGlyph` test.
- **Theme tokens**: `UiPalette.RaisedBg` and `UiPalette.Edge` (init-only, derived by default), `UiMetrics.CornerRadius`,
  `UiMetrics.Shadow` and `UiMetrics.DefaultShadow` (init-only, no binary break), and `NotificationsColors` gains tint roles (`TintedFill`, `TintedEdge`, `InkOn`, `Raised`, `Edge`,
  `Shadow`, `OneHue`, `CornerRadius`, and an init-only `Body`), plus `RGBAColor32.Mix`, `RGBAColor32.ContrastRatio` and
  `UiPalette.IsOneHue`. A one-hue palette falls back by rule: no tint, no shadow, and an edge moved toward `Text`
  until it reaches 3:1 against the page (`Page`, from `UiPalette.ContentBg`; `EdgeOnPage`), since it is then the only
  thing marking the card.
- **Toast look B.** A 1-unit tinted edge, radius 6, the key shadow, an 18-unit severity icon at the left, the title in
  `Text` and the body in body ink. A fading toast has a Close cross at its top right (`NotificationPart.Close`) that
  dismisses it; the card's own hit still reaches the host. A staying card's first button is filled in the severity colour
  and the rest are plain: the public `NotificationsLayout.PrimaryButton` / `PlainButton`, also used in the bar's rows
  (the rows keep their own left-border look). The countdown sits inside the rounded card.
  `NotificationsToastLookTests` asserts the contrast of every ink on its fill. The edge is the severity colour itself (3:1
  against the page on every severity), and the source line's dim ink is derived per fill (`DimOn`) to keep 4.5:1.
  Shadows are cheap on a few toasts but not on many rows: `Elevated(3)` on 30 rows costs about 12 ms a frame in
  `RgbaImageRenderer`, so hosts keep shadows off rows.
- **Small public additions**: `NotificationsColors.From(UiTheme)` (every role from a theme in one call),
  `NotificationsColors.OnSeverity` (init-only ink on a filled severity button; `InkOn` derives it when null),
  `NotificationsColors.ToastShadow` (the shadow to paint, null when one-hue), `NotificationsColors.DimOn(fill)`,
  `NotificationsColors.EdgeOnPage()` and `NotificationsColors.OnPage(edge)`. A multi-hue `TintedEdge` that misses 3:1
  against `Page` is now moved toward `Text` until it reaches it, as the one-hue edge already was.
- **Shadow and damage members**: the `Layout.ShadowStyle` record (`OffsetX`, `OffsetY`, `Blur`, `Color`, and `Extent`,
  how far the shadow reaches past the node's rect), the `Node.Shadow(offsetX, offsetY, blur, color)` overload that
  builds one in place, and the `Node.ShadowStyle` property that reads it back. `LayoutDamage.PaintSignature.Shadow` is
  init-only, so the record's constructor keeps its arity, and `LayoutDamage.DamageRect` now grows a damaged rect on
  every side by a shadow's `Extent` rounded up plus one design unit (the default shadow reaches one unit past its extent, and
  the offset rounds), in the bounds' unit, so a shadow's fringe is repainted. A shadow with zero alpha grows nothing, and a
  surface at a `DesignScale` other than 1 passes bounds divided by that scale.
- **Icon and colour helpers**: `IconSet.IsVectorBacked` (whether an `IconKind` has an embedded outline) and
  `IconSet.Get` (the outline for a kind), and `RGBAColor32.RelativeLuminance` (the WCAG luminance that
  `ContrastRatio` is built on).
- **Toast constants**: `NotificationsLayout.ToastIconSize` (the 18-unit severity icon), `CloseBoxSize` (the square hit
  box of the Close cross) and `ButtonPadY` (vertical padding of a toast button).

## 11.87

**The points DIR.Lib's reviews left for later, worked through: one layout fix, one loader rule, one test that never ran.**
(additive, with one tightening in the prototype loader; issues #214 to #285 titled "Follow-up of")

- **The menu panel's content fills its card.** `MenuLayout.BuildPanel`'s column was as wide as its widest row and sat at
  the card's left edge. It showed whenever the card is wider than its content, which is a short menu clamped up to
  `MenuPanelStyle.MinWidth` and every portrait card at full width: the title off-centre (in the test's measure its
  middle was at 84 on a 360 wide surface, where the card's is 180), the close control short of the corner, and Back
  touching close when the header is the widest row. The column is now `Star` wide. `PlanPanel` is unchanged, so a card
  keeps its size and font. Found by the test #256 asked for, a case where the header decides the fit.
  `MenuPanelRenderTests` pins the look with a wide and a narrow baseline.
- **Fix: the arrows could stop on, and Enter could run, a row of a disabled group scrolled out of view.**
  `PixelWidgetBase` read a node's disabled state only for nodes it painted, so rows under a disabled container that a
  scrolled node clipped away were noted enabled for the keyboard. A disabled node now disables what it holds whether or
  not it is on screen (a disabled ROW out of view was already handled). Found while making the same fix in Console.Lib's
  cell surface (Console.Lib #52), where the review note that pointed at it said it "mirrors `PixelWidgetBase`".
- **A prototype number that measures something drawn may not be negative.** `padding`, `borderWidth`, `borderRadius`,
  `size`, `gap`, `firstExtent`, `fontSize`, `iconSize`, `minWidth` and `minHeight` below zero are a load problem at their
  path ("expected a number that is not negative"); a negative `width` or `height` already was, and its message now says
  why. Zero loads; a slider's `min` and `max` and a progress `value` may be any number. `PrototypeProperty.NonNegative`
  (init-only) marks them, and `prototype-format.md` has a Numbers section a test holds to the vocabulary. **A document
  with such a value loaded before and reports a problem now** (#257).
- **A player's `target` follows the player's design size.** `PrototypePlayer.BuildTree` gives its builder the player's
  `DesignSize` before every build, so a size written on the public `TreeBuilder` no longer leaves `target` and the modal
  centring on one size while `Fit` scales by another. `PrototypeTreeBuilder.DesignSize`'s doc says that it sets `target`,
  and that a builder used on its own with no size leaves `target` unset (#262, #263).
- **The Debug twin's targets file is checked at last.** `DebugTwinNupkg_CarriesItsOwnNamedTargets` looked for the twin
  one folder above the repository, and CI ran it before the twin was packed, so it skipped on every machine and nothing
  had ever opened a twin. It looks in the repository, CI runs it again after the twin pack, and there
  `DIR_LIB_REQUIRE_DEBUG_TWIN=1` makes a missing twin a failure. The twin does carry
  `buildTransitive/DIR.Lib.Debug.targets` (#253).
- **`--filter` works on this runner.** `CLAUDE.md` and `PILOT.md` said VSTest's `--filter` fails as an unknown option.
  It does not: `--filter "FullyQualifiedName~MenuPanelTests"` runs that class's 42 tests on the 10.0.404 and 11.0.100
  SDKs, and an expression that matches nothing exits 8. `--logger` and `--blame-*` do fail (exit 5), as the pages say.
  The 11.1 entry's "`--filter` is unchanged" was right all along (#285).
- **Tests that pin what they claim.** The table header tests find a column's grip cell by what it is and fail by name
  when the row stops holding one cell per column (#214). A press on a child window's border strip is asserted to raise
  that window, with a second window active first (#281). New tests pin that building a prototype tree never raises
  `PrototypeState.Changed`, that a bare builder sets `target` only once it has a size, and that a `default`
  `PrototypeFinding` prints (#262, #263).
- **Comments.** `PixelWidgetBase`'s private `RevealListCursor` says why it is apart from `RevealListRow` (#223); the
  summaries of `ExtentFacts` and `Engine.Extent` say the cache does not hold under a text editor (#227); a test comment
  that asked a question states the arithmetic (#231).

## 11.86

**What is painted over something takes the pointer from it, and toasts sit at the bottom right.** (additive; #282)

- **`Layout.Node.IsSurface`, set with `AsSurface()`.** Within a surface's rect, nothing painted before it (earlier in
  the same tree, or in a widget painted beneath) gets the hover highlight, the tooltip, the cursor, a press, a release
  click, a double click, a context menu or the wheel. What the surface contains (its buttons, its own hover rows) works
  as ever. Declared rather than inferred from an opaque background, so no existing tree changes until it says so.
- **One rule, in the engine.** The painter registers a region over the surface's whole rect (its own `Hit`, else a
  `ChromeHit`) marked `ClickableRegion.IsSurface` (init-only), and every walk of `InputRouter` stops there: press,
  press-within, context menu, tooltip, cursor, wheel, the click under a selection, the declared list a press chooses
  and the start of a text selection. A surface with no handler takes a press and does nothing; the wheel over it is
  consumed, not handed to `Unhandled`. A release with no capture still reaches `Unhandled`, so a host's own drag that
  ends over a toast still ends. `ClickableRegionTracker.HitTestCursor` and `PixelWidgetBase.ScrollTargetAt` stop at a
  surface too.
- **Hover rides the popover's pointer claim.** Hover resolves during paint, before a later surface is known, so
  `WindowUiSettings` notes each painted surface with its paint order (`NotePaintedNode`, `NoteSurfacePainted`,
  `PaintedSurfaces`, `IsCoveredBySurface`), clears them per cycle, carries them into the next and folds them into
  `PointerClaimSettled`: the frame a surface appears, moves or goes asks the router for one more, exactly as a popover
  that opens does. `HoverMayAnswer` is the one predicate for both claims; `HoverAllowedAt` and `PointerHovers` follow it.
- **Across widgets that share no settings too.** A host may paint its toasts in a widget it never shares settings with
  (pilot does). `InputRouter.AfterPaint`, which knows the paint order of every widget in its list, lays each widget's
  surfaces onto the settings of the widgets painted before it, bounded by paint order so a widget sharing the page's
  settings but painted after the surface (a panel over the toasts) still lights, and asks for one more frame when that
  set changes. It also asks every listed widget's settings for `PointerClaimSettled`, not only the router's own.
- **`NotificationsLayout`**: every toast card (fading and staying) and the open bar are surfaces. A fading toast keeps
  its `NotificationHit` (`ToastIdOf` still names it); a staying card's body takes the press and does nothing; its
  buttons act as ever. The toast stack sits at `NotificationsStyle.Corner`, default `ToastCorner.BottomRight`, and never
  changes corner with the pointer; at the bottom the newest toast is nearest the corner, so a new toast pushes no older
  one under the pointer. `Build(..., pointer, contentRect)` still compiles and ignores both; `PlaceToasts`,
  `TopRightRegion` and `ToastHeightEstimate` are `[Obsolete]`.
- **`ChildWindowsLayout`**: each window (and the tabbed box) is a surface, so the host's tooltip, hover and wheel no
  longer reach through a window's body, a back window's close button no longer lights through the one in front, and a
  maximised window's border no longer passes a press to the host.
- **Cost to consumers.** Binary: none (init-only properties and new members only; no record constructor changed). Source:
  `Build(page, feed, state, colors, style, pointer)` with six positional arguments no longer compiles (the seven-argument
  overload has no default for `contentRect`; no caller in the org passes six). Behaviour and warnings, for pilot when its
  pin moves (a pilot follow-up flight): its host call `NotificationsHost.Frame` compiles and binds unchanged, but
  `Pilot.Gui.Tests/ToastTests.cs` calls the now `[Obsolete]` `TopRightRegion`, which is CS0618 and, with pilot's
  `TreatWarningsAsErrors` in Release and CI, a build error; and two of its tests pin the old placement and fail on
  behaviour: `AFadingToastPausesWhileThePointerIsOverIt` looks for the toast only near the top, and
  `NoToastIsPlacedUnderThePointerAndNoMoreThanThreeShow` expects the toast to dodge the pointer, which it no longer does
  by design. Pilot's own open bar (`NotificationsHost.OpenBar`) is pilot's tree, not the library's bar, so it does not
  become a surface until pilot marks it `AsSurface()`; pilot's toasts are the library's and do. A non-pixel painter
  (Console.Lib's `CellLayout`) registers no surface regions until it learns `IsSurface`, so a terminal (`Pilot.Tui`)
  keeps the old behaviour.

## 11.85

**Floating child windows inside one host window, as a model and one declaration.** (additive)

- **`DIR.Lib.ChildWindows.ChildWindowSet`** is the surface-neutral model: front-to-back order, the one active child,
  `BringToFront`, `Move`, `Resize` (never below `MinWidth` x `MinHeight`), `Close`, and the `Cascade`, `Tile` and
  `ShowAsTabs` commands. A move or resize in an arranged set frees every child where it stands first; `ShowFree`
  restores. `ShowAsTabs(host)` takes the host rect, as `Cascade` and `Tile` do. `Version` and `Changed` work as on
  `NotificationFeed`. Everything is design units against a host rect, with no surface read.
- **The keep-reachable rule**: a strip of each title bar (`KeepReachableStrip`, 48 units) always stays inside the host
  on every edge, and the title bar never leaves the top or bottom, so a window cannot be dragged or left (by a
  shrinking host) where it cannot be grabbed. `NoteHost` re-clamps free windows and refits tiles and tabs.
- **`ChildWindowsLayout.Build(content, set, windowContent, colors, style, scale, onChanged)`** declares the set as one
  `Layout.Node` tree: each child an `Anchored` free node in its own `Overlay` layer, back to front, with a title bar
  (active marker, ellipsised title with the whole title on hover, close button), a drag to move, resize handles and a
  body that swallows presses. The active child says so in words (`ChildWindowStyle.ActiveLabel`, "active") beside
  its marker, as well as in colour. Tabs use `TabStripTree`; the strip's empty part is a `ChildWindowPart.Strip` hit
  that swallows a press so it never reaches the host content behind it. Every gesture is declared, so `InputRouter`
  routes it and a host writes no pointer code.
- **The handles** are one layer laid out by the engine (fixed thin rows and columns, stretched along each edge, each a
  `Content.Fill` keyed `ChildWindowsLayout.HandleFillKey`, which a host's drawFill skips), so they keep a cell on a
  cell surface. None covers the close button: the top edge stops short of it and the right edge starts below the
  title row, so there is no top-right corner handle. The other corners show the new diagonal cursors.
- **Minimised and maximised**: a maximised child is drawn over the whole host with no handles and no drag; a minimised
  one is left out, for the host to show where it can be restored.
- **Tab labels** are measured by `ChildWindowStyle.MeasureLabel` when the host gives one, else estimated at
  `TabCharEm` (now 0.75 em), so a short title such as "Camera" is not ellipsised while the strip has room.
  `ChildWindowStyle.TabRule` (default 1) is the strip's rule and accent thickness; a cell host passes 0, since each
  is a fill a cell surface keeps at one cell, and in a one-row strip the rule took the labels' row.
- **`Layout.Node.Anchored.OffsetsPerAxis`** (init-only, off by default): the engine maps the offsets with
  `ToSurfaceX` / `ToSurfaceY` by axis instead of the axis-less `ToSurface`, so an anchored node lands on the right
  cell. Off, every existing arrangement is unchanged.
- **`CursorKind.ResizeNWSE` and `ResizeNESW`**, appended so every earlier value keeps its number. A host that does not
  map them yet falls back to its default cursor.
- **`Layout.Node.OnPressWithin`** (init-only, `WithPressWithin`): the router tells the topmost declaring container at
  or below the region that takes a press, before the control acts, so a press on a content control still raises its
  window. No constructor changed. Console.Lib, SdlVulkan.Renderer and WebGl.Renderer hosts that run their own
  dispatch instead of `InputRouter` do not get it.
- Tests: `ChildWindowSetTests`, `ChildWindowsLayoutTests` and `ChildWindowsRenderTests`, which keeps five pixel
  baselines (`Baselines/childwindows_*.png`) and five cell snapshots (`Snapshots/childwindows_*.txt`).

## 11.84

Additive. `WindowUiSettings.CaretPhase` holds the caret blink phase once per window, beside `CaretRect`:
the loop that owns the frames sets it once per frame from `CaretBlink.PhaseAt(TimeProvider)`, and
`PixelWidgetBase` draws its text inputs and editors from it. `PixelWidgetBase.CaretPhase` stays and
forwards get and set to it (not obsolete, so warnings-as-errors consumers keep building; it goes in the
next major). A child given its parent's `Ui` now shares the parent's phase.

## 11.83

**A notifications component: a bell, a side bar, toasts and the list, as one declaration.** (additive)

- **`DIR.Lib.Notifications`**: `NotificationFeed` is the surface-neutral model a host fills (`Post`, `Advance`,
  `PointerOver`, `Dismiss`, `Handle`, `Clear`; `Toasts`, `NeedsYou`, `History`, `BellCount`, `WorstSeverity`). The clock
  is passed in, so there are no timers and no wall-clock reads and a test steps time.
- **`NotificationsLayout.Build(page, feed, state, colors, style, pointer, contentRect)`** returns one `Layout.Node`
  tree, arranged alike by a pixel (float) and a cell (int) measure context. Collapsed, a narrow strip at the right edge
  holds the bell (worst severity colour, count under it) and up to three toasts overlay the page, fading ones with a
  countdown bar and staying ones with their buttons. Open, the bar covers the right of the page as an overlay, with
  Needs you first, then History, and a Clear button. The page's rect is the same open or collapsed.
- **Toasts dodge the pointer**: top right, or bottom right while the pointer is over where the top-right stack
  would sit (`NotificationsLayout.PlaceToasts`, pure). Long text wraps to `MaxTextLines` with an ellipsis and the whole
  text on hover. `NotificationsState` holds open or collapsed and the list's scroll; Ctrl+N toggles it.
- **`IconKind.Bell`** is a new icon kind, drawn by the pixel painter. A cell surface needs its own rune for it
  (Console.Lib).
- Tests: `NotificationFeedTests`, `NotificationsLayoutTests` and `NotificationsRenderTests`, which keeps three pixel
  baselines (`Baselines/notifications_*.png`) and three cell snapshots (`Snapshots/notifications_*.txt`).

## 11.82

SVG blend modes and filters, and one colour between the UI and a drawing. (additive)
  * **Pins**: `SharpAstro.Svg` 3.40 and `SharpAstro.Fonts` 2.0. They move together: Fonts 2.0 draws what Svg 3.40 reads.
    Fonts is a major number because its own `Rgba32` is gone (it uses `SharpAstro.VectorGraphics.Rgba32`); nothing in
    DIR.Lib named that type, and no code here changed for it.
  * **Drop shadows, glows, blurs and blend modes in an SVG are drawn.** `VectorIcon`, `IconBaker.Bake(VectorScene, ...)`
    and `bake-icons --svg` draw `filter` (blur, offset, flood, composite, merge, colour matrix, blend, component
    transfer, drop shadow) and `mix-blend-mode` / `isolation`; 11.80 listed them in `VectorIcon.Issues` and drew the
    element plainly. The filter steps that are still not read are listed there as before.
  * **A filtered drawing costs more to rasterise** (a buffer and a pass for every step), once a size, as before: a
    `VectorIcon` keeps what it rasterised.
  * **`RGBAColor32` converts to and from `SharpAstro.VectorGraphics.Rgba32`**, implicitly, both ways. They are the same
    colour under two names (sRGB, 8 bits a channel, alpha not premultiplied). A palette colour can be handed to a
    drawing as it is: `VectorIcon.FromSvg(svg, new SvgReadOptions { CurrentColor = palette.Accent })`.
  * A scene file written by `VectorIcon.ToSceneFile` is now version 4 of the layout; files written by 11.78 to 11.80
    still load. A file written by this version is not read by 11.80 or earlier.
  * Tests: `VectorIconRenderTests` draws a card with a drop shadow, a light with a glow, a tint laid on with `screen`
    and a blurred, desaturated corner, and keeps a baseline capture (`Baselines/svg_effects_card.png`).

## 11.81

**F1 shows a menu's keys on its card, in place of the rows.** (additive)

- **`MenuModel.ShowingHelp`**: F1 opens the key list; while it is open F1 or Esc closes it and every other key is consumed
  unchanged, so nothing behind the list can be chosen blind. `Reset` leaves it open, so a host that refreshes its rows
  meanwhile (a lobby's peer list) does not close it under the reader. `ToggleHelp()` for a host that opens it some other way.
- **`MenuModel.HelpLines`**: the keys this menu answers to now, as `MenuHelpLine(Keys, Action)` pairs: arrows, Enter and
  1-N for its rows, Tab and Shift+Tab only when it has a Back or close control. **`MenuModel.HostHelp`** appends the keys
  the host handles itself (Esc or Backspace going back, say); the model cannot know those.
- **`MenuLayout.BuildPanel`** shows the list on the same card: title "Keys", prompt "F1 or Esc to return", then one row per
  key in two measured columns, the descriptions lined up. No header controls while it is open. `BuildTree`, which cannot
  measure and fills its surface, shows each key as one centred line instead.
- **Keys:** the column declares F1 and, while the list is open, the title declares Esc, so `InputRouter` reaches the model
  through the modal panel. A host that takes Esc or Backspace before the router (to go back a step) should not while
  `ShowingHelp` is true, or Esc goes back instead of closing the list.
- **`PixelMenuWidget.ShowingHelp`** and **`HostHelp`** pass through to the model.
- No footer hint is drawn: the key list is the only place the keys are spelled out.

## 11.80

SVG text, the glyphs of OpenType `SVG ` fonts, and SVG icons and images with clips, masks, markers, patterns and
embedded pictures. (The second half below was written as 11.79 and is released here: 11.79 went out with the menu
change alone.)
  * **Pins**: `SharpAstro.Svg` 3.39 and `SharpAstro.Fonts` 1.21. They move together: Fonts 1.21 needs Svg 3.39.
  * **Text in an SVG is drawn.** `VectorIcon`, `IconBaker.Bake(VectorScene, ...)` and `bake-icons --svg` draw `text`,
    `tspan` and `textPath` (11.78 listed them in `VectorIcon.Issues` and left them out). As a mask, text is coverage
    like any shape.
  * **`SceneFonts`**: where the fonts for that text come from. `SceneFonts.Installed` is the fonts on this machine:
    each family a span names in turn, the generic ones (`serif`, `sans-serif`, `monospace`) as the usual faces of each
    kind, bold and italic by the family's own faces, then a sans-serif face, then the platform's faces for other
    scripts and its emoji face for a character none of those has. `SceneFonts.From(faces)` is the faces an app names
    and no others, for a drawing that must read the same on every machine.
  * **By default text is drawn with the machine's fonts.** To say otherwise hand over render options:
    `VectorIcon.FromSvg(svg, new SceneRenderOptions { ShapeText = SceneFonts.From(path) })`, and the same on `Load`,
    the constructor and `IconBaker.Bake(scene, size, alphaLevels, render)`. The options also carry the picture
    decoder the overloads below take.
  * **A drawing with text now depends on the machine unless it is given its fonts.** That includes masks baked at
    build time by `bake-icons --svg`: bake those with a face that is in the repository, or without text.
  * **First use can be slow.** A family that is not one of the standard ones is found by reading the name of every
    installed font, once (tens of milliseconds warm, seconds on a cold disk). A `VectorIcon` rasterises when first
    drawn, so ask for such a drawing's sizes before the first frame if that would show.
  * Shaping is plain: one glyph a character and pair kerning. Give `SceneRenderOptions.ShapeText` a shaper of your own
    for text that needs more.
  * **Colour glyphs from an OpenType `SVG ` table** are drawn wherever a colour glyph is (`ManagedFontRasterizer`
    asks the font, and Fonts 1.20 answers for such fonts), in black for `currentColor` and with the font's first
    palette, since a glyph atlas does not know the text's colour. Nothing changed here for it.
  * Tests: `VectorIconRenderTests` draws a badge with a label in two sizes and colours, an underline and a word set
    along a curve, with a bundled face, and keeps a baseline capture (`Baselines/svg_text_badge.png`).

Clips, masks, markers, patterns and embedded pictures:
  * **What the pins bring**: `SharpAstro.Svg` reads `clipPath`, `mask`, markers, `paint-order`, `image` and `pattern`
    (since 3.37) and `SharpAstro.Fonts` draws them (since 1.19). `VectorIcon`, `IconBaker.Bake(VectorScene, ...)` and `bake-icons --svg`
    get them through the two packages.
  * **An embedded PNG is drawn** (an `image` with a `data:` URI). A picture in another format is drawn once the icon
    is given a decoder: `VectorIcon.FromSvg(svg, ImageCodecs.TryDecode)` (also `Load` and the constructor) takes the
    `SharpAstro.Codecs` facade's method as it is, and `IconBaker.Bake(scene, size, alphaLevels, decodeImage)` takes
    `SceneRasterizer.DecodeWith(ImageCodecs.TryDecode)`. DIR.Lib does not reference the facade, so an app that
    draws no such pictures does not carry every codec. Without a decoder such a picture is left out, and
    `VectorIcon.Issues` does not list it, because the reader carried it faithfully and only the drawing skipped it.
    A picture the document only names by an address is never drawn: nothing is fetched.
  * A scene file written by `VectorIcon.ToSceneFile` is now version 3 of the layout; files written by 11.78 still load.
  * Tests: `VectorIconRenderTests` draws one SVG that uses a clip, a mask, a pattern, markers and an embedded PNG, as
    a colour image and as a mask through a widget, and keeps a baseline capture (`Baselines/svg_rung3_features.png`).

## 11.79

**A menu panel's Back and close controls are reachable by keyboard: Tab and Shift+Tab, as in dialog/whiptail.** (additive)

- **`MenuModel.Focus`** (`MenuFocus.Rows` / `Back` / `Close`): where the keyboard is. Tab moves it on and Shift+Tab back
  over the stops the menu has, in reading order (rows, Back, close), wrapping. Arrows stay on the rows: a header control is
  a Tab stop, never an extra row, which is what the Windows keyboard guidelines and dialog/whiptail do. Up or Down from a
  focused control returns to the rows and moves there.
- **`MenuModel.HandleKey(InputKey, InputModifier)`**: the new overload that takes the modifiers Shift+Tab needs. Enter on a
  focused control runs it and confirms no row. With no Back or close, Tab is not consumed, so a host's own Tab still gets
  it. The one-argument `HandleKey(InputKey)` is unchanged and forwards with no modifiers.
- **`MenuModel.MoveFocus(bool backwards)`** for a host that drives focus itself.
- **`MenuLayout`** lights the focused control in the selected row's colours and shows the row's selection only while the
  rows have focus, so one thing on the card is lit: what Enter will do. The panel declares Tab and Shift+Tab as shortcuts
  (on the title and prompt rows) only when it has a header control.
- **`PixelMenuWidget.HandleInput`** passes the key's modifiers through.

## 11.78

**SVG reaches DIR.Lib: a drawing can be baked to an icon, or held and drawn in colour, and it is never read while drawing.**

- **`IconBaker.Bake(VectorScene, size)`** bakes a vector drawing to the same coverage runs a glyph bakes to, so it is drawn by
  the `DrawCoverageMask` that is already there, in whatever ink the caller picks. This complements glyph baking; it does not
  replace it. It removes the one thing glyph baking cannot: the mark no longer has to exist in a font. A drawing's own box is
  kept (a glyph's ink is centred), because the icons of a set are drawn on one grid and that grid is what lines them up.
  Sizes up to `IconBaker.MaxSceneSize` (255: a run packs its coordinates into bytes).
- **`VectorIcon`** holds a drawing ready: `VectorIcon.FromSvg(bytes)` reads the SVG ONCE and keeps the scene, `Mask(size)`
  rasterises a size once and keeps it, `Image(width, height)` / `ImageFitting(...)` do the same in the drawing's own colours.
  Asking again costs a dictionary lookup and allocates nothing (a test draws ten thousand frames to say so). What the reader
  could not take from the file is on `Issues`.
- **`VectorIcon.Load(bytes)`** takes a scene file or an SVG, told apart by the first four bytes, and
  **`VectorIcon.ToSceneFile()`** writes one. A scene file (`SharpAstro.Vector`'s `VectorSceneFile`) is the drawing with the
  reading done: it loads 15 to 50 times faster than the SVG is read (measured in the Codecs repo), and is not reliably
  smaller (0.6 to 1.6 times the SVG's size). It is for drawings an app loads in colour or at sizes it cannot list.
  **`bake-icons --scenes <dir>`** writes one a `--svg`.
- **`bake-icons --svg Name=path.svg`**: the tool bakes SVG files next to (or instead of) font glyphs, into the same generated
  constants. `--font` is now only needed when there is a `--glyph`. The generated file holds no SVG, so an app that uses it
  parses and rasterises nothing at run time.
- **New dependency: `SharpAstro.Svg`** (and through it and `SharpAstro.Fonts` 1.18, `SharpAstro.Vector`). It reads SVG into a
  scene; `SharpAstro.Fonts`' `SceneRasterizer` draws the scene. Not a pixel codec: DIR.Lib stays codec-agnostic for those.
- **Changed by `SharpAstro.Fonts` 1.18, visibly:** a COLR emoji whose radial gradient has circles that do not share a centre
  was drawn mirrored; it is right now. The one baseline that shows it is the storm cloud in `color_weather_emoji.png`, whose
  yellow glow behind the lightning bolt was missing and is now drawn, as a browser draws it from the same font.

Measured with BenchmarkDotNet in the two libraries underneath (`--job short`, arm64): reading a 294-byte outline icon takes
about 5 us and allocates 9.8 KB (`SvgReadBenchmarks`, Codecs), and rasterising its coverage takes 29 us at 20 px and 157 us at
64 px (`SceneRasterizerBenchmarks`, Fonts.Lib). So an icon is ready in well under a tenth of a millisecond, once; the test in
this repo that reads and bakes one in a loop only says that it stays far from a frame's budget. Drawing from a kept icon is a
lookup. Captures of baked icons at six sizes and of a colour drawing are in `docs/captures/`.
## 11.77

Additive: a prototype is checked and rendered at its targets (DIR.Lib #250). `Prototype.Check(document, theme?,
options?, fontPath?)` and `Prototype.Render(document, theme?, fontPath?)` iterate `document.Targets`, drawing at
`width * scale` by `height * scale` with a player at that target; findings carry `PrototypeFinding.Target` (an
init-only property, so the constructor and `Deconstruct` are unchanged) and renders return
`(Target, Screen, Image)`. `Check` never sets `target` as a state variant. The sized overloads are unchanged. A
consumer such as pilot can show one prototype as phone and as tablet.

One behaviour to know: `target` is now a reserved, read-only state name for every document, with or without
`targets`. An 11.75 document that used `target` as a state of its own (`set:target=...`, `toggle:target`, a `bind`, or a
`when` naming a value other than compact or regular) no longer loads; the problem names the JSON path, and renaming
the state fixes it. `scale` on a target is optional and defaults to 1.

## 11.76

Additive fix: `DirInspectorSupport` is false only on an actual publish (flight DIR259, DIR.Lib #259). 11.73 keyed
the default on `PublishAot` or `PublishTrimmed` being true, but a csproj that declares `<PublishAot>true</PublishAot>`
(chess's Chess.GUI) has it true on every build, run and test, so the inspector was off there even behind
`DIR_INSPECTOR=1`. The default now also requires `_IsPublishing`, which `dotnet publish` sets, so build, run and
test keep the inspector as on 11.72. A bare `msbuild /t:Publish` does not set `_IsPublishing` and keeps the inspector
unless `-p:DirInspectorSupport=false` is passed. SdlVulkan.Renderer and Console.Lib (SDL182, CON88) mirror the same
switch and want the same condition; chess can drop its workaround once it repins.

## 11.75

Additive: `DIR.Lib.Prototyping`, a prototype as a JSON document of screens (DIR.Lib #249). `Prototype.Load(json)`
reads the document (design size, entry screen, screens of node trees) and returns it or a list of problems,
each with its JSON path; the node vocabulary is one page, `src/DIR.Lib/Prototype/prototype-format.md`, which a
test holds to what the loader accepts. A loaded screen builds real `Layout.Node` trees, and
`PrototypePlayer<TSurface>` holds the current screen and state, builds the tree each frame and routes clicks
through the ordinary `ClickableRegion` path, so goto, set, toggle and bound inputs work in any host.
`Prototype.Check(document, sizes, theme?, options?, fontPath?)` draws every screen, in its default state and once
per `name=value` a `when` names, at each size into a `WireframeRenderer`, and returns `Wireframe.Check`
findings tagged with screen, state and size. `Prototype.Render(document, size, theme?, fontPath?)` returns an
`RgbaImage` per screen. With no `fontPath` both resolve the platform's default face (`Prototype.ResolveFont`)
and throw `FileNotFoundException` when there is none, since with no font no text is measured or drawn.
Nothing existing changed: consumers (pilot, tianwen, Console.Lib, the renderers) are unaffected unless they adopt it.

## 11.74

Flight DIR246, DIR.Lib #246 (additive). The menu panel can show a Back control top-left and a close control
top-right on the card.

- `MenuModel.Back` and `MenuModel.Close` (`Action?`), and the matching `PixelMenuWidget.Back` / `Close` members.
  Back draws "< Back" top-left and is meant for later steps of a multi-step menu; close draws a multiplication
  sign (U+00D7, at 1.5 fonts so it reads) top-right and is meant for the first step.
- Each control is shown only when the host sets its action. Absent means no control and no header row, so a
  panel that sets neither is laid out exactly as before.
- Both are declared hits (`ButtonHit("MenuBack")` / `ButtonHit("MenuClose")`) that `InputRouter` routes to the
  action, so a host draws and routes nothing itself. Pressing one does not confirm the menu.
- No Escape shortcut is declared: the host keeps Esc and decides whether it means Back or close.
- Sized from the panel font in design units; the header adds one two-line row to the card.
- Not checked here: consumers, namely Console.Lib's cell layout of `BuildPanel` and sebgod chess.

## 11.73

Flight DIR251, DIR.Lib #251 (additive). The inspector is now trimmed out of a published app by default,
behind a feature switch.

- `DebugInspectorCore.IsSupported` (`[FeatureSwitchDefinition("DIR.Lib.Inspector.IsSupported")]`, true when the
  switch is unset). `StartIfOptedIn` checks it first and returns null before reaching any socket, registry or
  command code, so ILC can drop them. When off and `DIR_INSPECTOR=1`, it writes one stderr line saying the
  inspector was trimmed out of this build and to publish with `-p:DirInspectorSupport=true`; when off and not
  opted in it is silent.
- The package ships `buildTransitive/DIR.Lib.targets` (and `DIR.Lib.Debug.targets` in the twin). The property
  `DirInspectorSupport` defaults to false when `PublishTrimmed` or `PublishAot` is true and to true otherwise, so
  build, run and test are unchanged. A value the consumer sets is never overridden.
- `Start` and `Detached` do NOT consult the switch: they are the direct calls that root the inspector on purpose.
- **AOT cost, measured** against the packed 11.73 with `tools/inspector-aot-probe` (a minimal NativeAOT console, `dotnet publish -c Release -r win-x64`): 1,106,944 bytes without a `StartIfOptedIn` call; 1,110,016 bytes with the call by default (**+3,072 bytes**, the switch off, so the inspector is trimmed out); 2,433,536 bytes with the call and `-p:DirInspectorSupport=true` (+1,326,592 bytes over the baseline, about 1.3 MB; the 11.70 figure was 2,194,432, which is 11% less in total but not in cost: the baseline here is 1,106,944 against 933,888 then, so the inspector adds +1,326,592 against +1,260,544, within 5%). The AOT publishes show no IL2xxx or IL3xxx warning. Run check, with `DIR_INSPECTOR=1` and `DIR_INSPECTOR_TOKEN=probe`: the default publish prints `[inspector] DIR_INSPECTOR=1 but the inspector was trimmed out of this build: publish with -p:DirInspectorSupport=true` and starts nothing; the `DirInspectorSupport=true` publish prints the `[inspector] 'aotprobe' command server on 127.0.0.1:<port> (registry)` banner and starts.

## 11.72

A node whose border has a radius on all four sides now fills its background inside that same rounded
outline on a pixel surface, so the square corners outside the curve show what is beneath (the menu panel's
scrim, DIR.Lib #245). The fill radius is the larger of `CornerRadius` and the border's `Radius`. Visible
change to any node pairing `Background` with a rounded all-sides border; a partial-side or square border
fills as before. Consumers that paint their own cells (Console.Lib, SdlVulkan.Renderer, WebGl.Renderer) were
not checked.

## 11.71

- **Menu panel: a long row no longer runs past the card's edge** (DIR.Lib #243, found in sebgod/chess#84).
  `MenuLayout.PlanPanel` measured every line once at font size 1 and scaled linearly, but a renderer's glyph
  advances are not linear in size, so the selected row (marker included) could be wider at the drawn font than
  predicted and was cut at the card edge. It now re-measures every row, with and without the selection marker,
  at the font it will be drawn at and shrinks the font (at most 8 passes) until the widest fits inside the card
  less border and `PadX`. The marker string is shared by `BuildColumn` and `PlanPanel`. No API change.

## 11.70

Flight DIR242 (#242): the inspector core is available in Release builds, off unless the process opts in at run time. Additive.

- **Inspector core in Release.** `DebugInspectorCore`, `DebugInspectorRegistry` and their tests are no longer `#if DEBUG`, so the Release package (and a NativeAOT consumer) has them. `Start` / `Detached` behave as before.
- **Run-time opt-in.** `DebugInspectorCore.StartIfOptedIn(host)` returns null and touches nothing unless `DIR_INSPECTOR=1`. `DIR_INSPECTOR_TOKEN` is a per-run secret: when set (non-empty) every client request must carry it as `token` (else `!unauthorized`). `DIR_INSPECTOR=1` without a token refuses to start and says why on stderr (`[inspector] DIR_INSPECTOR=1 but DIR_INSPECTOR_TOKEN is not set: not starting`); the token is never echoed.
- **Tests in Release.** The inspector tests (scheduling, discovery, registry, `InspectorOptInTests`) now run in the `-c Release` CI run, not only with `-c Debug`.
- **AOT cost, measured.** A minimal NativeAOT console (`dotnet publish -c Release -r win-x64`, win-x64) is 933,888 bytes without the inspector and 2,194,432 bytes with a `StartIfOptedIn` call (a trivial host, disposed): **+1,260,544 bytes (about 1.2 MB)**. That is over the 1 MB line, so it is a candidate for a feature switch; none is added here, which is the owner's call. Run check: with `DIR_INSPECTOR` unset nothing is printed to stderr; with `DIR_INSPECTOR=1` and a token it prints the `[inspector] 'aotprobe' command server on 127.0.0.1:<port> (registry)` banner.
- The `DIR.Lib.Debug` twin and its CI steps stay; retiring it is a follow-up.

## 11.69

Flight DIR239 (#239): an overlay menu panel, in three additive parts. Binary-compatible: only new members and init-only properties.

- **Declared modal routing.** `Layout.Node.Overlay.Modal` / `OnDismiss` (init-only) and `Builder.Modal(layer, top, onDismiss)`. While a modal is painted, `InputRouter` delivers presses, keys, scroll, drags, shortcuts and declared-list keys to its Top only; nothing reaches Base or a widget painted beneath. A press outside the card is consumed and runs `OnDismiss`; Escape runs it too. The tree is the open state (a null top is the modal closed).
- **A menu routes its own input.** `MenuLayout.BuildTree` declares Up, Down, Enter and D1..D9 as shortcuts calling `MenuModel.HandleKey`, so a host drives a `PixelMenuWidget` through `InputRouter` with `Widgets = () => [menu]` and no `Unhandled` fallback. Surface-neutral, so Console.Lib gets the keys with no DIR.Lib change.
- **Menu panel.** `MenuLayout.BuildPanel` / `PlanPanel` with `MenuPanelStyle` and `MenuPanelPlan`, and `PixelMenuWidget.RenderPanel()` with `PanelStyle`: a modal Overlay of a full-surface scrim and a card centred on it, sized to its content between a min and a max width in design units, full width less side margins on a portrait surface, the font taken from the card (not the surface height) and capped so the widest line fits, and the edge declared as `Node.Border`. It shares its rows, regions and key declarations with `BuildTree`. `Render()` is unchanged.

## 11.68

Additive. A node can declare a border (SharpAstro/DIR.Lib#238): `Node.BorderStyle` (colour, width and corner radius
in design units, and the `BorderSides` it covers), set with `Node.Border(...)` and `BorderTop`, `BorderBottom`,
`BorderLeft`, `BorderRight`. The engine reserves it inside the node's extent, outside the padding, in measure and
arrange alike, through the new `ExtentKind.Border` on the 11.63 extent hook; its default mapping is the surface
extent of the width but never less than one surface unit, so a border does not round away. Pixel painting strokes
it after the background through the new virtual `Renderer.DrawBorder`, whose software default fills
non-overlapping bands (a rounded ring when all four sides are drawn with a radius), so a translucent border never
double-blends. `LayoutDamage.PaintSignature` carries the border as an init-only property, so a border change
damages the node and an unbordered tree's signature is unchanged. `WireframeRenderer` records no fills for a
border, so a bordered panel holding text gives no findings. Nothing changes for a tree without a border.
Follow-ups in the consumers: Console.Lib paints box-drawing cells and answers `ExtentKind.Border` with one cell
per side; SdlVulkan.Renderer and WebGl.Renderer may override `DrawBorder` with an antialiased SDF stroke;
pilot-tui's cards panel adopts it.

## 11.67

Additive. A table can now declare what pilot's `ListTable.Dropping` and `Inert` rebuilt by hand
(SharpAstro/DIR.Lib#233). `TableColumn.DropBelow` (design units, 0 = never) drops a column below a width:
its title, its row cell, the gap beside it and the divider in that gap leave together, in `TableHeader` and
`TableRow`, in pixels and in a cell host alike, so the remaining grips stay exactly over the remaining gaps.
`TableColumn.GripAfter = false` declares a divider with no grip (no `ButtonHit`, no resize cursor; the gap
stays). The engine side is a new init-only `Node.Separator`: a Stack draws a separator child only between two
surviving non-separator siblings, one per run, which is how the header's grip row follows a collapsed column
without any rounding of its own. Nothing changes for a table that uses neither feature: `TableRow` keeps a
cell's own `CollapseBelow` unless its column declares a `DropBelow`. pilot must delete `ListTable.Dropping` and
`Inert` in the same change that takes 11.67, not after: every gap cell of the grip row is now a separator, and
`Dropping`'s two-child groups keep no separator, so its grips would vanish there. It can then drop the 4
`TerminalWireframeSweepTests` Baseline entries for #233.

## 11.66

Behaviour change. A stack declared `WithScroll` whose controller draws a bar (`Mode` is not `None`, controller
`Axis` on the stack's axis) now MEASURES its cross extent with the bar column added (`ScrollBarBaseWidthPx`, 6
design units at the context's scale), less any trailing padding that already covers it, by the same rule
`ArrangeStack` reserves it by. Always, not only on overflow, since a measure cannot know the viewport's height. So a list that fits also measures the column, and the arrange gives the room back.
A Fixed cross size still overrides it, and `Mode = None`, an unscrolled stack and a controller on the other axis
measure as before. Why: an Auto scrolled stack measured without the column and was then arranged with it
reserved, so its widest row came out one bar narrower than its content (SharpAstro/tianwen#2156, the session form
floor; DIR.Lib #232). Consumers whose sizes may move by 6 units: tianwen's Session form floor,
PlanetaryControlPanel, and dropdown and context menus with an Auto width. (The issue says 11.64; main shipped
11.65 and 11.64 was skipped, so this is 11.66.)

## 11.65

Additive. `Node.Wrap` gains `FirstLineTrailing`, an init-only `Node?`, and `Node.WithFirstLineTrailing(Node)`
sets it (a no-op on a node that is not a `Wrap`). The node is drawn flush at the main end of the FIRST line only,
and its main extent is MEASURED: a Fixed size goes through `IMeasureContext<T>.MapExtent`, an Auto size is measured
by the surface context. Line 1 holds the items in the room left after that extent and one gap; every later line
uses the full extent. Measure and arrange honour it identically. A wrap without it lays out as before, so existing
`WrapH` layouts and snapshots do not change. A trailing node wider than the container is placed at the main
origin and overflows at the end, never at a negative position.

11.64 was never released: it was the number of a PR (#228) that closed unmerged, so the series goes 11.63 to 11.65.

- Narrow-case rule: when the first item does not fit in the room left on line 1, line 1 holds only the trailing
  node and the items start on line 2. The gap before the trailing node applies only when line 1 holds an item.
- The first line's cross extent is the larger of its items' and the trailing node's.
- `FirstLineReserve`, if also set, is extra space between the items and the trailing node.
- `MaxLines` always keeps the trailing node; the items the cap cuts set `Truncated`, and the ellipsis room on
  line 1 is the item room.
- Why: pilot's top bar (SharpAstro/pilot#1062). A `Dock` or an HStack narrows every line by the corner node's
  width, and a hand-computed `FirstLineReserve` is in design units, which is the wrong number on a cell surface.
  Measuring the trailing node reserves what it actually takes on the surface it lands on.

## 11.63

Additive. `IMeasureContext<T>` gains a default interface method, `T MapExtent(in ExtentRequest request)`, and the
engine routes every Fixed extent and every padding it resolves through it, in measure and arrange alike (a node's
Fixed width and height, the narrowing its children are measured in, a stack's Fixed main and cross, a Fixed grid
column, a wrap child's main and cross, a dock strip, `Padding` and `PadDown`).

- `ExtentRequest` (a readonly record struct with init-only properties, so later fields stay additive) carries
  `Value`, `Axis`, `Kind` (`ExtentKind.Fixed` or `Padding`), `HasContent` (the node or a descendant is a `Text`,
  `TextEditor`, `TextInput`, `Icon` or `Slider` leaf), `ContentLines` (authored lines of that content; a text
  input, icon or slider is one) and `HasFill` (the node or a descendant has a `Background`, or is a `Fill` leaf or a
  `Box` with a visible colour).
- The facts of a subtree are cached per node, except one holding a `TextEditor`, whose line count follows its state.
- The default returns `ToSurfaceX` or `ToSurfaceY` of `Value` by axis, which is today's mapping, so no existing
  context changes and every arrangement is byte-identical (`LayoutArrangeSnapshotTests` pins it).
- Gaps, margins, Box and Icon content, split dividers, Min/Max clamps and anchored offsets stay on `ToSurface*`.
- Why: a terminal cannot map a pixel-authored extent to cells without knowing what the node holds. Console.Lib#60
  (CON60) uses it in `CellMeasureContext.PixelAuthored` so a one-line row stays one row whatever its fixed pixel
  height, padding rounds down, an empty spacer adds nothing and a filled bar thinner than a cell keeps one row.

## 11.62

A fix; nothing to migrate. A scrolled stack given exactly the room its content takes no longer scrolls.

- The arrange counted the content in atoms rounded up and the controller counts what shows rounded down, so rows
  that are not whole surface units (a row 0.8 of another, at any scale) in a viewport sized to them came out an
  atom over: `MaxOffset` 1, and a decorative or interactive bar drawn beside a list showing every row. Content
  the viewport holds now counts as the viewport's own atoms. Found on TianWen's Session tab (tianwen#2139).

## 11.61

Additive; a list declares the cursor that owns its rows, every surface's router steps it, and a non-pixel
surface can carry a popover's pointer claim. Consumer: Console.Lib#57 (CON57).

- `Layout.Node.ListOf(cursor, listId)` declares a `DeclaredList` on a list's container. Any router reading the
  PAINTED nodes finds it, whatever kind of widget painted them.
- `DeclaredList.Active` states the active-list rule once: the list holding the focus, else the one holding the
  pointer's last press, else the only list on the frame, else none (the key goes to `InputRouter.Unhandled`).
- `InputRouter` steps the active declared cursor (Up/Down) and activates its row (Enter) for any
  `IPixelWidget`, including one that paints nothing itself. `PixelWidgetBase` follows the same declaration, so
  a pixel surface behaves exactly as a non-pixel one; widgets that declare nothing keep today's behaviour.
- `IPixelWidget.CollectClippedListRows` lets a widget report the rows of a list its viewport clips, so the
  cursor steps only through rows that are reachable.
- `WindowUiSettings.NoteFrameBegin`, `NotePopoverPainted` and `ClaimPointer` are public and documented, so a
  surface that is not a `PixelWidgetBase` can note a painted popover and claim the pointer for its content.
  A press inside the claimed content reaches the popover's regions, and `InputRouter` leaves the last pressed
  list alone for it, so a menu click does not move the keyboard to the list beneath the menu.
- `IPixelWidget.RevealListRow` (default empty) is called by `InputRouter` after it steps a declared list, so a
  list under `WithScroll` scrolls to the row an arrow lands on.
- A widget that declares lists and also drives its own `PixelWidgetBase.ListCursor` gets the declared lists'
  keys only; `ListCursor` is used when nothing on the frame is declared.

## 11.60

Additive; a frame can be recorded and checked for overlaps in a unit test.

- `WireframeRenderer` (a `RgbaImageRenderer`) records where a frame puts its text, its opaque fills and its
  clickable regions, in one paint order, and rasterizes nothing unless asked to. It records at the draw call,
  so text a widget draws by hand into a slot is seen as well as what the layout engine placed.
- `Wireframe.Check(frame, options)` returns what a person would see as broken: text over text, text half on a
  control, two controls sharing a place, anything past the surface, and text a clip cut with no ellipsis.
  What an opaque fill was painted over (the page under a popover) collides with nothing. `WireframeOptions`
  picks the rules and names text or regions to leave alone (labels on a map or a chart).
- `Renderer<TSurface>.NoteRegion(in ClickableRegion)` is told each region as `PixelWidgetBase` registers it.
  The default does nothing; the recorder uses it to place regions in the paint order.
- Use: draw a widget on a `WireframeRenderer` at one size after another and assert the findings are empty.
  tianwen sweeps its tabs over twelve widths, two heights and two scales in about six seconds.

## 11.59

Additive; the pointer leaving the window is an input event, and a palette says when it next needs a frame (#218).

- `InputEvent.PointerLeft` (a sealed record with no parameters, like `PinchEnd`) says the pointer left the
  window. `InputRouter` handles it by forgetting the pointer, so hover state does not outlive the leave.
  A consumer whose exhaustive `switch` over `InputEvent` has no default arm sees the new case; every switch
  inside DIR.Lib has a default arm.
- `FloatingPaletteState.NotePointerLeft()` ends hover and starts the idle delay at the leave.
- `FloatingPalette.NextFrameFor(idleSeconds, engaged, collapsed)` and `FloatingPaletteState.NextFrameIn`:
  null when nothing will change by itself, the time left of the idle delay while it waits (schedule one
  wake), zero while the alpha is moving (draw every frame).
- Behaviour change: `FloatingPaletteState.IsFading` is true only while the alpha is moving. It used to be
  true whenever the alpha sat above its floor, so a host polling it drew 60 frames a second while the
  palette rested hovered or waited out its delay (tianwen#2130).
- Follow-ups, not buildable here: SdlVulkan.Renderer dispatches `PointerLeft` from SDL's window
  mouse-leave, and tianwen moves from `IsFading` to `NextFrameIn`.

## 11.58

Additive; two behaviour fixes to the resizable table header (#212).

- A divider drag that trades width between two columns, each with a width of its own, holds the widened
  side to its `TableColumn.MaxWidth`, so it never passes the room the page has and drops; the narrowed
  side gives up no more than that.
- `TableHeader` gives no grip to a divider beside a collapsed column (one the last arrange did not draw,
  as a `CollapseBelow` drops pilot's `ListTable` grip cell). `TableColumnWidths.CanDrag` is false for it
  and `Begin` returns null, so a stale grip cannot drag a hidden column back. A header not yet arranged
  keeps all its grips. No public constructor changes. pilot#1000 bumps its pin to this release.

## 11.57

Additive, with one behaviour change in what a table divider resizes. Three new init-only properties (`TableColumn.MaxWidth`, `TableColumn.Resizable`, `Node.OnArranged`), one new
public method (`TableColumnWidths.CanDrag`) and an init-only `TableColumnWidths.Saved.Pinned`; no record
primary constructor changed.

- **A table divider follows the pointer.** Two neighbouring columns that each have a width of their own (fixed, or a capped
  star) trade it across the divider between them. Before, only two fixed columns traded; beside a capped star the divider
  resized the fixed side alone, and where that column kept the edge under the pointer the divider stood still and the
  column's far edge moved. Beside the star that takes the slack only the other side is resized, as before.
- **The trade is of what is drawn.** A capped star in a table narrower than the sum of the caps is drawn below its cap, so a
  drag starts from the width it is drawn at, and the divider follows the pointer at any table width, until a column reaches its
  minimum (a column drawn below its minimum is not forced up to it, and a drag never widens the column it narrows). A star a
  drag widens is pinned at its width for the session. `Node.OnArranged` (new, init-only: told the node's arranged width in
  design units) is how the header's grip row reports the drawn widths. A divider beside the slack star in so narrow a table
  moves by the star's share, since the capped stars share the slack with it.
- **No grip beside a `Sizing.Auto` column** either (it is neither a width of its own nor the slack): before, the fixed
  neighbour was resized alone, which pushed the Auto column along. A drag there is no longer offered.
- **A capped star column can be dragged**: the drag moves its cap (`Sizing.Max`), and `TableColumnWidths.SizingOf`, `Save` and
  `Restore` carry it as they carry a fixed column's width.
- **`TableColumnWidths.CanDrag(columns, divider)`**. A divider that would resize nothing (between two slack stars, or beside a
  column that is not resizable) is now a plain gap in the header: no hit region, no resize cursor.
- **`TableColumn.MaxWidth`**: the widest a drag beside the slack star makes the column, for a consumer that drops a column once
  it cannot have its width.
- **`TableColumn.Resizable`** (default true): false for a column whose width is not the reader's to choose, such as a column
  of buttons. No divider resizes it.

## 11.56

Additive. The I-beam shows where a press starts a text selection, and a press reaches further beside the text. A new default
member on an interface and one new method; no record primary constructor changed.

- **`ITextSelectionHost.SelectionStartsAt(x, y)`** (a default member, so an existing implementer still builds) and
  **`TextSelection<TSurface>.StartsAt`**: whether a press at the point would start a selection, the same test `HandleInput` makes
  (on a selectable run, or in the reach beside one).
- **`InputRouter.CursorAt`** returns `CursorKind.Text` over selectable text and in the reach of a press beside it, where nothing that
  acts on a press (a button, link, field, menu) is under the point; at rest a region that states a cursor keeps it. While a selection
  drag is in flight it holds the I-beam wherever the pointer goes, as a captured drag holds its cursor.
- **The beside reach grows from 1.5 letters (minimum 6 px) to 5 letters (minimum 24 px)**, measured from the run's rect. Consumers
  pinning `11.55.*` need a pin bump to get it.
- **Fix: a tap on a row-snapped `ListScrollController` selects the row drawn under it.** A snapped list keeps the wheel's fractional
  carry but draws whole rows with no sub-row shift, and the tap added that shift back, so after a trackpad or browser wheel left a
  fraction behind, a press in the lower part of a row selected the row below it.

## 11.55

SharpAstro.Fonts 1.17, and the `.sdfg` glyph cache moves to format 8 so the glyphs it fixes are drawn again.

- **SharpAstro.Fonts 1.16 → 1.17.** CFF glyphs that use flex now draw (they were displaced past the flex: a Manning
  book's NewBaskerville came out as smears), accented composites draw (a German subset's ä, ö and ü were blank), and a
  bare CFF's built-in encoding is read (a TeX math subset with no PDF `/Encoding` drew `bardbl` for every bullet and
  nothing for `(`, `=` or `∈`).
- **`SdfGlyphDiskCache` format 7 → 8.** Fields stored before 1.17 are wrong for those glyphs (CFF flex, Type 2 and Type 1 `seac`
  composites, and any glyph a bare CFF's built-in encoding now selects differently), and a file keeps serving what it holds; a version mismatch truncates and rewrites it, so each glyph is rasterized once more.

## 11.54

Additive. A grouped tree table: groups nested to any depth over table columns, the tree keyboard, and folds that survive a
refresh and a restart. Upstreamed from pilot's Pull requests page, and meant for tianwen as well. Two new source files,
nothing existing edited, no record primary constructor changed.

- **`GroupedTreeNode<TGroup, TRow>`** (`GroupedTreeGroup`, `GroupedTreeLeaf`): the consumer's tree, handed over each refresh.
  `GroupedTreeNode<TGroup, TRow>.Group(key, payload, children)` and `.Leaf(key, payload)` build it without restating both
  type arguments. Every item has a stable string key, unique among the items visible at once; the widget never reorders, so
  sorting is applied to each group's children before the tree is handed over.
- **`GroupedTreeState`**: the part that outlives the tree, held by key and never by object, so a tree rebuilt from fresh
  objects keeps its folds and its selection. `Flatten` gives the visible rows (`GroupedTreeRow<TGroup, TRow>`, with its
  `GroupedTreeRowKind`, `Depth`, `HasChildren`, `IsExpanded` and `ParentIndex`) depth first in the consumer's order.
  Groups are open unless folded, so a group that appears later is open. `SelectedKey` follows its item across a refresh, a
  re-sort and a fold, and when the item is gone `Reselect` moves it to the nearest row that survived (the folded group
  that hides it, a sibling, the parent). `SyncCursor` puts an open `ListCursor` on that row every frame.
- **The tree keyboard**: `HandleTableKey(key, widget.HandleListKey(key, mods), cursor, listId, rows, onActivate)` is the
  whole key line. The list keeps Up, Down and Enter on a painted row and the selection follows its cursor; the state adds
  Right (unfold, or onto the first child), Left (fold, or to the parent) and Enter on a group (toggle). `HandleKey` is the same
  rule without the cursor, for a host that has its own.
- **Folds a consumer can persist**: `Save()` returns a `GroupedTreeState.Saved` record (the folded keys, sorted, so an
  unchanged state saves the same bytes) and `Restore` / `GroupedTreeState.From` are its inverse. Only folds are
  recorded, and keys of groups not in the tree right now are kept, so filtering a group away does not unfold it. `Changed`
  is raised on every fold change, which is the host's cue to ask for a frame and save.
- **`Builder.GroupedTreeTable`** (with `GroupedTreeTableStyle`): one `TableHeader` over a span of `TableColumn`, then a
  `VirtualList` of the visible rows, so only the window is built whatever the row count. A leaf is a `TableRow` in the same
  columns, style and dragged widths as the header; a group header is a `TreeRow` that spans the whole row, with the
  consumer's own content (name, counts, actions) after the caret. Every row is row `i` of one list id, so the click, the
  cursor and the lit row are one list; a press on a header selects it and toggles its fold, a double-click on a leaf and Enter
  are `onActivate`. `GroupedTreeTableStyle` fills the selected row and the row under the cursor, with an optional band
  behind group headers.

A table that never calls any of this sees no change.

## 11.53

Additive. The round-1 review notes on `CanvasViewport` (#198), which landed after 11.52 was published.

- **`Changed` on pan begin and end**: `CanvasViewport.Changed` is now raised when `IsPanning` flips (and when `SpaceHeld`
  flips), so a host that repaints on `Changed` shows the move cursor on the event that changes it rather than one event
  late. `BeginPan` and `EndPan` raise it only when they change `IsPanning`: beginning again during a drag re-anchors it and
  ending with no drag in flight raise nothing.
- **A second pan button during a pan** takes the drag over (as in pilot's `MapViewport`): it re-anchors at that press, and
  only the second button's release ends the pan, so releasing the first button first leaves it running. This was the
  behaviour already; it is now documented on `HandleInput` and pinned by a test.
- **`MaxFitScale` is not clamped to `MaxZoom`**: a fit can exceed the zoom ceiling when `MaxFitScale` is set above it, and
  the next zoom snaps it back into range. Behaviour unchanged (pilot's `MapViewport` does the same); stated in the doc
  comment of both properties.
- **`InputEvent.Pinch.Scale`** is documented as the factor since the previous pinch event (what the SdlVulkan emitter
  sends and what `HandleInput` applies), not an absolute scale from the pinch's start. A doc correction; no behaviour change.

## 11.52

- **`CanvasViewport` (#176)**: a public, reusable zoom, pan and fit viewport for canvases of design units, pilot's
  `MapViewport` generalised. It sits BESIDE `PanZoomController` (composing one privately for the drag and cursor-anchored
  zoom primitives) rather than extending it: the controller leaves the fit to the renderer, whereas the viewport owns the
  content size and so computes the fit, the keep-in-view clamp and the design/view mapping.
- **`HandleInput`**: the canvas gestures as one handler taking an `InputEvent` and the viewport's rect on the surface (and
  an optional design scale). Ctrl+wheel zooms about the pointer, plain and Shift wheel pan, pinch zooms, Middle (or Space+Left,
  or a host-chosen Left) drags to pan and only the same button's release ends it, and Ctrl+Plus/Minus/0/1 and the arrow keys
  zoom, fit and pan. `IsPanning` and `SpaceHeld` let a host show the move cursor.
- **`ZoomByWheel`** on `PanZoomController` and `CanvasViewport`: the factor is `ZoomStep^delta`, so a touchpad's small
  deltas zoom a fraction of a notch and a delta of 1 matches the old step. `ZoomAtCursor` is unchanged.
- Additive. pilot's `MapViewport` can now be replaced by `CanvasViewport` (a pilot flight, not this one).

## 11.51

Additive. A raster host gets drag-select, highlight and copy of `.Selectable()` text runs with no per-app code.

- **Opt in with one call.** A `PixelWidgetBase` wraps its page in `WithSelection(page)`. That lays a Fill leaf (key
  `PixelWidgetBase.SelectionKey`) over the page, which `PaintLayout` paints itself: a bar under the selected stretch and its
  glyphs redrawn on it through the widget's own `DrawText` and the fallback resolver the run was measured with. A menu or
  popover laid over the page still covers the highlight. `Selection` exposes the `TextSelection<TSurface>`; override
  `SelectionViewport` for a scrolled part, `SelectionBackground` / `SelectionForeground` or set `SelectionPalette` for colours.
- **`InputRouter` routes it.** Through the new non-generic `ITextSelectionHost` (implemented by `PixelWidgetBase`, checked with
  `is`; no `IPixelWidget` member changed). A left press selects only where the topmost painted region is plain chrome or none and
  no popover owns the pointer; a press on a button, link, field or scrollbar is theirs and starts nothing, and a press elsewhere
  clears the selection. Ctrl+C with selected text and no focused field calls `SetClipboardText` and is consumed.
- **`InputRouter.OpenSelectionMenu`** (`Action<PointerPress, string>?`, null by default): a right press over the selection
  where no region offers a menu calls it with the press and the text, so the host opens its own Copy menu. Null leaves the press
  routed as before.
- **`UiPalette.SelectionText`**: init-only glyph colour on the `Selection` fill, defaulting to `BodyText`.

A widget that never calls `WithSelection` sees no change.

## 11.50

Layout: a scrolled list lays out only what can be seen, and a subtree's measure is kept across frames (#170).
Measured on pilot's chat page (300 entries) a frame made about 50,000 `MeasureText` calls and arranged every
row, the ones scrolled out of view included. Two changes, which work together.

A subtree's measure is kept across frames. `IMeasureContext.MeasureKey` is a new default interface member: a
value naming everything the context's measures depend on (metrics, scale, font, fallback). The engine keeps a
pure subtree's measure, keyed by node reference, available size and that key, in a `ConditionalWeakTable`, so
an entry dies with its node and a host that reuses a heavy subtree between frames (pilot keeps each reply's
Markdown document) measures it once. A subtree holding a `TextEditor` or `TextInput` is never kept, because it
measures mutable state. `PixelMeasureContext` supplies a key (renderer, font path, both scales, line height
factor, fallback and emoji font). A context that supplies none, which is the default (`null`), keeps nothing
across calls, as before; one that does must change its key whenever the measure of any text would, or a stale
size is served. Whatever the key, within one `Measure` or `Arrange` call no child is measured twice at the same
available size, which also ends the repeated measure of nested stacks.

A scrolled stack arranges only the children in or near its viewport. A child of a `WithScroll` stack is
arranged only when it touches the viewport widened by one viewport's extent on each side; the others are
stepped over by their resolved main extent. So the controller's extent (`TotalAtoms`), `LineExtentPx` and
`ContentInsetPx` still count every row and come out as before, and every row that is arranged sits where it
did. **`Arrange` no longer returns the children of a scrolled stack that are far outside its viewport, nor
anything beneath them**, so a consumer that looked one up in the arranged list must not: take the position
from the controller or from the row heights it already has. The painter never drew or registered such a row.

The margin is what keeps the keyboard working. A row the painter clips is still a row of its list that the
arrows can step onto, and `MoveListCursor` steps to the nearest arranged row, so the step off the last row in
view lands on the next one and the reveal scrolls it in. When the cursor's row has been scrolled away by more
than a viewport, the next arrow lands on the nearest arranged row in that direction, not on the row beside
the old one.

On a 300-row list of padded rows with wrapping text (`LayoutScrollCullTests`) a frame arranges 13 to 19 rows
and about 500 of 11,000 nodes, at the top, the middle and the end, and a second frame with a keyed context
makes no `MeasureText` call. Additive: no constructor or `Deconstruct` changed arity.

## 11.49

A scrolled stack can scroll to its end again (#192, a regression of 11.46). The second arrange pass added in
11.46 resolves the rows at the extent less the bar column, which makes them taller and so raises the
controller's `MaxOffset`; but the first pass's `SetExtent` had already clamped the offset to its shorter
`MaxOffset`, and nothing put it back. A list scrolled to its end was pulled short of it on the next frame,
so the last lines of the content could not be reached. The engine now remembers the offset the controller
held on entry and restores it, through an internal member that raises no `Changed`, before the second pass's
`SetExtent`, which clamps it to the final `MaxOffset`. A `ScrollAnchor.Bottom` stack still starts at, and
follows, its final end. No public API changes.

## 11.48

Slug glyph encoder (#188), the CPU half of Slug text drawing. `SlugGlyphEncoder` is an `IGlyphSink` that turns
an outline into a `SlugGlyphBlob`: one versioned run of 32-bit integers a GPU backend uploads as it is, plus
the glyph's em-space bounds. Lines become degenerate quadratics, cubics (CFF, Type 1) are split in halves
until one quadratic stands in for each within a tolerance in em units (default 1/2048), points are snapped to
a quarter font unit, and at most 16 horizontal and 16 vertical bands are computed from the SNAPPED points,
so a curve that rounding moves across a band edge is not missed (HarfBuzz #6132). Each band keeps two curve
lists, ascending by min and descending by max along the ray, plus a split, for the shader's early-out.
`SlugGlyphEncoder.TryEncode` draws a glyph straight from `ManagedFontRasterizer.TryDrawGlyphOutline` (an SFNT
by glyph id, a Type 1 by name); `SlugGlyphBlob.IsReadable` lets a disk cache reject an old format version.
The layout is documented word by word on `SlugGlyphBlob`. Nothing existing changes.

The test project carries a CPU port of the Slug shader's coverage function (`SlugCoverageOracle`) that reads
only the blob, so it exercises the layout the shader will read. It is held to the analytic area of a disc and
to a supersampled nonzero-winding rasterisation of the original outline for glyphs with a counter (DejaVu
Sans and Computer Modern `o`, the latter all cubics) and a self-overlapping contour: pixels clear of an edge
are exactly 1 or 0, a counter is 0 and a doubly wound overlap is 1, and the split's list, either list
forced, and no bands at all give the same coverage. Edge pixels differ from true area by up to 0.12 on
smooth outlines and 0.20 at sharp corners, which is Slug's own approximation (two rays through the pixel
centre), not the encoder's. Encoding costs about 35 us a glyph for DejaVu Sans (1 to 2 us a curve) with a
mean blob of 1.9 kB.

## 11.47

A tooltip wraps its text and a wrapping child is measured at the width it gets (#157). Before, `Engine.Measure`
measured a node's intrinsic at the whole available width and only afterwards applied a Fixed width or a Max
cap, so a fixed-width `VStack` of `WrapH` paragraphs, or any wrapping child of an `Anchored`, counted the
lines it would take at window width and its box was too short: the last lines hung out under it. A node is now
measured at the width it will be arranged in, and `Node.Anchored.MaxWidth` (init-only, design units, 0 means
no cap) caps the width an anchored child is measured and arranged at. `TooltipStyle.MaxWidth` (init-only,
default 420, 0 means no cap) is the text width a tooltip wraps at: `Builder.Tooltip(TooltipRequest, TooltipStyle)`
breaks a long text at words and a long word (a path) after its separators, keeping explicit newlines as lines,
and `Builder.Tooltip(anchor, content, style, side)` caps its box at that width plus the padding and border.
Additive. A consumer's own TooltipLayer workaround for the short box, and its LayoutDrivenTests allowance
for it, can come out. A tooltip's text collapses runs of spaces and tabs and drops leading whitespace (prose, not
preformatted), and a single run longer than `MaxWidth` with none of the separator characters (a hash) still
overflows the capped box. Against an anchor to the left or right, the room on that side is the width a child
is measured at, not a cap: with no usable room the child keeps its width and is clamped on screen as before.

## 11.46

A wrapping row in a scrolled stack no longer overlaps the next row when the scrollbar shows (regression
in 11.44). 11.44 reserved the bar column when arranging a `WithScroll` stack's rows but still measured
them at the full width, so a `WrapH` or Markdown row that fit on N lines at the full width took more
beside the bar: its extra lines were drawn over the next row, and the scroll extent came out short by as
much, cutting off the last row. When the bar shows, the rows are now resolved again at the reserved
width, and the controller scrolls over that total. The second pass can only make rows taller, so the bar
still shows after it and nothing flips between frames. A stack that fits, or whose controller is
`ScrollBarMode.None`, takes one pass as before.

## 11.45

Layout: a wrap capped by `WithMaxLines` can end its last kept line with an ellipsis when the cap drops
children (#155). `Wrap.Ellipsis` (init-only) turns it on and `WithMaxLines(int, bool)` is the new overload
that sets it, so `WithMaxLines(n, ellipsis: true)` is the whole opt-in. The ellipsis fits within the wrap's
width and behaves the same on pixel and cell measure contexts. `ArrangedNode.Truncated` (init-only) reports
that an arranged wrap was cut, so a host adds hover text only when there is something hidden. The case is
pilot's For-you cards, whose text is capped to a few lines and needs both.

The default is unchanged: it is opt-in because a capped toolbar of text buttons must not get an ellipsis
appended to its last visible button. Nothing is a binary break: the new members are init-only properties
and a new overload, and no constructor or `Deconstruct` changed arity (`InputEventCompatibilityTests` still
passes).

## 11.44

A scrolled stack reserves its scrollbar column (#161). A VStack or HStack declared `WithScroll` now
arranges its children within the controller's content area (the viewport less the bar column, when the
bar shows), as the virtual list does, so a Star-width row or a right-aligned leaf no longer ends under
the bar. A stack that fits, or whose controller is `ScrollBarMode.None`, arranges as before, and trailing
padding at least as wide as the bar needs no further reserve. Rows are still measured at the full cross
extent and arranged at the narrower one. pilot can drop `TranscriptEntryView.ScrollGutter`.

## 11.43

- `PaletteColors.Backing` (DIR.Lib #182): an opt-in opaque backing drawn under the whole `FloatingPalette`
  panel (grip and rows) at its own alpha, not faded, so content panning beneath it (a map's labels under a
  LAYERS menu) is not drawn through it. The idle fade still dims the panel's own colours on top. It is an
  init-only property, so the primary constructor is unchanged; null keeps today's translucent panel. The
  panel's arranged rect and click regions are the same with or without it. Pilot sets it and drops its
  'flights canvas' allow-list entry in `src/Pilot.Gui.Tests/TextOverlapAllowList.cs`.

## 11.42

Inspector: a timed-out multi-pump operation no longer holds its slot (#178). Before, a screenshot (or any
stepped verb) that never finished timed out only on the client side; the core kept it in its slot, so every
later operation of that kind was refused "already in progress" until the app restarted.
`DebugInspectorCore.Pump` now owns the deadline: an exclusive or background operation still running past its
`Timeout`, counted from when it started, is cancelled, its slot cleared and its command failed with
"'<method>' did not finish within Ns". An operation implementing `IDisposable` is disposed when cancelled
(`IDebugInspectorOperation` gains no member, so compiled operations keep working). The socket client waits a
short grace past the deadline so the pump's error is the one it sees, and a command whose client has given up
is reaped by the pump as well. New `TimeProvider` property (default `TimeProvider.System`) lets tests step time.

## 11.41

SharpAstro.Fonts and SharpAstro.Fonts.Shaping 1.16: an OpenType font that carries a CFF but no `head` or
`maxp` table now loads, with both derived from the CFF, as a bare CFF program already did. PDF producers
embed such wrappers (only `CFF ` and `cmap`) as a simple font's `/FontFile3 /OpenType` program, and
`ManagedFontRasterizer.RegisterFontFromMemory` refused every one, so its text drew in a substitute face as
unrelated characters. A TrueType font without those tables is still refused.

## 11.40

Additive: a second package, **DIR.Lib.Debug**, the same library built Debug, at the same version as
DIR.Lib and pushed with it.

A published DIR.Lib is built Release, so every `#if DEBUG` type in it (`DIR.Lib.Diagnostics`, the debug
inspector) is absent. A Debug consumer that restored it failed with `CS0234`, and on a plane, where no
sibling sources are found, that was the only package it could get. DIR.Lib.Debug carries those types. A
consumer switches with a Configuration-conditioned reference:

```xml
<ItemGroup Condition="'$(Configuration)' == 'Debug'">
  <PackageReference Include="DIR.Lib.Debug" Version="11.40.*" />
</ItemGroup>
<ItemGroup Condition="'$(Configuration)' != 'Debug'">
  <PackageReference Include="DIR.Lib" Version="11.40.*" />
</ItemGroup>
```

Visual Studio needs a restore after switching configuration. CI packs the twin
(`-p:DebugTwin=true`) and builds `tools/debug-twin-check` against it.

## 11.39

Back and Forward, the part every window shares: the history, the one rule that turns input into them, and the strip.

- **`NavigationHistory<TPlace>`**: bounded back and forward stacks over any place the host defines. `Push(from)` records the
  place a move leaves and drops the places forward of it; `Back(current, out place)` and `Forward(current, out place)` trade
  the current place for the one they return to (`[MaybeNullWhen(false)]`, so a value place whose default is real is not
  mistaken for nowhere). The oldest place falls off at `Capacity` (default 100).
- **`NavigationInput.Classify(InputEvent)`** returns a `NavigationCommand`: Alt+Left and the mouse's back button going down are
  `Back`, Alt+Right and the forward button are `Forward`, the release of either button is `Swallow` (the press already acted),
  and anything else is `None`. Alt means Alt alone, so Ctrl+Alt+Left and Shift+Alt+Left are the host's.
- **`Layout.Builder.NavigationStrip(canGoBack, canGoForward, onBack, onForward, colors)`**: two cells sharing the width, each a
  pointer-cursor `ButtonHit` (`nav:back`, `nav:forward`) with the tooltip `Back (Alt+Left)` / `Forward (Alt+Right)`. A cell with
  nowhere to go is `.Disabled` (dimmed, press swallowed, tooltip kept); an enabled one has a hover fill. The colours come from a
  `NavigationStripColors` the host fills from its palette. The marks are `IconKind.CaretLeft` / `CaretRight`, the family's step
  back and forward, not an arrow rune in a text run: there is no arrow icon with a tail.

**Fix, in an 11.39 patch: a stack measures each child's cross extent at the main extent it will be given.** A row of a
fixed label, a wrapping text and a fixed time measured the text's height at the row's whole width, fewer lines than it
took in its column, so a list of such rows drew each long text's last line over the row below (pilot's chat). The
arrange's own measure of an Auto cross child had the same fault. `LayoutStackMeasureTests` holds both.

## 11.38

**A multi-line text editor beside the single-line field (#164).** Additive: nothing that takes a `TextInputState`
changes, and `HitResult.TextInputHit` keeps its one constructor. Its consumers are pilot's Ideas pane
(SharpAstro/pilot#381) and tianwen's notes fields, which had a one-line box or a hand-rolled one to choose between.

- **`TextEditorState`** is a `TextInputState` subclass (so focus, Tab order, the clipboard and the commit/cancel/changed
  callbacks apply unchanged): text with line breaks, caret and selection over grapheme clusters, logical-line motions,
  Enter inserts a line break and `CommitChord` (Ctrl+Enter) commits, paste keeps line breaks, undo/redo. Soft wrap
  (`TextEditorLayout`) breaks at word boundaries, then after `/ \ . - _ :`, and only then mid-word, so a long path wraps
  at a segment instead of running off the box; Up/Down/Home/End/PageUp/PageDown follow the visual lines.
- **`TextEditorRenderer.Render`** draws it on any `Renderer<TSurface>` (GPU and `RgbaImageRenderer` alike) in the colours of
  `TextInputColors`: box, wrapped lines clipped to it, the selection across lines, the caret, the wrapped placeholder while
  empty and unfocused, the IME preedit at the caret, and a thin scroll thumb while the text overflows. The padding is
  `TextInputRenderer`'s, so an editor lines up with the field above it.
- **`Builder.TextEditor(state, fontSize, minLines, maxLines, colors, widthSample, focusOnOpen)`** declares it in a tree.
  The engine sizes the box to the wrapped line count within `MinLines`/`MaxLines` (which live on the state): it grows as
  the reader types, then scrolls with the caret kept in view. An empty box measures its placeholder, so focusing it does
  not move its bottom edge.
- **Pointer.** `HitResult.TextEditorHit` (state + `TextEditorGeometry`, with the y a field never needed) is registered by
  the painter, and `InputRouter` resolves a press through the wrapped layout and the scroll: click, shift-click, drag,
  double-click (word) and triple-click (the logical line, `TextEditorState.SelectLineAt`; a field's still selects all).
  Editors count in Tab cycling, `BlurIfUnpainted` and `FocusOnOpen`. The wheel over an overflowing editor scrolls it, and
  over a box that fits it passes through to the pane behind.
- **`TextInputKey`** gains, appended so no value moves: `Up`, `Down`, `PageUp`, `PageDown`, `DocumentStart`,
  `DocumentEnd`, `Undo`, `Redo` and `Commit`. A single-line field is never offered them: its Ctrl+Enter and Ctrl+Home/End
  read as the Enter, Home and End they were.
- `LayoutDamage` gets a `ContentShape.TextEditor` signature carrying text, caret, selection, focus and scroll.
- Not yet on Console.Lib's cell painter: a `Builder.TextEditor` leaf measures there but paints nothing until that
  surface learns it.

Baselines for the paint (`text_editor_{empty,selection,scrolled}_{light,dark}_{200,600}.png`) pin it at a narrow and a wide
width in both palettes.

## 11.37

SharpAstro.Fonts moves from 1.13 to 1.15, which brings SharpAstro.Png 3.23.
SharpAstro.Fonts.Shaping moves with it, to 1.15, since the two always ship the same number.

- **A colour-emoji glyph stored as a sub-byte PNG now draws.** Noto Color Emoji's U+1F6D1 is a 4-bit indexed PNG.
  The old SharpAstro.Png could not decode it, so `ManagedFontRasterizer.Render` had no colour bitmap and fell back to
  the outline.
- **A glyph with no outline draws as nothing, not an exception.** The outline render of a bitmap-only font (CBDT and
  nothing else) threw `NotSupportedException`, which took down the whole frame (pilot's GUI on Linux, 2026-10-25).
  SharpAstro.Fonts 1.15 renders it empty.

## 11.36

**A `WithScroll` stack's interactive scrollbar takes thumb drags and track clicks (#150).** `ListScrollController.HandleInput`
always did the thumb drag and the track paging, but for a layout-declared scroll `InputRouter` forwarded only the wheel
(through `ScrollTargetAt`), so a press on the bar, the moves and the release never reached the controller: the bar was drawn
and dead, unless a widget forwarded input by hand. The painter now registers the bar's column as a press region over the
rows (after them, so it wins the hit test) for a controller whose `Mode` is `ScrollBarMode.Interactive` and which overflows,
and a press there returns a `DragCapture` that feeds the press, each move and the release to `HandleInput`: the thumb drags
proportionally, goes on dragging past the bar's edge, and a click on the track pages by a viewport. `Decorative` and `None`
register nothing, so the row under the bar keeps the press. Additive: `ListScrollController.InteractiveScrollBarRect` (the
column, or null) and `BeginScrollBarPress(PointerPress)` (the press entry, null when it missed). Pinned by
`LayoutScrollBarDragTests`.

## 11.35

**A wheel notch over a scroll stack never moves more than a third of its viewport.** The layout engine states the
controller's `LineExtentPx` (what one step of `WheelStepAtoms` moves) as the mean pitch of the stack's rows, which for a
stack with one tall child (an `Overlay`, a `Wrap`) is the whole content: a notch moved `WheelStepAtoms` times the content
and one click jumped from the top to the bottom (#146). The engine now caps that pitch at the viewport's main extent /
(`WheelStepAtoms` * 3), so such a stack scrolls by readable lines, while a list of ordinary rows, whose pitch is well
under the cap, is unchanged. A viewport shorter than three notch-sized rows now scrolls less than `WheelStepAtoms` rows a
notch, since three rows would exceed a third of it. Pinned by
`LayoutScrollTests.ANotchOverOneTallChildNeverMovesMoreThanAThirdOfTheViewport` and
`AListOfOrdinaryRowsInATallViewportStillMovesThreeRowsANotch`.

## 11.34

**A table's columns can be resized by dragging the divider between two titles (#144).** `TableHeader` / `TableRow` gave
every consumer a header and rows that agree on their widths, and no way for the reader to change them. The widths now
live in a new consumer-kept `TableColumnWidths`, handed to both through new overloads
(`TableHeader(columns, sort, onSort, style, widths, scale, fontSize, hitPrefix)` and `TableRow(columns, cells, style,
widths)`), so a title and its values read one number. The header lays a second row of empty cells and gap-wide dividers
over itself, so each divider registers after the cells and wins its few units: a `Pressable` with a `DragCapture` and
`CursorKind.ResizeEW`, named `"{hitPrefix}divider:{i}"`. The drag is relative to the press, converted to design units by the
`DesignScale`, and applied to the widths AT the press on every move, so it does not accumulate. Between two fixed columns
one grows by what the other loses; beside a star column only the fixed side moves and the star stays the one that takes the
slack; neither fixed column goes below its minimum (`TableColumnWidths.DefaultMinWidth`, or an init-only
`TableColumn.MinWidth`). The rule is the pure `TableColumnWidths.Resolve`. `Save()` / `Restore()` / `From()` carry the widths
as the plain record `TableColumnWidths.Saved`, tolerant of a column count that changed since it was saved. A style with no
`Gap` has no room for a divider and gets none.

**A double-click on a divider fits the column on its left.** `TableColumnWidths.FitWidth` (`Func<int, float?>`, settable, null by
default) is the consumer's answer to "how wide must column `i` be to show its widest cell"; the consumer knows its rows and the
header does not, so it must be cheap (typically a cached widest value). The divider declares the fit as its `DoubleClickable`, and
its press handler declines a second press while a fit applies, so the router gives that press to the double-click and the first
press still drags. Only the fixed column on the left is sized, to `max(minimum, FitWidth(i))`: its neighbour keeps its width and a
star takes the difference. A star column is never fitted (it would turn fixed), so the divider on its right does nothing and drags
as before; with no callback, or an answer of null, a double-click changes nothing. Pinned by
`DoubleClickingADivider_FitsTheFixedColumnOnItsLeft_HeaderAndRowsTogether`, `ADoubleClickFit_NeverGoesBelowTheMinimum_AndIgnoresAnUnknownAnswer`,
`WithoutAFitCallback_ADoubleClickChangesNothing_AndTheSecondPressStillDrags` and
`ADoubleClickOnTheDividerRightOfAStarColumn_NeverTurnsTheStarFixed_AndTheDragStillWorks`.

**Additive.** The old `TableHeader` and `TableRow` overloads keep their signatures and render exactly as before; a table
built without a widths object is unchanged, and `TableColumn` gains an init-only property, not a constructor parameter.
Pinned by `LayoutDataViewsTests`: `DraggingTheDividerBetweenTwoFixedColumns_WidensOneAndNarrowsItsNeighbour_HeaderAndRowsTogether`,
`TheDragIsMeasuredFromThePress_NotAccumulatedAcrossMoves`, `TheDragIsConvertedToDesignUnits_ByTheScale`,
`DraggingBesideAStarColumn_KeepsTheStarAStar_AndResizesOnlyTheFixedNeighbour`,
`NoColumnGoesBelowItsMinimum_HoweverFarTheDragGoes`, `TheDividerShowsTheResizeCursor_AndTheDragKeepsIt`,
`WidthsSavedToARecordAndRestoredIntoANewObject_LayOutTheSame` and `TheOldTableHeaderAndTableRowSignaturesStillExist`.

## 11.33

**The mouse's side buttons: `MouseButton.Back` and `MouseButton.Forward`, which never click a region.** The enum stopped
at Right, so a host had no way to say "back" or "forward", and the router never looked at the button anyway (only
Right + `OnContextMenu`), so whatever button arrived clicked whatever the pointer rested on. `Back = 3` and `Forward = 4`
(SDL's X1/X2, the browser's buttons 3/4) are new values; Left, Middle, Right and None keep theirs. `InputRouter` now sends
a side press and a side release straight to `Unhandled`, where the app navigates: no region dispatch (`OnClick`,
`OnDoubleClick`, `OnPress`, `Opens`, a field press), no drag capture, no field blur, and a side release never ends a drag
another button began. Additive -- enum values only, no constructor or signature change. SdlVulkan.Renderer maps X1/X2 onto
these in its own issue. Pinned by `InputEventCompatibilityTests.MouseButtonNoneDidNotTakeZeroFromLeft` and the
side-button tests in `InputRouterTests`.

## 11.32

**Nothing under an open popover shows its cursor through it.** A region stating no cursor is transparent to the cursor
lookup, and a popover's backdrop stated none, so whatever lay under the popover answered for it: a slider under the
viewer's toolbar menu showed its own cursor over the menu. The backdrop of `Layout.Builder.Popover` (and so of every
`Dropdown`) now states the ordinary arrow (`CursorKind.Default`); the popover's content registers after it, so its own
cursors still win. Pinned by `PopoverPointerClaimTests.NothingUnderAnOpenPopoverShowsItsCursorThroughIt`.

## 11.31

**Under an open popover only its own content lights.** The pointer claim (11.14) was read as "no claim, or the pointer
inside the claim", which is true for every node under that point, so whatever lay under the popover lit where the
pointer was over it: a file row under a toolbar menu lit, and the viewer's revealed full name for it, painted last, covered
the menu's item. A declared node now lights under a claim only when it is painted inside the claimant's content
(`BgHover`), and `PointerHovers` / `HoverAllowedAt`, which hand-painted chrome asks and which is never a popover's
content, answer false while a popover claims the pointer, wherever the point is. No signature changed; a consumer whose
chrome lit under a popover simply stops. Pinned by `PopoverPointerClaimTests.WithThePointerOverThePopoverOnlyItsOwnContentLights`.

## 11.30

**A Markdown document as a layout tree** (`Layout.Builder.Markdown(source, MarkdownStyle)`, or already-parsed blocks).
Headings, paragraphs, lists, fenced code, tables and thematic breaks, with `**strong**`, `*emphasis*`, `` `code` `` and
links set apart by the style's colours; a link is clickable when the style says how to open one (`OnLink`). The parser
is `DIR.Lib.Markdown`'s, the one Console.Lib's terminal renderer reads, but until now nothing turned its blocks into a
tree, so a GUI or a cell surface showing Markdown drew it as raw text. A text leaf is one line, so a paragraph is its
words in a `WrapH`, a space apart, and follows its width on every surface; a word whose parts are styled differently
(`**this**,`) is one unit, so its punctuation never wraps away. Additive.

## 11.29

**A tail-following list says whether it is following, and can be sent back to its end.** `ListScrollController.IsFollowingEnd`
is true for a `ScrollAnchor.Bottom` list while it is pinned to its tail, false once the reader scrolls up into history;
`ScrollToEnd()` scrolls to the end and pins it again, so the next appended rows are followed. A log's "jump to end" is
both together: shown while `IsFollowingEnd` is false, `ScrollToEnd()` when pressed. Before, the pin was private, so a
host could only guess it from `Offset` against `MaxOffset`, and getting it back meant replacing the controller (a new
one pins on its first extent). Additive.

## 11.28

**A floating palette can declare its own gestures** (`FloatingPalette.Build` taking a `DesignScale`), so a host routes nothing
by hand. The grip is `Pressable`: the press begins the drag where it landed and returns a `DragCapture`, so the moves and
the release reach the palette through the host's `InputRouter` and never through its own pointer handlers. The overload
taking `onGripPress` gave the grip a click with no position, so each host remembered the last move, called `DragTo` from
its move handler and `ReleaseGrip` from its release, and kept a palette drag from also panning what was behind it
(TianWen's sky map did all three, in two hosts). A double press collapses by the platform's click count
(`DoubleClickable`), not by `PressGrip`'s own timing, through the new `FloatingPaletteState.BeginGripDrag` and
`ToggleCollapsed`; where `AllowCollapse` is false the second press drags like the first. And the panel claims the
pointer over its padding and the gaps between rows (a region with no handler and the arrow cursor,
`gripAction + ":Panel"`), so a press there is swallowed and a host's `HitTest` under the panel answers it; a host that
acts on every `ButtonHit` it hit-tests ignores that one.
`onChanged` asks a host for a frame; `onReleased` is where a docking host snaps (`SnapOnRelease`). Additive: the
`onGripPress` overload and `PressGrip` are unchanged.

## 11.27

**`RgbaImage(width, height, pixels)` wraps an existing RGBA8 buffer without copying it.** The image takes ownership
of the array, which must be exactly `width * height * 4` bytes. It is the other half of SharpAstro.Png 3.17's
`PngImageDecoder.TryDecodeRgba8`: a decoded PNG becomes an `RgbaImage` with no extra buffer, so consumers stop
hand-rolling `TryReadInfo` + `new RgbaImage(w, h)` + `TryDecodeIntoRgba8` (SharpAstro/Codecs#32). DIR.Lib stays
codec-agnostic: the constructor takes bytes, never a PNG. Additive; no caller changes.

## 11.26

The rest of flight CL2's math work. It changes rendered math, so it is a minor of its own: Console.Lib 5.9 pins
`11.25.*`, and its golden pins raster bytes. No caller's compile breaks.

**Stretchy delimiters, radicals and big operators are the size asked for (#132).** Assemblies follow the OpenType
MATH spec: extenders repeat from zero up to the fewest that reach the request, the leftover overlap is spread across
the joins, and the parts are drawn as one outline, so there are no lighter seams. Before, STIX Two Math's radical
extender added one font unit per copy and stopped at its 64-copy cap, so every tall radical was 80 rows at 32 px and
its radicand ran out under it. `\left..\right` pairs are sized as TeX sizes them: the request is twice the content's
larger reach from the math axis, a candidate covers from TeX's shortfall (`\delimiterfactor` 901,
`\delimitershortfall` 5 pt), and both delimiters of a pair, half-open intervals included, are drawn at one height. A
font with no candidate that fits (DejaVu Sans's parentheses, brackets, braces and display integral, which were up to
4 times too tall) takes the least distorted candidate, scaled to the nearest whole-row height that fits. STIX Two
Math's baselines are unchanged apart from one matrix's parentheses.

**A root's index never touches the radical glyph (#134).** The index (`\sqrt[n]{x}`) is placed against the glyph's
own pixels at a fixed offset, so the result no longer depends on the pen's sub-pixel position, and moves by whole
pixels, up to the vinculum or left, until one clear pixel separates them. Where it moves left, the radical's box widens
to hold it, by at most 0.6 em for a two-digit index. Radicals without an index are unchanged.

**Math rasterizes 13 to 32 times faster once warm (#136, closes #118).** `RenderToRgba` drew with a fresh
rasterizer on every call, so each formula re-read and re-parsed its 808 KB font: 58% of the time a render took. It
now draws with the shared one, which keeps glyph and stretched-glyph rasters across calls in two bounded caches
(4096 glyphs and 512 stretched glyphs, at most 8 MiB each, evicted by two generations), safe to read from any thread.
There is no whole-formula cache, and every render is byte-identical to one with the caches bypassed. A formula of
the test corpus at 32 px with STIX Two Math went from 31.5 ms to 1.1 ms. The first formula in a process is about
34 ms faster too: the font is parsed once, and the regexes are source-generated instead of compiled at
startup.

## 11.25

**A routed press asks a composite's own regions before its children's.** `CompositeWidget` has always documented
that order (its own painting is chrome over its children), and `HitTest`, `HitTestCursor` and `ScrollTargetAt` keep
it, but `CollectPaintedRegions` listed the composite's own regions FIRST, and `InputRouter` walks that list from the
end, so the router asked the children first. A child's region therefore swallowed a press aimed at an overlay the
composite painted over it: TianWen's Live Session tab paints its Planetary child and then its mode dropdown, the
child's capture panel scrolls and so registers a region over its whole column, and a press on a menu row reached the
panel. `CollectPaintedRegions` now appends the children's regions in paint order and the composite's own after them,
so the router and `HitTest` agree. `PaintedRegions()` follows (children, then own, which is paint order under the
contract); Tab cycling (`GetRegisteredTextInputs`) is unchanged. The router reads that list forward for a field's
focus-on-open request, so where a composite's own focus-on-open field and a child's first appear in the same frame,
the child's now gets the keyboard. Nothing fails to compile, but a composite that
paints a child over its own content and relied on that child winning there has a port to make, with
`ChildrenUnderOwn` below: [MIGRATION.md](MIGRATION.md).

**A composite states where its own content falls among its children: `ChildrenUnderOwn`.** A protected virtual
int, defaulting to `Children.Count`: children `[0, k)` are painted under the composite's own content and `[k, Count)`
over it. Every combined query honours it (`HitTest`, `HitTestCursor`, `ScrollTargetAt`, `CollectPaintedRegions` and
`CollectPaintedNodes`), so a composite that hangs a popover child from its own bar keeps the popover on top by
stating the children painted before the bar. One split is exact per child only: a child drawn in two passes, part
under the composite's own content and part over it, is kept wholly over (0). Additive. **`CollectPaintedNodes`
follows the region order**, through the same walk: the router reads both lists from the end, for the hover
highlight and a declared shortcut as for a press. In 11.24 both lists put the composite's own first, so a press, a
lit row and a chord all resolved child-first; now all three resolve in the same order, by `ChildrenUnderOwn`.

**A scroll bar takes the host's colours.** `ListScrollController` gains `TrackColor` and `ThumbColor`, defaulting to
`DefaultTrackColor` and `DefaultThumbColor`. The layout engine draws the bar of a `.WithScroll` node itself and
passes no colour, so the controller is the one place a host can state them; TianWen's night palette, which holds
blue at zero, had a blue-grey bar on every list. A colour handed to `DrawScrollBar` still wins. Additive.

**The Markdown parse is 50 to 190 times faster (#131).** The `SharpAstro.LALR.CC` pin moves from `4.7.*` to
`4.11.*`. 4.7.0 compiled every lexer state's DFA each time a lexer was built, and a parse builds one per paragraph,
cell and math span; 4.9 and later share one compiled DFA per grammar. Real documents parse 50 to 190 times faster and
short formula documents over 80 times, with 70 to 400 times less allocation. The parsed tree is unchanged, pinned by a
golden over real documents and the math corpus.

## 11.24

Flight CL2's math and Markdown fixes, with what a real document written for VS Code's KaTeX preview needed. No
caller's compile breaks; rendered math and Markdown change on purpose.

**Sets keep their braces on both math paths (#124).** `\{`, `\}`, `\left\{`, `\right\}`, `\lbrace` and `\rbrace` lex
as braces: the box path draws a curly `BracketBox` that stretches with its content, and the Unicode path prints them.
Before, `\left\{` became a bare group and `\lbrace` printed raw. A new public helper,
`MarkdownMacros.TryPrepareMathBoxSource`, runs the box path's whole preparation, so a renderer no longer keeps its
own copy of it.

**The radical keeps whole clear rows over its radicand (#126).** The gap between the bar and the radicand is decided
at draw time in whole pixel rows, so float phase never costs a clear row and the radicand never touches the bar.

**A link label bounds its math, and no stray delimiter sends a block to the literal fallback (#125).**
`See [the $5 plan](https://x) or pay 5$ later.` renders a link and text, where it was one literal of its source, and
`[$a$](https://x)` keeps its math inside the label. This deliberately differs from Pandoc, whose bracket scan skips a
math span whole. An unmatched `[`, `]` or backtick, an unclosed link URL, `![a]` and a trailing `\` are text, and
`MarkdownInlineVisitor.Parse` never throws; a literal fallback that remains reflows its soft breaks. `\text{..}` in
math may hold a `$`.

**TeX's spacing for operator names and juxtaposition (#127).** Operator names (`\sin`, `\log`, `\lim`,
`\operatorname{X}`, and the big operators on the box path) take a thin space before an ordinary neighbour, so
`\sin x` no longer rasters as `sinx`, while `\sin(x)` stays tight. `\operatorname{X}` and `\textrm{X}` set X upright,
and `\mathbb{X}` and set-builder `\mid` render as symbols, not as their names.

**A heading, a list, a fence, a table or display math interrupts a paragraph (#129)**, as CommonMark and GFM set
them and as GitHub and VS Code render them. Blocks used to split at blank lines only, so a heading written straight
under a paragraph line folded into it (17 headings in one real document). A list item takes its lines by its marker's
content column and is parsed like a document, so it may open with a heading, a fence or a nested list.

**`\text`, accents, primes, named pairs and lone operators on both math paths (#130).** The box path accepts `\text`;
accents (`\hat`, `\bar`, `\vec` and the rest) are drawn over their base by the OpenType MATH rule; `f'(x)` lexes;
`\lfloor`, `\lceil` and `\langle` pair with their partners and stretch, with or without `\left` and `\right`; `\mathbf`
is bold; and an operator with nothing on one side (`8\times`, `\to`) is drawn as KaTeX draws it. `\times` is a spaced
times sign, and a lone `*` is an asterisk operator, not a product dot.

## 11.23

**Square brackets in math: `\sqrt[n]{x}` and `[a, b]`.** The LaTeX grammar now lexes `[`, `]` and `,`, so math that
contains a bracket takes the box (raster) path instead of falling back to Unicode text. Before, any `[` made the box
path's lexer throw (`unrecognized byte 0x5B`), and `\sqrt[3]{x}` printed `√[3]x`. `\sqrt[n]{x}` builds a radical with
its index at script-script size; `[a, b]` and `\left[ \frac{1}{2} \right]` build stretchy square brackets, and mixed
pairs such as `[0, 1)` and `(0, 1]` parse; the comma is an atom with TeX's thin space after it. As in LaTeX, a `[`
right after a bare `\sqrt` can only open the index, so a bracketed radicand goes in braces, `\sqrt{[a, b]}`. On the
Unicode path an index gives `∛x`, `∜x`, `ⁿ√y` or `¹⁰√x`, and keeps the `√[a + b]x` shape where it has no superscript
form; an unbalanced bracket renders exactly as before. Of 65 bracket and comma formulas compared old against new, one
renders differently on the Unicode path: `[-1, 1]` gives `[−1,1]` instead of `[ − 1,1]`, because a `-` after `[` is
now unary, as it already was after `(`. A consumer that turns `\{` into `{` before taking the box path (Console.Lib's
box-path prep does) now gets a set such as `\{1, 2, 3\}` rastered as a group without its braces, where the comma used
to send it to the Unicode path; such a consumer has to send escaped braces (`\{ \}`, `\lbrace \rbrace`) to the Unicode
path itself.

**`MdMathInline.IsDisplay` records a display delimiter.** It is true for `$$..$$` and `\[..\]`, and false for `$..$`,
`\(..\)` and `\boxed{..}`. All of them used to build the same record, so a renderer could not tell display math that
sits inside a paragraph (Pandoc's rule: `$$..$$` is display math wherever it appears) from inline math. A fenced
display block still produces `MdMathBlock`.

**A `$` is math only by Pandoc's rule, and an unmatched math delimiter is text.** An opening `$` needs a non-space
right after it; a closing `$` needs a non-space right before it and no digit right after it. `\$` is a literal dollar,
inside math too (`So the answer is $\$42$.` renders `So the answer is $42.`), and `$$` closes only at the next `$$`,
so a lone `$` in display math is part of its body. An opener with no partner (`$`, `$$`, `\(`, `\[` or `\boxed{`)
renders as itself. Before, every `$` was a delimiter, and one left unmatched failed the inline parse, so the block
visitor built an EMPTY paragraph:

| Paragraph | 11.22 | 11.23 |
|---|---|---|
| `It costs $5 today.` | (nothing) | `It costs $5 today.` |
| `Price: 5$ only.` | (nothing) | `Price: 5$ only.` |
| `It costs $5 and $10 today.` | `It costs 5and10 today.` | `It costs $5 and $10 today.` |
| `$a$ and $$x` | (nothing) | `a and $$x` |

One departure from Pandoc: a closer inside a code span that opens after the `$` does not count, so
`` costs $5 to run `echo $PATH` `` renders as text and code instead of stranding a backtick. And a heading, paragraph,
list item's first line or table cell whose inline parse still fails now keeps its text as one `MdLiteral` rather than
vanishing (a lone `[` as in `see a[0 here`, or an unclosed backtick, blanked it before); the cost is that other markup
in that block shows as source. `MarkdownInlineVisitor.Parse` itself still returns an empty list on a failed parse. A
fuzz of 40,000 random sources against the real lexer gave no empty parse, no leaked stand-in character and no
exception. Math written with a space inside a delimiter (`$ x $`) is now text, as in Pandoc.

**The radical's vinculum continues its flag as one stroke.** The bar over a radicand started one column after the
radical glyph's flag ended, sat one row above it, and met a soft flag top (seen in mdcat over Sixel with STIX Two Math
at 32 px, and in the 96 px baselines). `SqrtBox` placed the bar from an alpha-threshold scan of the radical's bitmap,
which took the antialiased fringe for the flag's end and top; the radical is an unhinted CFF outline at a fractional
position (STIX Two Math gets no hinting), drawn beside a pixel-snapped rectangle. Now the radical alone is shifted by
a sub-pixel amount, chosen from its outline, so the flag's top edge lands on a pixel row (in an assembly only the
topmost part moves), and the bar starts at the flag's last inked column and copies, row by row, the alpha profile of
the flag's rightmost full column, so the two share their thickness and both edges. The layout reserves every row the
drawn bar touches, cut to the rows the flag's own stroke covers. Swept over 2401 points (every integer size from 8 to
40 px, 6.6 to 12 px in 0.05 px steps, 21.3 to 32 px in 0.1 px steps, and 48, 64, 72 and 96 px, for five scenes in
STIX Two Math and DejaVu Sans, plus the join cases) against 11.22's radical code with this release's italic
variables: a radical's height or depth grows by at most 1 px and shrinks by at most 2 px; from 21.3 px up a radicand
never touches the bar where it had a clear row, and loses at most one (two STIX points go from 3 clear rows to 2,
`\sqrt{\frac{a}{b}}` at 22.2 px and a nested fraction at 31.7 px); and the points where a radicand touches the bar
fall from 791 to 758 (780 to 755 below 21.3 px). Five baselines changed, all of them radicals: STIX Two Math
`sqrt-x2-plus-y2`, `sqrt-fourth-root` and `integral-formula-full`, DejaVu Sans `sqrt-fourth-root` and
`integral-formula-full`; every baseline without a radical is byte-identical. The flag's bottom edge keeps one partial
row (a vertical shift can snap only one edge), which the bar copies, and the diagonals stay antialiased.

**Variables in math italic, `\mathrm`, and upright chemistry.** On the box path a variable is now set in math italic,
as TeX sets it: `BoxBuildingVisitor` builds it as a `MathGlyphBox` with `MathStyle.Italic`, which maps each letter to
its Unicode math-alphanumeric form where the font has one (`h` to U+210E) and leaves it alone where it does not, so
DejaVu Sans, which has none, renders byte-identical to 11.22. Numbers and operator names (`\sin`) stay upright, as do
big operators, and Greek is left as the font draws it. `\mathrm{..}` is new in the grammar: on the box path its
argument stays upright, nested scripts included (`\mathrm{e^{x}}`), and on the Unicode path `\mathrm{X}` renders `X`
(where `\sin x + \mathrm{d}x` used to print the literal `\mathrmdx`). Chemistry stays upright: `Mhchem.ToLatex` now
wraps every element symbol, and every other run of letters (a state such as `(aq)`, the electron's `e`), in
`\mathrm{..}`, so `H2O` expands to `\mathrm{H}_{2}\mathrm{O}` where it gave `H_{2}O`, and a caller that reads that
string sees the new form. A LaTeX command in a `\ce` body is now copied through whole rather than read as letters,
which mends `\ce{\Gamma}`: it gives Γ instead of being cut at the element Ga. (The command's brace arguments are still
chemistry, except a `\text` argument, which is copied verbatim.) A formula parsed once still builds the same at any
size, since nothing reads the visitor's style while parsing; a test pins it.

A minor, not a major: no public API was removed or changed in shape. `MdMathInline.IsDisplay` is an init-only
property, not a constructor parameter, so the record's constructor and `Deconstruct` keep their published
three-parameter shape (a reflection test pins both). The LALR.CC-generated `Latex` class gains four public records
(`Bracket`, `Punct`, `NthRoot`, `MathRm`) and a `Visit` overload for each on the public `Latex.IVisitor<T>`, which
breaks only code that implements that interface directly; nothing in the SharpAstro org does (DIR.Lib's own
`BoxBuildingVisitor` and `LatexUnicodeVisitor` are its only implementers, and implement all four). The generator
offers no base class with defaults to inherit instead: `IVisitor<T>` is a plain interface, and its one generated
implementation, `Latex.IdentityVisitor`, is sealed. So a direct implementer stops compiling with four `CS0535` errors,
`does not implement interface member 'Latex.IVisitor<T>.Visit(Latex.Bracket)'` and the same for `Punct`, `NthRoot`
and `MathRm`, until it adds those four `Visit` methods; one compiled against 11.22 throws `TypeLoadException` against
11.23 when its type loads. Code that only hands DIR.Lib's visitors to `Latex.BuildParser` is unaffected.

## 11.22

**A content-capped Star: `Sizing.StarUpToContent(weight = 1, min = 0)`**, with the fluent `.WStarUpToContent` /
`.HStarUpToContent`. A plain Star's share is set by its weight and never by its text, so a trimming Star label was
trimmed whenever its share fell under its text, even with room in the row (TianWen's orrery strip gave a 170 px time
label about 140 px at 1.0x, and at 1.5x overflowed because the labels could only be Auto, which never shrinks;
tianwen#1584). A content-capped Star is capped at its own measured content, width sample included, and along a
Stack's axis it is served before the plain Stars: with room it sits at exactly its content and the surplus goes to
the plain Stars; in a short row the plain Stars give way first, then the content-capped ones shrink by weight toward
`min` (water-filling: one whose share exceeds its content hands the excess to the others), and their text fits
through its own `TextTrim` as before. A plain Star's `Min` is reserved before they are served; with no plain Star
the rest of the row stays unused, the rule a `Max`-capped Star already follows. It counts its content in an Auto
Stack's natural size, and across a Stack it takes its content instead of stretching. In a Dock strip, a Grid column
or a Wrap it acts as a plain Star.

A minor: `Sizing.UpToContent` is an init-only property, not a constructor parameter, so `Sizing`'s constructor and
`Deconstruct` keep their published shape, and every existing tree (no Star carries the flag) arranges exactly as it
did.

## 11.21

**The debug inspector is found through a per-user file registry, and answers LAN multicast only when asked.** A
started `DebugInspectorCore` writes one descriptor file per instance, `<pid>-<tcpPort>.json`, under
`LocalApplicationData/DIR.Lib/inspector` (`%LOCALAPPDATA%\DIR.Lib\inspector` on Windows), before `Start` returns,
keeps it current from `Pump` when the host's `DiscoveryExtras` change, and deletes it on `Dispose`; each start also
sweeps the descriptors a crash left behind. The UDP multicast responder binds `0.0.0.0:47892`, and Windows Firewall
prompted for that once per executable path, so every DEBUG build at a new path (each git worktree) asked again. It
now starts only for `DebugInspectorDiscovery.Lan`: from the new `Start(host, DebugInspectorDiscovery)` overload, or,
without a consumer release, with `DIR_LIB_INSPECTOR_LAN=1`. Neither overrides `enableDiscovery: false`, which still
means not findable at all. The format the sidecars read is specified in `src/DIR.Lib/Diagnostics/inspector-registry.md`.

`Start(host, bool enableDiscovery = true)` keeps its exact signature, so a consumer compiled against 11.20 binds to it
unchanged, and `true` now means the registry. A sidecar that only multicasts stops finding DEBUG apps built against
11.21 until it reads the registry, or until the app runs with `DIR_LIB_INSPECTOR_LAN=1`. The multicast reply is byte
for byte what it was, so a sidecar that does both still finds older builds. The stderr banner now ends in
` (registry)`, ` (registry, LAN discovery on ...)` or ` (discovery off)`.

A minor, not a major: no API was removed or changed, and the inspector is `#if DEBUG`, so it is absent from every
published package and nothing a package consumer can reach behaves differently.

## 11.20

**A text leaf measures its line box, not its ink.** `PixelMeasureContext.MeasureText`, the height every text node in a
pixel layout gets, is now the face's line box at the scaled size (`TextBaseline.LineHeight`, 1.3 em) whatever glyphs
the run holds: on the single-face path, on the fallback path (a run split across faces used to take its tallest run's
ink, a colour emoji's bitmap included), and with no font or an empty run (which used to be one em). Width is the
renderer's advance as before. The renderers' own `MeasureText` still answers ink, for what needs ink: a label placed
against a shape.

Measuring the ink made a node's height depend on what it said. "LOG" at 18 px measured its cap height, 13 px, and
"gjpq" 18 px, so two buttons side by side measured differently, and every declared text control stated its height by
hand as a line box, `.RowH(fontSize + gap)`. Every renderer's `DrawText` already lays a line out in the 1.3 em box, so a
leaf of that height drawn top-aligned lands where a hand-centred row put it, and a text button is now its padding
alone: `.Pad(across, down)` in place of the hand line box. To keep a row's old height exactly, the vertical padding
per side is `(fontSize + gap - TextBaseline.LineHeight(fontSize)) / 2`.

**Every text node's measured height moves.** A node whose height is fixed (`RowH`, `HFixed`) or star does not: the
measure never reached it. An Auto-height one grows from its ink to 1.3 em, and what is stacked after it moves down by
the difference: `Builder.Tooltip`'s box at 10 px is 21 tall rather than 18, and a `TextInput` leaf is one line box
tall. A cell-authored tree does not take the 1.3 em: on a terminal the line box IS one cell, so its own cell context is
untouched, and `PixelMeasureContext.CellAuthored`, the mirror that arranges such a tree onto pixels, measures a text
leaf exactly `fontSize` cells tall (a `fontSize: 1f` leaf is one `cellHeight`), whatever its ink. A shared tree stacks
its lines one cell apart on both surfaces. No visual baseline here moved: none of them arranges a text node through
the engine.

## 11.19

**Data views: a virtualised list, a table whose header cannot drift from its rows, a tree, and a treemap.** None adds
a mechanism; each is the primitives arranged the way consumers were arranging them by hand, with what goes wrong
stated once.

- `Builder.VirtualList(count, rowHeight, scroll, row)` builds only the rows on screen, standing a spacer in for the
  rest so the scroll extent is still the whole list's: a hundred thousand rows cost what thirty do. It makes an atom
  a row (`ListScrollController.AtomDesignUnits`), and pairs with `ListCursor.Open(id, index, count)` so the arrows
  can step past the built window.
- `Builder.TableHeader(columns, sort, onSort, style)` and `Builder.TableRow(columns, cells, style)` take the SAME
  span of `TableColumn`s (title, `Sizing`, alignment, `Sortable`, `DescendingFirst`) and one `TableStyle`, so a title
  sits over its values whatever either is edited to. A press on a sortable title reports `TableSort.Next`: the same
  column flips, another starts in its own direction. The sort itself stays the consumer's, like a split's extent.
- `TreeExpansion<T>` holds which nodes are open, by reference, and `Flatten` turns a tree into `TreeRowItem<T>` rows
  (item, depth, can-open, is-open, parent row) for a list to show: a tree gets the list's keyboard, scrolling and
  virtualisation instead of a second copy of each. Children are read only for an open node, so a lazily loaded tree
  costs nothing until it is opened. `HandleKey` adds the two keys a list does not own: Right opens or descends,
  Left closes or ascends. `Builder.TreeRow(depth, hasChildren, isExpanded, onToggle, content, style)` draws the
  indent and a caret that takes its own press inside the row.
- `Builder.Treemap(weights, aspect, cell)` is a squarified treemap (`Treemap.Squarify`, Bruls et al.) built from
  nested `Star`-weighted stacks, so every cell is a node, drawn and hit through one rect, and its area is exactly
  proportional at any size. The aspect only decides how square the cells are, so last frame's is fine.

Additive. `Builder` became `partial` to hold them, which changes nothing in the assembly.

**Context menus.** `Node.WithContextMenu(Action<PointerPress>)` states what a RIGHT press does; the router runs it in
place of the click and hands it the press, so the menu opens at the pointer (pair it with `Builder.Dropdown`). Until now
the router never read the button, so a right press on a row WAS a click; a node that declares no menu keeps exactly
that. A right press over a part of a row with no menu of its own (a twirl caret, a cell button) reaches the row's menu
beneath it, and a popover backdrop stops that search.

## 11.18

**A split's divider drags itself.** `Builder.Split(first, second, onResize, ...)` (`Node.Split.OnResize`) arms the drag
from the divider's own press and reports every step as a `SplitResize`: the first pane's new extent in design units,
ready to hand back as next frame's `FirstExtent`, and whether the step is the release. The drag is relative to the
press, so a press anywhere in the grab band moves nothing until the pointer does, and the extent is clamped to what the
split can lay out. The divider states the resize cursor of its axis (a drag keeps it, 11.16) and registers as a
`ChromeHit` when it is given no hit. `grabThickness` (`Node.Split.GrabThickness`) widens the band that answers a press
past the drawn `dividerThickness`, centred on the line and kept inside the split; a wider band is its own node, emitted
after both panes so it wins the press over whatever they put at their edges.

Before this a divider carried a hit and no handler, which a router consumes and runs nothing for, so a consumer
registered a second region over it to arm the drag and turned the pointer back into an extent by hand: against a pane
origin it assumed, in a scale it read off the window, and jumping by wherever inside the band the press landed.

Additive: a `Split` without `OnResize` arranges and paints as before.

## 11.17

**A widget can ask for a file without knowing the platform.** `IFileDialogs` is the platform's open, save and
folder dialogs as a widget asks for them (`OpenAsync`, `SaveAsync`, `OpenFolderAsync` over a `FileDialogRequest`:
title, `FileDialogFilter`s, start folder, suggested name, many), answered with a `FileDialogResult`. A host
implements it over its windowing, and a test substitutes it, which a static helper never allowed. The contract is
stated on the interface: the call never blocks the thread that asked, the task completes on the window's event
thread, a token cancellation completes it as CANCELLED rather than as an empty result (so "the user said no" and
"the caller gave up" stay apart), and a save path is given an extension when the user typed none
(`FileDialogFilter.WithDefaultExtension`, Windows' `lpstrDefExt` applied on every platform, since GTK's portal,
zenity and macOS append nothing). `FileDialogResult.FilterIndex` is -1 where the platform does not say, which is
often, and is documented as not to be relied on: decide a format from the extension.

Additive. SdlVulkan.Renderer implements it over SDL's dialogs.

## 11.16

**A drag keeps the cursor it began with.** While a gesture is captured, `InputRouter.CursorAt` answers the cursor
of the region whose press armed it, wherever the pointer travels: a divider being dragged shows the resize cursor
over the picture it crosses, a text selection the I-beam past its field's edge. A host used to keep a flag ("the
divider is being dragged") beside its own cursor rule for exactly this, and the flag outlived the drag's own
handling. No region under the pointer can state it, which is why it is the router's.

Behaviour change only while a capture is active, and only where the arming region stated a cursor.

## 11.15

**Hand-painted chrome asks the painter's hover rule.** `PixelWidgetBase.PointerHovers(rect)` answers whether the
pointer hovers a rect the way a declared `.BgHover` node lights (inside it, and not claimed away by an open popover,
`WindowUiSettings.PointerClaim`), and `HoverAllowedAt(x, y)` answers the claim half alone. Chrome that still decides
its own highlight, a hand-painted list row or a picture's hover wash, used to keep its own prediction of which
overlays were open beside it; it asks these instead, so it cannot disagree with the declared nodes around it.

Additive (two protected members).

## 11.14

**An open popover's claim on the pointer confines what is painted BEFORE it too.** A popover paints last, over
the chrome it covers, and claims the pointer by being painted, so a declared button painted earlier in the frame
saw no claim and lit under an open menu's backdrop. Consumers kept a hand-written "does an overlay own the pointer"
prediction beside their chrome for exactly this.

- **`WindowUiSettings.PointerClaim`**: the claim in force for what is painted now. It is `PointerOwner` once a popover
  has painted this frame; before that, it is the claim the last frame ended with, for as long as that popover is
  still open. Hover painting confines itself to it.
- **`WindowUiSettings.PointerClaimSettled`** is false the frame a popover opens, moves or closes, and
  `InputRouter.AfterPaint` then asks for one more frame. Without that, a highlight painted before the popover's
  first paint would stay up until something else repainted.

Additive. `PointerOwner` keeps its meaning (this frame's record, what the router resolves events against).

## 11.13

**One tooltip painter, `Layout.Builder.Tooltip`.** The router has decided which tooltip is due and where it is
anchored since 9.2, and nothing drew it: a consumer painted its own, measuring the text and placing the box by
hand with no hover delay, and every `.WithTooltip` outside those painters was dead. A host now paints the
router's due tooltip once a frame, last, over the whole window:

```csharp
RenderLayout(Layout.Builder.Tooltip(router.Tooltip, style), windowRect);   // nothing when it is null
```

- **`Layout.Builder.Tooltip(TooltipRequest, TooltipStyle)`** draws the text in a bordered box beside the region,
  and **`Tooltip(anchor, content, style, side)`** frames any content (a readout of several coloured lines) by the
  same rule. `TooltipStyle` holds the colours, the font size, the padding, the border and the margin. The box
  registers no region and lights no hover, so painting it changes nothing the router resolves.
- **A tooltip says which side it opens on**: `.WithTooltip(text, side)` (`Node.TooltipSide`,
  `ClickableRegion.TooltipSide`, `TooltipRequest.Side`, below by default).
- **The tab strip declares its tabs' tooltips** (`ITabStripSource.Tooltip`, a default member;
  `TabItemsSource` answers `TabItem.Tooltip`), opening away from the strip: right of a strip down the left edge.
  A disabled tab's is its reason. `TabBar.HoveredIndex` stays, but a host no longer needs it for a tooltip.
- **`InputRouter.TooltipNeedsFrame`**: the hover delay runs out while the pointer rests, which nothing else
  notices, so a host that paints only when asked ORs this into its redraw check, as it does a blinking caret.
- **Fixed: a tooltip showed through an open popover.** The lookup treated regions with nothing to say as
  transparent, the popover's backdrop among them, so a button under an open popover explained itself through it.
  It now honours the popover's pointer claim, as the hover highlight always did.
- **`Node.Anchored.CenterAlong` and `FlipWhenCramped`** (init-only, so additive): against an anchor, centre the
  child on the edge it opens beside, and open on the opposite side when it would run out of the rect on the named
  one. `Builder.Tooltip` sets both.

Additive; no public API was removed or changed in shape.

## 11.12

**A caller can keep glyph quads across frames.** A renderer that lays a page's text out once, in a
persistent buffer, holds glyph UVs past the frame it looked them up in. It needs three things from
`SdfFontAtlas`, and this release adds them; all are additive.

- **`PageStamp(page)`** changes whenever the glyphs on a page stop being valid: the page was recycled
  for other glyphs, wiped with the whole atlas, or destroyed with its index reused later. The stamps are
  drawn from one atlas-wide counter, because a counter per page could not tell a page `EvictAll`
  destroyed from one appended later at the same index. A caller records the stamps of the pages it used
  and lays its text out again when one differs. It is -1 for an index that names no page.
- **`TouchPage(page)`** marks a page used this frame, as a lookup does. A draw from kept glyph data looks
  nothing up, so without this its pages look cold to the LRU and are recycled while on screen.
- **`GlyphInfo.IsFinal` and `GlyphInfo.IsRefused`**. `Width == 0` alone cannot tell a glyph still
  coming (a miss now queued, or pixels not yet uploaded) from one with nothing to draw (a space).
  `IsFinal` can, so a caller knows when to stop laying out again; `IsRefused` marks a glyph this tier
  turned away for want of a page.

A glyph the atlas gives up on is now recorded blank WITH the atlas's spread. It used to carry none,
which read exactly like a miss, so a caller waiting for every glyph to be final would have laid out
again, every frame, a page holding one glyph that can never rasterize.

## 11.11

**A scrolled list follows its keyboard cursor, and scrolls all the way to its end.** Three defects in a
stack declared `WithScroll`, which together made a long list read as one whose last row was cut off for
good:

- **The arrows stopped at the edge of the viewport.** The painter registers only what the viewport
  shows, and `MoveListCursor` walked the registered rows, so the cursor stopped at the last row the
  viewport showed, often half under its edge, and nothing scrolled. The paint now notes every list row
  it meets inside a scrolled node, clipped ones included (still unregistered, so they answer no
  press), the arrows step onto them, and the row they land on is scrolled into view, minimally and
  clear of the node's padding. A host no longer wires `ListCursor.Moved` to `EnsureVisible` or states a
  row count for such a list; a virtualised list the paint never arranges keeps doing both, as before.
- **A padded list could not scroll to its end.** The arrange stated the INNER rect as the viewport and
  the painter bound the arranged one, so the paint's clamp held the offset a whole padding short of the
  end, and the last half-row of a padded card was out of reach whatever scrolled it. The viewport is
  now the node's own rect, and the padding at both ends is part of what it scrolls over, as CSS has it.
- **A wheel notch moved three pixels.** `WheelStepAtoms` counts atoms, and a list fed by the layout
  counts in surface units unless it states `AtomDesignUnits`. A notch now moves three rows of the
  list's mean pitch (`LineExtentPx`, stated by the engine).

New on `ListScrollController`: `RevealExtent(start, end)` and `ContentExtentOf(rect)`, which reveal a
span rather than an atom index (right for rows of mixed height, or under a header), and the
`LineExtentPx` and `ContentInsetPx` the engine states. Additive; no other public API changes.

## 11.10

**No icon is painted from triangles.** The pan mark's four heads were drawn with `DrawTriangles`, the
one mark in `IconKind` that was: a triangle takes its edges from the surface's multisampling, so the
heads came out stepped wherever a frame was drawn single-sampled. A host that picks the sample count
per frame (a PDF viewer runs a frame that only blits its antialiased content layer at one sample, and
draws content at 4x) saw the mark change from one frame to the next. The heads are now strips of whole
pixels, as the carets always were, and come out the same at any sample count. `LayoutIconTests`
checks that no `IconKind` draws a triangle; it names `Pan` with the old heads. No public API changes.

## 11.9

**An SDF glyph lookup no longer hashes the font's path.** `SdfFontAtlas` keyed each glyph by its font,
a full file path or a `mem:` id. Every lookup hashed that string, in each set the draw asked
(`_glyphs`, `_unflushedGlyphs`, and the per-call `EnsureFontLoadedFromDisk` check), so on a
text-heavy page half the cost of drawing a glyph was string hashing. That cost was paid for every
glyph on every redraw. The key now carries the font's hash, computed once per font and remembered in
a small ring, so equality still compares the font, by reference first. The disk-load check answers
the same font as the last call without a lookup. No public API changes.

Measured on a PDF viewer redrawing a resident page offscreen, Release, on an Adreno X1-85, minimum of
30 redraws with the two builds run alternately:

| Page | Glyphs | Text draw before | After |
|---|---|---|---|
| CAD floor plan | 98,425 | 16.7-17.0 ms | 8.2-8.3 ms |
| Architectural sheet | 26,244 | 5.0 ms | 2.1 ms |

## 11.8

**A widget can be a tad larger than the window it shares.** `PixelWidgetBase.InterfaceScale` (1 by default) is a
widget's own scale over the window's DPI: a GUI sets it on its chrome and tabs so they read a little larger than
an image viewer they embed, whose toolbar keeps the size it has in its own application. `DpiScale` reads as the
window's DPI times it, and `Scale` (what the layout helpers measure and arrange with) now follows `DpiScale`, so a
widget's declared nodes and its own arithmetic are always at one scale. Setting `DpiScale` still sets the
WINDOW's DPI, through any widget.

- `Scale` used to read the window's DPI straight, past the virtual `DpiScale`: a widget overriding `DpiScale`
  laid its nodes out at one scale and computed its own sizes at another. Nothing overrode it, so nothing
  changes for an existing consumer.

## 11.7

**A text field can be a password field.** `TextInputState.IsMasked` draws the value as bullets (U+2022,
`TextInputState.MaskChar`) and keeps it off the clipboard. `Text` still holds what was typed; only the
drawing changes, and everything measured against the drawing measures the bullets, so a click, the caret and
the scroll that keeps it in view line up with what is on screen.

- Copy and cut do nothing on a masked field, cut included: deleting the selection without copying it would
  lose what the user meant to move. Paste still works, which is how a password manager fills one.
- Word motions and double-click cross the whole value, since stopping at a word would show where the spaces
  are.
- An IME preedit is masked too.
- One bullet per UTF-16 unit, so every index into `Text` is the same index into what is drawn; a character
  outside the Basic Multilingual Plane shows as two.

Additive.

## 11.6

**CFF and Type 1 text keeps its hairlines.** SharpAstro.Fonts 1.13 fixes the MTSDF of a CFF or Type 1
glyph with a counter (a, e, o, d, ...): its generator read contour windings as TrueType's, so every texel
outside such a glyph measured its distance to the counter, and each outer edge drew about half a texel
inside the outline. At reading size that erased the top of a Times `a`. Glyphs with one contour and every
TrueType glyph were never affected. `SdfGlyphDiskCache` moves to format 7, so a `.sdfg` written with the
thin fields is rewritten on its next append instead of serving them. No API change.

## 11.5

**An inspector payload key that binds nothing is refused, and a key matches its parameter in any case.**
The generated `SignalDirectory` used to read each parameter from its name with only the first letter
lowered, and to ignore any key it did not look for. So TianWen's pin signal, whose parameter is `RA`, was
read from `rA`; a payload spelling it `ra` bound nothing, and the target was pinned at RA 0 by a call
that answered "queued" like any other.

- `SignalJson` matches a key in any case (`RA`, `ra` and `rA` all reach `RA`), the exact spelling first.
- The generator camel-cases as `System.Text.Json` does (`RA` to `ra`, `OtaIndex` to `otaIndex`,
  `URLValue` to `urlValue`), which is the spelling a payload's author expects.
- New: `SignalJson.RequireKnownKeys(el, signal, keys)`, which every generated factory calls first. A key
  that names no bindable parameter throws `ArgumentException` listing the keys the signal does take, as an
  unknown signal name already does, so the inspector answers with the fix instead of posting a default.
  A key for a parameter no payload can set (a complex type with a `null` default) is refused too.

The generator's output was never tested: CI builds Release, where it emits nothing. The new
`SignalDirectoryGeneratorTests` run it with `DEBUG` defined and compile what it emits against
`SignalJson`, so a call that stops binding fails there, in either configuration.

## 11.4

**`BackgroundTaskTracker` is safe to use from any thread.** It was written for the render thread alone,
and the assumption broke without anyone deciding it: `SignalBus.ProcessPending` runs an async handler
inline only up to its first `await`, and a host with no synchronization context (TianWen's SDL loop, the
TUI) resumes it on the thread pool, so a handler that submits work after an await submits from a pool
thread while the render thread completes work on the same tracker. TianWen's session and flat-run
bootstrappers both do. Over a plain `List` and `Dictionary` that could:

- lose a submission, so `HasPending` answered false while the work still ran (a quit that waits on it
  could exit in the middle of a session's `Finalise`);
- throw "Collection was modified" out of `DrainAsync`, when work submitted a follow-up while it drained;
- corrupt the keyed slots when two `RunExclusive` calls met on one key.

The whole state is now one immutable value replaced by compare-and-swap, the lock-free shape of the org's
`CircularBuffer`. Every effect (starting the work, cancelling or disposing a token source, logging a fault)
happens once, after the swap, done by the caller whose swap made the change. A superseded slot is disposed
by whichever of its displacer and its retirement settles second, so a cancel can never meet a disposed
source. `DrainAsync` now also waits for work submitted while it drains. One ordering moved, harmlessly:
`RunExclusive` starts the new work a moment BEFORE cancelling its predecessor rather than just after, since
the start cannot sit inside a swap that may retry; cancellation is cooperative, so the two overlapped
already. Three tests pin it, each seen failing on the old tracker first. No API change.

## 11.3

**A glyph's outline, for a consumer that draws vectors.** `ManagedFontRasterizer.TryDrawGlyphOutline(fontPath,
identity, sink, out unitsPerEm)` walks the glyph a `GlyphIdentity` names into an `IGlyphSink`, in the face's
own design units with Y up, and says how many make an em. A vector export (an XPS print job, a PDF or SVG
writer) draws text as paths at its device's resolution and needs the geometry, not a bitmap. It covers both
faces the rasterize methods draw: an SFNT by glyph id, and an embedded Type 1 (`/FontFile`, PFB) by glyph
name, which a caller had no way to reach, since the Type 1 faces live only inside the rasterizer
(`TryGetOpenTypeFont` refuses them, correctly). A face that is not loaded, an identity of the wrong kind,
or a Type 1 name the face lacks returns false with nothing emitted. Additive.

## 11.2

**A flushed atlas region can be put back in line.** `SdfFontAtlas.RequeueUpload(pageIndex, region)`
unions a region the backend already flushed back into the page's dirty rectangle, for a GPU backend
whose upload never ran: SdlVulkan.Renderer records the page uploads into the frame, and a frame the
driver refuses (the Adreno X1-85 does, after an engine reset) or recovery discards took them with it.
Every glyph first drawn then stayed blank for the rest of the process. Clamped to the page; an index
that no longer exists is ignored. Additive.

## 11.1

Four interactions a consumer was writing by hand are now declarations on a layout node. Additive:
every new member is an init-only property or a new builder, so nothing already compiled changes.

- **`Builder.ButtonGroup<T>`**, a segmented control (`ButtonGroupOption<T>`, `ButtonGroupStyle`).
  Which segment is chosen is the STYLE's to show, stated once per group, because two hand-picked fills
  once drifted into the same colour and a tie-breaker stopped saying which side won. Every segment
  declares its hit, the chosen one included, so a press on it is swallowed rather than reaching the row
  behind; only a segment a press would act on lights under the pointer; a disabled segment says why.
  A null `onSelect` makes the group a DISPLAY that registers nothing, which is different from disabling
  every segment (that swallows the press): a row whose On/Off is mid-transition wants the row to take
  it. An option may carry its own `Fill` and `HoverFill`, so a warning tint stays a warning under the
  pointer. `InsetFraction` draws an inset pill while the press still covers the full height.
- **`Builder.Checkbox`** (`CheckboxStyle`): a well that carries a drawn `IconKind.Check` when checked,
  then the label, with the whole row as the target. It replaces rows that wrote `"[x] "` into their
  label, a mark in a text run. Same rules as the group: the style owns the look (optionally a tinted row
  and a brighter label when checked), it lights only when a press would act, a disabled row says why, and
  a null `onToggle` is a display.
- **`Node.DoubleClickable(action)`** (`Node.OnDoubleClick`, `ClickableRegion.OnDoubleClick`): the
  second press of a double-click runs it IN PLACE of the click. Previously the only route to the click
  count was an `OnPress` handler that read `Clicks` and had to remember to decline the gesture, and the
  click ran again on the second press, which for a toggling click undoes the first. A press claimed for
  a drag still wins; Enter is unchanged (declare `Activatable` with the same action where Enter should
  open).
- **`IconKind.Check`**, a stroked tick that reaches all four edges like the rest of the family: the mark
  for "chosen / done / assigned", drawn rather than taken from U+2713, which a text face may lack and a
  colour emoji face draws in its own colour.

**The test projects run on Microsoft.Testing.Platform.** xunit.v3 4.x, `OutputType Exe`, the runner
declared in `global.json` (which pins no SDK), and `Microsoft.NET.Test.Sdk` / `xunit.runner.visualstudio`
gone. Both test projects carry the TRX, crash-dump and hang-dump extensions (`--report-trx`,
`--crashdump`, `--hangdump`), the same set on purpose: a solution-wide run hands every option to every
project, and one without the extension fails the whole run. `--filter` is unchanged. The xUnit1031 warnings in `DebugInspectorSchedulingTests` are
gone: each read of a completed request's result is an `await`, after an assertion that it completed,
since awaiting an unfinished one would hang the test rather than fail it.

## 11.0

**The text caret blinks on the clock, not by frame count.** It blinked every 30 FRAMES, so a frame
nobody drew could not advance it, and a host had to ask for a frame on every loop iteration for as
long as a field had the keyboard. TianWen's GUI did exactly that, and on a swapchain that never
waits for vblank it rendered flat out and blinked several times a second while its search box was
open. Breaking, because the frame count was public API; the port is in [MIGRATION.md](MIGRATION.md).

- **`CaretBlink`** is the blink: 530 ms a phase (the Windows default caret blink time),
  `PhaseAt(TimeProvider)`, `PhaseAt(timestamp, ticksPerSecond)` for a host whose clock is not a
  `TimeProvider`, `PhaseAt(milliseconds)`, and `IsVisible(phase)` (on in even phases).
- **`PixelWidgetBase.CaretPhase`** replaces `FrameCount`. A host sets it once per frame and asks
  for a frame only when `CaretBlink.PhaseAt(...)` differs from the phase it painted, which is two
  frames a second while a field is focused. Measured in the TianWen GUI with a focused field:
  3.5 frames a second (the caret's two flips plus a 1 Hz status clock) at 1.4 percent GPU.
- **`TextInputRenderer.Render` takes `bool caretVisible`** where it took `long frameCount`. The
  type changed on purpose: a frame count passed positionally no longer compiles, so nothing can
  go on handing a counter to a parameter that now means visibility.
- A field that is composing (an input method is active) still shows a steady caret.

**A pointer move carries the modifiers held while moving.** `InputEvent.MouseMove` gains
`Modifiers`, the one pointer event that did not have them, so a hover that answers to a held key (a
highlight previewing what Ctrl+click would take) no longer has to ignore the key or read global
keyboard state behind the event's back. The two- and three-argument constructors and the two- and
three-element deconstructions are kept by hand, since the added parameter would otherwise remove
the constructor a compiled host calls (the `MouseUp` precedent, 9.2).

## 10.4

**The affine ellipse's stroke is a pixel width, and both affine defaults are anti-aliased.** 10.3
declared `DrawEllipse(corners, colour, innerRadius)` with the ring's hole as a fraction of the
semi-diameter, and recorded the limit that implies: one fraction is a constant thickness in LOCAL
space, a constant PIXEL width only for a circle, so a 2:1 ellipse drew half as thick across its
long axis as its short one. That limit was not a property of the shape, only of the parameter, and
the parameter was the wrong one: the rect form has always taken `strokeWidth` in pixels. The
declaration is corrected in place, `DrawEllipse(corners, colour, strokeWidth)`, before anything
consumed it (no published package took 10.3's affine form). Additive in effect, a signature
correction in form, and the reason this is 10.4 rather than a major.

- **One rule, stated once, on the corner `DrawEllipse`.** With `r = |local|`, the signed pixel
  distance to the boundary is `d = (r - 1) / |grad r|`; a fill covers `clamp(0.5 - d, 0, 1)`, a
  stroke of width `w` covers `clamp(0.5 + w/2 - |d|, 0, 1)`, and the footprint is the corners grown
  by `w/2 + 1` pixels along each axis. The CPU default computes the gradient analytically
  (`(M^-1)^T n / r`); a GPU override reads it off the screen-space derivative of the interpolated
  radius. Everything drawing this shape, on every backend, implements that and nothing else, which
  is what stops two backends drawing different rings for one call.
- **The edge is a coverage ramp.** Fully covered pixels still go out as `FillRectangle` spans;
  a partially covered edge pixel goes out as a one-pixel fill with the colour's alpha scaled by its
  coverage. Nothing on the abstraction needed adding for that: every backend's `FillRectangle`
  already blends a translucent colour.
- **`Renderer.EllipseCorners(in RectInt)`** is the one rect-to-corners expansion, public and
  static. A backend routing its rect overloads through its affine override reaches for it rather
  than writing its own; two backends each writing their own is how one came to size a ring's stroke
  off the major semi-axis and the other off the minor.
- A non-positive width draws nothing, rather than a fill or a hairline.

`AffineEllipseTests` measures rather than counts: ink is opaque red over black so a pixel's red
channel is its coverage, and area is the coverage SUM (pi times the determinant, to within the
edge's rounding), a 2:1 ellipse's 3 px stroke reads 3 px across both axes, and a stroke turned 30
degrees off the grid covers perimeter times width, which the hole fraction it replaced misses by a
third. A hard-edged implementation fails the edge test outright.

## 10.3

**An ellipse can be drawn at any affine placement, from the abstraction rather than from one
backend.** `FillEllipse` and `DrawEllipse` took an axis-aligned `RectInt`, so a rotated or sheared
ellipse had nowhere to go: a consumer wanting one either reached past the abstraction to whichever
backend could, or kept a polyline walk of its own. That is the failure `DrawTriangles` already
names in its own documentation, one missing primitive being enough to pin a whole UI layer to one
renderer, and a rotated galaxy ellipse has to reach a GPU viewer, a CPU raster exporter and a
browser alike. Additive: two new virtuals, two non-virtual convenience overloads, no existing
signature touched.

- **Four corners, or a centre and two semi-axis VECTORS.** The corners are the images of local
  `(-1,-1)`, `(+1,-1)`, `(+1,+1)`, `(-1,+1)`, and what is drawn is the image of the unit disc under
  that same map, so rotation, non-uniform scale and shear all fall out of the inputs. The axes form
  cannot be malformed, where four corners must satisfy `c01 == c00 + c11 - c10`; it is non-virtual
  and expands to the corner form, so a backend overrides one method per shape and inherits the
  convenience.
- **The CPU default inverts the map per pixel centre and emits runs as `FillRectangle` spans**, the
  same shape `DrawEllipse(in RectInt, ...)`'s default already has. A GPU renderer overrides it with
  one draw: interpolating a local coordinate across the quad inverts the same map for free, which
  is why this needed no new shader in SdlVulkan.Renderer, only a vertex-buffer write.
- **The ring's hole is a fraction of the semi-diameter, not a pixel width**, and that is a real
  limit rather than an oversight: one scalar describes a ring of constant thickness in LOCAL space,
  which is a constant PIXEL width exactly when the pre-transform shape is a circle. A shape already
  elliptical before the transform, stroked with a constant width, is thinner across its long axis
  than its short one, and this draws it uniform. The conversion for the common case is on the
  declaration: semi-axis `a` stroked `w` is a quad of `a + w/2` with
  `innerRadius = (a - w/2) / (a + w/2)`.
- **A collapsed map draws nothing.** The guard is the determinant, not a width and height check,
  because a sheared map flattened onto a line has neither dimension zero.

`AffineEllipseTests` pins it, including the pair that makes the rotation claim falsifiable: the same
pixel reads background for a 45-degree ellipse and ink for the circle circumscribing its corners, so
a bounding-box implementation is ruled out by a passing test rather than by assertion. Area is
checked against `pi * |det|`, which a bounding-box reading of the same input misses by a factor of
three.

## 10.2

**A bar of cards switches in one press, and a tab carries its own press.** Two gaps a consumer with a
menu-bar-shaped chip row and a reorderable tab strip found on taking 10.0, both filled by declarations
rather than by anything a host has to route. Additive throughout: every new member is an init-only
property, a default interface member or a new optional parameter at the END of a private method.

- **`Node.Opens(popover)` -- a node is a popover's TRIGGER.** A press toggles it, a shortcut on the node
  toggles it, and while it is open a press on its backdrop that lands on a trigger beneath REACHES the
  trigger: the popover closes and the trigger runs, in one press. The dismissed popover's own trigger is
  the exception -- the backdrop already closed it, so it does not toggle it back -- which is what makes
  the lit button's press mean "close". Only the region the press would have hit had the backdrop not
  been there counts (a trigger under some other card is covered), and never inside the popover's own
  content rect (`PointerOwner`), where a press on the card's padding is a press on the card. Before this
  the backdrop consumed the press and the reader pressed again -- on tianwen's toolbar today, and on
  every consumer that instead re-ordered its own dispatcher to test the triggers before the cards.
  `Builder.Popover`'s scrim states `Node.Dismisses(popover)` so the router can tell the two apart;
  `ClickableRegion.Opens` / `.Dismisses` carry both onto the regions. A disabled trigger opens nothing.
- **`PopoverGroup`** -- at most one member open; `new PopoverState { Group = bar }` joins. Opening a
  member closes the rest FIRST (their `Closed` fires before the newcomer's `Opened`), and it holds for a
  press, a shortcut and a consumer's own `Open()` alike. A property of the group and not a flag on the
  popover, because a submenu raised from a card is a popover too and "close every other one" would
  close the card it came from; a member is exclusive with its siblings and nothing else.
- **`PopoverState.Opened`**, the transition `Closed` already reported from the other side: where a card
  derives its rows once on open -- an outline walked lazily -- rather than every frame `IsOpen` is true.
- **A `.WithScroll` stack is a scroll container.** It lays its children out at their full extent and
  slides them by the controller's offset (`Engine.ArrangeStack`), tells the controller what it scrolls
  over (`SetExtent` with one surface unit per atom, so an offset is a plain distance), and the pixel
  painter clips the subtree to the node's rect, registers only the part of a straddling row that shows,
  and skips a row wholly outside. Before this `.WithScroll` bound the viewport and routed the wheel and
  nothing else: the controller was never told the content extent, so `MaxOffset` stayed 0 and the wheel
  was declined; nothing slid or clipped; and a declared dropdown longer than its `maxHeight` overflowed,
  its overflowing rows still registered and taking the presses aimed at whatever they hung over. A list
  that fits arranges byte-identically to before. `ListScrollController.AtomDesignUnits` lets a list of
  uniform rows count its offset in rows instead (`Builder.Dropdown` states its row height), so
  `EnsureVisible` and the wheel step keep meaning rows there. `LayoutScrollTests`.
- **A press that gives a field the keyboard keeps it there.** The router blurred the focused field on
  any press that was not over a field, AFTER dispatch -- so a button whose handler opens an editor on a
  value (a zoom chip's double-click) focused the field and had it blurred by the same press. It now
  blurs only when the focus the dispatch left behind is the one it found.
- **`TabItem.OnPress`** (`Func<T, PointerPress, DragCapture?>`), **`TabItem.OnClose`** and
  **`TabBar.OnNewTab`**. A tab's press carries the button and returns the gesture, so a middle-button
  close, a drag-reorder and a tear-out are declared on the item; the ✕ and the + are live regions rather
  than hits with no handler. Under a router the latter are DEAD -- consumed, nothing runs -- and the
  former could not start at all, the region having consumed the press before the host saw it.
  `TabBar.SlotAt` still nominates the slot and still moves nothing. `ITabStripSource` grew `Press(int)`
  and `CloseTab(int)` as default members answering "none", so every implementation keeps compiling.

## 10.1

**A colour glyph fades with the text it is drawn in, on the CPU renderer too.** `RgbaImageRenderer` blitted
COLR/CBDT glyphs exactly as rasterised and ignored the ink's alpha, so an emoji inside a label drawn at half
alpha stayed at full strength, while SdlVulkan.Renderer's `tex.frag` already multiplies a colour glyph's alpha
by the draw colour's (`pc.color.a * texel.a`). `DrawText` and `DrawGlyphBitmap` now pass the ink's alpha; the
glyph still keeps its own RGB and is never tinted. Additive: `RgbaImage.BlitRgba` gains an overload taking an
`opacity` byte (a new overload, not an optional parameter, which would have been a binary break), and the
original five-argument form is byte-identical to `opacity: 255`. Pinned by `ColourGlyphOpacityTests`, which fail
against the old blit.

## 10.0

**The cuts.** Seven things the 9.x line kept alive for consumers that have since stopped using them.
Every one is a DELETION, each replaced by something that shipped in 9.2 or later, and the consumer diff
across Console.Lib, SdlVulkan.Renderer, WebGl.Renderer and tianwen is deletions too -- the adoption ran
first, and the count that gated this release was "zero production uses", checked by RECEIVER rather than
by name (`ViewContexts.Activate` and `sdlWindow.Activate` are not `TextInputState.Activate`, and counting
by name gets that wrong in both directions).

Migration steps: [MIGRATION.md](MIGRATION.md).

- **`IPixelWidget.HitTestAndDispatch` retired; `HitTest` stays.** A widget that hit-tests AND runs the
  handler is a second dispatcher beside `InputRouter`'s, over the same rects, and two dispatchers for one
  press is the divergence the router exists to remove -- the two the viewer carried disagreed about what a
  toolbar press means, and the disagreement shipped. `ClickableRegionTracker.HitTestAndDispatch` is
  untouched: that one is the tracker's own, and a cell surface still calls it.
- **`IKeyboardClaimant` removed; the window keeps a STACK of painted popovers.**
  `WindowUiSettings.KeyboardClaimant` (one slot) becomes `WindowUiSettings.PaintedPopovers`, which the
  router walks topmost-first. One slot meant the last painter won and nothing restored, so a popover
  raised over another took the keyboard outright and the one underneath never answered Escape again. The
  stack is cleared per paint CYCLE and filled by PAINTING, the same mechanism as `PointerOwner` -- which
  is also what retired the interface, whose whole contract was an implementer promising to decline once
  off screen, because the slot was never cleared. `PopoverState.ContentKeys` is a
  `Func<InputKey, bool>?` rather than a claimant.
- **`PixelWidgetBase.RenderDropdownMenu` deleted.** 127 lines, ten parameters and a "must be called LAST
  in the render pass" obligation, with zero callers since the menus became `Layout.Builder.Dropdown`
  trees. `DropdownMenuState` itself stays, anchor fields and all: it is what a declared menu is declared
  FROM.
- **`HitResult.SliderHit(int)` removed.** A slider is a `Layout.Content.Slider` leaf whose hit carries the
  live `SliderState`, so the index a host kept a parallel array against has nothing to index.
- **`TextInputState.Activate` / `Deactivate` are internal.** `TextInputFocus` was the owner from 8.x and
  a CONVENTION, since these were public -- so one consumer had three spellings of "give this field the
  keyboard" and nine sites reaching around the owner. They also conflated two acts: seeding a field's text
  and claiming the keyboard for it. Seed by setting `Text` and `CursorPos`; where the two are genuinely
  one act, `TextInputFocus.Focus(input, seed)` is the call, and it selects the seed.
  **`IsActive`'s setter went with them**, still public to READ: it is a cache of the owner's record of
  focus, and leaving it writable would have renamed `Activate` rather than retired it.
- **`HitResult.TextInputHit.Painted` is required.** One constructor, no trailing default. It arrived in
  9.1 as an optional parameter, which is the shape that deletes the old constructor from the assembly --
  source-compatible and binary-fatal -- and 9.2 papered over that with a second constructor. A default
  also reads as "geometry optional", and a hit registered without it puts every caret at the start of the
  field with nothing to distinguish it from a field genuinely painted at zero.
- **`LayoutInspection` deleted.** An obsolete no-op since layout capture became unconditional; its own
  doc said to delete it at the next major.

`PixelMenuWidget.HandleInput` is keys only for the same reason: its press arm hit-tested and dispatched
for itself. A host lists the widget on an `InputRouter` and the rows it declared answer there.

**One addition, and it is what the cuts are for.** `ListCursor.Step(delta, painted)` and
`ListCursor.PaintedRow(Index, IsDisabled)`: the arrow walk, lifted off `PixelWidgetBase` so it is not a
pixel-surface rule. `PixelWidgetBase.MoveListCursor` is unchanged from outside and now projects its
registered regions onto that list; a cell surface projects the window of rows it drew, and gets the same
behaviour -- the nearest painted row in the direction of travel, disabled rows stepped over, a counted
list able to step past its own viewport. Console.Lib's `ScrollableList` was the second implementation of
that walk, and "the same list behaves differently under the arrows depending which surface it is on" is a
difference nothing would have reported.

## 9.5

**A tab carries its own chord and its own handler.** `TabItem<T>` gains two init-only properties:

- **`Shortcut`** (`KeyChord?`) -- the binding that reaches this tab, put on the node the strip paints.
  A chord stated on a node is matched against the PAINTED tree, so the binding of a tab that was
  dropped on overflow, or of one that is `IsEnabled` false, is inert with nothing guarding it. A host's
  own Ctrl+letter map fires whatever the window is showing, which is why every one of them grows a
  check beside each key and why the check is what goes missing.
- **`OnSelect`** (`Action<T>?`) -- what selecting the tab does, handed the tab's own `Value`. This is
  what makes the chord usable rather than decorative: the router ACTIVATES the node a chord names, and
  a node with nothing bound to it has nothing to activate. Click and chord then run the same handler,
  so the two routes cannot drift.

`ITabStripSource` grew `Shortcut(int)` and `Select(int)` as DEFAULT interface members answering "none",
so every existing implementation keeps compiling and every existing strip lays out identically.
`Node.WithShortcut(KeyChord)` is the overload for a caller that already has a chord rather than a key
and a modifier.

**One behaviour change, and it is a fix.** A DISABLED tab now runs nothing. It still registers, under
`TabBarRegions.DisabledTabs`, so a press on it is swallowed rather than falling through to whatever is
behind the strip -- but its handlers are dropped. "Still drawn, and inert" is what `IsEnabled` has
always promised; the strip-wide index callback quietly did not keep it, and fired for a greyed tab as
readily as for a live one. No shipped consumer passed that callback, so nothing observable changes.

### What moving to 9.5 gets a consumer

A nav rail or tab bar stops re-stating its own bindings after the paint. The shape this replaces:
override `CollectPaintedNodes`, find the tab cells by their hit, and rewrite each node with a chord out
of a dictionary and a handler out of a closure -- once per frame, in the host, restating what the item
already knew. That override goes away; the items carry both.

## 9.4

**A wrap can flow around a floated corner.** Three additions to `Node.Wrap`, all init-only, all zero by
default, and all from the same consumer: tianwen's toolbar, which pins a help button to the top-right
corner and wraps the rest beneath it.

- **`FirstLineReserve`** -- main-axis extent the FIRST line alone leaves free. The obvious substitute is
  a `Dock`, and it is wrong in a way that is invisible until the run wraps: a dock takes its strip out
  of EVERY line, so the wrapped rows narrow and children that used to fit start being dropped.
- **`LeadingGap`** (on the CHILD, not the wrap) -- extra space before a child, on top of the
  container's gap, and suppressed when the child starts a line. Group separation had no spelling that
  survived wrapping: a spacer node leads the wrapped row and indents it, and folding the gap into a
  neighbour's width grows that neighbour's hit rect into empty space.
- **`MaxLines`** -- most lines the flow may use; children past them are DROPPED, not clipped. A clipped
  child still registers its region and keeps taking the clicks aimed at whatever covers it, which is
  worse than not being there.

`MeasureWrap` honours all three, so the measured box and the painted rows break at the same places --
a measure that disagreed would have the caller reserve a band for rows the arrange then drops.

Init-only properties rather than primary-constructor parameters, for the reason the 9.1 `TextInputHit`
release learned the expensive way.

### What moving to 9.4 gets a consumer

Any bar, chip row or tag list that pins something to a corner and wraps the rest. Before this the
reservation had to be a hand-written wrap walk with a per-row limit, a group gap and a row cap --
about 60 lines of arithmetic whose rules are now three properties. Nothing else changes: every
existing `Wrap` has all three at zero and lays out identically.

## 9.3

**A dropdown is a popover whose content is a list.** Every behaviour a menu needs was already in the
library and already correct -- `RenderDropdownMenu` had the backdrop, the Escape, the scroll and the
disabled row swallowed with a `NotAllowed` cursor -- but it lived inside a protected method with ten
parameters carrying the obligation "must be called LAST in the render pass". A caller who got that order
wrong got a menu painted under the chrome it belongs to, with its clicks going to whatever sat on top, and
nothing said so. The engine knew how; it had no node to know it on.

`Layout.Builder.Dropdown(anchor, state)` is that node, and it adds no mechanism: the backdrop and the
Escape claim are `Popover`'s, a refused row is `.Disabled(reason)`, the highlight is `.BgHover`, the
overflow is `.WithScroll`. Opening one from a button is `.Clickable(hit, _ => state.Popover.Toggle())` --
there is no dispatcher line to add, and so none to forget.

**`DropdownMenuState` now HOLDS a `PopoverState`**, and `IsOpen` reads and writes through it. That is what
makes the declared menu and the rendered one the same menu rather than two things shaped alike: one flag,
one Escape rule, one backdrop. `Close()` and the Escape case delegate to it instead of keeping a second
copy, and the highlight reset moved off `Close()` onto the `Closed` transition -- a declared menu closes
through its backdrop without ever calling `Close()`, so the reset could not stay hung on that one caller.

**The anchor is the trigger's arranged rect**, not the `AnchorX`/`AnchorY`/`AnchorWidth` captured when the
menu opened. A menu still open across a resize is placed where the button is, rather than where it was.

**`PopoverState.ContentKeys` reaches the keys inside a popover.** Painting an open popover puts it in the
window's single claimant slot, which is what makes Escape work with no host dispatcher line -- and it is
also what would have made a declared menu's Up/Down/Enter go nowhere, since the menu state implements
`IKeyboardClaimant` and would simply never have been asked. A hand-rendered menu never hit this, because
the host registered the menu itself as the claimant. The popover keeps Escape and hands everything else to
its content; null (the default, and every existing popover) declines exactly as before.

Additive: `RenderDropdownMenu` and the anchor fields stay, so nothing that calls them has to move yet, and
both paths register their rows under the shared `DropdownMenuState<T>.ListId` so a host matching on the id
sees the same thing either way.

### What moving to 9.3 gets a consumer

Concretely, and this is the reason to take it rather than sit on 9.2:

- **The call-order obligation is gone.** `RenderDropdownMenu` had to be called LAST in the render pass, and
  a caller who got that wrong got a menu painted under the chrome it belongs to with its clicks going
  elsewhere -- no exception, no warning, just a menu that half works. A declared `Dropdown` is a node in the
  tree like any other; the failure is unrepresentable.
- **Ten parameters become two.** `Dropdown(anchor, state)` against
  `RenderDropdownMenu(state, fontPath, fontSize, bg, highlight, text, border, viewportW, viewportH, maxHeight)`.
  The colours that are the same every frame become optional arguments with defaults.
- **The menu is placed where its trigger IS.** The rendered path anchors to coordinates captured when the
  menu opened, so a menu still open across a resize or a relayout hangs where the button used to be.
- **A hand-rolled popup beside it can be deleted rather than maintained.** The whole point of the node is
  that a consumer with its own popup mechanism -- a result list, a suggestion dropdown, a help panel doing
  a close-then-reopen-next-frame dance to get its z-order right -- can drop it and declare instead. In
  tianwen's case that is `OpenToolbarDropdown`'s switch, `PumpHelpPanel`, and two hand-built result lists
  that gain scrolling they never had.
- **Nothing is forced.** `RenderDropdownMenu`, `IsOpen`, `Open(x, y, width, ...)` and the anchor fields all
  still work, and both paths register rows under the same `ListId`. A consumer can move one menu at a time,
  or none, and still take the version.

## 9.2

**A control DECLARES, the engine BEHAVES, a host BINDS the platform once.** The library had most of the
behaviour and none of the routing: it can place a caret under a pointer, select the word under a second
click, cycle Tab in paint order and walk a list with the arrows, and a host had to write the dispatcher
that reached any of it. So every consuming surface wrote its own, each one slightly different, and there
was nowhere to put a `.Shortcut(...)` even if a node had wanted one. This is the first wave: the
declarations, and the seams beside them. Additive throughout -- and this time that claim covers the
metadata as well as the source, which is what the last entry's did not.

### Wave 1a

**`KeyChord` states the precedence rule once.** A key plus its modifiers, with
`BeatsFocusedField` on it: Ctrl, Alt or a function key reaches its node while a text field has the
keyboard, a bare letter or Shift+letter does not. That is the fact every host answered per key at the one
site that noticed -- a router carrying `if (key == F3) return false;` and a comment saying F3 is global,
beside a hand-written Ctrl+letter map that is not, beside a bare `F` meaning a filter cycle in one panel
and a typed letter in another. `Layout.Node.Shortcut` / `.WithShortcut(key, mods)` puts the chord on the
node. It is inert until the router lands, and deliberately so: a shortcut is matched against the PAINTED
tree, so a binding on a panel that is not on screen is inert without anyone saying so -- the same rule
`BlurIfUnpainted` and the keyboard claimant already follow, and the guard a hand-written map needs beside
every key.

**A press now carries where it landed.** `Layout.Node.OnPress` / `.Pressable(hit, onPress)` is handed a
`PointerPress` (position, button, modifiers, click count) and returns a `DragCapture` to own the gesture
until the button comes up, or null to decline -- in which case the click fires on release exactly as
before. `OnClick` is `Action<InputModifier>` and carries no position, so a slider, a scrub bar or a
divider could not arm its own drag from the node it was painted on: each cached its track rect in a field
beside the paint and armed a flag from the host's dispatcher, which puts the arming, the tracking and the
ending in three places that must agree about a gesture only one of them can see. One consumer had six such
rect caches and five drag flags; a divider added to one of its two dispatchers did nothing in the other.
With the press on the node, "draw == hit" becomes "draw == drag".

**Enter can differ from a click.** `Layout.Node.OnActivate` / `.Activatable(action)`, preferred by
`ActivateListCursor` over `OnClick`. A planner row where Enter pins the target and a click merely selects
it is ordinary rather than exotic, and until now `ActivateListCursor` was all-or-nothing on the click
handler, so such a list kept its Enter by hand and the cursor could not own the whole keyboard contract of
a list.

**A tooltip is a property of the node.** `Layout.Node.Tooltip` / `.WithTooltip(text)`, registered on the
region the node was arranged into; a node with a tooltip and no hit gets a region anyway, inert to presses,
because a statement about what is under the pointer has nowhere else to live. Three separate tooltip
painters were counted in one consumer, none of them with a hover delay, over two declarations
(`TabItem.Tooltip`, `DropdownItem.Tooltip`) this library owned and refused to paint. The painting is the
router's, in a later wave; the declaration is the half that was missing.

**`.Disabled(reason)` on any node.** `Layout.Node.DisabledReason` / `IsDisabled` /
`.Disabled(reason)` / `.Disabled(when, reason)`. The subtree's text and icons dim toward the background
they are drawn on, through the new `PixelWidgetBase.DimTowards` -- which is the rule `RenderDropdownMenu`
has always used for a disabled row, now called by both, because two copies of one rule is two greys that
can drift apart on the same screen. Everywhere else it was written by hand as "grey the text", and the two
halves that are not the colour went missing every time: the press has to be SWALLOWED (a disabled row that
lets the press through to the backdrop behind it dismisses the panel, which is to say it behaves exactly
like a working row), and the keyboard cursor has to step over it (a cursor parked where Enter will refuse
is a card that looks drawn and stops responding). So the region is registered with no handlers, a
`CursorKind.NotAllowed` cursor and the reason as its tooltip, `ClickableRegion.IsDisabled` says so, and
`MoveListCursor` / `ActivateListCursor` both decline it. A reason rather than a flag because the two facts
are one: something a reader cannot press with no explanation teaches nothing about how to make it
pressable.

**A list states its viewport by being arranged.** `Layout.Node.Scroll` / `.WithScroll(controller)` binds
the arranged rect through the new `ListScrollController.BindViewport(RectF32)` -- the viewport half of
`SetExtent` on its own, with the rows and the row height left to the consumer, since the engine cannot know
them. The region carries the controller (`ClickableRegion.Scroll`) and `PixelWidgetBase.ScrollTargetAt(x, y)`
answers "whose wheel is this" with the innermost one under the pointer. What it removes is the opening line
of every wheel handler -- "is the pointer over my rect" -- written once per scrollable, seventeen times across
eleven files in one consumer, each a second derivation of a rect the arrange pass already held.

**A list cursor can walk past its own viewport.** `ListCursor.Open(listId, index, count)` and
`event Action<int>? Moved`. `MoveListCursor` stepped only over rows the last paint REGISTERED, which is the
right rule for a list that paints all of itself and the wrong one for a list that paints only its window: a
twenty-row list showing five could not be walked past the fifth row, so the arrows stopped dead at the
bottom of the viewport. That is what blocked two virtualised lists from adopting the cursor at all when a
consumer swept for it. With a count the arrows clamp to `[0, count)` and may step onto an unpainted row,
raising `Moved` so the consumer can `EnsureVisible` it. The count does not weaken the reachability rule
where the paint is evidence: inside the span the paint covered, an unregistered or disabled row is still
skipped, and a list nothing painted is still unnavigable. Without a count nothing changes.

**A `Grid` can size its columns.** `Node.Grid.ColumnSizing` / `.WithColumns(Auto, Star(), ...)`: `Auto`
takes its own column's widest cell, `Fixed` is fixed, `Star` shares the rest, and an empty list is the even
split the grid has always done. That is what a TABLE is, and it is the one container a consumer kept
writing out -- a helper that measures its own column stops and places each cell by hand, with a comment
saying "the stops are measured, not assumed". True, and the measuring was the engine's to do. Measure and
arrange resolve the columns through one helper, so a grid's intrinsic width cannot disagree with its
arranged one.

**The measure seam.** `PixelWidgetBase.MeasureLayout(root, available, ...)` and `MeasureContext(...)`.
`Engine.Measure` has always been public and the widget base had no seam for it, so a widget that wanted one
built a `PixelMeasureContext` by hand -- a second statement of the font and the scale, free to disagree with
the one arrange and paint share. One consumer had 55 `MeasureText` call sites in 16 files and exactly one
use of `Engine.Measure`, in the single panel someone had wired up that way. A box should be the
MEASUREMENT of its content, not a sum of the constants its body happens to draw with.

**`IPixelWidget.CaretIndexAt`.** The base has implemented it since 9.1 and the interface did not declare
it, so a host routing a press over a field had no way to ask the widget that PRODUCED the hit -- and only
that widget can answer, the answer being measured through the renderer and fallback chain that drew the
text. A consumer wrote an interface of its own declaring exactly this one method, which is the shape that
says it belongs here.

**`InputEvent.MouseUp` carries modifiers and `MouseMove` carries the button held** (`MouseButton.None`
is new, numbered -1 so `Left` keeps 0). Every drag answered both from a field it set on the press and
cleared on the release. **Both records keep an explicit old-arity constructor, and both keep an explicit
old-arity `Deconstruct`** -- which is the 9.1 lesson, paid forward. **An optional parameter added to a
record's primary constructor DELETES the old constructor from the assembly**: 9.1 added one to
`HitResult.TextInputHit` and called the release additive, which was true of the source and false of the
metadata, so the published Console.Lib threw `MissingMethodException` on every terminal hit test -- invisible
on a dev box, where the sibling compiles from source and the package path is never taken. Console.Lib and
SdlVulkan.Renderer both construct a `MouseUp` and a `MouseMove`. And a trailing default does not save a
positional PATTERN either: a record's synthesized `Deconstruct` takes its arity from the primary
constructor, so `MouseMove(var x, var y)` stops compiling the moment a third parameter appears, defaulted
or not.

**And `HitResult.TextInputHit` gets back the one-parameter constructor 9.1 deleted**, which is the
incident itself and not a lesson drawn from it: `new HitResult.TextInputHit(field.State)` is what
Console.Lib 4.33's `CellLayout.HitOf` calls, so the published build throws on every terminal hit test
against 9.1. Restoring it here is what lets that build run against 9.2 with no rebuild. All of the above is
pinned by `InputEventCompatibilityTests`, whose reflection is the only thing that can see the difference -- a
three-argument call binds happily to a four-parameter constructor with a default, so nothing written in C#
can tell them apart.

**The naming collision, resolved the way this repo already resolves it.** `Shortcut`, `Tooltip` and
`Scroll` are properties, so the fluent setters are `WithShortcut`, `WithTooltip` and `WithScroll` -- a
method cannot shadow a property of its own name, and `WithCursor`, `WithGap`, `WithGaps`, `WithLineGap`
and `WithAutoRows` had all met the same wall before. `Pressable`, `Activatable` and `Disabled` keep the
adjective form `Clickable` established, their properties being named differently (`OnPress`,
`OnActivate`, `DisabledReason`).

### Wave 1b -- the text field behaves like a field

**Word motion, which every desktop text box has had for thirty years and this one did not.**
`TextInputKey` gains `WordLeft`, `WordRight`, `WordBackspace` and `Cut`, mapped from Ctrl+Left,
Ctrl+Right, Ctrl+Backspace and Ctrl+X by `InputKey.ToTextInputKey` -- which is where a chord becomes a
meaning, once, so a cell host and a pixel host cannot come to different conclusions about the same
keyboard. `TextInputState.MoveCaretToWordBoundary(direction, extend)` is the motion, over the same
`IsWordChar` the double-click selection uses: a Ctrl+Left and a double click are two ways of asking what
a word is, and answering them separately is how they come to disagree about a hyphen. Both directions
land on the START of a word, so they are inverses over the same text -- the plausible alternative
(right stops at the end of the word it was in) makes a walk take twice the presses it looks like, and
reads as the caret drifting rather than as a bug.

Shift rides BESIDE the key rather than inside it: Shift+Ctrl+Left is Ctrl+Left with the selection
following, not a fifth member of the enum, so `TextInputState.HandleKey` gains an optional `extend`
rather than the word half of the enum doubling. The plain arrows deliberately still collapse a
selection -- teaching them to extend changes what Shift+Left does for every existing consumer at once,
and that is a decision, not a side effect of a new parameter.

Cut is spelled as its two halves in `TextInputInteraction.HandleKey`: copy the selection through
`SetClipboardText`, then delete it through the field's own Delete case. One expression for "the selected
text" is what keeps a cut and a copy putting identical characters on the clipboard.

**A long value scrolls inside its field.** `TextInputRenderer` drew every field from its first character
and let the rest run off the right-hand edge, so typing past the width of the box put the caret outside
it and the characters over whatever was painted next door -- which is the state a field is in most often
once it holds a path, a URL or a long name. It now holds the CARET in view and slides the value under
it. That is one number, `TextInputState.ScrollOffsetPx`, and it lives on the field rather than in the
static renderer because several fields are on screen at once, each scrolled to its own caret, and the
offset has to survive between frames.

Two things fall out of it that are not optional. `CaretIndexAt` adds the offset back before it searches
the prefix widths, because the click mapping has to undo exactly the shift the paint applied or a press
on a scrolled field resolves to a character the pointer is nowhere near -- pinned by a round-trip test
over every boundary of a value three times the field's width. And the run is CLIPPED while it does not
fit, because it now starts left of the text box and `DrawText` draws from wherever it is told without
stopping. A value that fits takes no clip and no measurement at all, so every field that rendered
correctly before renders identically.

**`TextInputFocus.Focus(input, initialText)` selects the seed**, as its own documentation already
promised. Seeding without selecting puts the caret at the end of the value, so the first keystroke
appends to it -- almost never what "edit this number" means. The callers who had noticed were each
following the call with their own `SelectAll`; the ones who had not simply behaved differently, which is
the shape of bug an owner exists to make unreachable. Seeding and selecting are one act, so they are one
call.

**Two declarations a tree could not make.** `Layout.Content.TextInput.FocusOnOpen` (builder
`TextInput(state, ..., focusOnOpen: true)`) is a field asking for the keyboard as it appears, instead of
a signal posted by hand from wherever the panel was opened. The painter only REPORTS the request, on the
region it registers (`ClickableRegion.FocusOnOpen`): the rule it feeds -- the first painted field that
asks, once, since it was last not painted, and never off a field being typed in -- can only be applied
after the frame is painted, because "is the focused field still on screen" has no answer while the frame
is still being drawn. That is the same moment, and the same knowledge, `BlurIfUnpainted` already needs.

`Layout.Content.Text.Selectable`, with a `.Selectable()` modifier on a Text leaf, marks a read-only run
as content a reader may want to take away. A raster host draws glyphs into a texture, so there is
nothing to select unless the run reaches the host's selection layer -- the path a `LinkHit` already
takes. Until now only a link could get there, so a coordinate or an error message drawn in a panel was
untakeable by construction. The two declarations compose: a marked link keeps its `Href` and is still an
anchor.

**The README's "undo" is deleted.** There is no undo stack, there never was one, and nothing has asked
for one. A false claim in a feature list is worse than a missing feature, because it is the one thing a
reader will not think to check.

Additive throughout: every new member is new surface, `HandleKey`'s `extend` and the builder's
`focusOnOpen` are trailing and defaulted, and the enum's new members are appended rather than slotted in
beside their plain counterparts -- renumbering `Paste` to keep the list tidy would change what an
already-compiled consumer's constant means.

### Wave 2: the slider and the popover

**A slider is now a leaf, not six re-implementations of one drag.** `Layout.Content.Slider(SliderState)`
is the node IS the control precedent `TextInput` already set, applied to the other control every consumer
had opted out of the region model for: `OnClick` carries no position, so a track slider could not arm its
own drag the way `OnPress` now lets it, and every one of them instead cached its track rect beside the
paint and armed a flag from the host's dispatcher (six such caches counted in one consumer, each free to
disagree with the rect the engine actually arranged). `Builder.Slider(state)` is the whole declaration,
`Star` width by default (unlike `TextInput`, which has a placeholder-shaped content width to shrink to
under `Auto` and a slider has none).

`SliderState` is caller-owned and mutable, the same precedent `TextInputState` sets: `Value`, `Min`, `Max`,
a `Step` (0 = continuous), `Enabled`, and an `OnChanged` called with the new value. `PaintLayout` draws the
leaf through the SAME `DrawTrackSlider` bar/fill/handle implementation every hand-painted track slider
already uses (extracted into a private `DrawTrackSliderVisual` so there is exactly one such drawing,
whichever way a slider is painted) and registers a `HitResult.SliderStateHit(SliderState)` whose `OnPress`
claims the drag: the press itself, and every move until release, map their X through the existing
`TrackFrac` onto a new value, clamped to range and rounded to `Step`, and call `OnChanged`, including on
the press, which is what lets a plain click jump the handle rather than only a drag going anywhere, the
behaviour every hand-painted track slider's own mouse-down already gave it.

`SliderState.Enabled` is the content's own disabled flag (a caller silencing this one slider without
touching the row around it), and folds together with the ambient `Node.DisabledReason`: dims the
fill/track/handle toward the background behind it and registers the region with no press bound, so a
disabled slider still occupies its place and swallows a press rather than letting it fall through, exactly
as a `Disabled` subtree already does for a button.

Additive throughout: `Content.Slider`, `SliderState`, `HitResult.SliderStateHit` and `Builder.Slider` are
new surface, and the only change to an existing member is `DrawTrackSlider`'s body being split behind a
new private helper with byte-identical behaviour at every existing call site.

**A popover costs one obligation instead of five.** `Builder.Popover(anchor, content, state, side,
backdrop)` returns the whole thing: content floated beside the anchor over a full-bleed backdrop that
dismisses, displayed only while `PopoverState` is open. The five were a flag, that backdrop, a placement,
an Escape route and a line in the host's dispatcher, and forgetting any one of them was SILENT, because
the overlay still opened, still drew and still took clicks, and only the key that should have dismissed
it went missing. `PopoverState` is `IKeyboardClaimant` with `IsOpen`, `Open`, `Close`, `Toggle` and a
`Closed` event; it closes on Escape and declines every other key, including while already closed, which is
what makes the never-cleared claimant slot safe to leave stale.

`Layout.Node.Popover` carries the state and the painter honours it: a closed popover paints nothing, itself
and its whole subtree, and an open one claims the keyboard by being painted and sets
`WindowUiSettings.PointerOwner` to its content rect, which confines HOVER so what sits behind a popover
stops lighting up under the cursor. Clicks are untouched, since the region tracker already hit-tests in
paint order and the backdrop takes them. `PointerOwner` is cleared once per PAINT CYCLE rather than once
per widget, because a per-widget clear lets the second widget of a window wipe an owner the first had just
painted.

**A cycle is not `FrameId`, and the first cut of this got that wrong.** It cleared when the id CHANGED,
which is correct only for a host that advances it; `FrameId` is optional and starts at 0, so on a host
that leaves it there the first paint cleared and every later one returned early. An open popover then
owned the pointer for the life of the process, and every hover in the window died the first time one
closed. The cycle is now derived from the widgets themselves: it ends when a widget begins a frame a
second time, which asks nothing of the host and still lets a popover in one widget confine hover in the
widgets painted after it. Caught by the first consumer to adopt popovers, and pinned by
`AClosedPopoverStopsOwningThePointerOnAHostThatNeverMovesTheFrameId`, which paints repeatedly and never
moves the id, the shape every other test here was missing.

**`Node.Anchored` can place against a rect that is not its parent.** The new `Anchor` parameter, and
`Builder.AnchoredTo(anchor, child, side)` beside it. With an anchor a side means just OUTSIDE that edge
(a popover under its button); without one it keeps meaning just inside the parent's edge (a panel pinned
to the bottom of a pane), and the clamp is into the parent either way, which is what keeps a menu opened
from the rightmost button in a bar both under its button and on screen. That last case is the one the
hand-written placement in a consumer got wrong twice.

Additive, with the binary-compatibility guard 9.1 taught: `Node.Anchored` gained a parameter, so it
carries an explicit six-argument constructor AND an explicit six-element `Deconstruct`, because a record's
synthesized members take their arity from the primary constructor and a trailing default does not help a
caller compiled against the shorter one, nor a positional pattern, which resolves by arity. `AnchoredTo`
is a new method rather than another optional parameter on `Anchored` for the same reason.

### Wave 3: the router

**`InputRouter` is the dispatcher the three earlier waves exist to make possible.** The library could
already place a caret under a pointer, select the word under a second click, cycle Tab in paint order,
walk a list with the arrows and close a popover on Escape. None of it ran unless a host wrote the routing
that reached it, so every surface wrote its own and they disagreed: one carried `if (key == F3) return
false;` with a comment calling F3 global, beside a hand-written Ctrl+letter map that was not guarded at
all, beside a bare `F` that meant a rating-filter cycle on one panel and a typed letter on another. The
routing is the same on every surface. Only the platform binding is not, and that stays with the host:
`FocusChanged`, the clipboard delegates, a call to `AfterPaint` once the frame is drawn, and `Unhandled`
for the keys an active tab genuinely owns.

`new InputRouter(ui, tracker, requestRedraw)`, with `Widgets` (the frame's widgets, in paint order),
`Unhandled`, `GetClipboardText` / `SetClipboardText`, `ActiveSearch`, an `OpenUrl` event and a
`ShortcutFired` event; `Handle(evt)`, `AfterPaint()`, `CursorAt(x, y)` and `Tooltip`. The order is fixed,
and every branch of it is pinned by a test of its own:

- **A press** walks the regions top-most first. A field is focused with its caret placed where the press
  landed, and the gesture is taken, so dragging out of it extends the selection; a link raises `OpenUrl`;
  a node with `OnPress` is handed the press and may return a `DragCapture`, or decline and fall through
  to its click; anything else runs its click. A press that is not on a field then blurs the focused one,
  AFTER the dispatch, so a button reading the field beside it still reads what the reader saw.
- **A move** goes to a gesture in flight, carrying the button and the modifiers the PRESS was armed with.
  Otherwise it states the pointer on every widget and asks for a redraw only where a hover background or
  a tooltip actually changed, motion being no reason to draw a frame by itself.
- **A wheel** goes to the innermost list under the pointer that declared `.WithScroll(controller)`. This
  is the seventeen "is the pointer over my rect" handlers, across eleven files in one consumer, becoming
  none.
- **A key** goes to an open popover first, then to a painted node's declared `Shortcut`, then to the
  focused field, then to the host. A match focuses a field (seeded and selected), activates a node, or
  toggles a popover.
- **`AfterPaint`** blurs a focused field that is no longer painted, answers the first `focusOnOpen`
  request from a field that has not had one since it last appeared (and never off a field being typed
  in), and expires a tooltip whose region has gone. The hover delay those tooltips were missing is
  `TooltipDelay`, measured on a settable `Clock`, a delay being the one thing here that cannot be driven
  by feeding the router events.

**The precedence rule is the whole point, and both directions are pinned separately.** A shortcut reaches
its node ahead of a focused field exactly when `KeyChord.BeatsFocusedField` says it may. Wrong one way,
Ctrl+F cannot reach a search box while another field has the keyboard; wrong the other, a bare letter
typed into a field fires the application binding for that letter instead of appearing in the box. One
test can only see one of those, so there are two, and each was watched failing with the guard removed.

**A shortcut is matched against the PAINTED tree**, so a binding on a panel that is not on screen is
inert with nobody saying so. One thing underneath it had to be corrected for that to be true:
`PaintLayout` retained the whole ARRANGED array, and a closed popover is measured and arranged and never
drawn, so its rows were in the retained set. The capture now happens past the closed-popover skip.
`GetCapturedLayout` therefore means what its own documentation already claimed, a shortcut inside a
closed popover is inert while the same one inside an open popover fires (pinned both ways in one test),
and damage-based repaint gets the transition it was missing, an opening popover being nodes that appear
rather than nodes whose signature never changed.

**`IPixelWidget` gains what a router reads back from a paint**: `CollectPaintedRegions(into)`,
`CollectPaintedNodes(into)`, `Pointer`, `ScrollTargetAt(x, y)` and `HitTestCursor(x, y)`. The two collect
methods fill a caller's buffer rather than returning a list, being on the pointer-move path.
`CompositeWidget` overrides all of them, which is the silent miss that class already exists for: a
child's regions live on the CHILD, so a router asking only the composite would find no controls, no wheel
target and no cursor, and would leave every child's hover unlit because nothing told the child where the
pointer was. `PixelWidgetBase.Pointer` and `ScrollTargetAt` became `virtual` for that, and
`CompositeWidget.PaintedRegions()` is now the snapshot form of `CollectPaintedRegions` rather than a
second walk of the same children.

Additive, apart from those two members becoming virtual, which no already-compiled caller can tell apart.
No record changed, so no constructor or `Deconstruct` arity is at stake this time. Adding to
`IPixelWidget` does break an implementer that does not derive from `PixelWidgetBase`, exactly as
`CaretIndexAt` did in wave 1a; no such implementer exists in this repo or in the siblings.

## 9.1

**A pointer can reach the caret.** A text field has had a full selection model since it was written —
an anchor, `SelectWordAt`, `SelectAll` — and no way to drive any of it with a mouse, because nothing
mapped a position to a character. A click could focus a box and nothing else: double-clicking a word
selected nothing, dragging selected nothing, and there was no gesture at all that selected what was
already in a field.

`TextInputRenderer.CaretIndexAt` is the missing direction, and it is deliberately the inverse of the
measurement the paint places the caret with rather than a second one. It measures prefixes through the
same fallback chain the text was drawn with — with a fallback in play the primary face reports zero
advance for a glyph it lacks, so a mapping through the primary alone collapses every position past the
first CJK character onto one index — and it binary-searches them rather than walking, since prefix
widths are monotonic in the boundary index. A shaped run is not the concatenation of its glyphs, so
summing advances would be the wrong question; the width up to a boundary is the one the caret already
answers.

`TextInputRenderer.TextOriginX` states where the glyphs start, joining `HorizontalPadding` and
`LeadingRoom` as geometry declared once and read by everyone. It now has three readers: the measure
pass, the paint, and this.

`TextInputInteraction.HandlePointer` is the rule — one click places, two select the word, three or more
the field, shift or a drag extends — and it takes an INDEX, not a coordinate. That is the seam between
what every surface shares and what none of them do: which character a point falls on is a property of
how that surface laid the text out (glyph measurement on a pixel host, a column subtraction on a cell
one), while what a second click means is the same everywhere, and was the half missing on every surface
at once. `TextInputState.MoveCaretTo` is its counterpart to the arrow keys.

`HitResult.TextInputHit` carries a `TextInputGeometry`: the field's left edge and the face it was drawn
with, stated by the paint that drew it, for the reason `LinkHit` carries its URL — it keeps the drawn
region and the clickable region the same arranged rect. A host that re-derived the text origin would be
keeping a second copy of the field's insets, and a caret landing a padding-width off the pointer is not
obviously a bug, it just feels wrong. `PixelWidgetBase.CaretIndexAt` resolves a hit through the
widget's own renderer and fallback chain, so the answer cannot disagree with where the caret was drawn.

Additive throughout: the new `TextInputHit` component is optional and every existing construction of it
still compiles.

## 9.0

Two halves of one idea: the content transform reaches the last backend that ignored it, and the
scalar the pre-layout scale used to travel as is retired. Breaking — see
[MIGRATION.md](MIGRATION.md).

**`RgbaImageRenderer` applies `ContentTransform`** — the software backend was the last one that stored
it and drew as if it had not. A caller keeps drawing in content coordinates and the finished image
comes out turned, text included: a glyph's pixels are mapped individually, so the glyph itself rotates
rather than its box being relocated.

There is no projection to fold the transform into here, so the mapping happens where pixels are
written — which is affordable only because the transform is constrained. A quarter turn takes an
axis-aligned rect to an axis-aligned rect, so a rectangle fill is still one rectangle fill, and a blit
is a permutation of the buffer: no resampling, no holes, no second buffer. `RgbaImage` gained
`SetContentTransform`, `MapRect`, `MapPixel` and `IsContentMapped` for the paths that write `Pixels`
directly.

**A scale other than 1 is refused, not resampled** (`NotSupportedException`). This is the post-layout
application, and a scale is the one component that cannot be applied to finished pixels without
inventing some. A transform that should reflow — DPI, zoom — belongs in the measure context, applied
to design units before layout resolves them. Refusing says so at the point of the mistake.

**Nothing changes for anyone not using it.** The identity path is byte-for-byte what it was, which is
asserted rather than assumed, and a renderer that is never handed a transform never takes a new branch.

**The scalar `dpiScale` is retired as the currency between components.** `ListScrollController`,
`TapOrDragGesture`, `TabBar` and `FloatingPalette` each took a bare float and kept a copy of a number
the measure context already owned — a second home, free to drift the moment a display changed. They
now exchange a `DesignScale`, which the context hands out (`PixelMeasureContext.Scale`) and
`PixelWidgetBase` exposes as `Scale`.

It carries **two axes**, and that is the point rather than a detail. A single scalar silently asserts
that a design unit is square. It is on a pixel surface and it is not on a terminal, where a cell is
about 8 units across and 16 down — so a caller multiplying by "the" scale was right only when the unit
happened to be square. The same assumption is what the post-layout ordering rule warns about from the
other end.

**The host's set-point is deliberately still a float.** A window really does have one DPI, so
`WindowUiSettings.DpiScale` and `PixelWidgetBase.DpiScale` stay exactly as they were, the latter still
virtual so a composite can propagate. What was retired is the scalar as the thing components pass to
each other, which is where the drift lived — not the number a host sets.

`TapOrDragGesture.Arm`'s `slopPx` is now `slopDesignUnits`, because it was never pixels: it is scaled.

**Later in 9.0: the declared `SharpAstro.Fonts` floor moves to 1.12.901, the build that takes
`SharpAstro.Png` 3.14.** Nothing in this repo had to change for that — the pin is `1.12.*` and floats
onto it on its own. The *publish* is the point. A package declares the floor its own pack resolved, and
NuGet hands a consumer exactly that floor for a transitive dependency, never the newest: 9.0.2941 was
packed against Fonts 1.12.881, which declares `SharpAstro.Png` 3.8.701, so every consumer that reaches
Png only through DIR.Lib got a decoder six published families behind the Codecs repo, and would have
kept getting it however often Fonts.Lib republished. Only a DIR.Lib publish moves that floor. No API
change, so it rides the 9.0 build counter rather than taking a minor.

## 8.21

**`ActivateListCursor` answers whether the row was ACTED on, not whether it was found.** It had
returned true whenever it located the cursor's region, handler or not — the same answer for "I acted
on this row" and "I found it". That breaks `HandleListKey`'s contract, where false is what lets a key
through to the host, so Enter over a handler-less row was swallowed silently, there being no handler
to notice it went missing. Such rows are legitimate: one registers so the cursor can reach it and an
inspector can name it, while its host acts on the pointer release elsewhere. The arrows are untouched.

*(This entry was written after the fact — 8.21 shipped without one.)*

## 8.20

**A list a layout tree declares is now navigable from the keyboard, with no state beside it.** A row
that says `.Clickable(new HitResult.ListItemHit("views", i), …)` — the binding it needs for the mouse
anyway — is row `i` of the list `views`, and that one statement is enough for the arrows to reach it,
for Enter to act on it, and for `.BgFocus(colour)` to light it.

`PixelWidgetBase.ListCursor` is the keyboard's counterpart of `Pointer`, and resolves the same way:
against the regions the last paint registered, so what the arrows reach and what a click reaches
cannot be two different lists. `MoveListCursor`, `ActivateListCursor` and `HandleListKey` (Up, Down,
Enter) are the whole of it; `Layout.Node.FocusBackground` is resolved in the painter beside the hover
fill it mirrors, against the rect the engine arranged.

**The reachability predicate disappears.** A row a reader cannot act on is not clickable, so it
registers no region and the cursor steps over it — nothing beside the list has to say so, and nothing
can drift out of step with it. That predicate, written by hand next to every list, is what leaves a
card looking drawn and not responding: the highlight is parked on a row nothing will act on.

A step goes to the NEAREST painted row in its direction rather than to index-plus-one, because the
indices are the list's and a list that omits its unreachable rows has gaps exactly where a step must
not stop. An index of -1 means the reader has not moved yet: it paints nothing, the first arrow lands
on the first row, and Enter before any arrow acts on the first row.

Escape is deliberately not included — closing is the widget's own business, and a shared answer would
be wrong for most of them. Inert for every existing consumer: a widget that never opens a cursor has
one in no list, so nothing matches and every node keeps its ordinary background.

## 8.19

**A palette dropped on a different edge now keeps where along that edge it was dropped.** 8.18's
`SnapOnRelease` carried `OffsetAlong` across the change, and the offsets mean different axes on either
side of it: floating, along is X; pinned to a side, along is Y. So a palette dragged from the right
edge to the left arrived with an along of ~900 — an X — which was then read as 900 pixels DOWN the
left edge, clamped back to the top, and the drop looked ignored.

Both offsets are re-derived from the panel's own rect now, which is the one thing that means the same
before and after. `SnapOnRelease` takes a `dpiScale` for it, and still reports whether the SIDE
changed — but it updates the offset either way, so a panel released further down the edge it was
already on slides there rather than staying put.

`Unpin(panelRect, contentRect, dpiScale)` is the mirror, for the grip press that lifts a panel off its
edge before a drag: same conversion, the other way. Seeding a drag from the stored offsets instead
makes the panel jump the moment the grip is pressed.

Found by driving a consumer's palette through its debug inspector rather than by reading the code:
it docked to the right edge and lost its position along it, which no unit test at the time asked about.
## 8.18

`FloatingPalette` learns the two things a palette the reader can re-dock needs, which were the named
omissions when it landed: **which edge it is on**, and **a placement that can be stored**.

- `FloatingPaletteState.Side` is now state rather than a `Build` argument, because a drag CHANGES it.
  Null means the panel floats free of every edge, which is the state a drag passes through.
- `SnapOnRelease` takes the edge a panel was released near, over the pure `SnapSideFor`. Left and
  right are tested ahead of top, so a panel released into a corner pins to the side, where a tall
  strip belongs.
- `DragTo(x, y, scale)` and `PressGrip(x, y)` move in both axes. Pinned, only the along-edge component
  applies — the edge owns the other one; free, the pair is simply the position.
- `NoteArranged(panelRect, contentRect, scale)` reconciles both offsets, and `DrawnOffsets` is the
  pure rule under it. Which coordinate is "along" depends on the side, and the obvious form — one
  ternary on "is it horizontal" — is right for the pinned states and wrong for floating, where along
  is X and across is Y. A consumer that wrote it that way had a panel that could only travel the
  diagonal.
- `PalettePlacement` is the whole placement as one storable value, with an invariant-culture round
  trip. An unrecognised side is REFUSED rather than read as "floating": reading it as a float would
  strand the panel at a pair of coordinates that meant something else.
- `AllowCollapse` turns the grip's double-click off, for a palette with nothing worth collapsing — a
  strip of icon buttons IS its own title bar, so the gesture would only be a way to lose it.

Existing callers are unaffected: every new parameter is an overload or a defaulted property, and a
`Build` that names its `side` still wins over the state.
## 8.17

Takes SharpAstro.Fonts 1.12, where a font can no longer take the process down with it.

TrueType's `CALL` and `LOOPCALL` run a function body by recursing the hinting interpreter, and nothing
bounded the nesting. A font is free to define a function that calls itself, and one embedded in a PDF
does: it recursed about 600 frames deep and exhausted the machine stack. 1.12 caps the nesting at 128
frames and abandons the glyph program when it is exceeded, so the glyph falls back to its unhinted
outline — which is what FreeType does with the same input.

This is a crash fix, not a rendering difference a caller gets to weigh up. A .NET stack overflow is
not a catchable exception: the process died with no exception and no stack trace, so no amount of
defensive catching above the interpreter could have helped. It is reachable from any hinted
rasterization of such a face, which for a library whose callers render fonts embedded in arbitrary
documents means it is reachable from untrusted input.

## 8.16

`FloatingPalette` — a floating, grip-dragged, collapsible palette of toggle rows, as a `Layout.Node`
tree plus the pure rules around it (`FloatingPaletteState`, `PaletteItem`, `PaletteColors`).

Hoisted out of two independent implementations of the same panel — a PDF viewer's tool palette and an
astronomy app's sky-map layer panel — which had already diverged on exactly the parts that are easy
to get wrong. Those are what this pins:

- **The clamp reconciliation.** `Anchored` clamps a panel into its rect, so the consumer-owned
  `offsetAlong` and the drawn position diverge wherever the clamp bites, and that stays invisible
  until the panel's HEIGHT changes: collapse it, the clamp stops binding, and the title bar jumps to
  the stale offset. `FloatingPaletteState.NoteArranged` writes the drawn offset back every frame,
  which is the only thing that keeps the two from disagreeing.
- **A collapsed panel recedes far less than an expanded one** (0.85 against 0.40). Rolled up, the
  title bar IS the panel, so the expanded floor fades the only thing left of it.
- **A collapsed bar still carries state** — `LAYERS 7/10`, not just a name.
- **A grip drag has nothing but successive presses and the last pointer position to work with**, so
  `PressGrip` times its own double-click. A host that dispatches a widget's clickable regions from
  the mouse-DOWN hands those callbacks the modifiers and nothing else: no position, no click count.
- **An unavailable row is drawn and dimmed, never dropped.** A row that comes and goes moves every
  row under it, and an absent row says nothing about why the thing is unavailable.

Drawing stays the consumer's: `Build` returns a tree and touches no surface, so a palette's geometry
and its click bindings are testable with a stub measure context and no GPU.

## 8.15

**A pictograph is drawn from the emoji face even where the text face covers it.** `FontFallbackResolver`
asked one question, "who covers this codepoint", and answered it in role order, so a text face that
happens to carry a pictograph outline won by position. U+2615 HOT BEVERAGE is the case that found it:
DejaVu Sans has a real 428-byte glyph for it, so a coffee cup beside a label came out as a small
monochrome cup while every browser draws the colour emoji, and the app's own emoji face was never
consulted. Unicode already records which of the two a codepoint is FOR (`Emoji_Presentation`, UTS #51),
and `TryResolveFont` asks that first now: a rune whose default presentation is emoji resolves to the
declared `EmojiFontPath` where that face covers it, and to the primary otherwise. `PrimaryCoversAll`
answers the same question, or the fast path would draw the line in one face and undo it.

Narrow in three deliberate ways. It applies only to a resolver built by `FromRoles`, since a bare
fallback list declares no roles and an existing caller's answers are byte-identical. It can never lose a
glyph: a declared face that lacks the rune is skipped. And the property itself is narrow, which is the
point -- the marks a UI already draws are text-default and do not move (U+2713 and U+2714 check marks,
U+2605 star, U+26A0 warning sign, U+2744 snowflake, the arrows and triangles), while what flips is the
set always meant to be a pictograph (U+2615, U+2705, U+274C, U+26C5, U+2B50, and essentially everything
above U+1F000). Measured over the 73 distinct non-ASCII codepoints in one consumer's four UI projects:
exactly ONE changes face (the coffee cup), and seventeen more are emoji by default but absent from the
text face, so they already came from the emoji face and are unaffected.

**`EmojiPresentation`** is that Unicode property, public: `IsDefaultFor(Rune)` / `IsDefaultFor(int)` over
a table generated from the Unicode Character Database by `tools/gen-emoji-presentation` (81 merged ranges
over 1219 codepoints, emoji-data 17.0). Generated rather than hand-written because a missing range is
invisible -- it leaves a pictograph drawn from the text face, which reads as a font choice rather than a
bug -- and because the set grows with every Unicode release. Explicit presentation selectors (U+FE0F /
U+FE0E) are still not honoured: those are a property of a SEQUENCE, and this asks about one codepoint.

Pinned by `EmojiPresentationTests` (the table's shape, the binary search against a linear scan over every
codepoint it could claim, and both halves of the line) plus five `FontFallbackResolverTests`, two of which
fail with the rule removed while the twenty older ones stay green.

## 8.14

**A selection no longer hides the text it selects.** `TextInputRenderer` drew the run and then filled the
selection rectangle on top of it, so at the default alpha of 180 the selected characters kept 29.6% of
their contrast: a field that opens with its contents selected read as an empty box with a coloured block
in it. The fill now goes down BEFORE the glyphs, which is the conventional order and costs nothing.
Measured on the test fixture as mean ink contrast against its own local background: 125.3 unselected,
106.5 with the highlight underneath, 37.1 with it over the top. No highlight colour can fix the old
order, since the ink is beneath it. Pinned by
`LayoutTextInputTests.SelectedText_KeepsItsContrast_BecauseTheHighlightIsPaintedUnderTheGlyphs`.

**`InputEvent.KeyDown.Repeat`**, so a host can say whether an event is the OS auto-repeating a key that is
still held rather than a fresh press. A TOGGLE bound to a key must ignore repeats, or holding the key
flips it at the repeat rate; a STEP wants every one of them, which is what auto-repeat is for. Only the
platform can tell them apart, so the fact has to travel on the event. Init-only rather than a third
positional parameter: consumers match this record as `KeyDown(var key, var mods)` in dozens of places and
a third element would break all of them. A host with no repeat information leaves it false.

**`InputEvent.KeyUp`**, the other half of the press, for a binding whose meaning is "while held" rather
than "on press": hold to pause a running comparison, hold to reveal an alternate reading, hold to nudge.
Without it a consumer can only infer a release from a timer or from repeats stopping, and both are wrong
the moment the window loses focus mid-hold. A separate record rather than a flag on `KeyDown`, because
every existing consumer matches `KeyDown` to mean "a press happened" and a release arriving through that
type would fire all of them a second time. A host with no release information sends none, and any
consumer that does not match it is unaffected.

## 8.13

**BEHAVIOUR CHANGE: text sits on the FACE's baseline, not on its own ink.** Every vertically-centred run
moves slightly, and runs that used to disagree now line up.

`DrawText` placed the baseline by centring the measured bounds of the run it was given -- so the baseline
depended on the text. A run of "a" landed at one height, "b" lower because its ascender inflated the box,
"g" higher because its descender did. Nothing looks wrong in one label. It is only when several are drawn
independently at the same size that the row stair-steps: a chess board's file letters a-h step at b, d and
g, and a toolbar steps wherever one caption happens to contain a descender.

`ManagedFontRasterizer.GetVerticalMetrics(fontPath, fontSize)` is new: the face's own hhea ascender and
descender scaled to the size, with descent returned as a positive DEPTH rather than hhea's negative
offset. Null for a face that declares no hhea, and every caller falls back to the run's ink there, because
that is the only information left and an invented ratio would be a worse answer that is harder to notice.

`TextBaseline` is new and is where the formula now lives -- `LineHeightFactor`, `LineHeight(fontSize)` and
`WithinLine(lineHeight, ascent, descent)`. It existed in four places before: `RgbaImageRenderer`,
VkRenderer and WebGlRenderer each wrote it out (the last with the comment "identical formula across
RgbaImageRenderer / VkRenderer / here"), and `MathLayout.GlyphBox` carried a fourth copy INVERTED, solving
for the rect that puts a glyph's baseline where math layout asked for it.

That fourth copy is why this is not a one-line change. GlyphBox reconstructed DrawText's formula from a
comment, and its own remarks say it exists to fix this very bug for math -- by compensating at the call
site instead of at the source. Fixing the source made the compensation double-count and lifted every math
glyph, which looked exactly like "the maths baselines changed, bless them" and was not. GlyphBox now
inverts the shared formula with the same face metrics. Its `_height`/`_depth` stay ink-derived on purpose:
math layout STACKS by real extents (a fraction bar and a script sit off the ink, not off the em box), so
those are the right numbers for layout and the wrong ones for placement.

Seventeen of the thirty-two math baselines went back to matching byte-for-byte once the inversion was
fixed, which is the evidence that it is right. The other fifteen moved by at most ONE pixel, top edges
unchanged, from `MathF.Floor` on the rect top landing the other side of a boundary -- pre-existing
quantisation, not misplacement. Those were re-blessed.

For WebGl this also brings the rastered text into agreement with `CanvasTextLayer`, the selectable DOM
overlay drawn over it, which has always centred by CSS line box -- i.e. by font metrics, the
content-independent way.

## 8.12

`Node.Anchored` — one child placed at its own measured size somewhere inside a rect, rather than
filling it or taking a share of it. A floating panel over a canvas: a tool palette, a HUD, a chip
following a pointer. `Overlay(page, Anchored(palette, DockSide.Right, offsetAlong: y))`.

Every consumer that floats a panel had written the same three things by hand: a switch turning a dock
side into a coordinate, the reader's offset along that edge, and a clamp keeping the thing on screen
when the window, a sidebar, or the panel itself moves. All three are arithmetic against a rect the
arrange pass already holds, and the switch is where they drift — one consumer's version pinned the
wrong coordinate for a side for as long as that side had existed. `offsetAlong` stays consumer-owned
state a drag updates, exactly as `Split.FirstExtent` is.

It measures to its CHILD, not to the space it floats in, so nesting one inside a stack reserves the
panel rather than the canvas. The clamp's upper bound is guarded against its own lower bound, because
a panel LARGER than the space left for it inverts the range — a window dragged narrow, or a sidebar
opening under a wide palette — and a clamp whose max is below its min either throws or silently jumps
to the wrong edge. `Clamp: false` is there for a child meant to overhang, such as a drag chip tracking
a pointer past an edge.

`IconKind.Pan` (four barbed arrows from a centre) and `IconKind.IBeam` (a stem with a serif at each
end) join the family, both earning their place the way `Plus` did — a consumer was drawing its own for
a tool palette. Both are stroked rather than filled: `Pan` reads by its arms reaching out, and a
filled version is a blob with four bumps. `IBeam` is the second kind after `Minus` that cannot ink its
full square, being tall and narrow by definition; its serifs are load-bearing, since a bare stem at
chip size is a separator.

`PixelWidgetBase`'s icon drawings move to `PixelWidgetBase.Icons.cs`. Nothing changed — they are the
one block in that file which grows with a LIST rather than with the widget, and the set had reached a
third of it without any of that being about being a widget.

## 8.11

`IconKind.Search` -- a lens with a handle -- and `Content.TextInput.LeadingIcon`, which draws a mark
inside a field at its leading edge with the text starting after it.

The kind earns its place the way `Plus` did, by consumers already drawing their own: one had
hand-rolled a lens from an ellipse and a line for a marquee-zoom tool and wanted a second for the
field its search bar is built around. On a cell surface the shape is one of the few pictograms a
terminal font is genuinely relied on to carry (U+1F50D, with U+2315 for a narrow cell).

It is the one kind whose weight comes from a **pen** rather than from its coverage, because a filled
blob at chip size is a dot with a stalk and the ring is the whole reading. It is also the only mark in
the family that meets its bounding box on a diagonal -- the ring's arc up-left, the handle's tip
down-right. That cost a fix on the way in: the handle's far end has to be offset by the full extent on
each axis, not along the diagonal, or it reaches only 0.71 of the way and the mark sits in the middle
of a square of nothing.

`LeadingIcon` belongs to the FIELD rather than being a sibling in the row, because a field paints its
own background and border: a mark placed beside it lands outside the box and reads as a button next to
an input. Inside, the box still spans the whole rect and only the text is inset, so `textX`/`textW` are
the only two things that move -- the caret, the selection, the preedit and the hit region all follow
from them already.

The room it needs is stated once, as `TextInputRenderer.LeadingRoom`, for exactly the reason
`HorizontalPadding` is: the measure pass has to reserve it and the paint has to leave it, and a literal
in each is the shape where a later tweak to one silently mis-sizes the other. A field with no mark
reserves nothing and paints byte-identically to before.

The mark takes a **cap height** (`TextInputRenderer.LeadingIconRatio`), not the x-height 8.10 gave an
unsized icon beside a run, and the difference is the point: a caret next to a label MODIFIES that
label -- it is punctuation on a phrase, and matching the lowercase body is what makes it read as part
of it -- where a field's leading mark is a PEER of the text, the first thing looked at and the thing
that says the box is a query box at all. Built at the x-height first, on the reasoning that one ratio
is tidier; at that size it measures correct and reads as a speck. Cap height is safe here where it
would not be for a filled caret, because the kinds that make sense as a field affordance are outlined,
and a ring weighs far less than a solid triangle of the same box.

The painter draws the mark, not the renderer: `TextInputRenderer` is static and has no icon drawing,
so it only leaves the room and the widget that owns `DrawLayoutIcon` fills it.

## 8.10

An icon sizes itself to the text it sits beside. `Builder.Icon(kind, color: c)` -- no size -- puts the
mark at `Content.Icon.TextSizeRatio` of the font size of the run in the same container, and records
that on the node as `Content.Icon.MatchesText`. A stated size still wins, and a container with no text
in it at all falls back to `Content.Icon.DefaultSize`, so this is additive: every existing call site
is unchanged, and `Content.Icon.Size` is still one concrete number that every painter reads.

A caret in a row next to a label is sized BY that label, and stating it separately is two copies of
one decision. In a consumer with three such chips, all three passed the same hand-written expression,
and the number had to be looked up from a neighbouring file to write the third -- a mark whose size
drifts from its own text looks wrong and warns about nothing. The fallback made a poor default too:
`DefaultSize` is a bare constant, so a tree authored in device pixels (a consumer that hands
`RenderLayout` a `dpiScale` of 1 and pre-multiplies its own constants) got a mark that scaled with
nothing. Derived from the sibling run the size is in whatever unit that run is, which is right under
either convention without the library being told which one is in force.

The ratio is an **x-height**, not a cap height: a kind inks the full square it declares where a glyph
inks perhaps 80% of its em box, so a mark at cap height reads heavier than the letters beside it.
0.54 is Noto Sans's x-height and also where those three chips had independently landed by hand.
It is a constant rather than a question put to the bound font because the resolution happens while
the tree is being built -- before any font is bound -- and because a cell surface has no x-height to
report.

Resolved in `Builder`'s container factories rather than in the engine or a painter, and that is the
load-bearing part: arrange emits a FLAT pre-order list, so by the time a painter sees a node it has
no parent and no siblings in reach. A size resolved during the walk would have to be resolved again
by everything else that reads the tree. Resolved at construction it is simply a number in the node,
which is also why `describe_layout` prints what will be drawn instead of a sentinel. It reaches an
icon that is a direct child of the container holding the run; the run itself may be nested as deep as
it likes, since the idioms that wrap one (a padded label is a one-child stack) would otherwise put it
out of reach.

## 8.9

`TextTrim.Middle` and `TextFit.TrimMiddleToWidth`: drop the MIDDLE of a run that does not fit,
ellipsis in the middle, keeping both ends.

The case neither `Start` nor `End` covers, and a path is the canonical one: the root says which
volume or install this is (a Store package under `WindowsApps`, a dev build under `bin\Debug`) and
the leaf says which file, while the dozen directories between them are what a reader skips.
Start-trimming keeps the leaf and throws away the half identifying the install; end-trimming does the
reverse. A diagnostic panel listing where an app is installed and where it searched for its models
needs both ends of every line, which is where this came from -- it existed as a private helper inside
a consumer, which is the same two-copies-of-a-rule mistake the slider primitives had to be walked
back from.

A cell surface honours it exactly as a pixel surface does, unlike `Shrink`: it is a character-count
cut, not a scale, so there is nothing to degrade. Console.Lib's `CellLayout` implements the same cut.

`TrimMiddleToWidth` binary-searches the kept-end length rather than walking down from the full run as
the Start/End case does, because this policy is called from per-FRAME paint paths on runs that can be
several times too wide; halving is O(log n) either way where the walk is O(n) when a run badly
overflows. Measured width is not linear in character count on a proportional face, so the search is
necessary and arithmetic would over- or under-shoot.

## 8.8

`LayoutDamage` answers which rects differ between two painted frames, so a surface can repaint those
instead of everything. The arranged layout tree is the pixel counterpart to Console.Lib's `CellBuffer`,
which already paints by diffing -- a clock tick there emits ONE cell rather than repainting the row.
The measurement that motivated it, from a consumer: repainting a whole window to change one number in
a status bar costs 8% GPU on an Adreno X1-85 over a 4 Mpix pane, and without damage the only two
states available are that and zero.

Damage is the SYMMETRIC DIFFERENCE of the two frames' paint signatures, which gets three cases right
that walking the current frame does not: a node that moved contributes both its old and new bounds,
one that appeared contributes its new, and one that VANISHED contributes its old. That last is the
tooltip case, and it is the one that bites -- a dismissed tooltip changes nothing in the current tree,
so a forward-only diff reports no damage and leaves it painted forever.

Two consequences fall out rather than being written: moving INSIDE a button yields a byte-identical
tree so nothing repaints, while crossing its edge damages exactly two rects; and the redraw gate
becomes derivable, since empty damage means do not render.

`PaintSignature` deliberately excludes handlers. `Node` is a record carrying `OnClick`, records compare
delegates by reference, and trees are rebuilt every frame with fresh lambdas -- so comparing nodes
would report the whole UI damaged on every frame. Two nodes differing only in which lambda they would
invoke are pixel-identical, and sizing, padding and alignment are excluded for the same reason: they
decide the arrangement, and the arrangement is already present as `Bounds`. The background it carries
is the RESOLVED one, because `HoverBackground` is chosen at paint time and a signature over declared
properties alone reports no damage on a hover transition -- highlights would silently stop appearing.
A `TextInput` leaf extracts its state by value (caret, selection anchor, the IME composition run that
paints over the text, and the placeholder that paints in its place), since `TextInputState` is a
mutable reference that record equality cannot see into. A `Fill` is opaque -- a painter callback owns
those pixels -- so `Compute` takes a `fillChanged` predicate.

Damage is deduplicated by rect: a node changing in place appears in BOTH halves of the symmetric
difference at the same bounds, and emitting it twice scissors two passes over the same pixels, which
for anything with transparency paints it twice rather than merely costing twice. Changed text is
exactly that case, so it is the common one, not an edge.

Layout capture is now UNCONDITIONAL, which is the one behaviour change here. It was gated on
`LayoutInspection.Enabled` for "zero overhead in production", and that cannot stand once the tree is
what damage diffs against. The cost is one list of structs per widget per frame, accepted deliberately
against the 8% above. `LayoutInspection` survives as an obsolete no-op rather than being deleted,
because removing a public type would mean a major bump and a re-pin across four repos for a field
nothing reads; delete it at the next major.

## 8.7

`FontResolver.ResolveEmojiFont` resolves the platform's colour-emoji face, a third role beside the
monospace default (`ResolveSystemFont`) and the per-script chain (`ResolveSystemScriptFonts`). Same shape
as both: an `extra` list is consulted first so a caller can prefer its own bundled asset, and the result is
an existing path or `""`, never a path that does not exist.

It belongs here for the reason the other two roles do -- "where does this platform keep its emoji font" is
a property of the platform, not of any one app. Held privately by a consumer it gets copied: TianWen kept
these tables in its own UI layer and had grown a second copy in a second renderer.

Pair it with `FontFallbackResolver.CanRender` before committing a UI to an emoji mark. An unavailable glyph
draws NOTHING rather than a placeholder, so a control whose only mark is an emoji loses it silently.

## 8.6

`IconBaker` scales a glyph to fit its mask instead of truncating it. The size passed to `Bake` is an em
size, and nothing obliges a glyph to keep its ink inside its em box: every emoji in Noto's COLRv1 face
overruns it by about 15%, and so do the block elements in an ordinary text face. The baker centred that
oversized raster in the square and dropped whatever fell outside, so every baked mark lost one to two
pixels off each edge.

The loss was invisible on marks whose extremes are thin -- a sparkle shed a tip nobody could name -- and
obvious on one bounded by a curve, where a circle acquires a flat top and bottom. A baked globe is what
gave it away. `Bake` now shrinks its request by the overflow ratio and re-measures until the ink fits,
which converges in one or two passes; the bounds checks around the emit remain as a backstop for a face
that defeats the attempt cap.

Baked output therefore CHANGES for any glyph that was overflowing: marks get their full shape at slightly
smaller ink. Re-bake and commit any generated tables.

## 8.5

Icons can be baked from a font glyph. `IconBaker` turns a glyph into horizontal runs of constant
coverage, and `PixelWidgetBase.DrawCoverageMask` paints one as a tinted mark.

Three things that buys over drawing the glyph as text at runtime, each of which the text path costs.
It works where the face is not installed -- an app bundling no emoji font resolves none on a typical
Linux host, and a missing glyph draws NOTHING rather than a placeholder, so a button's only mark
silently disappears. It is MONOCHROME, so it takes the ink colour and dims with the label beside it,
which a COLRv1 colour glyph carrying its own palette structurally cannot. And it is identical
everywhere, where the text path varies with whichever face the host happened to resolve.

The baking is a LIBRARY API rather than only a build step, because a build-time bake cannot serve
every case: a theme that turns the whole UI one colour (a night / dark-adaptation mode) wants its
normally-full-colour emoji as tintable coverage, and which emoji those are is not known until the app
draws them. Runtime callers should cache per (codepoint, size). `ManagedFontRasterizer` is pure
managed, so the same font file and inputs give byte-identical output on any host -- which is what lets
a build pipeline VERIFY a generated file rather than trust it.

Runs rather than a bitmap, so drawing is a loop of rectangle fills and needs no new primitive on the
renderer seam -- the same reason `IconKind`'s pixel painter is built from rectangles. A 20px mark is
around 160 runs.

Two details in `DrawCoverageMask` are load-bearing. A run's coverage MODULATES the ink's alpha rather
than replacing it, which is what makes a baked mark dim exactly as its label does. And row and column
edges are snapped to whole pixels rather than passed through as floats, because `FillRect` truncates
its rect to int: a scaled row of height 0.97 rounds to nothing and leaves gaps through the mark.
Snapping each edge and taking the difference makes consecutive rows tile by construction, at any
scale.

A test caught a real bug in the quantisation. The obvious `alpha * levels / 256` maps to
`0..levels-1`, so the faintest bucket of every antialiased edge was discarded as uncovered and marks
came out slightly thin, invisibly; at one level EVERY pixel landed in bucket 0 and the whole mark
disappeared. The top bucket is also a full 255 rather than a bucket centre, which is not cosmetic --
an interior pixel is fully covered, and 223 makes the whole mark read visibly greyer than the text
beside it.

**New tool: `DIR.Lib.IconBaker`**, consumed via `dnx DIR.Lib.IconBaker`. A thin wrapper that owns the
generated-file format and the argument parsing while `IconBaker` owns the baking. It ships from this
repo rather than from a consumer so that a second app with icons to bake takes it off the feed instead
of vendoring a copy of the generator. Everything about WHICH glyphs is an argument.

    bake-icons --font <path> --out <file.g.cs> --namespace <ns> --glyph Name=U+1F300
               [--class BakedIcons] [--sizes 13,16,20] [--levels 4] [--access internal]

Bake the DPI scales that matter, not round numbers. A run is a row of PIXELS, so scaling a mask either
overlaps rows or opens gaps between them; `IconBaker.NearestSize` picks the closest bake so the
residual scale stays near 1. The default ladder is one size per common DPI scale for a 13-unit mark,
which keeps every one of them within about 2%; a ladder of pretty numbers left 1.75x resampling by 14%
and 2.5x by 25%. Each extra size costs around 200 runs, so closing those gaps is nearly free.

Baking redistributes GLYPH SHAPES, so point the tool at a face whose licence permits it (Noto is OFL).
A proprietary system face is not a valid bake source, and a runtime emoji probe legitimately falling
back to one does not make its outlines redistributable.

## 8.4

BackgroundTaskTracker grows two shapes it could not hold. `Run` and `RunGuarded` fit work that is
started and forgotten; what did not fit was work that is SUPERSEDED, and work that returns a VALUE.
Every consumer had hand-rolled both in a private field.

`RunExclusive(key, ...)` is the first: starting work under a key cancels whatever was running under
it. That is the right model when the old result is not merely unwanted but about to be WRONG -- a
second file opened while the first is still loading, star detection restarted because the image was
replaced. The token is linked to the caller's own, so shutdown cancels it too and no call site
composes that itself. `IsRunning` and `Cancel` answer for a key, and `DrainAsync` now cancels keyed
work before awaiting it, so a shutdown neither sits through a load nobody is waiting for nor
abandons work still touching state.

`RunExclusive<TResult>` plus `TryCollect<TResult>` is the second. The result is PULLED by the
consumer rather than pushed into a callback, so it is adopted on whichever thread is entitled to
adopt it -- for a UI that is the render thread, on the frame of its choosing. A callback would
deliver it on the pool, which is exactly where a render-thread-owned field must not be written.
`TryCollect` retires the slot whether or not there was a result: a run that cancelled or threw has
nothing to hand over, and an occupied slot would wedge the key against its next use. Reference types
only, because for a value type the "nothing to report" answer would be `Nullable<T>`, a different
runtime type from the one the work produced, and `TryCollect` would stop recognising it. A
superseded slot is cancelled but not DISPOSED until its task actually ends -- the outgoing work
still holds the token, and disposing the source out from under it turns an orderly supersede into an
`ObjectDisposedException`.

`DockLayout<T>.Dock` clamps to what is left. It clamped nothing, so an over-large requested extent
did two invisible things at once: a Right strip resolves its x as `Right - size`, so it walked LEFT
past the container origin and painted over its own siblings, and the fill rect was handed the
negative leftover. Neither half reads as "does not fit" at the call site, which is why it survived --
everything still looks drawn. Measured in a FITS viewer whose info panel is a Right strip inside the
second pane of a Split: at surface width 733 the panel arranged at x=283 w=450 inside a parent
starting at 459, straight over the split divider, and the image pane came out w=-176. The divider
painted, stated a resize cursor, and could not be pressed at all, which reads as a dead handle
rather than as a layout overrun.

`CompositeWidget<TSurface>` lets a widget that paints OTHER widgets state its children once, in
paint order, with `HitTest`, `HitTestAndDispatch`, `HitTestCursor`, `GetRegisteredTextInputs` and the
new `PaintedRegions` all derived from that one statement. A child's regions live on the CHILD, so a
host asking only the composite missed every control its children registered: nothing throws, the
pixels are right, and the controls simply stop answering.

The tab strip becomes a Layout tree. `TabStripTree.Build` describes it as `Layout.Node`,
`TabStripMetrics` carries what differs between surfaces (pixels vs whole cells), and two policies
carry the rest -- `TabStripOverflow { Clip, Drop }` and `TabLabelDecoration`. Drop exists because a
clipped tab leaves a region that is hit but not VISIBLE, so a press lands on something the reader
cannot see; decoration exists because a terminal's active plate is a bet on the reader's palette, and
on a monochrome one the brackets are all that says which tab is active. `TabBar` now paints that
shared tree, its 69 geometry tests passing unchanged.

`TabBarColors.HoverBackground` (nullable, null meaning `ActiveBackground`) adds a third plate tone,
for the case the old reasoning did not survive: a strip drawing NO accent renders hover and active
identically and stops being able to say which tab a click would take you to. `CanCloseTabs` and
`CanReorderTabs` both default true; closing off also stops RESERVING the box, so tabs are narrower by
it rather than holding a gap where the control would have been.

`IconKind.Plus` and `IconKind.Minus`, because a stepper is `[-] value [+]` and a terminal has plenty
of those. Both are built from rectangles: a typeset `+` is drawn by whichever face the host resolved,
at that face's stroke weight, sitting on the text baseline rather than centred in its box.

## 8.3

The strip attaches to any edge, and a nav rail is the same widget. TabStripSide { Top, Bottom, Left,
Right } with orientation DERIVED from it rather than set beside it -- a separate Orientation property
would let a caller state a vertical strip on the top edge, a combination with no meaning that the bar
would then have to resolve by silently ignoring half of what it was told. The side decides three
things at once, and they move together: the axis tabs advance along, the edge the active accent takes
(the outer one, away from the content the strip heads) and the edge the bar rules against that content
(the opposite one). One flag places the last two, so they can never land on the same edge -- which
would read as a strip with no accent at all rather than as a bug.

TabSizing { Content, Uniform } comes with it and is not really separable. Content is what the strip
has always done: measured label plus the icon and close boxes, clamped. Uniform is a square cell of
the strip's own thickness, and on a vertical strip that is closer to a correctness fix than a
preference -- sizing by content there sets a tab's HEIGHT from the WIDTH of its label, and on an
icon-only rail from a label that is never drawn. A uniform tab centres its icon and draws neither the
label nor the ✕, having no room beside it; the label belongs in the host's tooltip. With no icon the
label takes the centre instead, so a uniform strip is never blank.

Rotated text is deliberately NOT part of this. A vertical strip defaults to UPRIGHT content, because
rotation is a renderer capability rather than a flag: Renderer.DrawText has no angle, so it would mean
a new primitive across every backend, meaningless on a cell surface, interacting with the SDF atlas
and the fallback chain. Upright is also what the only known consumer wants, since its tabs are emoji
and a rotated emoji is simply wrong.

Internally the painter now works on a FLOW axis (the one tabs advance along) and a CROSS axis (the
strip's thickness), with one helper mapping the pair back to x/y. That is what lets all four sides
share a body instead of re-testing the side per drawn piece, and it is why a tab's CONTENT needs no
side test at all: a vertical strip stacks tabs, but each tab still reads left to right.

New Render overloads take the strip's whole RectF32. The two-float form remains and is exactly the
rect form with cross origin 0 and Height for thickness -- pinned by rendering both and comparing the
painted surfaces -- but Bottom and Right have to be told where the far edge is, a viewport dimension
the bar does not know, so those need the rect.

TabStripTree.Build describes a tab strip as a Layout.Node tree -- one description a pixel surface
paints through PaintLayout and a cell surface through Console.Lib's CellLayout. TabStripMetrics carries
the numbers (pixels vs whole cells), and two policies carry the rest: TabStripOverflow { Clip, Drop }
and TabLabelDecoration. Everything else -- where the accent goes, which edge is ruled, how a disabled
tab reports, what a uniform cell holds -- is identical on both, which is the claim worth making.

Drop is not cosmetic: a clipped tab leaves a region that is hit but not visible, so a press lands on
something the reader cannot see. Decoration exists because a terminal's active plate is a bet on the
reader's own palette, and on a monochrome one the brackets are the only thing left saying which tab is
active.

TabBar paints through it, so the strip exists ONCE: the widget builds the tree, arranges it and lets
PaintLayout register the regions, and its 69 geometry tests pass unchanged. What stays imperative is
the "+" button alone, which belongs to a tab BAR rather than to a tab strip -- a nav rail has none and
a terminal tab bar has none. It is one rect at a position the tree does not know, so a node for it
would buy nothing; its MARK is now IconKind.Plus (below) rather than this file's own rectangles.

ITabStripSource is how the titles overload avoids materialising a TabItem list per frame: the builder
never reads a tab's VALUE, only its label, glyph and enabled state.

CompositeWidget<TSurface> is the base for a widget that paints OTHER widgets into the same surface --
an app chrome hosting a tab strip and a page. It declares its children once, in paint order, and every
aggregate query derives from that: HitTest, HitTestAndDispatch, HitTestCursor, GetRegisteredTextInputs
and a new PaintedRegions. HitTest, HitTestCursor and GetRegisteredTextInputs became virtual to allow
it.

The problem is that a child's regions live on the CHILD. A composite draws its children into its own
surface, so the frame looks whole, while hit tests, cursor queries, Tab cycling and region enumeration
all read a per-widget tracker -- so anything asking only the composite misses every control its
children registered. Nothing throws and the pixels are right; the controls simply stop answering.

Without a base for it each host restates the composition per query and they drift. The case that
forced this had ONE composite stating its child list five times, in three different orders, with one
query missing a child outright and its cursor order inverted relative to its dispatch order. No test
could have caught it, because every site is individually plausible.

Z-order: the composite's own regions answer FIRST, then children front to back. A composite's own
painting is almost always either a non-interactive background behind its children (asking first is
harmless, it registers nothing) or chrome drawn OVER them, a status bar (asking first is required).
Enumerations run in paint order instead, since they read the frame the way a person does.

TabBarColors.HoverBackground (nullable, null = ActiveBackground, i.e. unchanged) lets a strip name a
third plate tone. The default stays what it was and for the stated reason -- a hovered tab previews
what clicking gives you, and a palette naming two chrome surfaces has no third tone to offer. But that
reasoning stops holding for a strip that draws no accent: hover and active then render identically, so
the strip cannot say which tab a click would take you to. A nav rail is exactly that case, its
selected cell being a filled plate rather than a plate plus an accent.

PixelWidgetBase.HitTestAndDispatch becomes virtual, so a COMPOSITE widget can extend dispatch to the
widgets it paints. One that hosts children draws them into the same surface, but their regions live on
THEIR trackers, so a host asking only the composite silently misses every control the children
registered -- and the composite is the only thing that knows its own paint order.

CanCloseTabs and CanReorderTabs (both default true, both positive logic) switch the two affordances
off. Closing off draws no ✕ AND stops reserving the box, so tabs are narrower by it -- a strip whose
tabs cannot be closed should not hold a gap where the control would have been. Reordering off makes
SlotAt report -1 everywhere, which is the whole mechanism rather than a special case: the bar never
reorders anything itself, it nominates the slot a host would drop into, so declining to nominate one
is how it says no. ShowNewTabButton keeps its older name despite the inconsistency, because renaming a
shipped property costs a consumer more than the inconsistency does.

IconKind gains Plus and Minus, as a PAIR. Plus alone was declined while the "+" was being migrated, on
the grounds that no cell surface has a new-tab button, so the cell drawing it would owe had no
consumer. True, and the wrong question: a stepper is [-] value [+], and a terminal has plenty of
those. Both are built from rectangles like the rest of the set, and the plus is the kind where that
buys the most despite having a perfectly safe ASCII spelling -- a typeset + is drawn by whichever face
the host resolved, at that face's stroke weight, sitting on the TEXT baseline rather than centred in
its box. Every consumer that wanted one had already reached that conclusion and was drawing its own
two rectangles.

Minus is the sole kind that cannot ink its full square, a horizontal bar having no height to give. It
fills its full WIDTH and takes Plus's bar thickness and centre line verbatim, which is what makes the
two line up in the stepper that justifies them: two independently-drawn marks are exactly what drift
apart by a pixel of weight or baseline, and side by side that is the one difference a reader is
guaranteed to catch.

SOURCE-BREAKING for a named argument, which is the only reason to read this twice: Render's
contentLeft / viewportW are now contentStart / viewportEnd, and SlotAt's x is now flow, because on a
vertical strip the old names named the wrong axis. Positional callers are unaffected, and nothing in
the org passed them by name.

## 8.2

A tab carries what it MEANS. TabItem<T> and the Render<T> / HandleMouseDown<T> pair hand a press back
as TabClick<T> -- the value the tab selects -- instead of an index the host maps through a switch that
has to agree with the title order while nothing checks it. Same argument DropdownItem<T> is built on,
and it bites harder here: reordering a strip of bare titles silently selects the wrong page. The
titles overload is untouched and lays out identically (pinned by comparing the painted surfaces), so
this is purely additive.
An item also carries an Icon, and it is a STRING rather than a Layout.Content.Icon named by meaning.
That inverts the usual rule for a reason: the rule exists because a symbol character may not be
covered by the bound font, and PixelWidgetBase.DrawText already resolves exactly that -- it splits a
run by coverage through FontFallback and routes supplementary-plane codepoints to EmojiFontPath even
without one. A mark built from rectangles could not draw a telescope or a ringed planet at all, so
naming the meaning would make this whole class of tab icon inexpressible. Width for the glyph is a
FIXED box, never measured: a pictograph's advance varies by face, so measuring would make tab width
depend on which fallback happened to resolve.
IsEnabled + Tooltip complete the item. A disabled tab is drawn greyed (TabBarColors.DisabledText, the
SEPARATOR weight rather than a third text tone -- WCAG exempts inactive components from the contrast
minimums, and a text role would read as merely quiet) and is inert: no press, no cursor, no ✕. It
registers under its own region id, TabBarRegions.DisabledTabs, which is what makes every "a tab you
can press" query exclude it with no second copy of the enabled test -- while keeping the region
PRESENT, so SlotAt's position walk stays dense. Drop it instead and every tab after a disabled one
answers a drag with its neighbour's slot.
TabItem stores IsEnabled inverted so that `new TabItem<T>()` and `default` come out ENABLED: a record
struct ignores a primary-constructor property initialiser, so the obvious `= true` reads correctly and
manufactures a silently unselectable tab for anyone reaching the parameterless form.
TabBar.HoveredIndex reports the tab under the pointer, resolved while the tabs are laid out. The bar
deliberately does not draw the tooltip: it is painted OUTSIDE the strip, over whatever is adjacent,
and a widget that clips to its own bounds cannot put it there.

## 8.1

A widget can be told where the pointer is, and chrome lights under it. PixelWidgetBase.Pointer
is the generalisation of TabBar's own (which is now the inherited one, same type and
semantics, so a host that sets it reads unchanged): a position rather than a hovered index,
because the widget owns the geometry it drew and a host asked for the index would have to
hit-test the PREVIOUS frame's.
Two things read it. Layout.Node.HoverBackground / .BgHover(colour) paints a second fill while
the pointer is inside a node's rect, resolved where the ordinary background is already
painted -- so what lights up and what the pointer is over are the same rectangle, the
guarantee Node.Hit has had all along. That is the whole reason it belongs here: a consumer
cannot get the rect out of the tree until it has been painted, which is after the fill had to
be chosen, so every one of them recomputed it by hand and drifted the moment a pad, a spacer
or a row count changed -- a button lighting while the pointer sits a pad above it.
RenderDropdownMenu now also highlights the row under the pointer, which no consumer could do
at all: the highlight tracked HighlightIndex, and nothing but the keyboard ever moved it, so a
dropdown answered the arrow keys and stayed dead under the mouse. Hovering deliberately does
NOT move HighlightIndex -- that is where the KEYBOARD is, and a pointer crossing the list on
its way elsewhere must not silently become what Enter takes.
Inert unless asked for: Pointer is null by default, so a node with no hover fill, and every
host written before this, paints exactly as before. A host that DOES set it must repaint on
pointer motion -- motion is not otherwise a reason to draw, and a highlight resolved during
paint cannot notice the cursor left if no paint happens; it stays lit behind a pointer that
is somewhere else.

## 8.0

BREAKING, see MIGRATION.md. TabBar becomes TabBar<TSurface> : PixelWidgetBase<TSurface>. It
takes its Renderer at construction like every other widget, and reads the window's font,
fallback chain and DPI from the shared WindowUiSettings instead of being handed each one
separately -- so TabBar.Scale is gone (it is DpiScale) and the font/fallback constructor
arguments are gone with it. Render drops its renderer parameter.
The payoff is not tidiness: the bar now REGISTERS each tab, each ✕ and the + as it paints
them, so HandleMouseDown / HitNewTabButton / SlotAt all report from the rects the tabs were
drawn in rather than from a private copy of the layout -- and, through 7.32's frame stamp,
report nothing at all on a frame the host did not draw the strip in. A tab bar does meet that
second case: a host carrying a torn-out tab as its own small window paints it as a chip and
draws no strip, leaving the bar holding the layout of a strip that is gone. Whether a press
reaches it there was the host's own guards to get right; now it is not.
ClickableRegionTracker.Regions / PixelWidgetBase.RegisteredRegions are the additive half: a
widget can read back its own regions without the per-call copy GetRegisteredRegions makes,
which is what lets SlotAt walk the tab rects on every pointer move during a drag.
PixelWidgetBase.DrewThisFrame is the other addition: the hit reads already decline a stale
region set, but a host resolves some input by GEOMETRY rather than by region -- a wheel over a
panel's column, a resize gutter beside it, a swallow that stops a click on chrome starting a
drag on the content underneath -- and those predicates are the remaining way a widget the host
stopped drawing goes on taking input. Now it can just ask the widget. True for a host that
does not count frames, like everything else in 7.32.

## 7.32

A widget is hit only on a frame it drew. WindowUiSettings.FrameId is bumped once per frame by
the host and stamped by BeginFrame; every read -- hit test, dispatch, cursor, Tab order, the
inspector's region and layout capture -- declines a set that is not the current frame's.
Registering as you paint already made a widget un-hittable WHERE it is not drawn; it said
nothing about WHEN, so a host that simply stopped calling a widget's render left the last
frame's regions standing, and a control no longer on screen went on taking clicks and RUNNING
their handlers -- which nothing inside the widget can notice, since from in there "not
rendered" and "not rendered yet" are the same thing. Costs nothing to a host that does not
count frames: the id stays 0, so does every stamp, and every comparison matches as before.
Also SearchInteraction.WrapsAround (default false, i.e. unchanged): a find list traverses one
document, where Down past the last hit means "start over", while a suggestion menu's end is
information rather than a wall to bounce off.

## 7.31

TabBar.Font / .Pad / .Border become public, joining .Height. Additive. They are what a host
needs when it has to draw a tab somewhere the bar does not -- a torn-out tab carried as its
own small window has to paint itself as one, and the bar is not what paints it. Copied
instead they drift: a consumer had two literals and a comment naming the constants they came
from, so changing the bar's type size silently stopped matching the window pretending to be
one of its tabs. Exposed SCALED like Height rather than as the base constants, because a
copier working from those applies a scale of its own and nothing makes that the same number
as TabBar.Scale.

## 7.30

WindowUiSettings.Focus: which field in the window has the keyboard now rides on the per-window
context with the DPI scale and the fonts, and is shared the same way (ShareUiContext). Additive.
Focus is a singleton because there is one keyboard, which makes it the same KIND of fact as
those -- and a window whose fields sit in more than one widget had to hand-thread ONE
TextInputFocus through the constructor of each, or they each believe they hold the keyboard.
That failure is silent: two carets blink, one is dead, Tab cycles the wrong list, and nothing
throws. It is also exactly the shape WindowUiSettings exists to retire, so leaving focus out of
it left the last per-widget copy in place. Get-only and created here: a window has exactly one,
and replacing it orphans the fields already registered with the old one.
WindowUiSettings.CaretRect moves there too, for the same reason: there is one caret, and held
per widget a host had to know WHICH widget painted the focused field in order to ask the right
one -- a question with no stable answer, since the field holding the keyboard moves between
them. PixelWidgetBase.CaretRect still answers, now by forwarding.
The practical payoff is that TextInputInteraction.HandleKey becomes reachable from a consumer's
single key entry point -- so the rules it owns (the IME composing guard above all) stop being
restated per input control, which is where they get forgotten.

## 7.29

Non-Latin text, and per-window values stop being copied per widget. BREAKING in three places.
* IME composition. TextInputState carries the in-progress preedit (Composition /
  CompositionCursor / CompositionLength / IsComposing); TextInputRenderer draws it inline,
  underlined, and now RETURNS the caret rect so a host can answer SDL_SetTextInputArea. A field
  handling only committed text cannot accept CJK at all: with an IME every keystroke before the
  commit is composition and nothing else arrives.
* A field draws through the FALLBACK CHAIN. The layout painter splits TEXT LEAVES into coverage
  runs, but a field's content is not a leaf, so TextInputRenderer takes the resolver and measures
  the caret through the same chain. Without it a field holding correct CJK renders blank -- the
  characters are there and the face has no glyphs. FontResolver.ResolveSystemScriptFonts()
  resolves the platform's CJK/Indic faces (portable Noto names appended on EVERY platform, not
  as a Linux else-branch).
* WindowUiSettings: DPI scale, fonts and the fallback chain live once per WINDOW and are SHARED
  by reference (PixelWidgetBase.ShareUiContext), instead of each widget holding a copy kept in
  agreement by an overridden setter naming every child. A widget belongs to one window; it does
  not need its own copy of what the window knows. IPixelWidget gains Ui.
* DropdownMenuState is generic over what an entry MEANS (DropdownItem<T>), so selecting hands
  back the entry rather than an index the caller maps through a switch that has to agree with
  the label order. Entries carry IsEnabled + Tooltip: a disabled row greys, states its reason ON
  the row, is skipped by the arrows, and swallows its click instead of falling through to the
  backdrop (which would close the menu, making it behave like a working row). The custom entry
  is gone as a special case -- an item carrying OnChoose IS it, retiring three Open parameters,
  three properties and an index-past-the-end check repeated in nav, Enter and the painter.
* An open overlay claims the keyboard by BEING PAINTED (WindowUiSettings.KeyboardClaimant +
  IKeyboardClaimant), and the host asks once. Every widget owning a dropdown previously needed
  its own routing case in its own input switch; of four dropdowns one lacked it, and the only
  symptom was arrow keys doing nothing. Paint order is z-order, so the topmost claims last and
  wins; a claimant no longer displayed declines, so a stale claim needs no clearing.

## 7.28

A text field is a DECLARATION: Layout.Builder.TextInput(state, fontSize) is the whole thing.
PixelWidgetBase.PaintLayout draws it, registers its TextInputHit over the arranged rect and
states CursorKind.Text, so click-to-focus, blur-on-outside-click, Tab order and the I-beam all
follow from one registration the painter cannot forget. It replaces a keyed Fill plus a painter
dictionary entry plus a dispatcher, whose real cost was the IDENTITY: a magic string shared
between a tree and a dictionary that nothing checks, so a typo was a silently blank field.
Console.Lib paints the same leaf on a terminal, which is what makes a field one declaration on
both surfaces. Intrinsic width comes from the placeholder or an explicit WidthSample, never the
live text, because a box that resizes while you type is a bug.
TextInputFocus owns which field has the keyboard. Focus IS global (one keyboard; WinForms has
the same singleton in Form.ActiveControl) -- what was wrong is that a settable pointer separates
the transition from its platform side effects, so any code assigning it left the app taking no
input while the IME stayed up. A host binds FocusChanged ONCE and nothing else knows the
platform calls exist. Blur gates on the OWNER's record, not the field's IsActive flag, so a
caller that cleared the flag by hand cannot make the blur a no-op. BlurIfUnpainted(painted)
drops focus a field kept after it stopped being drawn; the CALLER supplies what was painted,
because only a host knows what its frame is composed of.
TextInputInteraction moves here from a consumer's UI project, which is what makes it testable
at all. BREAKING: KeyContext's IPixelWidget ActiveTab becomes a lazy TabFields callback (that
interface was the one thing keeping a host-agnostic class from working on a terminal), the
Deactivate/SetActive callbacks become the focus owner, and HandleKey drops its activeInput
parameter for ctx.Focus.Current -- two ways to name the focused field is one too many.
TextInputRenderer gains HorizontalPadding (stated once, since measure and paint are now
separate halves) and no-ops without a font, matching the layout text helpers: a headless render
of a tree with a LABEL worked while the same tree with a FIELD threw.

## 7.27

PushClip/PopClip nest. A push inside a push draws in the INTERSECTION of the two, and a pop
restores the enclosing clip rather than the whole surface, so a child states its own bounds
and cannot escape its parent's. The pair was single-level, which reads as a simplification
and is not one: a panel clipping to its bounds and then per row had to intersect the two by
hand and re-push its OWN rect to get back, so the inner draw had to know the outer widget's
geometry -- and "pop" degenerated into "reset", which works only while every backend sets the
region absolutely. An unmatched pop now throws instead of silently unclipping. BREAKING for
backends: PushClip/PopClip are no longer virtual; a clipping backend overrides ApplyClip(rect)
and ClearClip() instead, one absolute rect and no history, since the stack lives in the base.
Renderer.ClipDepth reports the nesting, and RectInt gains Normalized() + Intersect().

## 7.26

Renderer.DrawTriangles: a triangle list, x/y pairs, three vertices per triangle. Anything not
made of rectangles, ellipses and text IS a triangle list -- an arrowhead, a chevron, a chart's
filled area -- and a widget that cannot say so has to reach past the abstraction to whichever
backend can, which is enough on its own to pin a whole UI layer to one renderer. The default
is a scanline fill written in terms of FillRectangle, so every backend has it; a GPU renderer
overrides it with one draw call. Rows are tested at their CENTRE, so two triangles sharing an
edge neither double-claim a row nor drop it, and a span the rounding would collapse still
draws one pixel -- an arrowhead whose tip vanished reads as blunt rather than as slightly off.

## 7.25

Clipping a software backend honours, and a widget can state. RgbaImageRenderer overrode
neither PushClip nor PopClip, which the base permits -- clipping is called an optimization
there, because on a GPU it is. That reasoning does not survive a widget TEST: a control that
trims content to its bounds draws over the whole picture on a renderer that ignores the clip,
so a headless render disagrees with the app about what was drawn, and the disagreement reads
as a widget bug. RgbaImage now carries the clip itself, so every primitive respects it for the
cost of different constants in bounds checks it was already doing -- including Clear, which
still REPLACES rather than blends, and BlitGlyphTinted, the one text path that writes Pixels
directly and so was the only thing still painting outside a clip once the fills stopped.
PixelWidgetBase gains PushClip(x, y, w, h) / PopClip(), the x/y/w/h form: Renderer.PushClip
takes a RectInt, whose corners go in the opposite order to every other rect a widget states.
Single-level, unchanged: a second push replaces the first. 767 tests.

## 7.24

Padding per axis: Node.PaddingY, .Pad(across, down) and .PadX(...). Padding was one scalar
for all four sides, which a FIXED-HEIGHT bar cannot use: a chip in a 33-unit bar wants ten
units either side of its label and nothing above or below, because there is nothing above or
below to give. Padded symmetrically it gets a three-unit content box, and the failure is
asymmetric enough to hide -- text overflows its rect and goes on looking right, while an icon,
which is square by the smaller side, collapses to a stub. PaddingY null means "same as
Padding", so every existing tree is unchanged. 744 tests.

## 7.23

Two marks a consumer had to hand-compute, because the tree could not say them.
(a) IconKind.CaretUp / CaretDown. Every consumer wanting the mark on a drop-up chip was
drawing its own triangle from raw vertices; that is the tell that the family was missing a
member, not that the mark was app-specific. Filled rather than a two-stroke chevron because at
the ten-or-fewer pixels a chip affords, a stroked mark is two hairlines with a hole between
them and the hole goes first. Rows are snapped to whole pixels and never thinner than one, so
the tip survives; it reaches all four edges like every other kind.
(b) Content.Text.WidthSample, and a widthSample: on Builder.Text. Measure the node as if it
held this text instead of its value -- a readout reserves the room "1000%" needs so the thing
beside it does not shuffle as the number changes. Callers were measuring a sample themselves,
pinning a fixed width and caching it against every input that could invalidate it, which
re-derives the measure pass in the one place that cannot see the font the painter will use.
Pair with HAlign Center, or the shorter live value sits at one end of its reserved room.
Both additive; 743 tests.

## 7.22

Two things a host had no way to SAY, so it said them with a global and a geometry predicate.
(a) CursorKind, and a Cursor on ClickableRegion bound to the same arranged rect as the hit. A
cursor is a statement about what is under the pointer, and the region list already knows that;
a host answering it from coordinates ends up with a predicate (over the content, but not the
palette, and not any open panel) that every overlay added later silently invalidates, because
the overlay draws over the content and the predicate goes on saying content. A region with no
stated cursor is TRANSPARENT to HitTestCursor, so a card declares one and its rows inherit it;
RegisterCursor states one without becoming a click target and reads as ChromeHit, which is how
a host tells its own overlay from the content beneath. Null means no opinion, NOT Default, or a
plain button would stamp the arrow over a host that wanted a crosshair. A text field now
carries the I-beam itself. Additive: existing callers compile and behave the same.
(b) TextInputRenderer.Render and PixelWidgetBase.RenderTextInput take an optional
TextInputColors. The static stays the default, but a field that genuinely differs had no way
through except assigning the static, drawing, and assigning it back, which is a race the moment
anything else paints. 6 tests.

## 7.21

Two things a consumer had to work around by hand, fixed where they belong.
(a) Layout.CrossAlign (Start / Center / End) on a Stack, honoured by the arrange pass, plus
.Align(...) and .CrossCenter(). A Stack placed every child at the cross-axis START, so a
Fixed-height control in a taller row hugged the top and sat half the slack above centre. The
workaround was padding the container or wrapping each child in a spacer sandwich, both of which
re-derive a position from the parent inner size at the call site. Default is Start, so nothing
moves unless asked. A Star child already fills the axis and is unaffected.
(b) Every IconKind now inks the FULL square it declares, so a row of different marks at one
size comes out one height. Measured before and after: the same declared size used to produce
ink spanning 63 percent (the half-disc) to 100 percent (the grid) of it, a 1.6x spread that no
amount of centring can hide; it is now 95 to 100 percent, the residue being rasteriser rounding
on stroke ends. VISIBLE CHANGE for 7.18-7.20 consumers: List, Auto and the three theme marks
all draw larger at the same declared size. Reduce the declared size to match the old ink.

## 7.20

An icon is now DRAWN at the size it declares, centred in and clamped by its arranged rect,
instead of being stretched to fill that rect. Content.Icon.Size was previously consulted only
at measure time, which made it meaningless the moment a node carried explicit sizing, and every
real icon does since it lives in a button. The visible symptom is a mark beside a text run: a
13-unit icon in a 20-unit cell painted at 20, standing 38 percent taller than the word cap
height and reading as vertically misaligned even though both were centred on the same row.
BEHAVIOUR CHANGE for anyone already on 7.18 or 7.19: an icon in a cell larger than its declared
size now draws smaller than before. Restore the old look by declaring the size you want, which
is the point of the field.

## 7.19

Three theme marks join IconKind: ThemeSystem (a disc half filled, half outlined),
ThemeLight (a rayed disc) and ThemeDark (a crescent). They arrive as a family because an app
with a light/dark setting needs all three or none, and both surfaces can say each one;
Console.Lib 4.22 maps them to the geometric-shapes circles (empty / half / full), which keep
the light-to-dark ordering without gambling on a monospace face covering the sun and moon of
Miscellaneous Symbols. Each is built from SCANLINE SPANS, so a curve needs no path support:
notably the crescent is the spans an offset disc does not cover, NOT the usual trick of
over-painting that disc in the button background -- that needs to know the ground, so it
breaks over a gradient, an image or a transparent node, and this painter is handed ink and a
rect and nothing else. Also weights the Auto brackets to match (a hairline bracket beside a
solid crescent read as two families) and floors the sun gap at 1.5 px, without which the rays
closed on the disc at the 13 px a header actually uses. Additive.

## 7.18

Layout.Content.Icon: a leaf that names a pictogram by MEANING, so each surface draws it the
way that surface can. The pixel painter constructs it from rectangles (PixelWidgetBase's new
DrawLayoutIcon, beside DrawTrackSlider); Console.Lib 4.21 maps the same node to a glyph from
the block-element range. Naming rather than spelling is the point: a symbol codepoint has to
exist in the bound font and arrives as .notdef when it does not, which is an empty box exactly
where the icon should be, while a character grid cannot draw rectangles at all. Additive:
Content.Icon, IconKind (Grid, List, Auto), Builder.Icon, DrawLayoutIcon. IconKind is
deliberately closed and tiny, since every kind costs a drawing here AND a glyph choice in
every cell painter; a one-off belongs in a Content.Fill the app draws itself.

## 7.17

Dependency refresh: SharpAstro.Fonts / .Fonts.Shaping 1.9 -> 1.11, which MOVES rendered
output, in every case from wrong to right. 1.10 fixes the TrueType hinting interpreter,
where three defects each masked the next (a twilight zone reporting zero points forever, so
every twilight op was a silent no-op; an out-of-range guard that returned without popping,
which hung 'g' and 'x'; and 'cvt ' read unsigned when FWORD is signed, mangling 26 of
NotoSans-Regular's 150 control values), and propagates GPOS mark attachment the RTL way, so
an Arabic mark no longer sits one base-glyph advance from where it belongs. 1.11 stops an
embedded PDF subset whose ONLY cmap is Mac Roman (1,0) from falling through to the
char-code-as-glyph-id guess, which is what turned Korean body text into plausible-but-wrong
Hangul and made small Latin subsets render as nothing at all.
What this means for a consumer: hinted TrueType text and RTL text with marks change shape
where they were previously malformed, and a golden image containing either differs. Nothing
in this repo's own baselines moved.

## 7.16

Additive. TabBar.Pointer hands the bar the mouse position and it hovers itself from there:
the tab under the pointer takes the active plate and label, and the close mark inside that
tab gets a plate of its own. NewTabHovered still works and now ORs with it. A position
rather than a hovered index, for the same reason the + button lives here: the bar owns the
tab widths, so a host supplying an index would be hit-testing the PREVIOUS frame's
geometry, which lags on the frame a tab opens, closes or is dragged past a still pointer.
Hover reuses ActiveBackground rather than adding a palette role. It previews what clicking
gives you, UiPalette names no hover surface, and blending one would paint a colour the
theme never chose; the accent strip stays exclusive to the active tab, and that is what
keeps the two readable apart. The close plate is Separator, the one role guaranteed to read
against both the panel and the header surface, so it needs no colour of its own in either
theme. A consumer that leaves Pointer null renders exactly as before.

## 7.15

Additive. TabBar can draw a "+" after the last tab, the way a terminal or a browser does:
ShowNewTabButton, NewTabActive, NewTabHovered, and HitNewTabButton to report the click. A
consumer that sets nothing is unchanged. It belongs here rather than in the host because the
bar owns the tab widths and published no edge to place it against, so an app wanting the
affordance had to either duplicate the width arithmetic -- silently drifting the day this
file changes -- or park the button at the strip's far end, which reads as a toolbar rather
than as the next slot. HandleMouseDown deliberately returns null over the button rather than
inventing a tab index for it, so a host that forgets HitNewTabButton swallows the click
instead of activating tab 0. The mark is two filled bars, not a typeset "+": it has to be
there whatever face the host passed in, and geometry stays crisp at a 30px strip height.
The button is dropped, not clipped, when the tabs have used up the width -- reporting hits on
a control the clip hides is worse than not offering it.

## 7.14

BEHAVIOUR CHANGE, and a fix no consumer could work around. TextFit.ShrinkToWidth returned a
size it had never measured, so a run fitted with TextTrim.Shrink could be drawn PAST the rect
it was just fitted to. It refined by ratio -- size *= maxWidth / measured, up to four passes
-- then returned the last estimate unverified, on the premise its own remarks stated out
loud: "advance widths scale linearly with the size, so one division lands on the answer".
They scale linearly in the IDEAL advance. A rasterizer quantizes the size to whole pixels
before measuring, so measured width is a STEP function of the requested size and every
estimate inside one step measures identically. The ratio then reapplies the same factor
every pass and converges to a fixed point still ABOVE the budget. "Move History" against a
182.54px budget went 30.25 -> 28.07 -> 27.91 -> 27.75 -> 27.59, and 27.59 measures 183.60 --
it rounds to 28, exactly as 27.91 and 27.75 already had. Now, once the ratio stops making
progress the search steps down WHOLE sizes -- the grid the rasterizer actually has, so each
step is the next distinct width available rather than another estimate inside the same one --
and returns the first size MEASURED to fit, which is now a guarantee the remarks can state.
minFontSize stays the only value allowed to overflow: a run that cannot fit even at the floor
should overflow where a reader can see it rather than shrink away to nothing. The fast path
(it already fits) is untouched, so the common case does not pay for this.
What MOVES, and for whom: a run fitted with Shrink that used to sit a fraction of a pixel over
its rect now takes the next whole size down, so a golden image containing shrunk text differs
by one size step. TextTrim.Shrink is OPT-IN and the default is End, so a consumer that never
asks for it renders byte-identically -- which is why this is a minor and not a major.
Also makes the tests able to see this class of bug at all. The stub renderer they measured
with was CONTINUOUS (length * fontSize * 0.5), so no plateau existed and the bug was
unreachable by construction; a quantizing oracle now sweeps budgets and asserts the
INVARIANT -- what comes back fits -- instead of one arithmetic answer.

## 7.13

A glyph the SDF atlas can never rasterize is given up on after three attempts and recorded
blank, instead of being retried forever. A failed rasterization released its in-flight claim
so a later frame could retry, which is right for the one failure that heals itself: an
embedded "mem:" subset font losing the race with its own registration. But nothing counted
the attempts, and the caller re-offers the whole visible glyph set every frame, so a glyph
that could NEVER rasterize was re-claimed indefinitely and _rasterizeInFlight never emptied
-- which pins IsDirty true. Any permanent font failure therefore presented as "the render
never settles", with nothing on screen or in the log naming a font: downstream it arrived as
an offscreen golden-image diff and cost a day in the render pipeline. Past the bound the
glyph draws as nothing, the atlas reports clean, and one line per FONT (not per glyph -- a
font that never registers fails hundreds) says which glyph, how many attempts, and whether
the font is registered by the time we gave up. The counters reset on evict-all, so a font
registered later still gets a fresh bound. Also adds ManagedFontRasterizer.IsFontRegistered,
the predicate every rasterize entry point already failed on implicitly -- a background
caller can now state it in its own diagnostics rather than quote a stale exception message.
ALSO IN 7.13, and missing from these notes until 7.14 was written -- a BEHAVIOUR CHANGE that
shipped unannounced, recorded here late rather than left unrecorded: a whitespace codepoint's
advance now comes from the font's own hmtx table instead of being borrowed from the 'n' glyph.
An ink-free outline threw its advance away, and measurement fell back to 'n'. In DejaVu Sans a
space is 651/2048 em and 'n' is 1303/2048, so every measured space was 1.99x too wide. Any
layout whose width depends on spaces therefore MOVES on 7.13: narrower, by nearly half a space
per space. Specifically, a column padded with spaces that lined up only because a space
measured like a digit stops lining up -- chess's move-history index column was exactly that,
and the fix downstream is to pad with U+2007 FIGURE SPACE, which a font defines to advance
like a digit, rather than to widen a tolerance around a premise that was never true. Cell
surfaces are unaffected, since there one character is one cell whatever the font says.

## 7.12

Additive. TextInputRenderer takes a palette, the same shape TabBar got in 7.10: a
TextInputColors record whose defaults are the values it has always drawn, a FromPalette
factory, and a settable TextInputRenderer.Colors derived when the theme MOVES rather
than per frame. A consumer that sets nothing is unchanged. The renderer previously held
eight private static readonly colours, which are the first consumer's dark scheme frozen
into a shared widget: a themed app could restyle every surface it draws itself and still
get a slate-blue box in the middle of it, which is what TianWen's night mode hit. Two
derivation choices worth knowing: the field's ground comes from ContentBg rather than
PanelBg, because a field sits on a panel and has to read as recessed into it with focus
lifting it halfway back; and the caret takes the accent rather than the text colour,
since on a palette with one hue to spend a caret in the text colour is invisible against
the text beside it.

## 7.11

BREAKING, see MIGRATION.md. UiPalette gains eight roles (Accent, AccentAlt, Focus,
SeparatorStrong, Success, Info, Warn, Error) and becomes a sealed record with required
members instead of a positional readonly record struct. Two reasons, both load-bearing.
A record struct always has an implicit parameterless constructor that property
initializers do not run, so default(UiPalette) was all-zero: transparent black, painted
silently with nothing on screen to say why. required makes the omission a compile
error. And a positional record cannot grow without breaking every call site,
which is exactly what a palette has to do. Five roles are DERIVED (SeparatorStrong,
HeaderText, AccentAlt, Focus, Success default to the role they extend) so a palette with
one rule weight or one accent need not invent a second; the fallback is stored in
nullable backing fields, so `with` keeps an unstated role unstated. HeaderText moves
from required to derived-from-Accent, so a palette that omits it now gets the accent
rather than a compile error. Adds MenuColors.FromPalette, the menu counterpart of
TabBarColors.FromPalette from 7.10, and UiPalette.IsDark computed from ContentBg so it
cannot disagree with the colours it describes.

## 7.10

TabBar takes a colour palette instead of hard-coding one. Its eight colours were private
static fields, so a consumer could not theme the strip at all -- an app offering a light mode
had a dark band across the top of every window and no way to change it. TabBarColors is a
record whose defaults are the values the bar has always drawn, so a consumer that sets nothing
is unchanged, and TabBar.Colors is settable (like Scale) because a theme can flip while the bar
is alive. Surfaces and text are separated from ActiveAccent deliberately: the accent means
"this is the tab you are on", which reads the same on a light strip as a dark one, so theming
it changes what it communicates rather than how it reads. Additive; five tests, two rendering
through RgbaImageRenderer so an override is proven to reach the pixels.

## 7.9

A PDF font's own /Encoding decides which glyph a character code selects, so an embedded
name-keyed CFF subset stops drawing unrelated glyphs. A simple font can name its encoding in the
PDF (a base encoding, /Differences, or both), and for a name-keyed CFF that naming is the ONLY
thing that resolves a code to a glyph: the subset carries no cmap and often no CFF Encoding
either, so a code fell through to being used as a glyph index directly. Page numbers rendered as
whatever glyph happened to sit at index 49, 50, 51 -- 'W', 'X', 'Y' where the document said 1, 2,
3 -- which reads as a font bug rather than a lookup one.
RegisterPdfEncoding takes the code -> glyph-name map a consumer parsed out of the PDF, and glyph
resolution consults it before falling back to the cmap, resolving the name through the new
SharpAstro.Fonts 1.8 GidForName. The old RegisterType1Encoding stays as an [Obsolete] forwarder:
the map was never Type 1-specific, it was only ever registered from that path.
Needs SharpAstro.Fonts 1.8, which also loads a PDF subset font whose cmap a subsetter
malformed -- one bad subtable used to reject the whole font, dropping every glyph to a system
face. Additive apart from the rename; consumers that never register an encoding are unaffected.

## 7.8

The PIXEL painter grows one, so a text run can no longer escape the rect the engine gave it.
7.7 shipped Trim as an author's declaration that only the cell painter acted on; on a pixel
surface DrawText starts at its rect's edge and keeps going, so an over-wide run drew straight
over its neighbour -- silently, and only at the surface sizes where it happened not to fit,
which is the worst way to find out. The engine already owned the rect and the run already said
which half of itself mattered; the painter was the piece honouring neither. PaintLayout now
fits every Content.Text to its arranged rect through the new TextFit, which is also public for
the hand-placed draw paths a tree does not cover.
TextTrim gains two members a pixel surface can express and a character grid cannot, each with a
stated degradation so one tree still paints on both: Shrink scales the run DOWN and keeps every
character (for a run where a smaller WHOLE beats a larger fragment -- a chess move, a reading, a
coordinate; a cell surface end-trims), and None draws it whole and lets it overhang, which is
exactly what every pixel run did before this (a cell surface hard-clips, with no ellipsis to
claim a removal the author declined). PixelWidgetBase.FitFontSize is the Shrink answer for the
widget-level helpers -- a status bar, a strip either side of a camera cutout -- measured through
the widget's FontFallback, which every hand-rolled consumer copy of this loop got wrong.
BEHAVIOUR CHANGE, not additive: a run wide enough to overflow and left on the DEFAULT
TextTrim.End now ellipsizes on pixel surfaces where it used to overhang. That is the contract
7.7 wrote down and the cell painter has always kept, so it is a fix rather than a new policy --
but it IS visible, and a run that meant to overhang now says TextTrim.None. Fitting costs one
measurement per text leaf per frame, early-outing on the run that already fits.
An EMPTY font path still means "draw no text" and never measures, keeping FontPath's unresolved
contract; a non-empty font the renderer cannot load throws exactly where DrawText already did.
Console.Lib 4.16 carries the cell-side degradations. 15 tests.
Later in 7.8, no X.Y bump: AssemblyVersion is now DERIVED from VersionMajorMinor in
src/Directory.Build.props like every other version value, instead of being restated as a literal
in each csproj. Both DIR.Lib and DIR.Lib.Shaping carried <AssemblyVersion>6.4.0.0</AssemblyVersion>
and had published it unchanged since 6.5 -- so every package from 6.5 through 7.8.1841 claims
assembly identity 6.4 while its informational version says 7.8. It survived the version
single-sourcing because CI stamps -p:Version and -p:FileVersion but NOT -p:AssemblyVersion, so
unlike a stale VersionPrefix (which only spoils a local pack) the literal won in the build that
ships, and nothing compares the two. Now 7.8.0.0.
Deliberately NOT a minor bump: the value only moves UP, toward the version the package already
advertised, and the runtime rejects a loaded assembly LOWER than the compiled reference, never
higher -- so anything already built against 6.4.0.0 keeps loading. Consumers on a floating 7.8.*
pin take the correction on their next restore with no props change. Only Major.Minor is
significant, the build counter stays out, so republishing 7.8 does not churn identity again.
The same correction lands in SdlVulkan.Renderer 7.6 (6.11.0.0 and two 6.0.0.0), and the property
now sits in the props file in all seven sibling repos with none left in any csproj.

## 7.7

A LAYOUT TREE can state a hyperlink, so one authored tree is a real link on every surface that
has one. HitResult.LinkHit was the declared way to say "this points somewhere" and PaintLayout
already bound it as a click region -- but the only route to SelectableTextRegion.Href was the
immediate-mode DrawSelectableText, which no layout tree calls. So a web host, the one host that
can render a real <a href>, got a bare clickable rect and had to reimplement new-tab / open /
copy-link itself. PaintLayout now resolves the nearest enclosing LinkHit (depth-keyed, matching
Console.Lib's CellLayout exactly, so the same tree cannot mean different things per surface) and
routes text under it through DrawSelectableText with Href set. The pixel counterpart to the OSC 8
wrap CellLayout paints for the same node. ADDITIVE: only LINKED text takes the new route, so
ordinary layout text neither changes nor starts landing in the host's selection layer; the click
binding is untouched; a raster host still rasters. HostRendersSelectableText is honoured, so a
DOM host does not double-draw the linked run. Adds a fallback-aware DrawSelectableText overload
mirroring the DrawText pair -- without it a linked run would silently split on the widget's
resolver rather than the one its measure used. 8 tests.
ALSO: Layout.Content.Text gains Trim (TextTrim.End default / Start), naming which end an
overlong run sacrifices. Intrinsic to the run for the same reason Color and HAlign are: only
the author knows which half carries the meaning. A label keeps its head; a PATH must keep its
tail, because every path on a machine shares its head -- end-trimmed, "C:\Users\seb\repos\so…"
identifies nothing while "…\ftw\Program.cs" is the part being read. Callers used to work around
the fixed rule by pre-truncating against the column width, and a row's width is exactly what the
layout engine took over, so after rows became layout trees the workaround stopped existing and
path columns silently lost their filenames. ADDITIVE (new property with the previous behaviour
as its default, new optional Builder.Text parameter). Honoured by painters that ellipsize --
Console.Lib's CellLayout does; the pixel painter does not ellipsize at all today (an overlong
run is clipped by its rect), so it is inert there until it grows one.

## 7.6

Collection faces reach the last two consumers of a font id (completes 7.5 / closes #29).
FIX: TryGetOpenTypeFont -- the shaper's seam -- loaded the raw id, so the FIRST shape of a
fresh "path#index" face threw FileNotFoundException (shaping runs before rasterization, so
nothing had populated the cache the id would have hit); it now resolves through the same
loader drawing uses. FIX: SdfGlyphDiskCache probed File.Exists on the raw id, so every
collection face silently bypassed the disk cache; a face now hashes as its container's
content hash with the face index folded in (one more FNV-1a step), giving each face its own
.sdfg -- faces have independent glyph-id spaces, so sharing one file would serve one face's
bitmaps under another's gids. No FormatVersion bump: bare-path hashes are unchanged, and
collection ids never reached the cache before. README: WebGl.Renderer joins
SdlVulkan.Renderer + Console.Lib as the third platform bridge (closes #26). 2 tests.

## 7.5

Fonts are found by the family they DECLARE, and every face of a collection is reachable.
FontResolver indexed families by guessing a file name ("<family>.ttf") plus a table of the
standard 14 -- which finds Segoe UI only because Windows happens to call that file segoeui.ttf,
never finds Segoe UI Symbol (seguisym.ttf), and cannot name ANY face past the first of a .ttc,
since those have no file name of their own. It now indexes each installed face's own 'name'
table (SharpAstro.Fonts 1.7 FontFaceReader, which seeks to 'name'/'OS/2' rather than loading the
font: ~25ms warm over 500 files). The two cheap probes still run first; the index builds lazily
behind them. Faces are named by FontFaceId -- a plain path, or path#index for a collection --
honoured by ManagedFontRasterizer and FontFallbackResolver; since the id is already every
glyph/atlas/shaper cache key, two faces of one file separate with no further plumbing.
FontFallbackResolver gains TryResolveFont/CanRender (it could not previously report "nothing
covers this", so callers duplicated its coverage cache to get a nullable answer) and role-based
construction (FromRoles: primary/symbol/emoji/scripts). PixelWidgetBase.FontFallback +
PixelMeasureContext.Fallback carry per-run fallback into the declarative painter, so a text leaf
splits into runs each drawn with a font that covers it instead of being drawn whole in one --
the general form of the emoji-only split, which stays for widgets that declare just EmojiFontPath.
The split is allocation-free and gated on an allocation-free PrimaryCoversAll, so text needing no
fallback costs nothing. FIX: the all-ASCII shortcut now checks that the primary covers ASCII.
ADDITIVE. 31 tests.

## 7.4

A CELL-authored tree arranges on a pixel surface: PixelMeasureContext gains per-axis scales plus a
CellAuthored factory (nominal 8x16, pass the real cell size when known) -- the exact mirror of
Console.Lib's CellMeasureContext.PixelAuthored, so a tree authored in either unit convention now
arranges on either surface. fontSize rides the VERTICAL scale (an em is a height): fontSize 1f is
one cell of text on both sides. Alongside it, PixelWidgetBase's Arrange/Paint/RenderLayout gain
overloads taking the CONTEXT itself, and the painter reads FontPath/FontScale/radius from it --
previously dpiScale was a scalar threaded separately into measure and paint, two copies kept in
step by hand, which is exactly the drift a per-axis context would have turned into wrong text
sizes. The scalar overloads delegate to the context ones (isotropic), so existing callers paint
byte-identically. ADDITIVE. 5 tests, incl. measure-and-paint-agree-by-construction.

## 7.3

The inspector core can express a command that spans FRAMES, which is what let SdlVulkan.Renderer's
inspector fold onto it (see SdlVulkan.Renderer 7.3). Pump could previously only run commands that
finished within one call, so a host with frame-spanning verbs had to keep a private scheduler -- and,
because a scheduler needs feeding, a private copy of the transport too. New IDebugInspectorOperation
(Exclusive / Timeout / Advance) plus IDebugInspectorSteppedHost (SteppedMethods / Begin) express both
timings the SDL inspector actually needed, and they are genuinely different: an EXCLUSIVE operation
owns the pump so one step happens per iteration with a real frame in between (a batch), while a
BACKGROUND one advances every pump WITHOUT blocking the queue, so observe verbs are answered while it
runs (a press-and-hold -- the whole point being to inspect the UI the hold put on screen). Two rules
fall out and are tested: one background operation at a time, and an exclusive one may not start on
top of a background one, since two scripts driving one surface would interleave by frame timing.
SteppedMethods is a DECLARED set and is consulted before Begin, because Begin ACTS (a hold presses
the button) -- asking it speculatively whether it knows a method would press the button as a side
effect of the question. `batch` and `wait` are now CORE verbs: stepping one command per iteration is
pure scheduling with no surface in it, so every host gets them, and nesting is refused rather than
given a scheduler stack. A per-operation Timeout rides alongside CommandTimeout, resolved in two
stages by the socket side, so a five-minute hold is not cut off at ten seconds while a host that
never pumps still fails fast. ALSO: Detached + Submit drive the scheduler with no listener and no
multicast bind (the assertions are about ordering, not ports); a DiscoveryExtras default member lets
a host add fields to its discovery reply, read per reply so a window title that changes stays
current; Start takes enableDiscovery, preserving the SDL inspector's ability to run unadvertised.
ADDITIVE -- Console.Lib's host compiles unchanged, verified against its working tree. 17 tests.

## 6.21

Layout.Node.CornerRadius + the .Radius(designUnits) fluent, so a rounded panel is a
property of the tree rather than something a host hand-draws. Chrome only: arrange never
sees it, so a rounded node occupies and insets exactly the rect a square one would (pinned
by Radius_DoesNotChangeArrangement). The pixel painter routes Background and a Box leaf's
own fill through Renderer.FillRoundedRectangle when the radius is non-zero, and through
the untouched FillRectangle when it is 0, so existing trees paint byte-identically.
Design units like every other chrome measure, so it scales with DpiScale. A cell surface
approximates it with arc corners; a surface that cannot express it fills square, which is
why it is a hint rather than a guarantee.

## 6.20

Renderer.FillRoundedRectangle(rect, colour, cornerRadius): a virtual on the base
renderer, so every backend gains rounded fills at once. The default implementation
decomposes the shape into NON-OVERLAPPING horizontal spans (one FillRectangle per
scanline band) rather than the obvious centre-cross-plus-four-corner-ellipses, because
overlapping primitives double-blend a translucent colour and leave the corners darker
than the middle. A GPU backend can override with its existing SDF ellipse path.
Additive: a zero radius is exactly FillRectangle, so nothing renders differently
until a caller asks for a radius.
BEHAVIOUR CHANGE in the same release: RgbaImage.FillRect's SIMD alpha compositing is
fixed. It skipped the Porter-Duff alpha fix-up whenever the FIRST pixel of a vector had
an opaque destination, and applied that one verdict to all Count/4 pixels -- leaving the
RGB-formula value (192 for 50% over opaque) where the scalar tail correctly wrote 255.
A translucent fill over an opaque surface now yields alpha 255 as it always should have;
RGB is bit-identical. Consumers holding RGBA goldens that contain a translucent fill over
an opaque backdrop will need to re-record them (one baseline changed here).

## 6.17

DeviceTransform: a constrained content->device affine (Rotation90 in {0,90,180,270} +
uniform scale + translation) exposed as Renderer.DeviceTransform. GPU backends fold it into
the projection so the whole frame (text included) rotates/scales as one; the compose stays a
Matrix3x2 (2D affine) and only widens to mat4 at the GPU boundary. Additive: new type + new
virtual property defaulting to Identity (rendering byte-identical until a consumer sets it).

## 6.16

Hyperlink support on the selectable-text + click channels: SelectableTextRegion.Href
(optional) + DrawSelectableText(..., string? href) so a DOM host can render a real <a>;
and HitResult.LinkHit(Url) so a raster host can open the URL / drive a hover cursor.
Additive (new optional field, new method overload, new HitResult subtype).

## 6.12

Selectable-text channel: DrawSelectableText registers a SelectableTextRegion
per frame (zero-copy SelectableTextRegions span view, mirrors the clickable
tracker lifecycle); Renderer.HostRendersSelectableText lets a host that renders
native text (web DOM span layer) skip the glyph raster. Additive, default-off.

## 6.8

Rebuild picking up SharpAstro.Fonts.Shaping 1.5.551 (Fonts.Lib F6 zero-alloc bidi
path + F7 HarfBuzz-style per-lookup coverage-digest skipping): ≈3-4× faster shaping
(Latin sentence 280 -> 64 ns/char), zero-alloc preserved. Transitive via the
DIR.Lib.Shaping satellite; no DIR.Lib API change. The floating 1.5.* pin resolves
the new engine at build time, so the published nuspec floor moves to >= 1.5.551.

## 6.7

DIR.Lib.Shaping bidi: ShapingTextShaper now runs the full UAX #9 bidirectional
algorithm (via SharpAstro.Fonts.Shaping's BidiScriptItemizer) so mixed LTR/RTL
text orders correctly, with a ParagraphDirection option
(Auto/LeftToRight/RightToLeft). DIR.Lib core is unchanged.

## 6.0 (breaking)

Layout namespace + DSL. The layout engine moved into a new
DIR.Lib.Layout namespace and dropped the redundant `Layout` prefix: LayoutNode
-> Layout.Node, LayoutEngine -> Layout.Engine, LayoutContent -> Layout.Content,
LayoutAxis -> Layout.Axis (Sizing/SizeKind/Size<T>/DockChild/DockSide/ArrangedNode/
IMeasureContext also move into the namespace). A new Layout.Builder DSL + fluent
Node modifiers (.RowH()/.WStar()/.Bg()/.Clickable()/...) build the same records.
Source-breaking: consumers alias `using Layout = DIR.Lib.Layout;` (or import it)
and write Layout.Node / Layout.Builder / Layout.Sizing etc.

## 5.1

Markdown images: the inline grammar gains an `![` image
opener + imageSpan production (mirroring linkSpan), and a new MdImage
(Alt, Url) AST node + MarkdownInlineVisitor.Visit(ImageSpan). `![alt](url)`
now parses to MdImage instead of a literal `!` + link; renderers (Console.Lib)
rasterize or fall back to alt text.

## 4.2

Mhchem Phase-2: \ce{...} bodies now emit LaTeX math source
(Mhchem.Render → Mhchem.ToLatex) so chem flows through the same parser +
visitor pipeline as ordinary math. Display chem picks up real sub/super
box layout under BoxBuildingVisitor (Sixel / sextant / half-block) — the
box renderer earns proper layout for free. Latex grammar gains
\rightleftharpoons / \leftrightarrow as rel tokens; both visitors gain
\plus / \minus sign atoms (mhchem rewrites postfix +/- in script bodies
to these because the grammar treats bare +/- as binary operators).

## 4.1

Markdown subsystem (grammars + AST + visitors + mhchem)
moved here from Console.Lib so the parser layer is reusable beyond TUIs.

## 4.0 (breaking)

Codec divorce: DIR.Lib no longer pulls SharpAstro.Tiff /
.Exif / .Png / .Color.Icc transitively. BoxRasterizer.RenderToRgba returns an
RgbaImage; the (byte[], int, int) tuple form + RenderToPng helper are gone.
Consumers that need PNG/TIFF/JPEG encode the RgbaImage themselves.
