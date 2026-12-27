using System.Numerics;
using Raylib_cs;
using Rts.Platform;
using Rts.Sim.Data;
using Rts.Sim.Snapshot;
using Rts.Sim.World;

namespace Rts.Client.Rendering;

/// <summary>
/// Projectiles (from snapshots, interpolated as pos - vel * (1 - alpha) * tick so they stay in sync with the
/// one-tick-behind unit interpolation) and particle effects for sim EffectEvents.
/// Debug: F9 toggles a client-side fake battle (fake projectiles/impacts/deaths/build effects, also via CLI
/// --fxtest), F10 spawns a big explosion under the cursor, Shift+F10 a nuke (gated by <see cref="DebugKeysEnabled"/>).
/// Nuke detonations: <see cref="NukeFx"/> (+ <see cref="DrawOverlay"/> for the screen flash).
/// </summary>
public sealed partial class EffectsRenderer : IDisposable
{
    private const float TickSeconds = 1f / SimWorld.TicksPerSecond;
    private readonly GameContext _ctx;
    private readonly ParticleSystem _ps;
    private readonly DamageFx _damage;
    private readonly Ribbons _ribbons; // (V7) missile ribbons, aircraft contrails
    private readonly NukeFx _nuke;
    private readonly EffectQuads _proj;
    private readonly Dictionary<int, (Vector3 pos, int frame)> _trails = new();
    private readonly List<int> _stale = new();
    private readonly List<FakeProjectile> _fake = new();
    private int _frame;
    private SimSnapshot? _cur; // the snapshot of the frame that is collected
    private float _fakeTimer, _fakeEventTimer;
    private int _fakeId = -1;

    public bool FakeBattle;
    /// <summary>F9/F10 debug keys (the sandbox uses those keys and turns this off).</summary>
    public static bool DebugKeysEnabled = true;
    public int ParticleCount => _ps.Count;
    /// <summary>The particle pool (other renderers may emit into it, e.g. smoking wrecks).</summary>
    public ParticleSystem Particles => _ps;
    public int ProjectileCount { get; private set; }

    private struct FakeProjectile
    {
        public int Id;
        public Vector3 Pos, Vel;
        public float Time, Gravity;
        public int Army, Bp;
        public string Visual;
    }

    public EffectsRenderer(GameContext ctx, bool fakeBattle = false)
    {
        _ctx = ctx;
        _ps = new ParticleSystem(ctx.Terrain);
        _damage = new DamageFx(_ps, ctx.Db); // (V7) damage states
        _ribbons = new Ribbons(_ps, ctx.Db);
        _nuke = new NukeFx(_ps, ctx.Terrain);
        _proj = EffectQuads.Make(addsLight: true);
        FakeBattle = fakeBattle;
        Lights.Clear(); // (V7) a new session starts without lights
        Lights.Terrain = ctx.Terrain;
        Lights.MapSize = new Vector2(ctx.Terrain.Width, ctx.Terrain.Height);
    }

    /// <summary>Frame time scaled by the game speed (0 while paused) for game-time animations.</summary>
    public static float GameDt(GameContext ctx, float dt) => ctx.Runner.Paused ? 0f : dt * ctx.Runner.Speed;

    private Vector4 ArmyTint(int army, float boost = 1.3f)
    {
        var c = (uint)army < (uint)_ctx.ArmyColors.Length ? _ctx.ArmyColors[army] : Colour.White;
        return new Vector4(MathF.Min(1, c.R / 255f * boost + 0.25f), MathF.Min(1, c.G / 255f * boost + 0.25f), MathF.Min(1, c.B / 255f * boost + 0.25f), 1);
    }

    private string VisualOf(int bp, int weapon)
    {
        if ((uint)bp >= (uint)_ctx.Db.All.Count) return "shell";
        var ws = _ctx.Db[bp].Weapons;
        return (uint)weapon < (uint)ws.Length ? ws[weapon].ProjectileVisual : "shell";
    }

    /// <summary>Spawns the particle recipe for a sim effect event.</summary>
    public void Spawn(in EffectEvent e)
    {
        if (e.Kind == EffectKind.Beam) { SpawnBeam(in e); return; } // (V6) weapon beams, before culling (EffectsRenderer.Beam.cs)
        if (e.Kind == EffectKind.Nuke) { NukeLight(in e); SpawnNuke(in e); return; } // NukeFx, commander blasts too (EffectsRenderer.Overcharge.cs)
        if (SpawnStrategic(in e)) return; // EffectsRenderer.Strategic.cs
        if (SpawnOvercharge(in e)) return; // EffectsRenderer.Overcharge.cs
        if (SpawnTeleport(in e)) return; // EffectsRenderer.Teleport.cs
        if (SpawnAnimatedDeath(in e)) return; // (9b) falling aircraft: EffectsRenderer.Death.cs
        float size = MathF.Max(0.3f, e.Size);
        var fv = FrameView.Current;
        if (!fv.SphereVisible(e.Pos, size * 6 + 4)) { if (e.Kind != EffectKind.UnitDeath) return; }
        if (SpawnNaval(e, size)) return; // torpedoes, torpedo defense, ships/subs dying on water (EffectsRenderer.Naval.cs)
        if (SpawnLab(in e, size, _cur!)) return; // the effects of the owner's laboratory (EffectsRenderer.Lab.cs)
        switch (e.Kind)
        {
            case EffectKind.MuzzleFlash:
            {
                var vis = (uint)e.BlueprintIndex < (uint)_ctx.Db.All.Count && _ctx.Db[e.BlueprintIndex].Weapons.Length > 0 ? _ctx.Db[e.BlueprintIndex].Weapons[0].ProjectileVisual : "shell";
                _ps.MuzzleFlash(e.Pos, MathF.Min(size, 2f), vis is "laser" or "beam" ? ArmyTint(e.Army) : new Vector4(1f, 0.75f, 0.35f, 1));
                break;
            }
            case EffectKind.Impact: _ps.Impact(e.Pos, MathF.Min(size, 3f), new Vector4(1f, 0.7f, 0.35f, 1)); break;
            case EffectKind.Explosion: _ps.Explosion(e.Pos, size, e.Pos.Y - _ps.GroundAt(e.Pos) < 1.5f); break;
            case EffectKind.UnitDeath:
            {
                bool air = (uint)e.BlueprintIndex < (uint)_ctx.Db.All.Count && _ctx.Db[e.BlueprintIndex].Movement.Layer is MotionLayer.Air or MotionLayer.Orbital;
                _ps.UnitDeath(e.Pos, size, air);
                break;
            }
            case EffectKind.BuildStarted: _ps.BuildStarted(e.Pos, size); break;
            case EffectKind.BuildComplete or EffectKind.Captured: _ps.BuildComplete(e.Pos, size); break; // captured: changes colour
            case EffectKind.Reclaim: _ps.Reclaim(e.Pos, size); break;
        }
    }

    /// <summary>Advances the effects and fills their lists for this frame; nothing reaches the card here. Both paths call it once a
    /// frame before anything reads <see cref="Lights"/> or the clock of water and clouds. dt is the real frame time; particles
    /// advance in game time (frozen while paused, faster at 2x).</summary>
    public void Collect(float dt, SimSnapshot cur, SimSnapshot? prev, float alpha, List<EffectEvent> newEffects)
    {
        dt = GameDt(_ctx, dt);
        _frame++;
        _cur = cur;
        var poses = _ctx.Snapshots.Poses!;
        var fv = Gfx.Vulkan ? FrameView.Current : FrameView.Capture();
        _ps.Lod = Math.Clamp(110f / MathF.Max(1f, Atmosphere.CameraDistance), 0.3f, 1f) * (_ps.Count > ParticleSystem.Capacity * 0.7f ? 0.4f : 1f) * ParticleSystem.Quality;
        HandleDebugKeys();
        Deaths.Sync(); // (9b) match this snapshot's deaths before spawning them: EffectsRenderer.Death.cs
        BeginShots(cur); // shots leave the barrel tip: EffectsRenderer.Muzzle.cs
        foreach (var e in newEffects) Spawn(AtMuzzle(e, cur));
        UpdateDeaths(dt);
        if (FakeBattle) UpdateFakeBattle(dt, cur);
        _damage.Update(dt, poses, cur, alpha, fv); // (V7) smoke / fire of damaged units

        FrameProfiler.Sub("fx:spawn");
        _ps.Update(dt);
        _nuke.Update(dt);
        Lights.Update(dt); // (V7) timed lights fade in game time
        FrameProfiler.Sub("fx:update");
        _proj.Begin();
        BeginNaval(dt, cur.Tick, prev != null ? alpha : 1f);
        ProjectileCount = 0;

        // Real projectiles from the snapshot.
        for (int i = 0; i < cur.ProjectileCount; i++)
        {
            ref var pv = ref cur.Projectiles[i];
            var pos = ShotPos(in pv, cur, alpha, out float tail); // held at the barrel tip in its first tick, then fading onto the sim path
            if ((pv.Flags & ProjectileFlags.Overcharge) != 0) { DrawOverchargeProjectile(pv.Id, pos, pv.Vel, pv.Army, fv); continue; }
            DrawProjectile(pv.Id, pos, pv.Vel, VisualOf(pv.SourceBp, pv.WeaponIndex), pv.Army, fv, dt, tail, LabOf(pv.SourceBp, pv.WeaponIndex).Shot);
        }
        EndShots();
        // Client-side fake projectiles (debug).
        foreach (var f in _fake) DrawProjectile(f.Id, f.Pos, f.Vel, f.Visual, f.Army, fv, dt, float.MaxValue, LabOf(f.Bp, 0).Shot);
        FxScene.Frame(this, _ctx, dt); // --scene effects
        TeleportFrame(dt, poses, cur, alpha, fv); // Personal Teleporter charge (EffectsRenderer.Teleport.cs)
        BeamsFrame(dt, poses, cur, alpha, fv); // (12b-2) station work beams, Kennel drones, weapon beams (EffectsRenderer.Beams.cs)
        FatboyFrame(dt, poses, cur, prev, alpha, fv); // (owner session) Fatboy build beams and stack smoke (EffectsRenderer.Fatboy.cs)
        BuildFrame(dt, poses, cur, alpha, fv); // (V6) build / reclaim / capture beams, nanite streams (EffectsRenderer.Build.cs)
        BeamWeaponsFrame(dt, fv); // (V6) weapon beams (EffectsRenderer.Beam.cs)

        // Forget trails of projectiles that disappeared.
        _stale.Clear();
        foreach (var (id, t) in _trails) if (t.frame != _frame) _stale.Add(id);
        foreach (var id in _stale) _trails.Remove(id);
        ForgetLabTrails();
        FrameProfiler.Sub("fx:proj");

        _ps.Additive.Begin();
        _ps.Alpha.Begin();
        _ps.Decals.Begin();
        _ps.Build(fv);
        _ribbons.Frame(dt, poses, cur, prev, alpha, fv); // (V7) ribbon trails into the alpha batch
        FrameProfiler.Sub("fx:build");
        CadFrame(prev == null ? cur.Tick : prev.Tick + alpha * (cur.Tick - prev.Tick), fv); // (track C, C4) thrusters of the CAD models (EffectsRenderer.Cad.cs)
        NavalFrame(dt, cur, prev, alpha, fv); // wakes + underwater particles (EffectsRenderer.Naval.cs)
        _nuke.Build(fv);
        if (Gfx.Vulkan) Scene.StatusRows.Collect((Scene.EffectRows)_ps.Alpha, (Scene.EffectRows)_ps.Additive, poses, cur, alpha, _ctx.Db, fv); // (R5) OpenGL: UnitRenderer.DrawStatus
        FrameProfiler.Sub("fx:naval");
    }

    /// <summary>Vulkan: gives what <see cref="Collect"/> has filled to the frame that is recorded next.</summary>
    public void Upload(Scene.EffectsDraw to) => to.Upload([(Scene.EffectRows)_ps.Decals, (Scene.EffectRows)_uwAlpha, (Scene.EffectRows)_ps.Alpha],
        [(Scene.EffectRows)_ps.Additive, (Scene.EffectRows)_uwAdd, (Scene.EffectRows)_proj]);

    /// <summary>OpenGL: draws what <see cref="Collect"/> has filled. Call inside Draw3D.Begin / End after opaque geometry/water.</summary>
    public void Draw()
    {
        var fv = FrameView.Current;
        Lights.CaptureDepth(); // (V7) soft particles: the scene depth so far, readable by the particle shader
        var sp = Shaders.Particle;
        sp.Set("time", Atmosphere.Time);
        sp.Set("emissive", PostFx.EmissiveNow);
        Lights.ApplyParticles(sp, fv); // (V7) lit smoke, soft edges
        Rlgl.DrawRenderBatchActive();
        Rlgl.DisableBackfaceCulling();
        Rlgl.DisableDepthMask();
        Draw2D.BeginBlend(Blend.Alpha);
        ParticleInstances.BindShader(fv);
        _ps.InstDecals.Draw();
        ((QuadBatch)_ps.Decals).Draw();
        ((QuadBatch)_uwAlpha).Draw();
        ParticleInstances.BindShader(fv);
        _ps.InstAlpha.Draw();
        ((QuadBatch)_ps.Alpha).Draw();
        Draw2D.EndBlend();
        Draw2D.BeginBlend(Blend.Additive);
        ParticleInstances.BindShader(fv);
        _ps.InstAdditive.Draw();
        ((QuadBatch)_ps.Additive).Draw();
        ((QuadBatch)_uwAdd).Draw();
        ((QuadBatch)_proj).Draw();
        Draw2D.EndBlend();
        Rlgl.DisableShader();
        Rlgl.EnableDepthMask();
        Rlgl.EnableBackfaceCulling();
    }

    /// <param name="tail">Longest streak behind the shot (a fresh shot at the barrel tip: EffectsRenderer.Muzzle.cs).</param>
    /// <param name="lab">The laboratory's effect that draws it instead (-1 = none).</param>
    private void DrawProjectile(int id, Vector3 pos, Vector3 vel, string visual, int army, FrameView fv, float dt, float tail, int lab)
    {
        float speed = vel.Length();
        var dir = speed > 1e-3f ? vel / speed : Vector3.UnitY;
        if (!fv.SphereVisible(pos, 3f)) return;
        ProjectileCount++;
        var cam = fv.CamPos;
        // Keep projectiles visible when zoomed out.
        float zs = Math.Clamp(Atmosphere.CameraDistance / 90f, 1f, 3f);
        if (lab >= 0)
        {
            DrawLabShot(lab, id, pos, dir, army, fv, zs, tail);
            if (visual == "missile") _ribbons.Missile(id, pos);
            return;
        }
        switch (visual)
        {
            case "laser":
            {
                var tint = ArmyTint(army, 1.5f);
                var col = new Colour((byte)(tint.X * 255), (byte)(tint.Y * 255), (byte)(tint.Z * 255), (byte)255);
                _proj.Streak(pos, dir, MathF.Min(2.6f * zs, tail), 0.32f * zs, cam, col, PShape.Streak, 0);
                _proj.Streak(pos, dir, MathF.Min(2.2f * zs, tail), 0.1f * zs, cam, new Colour(255, 255, 255, 230), PShape.Streak, 0);
                Lights.AddFrame(pos, 4f, new Vector3(tint.X, tint.Y, tint.Z) * 0.9f); // (V7)
                break;
            }
            case "missile":
            {
                _proj.Billboard(pos, 0.7f * zs, 0, fv.CamRight, fv.CamUp, new Colour(255, 220, 150, 255), PShape.Glow, 0);
                _proj.Streak(pos, dir, MathF.Min(0.6f * zs, tail), 0.12f * zs, cam, new Colour(200, 200, 210, 200), PShape.Streak, 0);
                Trail(id, pos, 0.3f, new Vector4(0.72f, 0.72f, 0.72f, 0.3f), 0.2f, 0.75f);
                _ribbons.Missile(id, pos); // (V7) ribbon trail
                Lights.AddFrame(pos, 4f, new Vector3(1.2f, 0.8f, 0.45f)); // (V7) the motor
                break;
            }
            case "flak":
                _proj.Billboard(pos, 0.45f * zs, 0, fv.CamRight, fv.CamUp, new Colour(255, 170, 80, 255), PShape.Glow, 0);
                break;
            case "torpedo": DrawTorpedo(id, pos, dir, fv); break;
            case "bomb":
                _proj.Streak(pos, dir, 0.5f * zs, 0.22f * zs, cam, new Colour(255, 120, 60, 160), PShape.Streak, 0);
                _proj.Billboard(pos, 0.3f * zs, 0, fv.CamRight, fv.CamUp, new Colour(255, 80, 40, 255), PShape.Glow, 0);
                break;
            case "tactical" or "nuke" or "interceptor" or "antinuke":
                DrawStrategicProjectile(id, pos, dir, visual, fv, zs); // EffectsRenderer.Strategic.cs
                break;
            default: // shell (ballistic shells get a faint trail)
            {
                _proj.Streak(pos, dir, MathF.Min(1.3f * zs, tail), 0.26f * zs, cam, new Colour(255, 205, 120, 255), PShape.Streak, 0);
                _proj.Billboard(pos, 0.55f * zs, 0, fv.CamRight, fv.CamUp, new Colour(255, 180, 90, 200), PShape.Glow, 0);
                Lights.AddFrame(pos, 2.6f, new Vector3(0.9f, 0.6f, 0.3f)); // (V7) hot shell / plasma bolt
                if (MathF.Abs(dir.Y) > 0.35f) Trail(id, pos, 0.7f, new Vector4(0.6f, 0.58f, 0.55f, 0.12f), 0.18f, 0.45f);
                break;
            }
        }
    }

    /// <summary>Emits smoke puffs along the path travelled since last frame.</summary>
    private void Trail(int id, Vector3 pos, float spacing, Vector4 color, float size, float life)
    {
        if (_trails.TryGetValue(id, out var last))
        {
            var d = pos - last.pos;
            float len = d.Length();
            if (len > 30f) { _trails[id] = (pos, _frame); return; }
            int n = Math.Min(20, (int)(len / spacing));
            if (n == 0) { _trails[id] = (last.pos, _frame); return; }
            for (int k = 1; k <= n; k++)
            {
                ref var p = ref _ps.Emit();
                p.Pos = last.pos + d * (k / (float)n);
                p.Vel = new Vector3(_ps.Range(-0.15f, 0.15f), _ps.Range(0.1f, 0.4f), _ps.Range(-0.15f, 0.15f));
                p.Life = life * _ps.Range(0.7f, 1.2f); p.Size0 = size; p.Size1 = size * 4f; p.Drag = 1f;
                p.C0 = color; p.C1 = color with { W = 0 }; p.Shape = PShape.Smoke; p.Blend = PBlend.Alpha;
            }
            _trails[id] = (pos, _frame);
        }
        else _trails[id] = (pos, _frame);
    }

    /// <summary>(V7) The light of a nuke (or a commander's death blast): a blinding flash, then the fireball's glow.</summary>
    private static void NukeLight(in EffectEvent e)
    {
        float r = MathF.Max(8f, e.Size);
        Lights.Add(e.Pos + new Vector3(0, r * 0.3f, 0), r * 2.6f, new Vector3(2.4f, 2.1f, 1.7f), 1.2f);
        Lights.Add(e.Pos + new Vector3(0, r * 0.5f, 0), r * 2.2f, new Vector3(1.6f, 0.7f, 0.25f), 7f);
    }

    /// <summary>2D screen flash of nuke detonations: call after Draw3D.End, before the HUD.</summary>
    public void DrawOverlay() => _nuke.DrawOverlay();

    // ------------------------------------------------------------------ debug

    private void HandleDebugKeys()
    {
        if (!DebugKeysEnabled) return;
        if (Input.Hotkeys.DebugFakeBattle.Pressed()) FakeBattle = !FakeBattle;
        bool shift = UserInput.KeyDown(Key.LeftShift) || UserInput.KeyDown(Key.RightShift);
        if (Input.Hotkeys.DebugExplosion.Pressed() && _ctx.PickGround(FrameClock.Mouse) is Vector3 g)
            Spawn(new EffectEvent { Kind = shift ? EffectKind.Nuke : EffectKind.UnitDeath, Pos = g, Size = shift ? 40f : 4f, Army = 0, BlueprintIndex = -1 });
    }

    private void UpdateFakeBattle(float dt, SimSnapshot cur)
    {
        // Advance fake projectiles; impacts when their flight time ends.
        for (int i = 0; i < _fake.Count;)
        {
            var f = _fake[i];
            f.Time -= dt;
            f.Vel.Y -= f.Gravity * dt;
            f.Pos += f.Vel * dt;
            if (f.Time <= 0)
            {
                if (f.Visual == "flak") _ps.FlakBurst(f.Pos);
                else if (f.Visual is "bomb" || (f.Visual == "shell" && f.Gravity > 0)) _ps.Explosion(f.Pos, 1.2f, true);
                else _ps.Impact(f.Pos, 1f, new Vector4(1f, 0.7f, 0.35f, 1));
                _fake[i] = _fake[^1];
                _fake.RemoveAt(_fake.Count - 1);
                continue;
            }
            _fake[i] = f;
            i++;
        }
        if (cur.UnitCount == 0) return;

        _fakeTimer += dt;
        while (_fakeTimer > 0.03f)
        {
            _fakeTimer -= 0.03f;
            for (int n = 0; n < 4; n++) FireFake(cur);
        }
        _fakeEventTimer += dt;
        if (_fakeEventTimer > 0.7f)
        {
            _fakeEventTimer = 0;
            ref var v = ref cur.Units[(int)(_ps.Rand() * cur.UnitCount) % cur.UnitCount];
            var bp = _ctx.Db[v.Bp];
            float r = _ps.Rand();
            var kind = r < 0.5f ? EffectKind.UnitDeath : r < 0.7f ? EffectKind.BuildStarted : r < 0.9f ? EffectKind.BuildComplete : EffectKind.Reclaim;
            Spawn(new EffectEvent { Kind = kind, Pos = v.Pos, Size = MathF.Max(bp.Visual.Size.X, bp.Visual.Size.Z), Army = v.Army, BlueprintIndex = v.Bp });
        }
    }

    private void FireFake(SimSnapshot cur)
    {
        if (_fake.Count > 4000) return;
        ref var v = ref cur.Units[(int)(_ps.Rand() * cur.UnitCount) % cur.UnitCount];
        var bp = _ctx.Db[v.Bp];
        if (bp.Weapons.Length == 0) return;
        var w = bp.Weapons[0];
        // Target: a random enemy unit in range, else a point ahead.
        Vector3 target = default;
        bool found = false;
        for (int tries = 0; tries < 12 && !found; tries++)
        {
            ref var o = ref cur.Units[(int)(_ps.Rand() * cur.UnitCount) % cur.UnitCount];
            if (o.Army == v.Army) continue;
            if (Vector3.DistanceSquared(o.Pos, v.Pos) < w.Range * w.Range * 1.5f) { target = o.Pos + new Vector3(0, 0.4f, 0); found = true; }
        }
        if (!found)
        {
            float a = v.TurretHeading + _ps.Range(-0.3f, 0.3f);
            float d = w.Range * _ps.Range(0.6f, 1f);
            var p2 = new Vector2(v.Pos.X + MathF.Cos(a) * d, v.Pos.Z + MathF.Sin(a) * d);
            target = new Vector3(p2.X, _ps.GroundAt(new Vector3(p2.X, 0, p2.Y)), p2.Y);
            if (w.TargetMask == LayerMask.Air || w.ProjectileVisual == "flak") target.Y += _ps.Range(6, 12);
        }
        var muzzle = v.Pos + new Vector3(0, bp.Visual.Size.Y * 0.8f, 0);
        var delta = target - muzzle;
        float dist = delta.Length();
        float speed = MathF.Max(8f, w.MuzzleVelocity);
        float time = dist / speed;
        float gravity = 0;
        var vel = delta / MathF.Max(0.01f, time);
        if (w.Ballistic || w.ProjectileVisual == "bomb")
        {
            gravity = 9.8f;
            vel.Y += 0.5f * gravity * time;
        }
        _fake.Add(new FakeProjectile { Id = _fakeId--, Pos = muzzle, Vel = vel, Time = time, Gravity = gravity, Army = v.Army, Bp = v.Bp, Visual = w.ProjectileVisual });
        if (FrameView.Current.SphereVisible(muzzle, 2f))
            _ps.MuzzleFlash(muzzle + Vector3.Normalize(new Vector3(vel.X, 0, vel.Z) + new Vector3(1e-4f, 0, 0)) * bp.Visual.Size.Z * 0.5f, 0.8f,
                w.ProjectileVisual == "laser" ? ArmyTint(v.Army) : new Vector4(1f, 0.75f, 0.35f, 1));
    }

    public void Dispose()
    {
        _ps.Dispose();
        _proj.Dispose();
        _uwAlpha.Dispose();
        _uwAdd.Dispose();
    }
}
