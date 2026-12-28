using SharpAstro.Fonts.Tables.Cmap;
using System.Collections.Concurrent;
using System.Text;

namespace DIR.Lib;

/// <summary>
/// Backend-neutral MTSDF glyph atlas core: glyph identity keying, shelf packing into fixed-size
/// square pages, per-page CPU staging buffers with dirty-rect tracking, per-page LRU eviction,
/// bounded async rasterization, and optional <see cref="SdfGlyphDiskCache"/> integration.
/// Glyphs are rasterized once at a fixed raster size as multi-channel signed distance fields —
/// the GPU backend's fragment shader reconstructs crisp anti-aliased edges at any display size.
///
/// <para>The core owns every CPU-side decision (where a glyph lands, what is dirty, what gets
/// evicted); a GPU backend implements <see cref="ISdfAtlasBackend"/> for page-resource lifecycle
/// and pulls dirty regions once per frame via <see cref="TryGetDirtyRegion"/> /
/// <see cref="GetPageStaging"/> / <see cref="MarkPageFlushed"/> / <see cref="CompleteFlush"/>.
/// Extracted from SdlVulkan.Renderer's VkSdfFontAtlas so Vulkan and WebGL backends share one
/// implementation.</para>
/// </summary>
public sealed class SdfFontAtlas : IDisposable
{
    // Glyphs are keyed by resolved identity (A1): the numeric glyph id for OpenType fonts
    // (Name == null), or the PostScript glyph name for Type1/PFB fonts (Gid == 0, no numeric
    // ids). Codepoint→identity is resolved once at the GetGlyph boundary via
    // ManagedFontRasterizer.ResolveGlyphIdentity — so the old (charCode, character) CID
    // workaround collapses: two codepoints that resolve to the same glyph now share one entry.
    //
    // FontHash is the font's own hash, computed once per font (see Key) and carried so the key never
    // hashes the font string itself. A font is a full file path or a mem: id, and hashing it was half
    // the cost of drawing a glyph on a text-heavy page: once per glyph per set the draw asked, on every
    // redraw (98k glyphs on one CAD sheet). Equality still compares Font, by reference first, so the
    // hash only decides the bucket.
    private readonly record struct GlyphKey(string Font, int FontHash, float Size, uint Gid, string? Name)
    {
        public override int GetHashCode() => HashCode.Combine(FontHash, Size, Gid, Name);
    }

    /// <summary>The atlas key for a glyph of <paramref name="font"/> at this atlas's raster size.</summary>
    private GlyphKey Key(string font, uint gid, string? name) => new(font, FontHash(font), _rasterSize, gid, name);

    // The fonts hashed most recently. A draw passes the same string for every glyph of a font, so a run
    // of glyphs finds its entry by reference; a font passed as another instance with the same text finds
    // it by an ordinal compare, which is a fraction of a hash. Entries are immutable and replaced whole,
    // so a background rasterize task reading the ring while the render thread replaces a slot sees either
    // the old entry or the new one, never a path paired with another path's hash. A page alternating
    // between more fonts than there are slots costs a hash per switch, which is what every glyph cost.
    private sealed record FontHashEntry(string Font, int Hash);
    private readonly FontHashEntry?[] _fontHashes = new FontHashEntry?[16];
    private int _fontHashNext;

    private int FontHash(string font)
    {
        var slots = _fontHashes;
        foreach (var e in slots)
            if (e is not null && ReferenceEquals(e.Font, font)) return e.Hash;
        foreach (var e in slots)
            if (e is not null && string.Equals(e.Font, font, StringComparison.Ordinal)) return e.Hash;
        var entry = new FontHashEntry(font, StringComparer.Ordinal.GetHashCode(font));
        slots[(int)((uint)Interlocked.Increment(ref _fontHashNext) % (uint)slots.Length)] = entry;
        return entry.Hash;
    }

    // Fallback Gid for whitespace a font has no glyph for, which therefore has no advance of its own
    // and borrows the 'n' reference glyph's. Kept off gid 0 (the shared notdef/blank entry for
    // genuinely-missing glyphs) and off any real glyph id (< NumGlyphs) so it collides with neither.
    // Whitespace the font DOES carry is keyed by its own glyph id like anything else — see MakeKey.
    private const uint WhitespaceGid = uint.MaxValue;

    public readonly record struct GlyphInfo(float U0, float V0, float U1, float V1,
        int Width, int Height, float AdvanceX, int BearingX, int BearingY, float Spread)
    {
        /// <summary>
        /// Whether this is the glyph's last word: it has ink in the atlas (<see cref="Width"/> &gt; 0), or
        /// it has none to draw (a space, or a glyph the atlas gave up on, both recorded blank with a
        /// spread). False while the glyph is still coming: a miss now queued for rasterization (all
        /// zero), a glyph in the atlas whose pixels are not uploaded yet (Width zeroed, Height kept), or
        /// one this atlas refused for want of a page (<see cref="IsRefused"/>). A caller that keeps glyph
        /// quads across frames builds them again until every glyph it asked for is final.
        /// </summary>
        public bool IsFinal => Width > 0 || (Height == 0 && Spread > 0f);

        /// <summary>The atlas refused this glyph because every page is in use. A tiered caller draws it
        /// from the other tier.</summary>
        public bool IsRefused => Spread < 0f;
    }

    /// <summary>A page's pending upload rectangle, in page-local pixels. <see cref="X1"/>/<see cref="Y1"/>
    /// are exclusive. Returned by <see cref="TryGetDirtyRegion"/> for the backend's flush loop.</summary>
    public readonly record struct DirtyRegion(int X0, int Y0, int X1, int Y1)
    {
        public int Width => X1 - X0;
        public int Height => Y1 - Y0;
    }

    private readonly ManagedFontRasterizer _rasterizer;
    private readonly ISdfAtlasBackend? _backend;
    // Frame-pipelining depth of the backend: a page is only LRU-recyclable once its LastUsedFrame is
    // older than this many frames (a prior in-flight frame might still be sampling it). Vulkan passes
    // its MaxFramesInFlight (2); WebGL has no frame pipelining and passes 1.
    private readonly int _framesInFlight;
    // Single-threaded hosts (browser WASM without COOP/COEP has no real thread pool workers) set this
    // so rasterization and .sdfg reads run inline on the calling thread instead of via Task.Run.
    // Results still flow through the same bounded per-frame drains, so budgets/pop-in behavior match.
    private readonly bool _synchronousRasterize;

    /// <summary>The shared rasterizer this atlas resolves/rasterizes through — also what the
    /// renderer hands an <see cref="ITextShaper"/> so shaping keys off the same font state.
    /// Not owned: never disposed by the atlas.</summary>
    public ManagedFontRasterizer Rasterizer => _rasterizer;

    // The raster size THIS atlas bakes glyphs at. Defaults to the SdfRasterSize const (64px) so
    // existing single-tier callers are unchanged; a tiered host runs a second atlas at a larger
    // raster (e.g. 128px) for glyphs drawn large on screen, where the 64px field undersamples thin
    // strokes. The rasterizer already takes the size from the glyph key, so this is the only field
    // that has to become per-instance for tiering. See GetGlyphScale / ScreenPxHalfBand.
    private readonly float _rasterSize;
    /// <summary>The size (px) this atlas rasterizes glyphs at — the GPU scales the quad from here.</summary>
    public float RasterSize => _rasterSize;

    // Per-instance page cap (defaults to the MaxPages const; power of two for DecodePage exactness).
    // A fallback-backed tier (large text) runs with a small cap + refuseWhenSaturated: at the cap
    // with every page hot it REFUSES inserts (sentinel entry → the renderer draws its base-tier
    // fallback) instead of the evict-all wipe. A capped tier must never thrash: on docs whose
    // per-frame working set exceeds the cap (dense CJK at high zoom — measured: 2,285 glyph
    // identities ≈ 47 pages at 128px vs a 16-page cap), evict-all would wipe + refill EVERY frame —
    // sustained allocation/upload churn on the exact path that wedges Adreno drivers.
    private readonly int _maxPages;
    private readonly bool _refuseWhenSaturated;
    // Set by InsertRasterized's refusal branch for the CURRENT insert; the drains read it to stop
    // retrying (a refused glyph is sentineled, a refused disk-load tail is dropped). Render-thread only.
    private bool _lastInsertSaturated;
    private bool _saturationLogged;
    // Refusal sentinel: a Width==0 entry whose negative Spread marks "refused at saturation" as
    // opposed to "genuinely blank". Purged when a page frees up (PurgeRefusalSentinels), so the
    // glyphs re-attempt the tier instead of staying base-tier-soft for the whole session.
    private static readonly GlyphInfo RefusedSentinel = new(0, 0, 0, 0, 0, 0, 0, 0, 0, -1f);

    private readonly Dictionary<GlyphKey, GlyphInfo> _glyphs = new();
    private readonly HashSet<GlyphKey> _unflushedGlyphs = new();
    // What MeasureGlyph said of glyphs with ink that are not in the atlas yet, so a text measured or drawn again
    // while they are on their way does not read their outlines again. An entry goes when its glyph arrives; one the
    // atlas refuses keeps it. Render-thread only, like _glyphs.
    private readonly Dictionary<GlyphKey, MtsdfGlyphMetrics> _measured = new();

    // Optional disk-persistent cache of SDF bitmaps. When supplied, every freshly
    // rasterized glyph is appended to disk, and the first GetGlyph/PreRasterizeBatch
    // call for a font bulk-loads its existing entries — making re-opens of the same
    // document near-instant after the first session.
    private readonly SdfGlyphDiskCache? _diskCache;
    private readonly HashSet<string> _diskLoadedFonts = new();
    // The font EnsureFontLoadedFromDisk last found loaded; cleared with _diskLoadedFonts.
    private string? _lastLoadedFont;
    // Completed background .sdfg reads awaiting render-thread insertion (DrainPendingDiskLoads).
    // Keeps the (potentially ~100ms) synchronous disk read off the render thread.
    private readonly ConcurrentQueue<(string Font, IReadOnlyList<DiskGlyphEntry> Entries)> _pendingDiskLoads = new();

    // Async SDF rasterization. The ~10ms-per-glyph distance-field computation runs OFF the render
    // thread: PreRasterizeBatch (and a draw-path miss) claims a key in _rasterizeInFlight, a background
    // task rasterizes it, and the finished bitmap lands in _pendingRasterized for the render thread to
    // insert — bounded — in BeginFrame. This keeps the render loop responsive on glyph-heavy (CJK) docs
    // where the old synchronous prewarm stalled a frame for seconds; glyphs now fill in progressively
    // over a handful of frames. _rasterizeInFlight dedups: the visible-glyph set is re-offered every
    // frame, so a key must be rasterized at most once.
    private readonly ConcurrentDictionary<GlyphKey, Stage> _rasterizeInFlight = new();
    // How far a glyph in _rasterizeInFlight has come. The first two wait in the line of that name, and one that was
    // only measured waits until no drawn one does: a long text is measured whole and shown in part, and the part that
    // shows is where the reader looks.
    private enum Stage : byte { Measured, Drawn, Making }
    private readonly ConcurrentQueue<GlyphKey> _measuredLine = new();
    private readonly ConcurrentQueue<GlyphKey> _drawnLine = new();
    // The key already carries the resolved identity, so the finished bitmap needs nothing else
    // to be inserted and persisted (identity → gid/name lives in Key).
    private readonly ConcurrentQueue<(GlyphKey Key, MtsdfGlyphBitmap Bitmap)> _pendingRasterized = new();
    // Attempts spent on keys whose rasterization threw, and the bound on them. A failure IS retried,
    // because the one that legitimately heals itself is an embedded "mem:" subset font losing the race
    // with its own registration — the next frame has the bytes. Retrying FOREVER is the defect:
    // prewarm re-offers the whole visible set every frame, so a glyph that can NEVER rasterize (a font
    // that never registers, an outline the rasterizer refuses) is re-claimed indefinitely and
    // _rasterizeInFlight never empties, which pins IsDirty true. That converts a font problem into
    // "the render never settles" — and is how one such failure reached us as an offscreen golden-image
    // diff rather than as the font error it was. Past the bound the glyph is recorded blank instead.
    private readonly ConcurrentDictionary<GlyphKey, int> _rasterizeFailures = new();
    private const int MaxRasterizeAttempts = 3;
    // Give-up logging is once per FONT, not per glyph: a font that never registers fails every glyph it
    // owns — hundreds on a CJK page — and the first line already says everything the rest would.
    private readonly ConcurrentDictionary<string, byte> _giveUpLoggedFonts = new();
    // Max glyphs inserted (staging blit + dirty-region upload) per frame from the rasterized queue.
    // Bounds per-frame upload so a 2000-glyph CJK page drains over ~frames (IsDirty keeps the loop
    // awake until empty), never in one stall.
    public const int MaxGlyphInsertsPerFrame = 96;
    // Companion BYTE bound for the same drains. The count cap alone let the per-frame upload volume
    // quietly quadruple when the atlas went R8 → MTSDF (4 bytes/texel): 96 glyphs × ~20 KB ≈ 2 MB per
    // frame during a cold CJK flood, which is the load profile in flight when the 2026-07-10 Adreno
    // wedge hit. Bound the bytes explicitly so a format change can never scale the storm again.
    public const int MaxUploadBytesPerFrame = 1 << 20; // 1 MiB

    // Upper bound for a page dimension, clamped to the device limit in the ctor. Pages don't grow
    // (a full page is left in place and a new one appended), so this only caps the initial page dim;
    // the default (DefaultInitialAtlasDim = 1024) sits well under it. Working-set headroom comes from
    // MaxPages, not page size. Kept generous so an unusually large initialPageDim is still device-safe.
    public const int MaxAtlasSize = 8192;
    // MaxAtlasSize clamped to the device limit (set in the ctor). Use this, not the const, for grows.
    private readonly int _maxAtlasSize;

    /// <summary>Spread (in texels) the MTSDF fields are rasterized with. Backends and bake tools that
    /// construct an <see cref="SdfGlyphDiskCache"/> must pass this so cache headers match.</summary>
    public const float SdfSpread = 4f;

    // Bytes per atlas texel. The atlas stores MTSDF (RGBA8): RGB = per-channel
    // pseudo-distance, A = true distance. Every staging/upload byte offset is
    // scaled by this. (Was 1 when the atlas was single-channel R8.)
    public const int BytesPerTexel = 4;

    /// <summary>
    /// MTSDF glyphs are rasterized at this fixed size. The GPU scales the quad
    /// for any requested display size. Because a distance field encodes distance,
    /// not pixels, a single rasterization looks sharp at all display sizes — and
    /// MTSDF keeps corners sharp too, so a smaller raster costs far less fidelity
    /// than it would for plain SDF. 64px with 4-channel RGBA is memory-neutral vs
    /// the old 128px single-channel R8 (¼ the page area × 4 bytes = same bytes per
    /// glyph, same page size, same page cap). Bake tools constructing an
    /// <see cref="SdfGlyphDiskCache"/> must pass this so cache headers match.
    /// </summary>
    public const float SdfRasterSize = 64f;

    /// <summary>
    /// Default page dimension. The atlas is a list of fixed-size square pages of this size;
    /// when a page fills, a NEW page is appended (no realloc, no GPU drain, no re-upload), so
    /// this is the placement granularity, not a glyph cap. Power-of-two so a glyph's page index
    /// can be recovered exactly from its virtual V coordinate (see <see cref="InsertRasterized"/>
    /// and <see cref="DecodePage"/>).
    /// <para>
    /// Tiny-app recipe (a resident app with one UI face and about a hundred glyphs at three or four sizes,
    /// such as pilot-buddy): pass <c>initialPageDim: 512</c> and <c>maxPages: 4</c>. Staging is
    /// pages x dim x dim x <see cref="BytesPerTexel"/>, held for each page's life (see <see cref="Footprint"/>):
    /// the first page costs 1 MiB at 512 against 4 MiB at the 1024 default (3 MiB saved while one page
    /// holds the set; 256 gives 256 KiB, 3.75 MiB saved, but the buddy set of 56 glyphs takes three pages there, 768 KiB). Four 512
    /// pages are at most 4 MiB, the cost of the default's single page, against 64 MiB for the default
    /// 16 pages. Passing these is the host's choice (SdlVulkan.Renderer and the app), not a default here.
    /// </para>
    /// </summary>
    public const int DefaultInitialAtlasDim = (int)SdfRasterSize * 16; // 1024 (64px raster × 16)

    // Max resident pages before falling back to evict-all. 16 × 1024² × 4 bytes (RGBA) ≈ 64 MB worst
    // case — identical to the old 16 × 2048² × 1 byte R8 atlas (the 64px raster shrinks pages to 1024²,
    // the RGBA format restores the 4× per-texel, so per-glyph capacity and the memory cap are unchanged).
    // 8 was tight for glyph-heavy docs (many embedded subset fonts, or CJK with thousands of unique
    // glyphs): the atlas filled every page and then EvictAll thrashed — a device-idle drain plus
    // a full glyph re-raster on each scroll (the jank). 16 roughly doubles the working set first.
    public const int MaxPages = 16;

    /// <summary>One atlas page's CPU-side state. Pages are never reallocated: a full page is left
    /// in place and a new page appended. That is what makes growth free — existing pages stay
    /// uploaded and bound; only new glyphs land on a fresh page. The GPU resource paired with a
    /// page (image/texture, descriptor set, upload rings) lives entirely in the backend, correlated
    /// by page index via <see cref="ISdfAtlasBackend"/>.</summary>
    private sealed class Page
    {
        public byte[] Staging = [];                       // BytesPerTexel per pixel (RGBA), _pageDim²
        public int CursorX, CursorY, RowHeight;
        public int DirtyX0, DirtyY0, DirtyX1, DirtyY1;
        // LRU bookkeeping for per-page eviction. LastUsedFrame is stamped whenever a glyph on this
        // page is drawn (GetGlyph hit) or inserted; Keys lists the glyphs placed here so eviction can
        // drop exactly this page's entries from _glyphs without scanning the whole dictionary.
        public long LastUsedFrame;
        public readonly List<GlyphKey> Keys = new();
        // Frame tick this page was appended on. Glyphs on a just-appended page are quarantined from
        // the draw path for that one frame (see GetGlyphByKey): the page's first-ever
        // Undefined→ShaderReadOnly transition and its first sample otherwise share one submission,
        // which is exactly where a quirky driver (Adreno) can wedge. One frame of pop-in, invisible.
        public long CreatedTick;
        // Changes whenever the glyphs on this page stop being the glyphs a caller saw: drawn from one
        // atlas-wide counter at creation, when the page is recycled for other glyphs, and when the whole
        // atlas is wiped. A counter per page would not do, because a page destroyed by EvictAll and one
        // appended later at the same index would read alike. See PageStamp.
        public long Stamp;
    }

    private readonly List<Page> _pages = new();
    private int _pageDim;          // fixed square page size (power of two)
    private bool _needsEviction;
    private long _frameTick;       // monotonic, ++ each BeginFrame — drives per-page LRU
    private int _activePageIdx;    // page currently being filled (last appended OR last LRU-reused)

    // Per-frame activity counters (reset in BeginFrame). _frameStagedBytes doubles as the byte-budget
    // accumulator for the drains; all three feed FrameStats, the wedge breadcrumb the event loop logs
    // when a fence sticks. _lastPageAppendTick keeps IsDirty true across a page-append frame so the
    // quarantined glyphs (see Page.CreatedTick) get their redraw next frame.
    private int _frameStagedBytes;
    private int _frameGlyphsInserted;
    private int _framePagesAppended;
    private long _lastPageAppendTick = -1;

    public int PageCount => _pages.Count;

    /// <summary>What the atlas keeps on the CPU side, read without allocating (see <see cref="AtlasFootprint"/>).</summary>
    public AtlasFootprint Footprint =>
        new(_pages.Count, _pageDim, (long)_pages.Count * _pageDim * _pageDim * BytesPerTexel, _glyphs.Count);

    private long _pageStamps;

    /// <summary>
    /// A stamp for <paramref name="page"/> that changes whenever the glyphs on it stop being valid: the
    /// page was recycled for other glyphs, wiped with the whole atlas, or destroyed with its index reused
    /// later. A caller that keeps glyph UVs past the frame it looked them up in, such as a persistent
    /// vertex buffer of a page's text, records the stamps of the pages it used and rebuilds when one
    /// differs. -1 for an index that names no page.
    /// </summary>
    public long PageStamp(int page) => (uint)page < (uint)_pages.Count ? _pages[page].Stamp : -1;

    /// <summary>
    /// Marks <paramref name="page"/> used this frame, as looking up a glyph on it does. A draw from glyph
    /// data kept across frames looks nothing up, and without this its pages would look cold to the LRU
    /// and be recycled while still on screen.
    /// </summary>
    public void TouchPage(int page)
    {
        if ((uint)page < (uint)_pages.Count) _pages[page].LastUsedFrame = _frameTick;
    }

    /// <summary>The fixed square page size (power of two) every page uses — backends need it for
    /// texture allocation in <see cref="ISdfAtlasBackend.OnPageCreated"/> and row-stride math when
    /// reading <see cref="GetPageStaging"/>.</summary>
    public int PageDimension => _pageDim;

    /// <summary>One-line composition of the current frame's atlas activity — the wedge breadcrumb
    /// the event loop logs when a fence sticks. A GPU hang leaves no GPU-side dump; this is the
    /// CPU-side echo of what the hung submission was carrying (glyph-upload storm? page append?).</summary>
    public string FrameStats =>
        $"+{_frameGlyphsInserted} glyphs / {_frameStagedBytes / 1024} KB staged / +{_framePagesAppended} pages ({_pages.Count} resident, {_glyphs.Count} glyphs)";

    public bool IsDirty
    {
        get
        {
            if (_needsEviction) return true;
            // Pending async rasterization (or not-yet-inserted results) means the page isn't final —
            // report dirty so the event loop keeps redrawing and the deferred glyphs pop in. Same for
            // bounded disk-load tails still draining over frames.
            if (!_pendingRasterized.IsEmpty || !_rasterizeInFlight.IsEmpty || !_pendingDiskLoads.IsEmpty) return true;
            // A page appended this frame carries one-frame-quarantined glyphs (Page.CreatedTick):
            // stay dirty so the loop redraws and they land next frame.
            if (_lastPageAppendTick == _frameTick) return true;
            foreach (var p in _pages)
                if (p.DirtyX0 < p.DirtyX1 && p.DirtyY0 < p.DirtyY1) return true;
            return false;
        }
    }

    /// <summary>Recover which page a glyph lives on and its page-local V range from the virtual V
    /// encoded at insert time (V is normalized over the instance's max-pages-tall virtual stack).
    /// Exact while <see cref="PageDimension"/> and the page cap are powers of two. U is already page-local.</summary>
    public void DecodePage(in GlyphInfo g, out int page, out float localV0, out float localV1)
    {
        var vy = g.V0 * _maxPages;
        page = (int)vy;
        localV0 = vy - page;
        localV1 = g.V1 * _maxPages - page;
    }

    public SdfFontAtlas(ManagedFontRasterizer rasterizer,
        int maxTextureDimension,
        int framesInFlight,
        ISdfAtlasBackend? backend = null,
        int initialPageDim = DefaultInitialAtlasDim,
        SdfGlyphDiskCache? diskCache = null,
        bool synchronousRasterize = false,
        float rasterSize = SdfRasterSize,
        int maxPages = MaxPages,
        bool refuseWhenSaturated = false)
    {
        _rasterizer = rasterizer;
        _backend = backend;
        _framesInFlight = framesInFlight;
        _diskCache = diskCache;
        _synchronousRasterize = synchronousRasterize;
        _rasterSize = rasterSize;
        // Power of two, rounded DOWN (DecodePage's (int)(V*_maxPages) must recover the page index
        // exactly), clamped to a sane range — the V-encoding's virtual stack is _maxPages*_pageDim.
        _maxPages = 1 << System.Numerics.BitOperations.Log2((uint)Math.Clamp(maxPages, 1, 64));
        _refuseWhenSaturated = refuseWhenSaturated;
        // Page dimension = the requested size, clamped to the device limit and rounded DOWN to a
        // power of two (so DecodePage's (int)(V*MaxPages) recovers the page index exactly).
        // Pages are square _pageDim. The atlas never grows the page; it appends new pages instead,
        // so this is granularity, not a cap.
        _maxAtlasSize = Math.Min(MaxAtlasSize, maxTextureDimension);
        _pageDim = PrevPowerOfTwo(Math.Min(initialPageDim, _maxAtlasSize));

        AllocateNewPage();   // start with one page — fires _backend.OnPageCreated(0) inline
    }

    private static int PrevPowerOfTwo(int n)
    {
        var p = 1;
        while (p * 2 <= n) p *= 2;
        return p;
    }

    /// <summary>Append a fresh page: allocate its CPU staging and tell the backend to allocate the
    /// paired GPU resource — no GPU drain. This is the "grow" replacement — O(1), never touches
    /// existing pages.</summary>
    private Page AllocateNewPage()
    {
        var page = new Page
        {
            Staging = new byte[_pageDim * _pageDim * BytesPerTexel],
            DirtyX0 = _pageDim, DirtyY0 = _pageDim, DirtyX1 = 0, DirtyY1 = 0,
        };
        var priorActiveIdx = _activePageIdx;
        var priorAppendTick = _lastPageAppendTick;
        _pages.Add(page);
        _activePageIdx = _pages.Count - 1;
        page.LastUsedFrame = _frameTick;
        page.CreatedTick = _frameTick;
        page.Stamp = ++_pageStamps;
        _framePagesAppended++;
        _lastPageAppendTick = _frameTick;
        try
        {
            _backend?.OnPageCreated(_pages.Count - 1, _pageDim);
        }
        catch
        {
            // The backend could not allocate this page's GPU resource (descriptor pool or device
            // memory exhausted). Undo the core-side append: core pages and backend pages are
            // correlated BY INDEX ONLY, so leaving ours longer than theirs mis-addresses every
            // later page and finally throws out of Dispose — where it surfaces as an unrelated
            // IndexOutOfRange, buries the real error, and takes the process down.
            _pages.RemoveAt(_pages.Count - 1);
            _activePageIdx = priorActiveIdx;
            _lastPageAppendTick = priorAppendTick;
            _framePagesAppended--;
            throw;
        }
        return page;
    }

    public void BeginFrame()
    {
        _frameTick++;
        _frameStagedBytes = 0;
        _frameGlyphsInserted = 0;
        _framePagesAppended = 0;
        if (_needsEviction)
        {
            // All pages were hot last frame (working set genuinely > MaxPages in one frame — rare).
            // Per-page LRU couldn't free a safe page, so fall back to the full wipe.
            EvictAll();
            _needsEviction = false;
        }
        DrainPendingDiskLoads();
        DrainPendingRasterized();
    }

    // Inserts up to MaxGlyphInsertsPerFrame background-rasterized glyphs into the atlas. Render-thread
    // only (InsertRasterized mutates atlas/staging/cursor). Bounded per frame so the staging blit +
    // dirty-region upload never spike; the remainder drains on later frames (IsDirty keeps the loop
    // awake). Newly inserted glyphs are persisted to disk here (the background task only rasterizes).
    private void DrainPendingRasterized()
    {
        var inserted = 0;
        while (inserted < MaxGlyphInsertsPerFrame && _frameStagedBytes < MaxUploadBytesPerFrame
               && _pendingRasterized.TryDequeue(out var r))
        {
            _rasterizeInFlight.TryRemove(r.Key, out _);
            if (_glyphs.ContainsKey(r.Key)) continue;       // raced with a disk load / duplicate
            var info = InsertRasterized(r.Key, r.Bitmap);
            if (info.Width > 0)
                _diskCache?.AppendGlyph(r.Key.Font, r.Key.Gid, r.Key.Name, in r.Bitmap);
            else if (!_needsEviction && !_glyphs.ContainsKey(r.Key))
                // Unplaceable glyph — one larger than a whole page, which InsertRasterized refuses
                // without recording. Cache a zero sentinel so the draw path / prewarm don't re-queue
                // it every frame; otherwise _rasterizeInFlight never settles and IsDirty pins the
                // loop in a redraw busy-spin. The ContainsKey guard is what keeps the entries
                // InsertRasterized DOES record — a saturation RefusedSentinel, or an ink-free glyph
                // holding its advance — from being flattened into the zero flavour here.
                _glyphs[r.Key] = default;
            inserted++;
            // Page cap hit (InsertRasterized set _needsEviction): stop; BeginFrame evicts next frame
            // and the remaining queued glyphs (or their re-requests) land afterwards.
            if (_needsEviction) break;
        }
    }

    // Inserts glyphs whose .sdfg read completed on a background thread (see EnsureFontLoadedFromDisk).
    // Render-thread only — InsertRasterized mutates atlas/staging/cursor state.
    private void DrainPendingDiskLoads()
    {
        // Bounded exactly like DrainPendingRasterized: at most MaxGlyphInsertsPerFrame inserts (and
        // therefore one bounded staging blit + dirty-region upload) per frame. A big .sdfg holds
        // thousands of glyphs; loading them all in one frame is a tens-of-MB single-command-buffer
        // upload that wedges the GPU. The tail re-queues and drains over the next frames (IsDirty keeps
        // the loop awake until empty), so the worst case is a brief progressive fill, never a stall.
        var budget = MaxGlyphInsertsPerFrame;
        while (budget > 0 && _frameStagedBytes < MaxUploadBytesPerFrame
               && _pendingDiskLoads.TryDequeue(out var load))
        {
            var i = 0;
            var atlasFull = false;
            for (; i < load.Entries.Count && budget > 0 && _frameStagedBytes < MaxUploadBytesPerFrame; i++)
            {
                var e = load.Entries[i];
                var key = Key(load.Font, e.Gid, e.Name);
                if (_glyphs.ContainsKey(key)) continue;
                InsertRasterized(key, e.Bitmap);
                budget--;
                if (_lastInsertSaturated)
                {
                    // Refusal-mode saturation: same policy as atlas-full below — drop this font's
                    // remaining bulk-loaded glyphs (re-enqueueing them would spin the tail forever;
                    // the ones actually drawn fault in on demand once pressure drops).
                    atlasFull = true;
                    i++;
                    AtlasDiag.Log("sdf.diskload", $"{load.Font}: saturated at entry {i}/{load.Entries.Count} — rest on demand");
                    break;
                }
                if (_needsEviction)
                {
                    // Atlas filled and nothing cold could be recycled. Do NOT EvictAll to cram in the
                    // rest — a big .sdfg holds far more glyphs than any view shows, and EvictAll clears
                    // _diskLoadedFonts → the font reloads → refills → wipes again (the on-open busy-spin).
                    // Drop this font's remaining cached glyphs; the ones actually drawn fault in on
                    // demand via the draw path, where per-page LRU keeps just the working set resident.
                    _needsEviction = false;
                    atlasFull = true;
                    i++;
                    AtlasDiag.Log("sdf.diskload", $"{load.Font}: atlas full at entry {i}/{load.Entries.Count} — rest on demand");
                    break;
                }
            }
            // Hit the per-frame budget mid-font (not full): resume the unprocessed tail next frame.
            if (!atlasFull && i < load.Entries.Count)
            {
                var tail = new List<DiskGlyphEntry>(load.Entries.Count - i);
                for (var j = i; j < load.Entries.Count; j++) tail.Add(load.Entries[j]);
                _pendingDiskLoads.Enqueue((load.Font, tail));
            }
        }
    }

    /// <summary>
    /// Returns the scale factor between the requested fontSize and the SDF raster size.
    /// </summary>
    public float GetGlyphScale(float requestedFontSize) => requestedFontSize / _rasterSize;

    /// <summary>
    /// Analytic half-width of the SDF smoothstep band, in field units, equal to half a screen
    /// pixel at <paramref name="fontSize"/>: one texel is 1/(2·spread) field units and
    /// fontSize/rasterSize screen pixels wide. Passed to the SDF pipeline's sdfEdge uniform /
    /// push constant so edge AA doesn't depend on fwidth of the reconstructed median, whose
    /// derivative jumps at channel-switch seams (see the SDF fragment shader comment in the
    /// backend). Clamped so tiny text can't smear the band across the whole field range.
    /// </summary>
    public float ScreenPxHalfBand(float fontSize) =>
        Math.Clamp(0.5f / (GetGlyphScale(fontSize) * 2f * SdfSpread), 1e-3f, 0.25f);

    /// <summary>
    /// The glyph for a character, as the atlas holds it. A miss is made at once, or with <c>rasterizeOnMiss</c> false
    /// queued for the background and answered with nothing to draw.
    /// <para>Whitespace is the exception: with <c>rasterizeOnMiss</c> false a space asked by rune is neither made nor
    /// queued, on any host. <see cref="HasGlyph"/> stays false for it until <see cref="MeasureGlyph"/>,
    /// <see cref="PreRasterizeBatch"/> or a call that may rasterize records it.</para>
    /// <para>A synchronous host has no background, so for any other glyph it makes the picture at once either way; it
    /// asks <see cref="HasGlyph"/> first when it must not.</para>
    /// </summary>
    public GlyphInfo GetGlyph(string fontPath, float fontSize, Rune character,
        bool skipUnflushed = false, int charCode = -1, GlyphMapHint hint = GlyphMapHint.Auto,
        bool rasterizeOnMiss = true)
    {
        // First-time use of a font with a disk cache configured: bulk-import every
        // previously-rasterized glyph for it. Idempotent and noop after the first call.
        EnsureFontLoadedFromDisk(fontPath);

        // Resolve (character, charCode, hint) → glyph identity once, here at the draw boundary,
        // and key by it. All SDF glyphs are rasterized at SdfRasterSize; the caller scales the quad.
        var key = MakeKey(fontPath, character, charCode, hint);
        return GetGlyphByKey(key, Rune.IsWhiteSpace(character), skipUnflushed, rasterizeOnMiss);
    }

    /// <summary>
    /// GID-direct variant of <see cref="GetGlyph(string, float, Rune, bool, int, GlyphMapHint, bool)"/>:
    /// fetches by a pre-resolved glyph identity (the glyph id, or the PostScript name for Type1)
    /// instead of mapping a codepoint through the font cmap. This is the shaped-text entry point —
    /// once an <c>ITextShaper</c> has run (GSUB ligatures, Arabic joining, contextual forms, …) the
    /// source codepoint no longer identifies the glyph, only the substituted id does. A shaper emits
    /// the real space glyph id, which rasterizes to no ink and keeps its hmtx advance, so whitespace
    /// needs no special handling here — nor, for a font that has the glyph, in the codepoint path.
    /// </summary>
    public GlyphInfo GetGlyphByGid(string fontPath, uint gid, string? type1Name = null,
        bool skipUnflushed = false, bool rasterizeOnMiss = true)
    {
        EnsureFontLoadedFromDisk(fontPath);
        var key = Key(fontPath, gid, type1Name);
        return GetGlyphByKey(key, isWhitespace: false, skipUnflushed, rasterizeOnMiss);
    }

    /// <summary>
    /// How big a glyph is at <see cref="RasterSize"/> and how far it moves the pen: what its <see cref="GlyphInfo"/>
    /// says once it is in the atlas, the same to the bit, but at once. The outline and the font's metrics have it all,
    /// in microseconds; the pixels take some milliseconds each. So any text may be measured with this on the render
    /// thread, which <see cref="GetGlyph"/> with <c>rasterizeOnMiss</c> holds for every glyph it has not seen.
    /// <para>A glyph the atlas does not have is put in line for the background, behind those a draw has missed, since what
    /// is measured is mostly drawn next. A synchronous host has no background, so there it waits for the draw.</para>
    /// </summary>
    public MtsdfGlyphMetrics MeasureGlyph(string fontPath, Rune character, int charCode = -1,
        GlyphMapHint hint = GlyphMapHint.Auto)
    {
        EnsureFontLoadedFromDisk(fontPath);
        return MeasureByKey(MakeKey(fontPath, character, charCode, hint));
    }

    /// <summary>
    /// GID-direct variant of <see cref="MeasureGlyph"/>, for shaped text, whose glyphs are ids
    /// (see <see cref="GetGlyphByGid"/>).
    /// </summary>
    public MtsdfGlyphMetrics MeasureGlyphByGid(string fontPath, uint gid, string? type1Name = null)
    {
        EnsureFontLoadedFromDisk(fontPath);
        return MeasureByKey(Key(fontPath, gid, type1Name));
    }

    /// <summary>
    /// Whether the glyph's picture is in the atlas: true means <see cref="GetGlyph"/> answers now without making one.
    /// Asking never makes or queues a picture, on a synchronous atlas either.
    /// <list type="bullet">
    /// <item>The first question about a font starts the read of its <c>.sdfg</c> (inline on a synchronous host). Its
    /// glyphs count once <see cref="BeginFrame"/> has inserted them, at most <see cref="MaxGlyphInsertsPerFrame"/> a
    /// frame.</item>
    /// <item>A refused glyph (<see cref="GlyphInfo.IsRefused"/>) is not there. A blank one (a space, or a glyph given
    /// up on) is.</item>
    /// <item>The pixels may still wait for upload, so a draw with <c>skipUnflushed</c> can hold the glyph back a
    /// frame.</item>
    /// <item>Its page is not marked used, so the answer holds until the next glyph is made or the next
    /// <see cref="BeginFrame"/>.</item>
    /// </list>
    /// </summary>
    public bool HasGlyph(string fontPath, Rune character, int charCode = -1, GlyphMapHint hint = GlyphMapHint.Auto)
    {
        EnsureFontLoadedFromDisk(fontPath);
        return HasByKey(MakeKey(fontPath, character, charCode, hint));
    }

    /// <summary>
    /// GID-direct variant of <see cref="HasGlyph"/>: asks by glyph id, or by PostScript name for Type1
    /// (see <see cref="GetGlyphByGid"/>).
    /// </summary>
    public bool HasGlyphByGid(string fontPath, uint gid, string? type1Name = null)
    {
        EnsureFontLoadedFromDisk(fontPath);
        return HasByKey(Key(fontPath, gid, type1Name));
    }

    // A question is not a use, so it does not touch the glyph's page.
    private bool HasByKey(GlyphKey key) => _glyphs.TryGetValue(key, out var entry) && entry.IsFinal;

    private MtsdfGlyphMetrics MeasureByKey(GlyphKey key)
    {
        var listed = _glyphs.TryGetValue(key, out var entry);
        if (listed && entry.Spread > 0f)
        {
            // In the atlas, or recorded blank. Its page is in use, as for a lookup that draws.
            if (entry.Width > 0)
            {
                DecodePage(entry, out var page, out _, out _);
                TouchPage(page);
            }
            return MetricsOf(entry);
        }

        if (!_measured.TryGetValue(key, out var metrics))
        {
            metrics = key.Gid == WhitespaceGid
                // No glyph for this space, so no advance of its own: the 'n' lends one, as in RasterizeGlyph.
                ? default(MtsdfGlyphMetrics) with { AdvanceX = MeasureGlyph(key.Font, new Rune('n')).AdvanceX }
                : key.Name is not null
                    ? _rasterizer.MeasureGlyphMtsdfByType1Name(key.Font, key.Size, key.Name, SdfSpread)
                    : _rasterizer.MeasureGlyphMtsdfByGid(key.Font, key.Size, key.Gid, SdfSpread);
            // Nothing to draw, so nothing to wait for: recorded now, and the draw finds it.
            if (metrics.Width == 0 || metrics.Height == 0) return MetricsOf(RecordBlank(key, metrics.AdvanceX));
            _measured[key] = metrics;
        }

        // A listed glyph without metrics is one the atlas refused or could not place: in line again, it would be
        // refused again.
        if (!listed && !_synchronousRasterize && _rasterizeInFlight.TryAdd(key, Stage.Measured))
            QueueRasterizeAsync(key, _measuredLine);
        return metrics;
    }

    private static MtsdfGlyphMetrics MetricsOf(in GlyphInfo g) =>
        new(g.Width, g.Height, g.BearingX, g.BearingY, g.AdvanceX, g.Spread);

    // A glyph with no ink to pack can still move the pen: a space is the whole point of the case. Recorded as a blank
    // entry CARRYING ITS ADVANCE, so the draw path hits the cache (rather than re-offering the key for rasterization
    // every frame) and lays text out with the right gaps. The spread marks it final (GlyphInfo.IsFinal); nothing reads
    // a blank's spread otherwise, since it has no ink to place.
    private GlyphInfo RecordBlank(GlyphKey key, float advanceX, float spread = SdfSpread)
    {
        var blank = new GlyphInfo(0, 0, 0, 0, 0, 0, advanceX, 0, 0, spread);
        _glyphs[key] = blank;
        return blank;
    }

    // Shared cache lookup / per-page LRU touch / background-rasterize / skipUnflushed logic behind
    // both the codepoint path (GetGlyph) and the GID-direct path (GetGlyphByGid). isWhitespace
    // suppresses background-queuing on a draw-path miss: whitespace carries no ink and is warmed
    // synchronously by PreRasterizeBatch, so it never needs queuing here. (It applies to the
    // codepoint path only — a GID caller has already resolved the identity and cannot tell us.)
    private GlyphInfo GetGlyphByKey(GlyphKey key, bool isWhitespace, bool skipUnflushed, bool rasterizeOnMiss)
    {
        if (_glyphs.TryGetValue(key, out var existing))
        {
            // Touch the page this glyph lives on so per-page LRU keeps the on-screen working set
            // resident and only evicts pages that have gone cold (Width==0 is the blank sentinel —
            // it has no page).
            if (existing.Width > 0)
            {
                DecodePage(existing, out var pg, out _, out _);
                if ((uint)pg < (uint)_pages.Count)
                {
                    var page = _pages[pg];
                    page.LastUsedFrame = _frameTick;
                    // One-frame quarantine: this glyph's page was appended THIS frame, so its
                    // first-ever Undefined→ShaderReadOnly transition is being recorded into the same
                    // submission that would sample it — the same-submission pattern under suspicion
                    // for the Adreno wedge. Report not-yet-available for one frame (IsDirty keeps the
                    // loop redrawing, so it lands next frame; pop-in is a single ~16ms frame).
                    if (skipUnflushed && page.CreatedTick == _frameTick)
                        return existing with { Width = 0 };
                }
            }
            if (skipUnflushed && _unflushedGlyphs.Contains(key))
                return existing with { Width = 0 };
            return existing;
        }
        if (!rasterizeOnMiss)
        {
            // Draw path: NEVER rasterize on the render thread. Queue the glyph for background
            // rasterization (deduped) and skip drawing it this frame — it appears once the
            // background result is inserted (DrainPendingRasterized). Width==0 -> caller skips it.
            // One that a measure queued goes to the front: it is on screen.
            if (!isWhitespace && (_rasterizeInFlight.TryAdd(key, Stage.Drawn)
                                  || _rasterizeInFlight.TryUpdate(key, Stage.Drawn, Stage.Measured)))
                QueueRasterizeAsync(key, _drawnLine);
            return default;
        }
        var result = RasterizeGlyph(key);
        if (skipUnflushed && result.Width > 0)
            return result with { Width = 0 };
        return result;
    }

    // Resolve a (character, PDF charCode, cmap hint) request to the atlas identity key: the glyph
    // id for OpenType fonts, the glyph name for Type1/PFB.
    private GlyphKey MakeKey(string fontPath, Rune character, int charCode, GlyphMapHint hint)
    {
        var id = _rasterizer.ResolveGlyphIdentity(fontPath, character, charCode, hint);
        // Whitespace goes through the ordinary identity path, because the font's own space glyph is
        // what knows how wide a space is — borrowing another glyph's advance makes text drawn by
        // codepoint disagree with the same text drawn by glyph id (any shaped run). The sentinel
        // survives only as the fallback for a face carrying no glyph for this space at all — common
        // in symbol and subset fonts, and a .notdef resolve would otherwise lay out as no gap.
        if (id.Gid == 0 && id.Type1Name is null && Rune.IsWhiteSpace(character))
            return Key(fontPath, WhitespaceGid, null);
        return Key(fontPath, id.Gid, id.Type1Name);
    }

    // Rasterize a glyph to MTSDF by its resolved identity: Type1 by glyph name, otherwise by GID.
    // ManagedFontRasterizer is thread-safe, so this runs on both the render thread (RasterizeGlyph)
    // and background rasterize tasks (QueueRasterizeAsync / PreRasterizeBatch).
    private MtsdfGlyphBitmap RasterizeByKey(GlyphKey key) =>
        key.Name is not null
            ? _rasterizer.RasterizeGlyphMtsdfByType1Name(key.Font, key.Size, key.Name, SdfSpread)
            : _rasterizer.RasterizeGlyphMtsdfByGid(key.Font, key.Size, key.Gid, SdfSpread);

    // Put one glyph in line for a background thread, which enqueues the result for render-thread insertion.
    // Caller must have already claimed the key in _rasterizeInFlight, at the stage of that line. Used for a glyph
    // a measure met first (a whole text's, in a script the atlas has not shown yet) and for the rare draw-path miss
    // (a glyph the per-frame prewarm batch didn't cover); the bulk path is PreRasterizeBatch.
    // On a synchronous host the same work runs inline — the result still lands in _pendingRasterized
    // so insertion stays on the bounded BeginFrame drain either way.
    private void QueueRasterizeAsync(GlyphKey key, ConcurrentQueue<GlyphKey> line)
    {
        if (_synchronousRasterize)
        {
            RasterizeClaimedKey(key);
            return;
        }
        line.Enqueue(key);
        Task.Factory.StartNew(RasterizeNext, CancellationToken.None, TaskCreationOptions.DenyChildAttach, GlyphScheduler);
    }

    // Every entry of the two lines has a task, but a task takes the entry that is wanted most when it starts, not the
    // one it was started for. An entry whose glyph has moved on is passed over: a draw has put it in the other line, a
    // batch has taken it, or the atlas was wiped.
    private void RasterizeNext()
    {
        if (_drawnLine.TryDequeue(out var key))
        {
            if (_rasterizeInFlight.TryUpdate(key, Stage.Making, Stage.Drawn)) RasterizeClaimedKey(key);
        }
        else if (_measuredLine.TryDequeue(out key) && _rasterizeInFlight.TryUpdate(key, Stage.Making, Stage.Measured))
        {
            RasterizeClaimedKey(key);
        }
    }

    // Claims a glyph for a batch, which makes it at once: one nobody has asked for yet, or one still waiting in line.
    private bool TakeForBatch(GlyphKey key) =>
        _rasterizeInFlight.TryAdd(key, Stage.Making)
        || _rasterizeInFlight.TryUpdate(key, Stage.Making, Stage.Measured)
        || _rasterizeInFlight.TryUpdate(key, Stage.Making, Stage.Drawn);

    // The thread pool, at most half the cores at a time. An answer in Chinese queues a hundred glyphs, one task
    // each. On every core they had the render thread wait for one, which made the longest frame up to twice as long
    // on a laptop with 12, and the host's own pool work wait behind them.
    private static readonly TaskScheduler HalfTheCores = new ConcurrentExclusiveSchedulerPair(
        TaskScheduler.Default, Math.Max(1, Environment.ProcessorCount / 2)).ConcurrentScheduler;

    /// <summary>Runs the tasks that make glyphs one at a time. A test sets its own, to say when.</summary>
    internal TaskScheduler GlyphScheduler { get; init; } = HalfTheCores;

    private void RasterizeClaimedKey(GlyphKey key)
    {
        try
        {
            _pendingRasterized.Enqueue((key, RasterizeByKey(key)));
        }
        catch (Exception ex)
        {
            OnRasterizeFailed(key, ex);
        }
    }

    // Shared failure path for both rasterize entry points. Runs on a background rasterize thread (or
    // inline on a synchronous host), so it touches only concurrent state — never _glyphs, which is
    // render-thread-owned.
    private void OnRasterizeFailed(GlyphKey key, Exception ex)
    {
        var attempts = _rasterizeFailures.AddOrUpdate(key, 1, static (_, n) => n + 1);
        if (attempts < MaxRasterizeAttempts)
        {
            // Don't leave the key permanently claimed — release it so a later frame retries. This is
            // where a font registering a frame late heals itself, and the reason retrying exists.
            _rasterizeInFlight.TryRemove(key, out _);
            return;
        }
        // Out of attempts. Hand the render thread an EMPTY bitmap rather than releasing the claim:
        // DrainPendingRasterized records it as a blank in _glyphs, which is what stops the draw path
        // and prewarm re-offering the key, and it drops the claim on the way through. The glyph draws
        // as nothing and the atlas can finally report clean, so the failure reads as missing text plus
        // the line below — instead of a render that never settles and says nothing about fonts at all.
        _pendingRasterized.Enqueue((key, default));
        if (_giveUpLoggedFonts.TryAdd(key.Font, 0))
            Console.Error.WriteLine(
                $"[SdfAtlas] giving up on {DescribeKey(key)} after {attempts} attempts, drawing it blank: "
                + $"{ex.Message} (font registered now: {_rasterizer.IsFontRegistered(key.Font)}). "
                + $"Later give-ups for '{key.Font}' are not logged.");
    }

    // Human-readable identity for diagnostics: "gid N" for OpenType, "'name'" for Type1.
    private static string DescribeKey(GlyphKey key) => key.Name is not null ? $"'{key.Name}'" : $"gid {key.Gid}";

    /// <summary>
    /// If a disk cache is configured and we haven't yet imported <paramref name="fontPath"/>'s
    /// entries this session, read every cached SDF bitmap for the font and insert it into
    /// the atlas. Each loaded glyph goes through <see cref="InsertRasterized"/> — same
    /// path a freshly rasterized one would take — so it shows up in <c>_unflushedGlyphs</c>
    /// for the next backend flush just like a runtime rasterization would. Loaded
    /// entries are NOT re-appended to disk (they're already there).
    /// </summary>
    private void EnsureFontLoadedFromDisk(string fontPath)
    {
        if (_diskCache is null) return;
        // Every glyph a draw asks for comes through here, and the same font as the call before is the
        // common case: answered by reference, without hashing the path. Remembered only once the font
        // is marked loaded, so a font that bailed below is asked again next time.
        if (ReferenceEquals(fontPath, _lastLoadedFont)) return;
        if (_diskLoadedFonts.Contains(fontPath))
        {
            _lastLoadedFont = fontPath;
            return;
        }
        // Don't commit the "loaded" guard until the cache can actually resolve this font's hash. For a
        // "mem:" subset font that means RegisterMemoryFont must have run first; if it hasn't yet (the
        // resolver registers during parse, which can race the first glyph use), bail WITHOUT marking —
        // so a later call retries once the font is registered. Previously we marked unconditionally,
        // so a single premature call permanently blocked the disk load → every glyph re-rasterized and
        // re-appended each session (the 2.7× .sdfg duplication + a needless ~1s cold rasterize pass).
        if (!_diskCache.HasHashFor(fontPath)) return;
        _diskLoadedFonts.Add(fontPath);
        _lastLoadedFont = fontPath;

        // Read + deserialize the .sdfg on a BACKGROUND thread — a large/old UI-font cache can take
        // ~100ms, and that must never block the render thread. The decoded entries come back via
        // _pendingDiskLoads and are inserted into the atlas on the render thread by
        // DrainPendingDiskLoads(). Glyphs needed before the read lands are rasterized on-demand and
        // de-duped (by key) when the batch arrives. On a synchronous host the read runs inline —
        // there is no render loop to stall, and the caller wants the cache resident immediately.
        var cache = _diskCache;
        if (_synchronousRasterize)
        {
            LoadFontEntries(cache, fontPath);
            return;
        }
        LoadFontEntriesInBackground(cache, fontPath);
    }

    // Apart from EnsureFontLoadedFromDisk, which every glyph a draw asks for comes through: a lambda that captures a
    // parameter has its closure allocated where the method BEGINS, so with the lambda in that method each call paid
    // for one, the common "same font as the call before" return included. Measured at 8% of everything a traced
    // GUI's render thread allocated while panning (2026-11-25).
    private void LoadFontEntriesInBackground(SdfGlyphDiskCache cache, string fontPath)
        => Task.Run(() => LoadFontEntries(cache, fontPath));

    private void LoadFontEntries(SdfGlyphDiskCache cache, string fontPath)
    {
        try
        {
            var entries = cache.LoadEntriesForFont(fontPath);
            if (entries.Count > 0) _pendingDiskLoads.Enqueue((fontPath, entries));
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[SdfDiskCache] async load failed for {fontPath}: {ex.Message}");
        }
    }

    // ---- Backend flush handshake -------------------------------------------------------------
    // The backend's per-frame flush loop:
    //   var any = false;
    //   for (var i = 0; i < atlas.PageCount; i++)
    //       if (atlas.TryGetDirtyRegion(i, out var r)) { /* upload rows from GetPageStaging(i) */
    //                                                    atlas.MarkPageFlushed(i); any = true; }
    //   atlas.CompleteFlush(any);
    // MaxPages is 16, so iterating every index and skip-checking is at most 16 branch tests.

    /// <summary>The page's pending upload rectangle, if any. Returns false when the page has no
    /// un-uploaded texels.</summary>
    public bool TryGetDirtyRegion(int pageIndex, out DirtyRegion region)
    {
        var page = _pages[pageIndex];
        if (page.DirtyX0 >= page.DirtyX1 || page.DirtyY0 >= page.DirtyY1)
        {
            region = default;
            return false;
        }
        region = new DirtyRegion(page.DirtyX0, page.DirtyY0, page.DirtyX1, page.DirtyY1);
        return true;
    }

    /// <summary>The page's CPU staging pixels (tightly packed <see cref="PageDimension"/>² RGBA,
    /// <see cref="BytesPerTexel"/> per texel). A read-only view over the live buffer — zero copy;
    /// consume it before returning to atlas code (an LRU recycle or evict may overwrite it).</summary>
    public ReadOnlySpan<byte> GetPageStaging(int pageIndex) => _pages[pageIndex].Staging;

    /// <summary>Reset the page's dirty rectangle after the backend uploaded it.</summary>
    public void MarkPageFlushed(int pageIndex)
    {
        var page = _pages[pageIndex];
        page.DirtyX0 = _pageDim; page.DirtyY0 = _pageDim;
        page.DirtyX1 = 0; page.DirtyY1 = 0;
    }

    /// <summary>
    /// Puts a region the backend already flushed back in line for the next flush, because the upload
    /// that carried it never ran: on a GPU backend that records uploads into a frame, a frame the driver
    /// refused or recovery discarded takes them with it. Unions into the page's dirty rectangle, clamped
    /// to the page. The staging pixels are still the truth, so uploading the region again is exact, and
    /// a region uploaded twice costs bandwidth, never correctness. A page index that no longer exists is
    /// ignored: that page is gone and there is nothing left to upload.
    /// </summary>
    public void RequeueUpload(int pageIndex, DirtyRegion region)
    {
        if ((uint)pageIndex >= (uint)_pages.Count) return;
        var page = _pages[pageIndex];
        var x0 = Math.Clamp(region.X0, 0, _pageDim);
        var y0 = Math.Clamp(region.Y0, 0, _pageDim);
        var x1 = Math.Clamp(region.X1, 0, _pageDim);
        var y1 = Math.Clamp(region.Y1, 0, _pageDim);
        if (x0 >= x1 || y0 >= y1) return;
        page.DirtyX0 = Math.Min(page.DirtyX0, x0);
        page.DirtyY0 = Math.Min(page.DirtyY0, y0);
        page.DirtyX1 = Math.Max(page.DirtyX1, x1);
        page.DirtyY1 = Math.Max(page.DirtyY1, y1);
    }

    /// <summary>Call once after the per-page flush loop. A glyph is "unflushed" until its page is
    /// uploaded; the backend flushes every dirty page in one pass, so if any page flushed, all
    /// pages are current and the unflushed set clears in one step (mirrors the pre-split
    /// <c>Flush(cmd)</c> tail exactly).</summary>
    public void CompleteFlush(bool anyPageFlushed)
    {
        if (anyPageFlushed) _unflushedGlyphs.Clear();
    }

    public void Dispose()
    {
        // Caller contract unchanged from the Vulkan-era atlas: the owning renderer ensures the GPU
        // is idle before disposing, so no OnPagesWillBeDestroyed here — backends free each page's
        // resource directly. Descending order keeps an index-mirroring backend consistent.
        for (var i = _pages.Count - 1; i >= 0; i--)
        {
            // Teardown must not throw. Dispose runs on the GPU-error recovery path, where the
            // backend may already be inconsistent with us; rethrowing there replaces the error
            // that started the recovery and kills the process mid-teardown, leaving the rest of
            // the pages leaked. Log and keep freeing.
            try
            {
                _backend?.OnPageDestroyed(i);
            }
            catch (Exception ex)
            {
                AtlasDiag.Log("sdf.dispose", $"page {i} backend teardown failed: {ex.Message}");
            }
        }
        _pages.Clear();
    }

    private GlyphInfo RasterizeGlyph(GlyphKey key)
    {
        // Only reachable for whitespace this font has no glyph for (MakeKey's fallback). With nothing
        // in hmtx to read, borrow the 'n' glyph's advance so the gap is at least the right order of
        // magnitude instead of nothing at all.
        if (key.Gid == WhitespaceGid)
        {
            var refGlyph = GetGlyph(key.Font, _rasterSize, new Rune('n'));
            return RecordBlank(key, refGlyph.AdvanceX);
        }

        // Rasterize by the resolved identity in the key (glyph id, or Type1 glyph name).
        var bitmap = RasterizeByKey(key);
        var glyphInfo = InsertRasterized(key, bitmap);
        // Persist for the next session. AppendGlyph silently skips invalid/empty bitmaps.
        _diskCache?.AppendGlyph(key.Font, key.Gid, key.Name, in bitmap);
        return glyphInfo;
    }

    /// <summary>
    /// Serial atlas-insertion path: per-page cursor placement, staging-buffer blit, _glyphs dict
    /// insert. Caller must already hold the rasterized SDF bitmap. Mutates page state (cursor,
    /// staging, dirty region) + _glyphs/_unflushedGlyphs and may append a new page
    /// — must NOT be called concurrently from multiple threads.
    /// </summary>
    private GlyphInfo InsertRasterized(GlyphKey key, MtsdfGlyphBitmap bitmap)
    {
        _lastInsertSaturated = false;
        var glyphWidth = bitmap.Width;
        var glyphHeight = bitmap.Height;

        if (glyphWidth == 0 || glyphHeight == 0)
        {
            // Returning `default` here is what made shaped text, which addresses the space by glyph
            // id, run every word together.
            // A give-up arrives as an empty bitmap with no spread, which would read exactly like a
            // miss; the atlas's own spread marks it final. It has no advance either: a text laid out by
            // MeasureGlyph keeps the place it made for the glyph.
            var advanceX = _measured.Remove(key, out var measured) ? measured.AdvanceX : bitmap.AdvanceX;
            return RecordBlank(key, advanceX, bitmap.Spread > 0f ? bitmap.Spread : SdfSpread);
        }
        // A glyph bigger than a whole page can never be placed (shouldn't happen at 64px raster).
        if (glyphWidth > _pageDim || glyphHeight > _pageDim) return default;

        var pageIdx = _activePageIdx;
        var page = _pages[pageIdx];

        // Advance to a new row if the glyph overflows the current row.
        if (page.CursorX + glyphWidth > _pageDim)
        {
            page.CursorX = 0;
            page.CursorY += page.RowHeight + 1;
            page.RowHeight = 0;
        }

        // Overflows the page → APPEND A NEW PAGE (no grow, no device drain, no re-upload of
        // existing pages). At the page cap, recycle the least-recently-used page IN PLACE (per-page
        // LRU) instead of wiping all pages — this keeps the hot on-screen working set resident, so a
        // glyph-heavy CJK doc no longer thrashes (EvictAll → refill-all → redraw busy-spin). EvictAll
        // survives only as the all-pages-hot fallback (working set > MaxPages in a single frame).
        if (page.CursorY + glyphHeight > _pageDim)
        {
            if (_pages.Count < _maxPages)
            {
                page = AllocateNewPage();   // sets _activePageIdx
                pageIdx = _activePageIdx;
            }
            else if (TryEvictLruPage(out pageIdx))
            {
                page = _pages[pageIdx];     // cursor reset + _activePageIdx set by TryEvictLruPage
            }
            else if (_refuseWhenSaturated)
            {
                // Fallback-backed tier at its cap with every page hot: refuse the insert. The key is
                // sentineled (below) so lookups HIT (Width==0 → the renderer draws its base-tier
                // fallback) instead of re-queuing a rasterize every frame, and the drains stop
                // retrying via _lastInsertSaturated. Never evict-all here: a working set larger than
                // the cap would wipe + refill the atlas EVERY frame — sustained allocation/upload
                // churn on the exact path that wedges Adreno drivers. Sentinels purge when a page
                // frees up (see TryEvictLruPage), so the tier re-engages once pressure drops.
                if (!_saturationLogged)
                {
                    _saturationLogged = true;
                    AtlasDiag.Log("sdf.pagecap", $"saturated at {_maxPages} pages glyphs={_glyphs.Count} — refusing inserts (base-tier fallback)");
                }
                _lastInsertSaturated = true;
                _glyphs[key] = RefusedSentinel;
                return default;
            }
            else
            {
                // Every page was touched within the last framesInFlight frames — nothing safe to
                // recycle. Caller treats Width=0 as not-yet-available and retries after the fallback
                // EvictAll runs next BeginFrame.
                if (!_needsEviction)
                    AtlasDiag.Log("sdf.pagecap", $"all {_maxPages} pages hot glyphs={_glyphs.Count} — evict-all fallback");
                _needsEviction = true;
                return default;
            }
        }

        // Blit 4-channel MTSDF data into this page's staging buffer (BytesPerTexel per pixel).
        var rowBytes = glyphWidth * BytesPerTexel;
        for (var row = 0; row < glyphHeight; row++)
        {
            var srcOffset = row * rowBytes;
            var dstOffset = ((page.CursorY + row) * _pageDim + page.CursorX) * BytesPerTexel;
            Buffer.BlockCopy(bitmap.Rgba, srcOffset, page.Staging, dstOffset, rowBytes);
        }

        page.DirtyX0 = Math.Min(page.DirtyX0, page.CursorX);
        page.DirtyY0 = Math.Min(page.DirtyY0, page.CursorY);
        page.DirtyX1 = Math.Max(page.DirtyX1, page.CursorX + glyphWidth);
        page.DirtyY1 = Math.Max(page.DirtyY1, page.CursorY + glyphHeight);

        _frameGlyphsInserted++;
        _frameStagedBytes += rowBytes * glyphHeight; // drives the per-frame byte budget + breadcrumb

        // U is page-local (every page shares the same width). V is the VIRTUAL y over the
        // max-pages-tall stack so the page index is recoverable from V alone (see DecodePage).
        var virtDenom = (float)(_maxPages * _pageDim);
        var glyphInfo = new GlyphInfo(
            U0: page.CursorX / (float)_pageDim,
            V0: (pageIdx * _pageDim + page.CursorY) / virtDenom,
            U1: (page.CursorX + glyphWidth) / (float)_pageDim,
            V1: (pageIdx * _pageDim + page.CursorY + glyphHeight) / virtDenom,
            Width: glyphWidth,
            Height: glyphHeight,
            AdvanceX: bitmap.AdvanceX,
            BearingX: bitmap.BearingX,
            BearingY: bitmap.BearingY,
            Spread: bitmap.Spread);

        _glyphs[key] = glyphInfo;
        _measured.Remove(key);           // the entry says the same
        _unflushedGlyphs.Add(key);
        page.Keys.Add(key);              // for O(page) eviction without scanning all of _glyphs
        page.LastUsedFrame = _frameTick; // freshly written → hot
        page.CursorX += glyphWidth + 1;
        page.RowHeight = Math.Max(page.RowHeight, glyphHeight);
        return glyphInfo;
    }

    /// <summary>
    /// Per-page LRU eviction: when all pages are full, reset the least-recently-used page IN PLACE and
    /// reuse it (keeping every other page's glyphs), rather than wiping the whole atlas. Only a page no
    /// in-flight frame can still be sampling is eligible — its LastUsedFrame must be strictly older than
    /// framesInFlight, which (because the backend's frame loop already waited that slot's fence) means
    /// its GPU work has retired, so the image bytes can be overwritten with no device wait. The stale
    /// pixels below the reset cursor are never sampled again — their glyph keys were removed from
    /// _glyphs — so there's no need to clear the page or re-upload it; new glyphs overwrite from the top.
    /// Returns false when every page is hot (genuinely &gt; MaxPages working set this frame), leaving the
    /// caller to fall back to EvictAll.
    /// </summary>
    private bool TryEvictLruPage(out int pageIdx)
    {
        pageIdx = -1;
        var oldest = long.MaxValue;
        for (var i = 0; i < _pages.Count; i++)
        {
            var lru = _pages[i].LastUsedFrame;
            if (lru >= _frameTick - _framesInFlight) continue; // hot / possibly in-flight
            if (lru < oldest) { oldest = lru; pageIdx = i; }
        }
        if (pageIdx < 0) return false;

        var page = _pages[pageIdx];
        foreach (var k in page.Keys)
        {
            _glyphs.Remove(k);
            _unflushedGlyphs.Remove(k);
        }
        AtlasDiag.Log("sdf.evictpage",
            $"recycled page {pageIdx} (dropped {page.Keys.Count} cold glyphs, {_glyphs.Count} remain)");
        page.Keys.Clear();
        page.CursorX = 0; page.CursorY = 0; page.RowHeight = 0;
        page.LastUsedFrame = _frameTick;
        page.Stamp = ++_pageStamps;
        _activePageIdx = pageIdx;
        PurgeRefusalSentinels();
        return true;
    }

    // A page just freed up — drop the saturation refusal sentinels (Spread < 0; they belong to no
    // page) so those glyphs re-attempt the tier instead of drawing base-tier-soft all session.
    // Only runs on page-recycle events, never per frame; EvictAll clears the whole dict anyway.
    private void PurgeRefusalSentinels()
    {
        if (!_saturationLogged) return; // no refusals since the last purge — skip the dict scan
        _saturationLogged = false;
        List<GlyphKey>? refused = null;
        foreach (var kv in _glyphs)
            if (kv.Value.Spread < 0f) (refused ??= new List<GlyphKey>()).Add(kv.Key);
        if (refused is null) return;
        foreach (var k in refused) _glyphs.Remove(k);
        AtlasDiag.Log("sdf.pagecap", $"purged {refused.Count} refusal sentinel(s) after page recycle");
    }

    /// <summary>
    /// Batch-warms a set of glyph keys with parallel SDF rasterization. Skips keys already
    /// in the atlas. Rasterization (the expensive part — SDF distance-field computation
    /// per glyph pixel) runs across the thread pool via <see cref="Parallel.For(int, int, Action{int, ParallelLoopState})"/>; the
    /// resulting bitmaps are then inserted into the atlas serially on the calling thread
    /// (cursor placement and the staging buffer aren't thread-safe). On architectural PDFs
    /// where a page touches 60-100 unique glyphs at ~10 ms each, this cuts prewarm time
    /// from ~700 ms serial to ~200 ms on a 4-core box.
    ///
    /// <para>Thread safety: <see cref="ManagedFontRasterizer"/> backs this via
    /// <see cref="ConcurrentDictionary{TKey,TValue}"/> for its font cache and allocates
    /// only a per-call result bitmap, so concurrent rasterization is safe.</para>
    ///
    /// <para>Whitespace glyphs go through the serial path instead. There is no distance field to
    /// compute for an outline with no ink, so rasterizing one costs nothing — whereas routing it
    /// through the background queue would leave the pen advancing by zero until the drain lands,
    /// i.e. a frame of text laid out with no gaps between its words.</para>
    /// </summary>
    public void PreRasterizeBatch(IReadOnlyList<(string Font, Rune Character, int CharCode, GlyphMapHint Hint)> keys)
    {
        if (keys.Count == 0) return;

        // Phase 0: warm the disk cache for every font referenced in this batch. Each call
        // is idempotent (single load per font per session) and bulk-inserts cached glyphs
        // into _glyphs, so Phase 1's "is it cached?" check will hit them automatically.
        if (_diskCache is not null)
        {
            string? lastFont = null;
            foreach (var (font, _, _, _) in keys)
            {
                if (ReferenceEquals(lastFont, font)) continue; // cheap consecutive-dup skip
                EnsureFontLoadedFromDisk(font);
                lastFont = font;
            }
        }

        // Phase 1: resolve each request to its identity key and claim the ones that need
        // rasterization (not cached, not whitespace, not being made already). TakeForBatch both
        // dedups within this batch AND stakes the key, so the SAME visible-glyph set re-offered next
        // frame doesn't re-rasterize what's already pending. Two requests that resolve to the same
        // glyph now collapse to one key here (the A1 dedup).
        var toRasterize = new List<GlyphKey>();
        foreach (var (font, ch, charCode, hint) in keys)
        {
            if (Rune.IsWhiteSpace(ch)) continue;            // warmed synchronously in Phase 3
            var atlasKey = MakeKey(font, ch, charCode, hint);
            if (_glyphs.ContainsKey(atlasKey)) continue;
            if (!TakeForBatch(atlasKey)) continue;
            toRasterize.Add(atlasKey);
        }

        // Phase 2 (shared with the ByGid batch): rasterize OFF the render thread.
        RasterizeClaimedBatchAsync(toRasterize);

        // Phase 3: whitespace has no ink to rasterize, so warming it synchronously is free — and it
        // avoids a frame of zero-width gaps waiting on the background drain. A handful per font.
        foreach (var (font, ch, charCode, hint) in keys)
        {
            if (Rune.IsWhiteSpace(ch)) GetGlyph(font, _rasterSize, ch, charCode: charCode, hint: hint);
        }
    }

    /// <summary>
    /// GID-direct variant of <see cref="PreRasterizeBatch"/>: batch-warms pre-resolved glyph
    /// identities (glyph id, or PostScript name for Type1) without the per-key cmap resolve.
    /// There is no whitespace phase — a GID caller passes the real space glyph id, which rasterizes
    /// to an empty bitmap once and is cached, advance and all, like any other glyph.
    /// </summary>
    public void PreRasterizeBatchByGid(IReadOnlyList<(string Font, uint Gid, string? Type1Name)> keys)
    {
        if (keys.Count == 0) return;

        // Phase 0: warm the disk cache per referenced font — same as PreRasterizeBatch.
        if (_diskCache is not null)
        {
            string? lastFont = null;
            foreach (var (font, _, _) in keys)
            {
                if (ReferenceEquals(lastFont, font)) continue; // cheap consecutive-dup skip
                EnsureFontLoadedFromDisk(font);
                lastFont = font;
            }
        }

        // Phase 1: keys arrive as resolved identities, so they map straight to atlas keys —
        // no MakeKey / ResolveGlyphIdentity. TakeForBatch dedups within the batch AND stakes the key
        // against re-offers on later frames, exactly like the codepoint batch.
        var toRasterize = new List<GlyphKey>();
        foreach (var (font, gid, name) in keys)
        {
            var atlasKey = Key(font, gid, name);
            if (_glyphs.ContainsKey(atlasKey)) continue;
            if (!TakeForBatch(atlasKey)) continue;
            toRasterize.Add(atlasKey);
        }

        RasterizeClaimedBatchAsync(toRasterize);
    }

    // Phase 2 behind both batch entries: rasterize OFF the render thread. SDF distance-field
    // computation is the ~10ms/glyph cost; running it inline here was the multi-second frame stall
    // on glyph-heavy (CJK) pages. One background task rasterizes the whole batch in parallel
    // (ManagedFontRasterizer is documented thread-safe — it only touches a ConcurrentDictionary
    // font cache + a per-call result bitmap) and enqueues each finished bitmap to
    // _pendingRasterized. The render thread inserts them bounded-per-frame in BeginFrame ->
    // DrainPendingRasterized; IsDirty stays true until the queue empties, so the loop keeps
    // redrawing and glyphs fill in progressively. Disk persistence happens at insertion time,
    // not here. Caller must have claimed every key in _rasterizeInFlight (TakeForBatch).
    // On a synchronous host the batch rasterizes inline, sequentially — there is no thread pool
    // to fan out to, and no render loop being stalled.
    private void RasterizeClaimedBatchAsync(List<GlyphKey> toRasterize)
    {
        if (toRasterize.Count == 0) return;
        var work = toRasterize;
        if (_synchronousRasterize)
        {
            foreach (var atlasKey in work)
                RasterizeClaimedKey(atlasKey);
            return;
        }
        Task.Run(() => Parallel.For(0, work.Count, i =>
        {
            var atlasKey = work[i];
            try
            {
                _pendingRasterized.Enqueue((atlasKey, RasterizeByKey(atlasKey)));
            }
            catch (Exception ex)
            {
                OnRasterizeFailed(atlasKey, ex);
            }
        }));
    }

    private void EvictAll()
    {
        AtlasDiag.Log("sdf.evict", $"wiping {_glyphs.Count} glyphs across {_pages.Count} page(s)");
        _glyphs.Clear();
        _measured.Clear();
        _saturationLogged = false; // refusal sentinels went with the dict — re-arm the episode log
        // Drop pending async rasterization too. A background task still running may enqueue a stale
        // result afterwards — harmless: DrainPendingRasterized re-checks _glyphs and the key isn't
        // claimed anymore, so at worst the glyph is re-rasterized once. Re-requested on next draw.
        _pendingRasterized.Clear();
        _rasterizeInFlight.Clear();
        // The blank entries that gave-up glyphs were recorded as went with _glyphs, so those keys are
        // about to be re-offered. Reset their attempt counters (and the once-per-font log gate) so they
        // get a fresh bound rather than giving up on sight: a "mem:" font that had not registered when
        // they last failed may well be registered by now. Bounded either way — the worst case is
        // MaxRasterizeAttempts more failures per eviction cycle, not per frame.
        _rasterizeFailures.Clear();
        _giveUpLoggedFonts.Clear();
        // Clear the disk-loaded guard too: after eviction the next use of a font should RE-LOAD its
        // cached glyphs from disk (cheap bulk read) instead of re-rasterizing each (~10ms) AND
        // re-appending them as duplicates. Leaving this set meant every eviction cycle re-rasterized
        // every glyph and grew the .sdfg file — the source of the observed 2.7× disk duplication and
        // the repeated large atlas flushes that fragment the LOH.
        _diskLoadedFonts.Clear();
        _lastLoadedFont = null;

        // Destroy every extra page (1..N-1); page 0 is reset in place. Those pages' GPU resources may
        // still be referenced by the previous frame's draws, so the backend gets one WillBeDestroyed
        // hook first — where a frames-in-flight backend (Vulkan) waits for prior in-flight frames —
        // and this is the ONLY remaining drain, firing only when all MaxPages are full (≈never).
        // Descending destroy order keeps an index-mirroring backend consistent (RemoveAt parity).
        if (_pages.Count > 1)
        {
            _backend?.OnPagesWillBeDestroyed();
            for (var i = _pages.Count - 1; i >= 1; i--)
            {
                _backend?.OnPageDestroyed(i);
                _pages.RemoveAt(i);
            }
        }

        // Reset page 0 in place: clear its staging + cursor and mark it fully dirty so the next flush
        // re-uploads the cleared pixels. Its GPU resource is already valid (no re-allocation needed).
        var p0 = _pages[0];
        p0.CursorX = 0; p0.CursorY = 0; p0.RowHeight = 0;
        p0.Keys.Clear();
        p0.LastUsedFrame = _frameTick;
        p0.Stamp = ++_pageStamps;
        Array.Clear(p0.Staging, 0, p0.Staging.Length);
        p0.DirtyX0 = 0; p0.DirtyY0 = 0;
        p0.DirtyX1 = _pageDim; p0.DirtyY1 = _pageDim;
        _activePageIdx = 0;
    }
}

/// <summary>
/// What an <see cref="SdfFontAtlas"/> keeps: pages resident, the page edge in texels, the CPU staging bytes
/// (pages times edge squared times four, held for each page's life) and the glyph entries (blanks included).
/// </summary>
public readonly record struct AtlasFootprint(int Pages, int PageDimension, long StagingBytes, int Glyphs);
