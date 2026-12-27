using System.Numerics;
using Rts.Client.Audio;
using Rts.Client.Input;
using Rts.Client.UI;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Snapshot;
using Rts.Sim.World;

namespace Rts.Client.Rendering;

/// <summary>What the code of a frame looks for among all units, one name for each question. "Built" = not under construction.</summary>
public enum UnitList
{
    /// <summary>Any <see cref="UnitStatus"/>: cloaked, stunned, stealth fields.</summary>
    Status,
    /// <summary>Built, not cloaked, with a <see cref="DamageRules.Stage"/>: smoke and fire.</summary>
    Burning,
    /// <summary>Built, its build power works on something else, and the beam is not one of its own model (Fatboy, stations).</summary>
    Builders,
    /// <summary>Built.</summary>
    Fatboys,
    /// <summary>The Personal Teleporter charges.</summary>
    Teleporting,
    /// <summary>In the air layer, not cloaked: contrails.</summary>
    Aircraft,
    /// <summary>Built: the stations with drones.</summary>
    Kennels,
    /// <summary>A structure that becomes another.</summary>
    Upgrading,
    /// <summary>Built ships and hover units: wakes.</summary>
    Wakes,
    /// <summary>The strategic icons from the lowest to the highest: every unit is in exactly one of the four.</summary>
    IconStructures, IconGround, IconAir, IconCommand,
    /// <summary>Damaged (<see cref="HealthBars.DamagedBelow"/>) or under construction: health bars and ticks.</summary>
    Hurt,
    /// <summary>Lost <see cref="UnitLists.HitLoss"/> of its health or more since the snapshot before: alerts, music.</summary>
    Hit,
    /// <summary>With the flag Building: the sounds of building and reclaiming.</summary>
    Working,
    /// <summary>What <see cref="MotionSounds.KindOf"/> gives a sound to, built, on the map, seen, not under water.</summary>
    MotionSounds,
    Commanders, Experimentals,
    /// <summary><see cref="SelectionMath.IsIdleEngineer"/>; the factories that are not one of those: <see cref="SelectionMath.IsIdleFactory"/>.</summary>
    IdleEngineers, IdleFactories,
    /// <summary>With orders in its queue.</summary>
    Ordered,
    /// <summary>Every unit is in one of the two.</summary>
    Structures, Mobiles,
}

/// <summary>
/// (R3) The units of the current snapshot that answer each <see cref="UnitList"/>, found once per tick, so that a frame visits a handful of
/// units instead of all of them. An entry is a sim slot (<see cref="PoseTable"/> has the pose, <see cref="SnapshotSlots.At"/> the view), and
/// a list is in slot order, as the snapshot is.
/// <list type="bullet">
/// <item>Only what the tick decides is asked here. What the frame decides (in view, submerged, selected) and whose units they are stay with
/// the reader, and so does fog: a unit that the player may not see is not in the snapshot.</item>
/// <item>Written by <see cref="PoseTable.Build"/>: <see cref="Ask"/> on its threads, <see cref="Gather"/> on the caller's.</item>
/// <item>A new list: a name above, its blueprints in <see cref="OfBlueprint"/>, what changes with the tick in <see cref="Ask"/>, and its old
/// condition in <c>UnitListsTests</c>.</item>
/// </list>
/// </summary>
public sealed class UnitLists
{
    private static readonly int N = Enum.GetValues<UnitList>().Length;
    private static uint Bit(UnitList list) => 1u << (int)list;

    /// <summary>Part of the full health; less is no hit (an alert, the music).</summary>
    public const float HitLoss = 0.002f;

    private static readonly uint OnlyBuilt = Bit(UnitList.Burning) | Bit(UnitList.Builders) | Bit(UnitList.Fatboys) | Bit(UnitList.Kennels) | Bit(UnitList.Wakes);
    private static readonly uint OnlySeen = Bit(UnitList.Burning) | Bit(UnitList.Aircraft);

    private readonly BlueprintDb _db;
    private readonly uint[] _ofBlueprint;                 // the lists a unit of the blueprint can be in
    private (int Slot, uint In)[] _units = [];            // by place in the snapshot
    private readonly int[][] _slots = new int[N][];
    private readonly int[] _count = new int[N];

    public UnitLists(BlueprintDb db)
    {
        _db = db;
        _ofBlueprint = new uint[db.Count];
        for (int i = 0; i < _ofBlueprint.Length; i++) _ofBlueprint[i] = OfBlueprint(db[i]);
        Array.Fill(_slots, []);
    }

    /// <summary>The slots of a list, in slot order; good until the next tick.</summary>
    public ReadOnlySpan<int> this[UnitList list] => _slots[(int)list].AsSpan(0, _count[(int)list]);

    private static uint OfBlueprint(UnitBlueprint bp)
    {
        var station = StationDrones.KindOf(bp).Kind;
        bool fatboy = bp.Visual.Shape == "fatboy";
        uint lists = Bit(UnitList.Status) | Bit(UnitList.Burning) | Bit(UnitList.Teleporting) | Bit(UnitList.Upgrading) | Bit(IconRenderer.LayerOf(bp))
            | Bit(UnitList.Hurt) | Bit(UnitList.Hit) | Bit(UnitList.Working) | Bit(UnitList.Ordered) | Bit(bp.IsStructure ? UnitList.Structures : UnitList.Mobiles);
        if (fatboy) lists |= Bit(UnitList.Fatboys);
        if (station == StationDrones.Kind.Kennel) lists |= Bit(UnitList.Kennels);
        if (!fatboy && station == StationDrones.Kind.None) lists |= Bit(UnitList.Builders);
        if (bp.Movement.Layer == MotionLayer.Air) lists |= Bit(UnitList.Aircraft);
        if (bp.Movement.Layer is MotionLayer.Water or MotionLayer.Hover) lists |= Bit(UnitList.Wakes);
        if (MotionSounds.KindOf(bp) != LoopKind.None) lists |= Bit(UnitList.MotionSounds);
        if (bp.Has(UnitCategory.Commander)) lists |= Bit(UnitList.Commanders);
        if (bp.Has(UnitCategory.Experimental)) lists |= Bit(UnitList.Experimentals);
        if (bp.Has(UnitCategory.Engineer)) lists |= Bit(UnitList.IdleEngineers);
        if (bp.Has(UnitCategory.Factory)) lists |= Bit(UnitList.IdleFactories);
        return lists;
    }

    /// <summary>Room for the units of a snapshot, before <see cref="Ask"/>.</summary>
    internal void Begin(int units)
    {
        if (_units.Length < units) Array.Resize(ref _units, Math.Max(units, _units.Length * 2));
    }

    /// <summary>The lists of the unit at place <paramref name="k"/> of the snapshot, which had <paramref name="lost"/> more health in the one
    /// before. Any thread, each place once.</summary>
    internal void Ask(int k, in UnitView v, float lost)
    {
        uint x = _ofBlueprint[v.Bp];
        if ((v.Flags & UnitFlags.UnderConstruction) != 0) x &= ~OnlyBuilt;
        if ((v.Status & UnitStatus.Cloaked) != 0) x &= ~OnlySeen;
        if (v.Status == UnitStatus.None) x &= ~Bit(UnitList.Status);
        if (DamageRules.Stage(v.HealthFrac) == 0) x &= ~Bit(UnitList.Burning);
        if (v.WorkTarget == -1 || v.WorkTarget == v.Index) x &= ~Bit(UnitList.Builders);
        if (v.TeleportFrac < 0) x &= ~Bit(UnitList.Teleporting);
        if (v.UpgradeBp < 0) x &= ~Bit(UnitList.Upgrading);
        if (v.HealthFrac >= HealthBars.DamagedBelow && (v.Flags & UnitFlags.UnderConstruction) == 0) x &= ~Bit(UnitList.Hurt);
        if (!(lost >= HitLoss)) x &= ~Bit(UnitList.Hit);
        if ((v.Flags & UnitFlags.Building) == 0) x &= ~Bit(UnitList.Working);
        if (v.OrderCount == 0) x &= ~Bit(UnitList.Ordered);
        if ((x & Bit(UnitList.MotionSounds)) != 0 && !Sounds(in v)) x &= ~Bit(UnitList.MotionSounds);
        if ((x & Bit(UnitList.IdleEngineers)) != 0) x &= ~Bit(SelectionMath.IsIdleEngineer(_db[v.Bp], v) ? UnitList.IdleFactories : UnitList.IdleEngineers);
        if ((x & Bit(UnitList.IdleFactories)) != 0 && !SelectionMath.IsIdleFactory(_db[v.Bp], v)) x &= ~Bit(UnitList.IdleFactories);
        _units[k] = (v.Index, x);
    }

    private bool Sounds(in UnitView v) =>
        (v.Flags & (UnitFlags.Dead | UnitFlags.UnderConstruction | UnitFlags.Carried | UnitFlags.RadarOnly)) == 0
        && ((v.Flags & UnitFlags.Surfaced) != 0 || _db[v.Bp].Movement.Layer != MotionLayer.Sub);

    /// <summary>Writes the lists from the answers of the first <paramref name="units"/> places.</summary>
    internal void Gather(int units)
    {
        Array.Clear(_count);
        foreach (var (slot, lists) in _units.AsSpan(0, units))
            for (uint x = lists; x != 0; x &= x - 1)
            {
                int i = BitOperations.TrailingZeroCount(x), n = _count[i]++;
                if (n == _slots[i].Length) Array.Resize(ref _slots[i], Math.Max(64, n * 2));
                _slots[i][n] = slot;
            }
    }
}

/// <summary>
/// (R3) Some units of one snapshot, one bit for each sim slot: which are selected, asked for every icon and dot, and "these or those"
/// without a unit twice. Read in slot order, as the snapshot is: <c>for (int s = set.Next(0); s >= 0; s = set.Next(s + 1))</c>.
/// </summary>
public sealed class SlotSet
{
    private ulong[] _bits = [];

    public void Clear() => Array.Clear(_bits);

    /// <summary>Slot n is bit n % 64 of word n / 64.</summary>
    public ReadOnlySpan<ulong> Bits => _bits;

    public void Add(int slot)
    {
        int i = slot >> 6;
        if (i >= _bits.Length) Array.Resize(ref _bits, Math.Max(i + 1, _bits.Length * 2));
        _bits[i] |= 1UL << slot;
    }

    public void Add(ReadOnlySpan<int> slots)
    {
        foreach (int slot in slots) Add(slot);
    }

    /// <summary>Becomes the units among <paramref name="units"/> that are in the snapshot.</summary>
    public void Fill(SimSnapshot s, List<UnitHandle> units)
    {
        Clear();
        foreach (var h in units)
            if ((uint)h.Index < (uint)s.SlotToView.Length && s.SlotToView[h.Index] is >= 0 and var k && s.Units[k].Gen == h.Generation) Add(h.Index);
    }

    public bool Contains(int slot) => (uint)(slot >> 6) < (uint)_bits.Length && (_bits[slot >> 6] >> slot & 1) != 0;

    /// <summary>The first slot of the set from <paramref name="slot"/> on, -1 = none.</summary>
    public int Next(int slot)
    {
        int i = slot >> 6;
        if (i >= _bits.Length) return -1;
        ulong x = _bits[i] & ulong.MaxValue << slot;
        while (x == 0)
            if (++i == _bits.Length) return -1;
            else x = _bits[i];
        return i << 6 | BitOperations.TrailingZeroCount(x);
    }
}

public static class SnapshotSlots
{
    /// <summary>The view of the unit in a slot that is known to be in this snapshot (an entry of <see cref="UnitLists"/>).</summary>
    public static ref UnitView At(this SimSnapshot s, int slot) => ref s.Units[s.SlotToView[slot]];
}
