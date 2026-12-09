using System.Numerics;
using Rts.Sim.Combat;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Orders;
using Rts.Sim.World;

namespace Rts.Sim.Systems;

/// <summary>
/// Weapons acquire targets. PARALLEL over Units.AliveList: each unit only writes its own WeaponState.
/// Per weapon, in order:
/// 1. Attack-ground (HasGroundTarget, set by OrderSystem): no unit target.
/// 2. Forced target (front order is Attack on the unit OrderSystem put in WeaponState.Target): kept while alive
///    and detected by the army's intel, even out of range (the unit is moving to it).
/// 3. Current target kept while valid (alive enemy, targetable layer, visible, within range and outside MinRange);
///    every <see cref="EngagedScanInterval"/> ticks a re-scan switches to a strictly higher-priority target.
/// 4. Otherwise a staggered scan (every <see cref="IdleScanInterval"/>..+2 ticks, immediately after losing a target)
///    of the spatial grid picks the best target: the unit's target preset (Combat/TargetPresets, M5: its class first),
///    the weapon's TargetPriorities rank (Combat/TargetPriorities, M4), then the priority tier (see <see cref="Tier"/>),
///    then distance, then index.
/// A weapon with a turret arc (Combat/WeaponArcs, M4) acquires and keeps automatic targets only inside its arc, unless
/// it is hull-aimed (its unit turns toward the target instead, MovementSystem).
/// Non-forced targets must be hittable from where the unit stands (<see cref="LineOfFire"/>: terrain line of fire for
/// straight shots/beams, an arc solution for shells), checked on acquisition and on every engaged re-scan.
/// Fire states (<see cref="FireStates"/>): Hold fire / unprovoked Return fire skip steps 3-4; units our army (or an
/// ally) is capturing are never acquired automatically.
/// </summary>
public static class TargetingSystem
{
    public const int IdleScanInterval = 3;
    public const int EngagedScanInterval = 15;
    private const int Chunk = 128;

    public static void Run(SimWorld w)
    {
        var s = CombatState.Of(w);
        s.Prepare(w);
        var u = w.Units;
        Par.For(u.AliveCount, Chunk, w, static (w, _, start, end) =>
        {
            var s = CombatState.Of(w);
            var u = w.Units;
            var ok = OverkillState.Of(w); // (M5) read only here
            for (int k = start; k < end; k++) UpdateUnit(w, s, ok, u.AliveList[k]);
        });
    }

    private static void UpdateUnit(SimWorld w, CombatState s, OverkillState ok, int i)
    {
        var u = w.Units;
        if (!u.IsActive(i) || !u.IsComplete(i)) return;
        if ((u.Flags[i] & (UnitFlags.Carried | UnitFlags.Stunned)) != 0) return; // boarded this tick (still in the AliveList): no shooting from the hold; EMP-stunned (Combat/EmpStun)
        var info = s.Catalog.Units[u.Bp[i]];
        if (info.Weapons.Length == 0) return;
        var bp = w.Blueprints[u.Bp[i]];
        bool submerged = Naval.Submarines.WeaponsUnderwater(w, i); // dived Atlantis / seabed walker: only torpedoes + FiresSubmerged

        var forced = UnitHandle.None;
        var q = u.Orders[i];
        if (!q.IsEmpty && q.Current.Type == OrderType.Attack) forced = q.Current.Target;
        // A captor never shoots its capture target (also while walking to it, before the capture starts).
        int captureTarget = !q.IsEmpty && q.Current.Type == OrderType.Capture && u.IsActive(q.Current.Target) ? q.Current.Target.Index : -1;

        int army = u.Army[i];
        var pos = u.Pos[i];
        var myLayer = s.Layer[i];
        bool auto = FireStates.AutoTargetAllowed(w, i); // Hold fire / Return fire (Combat/FireStates)
        var preset = u.TargetPresets[i]; // (M5) Combat/TargetPresets
        for (int wi = 0; wi < info.Weapons.Length; wi++)
        {
            ref var ws = ref u.Weapons[i * UnitStore.MaxWeapons + wi];
            ref readonly var winfo = ref info.Weapons[wi];
            var wbp = bp.Weapons[wi];
            if (winfo.Kind == WeaponKind.Manual) continue; // silo / missile defense (Strategic module)
            if (ws.RetargetTimer > 0) ws.RetargetTimer--;
            if (winfo.Kind == WeaponKind.AntiTorpedo) { ws.Target = UnitHandle.None; continue; } // torpedo defense: never targets units
            if (submerged && !Naval.Submarines.FiresSubmerged(winfo.Kind, wbp)) { ws.Target = UnitHandle.None; continue; }
            if (Naval.WalkingShips.TorpedoesHeld(w, i, bp, winfo.Kind)) { ws.Target = UnitHandle.None; continue; } // torpedoes need water under the shooter

            if (ws.HasGroundTarget) { ws.Target = UnitHandle.None; continue; }
            // Forced targets are kept while alive and detected by the army (vision or radar); lost from intel -> dropped.
            if (!forced.IsNone && ws.Target == forced && u.IsActive(forced) && CombatState.CanSee(w, army, forced.Index)) continue;

            if (!auto) { ws.Target = UnitHandle.None; continue; } // fire state forbids automatic targets

            bool had = !ws.Target.IsNone;
            // Line of fire is re-checked on the engaged re-scan cadence (a target behind a cliff is dropped).
            if (had && u.IsActive(ws.Target) && ws.Target.Index != captureTarget && CanEngage(w, s, army, pos, wbp.TargetMask, winfo.AcquireRange, wbp.MinRange, ws.Target.Index)
                && (!winfo.HasArc || winfo.HullAimed || WeaponArcs.InArc(winfo, u.Heading[i], pos, u.Pos[ws.Target.Index])) // (M4) turret arc
                && !(winfo.AvoidOverkill && Overkill.Covered(ok, u, ws.Target.Index)) // (M5) already dying from shots in flight
                && (ws.RetargetTimer > 0 || LineOfFire.CanHit(w, s, i, winfo, wbp, ws.Target.Index)))
            {
                if (ws.RetargetTimer <= 0)
                {
                    ws.RetargetTimer = EngagedScanInterval + i % 5;
                    int cur = ws.Target.Index;
                    int curTier = Key(s, info, winfo, myLayer, cur, u, preset);
                    if (curTier > 0)
                    {
                        int best = Scan(w, s, ok, i, info, myLayer, winfo, wbp, captureTarget, preset, out int bestTier, out bool won, out bool presetWon);
                        if (best >= 0 && bestTier < curTier)
                        {
                            ws.Target = u.HandleOf(best);
                            if (won) Testing.SimCoverage.Hit(w, Testing.CoverageEvent.TargetPriorityChosen);
                            if (presetWon) Testing.SimCoverage.Hit(w, Testing.CoverageEvent.TargetPresetChosen);
                        }
                    }
                }
                continue;
            }

            ws.Target = UnitHandle.None;
            if (had) ws.RetargetTimer = 0; // lost the target: look for a new one right away
            if (ws.RetargetTimer > 0) continue;
            ws.RetargetTimer = IdleScanInterval + (i + wi) % 3;
            int found = Scan(w, s, ok, i, info, myLayer, winfo, wbp, captureTarget, preset, out _, out bool picked, out bool presetPicked);
            if (found >= 0)
            {
                ws.Target = u.HandleOf(found);
                if (picked) Testing.SimCoverage.Hit(w, Testing.CoverageEvent.TargetPriorityChosen); // (M4) on acquisition only
                if (presetPicked) Testing.SimCoverage.Hit(w, Testing.CoverageEvent.TargetPresetChosen); // (M5)
            }
        }
    }

    private static bool CanEngage(SimWorld w, CombatState s, int army, Vector2 pos, LayerMask mask, float range, float minRange, int j)
    {
        var u = w.Units;
        if (!s.IsEnemyArmy(army, u.Army[j])) return false;
        if ((u.Flags[j] & UnitFlags.Carried) != 0) return false; // inside a carrier: off the map
        if ((s.Layer[j] & mask) == 0) return false;
        if (s.Catalog.Units[u.Bp[j]].IsWall) return false; // walls are never automatic targets (Combat/Walls)
        if (FireStates.CapturedByFriend(w, army, j)) return false; // we are capturing it: hold fire
        float d2 = DMath.DistanceSquared(pos, u.Pos[j]);
        float r = range + s.Catalog.Units[u.Bp[j]].TargetRadius;
        if (d2 > r * r || d2 < minRange * minRange) return false;
        return CombatState.CanSee(w, army, j);
    }

    /// <summary>
    /// Target priority tier (lower = preferred), SupCom-like: units that can shoot back at the shooter's layer
    /// first (mobile before structures; artillery prefers armed structures), then other armed units, unarmed
    /// mobile units (engineers, scouts), armed structures that can't hurt us, and finally other structures.
    /// Units under construction count as unarmed.
    /// </summary>
    private static int Tier(CombatState s, UnitCombatInfo shooter, LayerMask shooterLayer, int j, UnitStore u)
    {
        var t = s.Catalog.Units[u.Bp[j]];
        bool complete = u.IsComplete(j);
        bool threat = complete && (t.ThreatMask & shooterLayer) != 0;
        if (threat)
        {
            if (shooter.PrefersStructures) return t.IsStructure ? 0 : 1;
            return t.IsStructure ? 1 : 0;
        }
        bool armed = complete && t.Armed;
        if (t.IsStructure) return armed ? 4 : 5;
        return armed ? 2 : 3;
    }

    /// <summary>Candidate order key: (M5) preset term (<see cref="TargetPresets.Term"/>) + (M4) TargetPriorities rank ×
    /// TierSpan + <see cref="Tier"/> (= the tier without a preset and a list).</summary>
    private static int Key(CombatState s, UnitCombatInfo shooter, in WeaponInfo winfo, LayerMask shooterLayer, int j, UnitStore u, TargetPreset preset)
    {
        int tier = Tier(s, shooter, shooterLayer, j, u);
        ulong cats = s.Catalog.Units[u.Bp[j]].Categories;
        if (preset != TargetPreset.Default) tier += TargetPresets.Term(preset, cats);
        if (winfo.PrioRequire == null) return tier;
        return TargetPriorities.Rank(winfo.PrioRequire, winfo.PrioExclude!, cats) * TargetPriorities.TierSpan + tier;
    }

    /// <summary>Best target of one weapon; <paramref name="priorityWon"/> = its TargetPriorities passed over the nearest
    /// candidate (a lower rank) for it, <paramref name="presetWon"/> = the preset did (coverage only).</summary>
    private static int Scan(SimWorld w, CombatState s, OverkillState ok, int i, UnitCombatInfo info, LayerMask myLayer, in WeaponInfo winfo, WeaponBlueprint wbp, int skip,
        TargetPreset preset, out int tier, out bool priorityWon, out bool presetWon)
    {
        var u = w.Units;
        int army = u.Army[i];
        var v = new ScanVisitor
        {
            W = w,
            S = s,
            Shooter = info,
            ShooterIndex = i,
            WInfo = winfo,
            WBp = wbp,
            ShooterLayer = myLayer,
            Army = army,
            Pos = u.Pos[i],
            Mask = wbp.TargetMask,
            Range = winfo.AcquireRange,
            MinRange2 = wbp.MinRange * wbp.MinRange,
            Skip = skip,
            Preset = preset,
            Incoming = winfo.AvoidOverkill && ok.Live ? ok.Incoming : null, // (M5)
            Hull = u.Heading[i],
            Best = -1,
            BestTier = int.MaxValue,
            BestD2 = float.MaxValue,
            NearestD2 = float.MaxValue,
            NearestPresetD2 = float.MaxValue,
        };
        s.ForEachInRadius(w, v.Pos, winfo.AcquireRange + s.Catalog.MaxRadius + CombatState.GridSlack, s.EnemyArmies[army], ref v);
        tier = v.BestTier;
        priorityWon = v.Best >= 0 && winfo.PrioRequire != null && v.NearestD2 < v.BestD2 && v.NearestRank > (v.BestTier % TargetPresets.PresetSpan) / TargetPriorities.TierSpan;
        presetWon = v.Best >= 0 && preset != TargetPreset.Default && v.BestTier < TargetPresets.PresetSpan && v.NearestPresetD2 < v.BestD2 && v.NearestMiss;
        return v.Best;
    }

    private struct ScanVisitor : IUnitVisitor
    {
        public SimWorld W;
        public CombatState S;
        public UnitCombatInfo Shooter;
        public int ShooterIndex;
        public WeaponInfo WInfo;
        public WeaponBlueprint WBp;
        public LayerMask ShooterLayer;
        public int Army;
        public Vector2 Pos;
        public LayerMask Mask;
        public float Range;
        public float MinRange2;
        public int Skip;
        public TargetPreset Preset;
        public float[]? Incoming;
        public float Hull;
        public int Best;
        public int BestTier;
        public float BestD2;
        public float NearestD2;
        public int NearestRank;
        public float NearestPresetD2;
        public bool NearestMiss;

        public bool Visit(int j)
        {
            var u = W.Units;
            if (!S.IsEnemyArmy(Army, u.Army[j]) || j == Skip) return true;
            if ((S.Layer[j] & Mask) == 0) return true;
            if (!u.IsActive(j) || (u.Flags[j] & UnitFlags.Carried) != 0) return true; // boarded this tick: off the map
            if (S.Catalog.Units[u.Bp[j]].IsWall) return true; // never auto-acquired (Combat/Walls); an Attack order still works
            float d2 = DMath.DistanceSquared(u.Pos[j], Pos);
            float r = Range + S.Catalog.Units[u.Bp[j]].TargetRadius;
            if (d2 > r * r || d2 < MinRange2) return true;
            if (Incoming != null && Incoming[j] >= u.Health[j]) return true; // (M5) overkill: shots in flight kill it
            int tier = Tier(S, Shooter, ShooterLayer, j, u);
            if (WInfo.PrioRequire != null) // (M4) TargetPriorities rank before the tier rule
            {
                int rank = TargetPriorities.Rank(WInfo.PrioRequire, WInfo.PrioExclude!, S.Catalog.Units[u.Bp[j]].Categories);
                tier += rank * TargetPriorities.TierSpan;
                if (d2 < NearestD2) { NearestD2 = d2; NearestRank = rank; }
            }
            if (Preset != TargetPreset.Default) // (M5) the preset's class before everything else
            {
                int term = TargetPresets.Term(Preset, S.Catalog.Units[u.Bp[j]].Categories);
                tier += term;
                if (d2 < NearestPresetD2) { NearestPresetD2 = d2; NearestMiss = term != 0; }
            }
            if (tier > BestTier) return true;
            if (tier == BestTier && (d2 > BestD2 || (d2 == BestD2 && j > Best))) return true;
            if (WInfo.HasArc && !WInfo.HullAimed && !WeaponArcs.InArc(WInfo, Hull, Pos, u.Pos[j])) return true; // (M4) turret arc
            if (!CombatState.CanSee(W, Army, j)) return true;
            if (FireStates.CapturedByFriend(W, Army, j)) return true; // being captured by us / an ally
            if (!LineOfFire.CanHit(W, S, ShooterIndex, WInfo, WBp, j)) return true;
            Best = j;
            BestTier = tier;
            BestD2 = d2;
            return true;
        }
    }
}
