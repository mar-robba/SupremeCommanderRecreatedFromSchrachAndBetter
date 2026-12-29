using System.Numerics;
using System.Text.Json;
using Rts.Sim.Data;
using Rts.Sim.World;

namespace Rts.Client.Rendering.Cad;

/// <summary>
/// (Track C, G1b) A unit of the simulation made in memory from any CAD model folder, to watch the model live: it moves,
/// aims, shoots, is hit and dies (rendering.md "CAD models"). Never written to disk, only in the database of a sandbox
/// started with <c>--cad-test NAME[,NAME...]|all</c> (<see cref="GameApp"/>, <see cref="BlueprintDb.LoadDirectory"/>'s extra
/// blueprints): no factory builds it, no faction has it, and such a session writes no save and no replay
/// (<see cref="Persistence.GameRecording"/>). A model without <c>model.json</c> is measured from the header of its glb
/// (<see cref="GlbReader.ReadBoxes"/>), so listing ten heavy models loads none of them.
/// </summary>
public static class CadTestUnits
{
    /// <summary>Reserved prefix of the ids. The text before its '_' becomes the faction ("cadtest"), which no army has.</summary>
    public const string Prefix = "cadtest_";
    /// <summary>World units per metre: the hover tank's scale in the game, for every model, so sizes compare.</summary>
    public const float UnitsPerMetre = 0.22f;
    /// <summary>A model shorter than this on its longest side is drawn at this length, or it could not be seen.</summary>
    public const float MinLength = 1.5f;
    /// <summary>Up to this many test units are loaded at the session's start, more only when clicked or seen.</summary>
    public const int PreloadMax = 2;

    public static string IdOf(string name) => Prefix + string.Concat(name.Select(c => char.IsAsciiLetterOrDigit(c) ? char.ToLowerInvariant(c) : '_'));
    public static bool Is(UnitBlueprint bp) => bp.Id.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase);
    public static bool In(BlueprintDb db) => db.All.Any(Is);

    /// <summary>The database of a sandbox with the test units of <paramref name="spec"/> (names, or <c>all</c>). A model named
    /// that cannot be used stops the start with one line; with <c>all</c> it is left out with a warning.</summary>
    public static BlueprintDb Database(string unitDir, string spec)
    {
        var names = CadAsset.Names();
        bool all = spec.Equals("all", StringComparison.OrdinalIgnoreCase);
        var asked = all ? names : spec.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct().ToArray();
        if (asked.Length == 0) throw new StageError("--cad-test: no model folders" + (CadAsset.ExtraRoot == null ? " (--cad-dir DIR adds a folder of models)" : ""));
        var list = Units(asked, all, name => names.Contains(name) ? Make(name, CadAsset.Dir(name))
            : throw new FileNotFoundException($"no such model folder (there are: {string.Join(", ", names)}); --cad-dir DIR adds a folder of models"));
        foreach (var bp in list) Console.WriteLine($"cad-test: {bp.Id}: {Line(bp)}");
        return BlueprintDb.LoadDirectory(unitDir, extra: list);
    }

    /// <summary>The units of the models <paramref name="asked"/>, by the rule of <see cref="Database"/>. Two folders may give one id
    /// (<c>a-b</c> and <c>a_b</c>): the second cannot be used.</summary>
    public static List<UnitBlueprint> Units(IEnumerable<string> asked, bool all, Func<string, UnitBlueprint> make)
    {
        var list = new List<UnitBlueprint>();
        var folderOf = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var name in asked)
        {
            try
            {
                if (folderOf.TryGetValue(IdOf(name), out var other)) throw new IOException($"its unit would be {IdOf(name)}, the same as the one of the folder '{other}': rename one of the two");
                list.Add(make(name));
                folderOf[IdOf(name)] = name;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
            {
                if (!all) throw new StageError($"--cad-test {name}: {e.Message}");
                Console.WriteLine($"cad: WARNING no test unit for '{name}': {e.Message}");
            }
        }
        return list;
    }

    /// <summary>What a list shows of a test unit.</summary>
    public static string Line(UnitBlueprint bp)
    {
        var w = bp.Weapons.Length > 0 ? bp.Weapons[0] : null;
        return FormattableString.Invariant($"{bp.Description}; health {bp.MaxHealth:0}, {(w == null ? "no weapon" : $"damage {bp.Weapons.Length} x {w.Damage:0.#} every {1 / w.RateOfFire:0.0#} s, range {w.Range:0.#}")}, speed {bp.Movement.MaxSpeed:0.0#}");
    }

    /// <summary>The blueprint of the model in <paramref name="dir"/>.</summary>
    public static UnitBlueprint Make(string name, string dir)
    {
        if (File.Exists(System.IO.Path.Combine(dir, "model.json"))) // markers and virtual joints need the vertices
            return Make(CadAsset.TryGet(name, out var a, out var error, dir) ? a! : throw new CadFormatException(name, "model", error), dir);
        var glb = GlbReader.ReadBoxes(System.IO.Path.Combine(dir, name + ".glb"));
        var sheet = KinematicSheet.Load(System.IO.Path.Combine(dir, name + ".cinematica.txt"), glb.Pieces.Length);
        bool isStatic = CadManifest.Default(name, glb, sheet, out _).FitBox == "static";
        var (min, max) = glb.BoundsCad();
        var (fmin, fmax) = glb.BoundsCad(p => !isStatic || !sheet.PieceJoint.ContainsKey(p.Index));
        // (G3) legs are recognized from the vertices: only a sheet with a joint on a joint may have them
        var walker = sheet.Joints.Any(j => j.Parent != null) && CadAsset.TryGet(name, out var read, out _, dir) ? read : null;
        return Make(name, min, max, fmin, fmax, dir, [], false, false, legs: walker == null ? null : Legs(walker));
    }

    /// <summary>The same of a model already loaded (the stage's own copy); <paramref name="dir"/> = where its <c>test.json</c> may be.</summary>
    public static UnitBlueprint Make(CadAsset asset, string dir)
    {
        var (min, max) = asset.Glb.BoundsCad();
        var (fmin, fmax) = asset.FitBoundsCad();
        // a weapon of the simulation is a slot of the drivers: a slot with no marker below one with a marker is a weapon too
        var marked = asset.Manifest.Markers.Keys.Where(k => k < UnitStore.MaxWeapons).ToArray();
        var keys = Enumerable.Range(0, marked.Length == 0 ? 0 : marked.Max() + 1).ToArray();
        var weapons = keys.Select(k => CadMarkers.OfWeapon(asset, k)).ToArray();
        IEnumerable<int> Barrels(int i) => i < weapons.Length ? weapons[i].Select(m => m.Node) : [];
        var arcs = (keys.Length > 0 ? keys : [0]).Select((k, i) => YawArc(asset, k, Barrels(i))).ToArray();
        var pitches = (keys.Length > 0 ? keys : [0]).Select((k, i) => PitchArc(asset, k, Barrels(i))).ToArray();
        var rides = keys.Select((k, i) => arcs[i] == null && YawMount(asset, k, Barrels(i)) is { } m ? Array.IndexOf(keys, m) : -1).ToArray();
        for (int i = 0; i < rides.Length; i++)
            if (rides[i] >= 0 && arcs[rides[i]] != null) arcs[i] = arcs[rides[i]]; // it turns as far as what carries it
            else rides[i] = -1;
        return Make(asset.Name, min, max, fmin, fmax, dir, weapons.Select(w => w.SelectMany(m => m.PointsMm).ToArray()).ToArray(),
            asset.Manifest.Drivers.Count > 0, asset.Manifest.Effects.Any(e => e.Effect == "thrusters"), arcs, pitches, rides,
            keys.Select((k, i) => AimDelay(asset, k, Barrels(i))).ToArray(), Legs(asset));
    }

    /// <summary>(G6) How far the joints of the model turn weapon <paramref name="weapon"/> from the hull's nose, in the simulation's
    /// degrees (positive = to the right); null = no joint turns it, only the hull can. Per barrel (<paramref name="barrels"/> = the
    /// nodes of its muzzles) the limits of the <c>weapon:k:yaw</c> joints on the way to the hull add up; the weapon has what all
    /// its barrels reach. −180..180 = all round. A weapon without a muzzle is taken at its deepest aiming joint.</summary>
    public static (float Min, float Max)? YawArc(CadAsset a, int weapon, IEnumerable<int> barrels) =>
        // a positive turn about CAD up goes left, one of the simulation right
        Arc(a, weapon, barrels, CadDriverKind.WeaponYaw, node => node.Axis.Z > 0);

    /// <summary>(G6) The other weapon whose <c>weapon:k:yaw</c> joint carries all the barrels of <paramref name="weapon"/> (the nearest
    /// one above each muzzle), null = none. For a weapon with no yaw joint of its own (<see cref="YawArc"/>).</summary>
    public static int? YawMount(CadAsset a, int weapon, IEnumerable<int> barrels)
    {
        int? Above(int n)
        {
            for (; n >= 0; n = a.Nodes[n].Parent)
                foreach (var (joint, r) in a.Manifest.Drivers)
                    if (joint == a.Nodes[n].Name && r.Primary.Kind == CadDriverKind.WeaponYaw && r.Primary.Weapon != weapon) return r.Primary.Weapon;
            return null;
        }
        var found = barrels.Distinct().Select(Above).Distinct().ToList();
        return found.Count == 1 ? found[0] : null;
    }

    /// <summary>(G6) <see cref="WeaponBlueprint.AimDelay"/> of weapon <paramref name="weapon"/>: the longest way one of the joints that
    /// aim its barrels may have to go at a new target because it was doing something else while idle (the rule has a fallback: a
    /// scan, rest), at the drawn speed. 0 = its joints follow the simulation always.</summary>
    public static float AimDelay(CadAsset a, int weapon, IEnumerable<int> barrels)
    {
        float delay = 0;
        foreach (int end in barrels.Distinct())
            for (int n = end; n >= 0; n = a.Nodes[n].Parent)
                foreach (var (joint, r) in a.Manifest.Drivers)
                {
                    var d = r.Primary;
                    if (joint != a.Nodes[n].Name || r.Fallback == null || d.Weapon != weapon) continue;
                    var node = a.Nodes[n];
                    float range = node.Max - node.Min;
                    if (d.Kind == CadDriverKind.WeaponYaw) // all round: never more than half a turn
                        delay = MathF.Max(delay, (CadPose.Wraps(node) ? 180 : range) / CadDrivers.YawRate);
                    else if (d.Kind == CadDriverKind.WeaponPitch) // from rest to the far end of the joint
                        delay = MathF.Max(delay, (r.Fallback.Kind == CadDriverKind.Scan ? range
                            : MathF.Max(MathF.Abs(node.Rest - node.Min), MathF.Abs(node.Max - node.Rest))) / CadDrivers.PitchRate);
                }
        return delay;
    }

    /// <summary>(G6) The same in elevation, degrees over the horizontal, from the <c>weapon:k:pitch</c> joints (their value is the
    /// barrel's elevation, <see cref="CadAim.Pitch"/>); null = no joint raises it: no limit.</summary>
    public static (float Min, float Max)? PitchArc(CadAsset a, int weapon, IEnumerable<int> barrels) =>
        Arc(a, weapon, barrels, CadDriverKind.WeaponPitch, node => Vector3.Cross(CadFrame.Axis(node.Axis), Vector3.UnitZ).Y < 0);

    private static (float Min, float Max)? Arc(CadAsset a, int weapon, IEnumerable<int> barrels, CadDriverKind aim, Func<CadNode, bool> flipped)
    {
        bool Drives(int n, CadDriverKind kind)
        {
            foreach (var (joint, r) in a.Manifest.Drivers)
                if (joint == a.Nodes[n].Name)
                    return (r.Primary.Kind == kind && r.Primary.Weapon == weapon) || (r.Fallback?.Kind == kind && r.Fallback.Weapon == weapon);
            return false;
        }
        int Depth(int n) => n < 0 ? 0 : 1 + Depth(a.Nodes[n].Parent);

        var ends = barrels.Distinct().ToList();
        if (ends.Count == 0)
            ends = Enumerable.Range(0, a.Nodes.Length).Where(n => Drives(n, CadDriverKind.WeaponYaw) || Drives(n, CadDriverKind.WeaponPitch))
                .OrderByDescending(Depth).Take(1).ToList();
        float min = -180, max = 180;
        bool any = ends.Count > 0;
        foreach (int end in ends)
        {
            float lo = 0, hi = 0;
            bool turns = false;
            float modelled = 0; // the heading the joints that do not aim hold the chain at (a spine curved at rest)
            for (int n = end; n >= 0; n = a.Nodes[n].Parent)
            {
                var node = a.Nodes[n];
                if (!Drives(n, aim))
                {
                    if (aim == CadDriverKind.WeaponYaw && node.Kind == CadJointKind.Rotation && MathF.Abs(node.Axis.Z) > 0.9f)
                        modelled += flipped(node) ? -node.Rest : node.Rest;
                    continue;
                }
                bool other = flipped(node);
                lo += other ? -node.Max : node.Min;
                hi += other ? -node.Min : node.Max;
                turns = true;
            }
            any &= turns;
            lo += modelled;
            hi += modelled;
            if (hi - lo >= 360) continue;
            min = MathF.Max(min, lo);
            max = MathF.Min(max, hi);
        }
        return any && min <= max ? (min, max) : null;
    }

    /// <summary>(G3) The share of its legs' top walking speed a unit drives at: what is left is for the outer feet in a turn.</summary>
    public const float WalkSpeedShare = 0.8f;

    /// <summary>(G3) A unit with legs moves no faster than they do, or its planted feet skate: its speed is
    /// <see cref="WalkSpeedShare"/> of the gait's top at the drawn scale, its turn rate the most the outer feet follow at that
    /// speed (<see cref="CadTurnPace"/>). The values of the folder stay where they are lower; without legs they are not touched.</summary>
    private static Func<float, CadTestValues, CadTestValues> Legs(CadAsset asset) => (scale, v) =>
    {
        var pose = new CadPose(asset, scale);
        if (pose.Locomotion is not { Legs.Length: > 0, MaxWalkSpeed: > 0 } rig) return v;
        float speed = MathF.Min(v.Speed, WalkSpeedShare * rig.MaxWalkSpeed), low = 0, high = float.DegreesToRadians(v.TurnRate);
        for (int i = 0; i < 24; i++)
        {
            float yaw = 0.5f * (low + high);
            if (MathF.Max(CadTurnPace.Demand(pose, rig, speed, yaw), CadTurnPace.Demand(pose, rig, speed, -yaw)) <= 1f) low = yaw;
            else high = yaw;
        }
        return v with { Speed = speed, TurnRate = MathF.Min(v.TurnRate, float.RadiansToDegrees(low)) };
    };

    /// <summary>The same from the numbers alone: the box of the whole model and its fit box (CAD frame, metres), the muzzles
    /// per weapon (CAD mm; empty = one weapon, its muzzle at the front of the box, 60 % up) and each weapon's
    /// <see cref="YawArc"/> (none = only the hull aims it).</summary>
    public static UnitBlueprint Make(string name, Vector3 min, Vector3 max, Vector3 fitMin, Vector3 fitMax, string dir, Vector3[][] muzzles, bool drivers, bool hover,
        (float Min, float Max)?[]? arcs = null, (float Min, float Max)?[]? pitches = null, int[]? rides = null, float[]? delays = null,
        Func<float, CadTestValues, CadTestValues>? legs = null)
    {
        var metres = max - min; // CAD: X long, Y wide, Z high
        float longest = MathF.Max(metres.X, MathF.Max(metres.Y, metres.Z));
        if (!(longest > 0) || !float.IsFinite(longest)) throw new CadFormatException(name + ".glb", "box", "the model has no size");
        float s = MathF.Max(UnitsPerMetre, MinLength / longest);
        s = CadAsset.FitScale(CadFrame.PointM(fitMax - fitMin, s), fitMin, fitMax); // as drawn: larger when the base of a mast is tiny
        var box = Vector3.Max(CadFrame.PointM(metres, s), new Vector3(0.1f)); // width, height, length
        float lift = CadAsset.LiftM(min.Z) * s; // drawn standing on the ground, so hit and shooting there
        var centre = CadFrame.PointM(0.5f * (min + max), s) + new Vector3(0, lift, 0);
        var fit = CadFrame.PointM(fitMax - fitMin, s);
        var v = CadTestValues.Load(dir, box, Math.Max(1, muzzles.Length));
        if (legs != null) v = legs(s, v);

        // a blueprint's muzzles have X the other way round than the model frame and its hit boxes (combat.md "Hitboxes")
        static Vector3 Muzzle(Vector3 m) => new(-m.X, m.Y, m.Z);
        var front = Muzzle(new Vector3(centre.X, centre.Y + 0.1f * box.Y, centre.Z + 0.5f * box.Z));
        var guns = new WeaponBlueprint[v.Weapons];
        for (int k = 0; k < guns.Length; k++)
            guns[k] = Gun(k, v, k < muzzles.Length && muzzles[k].Length > 0 ? muzzles[k].Select(p => Muzzle(CadFrame.PointMm(p, s) + new Vector3(0, lift, 0))).ToArray() : [front],
                arcs != null && k < arcs.Length ? arcs[k] : null, pitches != null && k < pitches.Length ? pitches[k] : null,
                rides != null && k < rides.Length ? rides[k] : -1, delays != null && k < delays.Length ? delays[k] : 0);
        return new UnitBlueprint
        {
            Id = IdOf(name), Name = name + " (test)", Tech = 1, Categories = ["Mobile", "Land", "DirectFire", "Tech1"],
            Description = FormattableString.Invariant($"CAD test unit, {metres.X:0.0#} x {metres.Y:0.0#} x {metres.Z:0.0#} m, {(drivers ? "drivers" : "no drivers: joints at rest")}"),
            MaxHealth = v.Health, Radius = Math.Clamp((box.X + box.Z) / 4, 0.4f, 3.5f), // NavGrid.MaxClearance
            FootprintX = Math.Max(1, (int)MathF.Ceiling(box.X)), FootprintZ = Math.Max(1, (int)MathF.Ceiling(box.Z)),
            Economy = new EconomyBlueprint { BuildCostMass = v.Health / 6, BuildCostEnergy = v.Health, BuildTime = v.Health / 2 }, // the wreck has mass
            Movement = new MovementBlueprint { Layer = hover ? MotionLayer.Hover : MotionLayer.Land, MaxSpeed = v.Speed, Acceleration = MathF.Max(0.5f, v.Speed), TurnRate = v.TurnRate },
            Intel = new IntelBlueprint { VisionRadius = v.Range + 4 },
            Weapons = guns,
            Hitboxes = [new HitboxBlueprint { Size = box, Offset = centre }],
            Visual = new VisualBlueprint { Shape = UnitModels.CadPrefix + name, Size = new Vector3(fit.X, box.Y, fit.Z), Icon = "land_direct" },
        };
    }

    /// <summary>What <paramref name="unit"/> fights on the stage (<see cref="StageFight"/>): a cube of the volume of its box (no side under 0.15
    /// of its longest), with the values its own box gives without a <c>test.json</c>, so what that file changes shows against it.</summary>
    public static UnitBlueprint TargetOf(UnitBlueprint unit)
    {
        var box = unit.Hitboxes[0].Size;
        float side = MathF.Max(MathF.Cbrt(box.X * box.Y * box.Z), 0.15f * MathF.Max(box.X, MathF.Max(box.Y, box.Z)));
        var v = CadTestValues.Default(box, 1);
        var cube = new Vector3(side);
        return new UnitBlueprint
        {
            Id = "stage_target", Name = "target", Tech = 1, Categories = ["Mobile", "Land", "DirectFire", "Tech1"],
            MaxHealth = v.Health, Radius = Math.Clamp(side / 2, 0.4f, 3.5f), FootprintX = Math.Max(1, (int)MathF.Ceiling(side)), FootprintZ = Math.Max(1, (int)MathF.Ceiling(side)),
            Economy = new EconomyBlueprint { BuildCostMass = v.Health / 6, BuildCostEnergy = v.Health, BuildTime = v.Health / 2 },
            Movement = new MovementBlueprint { Layer = MotionLayer.Land, MaxSpeed = v.Speed, Acceleration = v.Speed, TurnRate = v.TurnRate },
            Intel = new IntelBlueprint { VisionRadius = v.Range + 4 },
            Weapons = [Gun(0, v, [new Vector3(0, side / 2, side / 2)], (-180, 180), null, -1, 0)],
            Hitboxes = [new HitboxBlueprint { Size = cube, Offset = new Vector3(0, side / 2, 0) }],
            Visual = new VisualBlueprint { Size = cube, Icon = "land_direct" },
        };
    }

    /// <summary>A weapon that does not turn all round (<paramref name="arc"/>) is aimed by the hull for the rest.</summary>
    private static WeaponBlueprint Gun(int k, CadTestValues v, Vector3[] muzzles, (float Min, float Max)? arc, (float Min, float Max)? pitch, int rides, float delay) => new()
    {
        Name = $"Test gun {k + 1}", Range = v.Range, Damage = v.Damage, RateOfFire = 1 / v.Reload, MuzzleVelocity = 40,
        TurretTurnRate = 90, FiringTolerance = 3, TargetLayers = ["Land", "Water"], Muzzles = muzzles,
        AimDelay = delay, RidesWeapon = rides, HullAimed = arc is not (-180, 180), YawMin = arc?.Min ?? 0, YawMax = arc?.Max ?? 0,
        PitchMin = pitch?.Min ?? -90, PitchMax = pitch?.Max ?? 90, TurretPitchRate = pitch == null ? 0 : CadDrivers.PitchRate, // never faster than drawn
    };
}
