using System.Numerics;
using Raylib_cs;
using Rts.Client.UI;
using Rts.Sim.Data;
using Rts.Sim.Orders;
using Rts.Sim.Snapshot;
using Rts.Sim.World;

namespace Rts.Client.Audio;

/// <summary>Volume settings and audio command-line options.</summary>
public sealed class AudioSettings
{
    /// <summary>False with --nosound: the audio device is never opened.</summary>
    public bool Enabled = true;
    /// <summary>--sound: keep audio on in automated screenshot runs (off by default there).</summary>
    public bool ForceOn;
    public float Master = 0.8f;
    public float Sfx = 1f;
    public float Music = 0.45f;
    public float Ambient = 0.55f;
    public bool MusicOn = true;
    public bool Muted;
    /// <summary>(11b-1) Voice announcer on/off and its volume (VoiceAnnouncer; saved in AppSettings).</summary>
    public bool VoiceOn = true;
    public float Voice = 0.9f;
    /// <summary>(I10) Interface sounds volume (the UI bus; saved in AppSettings, default 1 = as before).</summary>
    public float Ui = 1f;
    /// <summary>(I10) The mixer (buses, distance filter, reverb, ducking, limiter); off = the pre-I10 path (raylib sounds,
    /// a main-thread stream). Read once when the device opens (saved in AppSettings, applies at the next start).</summary>
    public bool Mixer = true;
    /// <summary>(I9) Unit responses: selection / order chirps (UnitAcks; saved in AppSettings, default on).</summary>
    public bool UnitResponses = true;

    /// <summary>Parses one audio CLI option (--nosound, --sound, --volume F, --sfx-volume F, --music-volume F,
    /// --nomusic). Returns false if the argument is not an audio option.</summary>
    public static bool ParseArg(string arg, Func<string> next, AudioSettings s)
    {
        static float F(string v) => Math.Clamp(float.Parse(v, System.Globalization.CultureInfo.InvariantCulture), 0f, 1f);
        switch (arg)
        {
            case "--nosound": s.Enabled = false; return true;
            case "--sound": s.ForceOn = true; return true;
            case "--volume": s.Master = F(next()); return true;
            case "--sfx-volume": s.Sfx = F(next()); return true;
            case "--music-volume": s.Music = F(next()); return true;
            case "--nomusic": s.MusicOn = false; return true;
            default: return false;
        }
    }
}

/// <summary>
/// Game sound director. Each frame it turns new snapshot effects into positional one-shots (weapon fire per
/// ProjectileVisual / weapon kind, impacts, explosions, deaths, building collapses, construction), raises
/// alerts (mass / energy stall, unit ready; under attack etc.: UI/AlertMonitor → Notify), drives the continuous layers of
/// <see cref="AmbientSynth"/> (wind, generative music, reclaim and build hums) and plays UI sounds.
/// <para>Mixing: the listener is the camera focus. Gain falls off with ground distance over a radius that grows
/// with zoom; the strategic view ducks the whole SFX mix; pan follows the camera's right axis. Requests of one
/// sound in a frame are merged (the loudest few play, slightly boosted) and each sound has a voice limit.</para>
/// Degrades to a silent no-op without an audio device or with --nosound. Keys: M (nothing selected) or
/// Ctrl+M mute, Ctrl+Shift+M music on/off.
/// <para>Device, sound bank and ambient stream belong to the app-wide <see cref="AudioSystem"/> (shared by every
/// game and the menus); this class is per game.</para>
/// </summary>
public sealed partial class GameAudio : IDisposable
{
    private readonly GameContext _ctx;
    public readonly AudioSettings Settings;
    private readonly AudioSystem _sys;
    private readonly bool _ownsSystem;
    private readonly AudioEngine _engine;
    private readonly AmbientSynth _ambient;
    private readonly SoundId[][] _fire;
    private readonly string[][] _visual;
    private readonly SoundStyle[] _style; // (I9) per blueprint: its faction's SoundStyle
    private readonly float[][] _damageGain;
    private readonly Random _rand = new();

    private struct Req
    {
        public SoundId Id;
        public float Vol, Pan, Pitch;
        /// <summary>(I10) Farness 0..1 (distance over the audible radius, raised by zoom-out): the mixer's low-pass and reverb send.</summary>
        public float Far;
    }

    private readonly List<Req> _reqs = new();
    private readonly int[] _reqTotal = new int[SoundBank.Count];
    private readonly int[] _reqPlayed = new int[SoundBank.Count];
    private int _lastTick = -1;
    private HashSet<int> _bombs = new(), _bombsNext = new();
    private double _lastMassWarn = -100, _lastEnergyWarn = -100, _lastReady = -100;
    private int _massLowTicks, _energyLowTicks;
    private float _combatRate, _startFade;
    private readonly List<(string text, Color color, double until)> _toasts = new();

    /// <summary>True when the audio device is open (sounds may still be loading for a moment).</summary>
    public bool Active => _engine.Ready;

    /// <summary>One-shots started since startup (stats / tests).</summary>
    public int PlayedCount { get; private set; }

    /// <summary>Standalone: creates (and disposes) its own <see cref="AudioSystem"/>.</summary>
    public GameAudio(GameContext ctx, AudioSettings settings, bool automated = false)
        : this(ctx, new AudioSystem(settings, automated), ownsSystem: true) { }

    /// <summary>Game audio on the shared app-wide <see cref="AudioSystem"/>.</summary>
    public GameAudio(GameContext ctx, AudioSystem system, bool ownsSystem = false)
    {
        _ctx = ctx;
        _sys = system;
        _ownsSystem = ownsSystem;
        _engine = system.Engine;
        _ambient = system.Ambient;
        Settings = system.Settings;
        UnitFxSounds.Clear(); // (9b) no stale death sounds from a previous game
        var db = ctx.Db;
        _fire = new SoundId[db.Count][];
        _visual = new string[db.Count][];
        _damageGain = new float[db.Count][];
        _style = new SoundStyle[db.Count];
        for (int b = 0; b < db.Count; b++)
        {
            var ws = db[b].Weapons;
            var style = _style[b] = SoundRecipes.StyleOf(db[b].Faction);
            _fire[b] = ws.Select(w => SoundRecipes.Fire(style, w)).ToArray();
            _visual[b] = ws.Select(w => w.ProjectileVisual).ToArray();
            _damageGain[b] = ws.Select(w => Math.Clamp(0.75f + MathF.Sqrt(MathF.Max(0, w.Damage)) / 25f, 0.75f, 1.15f)).ToArray();
        }
    }

    /// <summary>Fire sound of a weapon: visual first, then kind (ballistic = artillery) and damage class.</summary>
    public static SoundId FireSound(WeaponBlueprint w) => w.ProjectileVisual switch
    {
        "laser" => SoundId.Laser,
        "missile" => SoundId.MissileLaunch,
        "flak" => SoundId.FlakFire,
        "bomb" => SoundId.BombWhistle,
        _ => w.Ballistic ? SoundId.Artillery : w.Damage >= 60 ? SoundId.CannonHeavy : w.Damage >= 8 ? SoundId.Cannon : SoundId.GunLight,
    };

    // ------------------------------------------------------------------ per frame

    /// <summary>Call once per frame after the snapshot interpolator update.</summary>
    public void Update(float dt, SnapshotInterpolator interp, int selectedCount, bool inputBlocked)
    {
        HandleKeys(selectedCount, inputBlocked);
        var ui = UiSounds.Drain();
        _sys.Update(dt);
        if (!_engine.Ready) { UnitFxSounds.Clear(); return; } // (9b) GameAudio.Death.cs
        _startFade = MathF.Min(1f, _startFade + dt / 2.5f);

        var cur = interp.Current;
        UpdateAcks(dt, cur, ui.confirm); // (I9) GameAudio.Acks.cs
        foreach (var x in UiSounds.DrainExtra()) PlayUi(x); // (I9) chat / joined / left
        bool paused = _ctx.Runner.Paused;
        int combat = 0;
        foreach (var e in interp.NewEffects) combat += HandleEffect(e);
        PlayDeathSounds(); // (9b) death sequences + warp-in: GameAudio.Death.cs
        if (cur.Tick != _lastTick)
        {
            ScanBombs(cur);
            CheckResources(cur);
            CheckLaunches(cur);
            _lastTick = cur.Tick;
        }
        VoiceFrame(interp); // (11b-1) GameAudio.Voice.cs
        // Battle intensity (audible combat events per second) brightens the music.
        _combatRate += (combat / MathF.Max(dt, 1e-3f) - _combatRate) * MathF.Min(1f, dt / 3f);

        if (ui.click > 0) PlayUi(SoundId.UiClick);
        if (ui.confirm > 0) PlayUi(SoundId.UiConfirm);
        if (ui.error > 0) PlayUi(SoundId.UiError);
        Flush();

        UpdateLoops(cur, paused);
        Rendering.FrameProfiler.Sub("input+audio");
        UpdateMotion(dt, interp, paused); // (I9) GameAudio.Motion.cs
        Rendering.FrameProfiler.Sub("audio:motion");
        float zoomOut = SmoothStep(40f, 420f, _ctx.Camera.Distance);
        _ambient.WindGain = Settings.Ambient * (0.12f + 0.3f * zoomOut) * _startFade;
        _ambient.MusicGain = Settings.MusicOn ? Settings.Music * _sys.MusicFade : 0f;
        UpdateBed(dt, zoomOut); // (I10) biome bed: GameAudio.Music.cs
        UpdateMusic(dt, interp, paused); // (I10) adaptive music + Tension: GameAudio.Music.cs
        _engine.PumpStream(_ambient);
        Rendering.FrameProfiler.Sub("audio:stream");
    }

    private void HandleKeys(int selectedCount, bool inputBlocked)
    {
        if (!_engine.Ready || inputBlocked) return;
        // (10b-1) table keys: Music, MuteCtrl, Mute (M shares its key with Move: mute only with nothing selected while shared).
        bool music = Input.Hotkeys.Music.Pressed();
        bool mute = !music && (Input.Hotkeys.MuteCtrl.Pressed() || Input.Hotkeys.Mute.Pressed()
            && (selectedCount == 0 || !Input.Hotkeys.SameBinding(Input.Hotkeys.Mute, Input.Hotkeys.Move)));
        if (music)
        {
            Settings.MusicOn = !Settings.MusicOn;
            Toast(Settings.MusicOn ? "Music on" : "Music off", Ui.TextColor, 1.5);
        }
        else if (mute)
        {
            Settings.Muted = !Settings.Muted;
            Toast(Settings.Muted ? "Sound muted (M)" : "Sound on", Ui.TextColor, 1.5);
        }
    }

    // ------------------------------------------------------------------ effects

    /// <summary>Queues the sound for one sim effect. Returns 1 if it counts as audible combat.</summary>
    private int HandleEffect(in EffectEvent e)
    {
        var db = _ctx.Db;
        bool validBp = (uint)e.BlueprintIndex < (uint)db.Count;
        bool validWeapon = validBp && (uint)e.WeaponIndex < (uint)_fire[e.BlueprintIndex].Length;
        string vis = validWeapon ? _visual[e.BlueprintIndex][e.WeaponIndex] : "shell";
        if (HandleCommanderEffect(e) is int acu) return acu; // GameAudio.Commander.cs (Overcharge, ACU death blast)
        if (HandleExperimentalEffect(e, validWeapon, vis) is int heavy) return heavy; // GameAudio.Experimental.cs
        switch (e.Kind)
        {
            case EffectKind.MuzzleFlash:
            {
                if (!validWeapon) return 0;
                var id = _fire[e.BlueprintIndex][e.WeaponIndex];
                if (id == SoundId.BombWhistle) return 0; // bombs: see ScanBombs
                return At(id, e.Pos, _damageGain[e.BlueprintIndex][e.WeaponIndex]) ? 1 : 0;
            }
            case EffectKind.Impact:
                return At(SoundRecipes.Impact(StyleOf(e), vis, Target(e.Pos)), e.Pos, 1f) ? 1 : 0;
            case EffectKind.Explosion:
            {
                var id = SoundRecipes.Explosion(StyleOf(e), vis, e.Size, Target(e.Pos));
                float pitch = id == SoundId.ExplosionSmall ? Math.Clamp(1.25f - e.Size * 0.15f, 0.8f, 1.2f) : 1f;
                return At(id, e.Pos, 1f, pitch) ? 1 : 0;
            }
            case EffectKind.UnitDeath:
            {
                var bp = validBp ? db[e.BlueprintIndex] : null;
                SoundId id = bp == null ? SoundId.ExplosionLarge
                    : bp.IsStructure ? SoundId.BuildingCollapse
                    : bp.Movement.Layer is MotionLayer.Air or MotionLayer.Orbital ? SoundId.AirDeath
                    : e.Size >= 3f ? SoundId.ExplosionLarge : SoundId.UnitDeath;
                float pitch = bp != null && !bp.IsStructure ? Math.Clamp(1.2f - e.Size * 0.12f, 0.75f, 1.15f) : 1f;
                return At(id, e.Pos, 1f, pitch) ? 1 : 0;
            }
            case EffectKind.BuildStarted:
                At(SoundId.BuildStart, e.Pos, e.Army == _ctx.LocalArmy ? 1f : 0.6f);
                return 0;
            case EffectKind.Captured: // a unit changed sides (engineer capture)
                At(SoundId.BuildComplete, e.Pos, e.Army == _ctx.LocalArmy ? 1f : 0.6f, 0.8f);
                return 0;
            case EffectKind.BuildComplete:
            {
                bool own = e.Army == _ctx.LocalArmy;
                bool mobile = validBp && db[e.BlueprintIndex].IsMobile;
                if (own && mobile)
                {
                    double now = FrameClock.Time;
                    if (now - _lastReady > 1.2) { PlayUi(SoundId.UnitReady); _lastReady = now; }
                }
                else At(SoundId.BuildComplete, e.Pos, own ? 1f : 0.6f, 1f, minGain: own ? 0.35f : 0f);
                return 0;
            }
            case EffectKind.Reclaim:
                At(SoundId.ReclaimDone, e.Pos, 1f);
                return 0;
            case EffectKind.ShieldHit or EffectKind.ShieldDown or EffectKind.ShieldUp or EffectKind.MissileLaunch
                or EffectKind.MissileIntercepted or EffectKind.Nuke:
                return HandleStrategicEffect(e); // GameAudio.Strategic.cs (nuke: one map-wide NukeExplosion)
        }
        return 0;
    }

    /// <summary>New bomb projectiles whistle as they fall (bombs have no muzzle flash).</summary>
    private void ScanBombs(SimSnapshot cur)
    {
        _bombsNext.Clear();
        for (int i = 0; i < cur.ProjectileCount; i++)
        {
            ref var p = ref cur.Projectiles[i];
            if ((uint)p.SourceBp >= (uint)_fire.Length || (uint)p.WeaponIndex >= (uint)_fire[p.SourceBp].Length) continue;
            if (_fire[p.SourceBp][p.WeaponIndex] != SoundId.BombWhistle) continue;
            _bombsNext.Add(p.Id);
            if (!_bombs.Contains(p.Id)) At(SoundId.BombWhistle, p.Pos, 1f);
        }
        (_bombs, _bombsNext) = (_bombsNext, _bombs);
    }

    // ------------------------------------------------------------------ alerts

    // (7b) Under-attack alerts moved to UI/AlertMonitor (also without an audio device): sound + toast via Notify.

    private void CheckResources(SimSnapshot cur)
    {
        if ((uint)_ctx.LocalArmy >= (uint)cur.Armies.Length) return;
        var a = cur.Armies[_ctx.LocalArmy];
        _massLowTicks = a.MassEfficiency < 0.95f && a.MassDemand > 0.01f ? _massLowTicks + 1 : 0;
        _energyLowTicks = a.EnergyEfficiency < 0.95f && a.EnergyDemand > 0.01f ? _energyLowTicks + 1 : 0;
        double now = FrameClock.Time;
        if (_massLowTicks >= 15 && now - _lastMassWarn > 30)
        {
            PlayUi(SoundId.WarnMass);
            Say(VoiceIds.MassLow);
            Toast("Low mass", Ui.MassColor, 2.5);
            _lastMassWarn = now;
        }
        else if (_energyLowTicks >= 15 && now - _lastEnergyWarn > 30)
        {
            PlayUi(SoundId.WarnEnergy);
            Say(VoiceIds.EnergyLow);
            Toast("Low energy", Ui.EnergyColor, 2.5);
            _lastEnergyWarn = now;
        }
    }

    /// <summary>Is a world point inside the screen (last rendered frame)?</summary>
    public static bool OnScreen(Vector3 p)
    {
        var fv = Rendering.FrameView.Current;
        if (fv.ScreenW <= 0 || !fv.WorldToScreen(p, out var s)) return false;
        return s.X >= 0 && s.Y >= 0 && s.X <= fv.ScreenW && s.Y <= fv.ScreenH;
    }

    // ------------------------------------------------------------------ loops

    private void UpdateLoops(SimSnapshot cur, bool paused)
    {
        float rg = 0, rp = 0, bg = 0, bpan = 0;
        if (!paused)
        {
            using (Rendering.LoopTimer.Time(Rendering.UnitLoop.AudioLoops)) // (R1)
            for (int k = 0; k < cur.UnitCount; k++)
            {
                ref var v = ref cur.Units[k];
                if ((v.Flags & UnitFlags.Building) == 0) continue;
                if (!Spatial(v.Pos, 0.7f, out float g, out float p)) continue;
                bool reclaim = v.OrderCount > 0 && cur.Orders[v.OrderStart].Type == OrderType.Reclaim;
                if (reclaim) { rg += g; rp += p * g; }
                else
                {
                    float w = _ctx.Db[v.Bp].IsStructure ? 0.3f : 1f;
                    bg += g * w;
                    bpan += p * g * w;
                }
            }
        }
        float sfx = Settings.Sfx;
        _ambient.ReclaimGain = MathF.Min(1f, rg) * 0.55f * sfx;
        _ambient.ReclaimPan = rg > 1e-4f ? rp / rg : 0;
        _ambient.BuildGain = MathF.Min(1f, bg * 0.7f) * 0.4f * sfx;
        _ambient.BuildPan = bg > 1e-4f ? bpan / bg : 0;
    }

    // ------------------------------------------------------------------ mixing

    private static float SmoothStep(float a, float b, float x)
    {
        float t = Math.Clamp((x - a) / (b - a), 0f, 1f);
        return t * t * (3 - 2 * t);
    }

    /// <summary>Ground-distance attenuation around the camera focus, zoom ducking and stereo pan.</summary>
    private SoundStyle StyleOf(in EffectEvent e) => (uint)e.BlueprintIndex < (uint)_style.Length ? _style[e.BlueprintIndex] : SoundStyle.Classic;

    /// <summary>(I9) What a hit at <paramref name="p"/> struck (unit above the surface, water, ground).</summary>
    private ImpactTarget Target(Vector3 p)
    {
        var t = _ctx.Terrain;
        return SoundRecipes.TargetOf(p.Y, t.GetHeight(p.X, p.Z), t.WaterLevel);
    }

    private bool Spatial(Vector3 pos, float range, out float gain, out float pan) => Spatial(pos, range, out gain, out pan, out _);

    private bool Spatial(Vector3 pos, float range, out float gain, out float pan, out float far)
    {
        var cam = _ctx.Camera;
        float camDist = cam.Distance;
        float dx = pos.X - cam.Focus.X, dz = pos.Z - cam.Focus.Z;
        float dist = MathF.Sqrt(dx * dx + dz * dz);
        float radius = (45f + camDist * 1.4f) * range;
        float near = radius * 0.3f;
        float g = dist <= near ? 1f : MathF.Max(0f, 1f - (dist - near) / (radius - near));
        g *= g;
        float zoomOut = SmoothStep(70f, 450f, camDist);
        gain = g * (1f - 0.7f * zoomOut);
        far = MixClasses.Far(dist / MathF.Max(1f, radius), zoomOut); // (I10)

        var fwd = cam.Camera.Target - cam.Camera.Position;
        var right = new Vector2(-fwd.Z, fwd.X);
        float rl = right.Length();
        right = rl > 1e-4f ? right / rl : Vector2.UnitX;
        float aspect = Raylib.GetScreenWidth() / (float)Math.Max(1, Raylib.GetScreenHeight());
        float halfW = camDist * MathF.Tan(cam.Camera.FovY * MathF.PI / 360f) * aspect;
        pan = Math.Clamp((dx * right.X + dz * right.Y) / MathF.Max(8f, halfW * 1.1f), -1f, 1f) * 0.8f;
        return gain > 0.008f;
    }

    /// <summary>Queues a positional sound. Returns true if it is audible.</summary>
    private bool At(SoundId id, Vector3 pos, float vol, float pitch = 1f, float minGain = 0f)
    {
        var info = SoundBank.Info(id);
        Spatial(pos, info.Range, out float g, out float pan, out float far);
        g = MathF.Max(g, minGain);
        if (g <= 0.008f) return false;
        float p = pitch * (0.94f + 0.12f * (float)_rand.NextDouble()) * (1f - 0.05f * (1f - g));
        _reqs.Add(new Req { Id = id, Vol = vol * g, Pan = pan, Pitch = p, Far = far });
        return true;
    }

    /// <summary>Queues a non-positional (interface) sound.</summary>
    private void PlayUi(SoundId id) => _reqs.Add(new Req { Id = id, Vol = 1f, Pan = 0, Pitch = 1f });

    /// <summary>Plays this frame's requests: loudest first, at most 2 per sound per frame (1 for UI), the
    /// loudest of a sound boosted a little when many were merged, at most 12 new voices per frame.</summary>
    private void Flush()
    {
        if (_reqs.Count == 0) return;
        _reqs.Sort((a, b) => b.Vol.CompareTo(a.Vol));
        Array.Clear(_reqTotal);
        Array.Clear(_reqPlayed);
        foreach (var r in _reqs) _reqTotal[(int)r.Id]++;
        int played = 0;
        foreach (var r in _reqs)
        {
            int id = (int)r.Id;
            var info = SoundBank.Info(r.Id);
            if (_reqPlayed[id] >= (info.Ui ? 1 : 2) || played >= 12) continue;
            float boost = _reqPlayed[id] == 0 ? MathF.Min(1.5f, 1f + 0.1f * (_reqTotal[id] - 1)) : 1f;
            float vol = r.Vol * boost * info.Gain * (info.Ui ? (_engine.Mixer != null ? 1f : Settings.Ui) : Settings.Sfx); // (I10) UI bus
            if (_engine.Play(r.Id, vol, r.Pan, r.Pitch, far: r.Far)) { _reqPlayed[id]++; played++; PlayedCount++; }
        }
        _reqs.Clear();
    }

    // ------------------------------------------------------------------ overlay

    private void Toast(string text, Color color, double seconds)
    {
        double now = FrameClock.Time;
        _toasts.RemoveAll(t => t.text == text);
        _toasts.Add((text, color, now + seconds));
        if (_toasts.Count > 3) _toasts.RemoveAt(0);
    }

    /// <summary>Short notifications (mute state, alerts) under the top bar. Call after the HUD.</summary>
    public void DrawOverlay()
    {
        if (_toasts.Count == 0) return;
        double now = FrameClock.Time;
        _toasts.RemoveAll(t => t.until < now);
        int fs = Ui.F(14);
        float y = Ui.P(30) + Ui.P(44);
        foreach (var (text, color, until) in _toasts)
        {
            float a = (float)Math.Clamp((until - now) / 0.4, 0, 1);
            float w = Ui.Measure(text, fs, true) + Ui.P(24);
            var r = new Rectangle(MathF.Round((Ui.Sw - w) * 0.5f), y, MathF.Round(w), fs + Ui.P(10));
            Raylib.DrawRectangleRec(r, new Color((byte)10, (byte)14, (byte)20, (byte)(200 * a)));
            Raylib.DrawRectangleLinesEx(r, 1, ColorUtil.WithAlpha(color, (byte)(170 * a)));
            Ui.Text(text, r.X + Ui.P(12), r.Y + Ui.P(5) - 1, fs, ColorUtil.WithAlpha(color, (byte)(255 * a)), true);
            y += r.Height + Ui.P(4);
        }
    }

    public void Dispose()
    {
        if (_engine.Ready) Console.WriteLine($"Audio: {PlayedCount} one-shots played");
        // Shared system: silence this game's hums (the menus keep the stream going with music only).
        _ambient.ReclaimGain = _ambient.BuildGain = 0;
        _ambient.Loops?.Silence(); // (I9)
        _sys.Voice.Reset(); // (11b-1) no announcements of the old game in the menus or the next game
        if (_ownsSystem) _sys.Dispose();
    }
}
