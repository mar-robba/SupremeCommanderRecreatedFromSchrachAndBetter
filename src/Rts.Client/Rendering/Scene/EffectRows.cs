using System.Numerics;
using System.Runtime.InteropServices;
using Rts.Platform;

namespace Rts.Client.Rendering.Scene;

/// <summary>One quad of the effects as the card reads it (<c>effects.glsl</c>, the same fields): 48 bytes.</summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct EffectRow
{
    /// <summary>The centre; of a streak its head.</summary>
    public Vector3 Pos;
    /// <summary>Side of the square; of a streak its width.</summary>
    public float Size;
    /// <summary>Of a streak: the way it flies, length 1. Of a net: x = how far it lies over the ground.</summary>
    public Vector3 Dir;
    /// <summary>Of a streak: head to tail. Of what lies flat and of a net: cells along a side.</summary>
    public float Stretch; // "length" is a word of GLSL
    /// <summary><see cref="PShape"/> | mode &lt;&lt; 8 | <see cref="AddsLight"/>.</summary>
    public uint Kind;
    public float Seed;
    public float Rot;
    public Colour Col;

    /// <summary>A mode after those of <see cref="PMode"/>: a square laid over the ground as a net of cells.</summary>
    public const uint Net = 3;
    /// <summary>Of a book (<see cref="PShape.Book"/>): from this bit on which one of the atlas (3 bits), then the bit of a mirrored page. What else a page needs
    /// stands where its mode leaves room: the page (0..1 of the book) in <see cref="Stretch"/>, along a way in <see cref="Rot"/>; its heat in <see cref="Seed"/>;
    /// the colour of that heat, when it is not a fire's, in <see cref="Dir"/> (only of a page that faces the camera).</summary>
    public const int BookShift = 17;
    public const uint Mirrored = 1u << 20;
    /// <summary>The row adds its light to the picture; without it the row covers what lies behind.</summary>
    public const uint AddsLight = 1u << 16;
}

/// <summary>The Vulkan half of <see cref="EffectQuads"/>: rows in a growing array, copied by the frame into its one buffer.
/// What lies on the ground stands in lists of its own, for it is drawn in cells that follow the ground: <see cref="Flats"/> all in the same number
/// of cells, so in one draw; <see cref="Nets"/> each in its own.</summary>
public sealed class EffectRows(bool addsLight) : EffectQuads
{
    private EffectRow[] _rows = new EffectRow[256];
    private EffectRow[] _flats = new EffectRow[64], _nets = new EffectRow[16];
    private int _count, _flatCount, _netCount;
    private readonly uint _light = addsLight ? EffectRow.AddsLight : 0;

    /// <summary>Cells along a side of a square in <see cref="Flats"/>, and the longest side of a cell there: a larger square becomes a net.</summary>
    public const int FlatCells = 4;
    private const float LongestCell = 2.5f, NetCell = 2;
    private const int MostCells = 32;

    public override int Count => _count + _flatCount + _netCount;
    public ReadOnlySpan<EffectRow> Rows => _rows.AsSpan(0, _count);
    public ReadOnlySpan<EffectRow> Flats => _flats.AsSpan(0, _flatCount);
    public ReadOnlySpan<EffectRow> Nets => _nets.AsSpan(0, _netCount);

    public override void Begin() => _count = _flatCount = _netCount = 0;

    public override void Billboard(Vector3 c, float size, float rot, Vector3 right, Vector3 up, Colour col, float shape, float seed) =>
        Next(ref _rows, ref _count) = new EffectRow { Pos = c, Size = size, Kind = KindOf(shape, (uint)PMode.Billboard), Seed = seed, Rot = rot, Col = col };

    public override void Flat(Vector3 c, float size, float rot, Colour col, float shape, float seed)
    {
        var row = new EffectRow { Pos = c, Size = size, Stretch = FlatCells, Kind = KindOf(shape, (uint)PMode.Flat), Seed = seed, Rot = rot, Col = col };
        if (size <= FlatCells * LongestCell) Next(ref _flats, ref _flatCount) = row;
        else Next(ref _nets, ref _netCount) = row with { Stretch = MathF.Min(MostCells, MathF.Ceiling(size / NetCell)) };
    }

    public override void Streak(Vector3 head, Vector3 dir, float length, float width, Vector3 camPos, Colour col, float shape, float seed) =>
        Next(ref _rows, ref _count) = new EffectRow { Pos = head, Size = width, Dir = dir, Stretch = length, Kind = KindOf(shape, (uint)PMode.Streak), Seed = seed, Col = col };

    /// <summary>A square of half-size <paramref name="half"/> laid over the ground, <paramref name="lift"/> above it, as
    /// <paramref name="cells"/> x <paramref name="cells"/> cells: the vertex shader reads the heights.</summary>
    public void Net(Vector3 c, float half, int cells, float lift, Colour col, float shape, float seed) =>
        Next(ref _nets, ref _netCount) = new EffectRow { Pos = c, Size = half * 2f, Dir = new Vector3(lift, 0, 0), Stretch = cells, Kind = KindOf(shape, EffectRow.Net), Seed = seed, Col = col };

    /// <summary>A page of a book that faces the camera. <paramref name="army"/> = the colour of its heat, zero = a fire's.</summary>
    public void Book(Vector3 c, float size, float rot, float page, Colour col, int book, bool mirrored, float heat, Vector3 army) =>
        Next(ref _rows, ref _count) = new EffectRow { Pos = c, Size = size, Dir = army, Stretch = page, Kind = BookKind(PMode.Billboard, book, mirrored), Seed = heat, Rot = rot, Col = col };

    /// <summary>A page whose foot is at the tail and whose top is at the head (a flame out of a barrel).</summary>
    public void BookAlong(Vector3 head, Vector3 dir, float length, float width, float page, Colour col, int book, bool mirrored, float heat) =>
        Next(ref _rows, ref _count) = new EffectRow { Pos = head, Size = width, Dir = dir, Stretch = length, Kind = BookKind(PMode.Streak, book, mirrored), Seed = heat, Rot = page, Col = col };

    private static uint BookKind(PMode mode, int book, bool mirrored) => (uint)PShape.Book | (uint)mode << 8 | (uint)book << EffectRow.BookShift | (mirrored ? EffectRow.Mirrored : 0);

    private uint KindOf(float shape, uint mode) => (uint)(shape + 0.5f) | mode << 8 | _light;

    private static ref EffectRow Next(ref EffectRow[] rows, ref int count)
    {
        if (count == rows.Length) Array.Resize(ref rows, rows.Length * 2);
        return ref rows[count++];
    }

    public override void Dispose() { }
}
