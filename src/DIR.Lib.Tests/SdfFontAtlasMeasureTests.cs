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
/// <see cref="SdfFontAtlas.MeasureGlyph"/>: a glyph's size and advance before the atlas has it. Layout asks for every
/// glyph of a text on the render thread, and an answer that made the pixels first held a window for 8 ms for each
/// Chinese character it had not shown yet (SharpAstro/SdlVulkan.Renderer#256). So two things matter: that the answer
/// is what the atlas says later, or the text would move when its glyphs arrive, and that the pixels are left to the
/// background.
/// </summary>
public sealed class SdfFontAtlasMeasureTests : IDisposable
{
    private static readonly string FontPath = Path.Combine("Fonts", "DejaVuSans.ttf");

    private readonly ManagedFontRasterizer _rasterizer = new();

    public void Dispose() => _rasterizer.Dispose();

    /// <summary>An atlas past its first frame, in which it reports dirty for the page it started with.</summary>
    private SdfFontAtlas CreateAtlas(bool synchronous = false, int pageDim = 256, int maxPages = SdfFontAtlas.MaxPages,
        ManagedFontRasterizer? rasterizer = null)
        => Started(new SdfFontAtlas(rasterizer ?? _rasterizer, maxTextureDimension: 8192, framesInFlight: 2,
            initialPageDim: pageDim, synchronousRasterize: synchronous, maxPages: maxPages, refuseWhenSaturated: true));

    /// <summary>The same with a background that does nothing until the test says so.</summary>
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

    /// <summary>Frames until nothing is on its way. The background is a thread pool's, so its end is waited for: some
    /// milliseconds.</summary>
    private static async Task UntilClean(SdfFontAtlas atlas)
    {
        var deadline = Environment.TickCount64 + 10_000;
        while (atlas.IsDirty && Environment.TickCount64 < deadline)
        {
            await Task.Delay(5, TestContext.Current.CancellationToken);
            Frame(atlas);
        }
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

    private static MtsdfGlyphMetrics SaidBy(in SdfFontAtlas.GlyphInfo glyph) =>
        new(glyph.Width, glyph.Height, glyph.BearingX, glyph.BearingY, glyph.AdvanceX, glyph.Spread);

    /// <summary>Letters, marks, a space, and a character the face has no glyph for (it measures as nothing).</summary>
    [Theory]
    [InlineData("Agjy.,É€ ")]
    [InlineData("好")]
    public void AMeasureSaysWhatTheAtlasSaysOnceTheGlyphIsThere(string text)
    {
        using var measuring = CreateAtlas();
        using var drawing = CreateAtlas();

        foreach (var rune in text.EnumerateRunes())
        {
            var gid = _rasterizer.ResolveGlyphIdentity(FontPath, rune, charCode: -1, GlyphMapHint.Auto).Gid;
            var there = SaidBy(drawing.GetGlyph(FontPath, SdfFontAtlas.SdfRasterSize, rune));

            measuring.MeasureGlyph(FontPath, rune).ShouldBe(there, $"'{rune}', the first time");
            measuring.MeasureGlyph(FontPath, rune).ShouldBe(there, $"'{rune}', again while it is on its way");
            measuring.MeasureGlyphByGid(FontPath, gid).ShouldBe(there, $"'{rune}' by its id");
            drawing.MeasureGlyph(FontPath, rune).ShouldBe(there, $"'{rune}', once it is there");
        }
    }

    /// <summary>Such a space has no advance of its own, and the atlas lends it the one of the 'n'.</summary>
    [Fact]
    public void ASpaceTheFaceHasNoGlyphForIsAsWideAsTheAtlasMakesIt()
    {
        var space = new Rune(0x3000);
        _rasterizer.ResolveGlyphIdentity(FontPath, space, charCode: -1, GlyphMapHint.Auto).Gid
            .ShouldBe(0u, "DejaVu Sans has no ideographic space, or this shows nothing");
        using var measuring = CreateAtlas();
        using var drawing = CreateAtlas();

        var measured = measuring.MeasureGlyph(FontPath, space);

        measured.ShouldBe(SaidBy(drawing.GetGlyph(FontPath, SdfFontAtlas.SdfRasterSize, space)));
        measured.AdvanceX.ShouldBeGreaterThan(0f);
    }

    [Fact]
    public void AMeasureLeavesThePixelsToTheBackground()
    {
        using var atlas = CreateAtlas();

        atlas.MeasureGlyph(FontPath, new Rune('A')).Width.ShouldBeGreaterThan(0);

        atlas.Footprint.Glyphs.ShouldBe(0, "no glyph was made for the answer");
        atlas.IsDirty.ShouldBeTrue("but it is in line, so the host asks for the frame that shows it");
    }

    [Fact]
    public async Task AMeasuredGlyphArrivesWithoutBeingAskedForAgain()
    {
        using var atlas = CreateAtlas();
        var measured = atlas.MeasureGlyph(FontPath, new Rune('A'));

        await UntilClean(atlas);

        atlas.IsDirty.ShouldBeFalse("once it is there and uploaded, nothing is owed");
        var there = atlas.GetGlyph(FontPath, SdfFontAtlas.SdfRasterSize, new Rune('A'), skipUnflushed: true, rasterizeOnMiss: false);
        SaidBy(there).ShouldBe(measured);
    }

    /// <summary>A long text is measured whole and shown in part. The part that shows is where the reader looks, so its
    /// glyphs do not wait behind the others.</summary>
    [Fact]
    public void ADrawnGlyphGoesAheadOfThoseOnlyMeasured()
    {
        var background = new ByHand();
        using var atlas = CreateAtlas(background);
        foreach (var letter in "ABCDE") atlas.MeasureGlyph(FontPath, new Rune(letter));

        atlas.GetGlyph(FontPath, SdfFontAtlas.SdfRasterSize, new Rune('D'), rasterizeOnMiss: false).IsFinal.ShouldBeFalse();
        background.RunNext();
        Frame(atlas);

        atlas.Footprint.Glyphs.ShouldBe(1);
        atlas.GetGlyph(FontPath, SdfFontAtlas.SdfRasterSize, new Rune('D'), rasterizeOnMiss: false).Width.ShouldBeGreaterThan(0);

        while (background.Waiting > 0) background.RunNext();
        Frame(atlas);
        atlas.Footprint.Glyphs.ShouldBe(5, "the others come after it");
        atlas.IsDirty.ShouldBeFalse();
    }

    /// <summary>A prewarm makes its glyphs at once, so it does not leave one in line because a measure put it there, or a
    /// draw that missed it.</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task APrewarmTakesAGlyphOutOfTheLine(bool drawn, bool byGid)
    {
        using var atlas = CreateAtlas(new ByHand()); // makes nothing, as nobody runs it
        var gid = _rasterizer.ResolveGlyphIdentity(FontPath, new Rune('A'), charCode: -1, GlyphMapHint.Auto).Gid;
        if (drawn) atlas.GetGlyph(FontPath, SdfFontAtlas.SdfRasterSize, new Rune('A'), rasterizeOnMiss: false);
        else atlas.MeasureGlyph(FontPath, new Rune('A'));

        if (byGid) atlas.PreRasterizeBatchByGid([(FontPath, gid, null)]);
        else atlas.PreRasterizeBatch([(FontPath, new Rune('A'), -1, GlyphMapHint.Auto)]);
        await UntilClean(atlas);

        atlas.IsDirty.ShouldBeFalse();
        atlas.Footprint.Glyphs.ShouldBe(1);
    }

    [Fact]
    public void ASpaceIsThereAtOnce()
    {
        using var atlas = CreateAtlas();

        var measured = atlas.MeasureGlyph(FontPath, new Rune(' '));

        measured.AdvanceX.ShouldBeGreaterThan(0f);
        atlas.IsDirty.ShouldBeFalse("it has no pixels to wait for");
        var drawn = atlas.GetGlyph(FontPath, SdfFontAtlas.SdfRasterSize, new Rune(' '), rasterizeOnMiss: false);
        drawn.IsFinal.ShouldBeTrue("the draw finds it");
        drawn.AdvanceX.ShouldBe(measured.AdvanceX);
    }

    /// <summary>Putting a glyph in line on a host with one thread makes it there and then, so a measure would cost the
    /// 8 ms after all.</summary>
    [Fact]
    public void OnAHostWithOneThreadAMeasurePutsNothingInLine()
    {
        using var atlas = CreateAtlas(synchronous: true);

        atlas.MeasureGlyph(FontPath, new Rune('A')).Width.ShouldBeGreaterThan(0);
        atlas.IsDirty.ShouldBeFalse();

        atlas.GetGlyph(FontPath, SdfFontAtlas.SdfRasterSize, new Rune('A'), rasterizeOnMiss: false);
        atlas.IsDirty.ShouldBeTrue("the draw asks for it");
    }

    /// <summary>A capped tier refuses glyphs when it is full and draws them from the other one. Measuring such a glyph
    /// must say its real size, and not have it made in every frame only to be refused again.</summary>
    [Fact]
    public void ARefusedGlyphHasItsSizeAndIsNotPutInLineAgain()
    {
        using var atlas = CreateAtlas(pageDim: 64, maxPages: 1);
        var refused = Enumerable.Range('A', 26).Select(c => new Rune(c)).First(r =>
        {
            atlas.GetGlyph(FontPath, SdfFontAtlas.SdfRasterSize, r);
            return atlas.GetGlyph(FontPath, SdfFontAtlas.SdfRasterSize, r, rasterizeOnMiss: false).IsRefused;
        });
        Frame(atlas);
        atlas.IsDirty.ShouldBeFalse();

        var measured = atlas.MeasureGlyph(FontPath, refused);

        using var roomy = CreateAtlas();
        measured.ShouldBe(SaidBy(roomy.GetGlyph(FontPath, SdfFontAtlas.SdfRasterSize, refused)));
        atlas.IsDirty.ShouldBeFalse();
    }

    /// <summary>The atlas gives a glyph up when its pixels cannot be made, and records it blank. A text laid out with
    /// its measure must not close the gap then: the letters after it would move.</summary>
    [Fact]
    public void AGlyphWhosePixelsCannotBeMadeKeepsItsPlace()
    {
        const string embedded = "mem:gone";
        using var rasterizer = new ManagedFontRasterizer();
        rasterizer.RegisterFontFromMemory(embedded, File.ReadAllBytes(FontPath)).ShouldBeTrue();
        var gid = rasterizer.ResolveGlyphIdentity(embedded, new Rune('A'), charCode: -1, GlyphMapHint.Auto).Gid;
        using var atlas = CreateAtlas(synchronous: true, rasterizer: rasterizer);
        var measured = atlas.MeasureGlyphByGid(embedded, gid);

        rasterizer.Dispose(); // forgets its faces, so every attempt fails from here on
        for (var frame = 0; frame < 8; frame++)
        {
            atlas.PreRasterizeBatchByGid([(embedded, gid, null)]);
            Frame(atlas);
        }

        var givenUp = atlas.GetGlyphByGid(embedded, gid, rasterizeOnMiss: false);
        givenUp.IsFinal.ShouldBeTrue();
        givenUp.Width.ShouldBe(0);
        givenUp.AdvanceX.ShouldBe(measured.AdvanceX);
    }
}
