using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SharpAstro.Png;
using SharpAstro.Svg;

namespace DIR.Lib.Prototyping;

/// <summary>
/// The folder a prototype's <c>image</c> sources are read from, and the pictures read from it, kept by full path so
/// a picture is decoded once per player or check. The host gives the folder (the design's <c>draft/</c> or
/// <c>versions/vN/</c>): a document alone names only relative paths, never where they are.
/// </summary>
/// <remarks>
/// <para>Two halves. <see cref="SourceProblem"/> judges the string alone and is what <see cref="Prototype.Load"/> runs,
/// so it needs no disk. <see cref="Get"/> resolves the string against <see cref="Folder"/> with
/// <see cref="Path.GetFullPath(string)"/> and a starts-with check (a path that still leaves the folder is refused),
/// then reads, limits and decodes the file. It never throws: a picture that could not be had is a
/// <see cref="PrototypePicture"/> with an <see cref="PrototypePicture.Error"/> saying which, and the player draws a
/// neutral placeholder for it.</para>
/// <para>An animated PNG is kept as an <see cref="AnimatedPicture"/> (every frame, its delays, the loop count). The
/// player picks the frame from the host's motion clock; <c>Render</c> and <c>Check</c> run at clock 0, so they draw
/// frame 0 and stay deterministic.</para>
/// </remarks>
public sealed class PrototypeAssets
{
    /// <summary>The most bytes an image file may hold: 2 MB.</summary>
    public const int MaxBytes = 2 * 1024 * 1024;

    /// <summary>The most pixels (or drawing units, for an SVG) on a side of a picture.</summary>
    public const int MaxSide = 2048;

    /// <summary>The most pixels all the frames of an animated PNG may hold together (16 million, 64 MB decoded).</summary>
    public const long MaxAnimationPixels = 16_000_000;

    private readonly Dictionary<string, PrototypePicture> _cache = new(StringComparer.Ordinal);

    /// <summary>Creates the assets of a document held in <paramref name="folder"/>.</summary>
    public PrototypeAssets(string folder)
    {
        ArgumentException.ThrowIfNullOrEmpty(folder);
        Folder = Path.GetFullPath(folder);
    }

    /// <summary>The folder every source is relative to, as a full path.</summary>
    public string Folder { get; }

    /// <summary>
    /// Why <paramref name="source"/>, as a string, cannot name an image of a prototype; null when it can. A source is
    /// relative to the document's folder: no rooted path, no drive, no scheme or URL, no <c>..</c> segment that leaves the
    /// folder, and the extension is <c>.svg</c> or <c>.png</c> (either case).
    /// </summary>
    public static string? SourceProblem(string source)
    {
        if (string.IsNullOrWhiteSpace(source)) return "expected a path relative to the document's folder, such as art/cat.svg";
        if (source.Contains("://", StringComparison.Ordinal) || source.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            return "a URL is not a source: an image is a file in the document's folder";
        if (source.Length >= 2 && char.IsAsciiLetter(source[0]) && source[1] == ':')
            return "a path with a drive is not a source: use a path relative to the document's folder";
        if (source.Contains(':'))
            return "a source has no ':' (no scheme, no drive): use a path relative to the document's folder";
        if (source[0] is '/' or '\\')
            return "an absolute path is not a source: use a path relative to the document's folder";
        var depth = 0;
        foreach (var segment in source.Split('/', '\\'))
        {
            if (segment == "..")
            {
                if (--depth < 0) return "'..' leaves the document's folder; an image must lie inside it";
            }
            else if (segment is not ("" or ".")) depth++;
        }
        var ext = Path.GetExtension(source);
        if (!ext.Equals(".svg", StringComparison.OrdinalIgnoreCase) && !ext.Equals(".png", StringComparison.OrdinalIgnoreCase))
            return $"only .svg and .png images are read, not '{(ext.Length == 0 ? "no extension" : ext)}'";
        return null;
    }

    /// <summary>The picture <paramref name="source"/> names, read and decoded the first time and kept by its full path.</summary>
    public PrototypePicture Get(string source)
    {
        if (SourceProblem(source) is { } bad) return new PrototypePicture { Error = bad };
        string full;
        try
        {
            full = Path.GetFullPath(Path.Combine(Folder, source.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar)));
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return new PrototypePicture { Error = $"'{source}' is not a usable path: {e.Message}" };
        }
        var root = Folder.EndsWith(Path.DirectorySeparatorChar) ? Folder : Folder + Path.DirectorySeparatorChar;
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (!full.StartsWith(root, comparison))
            return new PrototypePicture { Error = $"'{source}' leaves the document's folder; an image must lie inside it" };
        if (_cache.TryGetValue(full, out var kept)) return kept;
        return _cache[full] = Read(source, full);
    }

    private static PrototypePicture Read(string source, string full)
    {
        try
        {
            if (Directory.Exists(full)) return new PrototypePicture { Error = $"'{source}' is a folder, not an image file" };
            var info = new FileInfo(full);
            if (!info.Exists) return new PrototypePicture { Error = $"'{source}' does not exist in the document's folder" };
            if (info.Length > MaxBytes)
                return new PrototypePicture { Error = $"'{source}' is {info.Length / 1024} KB, over the 2 MB limit for an image" };
            var bytes = File.ReadAllBytes(full);
            return Path.GetExtension(full).Equals(".svg", StringComparison.OrdinalIgnoreCase) ? ReadSvg(source, bytes) : ReadPng(source, bytes);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return new PrototypePicture { Error = $"'{source}' could not be read: {e.Message}" };
        }
    }

    private static PrototypePicture ReadSvg(string source, byte[] bytes)
    {
        VectorIcon icon;
        try
        {
            icon = VectorIcon.FromSvg(bytes);
        }
        catch (Exception e) when (e is InvalidDataException or ArgumentException or NotSupportedException or System.Xml.XmlException)
        {
            return new PrototypePicture { Error = $"'{source}' is not an SVG this reader accepts: {e.Message}" };
        }
        return Sized(source, icon.Width, icon.Height) ?? new PrototypePicture { Picture = new VectorPicture(icon) };
    }

    private static PrototypePicture ReadPng(string source, byte[] bytes)
    {
        // The header is read first, so a small file that claims a huge canvas is refused before anything is inflated.
        if (!PngImageDecoder.TryReadInfo(bytes, out var header))
            return new PrototypePicture { Error = $"'{source}' is not a PNG this reader accepts (bad signature or header)" };
        if (Sized(source, header.Width, header.Height) is { } tooBig) return tooBig;
        try
        {
            // A still image is its pixels; an animated one keeps every frame composited on the canvas, with its delays
            // and loop count, so the player can pick a frame from the host's clock. Render and Check draw frame 0.
            var frames = new List<RgbaImage>();
            var delays = new List<int>();
            foreach (var frame in PngReader.EnumerateFrames(bytes))
            {
                if ((frames.Count + 1L) * header.Width * header.Height > MaxAnimationPixels)
                    return new PrototypePicture { Error = $"'{source}' holds more than {MaxAnimationPixels / 1_000_000} million pixels over its frames" };
                frames.Add(new RgbaImage(header.Width, header.Height, (byte[])frame.Rgba.Clone()));
                delays.Add((int)Math.Min(int.MaxValue / 2, Math.Round(frame.DelaySeconds * 1000.0)));
            }
            if (frames.Count == 0) return new PrototypePicture { Error = $"'{source}' holds no frame" };
            if (frames.Count == 1) return new PrototypePicture { Picture = new BitmapPicture(frames[0]) };
            return new PrototypePicture { Picture = new AnimatedPicture(frames, delays, PlayCount(bytes)) };
        }
        catch (Exception e) when (e is InvalidDataException or ArgumentException or NotSupportedException or InvalidOperationException)
        {
            return new PrototypePicture { Error = $"'{source}' could not be decoded as a PNG: {e.Message}" };
        }
    }

    /// <summary>
    /// The loop count an animated PNG's <c>acTL</c> chunk states (0 for ever), read by walking the chunk headers up to
    /// the first <c>IDAT</c>, where the specification puts <c>acTL</c>. The frames are already decoded by then, so the
    /// file is inflated once; a file with no readable <c>acTL</c> plays for ever, as a decoder that ignored it would.
    /// </summary>
    internal static uint PlayCount(ReadOnlySpan<byte> png)
    {
        var at = 8; // past the signature
        while (at + 8 <= png.Length)
        {
            var length = System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(png[at..]);
            var type = png.Slice(at + 4, 4);
            if (type.SequenceEqual("IDAT"u8)) return 0u;
            if (type.SequenceEqual("acTL"u8))
                return length >= 8 && at + 16 <= png.Length
                    ? System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(png[(at + 12)..])
                    : 0u;
            var next = at + 12L + length; // length, type, data, CRC
            if (next > png.Length) return 0u;
            at = (int)next;
        }
        return 0u;
    }

    private static PrototypePicture? Sized(string source, float width, float height)
    {
        if (!(width > 0f) || !(height > 0f))
            return new PrototypePicture { Error = $"'{source}' has no size to draw" };
        if (width > MaxSide || height > MaxSide)
            return new PrototypePicture { Error = $"'{source}' is {width:0.#} x {height:0.#}, over {MaxSide} px on a side" };
        return null;
    }
}

/// <summary>What <see cref="PrototypeAssets.Get"/> found: the picture, or why there is none.</summary>
public sealed record PrototypePicture
{
    /// <summary>The picture; null when <see cref="Error"/> is set.</summary>
    public PictureSource? Picture { get; init; }

    /// <summary>Why the source gave no picture; null when it did.</summary>
    public string? Error { get; init; }
}
