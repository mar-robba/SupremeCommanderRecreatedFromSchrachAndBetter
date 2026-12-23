using System.Numerics;
using Rts.Client.UI;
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

    private static readonly uint OnlyBuilt = Bit(UnitList.Burning) | Bit(UnitList.Builders) | Bit(UnitList.Fatboys) | Bit(UnitList.Kennels) | Bit(UnitList.Wakes);
    private static readonly uint OnlySeen = Bit(UnitList.Burning) | Bit(UnitList.Aircraft);

    private readonly uint[] _ofBlueprint;                 // the lists a unit of the blueprint can be in
    private (int Slot, uint In)[] _units = [];            // by place in the snapshot
    private readonly int[][] _slots = new int[N][];
    private readonly int[] _count = new int[N];

    public UnitLists(BlueprintDb db)
    {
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
        uint lists = Bit(UnitList.Status) | Bit(UnitList.Burning) | Bit(UnitList.Teleporting) | Bit(UnitList.Upgrading) | Bit(IconRenderer.LayerOf(bp));
        if (fatboy) lists |= Bit(UnitList.Fatboys);
        if (station == StationDrones.Kind.Kennel) lists |= Bit(UnitList.Kennels);
        if (!fatboy && station == StationDrones.Kind.None) lists |= Bit(UnitList.Builders);
        if (bp.Movement.Layer == MotionLayer.Air) lists |= Bit(UnitList.Aircraft);
        if (bp.Movement.Layer is MotionLayer.Water or MotionLayer.Hover) lists |= Bit(UnitList.Wakes);
        return lists;
    }

    /// <summary>Room for the units of a snapshot, before <see cref="Ask"/>.</summary>
    internal void Begin(int units)
    {
        if (_units.Length < units) Array.Resize(ref _units, Math.Max(units, _units.Length * 2));
    }

    /// <summary>The lists of the unit at place <paramref name="k"/> of the snapshot. Any thread, each place once.</summary>
    internal void Ask(int k, in UnitView v)
    {
        uint x = _ofBlueprint[v.Bp];
        if ((v.Flags & UnitFlags.UnderConstruction) != 0) x &= ~OnlyBuilt;
        if ((v.Status & UnitStatus.Cloaked) != 0) x &= ~OnlySeen;
        if (v.Status == UnitStatus.None) x &= ~Bit(UnitList.Status);
        if (DamageRules.Stage(v.HealthFrac) == 0) x &= ~Bit(UnitList.Burning);
        if (v.WorkTarget == -1 || v.WorkTarget == v.Index) x &= ~Bit(UnitList.Builders);
        if (v.TeleportFrac < 0) x &= ~Bit(UnitList.Teleporting);
        if (v.UpgradeBp < 0) x &= ~Bit(UnitList.Upgrading);
        _units[k] = (v.Index, x);
    }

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

public static class SnapshotSlots
{
    /// <summary>The view of the unit in a slot that is known to be in this snapshot (an entry of <see cref="UnitLists"/>).</summary>
    public static ref UnitView At(this SimSnapshot s, int slot) => ref s.Units[s.SlotToView[slot]];
}
