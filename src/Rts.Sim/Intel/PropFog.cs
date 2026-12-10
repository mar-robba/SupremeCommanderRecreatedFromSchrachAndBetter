using System.Numerics;
using System.Runtime.InteropServices;
using Rts.Sim.Core;
using Rts.Sim.Snapshot;
using Rts.Sim.World;

namespace Rts.Sim.Systems;

/// <summary>(M7) What a team remembers of a prop that changed out of its sight: the state it last saw
/// (<see cref="Last"/>), or that it does not know the prop at all (<see cref="Hidden"/>: it appeared out of sight).</summary>
public struct PropMemo
{
    public int Slot, Id;
    public bool Hidden;
    /// <summary>The prop as last seen (Pos.y = terrain height).</summary>
    public PropView Last;
}

public enum PropChangeKind : byte { Spawned, Changed, Freed }

/// <summary>(M7) One entry of <see cref="PropStore.ChangeLog"/>: the prop's state just BEFORE the change.</summary>
public struct PropChange
{
    public int Slot, Id;
    public PropChangeKind Kind;
    public PropView Pre;
}

/// <summary>
/// (M7) Fog memory of props (wrecks, trees, rocks) per team, in the sim: a team's snapshot holds only props of cells
/// it has explored, in the state it last saw them.
/// <list type="bullet">
/// <item><see cref="PropStore"/> logs every spawn, change (<see cref="PropStore.Touch"/>, flags) and free with the
/// state before it; <see cref="Flush"/> (sequential, end of <c>Simulation.Step</c>, before the snapshot) turns each
/// entry, for every team whose vision does not cover the prop but whose fog has explored its cell, into a
/// <see cref="PropMemo"/> unless one exists: a spawn = Hidden, a change or a free = the state before.</item>
/// <item><see cref="DropSeen"/> (per team, parallel over teams, right after the vision grids) forgets the memos of cells
/// in vision: the team sees the live state again. (E4) Each forgotten memo goes to the team's
/// <see cref="TeamIntel.MemoDrops"/> feed, which the snapshot streams read.</item>
/// <item>The snapshot writer (<see cref="WriteProps"/>): cell in vision = live; never explored = absent; explored =
/// the memo if any (Hidden = absent), else live (unchanged since seen); plus the memos of props freed since.</item>
/// </list>
/// Display state only (not in <c>StateHash</c>), saved with the team intel. Changes of the first tick (the map setup)
/// are not logged: props that exist at the start are known in explored cells.
/// </summary>
public static class PropFog
{
    /// <summary>Sequential, end of the tick: logged prop changes become per-team memos.</summary>
    public static void Flush(SimWorld w)
    {
        var props = w.Props;
        var log = props.ChangeLog;
        if (log == null) { props.ChangeLog = new List<PropChange>(); return; } // first tick of a fresh world
        if (log.Count == 0) return;
        var intel = w.Intel;
        if (!intel.Enabled || intel.Version <= 1) { log.Clear(); return; }
        var span = CollectionsMarshal.AsSpan(log);
        bool hit = false;
        for (int t = 0; t < intel.TeamCount; t++)
        {
            var ti = intel.Teams[t];
            foreach (ref var c in span)
            {
                var p2 = new Vector2(c.Pre.Pos.X, c.Pre.Pos.Z);
                if (IntelService.Test(ti.Vision, intel.BitIndex(p2))) continue; // seen happening: live
                if (ti.Fog[intel.CellIndex(p2)] == IntelService.FogUnexplored) continue; // shown when first seen
                var memos = ti.PropMemos ??= new List<PropMemo>();
                var index = IndexOf(ti);
                bool has = index.TryGetValue(c.Id, out int mi);
                if (c.Kind == PropChangeKind.Freed && has && memos[mi].Hidden) { RemoveAt(ti, mi); continue; } // never known
                if (has) continue; // the first change out of sight holds the state last seen
                var last = c.Pre;
                last.Pos.Y = w.Terrain.GetHeight(p2);
                index[c.Id] = memos.Count;
                memos.Add(new PropMemo { Slot = c.Slot, Id = c.Id, Hidden = c.Kind == PropChangeKind.Spawned, Last = last });
                hit = true;
            }
        }
        log.Clear();
        if (hit) Testing.SimCoverage.Hit(w, Testing.CoverageEvent.PropRemembered);
    }

    /// <summary>Per team (parallel over teams, after its vision grid): forgets the memos of cells now in vision.</summary>
    internal static void DropSeen(SimWorld w, TeamIntel ti)
    {
        var memos = ti.PropMemos;
        if (memos == null || memos.Count == 0) return;
        var intel = w.Intel;
        int n = 0;
        for (int k = 0; k < memos.Count; k++)
        {
            var m = memos[k];
            if (IntelService.Test(ti.Vision, intel.BitIndex(new Vector2(m.Last.Pos.X, m.Last.Pos.Z)))) { LogDrop(ti, m.Slot, m.Id); continue; }
            memos[n++] = m;
        }
        if (n == memos.Count) return;
        memos.RemoveRange(n, memos.Count - n);
        ti.MemoIndexValid = false;
    }

    /// <summary>(E4) Appends a forgotten memo to the team's feed (capped: the oldest half is dropped, a stream behind it
    /// sends everything).</summary>
    private static void LogDrop(TeamIntel ti, int slot, int id)
    {
        var log = ti.MemoDrops ??= new List<(int, int)>();
        if (log.Count >= 4096)
        {
            int drop = log.Count / 2;
            log.RemoveRange(0, drop);
            ti.MemoDropStart += drop;
        }
        log.Add((slot, id));
    }

    /// <summary>(E4) Position after the last entry of <see cref="TeamIntel.MemoDrops"/>.</summary>
    internal static long DropEnd(TeamIntel? ti) => ti == null ? 0 : ti.MemoDropStart + (ti.MemoDrops?.Count ?? 0);

    /// <summary>Fog-filtered props of the view army's team (see the class summary). <paramref name="mark"/>: per prop
    /// slot scratch, all -1 (left all -1).</summary>
    internal static void WriteProps(SimWorld w, SimSnapshot s, int viewArmy, int[] mark)
    {
        var props = w.Props;
        var intel = w.Intel;
        var ti = intel.Teams[intel.TeamOf(viewArmy)];
        var memos = ti.PropMemos;
        int mc = memos?.Count ?? 0;
        for (int k = 0; k < mc; k++)
        {
            var m = memos![k];
            if (props.Alive[m.Slot] && props.Id[m.Slot] == m.Id) mark[m.Slot] = k;
        }
        s.PropCount = 0;
        foreach (int i in props.AliveList)
        {
            var pos = props.Pos[i];
            int memo = mark[i];
            if (IntelService.Test(ti.Vision, intel.BitIndex(pos))) { Add(s, Live(w, i)); continue; }
            if (ti.Fog[intel.CellIndex(pos)] == IntelService.FogUnexplored) continue;
            if (memo < 0) Add(s, Live(w, i));
            else if (!memos![memo].Hidden) Add(s, memos[memo].Last);
        }
        for (int k = 0; k < mc; k++)
        {
            var m = memos![k];
            if (props.Alive[m.Slot] && props.Id[m.Slot] == m.Id) { mark[m.Slot] = -1; continue; }
            if (!m.Hidden) Add(s, m.Last); // freed out of sight: still remembered (its cell is not in vision: DropSeen)
        }
    }

    /// <summary>(E4) The view of one prop for team <paramref name="ti"/> by the rules of <see cref="WriteProps"/> (snapshot
    /// stream deltas). <paramref name="slot"/> may be stale or -1 (the prop was freed: only a memo can show it).
    /// False = the team does not see it (absent from its snapshot).</summary>
    internal static bool ViewOne(SimWorld w, TeamIntel ti, int slot, int id, out PropView v)
    {
        var props = w.Props;
        var intel = w.Intel;
        v = default;
        bool alive = (uint)slot < (uint)props.Capacity && props.Alive[slot] && props.Id[slot] == id;
        int mi = -1;
        bool hasMemo = ti.PropMemos is { Count: > 0 } && IndexOf(ti).TryGetValue(id, out mi);
        if (alive)
        {
            var pos = props.Pos[slot];
            if (IntelService.Test(ti.Vision, intel.BitIndex(pos))) { v = Live(w, slot); return true; }
            if (ti.Fog[intel.CellIndex(pos)] == IntelService.FogUnexplored) return false;
            if (!hasMemo) { v = Live(w, slot); return true; }
        }
        else if (!hasMemo) return false;
        var m = ti.PropMemos![mi];
        if (m.Hidden) return false;
        v = m.Last;
        return true;
    }

    /// <summary>The live view of prop i.</summary>
    internal static PropView Live(SimWorld w, int i)
    {
        var v = w.Props.ViewOf(i);
        v.Pos.Y = w.Terrain.GetHeight(w.Props.Pos[i]);
        return v;
    }

    private static void Add(SimSnapshot s, in PropView v)
    {
        if (s.PropCount == s.Props.Length) Array.Resize(ref s.Props, s.Props.Length * 2);
        s.Props[s.PropCount++] = v;
    }

    private static Dictionary<int, int> IndexOf(TeamIntel ti)
    {
        var index = ti.MemoIndex ??= new Dictionary<int, int>();
        if (ti.MemoIndexValid) return index;
        index.Clear();
        var memos = ti.PropMemos!;
        for (int k = 0; k < memos.Count; k++) index[memos[k].Id] = k;
        ti.MemoIndexValid = true;
        return index;
    }

    private static void RemoveAt(TeamIntel ti, int mi)
    {
        var memos = ti.PropMemos!;
        var index = ti.MemoIndex!;
        index.Remove(memos[mi].Id);
        int last = memos.Count - 1;
        if (mi != last)
        {
            memos[mi] = memos[last];
            index[memos[mi].Id] = mi;
        }
        memos.RemoveAt(last);
    }
}
