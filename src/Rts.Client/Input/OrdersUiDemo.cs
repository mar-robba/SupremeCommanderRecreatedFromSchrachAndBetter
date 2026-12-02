using System.Globalization;
using System.Numerics;
using Rts.Sim.Core;
using Rts.Sim.Orders;

namespace Rts.Client.Input;

/// <summary>
/// (7b) Screenshot hooks for the order-editing UI (cheats on, e.g. with --demo):
/// <c>--ui-formation x1,z1:x2,z2</c> spawns 8 own tanks in front of the line, selects them and shows the right-drag
/// line formation preview frozen (facing away from the camera); <c>--ui-waypoints x,z</c> spawns 6 own tanks at x,z,
/// queues four waypoints for them and shows the second one being dragged. Positions are printed; aim with --camera.
/// </summary>
public sealed class OrdersUiDemo
{
    private readonly GameContext _ctx;
    private readonly SelectionController _sel;
    private readonly (Vector2 From, Vector2 To)? _line;
    private readonly Vector2? _wp;
    private int _frame, _step;
    private Vector2 _spawn;
    private Vector2[] _route = [];

    public static OrdersUiDemo? Create(GameContext ctx, SelectionController sel, ClientOptions o)
    {
        if (o.UiFormation == null && o.UiWaypoints == null && o.UiPings == null && o.UiOrders == null) return null;
        return new OrdersUiDemo(ctx, sel, o);
    }

    private OrdersUiDemo(GameContext ctx, SelectionController sel, ClientOptions o)
    {
        _ctx = ctx;
        _sel = sel;
        if (o.UiFormation?.Split(':') is [var a, var b] && Xz(a) is Vector2 fa && Xz(b) is Vector2 fb) _line = (fa, fb);
        if (o.UiWaypoints != null) _wp = Xz(o.UiWaypoints);
        if (o.UiPings != null) _ping = Xz(o.UiPings);
        if (o.UiOrders != null) _orders = Xz(o.UiOrders);
    }

    private Vector2? _ping;
    private bool _pinged;

    /// <summary>(7b) --ui-pings x,z: tick 50 = 4 enemy tanks on the local start (off-screen attack: toast + minimap
    /// flash), tick 40 = alert / move / attack pings around x,z (aim the camera there).</summary>
    private void PingDemo(Vector2 p)
    {
        int tank = _ctx.Db.IndexOf("uef_t1_tank"), army = _ctx.LocalArmy;
        var snap = _ctx.Snapshots.Current;
        if (_step == 0 && snap.Tick >= 50 && tank >= 0 && snap.Armies.Length > 1)
        {
            var start = _ctx.Terrain.StartPositions[army % _ctx.Terrain.StartPositions.Length];
            _ctx.Runner.Enqueue(new DebugSpawnCommand((army + 1) % snap.Armies.Length, tank, new Vector2(start.X + 6, start.Y + 6), 4));
            Console.WriteLine($"[ui-pings] enemy tanks at {start.X + 6:F0},{start.Y + 6:F0}");
            _step = 1;
        }
        if (!_pinged && snap.Tick >= 40)
        {
            _pinged = true;
            _ctx.Runner.Enqueue(new MapPingCommand(army, PingKind.Alert, p));
            _ctx.Runner.Enqueue(new MapPingCommand(army, PingKind.Move, p + new Vector2(16, 4)));
            _ctx.Runner.Enqueue(new MapPingCommand(army, PingKind.Attack, p + new Vector2(6, 14)));
            Console.WriteLine($"[ui-pings] pings at {p.X:F0},{p.Y:F0}");
        }
    }

    private Vector2? _orders;

    /// <summary>(I3) --ui-orders x,z: 10 tanks with 4 queued orders each (move, attack-move, 2 patrol legs), 3 engineers with
    /// 6 queued power generators each and a land factory with a rally point; selects 5 tanks, the engineers and the
    /// factory and draws the other queues as if Shift were held (Rendering/OrderOverlay.ForceShift).</summary>
    private void OrdersDemo(Vector2 p)
    {
        int army = _ctx.LocalArmy;
        var snap = _ctx.Snapshots.Current;
        if (army < 0 || army >= snap.Armies.Length) return;
        string fac = snap.Armies[army].Faction;
        var db = _ctx.Db;
        int tank = db.Factions.RoleBlueprint(fac, Rts.Sim.Data.FactionRoles.TankT1), eng = db.Factions.RoleBlueprint(fac, Rts.Sim.Data.FactionRoles.EngineerT1);
        int fact = db.Factions.RoleBlueprint(fac, Rts.Sim.Data.FactionRoles.LandFactoryT1), pgen = db.Factions.RoleBlueprint(fac, Rts.Sim.Data.FactionRoles.PgenT1);
        if (tank < 0 || eng < 0 || fact < 0 || pgen < 0) { _orders = null; return; }
        if (_step == 0 && _frame >= 5)
        {
            _ctx.Runner.Enqueue(new DebugSpawnCommand(army, tank, p, 10));
            _ctx.Runner.Enqueue(new DebugSpawnCommand(army, eng, p + new Vector2(-14, 16), 3));
            _ctx.Runner.Enqueue(new DebugSpawnCommand(army, fact, p + new Vector2(-24, -8), 1));
            Rendering.OrderOverlay.ForceShift = true;
            Console.WriteLine($"[ui-orders] queues at {p.X:F0},{p.Y:F0}");
            _step = 1;
            return;
        }
        if (_step != 1) return;
        var tanks = new List<UnitHandle>();
        var engs = new List<UnitHandle>();
        UnitHandle factory = UnitHandle.None;
        bool haveFactory = false;
        for (int k = 0; k < snap.UnitCount; k++)
        {
            ref var v = ref snap.Units[k];
            if (v.Army != army || Vector2.Distance(new Vector2(v.Pos.X, v.Pos.Z), p) > 40f) continue;
            if (v.Bp == tank) tanks.Add(new UnitHandle(v.Index, v.Gen));
            else if (v.Bp == eng) engs.Add(new UnitHandle(v.Index, v.Gen));
            else if (v.Bp == fact) { factory = new UnitHandle(v.Index, v.Gen); haveFactory = true; }
        }
        if (tanks.Count < 10 || engs.Count < 3 || !haveFactory) return;
        for (int i = 0; i < tanks.Count; i++)
        {
            var u = new[] { tanks[i] };
            var o = p + new Vector2(10 + i * 2.5f, -6 + i * 1.5f);
            _ctx.Runner.Enqueue(new IssueOrderCommand(army, u, Order.MoveTo(o + new Vector2(14, 0)), false));
            _ctx.Runner.Enqueue(new IssueOrderCommand(army, u, Order.AttackMoveTo(o + new Vector2(24, 10)), true));
            _ctx.Runner.Enqueue(new IssueOrderCommand(army, u, Order.PatrolTo(o + new Vector2(34, -2)), true));
            _ctx.Runner.Enqueue(new IssueOrderCommand(army, u, Order.PatrolTo(o + new Vector2(30, -16)), true));
        }
        for (int e = 0; e < engs.Count; e++)
            for (int b = 0; b < 6; b++)
                _ctx.Runner.Enqueue(new IssueOrderCommand(army, [engs[e]], Order.BuildAt(pgen, p + new Vector2(-30 + b * 5, 30 + e * 6)), b > 0));
        _ctx.Runner.Enqueue(new IssueOrderCommand(army, [factory], Order.MoveTo(p + new Vector2(-6, -26)), false));
        _sel.Selected.Clear();
        _sel.Selected.AddRange(tanks.Take(5));
        _sel.Selected.AddRange(engs);
        _sel.Selected.Add(factory);
        Console.WriteLine($"[ui-orders] {tanks.Count} tanks x 4 orders, {engs.Count} engineers x 6 builds, factory rally");
        _step = 3;
    }

    private static Vector2? Xz(string s) =>
        s.Split(',') is [var x, var z] && float.TryParse(x, CultureInfo.InvariantCulture, out float fx)
        && float.TryParse(z, CultureInfo.InvariantCulture, out float fz) ? new Vector2(fx, fz) : null;

    /// <summary>Per frame, before the selection's input handling.</summary>
    public void Update()
    {
        _frame++;
        if (_ping is Vector2 pp) { PingDemo(pp); return; }
        if (_orders is Vector2 op) { OrdersDemo(op); return; }
        if (_step >= 3 || _frame > 900) return;
        int army = _ctx.LocalArmy;
        int tank = _ctx.Db.IndexOf("uef_t1_tank");
        if (tank < 0) { _step = 3; return; }
        if (_step == 0 && _frame >= 5)
        {
            if (_line is var (from, to))
            {
                var mid = (from + to) * 0.5f;
                _spawn = mid - Facing(from, to) * 14f;
                _ctx.Runner.Enqueue(new DebugSpawnCommand(army, tank, _spawn, 8));
            }
            else if (_wp is Vector2 p)
            {
                _spawn = p;
                _ctx.Runner.Enqueue(new DebugSpawnCommand(army, tank, _spawn, 6));
                _route = [p + new Vector2(14, 2), p + new Vector2(24, 14), p + new Vector2(16, 26), p + new Vector2(2, 22)];
            }
            Console.WriteLine($"[ui-orders] {(_line != null ? "formation" : "waypoints")}: tanks at {_spawn.X:F0},{_spawn.Y:F0}");
            _step = 1;
            return;
        }
        if (_step == 1)
        {
            var snap = _ctx.Snapshots.Current;
            var picked = new List<UnitHandle>();
            for (int k = 0; k < snap.UnitCount; k++)
            {
                ref var v = ref snap.Units[k];
                if (v.Army == army && v.Bp == tank && Vector2.Distance(new Vector2(v.Pos.X, v.Pos.Z), _spawn) < 22f)
                    picked.Add(new UnitHandle(v.Index, v.Gen));
            }
            if (picked.Count == 0) return;
            _sel.Selected.Clear();
            _sel.Selected.AddRange(picked);
            Console.WriteLine($"[ui-orders] selected {picked.Count} tanks");
            if (_line is var (from, to)) { _sel.Formation.Freeze(from, to, Facing(from, to), OrderType.Move); _step = 3; return; }
            var units = picked.ToArray();
            for (int k = 0; k < _route.Length; k++)
            {
                var order = k == 2 ? Order.AttackMoveTo(_route[k]) : Order.MoveTo(_route[k]);
                _ctx.Runner.Enqueue(new IssueOrderCommand(army, units, order, k > 0));
            }
            _step = 2;
            return;
        }
        if (_step == 2)
        {
            _sel.Waypoints.Freeze(_route[1], _route[1] + new Vector2(9, -5));
            if (_sel.Waypoints.Dragging != null) _step = 3;
        }
    }

    /// <summary>Ground-line normal facing away from the camera (as a left→right screen drag).</summary>
    private Vector2 Facing(Vector2 from, Vector2 to)
    {
        var cam = _ctx.Camera.Camera;
        var fwd3 = cam.Target - cam.Position;
        var right3 = Vector3.Cross(fwd3, cam.Up);
        var fwd = Vector2.Normalize(new Vector2(fwd3.X, fwd3.Z));
        var right = Vector2.Normalize(new Vector2(right3.X, right3.Z));
        return OrderEditMath.FacingFromDrag(Vector2.Zero, new Vector2(100, 0), from, to, right, fwd);
    }
}
