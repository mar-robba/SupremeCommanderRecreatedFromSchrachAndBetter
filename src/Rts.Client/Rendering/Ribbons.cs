using System.Numerics;
using Rts.Platform;
using Rts.Sim.Data;
using Rts.Sim.Snapshot;
using Rts.Sim.World;

namespace Rts.Client.Rendering;

/// <summary>
/// (V7) Pure rules of the ribbon trails (no raylib, <c>RibbonTests</c>): when an aircraft draws contrails (high and
/// fast enough), how a ribbon segment fades and widens with age.
/// </summary>
public static class RibbonRules
{
    /// <summary>Contrails start at this height above the ground (or water) and are full 6 units higher: fighters and
    /// bombers cruise at 18-38, gunships and transports at 12-14 and draw none.</summary>
    public const float ContrailMinHeight = 15f, ContrailFullHeight = 21f;
    /// <summary>Below this speed (units / s) no contrail; full from <see cref="ContrailFullSpeed"/>.</summary>
    public const float ContrailMinSpeed = 3f, ContrailFullSpeed = 8f;

    /// <summary>0..1 strength of an aircraft's contrails at <paramref name="height"/> above the ground and
    /// <paramref name="speed"/>.</summary>
    public static float ContrailStrength(float height, float speed) =>
        Smooth(ContrailMinHeight, ContrailFullHeight, height) * Smooth(ContrailMinSpeed, ContrailFullSpeed, speed);

    /// <summary>Opacity factor of a segment <paramref name="age"/> seconds old in a trail living
    /// <paramref name="life"/> s: 1 when new, 0 at the end, fading faster at first (a thin wisp lingers).</summary>
    public static float Fade(float age, float life)
    {
        if (life <= 0f || age >= life) return 0f;
        float t = 1f - Math.Max(age, 0f) / life;
        return t * t;
    }

    /// <summary>Width of a segment: the trail spreads to 3.5 × its new width as it ages.</summary>
    public static float Width(float width0, float age, float life) =>
        width0 * (1f + 2.5f * Math.Clamp(life > 0f ? age / life : 1f, 0f, 1f));

    private static float Smooth(float a, float b, float x)
    {
        float t = Math.Clamp((x - a) / (b - a), 0f, 1f);
        return t * t * (3f - 2f * t);
    }
}

/// <summary>
/// (V7) One ribbon: a ring of points (oldest first) with their time. <see cref="Push"/> appends a point once the head
/// has moved <c>spacing</c> from the last fixed one, otherwise drags the head point along, so the ribbon always ends at
/// the moving object; <see cref="Expire"/> drops points older than the trail's life. Pure, no raylib.
/// </summary>
public sealed class RibbonTrail
{
    public const int Capacity = 24;
    /// <summary>A jump longer than this (teleport, a recycled id) restarts the ribbon instead of drawing a long band.</summary>
    public const float MaxJump = 40f;
    private readonly Vector3[] _p = new Vector3[Capacity];
    private readonly float[] _t = new float[Capacity];
    private int _start;
    public int Count { get; private set; }
    public byte Kind;
    public float Strength = 1f;

    public Vector3 Point(int i) => _p[(_start + i) % Capacity];
    public float Time(int i) => _t[(_start + i) % Capacity];

    public void Clear() { _start = 0; Count = 0; Strength = 1f; }

    public void Push(Vector3 pos, float now, float spacing)
    {
        if (Count > 0 && Vector3.DistanceSquared(Point(Count - 1), pos) > MaxJump * MaxJump) Clear();
        if (Count >= 2 && Vector3.DistanceSquared(Point(Count - 2), pos) < spacing * spacing)
        {
            int last = (_start + Count - 1) % Capacity;
            _p[last] = pos; _t[last] = now;
            return;
        }
        if (Count == Capacity) { _start = (_start + 1) % Capacity; Count--; }
        int k = (_start + Count) % Capacity;
        _p[k] = pos; _t[k] = now;
        Count++;
    }

    public void Expire(float now, float life)
    {
        while (Count > 0 && now - _t[_start] > life) { _start = (_start + 1) % Capacity; Count--; }
    }
}

/// <summary>
/// (V7) Ribbon trails: a thin smoke ribbon behind missiles and white wingtip contrails behind aircraft above
/// <see cref="RibbonRules.ContrailMinHeight"/>. Points are recorded in game time; each segment is a camera-facing
/// quad (shape <see cref="PShape.Ribbon"/>) in the alpha particle batch, fading and widening with age. A trail whose
/// object vanished fades out on its own. Switch <see cref="On"/> (with the dynamic lights' preset; <c>--trails</c>).
/// </summary>
public sealed class Ribbons
{
    public static bool? Cli;
    public static bool On => Cli ?? Lights.Preset;
    public const int MaxTrails = 768;
    private const byte MissileKind = 0, ContrailKind = 1;
    private const float MissileLife = 0.9f, MissileSpacing = 1.2f, ContrailLife = 2.6f, ContrailSpacing = 2.5f;
    /// <summary>Contrails are drawn within this distance of the camera.</summary>
    public const float MaxDistance = 420f;

    private readonly ParticleSystem _ps;
    private readonly BlueprintDb _db;
    private readonly Dictionary<long, RibbonTrail> _trails = new();
    private readonly Stack<RibbonTrail> _pool = new();
    private readonly List<long> _dead = new();
    private float _now;

    public int TrailCount => _trails.Count;

    public Ribbons(ParticleSystem ps, BlueprintDb db) { _ps = ps; _db = db; }

    /// <summary>A missile at <paramref name="pos"/> this frame (call from the projectile pass).</summary>
    public void Missile(int projectileId, Vector3 pos)
    {
        if (!On) return;
        Touch(projectileId, MissileKind, pos, MissileSpacing, 1f);
    }

    /// <summary>Records the contrails of the aircraft in view, ages every ribbon and adds the segments to the alpha
    /// batch (call after <c>ParticleSystem.Build</c>, before the batches are drawn).</summary>
    public void Frame(float dt, SimSnapshot cur, SimSnapshot? prev, float alpha, FrameView fv)
    {
        if (!On) { if (_trails.Count > 0) Reset(); return; }
        _now += dt;
        RecordContrails(cur, prev, alpha, fv);
        var cam = fv.CamPos;
        _dead.Clear();
        foreach (var (key, t) in _trails)
        {
            bool contrail = t.Kind == ContrailKind;
            float life = contrail ? ContrailLife : MissileLife;
            t.Expire(_now, life);
            if (t.Count < 2) { if (t.Count == 0) _dead.Add(key); continue; } // a lone point expires, then goes
            float w0 = contrail ? 0.22f : 0.16f;
            Vector3 rgb = contrail ? new(0.93f, 0.95f, 0.98f) : new(0.78f, 0.77f, 0.75f);
            float a0 = (contrail ? 0.32f : 0.5f) * t.Strength;
            for (int i = 1; i < t.Count; i++)
            {
                var a = t.Point(i - 1); var b = t.Point(i);
                var d = b - a;
                float len = d.Length();
                if (len < 1e-3f) continue;
                float age = _now - 0.5f * (t.Time(i - 1) + t.Time(i));
                float o = a0 * RibbonRules.Fade(age, life);
                if (o < 0.01f || !fv.SphereVisible(b, len + 2f)) continue;
                var col = new Colour((byte)(rgb.X * 255), (byte)(rgb.Y * 255), (byte)(rgb.Z * 255), (byte)(Math.Min(o, 1f) * 255));
                _ps.Alpha.Streak(b, d / len, len, RibbonRules.Width(w0, age, life), cam, col, PShape.Ribbon, 0);
            }
        }
        foreach (var key in _dead) { _pool.Push(_trails[key]); _trails.Remove(key); }
    }

    private void RecordContrails(SimSnapshot cur, SimSnapshot? prev, float alpha, FrameView fv)
    {
        using (LoopTimer.Time(UnitLoop.Contrails)) // (R1)
        for (int k = 0; k < cur.UnitCount; k++)
        {
            ref var v = ref cur.Units[k];
            var bp = _db[v.Bp];
            if (bp.Movement.Layer != MotionLayer.Air) continue;
            if ((v.Status & UnitStatus.Cloaked) != 0) continue;
            var pos = v.Pos;
            float heading = v.Heading, speed = 0f;
            if (prev != null && prev.TryGetUnit(v.Index, v.Gen, out var pv))
            {
                pos = SnapshotInterpolator.LerpPos(pv.Pos, v.Pos, alpha);
                heading = pv.Heading + Rts.Sim.Core.DMath.AngleDiff(pv.Heading, v.Heading) * alpha;
                speed = Vector3.Distance(pv.Pos, v.Pos) * 10f; // snapshots are one 0.1 s tick apart
            }
            if (Vector3.DistanceSquared(pos, fv.CamPos) > MaxDistance * MaxDistance) continue;
            float s = RibbonRules.ContrailStrength(pos.Y - _ps.GroundAt(pos), speed);
            if (s <= 0.01f) continue;
            var box = bp.Visual.Size;
            var side = new Vector3(-MathF.Sin(heading), 0f, MathF.Cos(heading)) * (box.X * 0.46f);
            var back = new Vector3(MathF.Cos(heading), 0f, MathF.Sin(heading)) * (box.Z * 0.15f);
            var c = pos + new Vector3(0f, box.Y * 0.35f, 0f) - back;
            long key = (2L << 48) | ((long)(uint)v.Index << 17) | ((long)(v.Gen & 0xFFFF) << 1);
            Touch(key, ContrailKind, c - side, ContrailSpacing, s);
            Touch(key | 1, ContrailKind, c + side, ContrailSpacing, s);
        }
    }

    private void Touch(long key, byte kind, Vector3 pos, float spacing, float strength)
    {
        if (!_trails.TryGetValue(key, out var t))
        {
            if (_trails.Count >= MaxTrails) return;
            t = _pool.Count > 0 ? _pool.Pop() : new RibbonTrail();
            t.Clear();
            t.Kind = kind;
            _trails[key] = t;
        }
        t.Strength = strength;
        t.Push(pos, _now, spacing);
    }

    private void Reset()
    {
        foreach (var t in _trails.Values) _pool.Push(t);
        _trails.Clear();
    }
}
