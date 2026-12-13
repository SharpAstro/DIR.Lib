# SharpAstro.DIR.Testing

Source-scanning guards for the test suites of apps built on [SharpAstro.DIR](https://www.nuget.org/packages/SharpAstro.DIR).
They read source text only and have no dependencies (no test framework, no DIR), so any test project can take them.

```bash
dotnet add package SharpAstro.DIR.Testing
```

## HandMadeTextButtonScan

A text button in a DIR layout is `Builder.Button`. One made by hand, a `Builder.Text` leaf made clickable with a
`HitResult.ButtonHit`, has its own height, font and padding, so it never matches the buttons beside it. The scan
finds them: give it your UI projects and the sites you allow, and fail the test on anything else.

```csharp
using DIR.Lib.Testing;

var files = HandMadeTextButtonScan.SourceFiles(sourceRoot, ["MyApp.Ui"]);
var counts = HandMadeTextButtonScan.CountSites(files);
var allowed = new Dictionary<string, int>();          // "File.cs|\"action\"" -> how many such sites are allowed
var unlisted = HandMadeTextButtonScan.Unlisted(counts, allowed);
Assert.Empty(unlisted);                               // each entry names the file, the action and the count
```

`FindHandMadeTextButtons(source)` scans one source string, which is how a test plants an example. The scan follows a
fluent chain back to its root, into local helpers and through locals; `SourceFiles` throws when a project folder is
missing, so a renamed project cannot make the guard pass by reading nothing.

Up to 11.140 this package was `DIR.Lib.Testing`, now deprecated in favour of this id; the assembly and the
`DIR.Lib.Testing` namespace kept their names. More in the [DIR.Lib repository](https://github.com/SharpAstro/DIR.Lib).
