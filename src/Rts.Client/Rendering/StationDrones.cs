using System.Numerics;
using Rts.Sim.Data;
using Rts.Sim.Map;
using Rts.Sim.Snapshot;
using Rts.Sim.World;

namespace Rts.Client.Rendering;

/// <summary>
/// (12b-2) The UEF Kennel's drones, client only (nothing saved, nothing sent to the sim). Every complete Kennel in the
/// snapshot has one drone per deck pad (T2 two, T3 four: the pads of <c>UnitModels.FaKennel</c>). While the station has
/// a job in <see cref="SimSnapshot.StationJobs"/> its drones lift off and fly an arc to the work point (
/// <see cref="FlightSeconds"/>), then circle above it; when the job ends they fly back and land. Per station only a
/// flight progress 0..1 and a smoothed hover point are kept, keyed by unit slot + generation, advanced in game time
/// <c>(Tick + alpha) * 0.1 s</c> (frozen while paused). <see cref="Update"/> is idempotent per (snapshot, alpha): the
/// <see cref="UnitRenderer"/> (drone meshes, <c>UnitRenderer.Drones.cs</c>) and the <see cref="EffectsRenderer"/>
/// (drone beams and thruster glows, <c>EffectsRenderer.Beams.cs</c>) both call it each frame. Owned by
/// <see cref="EffectsRenderer.Drones"/>.
/// </summary>
public sealed class StationDrones
{
    public enum Kind : byte { None, Kennel, Hive }

    /// <summary>A drone this frame: world position, heading, nose-down pitch; Working = hovering at the job (draw its beam).</summary>
    public struct Drone
    {
        public Vector3 Pos, Job;
        public float Heading, Tilt;
        public int Army;
        public bool Flying, Working;
        public BuilderMode Mode;
    }

    private sealed class Flight
    {
        public Vector3 Job, Hover;
        public BuilderMode Mode;
        public float Out;
        public bool Seen, Alive, HasHover;
    }

    /// <summary>Seconds from the pad to the work point (and back).</summary>
    public const float FlightSeconds = 1.3f;

    private readonly BlueprintDb _db;
    private readonly Terrain _terrain;
    private (Kind kind, int tier)[] _kinds = [];
    private readonly Dictionary<long, Flight> _flights = new();
    private readonly List<long> _drop = new();
    private SimSnapshot? _cur;
    private float _alpha = -1, _now;

    /// <summary>This frame's drones (after <see cref="Update"/>).</summary>
    public readonly List<Drone> List = new();

    public StationDrones(BlueprintDb db, Terrain terrain)
    {
        _db = db;
        _terrain = terrain;
    }

    /// <summary>Station look of a blueprint, from its model shape (Kennel T2/T3, Hive T1-T3), tier 0 = not a station.</summary>
    public (Kind kind, int tier) KindOf(int bp)
    {
        if ((uint)bp >= (uint)_db.Count) return (Kind.None, 0);
        if (_kinds.Length != _db.Count)
        {
            _kinds = new (Kind, int)[_db.Count];
            for (int i = 0; i < _kinds.Length; i++)
                _kinds[i] = _db[i].Visual.Shape switch
                {
                    "fa_kennel" => (Kind.Kennel, 2),
                    "fa_kennel3" => (Kind.Kennel, 3),
                    "cy_fa_hive" => (Kind.Hive, 1),
                    "cy_fa_hive2" => (Kind.Hive, 2),
                    "cy_fa_hive3" => (Kind.Hive, 3),
                    _ => (Kind.None, 0),
                };
        }
        return _kinds[bp];
    }

    /// <summary>Model-local point (x right, y up, z forward, world units) of a unit at pos / heading h, in world space.</summary>
    public static Vector3 Local(Vector3 pos, float h, Vector3 l) =>
        pos + new Vector3(MathF.Sin(h), 0, -MathF.Cos(h)) * l.X + new Vector3(0, l.Y, 0) + new Vector3(MathF.Cos(h), 0, MathF.Sin(h)) * l.Z;

    public static int PadCount(int tier) => tier >= 3 ? 4 : 2;

    /// <summary>Resting point of drone i on its deck pad (front pair, then the T3 back pair), model-local.</summary>
    public static Vector3 PadLocal(int i, Vector3 size)
    {
        float sd = (i & 1) == 0 ? -1 : 1, y = 0.125f * size.Y;
        return i < 2 ? new Vector3(sd * 0.25f * size.X, y, 0.25f * size.Z) : new Vector3(sd * 0.33f * size.X, y, -0.3f * size.Z);
    }

    private static float Smooth(float x) => x * x * (3 - 2 * x);

    public void Update(SimSnapshot cur, SimSnapshot? prev, float alpha)
    {
        if (ReferenceEquals(cur, _cur) && alpha == _alpha) return;
        float now = (cur.Tick + alpha) * 0.1f;
        float dt = _cur == null ? 0f : Math.Clamp(now - _now, 0f, 0.5f);
        _cur = cur; _alpha = alpha; _now = now;

        foreach (var f in _flights.Values) { f.Seen = false; f.Alive = false; }
        for (int j = 0; j < cur.StationJobCount; j++)
        {
            ref var job = ref cur.StationJobs[j];
            if (!cur.TryGetUnit(job.Unit, job.Gen, out var sv) || KindOf(sv.Bp).kind != Kind.Kennel) continue;
            long key = (long)job.Unit << 32 | (uint)job.Gen;
            if (!_flights.TryGetValue(key, out var f)) _flights[key] = f = new Flight();
            f.Seen = true;
            f.Job = job.To;
            f.Mode = job.Mode;
        }

        List.Clear();
        float k = 1f - MathF.Exp(-3f * dt);
        using (LoopTimer.Time(UnitLoop.Drones)) // (R1)
        for (int u = 0; u < cur.UnitCount; u++)
        {
            ref var v = ref cur.Units[u];
            var (kind, tier) = KindOf(v.Bp);
            if (kind != Kind.Kennel || (v.Flags & UnitFlags.UnderConstruction) != 0) continue;
            var (pos, h) = UnitRenderer.Interpolate(v, prev, alpha);
            var size = _db[v.Bp].Visual.Size;
            _flights.TryGetValue((long)v.Index << 32 | (uint)v.Gen, out var f);
            if (f != null)
            {
                f.Alive = true;
                float step = dt / FlightSeconds;
                f.Out = f.Seen ? MathF.Min(1f, f.Out + step) : MathF.Max(0f, f.Out - step);
                if (f.Seen) { f.Hover = f.HasHover ? Vector3.Lerp(f.Hover, f.Job, k) : f.Job; f.HasHover = true; }
            }
            int n = PadCount(tier);
            for (int i = 0; i < n; i++)
            {
                var pad = Local(pos, h, PadLocal(i, size));
                if (f == null || f.Out <= 0f) { List.Add(new Drone { Pos = pad, Heading = h, Army = v.Army }); continue; }
                float s = Smooth(f.Out);
                float half = MathF.Max(0.3f, f.Hover.Y - _terrain.GetHeight(f.Hover.X, f.Hover.Z));
                float r = Math.Clamp(0.6f + 0.7f * half, 1f, 4f);
                float phi = now * 0.7f + i * MathF.Tau / n + v.Index * 0.37f;
                var hov = f.Hover + new Vector3(MathF.Cos(phi) * r, half + 1.2f + 0.15f * MathF.Sin(now * 2.3f + i), MathF.Sin(phi) * r);
                var p = Vector3.Lerp(pad, hov, s);
                p.Y += MathF.Sin(MathF.PI * s) * (1.5f + 0.08f * Vector3.Distance(pad, hov));
                bool hovering = f.Out >= 0.999f;
                var look = hovering ? f.Hover - p : f.Seen ? hov - pad : pad - hov;
                float hd = look.X * look.X + look.Z * look.Z > 1e-6f ? MathF.Atan2(look.Z, look.X) : h;
                List.Add(new Drone
                {
                    Pos = p, Job = f.Job, Heading = hd, Tilt = hovering ? 0.12f : 0.35f * MathF.Sin(MathF.PI * s),
                    Army = v.Army, Flying = true, Working = hovering && f.Seen, Mode = f.Mode,
                });
            }
        }

        _drop.Clear();
        foreach (var (key, f) in _flights) if (!f.Alive || (!f.Seen && f.Out <= 0f)) _drop.Add(key);
        foreach (var key in _drop) _flights.Remove(key);
    }
}
