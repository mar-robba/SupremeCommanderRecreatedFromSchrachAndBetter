using System.Buffers.Binary;
using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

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
        var packed = new MemoryStream(file.Length);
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
                if (width <= 0 || height <= 0 || (long)width * height > Array.MaxLength / 4) throw new InvalidDataException($"a size of {width}x{height}");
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
        byte[] pixels = channels == 4 ? picture.Rgba : new byte[checked(stride * height)];
        ReadOnlySpan<byte> above = new byte[stride];
        packed.Position = 0;
        using var rows = new ZLibStream(packed, CompressionMode.Decompress);
        for (int y = 0; y < height; y++)
        {
            var row = pixels.AsSpan(y * stride, stride);
            int filter = rows.ReadByte();
            if (filter < 0 || rows.ReadAtLeast(row, stride, throwOnEndOfStream: false) < stride) throw new InvalidDataException($"only {y} of {height} rows");
            switch (filter)
            {
                case 0: break;
                case 1: Unfilter<Left>(row, above, channels); break;
                case 2: Unfilter<Up>(row, above, channels); break;
                case 3: Unfilter<Middle>(row, above, channels); break;
                case 4: Unfilter<Nearest>(row, above, channels); break;
                default: throw new InvalidDataException($"row filter {filter}");
            }
            above = row;
        }
        if (rows.ReadByte() >= 0) throw new InvalidDataException("more rows than its height"); // reading to the end checks the sum of the pixels
        if (channels < 4) Widen(pixels, channels, picture.Pixels);
        return picture;
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static void Widen(ReadOnlySpan<byte> from, int channels, Span<Colour> to)
    {
        for (int k = 0, i = 0; k < to.Length; k++, i += channels)
            to[k] = channels switch
            {
                1 => new Colour(from[i], from[i], from[i]),
                2 => new Colour(from[i], from[i], from[i], from[i + 1]),
                _ => new Colour(from[i], from[i + 1], from[i + 2]),
            };
    }

    // ---- the filters: a row holds what is left of each byte after a guess made of the pixel before it (left), the one above (up) and the
    // one before that (corner). One loop to take the guess away, one to give it back; the compiler makes one of each for every guess.
    // AggressiveOptimization: they are at full speed at the first call, a start of the game and a screenshot have no second one.

    private interface IGuess { static abstract Vector128<byte> Of(Vector128<byte> left, Vector128<byte> up, Vector128<byte> corner); }

    private readonly struct Nothing : IGuess
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vector128<byte> Of(Vector128<byte> left, Vector128<byte> up, Vector128<byte> corner) => default;
    }

    private readonly struct Left : IGuess
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vector128<byte> Of(Vector128<byte> left, Vector128<byte> up, Vector128<byte> corner) => left;
    }

    private readonly struct Up : IGuess
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vector128<byte> Of(Vector128<byte> left, Vector128<byte> up, Vector128<byte> corner) => up;
    }

    /// <summary>(left + up) / 2, rounded down, without a ninth bit.</summary>
    private readonly struct Middle : IGuess
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vector128<byte> Of(Vector128<byte> left, Vector128<byte> up, Vector128<byte> corner) => (left & up) + ((left ^ up) >>> 1);
    }

    /// <summary>
    /// Paeth's: of left, up and corner the one nearest to left + up - corner, in this order when equal. In bytes: when corner lies between
    /// left and up its distance is the difference of the other two, else it is never the nearest.
    /// </summary>
    private readonly struct Nearest : IGuess
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vector128<byte> Of(Vector128<byte> left, Vector128<byte> up, Vector128<byte> corner)
        {
            var byLeft = Vector128.Max(up, corner) - Vector128.Min(up, corner);
            var byUp = Vector128.Max(left, corner) - Vector128.Min(left, corner);
            var between = Vector128.Equals(Vector128.Max(left, corner), left) ^ Vector128.Equals(Vector128.Max(up, corner), up);
            var byCorner = (Vector128.Max(byLeft, byUp) - Vector128.Min(byLeft, byUp)) | ~between;
            var least = Vector128.Min(byLeft, Vector128.Min(byUp, byCorner));
            return Vector128.ConditionalSelect(Vector128.Equals(byLeft, least), left,
                Vector128.ConditionalSelect(Vector128.Equals(byUp, least), up, corner));
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static void Unfilter<TGuess>(Span<byte> row, ReadOnlySpan<byte> above, int channels) where TGuess : IGuess
    {
        Vector128<byte> left = default, corner = default;
        for (int i = 0; i < row.Length; i += channels)
        {
            var up = Take(above[i..], channels);
            left = Take(row[i..], channels) + TGuess.Of(left, up, corner);
            corner = up;
            uint pixel = left.AsUInt32().ToScalar();
            if (channels == 4) BinaryPrimitives.WriteUInt32LittleEndian(row[i..], pixel);
            else for (int k = 0; k < channels; k++) row[i + k] = (byte)(pixel >> (8 * k));
        }
    }

    /// <summary>The first <paramref name="count"/> bytes, 1 to 4 or 16; the others are 0.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<byte> Take(ReadOnlySpan<byte> from, int count)
    {
        if (count == 16) return Vector128.Create(from);
        if (count == 4) return Vector128.CreateScalar(BinaryPrimitives.ReadUInt32LittleEndian(from)).AsByte();
        uint pixel = 0;
        for (int k = 0; k < count; k++) pixel |= (uint)from[k] << (8 * k);
        return Vector128.CreateScalar(pixel).AsByte();
    }

    /// <summary>
    /// Writes the row, filtered, from <paramref name="to"/>[1] on and gives the sum of its bytes, each as far from 0 as it is. The rows of the
    /// picture begin at byte 4, behind an empty pixel.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static uint Filter<TGuess>(ReadOnlySpan<byte> row, ReadOnlySpan<byte> above, Span<byte> to) where TGuess : IGuess
    {
        var sum = Vector128<uint>.Zero;
        for (int i = 0, step; i < row.Length - 4; i += step)
        {
            step = row.Length - 4 - i >= 16 ? 16 : 4;
            var rest = Take(row[(i + 4)..], step) - TGuess.Of(Take(row[i..], step), Take(above[(i + 4)..], step), Take(above[i..], step));
            if (step == 16) rest.CopyTo(to[(i + 1)..]);
            else BinaryPrimitives.WriteUInt32LittleEndian(to[(i + 1)..], rest.AsUInt32().ToScalar());
            var (low, high) = Vector128.Widen(Vector128.Min(rest, -rest));
            var (first, second) = Vector128.Widen(low + high);
            sum += first + second;
        }
        return Vector128.Sum(sum);
    }

    /// <summary>
    /// RGBA, 8 bits. Each row takes the filter whose bytes are the smallest, the usual rule for a small file. Packed at zlib's fastest level: of
    /// a screenshot of 1280x720 the usual level takes 300 ms instead of 37 and gives a file 16 % smaller.
    /// </summary>
    public static byte[] Write(Picture picture)
    {
        int stride = picture.Width * 4;
        var packed = new MemoryStream();
        using (var rows = new ZLibStream(packed, CompressionLevel.Fastest, leaveOpen: true))
        {
            byte[] line = new byte[stride + 1], best = new byte[stride + 1], row = new byte[stride + 4], above = new byte[stride + 4];
            for (int y = 0; y < picture.Height; y++)
            {
                picture.Rgba.AsSpan(y * stride, stride).CopyTo(row.AsSpan(4));
                uint least = uint.MaxValue;
                for (byte filter = 0; filter <= 4; filter++)
                {
                    line[0] = filter;
                    uint sum = filter switch
                    {
                        0 => Filter<Nothing>(row, above, line),
                        1 => Filter<Left>(row, above, line),
                        2 => Filter<Up>(row, above, line),
                        3 => Filter<Middle>(row, above, line),
                        _ => Filter<Nearest>(row, above, line),
                    };
                    if (sum < least) (least, line, best) = (sum, best, line);
                }
                rows.Write(best);
                (row, above) = (above, row);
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

    /// <summary>Eight bytes at a time: table k holds what a byte does to the sum k bytes later.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static uint Crc(ReadOnlySpan<byte> data)
    {
        uint crc = uint.MaxValue;
        ReadOnlySpan<uint> t = s_crc;
        for (; data.Length >= 8; data = data[8..])
        {
            uint a = crc ^ BinaryPrimitives.ReadUInt32LittleEndian(data), b = BinaryPrimitives.ReadUInt32LittleEndian(data[4..]);
            crc = t[0x700 + (byte)a] ^ t[0x600 + (byte)(a >> 8)] ^ t[0x500 + (byte)(a >> 16)] ^ t[0x400 + (int)(a >> 24)]
                ^ t[0x300 + (byte)b] ^ t[0x200 + (byte)(b >> 8)] ^ t[0x100 + (byte)(b >> 16)] ^ t[(int)(b >> 24)];
        }
        foreach (byte b in data) crc = t[(byte)(crc ^ b)] ^ (crc >> 8);
        return ~crc;
    }

    private static uint[] MakeCrcTable()
    {
        var table = new uint[8 * 256];
        for (uint i = 0; i < table.Length; i++)
        {
            uint c = i < 256 ? i : table[i - 256];
            if (i >= 256) c = table[(byte)c] ^ (c >> 8);
            else for (int bit = 0; bit < 8; bit++) c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
            table[i] = c;
        }
        return table;
    }
}
