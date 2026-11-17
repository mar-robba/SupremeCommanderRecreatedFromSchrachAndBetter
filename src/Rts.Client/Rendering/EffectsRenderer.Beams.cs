using System.Numerics;
using Rts.Sim.Snapshot;
using Rts.Sim.World;

namespace Rts.Client.Rendering;

/// <summary>
/// (12b-2) Work and weapon beams, quads into the additive projectile batch, no per-frame allocations.
/// Engineering stations, from <see cref="SimSnapshot.StationJobs"/> (fog-filtered by the sim): the Cybran Hive draws
/// one beam per tier from the arm tips of its model closest to the work point (tips of <c>UnitModels.CyFaHive</c>);
/// the UEF Kennel's drones (<see cref="StationDrones"/>, meshes in <c>UnitRenderer.Drones.cs</c>) draw a short beam
/// each while they circle the job, and a thruster glow while they fly. Colour by <see cref="BuilderMode"/>: build /
/// assist / upgrade = Hive red or Kennel gold, repair = green, reclaim = violet.
/// Instant beam weapons (<c>ProjectileVisual "beam"</c>, the Novax satellite): <see cref="NoteBeamShot"/> keeps the
/// last MuzzleFlash of each (army, blueprint, weapon) and pairs it with the shot's Impact / Explosion (same key) or
/// ShieldHit (same blueprint and weapon: that event carries the shield's army); the beam then shows for
/// <see cref="ShotBeamSeconds"/>, a white core in a cyan glow, fading.
/// </summary>
public sealed partial class EffectsRenderer
{
    private const float ShotBeamSeconds = 0.35f;
    private StationDrones? _drones;
    private readonly List<(int army, int bp, int weapon, Vector3 pos)> _beamMuzzles = new();
    private readonly List<(Vector3 from, Vector3 to, float age)> _shotBeams = new();
    private readonly Vector3[] _hiveTips = new Vector3[9];
    private readonly float[] _hiveDist = new float[9];

    private static readonly Vector4 KennelBuild = new(1f, 0.82f, 0.3f, 1), HiveBuild = new(1f, 0.22f, 0.15f, 1);
    private static readonly Vector4 RepairCol = new(0.45f, 1f, 0.5f, 1), ReclaimCol = new(0.75f, 0.45f, 1f, 1);
    private static readonly Vector4 ShotGlow = new(0.35f, 0.8f, 1f, 1);

    /// <summary>Kennel drone flight state, shared with the unit renderer (GameSession passes it on).</summary>
    public StationDrones Drones => _drones ??= new StationDrones(_ctx.Db, _ctx.Terrain);

    private static Vector4 WorkColor(BuilderMode mode, bool hive) => mode switch
    {
        BuilderMode.Repair => RepairCol,
        BuilderMode.Reclaim => ReclaimCol,
        _ => hive ? HiveBuild : KennelBuild,
    };

    /// <summary>Remembers the muzzle of an instant beam weapon and turns its hit into a beam; called for every event
    /// before any culling (the satellite is often off screen while its target is not).</summary>
    private void NoteBeamShot(in EffectEvent e)
    {
        if (e.Kind is not (EffectKind.MuzzleFlash or EffectKind.Impact or EffectKind.Explosion or EffectKind.ShieldHit)) return;
        if (VisualOf(e.BlueprintIndex, e.WeaponIndex) != "beam") return;
        if (e.Kind == EffectKind.MuzzleFlash)
        {
            for (int i = 0; i < _beamMuzzles.Count; i++)
                if (_beamMuzzles[i].army == e.Army && _beamMuzzles[i].bp == e.BlueprintIndex && _beamMuzzles[i].weapon == e.WeaponIndex)
                { _beamMuzzles.RemoveAt(i); break; }
            if (_beamMuzzles.Count >= 32) _beamMuzzles.RemoveAt(0);
            _beamMuzzles.Add((e.Army, e.BlueprintIndex, e.WeaponIndex, e.Pos));
            return;
        }
        bool shield = e.Kind == EffectKind.ShieldHit;
        for (int i = _beamMuzzles.Count - 1; i >= 0; i--)
        {
            var m = _beamMuzzles[i];
            if (m.bp != e.BlueprintIndex || m.weapon != e.WeaponIndex || (!shield && m.army != e.Army)) continue;
            _beamMuzzles.RemoveAt(i);
            if (_shotBeams.Count < 256) _shotBeams.Add((m.pos, e.Pos, 0f));
            return;
        }
    }

    private void BeamsFrame(float dt, SimSnapshot cur, SimSnapshot? prev, float alpha, FrameView fv)
    {
        float zs = Math.Clamp(Atmosphere.CameraDistance / 90f, 1f, 3f);
        float t = Atmosphere.Time;
        for (int i = 0; i < cur.StationJobCount; i++)
        {
            ref var j = ref cur.StationJobs[i];
            if (!cur.TryGetUnit(j.Unit, j.Gen, out var v)) continue;
            var (kind, tier) = Drones.KindOf(v.Bp);
            if (kind != StationDrones.Kind.Hive) continue;
            var (pos, h) = UnitRenderer.Interpolate(v, prev, alpha);
            if (!fv.SphereVisible((pos + j.To) * 0.5f, Vector3.Distance(pos, j.To) * 0.5f + 3f)) continue;
            int n = HiveTips(pos, h, _ctx.Db[v.Bp].Visual.Size, tier);
            for (int k = 0; k < n; k++) _hiveDist[k] = Vector3.DistanceSquared(_hiveTips[k], j.To);
            var col = WorkColor(j.Mode, true);
            for (int b = 0; b < tier; b++) // the `tier` tips closest to the job
            {
                int best = 0;
                for (int k = 1; k < n; k++) if (_hiveDist[k] < _hiveDist[best]) best = k;
                _hiveDist[best] = float.MaxValue;
                DrawWorkBeam(_hiveTips[best], j.To, col, 0.11f * zs, t + b * 0.31f + v.Index * 0.17f, fv);
            }
        }

        Drones.Update(cur, prev, alpha);
        for (int i = 0; i < Drones.List.Count; i++)
        {
            var d = Drones.List[i];
            if (!d.Flying || !fv.SphereVisible(d.Pos, 6f)) continue;
            var col = WorkColor(d.Mode, false);
            float flick = 0.8f + 0.2f * MathF.Sin(t * 31f + i * 1.7f);
            _proj.Billboard(d.Pos - new Vector3(0, 0.02f, 0), 0.5f * zs, 0, fv.CamRight, fv.CamUp, ToColor(new Vector4(0.55f, 0.8f, 1f, 0.55f * flick)), PShape.Glow, 0);
            if (d.Working) DrawWorkBeam(d.Pos + new Vector3(0, -0.01f, 0), d.Job, col, 0.09f * zs, t + i * 0.43f, fv);
        }

        for (int i = _shotBeams.Count - 1; i >= 0; i--)
        {
            var s = _shotBeams[i];
            s.age += dt;
            if (s.age >= ShotBeamSeconds) { _shotBeams.RemoveAt(i); continue; }
            _shotBeams[i] = s;
            DrawShotBeam(s.from, s.to, 1f - s.age / ShotBeamSeconds, zs, fv);
        }
    }

    /// <summary>World positions of the Hive's arm tips (3 per tier ring), the red lights of <c>UnitModels.CyFaHive</c>.</summary>
    private int HiveTips(Vector3 pos, float heading, Vector3 size, int tier)
    {
        float w = size.X, h = size.Y, l = size.Z;
        float bodyTop = 0.04f * h + 0.3f * MathF.Min(w, l), top = 0.82f * h, span = top - 0.08f * h - bodyTop;
        int n = 0;
        for (int k = 0; k < tier && k < 3; k++)
        {
            float yk = bodyTop + span * (k + 0.45f) / (tier + 0.1f), reach = (0.46f - 0.05f * k) * w;
            for (int a = 0; a < 3; a++)
            {
                float ang = (k * 60f + a * 120f + 30f) * MathF.PI / 180f;
                _hiveTips[n++] = StationDrones.Local(pos, heading, new Vector3(MathF.Cos(ang) * reach, yk - 0.01f * h, MathF.Sin(ang) * reach));
            }
        }
        return n;
    }

    /// <summary>A nanolathe beam a→b: glow + core (two opposite streaks each, so the brightness is even along it),
    /// two sparks running toward b, glows at both ends.</summary>
    private void DrawWorkBeam(Vector3 a, Vector3 b, Vector4 col, float width, float t, FrameView fv)
    {
        var d = b - a;
        float len = d.Length();
        if (len < 0.05f) return;
        var dir = d / len;
        float flick = 0.85f + 0.15f * MathF.Sin(t * 23f);
        var glow = ToColor(col with { W = 0.32f * flick });
        var core = ToColor(Vector4.Lerp(col, Vector4.One, 0.55f) with { W = 0.85f * flick });
        _proj.Streak(b, dir, len, width * 4f, fv.CamPos, glow, PShape.Streak, 0);
        _proj.Streak(a, -dir, len, width * 4f, fv.CamPos, glow, PShape.Streak, 0);
        _proj.Streak(b, dir, len, width, fv.CamPos, core, PShape.Streak, 0);
        _proj.Streak(a, -dir, len, width, fv.CamPos, core, PShape.Streak, 0);
        for (int k = 0; k < 2; k++)
        {
            float f = TpFrac(t * 1.4f + k * 0.5f);
            _proj.Billboard(a + d * f, width * 5f, 0, fv.CamRight, fv.CamUp, ToColor(col with { W = 0.7f * MathF.Sin(MathF.PI * f) }), PShape.Glow, 0);
        }
        _proj.Billboard(b, width * (9f + 2f * flick), 0, fv.CamRight, fv.CamUp, ToColor(col with { W = 0.6f }), PShape.Glow, 0);
        _proj.Billboard(a, width * 5f, 0, fv.CamRight, fv.CamUp, ToColor(col with { W = 0.7f }), PShape.Glow, 0);
    }

    /// <summary>An instant weapon beam (fade 1 → 0): a cyan glow and a white core, a flare at the muzzle and the hit.</summary>
    private void DrawShotBeam(Vector3 a, Vector3 b, float fade, float zs, FrameView fv)
    {
        var d = b - a;
        float len = d.Length();
        if (len < 0.05f || !fv.SphereVisible((a + b) * 0.5f, len * 0.5f + 2f)) return;
        var dir = d / len;
        float f = MathF.Min(1f, fade * 1.6f), wide = 0.6f + 0.4f * fade; // full for the first ~40%, then fading
        var glow = ToColor(ShotGlow with { W = 0.45f * f });
        var core = ToColor(new Vector4(0.92f, 0.98f, 1f, 0.95f * f));
        _proj.Streak(b, dir, len, 1.3f * zs * wide, fv.CamPos, glow, PShape.Streak, 0);
        _proj.Streak(a, -dir, len, 1.3f * zs * wide, fv.CamPos, glow, PShape.Streak, 0);
        _proj.Streak(b, dir, len, 0.32f * zs * wide, fv.CamPos, core, PShape.Streak, 0);
        _proj.Streak(a, -dir, len, 0.32f * zs * wide, fv.CamPos, core, PShape.Streak, 0);
        _proj.Billboard(b, 2.6f * zs * wide, 0, fv.CamRight, fv.CamUp, ToColor(ShotGlow with { W = 0.8f * f }), PShape.Glow, 0);
        _proj.Billboard(a, 1.6f * zs * wide, 0, fv.CamRight, fv.CamUp, ToColor(new Vector4(0.9f, 0.97f, 1f, 0.7f * f)), PShape.Glow, 0);
    }
}
