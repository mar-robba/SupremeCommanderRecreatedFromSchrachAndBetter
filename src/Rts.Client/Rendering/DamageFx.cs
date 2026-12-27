using System.Numerics;
using Rts.Sim.Data;
using Rts.Sim.Snapshot;
using Rts.Sim.World;

namespace Rts.Client.Rendering;

/// <summary>
/// (V7) Pure rules of the unit damage states (no raylib, <c>DamageFxTests</c>): one generic rule by unit size, never
/// per model (owner decision 2026-11-28). Above <see cref="SmokeBelow"/> of its health a unit looks new; below it
/// smokes (stage 1) and its panels char in the unit shader; below <see cref="FireBelow"/> it also burns and throws
/// sparks (stage 2). The emitter spots are a hash of the unit index on the top of its <c>Visual.Size</c> box, so a
/// unit always smokes from the same places; bigger units get more of them.
/// </summary>
public static class DamageRules
{
    public const float SmokeBelow = 0.5f, FireBelow = 0.25f;

    /// <summary>0 = intact (or dead: the death effects take over), 1 = smoke, 2 = smoke + fire + sparks.</summary>
    public static int Stage(float healthFrac) =>
        healthFrac <= 0f || healthFrac >= SmokeBelow ? 0 : healthFrac >= FireBelow ? 1 : 2;

    /// <summary>Damage 0..1 of the char: 0 at <see cref="SmokeBelow"/> of the health and above, 1 at 0.</summary>
    public static float Damage(float healthFrac) => Math.Clamp((SmokeBelow - healthFrac) / SmokeBelow, 0f, 1f);

    /// <summary>The unit instance w (team colour's w, 0 = alive and intact): <b>negative</b> = -damage, so it never
    /// collides with the death sequence's packed fade + char (<see cref="DeathAnim.PackShaderW"/>, always ≥ 0).</summary>
    public static float ShaderW(float healthFrac) => -Damage(healthFrac);

    /// <summary>Emitter spots by footprint size (largest of x, z): 1 below 5, 2 below 12, else 3.</summary>
    public static int Emitters(float size) => size < 5f ? 1 : size < 12f ? 2 : 3;

    /// <summary>Smoke puffs per second per emitter: thicker as the damage grows, a little more on big units.</summary>
    public static float SmokeRate(float damage, float size) => (2.5f + 4f * damage) * (0.8f + 0.1f * MathF.Min(size, 12f));

    /// <summary>Spot <paramref name="k"/> of a unit in its local frame (x = side, y = up, z = forward), on the upper
    /// part of its <paramref name="box"/> (Visual.Size), from a hash of <paramref name="unitIndex"/>.</summary>
    public static Vector3 EmitterOffset(int unitIndex, int k, Vector3 box)
    {
        float hx = Hash((uint)unitIndex * 7919u + (uint)k * 104729u + 1u) - 0.5f;
        float hz = Hash((uint)unitIndex * 6271u + (uint)k * 15485863u + 2u) - 0.5f;
        float hy = Hash((uint)unitIndex * 3967u + (uint)k * 32452843u + 3u);
        return new Vector3(hx * box.X * 0.6f, box.Y * (0.65f + 0.3f * hy), hz * box.Z * 0.6f);
    }

    /// <summary>World position of a local offset for a unit at <paramref name="pos"/> facing <paramref name="heading"/>
    /// (forward = (cos h, sin h), side = (-sin h, cos h)).</summary>
    public static Vector3 ToWorld(Vector3 pos, float heading, Vector3 local)
    {
        float c = MathF.Cos(heading), s = MathF.Sin(heading);
        return pos + new Vector3(c * local.Z - s * local.X, local.Y, s * local.Z + c * local.X);
    }

    public static float Hash(uint x)
    {
        x ^= x >> 16; x *= 0x7feb352d; x ^= x >> 15; x *= 0x846ca68b; x ^= x >> 16;
        return (x & 0xFFFFFF) / 16777216f;
    }
}

/// <summary>
/// (V7) Damage state effects of the visible units (<see cref="DamageRules"/>): smoke below half health, fire, sparks and
/// a flickering frame light (<see cref="Lights.AddFrame"/>) below a quarter. Stateless: emission is a Poisson draw per
/// frame from the rates, so nothing is stored per unit. Skipped for units under construction, cloaked or submerged,
/// past <see cref="MaxDistance"/> from the camera; the particle LOD scales the rates (capacity unchanged).
/// The panel char is the unit shader's (<see cref="UnitRenderer"/> writes <see cref="DamageRules.ShaderW"/>).
/// </summary>
public sealed class DamageFx
{
    public const float MaxDistance = 320f;
    /// <summary>Graphics switch: on with dynamic lights (Medium and up) or <c>--damage on|off</c>; off = no damage
    /// smoke and no char (Low draws as before V7).</summary>
    public static bool? Cli;
    public static bool On => Cli ?? Lights.Preset;

    private readonly ParticleSystem _ps;
    private readonly BlueprintDb _db;
    private float _time;

    public DamageFx(ParticleSystem ps, BlueprintDb db) { _ps = ps; _db = db; }

    public void Update(float dt, SimSnapshot cur, SimSnapshot? prev, float alpha, FrameView fv)
    {
        if (!On || dt <= 0f) return;
        _time += dt;
        float lod = _ps.Lod;
        using (LoopTimer.Time(UnitLoop.DamageFx)) // (R1)
        for (int k = 0; k < cur.UnitCount; k++)
        {
            ref var v = ref cur.Units[k];
            int stage = DamageRules.Stage(v.HealthFrac);
            if (stage == 0 || (v.Flags & UnitFlags.UnderConstruction) != 0 || (v.Status & UnitStatus.Cloaked) != 0) continue;
            var bp = _db[v.Bp];
            var box = bp.Visual.Size;
            float size = MathF.Max(box.X, box.Z);
            var pos = v.Pos;
            float heading = v.Heading;
            if (prev != null && prev.TryGetUnit(v.Index, v.Gen, out var pv))
            {
                pos = SnapshotInterpolator.LerpPos(pv.Pos, v.Pos, alpha);
                heading = pv.Heading + Rts.Sim.Core.DMath.AngleDiff(pv.Heading, v.Heading) * alpha;
            }
            if (Vector3.DistanceSquared(pos, fv.CamPos) > MaxDistance * MaxDistance) continue;
            if (!fv.SphereVisible(pos + new Vector3(0, box.Y * 0.5f, 0), size + 6f)) continue;
            if (pos.Y + box.Y < _ps.GroundAt(pos) - 0.5f) continue; // submerged
            float dmg = DamageRules.Damage(v.HealthFrac);
            bool air = bp.Movement.Layer is MotionLayer.Air or MotionLayer.Orbital;
            float puff = MathF.Max(0.25f, size * 0.09f + 0.2f);
            int n = DamageRules.Emitters(size);
            for (int e = 0; e < n; e++)
            {
                var spot = DamageRules.ToWorld(pos, heading, DamageRules.EmitterOffset(v.Index, e, box));
                float rate = DamageRules.SmokeRate(dmg, size) * lod * dt;
                for (; rate > 0f; rate -= 1f)
                {
                    if (rate < 1f && _ps.Rand() >= rate) break;
                    float grey = stage == 2 ? 0.1f : 0.22f + 0.1f * _ps.Rand();
                    var drift = new Vector3(0.35f, 2.2f + 1.5f * dmg, 0.2f) * (air ? 0.3f : 1f);
                    _ps.Smoke(spot, puff * (0.8f + 0.5f * dmg), air ? 1.6f : 2.6f + 1.2f * dmg,
                        new Vector4(grey, grey * 0.95f, grey * 0.9f, 0.5f + 0.25f * dmg), drift, 3.2f);
                }
                if (stage < 2) continue;
                float fire = (8f + 6f * dmg) * lod * dt;
                for (; fire > 0f; fire -= 1f)
                {
                    if (fire < 1f && _ps.Rand() >= fire) break;
                    _ps.Fireball(spot + new Vector3(0, puff * 0.2f, 0), puff * 0.7f, 0.4f);
                }
                if (_ps.Rand() < 1.2f * dt)
                    _ps.Sparks(spot, 3, 3.5f + size * 0.2f, new Vector4(1f, 0.6f, 0.25f, 1f), 0.5f, 0.06f);
                float flick = 0.75f + 0.25f * MathF.Sin(_time * 17f + v.Index * 1.7f + e) * MathF.Sin(_time * 7.3f + e * 2.1f);
                Lights.AddFrame(spot + new Vector3(0, puff * 0.5f, 0), 2.5f + size * 0.45f,
                    new Vector3(1.4f, 0.62f, 0.2f) * (flick * (0.6f + 0.6f * dmg)));
            }
        }
    }
}
