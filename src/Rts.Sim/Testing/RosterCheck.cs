using System.Numerics;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Map;
using Rts.Sim.Orders;
using Rts.Sim.Strategic;
using Rts.Sim.Systems;
using Rts.Sim.World;

namespace Rts.Sim.Testing;

/// <summary>One drill: <paramref name="Step"/> is null when the unit passed, else the step that failed.</summary>
public sealed record RosterResult(string Id, string? Step, string Detail);

/// <summary>
/// (A14) The roster check (docs/architecture/testing.md "Roster check"): every unit something can build is built by
/// its own builder, moves, shoots and dies, each in a small world of its own (left half land, right half water). Which
/// builder, world and target come from the blueprint data, never from a unit id. Nothing in the sim calls it.
/// </summary>
public static partial class RosterCheck
{
    public const string Built = "built", Moves = "moves", Shoots = "shoots", Dies = "dies", Invariants = "invariants";

    /// <summary>Copies of a mobile builder that work on the same site.</summary>
    private const int BuilderCount = 6;
    private const float LandHeight = 10f, WaterLevel = 2f, Seabed = -4f;

    /// <summary>The blueprint indices some other blueprint can build (the list of <see cref="CoverageTotals"/>).</summary>
    public static List<int> List(BlueprintDb db)
    {
        var buildable = new bool[db.Count];
        for (int b = 0; b < db.Count; b++)
            foreach (int x in db[b].BuildIndices) if ((uint)x < (uint)db.Count && x != b) buildable[x] = true;
        var list = new List<int>();
        for (int b = 0; b < db.Count; b++) if (buildable[b] && db[b].Faction.Length > 0) list.Add(b);
        return list;
    }

    /// <summary>Drills the given blueprints side by side; the results are in the order of the list.</summary>
    public static RosterResult[] RunAll(BlueprintDb db, IReadOnlyList<int> list)
    {
        var results = new RosterResult[list.Count];
        int threads = Par.MaxThreads;
        Par.MaxThreads = 1;
        try
        {
            // longest first (experimentals), so the last worker does not start one alone
            var order = Enumerable.Range(0, list.Count).OrderByDescending(k => db[list[k]].Economy.BuildTime).ThenBy(k => k).ToArray();
            System.Threading.Tasks.Parallel.ForEach(System.Collections.Concurrent.Partitioner.Create(order, loadBalance: true),
                k => results[k] = Drill(db, list[k]));
        }
        finally { Par.MaxThreads = threads; }
        return results;
    }

    /// <summary>The drill of one blueprint. Pure: the same data give the same result.</summary>
    public static RosterResult Drill(BlueprintDb db, int bp)
    {
        var d = new Run(db, bp);
        string step = Built;
        try
        {
            string? fail = d.Build();
            if (fail == null) { step = Moves; fail = d.Move(); }
            if (fail == null) { step = Shoots; fail = d.Shoot(); }
            if (fail == null) { step = Dies; fail = d.Die(); }
            if (fail == null) { step = Invariants; fail = d.Check(); }
            return new RosterResult(db[bp].Id, fail == null ? null : step, fail ?? "");
        }
        catch (Exception e)
        {
            return new RosterResult(db[bp].Id, step, $"crash {e.GetType().Name}: {e.Message}");
        }
    }

    private static bool Sails(UnitBlueprint b) =>
        b.IsStructure ? b.MinWaterDepth > 0 || b.Has(UnitCategory.Naval) : b.Movement.Layer is MotionLayer.Water or MotionLayer.Sub;

    /// <summary>The first weapon that fires at units by itself or on an order: one that does damage, if any.</summary>
    private static WeaponBlueprint? Gun(UnitBlueprint b)
    {
        WeaponBlueprint? any = null;
        for (int i = 0; i < b.Weapons.Length; i++)
        {
            var w = b.Weapons[i];
            if (StrategicSystem.IsManualWeapon(b, i) || w.Overcharge != null) continue;
            if (w.Damage > 0) return w;
            any ??= w;
        }
        return any;
    }

    /// <summary>The builder of the data: a structure before a mobile unit, then the most build power.</summary>
    private static int BuilderOf(BlueprintDb db, int target)
    {
        int best = -1;
        (int, int, float) bestKey = default;
        for (int b = 0; b < db.Count; b++)
        {
            var x = db[b];
            if (b == target || x.Economy.BuildRate <= 0 || Array.IndexOf(x.BuildIndices, target) < 0) continue;
            var key = (x.IsVariant ? 0 : 1, x.IsStructure ? 1 : 0, x.Economy.BuildRate);
            if (best < 0 || key.CompareTo(bestKey) > 0) { best = b; bestKey = key; }
        }
        return best;
    }

    private sealed class Run
    {
        private readonly BlueprintDb _db;
        private readonly UnitBlueprint _bp;
        private readonly int _builder;
        private readonly bool _sails;
        private readonly Simulation _sim;
        private readonly SimWorld _w;
        private readonly int _n;
        private readonly Vector2 _site;
        private readonly float _shootDist, _moveDist;
        private readonly List<Command> _cmds = [];
        private UnitHandle _unit;

        public Run(BlueprintDb db, int bp)
        {
            _db = db;
            _bp = db[bp];
            _builder = BuilderOf(db, bp);
            var builder = _builder >= 0 ? db[_builder] : _bp;
            _sails = Sails(_bp) || Sails(builder);
            _shootDist = ShootDistance();
            var mb = _bp.Movement;
            // a plane cannot turn onto a point inside its turning circle, so its trip is longer than that
            _moveDist = _bp.IsMobile && mb.Layer == MotionLayer.Air ? MathF.Max(30, 3 * mb.MaxSpeed / (MathF.Max(1, mb.TurnRate) * MathF.PI / 180)) : 30;
            _n = (int)Math.Max(128, Math.Ceiling((MathF.Max(_shootDist, _moveDist) + 48) / 8) * 16);
            float sx = _n / 2 + (_sails ? 28 : -28);
            _site = new Vector2(sx, _n / 2);
            if (_bp.IsStructure) _site = OccupancyGrid.SnapStructure(_bp, _site);

            var heights = new float[(_n + 1) * (_n + 1)];
            for (int z = 0; z <= _n; z++)
            for (int x = 0; x <= _n; x++)
                heights[z * (_n + 1) + x] = x > _n / 2 ? Seabed : LandHeight;
            var deposits = _bp.Economy.RequiresMassDeposit ? new[] { new Deposit(_site, DepositType.Mass) }
                : _bp.Economy.RequiresHydroDeposit ? [new Deposit(_site, DepositType.Hydrocarbon)] : [];
            var armies = new[]
            {
                new Army { Name = "A", Team = 0, Faction = _bp.Faction },
                new Army { Name = "B", Team = 1, Faction = _bp.Faction },
            };
            var terrain = new Terrain(_n, _n, heights, WaterLevel, deposits, [new Vector2(8, 8), new Vector2(8, _n - 8)], 1);
            _sim = new Simulation(new SimWorld(db, terrain, armies, 1, unitCapacity: 256, projectileCapacity: 512));
            _w = _sim.World;
        }

        private float ShootDistance()
        {
            WeaponBlueprint? gun = _bp.Silo is { } s && SiloSystem.IsLauncher(_bp) ? _bp.Weapons[s.WeaponIndex] : Gun(_bp);
            if (gun == null) return 40;
            float d = MathF.Min(MathF.Max(gun.Range * 0.6f, gun.MinRange * 1.3f + 6), 150);
            d = MathF.Min(MathF.Max(d, gun.MinRange * 1.1f), gun.Range * 0.9f);
            // a plane needs a run-up, whatever the range of its bombs
            return _bp.IsMobile && _bp.Movement.Layer == MotionLayer.Air ? MathF.Max(d, 40) : d;
        }

        // ---- the steps

        public string? Build()
        {
            if (_builder < 0) return "no builder";
            var builder = _db[_builder];
            bool factory = builder.Has(UnitCategory.Factory);
            float side = _sails ? 1 : -1;
            var builders = new List<UnitHandle>();
            if (factory)
            {
                var at = _bp.IsStructure ? _site + new Vector2(side * 16, 0) : _site;
                if (builder.IsStructure) at = OccupancyGrid.SnapStructure(builder, at);
                builders.Add(_w.SpawnUnit(_builder, 0, at, 0, complete: true));
                Send(new FactoryEnqueueCommand(0, [.. builders], _bp.Index, 1));
            }
            else
            {
                float off = MathF.Max(_bp.FootprintX, _bp.FootprintZ) * 0.5f + builder.Radius + 3;
                for (int k = 0; k < BuilderCount; k++)
                    builders.Add(_w.SpawnUnit(_builder, 0, _site + new Vector2(side * off, (k - BuilderCount / 2) * (builder.Radius * 2 + 0.5f)), 0, complete: true));
                Send(new IssueOrderCommand(0, [.. builders], Order.BuildAt(_bp.Index, _site), false));
            }
            float seconds = _bp.Economy.BuildTime / builder.Economy.BuildRate; // as if only one of them worked
            int limit = (int)(seconds * 15) + 900;
            var coverage = SimCoverage.Of(_w);
            if (!Until(limit, () => coverage.Built[_bp.Index] > 0))
                return $"not built by {builder.Id} in {limit} ticks";
            foreach (var h in builders)
                if (_w.Units.IsActive(h)) ConstructionSystem.RemoveUnitSilently(_w, h.Index);
            _unit = Find(_bp.Index);
            return _unit == UnitHandle.None ? "counted as built but not on the map" : null;
        }

        public string? Move()
        {
            float speed = _bp.Movement.MaxSpeed;
            if (_bp.IsStructure || speed <= 0)
                return _bp.IsMobile && !_bp.Has(UnitCategory.Structure) && _bp.Movement.Layer != MotionLayer.Orbital ? "mobile unit with no speed" : null;
            Run1(5); // a factory's product first leaves it
            var from = _w.Units.Pos[_unit.Index];
            var to = new Vector2(_n / 2 + (_sails ? 28 : -28), _n / 2 + (from.Y > _n / 2 ? -_moveDist : _moveDist));
            float near = MathF.Max(4, _bp.Radius * 2);
            int limit = (int)(DMath.Distance(from, to) / speed * 30) + 200;
            Send(new IssueOrderCommand(0, [_unit], Order.MoveTo(to), false));
            float best = float.MaxValue;
            bool there = Until(limit, () =>
            {
                if (!_w.Units.IsActive(_unit)) return true;
                best = MathF.Min(best, DMath.Distance(_w.Units.Pos[_unit.Index], to));
                // a plane cannot stop on a point: it has arrived when the sim says its order is done
                return best <= near || (_bp.Movement.Layer == MotionLayer.Air && _w.Units.Orders[_unit.Index].IsEmpty);
            });
            if (!_w.Units.IsActive(_unit)) return "lost while moving";
            return there ? null : $"got within {best:0.0} of the point in {limit} ticks";
        }

        public string? Shoot()
        {
            // missile defence is not the unit's only weapon: a ship or a bot with it has its guns drilled after it
            if (_bp.MissileDefense != null && Intercept() is { } missed) return missed;
            bool launcher = SiloSystem.IsLauncher(_bp);
            var gun = launcher ? _bp.Weapons[_bp.Silo!.WeaponIndex] : Gun(_bp);
            if (gun == null) return null; // unarmed by its data
            var from = _w.Units.Pos[_unit.Index];
            var mask = launcher ? LayerMask.Land | LayerMask.Water : gun.TargetMask;
            LayerMask layer = First(mask, _sails ? [LayerMask.Water, LayerMask.Sub, LayerMask.Air, LayerMask.Land]
                                                 : [LayerMask.Land, LayerMask.Air, LayerMask.Water, LayerMask.Sub]);
            int target = WeakTarget(layer);
            if (target < 0) return $"no target blueprint for {gun.Name} ({gun.TargetMask})";
            float dist = _shootDist + (launcher ? 0 : _db[target].Radius);
            bool water = layer is LayerMask.Water or LayerMask.Sub;
            float x = water ? MathF.Max(from.X + dist, _n / 2 + 12) : layer == LayerMask.Land ? MathF.Min(from.X - (_sails ? 0 : dist), _n / 2 - 12)
                : from.X + (_sails ? dist : -dist);
            float dz = MathF.Sqrt(MathF.Max(0, dist * dist - (x - from.X) * (x - from.X)));
            var at = _w.Terrain.Clamp(new Vector2(x, from.Y + (from.Y > _n / 2 ? -dz : dz)));
            // broadside on: a ship hit on the bow is farther from its centre than a small splash reaches
            var aim = at - from;
            var enemy = _w.SpawnUnit(target, 1, at, DMath.Atan2(aim.Y, aim.X) + MathF.PI / 2, complete: true);
            Spot(at, layer);
            Send(new SetFireStateCommand(1, [enemy], FireState.HoldFire));
            float full = _w.Units.Health[enemy.Index];
            if (launcher)
                Send(new IssueOrderCommand(0, [_unit], Order.LaunchAt(at), false));
            else if (_bp.IsMobile)
                Send(new IssueOrderCommand(0, [_unit], Order.AttackUnit(enemy), false));
            int limit = launcher ? (int)(_bp.Silo!.MissileBuildTime * 15) + 1200 : (int)(30 / MathF.Max(0.02f, gun.RateOfFire)) + 900;
            var coverage = SimCoverage.Of(_w);
            int kills = coverage.Kills[_bp.Index]; // a deflected missile that killed its launcher is not a shot
            bool hit = Until(limit, () => coverage.Kills[_bp.Index] > kills || !_w.Units.IsActive(enemy) || _w.Units.Health[enemy.Index] < full);
            if (hit && _w.Units.IsActive(_unit)) return null;
            return hit ? "lost while shooting" : $"{gun.Name} did no damage to {_db[target].Id} at {DMath.Distance(from, at):0} in {limit} ticks";
        }

        /// <summary>Missile defence fires at missiles only: an enemy silo of the kind it stops launches at it.</summary>
        private string? Intercept()
        {
            var kind = _bp.MissileDefense!.Intercepts == InterceptKind.Tactical ? SiloKind.Tactical : SiloKind.Strategic;
            int silo = Pick(x => x.IsStructure && x.Silo?.Kind == kind, x => x.MaxHealth);
            if (silo < 0) return $"no enemy {kind} launcher in the data";
            var coverage = SimCoverage.Of(_w);
            if (_bp.MissileDefense.UsesStockpile && !Until((int)(_bp.Silo!.MissileBuildTime * 15) + 600,
                    () => coverage.Events[(int)CoverageEvent.SiloMissileBuilt] > 0))
                return "no interceptor stockpiled";
            var gun = _db[silo].Weapons[_db[silo].Silo!.WeaponIndex];
            float dist = MathF.Min(MathF.Max(gun.MinRange * 1.3f + 6, 60), gun.Range * 0.9f);
            var target = _w.Units.Pos[_unit.Index];
            var at = OccupancyGrid.SnapStructure(_db[silo], _w.Terrain.Clamp(new Vector2(MathF.Max(8, target.X - dist), target.Y)));
            var enemy = _w.SpawnUnit(silo, 1, at, 0, complete: true);
            // the guns wait, so no shell and no kill of this step counts in the shot drill after it
            var fire = _w.Units.FireStates[_unit.Index];
            Send(new SetFireStateCommand(0, [_unit], FireState.HoldFire));
            SiloSystem.SetStock(_w, enemy.Index, 1);
            Send(new IssueOrderCommand(1, [enemy], Order.LaunchAt(target), false));
            if (!Until(900, () => coverage.Events[(int)CoverageEvent.MissileIntercepted] + coverage.Events[(int)CoverageEvent.MissileDeflected] > 0))
                return $"the missile of {_db[silo].Id} was not stopped";
            // a deflected missile still flies home: it must land before the next target is put down
            var strategic = StrategicState.Of(_w);
            if (!Until(900, () => strategic.Missiles.Count == 0)) return "a missile stayed in the air";
            if (_w.Units.IsActive(enemy)) ConstructionSystem.RemoveUnitSilently(_w, enemy.Index);
            Send(new SetFireStateCommand(0, [_unit], fire));
            return null;
        }

        public string? Die()
        {
            var coverage = SimCoverage.Of(_w);
            if (!_w.Units.IsActive(_unit)) return "lost before the damage";
            int before = coverage.Died[_bp.Index];
            DamageSystem.Apply(_w, _unit.Index, _bp.MaxHealth * 100, UnitHandle.None);
            return Until(600, () => !_w.Units.IsActive(_unit) && coverage.Died[_bp.Index] > before) ? null : "still there after the damage";
        }

        public string? Check()
        {
            var rep = new SimInvariants(0).Check(_w);
            return rep.Ok ? null : string.Join("; ", rep.Failures.Select(x => $"{x.Name} x{x.Count}: {x.Detail}"));
        }

        // ---- helpers

        private static LayerMask First(LayerMask mask, ReadOnlySpan<LayerMask> order)
        {
            foreach (var l in order) if ((mask & l) != 0) return l;
            return LayerMask.None;
        }

        /// <summary>The blueprint with the smallest <paramref name="key"/> that matches (lowest index on a tie).</summary>
        private int Pick(Func<UnitBlueprint, bool> match, Func<UnitBlueprint, float> key)
        {
            int best = -1;
            for (int i = 0; i < _db.Count; i++)
                if (!_db[i].IsVariant && match(_db[i]) && (best < 0 || key(_db[i]) < key(_db[best]))) best = i;
            return best;
        }

        private int WeakTarget(LayerMask layer) => Pick(x => !x.Intel.Cloak && !x.Intel.RadarStealth && !x.Intel.SonarStealth && layer switch
        {
            LayerMask.Air => x.IsMobile && x.Movement.Layer == MotionLayer.Air,
            LayerMask.Water => x.IsMobile && x.Movement.Layer == MotionLayer.Water,
            LayerMask.Sub => x.IsMobile && x.Movement.Layer == MotionLayer.Sub,
            LayerMask.Land => x.IsMobile && x.Movement.Layer is MotionLayer.Land or MotionLayer.Amphibious,
            _ => false,
        }, x => x.MaxHealth);

        /// <summary>Unarmed eyes over the target: long guns outrange their own sight, and a submarine needs sonar.</summary>
        private void Spot(Vector2 at, LayerMask layer)
        {
            int eye = Pick(x => x.IsMobile && x.Movement.Layer == MotionLayer.Air && x.Weapons.Length == 0, x => -x.Intel.VisionRadius);
            if (eye >= 0) _w.SpawnUnit(eye, 0, at + new Vector2(0, 6), 0, complete: true);
            if (layer != LayerMask.Sub) return;
            int sonar = Pick(x => x.IsStructure && x.Weapons.Length == 0 && x.Intel.SonarRadius > 0, x => -x.Intel.SonarRadius);
            if (sonar >= 0) _w.SpawnUnit(sonar, 0, OccupancyGrid.SnapStructure(_db[sonar], at + new Vector2(0, 10)), 0, complete: true);
        }

        private UnitHandle Find(int bp)
        {
            for (int i = 0; i < _w.Units.Capacity; i++)
                if (_w.Units.IsActive(i) && _w.Units.Bp[i] == bp && _w.Units.Army[i] == 0 && _w.Units.IsComplete(i)) return _w.Units.HandleOf(i);
            return UnitHandle.None;
        }

        private void Send(Command c) => _cmds.Add(c);

        /// <summary>One tick with the pending commands; resources never run out (construction and silos still pay).</summary>
        private void Step()
        {
            foreach (var a in _w.Armies) a.Eco.Mass = a.Eco.Energy = 1e9f;
            _sim.Step(_cmds);
            _cmds.Clear();
            _w.Events.Effects.Clear();
        }

        private void Run1(int ticks)
        {
            for (int t = 0; t < ticks; t++) Step();
        }

        private bool Until(int ticks, Func<bool> done)
        {
            for (int t = 0; t < ticks; t++)
            {
                Step();
                if (done()) return true;
            }
            return false;
        }
    }
}
