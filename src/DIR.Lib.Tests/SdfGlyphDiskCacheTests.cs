using System;
using System.Buffers.Binary;
using System.IO;
using System.Linq;
using DIR.Lib;
using Shouldly;
using Xunit;

namespace DIR.Lib.Tests;

/// <summary>
/// Round-trips the v4 (glyph-identity-keyed) <c>.sdfg</c> on-disk format through a
/// write → close → reopen → read cycle. Two entry shapes must survive intact: an OpenType
/// glyph keyed by numeric id (no name) and a Type1 glyph keyed by PostScript glyph name.
/// The format carries a variable-length name field between the fixed metadata and the pixel
/// payload, so a stride/offset bug would desync every entry after the first named one — this
/// is the only coverage of that serialization (the GPU render test uses no disk cache).
/// Also asserts the header self-heal: reopening with mismatched raster params reads nothing.
/// </summary>
public sealed class SdfGlyphDiskCacheTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "sdfg-test-" + Guid.NewGuid().ToString("N"));
    private const string FontId = "mem:diskcache-test";
    private static readonly byte[] FontBytes = { 1, 2, 3, 4, 5, 6, 7, 8 };

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best-effort temp cleanup */ }
    }

    // 2x2 RGBA, distinct per-byte so a byte-order / row-stride bug shows up as a mismatch.
    private static MtsdfGlyphBitmap MakeBitmap(byte fill)
    {
        var rgba = new byte[2 * 2 * 4];
        for (var i = 0; i < rgba.Length; i++) rgba[i] = (byte)(fill + i);
        return new MtsdfGlyphBitmap(rgba, 2, 2, BearingX: 1, BearingY: -3, AdvanceX: 7.5f, Spread: 4f);
    }

    [Fact]
    public void RoundTrips_GidKeyed_And_NameKeyed_Entries()
    {
        var ot = MakeBitmap(10);
        var t1 = MakeBitmap(100);

        using (var cache = new SdfGlyphDiskCache(_dir, rasterSize: 64f, spread: 4f))
        {
            cache.RegisterMemoryFont(FontId, FontBytes);
            cache.AppendGlyph(FontId, gid: 42, name: null, in ot);     // OpenType — keyed by gid
            cache.AppendGlyph(FontId, gid: 0, name: "fi", in t1);      // Type1 — keyed by glyph name
        } // Dispose drains the background writer + closes the file

        using var reader = new SdfGlyphDiskCache(_dir, rasterSize: 64f, spread: 4f);
        reader.RegisterMemoryFont(FontId, FontBytes);
        var entries = reader.LoadEntriesForFont(FontId);

        entries.Count.ShouldBe(2);

        var otEntry = entries.Single(e => e.Name is null);
        otEntry.Gid.ShouldBe(42u);
        otEntry.Bitmap.Width.ShouldBe(2);
        otEntry.Bitmap.Height.ShouldBe(2);
        otEntry.Bitmap.BearingX.ShouldBe(1);
        otEntry.Bitmap.BearingY.ShouldBe(-3);
        otEntry.Bitmap.AdvanceX.ShouldBe(7.5f);
        otEntry.Bitmap.Rgba.ShouldBe(ot.Rgba);

        var t1Entry = entries.Single(e => e.Name is not null);
        t1Entry.Name.ShouldBe("fi");
        t1Entry.Gid.ShouldBe(0u);
        t1Entry.Bitmap.Rgba.ShouldBe(t1.Rgba);
    }

    [Fact]
    public void AnOlderFormat_ReadsAsEmpty_AndIsWrittenAnew()
    {
        // Nothing in a file of an older format says which of its pictures are wrong, so all of them go, on the first append.
        using (var cache = new SdfGlyphDiskCache(_dir, rasterSize: 64f, spread: 4f))
        {
            cache.RegisterMemoryFont(FontId, FontBytes);
            cache.AppendGlyph(FontId, gid: 42, name: null, MakeBitmap(10));
        }
        var file = Directory.GetFiles(_dir, "*.sdfg").Single();
        var bytes = File.ReadAllBytes(file);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(4)) - 1);
        File.WriteAllBytes(file, bytes);

        using (var cache = new SdfGlyphDiskCache(_dir, rasterSize: 64f, spread: 4f))
        {
            cache.RegisterMemoryFont(FontId, FontBytes);
            cache.LoadEntriesForFont(FontId).ShouldBeEmpty();
            cache.AppendGlyph(FontId, gid: 43, name: null, MakeBitmap(50));
        }

        using var verify = new SdfGlyphDiskCache(_dir, rasterSize: 64f, spread: 4f);
        verify.RegisterMemoryFont(FontId, FontBytes);
        verify.LoadEntriesForFont(FontId).Single().Gid.ShouldBe(43u);
    }

    /// <summary>A host can run with a newer SharpAstro.Fonts than this package asks for, and its glyphs are made by that one.</summary>
    [Theory]
    [InlineData("3.7.0.0", 8u)]
    [InlineData("3.10.0.0", 8u)]
    [InlineData("3.11.0.0", 9u)]
    [InlineData("3.12.0.0", 10u)]
    [InlineData("4.0.0.0", 10u)]
    public void TheFormatGoesByTheFontLibraryThatIsThere(string fonts, uint format)
        => SdfGlyphDiskCache.FormatFor(Version.Parse(fonts)).ShouldBe(format);

    [Fact]
    public void ANewFile_CarriesTheFormatOfTheFontLibraryThatIsThere()
    {
        // Disposing drains the writer, so the header is on disk.
        using (var cache = new SdfGlyphDiskCache(_dir, rasterSize: 64f, spread: 4f))
        {
            cache.RegisterMemoryFont(FontId, FontBytes);
            cache.AppendGlyph(FontId, gid: 42, name: null, MakeBitmap(10));
        }

        var header = File.ReadAllBytes(Directory.GetFiles(_dir, "*.sdfg").Single());
        var fonts = typeof(SharpAstro.Fonts.OpenTypeFont).Assembly.GetName().Version;
        BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(4)).ShouldBe(SdfGlyphDiskCache.FormatFor(fonts));
    }

    [Fact]
    public void ReadOnlyMode_LoadsEntries_AppendsNoOp_NoWriterThread()
    {
        var ot = MakeBitmap(10);
        using (var cache = new SdfGlyphDiskCache(_dir, rasterSize: 64f, spread: 4f))
        {
            cache.RegisterMemoryFont(FontId, FontBytes);
            cache.AppendGlyph(FontId, gid: 42, name: null, in ot);
        }
        var fileLength = new FileInfo(Directory.GetFiles(_dir, "*.sdfg").Single()).Length;

        // readOnly: the pre-baked-cache mode for single-threaded hosts (browser WASM) — the
        // ctor must not Thread.Start, reads must work, appends must silently no-op.
        using (var reader = new SdfGlyphDiskCache(_dir, rasterSize: 64f, spread: 4f, readOnly: true))
        {
            reader.RegisterMemoryFont(FontId, FontBytes);
            reader.LoadEntriesForFont(FontId).Count.ShouldBe(1);
            reader.AppendGlyph(FontId, gid: 43, name: null, MakeBitmap(50));
        }

        // The append was dropped: file untouched, and a fresh reader still sees one entry.
        new FileInfo(Directory.GetFiles(_dir, "*.sdfg").Single()).Length.ShouldBe(fileLength);
        using var verify = new SdfGlyphDiskCache(_dir, rasterSize: 64f, spread: 4f);
        verify.RegisterMemoryFont(FontId, FontBytes);
        verify.LoadEntriesForFont(FontId).Count.ShouldBe(1);
    }

    [Fact]
    public void CollectionFaceId_CachesUnderItsOwnFile()
    {
        // A face inside a collection is addressed as "path#index" (FontFaceId). It must be
        // cacheable — the raw File.Exists probe used to miss the suffix, so collection faces
        // silently bypassed the disk cache — and it must NOT share a file with its container:
        // faces have independent glyph-id spaces, so a shared file would serve one face's
        // bitmaps under another face's gids.
        Directory.CreateDirectory(_dir);
        var container = Path.Combine(_dir, "fake-collection.ttc");
        File.WriteAllBytes(container, FontBytes); // content hashing never parses the font
        var face1 = container + "#1";

        var bitmap = MakeBitmap(10);
        using (var cache = new SdfGlyphDiskCache(_dir, rasterSize: 64f, spread: 4f))
        {
            cache.HasHashFor(face1).ShouldBeTrue();
            cache.AppendGlyph(face1, gid: 7, name: null, in bitmap);
        }

        using var reader = new SdfGlyphDiskCache(_dir, rasterSize: 64f, spread: 4f);
        var entries = reader.LoadEntriesForFont(face1);
        entries.Count.ShouldBe(1);
        entries[0].Gid.ShouldBe(7u);
        entries[0].Bitmap.Rgba.ShouldBe(bitmap.Rgba);

        // Neither the container itself nor a sibling face sees face 1's entry.
        reader.LoadEntriesForFont(container).ShouldBeEmpty();
        reader.LoadEntriesForFont(container + "#2").ShouldBeEmpty();
    }

    [Fact]
    public void MismatchedRasterParams_SelfHeals_ToEmpty()
    {
        var ot = MakeBitmap(10);
        using (var cache = new SdfGlyphDiskCache(_dir, rasterSize: 64f, spread: 4f))
        {
            cache.RegisterMemoryFont(FontId, FontBytes);
            cache.AppendGlyph(FontId, gid: 42, name: null, in ot);
        }

        // Different raster size → header mismatch → the stale file reads as a cold (empty) cache.
        using var reader = new SdfGlyphDiskCache(_dir, rasterSize: 32f, spread: 4f);
        reader.RegisterMemoryFont(FontId, FontBytes);
        reader.LoadEntriesForFont(FontId).ShouldBeEmpty();
    }
}
