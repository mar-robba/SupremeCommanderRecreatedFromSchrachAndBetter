using System.Numerics;
using Rts.Sim.Data;
using Rts.Sim.Snapshot;
using Rts.Sim.World;

namespace Rts.Client.Audio;

/// <summary>(I9) Motion loops (<see cref="MotionSounds"/>): each frame every unit with a <see cref="LoopKind"/> that is
/// audible becomes a <see cref="LoopCandidate"/> (velocity from the previous snapshot: aircraft pitch is doppler-like
/// relative to the camera focus and rises with speed, walkers step at <see cref="MotionSounds.StepRate"/>, wakes and
/// hover hums swell with speed); <see cref="LoopSelector"/> keeps the 8 nearest the camera, faded in / out, and the
/// <see cref="LoopMixer"/> plays them in the ambience stream. Frame cost: the <c>audio:motion</c> stage of --perf-log.</summary>
public sealed partial class GameAudio
{
    private LoopKind[]? _loopKind;
    private readonly LoopSelector _loopSel = new();
    private readonly List<LoopCandidate> _loopCands = new();

    /// <summary>Busy motion loop voices (≤ <see cref="LoopSelector.MaxVoices"/>).</summary>
    public int MotionVoices => _loopSel.BusyCount;

    private void UpdateMotion(float dt, SnapshotInterpolator interp, bool paused)
    {
        var mixer = _ambient.Loops;
        if (mixer == null) return;
        var db = _ctx.Db;
        if (_loopKind == null)
        {
            _loopKind = new LoopKind[db.Count];
            for (int b = 0; b < db.Count; b++) _loopKind[b] = MotionSounds.KindOf(db[b]);
        }
        _loopCands.Clear();
        var cur = interp.Current;
        var prev = interp.Prev;
        int ticks = prev == null ? 0 : cur.Tick - prev.Tick;
        float sfx = Settings.Sfx * _startFade;
        var focus = new Vector2(_ctx.Camera.Focus.X, _ctx.Camera.Focus.Z);
        if (!paused && sfx > 1e-3f)
        {
            const UnitFlags skip = UnitFlags.Dead | UnitFlags.UnderConstruction | UnitFlags.Carried | UnitFlags.RadarOnly;
            using (Rendering.LoopTimer.Time(Rendering.UnitLoop.AudioMotion)) // (R1)
            for (int k = 0; k < cur.UnitCount; k++)
            {
                ref var v = ref cur.Units[k];
                if ((uint)v.Bp >= (uint)_loopKind.Length) continue;
                var kind = _loopKind[v.Bp];
                if (kind == LoopKind.None || (v.Flags & skip) != 0) continue;
                if (kind == LoopKind.Wake && db[v.Bp].Movement.Layer == MotionLayer.Sub && (v.Flags & UnitFlags.Surfaced) == 0) continue;
                if (!Spatial(v.Pos, MotionSounds.Range(kind), out float g, out float pan)) continue;
                var vel = Vector2.Zero;
                if (ticks > 0 && prev!.TryGetUnit(v.Index, v.Gen, out var pv))
                    vel = new Vector2(v.Pos.X - pv.Pos.X, v.Pos.Z - pv.Pos.Z) / (ticks * SimWorld.Dt);
                float speed = vel.Length(), maxSpeed = MathF.Max(1f, db[v.Bp].Movement.MaxSpeed);
                float frac = Math.Clamp(speed / maxSpeed, 0f, 1f);
                var bp = db[v.Bp];
                float size = MathF.Max(1f, MathF.Max(bp.FootprintX, bp.FootprintZ));
                int key = ((v.Gen & 0x3FF) << 21) | (v.Index & 0x1FFFFF);
                float detune = 0.97f + 0.06f * ((uint)(key * 2654435761u) >> 24) / 255f; // no comb filtering between equal loops
                var c = new LoopCandidate
                {
                    Key = key,
                    Buffer = MotionSounds.BufferIndex(_style[v.Bp], kind),
                    Dist = Vector2.Distance(new Vector2(v.Pos.X, v.Pos.Z), focus),
                    Pan = pan,
                };
                switch (kind)
                {
                    case LoopKind.Aircraft:
                        c.Gain = g * (0.45f + 0.55f * frac);
                        c.Pitch = detune * MotionSounds.Doppler(new Vector2(v.Pos.X, v.Pos.Z) - focus, vel) * (0.9f + 0.2f * frac) / MathF.Sqrt(MathF.Min(size, 9f) / 2f + 0.5f);
                        break;
                    case LoopKind.Footsteps:
                        c.Rate = MotionSounds.StepRate(speed, size);
                        if (c.Rate <= 0f) continue;
                        c.Gain = g;
                        c.Pitch = detune * 0.95f;
                        break;
                    case LoopKind.Hover:
                        c.Gain = g * (0.5f + 0.5f * frac);
                        c.Pitch = detune * (0.92f + 0.16f * frac);
                        break;
                    default: // wake: silent when the ship stops
                        if (frac < 0.05f) continue;
                        c.Gain = g * frac;
                        c.Pitch = detune * (0.9f + 0.2f * frac);
                        break;
                }
                c.Gain *= MotionSounds.Gain(kind) * sfx;
                _loopCands.Add(c);
            }
        }
        _loopSel.Update(_loopCands, dt);
        var voices = _loopSel.Voices;
        for (int i = 0; i < voices.Length; i++)
        {
            ref readonly var vo = ref voices[i];
            if (vo.Busy) mixer.Set(i, vo.Buffer, vo.Level, vo.Pan, vo.Pitch, vo.Rate);
            else mixer.Set(i, -1, 0, 0, 1, 0);
        }
    }
}
