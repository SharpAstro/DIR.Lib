using System.Buffers.Binary;
using System.Text;
using SharpAstro.Png;

namespace DIR.Lib.Tests;

/// <summary>
/// The pictures under <c>Fixtures/Prototype/art/</c> and the code that made them. SharpAstro.Png has no APNG writer, so
/// <see cref="Apng"/> wraps <see cref="PngWriter"/> output in acTL, fcTL and fdAT chunks. The files are committed;
/// <c>PrototypeImageTests.TheCommittedFixturesAreWhatTheGeneratorMakes</c> pins them to this code, and writes them
/// when <c>DIR_LIB_UPDATE_BASELINES=1</c>.
/// </summary>
internal static class PrototypeImageFixtures
{
    /// <summary>The folder a prototype's image sources are relative to, in the test output.</summary>
    public static readonly string Folder = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Prototype");

    /// <summary>A 64 x 32 drawing: a blue field with a white disc, so its aspect ratio is 2:1.</summary>
    public const string SvgText =
        "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"64\" height=\"32\" viewBox=\"0 0 64 32\">" +
        "<rect width=\"64\" height=\"32\" fill=\"#3060c0\"/><circle cx=\"32\" cy=\"16\" r=\"10\" fill=\"#ffffff\"/></svg>";

    /// <summary>A 48 x 24 bitmap: green left half, orange right half, a transparent 4 x 4 corner.</summary>
    public static byte[] StillPng()
    {
        const int w = 48, h = 24;
        var rgba = new byte[w * h * 4];
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
            {
                var i = (y * w + x) * 4;
                var left = x < w / 2;
                rgba[i] = left ? (byte)0 : (byte)240;
                rgba[i + 1] = left ? (byte)160 : (byte)140;
                rgba[i + 2] = left ? (byte)80 : (byte)0;
                rgba[i + 3] = x < 4 && y < 4 ? (byte)0 : (byte)255;
            }
        return PngWriter.Encode(rgba, w, h);
    }

    /// <summary>A 32 x 16 animation of three frames, solid red, green and blue, 100 ms each, looping for ever.</summary>
    public static byte[] AnimatedPng() => Apng(32, 16,
        [Solid(32, 16, 255, 0, 0), Solid(32, 16, 0, 255, 0), Solid(32, 16, 0, 0, 255)]);

    public static byte[] Solid(int w, int h, byte r, byte g, byte b)
    {
        var rgba = new byte[w * h * 4];
        for (var i = 0; i < rgba.Length; i += 4) { rgba[i] = r; rgba[i + 1] = g; rgba[i + 2] = b; rgba[i + 3] = 255; }
        return rgba;
    }

    /// <summary>An APNG of full-canvas frames: the first frame's IDAT is the default image, the rest are fdAT.</summary>
    public static byte[] Apng(int w, int h, IReadOnlyList<byte[]> frames, uint plays = 0)
    {
        var first = PngWriter.Encode(frames[0], w, h);
        var output = new MemoryStream();
        output.Write(first.AsSpan(0, 8)); // signature
        output.Write(first.AsSpan(8, 12 + 13)); // IHDR
        var actl = new byte[8];
        BinaryPrimitives.WriteUInt32BigEndian(actl, (uint)frames.Count);
        BinaryPrimitives.WriteUInt32BigEndian(actl.AsSpan(4), plays);
        Chunk(output, "acTL", actl);
        var seq = 0u;
        for (var f = 0; f < frames.Count; f++)
        {
            Chunk(output, "fcTL", FrameControl(seq++, w, h));
            var idat = IdatPayload(f == 0 ? first : PngWriter.Encode(frames[f], w, h));
            if (f == 0) Chunk(output, "IDAT", idat);
            else
            {
                var fdat = new byte[4 + idat.Length];
                BinaryPrimitives.WriteUInt32BigEndian(fdat, seq++);
                idat.CopyTo(fdat, 4);
                Chunk(output, "fdAT", fdat);
            }
        }
        Chunk(output, "IEND", []);
        return output.ToArray();
    }

    private static byte[] FrameControl(uint seq, int w, int h)
    {
        var d = new byte[26];
        BinaryPrimitives.WriteUInt32BigEndian(d, seq);
        BinaryPrimitives.WriteUInt32BigEndian(d.AsSpan(4), (uint)w);
        BinaryPrimitives.WriteUInt32BigEndian(d.AsSpan(8), (uint)h);
        // x and y offsets stay 0; delay 1/10 s; dispose NONE (0), blend SOURCE (0).
        BinaryPrimitives.WriteUInt16BigEndian(d.AsSpan(20), 1);
        BinaryPrimitives.WriteUInt16BigEndian(d.AsSpan(22), 10);
        return d;
    }

    // Every IDAT payload of a PNG, joined: the one zlib stream that holds the image.
    private static byte[] IdatPayload(byte[] png)
    {
        var joined = new MemoryStream();
        var pos = 8;
        while (pos + 8 <= png.Length)
        {
            var length = (int)BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(pos));
            if (Encoding.ASCII.GetString(png, pos + 4, 4) == "IDAT") joined.Write(png, pos + 8, length);
            pos += 12 + length;
        }
        return joined.ToArray();
    }

    private static void Chunk(Stream s, string type, byte[] data)
    {
        var header = new byte[8];
        BinaryPrimitives.WriteUInt32BigEndian(header, (uint)data.Length);
        Encoding.ASCII.GetBytes(type, header.AsSpan(4));
        s.Write(header);
        s.Write(data);
        var crc = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(crc, Crc32(header.AsSpan(4), data));
        s.Write(crc);
    }

    private static readonly uint[] CrcTable = MakeTable();

    private static uint[] MakeTable()
    {
        var t = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            var c = n;
            for (var k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            t[n] = c;
        }
        return t;
    }

    private static uint Crc32(ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
    {
        var c = 0xFFFFFFFFu;
        foreach (var b in type) c = CrcTable[(c ^ b) & 0xFF] ^ (c >> 8);
        foreach (var b in data) c = CrcTable[(c ^ b) & 0xFF] ^ (c >> 8);
        return c ^ 0xFFFFFFFFu;
    }
}
