using System.Numerics;
using Rts.Client.Rendering.Fx;
using Rts.Platform;
using Rts.Sim.Core;
using Rts.Sim.Snapshot;
using Rts.Sim.World;

namespace Rts.Client.Rendering;

/// <summary>
/// Weapons that use the effects of the owner's laboratory (<see cref="FxLibrary"/>, <c>data/effects/bindings.json</c>): the flash at the muzzle, the shot
/// on its way, the hit, the beam. Each asks here first; where nothing is bound, or with the switch off, the game's own recipe draws as before.
/// </summary>
public sealed partial class EffectsRenderer
{
    private struct Trailed { public Vector3 Pos; public float Way; public int Frame; }

    private readonly Dictionary<int, Trailed> _labTrails = new();
    private FxWeapon[]? _labWeapons;

    /// <summary>What a weapon is bound to; <see cref="FxWeapon.None"/> with the switch off.</summary>
    private FxWeapon LabOf(int bp, int weapon)
    {
        if (!FxLibrary.On || (uint)bp >= (uint)_ctx.Db.Count || (uint)weapon >= UnitStore.MaxWeapons) return FxWeapon.None;
        if (_labWeapons == null)
        {
            _labWeapons = new FxWeapon[_ctx.Db.Count * UnitStore.MaxWeapons];
            Array.Fill(_labWeapons, FxWeapon.None);
            for (int b = 0; b < _ctx.Db.Count; b++)
                for (int w = 0; w < Math.Min(_ctx.Db[b].Weapons.Length, UnitStore.MaxWeapons); w++)
                    _labWeapons[b * UnitStore.MaxWeapons + w] = FxLibrary.Current.Of(_ctx.Db[b].Weapons[w].ProjectileVisual, _ctx.Db[b].Weapons[w].Damage);
        }
        return _labWeapons[bp * UnitStore.MaxWeapons + weapon];
    }

    private Vector3 LabTint(int army) { Vector4 c = ArmyTint(army); return new Vector3(c.X, c.Y, c.Z); }

    /// <summary>A flash, a hit or an area hit of a weapon; false = not bound. Explosions and deaths by size alone: <see cref="ParticleSystem.Explosion"/>.</summary>
    private bool SpawnLab(in EffectEvent e, float size, SimSnapshot cur)
    {
        FxWeapon of = LabOf(e.BlueprintIndex, e.WeaponIndex);
        switch (e.Kind)
        {
            case EffectKind.MuzzleFlash when of.Muzzle >= 0:
                _ps.Burst(of.Muzzle, e.Pos, AimOf(cur, e.Source, e.WeaponIndex), size * of.MuzzleScale, LabTint(e.Army));
                return true;
            case EffectKind.Impact when of.Impact >= 0:
                _ps.Burst(of.Impact, e.Pos, Vector3.UnitY, size * of.ImpactScale, LabTint(e.Army));
                return true;
            // Only the weapon's own area hit: a wreck or a dying reactor names its blueprint too, never a weapon.
            case EffectKind.Explosion when of.Burst >= 0 && e.Size == _ctx.Db[e.BlueprintIndex].Weapons[e.WeaponIndex].DamageRadius:
                _ps.Burst(of.Burst, e.Pos, Vector3.UnitY, size, LabTint(e.Army));
                return true;
            default: return false;
        }
    }

    /// <summary>Where the barrel points, from the snapshot; up when the shooter is not known (a silo).</summary>
    private static Vector3 AimOf(SimSnapshot cur, UnitHandle source, int weapon)
    {
        if (source.Generation == 0 || (uint)weapon >= UnitStore.MaxWeapons || !cur.TryGetUnit(source.Index, source.Generation, out _)) return Vector3.UnitY;
        ref readonly WeaponView w = ref cur.WeaponOf(cur.SlotToView[source.Index], weapon);
        var (up, level) = MathF.SinCos(w.Pitch);
        var (z, x) = MathF.SinCos(w.Yaw);
        return new Vector3(x * level, up, z * level);
    }

    /// <summary>A shot on its way: its bodies in the projectile batch, its trail by the way flown, its light.</summary>
    private void DrawLabShot(int effect, int id, Vector3 pos, Vector3 dir, int army, FrameView fv, float zs, float tail)
    {
        FxLibrary library = FxLibrary.Current;
        FxEffect e = library.Effects[effect];
        Vector3 tint = LabTint(army);
        float t = Atmosphere.Time + (id & 63) * 0.37f;
        foreach (FxBody b in e.Bodies)
        {
            float size = b.Size * zs * Swing(b.Pulse, t);
            Colour col = Tinted(b.Color, b.Army, tint, 1);
            if (b.Streak) _proj.Streak(pos, dir, MathF.Min(b.Length * zs, tail), size, fv.CamPos, col, b.Shape, 0);
            else _proj.Billboard(pos, size, 0, fv.CamRight, fv.CamUp, col, b.Shape, 0);
        }
        foreach (FxLight l in e.Lights) Lights.AddFrame(pos, l.Radius, l.Color * Vector3.Lerp(Vector3.One, tint, l.Army));
        if (e.Particles.Length == 0) return;
        if (!_labTrails.TryGetValue(id, out Trailed last) || Vector3.DistanceSquared(last.Pos, pos) > 30f * 30f) last = new Trailed { Pos = pos };
        Vector3 step = pos - last.Pos;
        float flown = step.Length();
        for (int l = 0; l < e.Particles.Length && flown > 1e-4f; l++)
        {
            FxParticles layer = e.Particles[l];
            float spacing = layer.Detail ? layer.Spacing / _ps.Lod : layer.Spacing;
            var (first, count) = AlongTheWay(last.Way, flown, spacing);
            for (int k = 0; k < count; k++)
                _ps.Born(library.FirstLayer[effect] + l, layer, last.Pos + step * ((first + k * spacing) / flown), dir, 1, tint);
        }
        _labTrails[id] = new Trailed { Pos = pos, Way = last.Way + flown, Frame = _frame };
    }

    /// <summary>The marks every <paramref name="spacing"/> on a way of which <paramref name="before"/> is behind and <paramref name="now"/> is flown in this
    /// frame: how far the first lies in it, and how many there are (at most 24). So a trail is as dense at any frame rate.</summary>
    public static (float First, int Count) AlongTheWay(float before, float now, float spacing)
    {
        // Both ends are counted from the start of the way, so what one frame leaves out the next one takes: no mark is lost or made twice at a border.
        float behind = MathF.Floor(before / spacing);
        return ((behind + 1) * spacing - before, (int)Math.Min(24, MathF.Floor((before + now) / spacing) - behind));
    }

    /// <summary>A beam of the laboratory, in the widths its weapon's damage gives.</summary>
    private void DrawLabBeam(int effect, in WeaponBeam b, float fade, float zs, float t, FrameView fv, float dt)
    {
        FxLibrary library = FxLibrary.Current;
        FxEffect e = library.Effects[effect];
        Vector3 d = b.B - b.A, tint = new(b.Col.X, b.Col.Y, b.Col.Z);
        float len = d.Length(), w = MathF.Min(zs, 2f);
        if (len < 0.05f || fade <= 0 || !fv.SphereVisible((b.A + b.B) * 0.5f, len * 0.5f + 3f)) return;
        Vector3 dir = d / len, side = Vector3.Cross(dir, fv.CamPos - (b.A + b.B) * 0.5f);
        side = side.LengthSquared() > 1e-6f ? Vector3.Normalize(side) : Vector3.UnitX;
        foreach (FxStrip s in e.Strips)
        {
            float width = (s.OfGlow ? b.Glow : b.Core) * s.Width * w * Swing(s.Pulse, t);
            Colour col = Tinted(s.Color, s.Army, tint, fade);
            int n = s.Wobble > 0 ? BuildFxMath.RibbonSegments(len) : 1;
            Vector3 from = b.A;
            for (int k = 1; k <= n; k++)
            {
                Vector3 to = BuildFxMath.RibbonPoint(b.A, b.B, k, n, side, width * s.Wobble, t), way = to - from;
                float l = way.Length();
                if (l > 1e-4f)
                {
                    // A streak fades towards its tail: two, head against tail, are even.
                    _proj.Streak(to, way / l, l * 1.15f, width, fv.CamPos, col, PShape.Streak, 0);
                    _proj.Streak(from, -way / l, l * 1.15f, width, fv.CamPos, col, PShape.Streak, 0);
                }
                from = to;
            }
        }
        foreach (FxBody body in e.Bodies)
        {
            Vector3 at = body.AtMuzzle ? b.A : b.B;
            float size = body.Size * b.Glow * w * Swing(body.Pulse, t);
            Colour col = Tinted(body.Color, body.Army, tint, fade);
            if (body.Streak) _proj.Streak(at, dir, body.Length, size, fv.CamPos, col, body.Shape, 0);
            else _proj.Billboard(at, size, 0, fv.CamRight, fv.CamUp, col, body.Shape, 0);
        }
        foreach (FxLight l in e.Lights)
        {
            Vector3 c = l.Color * Vector3.Lerp(Vector3.One, tint, l.Army) * fade;
            Lights.AddFrame(b.A, l.Radius * (0.5f + b.Core) * 0.7f, c * 0.7f);
            Lights.AddFrame(b.B, l.Radius * (0.5f + b.Core), c);
        }
        for (int l = 0; l < e.Particles.Length; l++)
        {
            FxParticles layer = e.Particles[l];
            float due = layer.Rate * dt * (layer.Detail ? _ps.Lod : 1);
            for (int n = (int)due + (_ps.Rand() < due - (int)due ? 1 : 0); n > 0; n--) _ps.Born(library.FirstLayer[effect] + l, layer, b.B, dir, 1, tint);
        }
    }

    private static float Swing(Vector2 pulse, float t) => 1 + pulse.X * MathF.Sin(t * pulse.Y * MathF.Tau);

    private static Colour Tinted(Vector4 c, float army, Vector3 tint, float fade)
    {
        Vector3 rgb = new Vector3(c.X, c.Y, c.Z) * Vector3.Lerp(Vector3.One, tint, army);
        return ParticleSystem.ColourOf(new Vector4(rgb, c.W * fade));
    }

    private void ForgetLabTrails()
    {
        _stale.Clear();
        foreach (var (id, t) in _labTrails) if (t.Frame != _frame) _stale.Add(id);
        foreach (int id in _stale) _labTrails.Remove(id);
    }

    // ------------------------------------------------------------------ what the test scene plays (FxScene)

    internal void PlayBurst(int effect, Vector3 pos, Vector3 along, float size, int army) => _ps.Burst(effect, pos, along, size, LabTint(army));

    internal void PlayShot(int effect, int id, Vector3 pos, Vector3 dir, int army) => DrawLabShot(effect, id, pos, dir, army, FrameView.Current, 1, float.MaxValue);

    internal void PlayBeam(int effect, Vector3 from, Vector3 to, float dt, int army)
    {
        var (core, glow) = BuildFxMath.BeamWidths(60);
        DrawLabBeam(effect, new WeaponBeam { A = from, B = to, Core = core, Glow = glow, Col = ArmyTint(army) }, 1, 1, Atmosphere.Time, FrameView.Current, dt);
    }
}
