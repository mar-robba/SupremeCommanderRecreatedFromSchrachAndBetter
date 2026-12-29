using System.Numerics;
using Rts.Client.Rendering;
using Rts.Client.ShaderData;
using Rts.Gpu;
using Rts.Sim.Data;
using Rts.Sim.Map;
using Rts.Sim.Snapshot;
using Rts.Sim.World;

namespace Rts.Client.Tests;

/// <summary>Who is in view, by which model and level: compared with a loop over all units written the simple way.</summary>
public class UnitSelectionTests
{
    static readonly BlueprintDb Db = PoseTableTests.Db;
    const float Aspect = 16 / 9f, Fov = 0.8f, Near = 0.5f;

    static View Camera(Vector3 focus, Vector3 offset, float part) => View.Of(focus, offset, Vector3.UnitY, Fov, Aspect, Near, part);

    /// <summary>How far a point is outside what a camera sees: from its own axes and angles, no matrix. Negative inside.</summary>
    static float Outside(in View view, Vector3 fromCamera)
    {
        Vector3 ahead = Vector3.Normalize(-view.Offset), right = Vector3.Normalize(Vector3.Cross(ahead, Vector3.UnitY)), up = Vector3.Cross(right, ahead);
        float z = Vector3.Dot(fromCamera, ahead), y = MathF.Abs(Vector3.Dot(fromCamera, up)), x = MathF.Abs(Vector3.Dot(fromCamera, right)), half = Fov / 2, wide = MathF.Atan(MathF.Tan(half) * Aspect);
        return MathF.Max(Near - z, MathF.Max(y * MathF.Cos(half) - z * MathF.Sin(half), x * MathF.Cos(wide) - z * MathF.Sin(wide)));
    }

    [Fact]
    public void NobodyInViewIsLost() => UnitGpu.Run(device =>
    {
        using var pool = new MeshPool(device, Db);
        pool.Fill(Enumerable.Range(0, Db.Count));
        using var poses = new PoseTable(Db, PoseTableTests.Hills, 0);
        var selection = new UnitSelection(pool, null) { SmallPixel = 1e9f }; // no groups by size
        SimSnapshot before = PoseTableTests.Crowd(4, 2000, PoseTableTests.Hills), now = PoseTableTests.Crowd(5, 2000, PoseTableTests.Hills);
        poses.Build(before, null);
        poses.Build(now, before);
        selection.Update(poses, now);
        Assert.Equal(2000, selection.Count); // one in ten is under construction: it is in the list too, as what rises
        var list = new UnitDraws();
        int most = 0, least = int.MaxValue;
        foreach (Vector3 offset in (Vector3[])[new(0, 60, 40), new(20, 9, -12), new(-3, 2, 5), new(-70, 160, 10)])
            foreach (float part in (float[])[0, 0.5f, 1])
            {
                View view = Camera(new(60, 10, 55), offset, part);
                selection.SetLevels(view, 900);
                selection.Select(view, list);
                var wanted = new HashSet<uint>();
                var near = new HashSet<uint>();
                for (int k = 0; k < now.UnitCount; k++)
                {
                    ref var unit = ref now.Units[k];
                    ref readonly ModelRow model = ref pool[unit.Bp];
                    UnitRow pose = UnitRow.Between(view, poses.Before[unit.Index], poses.Now[unit.Index]);
                    float outside = Outside(view, pose.Placed(model.Middle));
                    if (outside < model.Radius) wanted.Add((uint)unit.Index);
                    float moved = poses.Now[unit.Index].Flags == 0 ? Vector3.Distance(before.Units[k].Pos, unit.Pos) : 0;
                    if (outside < model.Radius + model.Slack + moved + model.Middle.Length() * 0.3f + 0.3f) near.Add((uint)unit.Index);
                }
                uint[] found = list.Entries.ToArray();
                Assert.Equal(found.Length, found.Distinct().Count());
                Assert.True(wanted.IsSubsetOf(found), $"offset {offset}, part {part}: lost {string.Join(" ", wanted.Except(found).Take(5))}");
                Assert.True(near.IsSupersetOf(found), $"offset {offset}, part {part}: too many {string.Join(" ", found.Except(near).Take(5))}");
                (most, least) = (Math.Max(most, found.Length), Math.Min(least, found.Length));
                GroupsHold(list, pool, now, poses, view);
            }
        Assert.True(least < 600 && most > 1700, $"{least} to {most} units in view: the cameras try nothing");
    });

    /// <summary>Each draw is of one model and level, and all units of that model and level are in it.</summary>
    static void GroupsHold(UnitDraws list, MeshPool pool, SimSnapshot now, PoseTable poses, in View view)
    {
        uint next = 0;
        var seen = new HashSet<(uint, uint, bool)>();
        int at = 0;
        foreach (IndexedDraw draw in list.Draws)
        {
            bool rises = at++ >= list.Of(UnitWay.Rising).From;
            Assert.True(draw.Instances > 0 && draw.FirstInstance == next, "the draws follow each other in the list, none is empty");
            Assert.True(seen.Add((draw.FirstIndex, draw.Indices, rises)), "two draws of one model and level");
            foreach (uint slot in list.Entries.Slice((int)next, (int)draw.Instances))
            {
                ref var unit = ref now.Units[now.SlotToView[slot]];
                ref readonly ModelRow model = ref pool[unit.Bp];
                float away = UnitRow.PlaceBetween(view, poses.Before[(int)slot], poses.Now[(int)slot]).Length(), pixels = UnitLod.ProjectedRadius(model.Levels[1].Error, away, 900);
                LevelRow level = model.Levels[(int)model.LevelCount > 1 && draw.FirstIndex == model.Levels[1].FirstIndex ? 1 : 0];
                Assert.Equal((level.FirstIndex, level.IndexCount, (int)level.FirstVertex), (draw.FirstIndex, draw.Indices, draw.FirstVertex));
                if (model.LevelCount > 1 && MathF.Abs(pixels - 1) > 0.3f) Assert.Equal(pixels < 1, draw.FirstIndex == model.Levels[1].FirstIndex);
            }
            next += draw.Instances;
        }
        Assert.Equal((uint)list.Units, next);
    }

    [Fact]
    public void ALevelDoesNotFlickerAtItsBorder()
    {
        var model = new ModelRow { LevelCount = 3 };
        (model.Levels[1].Error, model.Levels[2].Error) = (0.1f, 0.4f);
        int At(int was, float distance) => UnitSelection.LevelAt(model, was, distance, 1000); // a pixel: level 1 from 100, level 2 from 400
        Assert.Equal([0, 0, 1, 1, 2, 2], [At(0, 80), At(0, 105), At(0, 120), At(1, 420), At(1, 470), At(0, 470)]);
        Assert.Equal([2, 2, 1, 1, 0], [At(2, 470), At(2, 370), At(2, 340), At(1, 95), At(1, 85)]);
    }

    /// <summary>For the sun a level is good when its error is under a texel of the shadow map; it is never finer than the model on the screen.</summary>
    [Fact]
    public void TheLevelOfAShadowFollowsTheTexel() => UnitGpu.Run(device =>
    {
        var model = new ModelRow { LevelCount = 3 };
        (model.Levels[1].Error, model.Levels[2].Error) = (0.1f, 0.4f);
        Assert.Equal([0, 0, 1, 1, 2], new[] { 0, 0.09f, 0.11f, 0.39f, 0.41f }.Select(texel => UnitSelection.LevelFor(model, texel)));

        using var pool = new MeshPool(device, Db);
        using var poses = new PoseTable(Db, null, 0);
        var selection = new UnitSelection(pool, null);
        int tank = Enumerable.Range(0, Db.Count).First(i => !Db[i].IsStructure && pool[i].LevelCount > 1);
        SimSnapshot now = Few((tank, new(0, 0, 0)), (tank, new(300, 0, 0)), (tank, new(0, 0, -80)));
        poses.Build(now, null);
        selection.Update(poses, now);
        View view = Camera(Vector3.Zero, new(0, 8, 20), 1);
        float error = pool[tank].Levels[1].Error, pixels = 40 / error; // on the screen the far level from 40 map units on
        var (camera, casting) = (new UnitDraws(), new UnitDraws());
        (uint Level, uint Units)[] Casting(float texel, bool far = true)
        {
            var sun = new Sun
            {
                ToShadow = Matrix4x4.CreateLookAt(new(0, 100, 0), Vector3.Zero, Vector3.UnitZ) * Matrix4x4.CreateOrthographic(800, 200, 0, 200), Direction = new(0, 1, 0, texel),
            };
            selection.SetLevels(view, pixels, far);
            selection.SelectCasters(view, sun, casting, far);
            return [.. casting.Draws.ToArray().Select(d => (d.FirstIndex == pool[tank].Levels[1].FirstIndex ? 1u : 0u, d.Instances))];
        }
        Assert.Equal([(0u, 1u), (1u, 1u)], Casting(error * 0.9f));
        Assert.Equal([0u, 2u], casting.Entries.ToArray()); // the one far to the side shades nothing that is seen
        Assert.Equal([(1u, 2u)], Casting(error * 1.1f));
        selection.Select(view, camera);
        Assert.Equal([pool[tank].Levels[0].FirstIndex, pool[tank].Levels[1].FirstIndex], camera.Draws.ToArray().Select(d => d.FirstIndex)); // the screen keeps its own
        Assert.Equal([(0u, 2u)], Casting(error * 1.1f, far: false)); // --unit-lod off
    });

    /// <summary>Every unit in the shadow map with a point of its sphere's shadow in view is in the list, on its way down to the lowest ground.</summary>
    [Fact]
    public void WhoThrowsAShadowIntoThePictureCasts() => UnitGpu.Run(device =>
    {
        using var pool = new MeshPool(device, Db);
        pool.Fill(Enumerable.Range(0, Db.Count));
        using var poses = new PoseTable(Db, PoseTableTests.Hills, 0);
        var selection = new UnitSelection(pool, PoseTableTests.Hills);
        SimSnapshot now = PoseTableTests.Crowd(5, 2000, PoseTableTests.Hills);
        poses.Build(now, null);
        selection.Update(poses, now);
        float lowest = PoseTableTests.Hills.Heights.Min();
        var (seen, casting) = (new UnitDraws(), new UnitDraws());
        int beside = 0, left = 0;
        foreach (Vector3 toSun in (Vector3[])[Vector3.Normalize(new(-1, 1.2f, 0.4f)), Vector3.Normalize(new(3, 1, -2))])
            foreach (Vector3 offset in (Vector3[])[new(0, 12, 10), new(20, 9, -12), new(-3, 60, 50)])
            {
                View view = Camera(new(60, 10, 55), offset, 1);
                var flat = new Matrix4x4(1 / 150f, 0, 0, 0, 0, -1 / 150f, 0, 0, 0, 0, 1 / 1000f, 0, 0, 0, 1, 1);
                selection.SetLevels(view, 900);
                selection.Select(view, seen);
                selection.SelectCasters(view, new Sun { ToShadow = Matrix4x4.CreateLookAt(-view.Offset + toSun * 500, -view.Offset, Vector3.UnitY) * flat, Direction = new(toSun, 0) }, casting);
                var found = casting.Entries.ToArray().ToHashSet();
                int solid = seen.Draws[..seen.Of(UnitWay.Small).To].ToArray().Sum(draw => (int)draw.Instances); // the others throw none
                Assert.Superset(seen.Entries[..solid].ToArray().ToHashSet(), found);
                for (int k = 0; k < now.UnitCount; k++)
                {
                    ref var unit = ref now.Units[k];
                    if (selection.LookOf(unit) != UnitLook.Solid) continue;
                    ref readonly ModelRow model = ref pool[unit.Bp];
                    Vector3 middle = poses.Now[unit.Index].Placed(model.Middle);
                    bool wanted = false;
                    for (float t = 0; middle.Y + model.Radius - t * toSun.Y > lowest; t += 0.5f) wanted |= Outside(view, view.FromCamera(middle - toSun * t)) < model.Radius;
                    if (wanted) Assert.True(found.Contains((uint)unit.Index), $"sun {toSun}, offset {offset}: unit {k} at {unit.Pos} shades the picture and is not in the list");
                    else if (!found.Contains((uint)unit.Index)) left++;
                }
                beside += found.Count - solid;
            }
        Assert.True(beside > 100 && left > 1000, $"{beside} cast from beside the picture, {left} left out: the cameras try nothing");
    });

    internal static SimSnapshot Few(params (int Bp, Vector3 Place)[] units)
    {
        var s = new SimSnapshot { Tick = 1, SlotToView = Enumerable.Range(0, units.Length).ToArray(), Units = new UnitView[units.Length], Weapons = new WeaponView[units.Length * UnitStore.MaxWeapons], UnitCount = units.Length };
        for (int k = 0; k < units.Length; k++) s.Units[k] = new UnitView { Index = k, Gen = 1, Bp = units[k].Bp, Pos = units[k].Place, HealthFrac = 1, BuildFrac = 1, UpgradeBp = -1 };
        return s;
    }
}

/// <summary>The tests of <see cref="UnitSelectionTests"/> that set what a model is drawn from: they run alone (<see cref="ModelSwitches"/>).</summary>
[Collection(ModelSwitches.Name)]
public class UnitSelectionSwapTests
{
    static readonly BlueprintDb Db = PoseTableTests.Db;

    /// <summary>What is not solid is drawn in a way of its own, and only that is left out.</summary>
    [Fact]
    public void EachLookHasItsName() => UnitGpu.Run(device =>
    {
        using var pool = new MeshPool(device, Db);
        var sea = new Terrain(128, 128, Enumerable.Repeat(10f, 129 * 129).ToArray(), 20f, [], [new Vector2(20, 20), new Vector2(100, 100)], 1);
        var selection = new UnitSelection(pool, sea) { WarpsIn = (slot, gen) => (slot, gen) == (7, 2), Bones = new UnitBones(pool, new FrameUnits(), sea) };
        int tank = Db.IndexOf("uef_t1_tank"), structure = Enumerable.Range(0, Db.Count).First(i => Db[i].IsStructure), plane = Enumerable.Range(0, Db.Count).First(i => PoseRules.IsAir(Db[i]));
        UnitView Unit(int bp, float y) => new() { Index = 7, Gen = 1, Bp = bp, Pos = new(50, y, 50), BuildFrac = 1 };
        Assert.Equal(UnitLook.Solid, selection.LookOf(Unit(tank, 20)));
        Assert.Equal(UnitLook.Solid, selection.LookOf(Unit(tank, 19.6f)));
        Assert.Equal(UnitLook.Submerged, selection.LookOf(Unit(tank, 19.4f)));
        Assert.Equal(UnitLook.Solid, selection.LookOf(Unit(structure, 10)));
        Assert.Equal(UnitLook.Solid, selection.LookOf(Unit(plane, 10)));
        Assert.Equal(UnitLook.Building, selection.LookOf(Unit(tank, 20) with { Flags = UnitFlags.UnderConstruction }));
        Assert.Equal(UnitLook.Cloaked, selection.LookOf(Unit(tank, 20) with { Status = UnitStatus.Cloaked }));
        Assert.Equal(UnitLook.Solid, selection.LookOf(Unit(tank, 20) with { Status = UnitStatus.RadarStealth }));
        Assert.Equal(UnitLook.WarpingIn, selection.LookOf(Unit(tank, 20) with { Gen = 2 }));
        Assert.Equal(UnitLook.Solid, selection.LookOf(Unit(plane, 20)));
        try
        {
            foreach (string cad in (string[])["none of this name", "carro_hover"]) // the first cannot be read: its stand-in is a solid unit
            {
                UnitModels.SetSwap(Db[plane].Id, UnitModels.CadPrefix + cad);
                selection.Bones!.Joints.Sync();
                Assert.Equal(UnitRenderer.CadOn && cad == "carro_hover" ? UnitLook.Cad : UnitLook.Solid, selection.LookOf(Unit(plane, 20)));
                Assert.Equal(UnitLook.Building, selection.LookOf(Unit(plane, 20) with { Flags = UnitFlags.UnderConstruction }));
            }
        }
        finally { UnitModels.SetSwap(Db[plane].Id, ""); }
    });
}
