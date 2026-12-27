using System.Numerics;

namespace Rts.Client.Rendering;

/// <summary>
/// (Track C, C4) Thrusters of the hover CAD models (rendering.md "CAD models"): under each emitter a glow drawn afresh every frame
/// (into the additive batch, never a particle, so it cannot pile up) with its light on the ground, and puffs of
/// dust (mist over water) blown outward, both stronger with the unit's speed. The emission counts the time drawn (ticks), not the
/// frames': nothing in a pause or while a net game waits, the same amount at any frame rate.
/// </summary>
public sealed partial class EffectsRenderer
{
    /// <summary>Farthest camera distance of the glow and of the dust.</summary>
    private const float JetGlowDistance = 220f, JetDustDistance = 120f;
    /// <summary>Puffs per second and thruster at rest and at top speed.</summary>
    private const float JetDustIdle = 1.5f, JetDustFull = 12f;

    private float _jetAcc;
    private double _jetTick;

    /// <param name="tick">The moment drawn, in ticks (between the two snapshots).</param>
    private void CadFrame(double tick, FrameView fv)
    {
        float dt = (float)Math.Clamp((tick - _jetTick) * TickSeconds, 0, 0.3);
        _jetTick = tick;
        if (Atmosphere.CameraDistance > JetGlowDistance) return;
        List<Cad.CadJet>? jets = Bones != null ? Bones.JetsIn(fv) : Units?.CadJets;
        if (jets == null || jets.Count == 0) return;
        foreach (var j in jets)
        {
            if (!fv.SphereVisible(j.Pos, j.Radius * 4)) continue;
            float flicker = 0.92f + 0.08f * MathF.Sin(Atmosphere.Time * 31f + j.Pos.X * 7f + j.Pos.Z * 5f);
            float power = (0.45f + 0.55f * j.Speed) * flicker;
            var glow = ToColor(new Vector4(0.35f, 0.75f, 1f, 0.75f * power));
            _ps.Additive.Billboard(j.Pos + j.Down * j.Radius * 0.35f, j.Radius * (1.1f + 0.5f * j.Speed), 0, fv.CamRight, fv.CamUp, glow, PShape.Glow, 0);
            var ground = new Vector3(j.Pos.X, _ps.GroundAt(j.Pos) + 0.06f, j.Pos.Z);
            float near = Math.Clamp(1.4f - (j.Pos.Y - ground.Y) / (j.Radius * 6), 0f, 1f);
            if (near > 0) _ps.Additive.Flat(ground, j.Radius * 2.4f, 0, ToColor(new Vector4(0.3f, 0.65f, 1f, 0.5f * power * near)), PShape.Glow, 0);
        }
        if (dt <= 0 || Atmosphere.CameraDistance > JetDustDistance) return;
        _jetAcc += dt;
        if (_jetAcc < 0.05f) return;
        float step = MathF.Min(_jetAcc, 0.3f) * _ps.Lod;
        _jetAcc = 0;
        foreach (var j in jets)
        {
            if (!fv.SphereVisible(j.Pos, j.Radius * 4)) continue;
            float n = (JetDustIdle + (JetDustFull - JetDustIdle) * j.Speed) * step;
            for (; n > 0; n--)
            {
                if (n < 1 && _ps.Rand() >= n) break;
                float ground = _ps.GroundAt(j.Pos), a = _ps.Range(0, MathF.Tau);
                var way = new Vector3(MathF.Cos(a), 0, MathF.Sin(a));
                bool water = ground <= Water + 0.01f;
                ref var p = ref _ps.Emit();
                // half a puff above the ground: lower, the soft edges against the ground (High+) fade it away
                p.Pos = new Vector3(j.Pos.X, ground + j.Radius * 1.5f, j.Pos.Z) + way * j.Radius * 1.5f;
                p.Vel = way * _ps.Range(0.5f, 1.1f) * (0.5f + j.Speed) + new Vector3(0, 0.3f, 0);
                p.Life = _ps.Range(0.6f, 1.2f); p.Drag = 1.5f;
                p.Size0 = j.Radius * 2.4f; p.Size1 = j.Radius * 7f; // the emitter is a third of its pad
                p.Rot = a; p.RotVel = _ps.Range(-0.6f, 0.6f); p.Seed = _ps.Rand();
                float alpha = 0.2f + 0.35f * j.Speed;
                p.C0 = water ? new Vector4(0.85f, 0.93f, 1f, alpha * 0.55f) : new Vector4(0.80f, 0.72f, 0.58f, alpha);
                p.C1 = p.C0 with { W = 0 };
                p.Shape = PShape.Smoke; p.Blend = PBlend.Alpha;
            }
        }
    }
}
