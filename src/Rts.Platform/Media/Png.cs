using System.Buffers.Binary;
using System.IO.Compression;

namespace Rts.Platform.Media;

/// <summary>
/// (VK1) PNG files. Reads 8 bits per channel, not interlaced, grey / grey + alpha / RGB / RGBA; anything else, and any damage (lengths,
/// check sums, missing rows), is an <see cref="InvalidDataException"/> that says why, never a wrong picture. Writes RGBA.
/// </summary>
public static class Png
{
    private static ReadOnlySpan<byte> Signature => [0x89, (byte)'P', (byte)'N', (byte)'G', 13, 10, 26, 10];
    private static readonly uint[] s_crc = MakeCrcTable();

    public static Picture Load(string path)
    {
        try { return Read(File.ReadAllBytes(path)); }
        catch (InvalidDataException e) { throw new InvalidDataException($"{path}: {e.Message}", e); }
    }

    public static void Save(Picture picture, string path) => File.WriteAllBytes(path, Write(picture));

    /// <summary><see cref="Load"/> for a picture the game can do without: null = no file, or one that cannot be read.</summary>
    public static Picture? TryLoad(string path)
    {
        try { return Load(path); }
        catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary><see cref="Save"/>; false = not written (no such folder, no right to, disk full).</summary>
    public static bool TrySave(Picture picture, string path)
    {
        try { Save(picture, path); return true; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    public static Picture Read(ReadOnlySpan<byte> file)
    {
        if (!file.StartsWith(Signature)) throw new InvalidDataException("not a PNG file");
        int width = 0, height = 0, channels = 0;
        var packed = new MemoryStream();
        for (int at = Signature.Length; ;)
        {
            if (file.Length - at < 12) throw new InvalidDataException("the file ends too early");
            uint length = BinaryPrimitives.ReadUInt32BigEndian(file[at..]);
            if (length > file.Length - at - 12) throw new InvalidDataException("the file ends too early");
            var type = file.Slice(at + 4, 4);
            var data = file.Slice(at + 8, (int)length);
            if (Crc(file.Slice(at + 4, (int)length + 4)) != BinaryPrimitives.ReadUInt32BigEndian(file[(at + 8 + (int)length)..]))
                throw new InvalidDataException("a check sum is wrong");
            at += 12 + (int)length;
            if (type.SequenceEqual("IHDR"u8))
            {
                if (length != 13) throw new InvalidDataException("the header is wrong");
                (width, height) = (BinaryPrimitives.ReadInt32BigEndian(data), BinaryPrimitives.ReadInt32BigEndian(data[4..]));
                channels = data[9] switch { 0 => 1, 2 => 3, 4 => 2, 6 => 4, _ => 0 };
                if (width <= 0 || height <= 0 || 4L * width * height > Array.MaxLength) throw new InvalidDataException($"a size of {width}x{height}");
                if (data[8] != 8 || channels == 0 || data[12] != 0)
                    throw new InvalidDataException($"{data[8]} bits, colour type {data[9]}, interlace {data[12]}: only 8 bits, grey or RGB with or without alpha, not interlaced");
            }
            else if (channels == 0) throw new InvalidDataException("the header is missing");
            else if (type.SequenceEqual("tRNS"u8)) throw new InvalidDataException("a transparent colour (tRNS) is not read");
            else if (type.SequenceEqual("IDAT"u8)) packed.Write(data);
            else if (type.SequenceEqual("IEND"u8)) break;
        }

        var picture = new Picture(width, height);
        int stride = width * channels;
        byte[] row = new byte[stride + 1], above = new byte[stride + 1]; // the filter's number, then the bytes
        packed.Position = 0;
        using var rows = new ZLibStream(packed, CompressionMode.Decompress);
        for (int y = 0; y < height; y++)
        {
            try { rows.ReadExactly(row); }
            catch (EndOfStreamException) { throw new InvalidDataException($"only {y} of {height} rows"); }
            Unfilter(row, above, channels);
            var to = picture.Row(y);
            for (int x = 0, i = 1; x < width; x++, i += channels)
                to[x] = channels switch
                {
                    1 => new Colour(row[i], row[i], row[i]),
                    2 => new Colour(row[i], row[i], row[i], row[i + 1]),
                    3 => new Colour(row[i], row[i + 1], row[i + 2]),
                    _ => new Colour(row[i], row[i + 1], row[i + 2], row[i + 3]),
                };
            (row, above) = (above, row);
        }
        if (rows.ReadByte() >= 0) throw new InvalidDataException("more rows than its height"); // reading to the end checks the sum of the pixels
        return picture;
    }

    private static void Unfilter(byte[] row, byte[] above, int channels)
    {
        int filter = row[0];
        if (filter > 4) throw new InvalidDataException($"row filter {filter}");
        for (int i = 1; i < row.Length; i++)
        {
            int left = i > channels ? row[i - channels] : 0, corner = i > channels ? above[i - channels] : 0;
            row[i] += (byte)Predict(filter, left, above[i], corner);
        }
    }

    private static int Predict(int filter, int left, int up, int corner)
    {
        switch (filter)
        {
            case 0: return 0;
            case 1: return left;
            case 2: return up;
            case 3: return (left + up) / 2;
            default:
                int byLeft = Math.Abs(up - corner), byUp = Math.Abs(left - corner), byCorner = Math.Abs(left + up - 2 * corner);
                return byLeft <= byUp && byLeft <= byCorner ? left : byUp <= byCorner ? up : corner;
        }
    }

    /// <summary>RGBA, 8 bits. Each row takes the filter whose bytes are the smallest, the usual rule for a small file.</summary>
    public static byte[] Write(Picture picture)
    {
        int stride = picture.Width * 4;
        var packed = new MemoryStream();
        using (var rows = new ZLibStream(packed, CompressionLevel.Optimal, leaveOpen: true))
        {
            byte[] line = new byte[stride + 1], best = new byte[stride + 1];
            var above = new byte[stride];
            for (int y = 0; y < picture.Height; y++)
            {
                var row = picture.Rgba.AsSpan(y * stride, stride);
                long least = long.MaxValue;
                for (int filter = 0; filter <= 4; filter++)
                {
                    line[0] = (byte)filter;
                    long sum = 0;
                    for (int i = 0; i < stride; i++)
                    {
                        int left = i >= 4 ? row[i - 4] : 0, corner = i >= 4 ? above[i - 4] : 0;
                        byte v = (byte)(row[i] - Predict(filter, left, above[i], corner));
                        line[i + 1] = v;
                        sum += Math.Abs((int)(sbyte)v);
                    }
                    if (sum < least) (least, line, best) = (sum, best, line);
                }
                rows.Write(best);
                row.CopyTo(above);
            }
        }

        var file = new MemoryStream();
        file.Write(Signature);
        Span<byte> header = stackalloc byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, picture.Width);
        BinaryPrimitives.WriteInt32BigEndian(header[4..], picture.Height);
        (header[8], header[9]) = (8, 6);
        WriteChunk(file, "IHDR"u8, header);
        WriteChunk(file, "IDAT"u8, packed.GetBuffer().AsSpan(0, (int)packed.Length));
        WriteChunk(file, "IEND"u8, []);
        return file.ToArray();
    }

    private static void WriteChunk(MemoryStream file, ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
    {
        Span<byte> number = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
        file.Write(number);
        int from = (int)file.Length;
        file.Write(type);
        file.Write(data);
        BinaryPrimitives.WriteUInt32BigEndian(number, Crc(file.GetBuffer().AsSpan(from, (int)file.Length - from)));
        file.Write(number);
    }

    private static uint Crc(ReadOnlySpan<byte> data)
    {
        uint crc = uint.MaxValue;
        foreach (byte b in data) crc = s_crc[(byte)(crc ^ b)] ^ (crc >> 8);
        return ~crc;
    }

    private static uint[] MakeCrcTable()
    {
        var table = new uint[256];
        for (uint i = 0; i < 256; i++)
        {
            uint c = i;
            for (int bit = 0; bit < 8; bit++) c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
            table[i] = c;
        }
        return table;
    }
}
