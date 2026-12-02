using System.Numerics;
using Rts.Sim.Data;

namespace Rts.Sim.AI;

/// <summary>
/// (A8) Text of an <see cref="AiIntentRecord"/>: the <c>AI_TRACE</c> lines (the same text the managers printed before
/// the intent log existed) and the overlay's decision lines. Pure; only tools and the client call it.
/// </summary>
public static class AiIntentText
{
    /// <summary>Decisions passed to <see cref="AiSystem.Trace"/> (the routine build / queue / objective records are not:
    /// they would flood the trace; the overlay shows them).</summary>
    public static bool Traced(AiDecision d) => d is not (AiDecision.Build or AiDecision.Queue or AiDecision.Objective or AiDecision.None);

    private static string P(Vector2 p) => $"({p.X:F0},{p.Y:F0})";

    private static string Bp(BlueprintDb? db, int bp) => db != null && (uint)bp < (uint)db.Count ? db[bp].Name : bp < 0 ? "-" : "#" + bp;

    /// <summary>One line for a record (no time / army prefix). <paramref name="db"/> names blueprints (null = indexes).</summary>
    public static string Format(in AiIntentRecord r, BlueprintDb? db)
    {
        var g = r.Group;
        var kind = (AiGroupKind)r.Kind;
        switch (r.Decision)
        {
            case AiDecision.Advance: return $"advance g{g} n={r.N} front={r.N2} rear={r.N3} dFront={r.X:F0} st={r.Own:F0} enemy={r.Required:F0}";
            case AiDecision.Attack:
                string why = (AiAttackReason)r.Reason switch
                {
                    AiAttackReason.Recall => $"recall threat={r.X:F0}",
                    AiAttackReason.Sortie => "sortie",
                    AiAttackReason.Regrouped => $"regrouped {r.N2}/{r.N3}",
                    AiAttackReason.Raid => "raid",
                    _ => $"req={r.Required:F0} gathered={r.N2}/{r.N3} waited={r.Y:F0}s",
                };
                return $"attack g{g} {kind} n={r.N} st={r.Own:F0} from {P(r.From)} -> {P(r.To)} {why}";
            case AiDecision.Retreat: return $"retreat g{g} {kind} n={r.N} st={r.Own:F0}/{r.Required:F0} local={r.X:F0} at {P(r.From)}";
            case AiDecision.Regroup: return $"regroup g{g} n={r.N} spread={r.N2} at {P(r.From)}";
            case AiDecision.Reissue: return $"reissue g{g} stuck at {P(r.From)} -> {P(r.To)}";
            case AiDecision.NextTarget: return $"next g{g} {(r.Reason != 0 ? "gone" : "stuck")} at {P(r.From)} -> {P(r.To)}";
            case AiDecision.Fallback: return $"fallback g{g} n={r.N} d={r.X:F0} st={r.Own:F0} req={r.Required:F0}";
            case AiDecision.Snipe: return $"snipe g{g} {r.N} units on commander of army {r.N2} hp={r.X:F2}";
            case AiDecision.ArmyFormed: return $"army g{g} formed n={r.N} st={r.Own:F0}";
            case AiDecision.NavySite: return $"navy: site {P(r.From)} home {P(r.To)} priority={(r.Kind & 1) != 0} battleships={(r.Kind & 2) != 0}";
            case AiDecision.NavalFactory: return $"navy: naval factory #{r.N} at {P(r.To)}";
            case AiDecision.FleetSails: return $"navy: fleet sails n={r.N} st={r.Own:F0} req={r.Required:F0} goal {P(r.To)}";
            case AiDecision.FleetStuck: return $"navy: fleet stuck, goal {P(r.To)} blacklisted";
            case AiDecision.FleetRetreat:
                string fw = (AiFleetReason)r.Reason switch { AiFleetReason.Recalled => "recalled", AiFleetReason.Beaten => "beaten", _ => "no objective" };
                return $"navy: fleet retreats ({fw}) n={r.N} st={r.Own:F0}/{r.Required:F0}";
            case AiDecision.IslandMode: return $"drop: island mode home comp {r.N}";
            case AiDecision.TransportQueued: return $"drop: transport queued ({r.N}/{r.N2}, queue {r.N3})";
            case AiDecision.DropAirFactory: return $"drop: air factory at {P(r.To)}";
            case AiDecision.DropDefend: return $"drop: base attacked, {r.N} units stay to defend";
            case AiDecision.DropBoard: return $"drop: {r.N} units to the beacon ({r.N2} boarding, {r.N3} transports)";
            case AiDecision.DropTarget: return $"drop: target {P(r.To)} comp {r.N}";
            case AiDecision.DropNoTarget: return "drop: no target";
            case AiDecision.DropLz: return $"drop: LZ {P(r.To)} score {r.X:F0} commander {r.Y:F0} away, beacon {P(r.From)}";
            case AiDecision.DropLost: return $"drop: landed group lost after {r.N}s";
            case AiDecision.DropAttack: return $"drop: landed group attacks n={r.N} st={r.Own:F0}";
            // (A8) records without an older trace line
            case AiDecision.Build: return $"build {Bp(db, r.Build)} at {P(r.To)}";
            case AiDecision.Queue:
                return r.RunnerUp >= 0 ? $"queue {Bp(db, r.Build)} (then {Bp(db, r.RunnerUp)})" : $"queue {Bp(db, r.Build)}";
            case AiDecision.Upgrade: return $"upgrade {Bp(db, r.N)} -> {Bp(db, r.Build)} rate={r.X:F1} room={r.Y:F1}";
            case AiDecision.Enhance: return $"enhance commander rank {r.N} cost={r.X:F0}";
            case AiDecision.Phase: return $"phase {(AiEcoPhase)r.Kind} own={r.Own:F0} enemy={r.Required:F0}";
            case AiDecision.Objective: return $"objective {P(r.To)} st={r.Own:F0} req={r.Required:F0}";
            case AiDecision.Launch: return $"launch {(r.Reason != 0 ? "nuke" : "tactical")} at {P(r.To)}";
            default: return r.Decision.ToString();
        }
    }

    /// <summary>Short label of a phase for the overlay.</summary>
    public static string PhaseLabel(AiEcoPhase p) => p switch
    {
        AiEcoPhase.Opening => "opening", AiEcoPhase.Pressured => "pressured: army first", AiEcoPhase.Leading => "leading: press", _ => "expanding",
    };
}
