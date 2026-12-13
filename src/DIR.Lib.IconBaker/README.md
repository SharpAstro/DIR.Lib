# SharpAstro.DIR.IconBaker

A .NET tool, `bake-icons`, that bakes icons into generated C# at build time, so an app draws them as tintable
coverage runs with no font installed and nothing parsed at run time. An icon comes from a font glyph or an SVG file,
baked at a ladder of pixel sizes; the output is data typed as DIR's `IconBaker.CoverageMask`, drawn with
`PixelWidgetBase.DrawCoverageMask`.

```bash
dotnet tool install -g SharpAstro.DIR.IconBaker
```

## Usage

```bash
bake-icons --out Icons.g.cs --namespace MyApp \
  --font DejaVuSans.ttf --glyph Star=U+2605 --glyph Check=U+2713
```

That writes `MyApp.BakedIcons` with one `ImmutableArray<IconBaker.CoverageMask>` per icon, one mask per size. Commit
the file; re-run the tool when the icons change. Without installing, `dnx SharpAstro.DIR.IconBaker` runs it.

| Option | What it does |
| --- | --- |
| `--out`, `--namespace` | The file to write and its namespace (both required). |
| `--font`, `--glyph Name=U+XXXX` | A font and the glyphs to take from it. |
| `--svg Name=path.svg` | An icon from an SVG file, rasterised here so the app reads no SVG. |
| `--scenes <dir>` | Also write each SVG as a scene file, for an icon an app draws in colour or at any size. |
| `--class`, `--access` | The generated class's name (default `BakedIcons`) and access. |
| `--sizes`, `--levels` | The pixel sizes to bake (default 13, 16, 20, 23, 26, 33 and 39) and the coverage levels. |

Up to 11.140 this tool was `DIR.Lib.IconBaker`, now deprecated in favour of this id. More in the
[DIR.Lib repository](https://github.com/SharpAstro/DIR.Lib).
