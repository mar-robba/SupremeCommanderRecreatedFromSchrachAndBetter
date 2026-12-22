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
        CadAsset? asset = null;
        GlbModel glb;
        Func<GlbPiece, bool> fit;
        if (File.Exists(System.IO.Path.Combine(dir, "model.json"))) // markers and virtual joints need the vertices
        {
            asset = CadAsset.TryGet(name, out var a, out var error, dir) ? a! : throw new CadFormatException(name, "model", error);
            glb = asset.Glb;
            fit = p => asset.InFitBox(p.Index);
        }
        else
        {
            glb = GlbReader.ReadBoxes(System.IO.Path.Combine(dir, name + ".glb"));
            var sheet = KinematicSheet.Load(System.IO.Path.Combine(dir, name + ".cinematica.txt"), glb.Pieces.Length);
            bool isStatic = CadManifest.Default(name, glb, sheet, out _).FitBox == "static";
            fit = p => !isStatic || !sheet.PieceJoint.ContainsKey(p.Index);
        }
        var (min, max) = glb.BoundsCad();
        var (fmin, fmax) = glb.BoundsCad(fit);
        var weapons = asset?.Manifest.Markers.Keys.Where(k => k < UnitStore.MaxWeapons).Select(k => CadMarkers.OfWeapon(asset, k)).ToArray() ?? [];
        bool drivers = asset?.Manifest.Drivers.Count > 0, hover = asset?.Manifest.Effects.Any(e => e.Effect == "thrusters") == true;
        return Make(name, min, max, fmin, fmax, dir, weapons.Select(w => w.SelectMany(m => m.PointsMm).ToArray()).ToArray(), drivers, hover);
    }

    /// <summary>The same from the numbers alone: the box of the whole model and its fit box (CAD frame, metres), the muzzles
    /// per weapon (CAD mm; empty = one weapon, its muzzle at the front of the box, 60 % up).</summary>
    public static UnitBlueprint Make(string name, Vector3 min, Vector3 max, Vector3 fitMin, Vector3 fitMax, string dir, Vector3[][] muzzles, bool drivers, bool hover)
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

        // a blueprint's muzzles have X the other way round than the model frame and its hit boxes (combat.md "Hitboxes")
        static Vector3 Muzzle(Vector3 m) => new(-m.X, m.Y, m.Z);
        var front = Muzzle(new Vector3(centre.X, centre.Y + 0.1f * box.Y, centre.Z + 0.5f * box.Z));
        var guns = new WeaponBlueprint[v.Weapons];
        for (int k = 0; k < guns.Length; k++)
            guns[k] = new WeaponBlueprint
            {
                Name = $"Test gun {k + 1}", Range = v.Range, Damage = v.Damage, RateOfFire = 1 / v.Reload, MuzzleVelocity = 40,
                TurretTurnRate = 90, FiringTolerance = 3, TargetLayers = ["Land", "Water"],
                Muzzles = k < muzzles.Length && muzzles[k].Length > 0 ? muzzles[k].Select(p => Muzzle(CadFrame.PointMm(p, s) + new Vector3(0, lift, 0))).ToArray() : [front],
                // nothing but the hull can aim a model whose joints do not follow the weapons
                HullAimed = !drivers, YawMin = drivers ? -180 : -10, YawMax = drivers ? 180 : 10,
            };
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
}
