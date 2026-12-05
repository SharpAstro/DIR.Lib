# HTML for UI

`Prototype.LoadHtml(html, stylesheet?)` (namespace `DIR.Lib.Prototyping`) reads a document written as HTML and CSS and
returns what `Prototype.Load` returns for the prototype JSON it translates to (see `prototype-format.md`). Besides stacks, text,
buttons, links, images and inputs it reads the leaf forms (an empty `div` as a spacer or box, `canvas`, `i data-icon`,
`pre data-markdown`), the container forms (grid, wrap, dock, overlay, modal), tables and the attributes any element takes (`data-action`, `data-when` and the rest). The reading is
done by the `DIR.Lib.Html` package: `HtmlPrototype.Translate(html, stylesheet?)` gives the JSON, or the problems, and a
map from each JSON path to the source position it came from.

The HTML must be well formed (every tag closed, attribute values quoted). `stylesheet` gives the text of a linked sheet
by its `href` (`<link rel="stylesheet" href="x.css">`), or null.

**Everything outside this page is a problem, reported with its line and column** (`PrototypeProblem.Line`, `Column`,
and `File` for a problem inside a linked stylesheet, null for the HTML). Nothing is dropped silently, and a problem the
loader finds in the translated document is placed at the HTML that made it. The translator itself reports the loader checks
its output could fail, so a build-time translation that passes cannot be rejected by `Prototype.Load` at run time: a link
to a screen that is not there, a screen id used twice, a screen no link reaches from the entry, and an `id` used twice on
one screen.

`HtmlTranslation` also lists the names generated code is typed from, each with its source position: `Screens` (entry
first), `Calls` (from `onclick`, or the button `id`) and `Binds` (a control's `name`, with its kind: checkbox, text, switch, choice for a select or radio group, number for a range).

This page is held to the translator's tables by `HtmlForUiDocTests`.

## Elements

Every element also takes `id`, `class`, `style` and the global attributes below. An `id` becomes the node's `id`; it may hold letters, digits, `-` and `_`.
`html`, `head`, `title`, `meta`, `style` and `link` are document furniture and make no node.

| Element | Attributes | Becomes |
|---|---|---|
| `body` | none | the document: for `Translate`, its `width` and `height` in px are required and are the document's size (`TranslateScreen` takes none, see One screen per file) |
| `div` | `role`, `data-style` | `vstack`, or `hstack` / `vstack` by `display:flex`, `grid` by `display:grid`, `wrap` by `flex-wrap:wrap`, and a dock, overlay or modal by the rules in Containers; a `div` holding only text is a `text`; an empty `div` (no children, no text) is a `spacer`, and with a `background-color` a `box` of that colour, unless it declares `display:flex` or `display:grid`, when it stays that (empty) container; with `role="radiogroup"` a `buttonGroup` or `segmented`, see Controls (`role` and `data-style` are read on that form only) |
| `section` | `data-screen` | a screen when the body holds sections (`id` required, `data-screen` is the title); else a `vstack` |
| `header` | none | as `div` |
| `footer` | none | as `div` |
| `nav` | none | as `div` |
| `main` | none | as `div` |
| `p` | none | `text` |
| `span` | none | `text` |
| `label` | `for` | `text`; around a checkbox, or pointed at one by `for`, its words are the checkbox's `label`; the same for a switch and a radio (its option), see Controls; a `<label for>` at a `select`, a `progress` or a range stays an ordinary text element where it is written |
| `h1` | none | bold `text`, 28 px |
| `h2` | none | bold `text`, 22 px |
| `h3` | none | bold `text`, 18 px |
| `button` | `onclick` | `button`; `call:<onclick>`, else `call:<id>` when it has an `id`, else no action |
| `a` | `href` | `button` with style `link`; `href="#screen"` is `goto:screen`, and no other `href` is accepted |
| `img` | `src`, `width`, `height`, `alt` | `image` |
| `input` | `type`, `name`, `placeholder`, `role`, `min`, `max`, `value` | `type="text"` (the default) is a `textInput`, `type="checkbox"` a `checkbox` (a `switch` with `role="switch"`), `type="range"` a `slider` (`min`, `max`, `value`), `type="radio"` only inside a radiogroup (`value` is read there only); `name` is its `bind` and must be a state name; any other `type` is a problem |
| `select` | `name` | `dropdown`: its `<option>` texts are `options`; `name` is its `bind`; with no `width` it is `auto`, as wide as its widest option plus the caret, and it shows its first option |
| `option` | `value` | one entry of a `dropdown`'s `options`, and only inside a `select`; `value`, if written, must equal the text |
| `progress` | `value`, `max` | `progress` with `value` as value over `max` (default 1); no content; 160 wide when not stretched |
| `canvas` | `width`, `height` | `fill`, the area an app paints itself; `width` and `height` (px) are its `minWidth` and `minHeight`; no content |
| `i` | `data-icon` | `icon`; `data-icon` is an `IconKind` name (an unknown name is a problem), `font-size` its `iconSize` (14, the default text size, when none is declared or inherited) and `color` its `color`, declared or inherited; no content |
| `dialog` | `open`, `data-dismiss` | the card of a modal, and only as the second and last child of a container with one other child; see Containers |
| `pre` | `data-markdown` | `markdown`, and only as `<pre data-markdown>`; its text is the source as written (no whitespace collapse, one leading newline dropped) |
| `table` | none | `table`: the header row's `th` texts are its `columns` and their widths its `columnWidths`, and each other row is a `tableRow`; see Tables |
| `thead` | none | no node: it holds the table's header row; see Tables |
| `tbody` | none | no node: it holds the table's rows, and the text properties it declares pass to their cells |
| `tr` | none | in the header, no node; else a `tableRow` of its `td` cells, taking `data-action`, `data-double-action` and `data-selected-when` |
| `th` | none | one of the table's `columns` (its text) and `columnWidths` (its `width`), and only in the header row |
| `td` | none | one cell of a `tableRow`, read as a `div` in block flow: text, or elements stacked as a div stacks them; no `display` |

## Global attributes

Any element takes these, in addition to `id`, `class` and `style`.

| Attribute | Becomes |
|---|---|
| `data-action` | `action`: `goto:<screen>`, `set:<name>=<value>`, `toggle:<name>` or `call:<name>`, checked as the loader checks them (`set:target` and `toggle:target` are problems). On a `button` it wins over the `onclick` and `id` calls |
| `data-double-action` | `doubleAction`, the same forms |
| `data-when` | `when`: `<name>=<value>`; `target` takes only `compact` or `regular` |
| `data-selected-when` | `selectedWhen`, the same form |
| `title` | `tooltip` (over an `img`'s `alt`) |
| `data-dock` | on a block container: the container is a `dock`; see Containers |
| `data-side` | on a direct child of a dock: `left`, `right`, `top` or `bottom`, the edge it is pinned to; elsewhere a problem |

Two of `href`, `onclick` and `data-action` on one element are a problem at the second. A `goto:` in either action
counts as a link for the screens and their reachability, and a `call:` as a call.

Text is whitespace-collapsed and entities are decoded. A container may hold text or elements, not both, and a
button holds text only.

## Screens and links

A body holding `<section data-screen id="x">` elements has one screen per section, the first being the entry; it may
hold nothing else. A body with no sections is one screen, `main`. A link between screens is `<a href="#x">`, a call
for the host is `<button onclick="name">` (or its `id`).

## Properties

Any other property is a problem. A value is read as below; anything else is a problem at the value.

| Property | Accepted values |
|---|---|
| `color` | a colour; inherited |
| `font-size` | a length; inherited |
| `font-weight` | `bold`, `700`, `normal`, `400`; inherited |
| `font-family` | `monospace`; inherited |
| `text-align` | `left`, `start`, `center`, `right`, `end`; inherited |
| `display` | `block`, `flex`, `grid` (flex and grid only on a container, and not on a dock, overlay or modal) |
| `flex-direction` | `row` (default), `column`; needs `display:flex` |
| `gap` | a length; needs `display:flex` or `display:grid` |
| `flex-wrap` | `wrap` (a `wrap`), `nowrap` (the plain stack); needs `display:flex` |
| `grid-template-columns` | N equal columns, as `repeat(N, 1fr)` or `1fr` written N times; needs `display:grid`, and a grid needs it. Any other track list (px, auto, minmax, unequal fr) is a problem |
| `position` | `relative` on an overlay, `absolute` on its second child; anywhere else a problem |
| `inset` | `0` (or `0px`) on an overlay's second child; any other value is a problem |
| `flex-grow` | a number of zero or more, in a flex parent (not a wrapping one); the child's width (row) or height (column) becomes `star:<n>` |
| `box-sizing` | `content-box` (the default) or `border-box`; it applies to its own element only. Any other value is a problem at the value. See Sizing below |
| `justify-content` | `start`, `flex-start`, `center`, `end`, `flex-end`, `space-between`; needs `display:flex` |
| `align-items` | `start`, `flex-start`, `center`, `end`, `flex-end`; `stretch` on a column only (a row centres, so `stretch` there is a problem); needs `display:flex` |
| `width` | a length, `auto` or `100%` (`star`: the cross-axis fill; along a flex parent's main axis a problem, use `flex-grow`) |
| `height` | a length, `auto` or `100%`, as `width` |
| `padding` | one value, or a vertical and a horizontal one (`paddingY` and `padding`); uneven sides are a problem |
| `background-color` | a colour |
| `background` | a colour |
| `border` | width, `solid` and a colour, or `none` |
| `border-width` | one length |
| `border-style` | `solid` or `none` |
| `border-color` | one colour |
| `border-radius` | one length |

Under `:hover` only `background-color` is accepted (it becomes `hoverBackground`).

## Containers

Each container form lowers to an existing prototype kind. A misuse is a problem at its line and column.

| Form | Written as | Becomes |
|---|---|---|
| grid | `display:grid` with `grid-template-columns:repeat(N, 1fr)` (or `1fr` N times); `gap` applies | `grid` with `columns` N and `gap` |
| wrap | `display:flex` with `flex-wrap:wrap`; `flex-direction:column` makes it vertical; `gap` applies | `wrap` with `vertical` and `gap`; `flex-wrap:nowrap` stays the plain `hstack` / `vstack` |
| dock | `data-dock` on a block container; each child with `data-side` (`left`, `right`, `top`, `bottom`) is pinned | `dock`; a pinned child's `side`, and its `height` (top, bottom) or `width` (left, right) as `size` |
| overlay | `position:relative` on a container with exactly two element children, the second `position:absolute` with `inset:0` | `overlay`: the first child is the layer, the second is drawn over it |
| modal | a container whose second and last child is a `dialog`, the first child being the layer | `modal`: `open` is true with the `open` attribute, else false; `data-dismiss` on the dialog is the modal's `action` |

- A grid takes no `flex-direction`, `justify-content` or `align-items`; a wrap takes no `justify-content` or `align-items`,
  and a child of a wrap takes no `flex-grow`, `width:100%` or `height:100%` (the wrap kind takes no stretch). `grid-template-columns` needs `display:grid` and `flex-wrap` needs `display:flex`.
- A dock needs exactly one child without `data-side` (the fill) and every pinned child needs its extent in px. `data-dock`
  is a block container, never one with `display:flex` or `display:grid`. `data-side` outside a dock is a problem.
- An overlay with any other child count, a second child without `position:absolute` and `inset:0`, an `inset` other than 0,
  and a `position` or `inset` anywhere else are problems. `top`, `left`, `right`, `bottom` and `z-index` stay outside the subset.
- A `dialog` anywhere but as the second child of a container with one other child is a problem. `data-dismiss` takes the
  same actions as `data-action` (a `goto:` counts as a link, a `call:` as a call), and `open` is read on a `dialog` only.
  A dialog of fixed size is centred in the design area by the prototype's own rule.
- A dock, overlay or modal lays out its own children, so `display:flex` or `display:grid` on it is a problem.

## Controls

Each control lowers to an existing prototype kind with the loader's own checks restated, so a misuse is a problem at its
line and column. The format keeps one string per option and no initial value, so an `<option>` or a radio carries no
`selected` or `checked`, and a written `value` must equal the text it labels.

| Control | Written as | Becomes |
|---|---|---|
| dropdown | `<select name>` of `<option>` elements; a `<label for>` at it stays visible text where it is written; `width` is `auto` unless stated or stretched | `dropdown`: `options` are the option texts, `bind` the `name` |
| slider | `<input type="range" name min max value>`; `min` and `max` are numbers (0 and 100 when absent, as HTML), `max` above `min`; `value` is a number within them, else the midpoint `min + (max - min) / 2`; `color` is its fill | `slider` with `min`, `max`, `value`, `bind` and `color`; 130 wide unless stated or stretched |
| progress | `<progress value max>`; `value` from 0 to `max`, `max` above 0 and 1 when absent; a `<label for>` at it stays visible text; 160 wide unless stated or stretched; `color` is its fill | `progress`: `value` is `value / max`; `track` below |
| button group | a container with `role="radiogroup"` holding `<input type="radio" name value>`, each labelled by a wrapping `<label>` or a `<label for>` | `buttonGroup`: `options` are the label texts in order, `bind` the shared `name`; the container's own width, height and box properties go on the node |
| segmented | the same radiogroup with `data-style="segmented"` | `segmented`, as the button group |
| tabs | the same radiogroup with `data-style="tabs"` | `tabs`, a tab strip with the chosen tab underlined: `options` are the label texts in order, `bind` the shared `name`; while the state is unset the first tab shows |
| switch | `<input type="checkbox" role="switch" name>`; the label is optional, from a wrapping `<label>` or a `<label for>` | `switch` with `label` and `bind` |

- A progress has no common background: `background-color` (and `background`) on it is its `track`, the colour of the
  unfilled part, and `color` is the fill. This follows a browser, where the background of a `<progress>` is its track.
  An unset track is the theme's separator colour.
- A `select` holds `<option>` elements and nothing else, at least one, each with text; `selected` is a problem. A `range`
  takes no `value`, `step` or label (a `<label for>` at one is an ordinary text element); a `progress` without a `value`
  (an indeterminate bar) is a problem.
- A radiogroup holds only radio inputs and their labels, at least one, all with one `name`; two names, a radio with no
  label, `checked`, other content and a `data-style` other than `segmented` or `tabs` are problems. A radio outside a radiogroup is a
  problem, and so is `display:flex` or `display:grid` on the group (it lays out its own options).
- Only `role="switch"` is read on a checkbox, and only `role="radiogroup"` on a container; any other `role` is a problem.
- The bind kinds, and the C# type each gets at build time: checkbox and switch are a flag (`bool`), text input, select and
  radio group a string (`string`), range a number (`double`).

## Tables

A table is drawn by the prototype's own `table` kind, in the theme's colours: one header row and rows of cells, every row
sized by the same columns.

```html
<table>
  <thead>
    <tr><th style="width:160px">File</th><th>Kind</th><th style="width:80px">Exposure</th></tr>
  </thead>
  <tbody>
    <tr data-action="set:pick=1" data-selected-when="pick=1"><td>frame_0001.fits</td><td>light</td><td>300 s</td></tr>
  </tbody>
</table>
```

- The header row is required and comes first: a `thead` holding one `tr` of `th` cells, or the table's first `tr` when all
  its cells are `th`. Its texts are the `columns`. A `th` holds text only and reads only `width`: a length in px is that
  column's width, and a column with no `width` (or `width:auto`) shares what the fixed columns leave, equally. When no
  `th` states a width, `columnWidths` is left out and every column shares.
- Every other `tr` is a row (in a `tbody`, or directly in the table) of `td` cells in column order. A row with fewer cells
  leaves the rest empty; a cell past the last column is a problem, since it would not be drawn. A row takes the actions and
  `data-selected-when`; while its condition holds it is drawn selected, and a row with an action or a double action is
  reachable with Up, Down and Enter.
- A `td` is read as a `div` in block flow, so it holds text, or elements stacked as a div stacks them; put a
  `<div style="display:flex">` inside it for a row of content. `colspan`, `rowspan`, `display`, `width` and `height` on a
  cell are problems: its column sets its width and its row its height.
- `thead`, `tbody` and the header `tr` make no node of their own: an attribute on one is a problem, and so is a property
  it declares, except that the text properties (`color`, `font-*`, `text-align`) a `tbody` declares pass to its cells as
  CSS inherits them. The header row's colours, font and padding are the theme's. A rule whose selector is `*` alone (a
  reset such as `* { padding: 0 }`) is not reported on them, nor on a `th`, nor are its layout names, a cell's width and
  height, a body `tr`'s width, or its `:hover` declarations, and `box-sizing` never is. A universal width or height on a
  `td` and a universal width on a body `tr` are dropped, not emitted (a universal height on a `tr`, and any size on the
  table itself, stay); a rule that names the element, a class, an id, scopes
  the `*` (`.x *`) or sets the style attribute still is.
- A table, a row group and a row lay out their own children, so `display`, the flex properties and `grid-template-columns`
  on them are problems, and so are `width` and `padding` on a `tr` (CSS ignores both). A `height` on a `tr` is that row's
  height. `caption`, `colgroup`, `col` and `tfoot` are problems.

## One screen per file

`HtmlPrototype.TranslateScreen(html, id, stylesheet?)` translates a document whose body is ONE screen, for a host that keeps
the document's header (`width`, `height`, `entry`, `targets`) in one file and each screen in its own, as pilot does. It
returns an `HtmlTranslation` whose `Json` is that screen's object, `{"id", "title", "root"}`, and whose source map is keyed
from `$` as that object (`$.root.children[0]`). A host that places the object at `$.screens[i]` strips that prefix from a
loader problem's path before `TryGetSource`.

- The body is the screen's root. It needs no `width` or `height`; one on the body is a problem saying the host's header
  holds the size. A `<section data-screen>` in the body is a problem.
- `id` must follow the id rule (letters, digits, `-` and `_`). The title is the head's `<title>` text when there is one, else the id.
- `Screens` holds the one id; `Calls` and `Binds` are as `Translate` gives them.
- A `goto:` cannot be checked against screens in other files, so the translator does not. The host's `Prototype.Load` of the
  assembled document checks it, and the host places the problem back at the screen's HTML through the map.
- A problem in a linked stylesheet carries the `File` (the `href`), line and column, as in `Translate`. `Translate` itself is unchanged.

## Still out

Each is a problem at its line and column, not dropped: the prototype kinds `tree`, `treeRow`, `split` and `busyButton`; a
table column sized to its content (`auto`) or by a weight (`star:<n>`); margins, floats, positioning other than the overlay
form, media queries and animation.

## Selectors

Type, class and id selectors, compounds of them (`button.tool`), the descendant (space) and child (`>`) combinators,
comma lists, and `:hover` on the last compound. Specificity and source order decide as in CSS; the `style` attribute wins;
the inherited properties above pass from parent to child. The universal selector `*` is accepted alone, leading a compound (`*.a`, `*#x`, `*:hover`) and as any part with combinators (`.a > *`, `* .b`); it adds nothing to specificity, so `* { box-sizing: border-box; }` is the usual reset and any type selector beats it. `a*` stays malformed. The attribute selector, sibling combinators,
other pseudo-classes and pseudo-elements, `@` rules and `!important` are problems.

## Colours and units

A colour is `#rgb`, `#rgba`, `#rrggbb`, `#rrggbbaa`, `rgb()` / `rgba()`, one of the sixteen basic names or `transparent`, or
`var(--Role)` for a palette role of `prototype-format.md`. The only unit is `px`; a unitless length is accepted only
as 0.

## At build time

A `*.html` file can be translated while the project compiles, so its screens, calls and bound values are typed members
and a mistake is a compile error at the HTML's line and column.

1. Reference `DIR.Lib` (11.122 or later). Its package carries the generator and `DIR.Lib.Html` in `analyzers/`.
2. List the pages, and every stylesheet they link, as AdditionalFiles (the stylesheet is found by its `href`, relative to the page):

```xml
<ItemGroup>
  <AdditionalFiles Include="ui/settings.html" />
  <AdditionalFiles Include="ui/settings.css" />
  <AdditionalFiles Include="ui/toolbar.html" Namespace="MyApp.Panels" ClassName="MainToolbar" />
</ItemGroup>
```

The class is a `public partial class` named for the file in PascalCase (`settings.html` gives `Settings`) in the project's
`RootNamespace`; the AdditionalFiles metadata `Namespace` and `ClassName` override either. A project with no `*.html`
AdditionalFiles is not affected.

The generated class holds:

- `PrototypeJson`, the translated prototype, and `Document`, the loaded document (read once on first use);
- `Screens`, a constant per screen id;
- `State`, the `PrototypeState` the instance owns, and `Play(renderer, theme, faces)` or `Play(renderer, theme, fontPath)`, which return a `PrototypePlayer<TSurface>` over it (several players share the state);
- a `<Name>Clicked` event per call name (`onclick`, or a button `id`), raised from the player's `Called`;
- a property per bound name (`bool` for a checkbox or a switch, `double` for a range, `string` for a text input, a select or a radio group) and a `<Name>Changed` event.

```csharp
var settings = new Settings();
settings.SaveClicked += () => Save(settings.UserName, settings.DarkMode);
var player = settings.Play(renderer, theme, fontPath);
```

Every problem is an error diagnostic, at the HTML or linked stylesheet's line and column, and a file with an error
emits no source:

| Id | Meaning |
| --- | --- |
| `DIRHTML001` | The HTML cannot be translated: an element, attribute or CSS property outside the subset, a link to no screen, a screen no link reaches, a duplicate screen id or id, an input bound to the read-only `target`. |
| `DIRHTML002` | Two names generate one member, including the fixed members and the class itself. |
| `DIRHTML003` | A name is bound by controls of different types: a flag (checkbox, switch), a number (range) and a string (text input, select, radio group). A checkbox and a switch share a name, as do a text input, a select and a radio group. |
| `DIRHTML004` | A file name, `Namespace` or `ClassName` metadata, or an id is no C# identifier once turned into a member name. |
| `DIRHTML005` | Two HTML files would generate one type (the same namespace and class name). Files of one name in different folders do not clash when `Namespace` or `ClassName` metadata gives them different types. |

## Where it differs from a browser

- A container is a `vstack`. A child of a flex column with no `width`, and no `align-items` saying otherwise, stretches across it, as CSS does (`align-items` defaults to `stretch`): the translator emits `width: star` on it, so a field row in a column is as wide as the column and `justify-content:end` on that row right-aligns its children. `align-items` `start`, `flex-start`, `center`, `end` or `flex-end` on the column turns that off, and a `width`, `width:100%` or `flex-grow` on the child is kept as written. In block flow (no `display:flex` or `grid`), block-level children (`div`, `section`, `header`, `footer`, `nav`, `main`, `p`, `h1` to `h3`, `pre`, `table`) stretch the same way, and inline-level ones (`span`, `label`, `a`, `button`, `img`, `i`, `input`, `select`, `progress`, `canvas`) keep their own width, as in a line of text. A wrap's children never stretch, and a dock, overlay and modal already fill theirs.
- A control that is not stretched (a row's child, an inline child of block flow, a child of a column with `align-items` other than `stretch`) and has no `width` and no `flex-grow` gets Edge's default width at 14 px: 130 for a range, 170 for a text input, 160 for a progress, and `auto` for a select (as wide as its widest option plus the caret). In a stretching column the stretch wins, so a progress fills the column where a browser keeps it at 10em.
- A stretched text input, range, progress or select still counts its browser width (170, 130, 160, widest option plus the caret) toward a parent with no width, so a "label above field" column inside a row is as wide as its field (the translator emits `minWidth` beside `width: star`). A dropdown shows its first option when nothing is chosen, but its bound state stays empty until the user chooses, unlike a browser's `select.value`. The same holds for a range: its `value` (or midpoint) is only the position shown, never written into the state, so the generator's typed bind property still reads the state and is 0 until the user moves the knob. Block level is decided by element name, so a `<span style="display:flex">` holding elements is not stretched in block flow.
- A link, an icon, an image, a switch, a checkbox, a canvas, a fill, a button group and a segmented control keep their own width in a column even though a browser would stretch the element: the themed control draws its text or track at its left edge, so a stretched link's text would not sit where the browser's does, and an image would distort.
- A flex row (`hstack`) centres its children across the row, so `align-items` omitted is `center`; a browser's default is `stretch`.
- `flex-grow` on a child sets its size along the axis, as the prototype format's star sizes do; `justify-content` has no
  effect where a child grows, as in CSS.
- A button, link or input is the themed control and draws its own text: its colour, size and weight are not set by CSS. A universal rule's text properties (`* { color: ... }`) are ignored there, not reported.
- A dock is `data-dock` and `data-side`, not a CSS property, since CSS has no dock; the closest browser layout is a grid with named areas, which this subset does not read.
- An overlay's second child fills the first (`inset:0`) in a browser as well, but only because the first is its positioned parent's in-flow content; the translator reads the two children, not the cascade of positions.
- A modal's `dialog` is drawn as the card of an always-modal layer, not as the browser's top-layer `<dialog>` with its own backdrop.
- A table is as wide as its parent gives it, and lays out as a browser's table with `table-layout:fixed` and `width:100%`: a `th` width in px is its column's width, and the columns without one share the rest equally, never sized by their content. Every row is one line high unless its `tr` states a `height`. The header's colours and font, and the room around each cell and between the columns, are the theme's, not CSS's; a `td`'s own `padding` is added inside that.
- A tab strip is a radiogroup (`data-style="tabs"`), so its state holds the chosen tab's label, as a button group's does; the panels under it are ordinary elements shown with `data-when`.
- There is no margin, float, other position, other percentage or `em`: spacing is `gap` and `padding`.
- An empty `div` is a spacer (or a box with a background): it takes no space of its own unless it has a `width`, `height` or `flex-grow`. An empty `div` that declares `display:flex` or `display:grid` stays that container, with no children.
- **Sizing is content-box, as CSS's default.** An authored `width` or `height` given as a length is the content, so the translator adds the padding on both sides of that axis (horizontal padding for width, vertical for height) and the drawn border width on both sides (the `border` width, 1 when a colour is drawn without one, 0 with none). A dock side's `size` comes from that folded length. `box-sizing:border-box` (on the element, or for all by `* { box-sizing: border-box; }`) keeps the length as written. (A range's midpoint and written value are not snapped to its step, which a browser does.) A `button`, `select`, `progress` and a checkbox or radio `input` are `border-box` by default, as a browser's own stylesheet draws them, so their length is never folded unless they say `box-sizing:content-box`; a text `input` and a range are content-box, as a browser draws them, and fold like any other element. Left as written under either: `auto`, `100%` / star and the star a `flex-grow` sets (a browser overflows with `width:100%` plus padding, and reproducing an overflow is not the goal), the body's `width` and `height` (the document's size), the `width` and `height` attributes of `img` and `canvas`, and the widths the translator gives an unsized control itself (range 130, text 170, progress 160, select as wide as its widest option).
- `width:100%` or `height:100%` is `star`, so it fills what is left across the parent's axis; along a flex parent's main axis a browser would overflow, so the translator asks for `flex-grow` instead, and in a wrap, which takes no stretch, either is a problem.

## Two more rules the translator enforces

- A modal whose `dialog` carries `data-dismiss` must not also carry `data-action` on its container: both set the modal's action, so use one.
- A radiogroup is its own form and cannot also be a dock (`data-dock`).
