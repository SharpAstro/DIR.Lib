# SharpAstro.DIR.Html

Turns a UI design written in HTML and CSS into DIR's prototype format: a well-formed subset of HTML (screens,
layout boxes, labels, inputs, selects, switches, radio groups, progress bars and more) with the CSS cascade over it.
Every element, attribute or value outside the subset is reported as a problem at its line and column, so nothing is
dropped silently. The reader is hand-written, AOT safe and has no dependencies.

```bash
dotnet add package SharpAstro.DIR.Html
```

[SharpAstro.DIR](https://www.nuget.org/packages/SharpAstro.DIR) depends on it, so an app on DIR already has it:
`Prototype.LoadHtml(html)` translates and loads a design in one call. Take this package alone to translate or
check designs without the rest of DIR.

## Usage

```csharp
using DIR.Lib.Html;

var html = """
    <!DOCTYPE html>
    <html>
    <head><title>Hello</title></head>
    <body style="width:320px;height:200px">
      <section data-screen="Hello" id="main">
        <label for="name">Name</label>
        <input type="text" id="name" name="name">
      </section>
    </body>
    </html>
    """;

var translation = HtmlPrototype.Translate(html);
foreach (var problem in translation.Problems)
{
    Console.WriteLine(problem);                   // file:line:column: message
}
string? json = translation.Json;                  // the prototype JSON, null when it could not be translated
```

`Translate` takes an optional function that returns a linked stylesheet's text by its href. `TranslateScreen`
translates one screen per file. `translation.TryGetSource(jsonPath, out var position)` maps a place in the JSON back
to the HTML, and `Screens`, `Calls` and `Binds` list what the design names. `HtmlGuide.Text` is the guide to the
subset, as it shipped in this version.

Up to 11.140 this package was `DIR.Lib.Html`, now deprecated in favour of this id; the assembly and the
`DIR.Lib.Html` namespace kept their names. More in the [DIR.Lib repository](https://github.com/SharpAstro/DIR.Lib).
