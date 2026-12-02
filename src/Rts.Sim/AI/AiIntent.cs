using System.Numerics;
using Rts.Sim.Persistence;

namespace Rts.Sim.AI;

/// <summary>(A8) Which part of an AI brain made a decision (append-only: the overlay and the bench print it).</summary>
public enum AiManager : byte { Economy, Factory, Tech, Military, Defense, Air, Navy, Transport, Strategic, Scouting }

/// <summary>(A8) The kind of an AI decision (append-only). <see cref="AiIntentText"/> turns each into a line.</summary>
public enum AiDecision : byte
{
    None, Build, Queue, Upgrade, Enhance, Phase, Objective, Attack, Retreat, Regroup, Reissue, NextTarget, Fallback, Snipe,
    ArmyFormed, Advance, NavySite, NavalFactory, FleetSails, FleetStuck, FleetRetreat, IslandMode, TransportQueued,
    DropAirFactory, DropDefend, DropBoard, DropTarget, DropNoTarget, DropLz, DropLost, DropAttack, Launch,
}

/// <summary>(A8) Why an attack started (<see cref="AiDecision.Attack"/>, in <see cref="AiIntentRecord.Reason"/>).</summary>
public enum AiAttackReason : byte { Launch, Recall, Sortie, Regrouped, Raid }

/// <summary>(A8) Why a fleet turned back (<see cref="AiDecision.FleetRetreat"/>).</summary>
public enum AiFleetReason : byte { Recalled, Beaten, NoObjective }

/// <summary>(A8) Economy phase of a brain (<see cref="AiDecision.Phase"/> and the overlay's plan line).</summary>
public enum AiEcoPhase : byte { Opening, Expand, Pressured, Leading }

/// <summary>
/// (A8) One AI decision: what, why and the numbers it was taken on. Plain values only (no strings, no references), so
/// writing one costs a struct copy. The meaning of the generic fields depends on <see cref="Decision"/>
/// (<see cref="AiIntentText.Format"/> is the reference).
/// </summary>
public struct AiIntentRecord
{
    public int Tick;
    public AiManager Manager;
    public AiDecision Decision;
    /// <summary>Group kind (<see cref="AiGroupKind"/>), phase, or a flag set, by decision.</summary>
    public byte Kind;
    /// <summary>Reason (<see cref="AiAttackReason"/>, <see cref="AiFleetReason"/>) or a boolean, by decision.</summary>
    public byte Reason;
    /// <summary>Group id (-1 = none).</summary>
    public int Group;
    /// <summary>Unit slot the decision is about (builder, factory, launcher, target; -1 = none).</summary>
    public int Unit;
    public Vector2 From, To;
    /// <summary>Own strength (group / fleet / army) and the strength the decision required (or an enemy strength).</summary>
    public float Own, Required;
    /// <summary>Extra numbers by decision (threat, distance, health, seconds, score).</summary>
    public float X, Y;
    /// <summary>Counts by decision (members, gathered, front / rear, transports).</summary>
    public int N, N2, N3;
    /// <summary>Chosen blueprint and the runner-up (-1 = none).</summary>
    public int Build, RunnerUp;
    /// <summary>Economy at the time: mass and energy stored / storage (0..1), filled by <see cref="AiIntentLog.Add"/>.</summary>
    public float MassRatio, EnergyRatio;
}

/// <summary>
/// (A8) The intent log of one AI brain: a bounded ring of the latest <see cref="AiIntentRecord"/>s plus the brain's
/// current objective. Written only by the AI's sequential code; never read by a decision (only by
/// <see cref="AiSystem.Trace"/>, the snapshot side channel, the bench and tests), and not saved: it cannot change a
/// result. Held by <see cref="AiBrain.Intents"/> ([NoSave], rebuilt empty after a load).
/// </summary>
[NoSave]
public sealed class AiIntentLog
{
    /// <summary>Records kept per brain (the ring's bound).</summary>
    public const int Capacity = 64;

    private readonly AiIntentRecord[] _ring = new AiIntentRecord[Capacity];
    private int _next;

    /// <summary>Records written since the brain was created (the ring holds the last <see cref="Capacity"/>).</summary>
    public long Total { get; private set; }

    /// <summary>Current army objective (main army target), its strength and the strength the launch rule wants.</summary>
    public Vector2 Objective;
    public float ObjectiveOwn, ObjectiveRequired;
    public int ObjectiveTick = -1;
    /// <summary>Economy phase last recorded (<see cref="AiDecision.Phase"/>).</summary>
    public AiEcoPhase Phase;
    /// <summary>Latest factory choice and its runner-up (blueprint indexes, -1 = none).</summary>
    public int LastQueued = -1, LastQueuedRunnerUp = -1;

    public int Count => (int)Math.Min(Total, Capacity);

    /// <summary>The blueprint of the second-largest of four (deficit, blueprint) pairs (-1 if it is not positive or has no
    /// blueprint): the runner-up of a factory's unit mix.</summary>
    public static int SecondLargest(float a, int ba, float b, int bb, float c, int bc, float d, int bd)
    {
        Span<float> v = [a, b, c, d];
        Span<int> bp = [ba, bb, bc, bd];
        int first = 0;
        for (int i = 1; i < 4; i++) if (v[i] > v[first]) first = i;
        int second = -1;
        for (int i = 0; i < 4; i++) if (i != first && (second < 0 || v[i] > v[second])) second = i;
        return v[second] > 0 ? bp[second] : -1;
    }

    /// <summary>Records written per <see cref="AiManager"/> since the brain was created.</summary>
    public readonly int[] PerManager = new int[16];

    public void Add(in AiIntentRecord r)
    {
        PerManager[(int)r.Manager & 15]++;
        _ring[_next] = r;
        _next = (_next + 1) % Capacity;
        Total++;
    }

    /// <summary>The k-th latest record (0 = newest); k &lt; <see cref="Count"/>.</summary>
    public ref readonly AiIntentRecord Latest(int k) => ref _ring[((_next - 1 - k) % Capacity + Capacity) % Capacity];
}
