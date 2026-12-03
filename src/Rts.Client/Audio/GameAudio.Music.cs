using Rts.Sim.Data;
using Rts.Sim.Snapshot;

namespace Rts.Client.Audio;

/// <summary>(I10) Drives the adaptive score from the snapshots: own units damaged per second, the enemy army value
/// (mass) near the camera focus, the commander under attack → <see cref="MusicDirector"/> → the synth's layer targets;
/// the victory / defeat stingers (the experimental and nuke stingers start in their own partials).</summary>
public sealed partial class GameAudio
{
    private readonly MusicDirector _director = new();
    private float _damagedRate;
    private int _musicTick = -1;
    private bool _endStinger;

    /// <summary>The music state (tests of the session, the AI intent overlay may show it).</summary>
    public MusicDirector Director => _director;

    private void UpdateMusic(float dt, SnapshotInterpolator interp, bool paused)
    {
        var cur = interp.Current;
        var prev = interp.Prev;
        int me = _ctx.LocalArmy;
        int damaged = 0;
        bool commander = false;
        float enemyMass = 0;
        bool newTick = cur.Tick != _musicTick;
        if (newTick && prev != null && prev.Tick < cur.Tick && cur.Tick - prev.Tick <= 20 && (uint)me < (uint)cur.Armies.Length)
        {
            var cam = _ctx.Camera;
            float view = 40f + cam.Distance * 1.2f, view2 = view * view;
            for (int k = 0; k < cur.UnitCount; k++)
            {
                ref var v = ref cur.Units[k];
                if (v.Army == me)
                {
                    if (!prev.TryGetUnit(v.Index, v.Gen, out var pv) || pv.HealthFrac - v.HealthFrac < 0.002f) continue;
                    damaged++;
                    if (_ctx.Db[v.Bp].Has(UnitCategory.Commander)) commander = true;
                }
                else if (v.Army >= 0 && _ctx.IsEnemy(v.Army))
                {
                    float dx = v.Pos.X - cam.Focus.X, dz = v.Pos.Z - cam.Focus.Z;
                    if (dx * dx + dz * dz <= view2) enemyMass += _ctx.Db[v.Bp].Economy.BuildCostMass;
                }
            }
            float tickDt = MathF.Max(0.1f, (cur.Tick - prev.Tick) * 0.1f);
            _damagedRate += (damaged / tickDt - _damagedRate) * MathF.Min(1f, tickDt / 1.5f);
            _musicTick = cur.Tick;
            _lastEnemyMass = enemyMass;
            EndStingers(prev, cur, me);
        }
        else if (newTick) { _musicTick = cur.Tick; _director.Reset(); _damagedRate = 0; } // a seek, a load: calm
        if (!paused) _director.Update(dt, _damagedRate, _lastEnemyMass, commander);
        var t = _director.LayerTargets;
        for (int i = 0; i < t.Length; i++) _ambient.LayerTarget[i] = t[i];
        _ambient.Menu = false;
        _ambient.Tension = _engine.Mixer != null ? _director.Intensity : Math.Clamp(_combatRate / 25f, 0f, 1f);
    }

    private float _lastEnemyMass;

    /// <summary>Victory (every enemy defeated, me not) or defeat (me defeated): one stinger per game.</summary>
    private void EndStingers(SimSnapshot prev, SimSnapshot cur, int me)
    {
        if (_endStinger || (uint)me >= (uint)prev.Armies.Length) return;
        if (cur.Armies[me].Defeated && !prev.Armies[me].Defeated) { _ambient.Stinger(MusicStinger.Defeat); _endStinger = true; return; }
        if (cur.Armies[me].Defeated) return;
        bool anyEnemy = false, enemyAlive = false, justWon = false;
        for (int a = 0; a < cur.Armies.Length && a < prev.Armies.Length; a++)
        {
            if (a == me || !_ctx.IsEnemy(a)) continue;
            anyEnemy = true;
            if (!cur.Armies[a].Defeated) enemyAlive = true;
            else if (!prev.Armies[a].Defeated) justWon = true;
        }
        if (anyEnemy && !enemyAlive && justWon) { _ambient.Stinger(MusicStinger.Victory); _endStinger = true; }
    }
}
