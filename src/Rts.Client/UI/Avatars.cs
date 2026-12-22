using System.Numerics;
using Raylib_cs;
using Rts.Client.Input;
using Rts.Sim.Core;
using Rts.Sim.Snapshot;

namespace Rts.Client.UI;

/// <summary>(I1) What one square of the avatar column shows.</summary>
public enum AvatarKind { Commander, IdleEngineers, IdleFactories }

/// <summary>(I1) One avatar square: its kind, how many units it stands for and the blueprint whose icon it draws.</summary>
public readonly record struct AvatarSlot(AvatarKind Kind, int Count, int Bp);

/// <summary>
/// (I1) The avatar column under the top bar (SupCom 1, left): the commander (icon in a health ring, red flash while its
/// health drops; click = select it, Shift adds, a second click within <see cref="SelectionController.DoubleTapSeconds"/>
/// centres the camera), then idle engineers and idle factories with their counts (click / hotkey
/// <see cref="Hotkeys.IdleEngineer"/> / <see cref="Hotkeys.IdleFactory"/> = select the next idle one and centre on it,
/// Shift = all of them). Squares are packed from the top; an empty or hidden kind takes no square
/// (<see cref="HudHide.Commander"/>, <see cref="HudHide.Idle"/>). Local army only, nothing in replays / for observers.
/// Idle = <see cref="SelectionMath.IsIdleEngineer"/> / <see cref="SelectionMath.IsIdleFactory"/>.
/// </summary>
public sealed class Avatars
{
    /// <summary>How long the commander avatar flashes red after its health last dropped (seconds).</summary>
    public const double FlashSeconds = 1.5;

    private readonly GameContext _ctx;
    private readonly SelectionController _sel;
    private readonly List<UnitView> _eng = new(), _fac = new(), _cmd = new();
    private readonly List<AvatarSlot> _slots = new(3);
    private readonly Rectangle[] _rects = new Rectangle[3];
    private long _lastEng = -1, _lastFac = -1;
    private long _cmdId = -1;
    private float _cmdHealth = -1;
    private double _hitTime = -100, _cmdClickTime = -100;

    public Avatars(GameContext ctx, SelectionController sel)
    {
        _ctx = ctx;
        _sel = sel;
    }

    /// <summary>The squares of this frame, top to bottom (after <see cref="Layout"/>).</summary>
    public IReadOnlyList<AvatarSlot> Slots => _slots;

    public bool Hit(Vector2 m)
    {
        for (int k = 0; k < _slots.Count; k++)
            if (Raylib.CheckCollisionPointRec(m, _rects[k])) return true;
        return false;
    }

    /// <summary>The squares, top to bottom: the commander, idle engineers, idle factories; a kind with no unit or
    /// hidden by <paramref name="hide"/> is left out (the next one moves up).</summary>
    public static void Build(List<AvatarSlot> dst, HudHide hide, (int Bp, int Count) cmd, (int Bp, int Count) eng, (int Bp, int Count) fac)
    {
        dst.Clear();
        if ((hide & HudHide.Commander) == 0 && cmd.Count > 0) dst.Add(new AvatarSlot(AvatarKind.Commander, cmd.Count, cmd.Bp));
        if ((hide & HudHide.Idle) != 0) return;
        if (eng.Count > 0) dst.Add(new AvatarSlot(AvatarKind.IdleEngineers, eng.Count, eng.Bp));
        if (fac.Count > 0) dst.Add(new AvatarSlot(AvatarKind.IdleFactories, fac.Count, fac.Bp));
    }

    /// <summary>Red flash strength 0..1, <paramref name="sinceHit"/> seconds after the commander's health last dropped:
    /// a 3 Hz pulse that fades out over <see cref="FlashSeconds"/>.</summary>
    public static float FlashAlpha(double sinceHit)
    {
        if (sinceHit < 0 || sinceHit >= FlashSeconds) return 0;
        float fade = 1f - (float)(sinceHit / FlashSeconds);
        return fade * (0.55f + 0.45f * MathF.Cos((float)sinceHit * MathF.Tau * 3f));
    }

    /// <summary>Colour of the health ring: green above 60 %, yellow above 30 %, red below.</summary>
    public static Color HealthColor(float frac) => frac > 0.6f ? Ui.Good : frac > 0.3f ? Ui.Warn : Ui.Bad;

    /// <summary>(I5) <paramref name="slot"/> = the <see cref="UiLayout"/> avatar column (empty = hidden).</summary>
    public void Layout(SimSnapshot snap, Rectangle slot, HudHide hide)
    {
        _eng.Clear();
        _fac.Clear();
        _cmd.Clear();
        _slots.Clear();
        if (_ctx.ReadOnly || slot.Width <= 0) return;
        using (Rendering.LoopTimer.Time(Rendering.UnitLoop.Avatars)) // (R1)
        for (int k = 0; k < snap.UnitCount; k++)
        {
            ref var v = ref snap.Units[k];
            if (v.Army != _ctx.LocalArmy) continue;
            var bp = _ctx.Db[v.Bp];
            if (SelectionFilters.IsCommander(bp, v.Army, _ctx.LocalArmy)) _cmd.Add(v);
            if (SelectionMath.IsIdleEngineer(bp, v)) _eng.Add(v);
            else if (SelectionMath.IsIdleFactory(bp, v)) _fac.Add(v);
        }
        TrackCommander();
        Build(_slots, hide, Of(_cmd), Of(_eng), Of(_fac));
        float s = slot.Width, gap = Ui.P(UiLayout.Gap);
        for (int k = 0; k < _slots.Count; k++) _rects[k] = new Rectangle(slot.X, slot.Y + k * (s + gap), s, s);
    }

    private static (int Bp, int Count) Of(List<UnitView> list) => list.Count == 0 ? (-1, 0) : (list[0].Bp, list.Count);

    /// <summary>Notes the time the first commander's health went down (another commander or a fresh one resets).</summary>
    private void TrackCommander()
    {
        if (_cmd.Count == 0) { _cmdId = -1; _cmdHealth = -1; return; }
        var c = _cmd[0];
        long id = ((long)c.Index << 32) | (uint)c.Gen;
        if (id == _cmdId && c.HealthFrac < _cmdHealth - 1e-4f) _hitTime = FrameClock.Time;
        _cmdId = id;
        _cmdHealth = c.HealthFrac;
    }

    public void Draw(SimSnapshot snap)
    {
        if (_ctx.ReadOnly) return;
        if (!_sel.InputBlocked)
        {
            if (Hotkeys.IdleEngineer.Pressed()) Pick(_eng, ref _lastEng, Ui.Shift);
            if (Hotkeys.IdleFactory.Pressed()) Pick(_fac, ref _lastFac, Ui.Shift);
        }
        for (int k = 0; k < _slots.Count; k++)
        {
            var r = _rects[k];
            switch (_slots[k].Kind)
            {
                case AvatarKind.Commander: DrawCommander(r); break;
                case AvatarKind.IdleEngineers: DrawIdle(r, _eng, ref _lastEng, "Idle engineers", Hotkeys.IdleEngineer.Label); break;
                default: DrawIdle(r, _fac, ref _lastFac, "Idle factories", Hotkeys.IdleFactory.Label); break;
            }
        }
    }

    private void DrawCommander(Rectangle r)
    {
        var c = _cmd[0];
        var st = Ui.Button(r);
        float flash = FlashAlpha(FrameClock.Time - _hitTime);
        if (flash > 0) Raylib.DrawRectangleRec(r, new Color(230, 40, 30, (int)(150 * flash)));
        var ctr = new Vector2(r.X + r.Width * 0.5f, r.Y + r.Height * 0.5f);
        float outer = r.Width * 0.5f - Ui.P(2), inner = outer - Ui.P(3);
        Raylib.DrawRing(ctr, inner, outer, 0, 360, 36, new Color(0, 0, 0, 170));
        float hf = Math.Clamp(c.HealthFrac, 0, 1);
        if (hf > 0) Raylib.DrawRing(ctr, inner, outer, -90, -90 + 360 * hf, 36, HealthColor(hf));
        UnitIcons.Draw(Ui.Inset(r, Ui.P(9)), _ctx.Db[c.Bp], compact: true);
        if (st.Left)
        {
            var hs = _cmd.Select(v => new UnitHandle(v.Index, v.Gen)).ToList();
            double now = FrameClock.Time;
            if (now - _cmdClickTime < SelectionController.DoubleTapSeconds) _sel.CenterOn(hs);
            else if (Ui.Shift) { foreach (var h in hs) if (!_sel.Selected.Contains(h)) _sel.Selected.Add(h); }
            else _sel.SelectOnly(hs);
            _cmdClickTime = now;
            Audio.UiSounds.Click();
        }
        if (st.Hover)
        {
            string hp = c.MaxHealth > 0 ? $"{MathF.Round(hf * c.MaxHealth):0} / {c.MaxHealth:0}" : $"{hf * 100:0} %";
            Ui.Tooltip(r, $"{_ctx.Db[c.Bp].Name}  [{Hotkeys.SelectCommander.Label}]",
                $"Health {hp}{(flash > 0 ? "\nUnder attack!" : "")}\nClick: select   Double-click: center the camera", above: false);
        }
    }

    private void DrawIdle(Rectangle r, List<UnitView> list, ref long last, string title, string key)
    {
        if (list.Count == 0) return;
        var st = Ui.Button(r);
        UnitIcons.Draw(Ui.Inset(r, Ui.P(2)), _ctx.Db[list[0].Bp], compact: true);
        string cnt = list.Count.ToString();
        int fs = Ui.F(11);
        float cw = Ui.Measure(cnt, fs, true) + Ui.P(6);
        var badge = new Rectangle(r.X + r.Width - cw - 2, r.Y + r.Height - fs - Ui.P(4), cw, fs + Ui.P(2));
        Raylib.DrawRectangleRec(badge, new Color(0, 0, 0, 200));
        Ui.Text(cnt, badge.X + Ui.P(3), badge.Y + Ui.P(1) - 1, fs, Ui.Warn, true);
        Ui.HotkeyBadge(r, key);
        if (st.Left) Pick(list, ref last, Ui.Shift);
        if (st.Hover) Ui.Tooltip(r, $"{title}: {list.Count}  [{key}]", "Click: select the next one and center the camera on it\nShift+click: select all of them", above: false);
    }

    private void Pick(List<UnitView> list, ref long last, bool all)
    {
        if (list.Count == 0) return;
        if (all)
        {
            _sel.SelectOnly(list.Select(v => new UnitHandle(v.Index, v.Gen)));
            Audio.UiSounds.Click();
            return;
        }
        var ids = list.Select(v => ((long)v.Index << 32) | (uint)v.Gen).ToList();
        int i = SelectionMath.NextIndex(ids, last);
        var u = list[i];
        last = ids[i];
        _sel.SelectOnly([new UnitHandle(u.Index, u.Gen)]);
        _ctx.Camera.LookAt(u.Pos.X, u.Pos.Z, _ctx.Camera.Distance);
        Audio.UiSounds.Click();
    }
}
