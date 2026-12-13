# SharpAstro.DIR.Shaping

OpenType text shaping for DIR's renderers: an `ITextShaper` backed by
[SharpAstro.Fonts.Shaping](https://www.nuget.org/packages/SharpAstro.Fonts.Shaping), so `DrawText` and `MeasureText`
get ligatures, kerning, mark positioning, Arabic joining and right-to-left text through the Unicode bidi algorithm.
It is pure managed code with no native library, and optional: DIR itself draws text without shaping.

```bash
dotnet add package SharpAstro.DIR.Shaping
```

## Usage

Assign it to any DIR renderer, such as the software `RgbaImageRenderer`, the Vulkan renderer of
[SharpAstro.SdlVulkan](https://www.nuget.org/packages/SharpAstro.SdlVulkan) or the WebGL one of
[SharpAstro.WebGl](https://www.nuget.org/packages/SharpAstro.WebGl):

```csharp
using DIR.Lib;
using DIR.Lib.Shaping;

var renderer = new RgbaImageRenderer(640, 120);
renderer.TextShaper = ShapingTextShaper.Instance;   // every DrawText and MeasureText is shaped from now on
```

`ShapingTextShaper.Instance` resolves each line's base direction from its first strong character; construct one with
`ShapingTextShaper.ParagraphDirection.LeftToRight` or `RightToLeft` for a UI whose direction is known. The instance
is thread safe and can be shared by every renderer. A font the engine cannot read (a Type 1 font, say) falls back
to unshaped text, so text still draws.

Up to 11.140 this package was `DIR.Lib.Shaping`, now deprecated in favour of this id; the assembly and the
`DIR.Lib.Shaping` namespace kept their names. More in the [DIR.Lib repository](https://github.com/SharpAstro/DIR.Lib).
