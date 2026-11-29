using Rts.Sim.Core;
using Rts.Sim.Snapshot;

namespace Rts.Client.Audio;

/// <summary>(I9) Unit responses (<see cref="UnitAcks"/>): a chirp when the selection grows or changes to other units,
/// and (higher pitch) when an order is confirmed while units are selected; the selection's class is the highest
/// <see cref="AckClass"/> of its units, the style that of the first unit's faction. Rate-limited by
/// <see cref="AckLimiter"/>; off with <see cref="AudioSettings.UnitResponses"/>.</summary>
public sealed partial class GameAudio
{
    /// <summary>The player's selection (set once by <c>GameSession</c>); null = no unit responses.</summary>
    public List<UnitHandle>? Selection;
    private readonly AckLimiter _ackLimiter = new();
    private int _ackSelCount;
    private UnitHandle _ackSelFirst;
    private double _ackClock;

    private void UpdateAcks(float dt, SimSnapshot snap, int confirms)
    {
        _ackClock += dt;
        var sel = Selection;
        if (sel == null) return;
        int prevCount = _ackSelCount;
        bool changed = sel.Count > prevCount || (sel.Count == prevCount && sel.Count > 0 && sel[0] != _ackSelFirst);
        _ackSelCount = sel.Count;
        _ackSelFirst = sel.Count > 0 ? sel[0] : default;
        if (!Settings.UnitResponses || sel.Count == 0 || (!changed && confirms == 0)) return;
        var db = _ctx.Db;
        var cls = AckClass.Land;
        var style = SoundStyle.Classic;
        bool any = false;
        for (int i = 0; i < sel.Count && i < 64; i++)
        {
            if (!snap.TryGetUnit(sel[i].Index, sel[i].Generation, out var v) || (uint)v.Bp >= (uint)db.Count) continue;
            var c = UnitAcks.ClassOf(db[v.Bp]);
            if (!any) style = _style[v.Bp];
            if (!any || c > cls) cls = c;
            any = true;
        }
        if (!any) return;
        var id = UnitAcks.Sound(style, cls);
        bool order = confirms > 0;
        if (_ackLimiter.TryPlay((int)id * 2 + (order ? 1 : 0), _ackClock))
            _reqs.Add(new Req { Id = id, Vol = 1f, Pan = 0, Pitch = order ? UnitAcks.OrderPitch : 1f });
    }
}
