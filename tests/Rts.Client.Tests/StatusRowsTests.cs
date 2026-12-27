using System.Numerics;
using Rts.Client.Rendering;
using Rts.Client.Rendering.Scene;
using Rts.Platform.Media;
using Rts.Sim.Data;
using Rts.Sim.Snapshot;
using Rts.Sim.World;
using static Rts.Client.Tests.EffectsDrawTests;

namespace Rts.Client.Tests;

/// <summary>(R5) Lightning over the stunned and the edge of a stealth field: which rows they are, and where they show in the picture on the processor-only driver.</summary>
[Collection("HotkeyTable")] // the window and FrameView are shared by the whole process
public class StatusRowsTests
{
    static readonly BlueprintDb Db = PoseTableTests.Db;

    static (EffectRows Cover, EffectRows Light) Of(string blueprint, UnitStatus status, UnitFlags flags = 0)
    {
        SimSnapshot s = UnitSelectionTests.Few((Db.IndexOf(blueprint), new Vector3(64, 10, 64)));
        (s.Units[0].Status, s.Units[0].Flags) = (status, s.Units[0].Flags | flags);
        var poses = new PoseTable(Db, null);
        poses.Build(s, null);
        var (cover, light) = (new EffectRows(false), new EffectRows(true));
        FrameView.Of(From(new Vector3(64, 60, 90), new Vector3(64, 10, 64)), 0.5f, 5000, Width, Height);
        Atmosphere.Update(56);
        StatusRows.Collect(cover, light, poses, s, 0, Db, FrameView.Current);
        return (cover, light);
    }

    /// <summary>Radar stealth alone shows nothing, nor does what is still built.</summary>
    [Fact]
    public void EachStatusHasItsRows()
    {
        const string Generator = "cybran_t2_stealth_field_generator";
        var (cover, light) = Of(Generator, UnitStatus.StealthField);
        Assert.Equal((1, 0), (cover.Count, light.Count));
        Assert.Equal(2 * (Db[Db.IndexOf(Generator)].Intel.StealthFieldRadius + StatusRows.Outside), cover.Nets[0].Size);
        (cover, light) = Of("uef_t1_tank", UnitStatus.Stunned);
        Assert.Equal(0, cover.Count);
        Assert.InRange(light.Rows.Length, StatusFx.BoltPoints - 1, StatusFx.BoltsPerUnit * (StatusFx.BoltPoints - 1));
        (cover, light) = Of(Generator, UnitStatus.RadarStealth);
        Assert.Equal((0, 0), (cover.Count, light.Count));
        (cover, light) = Of(Generator, UnitStatus.StealthField | UnitStatus.Stunned, UnitFlags.UnderConstruction);
        Assert.Equal((0, 0), (cover.Count, light.Count));
    }

    /// <summary>The line lies on the ground at the reach of the field, over a ridge too; the middle and what is outside keep their color.</summary>
    [Fact]
    public void AFieldEndsInALineOnTheGround() => OnTheMap((frame, map) =>
    {
        const float Reach = 14;
        var above = From(new Vector3(32, 80, 32), new Vector3(32, Ground, 32));
        var rows = new EffectRows(false);
        StatusRows.Field(rows, new Vector3(32, HeightAt(32), 32), Reach, 0, 1);
        Picture without = Frame(frame, map, above, null, null), with = Frame(frame, map, above, rows, null);
        for (int i = 0; i < 24; i++)
        {
            var (sin, cos) = MathF.SinCos(i * MathF.Tau / 24);
            float line = Change(Reach - 0.15f), middle = Change(Reach * 0.5f), outside = Change(Reach + 1.5f);
            Assert.True(line > 25 && middle < 2 && outside < 2, $"at {i * 15} degrees: line {line}, middle {middle}, outside {outside}");

            float Change(float far)
            {
                var place = new Vector3(32 + cos * far, HeightAt(32 + cos * far), 32 + sin * far);
                return Vector3.Distance(At(with, above, place), At(without, above, place));
            }
        }
    });

    /// <summary>A bolt is crooked between its bends, and has no gap where two pieces meet.</summary>
    [Fact]
    public void ABoltHasNoGaps() => OnTheMap((frame, map) =>
    {
        var middle = new Vector3(20, HeightAt(20) + 4, 32);
        var rows = new EffectRows(true);
        StatusRows.Bolts(rows, slot: 3, middle, radius: 4, time: 0, fade: 1, Slanted.Position);
        Picture without = Frame(frame, map, Slanted, null, null), with = Frame(frame, map, Slanted, null, rows);
        Span<Vector3> points = stackalloc Vector3[StatusFx.BoltPoints];
        StatusFx.Bolt(StatusFx.FlickerSeed(3, 0, 0), middle, 4, points);
        for (int i = 1; i + 1 < points.Length; i++)
        {
            Vector3 more = At(with, Slanted, points[i]) - At(without, Slanted, points[i]);
            Assert.True(more.Z > 40, $"bend {i}: {more}");
        }
    });
}
