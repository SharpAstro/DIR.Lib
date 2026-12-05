# HTML for UI

`Prototype.LoadHtml(html, stylesheet?)` (namespace `DIR.Lib.Prototyping`) reads a document written as HTML and CSS and
returns what `Prototype.Load` returns for the prototype JSON it translates to (see `prototype-format.md`). Besides stacks, text,
buttons, links, images and inputs it reads the leaf forms (an empty `div` as a spacer or box, `canvas`, `i data-icon`,
`pre data-markdown`) and the attributes any element takes (`data-action`, `data-when` and the rest). The reading is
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
first), `Calls` (from `onclick`, or the button `id`) and `Binds` (an input `name`, with its kind, checkbox or text).

This page is held to the translator's tables by `HtmlForUiDocTests`.

## Elements

Every element also takes `id`, `class`, `style` and the global attributes below. An `id` becomes the node's `id`; it may hold letters, digits, `-` and `_`.
`html`, `head`, `title`, `meta`, `style` and `link` are document furniture and make no node.

| Element | Attributes | Becomes |
|---|---|---|
| `body` | none | the document: its `width` and `height` in px are required and are the document's size |
| `div` | none | `vstack`, or `hstack` / `vstack` by `display:flex`; a `div` holding only text is a `text`; an empty `div` (no children, no text) is a `spacer`, and with a `background-color` a `box` of that colour |
| `section` | `data-screen` | a screen when the body holds sections (`id` required, `data-screen` is the title); else a `vstack` |
| `header` | none | as `div` |
| `footer` | none | as `div` |
| `nav` | none | as `div` |
| `main` | none | as `div` |
| `p` | none | `text` |
| `span` | none | `text` |
| `label` | `for` | `text`; around a checkbox, or pointed at one by `for`, its words are the checkbox's `label` |
| `h1` | none | bold `text`, 28 px |
| `h2` | none | bold `text`, 22 px |
| `h3` | none | bold `text`, 18 px |
| `button` | `onclick` | `button`; `call:<onclick>`, else `call:<id>` when it has an `id`, else no action |
| `a` | `href` | `button` with style `link`; `href="#screen"` is `goto:screen`, and no other `href` is accepted |
| `img` | `src`, `width`, `height`, `alt` | `image` |
| `input` | `type`, `name`, `placeholder` | `type="text"` (the default) is a `textInput`, `type="checkbox"` a `checkbox`; `name` is its `bind` and must be a state name |
| `canvas` | `width`, `height` | `fill`, the area an app paints itself; `width` and `height` (px) are its `minWidth` and `minHeight`; no content |
| `i` | `data-icon` | `icon`; `data-icon` is an `IconKind` name (an unknown name is a problem), `font-size` its `iconSize` and `color` its `color`, declared or inherited; no content |
| `pre` | `data-markdown` | `markdown`, and only as `<pre data-markdown>`; its text is the source as written (no whitespace collapse, one leading newline dropped) |

## Global attributes

Any element takes these, in addition to `id`, `class` and `style`.

| Attribute | Becomes |
|---|---|
| `data-action` | `action`: `goto:<screen>`, `set:<name>=<value>`, `toggle:<name>` or `call:<name>`, checked as the loader checks them (`set:target` and `toggle:target` are problems). On a `button` it wins over the `onclick` and `id` calls |
| `data-double-action` | `doubleAction`, the same forms |
| `data-when` | `when`: `<name>=<value>`; `target` takes only `compact` or `regular` |
| `data-selected-when` | `selectedWhen`, the same form |
| `title` | `tooltip` (over an `img`'s `alt`) |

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
| `display` | `block`, `flex` (flex only on a container) |
| `flex-direction` | `row` (default), `column`; needs `display:flex` |
| `gap` | a length; needs `display:flex` |
| `flex-grow` | a number of zero or more, in a flex parent; the child's width (row) or height (column) becomes `star:<n>` |
| `justify-content` | `start`, `flex-start`, `center`, `end`, `flex-end`, `space-between`; needs `display:flex` |
| `align-items` | `start`, `flex-start`, `center`, `end`, `flex-end`; needs `display:flex` |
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

## Selectors

Type, class and id selectors, compounds of them (`button.tool`), the descendant (space) and child (`>`) combinators,
comma lists, and `:hover` on the last compound. Specificity and source order decide as in CSS; the `style` attribute wins;
the inherited properties above pass from parent to child. The universal and attribute selectors, sibling combinators,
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
- a property per bound name (`bool` for a checkbox, `string` for a text input) and a `<Name>Changed` event.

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
| `DIRHTML003` | A name is bound as both a checkbox and a text input. |
| `DIRHTML004` | A file name, `Namespace` or `ClassName` metadata, or an id is no C# identifier once turned into a member name. |
| `DIRHTML005` | Two HTML files would generate one type (the same namespace and class name). Files of one name in different folders do not clash when `Namespace` or `ClassName` metadata gives them different types. |

## Where it differs from a browser

- A container is a `vstack`: block flow stacks its children and each is as wide as its content, not as the page.
- A flex row (`hstack`) centres its children across the row, so `align-items` omitted is `center`; a browser's default is `stretch`.
- `flex-grow` on a child sets its size along the axis, as the prototype format's star sizes do; `justify-content` has no
  effect where a child grows, as in CSS.
- A button, link or input is the themed control and draws its own text: its colour, size and weight are not set by CSS.
- There is no margin, float, position, other percentage or `em`: spacing is `gap` and `padding`.
- An empty `div` is a spacer (or a box with a background): it takes no space of its own unless it has a `width`, `height` or `flex-grow`.
- `width:100%` or `height:100%` is `star`, so it fills what is left across the parent's axis; along a flex parent's main axis a browser would overflow, so the translator asks for `flex-grow` instead.
