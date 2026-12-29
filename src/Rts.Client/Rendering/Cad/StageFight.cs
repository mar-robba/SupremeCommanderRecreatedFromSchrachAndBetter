using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using Rts.Sim;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Map;
using Rts.Sim.Orders;
using Rts.Sim.Snapshot;
using Rts.Sim.World;

namespace Rts.Client.Rendering.Cad;

/// <summary>
/// (Track C, G1b) The stage's last step: a real, tiny <see cref="SimWorld"/> on flat ground in which the model's own test unit
/// (<see cref="CadTestUnits"/>) drives a short way, shoots at a plain target, then is shot at by it. The world is run once, when the
/// program is made, and dropped; what stays is one snapshot per tick. A picture reads the two snapshots about its time through
/// <see cref="GameSignals"/>, as the game does, so any time gives the same picture, whatever was shown before.
/// <para>The database holds the two units alone: no file of <c>data/blueprints</c> is read.</para>
/// <para>The way, about <see cref="DriveSeconds"/> at top speed, is 0.5 to 1 of the model's longest side L. The distance between the
/// centres is <see cref="Lengths"/> · L, but at most 0.8 of the shorter of the two ranges, and never so near that the two touch (the way is
/// shortened so the model does not drive over the target). The
/// target stands behind the model (G6: the fight shows the joints, then the hull, coming round before the first shot); a model
/// whose hull would need more than <see cref="ComeSeconds"/> for that has it less far round (<see cref="Bearing"/>). It has no
/// order, so it never walks: it shoots what is in its range.</para>
/// </summary>
public sealed class StageFight
{
    public const float Lengths = 2.25f, DriveSeconds = 2.5f;
    /// <summary>A phase of fire ends when the one shot at has lost this share of its health, or after <see cref="MostSeconds"/>.</summary>
    public const float Loss = 1 / 3f;
    public const int MostSeconds = 15;
    /// <summary>The most of a phase of fire the hull is given to come round to the target.</summary>
    public const float ComeSeconds = 8;
    private const float Ground = 10; // the map's height: above the water
    private const int Seed = 7, HitTicks = 3, MostGround = 1024; // world units: a model of about 400 m

    /// <summary>One of the two: where it stands (metres, on the stage's ground), its health, the health it took from the other.</summary>
    public readonly record struct Fighter(Vector3 Pos, float Heading, float Health, float MaxHealth, float Dealt, bool Struck);
    /// <summary>A shot under way on the sim's path (metres): it left <paramref name="Start"/>, the sim's muzzle, and is at
    /// <paramref name="Head"/>; its streak is at most <paramref name="Streak"/> long. <paramref name="Weapon"/> and <paramref name="Barrel"/> =
    /// the model's (-1 = the target's shot); <paramref name="Held"/> = still in the tick it was fired in. <see cref="StagePlayer"/> brings it to the drawn barrel.</summary>
    public readonly record struct Shot(int Id, int Weapon, int Barrel, Vector3 Start, Vector3 Head, float Streak, bool Held);
    /// <summary>A shot that struck, <paramref name="Age"/> = 0..1 of the time it is shown.</summary>
    public readonly record struct Hit(Vector3 At, float Age);

    /// <summary>What a picture shows; <paramref name="Distance"/> between the centres, metres.</summary>
    public sealed record Moment(MotionSignals Signals, Fighter Model, Fighter Target, float Distance, List<Shot> Shots, List<Hit> Hits);

    public readonly UnitBlueprint Unit, Target;
    public readonly BlueprintDb Db;
    /// <summary>World units per metre: the scale the model is drawn at in the game.</summary>
    public readonly float Scale;
    /// <summary>The game's lift of the model, metres.</summary>
    public readonly float Lift;
    /// <summary>Where the model stands when it begins (metres), and the direction it faces.</summary>
    public readonly Vector3 Home;
    public readonly float Heading;
    /// <summary>The distance asked for when the shooting begins, world units; the real one is a little more: a unit halts a little before the place it is sent to.</summary>
    public readonly float Distance;
    public readonly double Seconds, Show;

    private sealed record Tick(SimSnapshot Snap, int Me, int Foe, float Dealt, float Taken, MuzzleMath.BarrelTurn[] Turns);
    private readonly List<Tick> _ticks = [];
    /// <summary>Every shot by its id: the place it was first seen at (the sim's) and the barrel it took, by the game's rule.</summary>
    private readonly Dictionary<int, (Vector3 Start, int Barrel)> _fired = [];
    private readonly Vector2 _middle;

    /// <summary>What <see cref="StageProgram"/> is given to make the simulation with: null, so no world and no database, for a model that is not
    /// <paramref name="alone"/> on the stage (<c>--stage all</c>, <c>A,B</c>).</summary>
    public static Func<Matrix4x4, StageFight?>? For(CadAsset a, string dir, bool alone) => alone ? home => Of(a, dir, home) : null;

    /// <summary>The simulation of a loaded model that stands as <paramref name="home"/> says. A wrong <c>test.json</c> is a
    /// <see cref="StageError"/>; null = no test unit can be made of the model, said in one line.</summary>
    public static StageFight? Of(CadAsset a, string dir, Matrix4x4 home)
    {
        try
        {
            var sw = Stopwatch.StartNew();
            var unit = CadTestUnits.Make(a, dir);
            var f = new StageFight(unit, a.FitScale(unit.Visual.Size), CadAsset.LiftM(a.Glb.BoundsCad().Min.Z), home);
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"stage: {a.Name}: simulation of {f._ticks.Count} ticks in {sw.Elapsed.TotalMilliseconds:F0} ms, {f.At(f.Seconds, 0).Distance:F1} m apart{f.Missed()}; {CadTestUnits.Line(unit)}"));
            return f;
        }
        catch (CadFormatException e) when (Path.GetFileName(e.FileName) == CadTestValues.FileName) { throw new StageError($"stage: {e.Message}"); }
        catch (Exception e) when (CadStage.IsFileError(e) || e is InvalidDataException)
        {
            Console.WriteLine($"stage: {a.Name}: no simulation: {e.Message.ReplaceLineEndings(" ")}");
            return null;
        }
    }

    /// <summary>Said when nobody's shots struck: the sim aims at a unit's origin, which a drawing may have far from its middle.</summary>
    private string Missed() => (_ticks[^1].Dealt > 0 || Unit.Weapons.Length == 0, _ticks[^1].Taken > 0) switch
    {
        (true, true) => "", (false, true) => ", no shot of the model struck", (true, false) => ", no shot of the target struck", _ => ", no shot struck",
    };

    /// <param name="db">Another database that holds both units; null = one of these two alone.</param>
    /// <param name="bearing">Where the target stands, from the direction the model faces (radians); default <see cref="Bearing"/>.</param>
    public StageFight(UnitBlueprint unit, float scale, float lift, Matrix4x4 home, UnitBlueprint? target = null, BlueprintDb? db = null, float? bearing = null)
    {
        (Unit, Target, Scale, Lift) = (unit, target ?? CadTestUnits.TargetOf(unit), scale, lift);
        Home = new Vector3(home.M41, 0, home.M43);
        Heading = MathF.Atan2(home.M33, home.M31);
        if (db == null)
        {
            db = new BlueprintDb { Armor = ArmorTable.LoadFor(DataPaths.UnitBlueprintDir) };
            db.Add(Unit);
            db.Add(Target);
            db.FinalizeDb();
        }
        Db = db;

        var box = Unit.Hitboxes[0].Size;
        float length = MathF.Max(box.X, MathF.Max(box.Y, box.Z)), side = Target.Hitboxes[0].Size.X, speed = Unit.Movement.MaxSpeed;
        float range = Unit.Weapons.Append(Target.Weapons[0]).Min(w => w.Range);
        float clear = 0.6f * new Vector2(box.X, box.Z).Length() + 0.75f * side; // nearer, the two touch
        Distance = MathF.Max(MathF.Min(Lengths * length, 0.8f * range), clear);
        // the way ends short of the target, which stands on it when it is behind
        float way = speed > 0 ? Math.Min(Math.Clamp(DriveSeconds * speed, 0.5f * length, length), Distance - clear) : 0;

        var fwd = new Vector2(MathF.Cos(Heading), MathF.Sin(Heading));
        float round = bearing ?? Bearing(unit);
        var toFoe = new Vector2(MathF.Cos(Heading + round), MathF.Sin(Heading + round));
        float room = 2 * (way + Distance) + 4 * length + 8;
        if (!(room <= MostGround)) throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture, $"the model is {length / scale:0} m long, too large for the simulation's ground (is it in metres?)"));
        int size = 64 * (int)MathF.Ceiling(room / 64);
        _middle = new Vector2(size / 2f);
        Vector2 stop = _middle + fwd * way, place = stop + toFoe * Distance;

        var heights = new float[(size + 1) * (size + 1)];
        Array.Fill(heights, Ground);
        var terrain = new Terrain(size, size, heights, 0f, [], [_middle, place], 1);
        var world = new SimWorld(db, terrain, [new Army { Index = 0, Team = 0 }, new Army { Index = 1, Team = 1 }], Seed, unitCapacity: 16, projectileCapacity: 1024);
        var sim = new Simulation(world);
        UnitHandle me = world.SpawnUnit(db.IndexOf(Unit.Id), 0, _middle, Heading), foe = Spawn();
        UnitHandle Spawn() => world.SpawnUnit(db.IndexOf(Target.Id), 1, place, MathF.Atan2(-toFoe.Y, -toFoe.X));

        var orders = new List<Command> { new SetFireStateCommand(0, [me], FireState.HoldFire), new SetFireStateCommand(1, [foe], FireState.HoldFire) };
        void Run(int least, int most, Func<bool> done)
        {
            for (int n = 0; n < most && (n < least || !done()); n++)
            {
                sim.Step(orders.ToArray());
                orders.Clear();
                Record(world, me, foe);
            }
        }
        UnitView Now(bool mine, int back = 1) => Of(_ticks.Count - back, mine, out _);
        bool Lost(bool mine) => Now(mine).HealthFrac <= 1 - Loss; // 0 when it is gone
        bool Gone(bool mine) => _ticks[^1] is var t && !t.Snap.TryGetUnit(mine ? t.Me : t.Foe, (mine ? me : foe).Generation, out _);

        if (way > 0) orders.Add(new IssueOrderCommand(0, [me], Order.MoveTo(stop), false));
        Run(5, way > 0 ? MostSeconds * 10 : 5, () => Now(true).Pos == Now(true, 2).Pos);

        orders.Add(new SetFireStateCommand(0, [me], FireState.FireAtWill));
        if (Unit.Weapons.Length > 0) orders.Add(new IssueOrderCommand(0, [me], Order.AttackUnit(foe), false));
        Run(10, Unit.Weapons.Length > 0 ? MostSeconds * 10 : 10, () => Lost(mine: false));

        if (Gone(mine: false))
        {
            Run(10, 10, () => false);
            foe = Spawn();
        }
        orders.Add(new SetFireStateCommand(1, [foe], FireState.FireAtWill)); // no order to attack: with one it would walk when out of range
        Run(10, MostSeconds * 10, () => Lost(mine: true));
        Run(10, 10, () => false);

        Seconds = (_ticks.Count - 1) / 10.0;
        // its tile: the last shot of the model under way after both were hit, else the last shot of anyone, else the end
        double show = -1, any = Seconds;
        for (int i = 1; i < _ticks.Count; i++)
            for (int p = 0; p < _ticks[i - 1].Snap.ProjectileCount; p++)
            {
                any = (i - 0.5) / 10;
                if (_ticks[i].Taken > 0 && _ticks[i].Dealt > 0 && _ticks[i - 1].Snap.Projectiles[p].Army == 0) show = any;
            }
        Show = show >= 0 ? show : any;
    }

    /// <summary>Where the target stands (radians from the model's heading): behind, unless a weapon the hull aims could not bear on
    /// it within <see cref="ComeSeconds"/> of turning (a large walker turns a degree a second: nothing would be shot before the phase
    /// ends). Then as far round as that weapon's arc plus that turn.</summary>
    private static float Bearing(UnitBlueprint unit)
    {
        float turn = float.DegreesToRadians(unit.Movement.TurnRate) * ComeSeconds, most = MathF.PI;
        foreach (var w in unit.Weapons)
            if (w.HullAimed) most = MathF.Min(most, float.DegreesToRadians(MathF.Max(0, MathF.Min(w.YawMax, -w.YawMin))) + turn);
        return most;
    }

    /// <summary>The state after a tick. The barrels are counted from the shots new in it, by the game's rule (<see cref="MuzzleMath"/>).</summary>
    private void Record(SimWorld world, UnitHandle me, UnitHandle foe)
    {
        var s = new SimSnapshot { Units = new UnitView[2], Weapons = new WeaponView[2 * UnitStore.MaxWeapons], Projectiles = new ProjectileView[4], Props = new PropView[2] };
        SnapshotWriter.Write(world, s);
        var last = _ticks.Count > 0 ? _ticks[^1] : null;
        var turns = last == null ? new MuzzleMath.BarrelTurn[UnitStore.MaxWeapons] : (MuzzleMath.BarrelTurn[])last.Turns.Clone();
        for (int p = 0; p < s.ProjectileCount; p++)
        {
            ref var shot = ref s.Projectiles[p];
            if (!_fired.ContainsKey(shot.Id)) _fired[shot.Id] = (shot.Pos, shot.Army == 0 ? MuzzleMath.TakeBarrel(ref turns[shot.WeaponIndex], s.Tick, true) : -1);
        }
        float Lost(int slot, UnitHandle now, Func<Tick, int> of)
        {
            if (last == null || of(last) != slot || !last.Snap.TryGetUnit(slot, now.Generation, out var was)) return 0;
            return MathF.Max(0, was.HealthFrac * was.MaxHealth - (s.TryGetUnit(slot, now.Generation, out var v) ? v.HealthFrac * v.MaxHealth : 0));
        }
        _ticks.Add(new Tick(s, me.Index, foe.Index, (last?.Dealt ?? 0) + Lost(foe.Index, foe, t => t.Foe), (last?.Taken ?? 0) + Lost(me.Index, me, t => t.Me), turns));
    }

    private static int IndexOf(SimSnapshot? s, int id)
    {
        for (int p = 0; p < (s?.ProjectileCount ?? 0); p++) if (s!.Projectiles[p].Id == id) return p;
        return -1;
    }

    /// <summary>A fighter's view in tick <paramref name="i"/>; one that is dead: as it was last (<paramref name="alive"/>), with no health.</summary>
    private UnitView Of(int i, bool mine, out int alive)
    {
        for (alive = i; alive >= 0; alive--)
        {
            var t = _ticks[alive];
            int slot = mine ? t.Me : t.Foe, k = slot < t.Snap.SlotToView.Length ? t.Snap.SlotToView[slot] : -1;
            if (k < 0) continue;
            var v = t.Snap.Units[k];
            if (alive < i) v.HealthFrac = 0;
            return v;
        }
        throw new InvalidOperationException("the fighter never was");
    }

    /// <summary>A place of the sim (y up) on the stage, metres.</summary>
    private Vector3 Stage(Vector3 p) => Home + new Vector3(p.X - _middle.X, p.Y - Ground, p.Z - _middle.Y) / Scale;

    /// <summary>The simulation <paramref name="seconds"/> after its first tick, which is tick <paramref name="firstTick"/> of the clock the model is animated by.</summary>
    public Moment At(double seconds, int firstTick)
    {
        double at = Math.Clamp(seconds * 10, 0, _ticks.Count - 1);
        int i = Math.Min((int)(at + 1e-6), _ticks.Count - 2);
        float alpha = (float)Math.Clamp(at - i, 0, 1);
        SimSnapshot prev = _ticks[i].Snap, cur = _ticks[i + 1].Snap;

        Fighter See(bool mine)
        {
            var v = Of(i + 1, mine, out int alive);
            var (pos, heading) = Interpolate(v, prev, alive == i + 1 ? alpha : 1);
            var t = _ticks[i + 1];
            float before = mine ? _ticks[i].Taken : _ticks[i].Dealt;
            return new Fighter(Stage(pos), heading, v.HealthFrac * v.MaxHealth, v.MaxHealth, mine ? t.Dealt : t.Taken, (mine ? t.Taken : t.Dealt) > before);
        }
        Fighter model = See(true), target = See(false);

        // the model: the two snapshots about this time, or the last two it was alive in
        Of(i + 1, true, out int last);
        var (older, newer) = (_ticks[Math.Max(0, last - 1)].Snap, _ticks[last]);
        int shift = firstTick - _ticks[1].Snap.Tick; // a shot in _ticks[i + 1] is held while p.Time * 10 is in [firstTick + i, firstTick + i + 1)
        var unit = Matrix4x4.CreateRotationY(MathF.PI / 2 - model.Heading) * Matrix4x4.CreateTranslation(model.Pos);
        var signals = GameSignals.Of(older, newer.Snap, newer.Snap.SlotToView[newer.Me], older.Tick + (last == i + 1 ? alpha : 1), Db, unit,
            (_, _, w, tick) => MuzzleMath.Fired(newer.Turns[w], tick, newer.Snap.Tick) is { Count: > 0 } s ? s with { Tick = s.Tick + shift } : default);
        signals.Speed /= Scale; // the stage's unit is the metre
        if (last < i + 1) (signals.Health, signals.Alive, signals.Speed, signals.SpeedShare, signals.Turn) = (0, false, 0, 0, 0);

        var shots = new List<Shot>();
        void Fly(in ProjectileView c, Vector3 head, bool held)
        {
            var (start, barrel) = _fired[c.Id];
            float streak = MathF.Min(0.1f * c.Vel.Length(), 0.25f * Distance) / Scale; // the way of one tick
            shots.Add(new Shot(c.Id, c.Army == 0 ? c.WeaponIndex : -1, barrel, Stage(start), Stage(head), streak, held));
        }
        for (int p = 0; p < cur.ProjectileCount; p++) // as the game: held at the muzzle for the tick it was fired in
        {
            ref var c = ref cur.Projectiles[p];
            bool held = IndexOf(prev, c.Id) < 0;
            Fly(c, held ? c.Pos : c.Pos - c.Vel * (0.1f * (1 - alpha)), held);
        }
        for (int p = 0; p < prev.ProjectileCount; p++) // one that struck in this tick flies on to where it did
        {
            ref var c = ref prev.Projectiles[p];
            if (IndexOf(cur, c.Id) >= 0) continue;
            float left = 0.1f * c.Vel.Length(), flown = left * alpha;
            foreach (var e in cur.Effects)
                if (IsHit(e) && e.Army == c.Army && e.WeaponIndex == c.WeaponIndex) left = MathF.Min(left, Vector3.Distance(c.Pos, e.Pos));
            if (flown < left) Fly(c, c.Pos + Vector3.Normalize(c.Vel) * flown, false);
        }

        var hits = new List<Hit>();
        for (int k = Math.Max(1, i + 1 - HitTicks); k <= i + 1; k++)
            foreach (var e in _ticks[k].Snap.Effects)
                if (IsHit(e) && (i + alpha - (k - 1)) / HitTicks is >= 0 and < 1 and var age) hits.Add(new Hit(Stage(e.Pos), (float)age));
        return new Moment(signals, model, target, Vector3.Distance(model.Pos, target.Pos), shots, hits);
    }

    private static bool IsHit(in EffectEvent e) => e.Kind is EffectKind.Impact or EffectKind.Explosion or EffectKind.UnitDeath;

    private static (Vector3 Pos, float Heading) Interpolate(in UnitView cur, SimSnapshot? prev, float alpha)
    {
        if (prev != null && prev.TryGetUnit(cur.Index, cur.Gen, out var pv))
            return (SnapshotInterpolator.LerpPos(pv.Pos, cur.Pos, alpha), pv.Heading + DMath.AngleDiff(pv.Heading, cur.Heading) * alpha);
        return (cur.Pos, cur.Heading);
    }

    /// <summary>The target as it is drawn: a cube, its matrix (metres).</summary>
    public Matrix4x4 TargetMatrix(in Fighter t)
    {
        var size = Target.Hitboxes[0].Size / Scale;
        return Matrix4x4.CreateScale(size) * Matrix4x4.CreateRotationY(MathF.PI / 2 - t.Heading) * Matrix4x4.CreateTranslation(t.Pos + new Vector3(0, size.Y / 2, 0));
    }

    public (Vector3 Min, Vector3 Max) TargetBounds(in Fighter t)
    {
        var m = TargetMatrix(t);
        Vector3 lo = new(float.MaxValue), hi = new(float.MinValue);
        for (int c = 0; c < 8; c++)
        {
            var p = Vector3.Transform(new Vector3((c & 1) - 0.5f, (c >> 1 & 1) - 0.5f, (c >> 2 & 1) - 0.5f), m);
            (lo, hi) = (Vector3.Min(lo, p), Vector3.Max(hi, p));
        }
        return (lo, hi);
    }

    /// <summary>The numbers written on the picture.</summary>
    public string[] Lines(Moment m) =>
    [
        string.Create(CultureInfo.InvariantCulture, $"model: health {m.Model.Health:0} / {m.Model.MaxHealth:0}, damage dealt {m.Model.Dealt:0}"),
        string.Create(CultureInfo.InvariantCulture, $"target: health {m.Target.Health:0} / {m.Target.MaxHealth:0}, damage dealt {m.Target.Dealt:0}"),
        string.Create(CultureInfo.InvariantCulture, $"distance {m.Distance:0.#} m"),
    ];
}
