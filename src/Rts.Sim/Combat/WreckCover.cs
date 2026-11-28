using System.Numerics;
using Rts.Sim.Core;
using Rts.Sim.World;

namespace Rts.Sim.Combat;

/// <summary>
/// (M3) Wrecks as cover. FA wrecks are props with a collision box that direct-fire shots hit (own and enemy shots alike)
/// and that can be shot apart (<see cref="PropSystem.HurtWreck"/>). Here a wreck with hit points and a footprint
/// radius of at least <see cref="MinRadius"/> is a dome (a hemisphere of that radius on the ground) that a straight
/// (non-ballistic) shot entering it from outside stops on (<see cref="ProjectileSystem"/>: <c>ImpactKind.Wreck</c>);
/// artillery arcs over it, and its splash hurts wrecks as area damage. Trees and rocks are never looked at.
/// The index is a sorted array of <c>(cell &lt;&lt; 32) | prop index</c> keys over <see cref="Cell"/>-sized cells, rebuilt in
/// the sequential start of the projectile phase when <see cref="PropStore.Version"/> moved (no allocation unless the
/// wreck count grows); <see cref="FirstHit"/> is read-only (parallel projectile steps) and returns the earliest
/// entry point, ties by lowest prop index, so the result never depends on the cell order. Per-world scratch
/// (lives in <see cref="CombatState"/>, not saved: rebuilt from the props after a load).
/// </summary>
internal sealed class WreckCover
{
    /// <summary>Smallest wreck footprint radius that stops shots (T1 tank wrecks do not, T1 structures and bigger
    /// units do). Value of this game: FA lets every wreck collide; verify against FAF Prop.lua collision sizes.</summary>
    public const float MinRadius = 1f;
    public const float Cell = 8f;

    private long[] _keys = new long[64];
    private float[] _groundY = new float[64];
    private int _count;
    private int _version = -1;
    private int _gw, _gh;
    private float _maxRadius;

    /// <summary>Wrecks in the index (0 = the projectile phase skips the test).</summary>
    public int Count => _count;

    /// <summary>Sequential: rebuilds the index when props were spawned or freed since the last call.</summary>
    public void Refresh(SimWorld w)
    {
        var props = w.Props;
        if (props.Version == _version && _gw != 0) return;
        _version = props.Version;
        _gw = (int)(w.Terrain.Width / Cell) + 2;
        _gh = (int)(w.Terrain.Height / Cell) + 2;
        _count = 0;
        _maxRadius = 0;
        if (props.Count == 0) return;
        foreach (int i in props.AliveList)
        {
            if (props.Kind[i] != PropKind.Wreck || props.HealthMax[i] <= 0 || props.Radius[i] < MinRadius) continue;
            if (_count == _keys.Length) Array.Resize(ref _keys, _count * 2);
            _keys[_count++] = ((long)CellOf(props.Pos[i]) << 32) | (uint)i;
            _maxRadius = MathF.Max(_maxRadius, props.Radius[i]);
        }
        if (_count > 1) Array.Sort(_keys, 0, _count); // keys are unique (index in the low bits): order is total
        if (_groundY.Length < _count) _groundY = new float[_keys.Length];
        for (int k = 0; k < _count; k++)
        {
            var p = props.Pos[(int)(_keys[k] & 0xFFFFFFFFL)];
            _groundY[k] = w.Terrain.GetHeight(p.X, p.Y);
        }
    }

    /// <summary>Read-only (parallel): the wreck whose dome segment a→b enters first (param t in [0,1]; ties: lowest
    /// prop index), or -1. A segment that starts inside a dome does not hit it (a unit standing on a wreck fires out).</summary>
    public int FirstHit(PropStore props, Vector3 a, Vector3 b, out float bestT)
    {
        bestT = 2f;
        int best = -1;
        if (_count == 0) return -1;
        float r = _maxRadius;
        int x0 = CellX(MathF.Min(a.X, b.X) - r), x1 = CellX(MathF.Max(a.X, b.X) + r);
        int z0 = CellZ(MathF.Min(a.Z, b.Z) - r), z1 = CellZ(MathF.Max(a.Z, b.Z) + r);
        for (int z = z0; z <= z1; z++)
        {
            long lo = (long)(z * _gw + x0) << 32, hi = ((long)(z * _gw + x1) << 32) | 0xFFFFFFFFL;
            for (int k = LowerBound(lo); k < _count && _keys[k] <= hi; k++)
            {
                int i = (int)(_keys[k] & 0xFFFFFFFFL);
                var pos = props.Pos[i];
                float t = Enter(a, b, new Vector3(pos.X, _groundY[k], pos.Y), props.Radius[i]);
                if (t < 0 || t > bestT || (t == bestT && i > best)) continue;
                bestT = t;
                best = i;
            }
        }
        return best;
    }

    /// <summary>Param in [0,1] where segment a→b enters the sphere (c, r) from outside, -1 if it does not.</summary>
    private static float Enter(Vector3 a, Vector3 b, Vector3 c, float r)
    {
        var f = a - c;
        float cc = DMath.Dot(f, f) - r * r;
        if (cc <= 0) return -1; // starts inside
        return Ballistics.SegmentSphere(a, b, c, r);
    }

    private int LowerBound(long key)
    {
        int lo = 0, hi = _count;
        while (lo < hi)
        {
            int mid = (lo + hi) >> 1;
            if (_keys[mid] < key) lo = mid + 1; else hi = mid;
        }
        return lo;
    }

    private int CellX(float x) => Math.Clamp((int)MathF.Floor(x / Cell), 0, _gw - 1);
    private int CellZ(float z) => Math.Clamp((int)MathF.Floor(z / Cell), 0, _gh - 1);
    private int CellOf(Vector2 p) => CellZ(p.Y) * _gw + CellX(p.X);
}
