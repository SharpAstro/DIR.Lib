using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using DIR.Lib;
using SharpAstro.Fonts.Tables.Cmap;
using Shouldly;
using Xunit;

namespace DIR.Lib.Tests;

/// <summary>
/// <see cref="SdfFontAtlas.HasGlyph"/>: whether a glyph's picture is in the atlas, asked without making it. A host that
/// spreads new glyphs over frames needs that, and on a synchronous atlas <see cref="SdfFontAtlas.GetGlyph"/> makes the
/// picture even with <c>rasterizeOnMiss</c> false (SharpAstro/DIR.Lib#462).
/// </summary>
public sealed class SdfFontAtlasHasGlyphTests : IDisposable
{
    private static readonly string FontPath = Path.Combine("Fonts", "DejaVuSans.ttf");
    private const string Type1Font = "mem:hasglyph-type1";

    private readonly ManagedFontRasterizer _rasterizer = new();
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "sdfg-has-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        _rasterizer.Dispose();
        try { Directory.Delete(_dir, recursive: true); }
        catch (IOException) { /* best-effort temp cleanup */ }
    }

    private SdfFontAtlas CreateAtlas(int pageDim = 256, int maxPages = SdfFontAtlas.MaxPages,
        SdfGlyphDiskCache? diskCache = null)
        => Started(new SdfFontAtlas(_rasterizer, maxTextureDimension: 8192, framesInFlight: 2, initialPageDim: pageDim,
            diskCache: diskCache, synchronousRasterize: true, maxPages: maxPages, refuseWhenSaturated: true));

    private SdfFontAtlas CreateAtlas(ByHand background)
        => Started(new SdfFontAtlas(_rasterizer, maxTextureDimension: 8192, framesInFlight: 2, initialPageDim: 256)
        {
            GlyphScheduler = background,
        });

    private static SdfFontAtlas Started(SdfFontAtlas atlas)
    {
        Frame(atlas);
        atlas.IsDirty.ShouldBeFalse();
        return atlas;
    }

    /// <summary>One frame of a host: the drain, then the backend's upload of what is new.</summary>
    private static void Frame(SdfFontAtlas atlas)
    {
        atlas.BeginFrame();
        var any = false;
        for (var page = 0; page < atlas.PageCount; page++)
        {
            if (!atlas.TryGetDirtyRegion(page, out _)) continue;
            atlas.MarkPageFlushed(page);
            any = true;
        }
        atlas.CompleteFlush(any);
    }

    /// <summary>Tasks wait here until the test runs them, on its own thread and in the order they came.</summary>
    private sealed class ByHand : TaskScheduler
    {
        private readonly Queue<Task> _waiting = new();

        public int Waiting => _waiting.Count;

        public void RunNext() => TryExecuteTask(_waiting.Dequeue()).ShouldBeTrue();

        protected override void QueueTask(Task task) => _waiting.Enqueue(task);
        protected override bool TryExecuteTaskInline(Task task, bool taskWasPreviouslyQueued) => false;
        protected override IEnumerable<Task> GetScheduledTasks() => _waiting;
    }

    private uint GidOf(char c) =>
        _rasterizer.ResolveGlyphIdentity(FontPath, new Rune(c), charCode: -1, GlyphMapHint.Auto).Gid;

    [Fact]
    public void AskingMakesNothingAndTheGlyphIsThereOnceADrawHasMadeIt()
    {
        using var atlas = CreateAtlas();
        var gid = GidOf('A');

        for (var time = 0; time < 2; time++)
        {
            atlas.HasGlyph(FontPath, new Rune('A')).ShouldBeFalse();
            atlas.HasGlyphByGid(FontPath, gid).ShouldBeFalse();
            atlas.IsDirty.ShouldBeFalse();
            Frame(atlas);
        }
        atlas.Footprint.Glyphs.ShouldBe(0);

        atlas.GetGlyph(FontPath, SdfFontAtlas.SdfRasterSize, new Rune('A'));

        atlas.HasGlyph(FontPath, new Rune('A')).ShouldBeTrue();
        atlas.HasGlyphByGid(FontPath, gid).ShouldBeTrue();
        atlas.HasGlyph(FontPath, new Rune('B')).ShouldBeFalse();
    }

    [Fact]
    public void ASpaceIsThereOnceItIsRecorded()
    {
        using var atlas = CreateAtlas();
        atlas.HasGlyph(FontPath, new Rune(' ')).ShouldBeFalse();

        atlas.GetGlyph(FontPath, SdfFontAtlas.SdfRasterSize, new Rune(' ')).Width.ShouldBe(0);

        atlas.HasGlyph(FontPath, new Rune(' ')).ShouldBeTrue();
        atlas.HasGlyphByGid(FontPath, GidOf(' ')).ShouldBeTrue();
    }

    /// <summary>A made-up picture of 2x2, which no font would give, so a glyph of that size came from the file.</summary>
    private static MtsdfGlyphBitmap MadeUp() =>
        new(new byte[2 * 2 * 4], 2, 2, BearingX: 1, BearingY: -3, AdvanceX: 7.5f, Spread: SdfFontAtlas.SdfSpread);

    private SdfGlyphDiskCache OpenCache(bool readOnly)
    {
        var cache = new SdfGlyphDiskCache(_dir, SdfFontAtlas.SdfRasterSize, SdfFontAtlas.SdfSpread, readOnly: readOnly);
        cache.RegisterMemoryFont(Type1Font, [1, 2, 3, 4]); // only hashed, never parsed
        return cache;
    }

    [Theory]
    [InlineData("rune")]
    [InlineData("gid")]
    [InlineData("name")]
    public void AGlyphFromTheDiskCacheIsThereAfterOneFrame(string by)
    {
        var gid = GidOf('A');
        using (var writer = OpenCache(readOnly: false))
        {
            var bitmap = MadeUp();
            writer.AppendGlyph(FontPath, gid, name: null, in bitmap);
            writer.AppendGlyph(Type1Font, gid: 0, name: "fi", in bitmap);
        }
        using var cache = OpenCache(readOnly: true);
        using var atlas = CreateAtlas(diskCache: cache);

        bool Has() => by switch
        {
            "rune" => atlas.HasGlyph(FontPath, new Rune('A')),
            "gid" => atlas.HasGlyphByGid(FontPath, gid),
            _ => atlas.HasGlyphByGid(Type1Font, 0, "fi"),
        };

        Has().ShouldBeFalse("the question started the read, and no frame has inserted it yet");
        Frame(atlas);
        Has().ShouldBeTrue();
        if (by == "name") atlas.HasGlyphByGid(Type1Font, 0).ShouldBeFalse("the same id without the name");

        var there = by == "name"
            ? atlas.GetGlyphByGid(Type1Font, 0, "fi")
            : atlas.GetGlyphByGid(FontPath, gid);
        (there.Width, there.Height).ShouldBe((2, 2));
    }

    [Fact]
    public void AQueuedGlyphIsNotThereUntilAFrameHasInsertedIt()
    {
        var background = new ByHand();
        using var atlas = CreateAtlas(background);

        atlas.HasGlyph(FontPath, new Rune('A')).ShouldBeFalse();
        atlas.HasGlyphByGid(FontPath, GidOf('A')).ShouldBeFalse();
        background.Waiting.ShouldBe(0, "asking queues nothing");
        atlas.IsDirty.ShouldBeFalse();

        atlas.GetGlyph(FontPath, SdfFontAtlas.SdfRasterSize, new Rune('A'), rasterizeOnMiss: false);
        atlas.HasGlyph(FontPath, new Rune('A')).ShouldBeFalse();
        background.RunNext();
        atlas.HasGlyph(FontPath, new Rune('A')).ShouldBeFalse("made, but not inserted yet");
        Frame(atlas);

        atlas.HasGlyph(FontPath, new Rune('A')).ShouldBeTrue();
    }

    [Fact]
    public void ARefusedGlyphIsNotThere()
    {
        using var atlas = CreateAtlas(pageDim: 64, maxPages: 1);
        var refused = Enumerable.Range('A', 26).Select(c => new Rune(c)).First(r =>
        {
            atlas.GetGlyph(FontPath, SdfFontAtlas.SdfRasterSize, r);
            return atlas.GetGlyph(FontPath, SdfFontAtlas.SdfRasterSize, r, rasterizeOnMiss: false).IsRefused;
        });
        Frame(atlas);

        atlas.HasGlyph(FontPath, refused).ShouldBeFalse();
        atlas.HasGlyph(FontPath, new Rune('A')).ShouldBeTrue("the first one found room");
    }

    [Fact]
    public void AskingDoesNotKeepAPageFromBeingRecycled()
    {
        using var atlas = Started(new SdfFontAtlas(_rasterizer, maxTextureDimension: 8192, framesInFlight: 2,
            initialPageDim: 64, synchronousRasterize: true));

        // Fill to the page cap, noting the page of each glyph.
        var gidToPage = new Dictionary<uint, int>();
        uint gid = 4;
        for (; gid < 400 && atlas.PageCount < SdfFontAtlas.MaxPages; gid++)
        {
            var glyph = atlas.GetGlyphByGid(FontPath, gid);
            if (glyph.Width == 0) continue;
            atlas.DecodePage(in glyph, out var page, out _, out _);
            gidToPage[gid] = page;
        }
        atlas.PageCount.ShouldBe(SdfFontAtlas.MaxPages);
        var onPage0 = gidToPage.First(kv => kv.Value == 0).Key;

        // Every other page is drawn from in each frame. The glyph on page 0 is only asked about.
        for (var i = 0; i < 4; i++)
        {
            atlas.BeginFrame();
            atlas.HasGlyphByGid(FontPath, onPage0).ShouldBeTrue();
            foreach (var (drawn, page) in gidToPage)
                if (page != 0)
                    atlas.GetGlyphByGid(FontPath, drawn);
        }
        for (; gid < 800; gid++)
            if (atlas.GetGlyphByGid(FontPath, gid).Width > 0)
                break;

        atlas.HasGlyphByGid(FontPath, onPage0).ShouldBeFalse();
    }
}
