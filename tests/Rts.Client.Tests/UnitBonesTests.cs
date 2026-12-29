using System.Numerics;
using Rts.Client.Rendering;
using Rts.Client.ShaderData;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Snapshot;
using Rts.Sim.World;

namespace Rts.Client.Tests;

/// <summary>(R5) The moving parts of the units near the camera: every row of <see cref="UnitBones"/> against the matrix that <see cref="UnitRig"/>'s rules give.</summary>
public class UnitBonesTests
{
    static readonly BlueprintDb Db = PoseTableTests.Db;

    /// <summary>All models that have moving parts, on hills, each on its way and with weapons that aim and have just shot.</summary>
    [Fact]
    public void EveryPartStandsWhereItsRuleSays() => UnitGpu.Run(device =>
    {
        var hills = PoseTableTests.Hills;
        using var pool = new MeshPool(device, Db);
        pool.Fill(Enumerable.Range(0, Db.Count));
        using var poses = new PoseTable(Db, hills, 0);
        SimSnapshot before = PoseTableTests.Crowd(4, 1200, hills), now = PoseTableTests.Crowd(5, 1200, hills);
        var random = new Random(8); // a test of the client, not the sim
        for (int w = 0; w < now.Weapons.Length; w++)
            before.Weapons[w] = now.Weapons[w] = new WeaponView { Pitch = random.NextSingle() * 1.2f - 0.2f, ShotTick = 1 + w % 5 };
        for (int k = 0; k < now.UnitCount; k++)
            if (k % 2 == 0) (now.Units[k].WorkMode, now.Units[k].WorkProgress) = (BuilderMode.Build, 0.3f);
        poses.Build(before, null);
        poses.Build(now, before);
        const float part = 0.4f, time = 7.3f;
        var frame = new FrameUnits();
        var bones = new UnitBones(pool, frame, hills);
        var way = new Vector3[now.UnitCount];
        int walkers = 0;
        foreach (float at in (float[])[0.1f, part]) // two frames: the second knows how far each came
        {
            frame.Clear();
            bones.Begin(poses, before, now, at, time);
            for (int k = 0; k < now.UnitCount; k++)
            {
                if (pool.RigOf(now.Units[k].Bp) == null) continue;
                Assert.Equal(UnitEntry.FrameRow | (uint)frame.Count, bones.Take(now.Units[k].Index, now.Units[k].Bp));
                if (at < part) way[k] = frame.Rows[^1].Position;
                else Compare(k, frame.Rows[^1]);
            }
        }
        // The kinds of parts that were compared (no model of today has a barrel that only slides).
        Assert.Superset(new HashSet<RigChannel> { RigChannel.Leg, RigChannel.Pitch, RigChannel.Spin, RigChannel.Work, RigChannel.Pump, RigChannel.Blink, RigChannel.Tread }, _seen);
        Assert.True(walkers > 10, $"only {walkers} walkers on their feet");

        void Compare(int k, UnitRow row)
        {
            ref readonly UnitView unit = ref now.Units[k];
            UnitBlueprint bp = Db[unit.Bp];
            ModelRig rig = pool.RigOf(unit.Bp)!;
            int slot = unit.Index;
            ReadOnlySpan<BoneRow> own = bones.Rows.Slice((int)(row.Bones & 0x3FFFFF), rig.Bones);
            Assert.Equal((uint)rig.Bones, row.Bones >> 22);
            var kind = (PoseKind)pool[unit.Bp].Kind;
            Vector3 place = poses.At(slot, part).Position;
            float heading = poses.HeadingAt(slot, part);
            Matrix4x4 body;
            if (rig.LegCycle > 0 && rig.FootSpan >= 0.8f && kind is PoseKind.Ground or PoseKind.Hover && place.Y >= hills.WaterLevel)
            {
                var (height, normal) = UnitRig.GroundPlane(hills.GetHeight, place.X, place.Z, rig.FootSpan);
                body = PoseRules.Body(place with { Y = place.Y + height - hills.GetHeight(place.X, place.Z) }, heading, PoseRules.Lean(normal));
                Same(body, PoseRules.Body(row.Position, row.Rotation), Vector3.Zero, $"{bp.Id}, its body");
                walkers++;
            }
            else body = PoseRules.Body(row.Position, row.Rotation);

            float distance = new Vector2(row.Position.X - way[k].X, row.Position.Z - way[k].Z).Length();
            Vector3 moved = unit.Pos - before.Units[k].Pos;
            float walk = UnitRenderer.WalkAmplitude(new Vector2(moved.X, moved.Z).Length() / UnitRig.TickSeconds, bp.Movement.MaxSpeed);
            bool works = unit.WorkMode == BuilderMode.Build;
            foreach (UnitPart p in rig.Parts)
            {
                _seen.Add(p.Channel);
                if (p.Channel == RigChannel.Reach) continue; // WalkingShipRenderTests
                string who = $"{bp.Id}, {p.Name}";
                float phase = UnitRig.PartPhase(p.Pivot);
                if (!p.OnTurret)
                {
                    BoneRow bone = own[p.Bone - (int)UnitVertex.FirstMoving];
                    if (p.Channel == RigChannel.Leg && p.TwoBones)
                    {
                        float cycle = MathF.Max(0.05f, rig.LegCycle);
                        Vector3 foot = UnitRig.Foot(p.Foot, Vector3.UnitZ, 0.5f * cycle, 0.35f * p.Pivot.Y, walk, UnitRig.GaitPhase(distance, cycle, p.Amount), (x, z) =>
                        {
                            Vector3 at = Vector3.Transform(new Vector3(x, 0, z), body);
                            return UnitRig.FootGround((hills.GetHeight(at.X, at.Z) - at.Y) / MathF.Max(0.3f, body.M22), p.Pivot.Y);
                        });
                        var (upper, lower) = UnitRig.LegPose(p.Pivot, p.Knee, p.Foot, p.Bend, p.UpperLen, p.LowerLen, ref foot);
                        Same(upper, Matrix(bone), p.Pivot, who);
                        Same(lower, Matrix(own[p.Bone + 1 - (int)UnitVertex.FirstMoving]), p.Foot, who + " below the knee");
                        continue;
                    }
                    if (p.Channel == RigChannel.Tread)
                    {
                        Assert.Equal((Vector3.Zero, Vector3.Zero, 1f), (new Vector3(bone.Rotation.X, bone.Rotation.Y, bone.Rotation.Z), bone.Position, bone.Scale));
                        Assert.InRange(bone.Rotation.W, 0, UnitRig.TreadWrap);
                        continue;
                    }
                    if (p.Channel == RigChannel.Blink)
                    {
                        Assert.Equal(UnitRig.LightOn(time, slot, phase, works) ? BoneRow.Rest : BoneRow.Rest with { Scale = 0 }, bone);
                        continue;
                    }
                    Same(p.Channel switch
                    {
                        RigChannel.Spin => UnitRig.About(p.Pivot, Matrix4x4.CreateRotationY(UnitRig.Spin(time, p.Amount, slot)), Matrix4x4.Identity),
                        RigChannel.Work => Matrix4x4.CreateTranslation(0, 0, UnitRig.WorkSlide(time, p.Amount, slot, works)),
                        RigChannel.Pump => Matrix4x4.CreateTranslation(0, UnitRig.PumpLift(time, p.Amount, slot, phase, true), 0),
                        _ => Matrix4x4.Identity,
                    }, Matrix(bone), p.Pivot, who);
                    continue;
                }
                for (int pivot = 0; pivot < rig.Pivots; pivot++)
                {
                    WeaponView aims = bp.Weapons.Length == 0 ? default : now.WeaponOf(k, Math.Min(pivot, Math.Min(bp.Weapons.Length, UnitStore.MaxWeapons) - 1));
                    float back = bp.Weapons.Length == 0 ? 0 : UnitRig.Recoil(UnitRig.SinceShot(aims.ShotTick, before.Tick + part), p.Amount);
                    Same(p.Channel switch
                    {
                        RigChannel.Pitch => Matrix4x4.CreateTranslation(0, 0, -back) * UnitRig.About(p.Pivot, Matrix4x4.CreateRotationX(-aims.Pitch), Matrix4x4.Identity),
                        RigChannel.Recoil => Matrix4x4.CreateTranslation(0, 0, -back),
                        RigChannel.Spin => UnitRig.About(p.Pivot, Matrix4x4.CreateRotationY(UnitRig.Spin(time, p.Amount, slot)), Matrix4x4.Identity),
                        _ => Matrix4x4.Identity,
                    }, Matrix(own[p.Bone + pivot * rig.PerPivot - (int)UnitVertex.FirstMoving]), p.Pivot, $"{who} of turret {pivot}");
                }
            }
        }
    });

    readonly HashSet<RigChannel> _seen = [];

    static Matrix4x4 Matrix(BoneRow bone)
    {
        Assert.Equal(1, bone.Rotation.Length(), 0.0001f);
        Assert.Equal(1, bone.Scale);
        return Matrix4x4.CreateFromQuaternion(bone.Rotation) * Matrix4x4.CreateTranslation(bone.Position);
    }

    /// <summary>The place of a point to 0.001 map units, and of three points one unit from it: that is a turn of 0.05 degrees.</summary>
    static void Same(Matrix4x4 rule, Matrix4x4 row, Vector3 about, string who)
    {
        foreach (Vector3 aside in (Vector3[])[Vector3.Zero, Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ])
        {
            Vector3 expected = Vector3.Transform(about + aside, rule), found = Vector3.Transform(about + aside, row);
            Assert.True(Vector3.Distance(expected, found) < 0.00087f, $"{who}: {found}, not {expected}");
        }
    }

    /// <summary>Where a unit begins to move its parts nothing jumps: a part belongs to one bone whole, its rows are in the run of its unit, and a unit that does
    /// nothing on flat ground stands as it was built (what turns by itself turns there too).</summary>
    [Fact]
    public void AtRestAModelIsAsItWasBuilt()
    {
        int moving = 0;
        var still = new PartsMotion(3, 5, 0, 0, false, false);
        foreach (UnitBlueprint bp in Db.All)
        {
            ModelMesh mesh = ModelMesh.Of(bp);
            LevelRow full = mesh.Row.Levels[0];
            var used = new HashSet<uint>();
            for (int i = 0; i < full.IndexCount; i += 3)
            {
                uint Bone(int corner) => EndOfALimb(BoneAt(corner));
                uint EndOfALimb(uint bone) => mesh.Rig?.Parts.Any(p => p.Channel == RigChannel.Reach && bone - p.Bone < 4) == true ? bone - (bone - (uint)mesh.Rig.Parts[0].Bone) % 2 : bone; // these stretch
                uint BoneAt(int corner) => mesh.Vertices[(int)(full.FirstVertex + mesh.Indices[(int)full.FirstIndex + i + corner])].BoneAndPivot;
                Assert.True(Bone(0) == Bone(1) && Bone(0) == Bone(2), $"{bp.Id}: a triangle between two bones");
                used.Add(Bone(0) & 0xFFFF);
            }
            if (mesh.Rig is not { } rig)
            {
                Assert.True(used.Max() < UnitVertex.FirstMoving, bp.Id);
                continue;
            }
            Assert.True(used.Max() < UnitVertex.FirstMoving + rig.Bones, bp.Id);
            Assert.Equal((uint)rig.Bones, mesh.Row.BoneCount);
            var bones = new BoneRow[rig.Bones];
            UnitBones.Body(rig, new UnitRow { Rotation = Quaternion.Identity, Scale = 1 }, still, null, bones);
            for (int pivot = 0; pivot < rig.Pivots; pivot++) UnitBones.Turret(rig, pivot, still, 0, float.PositiveInfinity, bones);
            foreach (UnitPart part in rig.Parts.Where(p => p.Channel is not (RigChannel.Spin or RigChannel.Tread)))
                for (int pivot = 0; pivot < (part.OnTurret ? rig.Pivots : 1); pivot++)
                    for (int half = 0; half < part.Bones; half++)
                        Same(Matrix4x4.Identity, Matrix(bones[part.Bone + half + pivot * rig.PerPivot - (int)UnitVertex.FirstMoving]), part.Pivot, $"{bp.Id}, {part.Name}");
            moving++;
        }
        Assert.True(moving > 60, $"{moving} models with moving parts");
    }

    /// <summary>Ahead both run ahead, back both back; a turn to the right runs the left one ahead and the right one back.</summary>
    [Fact]
    public void TreadsRunAsTheirSideOfTheHullMoves()
    {
        UnitPart Of(int bone, float x) => new() { Name = "tread", Bone = bone, Channel = RigChannel.Tread, Pivot = new(x, 0.3f, 0) };
        var rig = new ModelRig([Of(2, 0.5f), Of(3, -0.5f)], 0, 0, Bones: 2, Pivots: 1, PerPivot: 0, Slack: 0);
        (float Left, float Right) Run(float ahead, float turned)
        {
            var bones = new BoneRow[2];
            UnitBones.Body(rig, new UnitRow { Rotation = Quaternion.Identity, Scale = 1 }, new PartsMotion(1, 5, 0, 0, false, false, ahead, turned), null, bones);
            return (bones[0].Rotation.W, bones[1].Rotation.W);
        }
        Assert.Equal((3f, 3f), Run(3, 0));
        Assert.Equal((UnitRig.TreadWrap - 3, UnitRig.TreadWrap - 3), Run(-3, 0));
        Assert.Equal((0.5f, UnitRig.TreadWrap - 0.5f), Run(0, 1));
    }

    /// <summary>No model of today has several turrets with parts and parts on the body: the rows of the body come first, then each turret's.</summary>
    [Fact]
    public void EachTurretHasItsOwnRows()
    {
        UnitPart Of(string name, int bone, bool onTurret) => new() { Name = name, Bone = bone, OnTurret = onTurret, Channel = onTurret ? RigChannel.Pitch : RigChannel.Spin, Pivot = new(0, 1, 0), Amount = 1 };
        var rig = new ModelRig([Of("rotor", 2, false), Of("barrel", 3, true), Of("lower barrel", 4, true)], 0, 0, Bones: 7, Pivots: 3, PerPivot: 2, Slack: 0);
        var bones = new BoneRow[7];
        var still = new PartsMotion(1, 5, 0, 0, false, false);
        UnitBones.Body(rig, new UnitRow { Rotation = Quaternion.Identity, Scale = 1 }, still, null, bones);
        for (int pivot = 0; pivot < 3; pivot++) UnitBones.Turret(rig, pivot, still, 0.1f + 0.1f * pivot, float.PositiveInfinity, bones);
        Assert.Equal([0.1f, 0.1f, 0.2f, 0.2f, 0.3f, 0.3f], bones[1..].Select(b => MathF.Round(2 * MathF.Asin(-b.Rotation.X), 4)));
        Assert.Equal(1, bones[0].Scale);
    }

    /// <summary>One question for the lists and for the shots: who is drawn from bones shoots from them, and nobody else, also at the border and for a ship ashore.</summary>
    [Fact]
    public void AShotLeavesTheModelThatIsDrawn() => UnitGpu.Run(device =>
    {
        using var pool = new MeshPool(device, Db);
        pool.Fill(Enumerable.Range(0, Db.Count));
        // a raised barrel, or a walking ship: that one has bones at any distance, whatever its barrels do
        int[] guns = [.. Enumerable.Range(0, Db.Count).Where(bp => pool[bp].Turret == (uint)TurretMode.Weapon && pool.RigOf(bp) is { } r && (r.Ship != default || r.Parts.Any(p => p.OnTurret && p.Channel is RigChannel.Pitch)))];
        Assert.Contains(guns, bp => pool.RigOf(bp)!.Ship != default);
        float[] away = [60, 109, 109.5f, 109.9f, 110, 110.1f, 110.5f, 111, 170];
        var focus = new Vector3(500, 0, 500);
        View view = View.Of(focus, new Vector3(0, 200, 0.1f), Vector3.UnitY, 0.8f, 1.6f, 0.1f, 0.4f);
        Vector3 camera = focus + new Vector3(0, 200, 0.1f), down = Vector3.Normalize(new(0.1f, -1, 0.1f));
        (int, Vector3)[] places = [.. guns.SelectMany(bp => away.Select(d => (bp, camera + down * d)))];
        SimSnapshot before = UnitSelectionTests.Few(places), now = UnitSelectionTests.Few(places);
        now.Tick++;
        for (int k = 0; k < now.UnitCount; k++) before.Units[k].Pos.X -= 1.5f;
        for (int w = 0; w < now.Weapons.Length; w++) before.Weapons[w] = now.Weapons[w] = new WeaponView { Pitch = 0.6f, ShotTick = -1 };
        using var poses = new PoseTable(Db, null, 0);
        poses.Build(before, null);
        poses.Build(now, before);
        var frame = new FrameUnits();
        var bones = new UnitBones(pool, frame, null);
        var selection = new UnitSelection(pool, null) { Bones = bones };
        bones.Begin(poses, before, now, 0.4f, 7.3f);
        bool[] raised = [.. now.Units.Select(unit => // the shots come before the lists
        {
            var of = new UnitHandle(unit.Index, unit.Gen);
            Assert.True(bones.TryMuzzle(of, 0, 0, camera, out Vector3 tip) & bones.TryMuzzle(of, 0, 0, unit.Pos, out Vector3 near));
            return tip == near;
        })];
        selection.Update(poses, now);
        selection.Take(frame);
        selection.SetLevels(view, 1000, far: false);
        var seen = new UnitDraws();
        selection.Select(view, seen);
        Assert.Equal(now.UnitCount, seen.Units);
        HashSet<uint> rigid = [.. seen.Found.ToArray().Where(e => (e & UnitEntry.FrameRow) == 0)];
        for (int k = 0; k < now.UnitCount; k++)
            Assert.True(raised[k] != rigid.Contains((uint)k), $"{Db[now.Units[k].Bp].Id}, {away[k % away.Length]} away: drawn {(rigid.Contains((uint)k) ? "as it was built" : "from bones")}, its shot is not");
        Assert.Contains(true, raised);
        Assert.Contains(false, raised);
    });
}

/// <summary>The tests of <see cref="UnitBonesTests"/> that set what a model is drawn from: they run alone (<see cref="ModelSwitches"/>).</summary>
[Collection(ModelSwitches.Name)]
public class UnitBonesSwapTests
{
    static readonly BlueprintDb Db = PoseTableTests.Db;

    /// <summary>The mouth of every barrel in the pose of the frame against the matrices of <see cref="UnitRig"/>: raised, sliding back, on the turret as built from afar; and
    /// none where the weapon aims elsewhere than the turret.</summary>
    [Fact]
    public void AShotLeavesTheBarrelAsItIsDrawn() => UnitGpu.Run(device =>
    {
        var hills = PoseTableTests.Hills;
        using var pool = new MeshPool(device, Db);
        int nitrous = Db.IndexOf("uef_t2_amphibious_tank");
        UnitModels.SetSwap(Db[nitrous].Id, "nitrous"); // no unit is born with it
        try { Assert.True(pool[nitrous].BoneCount > 0); }
        finally { UnitModels.SetSwap(Db[nitrous].Id, ""); }
        pool.Fill(Enumerable.Range(0, Db.Count));
        using var poses = new PoseTable(Db, hills, 0);
        SimSnapshot before = PoseTableTests.Crowd(4, 1200, hills), now = PoseTableTests.Crowd(5, 1200, hills);
        const float part = 0.4f, time = 7.3f;
        // Two builders make a barrel that is a part of its own (UnitModels.cs, UnitModels.Nitrous.cs): 12 of each unit that has one, whoever is in the crowd.
        int[] guns = Enumerable.Range(0, Db.Count).Where(bp => pool[bp].Turret == (uint)TurretMode.Weapon && pool.RigOf(bp) is { } r && r.Parts.Any(p => p.OnTurret && p.Channel is RigChannel.Pitch or RigChannel.Recoil)).ToArray();
        Assert.Superset(new HashSet<int> { Db.IndexOf("uef_t1_tank"), nitrous }, guns.ToHashSet());
        for (int i = 0; i < guns.Length * 12; i++) before.Units[i].Bp = now.Units[i].Bp = guns[i % guns.Length];
        for (int k = 0; k < now.UnitCount; k++)
            for (int w = 0; w < UnitStore.MaxWeapons; w++)
                before.Weapons[k * UnitStore.MaxWeapons + w] = now.Weapons[k * UnitStore.MaxWeapons + w] =
                    new WeaponView { Yaw = now.Units[k].TurretHeading, Pitch = 0.1f * (k % 7) - 0.1f, ShotTick = k % 3 == 0 ? 4 : k % 3 == 1 ? 3 : -1 };
        poses.Build(before, null);
        poses.Build(now, before);
        var frame = new FrameUnits();
        var bones = new UnitBones(pool, frame, hills);
        bones.Begin(poses, before, now, part, time);
        var (raised, back, plain, second) = (0, 0, 0, 0);
        for (int k = 0; k < now.UnitCount; k++)
        {
            ref readonly UnitView unit = ref now.Units[k];
            var of = new UnitHandle(unit.Index, unit.Gen);
            var (muzzles, turrets) = pool.MuzzlesOf(unit.Bp);
            int weapons = Math.Min(Db[unit.Bp].Weapons.Length, UnitStore.MaxWeapons);
            if (muzzles!.Length == 0 || weapons == 0 || turrets == 0 || pool[unit.Bp].Turret != (uint)TurretMode.Weapon)
            {
                Assert.False(bones.TryMuzzle(of, 0, 0, unit.Pos, out _));
                continue;
            }
            ModelRig? rig = pool.RigOf(unit.Bp);
            UnitRow row = SpecialUnits.Moving(poses.At(unit.Index, part), pool[unit.Bp], time, unit.Index), far = row;
            if (rig != null) { bones.Take(unit.Index, unit.Bp); row = frame.Rows[^1]; }
            for (int shot = 0; shot < weapons * muzzles.Length; shot++)
            {
                int weapon = shot % weapons, barrel = shot + muzzles.Length, turret = Math.Min(weapon, turrets - 1);
                MuzzleTip muzzle = muzzles[shot % muzzles.Length];
                WeaponView aims = now.WeaponOf(k, Math.Min(turret, weapons - 1));
                UnitPart? gun = rig?.Parts.FirstOrDefault(p => p.OnTurret && p.Channel is RigChannel.Pitch or RigChannel.Recoil && p.Pivot == muzzle.Pivot);
                Matrix4x4 moved = Matrix4x4.Identity;
                Assert.Equal(muzzle.Pitches, gun?.Channel == RigChannel.Pitch); // no barrel misses its part
                if (gun != null)
                {
                    float slide = UnitRig.Recoil(UnitRig.SinceShot(aims.ShotTick, before.Tick + part), gun.Amount);
                    moved = Matrix4x4.CreateTranslation(0, 0, -slide) * UnitRig.About(gun.Pivot, Matrix4x4.CreateRotationX(-aims.Pitch), Matrix4x4.Identity);
                    if (aims.Pitch != 0) raised++;
                    if (slide > 0.02f) back++;
                }
                else plain++;
                if (turret > 0) second++;
                string who = $"{Db[unit.Bp].Id}, weapon {weapon}, barrel {barrel}";
                Assert.True(bones.TryMuzzle(of, weapon, barrel, unit.Pos, out Vector3 near), who);
                Close(Vector3.Transform(muzzle.Tip, moved * OnTurret(row, turret)), near, who);
                Assert.True(bones.TryMuzzle(of, weapon, barrel, unit.Pos + new Vector3(0, 200, 0), out Vector3 distant), who);
                bool always = rig != null && rig.Ship != default; // a ship on its legs has its parts as far as it is seen
                Close(Vector3.Transform(muzzle.Tip, always ? moved * OnTurret(row, turret) : OnTurret(far, turret)), distant, who + " from afar");
            }
            now.Weapons[k * UnitStore.MaxWeapons].Yaw += 1;
            Assert.False(bones.TryMuzzle(of, 0, 0, unit.Pos, out _));

            Matrix4x4 OnTurret(UnitRow stands, int turret)
            {
                Matrix4x4 body = PoseRules.Body(stands.Position, stands.Rotation), turned = PoseRules.Turret(body, stands.TurretYaw);
                Vector4 at = pool[now.Units[k].Bp].Pivots[turret];
                turned.Translation = Vector3.Transform(new Vector3(at.X, at.Y, at.Z), body);
                return turned;
            }
        }
        Assert.True(raised >= 8 * guns.Length && back >= 3 * guns.Length && plain > 20 && second > 5, $"{raised} raised, {back} sliding back, {plain} of a rigid turret, {second} on a second turret");

        static void Close(Vector3 rule, Vector3 found, string who) => Assert.True(Vector3.Distance(rule, found) < 0.01f, $"{who}: {found}, not {rule}");
    });
}
