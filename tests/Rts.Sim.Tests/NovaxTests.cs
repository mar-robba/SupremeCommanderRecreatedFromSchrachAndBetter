using System.Numerics;
using Rts.Sim.Combat;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Experimental;
using Rts.Sim.Orders;
using Rts.Sim.Systems;
using Rts.Sim.World;

namespace Rts.Sim.Tests;

/// <summary>12b-2 satellite center (Experimental/NovaxCenter) and the orbital layer: the center keeps exactly one
/// satellite, the satellite is out of reach of every weapon, blast and stun, and it takes orders like an aircraft.
/// Flat 256 world (ground height 10), units through faction roles.</summary>
public class NovaxTests
{
    private static BlueprintDb Db => TestUtil.Db;
    private static int Role(string role)
    {
        int bp = Db.Factions.RoleBlueprint("uef", role);
        Assert.True(bp >= 0, $"role {role}");
        return bp;
    }
    private static int CenterBp => Role(FactionRoles.ExpSatellite);
    private static int SatBp => Role(FactionRoles.OrbitalSatellite);
    /// <summary>The satellite's orbit: <c>Movement.Altitude</c> is an absolute height (flat world, ground 10).</summary>
    private static float Orbit => Db[SatBp].Movement.Altitude;

    /// <summary>Flat world, armies by team (default: 0 and 1 enemies), storage for every army at the map edge.</summary>
    internal static Simulation World(params int[] teams)
    {
        var sim = CybranTestWorld.Flat(Db, 256, teams);
        for (int a = 0; a < sim.World.Armies.Length; a++)
            for (int k = 0; k < 2; k++)
            {
                CybranTestWorld.Spawn(sim, "uef_t1_mass_storage", a, 8 + k * 3, 6 + a * 8);
                CybranTestWorld.Spawn(sim, "uef_t1_energy_storage", a, 8 + k * 3, 10 + a * 8);
            }
        sim.Step();
        return sim;
    }

    /// <summary>Steps n ticks with full storage for every army.</summary>
    internal static void Run(Simulation sim, int n, params Command[] first)
    {
        for (int t = 0; t < n; t++)
        {
            foreach (var a in sim.World.Armies)
            {
                a.Eco.Mass = a.Eco.MassMax;
                a.Eco.Energy = a.Eco.EnergyMax;
            }
            sim.Step(t == 0 ? first : []);
        }
    }

    private static UnitHandle Spawn(Simulation sim, int bp, int army, float x, float z, bool complete = true) =>
        sim.World.SpawnUnit(bp, army, new Vector2(x, z), 0, complete);

    /// <summary>A center with its satellite finished and in orbit (the 100 s build is cut short).</summary>
    internal static (UnitHandle Center, UnitHandle Sat) Launch(Simulation sim, int army, float x, float z)
    {
        var w = sim.World;
        var u = w.Units;
        var c = Spawn(sim, CenterBp, army, x, z);
        Run(sim, 2);
        var s = NovaxCenter.SatelliteOf(w, c.Index);
        Assert.True(u.IsActive(s), "the center spawned its satellite");
        u.BuildFraction[s.Index] = 0.998f;
        for (int t = 0; t < 50 && !u.IsComplete(s.Index); t++) Run(sim, 1);
        Assert.True(u.IsComplete(s.Index));
        u.Health[s.Index] = Db[SatBp].MaxHealth;
        Run(sim, 100); // the climb
        Assert.InRange(u.Elevation[s.Index], Orbit - 0.1f, Orbit + 0.1f);
        return (c, s);
    }

    private static int Satellites(SimWorld w)
    {
        int n = 0;
        for (int k = 0; k < w.Units.AliveCount; k++)
            if (w.Units.Bp[w.Units.AliveList[k]] == SatBp) n++;
        return n;
    }

    [Fact]
    public void ACenterBuildsOneSatelliteAndNeverASecond()
    {
        var sim = World();
        var w = sim.World;
        var u = w.Units;
        var site = Spawn(sim, CenterBp, 0, 128, 128, complete: false);
        Run(sim, 20);
        Assert.Equal(0, Satellites(w)); // an unfinished center builds nothing
        w.KillUnit(site.Index, UnitHandle.None);

        var c = Spawn(sim, CenterBp, 0, 128, 128);
        Run(sim, 2);
        var s = NovaxCenter.SatelliteOf(w, c.Index);
        Assert.True(u.IsActive(s));
        Assert.False(u.IsComplete(s.Index));
        Assert.Equal(BuilderMode.Build, u.Builder[c.Index].Mode);
        Assert.Equal(s, u.Builder[c.Index].Target);
        float pad = u.Elevation[c.Index] + Db[CenterBp].Visual.Size.Y * NovaxCenter.PadHeight;

        // Paused: no progress. Then 3000 build time at the center's build rate 30 = 100 s.
        Run(sim, 30, new SetPausedCommand(0, [c], true));
        float held = u.BuildFraction[s.Index];
        Run(sim, 30);
        Assert.Equal(held, u.BuildFraction[s.Index]);
        Run(sim, 1, new SetPausedCommand(0, [c], false));
        int ticks = 0;
        for (; ticks < 1200 && !u.IsComplete(s.Index); ticks++)
        {
            Run(sim, 1);
            if (ticks == 500)
            {
                Assert.Equal(pad, u.Elevation[s.Index], 2); // it stays on its pad while it is built
                Assert.Equal(u.Pos[c.Index], u.Pos[s.Index]);
            }
        }
        Assert.InRange(ticks, 985, 1010);
        Assert.Equal(Db[SatBp].MaxHealth, u.Health[s.Index]);

        // It climbs to its orbit (absolute height Movement.Altitude, 6 per second) and the center idles: never a second one.
        Run(sim, 100);
        Assert.InRange(u.Elevation[s.Index], Orbit - 0.1f, Orbit + 0.1f);
        Run(sim, 300);
        Assert.Equal(1, Satellites(w));
        Assert.Equal(s, NovaxCenter.SatelliteOf(w, c.Index));
        Assert.Equal(BuilderMode.None, u.Builder[c.Index].Mode);
        Assert.Equal(0f, u.Econ[c.Index].MassRequest);
    }

    [Fact]
    public void AStationAssistsTheCenter()
    {
        var sim = World();
        var w = sim.World;
        var u = w.Units;
        var c = Spawn(sim, CenterBp, 0, 128, 128);
        var st = Spawn(sim, Role(FactionRoles.EngStationT2), 0, 138, 128); // build rate 40, radius 13
        Run(sim, 12);
        var s = NovaxCenter.SatelliteOf(w, c.Index);
        Assert.Equal(StationSystem.JobAssist, StationSystem.JobOf(w, st.Index));
        Assert.Equal(s, u.Builder[st.Index].Target);
        int ticks = 12;
        for (; ticks < 1200 && !u.IsComplete(s.Index); ticks++) Run(sim, 1);
        Assert.InRange(ticks, 420, 445); // 3000 / (30 + 40) = 42.9 s
    }

    [Fact]
    public void AntiAirNeverTargetsOrDamagesIt()
    {
        var sim = World();
        var w = sim.World;
        var u = w.Units;
        var sat = Spawn(sim, SatBp, 0, 128, 128);
        var scout = Spawn(sim, Role(FactionRoles.AirScoutT1), 0, 126, 126); // control: the anti-air works
        UnitHandle[] aa =
        [
            Spawn(sim, Role(FactionRoles.MobileAaT1), 1, 124, 128),
            Spawn(sim, Role(FactionRoles.MobileAaT2), 1, 128, 123),
            Spawn(sim, Role(FactionRoles.AaT1), 1, 133, 128),
            Spawn(sim, Role(FactionRoles.AaT3), 1, 128, 134),
            // (E8) Far from the scout: a fighter pass flies within 2.5 of its target, where the friendly T3 SAM's
            // splash (DamageRadius 1.5, DamageFriendly) deals 3 x 108 in one tick, more than the per-tick health reset.
            Spawn(sim, Role(FactionRoles.InterceptorT1), 1, 100, 100),
        ];
        float max = Db[SatBp].MaxHealth;
        bool scoutHit = false;
        for (int t = 0; t < 200; t++)
        {
            // An explicit attack order changes nothing.
            Run(sim, 1, t == 60 ? [new IssueOrderCommand(1, aa, Order.AttackUnit(sat), false)] : []);
            foreach (var h in aa)
            {
                Assert.True(u.IsActive(h), $"tick {t}: {w.BpOf(h.Index).Id} died at {u.Pos[h.Index]} el {u.Elevation[h.Index]:F1} (sat el {u.Elevation[sat.Index]:F1})");
                u.Health[h.Index] = Veterancy.MaxHealth(w, h.Index); // the satellite shoots back: keep them alive
                for (int wi = 0; wi < UnitStore.MaxWeapons; wi++)
                    Assert.False(CybranTestWorld.Target(sim, h, wi) == sat, $"tick {t}: {w.BpOf(h.Index).Id} targets the satellite");
            }
            scoutHit |= !u.IsActive(scout) || u.Health[scout.Index] < Db[Role(FactionRoles.AirScoutT1)].MaxHealth;
        }
        Assert.True(scoutHit, "control: the anti-air shot the air scout");
        Assert.True(u.IsActive(sat));
        Assert.Equal(max, u.Health[sat.Index]);
    }

    [Fact]
    public void AreaDamageANukeAndEmpDoNotReachIt()
    {
        var sim = World();
        var w = sim.World;
        var u = w.Units;
        var pos = new Vector2(128, 128);
        var sat = Spawn(sim, SatBp, 0, 128, 128);
        var under = Spawn(sim, Role(FactionRoles.TankT1), 0, 128, 128);
        var near = Spawn(sim, Role(FactionRoles.TankT1), 0, 150, 128);
        Run(sim, 2);
        float max = Db[SatBp].MaxHealth;

        // EMP: the tank is stunned, the satellite is not (max tech 4 = the satellite's tier is allowed).
        Assert.True(EmpStun.TryStun(w, 1, under.Index, 3f, maxTech: 4));
        Assert.False(EmpStun.TryStun(w, 1, sat.Index, 3f, maxTech: 4));
        Run(sim, 1);
        Assert.True((u.Flags[under.Index] & UnitFlags.Stunned) != 0);
        Assert.True((u.Flags[sat.Index] & UnitFlags.Stunned) == 0);

        // A blast on every layer right under it.
        w.Events.AreaDamage.Add(new AreaDamageEvent { Center = pos, Radius = 8, Amount = 5000, Source = UnitHandle.None, SourceArmy = 1, Layers = LayerMask.None });
        Run(sim, 2);
        Assert.False(u.IsActive(under), "control: the tank under the satellite died");
        Assert.Equal(max, u.Health[sat.Index]);

        // A nuke under it.
        Strategic.StrategicApi.Detonate(w, 1, pos, 20f, 50000f, 45f, 5000f);
        Run(sim, 5);
        Assert.False(u.IsActive(near), "control: the tank 22 away died");
        Assert.True(u.IsActive(sat));
        Assert.Equal(max, u.Health[sat.Index]);
    }

    [Fact]
    public void ItObeysMoveAndAttackAndItsBeamKillsAGroundUnit()
    {
        var sim = World();
        var w = sim.World;
        var u = w.Units;
        var sat = Spawn(sim, SatBp, 0, 100, 128);
        var tank = Spawn(sim, Role(FactionRoles.TankT1), 1, 175, 128);
        Run(sim, 2);
        Assert.InRange(u.Elevation[sat.Index], Orbit - 0.1f, Orbit + 0.1f); // a finished satellite spawns in orbit

        var dest = new Vector2(140, 128);
        Run(sim, 180, new IssueOrderCommand(0, [sat], Order.MoveTo(dest), false)); // 40 away at 1 /s²: about 13 s
        // It hovers over its goal (no circling).
        for (int t = 0; t < 60; t++)
        {
            Run(sim, 1);
            Assert.True(Vector2.Distance(u.Pos[sat.Index], dest) < 1f, $"satellite at {u.Pos[sat.Index]}, wanted {dest}");
        }
        Assert.True(u.Orders[sat.Index].IsEmpty);
        Assert.True(u.IsActive(tank));
        Assert.Equal(Db[Role(FactionRoles.TankT1)].MaxHealth, u.Health[tank.Index]); // 35 away: out of range 32

        // Attack: it closes to its range (measured on the ground plane) and the beam kills the tank (FAF 3810: 60 per
        // 0.1 s pulse for 8 s every 20 s; the tank has 300 hp).
        int ticks = 0;
        Run(sim, 1, new IssueOrderCommand(0, [sat], Order.AttackUnit(tank), false));
        for (; ticks < 300 && u.IsActive(tank); ticks++) Run(sim, 1);
        Assert.False(u.IsActive(tank), "the beam killed the tank");
        Assert.InRange(ticks, 10, 200);
        Assert.InRange(u.Elevation[sat.Index], Orbit - 0.1f, Orbit + 0.1f);
        Assert.Equal(Db[SatBp].MaxHealth, u.Health[sat.Index]); // the tank could not answer

        // Idle: it engages what comes into range by itself.
        var p = u.Pos[sat.Index];
        var store = Spawn(sim, Db.IndexOf("uef_t1_mass_storage"), 1, p.X + 6, p.Y);
        float hp = u.Health[store.Index];
        for (int t = 0; t < 260 && u.IsActive(store) && u.Health[store.Index] >= hp; t++) Run(sim, 1); // the 20 s beam cycle
        Assert.True(!u.IsActive(store) || u.Health[store.Index] < hp, "the idle satellite fires at an enemy in range");
    }

    [Fact]
    public void TheSatelliteHoldsPositionOverItsGoal()
    {
        var sim = World();
        var u = sim.World.Units;
        var sat = Spawn(sim, SatBp, 0, 60, 60);
        var dest = new Vector2(150, 170);
        Run(sim, 1, new IssueOrderCommand(0, [sat], Order.MoveTo(dest), false));
        int ticks = 0;
        for (; ticks < 400 && !u.Orders[sat.Index].IsEmpty; ticks++) Run(sim, 1);
        Assert.True(u.Orders[sat.Index].IsEmpty, "the Move order is done");
        Assert.InRange(ticks, 200, 330); // 141 away at 10 /s (FAF 3810: 1 /s² acceleration and braking): about 24 s

        Run(sim, 60); // it settles over the goal (1 /s²: slowly)
        var held = u.Pos[sat.Index];
        Assert.True(Vector2.Distance(held, dest) < 1f, $"satellite at {held}, wanted {dest}");
        float heading = u.Heading[sat.Index];
        for (int t = 0; t < 50; t++)
        {
            Run(sim, 1);
            Assert.True(Vector2.Distance(u.Pos[sat.Index], held) < 0.5f, $"tick {t}: satellite at {u.Pos[sat.Index]}, held {held}");
        }
        Assert.Equal(heading, u.Heading[sat.Index]); // no target: it keeps its heading
        Assert.InRange(u.Elevation[sat.Index], Orbit - 0.1f, Orbit + 0.1f);
        Assert.Equal(0, (int)(u.Flags[sat.Index] & UnitFlags.Moving));
    }

    [Fact]
    public void EnemyRadarAndVisionSeeIt()
    {
        var sim = World();
        var w = sim.World;
        CybranTestWorld.Power(sim, 1, 3);
        Spawn(sim, Role(FactionRoles.RadarT1), 1, 40, 128);
        var sat = Spawn(sim, SatBp, 0, 100, 128);
        var hidden = Spawn(sim, SatBp, 0, 220, 40);
        Run(sim, 3);
        Assert.True(w.Intel.IsBlip(1, sat.Index), "a satellite in radar range is a blip");
        Assert.False(w.Intel.IsDetected(1, hidden.Index));
        // (U4) FAF 3810 land scouts see 24, less than the orbit (38) above them: an air scout looks instead.
        Spawn(sim, Role(FactionRoles.AirScoutT1), 1, 104, 128);
        Run(sim, 3);
        Assert.True(w.Intel.IsVisible(1, sat.Index), "vision sees a satellite like an aircraft");
    }

    [Fact]
    public void ItDiesWithItsCenterAndTheCenterBuildsTheNextOne()
    {
        var sim = World();
        var w = sim.World;
        var u = w.Units;
        var (c, s) = Launch(sim, 0, 128, 128);

        // Killed (only the game can: nothing reaches it): the center starts the next one on its pad.
        w.KillUnit(s.Index, UnitHandle.None);
        Run(sim, 3);
        var s2 = NovaxCenter.SatelliteOf(w, c.Index);
        Assert.False(u.IsActive(s));
        Assert.True(u.IsActive(s2) && s2 != s);
        Assert.False(u.IsComplete(s2.Index));
        Assert.Equal(BuilderMode.Build, u.Builder[c.Index].Mode);
        Assert.Equal(1, Satellites(w));

        // The center dies: its satellite (here the unfinished one) dies with it, at once.
        w.KillUnit(c.Index, UnitHandle.None);
        Assert.False(u.IsActive(s2));
        Run(sim, 3);
        Assert.Equal(0, Satellites(w));

        // The same for a satellite in orbit.
        var (c3, s3) = Launch(sim, 0, 128, 160);
        u.Health[c3.Index] = 1;
        w.Events.Damage.Add(new DamageEvent { Target = c3, Source = UnitHandle.None, SourceArmy = 1, Amount = 100 });
        Run(sim, 2);
        Assert.False(u.IsActive(c3));
        Assert.False(u.IsActive(s3));
    }

    [Fact]
    public void ItDiesWhenTheCenterOrTheSatelliteChangesArmy()
    {
        var sim = World(1, 1, 2); // armies 0 and 1 are allies
        var w = sim.World;
        var u = w.Units;
        var (c, s) = Launch(sim, 0, 128, 128);

        // The satellite given away: it falls, the center builds its own again.
        Run(sim, 3, new GiveUnitsCommand(0, [s], 1));
        Assert.False(u.IsActive(s));
        var s2 = NovaxCenter.SatelliteOf(w, c.Index);
        Assert.True(u.IsActive(s2));
        Assert.Equal(0, u.Army[s2.Index]);
        u.BuildFraction[s2.Index] = 0.998f;
        Run(sim, 20);
        Assert.True(u.IsComplete(s2.Index));

        // The center given away: the old satellite falls, the new owner's center builds one for the new owner.
        Run(sim, 3, new GiveUnitsCommand(0, [c], 1));
        Assert.Equal(1, u.Army[c.Index]);
        Assert.False(u.IsActive(s2));
        var s3 = NovaxCenter.SatelliteOf(w, c.Index);
        Assert.True(u.IsActive(s3));
        Assert.Equal(1, u.Army[s3.Index]);
        Assert.Equal(1, Satellites(w));
    }

    [Fact]
    public void ASatelliteWithNoCenterLives()
    {
        // Decision (12b-2): a satellite spawned alone (sandbox, scenes, tests) has no link and stays.
        var sim = World();
        var w = sim.World;
        var sat = Spawn(sim, SatBp, 0, 128, 128);
        Launch(sim, 0, 60, 60);
        Run(sim, 50);
        Assert.True(w.Units.IsActive(sat));
        Assert.Equal(2, Satellites(w));
    }
}
