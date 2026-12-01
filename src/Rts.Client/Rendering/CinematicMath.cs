using System.Numerics;
using Rts.Sim.World;

namespace Rts.Client.Rendering;

/// <summary>(V11) Pure maths of the cinematic camera (no raylib; CinematicMathTests): the Catmull-Rom spline the
/// shots fly along and the action scorer the auto-director picks its next shot with.</summary>
public static class CinematicMath
{
    /// <summary>Uniform Catmull-Rom between <paramref name="p1"/> (t = 0) and <paramref name="p2"/> (t = 1); passes
    /// through every control point, first derivative continuous across segments.</summary>
    public static Vector3 CatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
    {
        float t2 = t * t, t3 = t2 * t;
        return 0.5f * (2f * p1 + (p2 - p0) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (3f * p1 - p0 - 3f * p2 + p3) * t3);
    }

    /// <summary>A point on the closed-or-open path through <paramref name="pts"/> at <paramref name="u"/> in
    /// [0, pts.Count - 1] (open: the end points are repeated as outer controls).</summary>
    public static Vector3 Path(IReadOnlyList<Vector3> pts, float u)
    {
        int n = pts.Count;
        if (n == 0) return Vector3.Zero;
        if (n == 1) return pts[0];
        u = Math.Clamp(u, 0f, n - 1);
        int i = Math.Min((int)u, n - 2);
        float t = u - i;
        Vector3 P(int k) => pts[Math.Clamp(k, 0, n - 1)];
        return CatmullRom(P(i - 1), P(i), P(i + 1), P(i + 2), t);
    }

    /// <summary>Smoothstep 0..1 (ease in and out of a shot).</summary>
    public static float Ease(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    /// <summary>How much an effect event is worth to the director (deaths and blasts most, muzzle flashes a little).</summary>
    public static float Weight(EffectKind k) => k switch
    {
        EffectKind.Nuke => 60f,
        EffectKind.UnitDeath => 4f,
        EffectKind.Explosion => 1.5f,
        EffectKind.OverchargeHit => 3f,
        EffectKind.ShieldDown => 3f,
        EffectKind.MissileLaunch or EffectKind.MissileIntercepted => 2f,
        EffectKind.TeleportIn => 2f,
        EffectKind.ShieldHit => 0.4f,
        EffectKind.Impact => 0.3f,
        EffectKind.MuzzleFlash => 0.1f,
        EffectKind.Captured => 2f,
        EffectKind.BuildComplete => 0.5f,
        _ => 0f,
    };
}

/// <summary>(V11) Scores square screen-sized cells of the map by recent action (effect events weighted by
/// <see cref="CinematicMath.Weight"/>, decaying with a half-life). Pure, tested.</summary>
public sealed class ActionScorer
{
    public readonly float CellSize;
    public readonly int Cols, Rows;
    /// <summary>Score half-life in seconds.</summary>
    public float HalfLife = 6f;
    private readonly float[] _score;

    public ActionScorer(float mapWidth, float mapHeight, float cellSize = 96f)
    {
        CellSize = cellSize;
        Cols = Math.Max(1, (int)MathF.Ceiling(mapWidth / cellSize));
        Rows = Math.Max(1, (int)MathF.Ceiling(mapHeight / cellSize));
        _score = new float[Cols * Rows];
    }

    public int CellOf(float x, float z) =>
        Math.Clamp((int)(z / CellSize), 0, Rows - 1) * Cols + Math.Clamp((int)(x / CellSize), 0, Cols - 1);

    public Vector2 CellCentre(int cell) => new((cell % Cols + 0.5f) * CellSize, (cell / Cols + 0.5f) * CellSize);

    public float Score(int cell) => _score[cell];

    public void Add(float x, float z, float weight)
    {
        if (weight > 0) _score[CellOf(x, z)] += weight;
    }

    public void Add(in EffectEvent e) => Add(e.Pos.X, e.Pos.Z, CinematicMath.Weight(e.Kind));

    public void Decay(float dt)
    {
        float k = MathF.Pow(0.5f, dt / HalfLife);
        for (int i = 0; i < _score.Length; i++) _score[i] *= k;
    }

    /// <summary>The cell with the highest score (lowest index on ties), -1 when every score is under <paramref name="min"/>.</summary>
    public int Best(float min = 0.5f)
    {
        int best = -1;
        float bs = min;
        for (int i = 0; i < _score.Length; i++)
            if (_score[i] > bs) { bs = _score[i]; best = i; }
        return best;
    }
}

/// <summary>(V11) The auto-director's choices (pure: no raylib, no snapshot): when to cut and where to. A shot
/// lasts at least <see cref="MinShot"/> s; it cuts earlier only for a much hotter cell (a nuke). With no action it
/// tours the camera bookmarks along a Catmull-Rom path.</summary>
public sealed class CinematicDirector
{
    public float MinShot = 6f, MaxShot = 14f, FlyTime = 2.5f;
    /// <summary>Cut to another cell when its score beats the current one by this factor.</summary>
    public float CutFactor = 1.6f;
    public int CurrentCell { get; private set; } = -1;
    public float ShotTime { get; private set; }
    public readonly ActionScorer Scorer;

    public CinematicDirector(ActionScorer scorer) => Scorer = scorer;

    /// <summary>Advances the shot clock; returns the cell to cut to, or -1 to keep the current shot.</summary>
    public int Step(float dt)
    {
        ShotTime += dt;
        Scorer.Decay(dt);
        int best = Scorer.Best();
        if (best < 0 || best == CurrentCell) return -1;
        float cur = CurrentCell >= 0 ? Scorer.Score(CurrentCell) : 0f;
        bool due = ShotTime >= MinShot && Scorer.Score(best) > cur * CutFactor;
        bool urgent = Scorer.Score(best) > Math.Max(40f, cur * 2f); // a nuke cuts at once
        bool stale = ShotTime >= MaxShot;
        if (!(due || urgent || stale || CurrentCell < 0)) return -1;
        CurrentCell = best;
        ShotTime = 0;
        return best;
    }
}
