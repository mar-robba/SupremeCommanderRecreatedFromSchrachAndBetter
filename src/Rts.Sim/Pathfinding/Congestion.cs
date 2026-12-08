using System.Numerics;
using System.Runtime.CompilerServices;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Persistence;
using Rts.Sim.World;

namespace Rts.Sim.Pathfinding;

/// <summary>
/// (E5) Crowd congestion per nav sector (16 x 16 cells; the congestion maps of GAP2-17): how many surface units with
/// a goal are jammed (no progress for <see cref="JamStuck"/> s) in each sector. Rebuilt SEQUENTIALLY at the start of
/// every <see cref="Systems.PathSystem"/> run from saved unit state (position, goal, stuck time), so every solve of a
/// tick reads the same counts, nothing depends on which unit asked first, and nothing is saved: the table is
/// <c>[NoSave]</c> and rebuilt before its first use after a load (rule 9).
/// Users: <see cref="PathSolver"/> (a solve whose goal-field route enters a packed sector searches the region graph
/// again with <see cref="Penalty"/> on packed sectors; the shared goal fields stay pure) and the path gather
/// (<see cref="WantsReroute"/>: a slowed unit whose next waypoint lies in a packed sector it has not entered re-plans).
/// </summary>
public sealed class Congestion
{
    /// <summary>Jammed units that make a sector "packed" (only packed sectors cost extra).</summary>
    public const int Packed = 10;
    /// <summary>Region-edge cost (10 per cell walked) added per jammed unit for entering a packed sector: a jammed
    /// unit ahead costs about the time to walk 3 cells.</summary>
    public const int PenaltyPerUnit = 30;
    /// <summary>Stuck time (MovementSystem's no-progress clock) from which a moving unit counts as jammed.</summary>
    public const float JamStuck = 0.5f;
    /// <summary>Stuck time from which a unit whose way ahead is packed re-plans.</summary>
    public const float RerouteStuck = 1f;
    /// <summary>A unit checks for a re-plan once every this many ticks (staggered by unit index).</summary>
    public const int RerouteEvery = 10;

    [NoSave] private static readonly ConditionalWeakTable<SimWorld, Congestion> Tables = new();

    /// <summary>The world's table (created empty; <see cref="Rebuild"/> fills it).</summary>
    public static Congestion Of(SimWorld w) => Tables.GetValue(w, static _ => new Congestion());

    /// <summary>Sectors across / down (the nav graphs' sector grid).</summary>
    public int SX, SY;
    private int[] _count = [];
    private readonly List<int> _touched = new();
    /// <summary>Number of packed sectors (0 = no congestion: solves and the gather skip every check).</summary>
    public int PackedSectors { get; private set; }
    public bool Active => PackedSectors > 0;
    /// <summary>Stats (not sim state): solves whose route left the goal field's, re-plans the gather asked for.</summary>
    public long Reroutes, Replans;
    private long _reroutesCovered;

    /// <summary>Counts the jammed units per sector (sequential; before the parallel path solves).</summary>
    public void Rebuild(SimWorld w)
    {
        // Coverage of last tick's detours (the solver has no world): reported here, sequentially.
        for (long d = Interlocked.Read(ref Reroutes); _reroutesCovered < d; _reroutesCovered++)
            Testing.SimCoverage.Hit(w, Testing.CoverageEvent.CongestionDetour);
        int sx = (w.Terrain.Width + NavGraph.S - 1) / NavGraph.S, sy = (w.Terrain.Height + NavGraph.S - 1) / NavGraph.S;
        if (_count.Length != sx * sy) { _count = new int[sx * sy]; _touched.Clear(); }
        SX = sx; SY = sy;
        foreach (int s in _touched) _count[s] = 0;
        _touched.Clear();
        PackedSectors = 0;
        var u = w.Units;
        for (int k = 0; k < u.AliveCount; k++)
        {
            int i = u.AliveList[k];
            ref readonly var mv = ref u.Move[i];
            if (!mv.HasGoal || mv.StuckTime < JamStuck) continue;
            var bp = w.BpOf(i);
            if (bp.IsStructure || bp.Movement.Layer is MotionLayer.Air or MotionLayer.Orbital or MotionLayer.None) continue;
            int s = SectorOf(u.Pos[i]);
            if (_count[s]++ == 0) _touched.Add(s);
            if (_count[s] == Packed) PackedSectors++;
        }
    }

    public int SectorOf(Vector2 p)
    {
        int x = Math.Clamp((int)p.X / NavGraph.S, 0, SX - 1), z = Math.Clamp((int)p.Y / NavGraph.S, 0, SY - 1);
        return z * SX + x;
    }

    /// <summary>Jammed units in a sector.</summary>
    public int CountOf(int sector) => (uint)sector < (uint)_count.Length ? _count[sector] : 0;
    public bool IsPacked(int sector) => CountOf(sector) >= Packed;
    /// <summary>Extra region-edge cost for entering the sector (0 unless packed).</summary>
    public int Penalty(int sector)
    {
        int c = CountOf(sector);
        return c >= Packed ? c * PenaltyPerUnit : 0;
    }

    /// <summary>
    /// A unit with a valid path asks for a new one when it has been slowed (stuck time over <see cref="RerouteStuck"/>)
    /// and its next waypoint (or the one after, when the next lies in its own sector) is in a packed sector that is
    /// neither its own nor its goal's: the new solve weighs the jam against a detour. Checked once every
    /// <see cref="RerouteEvery"/> ticks per unit. Read-only (called from the parallel gather).
    /// </summary>
    public bool WantsReroute(SimWorld w, int i, in MoveState mv, Vector2 pos)
    {
        if (!Active || mv.StuckTime < RerouteStuck || (w.Tick + i) % RerouteEvery != 0) return false;
        var pts = w.Paths.PathOf(i);
        int here = SectorOf(pos), goal = SectorOf(mv.Goal);
        for (int k = mv.PathIndex; k < pts.Length && k < mv.PathIndex + 2; k++)
        {
            int s = SectorOf(pts[k]);
            if (s == here) continue;
            if (s == goal || !IsPacked(s)) return false;
            Interlocked.Increment(ref Replans);
            Testing.SimCoverage.Hit(w, Testing.CoverageEvent.CongestionReplan);
            return true;
        }
        return false;
    }
}
