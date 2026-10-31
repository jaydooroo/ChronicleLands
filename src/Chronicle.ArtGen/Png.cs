using System.IO.Compression;

namespace Chronicle.ArtGen;

/// <summary>An RGBA canvas with a minimal PNG writer, so the art tool needs no image library.</summary>
public sealed class Canvas(int width, int height)
{
    public int Width { get; } = width;
    public int Height { get; } = height;
    public byte[] Pixels { get; } = new byte[width * height * 4];

    public void Set(int x, int y, Rgba c)
    {
        if (x < 0 || y < 0 || x >= Width || y >= Height || c.A == 0) return;
        int k = (y * Width + x) * 4;
        if (c.A == 255) { Pixels[k] = c.R; Pixels[k + 1] = c.G; Pixels[k + 2] = c.B; Pixels[k + 3] = 255; return; }
        // Alpha-over onto whatever is already there.
        float a = c.A / 255f, ia = 1 - a, da = Pixels[k + 3] / 255f;
        float outA = a + da * ia;
        Pixels[k] = (byte)((c.R * a + Pixels[k] * da * ia) / Math.Max(outA, 1e-4f));
        Pixels[k + 1] = (byte)((c.G * a + Pixels[k + 1] * da * ia) / Math.Max(outA, 1e-4f));
        Pixels[k + 2] = (byte)((c.B * a + Pixels[k + 2] * da * ia) / Math.Max(outA, 1e-4f));
        Pixels[k + 3] = (byte)(outA * 255);
    }

    public void Clear(int x, int y)
    {
        if (x < 0 || y < 0 || x >= Width || y >= Height) return;
        Array.Clear(Pixels, (y * Width + x) * 4, 4);
    }

    public Rgba Get(int x, int y)
    {
        int k = (y * Width + x) * 4;
        return new Rgba(Pixels[k], Pixels[k + 1], Pixels[k + 2], Pixels[k + 3]);
    }

    public void Fill(Rgba c)
    {
        for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++) Set(x, y, c);
    }

    /// <summary>Copies another canvas in, scaled up by an integer factor, optionally multiplying its colours by a tint.</summary>
    public void Blit(Canvas src, int dx, int dy, int scale = 1, Rgba? tint = null)
    {
        for (int y = 0; y < src.Height; y++)
            for (int x = 0; x < src.Width; x++)
            {
                var c = src.Get(x, y);
                if (c.A == 0) continue;
                if (tint is { } t) c = new Rgba((byte)(c.R * t.R / 255), (byte)(c.G * t.G / 255), (byte)(c.B * t.B / 255), c.A);
                for (int sy = 0; sy < scale; sy++)
                    for (int sx = 0; sx < scale; sx++) Set(dx + x * scale + sx, dy + y * scale + sy, c);
            }
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        using var fs = File.Create(path);
        fs.Write([137, 80, 78, 71, 13, 10, 26, 10]);
        var header = new byte[13];
        WriteBE(header, 0, Width);
        WriteBE(header, 4, Height);
        header[8] = 8; // bit depth
        header[9] = 6; // RGBA
        Chunk(fs, "IHDR", header);
        using var raw = new MemoryStream();
        using (var z = new ZLibStream(raw, CompressionLevel.SmallestSize, leaveOpen: true))
        {
            for (int y = 0; y < Height; y++)
            {
                z.WriteByte(0);
                z.Write(Pixels, y * Width * 4, Width * 4);
            }
        }
        Chunk(fs, "IDAT", raw.ToArray());
        Chunk(fs, "IEND", []);
    }

    static void WriteBE(byte[] b, int at, int v)
    {
        b[at] = (byte)(v >> 24); b[at + 1] = (byte)(v >> 16); b[at + 2] = (byte)(v >> 8); b[at + 3] = (byte)v;
    }

    static void Chunk(Stream s, string type, byte[] data)
    {
        var len = new byte[4];
        WriteBE(len, 0, data.Length);
        s.Write(len);
        var typeBytes = System.Text.Encoding.ASCII.GetBytes(type);
        s.Write(typeBytes);
        s.Write(data);
        uint crc = Crc32(typeBytes, 0xFFFFFFFF);
        crc = Crc32(data, crc) ^ 0xFFFFFFFF;
        var c = new byte[4];
        WriteBE(c, 0, (int)crc);
        s.Write(c);
    }

    static readonly uint[] CrcTable = Enumerable.Range(0, 256).Select(n =>
    {
        uint c = (uint)n;
        for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
        return c;
    }).ToArray();

    static uint Crc32(byte[] data, uint crc)
    {
        foreach (byte b in data) crc = CrcTable[(crc ^ b) & 0xFF] ^ (crc >> 8);
        return crc;
    }
}

public readonly record struct Rgba(byte R, byte G, byte B, byte A = 255)
{
    public static Rgba Hex(string hex)
    {
        hex = hex.TrimStart('#');
        byte a = hex.Length == 8 ? Convert.ToByte(hex[6..8], 16) : (byte)255;
        return new Rgba(Convert.ToByte(hex[..2], 16), Convert.ToByte(hex[2..4], 16), Convert.ToByte(hex[4..6], 16), a);
    }

    public static Rgba Grey(byte v) => new(v, v, v);

    public Rgba Scale(float f) => new((byte)Math.Clamp(R * f, 0, 255), (byte)Math.Clamp(G * f, 0, 255), (byte)Math.Clamp(B * f, 0, 255), A);
}
