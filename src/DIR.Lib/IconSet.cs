using System;
using System.Collections.Concurrent;
using System.IO;
using System.Reflection;

namespace DIR.Lib;

/// <summary>
/// The SVG-backed <see cref="Layout.IconKind"/> members: one outline each, embedded in this assembly, read once
/// and kept as a <see cref="VectorIcon"/>.
/// </summary>
/// <remarks>
/// All twenty-nine (the twelve of the first set, the seven frame and toolbar marks, the eight row-action marks and the two filter marks) are drawn on one 16-unit grid with one stroke weight (1.5) and round caps, in black; the colour a
/// person sees is the ink the caller gives, applied to the coverage mask, never the outline's own.
/// </remarks>
public static class IconSet
{
    private static readonly ConcurrentDictionary<Layout.IconKind, VectorIcon> Loaded = new();

    /// <summary>Whether <paramref name="kind"/> is drawn from an embedded SVG rather than from rectangles.</summary>
    public static bool IsVectorBacked(Layout.IconKind kind) => ResourceName(kind) is not null;

    /// <summary>
    /// The drawing of an SVG-backed kind, read on first use and kept (thread-safe); null for a kind drawn from
    /// rectangles. Its <see cref="VectorIcon.Issues"/> is empty for every shipped outline.
    /// </summary>
    public static VectorIcon? Get(Layout.IconKind kind)
    {
        if (Loaded.TryGetValue(kind, out var kept))
        {
            return kept;
        }

        var name = ResourceName(kind);
        if (name is null)
        {
            return null;
        }

        using var stream = typeof(IconSet).Assembly.GetManifestResourceStream("DIR.Lib.Icons." + name + ".svg")
            ?? throw new InvalidOperationException("Embedded icon '" + name + "' is missing from DIR.Lib.");
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return Loaded.GetOrAdd(kind, VectorIcon.FromSvg(buffer.ToArray()));
    }

    /// <summary>
    /// The filled form a toggle shows when pressed: Pin becomes PinFilled. A kind with no filled drawing keeps its
    /// outline (and a filled kind maps to itself), so the one mapping serves every toggle.
    /// </summary>
    public static Layout.IconKind FilledForm(Layout.IconKind kind) => kind switch
    {
        Layout.IconKind.Pin => Layout.IconKind.PinFilled,
        _ => kind,
    };

    private static string? ResourceName(Layout.IconKind kind) => kind switch
    {
        Layout.IconKind.Info => "info",
        Layout.IconKind.Warning => "warning",
        Layout.IconKind.Error => "error",
        Layout.IconKind.Success => "success",
        Layout.IconKind.Close => "close",
        Layout.IconKind.Pin => "pin",
        Layout.IconKind.PinFilled => "pin-filled",
        Layout.IconKind.OpenInPage => "open-in-page",
        Layout.IconKind.CompareSideBySide => "compare-side-by-side",
        Layout.IconKind.CompareOverlay => "compare-overlay",
        Layout.IconKind.CompareSlider => "compare-slider",
        Layout.IconKind.CompareChanges => "compare-changes",
        Layout.IconKind.Desktop => "desktop",
        Layout.IconKind.Laptop => "laptop",
        Layout.IconKind.Tablet => "tablet",
        Layout.IconKind.Phone => "phone",
        Layout.IconKind.Terminal => "terminal",
        Layout.IconKind.Rotate => "rotate",
        Layout.IconKind.Pointer => "pointer",
        Layout.IconKind.Copy => "copy",
        Layout.IconKind.Help => "help",
        Layout.IconKind.Refresh => "refresh",
        Layout.IconKind.Link => "link",
        Layout.IconKind.OpenInWindow => "open-in-window",
        Layout.IconKind.Log => "log",
        Layout.IconKind.Canvas => "canvas",
        Layout.IconKind.Night => "night",
        Layout.IconKind.InPlay => "in-play",
        Layout.IconKind.Everything => "everything",
        _ => null,
    };
}

/// <summary>
/// The one-character cell glyph of the icon kinds added with the SVG icon set (Info, Warning, Error, Success, Close,
/// Pin, PinFilled, OpenInPage, the Compare kinds and the Desktop, Laptop, Tablet, Phone, Terminal, Rotate and Pointer marks and the Copy, Help, Refresh, Link, OpenInWindow, Log, Canvas and Night marks): what a cell host, such as Console.Lib's <c>CellLayout.IconGlyph</c>,
/// should draw for them. The older kinds are listed too, but Console.Lib's own mapping for those (Grid, Minus,
/// ThemeLight, ThemeDark) differs and stays authoritative.
/// </summary>
public static class IconGlyphs
{
    /// <summary>The single character standing for <paramref name="kind"/> on a cell surface.</summary>
    public static char For(Layout.IconKind kind) => kind switch
    {
        Layout.IconKind.Grid => '#',
        Layout.IconKind.CaretUp => '▲',
        Layout.IconKind.CaretDown => '▼',
        Layout.IconKind.CaretLeft => '◀',
        Layout.IconKind.CaretRight => '▶',
        Layout.IconKind.Plus => '+',
        Layout.IconKind.Minus => '-',
        Layout.IconKind.List => '≡',
        Layout.IconKind.Auto => 'A',
        Layout.IconKind.ThemeSystem => '◐',
        Layout.IconKind.ThemeLight => '☼',
        Layout.IconKind.ThemeDark => '☾',
        Layout.IconKind.Search => '?',
        Layout.IconKind.Pan => '✥',
        Layout.IconKind.IBeam => 'I',
        Layout.IconKind.Check => '✓',
        Layout.IconKind.Bell => '␇',
        Layout.IconKind.Info => 'i',
        Layout.IconKind.Warning => '!',
        Layout.IconKind.Error => '✗',
        Layout.IconKind.Success => '✓',
        Layout.IconKind.Close => '×',
        Layout.IconKind.Pin => '↑',
        Layout.IconKind.PinFilled => '⬆',
        Layout.IconKind.OpenInPage => '↗',
        Layout.IconKind.CompareSideBySide => '‖',
        Layout.IconKind.CompareOverlay => '❐',
        Layout.IconKind.CompareSlider => '↔',
        Layout.IconKind.CompareChanges => '⇄',
        Layout.IconKind.Spinner => '◌',
        Layout.IconKind.Desktop => '▭',
        Layout.IconKind.Laptop => '▬',
        Layout.IconKind.Tablet => '▯',
        Layout.IconKind.Phone => '▮',
        Layout.IconKind.Terminal => '»',
        Layout.IconKind.Rotate => '↻',
        Layout.IconKind.Pointer => '⌖',
        Layout.IconKind.Copy => '⎘',
        Layout.IconKind.Help => '⍰',
        Layout.IconKind.Refresh => '⟳',
        Layout.IconKind.Link => '⚭',
        Layout.IconKind.OpenInWindow => '⧉',
        Layout.IconKind.Log => '☰',
        Layout.IconKind.Canvas => '▦',
        Layout.IconKind.Night => '★',
        Layout.IconKind.InPlay => '▷',
        Layout.IconKind.Everything => '✱',
        _ => '?',
    };
}
