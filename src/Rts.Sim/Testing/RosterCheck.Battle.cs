using System.Numerics;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Map;
using Rts.Sim.Orders;
using Rts.Sim.Persistence;
using Rts.Sim.Systems;
using Rts.Sim.World;

namespace Rts.Sim.Testing;

/// <summary>Outcome of <see cref="RosterCheck.Battle"/>; <paramref name="Failure"/> is null when it passed.</summary>
public sealed record RosterBattleResult(int Units, int Died, ulong Hash, string? Failure);

/// <summary>(A14) The battle of the roster check: the first faction against the second, a few of every mobile armed unit
/// of each, on a map with land and water, attack-moving at each other. No AI.</summary>
public static partial class RosterCheck
{
    private const int BattleCopies = 2, BattleMap = 256, BattleSeed = 14;

    /// <summary>
    /// Runs the battle on 4 threads (invariants every <see cref="SimInvariants.DefaultInterval"/> ticks, save → load in
    /// the middle, the copy following to the end; the replay meets its hashes) and again on 1 thread: the same hash.
    /// </summary>
    public static RosterBattleResult Battle(BlueprintDb db, int ticks = 3000)
    {
        int threads = Par.MaxThreads;
        try
        {
            Par.MaxThreads = 4;
            var many = Fight(db, ticks, checks: true);
            if (many.Failure != null) return many;
            Par.MaxThreads = 1;
            var one = Fight(db, ticks, checks: false);
            if (one.Failure != null) return one;
            return one.Hash == many.Hash ? many : many with { Failure = $"hash {many.Hash:X16} on 4 threads, {one.Hash:X16} on 1" };
        }
        finally { Par.MaxThreads = threads; }
    }

    private static RosterBattleResult Fight(BlueprintDb db, int ticks, bool checks)
    {
        var factions = new[] { db.Factions.All[0].Id, db.Factions.All[1].Id };
        var settings = new SkirmishSettings
        {
            MapSize = BattleMap, Seed = BattleSeed, AiPlayers = new bool[2], Factions = factions, MapPreset = MapPreset.Lakes,
        };
        var sim = GameSetup.CreateSkirmish(db, settings);
        var w = sim.World;
        var info = GameInfo.ForSkirmish(settings, sim, localArmy: 0, sandbox: false);
        info.Name = "roster battle";
        var recorder = new ReplayRecorder();
        var cmds = new List<Command>();
        var placed = new List<(Vector2 Pos, float Radius, bool Air)>();
        var anchors = new Vector2[2, 2]; // [army, sails]: where its units start, on the average
        var count = new int[2, 2];
        var list = List(db);
        for (int a = 0; a < 2; a++)
            foreach (int bp in list)
            {
                var b = db[bp];
                if (b.Faction != factions[a] || b.IsStructure || !b.IsMobile || Gun(b) == null) continue;
                for (int k = 0; k < BattleCopies; k++)
                {
                    if (FindSpot(w, b, a == 0 ? -1 : 1, placed) is not { } p)
                        return new RosterBattleResult(placed.Count, 0, 0, $"no room on the map for {b.Id}");
                    cmds.Add(new DebugSpawnCommand(a, bp, p, 1));
                    int s = Sails(b) ? 1 : 0;
                    anchors[a, s] += p;
                    count[a, s]++;
                }
            }

        var inv = new SimInvariants(0);
        Simulation? copy = null;
        string? failure = null;
        for (int t = 0; t < ticks && failure == null; t++)
        {
            if (t == 1)
                for (int a = 0; a < 2; a++)
                for (int s = 0; s < 2; s++)
                {
                    var units = new List<UnitHandle>();
                    for (int i = 0; i < w.Units.Capacity; i++)
                        if (w.Units.IsActive(i) && w.Units.Army[i] == a && w.Units.HandleOf(i) != w.Armies[a].Commander
                            && db[w.Units.Bp[i]].IsMobile && Sails(db[w.Units.Bp[i]]) == (s == 1)) units.Add(w.Units.HandleOf(i));
                    if (units.Count == 0 || count[1 - a, s] == 0) continue;
                    cmds.Add(new IssueOrderCommand(a, [.. units], Order.AttackMoveTo(Aim(w, anchors[1 - a, s] / count[1 - a, s], s == 1, placed)), false));
                }
            var run = recorder.BeforeStep(sim, cmds);
            sim.Step(run);
            recorder.AfterStep(sim);
            w.Events.Effects.Clear();
            cmds.Clear();
            if (copy != null)
            {
                copy.Step(run);
                copy.World.Events.Effects.Clear();
            }
            if (!checks) continue;
            if (w.Tick == ticks / 2)
            {
                copy = SaveGame.Decode(SaveGame.Encode(SaveGame.Capture(sim, info, recorder, "roster")), db).Sim;
                if (copy.StateHash() != sim.StateHash()) failure = "save/load: the loaded state has another hash";
            }
            if (failure == null && w.Tick % SimInvariants.DefaultInterval == 0)
            {
                var rep = inv.Check(w);
                if (!rep.Ok) failure = $"tick {w.Tick} invariant " + string.Join("; ", rep.Failures.Select(x => $"{x.Name} x{x.Count}: {x.Detail}"));
            }
        }

        ulong hash = sim.StateHash();
        var died = SimCoverage.Of(w).Died;
        int dead = 0;
        foreach (int bp in list) dead += died[bp];
        if (failure == null && dead == 0) failure = "nobody died: the armies did not meet";
        if (failure == null && checks)
        {
            if (copy!.StateHash() != hash) failure = "save/load: the loaded copy differs at the end";
            else failure = FuzzPlayer.CheckReplay(db, SaveGame.EncodeReplay(info.Clone(), recorder.Snapshot()), w.Tick, hash, out _);
        }
        return new RosterBattleResult(placed.Count, dead, hash, failure);
    }

    /// <summary>A point the group can stand on: the average of the enemy's spots, or for ships the spot nearest to it
    /// (the average of spots on two lakes can be on land).</summary>
    private static Vector2 Aim(SimWorld w, Vector2 average, bool sails, List<(Vector2 Pos, float Radius, bool Air)> placed)
    {
        if (!sails || w.Terrain.CanTraverse(MotionLayer.Water, (int)average.X, (int)average.Y)) return average;
        var best = average;
        float d = float.MaxValue;
        foreach (var o in placed)
        {
            float x = Vector2.Distance(o.Pos, average);
            if (x < d && !o.Air && w.Terrain.CanTraverse(MotionLayer.Water, (int)o.Pos.X, (int)o.Pos.Y)) { best = o.Pos; d = x; }
        }
        return best;
    }

    /// <summary>The free spot for one unit nearest to its side's starting point (rings around it, on its half).</summary>
    private static Vector2? FindSpot(SimWorld w, UnitBlueprint b, int side, List<(Vector2 Pos, float Radius, bool Air)> placed)
    {
        var centre = new Vector2(BattleMap / 2);
        var from = centre + new Vector2(side * 40, 0);
        bool air = b.Movement.Layer is MotionLayer.Air or MotionLayer.Orbital;
        for (float r = 0; r < BattleMap; r += 2)
        {
            int steps = Math.Max(1, (int)(r * 2));
            for (int k = 0; k < steps; k++)
            {
                float angle = k * (MathF.PI * 2 / steps);
                var p = from + new Vector2(DMath.Cos(angle), DMath.Sin(angle)) * r;
                if (p.X < 4 || p.Y < 4 || p.X > BattleMap - 4 || p.Y > BattleMap - 4 || (p.X - centre.X) * side < 12) continue;
                if (!CommandValidation.DebugSpawnSpot(w, b, p)) continue;
                bool free = true;
                foreach (var o in placed)
                    if (o.Air == air && Vector2.Distance(o.Pos, p) < o.Radius + b.Radius + 0.6f) { free = false; break; }
                if (!free) continue;
                placed.Add((p, b.Radius, air));
                return p;
            }
        }
        return null;
    }
}
