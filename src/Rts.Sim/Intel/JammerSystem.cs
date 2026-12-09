using System.Numerics;
using System.Runtime.CompilerServices;
using Rts.Sim.Core;
using Rts.Sim.World;

namespace Rts.Sim.Systems;

/// <summary>(M7) One false radar contact of a jammer: an offset from the jammer that wanders toward a target point.</summary>
public struct FakeBlip
{
    /// <summary>Jammer slot and generation (a blip belongs to one life of the unit), its army, the blip number k.</summary>
    public int Slot, Gen, Army, K;
    /// <summary>Offset from the jammer now and the point it wanders to (world units, ground plane).</summary>
    public Vector2 Offset, Target;
    /// <summary>Tick at which a new target is picked even if the old one was not reached.</summary>
    public int RetargetTick;
}

/// <summary>(M7) Saved per-world state of the radar jammers: their false blips, sorted by (jammer slot, k).</summary>
public sealed class JammerState
{
    private static readonly ConditionalWeakTable<SimWorld, JammerState> Table = new();
    public static JammerState Of(SimWorld w) => Table.GetValue(w, static _ => new JammerState());
    public static bool TryGet(SimWorld w, out JammerState s) { bool ok = Table.TryGetValue(w, out var st); s = st!; return ok; }

    public readonly List<FakeBlip> Blips = new();
    /// <summary>Per blueprint: false blips (0 = not a jammer). Derived from the immutable blueprints.</summary>
    [Persistence.NoSave] internal int[]? JamCount;
    [Persistence.NoSave] internal List<FakeBlip>? Scratch;
}

/// <summary>
/// (M7) Radar jamming (SupCom <c>JammerBlips</c> / <c>JamRadius</c>): every active jammer (complete, not paused nor
/// carried, powered like stealth: <see cref="StealthSystem.IsPowered"/>) owns <see cref="Data.IntelBlueprint.JamBlips"/>
/// false contacts that wander between <c>JamRadiusMin</c> and <c>JamRadius</c> around it. Sequential, in
/// <see cref="IntelSystem.Run"/> after the grids; randomness from <see cref="DetRandom.For"/> (seed, tick, jammer slot,
/// blip k): identical for any thread count. Who sees them is decided by the snapshot writer
/// (<see cref="Snapshot.IntelSnapshotWriter"/>): enemy teams whose radar covers the jammer and the blip, unless omni covers
/// the jammer or vision the blip. Allies never see them. Blips of a jammer that stops are dropped; a restarted
/// jammer gets new ones.
/// </summary>
public static class JammerSystem
{
    /// <summary>Wander speed of a false blip, world units per second (not in the reference sheet: our choice).</summary>
    public const float WanderSpeed = 4f;
    /// <summary>A false blip picks a new target point every 2..6 s (our choice).</summary>
    public const int RetargetMinTicks = 20, RetargetMaxTicks = 60;

    public static void Run(SimWorld w)
    {
        var db = w.Blueprints;
        var st = JammerState.Of(w); // old saves: absent, created empty
        var jam = st.JamCount ??= BuildCounts(db);
        if (jam.Length == 0) return; // no jammer blueprint at all
        var u = w.Units;
        var old = st.Blips;
        var next = st.Scratch ??= new List<FakeBlip>();
        next.Clear();
        int oi = 0;
        // AliveList is in slot order: the merged list stays sorted by (slot, k).
        for (int k = 0; k < u.AliveCount; k++)
        {
            int i = u.AliveList[k];
            int n = jam[u.Bp[i]];
            if (n == 0 || !StealthSystem.IsPowered(w, i) || Toggles.IsOff(u, i, Orders.ToggleMask.Jamming)) continue; // (M6) jamming toggle
            while (oi < old.Count && old[oi].Slot < i) oi++;
            var it = db[u.Bp[i]].Intel;
            float rMax = MathF.Max(it.JamRadius, 0), rMin = Math.Clamp(it.JamRadiusMin, 0, rMax);
            for (int b = 0; b < n; b++)
            {
                FakeBlip f;
                if (oi < old.Count && old[oi].Slot == i && old[oi].Gen == u.Gen[i] && old[oi].K == b) f = old[oi++];
                else
                {
                    f = new FakeBlip { Slot = i, Gen = u.Gen[i], Army = u.Army[i], K = b };
                    f.Offset = PickPoint(w, i, b, rMin, rMax, 1);
                    f.Target = PickPoint(w, i, b, rMin, rMax, 2);
                    f.RetargetTick = w.Tick + RetargetTicks(w, i, b);
                }
                f.Army = u.Army[i]; // follows a transfer of the jammer (Full Share)
                var d = f.Target - f.Offset;
                float step = WanderSpeed * SimWorld.Dt, len = DMath.Length(d);
                if (len <= step || w.Tick >= f.RetargetTick)
                {
                    if (len <= step) f.Offset = f.Target;
                    f.Target = PickPoint(w, i, b, rMin, rMax, 3);
                    f.RetargetTick = w.Tick + RetargetTicks(w, i, b);
                }
                else f.Offset += d * (step / len);
                next.Add(f);
            }
            while (oi < old.Count && old[oi].Slot == i) oi++;
        }
        if (next.Count > 0 && old.Count == 0) Testing.SimCoverage.Hit(w, Testing.CoverageEvent.JammerActive);
        old.Clear();
        old.AddRange(next);
    }

    /// <summary>World position of a false blip (jammer position + offset, clamped to the map).</summary>
    public static Vector2 PositionOf(SimWorld w, in FakeBlip f) => w.Terrain.Clamp(w.Units.Pos[f.Slot] + f.Offset, 1f);

    /// <summary>State hash of the false blips (0 = no jammer state: the reference hashes stay unchanged).</summary>
    public static ulong Hash(SimWorld w)
    {
        if (!JammerState.TryGet(w, out var st) || st.Blips.Count == 0) return 0;
        ulong h = 14695981039346656037UL;
        foreach (var f in st.Blips)
        {
            h = (h ^ (ulong)(uint)f.Slot) * 1099511628211UL;
            h = (h ^ (ulong)(uint)f.K) * 1099511628211UL;
            h = (h ^ BitConverter.SingleToUInt32Bits(f.Offset.X)) * 1099511628211UL;
            h = (h ^ BitConverter.SingleToUInt32Bits(f.Offset.Y)) * 1099511628211UL;
        }
        return h;
    }

    /// <summary>Per blueprint false-blip counts; empty when no blueprint jams.</summary>
    private static int[] BuildCounts(Data.BlueprintDb db)
    {
        var c = new int[db.Count];
        bool any = false;
        for (int b = 0; b < db.Count; b++) any |= (c[b] = Math.Max(0, db[b].Intel.JamBlips)) > 0;
        return any ? c : [];
    }

    private static int RetargetTicks(SimWorld w, int slot, int k) =>
        DetRandom.For(w.Seed, w.Tick, slot, 0x4A4D0000 + k * 4).Range(RetargetMinTicks, RetargetMaxTicks + 1);

    /// <summary>A random point of the annulus [rMin, rMax] around the jammer (uniform in area).</summary>
    private static Vector2 PickPoint(SimWorld w, int slot, int k, float rMin, float rMax, int salt)
    {
        var rng = DetRandom.For(w.Seed, w.Tick, slot, 0x4A4D0000 + k * 4 + salt);
        float a = rng.Range(0f, MathF.Tau);
        float r = MathF.Sqrt(rng.Range(rMin * rMin, rMax * rMax));
        return DMath.Dir(a) * r;
    }
}
