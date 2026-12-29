using System.Numerics;
using Rts.Sim.World;

namespace Rts.Client.Rendering;

/// <summary>
/// (V6) Weapon beams from the sim's <see cref="EffectKind.Beam"/> events (muzzle <c>Pos</c> → end <c>Pos2</c>; raised for
/// every instant shot and every pulse of a U1 <c>Beam</c> weapon, fog-filtered by either end), handled before any
/// culling (the Novax satellite is often off screen while its target is not). With <see cref="BuildFx.On"/>: every
/// beam is a layered ribbon (a wobbling tinted glow, a mid layer and a white-hot core; cyan for
/// <c>ProjectileVisual "beam"</c>, the army tint otherwise; widths from the weapon's damage,
/// <see cref="BuildFxMath.BeamWidths"/>), flares at both ends, a scorch where it meets the ground and a V7 light at
/// each end; the pulses of one continuous beam (same army, blueprint, weapon, muzzle within 3 u) refresh one beam
/// (<see cref="BuildFxMath.BeamLife"/>) so it reads as a single beam with sparks at its end. Off (Low): only
/// <c>"beam"</c> shots draw, each its own fading <see cref="DrawShotBeam"/> as before V6. At most
/// <see cref="BuildFxMath.MaxBeams"/> beams (the oldest makes room).
/// </summary>
public sealed partial class EffectsRenderer
{
    private struct WeaponBeam
    {
        public int Army, Bp, Weapon;
        public Vector3 A, B, Scorched;
        public float Age, Life, Core, Glow;
        public Vector4 Col;
        public bool Pulse, Fancy;
    }

    private readonly List<WeaponBeam> _wbeams = new();

    /// <summary>A Beam event: a new beam, or a pulse that re-aims the same weapon's live beam.</summary>
    private void SpawnBeam(in EffectEvent e)
    {
        bool fancy = BuildFx.On, pulse = e.Size > 0;
        bool cyan = VisualOf(e.BlueprintIndex, e.WeaponIndex) == "beam";
        if (!fancy && !cyan) return; // Low: as before V6, only "beam" shots draw a beam
        if (fancy && pulse)
            for (int i = 0; i < _wbeams.Count; i++)
            {
                var b = _wbeams[i];
                if (!b.Pulse || b.Bp != e.BlueprintIndex || b.Weapon != e.WeaponIndex || b.Army != e.Army || Vector3.DistanceSquared(b.A, e.Pos) > 9f) continue;
                b.A = e.Pos; b.B = e.Pos2; b.Age = 0; b.Life = BuildFxMath.BeamLife(e.Size);
                if (Vector3.DistanceSquared(b.Scorched, e.Pos2) > 2.5f) { BeamScorch(e.Pos2, b.Core); b.Scorched = e.Pos2; }
                _wbeams[i] = b;
                return;
            }
        float dmg = 10f;
        if ((uint)e.BlueprintIndex < (uint)_ctx.Db.Count && (uint)e.WeaponIndex < (uint)_ctx.Db[e.BlueprintIndex].Weapons.Length)
            dmg = _ctx.Db[e.BlueprintIndex].Weapons[e.WeaponIndex].Damage;
        var (core, glow) = BuildFxMath.BeamWidths(dmg);
        var nb = new WeaponBeam
        {
            Army = e.Army, Bp = e.BlueprintIndex, Weapon = e.WeaponIndex, A = e.Pos, B = e.Pos2, Scorched = e.Pos2,
            Life = fancy ? BuildFxMath.BeamLife(e.Size) : BuildFxMath.ShotSeconds, Core = core, Glow = glow,
            Col = cyan ? ShotGlow : ArmyTint(e.Army), Pulse = pulse, Fancy = fancy,
        };
        if (fancy) BeamScorch(e.Pos2, core);
        if (_wbeams.Count >= BuildFxMath.MaxBeams) _wbeams.RemoveAt(0);
        _wbeams.Add(nb);
    }

    private void BeamScorch(Vector3 end, float core)
    {
        if (end.Y - _ps.GroundAt(end) < 1.2f && FrameView.Current.SphereVisible(end, 4f)) _ps.Scorch(end, 1.2f + 5f * core);
    }

    /// <summary>Ages and draws the weapon beams (in the additive projectile batch).</summary>
    private void BeamWeaponsFrame(float dt, FrameView fv)
    {
        float zs = Math.Clamp(Atmosphere.CameraDistance / 90f, 1f, 3f), t = Atmosphere.Time;
        for (int i = _wbeams.Count - 1; i >= 0; i--)
        {
            var b = _wbeams[i];
            b.Age += dt;
            if (b.Age >= b.Life) { _wbeams.RemoveAt(i); continue; }
            _wbeams[i] = b;
            if (!b.Fancy) { DrawShotBeam(b.A, b.B, 1f - b.Age / b.Life, zs, fv); continue; }
            float fade = BuildFxMath.BeamFade(b.Age, b.Life, b.Pulse);
            int lab = LabOf(b.Bp, b.Weapon).Beam; // the owner's laboratory (EffectsRenderer.Lab.cs)
            if (lab >= 0) DrawLabBeam(lab, in b, fade, zs, t + i * 0.37f, fv, dt);
            else DrawLayeredBeam(in b, fade, zs, t + i * 0.37f, fv, dt);
        }
    }

    /// <summary>One weapon beam: glow ribbon (segments with a small wobble), mid layer, core, end flares, a light at
    /// each end, sparks at the end of a continuous beam.</summary>
    private void DrawLayeredBeam(in WeaponBeam b, float fade, float zs, float t, FrameView fv, float dt)
    {
        var d = b.B - b.A;
        float len = d.Length();
        if (len < 0.05f || fade <= 0 || !fv.SphereVisible((b.A + b.B) * 0.5f, len * 0.5f + 3f)) return;
        var dir = d / len;
        var side = Vector3.Cross(dir, fv.CamPos - (b.A + b.B) * 0.5f);
        side = side.LengthSquared() > 1e-6f ? Vector3.Normalize(side) : Vector3.UnitX;
        float w = MathF.Min(zs, 2f), flick = 0.88f + 0.12f * MathF.Sin(t * 41f);
        var glow = ToColor(b.Col with { W = 0.42f * fade * flick });
        var mid = ToColor(Vector4.Lerp(b.Col, Vector4.One, 0.35f) with { W = 0.6f * fade });
        var core = ToColor(new Vector4(1f, 0.97f, 0.94f, 0.95f * fade));
        int n = BuildFxMath.RibbonSegments(len);
        var p0 = b.A;
        for (int k = 1; k <= n; k++)
        {
            var p1 = BuildFxMath.RibbonPoint(b.A, b.B, k, n, side, b.Glow * 0.18f * w, t);
            var sd = p1 - p0;
            float sl = sd.Length();
            if (sl > 1e-4f)
            {
                sd /= sl;
                _proj.Streak(p1, sd, sl * 1.15f, b.Glow * w, fv.CamPos, glow, PShape.Streak, 0);
                _proj.Streak(p0, -sd, sl * 1.15f, b.Glow * w, fv.CamPos, glow, PShape.Streak, 0);
            }
            p0 = p1;
        }
        _proj.Streak(b.B, dir, len, b.Core * 2.2f * w, fv.CamPos, mid, PShape.Streak, 0);
        _proj.Streak(b.A, -dir, len, b.Core * 2.2f * w, fv.CamPos, mid, PShape.Streak, 0);
        _proj.Streak(b.B, dir, len, b.Core * w, fv.CamPos, core, PShape.Streak, 0);
        _proj.Streak(b.A, -dir, len, b.Core * w, fv.CamPos, core, PShape.Streak, 0);
        if (b.Pulse) // energy running down a continuous beam
            for (int k = 0; k < 3; k++)
            {
                float f = TpFrac(t * 2.2f + k / 3f);
                _proj.Billboard(b.A + d * f, b.Glow * 1.1f * w, 0, fv.CamRight, fv.CamUp, ToColor(b.Col with { W = 0.5f * fade }), PShape.Glow, 0);
            }
        _proj.Billboard(b.B, b.Glow * (2.4f + 0.4f * flick) * w, 0, fv.CamRight, fv.CamUp, ToColor(Vector4.Lerp(b.Col, Vector4.One, 0.5f) with { W = 0.85f * fade }), PShape.Glow, 0);
        _proj.Billboard(b.A, b.Glow * 1.4f * w, 0, fv.CamRight, fv.CamUp, ToColor(Vector4.Lerp(b.Col, Vector4.One, 0.6f) with { W = 0.8f * fade }), PShape.Glow, 0);
        var lc = new Vector3(b.Col.X, b.Col.Y, b.Col.Z) * (1.4f * fade);
        Lights.AddFrame(b.A, 3f + 10f * b.Core, lc * 0.7f); // (V7) both ends light their surroundings
        Lights.AddFrame(b.B, 4f + 14f * b.Core, lc);
        if (b.Pulse && _ps.Range(0f, 1f) < dt * 18f) _ps.Sparks(b.B, 2, 4f, Vector4.Lerp(b.Col, Vector4.One, 0.4f), 0.35f, 0.08f, 6f);
    }
}
