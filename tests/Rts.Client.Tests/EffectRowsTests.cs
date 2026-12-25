using System.Numerics;
using System.Runtime.InteropServices;
using Rts.Client.Rendering;
using Rts.Client.Rendering.Fx;
using Rts.Client.Rendering.Scene;
using Rts.Platform;
using Xunit;

namespace Rts.Client.Tests;

/// <summary>(VK6) What the effects hand to the card on Vulkan: one row a quad, in the order they were added.</summary>
public class EffectRowsTests
{
    private static readonly Vector3 Place = new(10, 2, 30), Right = Vector3.UnitX, Up = Vector3.UnitY;
    private static readonly Colour Red = new(200, 20, 10, 128);

    private static uint Kind(float shape, PMode mode) => (uint)shape | (uint)mode << 8;

    [Fact]
    public void EachModeIsOneRow()
    {
        Assert.Equal(48, Marshal.SizeOf<EffectRow>());
        var rows = new EffectRows(addsLight: false);
        rows.Billboard(Place, 3, 0.5f, Right, Up, Red, PShape.Smoke, 0.25f);
        rows.Flat(Place, 4, 1.5f, Red, PShape.Scorch, 0.75f);
        rows.Streak(Place, Vector3.UnitZ, 6, 0.4f, new Vector3(0, 50, 0), Red, PShape.Streak, 0.1f);
        Assert.Equal(
        [
            new EffectRow { Pos = Place, Size = 3, Rot = 0.5f, Kind = Kind(PShape.Smoke, PMode.Billboard), Seed = 0.25f, Col = Red },
            new EffectRow { Pos = Place, Size = 0.4f, Dir = Vector3.UnitZ, Stretch = 6, Kind = Kind(PShape.Streak, PMode.Streak), Seed = 0.1f, Col = Red },
        ], rows.Rows.ToArray());
        Assert.Equal([new EffectRow { Pos = Place, Size = 4, Stretch = EffectRows.FlatCells, Rot = 1.5f, Kind = Kind(PShape.Scorch, PMode.Flat), Seed = 0.75f, Col = Red }], rows.Flats.ToArray());
        Assert.Equal(3, rows.Count);
    }

    [Theory]
    [InlineData(10, 0)]
    [InlineData(10.5f, 6)]
    [InlineData(40, 20)]
    [InlineData(500, 32)]
    public void ALargeFlatSquareIsANetOfItsOwn(float size, float cells)
    {
        var rows = new EffectRows(addsLight: true);
        rows.Flat(Place, size, 0.5f, Red, PShape.Ring, 0);
        if (cells == 0) { Assert.Single(rows.Flats.ToArray()); return; }
        var net = Assert.Single(rows.Nets.ToArray());
        Assert.Equal((cells, 0.5f, Kind(PShape.Ring, PMode.Flat) | EffectRow.AddsLight), (net.Stretch, net.Rot, net.Kind));
    }

    [Fact]
    public void AParticleIsTheQuadOfItsMode()
    {
        var view = new FrameView();
        var particle = new Particle { Pos = Place, Vel = new Vector3(0, 0, 5), Rot = 0.7f, Seed = 0.3f, Stretch = 0.2f, Shape = PShape.Chunk };
        EffectRow Row(PMode mode, float speed)
        {
            var rows = new EffectRows(addsLight: false);
            ParticleSystem.AddQuad(rows, particle with { Mode = mode }, 0.5f, speed, Red, view);
            return Assert.Single((mode == PMode.Flat ? rows.Flats : rows.Rows).ToArray());
        }
        var plain = new EffectRow { Pos = Place, Size = 0.5f, Rot = 0.7f, Seed = 0.3f, Col = Red };
        Assert.Equal(plain with { Kind = Kind(PShape.Chunk, PMode.Billboard) }, Row(PMode.Billboard, 5));
        Assert.Equal(plain with { Kind = Kind(PShape.Chunk, PMode.Flat), Stretch = EffectRows.FlatCells }, Row(PMode.Flat, 5));
        Assert.Equal(plain with { Kind = Kind(PShape.Chunk, PMode.Streak), Dir = Vector3.UnitZ, Stretch = 2, Rot = 0 }, Row(PMode.Streak, 5));
        Assert.Equal(plain with { Kind = Kind(PShape.Glow, PMode.Billboard), Rot = 0 }, Row(PMode.Streak, 0)); // a streak that has stopped
    }

    [Fact]
    public void AListOfLightSaysSoInEveryRow()
    {
        var rows = new EffectRows(addsLight: true);
        rows.Billboard(Place, 1, 0, Right, Up, Red, PShape.Glow, 0);
        rows.Flat(Place, 1, 0, Red, PShape.Ring, 0);
        rows.Streak(Place, Vector3.UnitZ, 1, 1, default, Red, PShape.Streak, 0);
        rows.Net(Place, 8, 6, 0.2f, Red, PShape.Ring, 0);
        foreach (var row in rows.Rows.ToArray().Concat(rows.Flats.ToArray()).Concat(rows.Nets.ToArray())) Assert.Equal(EffectRow.AddsLight, row.Kind & EffectRow.AddsLight);
    }

    /// <summary>A page of a book needs more than a shape does: its page, its heat and the heat's colour stand where its mode leaves room (EffectRow.BookShift).</summary>
    [Fact]
    public void APageOfABookIsOneRow()
    {
        var rows = new EffectRows(addsLight: false);
        Vector3 army = new(0.2f, 0.4f, 1);
        rows.Book(Place, 3, 0.5f, 0.25f, Red, book: 2, mirrored: true, heat: 1.5f, army);
        rows.BookAlong(Place, Vector3.UnitZ, 6, 2, 0.75f, Red, book: 7, mirrored: false, heat: 0.5f);
        Assert.Equal(
        [
            new EffectRow { Pos = Place, Size = 3, Rot = 0.5f, Stretch = 0.25f, Dir = army, Seed = 1.5f, Kind = Kind(PShape.Book, PMode.Billboard) | 2u << 17 | 1u << 20, Col = Red },
            new EffectRow { Pos = Place, Size = 2, Rot = 0.75f, Stretch = 6, Dir = Vector3.UnitZ, Seed = 0.5f, Kind = Kind(PShape.Book, PMode.Streak) | 7u << 17, Col = Red },
        ], rows.Rows.ToArray());
        Assert.True(FxLibrary.MaxBooks <= 1 << 3, "three bits hold the book");
    }

    [Fact]
    public void ANetStandsApartFromTheQuads()
    {
        var rows = new EffectRows(addsLight: false);
        rows.Net(Place, 8, 6, 0.2f, Red, PShape.Scorch, 0.5f);
        Assert.True(rows.Rows.IsEmpty && rows.Flats.IsEmpty);
        var net = Assert.Single(rows.Nets.ToArray());
        Assert.Equal((16f, 6f, 0.2f, (uint)PShape.Scorch | EffectRow.Net << 8), (net.Size, net.Stretch, net.Dir.X, net.Kind));
    }

    [Fact]
    public void AListGrowsKeepsItsOrderAndStartsEmptyEachFrame()
    {
        var rows = new EffectRows(addsLight: false);
        Assert.True(rows.Rows.IsEmpty && rows.Nets.IsEmpty);
        for (int i = 0; i < 1000; i++) rows.Billboard(Place, i, 0, Right, Up, Red, PShape.Smoke, 0);
        Assert.Equal(Enumerable.Range(0, 1000).Select(i => (float)i), rows.Rows.ToArray().Select(r => r.Size));
        rows.Begin();
        Assert.True(rows.Count == 0 && rows.Rows.IsEmpty);
        Assert.Equal(0, Allocations.Of(() =>
        {
            rows.Begin();
            for (int i = 0; i < 1000; i++) rows.Billboard(Place, i, 0, Right, Up, Red, PShape.Smoke, 0);
        }));
    }
}
