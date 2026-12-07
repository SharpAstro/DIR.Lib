# Prototype document format

A prototype is one JSON document of screens. `Prototype.Load(json)` (namespace `DIR.Lib.Prototyping`) reads it and
returns the document, or every problem found, each with its JSON path (`$.screens[2].root.children[0].kind`).

A document can also be written as HTML and CSS: `Prototype.LoadHtml` translates a subset into this format, see [html-for-ui.md](html-for-ui.md).

This page is the vocabulary. The table behind the loader is `PrototypeVocabulary`, and `PrototypeFormatDocTests`
fails when this page and that table differ: every kind and every property below is accepted by the loader, and
every one the loader accepts is below. Each node maps one to one onto a `Builder` call of the same name.

## Document

| Property | Type | Notes |
|---|---|---|
| `width` | number | design width, greater than zero, required |
| `height` | number | design height, greater than zero, required |
| `entry` | string | id of the screen the prototype starts on, required |
| `targets` | array | the surfaces the prototype is for, optional (see below) |
| `screens` | array | the screens, at least one, required |

A screen has `id` (required, unique), `title` (optional, defaults to the id) and `root` (required, a node).
Every screen must be reachable from `entry` by a `goto` action.

A target is an object with `name` (required, unique), `width` and `height` (design units, greater than zero; give
both or neither) and `scale` (optional, greater than zero, default 1). A name alone is a target with no size, for the
host to give a built-in one: `Check` reports it, `Render` refuses it, and a player set to it draws at the
document's size. A document with no `targets` has one, named `design`, at the document's `width` and `height`
and scale 1.

`target` is a reserved, read-only state: the player sets it before building each frame, to `compact` when the design
width it draws at is under 600 design units and to `regular` otherwise. A `when` of `target=compact` or
`target=regular` shows a node on one kind of target only; any other value is a problem. `set:target=...`,
`toggle:target` and `bind: "target"` are problems too.

`Prototype.Check(document, theme?, options?, fontPath?)` and `Prototype.Render(document, theme?, fontPath?)`, given
no sizes, run at every target: the surface is `width * scale` by `height * scale` pixels, drawn by a player at that
target, so `target` follows the target's design width. A finding names its target (`PrototypeFinding.Target`, shown
as `@name` in its text) and a render returns `(Target, Screen, Image)`. The sized overloads draw at a size and leave
the target name empty. `Check` never uses `target` as a state variant: it comes from the size.

## Faces

A bold run (`weight: bold`, the heading and label styles) and a mono run (`face: mono`) are drawn in a face of their own
only when the host gives one. `PrototypeFaces` names them (`Regular`, `Bold`, `Mono`, `MonoBold`); `Prototype.Check`,
`Prototype.Render` and `PrototypePlayer` take it in a new overload. What a face falls back to:

- **A face left null** draws in the face the painter falls back to: bold in `Regular`, mono in `Regular`, bold mono in `Mono`.
- **A `fontPath` given** (the older overloads, and the player constructor taking a path) names the one face every run
  draws in, so the result does not depend on the machine: bold and mono are the same face as the body.
- **No `fontPath` and no faces** (`Check` and `Render` with a null path) use `PrototypeFaces.Platform()`: Arial as the body
  face with its bold where installed (else the platform's default face), and the platform's monospace face from
  `FontResolver.ResolveSystemFont`. A platform without a default face throws, as before.

## Nodes

A node is an object with `kind` (required), the kind's properties, the common properties, and:

- `children`: an array of nodes, for the kinds that take them.
- `action`: what a click does. `goto:<screen>`, `set:<name>=<value>`, `toggle:<name>` or `call:<name>`.
- `when`: `<name>=<value>`; the node is shown only while that state equals the value (equality only).
- `selectedWhen`: `<name>=<value>`, validated like `when`; while it holds the node is drawn selected (the `Selection` fill and an `Accent` edge).
- `doubleAction`: an action in the form of `action`, run on a double-click. A node with a `doubleAction` and no `action` is still clickable, so the double-click reaches it. **Enter** reaches only the rows of a `tree` and a `table`: each is a declared list (Up and Down move a cursor that shows a focus ring, Enter runs the row's `doubleAction`, else its `action`). Enter does nothing on any other node, because no other kind is a list the keyboard can be in. A `tableRow` with neither an `action` nor a `doubleAction` is not clickable and the cursor steps over it.
- `bind`: a state name, for `textInput`, `checkbox`, `switch`, `slider`, `buttonGroup`, `segmented` and `dropdown`.

`call:<name>` tells the host and does nothing else: it raises `PrototypePlayer.Called` with a `PrototypeCall` (`Name`, `NodeId`, `ScreenId`), and changes no state and no screen. The name follows the id rule (letters, digits, '-' and '_'). It is taken wherever an action is: `action`, `doubleAction`, `trailingAction`, Enter on a tree or table row, and a modal's scrim. A node with an `id` calls nothing unless its action says `call:`; calling `<id>` for a button is the choice of whatever translates HTML into this format, not of the format.

State names are letters, digits and underscores, not starting with a digit. A `key` is unique within its screen. An `id` is letters, digits, '-' and '_' (a leading digit is allowed), unique within its screen; ids and keys share one namespace per screen, so an id may not equal the key of another node (one node may use the same word for both).

## Common properties

Accepted by every kind.

| Property | Type | Notes |
|---|---|---|
| `padding` | number | `Pad` |
| `paddingY` | number | `Node.PaddingY`: the vertical inset, overriding `padding` down the vertical; with no `padding` the horizontal inset is 0 |
| `background` | colour | `Bg` |
| `border` | colour | `Border` colour |
| `borderWidth` | number | default 1 |
| `borderRadius` | number | default 0 |
| `width` | size | `W`: a number, `"auto"`, `"star"` or `"star:<weight>"` |
| `height` | size | `H`, same forms |
| `key` | string | names the node |
| `id` | string | names the node; letters, digits, '-' and '_', unique within its screen; carried as `Layout.Node.Id`. A clickable node's hit is `ButtonHit(id)`, ahead of `key`; a `tree` or `table` row keeps its list hit |
| `tooltip` | string | `WithTooltip` |
| `side` | enum | `left`, `right`, `top`, `bottom`: pins a child of a `dock` |
| `size` | number | extent of a docked child along its dock axis |
| `hoverBackground` | colour | `BgHover`: the fill while the pointer is over the node |
| `revealOnHover` | bool | the node shows only while its row is hovered or selected |
| `selectedWhen` | string | `<name>=<value>`: drawn selected while the state equals the value |
| `doubleAction` | string | an action run on double-click, and on Enter for a tree row or a table row |

## Numbers

A number that measures something drawn may not be below zero, and one that is is a load problem at its path:
`padding`, `paddingY`, `borderWidth`, `borderRadius`, `size`, `gap`, `firstExtent`, `fontSize`, `iconSize`, `minWidth`,
`minHeight`, a `treeRow`'s `depth` (a whole number), and a `width` or `height` given as a number. Zero is accepted. A slider's `min` and `max` and a
progress `value` are values, not extents, and may be any number.

## Colours

A colour is a `UiPalette` role name or `#rgb`, `#rrggbb` or `#rrggbbaa`.

Roles: `ContentBg`, `PanelBg`, `HeaderBg`, `Separator`, `SeparatorStrong`, `BodyText`, `DimText`, `HeaderText`, `Accent`, `AccentAlt`, `Selection`, `SelectionText`, `Focus`, `Info`, `Warn`, `Error`, `Success`

## Kinds

### `vstack`

Children top to bottom (`Builder.VStack`).

| Property | Type | Notes |
|---|---|---|
| `gap` | number | between children |
| `align` | `start`, `center`, `end` | `Node.Align`: where a child that is not star across sits across the column (left, centre, right). Omitted: `start` |
| `justify` | `start`, `center`, `end`, `spaceBetween` | where the children sit down the column, through star spacers. Omitted: `start`. No effect when a child is star in height, which takes the free space as CSS flex-grow does |

### `hstack`

Children left to right (`Builder.HStack`), centred on the row's vertical middle (since 11.104; before it every child sat at the top, so a row of mixed heights laid out differently).

| Property | Type | Notes |
|---|---|---|
| `gap` | number | between children |
| `align` | `start`, `center`, `end` | `Node.Align`: where a child that is not star across sits across the row (top, middle, bottom). Omitted: `center` |
| `justify` | `start`, `center`, `end`, `spaceBetween` | where the children sit along the row, through star spacers. Omitted: `start`. No effect when a child is star in width, which takes the free space as CSS flex-grow does |

### `grid`

| Property | Type | Notes |
|---|---|---|
| `columns` | integer | required |
| `gap` | number | between cells |

### `wrap`

Children flow onto further lines (`WrapH`, or `WrapV` with `vertical`).

| Property | Type | Notes |
|---|---|---|
| `gap` | number | between children |
| `vertical` | bool | flow top to bottom |

### `dock`

One or more children pinned to edges (each sets `side` and `size`), and exactly one child without `side` that takes the rest.

### `split`

Exactly two children and a divider.

| Property | Type | Notes |
|---|---|---|
| `axis` | enum | `horizontal` (default) or `vertical` |
| `firstExtent` | number | the first pane's extent |

### `overlay`

Exactly two children: the layer, then the one drawn on top.

### `modal`

Exactly two children: the layer, then the modal card. `action` runs when the scrim is pressed.

| Property | Type | Notes |
|---|---|---|
| `open` | bool | whether the card is shown (default true) |

### `text`

| Property | Type | Notes |
|---|---|---|
| `text` | string | required |
| `fontSize` | number | default 14 |
| `color` | colour | |
| `align` | enum | `near`, `center`, `far` |
| `weight` | enum | `regular` or `bold`; drawn in the bold face (see Faces) |
| `face` | enum | `ui` (default) or `mono`; drawn in the monospace face (see Faces) |
| `style` | enum | `body` (default), `heading` (bold, larger) or `label` (small, upper-case, `DimText`); sizes come from the theme's metrics |

### `button`

The themed button; its `action` runs on a press.

| Property | Type | Notes |
|---|---|---|
| `text` | string | required |
| `style` | enum | `accent`, `standard` (default), `subtle`, `link` (a hyperlink), or a pill: `pass`, `pending`, `fail` (status tints, pill-round) and `lit` (the accent fill, pill-round) |
| `disabled` | string | the reason, shown as the tooltip; the button is flat and does nothing |
| `icon` | string | an `IconKind` name |
| `opens` | bool | adds a right-pointing caret |

### `switch`

Takes `bind`: the state holds `true` or `false`, and a press flips it. The themed switch (`Builder.Switch`). With none of
`switchSize`, `stateLabel`, `locked` and `changing` it is the switch whose `label` is part of its press. With any of them it
is the DSN-1 v4 sized switch: only the switch itself is the press, never the words or row beside it. The size is
`switchSize` and not `size`, which is the common property of a docked child.

| Property | Type | Notes |
|---|---|---|
| `label` | string | beside the track and part of its press (not the sized switch) |
| `labelBefore` | bool | the label before the track |
| `disabled` | string | the reason, shown as the tooltip; the switch is flat (locked, on the sized switch) and does nothing |
| `switchSize` | enum | `regular` (default, 40 by 22), `small` (30 by 16) or `row` (36 by 20 with its ring room inside a `ButtonHeight` row, so it shares a row with a Standard button) |
| `stateLabel` | string | the state in words beside the sized switch, which takes no press |
| `locked` | bool | dimmed with its value kept, and it takes no press |
| `changing` | bool | the knob parked in the middle, and it takes no press |

### `tree`

A column of `treeRow` children, and nothing else. Takes `bind`: the state holds the `key` of the selected row.

### `treeRow`

Only valid directly inside a `tree`. A row of the tree: indent, an optional mark, the text, a note and a trailing
icon. A press on the row sets the tree's `bind` to the row's `key` and runs its `action`; the row is selected, with
the theme's selection fill and an accent edge, while the bind equals its `key` (a row with no `key` is never
selected). The row lights on hover.

| Property | Type | Notes |
|---|---|---|
| `text` | string | required |
| `depth` | integer | indent levels, not below zero; default 0 |
| `mark` | string | an `IconKind` name drawn before the text (a state mark) |
| `note` | string | dim text after the text |
| `trailingIcon` | string | an `IconKind` name drawn at the end, shown only while the row is hovered or selected |
| `trailingAction` | string | an action run when the trailing icon is pressed; needs `trailingIcon` |

### `tabs`

A tab strip with the selected tab underlined in the `Accent`. Takes `bind`: the state holds the chosen option;
unset, the first tab is shown. A press on a tab sets the bind. A tab's width is its label measured by the player's
renderer; built with no surface it is estimated at 0.6 of the font size per character.

| Property | Type | Notes |
|---|---|---|
| `options` | string array | required: the tab labels |

### `table`

A header row and `tableRow` children, and nothing else. The header uses the palette's `HeaderBg` and `HeaderText`;
every row is sized by the same columns and gap, so a title sits over its values.

**Known defect:** a table narrower than its fixed columns (at 240 wide, `columnWidths` of 140 and 80 leave a `star` column no room) draws its cells overlapping. Keep a table at or above the sum of its fixed columns plus a usable star column; the narrowest captured width is 320. Not yet fixed in the engine.

| Property | Type | Notes |
|---|---|---|
| `columns` | string array | required: the column titles |
| `columnWidths` | size array | one per column: a number, `"auto"`, `"star"` or `"star:<weight>"`; default all `"star"` |

### `tableRow`

Only valid directly inside a `table`. Its children are its cells, in column order; extra cells are dropped and
missing ones left empty. A row lights on hover, and takes `selectedWhen`, `action` and `doubleAction`.

### `markdown`

| Property | Type | Notes |
|---|---|---|
| `source` | string | markdown source, required |

### `icon`

| Property | Type | Notes |
|---|---|---|
| `icon` | string | an `IconKind` name, required |
| `iconSize` | number | omit to match the text beside it |
| `color` | colour | |

### `image`

A picture from a file. The common `width`, `height`, `tooltip` and `action` apply, so a picture can be clicked
(`goto:`) like any other leaf.

| Property | Type | Notes |
|---|---|---|
| `source` | string | the file, relative to the document's folder, required |
| `fit` | `contain`, `cover`, `stretch` | how the picture sits in its box; `contain` when omitted |

Example (a node, not a whole document):

    { "kind": "image", "source": "art/cat-asleep.svg", "width": 96, "fit": "contain", "tooltip": "Asleep", "action": "goto:awake" }

- **Source rules.** The path is relative to the folder the document lives in (the design's `draft/` or `versions/vN/`),
  with `/` or `\` between segments. Load refuses, at the node's `source` path, an absolute path, a drive, a URL or any
  scheme, a `..` that leaves the folder, and an extension other than `.svg` or `.png` (either case). Nothing is
  fetched from anywhere but that folder; the host gives it, and a host that gives none draws a placeholder and
  `Prototype.CheckImages` says so.
- **Formats.** `.svg` is read by `SharpAstro.Svg` and rasterised at the size it is drawn, up to four times the
  surface's longer side (a larger placement is rasterised at that cap and scaled up; `<animate>` is not
  supported). `.png` is decoded by `SharpAstro.Png`; `Render` and `Check` draw an animated PNG's
  frame 0 (clock 0, so renders stay deterministic); the player plays it on the host's motion clock
  (`WindowUiSettings.MotionMilliseconds`): each frame's own delay, the file's loop count (0 for ever), a hold on the
  last frame when a counted play ends, and a restart at frame 0 on re-entering the screen.
- **Sizing.** With a number for `width` or `height` alone, the other follows the picture's aspect ratio. With neither,
  the picture's own size is used (pixels for a PNG, the drawing's own units for an SVG). With both, the box is as
  given and `fit` decides what happens to the proportions: `contain` shows the whole picture inside the box and leaves
  the rest bare, `cover` fills the box and crops what overflows, `stretch` fills it and distorts.
- **Limits.** A file over 2 MB, or a picture over 2048 px on a side, is a `Prototype.CheckImages` problem (as is a
  missing file, a folder, a path that leaves the folder, or bytes that cannot be decoded), reported at the node's
  `source` path with its own message. A picture that failed draws as a neutral box in the palette's `HeaderBg` with a
  `Separator` edge, and never throws.
- A cell surface (Console.Lib) draws nothing for an image yet.

### `box`

A fixed-size box; size it with the common `width` and `height`.

| Property | Type | Notes |
|---|---|---|
| `color` | colour | transparent when omitted |

### `fill`

The escape hatch an app paints itself.

| Property | Type | Notes |
|---|---|---|
| `minWidth` | number | |
| `minHeight` | number | |

### `spacer`

An empty node that takes the space its sizing gives it.

### `textInput`

Takes `bind`.

| Property | Type | Notes |
|---|---|---|
| `placeholder` | string | |
| `fontSize` | number | |
| `minWidth` | number | the floor of the width a parent measures while the input is stretched (`width` `star`) |

### `checkbox`

Takes `bind`.

| Property | Type | Notes |
|---|---|---|
| `label` | string | required |

### `buttonGroup`

Takes `bind`: the state holds the chosen option.

| Property | Type | Notes |
|---|---|---|
| `options` | string array | required |

### `segmented`

Takes `bind`: the state holds the chosen option. The themed segmented control (`Builder.Segmented`): one rounded track,
the chosen option a raised pill, Left and Right moving the choice while it has the keyboard.

| Property | Type | Notes |
|---|---|---|
| `options` | string array | required |

### `busyButton`

The themed button for a long task (`Builder.BusyButton`), drawn in the one state its `state` names; a press does nothing
here, the player has no task to run.

| Property | Type | Notes |
|---|---|---|
| `label` | string | required: the button at rest |
| `busyLabel` | string | required: the verb in progress, such as "Solving…" |
| `state` | enum | `rest` (default), `busy`, `overdue` (busy and past its estimate), `stopping`, `done` or `failed` |
| `estimate` | string | beside the button: words ("about 15 seconds") or a count ("step 4 of 9") |
| `stoppable` | bool | a Stop segment grows out of the button's left edge while busy |
| `result` | string | beside a done button the result, beside a failed one the reason |

### `dropdown`

Takes `bind`: the state holds the chosen option.

| Property | Type | Notes |
|---|---|---|
| `options` | string array | required |
| `label` | string | the caption while the state holds no value; with no `label` the first option is shown, as a select shows |

With `width` `auto` the dropdown is as wide as its widest option (and its caption) plus its padding and the caret, measured by the engine, and the same width open and closed. A dropdown with `width` `star` keeps that width as the floor of what a content-sized parent measures. The bound state stays empty until an option is chosen, though the first option is shown.

### `slider`

Takes `bind`.

| Property | Type | Notes |
|---|---|---|
| `min` | number | |
| `max` | number | |
| `value` | number | the position shown while the bound state is unset, never written into the state; an unbound slider starts there. Without it the slider shows `min` |
| `color` | colour | fill colour |
| `minWidth` | number | the floor of the width a parent measures while the slider is stretched |

### `progress`

| Property | Type | Notes |
|---|---|---|
| `value` | number | fraction, 0 to 1, required |
| `label` | string | |
| `color` | colour | fill |
| `track` | colour | |
| `minWidth` | number | the floor of the width a parent measures while the bar is stretched |

## Example

```json
{
  "width": 360,
  "height": 640,
  "entry": "home",
  "screens": [
    {
      "id": "home",
      "title": "Home",
      "root": {
        "kind": "vstack", "gap": 8, "padding": 12, "background": "PanelBg",
        "children": [
          { "kind": "text", "text": "Welcome", "fontSize": 20, "color": "HeaderText" },
          { "kind": "text", "text": "Go to settings", "color": "Accent", "action": "goto:settings" }
        ]
      }
    },
    {
      "id": "settings",
      "root": {
        "kind": "vstack", "gap": 8,
        "children": [
          { "kind": "checkbox", "label": "Dark mode", "bind": "dark" },
          { "kind": "text", "text": "Dark is on", "when": "dark=true" },
          { "kind": "text", "text": "Back", "action": "goto:home" }
        ]
      }
    }
  ]
}
```

## Known limits

What the loader and builder do on purpose, or have not tightened yet:

- **Loading.** The loader walks a `JsonDocument` by hand rather than deserializing through the source-generated
  context, because a node's properties depend on its `kind` and every problem needs its JSON path. No reflection is used, so the AOT rule holds.
- **Modal card.** A modal card is centred by the document design size, even when the modal is nested in a smaller
  container. Declare modals at the screen root.
- **Dropdown state.** Dropdowns that share a `bind` share one open state, as inputs sharing a `bind` share one value.
  Give each dropdown its own `bind`.
