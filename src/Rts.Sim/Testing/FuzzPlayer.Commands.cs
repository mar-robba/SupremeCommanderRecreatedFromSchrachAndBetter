using System.Numerics;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Orders;
using Rts.Sim.Systems;
using Rts.Sim.World;

namespace Rts.Sim.Testing;

/// <summary>The command builders of <see cref="FuzzPlayer"/>, one per kind (order of <see cref="FuzzPlayer.KindNames"/>).</summary>
public sealed partial class FuzzPlayer
{
    private Command? Build(SimWorld w, int kind)
    {
        int a = CmdArmy(w);
        switch (kind)
        {
            case 0: return IssueOrder(w, a);
            case 1: return new StopCommand(a, Handles(w));
            case 2: return FactoryEnqueue(w, a);
            case 3:
            {
                var f = HandlesWhere(w, i => IsFactory(w, i));
                return new FactoryDequeueCommand(a, f, Blueprint(w, BuildOptions(w, f)), Count(5));
            }
            case 4: return new FactoryRepeatCommand(a, HandlesWhere(w, i => IsFactory(w, i)), _rng.Chance(0.5f));
            case 5: return new SelfDestructCommand(a, HandlesWhere(w, i => !IsSpared(w, i), 2));
            case 6: return new DebugSpawnCommand(a, Blueprint(w, NonVariants(w)), Pos(w), Count(2));
            case 7: return new GiveUnitsCommand(a, HandlesWhere(w, i => !IsSpared(w, i), 3), OtherArmy(w));
            case 8: return new GiveResourcesCommand(a, OtherArmy(w), Amount(0, 200), Amount(0, 1000));
            case 9: return new EnableCheatToolsCommand(a);
            case 10: return Enhance(w, a);
            case 11: return new RemoveEnhancementCommand(a, HandlesWhere(w, i => w.BpOf(i).IsEnhanceable), Enum<EnhancementSlot>(3));
            case 12: return new SetFireStateCommand(a, Handles(w), Enum<FireState>(3));
            case 13: return new SetPausedCommand(a, Handles(w), _rng.Chance(0.5f));
            case 14: return new SetSubmergedCommand(a, Handles(w), _rng.Chance(0.5f));
            case 15:
                // Only armies that do not exist: a valid PlayerLeft would end or hand over the army.
                return new PlayerLeftCommand(_rng.Chance(0.5f) ? -1 : w.Armies.Length + _rng.Range(0, 50), Enum<DropAction>(2));
            case 16: return new PlayerReturnedCommand(_bad && _rng.Chance(0.5f) ? w.Armies.Length + _rng.Range(0, 50) : Army);
            case 17: return new SetOverchargeCommand(a, Handles(w, 2), _rng.Chance(0.5f));
            case 18: return new MapPingCommand(a, Enum<PingKind>(3), Pos(w));
            case 19:
            {
                var hs = Handles(w, 3);
                return new MoveWaypointCommand(a, hs, Waypoint(w, hs), Pos(w));
            }
            case 20:
            {
                var hs = Handles(w, 3);
                return new DeleteWaypointCommand(a, hs, Waypoint(w, hs));
            }
            case 21:
            {
                var type = _bad ? Enum<OrderType>(17) : _rng.Chance(0.5f) ? OrderType.Move : OrderType.AttackMove;
                var from = Pos(w);
                var to = _bad ? Pos(w) : from + new Vector2(_rng.Range(-12f, 12f), _rng.Range(-12f, 12f));
                var facing = _rng.Chance(0.3f) ? Vector2.Zero : Pos(w) - from;
                return new FormationMoveCommand(a, Handles(w, 8), type, from, to, facing, _rng.Chance(0.3f));
            }
            case 22: return new SandboxSpawnCommand(a, OtherArmy(w), Blueprint(w, NonVariants(w)), Pos(w), Count(3), _rng.Chance(0.8f));
            case 23: return new SandboxToggleCommand(a, OtherArmy(w), Enum<SandboxToggle>(3), _rng.Chance(0.5f));
            case 24:
            {
                AiDifficulty? d = _rng.Chance(0.3f) ? null : (AiDifficulty)(_bad && _rng.Chance(0.3f) ? 7 : _rng.Range(0, 3));
                return new SandboxSetAiCommand(a, OtherArmy(w), _rng.Chance(0.5f), d);
            }
            case 25: return new SandboxSetVictoryCommand(a, _rng.Chance(0.5f));
            case 26:
                return new SandboxUnitActionCommand(a, Handles(w, 3), Enum<SandboxUnitAction>(6), Amount(0, 500),
                    _rng.Chance(0.5f) ? -1 : OtherArmy(w));
            case 27: return new SandboxClearAreaCommand(a, Pos(w), Amount(1, 12), _rng.Chance(0.5f) ? -1 : OtherArmy(w), _bad && _rng.Chance(0.2f));
            case 28:
                return new SandboxNukeCommand(a, Pos(w), _rng.Chance(0.5f), _rng.Chance(0.5f) ? 0 : Amount(1, 10),
                    _rng.Chance(0.5f) ? 0 : Amount(5, 20), _rng.Chance(0.5f) ? 0 : Amount(10, 500), _rng.Chance(0.5f) ? 0 : Amount(10, 200));
            case 29: return new UpgradeCommand(a, HandlesWhere(w, i => w.BpOf(i).UpgradesToIndex >= 0, 2));
            case 30: return new CancelUpgradeCommand(a, Handles(w, 2));
            case 31: return new SetSiloAutoCommand(a, HandlesWhere(w, i => w.BpOf(i).Silo != null), _rng.Chance(0.5f));
            case 32: return new SetEcoPriorityCommand(a, Handles(w), Enum<EcoPriority>(EcoPriorities.Count)); // (M2)
            case 33: return new SetFabricatorPolicyCommand(a, Amount(0, 0.6f)); // (M2)
            case 34: return new SetTargetPresetCommand(a, Handles(w), Enum<TargetPreset>(6)); // (M5)
            case 35: return new SetAutoOverchargeCommand(a, Handles(w, 2), _rng.Chance(0.5f)); // (M5)
            case 36: return AreaOrder(w, a); // (M6)
            case 37: // (M6)
                return new SetToggleCommand(a, _bad ? Handles(w) : HandlesWhere(w, i => w.BpOf(i).Toggles.Length > 0),
                    Enum<ToggleKind>(6), _rng.Chance(0.5f));
            default: return FactoryEdit(w, a); // (M6)
        }
    }

    /// <summary>(M6) An area command: plausible = one of the five area types over a circle of 2-40; invalid = any type,
    /// a NaN / negative / huge radius.</summary>
    private Command AreaOrder(SimWorld w, int a)
    {
        var type = _bad ? Enum<OrderType>(17) : _rng.Range(0, 5) switch
        {
            0 => OrderType.Reclaim, 1 => OrderType.Repair, 2 => OrderType.Guard, 3 => OrderType.Capture, _ => OrderType.Attack,
        };
        return new AreaOrderCommand(a, Handles(w, 6), type, Pos(w), Amount(2, 40), _rng.Chance(0.3f), _rng.Chance(0.3f));
    }

    /// <summary>(M6) A factory queue edit: plausible indices inside the first factory's queue; invalid = any.</summary>
    private Command FactoryEdit(SimWorld w, int a)
    {
        var f = HandlesWhere(w, i => IsFactory(w, i), 2);
        int len = 0;
        foreach (var h in f)
            if (w.Units.IsActive(h) && w.Units.Factory[h.Index].Queue is { } q) { len = q.Count; break; }
        int Index() => _bad && _rng.Chance(0.4f) ? _rng.Range(-5, 200) : _rng.Range(0, Math.Max(1, len));
        return new FactoryEditCommand(a, f, Enum<FactoryEdit>(3), Index(), Index(), Blueprint(w, BuildOptions(w, f)),
            _bad ? Count(5) : _rng.Range(0, 5));
    }

    private Command? IssueOrder(SimWorld w, int a)
    {
        var u = w.Units;
        bool queue = _rng.Chance(0.3f);
        if (_bad)
        {
            var hs = Handles(w);
            var o = new Order
            {
                Type = Enum<OrderType>(17), Pos = Pos(w), Target = Target(w), BlueprintIndex = Blueprint(w, []),
                Heading = _rng.Chance(0.2f) ? float.NaN : _rng.Range(-10f, 10f), Spawned = UnitHandle.None, Aux = Pos(w),
            };
            if (_rng.Chance(0.2f)) o.FormationOffset = Pos(w);
            return new IssueOrderCommand(a, hs, o, queue);
        }
        int i = OwnUnit();
        if (i < 0) return null;
        var bp = w.BpOf(i);
        var h = new[] { u.HandleOf(i) };
        Order order;
        if (bp.BuildIndices.Length > 0 && (bp.IsMobile || bp.IsStation) && _rng.Chance(0.5f))
        {
            var p = Pos(w);
            order = Order.BuildAt(bp.BuildIndices[_rng.Range(0, bp.BuildIndices.Length)],
                new Vector2(MathF.Round(p.X) + 0.5f, MathF.Round(p.Y) + 0.5f), _rng.Range(0, 4) * 1.5707964f);
        }
        else if (Strategic.SiloSystem.IsLauncher(bp) && _rng.Chance(0.5f)) order = Order.LaunchAt(Pos(w));
        else if (bp.Teleport != null && _rng.Chance(0.2f)) order = Order.TeleportTo(Pos(w));
        else
        {
            order = _rng.Range(0, 10) switch
            {
                0 or 1 or 2 => Order.MoveTo(Pos(w)),
                3 or 4 => Order.AttackMoveTo(Pos(w)),
                5 => Order.AttackUnit(Target(w)),
                6 => Order.PatrolTo(Pos(w)),
                7 => _rng.Chance(0.5f) ? Order.GuardUnit(Target(w)) : Order.RepairUnit(Target(w)),
                8 => _rng.Chance(0.5f) ? Order.ReclaimAt(Target(w), Pos(w)) : Order.CaptureUnit(Target(w)),
                _ => new Order // transport and dock orders: the sim decides whether they apply
                {
                    Type = (OrderType)_rng.Range((int)OrderType.Load, (int)OrderType.Dock + 1),
                    Pos = Pos(w), Target = Target(w), BlueprintIndex = -1, Spawned = UnitHandle.None,
                },
            };
        }
        return new IssueOrderCommand(a, h, order, queue);
    }

    private Command FactoryEnqueue(SimWorld w, int a)
    {
        var f = HandlesWhere(w, i => IsFactory(w, i), 2);
        return new FactoryEnqueueCommand(a, f, Blueprint(w, BuildOptions(w, f)), Count(4));
    }

    private Command Enhance(SimWorld w, int a)
    {
        var hs = HandlesWhere(w, i => w.BpOf(i).IsEnhanceable, 2);
        string id = "";
        if (_bad && _rng.Chance(0.5f))
            id = _rng.Range(0, 3) switch { 0 => "NoSuchEnhancement", 1 => "", _ => AnyEnhancementId(w) };
        else
        {
            foreach (var h in hs)
                if (w.Units.IsActive(h) && w.BpOf(h.Index).Enhancements is { Length: > 0 } en) { id = en[_rng.Range(0, en.Length)].Id; break; }
            if (id.Length == 0) id = AnyEnhancementId(w);
        }
        return new EnhanceCommand(a, hs, id);
    }

    private string AnyEnhancementId(SimWorld w)
    {
        for (int tries = 0; tries < 16; tries++)
        {
            var bp = w.Blueprints[_rng.Range(0, w.Blueprints.Count)];
            if (bp.Enhancements.Length > 0) return bp.Enhancements[_rng.Range(0, bp.Enhancements.Length)].Id;
        }
        return "NoSuchEnhancement";
    }

    /// <summary>A waypoint of the first live unit's queue (plausible), else any position.</summary>
    private Vector2 Waypoint(SimWorld w, UnitHandle[] hs)
    {
        if (!_bad || _rng.Chance(0.5f))
            foreach (var h in hs)
            {
                if (!w.Units.IsActive(h)) continue;
                var q = w.Units.Orders[h.Index].AsSpan();
                if (q.Length > 0) return q[_rng.Range(0, q.Length)].Destination;
            }
        return Pos(w);
    }

    private static bool IsFactory(SimWorld w, int i) => w.BpOf(i).IsStructure && w.BpOf(i).BuildIndices.Length > 0;

    private bool IsSpared(SimWorld w, int i) =>
        SpareCommander && (uint)Army < (uint)w.Armies.Length && w.Armies[Army].Commander.Index == i;

    private static int[] BuildOptions(SimWorld w, UnitHandle[] hs)
    {
        foreach (var h in hs)
            if (w.Units.IsActive(h) && w.BpOf(h.Index).BuildIndices.Length > 0) return w.BpOf(h.Index).BuildIndices;
        return [];
    }

    [ThreadStatic, Persistence.NoSave] private static int[]? t_nonVariants;
    [ThreadStatic, Persistence.NoSave] private static BlueprintDb? t_nonVariantsDb;

    private static int[] NonVariants(SimWorld w)
    {
        if (t_nonVariants == null || !ReferenceEquals(t_nonVariantsDb, w.Blueprints))
        {
            var list = new List<int>();
            for (int b = 0; b < w.Blueprints.Count; b++)
                if (!w.Blueprints[b].IsVariant) list.Add(b);
            t_nonVariants = list.ToArray();
            t_nonVariantsDb = w.Blueprints;
        }
        return t_nonVariants;
    }
}
