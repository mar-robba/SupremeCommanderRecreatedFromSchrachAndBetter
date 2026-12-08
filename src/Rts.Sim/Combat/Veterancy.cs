using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.World;

namespace Rts.Sim.Combat;

/// <summary>One enemy's damage on a unit (veterancy ledger entry; <see cref="Next"/> = the next entry of the same victim
/// or of the free list, as entry index + 1, 0 = end).</summary>
public struct VetHit
{
    public UnitHandle Unit;
    public float Damage;
    public int Next;
}

/// <summary>(M5) Per-world veterancy ledger (plain data, saved with the world): per victim slot, the damage each enemy
/// unit dealt and the total. Entries live in one pooled array (<see cref="Entries"/>, a chain per victim from
/// <see cref="Head"/>, freed entries reused), so recording allocates nothing once the pool is large enough. Written only
/// by <see cref="Veterancy.Record"/> / <see cref="Veterancy.OnDeath"/> (sequential).</summary>
public sealed class VetLedger
{
    private static readonly ConditionalWeakTable<SimWorld, VetLedger> Table = new();

    public static VetLedger Of(SimWorld w) => Table.GetValue(w, static x => new VetLedger(x.Units.Capacity));
    public static bool TryGet(SimWorld w, [NotNullWhen(true)] out VetLedger? l) => Table.TryGetValue(w, out l);

    /// <summary>First entry of each victim slot's chain, as entry index + 1 (0 = no recorded damage).</summary>
    public readonly int[] Head;
    /// <summary>Entry pool (grows by doubling); <see cref="Used"/> entries handed out, freed ones chained from
    /// <see cref="FreeHead"/> (index + 1, 0 = none).</summary>
    public VetHit[] Entries;
    public int Used, FreeHead;
    /// <summary>Total recorded damage per victim slot (FAF VetDamageTaken).</summary>
    public readonly float[] Taken;
    /// <summary>Generation of the victim the slot's entries belong to (a reused slot starts empty).</summary>
    public readonly int[] Gen;

    private VetLedger(int capacity)
    {
        Head = new int[capacity];
        Entries = new VetHit[64];
        Taken = new float[capacity];
        Gen = new int[capacity];
    }

    /// <summary>Number of damagers recorded on victim slot <paramref name="victim"/> (tests, tools).</summary>
    public int CountOf(int victim)
    {
        int n = 0;
        for (int e = Head[victim]; e != 0; e = Entries[e - 1].Next) n++;
        return n;
    }

    /// <summary>Prepends a new entry to <paramref name="victim"/>'s chain.</summary>
    internal void Add(int victim, UnitHandle source, float damage)
    {
        int e;
        if (FreeHead != 0) { e = FreeHead - 1; FreeHead = Entries[e].Next; }
        else
        {
            if (Used == Entries.Length) Array.Resize(ref Entries, Entries.Length * 2);
            e = Used++;
        }
        Entries[e] = new VetHit { Unit = source, Damage = damage, Next = Head[victim] };
        Head[victim] = e + 1;
    }

    /// <summary>Moves <paramref name="victim"/>'s chain to the free list and zeroes its total.</summary>
    internal void Release(int victim)
    {
        int e = Head[victim];
        while (e != 0)
        {
            int next = Entries[e - 1].Next;
            Entries[e - 1].Next = FreeHead;
            FreeHead = e;
            e = next;
        }
        Head[victim] = 0;
        Taken[victim] = 0;
    }
}

/// <summary>
/// (M5) FAF veterancy (source: FAForever/fa `lua/defaultcomponents.lua` VeterancyComponent and
/// `lua/system/blueprints-units.lua` "Pre-compute use of veterancy", develop branch, read 2026-12-08):
/// <list type="bullet">
/// <item>Every hit by an enemy unit is recorded on the victim, capped at the victim's max health
///   (<see cref="Record"/>, sequential in <c>DamageSystem.Apply</c>; own / allied damage and damage without a living source
///   do not count).</item>
/// <item>On death (<see cref="OnDeath"/>, from <c>SimWorld.KillUnit</c>) the victim's worth = built fraction × BuildCostMass
///   is shared: each living damager gets worth × its damage / the total (<see cref="AddExperience"/>).</item>
/// <item>Experience is capped per gain at the gap to the next level, so one kill gives at most one level; level k needs
///   <see cref="Threshold"/>(bp, k): the blueprint's <c>VeteranMass</c> summed up to k when set, else
///   k × <see cref="MassMult"/> × BuildCostMass.</item>
/// <item>Each level: +10 % max health (<see cref="HealthPerLevel"/>), healed by 10 % of the blueprint max health, and
///   <see cref="RegenPerLevel"/> HP/s of regeneration.</item>
/// </list>
/// State: <see cref="UnitStore.VetLevel"/> / <see cref="UnitStore.VetExperience"/> (saved), <see cref="VetLedger"/>
/// (saved). <see cref="UnitStore.Kills"/> stays the kill counter (UI, tools). Saves older than M5 convert their kill
/// counts once (<see cref="MigrateKills"/>).
/// </summary>
public static class Veterancy
{
    public const int MaxLevel = 5;
    public const float HealthPerLevel = 0.1f;

    /// <summary>FAF TechToVetMultipliers (TECH1 2, TECH2 1.5, TECH3 1.25, COMMAND / EXPERIMENTAL 2) unless the blueprint
    /// sets <c>VeteranMassMult</c>.</summary>
    public static float MassMult(UnitBlueprint bp) =>
        bp.VeteranMassMult > 0 ? bp.VeteranMassMult
        : bp.Has(UnitCategory.Commander) || bp.Has(UnitCategory.Experimental) ? 2f
        : bp.Tech >= 3 ? 1.25f : bp.Tech == 2 ? 1.5f : 2f;

    /// <summary>Experience (mass) needed for <paramref name="level"/> (0..5; 0 = 0).</summary>
    public static float Threshold(UnitBlueprint bp, int level)
    {
        if (level <= 0) return 0;
        level = Math.Min(level, MaxLevel);
        var vm = bp.VeteranMass;
        if (vm.Length > 0)
        {
            float t = 0;
            for (int k = 0; k < level; k++) t += vm[Math.Min(k, vm.Length - 1)];
            return t;
        }
        return level * MassMult(bp) * MathF.Max(1f, bp.Economy.BuildCostMass);
    }

    /// <summary>The old kill-count rule (before M5): a level every 3 × tech kills, commanders and experimentals 20.
    /// Used only to convert old saves (<see cref="MigrateKills"/>).</summary>
    public static int KillsPerLevel(UnitBlueprint bp) =>
        bp.Has(UnitCategory.Commander) || bp.Has(UnitCategory.Experimental) ? 20 : 3 * Math.Max(1, bp.Tech);

    public static int Level(SimWorld w, int i) => w.Units.VetLevel[i];

    public static float HealthMultiplier(int level) => 1f + HealthPerLevel * Math.Clamp(level, 0, MaxLevel);

    /// <summary>Effective max health of a unit of this blueprint at this veterancy level.</summary>
    public static float MaxHealth(UnitBlueprint bp, int level) => bp.MaxHealth * HealthMultiplier(level);

    public static float MaxHealth(SimWorld w, int i) => MaxHealth(w.BpOf(i), w.Units.VetLevel[i]);

    /// <summary>Extra regeneration (HP/s) per veterancy level.</summary>
    public static float RegenPerLevel(UnitBlueprint bp) =>
        bp.Has(UnitCategory.Experimental) ? 25f
        : bp.Has(UnitCategory.Commander) ? 10f
        : bp.Tech >= 3 ? 6f : bp.Tech == 2 ? 3f : 1f;

    /// <summary>Total regeneration (blueprint RegenRate + veterancy bonus), HP/s.</summary>
    public static float Regen(UnitBlueprint bp, int level) => bp.RegenRate + Math.Clamp(level, 0, MaxLevel) * RegenPerLevel(bp);

    /// <summary>DamageSystem.Apply (SEQUENTIAL, fixed event order): records <paramref name="amount"/> of damage by
    /// <paramref name="source"/> on <paramref name="victim"/> when the source is a living enemy unit (capped at the
    /// victim's max health, FAF).</summary>
    public static void Record(SimWorld w, int victim, UnitHandle source, float amount)
    {
        var u = w.Units;
        if (!u.IsActive(source) || !w.IsEnemy(u.Army[source.Index], u.Army[victim])) return;
        amount = MathF.Min(amount, MaxHealth(w, victim));
        var l = VetLedger.Of(w);
        if (l.Gen[victim] != u.Gen[victim]) { l.Release(victim); l.Gen[victim] = u.Gen[victim]; }
        l.Taken[victim] += amount;
        for (int e = l.Head[victim]; e != 0; e = l.Entries[e - 1].Next)
        {
            if (l.Entries[e - 1].Unit != source) continue;
            l.Entries[e - 1].Damage += amount;
            return;
        }
        l.Add(victim, source, amount);
    }

    /// <summary>SimWorld.KillUnit (SEQUENTIAL): counts the kill for <paramref name="killer"/> and shares the victim's
    /// worth among its recorded damagers.</summary>
    public static void OnDeath(SimWorld w, int victim, UnitHandle killer)
    {
        var u = w.Units;
        if (u.IsActive(killer)) u.Kills[killer.Index]++;
        if (!VetLedger.TryGet(w, out var l) || l.Head[victim] == 0 || l.Gen[victim] != u.Gen[victim]) return;
        float total = l.Taken[victim];
        float worth = Math.Clamp(u.BuildFraction[victim], 0f, 1f) * w.BpOf(victim).Economy.BuildCostMass;
        if (total > 0 && worth > 0)
        {
            bool any = false;
            for (int k = l.Head[victim]; k != 0; k = l.Entries[k - 1].Next)
            {
                var e = l.Entries[k - 1];
                if (!u.IsActive(e.Unit)) continue; // FAF: a destroyed instigator gets nothing
                AddExperience(w, e.Unit.Index, worth * (e.Damage / total));
                any = true;
            }
            if (any) Testing.SimCoverage.Hit(w, Testing.CoverageEvent.VeterancyShared);
        }
        l.Release(victim);
    }

    /// <summary>FAF AddVetExperience (limited): adds at most the gap to the next level, then levels up once when the
    /// next threshold is reached. Sequential.</summary>
    public static void AddExperience(SimWorld w, int i, float exp)
    {
        if (exp <= 0) return;
        var u = w.Units;
        int lvl = u.VetLevel[i];
        if (lvl >= MaxLevel) { u.VetExperience[i] += exp; return; }
        var bp = w.BpOf(i);
        float lo = Threshold(bp, lvl), hi = Threshold(bp, lvl + 1);
        u.VetExperience[i] += MathF.Min(exp, MathF.Max(0f, hi - lo));
        if (hi <= u.VetExperience[i]) LevelUp(w, i, bp);
    }

    private static void LevelUp(SimWorld w, int i, UnitBlueprint bp)
    {
        var u = w.Units;
        u.VetLevel[i]++;
        Testing.SimCoverage.Hit(w, Testing.CoverageEvent.VeterancyLevelUp);
        if (u.IsComplete(i)) u.Health[i] = MathF.Min(MaxHealth(bp, u.VetLevel[i]), u.Health[i] + bp.MaxHealth * HealthPerLevel);
    }

    /// <summary>Sets a unit's level (FAF SetVeterancy: experience = that level's threshold; no heal). Tests, sandbox.</summary>
    public static void SetLevel(SimWorld w, int i, int level)
    {
        level = Math.Clamp(level, 0, MaxLevel);
        w.Units.VetLevel[i] = (byte)level;
        w.Units.VetExperience[i] = Threshold(w.BpOf(i), level);
    }

    /// <summary>After loading a save older than M5 (<see cref="UnitStore.VetFromKills"/>): each unit gets the level its
    /// kill count gave under the old rule, with that level's experience. Sequential, before the health clamp.</summary>
    public static void MigrateKills(SimWorld w, Persistence.SaveMigrationReport? report)
    {
        var u = w.Units;
        if (!u.VetFromKills) return;
        u.VetFromKills = false;
        int n = 0;
        for (int i = 0; i < u.Alive.Length; i++)
        {
            if (!u.Alive[i] || u.Kills[i] <= 0) continue;
            var bp = w.BpOf(i);
            int level = Math.Clamp(u.Kills[i] / KillsPerLevel(bp), 0, MaxLevel);
            if (level == 0) continue;
            SetLevel(w, i, level);
            n++;
        }
        if (n > 0) report?.Add($"veterancy: {n} unit(s) converted from kill counts to FAF experience");
    }
}
