using System.Numerics;
using Rts.Sim.Combat;
using Rts.Sim.Orders;
using Rts.Sim.Systems;
using Rts.Sim.Testing;
using Rts.Sim.World;
using Rts.Sim.Core;

namespace Rts.Sim.Scenario;

/// <summary>Scenario lines -> commands on the world, and the expectation checks.</summary>
public static partial class ScenarioRunner
{
    public sealed partial class RunState
    {
        /// <summary>Active units a selector picks right now (store order, so deterministic).</summary>
        internal List<UnitHandle> Pick(UnitSelector s)
        {
            var u = w.Units;
            var list = new List<UnitHandle>();
            if (s.Kind == SelectKind.Selection)
            {
                foreach (var h in _selection) if (u.IsActive(h)) list.Add(h);
                return list;
            }
            var cmd = (uint)s.Army < (uint)w.Armies.Length ? w.Armies[s.Army].Commander : UnitHandle.None;
            for (int i = 0; i < u.Alive.Length; i++)
            {
                if (!u.IsActive(i) || u.Army[i] != s.Army) continue;
                var bp = db[u.Bp[i]];
                bool ok = s.Kind switch
                {
                    SelectKind.All => true,
                    SelectKind.Commander => u.HandleOf(i).Equals(cmd),
                    SelectKind.Structures => bp.IsStructure,
                    SelectKind.Mobile => bp.IsMobile,
                    _ => Array.IndexOf(s.Blueprints, u.Bp[i]) >= 0,
                };
                if (!ok || (s.Near is Vector2 c && DMath.DistanceSquared(u.Pos[i], c) > s.Radius * s.Radius)) continue;
                list.Add(u.HandleOf(i));
                if (s.Max > 0 && list.Count >= s.Max) break;
            }
            return list;
        }

        /// <summary>The target unit of a line: of the target set, the nearest to the first unit acting.</summary>
        private UnitHandle TargetOf(UnitSelector t, List<UnitHandle> units)
        {
            var c = Pick(t);
            if (c.Count == 0) return UnitHandle.None;
            var from = units.Count > 0 ? w.Units.Pos[units[0].Index] : w.Units.Pos[c[0].Index];
            return c.OrderBy(h => DMath.DistanceSquared(w.Units.Pos[h.Index], from)).ThenBy(h => h.Index).First();
        }

        internal void Execute(ScenarioLine line, List<Command> cmds)
        {
            int before = cmds.Count;
            var s = line.Step;
            if (s.Console != null) Console(s.Console, cmds);
            else Verb(s, cmds);
            if (cmds.Count == before) res.Notes.Add($"{f.Path}:{line.Line}: '{line.Text}' sent nothing at tick {w.Tick}");
        }

        private void Console(ConsoleAction a, List<Command> cmds)
        {
            var sb = SandboxSystem.StateOf(w)!;
            switch (a)
            {
                case SpawnAction sp: cmds.Add(new SandboxSpawnCommand(0, sp.Army, sp.Blueprint, sp.At!.Value, sp.Count, Complete: !sp.Site)); break;
                case NukeAction n: cmds.Add(new SandboxNukeCommand(0, n.At!.Value, n.Instant)); break;
                case ToggleAction t:
                {
                    int r = t.Army < 0 ? 0 : t.Army;
                    var arr = t.Toggle switch { SandboxToggle.InfiniteResources => sb.InfiniteResources, SandboxToggle.InstantBuild => sb.InstantBuild, _ => sb.BuildAnywhere };
                    cmds.Add(new SandboxToggleCommand(0, t.Army, t.Toggle, t.On ?? !arr[r]));
                    break;
                }
                case AiAction ai:
                    for (int k = 0; k < w.Armies.Length; k++)
                        if (ai.Army == k || (ai.Army < 0 && k != 0)) cmds.Add(new SandboxSetAiCommand(0, k, ai.On, ai.Difficulty));
                    break;
                case UnitActionAction ua:
                {
                    var units = Pick(new UnitSelector(0, SelectKind.Selection, [], null, 0, 0, ""));
                    if (units.Count > 0) cmds.Add(new SandboxUnitActionCommand(0, units.ToArray(), ua.Action, ua.Amount, ua.TargetArmy));
                    break;
                }
                case ClearAction c: cmds.Add(new SandboxClearAreaCommand(0, c.At!.Value, c.Radius)); break;
                case VictoryAction v: cmds.Add(new SandboxSetVictoryCommand(0, v.On)); break;
                case OverchargeAction oc:
                    for (int k = 0; k < w.Armies.Length; k++)
                    {
                        if (oc.Army >= 0 && k != oc.Army) continue;
                        var units = Pick(new UnitSelector(k, SelectKind.All, [], null, 0, 0, "")).Where(h => w.Units.IsComplete(h.Index) && db[w.Units.Bp[h.Index]].Weapons.Any(x => x.Overcharge != null)).ToArray();
                        if (units.Length > 0) cmds.Add(new SetOverchargeCommand(k, units, oc.On));
                    }
                    break;
                case TeleportAction ta:
                    for (int k = 0; k < w.Armies.Length; k++)
                    {
                        if (ta.Army >= 0 && k != ta.Army) continue;
                        var units = Pick(new UnitSelector(k, SelectKind.All, [], null, 0, 0, "")).Where(h => w.Units.IsComplete(h.Index) && db[w.Units.Bp[h.Index]].Teleport != null).ToArray();
                        if (units.Length > 0) cmds.Add(new IssueOrderCommand(k, units, Order.TeleportTo(w.Terrain.Clamp(ta.At, 1f)), false));
                    }
                    break;
                case KillAreaAction ka:
                {
                    var units = new List<UnitHandle>();
                    for (int i = 0; i < w.Units.Alive.Length; i++)
                        if (w.Units.IsActive(i) && DMath.DistanceSquared(w.Units.Pos[i], ka.At) <= ka.Radius * ka.Radius) units.Add(w.Units.HandleOf(i));
                    if (units.Count > 0) cmds.Add(new SandboxUnitActionCommand(0, units.ToArray(), SandboxUnitAction.Kill, 0, -1));
                    break;
                }
                case GroupAction g: Group(g, cmds); break;
            }
        }

        private void Group(GroupAction g, List<Command> cmds)
        {
            var file = ScenarioFile.LoadGroups();
            var group = file?.Groups.Find(x => string.Equals(x.Id, g.GroupId, StringComparison.OrdinalIgnoreCase));
            if (group == null) return;
            string Faction(int army, string? asked) =>
                asked != null && group.OfferedFor(asked) ? asked : group.OfferedFor(w.Armies[army].Faction) ? w.Armies[army].Faction : group.Faction ?? db.Factions.All[0].Id;
            var at = w.Terrain.Clamp(g.At!.Value, 2f);
            var d = new Vector2(w.Terrain.Width * 0.5f, w.Terrain.Height * 0.5f) - at;
            var facing = DMath.LengthSquared(d) > 1f ? DMath.Normalize(d) : new Vector2(1, 0);
            var main = GroupLayout.Place(group, db, Faction(g.Army, g.Faction), at, facing);
            cmds.AddRange(GroupLayout.Commands(main, 0, g.Army));
            if (!g.Mirror) return;
            int enemy = g.Army != 0 ? 0 : (w.Armies.Length > 1 ? 1 : -1);
            if (enemy < 0) return;
            var mirror = GroupLayout.Place(group, db, Faction(enemy, null), GroupLayout.MirrorOrigin(main, at, facing), -facing);
            cmds.AddRange(GroupLayout.Commands(mirror, 0, enemy));
        }

        private void Verb(ScenarioStep s, List<Command> cmds)
        {
            var units = Pick(s.Sel!);
            var arr = units.ToArray();
            int a = s.Army;
            switch (s.Verb)
            {
                case ScenarioVerb.Select: _selection = arr; return;
                case ScenarioVerb.GiveResources: cmds.Add(new GiveResourcesCommand(a, s.ToArmy, s.Mass, s.Energy)); return;
                case ScenarioVerb.Ping: cmds.Add(new MapPingCommand(a, (PingKind)s.Value, s.P1)); return;
                case ScenarioVerb.Cheats: cmds.Add(new EnableCheatToolsCommand(a)); return;
                case ScenarioVerb.Leave: cmds.Add(new PlayerLeftCommand(a, (DropAction)s.Value)); return;
                case ScenarioVerb.Return: cmds.Add(new PlayerReturnedCommand(a)); return;
                case ScenarioVerb.DebugSpawn: cmds.Add(new DebugSpawnCommand(a, s.Bp, s.P1, s.Value)); return;
                case ScenarioVerb.FabPolicy: cmds.Add(new SetFabricatorPolicyCommand(a, s.Mass)); return;
            }
            if (arr.Length == 0) return;
            switch (s.Verb)
            {
                case ScenarioVerb.Order:
                {
                    var t = s.Target != null ? TargetOf(s.Target, units) : UnitHandle.None;
                    if (s.Target != null && t.Equals(UnitHandle.None) && s.Order != OrderType.Dock) return;
                    var o = s.Order switch
                    {
                        OrderType.Move => Order.MoveTo(s.P1), OrderType.AttackMove => Order.AttackMoveTo(s.P1),
                        OrderType.Patrol => Order.PatrolTo(s.P1), OrderType.Launch => Order.LaunchAt(s.P1),
                        OrderType.Teleport => Order.TeleportTo(s.P1), OrderType.Attack => Order.AttackUnit(t),
                        OrderType.Guard => Order.GuardUnit(t), OrderType.Repair => Order.RepairUnit(t),
                        OrderType.Capture => Order.CaptureUnit(t),
                        OrderType.Reclaim => Order.ReclaimAt(t, t.Equals(UnitHandle.None) ? s.P1 : w.Units.Pos[t.Index]),
                        OrderType.Build => Order.BuildAt(s.Bp, s.P1, s.Mass),
                        _ => new Order { Type = s.Order, Pos = s.P1, Aux = s.P2, Target = t, BlueprintIndex = -1, Spawned = UnitHandle.None },
                    };
                    cmds.Add(new IssueOrderCommand(a, arr, o, s.Flag));
                    break;
                }
                case ScenarioVerb.Stop: cmds.Add(new StopCommand(a, arr)); break;
                case ScenarioVerb.Formation:
                {
                    var facing = new Vector2(s.Mass, s.Energy);
                    if (DMath.LengthSquared(facing) < 1e-6f) { var d = s.P2 - s.P1; facing = DMath.LengthSquared(d) > 1e-6f ? DMath.Normalize(new Vector2(-d.Y, d.X)) : new Vector2(1, 0); }
                    cmds.Add(new FormationMoveCommand(a, arr, s.Order, s.P1, s.P2, facing, s.Flag));
                    break;
                }
                case ScenarioVerb.FireState: cmds.Add(new SetFireStateCommand(a, arr, (FireState)s.Value)); break;
                case ScenarioVerb.Submerge: cmds.Add(new SetSubmergedCommand(a, arr, s.Flag)); break;
                case ScenarioVerb.Paused: cmds.Add(new SetPausedCommand(a, arr, s.Flag)); break;
                case ScenarioVerb.Priority: cmds.Add(new SetEcoPriorityCommand(a, arr, (Systems.EcoPriority)s.Value)); break;
                case ScenarioVerb.Preset: cmds.Add(new SetTargetPresetCommand(a, arr, (TargetPreset)s.Value)); break; // (M5)
                case ScenarioVerb.AutoOvercharge: cmds.Add(new SetAutoOverchargeCommand(a, arr, s.Flag)); break; // (M5)
                case ScenarioVerb.GiveUnits: cmds.Add(new GiveUnitsCommand(a, arr, s.ToArmy)); break;
                case ScenarioVerb.Enqueue: cmds.Add(new FactoryEnqueueCommand(a, arr, s.Bp, s.Value)); break;
                case ScenarioVerb.Dequeue: cmds.Add(new FactoryDequeueCommand(a, arr, s.Bp, s.Value)); break;
                case ScenarioVerb.SiloAuto: cmds.Add(new SetSiloAutoCommand(a, arr, s.Flag)); break; // (A14)
                case ScenarioVerb.Repeat: cmds.Add(new FactoryRepeatCommand(a, arr, s.Flag)); break;
                case ScenarioVerb.SelfDestruct: cmds.Add(new SelfDestructCommand(a, arr)); break;
                case ScenarioVerb.Enhance: cmds.Add(new EnhanceCommand(a, arr, s.Text!)); break;
                case ScenarioVerb.Unenhance: cmds.Add(new RemoveEnhancementCommand(a, arr, (Data.EnhancementSlot)s.Value)); break;
                case ScenarioVerb.Upgrade: cmds.Add(new UpgradeCommand(a, arr)); break;
                case ScenarioVerb.CancelUpgrade: cmds.Add(new CancelUpgradeCommand(a, arr)); break;
                case ScenarioVerb.WaypointMove: cmds.Add(new MoveWaypointCommand(a, arr, s.P1, s.P2)); break;
                case ScenarioVerb.WaypointDelete: cmds.Add(new DeleteWaypointCommand(a, arr, s.P1)); break;
                case ScenarioVerb.Area: cmds.Add(new AreaOrderCommand(a, arr, s.Order, s.P1, s.Mass, s.Flag, s.Value == 1)); break; // (M6)
                case ScenarioVerb.Toggle: cmds.Add(new SetToggleCommand(a, arr, (ToggleKind)s.Value, s.Flag)); break; // (M6)
                case ScenarioVerb.QueueEdit: // (M6)
                    cmds.Add(new FactoryEditCommand(a, arr, (FactoryEdit)s.Value, s.Index, s.ToIndex, s.Bp, s.Count));
                    break;
            }
        }

        /// <summary>Whether an expectation holds now; <paramref name="seen"/> = what was measured.</summary>
        internal bool Holds(Expectation e, out string seen)
        {
            double v;
            switch (e.Kind)
            {
                case ExpectKind.Dead:
                    // (A7) an absence needs the thing to have existed: "dead X" before a spawn job placed X is not a pass
                    v = Pick(e.Sel!).Count;
                    if (v > 0) _existed[f.Expectations.IndexOf(e)] = true;
                    seen = v == 0 && !_existed[f.Expectations.IndexOf(e)] ? "never existed" : $"{v} alive";
                    return v == 0 && _existed[f.Expectations.IndexOf(e)];
                case ExpectKind.Alive: v = Pick(e.Sel!).Count; seen = $"{v} alive"; return v > 0;
                case ExpectKind.Count: v = Pick(e.Sel!).Count; break;
                case ExpectKind.Coverage:
                {
                    var t = new CoverageTotals();
                    t.Add(SimCoverage.Of(w), db);
                    v = t.Count(e.Key!);
                    break;
                }
                case ExpectKind.Resources: v = e.Energy ? w.Armies[e.Army].Eco.Energy : w.Armies[e.Army].Eco.Mass; break;
                case ExpectKind.InsideMap:
                {
                    int n = 0;
                    for (int i = 0; i < w.Units.Alive.Length; i++)
                        if (w.Units.IsActive(i) && (e.Army < 0 || w.Units.Army[i] == e.Army) && !w.Terrain.InBounds(w.Units.Pos[i])) n++;
                    seen = $"{n} outside";
                    return n == 0;
                }
                case ExpectKind.Invariants:
                {
                    var r = _inv.Check(w);
                    seen = string.Join("; ", r.Failures.Select(x => x.Name));
                    return r.Ok;
                }
                case ExpectKind.Winner:
                {
                    int team = e.Army < 0 ? -1 : w.Armies[e.Army].Team;
                    seen = $"winning team {w.WinningTeam}";
                    return e.Army < 0 ? w.WinningTeam < 0 : w.WinningTeam == team;
                }
                default: seen = w.Armies[e.Army].Defeated ? "defeated" : "not defeated"; return w.Armies[e.Army].Defeated;
            }
            seen = v.ToString(System.Globalization.CultureInfo.InvariantCulture);
            return e.Op switch
            {
                ">=" => v >= e.Value, "<=" => v <= e.Value, ">" => v > e.Value, "<" => v < e.Value,
                "!=" => v != e.Value, _ => v == e.Value,
            };
        }
    }
}
