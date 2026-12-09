using System.Numerics;
using Raylib_cs;
using Rts.Client.Input;
using Rts.Sim.Data;
using Rts.Sim.Snapshot;
using Rts.Sim.World;

namespace Rts.Client.UI;

/// <summary>Where a requested card goes relative to its anchor.</summary>
public enum CardPlace : byte { Above, Below, Side, Cursor, Centre }

/// <summary>
/// (I4) The unit card in the game: a hovered build item (build menu, factory panel, sandbox units panel) requests it in
/// place of the old stat tooltip (<see cref="Request"/>, the last request of a frame wins, like <see cref="Ui.Tooltip"/>);
/// <see cref="DrawPending"/> draws it after the HUD's tooltip. Alt held over a second item shows the side-by-side
/// compare with the item hovered before (<see cref="UnitCardModel.Compare"/>). A unit under the resting mouse (own or
/// visible enemy: the snapshot holds only what the view army sees) gets the same card plus its live values
/// (<see cref="HoverWorld"/>). <c>--unit-card BP[,BP2]|live</c> pins a card, a compare or the live card of the unit
/// nearest the screen centre (<see cref="Configure"/>). Layouts are cached per key, so a shown card allocates nothing.
/// </summary>
public static partial class UnitCard
{
    private static BlueprintDb? _db;
    private static int _bp = -1, _cmp = -1;
    private static Rectangle _anchor;
    private static CardPlace _place;
    private static CardContext _ctx;

    /// <summary>The blueprint hovered last without Alt: the left side of an Alt compare.</summary>
    private static int _base = -1;

    // Pinned card (--unit-card) and the world hover.
    private static int _pinA = -1, _pinB = -1;
    private static bool _pinLive, _worldHover = true;

    // Layout caches (one card, one compare): rebuilt only when the key changes.
    private static CardLayout? _card, _compare;
    private static (int Bp, CardContext Ctx, float S, float W) _cardKey;
    private static (int A, int B, float S, float W) _compareKey;

    /// <summary>Requests the card of blueprint <paramref name="bp"/> for this frame (the last request wins).</summary>
    public static void Request(BlueprintDb db, Rectangle anchor, int bp, string? hotkey = null, float buildRate = 0, int builders = 0,
        string? hint = null, CardPlace place = CardPlace.Above)
    {
        _db = db;
        _anchor = anchor;
        _place = place;
        _cmp = -1;
        if (Ui.Alt && _base >= 0 && _base != bp && _base < db.Count) { _bp = _base; _cmp = bp; return; }
        if (!Ui.Alt) _base = bp;
        _bp = bp;
        _ctx = new CardContext(hotkey, buildRate, builders, hint, null, CompareHint: true);
    }

    /// <summary>True when a card was requested this frame (the HUD's world hover then stays off).</summary>
    public static bool Pending => _bp >= 0;

    /// <summary>Draws the requested card (or the pinned one) and clears the request. Call after <see cref="Ui.DrawTooltip"/>.</summary>
    public static void DrawPending()
    {
        if (_bp < 0 && _pinA >= 0 && _db != null)
        {
            var c = new Rectangle(Ui.Sw * 0.5f, Ui.Sh * 0.5f, 0, 0);
            _anchor = c; _place = CardPlace.Centre; _bp = _pinA; _cmp = _pinB;
            _ctx = new CardContext(CompareHint: true);
        }
        if (_bp < 0 || _db == null) return;
        var db = _db;
        int bp = _bp, cmp = _cmp;
        _bp = _cmp = -1;
        if (bp >= db.Count || cmp >= db.Count) return;
        CardLayout layout;
        if (cmp >= 0)
        {
            float w = Ui.P(360);
            if (_compare == null || _compareKey != (bp, cmp, Ui.S, w)) { _compare = BuildCompare(db, bp, cmp, w); _compareKey = (bp, cmp, Ui.S, w); }
            layout = _compare;
        }
        else
        {
            float w = Ui.P(_ctx.Live != null ? 330 : 320);
            if (_card == null || _cardKey != (bp, _ctx, Ui.S, w)) { _card = BuildCard(UnitCardModel.For(db, bp), _ctx, w); _cardKey = (bp, _ctx, Ui.S, w); }
            layout = _card;
        }
        var (x, y) = Place(layout.Width, layout.Height);
        layout.Draw(x, y);
    }

    private static (float X, float Y) Place(float w, float h)
    {
        var a = _anchor;
        float gap = Ui.P(6), x, y;
        switch (_place)
        {
            case CardPlace.Side:
                x = a.X + a.Width + gap; y = a.Y;
                if (x + w > Ui.Sw - 4) x = a.X - w - gap;
                break;
            case CardPlace.Cursor:
                x = a.X + Ui.P(22); y = a.Y + Ui.P(18);
                if (x + w > Ui.Sw - 4) x = a.X - w - Ui.P(12);
                if (y + h > Ui.Sh - 4) y = a.Y - h - Ui.P(12);
                break;
            case CardPlace.Centre:
                x = a.X - w * 0.5f; y = a.Y - h * 0.5f;
                break;
            case CardPlace.Below:
                x = a.X + a.Width * 0.5f - w * 0.5f; y = a.Y + a.Height + gap;
                if (y + h > Ui.Sh - 4) y = a.Y - h - gap;
                break;
            default:
                x = a.X + a.Width * 0.5f - w * 0.5f; y = a.Y - h - gap;
                if (y < Ui.P(36)) y = a.Y + a.Height + gap;
                break;
        }
        return (Math.Clamp(x, 4, MathF.Max(4, Ui.Sw - w - 4)), Math.Clamp(y, 4, MathF.Max(4, Ui.Sh - h - 4)));
    }

    // ------------------------------------------------------------------ --unit-card

    /// <summary>Session start: <paramref name="spec"/> = <c>BP[,BP2]</c> (blueprint ids: a pinned card or compare) or
    /// <c>live</c> (the live card of the unit nearest the screen centre); <paramref name="worldHover"/> off in screenshot
    /// runs, so a resting mouse never changes a shot.</summary>
    public static void Configure(BlueprintDb db, string? spec, bool worldHover)
    {
        _db = db;
        _pinA = _pinB = -1;
        _pinLive = false;
        _worldHover = worldHover;
        _base = -1;
        if (string.IsNullOrWhiteSpace(spec)) return;
        if (spec.Trim().Equals("live", StringComparison.OrdinalIgnoreCase)) { _pinLive = true; return; }
        var parts = spec.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        _pinA = parts.Length > 0 ? db.IndexOf(parts[0]) : -1;
        _pinB = parts.Length > 1 && _pinA >= 0 ? db.IndexOf(parts[1]) : -1;
        if (_pinA < 0) Console.WriteLine($"--unit-card: unknown blueprint '{parts[0]}'");
    }

    // ------------------------------------------------------------------ live unit hover

    private static Vector2 _lastMouse;
    private static double _restSince;
    private static int _hoverIdx = -1, _hoverGen, _pickCountdown;

    /// <summary>Once per frame before the HUD draws: after the mouse rests 0.35 s over a unit (not over the UI, no drag,
    /// no placement, no button held) requests its live card at the cursor. Picks at most every 6 frames.</summary>
    public static void HoverWorld(GameContext ctx, SelectionController sel, bool blocked)
    {
        var snap = ctx.Snapshots.Current;
        if (snap == null) return;
        if (_pinLive) { PinnedLive(ctx, snap); return; }
        if (!_worldHover) return;
        var m = Raylib.GetMousePosition();
        double now = Raylib.GetTime();
        if (Vector2.DistanceSquared(m, _lastMouse) > 9) { _lastMouse = m; _restSince = now; _hoverIdx = -1; _pickCountdown = 0; return; }
        if (blocked || sel.IsDragging || sel.Placement.Active || now - _restSince < 0.35
            || Raylib.IsMouseButtonDown(MouseButton.Left) || Raylib.IsMouseButtonDown(MouseButton.Right))
        { _hoverIdx = -1; return; }
        if (--_pickCountdown <= 0)
        {
            _pickCountdown = 6;
            var pick = sel.PickUnit(m);
            _hoverIdx = pick?.Index ?? -1;
            _hoverGen = pick?.Gen ?? 0;
        }
        if (_hoverIdx < 0 || !snap.TryGetUnit(_hoverIdx, _hoverGen, out var v)) { _hoverIdx = -1; return; }
        RequestLive(ctx, snap, v, new Rectangle(m.X, m.Y, 0, 0), CardPlace.Cursor);
    }

    private static void PinnedLive(GameContext ctx, SimSnapshot snap)
    {
        // The unit whose screen position is nearest the centre (screenshots: --camera on it, --unit-card live).
        if (--_pickCountdown <= 0 || !snap.TryGetUnit(_hoverIdx, _hoverGen, out _))
        {
            _pickCountdown = 10;
            var c = new Vector2(Raylib.GetScreenWidth() * 0.5f, Raylib.GetScreenHeight() * 0.5f);
            float best = float.MaxValue;
            _hoverIdx = -1;
            for (int k = 0; k < snap.UnitCount; k++)
            {
                ref var u = ref snap.Units[k];
                var sp = Raylib.GetWorldToScreen(u.Pos, ctx.Camera.Camera);
                if (sp.X < 0 || sp.Y < 0 || sp.X > c.X * 2 || sp.Y > c.Y * 2) continue; // on screen only
                float d = Vector2.DistanceSquared(sp, c);
                if (d < best) { best = d; _hoverIdx = u.Index; _hoverGen = u.Gen; }
            }
        }
        if (_hoverIdx >= 0 && snap.TryGetUnit(_hoverIdx, _hoverGen, out var v))
        {
            var sp = Raylib.GetWorldToScreen(v.Pos, ctx.Camera.Camera);
            RequestLive(ctx, snap, v, new Rectangle(sp.X, sp.Y, 0, 0), CardPlace.Cursor);
        }
    }

    /// <summary>The live card of unit <paramref name="v"/>: its (variant) blueprint card plus health, veterancy, fuel, cargo.</summary>
    public static void RequestLive(GameContext ctx, SimSnapshot snap, in UnitView v, Rectangle anchor, CardPlace place)
    {
        var db = ctx.Db;
        var bp = db[v.Bp];
        int rel = v.Army == ctx.LocalArmy ? LiveUnitInfo.Own : ctx.AreEnemies(ctx.LocalArmy, v.Army) ? LiveUnitInfo.Enemy : LiveUnitInfo.Allied;
        string army = v.Army >= 0 && v.Army < snap.Armies.Length ? snap.Armies[v.Army].Name ?? "" : "";
        int cap = bp.Cargo?.Capacity ?? 0;
        var live = new LiveUnitInfo((int)MathF.Round(v.HealthFrac * v.MaxHealth), (int)MathF.Round(v.MaxHealth),
            (v.Flags & UnitFlags.UnderConstruction) != 0 ? (int)(Math.Clamp(v.BuildFrac, 0, 1) * 100) : 100, v.VetLevel, v.Kills, v.Fuel < 0 ? -1 : (int)MathF.Round(v.Fuel * 100),
            cap > 0 ? TransportInput.UsedSlots(snap, v.Index, v.Gen) : 0, cap, rel, army);
        _db = db;
        _anchor = anchor;
        _place = place;
        _cmp = -1;
        if (Ui.Alt && _base >= 0 && _base != v.Bp) { _bp = _base; _cmp = v.Bp; return; }
        if (!Ui.Alt) _base = v.Bp;
        _bp = v.Bp;
        _ctx = new CardContext(Live: live);
    }
}
