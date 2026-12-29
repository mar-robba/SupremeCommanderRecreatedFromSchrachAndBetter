using System.Numerics;
using Rts.Client.Rendering;
using Rts.Client.Rendering.Cad;
using Rts.Sim;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Map;
using Rts.Sim.Orders;
using Rts.Sim.Snapshot;
using Rts.Sim.World;
using Xunit;
using Xunit.Abstractions;

namespace Rts.Client.Tests;

/// <summary>(Track C, G6) Aim before fire, on the hover tank's test unit: at every shot of the simulation the barrel as the game draws it
/// (simulation → snapshot → drivers) points at the aim point, and the shot starts at its mouth.</summary>
public class CadAimTests(ITestOutputHelper output)
{
    private const float Ground = 10, Distance = 12, Tolerance = 3.05f, Deg = 180 / MathF.PI;

    /// <summary>A shot: the angles in degrees between the drawn barrel and the line the aim point is on; <c>Mouth</c> = the way from the
    /// shot's start as drawn to the drawn mouth (0 = the game starts it there; else the game took the simulation's muzzle).</summary>
    private readonly record struct Shot(int Tick, int Weapon, int Barrel, float Yaw, float Pitch, float FromMouth, float Mouth);

    /// <summary>The tank at the centre looking along +x, the cube <paramref name="degrees"/> off its nose and <paramref name="far"/>
    /// away, on ground <paramref name="height"/> above the tank's: an even slope from one to the other, so no ridge is in the way.</summary>
    private List<Shot> Fight(float degrees, float height = 0, int ticks = 150, string model = "carro_hover", float far = Distance, bool likeItself = false, int idle = 0)
    {
        var asset = CadAsset.Load(model, Folder(model));
        var unit = CadTestUnits.Make(asset, Folder(model));
        var foe = likeItself ? CadTestUnits.Make(asset, Folder(model)) : CadTestUnits.TargetOf(unit);
        if (likeItself) foe.Id = "stage_target";
        foe.MaxHealth = 1e7f;
        var db = BlueprintDb.LoadDirectory(DataPaths.UnitBlueprintDir, extra: [unit, foe]);

        const int size = 64;
        var mid = new Vector2(32, 32);
        float distance = MathF.Min(far, 0.95f * unit.Weapons[0].Range); // a small model reaches less far
        var toward = new Vector2(MathF.Cos(degrees / Deg), MathF.Sin(degrees / Deg));
        var at = mid + distance * toward;
        var heights = new float[(size + 1) * (size + 1)];
        for (int z = 0; z <= size; z++)
            for (int x = 0; x <= size; x++)
                heights[z * (size + 1) + x] = Ground + height * Math.Clamp(Vector2.Dot(new Vector2(x, z) - mid, toward) / distance, 0, 1);
        var terrain = new Terrain(size, size, heights, 0f, [], [mid, at], 1);
        var world = new SimWorld(db, terrain, [new Army { Index = 0, Team = 0 }, new Army { Index = 1, Team = 1 }], 7, unitCapacity: 16, projectileCapacity: 1024);
        var sim = new Simulation(world);
        var me = world.SpawnUnit(db.IndexOf(unit.Id), 0, mid, 0);
        var them = UnitHandle.None; // comes after <paramref name="idle"/> ticks, so the idle scans are somewhere else

        var pose = new CadPose(asset, asset.FitScale(unit.Visual.Size));
        var muzzles = new CadMuzzles(pose);
        var animator = new CadAnimator();
        var matrices = new Matrix4x4[pose.Asset.Nodes.Length];
        var tips = new List<CadTip>();
        var seen = new HashSet<int>();
        var barrels = new int[UnitStore.MaxWeapons];
        var shots = new List<Shot>();
        SimSnapshot? prev = null;

        // a weapon only the hull can bring there gets the time of that turn on top: a long body on legs turns a few degrees a second
        float Turn(WeaponBlueprint g) => !g.HullAimed || (degrees >= g.YawMin && degrees <= g.YawMax) ? 0
            : MathF.Min(MathF.Abs(DMath.AngleDiff(degrees / Deg, g.YawMin / Deg)), MathF.Abs(DMath.AngleDiff(degrees / Deg, g.YawMax / Deg))) * Deg;
        ticks += (int)MathF.Ceiling(unit.Weapons.Max(Turn) / unit.Movement.TurnRate / UnitRig.TickSeconds);

        for (int tick = 0; tick < idle + ticks; tick++)
        {
            if (tick == idle) them = world.SpawnUnit(db.IndexOf(foe.Id), 1, at, 0);
            sim.Step(tick == idle ? [new SetFireStateCommand(1, [them], FireState.HoldFire)] : []);
            var cur = new SimSnapshot { Units = new UnitView[2], Weapons = new WeaponView[2 * UnitStore.MaxWeapons], Projectiles = new ProjectileView[64], Props = new PropView[2] };
            SnapshotWriter.Write(world, cur);
            int k = cur.SlotToView[me.Index];
            var v = cur.Units[k];
            var place = Matrix4x4.CreateRotationY(MathF.PI / 2 - v.Heading) * Matrix4x4.CreateTranslation(v.Pos);
            var signals = GameSignals.Of(prev, cur, k, cur.Tick, db, place, null);
            animator.BeginFrame(cur.Tick);
            animator.Animate(pose, me.Index, me.Generation, signals, matrices);
            tips.Clear();
            muzzles.Record(matrices, place, tips);
            prev = cur;

            var p = world.Projectiles;
            for (int n = 0; n < p.AliveCount; n++)
            {
                int i = p.AliveList[n];
                if (!seen.Add(p.Id[i]) || p.Army[i] != 0) continue;
                int w = p.WeaponIndex[i];
                var marks = CadMarkers.OfWeapon(asset, w).SelectMany(m => m.PointsMm.Select(_ => m.Node)).ToArray();
                int barrel = barrels[w]++ % marks.Length, node = marks[barrel];
                var drawn = Vector3.Normalize(Vector3.TransformNormal(Vector3.TransformNormal(pose.Drivers.ModelledBarrel(node), matrices[node]), place));
                int first = 0;
                for (int b = 0; b < w; b++) first += muzzles.Barrels(b);
                var mouth = tips[first + barrel].Pos;

                var origin = new Vector3(v.Pos.X, v.Pos.Y + unit.Visual.Size.Y * 0.6f, v.Pos.Z); // where the simulation aims from
                var (yaw, pitch) = Angles(p.TargetPos[i] - origin);
                var (yaw2, pitch2) = Angles(drawn);
                bool found = muzzles.Find(tips, 0, w, barrel, signals.Aims[w].Yaw, UnitRenderer.MuzzleYawTolerance, out _);
                float off = MathF.Acos(Math.Clamp(Vector3.Dot(drawn, Vector3.Normalize(p.TargetPos[i] - mouth)), -1, 1)) * Deg;
                // a launcher fires upwards: its bearing counts, not its elevation
                shots.Add(new Shot(tick, w, barrel, MathF.Abs(DMath.AngleDiff(yaw, yaw2)) * Deg, w == 1 ? 0 : MathF.Abs(pitch - pitch2) * Deg,
                    w == 1 ? 0 : off, found ? 0 : Vector3.Distance(WeaponSystemMuzzle(v, unit, w, barrel, signals.Aims[w].Yaw), mouth)));
            }
        }
        foreach (var g in shots.GroupBy(s => s.Weapon).OrderBy(g => g.Key))
            output.WriteLine(FormattableString.Invariant(
                $"{degrees,4:0}° h{height,4:0.0} idle {idle,2} w{g.Key}: {g.Count(),3} shots, first tick {g.Min(s => s.Tick) - idle}, yaw ≤ {g.Max(s => s.Yaw):0.0}°, pitch ≤ {g.Max(s => s.Pitch):0.0}°, from the mouth ≤ {g.Max(s => s.FromMouth):0.0}°, sim muzzle used {g.Count(s => s.Mouth > 0)} times, ≤ {g.Max(s => s.Mouth):0.00} from the drawn mouth"));
        return shots;
    }

    /// <summary>The models of the repository and of its working folder <c>cadlab/</c> (not committed).</summary>
    private static string Lab => Path.GetFullPath(Path.Combine(DataPaths.UnitBlueprintDir, "..", "..", "..", "cadlab"));
    private static string Folder(string model) => Directory.Exists(Path.Combine(CadAsset.Root, model)) ? CadAsset.Dir(model) : Path.Combine(Lab, model);

    public static TheoryData<string> Armed()
    {
        var names = CadAsset.Names().Concat(Directory.Exists(Lab) ? Directory.GetDirectories(Lab).Select(d => Path.GetFileName(d)!) : []);
        var data = new TheoryData<string>();
        foreach (var name in names.Distinct().Order(StringComparer.Ordinal))
            if (CadAsset.TryGet(name, out var a, out _, Folder(name)) && a!.Manifest.Markers.Count > 0) data.Add(name);
        return data;
    }

    /// <summary>The same rule in yaw on every model with weapons that is here.</summary>
    [Theory]
    [MemberData(nameof(Armed))]
    public void EveryArmedModelShootsAlongItsBarrels(string model)
    {
        var asset = CadAsset.Load(model, Folder(model));
        var armed = asset.Manifest.Markers.Keys.Where(k => k < UnitStore.MaxWeapons).ToArray();
        output.WriteLine($"{model}: weapons {string.Join(' ', armed)}");
        foreach (float degrees in new[] { 0f, 90, 180 })
        {
            var shots = Fight(degrees, model: model);
            foreach (int w in armed) Assert.Contains(shots, s => s.Weapon == w);
            Assert.All(shots.Where(s => armed.Contains(s.Weapon)), s => Assert.True(s.Yaw <= Tolerance && s.Mouth == 0, $"{degrees}°: {s}"));
        }
    }

    private static Vector3 WeaponSystemMuzzle(in UnitView v, UnitBlueprint bp, int w, int barrel, float yaw) =>
        Rts.Sim.Systems.WeaponSystem.MuzzleWorld(new Vector2(v.Pos.X, v.Pos.Z), v.Pos.Y, yaw, bp.Weapons[w].Muzzles[barrel % bp.Weapons[w].Muzzles.Length]);

    private static (float Yaw, float Pitch) Angles(Vector3 d) => (MathF.Atan2(d.Z, d.X), MathF.Atan2(d.Y, MathF.Sqrt(d.X * d.X + d.Z * d.Z)));

    /// <summary>The launcher (w1) and the missiles beside the sensor pod (w3) sit on the turret the cannons turn: they ride
    /// that mount and take its arc.</summary>
    [Fact]
    public void TheTurretsLaunchersRideTheCannonsMount()
    {
        var guns = CadTestUnits.Make(CadAsset.Load("carro_hover", Folder("carro_hover")), Folder("carro_hover")).Weapons;
        Assert.Equal([-1, 0, -1, 0], guns.Select(g => g.RidesWeapon));
        Assert.Equal((guns[0].YawMin, guns[0].YawMax, guns[0].HullAimed), (guns[1].YawMin, guns[1].YawMax, guns[1].HullAimed));
        Assert.Equal((guns[0].YawMin, guns[0].YawMax, guns[0].HullAimed), (guns[3].YawMin, guns[3].YawMax, guns[3].HullAimed));
    }

    /// <summary>The sim's arc against the drawing's own rule for a joint (<see cref="CadAim.Yaw"/>): a turn inside the arc is
    /// a value inside the joint's limits, one past it is not. Unequal limits, the axis up and down.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void TheArcIsOnTheSideTheJointTurnsTo(int up)
    {
        var asset = new CadAsset
        {
            Nodes = [new CadNode(), new CadNode { Name = "mount", Parent = 0, Axis = new Vector3(0, 0, up), Min = -10, Max = 40 }],
            Manifest = new CadManifest(),
        };
        asset.Manifest.Drivers.Add(("mount", new CadDriverRule(new CadDriver(CadDriverKind.WeaponYaw, 0), null)));
        var arc = CadTestUnits.YawArc(asset, 0, [1]);
        Assert.Equal(up > 0 ? (-40f, 10f) : (-10f, 40f), arc);
        var (min, max) = arc!.Value;
        foreach (float turn in new[] { min + 1, max - 1, min - 1, max + 1 })
        {
            // a unit heading +z has the model's frame: a turn to the right of the simulation from there
            var dir = new Vector3(MathF.Cos(MathF.PI / 2 + turn / Deg), 0, MathF.Sin(MathF.PI / 2 + turn / Deg));
            float value = CadAim.Yaw(CadFrame.Axis(new Vector3(0, 0, up)), dir);
            Assert.Equal(turn > min && turn < max, value > -10 && value < 40);
        }
        Assert.Null(CadTestUnits.YawArc(asset, 1, [1]));
    }

    /// <summary>The elevation arc is on the side the joint raises to (<see cref="CadAim.Pitch"/>, the value the drawing gives the joint).
    /// Unequal limits, the axis to the left and to the right.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void TheElevationArcIsOnTheSideTheJointRaisesTo(int side)
    {
        var asset = new CadAsset
        {
            Nodes = [new CadNode(), new CadNode { Name = "gun", Parent = 0, Axis = new Vector3(0, side, 0), Min = -10, Max = 40 }],
            Manifest = new CadManifest(),
        };
        asset.Manifest.Drivers.Add(("gun", new CadDriverRule(new CadDriver(CadDriverKind.WeaponPitch, 0), null)));
        var arc = CadTestUnits.PitchArc(asset, 0, [1]);
        Assert.True(arc is (-10f, 40f) or (-40f, 10f), arc.ToString());
        var (min, max) = arc!.Value;
        foreach (float elevation in new[] { min + 1, max - 1, min - 1, max + 1 })
        {
            var dir = new Vector3(0, MathF.Sin(elevation / Deg), MathF.Cos(elevation / Deg));
            float value = CadAim.Pitch(CadFrame.Axis(new Vector3(0, side, 0)), dir);
            Assert.Equal(elevation > min && elevation < max, value > -10 && value < 40);
        }
        Assert.Null(CadTestUnits.PitchArc(asset, 1, [1]));
    }

    /// <summary>A mount on a part that is modelled turned (a spine curved at rest): its barrel is modelled along both rests,
    /// its value counts from that part's ahead, and the arc of the simulation is turned with it.</summary>
    [Fact]
    public void AMountOnACurvedBodyIsAimedFromWhereTheBodyPoints()
    {
        var asset = new CadAsset
        {
            Nodes =
            [
                new CadNode(),
                new CadNode { Name = "spine", Parent = 0, Axis = new Vector3(0, 0, 1), Rest = 20, Min = -40, Max = 40 },
                new CadNode { Name = "mount", Parent = 1, Axis = new Vector3(0, 0, 1), Rest = -35, Min = -150, Max = 150 },
            ],
            Manifest = new CadManifest(),
        };
        asset.Manifest.Drivers.Add(("mount", new CadDriverRule(new CadDriver(CadDriverKind.WeaponYaw, 0), null)));
        var drivers = new CadDrivers(asset, [Vector3.UnitY, Vector3.UnitY, Vector3.UnitY]);
        var barrel = drivers.ModelledBarrel(2);
        Assert.Equal(-15, MathF.Atan2(barrel.X, barrel.Z) * Deg, 3);
        // the unit heads +z, the target 50° to the model's left of it (+x): 30° past where the body points
        var aim = new AimChannel(MathF.PI / 2 - 50 / Deg, 0, true);
        var signals = MotionSignals.Still(Matrix4x4.Identity).With([aim]);
        Assert.Equal(30, drivers.Target(2, 0, signals, Matrix4x4.Identity, 0, 0, 0.1f).Value, 3);
        // the simulation's degrees go to the right: the spine holds the arc 20° to the left
        Assert.Equal((-170f, 130f), CadTestUnits.YawArc(asset, 0, [2]));
    }

    /// <summary>A barrel that spins is modelled along the axis it spins about, whichever way the sheet points that axis.</summary>
    [Fact]
    public void ASpinningBarrelIsModelledAlongItsAxis()
    {
        var axis = Vector3.Normalize(new Vector3(0, -0.07f, -1));
        var asset = new CadAsset
        {
            Nodes = [new CadNode(), new CadNode { Name = "canne", Parent = 0, Min = -1440, Max = 1440 }],
            Manifest = new CadManifest(),
        };
        asset.Manifest.Drivers.Add(("canne", new CadDriverRule(new CadDriver(CadDriverKind.Spin, -1, A: 720), null)));
        var barrel = new CadDrivers(asset, [Vector3.UnitY, axis]).ModelledBarrel(1);
        Assert.Equal(-axis, barrel);
    }

    /// <summary>A target up or down a slope: every shot of the cannons leaves a barrel raised or lowered to it, and the first comes.</summary>
    [Theory]
    [InlineData(0, 2.5f)]
    [InlineData(0, -1.2f)]
    [InlineData(90, 2.5f)]
    [InlineData(180, -1.2f)]
    public void OnASlopeTheBarrelIsRaisedOrLoweredBeforeTheShot(float degrees, float height)
    {
        var shots = Fight(degrees, height).Where(s => s.Weapon == 0).ToList();
        Assert.NotEmpty(shots);
        Assert.All(shots, s => Assert.True(s.Yaw <= Tolerance && s.Pitch <= Tolerance && s.Mouth == 0, s.ToString()));
    }

    /// <summary>(G6) The remote guns raise their barrels 0..15° and cannot lower them: how far off they fire on flat ground, at the
    /// stage's cube and at a unit like itself. Numbers for the owner; nothing is widened.</summary>
    [Fact]
    public void MeasureTheRemoteGuns()
    {
        var table = new List<string>();
        foreach (bool likeItself in new[] { false, true })
            foreach (float far in new[] { 3f, 5, 8, 12, 16, 20 })
            {
                var mine = Fight(0, far: far, likeItself: likeItself).Where(s => s.Weapon == 2).ToList();
                if (table.Count == 0) table.Add($"range {CadTestUnits.Make(CadAsset.Load("carro_hover", Folder("carro_hover")), Folder("carro_hover")).Weapons[2].Range:0.0}");
                table.Add($"{(likeItself ? "tank" : "cube")} at {far,2}: {mine.Count,2} shots, from the mouth ≤ {(mine.Count == 0 ? 0 : mine.Max(s => s.FromMouth)):0.0}°");
            }
        foreach (var line in table) output.WriteLine("REMOTE " + line);
    }

    /// <summary>Every weapon of the tank, with the enemy appearing at several moments of the idle scans (periods of 7 and 9 s).</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(45)]
    [InlineData(90)]
    [InlineData(180)]
    public void EveryShotLeavesABarrelThatPointsAtTheEnemy(float degrees)
    {
        foreach (int idle in new[] { 0, 17, 35, 52, 70 })
        {
            var shots = Fight(degrees, idle: idle);
            foreach (int w in new[] { 0, 1, 2, 3 }) Assert.Contains(shots, s => s.Weapon == w); // the first shot does come
            Assert.All(shots, s => Assert.True(s.Yaw <= Tolerance && s.Pitch <= Tolerance && s.Mouth == 0, $"idle {idle}: {s}"));
        }
    }

    /// <summary>Only the remote guns, whose own joints scan, make their shot wait at a new target.</summary>
    [Fact]
    public void OnlyTheScanningBarrelsWait()
    {
        var guns = CadTestUnits.Make(CadAsset.Load("carro_hover", Folder("carro_hover")), Folder("carro_hover")).Weapons;
        Assert.Equal([0f, 0f, 2f, 0f], guns.Select(g => g.AimDelay));
    }
}
