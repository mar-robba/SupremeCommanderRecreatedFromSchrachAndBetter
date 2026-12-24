using System.Numerics;
using Rts.Sim.Data;
using Rts.Sim.Orders;
using Rts.Sim.Testing;

namespace Rts.Sim.Scenario;

/// <summary>The body of a scenario file: timed lines (console verbs or scenario verbs) and expectations.</summary>
public sealed partial class ScenarioFile
{
    /// <summary>The scenario verb of a word, null = a console verb.</summary>
    public static ScenarioVerb? VerbOf(string w) => w switch
    {
        "select" => ScenarioVerb.Select, "order" => ScenarioVerb.Order, "stop" => ScenarioVerb.Stop,
        "formation" => ScenarioVerb.Formation, "firestate" => ScenarioVerb.FireState, "submerge" => ScenarioVerb.Submerge,
        "paused" => ScenarioVerb.Paused, "giveunits" => ScenarioVerb.GiveUnits, "giveres" => ScenarioVerb.GiveResources,
        "ping" => ScenarioVerb.Ping, "enqueue" => ScenarioVerb.Enqueue, "dequeue" => ScenarioVerb.Dequeue,
        "repeat" => ScenarioVerb.Repeat, "selfdestruct" => ScenarioVerb.SelfDestruct, "enhance" => ScenarioVerb.Enhance,
        "unenhance" => ScenarioVerb.Unenhance, "upgrade" => ScenarioVerb.Upgrade, "cancelupgrade" => ScenarioVerb.CancelUpgrade,
        "waypoint-move" => ScenarioVerb.WaypointMove, "waypoint-delete" => ScenarioVerb.WaypointDelete,
        "cheats" => ScenarioVerb.Cheats, "leave" => ScenarioVerb.Leave, "return" => ScenarioVerb.Return,
        "debugspawn" => ScenarioVerb.DebugSpawn,
        "priority" => ScenarioVerb.Priority, "fabpolicy" => ScenarioVerb.FabPolicy,
        "preset" => ScenarioVerb.Preset, "autooc" => ScenarioVerb.AutoOvercharge, // (M5)
        "silo-auto" => ScenarioVerb.SiloAuto, // (A14)
        "area" => ScenarioVerb.Area, "toggle" => ScenarioVerb.Toggle, "queue-edit" => ScenarioVerb.QueueEdit, // (M6)
        _ => null,
    };

    private ScenarioStep ParseStep(string text, ConsoleContext ctx, BlueprintDb db, Func<string, string> err)
    {
        var tok = text.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        if (VerbOf(tok[0].ToLowerInvariant()) is not ScenarioVerb verb)
        {
            var r = ConsoleGrammar.Sim.Parse(text, ctx);
            if (r.Error != null) throw new ScenarioParseException(err(r.Error));
            if (r.Action is WaitAction) throw new ScenarioParseException(err("wait: a scenario times its lines with 'at T:'"));
            if (r.Action is SpawnAction { At: null } or NukeAction { At: null } or ClearAction { At: null } or GroupAction { At: null })
                throw new ScenarioParseException(err($"{tok[0]}: a scenario line needs a position (at x,z)"));
            return new ScenarioStep(r.Action);
        }
        if (tok.Count < 2) throw new ScenarioParseException(err($"{tok[0]}: expected an army"));
        int army = Army(tok[1], ctx, err);
        var args = new List<string>();
        string? what = null, near = null, max = null;
        bool queue = false;
        foreach (var t in tok.Skip(2))
        {
            string l = t.ToLowerInvariant();
            if (l.StartsWith("sel=", StringComparison.Ordinal)) what = t[4..];
            else if (l.StartsWith("near=", StringComparison.Ordinal)) near = t[5..];
            else if (l.StartsWith("n=", StringComparison.Ordinal)) max = t[2..];
            else if (l == "queue") queue = true;
            else args.Add(t);
        }
        var sel = what == null ? new UnitSelector(army, SelectKind.Selection, [], null, 0, 0, "selection") : Selector(army, what, near, max, db, err);
        if (verb == ScenarioVerb.Select && what == null) throw new ScenarioParseException(err("select: expected sel=WHAT"));
        int need = verb switch
        {
            ScenarioVerb.Order or ScenarioVerb.FireState or ScenarioVerb.Submerge or ScenarioVerb.Paused or ScenarioVerb.GiveUnits
                or ScenarioVerb.Enqueue or ScenarioVerb.Dequeue or ScenarioVerb.Repeat or ScenarioVerb.Enhance or ScenarioVerb.Unenhance
                or ScenarioVerb.WaypointDelete or ScenarioVerb.Leave or ScenarioVerb.Priority or ScenarioVerb.FabPolicy
                or ScenarioVerb.Preset or ScenarioVerb.AutoOvercharge or ScenarioVerb.SiloAuto => 1,
            ScenarioVerb.Ping or ScenarioVerb.WaypointMove or ScenarioVerb.DebugSpawn or ScenarioVerb.Toggle
                or ScenarioVerb.QueueEdit => 2,
            ScenarioVerb.Formation or ScenarioVerb.GiveResources or ScenarioVerb.Area => 3,
            _ => 0,
        };
        if (args.Count < need) throw new ScenarioParseException(err($"{tok[0]}: expected {need} argument(s) after the army"));
        string A(int i) => i < args.Count ? args[i] : throw new ScenarioParseException(err($"{tok[0]}: missing argument {i + 1}"));
        var s = new ScenarioStep(null, verb, army, sel, Flag: queue);
        switch (verb)
        {
            case ScenarioVerb.Order: return ParseOrder(s, args, ctx, db, err);
            case ScenarioVerb.Formation:
            {
                var type = A(0).ToLowerInvariant() switch
                {
                    "move" => OrderType.Move, "attack-move" => OrderType.AttackMove,
                    _ => throw new ScenarioParseException(err("formation: move|attack-move from to [facing x,z]")),
                };
                var facing = args.Count >= 5 && args[3].Equals("facing", StringComparison.OrdinalIgnoreCase) ? Pos(args[4], err) : default;
                return s with { Order = type, P1 = Pos(A(1), err), P2 = Pos(A(2), err), Mass = facing.X, Energy = facing.Y };
            }
            case ScenarioVerb.FireState:
                return s with { Value = A(0).ToLowerInvariant() switch
                {
                    "fire-at-will" or "fire" => (int)FireState.FireAtWill, "return-fire" or "return" => (int)FireState.ReturnFire,
                    "hold-fire" or "hold" => (int)FireState.HoldFire,
                    _ => throw new ScenarioParseException(err("firestate: fire-at-will|return-fire|hold-fire")),
                } };
            case ScenarioVerb.Preset: // (M5)
                return Enum.TryParse<TargetPreset>(A(0), true, out var tp) && Enum.IsDefined(tp) ? s with { Value = (int)tp }
                    : throw new ScenarioParseException(err("preset: default|commander|engineers|structures|experimentals|antiair"));
            case ScenarioVerb.Submerge: case ScenarioVerb.Paused: case ScenarioVerb.Repeat: case ScenarioVerb.AutoOvercharge: case ScenarioVerb.SiloAuto:
                return ConsoleGrammar.TryOnOff(A(0), out bool on) ? s with { Flag = on } : throw new ScenarioParseException(err($"{tok[0]}: on|off"));
            case ScenarioVerb.GiveUnits: return s with { ToArmy = Army(A(0), ctx, err) };
            case ScenarioVerb.Priority:
                return s with { Value = A(0).ToLowerInvariant() switch
                {
                    "high" => (int)Systems.EcoPriority.High, "normal" => (int)Systems.EcoPriority.Normal,
                    "low" => (int)Systems.EcoPriority.Low, _ => throw new ScenarioParseException(err("priority: high|normal|low")),
                } };
            case ScenarioVerb.FabPolicy: return s with { Mass = Float(A(0), err) };
            case ScenarioVerb.GiveResources:
                return s with { ToArmy = Army(A(0), ctx, err), Mass = Float(A(1), err), Energy = Float(A(2), err) };
            case ScenarioVerb.Ping:
                if (!Enum.TryParse<PingKind>(A(0), true, out var kind)) throw new ScenarioParseException(err("ping: alert|move|attack x,z"));
                return s with { Value = (int)kind, P1 = Pos(A(1), err) };
            case ScenarioVerb.Enqueue: case ScenarioVerb.Dequeue:
                return s with { Bp = Bp(army, A(0), db, err), Value = args.Count > 1 ? Int(args[1], err) : 1 };
            case ScenarioVerb.Enhance: return s with { Text = A(0) };
            case ScenarioVerb.Unenhance:
                return s with { Value = A(0).ToLowerInvariant() switch
                {
                    "left" or "leftarm" => (int)EnhancementSlot.LeftArm, "right" or "rightarm" => (int)EnhancementSlot.RightArm,
                    "back" => (int)EnhancementSlot.Back, _ => throw new ScenarioParseException(err("unenhance: left|right|back")),
                } };
            case ScenarioVerb.WaypointMove: return s with { P1 = Pos(A(0), err), P2 = Pos(A(1), err) };
            case ScenarioVerb.WaypointDelete: return s with { P1 = Pos(A(0), err) };
            case ScenarioVerb.Leave:
                return s with { Value = A(0).ToLowerInvariant() switch
                {
                    "ai" => (int)DropAction.AiTakeover, "defeat" => (int)DropAction.Defeat,
                    _ => throw new ScenarioParseException(err("leave: ai|defeat")),
                } };
            case ScenarioVerb.DebugSpawn:
                return s with { Bp = Bp(army, A(0), db, err), P1 = Pos(A(1), err), Value = args.Count > 2 ? Int(args[2], err) : 1 };
            case ScenarioVerb.Area: // (M6)
                return s with
                {
                    Order = A(0).ToLowerInvariant() switch
                    {
                        "reclaim" => OrderType.Reclaim, "repair" => OrderType.Repair, "assist" => OrderType.Guard,
                        "capture" => OrderType.Capture, "attack" => OrderType.Attack,
                        _ => throw new ScenarioParseException(err("area: reclaim|repair|assist|capture|attack x,z R [mass]")),
                    },
                    P1 = Pos(A(1), err), Mass = Float(A(2), err),
                    Value = args.Count > 3 && args[3].Equals("mass", StringComparison.OrdinalIgnoreCase) ? 1 : 0,
                };
            case ScenarioVerb.Toggle: // (M6)
                if (!Enum.TryParse<ToggleKind>(A(0), true, out var tk) || !Enum.IsDefined(tk) || A(0).All(char.IsDigit))
                    throw new ScenarioParseException(err("toggle: shield|intel|jamming|stealth|cloak|production on|off"));
                return ConsoleGrammar.TryOnOff(A(1), out bool ton) ? s with { Value = (int)tk, Flag = ton }
                    : throw new ScenarioParseException(err("toggle: on|off"));
            case ScenarioVerb.QueueEdit: // (M6)
                switch (A(0).ToLowerInvariant())
                {
                    case "front": return s with { Value = (int)FactoryEdit.InsertFront, Bp = Bp(army, A(1), db, err), Count = args.Count > 2 ? Int(args[2], err) : 1 };
                    case "move": return s with { Value = (int)FactoryEdit.Move, Index = Int(A(1), err), ToIndex = Int(A(2), err) };
                    case "count": return s with { Value = (int)FactoryEdit.SetCount, Index = Int(A(1), err), Count = Int(A(2), err) };
                    default: throw new ScenarioParseException(err("queue-edit: front BP [N] | move I J | count I N"));
                }
            default:
                if (args.Count > 0) throw new ScenarioParseException(err($"{tok[0]}: unexpected '{args[0]}'"));
                return s;
        }
    }

    private ScenarioStep ParseOrder(ScenarioStep s, List<string> a, ConsoleContext ctx, BlueprintDb db, Func<string, string> err)
    {
        string type = a[0].ToLowerInvariant();
        Vector2 P(int i) => i < a.Count ? Pos(a[i], err) : throw new ScenarioParseException(err($"order {type}: expected x,z"));
        UnitSelector T(int i) => i < a.Count ? Target(a[i], ctx, db, err) : throw new ScenarioParseException(err($"order {type}: expected a target armyN/WHAT"));
        return type switch
        {
            "move" => s with { Order = OrderType.Move, P1 = P(1) },
            "attack-move" => s with { Order = OrderType.AttackMove, P1 = P(1) },
            "patrol" => s with { Order = OrderType.Patrol, P1 = P(1) },
            "launch" => s with { Order = OrderType.Launch, P1 = P(1) },
            "teleport" => s with { Order = OrderType.Teleport, P1 = P(1) },
            "unload" => s with { Order = OrderType.Unload, P1 = P(1) },
            "transport-to" => s with { Order = OrderType.TransportTo, P1 = P(1) },
            "ferry" => s with { Order = OrderType.Ferry, P1 = P(1), P2 = P(2) },
            "attack" => s with { Order = OrderType.Attack, Target = T(1) },
            "guard" => s with { Order = OrderType.Guard, Target = T(1) },
            "repair" => s with { Order = OrderType.Repair, Target = T(1) },
            "capture" => s with { Order = OrderType.Capture, Target = T(1) },
            "load" => s with { Order = OrderType.Load, Target = T(1) },
            "dock" => s with { Order = OrderType.Dock, Target = a.Count > 1 ? T(1) : null },
            "reclaim" => a.Count > 1 && a[1].Contains('/') ? s with { Order = OrderType.Reclaim, Target = T(1) }
                                                          : s with { Order = OrderType.Reclaim, P1 = P(1) },
            "build" => s with { Order = OrderType.Build, Bp = a.Count > 1 ? Bp(s.Army, a[1], db, err) : -1, P1 = P(2),
                                Mass = a.Count > 3 ? Float(a[3], err) : 0 },
            _ => throw new ScenarioParseException(err($"order: unknown type '{type}' (move attack-move patrol launch teleport unload " +
                                                      "transport-to ferry attack guard repair capture load dock reclaim build)")),
        };
    }

    private Expectation ParseExpect(string line, int no, ConsoleContext ctx, BlueprintDb db, Func<string, string> err)
    {
        string rest = line[6..].Trim();
        var when = ExpectWhen.End;
        int tick = 0;
        foreach (var (word, w) in new[] { ("at ", ExpectWhen.At), ("by ", ExpectWhen.By), ("from ", ExpectWhen.From) })
            if (rest.StartsWith(word, StringComparison.OrdinalIgnoreCase))
            {
                int c = rest.IndexOf(':');
                if (c < 0) throw new ScenarioParseException(err($"expected 'expect {word.Trim()} T: ...'"));
                when = w;
                tick = ParseTick(rest[word.Length..c].Trim(), err);
                rest = rest[(c + 1)..].Trim();
                break;
            }
        if (rest.StartsWith(':')) rest = rest[1..].Trim();
        var t = rest.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (t.Length == 0) throw new ScenarioParseException(err("expect: nothing to check"));
        string near = t.FirstOrDefault(x => x.StartsWith("near=", StringComparison.OrdinalIgnoreCase))?[5..] ?? "";
        t = t.Where(x => !x.StartsWith("near=", StringComparison.OrdinalIgnoreCase)).ToArray();
        string X(int i) => i < t.Length ? t[i] : throw new ScenarioParseException(err($"expect {t[0]}: missing argument {i}"));
        var e = new Expectation(no, rest, when, tick, ExpectKind.Invariants);
        UnitSelector Sel(int army, string what) => Selector(army, what, near.Length > 0 ? near : null, null, db, err);
        switch (t[0].ToLowerInvariant())
        {
            case "dead": { int a = Army(X(1), ctx, err); return e with { Kind = ExpectKind.Dead, Army = a, Sel = Sel(a, X(2)) }; }
            case "alive": { int a = Army(X(1), ctx, err); return e with { Kind = ExpectKind.Alive, Army = a, Sel = Sel(a, X(2)) }; }
            case "count":
            { int a = Army(X(1), ctx, err); return e with { Kind = ExpectKind.Count, Army = a, Sel = Sel(a, X(2)), Op = Op(X(3), err), Value = Float(X(4), err) }; }
            case "coverage":
                return e with { Kind = ExpectKind.Coverage, Key = CoverageKey(X(1), err), Op = t.Length > 2 ? Op(t[2], err) : ">=",
                                Value = t.Length > 3 ? Float(t[3], err) : 1 };
            case "resources":
            {
                int a = Army(X(1), ctx, err);
                string r = X(2).ToLowerInvariant();
                if (r is not ("mass" or "energy")) throw new ScenarioParseException(err("expect resources <army> mass|energy op N"));
                return e with { Kind = ExpectKind.Resources, Army = a, Energy = r == "energy", Op = Op(X(3), err), Value = Float(X(4), err) };
            }
            case "no":
                // no unit of <army|all> outside map
                if (t.Length != 6 || t[1] != "unit" || t[2] != "of" || t[4] != "outside" || t[5] != "map")
                    throw new ScenarioParseException(err("expected 'expect no unit of <army|all> outside map'"));
                return e with { Kind = ExpectKind.InsideMap, Army = t[3] == "all" ? -1 : Army(t[3], ctx, err) };
            case "invariants": return e with { Kind = ExpectKind.Invariants };
            case "winner": return e with { Kind = ExpectKind.Winner, Army = X(1) == "none" ? -1 : Army(X(1), ctx, err) };
            case "defeated": return e with { Kind = ExpectKind.Defeated, Army = Army(X(1), ctx, err) };
            default:
                throw new ScenarioParseException(err($"expect: unknown check '{t[0]}' (dead alive count coverage resources no invariants winner defeated)"));
        }
    }

    /// <summary>A coverage key: as written (event:X, order:X[:finished], command:XCommand) or a bare name that is an
    /// event, an order or a command.</summary>
    public static string CoverageKey(string k, Func<string, string> err)
    {
        var all = CoverageTotals.AllKeys();
        foreach (var c in k.Contains(':') ? [k] : new[] { "event:" + k, "order:" + k, "command:" + k + "Command", "command:" + k })
            if (all.Contains(c)) return c;
        throw new ScenarioParseException(err($"unknown coverage key '{k}'"));
    }

    private static string Op(string o, Func<string, string> err) =>
        o is ">=" or "<=" or "==" or "=" or ">" or "<" or "!=" ? o : throw new ScenarioParseException(err($"bad comparison '{o}' (>= <= == > < !=)"));

    private static int Army(string t, ConsoleContext ctx, Func<string, string> err) =>
        ConsoleGrammar.TryParseArmy(t, ctx, out int a, out string? e) && a >= 0 ? a : throw new ScenarioParseException(err(e ?? $"bad army '{t}'"));

    private UnitSelector Target(string t, ConsoleContext ctx, BlueprintDb db, Func<string, string> err)
    {
        int slash = t.IndexOf('/');
        if (slash <= 0) throw new ScenarioParseException(err($"a target is armyN/WHAT, got '{t}'"));
        int a = Army(t[..slash], ctx, err);
        return Selector(a, t[(slash + 1)..], null, null, db, err);
    }

    private UnitSelector Selector(int army, string what, string? near, string? max, BlueprintDb db, Func<string, string> err)
    {
        var kind = SelectKind.Blueprints;
        var bps = new List<int>();
        foreach (var part in what.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            switch (part.ToLowerInvariant())
            {
                case "all": kind = SelectKind.All; break;
                case "commander": kind = SelectKind.Commander; break;
                case "structures": kind = SelectKind.Structures; break;
                case "mobile": kind = SelectKind.Mobile; break;
                default: bps.Add(Bp(army, part, db, err)); break;
            }
        }
        if (kind != SelectKind.Blueprints && bps.Count > 0) throw new ScenarioParseException(err($"'{what}': a kind (all, commander...) cannot mix with unit names"));
        Vector2? at = null;
        float r = 0;
        if (near != null)
        {
            var p = near.Split(',');
            if (p.Length != 3) throw new ScenarioParseException(err("near=x,z,r"));
            at = new Vector2(Float(p[0], err), Float(p[1], err));
            r = Float(p[2], err);
        }
        return new UnitSelector(army, kind, bps.ToArray(), at, r, max == null ? 0 : Int(max, err), what);
    }

    /// <summary>A unit name for an army: a role of its faction, else <see cref="BlueprintMatcher"/> (faction:role, id, name).</summary>
    private int Bp(int army, string name, BlueprintDb db, Func<string, string> err)
    {
        int bi = db.Factions.RoleBlueprint(FactionOf(army, db), name.ToLowerInvariant());
        if (bi >= 0) return bi;
        var bp = BlueprintMatcher.Find(db, name);
        return bp != null ? db.IndexOf(bp.Id) : throw new ScenarioParseException(err($"no unit matches '{name}'"));
    }

    private static Vector2 Pos(string t, Func<string, string> err)
    {
        var p = t.Split(',');
        return p.Length == 2 && ConsoleGrammar.TryNum(p[0], out float x) && ConsoleGrammar.TryNum(p[1], out float z)
            ? new Vector2(x, z) : throw new ScenarioParseException(err($"expected x,z, got '{t}'"));
    }
}
