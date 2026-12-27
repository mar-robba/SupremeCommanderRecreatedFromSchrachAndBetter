// TrueTypeFont.cs, GlyphCoverage.cs and GlyphDistance.cs are C# ports of the parts of stb_truetype.h v1.26 that the game needs
// (TrueType outlines, coverage and distance-field pictures of a glyph). The order of every float operation is stb's: the
// letters are the same to the byte as with raylib, which contains stb_truetype. A change here changes the letters.
//
// stb_truetype.h - public domain, authored from 2009-2021 by Sean Barrett / RAD Game Tools. Its licence, alternative A:
// MIT License, Copyright (c) 2017 Sean Barrett
// Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation
// files (the "Software"), to deal in the Software without restriction, including without limitation the rights to use, copy,
// modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the
// Software is furnished to do so, subject to the following conditions: The above copyright notice and this permission notice
// shall be included in all copies or substantial portions of the Software. THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY
// OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR
// PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
// LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR
// THE USE OR OTHER DEALINGS IN THE SOFTWARE.
using System.Buffers.Binary;

namespace Rts.Platform.Media;

/// <summary>One step of a glyph's outline in font units: where the pen goes, and the control point if it goes there in a curve.</summary>
internal record struct OutlineStep(OutlineKind Kind, short X, short Y, short Cx = 0, short Cy = 0);

internal enum OutlineKind : byte { Move, Line, Curve }

/// <summary>
/// A TrueType font file (outlines in the <c>glyf</c> table; the PostScript outlines of some .otf files are refused): which glyph
/// a character has, how far the pen moves after it, its outline. <see cref="FontAtlas"/> makes the pictures.
/// </summary>
public sealed class TrueTypeFont
{
    private readonly byte[] _data;
    private readonly int _loca, _head, _glyf, _hhea, _hmtx, _glyphs, _map;

    /// <summary>Null when the bytes are not a font this reader knows.</summary>
    public static TrueTypeFont? Load(byte[] file)
    {
        try
        {
            var font = new TrueTypeFont(file);
            return font._map != 0 && font._head != 0 && font._hhea != 0 && font._hmtx != 0 && font._glyf != 0 && font._loca != 0 ? font : null;
        }
        catch (Exception e) when (e is ArgumentOutOfRangeException or IndexOutOfRangeException) { return null; } // a table outside the file
    }

    private TrueTypeFont(byte[] file)
    {
        _data = file;
        int cmap = Table("cmap"), maxp = Table("maxp");
        (_loca, _head, _glyf, _hhea, _hmtx) = (Table("loca"), Table("head"), Table("glyf"), Table("hhea"), Table("hmtx"));
        _glyphs = maxp != 0 ? U16(maxp + 4) : 0xffff;
        for (int i = 0, n = cmap != 0 ? U16(cmap + 2) : 0; i < n; i++)
        {
            int record = cmap + 4 + 8 * i, platform = U16(record), encoding = U16(record + 2);
            if (platform == 0 || platform == 3 && encoding is 1 or 10) _map = cmap + I32(record + 4); // Unicode; the last one wins
        }
    }

    private int U16(int at) => BinaryPrimitives.ReadUInt16BigEndian(_data.AsSpan(at));
    private short I16(int at) => BinaryPrimitives.ReadInt16BigEndian(_data.AsSpan(at));
    private int I32(int at) => BinaryPrimitives.ReadInt32BigEndian(_data.AsSpan(at));

    private int Table(string tag)
    {
        for (int i = 0, n = U16(4); i < n; i++)
        {
            int record = 12 + 16 * i;
            if (_data[record] == tag[0] && _data[record + 1] == tag[1] && _data[record + 2] == tag[2] && _data[record + 3] == tag[3]) return I32(record + 8);
        }
        return 0;
    }

    /// <summary>Font units to pixels, for a line (ascent to descent) this many pixels high.</summary>
    public float ScaleForHeight(float pixels) => pixels / (I16(_hhea + 4) - I16(_hhea + 6));

    /// <summary>From the top of the line to the baseline, in font units.</summary>
    public int Ascent => I16(_hhea + 4);

    /// <summary>How far the pen moves after the glyph, in font units.</summary>
    public int Advance(int glyph) => I16(_hmtx + 4 * Math.Min(glyph, U16(_hhea + 34) - 1));

    /// <summary>The glyph of a Unicode character, 0 = the font does not have it.</summary>
    public int GlyphOf(int codepoint)
    {
        switch (U16(_map))
        {
            case 0:
                return codepoint < U16(_map + 2) - 6 ? _data[_map + 6 + codepoint] : 0;
            case 6:
                int first = U16(_map + 6);
                return codepoint >= first && codepoint < first + U16(_map + 8) ? U16(_map + 10 + (codepoint - first) * 2) : 0;
            case 4:
                if (codepoint > 0xffff) return 0;
                int segments = U16(_map + 6) >> 1, ends = _map + 14, lo = 0, hi = segments - 1;
                while (lo < hi) // the first segment that ends at the character or after it
                {
                    int mid = (lo + hi) >> 1;
                    if (codepoint > U16(ends + 2 * mid)) lo = mid + 1;
                    else hi = mid;
                }
                int start = U16(ends + segments * 2 + 2 + 2 * lo);
                if (codepoint < start || codepoint > U16(ends + 2 * lo)) return 0;
                int offsetAt = ends + segments * 6 + 2 + 2 * lo, offset = U16(offsetAt);
                return offset == 0 ? (ushort)(codepoint + I16(ends + segments * 4 + 2 + 2 * lo)) : U16(offsetAt + offset + (codepoint - start) * 2);
            case 12:
                for (int low = 0, high = I32(_map + 12); low < high;)
                {
                    int mid = low + ((high - low) >> 1), group = _map + 16 + mid * 12;
                    if (codepoint < I32(group)) high = mid;
                    else if (codepoint > I32(group + 4)) low = mid + 1;
                    else return I32(group + 8) + codepoint - I32(group);
                }
                return 0;
            default:
                return 0;
        }
    }

    private int GlyphAt(int glyph)
    {
        if (glyph >= _glyphs) return -1;
        bool wide = U16(_head + 50) != 0;
        int from = wide ? I32(_loca + glyph * 4) : U16(_loca + glyph * 2) * 2, to = wide ? I32(_loca + glyph * 4 + 4) : U16(_loca + glyph * 2 + 2) * 2;
        return from == to ? -1 : _glyf + from; // an empty glyph (a space) has no data
    }

    /// <summary>The pixels a glyph touches when its origin is at (0, 0) and y goes down; all zero for an empty glyph.</summary>
    internal (int X0, int Y0, int X1, int Y1) PixelBox(int glyph, float scale)
    {
        int g = GlyphAt(glyph);
        if (g < 0) return default;
        return ((int)MathF.Floor(I16(g + 2) * scale), (int)MathF.Floor(-I16(g + 8) * scale),
            (int)MathF.Ceiling(I16(g + 6) * scale), (int)MathF.Ceiling(-I16(g + 4) * scale));
    }

    internal List<OutlineStep> Outline(int glyph)
    {
        var steps = new List<OutlineStep>();
        int g = GlyphAt(glyph);
        if (g < 0) return steps;
        int contours = I16(g);
        if (contours > 0) Simple(steps, g + 10, contours);
        else if (contours < 0) Compound(steps, g + 10);
        return steps;
    }

    private void Simple(List<OutlineStep> steps, int ends, int contours)
    {
        int at = ends + contours * 2 + 2 + U16(ends + contours * 2), n = 1 + U16(ends + contours * 2 - 2);
        var flags = new byte[n];
        for (int i = 0, repeat = 0; i < n; i++)
        {
            if (repeat > 0) { repeat--; flags[i] = flags[i - 1]; continue; }
            flags[i] = _data[at++];
            if ((flags[i] & 8) != 0) repeat = _data[at++];
        }
        short[] xs = Coordinates(flags, ref at, 2, 16), ys = Coordinates(flags, ref at, 4, 32);

        // Two control points in a row have a point of the outline half way between them that the file leaves out.
        int sx = 0, sy = 0, cx = 0, cy = 0, scx = 0, scy = 0, contour = 0, next = 0;
        bool wasOff = false, startOff = false;
        void Curve(int x, int y, int kx, int ky) => steps.Add(new(OutlineKind.Curve, (short)x, (short)y, (short)kx, (short)ky));
        void Close()
        {
            if (startOff)
            {
                if (wasOff) Curve((cx + scx) >> 1, (cy + scy) >> 1, cx, cy);
                Curve(sx, sy, scx, scy);
            }
            else if (wasOff) Curve(sx, sy, cx, cy);
            else steps.Add(new(OutlineKind.Line, (short)sx, (short)sy));
        }
        for (int i = 0; i < n; i++)
        {
            int x = xs[i], y = ys[i];
            bool on = (flags[i] & 1) != 0;
            if (next == i)
            {
                if (i != 0) Close();
                startOff = !on;
                (sx, sy) = (x, y);
                if (startOff)
                {
                    (scx, scy) = (x, y);
                    if ((flags[i + 1] & 1) == 0) (sx, sy) = ((x + xs[i + 1]) >> 1, (y + ys[i + 1]) >> 1);
                    else { (sx, sy) = (xs[i + 1], ys[i + 1]); i++; }
                }
                steps.Add(new(OutlineKind.Move, (short)sx, (short)sy));
                wasOff = false;
                next = 1 + U16(ends + contour++ * 2);
            }
            else if (!on)
            {
                if (wasOff) Curve((cx + x) >> 1, (cy + y) >> 1, cx, cy);
                (cx, cy, wasOff) = (x, y, true);
            }
            else
            {
                if (wasOff) Curve(x, y, cx, cy);
                else steps.Add(new(OutlineKind.Line, (short)x, (short)y));
                wasOff = false;
            }
        }
        Close();
    }

    private short[] Coordinates(byte[] flags, ref int at, int oneByte, int sameOrPositive)
    {
        var values = new short[flags.Length];
        int v = 0;
        for (int i = 0; i < flags.Length; i++)
        {
            bool bit = (flags[i] & sameOrPositive) != 0;
            if ((flags[i] & oneByte) != 0) v += bit ? _data[at++] : -_data[at++];
            else if (!bit) { v += I16(at); at += 2; }
            values[i] = (short)v;
        }
        return values;
    }

    /// <summary>A letter made of others, each moved and scaled (é = e + the accent).</summary>
    private void Compound(List<OutlineStep> steps, int at)
    {
        for (int flags = 32; (flags & 32) != 0;)
        {
            flags = U16(at);
            int part = U16(at + 2);
            at += 4;
            float a = 1, b = 0, c = 0, d = 1, e, f;
            if ((flags & 1) != 0) { (e, f) = (I16(at), I16(at + 2)); at += 4; }
            else { (e, f) = ((sbyte)_data[at], (sbyte)_data[at + 1]); at += 2; }
            if ((flags & 2) == 0) e = f = 0; // placed by matching two points: old and rare, stb does not know it either
            float Factor() { float v = I16(at) / 16384.0f; at += 2; return v; }
            if ((flags & 8) != 0) a = d = Factor();
            else if ((flags & 64) != 0) (a, d) = (Factor(), Factor());
            else if ((flags & 128) != 0) (a, b, c, d) = (Factor(), Factor(), Factor(), Factor());
            float m = (float)Math.Sqrt(a * a + b * b), n = (float)Math.Sqrt(c * c + d * d);
            foreach (var s in Outline(part))
                steps.Add(new(s.Kind, (short)(a * s.X + c * s.Y + e * m), (short)(b * s.X + d * s.Y + f * n),
                    (short)(a * s.Cx + c * s.Cy + e * m), (short)(b * s.Cx + d * s.Cy + f * n)));
        }
    }
}
