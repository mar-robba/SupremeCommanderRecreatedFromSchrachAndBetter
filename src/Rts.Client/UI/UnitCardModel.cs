using System.Runtime.CompilerServices;
using Rts.Client.Sandbox;
using Rts.Sim.Data;

namespace Rts.Client.UI;

/// <summary>One weapon of a unit card: the target layers, damage per shot × shots per trigger pull, the cycle, DPS
/// (the balance tools' rule, <see cref="UnitCardModel.WeaponDps"/>), range, minimum range, area and projectile speed.</summary>
public sealed record WeaponRow(string Name, string Target, float Damage, int Shots, float Cycle, float Dps, float Range,
    float MinRange, float Aoe, float ProjectileSpeed, string DamageType)
{
    /// <summary>"40 × 3" (damage per projectile × projectiles × salvo or beam pulses × DoT pulses), "40" for one shot.</summary>
    public string DamageText => Shots > 1 ? $"{Ui.Num(Damage)} × {Shots}" : Ui.Num(Damage);
}

/// <summary>A label / value line of the card (value colour by <see cref="Kind"/>).</summary>
public readonly record struct CardRow(string Label, string Value, CardRowKind Kind = CardRowKind.Plain);

public enum CardRowKind : byte { Plain, Mass, Energy, Good, Bad, Faint }

/// <summary>One row of a side-by-side compare: the two values and which side is better (+1 = b, -1 = a, 0 = equal / no order);
/// <see cref="IsCost"/> = a build cost row (mass, energy, time: the upgrade tooltip shows the target's cost apart).</summary>
public readonly record struct CompareRow(string Label, string A, string B, int Better, bool IsCost = false);

/// <summary>
/// (I4) The pure unit card of a blueprint (no raylib): everything the hover card and the unit database show, computed once
/// per blueprint and cached per <see cref="BlueprintDb"/> (<see cref="For"/>), so a card never goes stale and drawing it
/// allocates nothing. DPS follows the balance tools (tools/balance/fidelity.py, BalanceSheetTests): damage × projectiles
/// × salvo shots or beam pulses × DoT pulses over 1 / RateOfFire + RackReload, weapons with damage and a rate only.
/// The enemy faction of "kills a T1 tank in N s" is found by role (<see cref="FactionRoles.TankT1"/>), never by id.
/// </summary>
public sealed class UnitCardModel
{
    public readonly int BpIndex;
    public readonly string Name, FactionId, FactionName, TierLabel, Tagline, ArmorClass, Description;
    public readonly int Tier;
    public readonly float Mass, Energy, BuildTime, Health, Regen, Speed, TurnRate, FuelTime;
    public readonly float Vision, Radar, Sonar, Omni;
    public readonly WeaponRow[] Weapons;
    /// <summary>Summed DPS of every weapon (armour class Normal); 0 = unarmed.</summary>
    public readonly float Dps;
    /// <summary>DPS against each armour class of <see cref="ArmorTable.Classes"/> (same order as <see cref="ArmorClasses"/>).</summary>
    public readonly float[] DpsVsArmor;
    public readonly string[] ArmorClasses;
    /// <summary>Mass per DPS (0 = unarmed) and mass per health point.</summary>
    public readonly float MassPerDps, MassPerHealth;
    public readonly string[] Abilities, Toggles;
    public readonly string? UpgradesTo, UpgradesFrom;
    /// <summary>Commanders: one line per enhancement slot ("Left arm: A / B"); a variant lists what is installed.</summary>
    public readonly string[] Enhancements;
    /// <summary>Seconds this unit needs to kill the enemy faction's T1 tank (-1 = cannot hit it / no enemy faction).</summary>
    public readonly float KillT1TankSeconds;
    public readonly string? KillTarget;
    /// <summary>The compact one-line stats of the old tooltip (moved from UnitIcons).</summary>
    public readonly string Summary;
    /// <summary>The card body rows (cost, health, movement, intel, economy), built once.</summary>
    public readonly CardRow[] Rows;
    /// <summary>"Kills a T1 tank (Mantis) in 6.2 s" or null.</summary>
    public readonly string? KillLine;

    private static readonly ConditionalWeakTable<BlueprintDb, UnitCardModel?[]> Cache = new();

    /// <summary>The cached card of blueprint <paramref name="index"/> (built on first use).</summary>
    public static UnitCardModel For(BlueprintDb db, int index)
    {
        var arr = Cache.GetValue(db, d => new UnitCardModel?[d.Count]);
        return arr[index] ??= new UnitCardModel(db, db[index]);
    }

    private UnitCardModel(BlueprintDb db, UnitBlueprint bp)
    {
        BpIndex = bp.Index;
        Name = bp.Name.Length > 0 ? bp.Name : bp.Id;
        Description = bp.Description;
        FactionId = bp.Faction;
        FactionName = db.Factions.Get(bp.Faction)?.Name ?? bp.Faction;
        Tier = SandboxCatalog.TierOf(bp);
        TierLabel = bp.Has(UnitCategory.Commander) ? "ACU" : SandboxCatalog.TierLabel(Tier);
        Tagline = $"{TierLabel} {RoleWord(bp)} · {(bp.IsStructure ? "Structure" : LayerName(bp.Movement.Layer))}";
        var e = bp.Economy;
        Mass = e.BuildCostMass; Energy = e.BuildCostEnergy; BuildTime = e.BuildTime;
        Health = bp.MaxHealth; Regen = bp.RegenRate;
        var armor = db.Armor;
        ArmorClasses = armor.Classes;
        ArmorClass = bp.ArmorIndex < armor.Classes.Length ? armor.Classes[bp.ArmorIndex] : ArmorTable.NormalName;
        Speed = bp.IsMobile ? bp.Movement.MaxSpeed : 0; TurnRate = bp.IsMobile ? bp.Movement.TurnRate : 0; FuelTime = bp.FuelTime;
        Vision = bp.Intel.VisionRadius; Radar = bp.Intel.RadarRadius; Sonar = bp.Intel.SonarRadius; Omni = bp.Intel.OmniRadius;

        var rows = new List<WeaponRow>();
        DpsVsArmor = new float[armor.Classes.Length];
        foreach (var w in bp.Weapons)
        {
            if (w.Damage <= 0 || w.RateOfFire <= 0) continue;
            float dps = WeaponDps(w);
            Dps += dps;
            for (int c = 0; c < DpsVsArmor.Length; c++) DpsVsArmor[c] += dps * armor.Mult(w.DamageTypeIndex, (byte)c);
            rows.Add(new WeaponRow(w.Name, TargetText(w.TargetMask), w.Damage, ShotsPerCycle(w), 1f / w.RateOfFire + w.RackReload, dps,
                w.Range, w.MinRange, w.DamageRadius, w.Ballistic && w.MuzzleVelocity <= 0 ? 0 : w.MuzzleVelocity,
                w.DamageType));
        }
        Weapons = rows.ToArray();
        MassPerDps = Dps > 0 ? Mass / Dps : 0;
        MassPerHealth = Health > 0 ? Mass / Health : 0;
        Abilities = bp.Abilities;
        Toggles = bp.Toggles.Select(t => t.ToString()).ToArray();
        UpgradesTo = bp.UpgradesToIndex >= 0 ? db[bp.UpgradesToIndex].Name : null;
        UpgradesFrom = bp.UpgradesFromIndex >= 0 ? db[bp.UpgradesFromIndex].Name : null;
        Enhancements = EnhancementLines(bp);

        KillT1TankSeconds = -1;
        var enemy = EnemyFaction(db, bp.Faction);
        int tank = enemy == null ? -1 : db.Factions.RoleBlueprint(enemy, FactionRoles.TankT1);
        if (tank >= 0)
        {
            var t = db[tank];
            KillTarget = t.Name;
            KillT1TankSeconds = KillSeconds(db, bp, t);
            if (KillT1TankSeconds >= 0)
                KillLine = $"Kills a T1 tank ({t.Name}) in {Ui.Seconds(KillT1TankSeconds)}";
        }
        Summary = StatSummary(bp);
        Rows = BuildRows(bp);
    }

    // ------------------------------------------------------------------ pure maths

    /// <summary>Shots per trigger pull: beam pulses (Duration / TickInterval) or the salvo count, at least 1.</summary>
    public static int ShotsPerCycle(WeaponBlueprint w) =>
        w.Beam is { } bm ? Math.Max(1, (int)MathF.Round(bm.Duration / bm.TickInterval)) : Math.Max(1, w.Salvo?.Count ?? 1);

    /// <summary>DPS of one weapon, the balance tools' rule (0 without damage or rate).</summary>
    public static float WeaponDps(WeaponBlueprint w)
    {
        if (w.Damage <= 0 || w.RateOfFire <= 0) return 0;
        return (float)((double)w.Damage * w.ProjectilesPerShot * ShotsPerCycle(w) * (w.DoT?.Pulses ?? 1)
                       / (1.0 / w.RateOfFire + w.RackReload));
    }

    /// <summary>Summed DPS of a blueprint (balance tools' rule).</summary>
    public static float TotalDps(UnitBlueprint bp)
    {
        float d = 0;
        foreach (var w in bp.Weapons) d += WeaponDps(w);
        return d;
    }

    /// <summary>Longest range of the weapons with damage.</summary>
    public static float MaxRange(UnitBlueprint bp)
    {
        float r = 0;
        foreach (var w in bp.Weapons) if (w.Damage > 0) r = MathF.Max(r, w.Range);
        return r;
    }

    /// <summary>The layer a unit is hit in (what a weapon's TargetMask must contain).</summary>
    public static LayerMask LayerOf(UnitBlueprint t) => t.IsStructure ? LayerMask.Land : t.Movement.Layer switch
    {
        MotionLayer.Water => LayerMask.Water,
        MotionLayer.Sub => LayerMask.Sub,
        MotionLayer.Air => LayerMask.Air,
        MotionLayer.Orbital => LayerMask.Orbital,
        _ => LayerMask.Land,
    };

    /// <summary>DPS of <paramref name="a"/> against <paramref name="t"/>: weapons that reach its layer, times the armour multiplier.</summary>
    public static float DpsAgainst(BlueprintDb db, UnitBlueprint a, UnitBlueprint t)
    {
        var layer = LayerOf(t);
        float d = 0;
        foreach (var w in a.Weapons)
            if ((w.TargetMask & layer) != 0) d += WeaponDps(w) * db.Armor.Mult(w.DamageTypeIndex, t.ArmorIndex);
        return d;
    }

    /// <summary>Seconds for one <paramref name="a"/> to kill one <paramref name="t"/> (health / DPS against it); -1 = cannot.</summary>
    public static float KillSeconds(BlueprintDb db, UnitBlueprint a, UnitBlueprint t)
    {
        float d = DpsAgainst(db, a, t);
        return d > 0 ? t.MaxHealth / d : -1;
    }

    /// <summary>The first other faction of the db (faction order), or null with one faction.</summary>
    public static string? EnemyFaction(BlueprintDb db, string faction)
    {
        foreach (var f in db.Factions.All)
            if (!string.Equals(f.Id, faction, StringComparison.OrdinalIgnoreCase)) return f.Id;
        return null;
    }

    public static string TargetText(LayerMask m)
    {
        if (m == LayerMask.None) return "—";
        if ((m & (LayerMask.Land | LayerMask.Water)) == (LayerMask.Land | LayerMask.Water) && (m & ~(LayerMask.Land | LayerMask.Water)) == 0) return "Surface";
        var parts = new List<string>(4);
        if ((m & LayerMask.Land) != 0) parts.Add("Land");
        if ((m & LayerMask.Water) != 0) parts.Add("Naval");
        if ((m & LayerMask.Sub) != 0) parts.Add("Sub");
        if ((m & LayerMask.Air) != 0) parts.Add("Air");
        if ((m & LayerMask.Orbital) != 0) parts.Add("Orbit");
        return string.Join("+", parts);
    }

    private static string LayerName(MotionLayer l) => l switch
    {
        MotionLayer.Water => "Naval",
        MotionLayer.Sub => "Submarine",
        MotionLayer.Air => "Air",
        MotionLayer.Orbital => "Orbital",
        MotionLayer.Hover => "Hover",
        MotionLayer.Amphibious => "Amphibious",
        _ => "Land",
    };

    /// <summary>A role word from the strategic label (data-derived: categories, never ids).</summary>
    public static string RoleWord(UnitBlueprint bp) => UnitIcons.ShortLabel(bp) switch
    {
        "ACU" => "Commander", "MEX" => "Mass extractor", "FAB" => "Mass fabricator", "HYDRO" => "Hydrocarbon plant",
        "PGEN" => "Power generator", "M-STOR" => "Mass storage", "E-STOR" => "Energy storage", "LAND FAC" => "Land factory",
        "AIR FAC" => "Air factory", "NAV FAC" => "Naval factory", "TML" => "Tactical missile launcher",
        "NUKE" => "Strategic missile launcher", "A-NUKE" => "Strategic missile defense", "TMD" => "Tactical missile defense",
        "SHIELD" => "Shield generator", "WALL" => "Wall", "AA" => "Anti-air", "ARTY" => "Artillery", "TORP" => "Torpedo launcher",
        "PD" => "Point defense", "OMNI" => "Omni sensor", "RADAR" => "Radar", "SONAR" => "Sonar", "M-SHLD" => "Mobile shield",
        "ENG" => bp.IsStation ? "Engineering station" : "Engineer", "SAT" => "Satellite", "SCOUT" => "Scout",
        "BOMB" => "Bomber", "T-BOMB" => "Torpedo bomber", "INT" => "Interceptor", "GUN" => "Gunship", "TRANS" => "Transport",
        "AIR" => "Aircraft", "FRIG" => "Frigate", "SUB" => "Submarine", "DEST" => "Destroyer", "CRUIS" => "Cruiser",
        "BSHIP" => "Battleship", "TANK" => "Direct-fire unit", var s => s.Length > 0 ? char.ToUpperInvariant(s[0]) + s[1..].ToLowerInvariant() : "Unit",
    };

    private static string[] EnhancementLines(UnitBlueprint bp)
    {
        if (!bp.IsEnhanceable || bp.Enhancements.Length == 0) return [];
        var lines = new List<string>();
        if (bp.IsVariant)
        {
            var inst = new List<string>();
            foreach (int i in bp.Installed) if (i >= 0 && i < bp.Enhancements.Length) inst.Add(bp.Enhancements[i].Name);
            lines.Add(inst.Count > 0 ? "Installed: " + string.Join(", ", inst) : "No enhancement installed");
            return lines.ToArray();
        }
        for (int s = 0; s < EnhancementSlots.Count; s++)
        {
            var names = bp.Enhancements.Where(x => (int)x.Slot == s).Select(x => x.Name).ToArray();
            if (names.Length > 0) lines.Add($"{EnhancementSlots.Name((EnhancementSlot)s)}: {string.Join(" / ", names)}");
        }
        return lines.ToArray();
    }

    private CardRow[] BuildRows(UnitBlueprint bp)
    {
        var r = new List<CardRow>();
        var e = bp.Economy;
        r.Add(new("Health", Regen > 0 ? $"{Ui.Num(Health)}  (+{Ui.Num(Regen)}/s)" : Ui.Num(Health)));
        r.Add(new("Armour", ArmorClass, CardRowKind.Faint));
        if (bp.Shield is { } sh) r.Add(new("Shield", $"{Ui.Num(sh.MaxHealth)}  radius {Ui.Num(sh.Radius)}", CardRowKind.Good));
        if (Speed > 0) r.Add(new("Speed", $"{Speed:0.#}  turn {Ui.Num(TurnRate)}°/s" + (FuelTime > 0 ? $"  fuel {Ui.Seconds(FuelTime)}" : "")));
        string intel = $"vision {Ui.Num(Vision)}" + (Radar > 0 ? $"  radar {Ui.Num(Radar)}" : "") + (Sonar > 0 ? $"  sonar {Ui.Num(Sonar)}" : "")
                       + (Omni > 0 ? $"  omni {Ui.Num(Omni)}" : "");
        r.Add(new("Intel", intel));
        if (e.ProductionMass > 0) r.Add(new("Produces", $"+{Ui.Num(e.ProductionMass)} mass/s", CardRowKind.Mass));
        if (e.ProductionEnergy > 0) r.Add(new("Produces", $"+{Ui.Num(e.ProductionEnergy)} energy/s", CardRowKind.Energy));
        if (e.MaintenanceEnergy > 0) r.Add(new("Upkeep", $"-{Ui.Num(e.MaintenanceEnergy)} energy/s", CardRowKind.Energy));
        if (e.BuildRate > 0) r.Add(new("Build power", Ui.Num(e.BuildRate)));
        if (!bp.Has(UnitCategory.Commander) && (e.StorageMass > 0 || e.StorageEnergy > 0))
            r.Add(new("Storage", $"{Ui.Num(e.StorageMass)} mass  {Ui.Num(e.StorageEnergy)} energy"));
        if (bp.Cargo is { } cg) r.Add(new("Cargo", $"{cg.Capacity} slots"));
        if (bp.IsStructure) r.Add(new("Footprint", $"{bp.FootprintX}×{bp.FootprintZ}" + (e.RequiresMassDeposit ? "  on a mass deposit"
            : e.RequiresHydroDeposit ? "  on a hydrocarbon deposit" : ""), CardRowKind.Faint));
        if (Dps > 0)
        {
            r.Add(new("DPS", $"{Ui.Num(Dps)}  ({Ui.Num(MassPerDps)} mass per DPS)", CardRowKind.Bad));
            var vs = new List<string>();
            for (int c = 0; c < ArmorClasses.Length; c++)
                if (MathF.Abs(DpsVsArmor[c] - Dps) > 0.05f) vs.Add($"{ArmorClasses[c]} {Ui.Num(DpsVsArmor[c])}");
            if (vs.Count > 0) r.Add(new("DPS vs armour", string.Join("  ", vs), CardRowKind.Bad));
        }
        r.Add(new("Mass per HP", MassPerHealth.ToString("0.###"), CardRowKind.Faint));
        if (UpgradesTo != null) r.Add(new("Upgrades to", UpgradesTo, CardRowKind.Good));
        if (UpgradesFrom != null) r.Add(new("Upgrade of", UpgradesFrom, CardRowKind.Faint));
        return r.ToArray();
    }

    /// <summary>Compact one-line stats: HP, production, storage, weapons, speed (the pre-I4 tooltip line).</summary>
    public static string StatSummary(UnitBlueprint bp)
    {
        var parts = new List<string> { $"HP {Ui.Num(bp.MaxHealth)}" };
        var e = bp.Economy;
        if (e.ProductionMass > 0) parts.Add($"+{Ui.Num(e.ProductionMass)} mass/s");
        if (e.ProductionEnergy > 0) parts.Add($"+{Ui.Num(e.ProductionEnergy)} energy/s");
        if (e.MaintenanceEnergy > 0) parts.Add($"-{Ui.Num(e.MaintenanceEnergy)} energy/s");
        if (e.StorageMass > 0 && !bp.Has(UnitCategory.Commander)) parts.Add($"stores {Ui.Num(e.StorageMass)} mass");
        if (e.StorageEnergy > 0 && !bp.Has(UnitCategory.Commander)) parts.Add($"stores {Ui.Num(e.StorageEnergy)} energy");
        if (e.BuildRate > 0) parts.Add($"build power {Ui.Num(e.BuildRate)}");
        if (bp.Weapons.Length > 0) parts.Add($"DPS {Ui.Num(TotalDps(bp))}, range {Ui.Num(MaxRange(bp))}");
        if (bp.IsMobile && bp.Movement.MaxSpeed > 0) parts.Add($"speed {bp.Movement.MaxSpeed:0.#}");
        if (bp.Intel.RadarRadius > 0) parts.Add($"radar {Ui.Num(bp.Intel.RadarRadius)}");
        if (bp.IsStructure) parts.Add($"{bp.FootprintX}x{bp.FootprintZ}");
        if (e.RequiresMassDeposit) parts.Add("needs mass deposit");
        if (e.RequiresHydroDeposit) parts.Add("needs hydrocarbon deposit");
        return string.Join("  ·  ", parts);
    }

    // ------------------------------------------------------------------ compare (generalises UpgradeUi.StatChanges)

    private static readonly ConditionalWeakTable<BlueprintDb, Dictionary<long, CompareRow[]>> CompareCache = new();

    /// <summary>Side-by-side rows of two cards (only the stats that differ), cached per pair.</summary>
    public static CompareRow[] Compare(BlueprintDb db, int a, int b)
    {
        var map = CompareCache.GetValue(db, _ => new Dictionary<long, CompareRow[]>());
        long key = ((long)a << 32) | (uint)b;
        if (map.TryGetValue(key, out var rows)) return rows;
        var x = For(db, a);
        var y = For(db, b);
        var l = new List<CompareRow>();
        void Add(string label, float va, float vb, bool higherBetter, string fmt = "{0}", bool cost = false)
        {
            if (MathF.Abs(va - vb) < 1e-3f) return;
            string ta = string.Format(fmt, Ui.Num(va)), tb = string.Format(fmt, Ui.Num(vb));
            if (ta == tb) return; // equal as shown (11.25 s vs 11.2512 s): no winner on a rounding difference
            int better = higherBetter ? Math.Sign(vb - va) : Math.Sign(va - vb);
            l.Add(new CompareRow(label, ta, tb, better, cost));
        }
        var ea = db[a].Economy;
        var eb = db[b].Economy;
        Add("Mass", x.Mass, y.Mass, false, cost: true);
        Add("Energy", x.Energy, y.Energy, false, cost: true);
        Add("Build time", x.BuildTime, y.BuildTime, false, cost: true);
        Add("HP", x.Health, y.Health, true);
        Add("Regen", x.Regen, y.Regen, true, "+{0}/s");
        Add("DPS", x.Dps, y.Dps, true);
        Add("Range", MaxRange(db[a]), MaxRange(db[b]), true);
        Add("Speed", x.Speed, y.Speed, true);
        Add("Mass income", ea.ProductionMass, eb.ProductionMass, true, "+{0}/s");
        Add("Energy income", ea.ProductionEnergy, eb.ProductionEnergy, true, "+{0}/s");
        Add("Shield", db[a].Shield?.MaxHealth ?? 0, db[b].Shield?.MaxHealth ?? 0, true);
        Add("Upkeep", ea.MaintenanceEnergy, eb.MaintenanceEnergy, false, "-{0} E/s");
        Add("Build power", ea.BuildRate, eb.BuildRate, true);
        Add("Vision", x.Vision, y.Vision, true);
        Add("Radar", x.Radar, y.Radar, true);
        Add("Omni", x.Omni, y.Omni, true);
        if (x.Dps > 0 && y.Dps > 0) Add("Mass / DPS", x.MassPerDps, y.MassPerDps, false);
        if (x.KillT1TankSeconds > 0 && y.KillT1TankSeconds > 0) Add("Kills enemy T1 tank", x.KillT1TankSeconds, y.KillT1TankSeconds, false, "{0}s");
        rows = l.ToArray();
        map[key] = rows;
        return rows;
    }
}
