using System.Numerics;
using Rts.Sim.Core;
using Rts.Sim.Snapshot;
using Rts.Sim.World;

namespace Rts.Client.Rendering;

/// <summary>
/// Shots leave the barrel tip (docs/architecture/rendering.md "Shots leave the barrel tip"). A projectile fired in tick T
/// stands at the sim's muzzle in snapshot T, so the plain interpolation (<c>Pos - Vel · (1 - alpha) · tick</c>) drew it a
/// whole tick of flight behind the muzzle (behind the tank, under the ground for arcs). Now a fresh shot (an id above
/// every id of the previous snapshot) is held at the drawn barrel tip (<see cref="UnitRenderer.TryMuzzle"/>, else at
/// the sim muzzle) for its first tick; then it flies along the sim path plus the offset tip − sim muzzle, which fades
/// out over the first <see cref="MuzzleMath.FadeLength"/> of flight. Twin barrels take turns
/// (per weapon: each projectile or instant shot the next tip; a flash the tip of its tick's first shot, a continuous
/// beam's pulses one tip); muzzle flashes, Overcharge flashes and weapon beams of a shot move to the same
/// tip. Torpedoes, bombs and strategic missiles keep the sim muzzle (tubes, bays and silos are no barrels).
/// </summary>
public sealed partial class EffectsRenderer
{
    private struct Shot
    {
        public int Tick, Frame, Barrel;
        public Vector3 Start, Offset;
        public float FadeLen;
        public bool HasOffset, Flying;
    }

    private readonly Dictionary<int, Shot> _shots = new();
    private readonly Dictionary<(int Slot, int Gen, int Weapon), MuzzleMath.BarrelTurn> _turns = new();
    private readonly List<int> _shotStale = new();
    private int _shotTick = int.MinValue, _idSeen, _idFloor = int.MaxValue;

    /// <summary>Per new snapshot: the id floor of fresh shots (ids are monotonic: a shot above every id of the
    /// previous snapshot was fired in this tick; after a skipped or rewound tick nothing counts as fresh).</summary>
    private void BeginShots(SimSnapshot cur)
    {
        _lastShot ??= LastShot; // (track C, C4) the recoil follows this counter
        if (Bones != null) Bones.LastShot = _lastShot; else if (Units != null) Units.LastShot = _lastShot;
        if (cur.Tick == _shotTick) return;
        bool rewound = cur.Tick < _shotTick; // a replay seek
        if (rewound) { _shots.Clear(); _turns.Clear(); }
        _idFloor = cur.Tick == _shotTick + 1 ? _idSeen : int.MaxValue;
        _shotTick = cur.Tick;
        int max = 0;
        for (int i = 0; i < cur.ProjectileCount; i++) max = Math.Max(max, cur.Projectiles[i].Id);
        _idSeen = rewound ? max : Math.Max(_idSeen, max);
        if (_turns.Count > 4096) _turns.Clear();
    }

    /// <summary>Forgets shots that left the snapshot and ends the unit renderer's turret poses of this frame.</summary>
    private void EndShots()
    {
        _shotStale.Clear();
        foreach (var (id, s) in _shots) if (s.Frame != _frame) _shotStale.Add(id);
        foreach (var id in _shotStale) _shots.Remove(id);
        Units?.EndMuzzleFrame();
    }

    /// <summary>The barrel a shot of <paramref name="weapon"/> of <paramref name="src"/> leaves this tick;
    /// <paramref name="consume"/> = a projectile or an instant shot (the next one takes the next barrel), not a flash.</summary>
    private int TakeBarrel(UnitHandle src, int weapon, int tick, bool consume)
    {
        var key = (src.Index, src.Generation, weapon);
        _turns.TryGetValue(key, out var t);
        int b = MuzzleMath.TakeBarrel(ref t, tick, consume);
        _turns[key] = t;
        return b;
    }

    private Func<int, int, int, int, Cad.CadShot>? _lastShot;

    /// <summary>(Track C, C4) The latest shot of a weapon for the recoil of its barrels: a look at the turns, never a second counter.</summary>
    private Cad.CadShot LastShot(int slot, int gen, int weapon, int shotTick)
    {
        _turns.TryGetValue((slot, gen, weapon), out var t);
        return MuzzleMath.Fired(t, shotTick, _shotTick);
    }

    /// <summary>(R5) Who knows the barrels on <c>--gfx vk</c>, begun for the frame before the effects are; null on gl, and where only icons are drawn.</summary>
    public UnitBones? Bones;

    private bool TipOf(SimSnapshot cur, UnitHandle src, int weapon, int barrel, out Vector3 tip)
    {
        tip = default;
        if (Bones != null) return Bones.TryMuzzle(src, weapon, barrel, FrameView.Current.CamPos, out tip);
        return Units != null && !src.IsNone && src.Generation != 0 && Units.TryMuzzle(cur, src, weapon, barrel, out tip);
    }

    /// <summary>A muzzle flash, Overcharge flash or weapon beam of a shot, moved to the drawn barrel tip.</summary>
    private EffectEvent AtMuzzle(in EffectEvent e, SimSnapshot cur)
    {
        if (e.Kind is not (EffectKind.MuzzleFlash or EffectKind.Overcharge or EffectKind.Beam) || e.Source.Generation == 0) return e;
        if (!MuzzleMath.FromBarrel(VisualOf(e.BlueprintIndex, e.WeaponIndex))) return e;
        bool consume = e.Kind == EffectKind.Beam && e.Size <= 0; // an instant shot; a continuous beam's pulses keep one barrel
        int barrel = TakeBarrel(e.Source, e.WeaponIndex, cur.Tick, consume);
        if (!TipOf(cur, e.Source, e.WeaponIndex, barrel, out var tip)) return e;
        var moved = e;
        moved.Pos = tip;
        return moved;
    }

    /// <summary>Where to draw projectile <paramref name="pv"/> this frame; <paramref name="tail"/> = the longest streak
    /// behind it (a shot placed at a barrel tip: the way flown from that tip, so the streak never reaches back into
    /// the barrel and the turret; else unlimited).</summary>
    private Vector3 ShotPos(in ProjectileView pv, SimSnapshot cur, float alpha, out float tail)
    {
        tail = float.MaxValue;
        var basePos = pv.Pos - pv.Vel * (TickSeconds * (1f - alpha));
        bool known = _shots.TryGetValue(pv.Id, out var s);
        if (!known)
        {
            if (pv.Id <= _idFloor) return basePos; // already flying when first seen
            string vis = VisualOf(pv.SourceBp, pv.WeaponIndex);
            s = new Shot { Tick = cur.Tick, Start = pv.Pos, Barrel = -1 };
            if (MuzzleMath.FromBarrel(vis) && pv.Source.Generation != 0)
            {
                s.Barrel = TakeBarrel(pv.Source, pv.WeaponIndex, cur.Tick, true);
                float range = (uint)pv.SourceBp < (uint)_ctx.Db.Count && (uint)pv.WeaponIndex < (uint)_ctx.Db[pv.SourceBp].Weapons.Length
                    ? _ctx.Db[pv.SourceBp].Weapons[pv.WeaponIndex].Range : 20f;
                s.FadeLen = range; // the cap; set from the offset below
            }
        }
        s.Frame = _frame;
        Vector3 pos;
        if (cur.Tick == s.Tick) // held at the muzzle for the tick it was fired in
        {
            pos = pv.Pos;
            if (s.Barrel >= 0 && TipOf(cur, pv.Source, pv.WeaponIndex, s.Barrel, out var tip)) { pos = tip; SetOffset(ref s, tip); tail = MuzzleMath.MinTail; }
        }
        else
        {
            if (!s.Flying && !s.HasOffset && s.Barrel >= 0 && TipOf(cur, pv.Source, pv.WeaponIndex, s.Barrel, out var tip)) SetOffset(ref s, tip);
            s.Flying = true;
            if (!s.HasOffset) { _shots.Remove(pv.Id); return basePos; }
            float f = MuzzleMath.OffsetShare(Vector3.Distance(basePos, s.Start), s.FadeLen);
            pos = basePos + s.Offset * f;
            tail = MathF.Max(MuzzleMath.MinTail, Vector3.Distance(pos, s.Start + s.Offset));
            if (f <= 0f && tail >= MuzzleMath.TailFree) { _shots.Remove(pv.Id); tail = float.MaxValue; return basePos; }
        }
        _shots[pv.Id] = s;
        return pos;
    }

    private static void SetOffset(ref Shot s, Vector3 tip)
    {
        if (!s.HasOffset) s.FadeLen = MuzzleMath.FadeLength((tip - s.Start).Length(), s.FadeLen);
        s.Offset = tip - s.Start;
        s.HasOffset = true;
    }
}

/// <summary>Pure rules of <see cref="EffectsRenderer"/>'s barrel-tip shots (tested without a GPU).</summary>
public static class MuzzleMath
{
    /// <summary>The visual leaves a barrel (torpedoes, bombs and strategic missiles leave tubes, bays and silos).</summary>
    public static bool FromBarrel(string visual) =>
        visual is not ("torpedo" or "antitorpedo" or "bomb" or "tactical" or "nuke" or "interceptor" or "antinuke");

    /// <summary>Barrel turns of one weapon: tick of its latest shot, first barrel of that tick, barrels used in it.</summary>
    public struct BarrelTurn { public int Tick, Base, Used; }

    /// <summary>The barrel (a count; the caller takes it modulo the turret's tips) of the next shot of a weapon in
    /// <paramref name="tick"/>: each projectile or instant shot (<paramref name="consume"/>) takes the next barrel, a
    /// flash or a continuous beam's pulse the barrel of its tick's first shot without using it.</summary>
    public static int TakeBarrel(ref BarrelTurn t, int tick, bool consume)
    {
        if (t.Tick != tick) { t.Base += t.Used; t.Used = 0; t.Tick = tick; }
        int b = t.Base + t.Used;
        if (consume) t.Used++;
        return b;
    }

    /// <summary>The first barrel of a weapon's shots of <paramref name="tick"/>, whether or not they were taken already: a peek at
    /// the counter (<see cref="TakeBarrel"/> on a copy gives the next barrel once a shot of that tick is taken).</summary>
    public static int FirstBarrel(in BarrelTurn t, int tick) => t.Tick == tick ? t.Base : t.Base + t.Used;

    /// <summary>The latest shot of a weapon and its barrels, from the turn the effects count. They see every projectile of every
    /// snapshot they draw; only when they saw one go by without a shot of it (snapshots several ticks apart at a high game speed,
    /// where no shot counts as fresh) the weapon's own <paramref name="shotTick"/> (−1 = none) stands in, with one barrel.
    /// That tick may be one early (it comes from the cooldown), so it waits until the effects are past it.</summary>
    /// <param name="seen">The tick of the last snapshot the effects drew.</param>
    public static Cad.CadShot Fired(in BarrelTurn t, int shotTick, int seen)
    {
        if (shotTick >= 0 && shotTick < seen && (t.Used == 0 || shotTick > t.Tick)) return new(shotTick, FirstBarrel(t, shotTick), 1);
        return t.Used > 0 ? new(t.Tick, t.Base, t.Used) : default;
    }

    /// <summary>Streak length of a shot at the barrel tip (a bright point; the muzzle flash covers it).</summary>
    public const float MinTail = 0.25f;
    /// <summary>Way flown from the tip after which no streak of <c>DrawProjectile</c> is capped any more (the longest
    /// is a laser's 2.6 u × the zoom scale ≤ 3).</summary>
    public const float TailFree = 8f;

    /// <summary>Flight distance over which the offset tip − sim muzzle fades out: 6 × the offset, at least 2 u, at most
    /// half the weapon's range.</summary>
    public static float FadeLength(float offset, float range) => Math.Clamp(6f * offset, 2f, MathF.Max(2f, 0.5f * range));

    /// <summary>Share of the offset kept after <paramref name="flown"/> units of flight (1 at the tip, 0 from
    /// <paramref name="fadeLen"/> on; a smooth step, so the shot bends gently onto the sim path).</summary>
    public static float OffsetShare(float flown, float fadeLen)
    {
        float x = Math.Clamp(flown / MathF.Max(1e-3f, fadeLen), 0f, 1f);
        return 1f - x * x * (3f - 2f * x);
    }
}
