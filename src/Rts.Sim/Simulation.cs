using System.Diagnostics;
using System.Numerics;
using Rts.Sim.Core;
using Rts.Sim.Orders;
using Rts.Sim.Snapshot;
using Rts.Sim.Systems;
using Rts.Sim.World;

namespace Rts.Sim;

/// <summary>
/// The fixed-order tick pipeline. One call to <see cref="Step"/> advances the world by SimWorld.Dt (0.1 s).
/// Deterministic: same initial world + same commands per tick => same state, regardless of thread count.
/// </summary>
public sealed class Simulation
{
    public readonly SimWorld World;
    [field: Persistence.NoSave] public double LastTickMs { get; private set; } // wall clock, not saved
    /// <summary>Per-stage wall-clock ms of the last tick (diagnostics, not saved).</summary>
    [Persistence.NoSave] public readonly Core.SimProfile Profile = new();
    /// <summary>Commands produced by the skirmish AI this tick (reused list).</summary>
    private readonly List<Command> _aiCommands = new();

    public Simulation(SimWorld world) => World = world;

    public void Step(IReadOnlyList<Command> commands)
    {
        long sw = Stopwatch.GetTimestamp(); // (no Stopwatch object per tick)
        var w = World;
        var pf = Profile;
        pf.Begin();
        w.Tick++;
        Combat.EmpStun.Expire(w); // EMP stuns that ran out (Combat/EmpStun)

        CommandSystem.Run(w, commands);
        pf.Lap(SimProfile.Stage.Commands);
        AI.AiSystem.Run(w, _aiCommands); // skirmish AI armies think and issue normal commands
        CommandSystem.Run(w, _aiCommands);
        pf.Lap(SimProfile.Stage.Ai);
        SandboxSystem.BeginTick(w); // sandbox only: batched spawns, infinite resources, instant build
        Transport.TransportSystem.Run(w); // load/unload/dock (before AliveList: carried units leave the map), fuel
        pf.Lap(SimProfile.Stage.Transport);
        w.Units.RebuildAliveList();
        w.Projectiles.RebuildAliveList();
        w.Grid.Rebuild(w.Units);
        pf.Lap(SimProfile.Stage.Rebuild);

        IntelSystem.Run(w);
        pf.Lap(SimProfile.Stage.Intel);
        AdjacencySystem.Run(w); // adjacency bonuses (recomputed only when structures change)
        EconomySystem.Run(w);
        pf.Lap(SimProfile.Stage.Economy);
        OrderSystem.Run(w);
        pf.Lap(SimProfile.Stage.Orders);
        ConstructionSystem.Run(w);
        Commander.TeleportSystem.Run(w); // personal teleporter: charge (adds to the energy request ConstructionSystem reset), jump
        pf.Lap(SimProfile.Stage.Construction);
        FactorySystem.Run(w);
        pf.Lap(SimProfile.Stage.Factory);
        PathSystem.Run(w);
        pf.Lap(SimProfile.Stage.Path);
        MovementSystem.Run(w);
        pf.Lap(SimProfile.Stage.Movement);
        Experimental.ExperimentalSystem.Run(w); // crush, death blasts, mobile factories, energy-per-shot charging
        PropSystem.Run(w); // trees: knocked over by moving units, burning (World/PropSystem)
        Commander.CommanderDeathBlast.Run(w); // commander death blasts (queued by OnUnitDeath) -> strategic detonation queue
        Strategic.StrategicSystem.Run(w); // shields, silos, launches, missile defense
        pf.Lap(SimProfile.Stage.Special);
        Combat.OverchargeSystem.Run(w); // ACU Overcharge: arm the next shot from army energy storage
        Combat.Overkill.Rebuild(w); // (M5) damage of projectiles in flight per target (AvoidOverkill weapons)
        TargetingSystem.Run(w);
        Rules.NoRush.Run(w); // (M8) no-rush timer: hold units in their zone, drop targets in foreign zones (off = one compare)
        Combat.Overkill.Reserve(w); // (M5) ready AvoidOverkill shots reserve their damage; covered targets dropped
        pf.Lap(SimProfile.Stage.Targeting);
        WeaponSystem.Run(w);
        pf.Lap(SimProfile.Stage.Weapons);
        ProjectileSystem.Run(w);
        pf.Lap(SimProfile.Stage.Projectiles);
        DamageSystem.Run(w);
        pf.Lap(SimProfile.Stage.Damage);
        CleanupSystem.Run(w);
        PropFog.Flush(w); // (M7) prop changes out of sight -> per-team fog memory (before the snapshot)
        pf.Lap(SimProfile.Stage.Cleanup);

        LastTickMs = Stopwatch.GetElapsedTime(sw).TotalMilliseconds;
    }

    public void Step() => Step(Array.Empty<Command>());

    public void WriteSnapshot(SimSnapshot s) => WriteSnapshot(s, -1);

    /// <summary>viewArmy &gt;= 0: fog-of-war filtered snapshot for that army (-1 = everything visible).</summary>
    public void WriteSnapshot(SimSnapshot s, int viewArmy) => WriteSnapshot(s, viewArmy, null);

    /// <summary>(E4) With a <see cref="SnapshotStream"/>: props and fog as deltas for that consumer.</summary>
    public void WriteSnapshot(SimSnapshot s, int viewArmy, SnapshotStream? stream)
    {
        SnapshotWriter.Write(World, s, viewArmy, stream);
        s.TickDurationMs = LastTickMs;
        SandboxSystem.WriteSnapshot(World, s); // sandbox status (null outside sandbox)
    }

    /// <summary>Hash of the gameplay-relevant state (for determinism tests and multiplayer desync checks).</summary>
    public ulong StateHash()
    {
        var w = World;
        var u = w.Units;
        ulong h = 1469598103934665603UL;
        void Mix(ulong v) { h ^= v; h *= 1099511628211UL; }
        void MixF(float f) => Mix(BitConverter.SingleToUInt32Bits(f));
        Mix((ulong)w.Tick);
        for (int i = 0; i < u.Capacity; i++)
        {
            if (!u.Alive[i]) continue;
            Mix((ulong)i); Mix((ulong)u.Gen[i]); Mix((ulong)u.Bp[i]); Mix((ulong)u.Army[i]);
            MixF(u.Pos[i].X); MixF(u.Pos[i].Y); MixF(u.Heading[i]); MixF(u.Health[i]); MixF(u.BuildFraction[i]);
            if (u.Upgrade[i].Active) { Mix((ulong)u.Upgrade[i].TargetBp); MixF(u.Upgrade[i].Fraction); }
        }
        var p = w.Projectiles;
        for (int i = 0; i < p.Capacity; i++)
        {
            if (!p.Alive[i]) continue;
            Mix((ulong)i); MixF(p.Pos[i].X); MixF(p.Pos[i].Y); MixF(p.Pos[i].Z);
        }
        foreach (int i in w.Props.AliveList) { Mix((ulong)i); MixF(w.Props.Mass[i]); MixF(w.Props.Energy[i]); Mix((ulong)w.Props.Flags[i]); }
        foreach (var a in w.Armies) { MixF(a.Eco.Mass); MixF(a.Eco.Energy); }
        Mix(Strategic.StrategicSystem.Hash(w));
        Mix(Transport.TransportSystem.Hash(w));
        Mix(Experimental.ExperimentalSystem.Hash(w));
        Mix(Commander.CommanderDeathBlast.Hash(w));
        Mix(Combat.OverchargeSystem.Hash(w));
        Mix(Commander.TeleportSystem.Hash(w));
        if (Combat.AirCrash.Hash(w) is var crashes and not 0) Mix(crashes); // (M3) only once an aircraft has crashed
        if (JammerSystem.Hash(w) is var jam and not 0) Mix(jam); // (M7) only while a radar jammer is active
        return h;
    }
}
