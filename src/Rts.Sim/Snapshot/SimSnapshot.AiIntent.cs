using System.Numerics;
using Rts.Sim.AI;

namespace Rts.Sim.Snapshot;

/// <summary>
/// (A8) Why one AI army does what it does, for the client's intent overlay: its economy phase, the main army's objective
/// and strength against what the launch rule wants, its economy, the latest factory / engineer choice with the
/// runner-up, and its last <see cref="Recent"/> decisions as text. Built from the brain's <see cref="AiIntentLog"/> by
/// <see cref="AiIntentSnapshotWriter"/> once per second and never changed afterwards (snapshots share the instance).
/// </summary>
public sealed class AiIntentView
{
    /// <summary>Length of <see cref="Recent"/>.</summary>
    public const int RecentMax = 5;

    public int Army;
    /// <summary>Tick the view was built at.</summary>
    public int Tick;
    /// <summary>Records the brain wrote since it was created (0 = it has not decided anything yet).</summary>
    public long Total;
    public AiEcoPhase Phase;

    /// <summary>Main army objective (where it gathers / attacks), its strength and the strength the launch rule wants
    /// (<see cref="AiIntentLog.Objective"/>); <see cref="ObjectiveTick"/> &lt; 0 = none yet.</summary>
    public Vector2 Objective;
    public float ObjectiveOwn, ObjectiveRequired;
    public int ObjectiveTick = -1;

    /// <summary>The main army group, if formed: its state, members, target and centre (last measured).</summary>
    public bool HasMainArmy;
    public AiGroupState ArmyState;
    public int ArmyMembers;
    public Vector2 ArmyTarget, ArmyCentroid;
    /// <summary>Land groups of every kind (main army, raids, clears, reinforcements).</summary>
    public int Groups;

    /// <summary>Mass and energy stored / storage (0..1), as the brain last measured them.</summary>
    public float MassRatio, EnergyRatio;
    /// <summary>Latest factory choice and its runner-up; latest engineer build and its runner-up (blueprint indexes,
    /// -1 = none).</summary>
    public int LastQueued = -1, LastQueuedRunnerUp = -1, LastBuild = -1, LastBuildRunnerUp = -1;

    /// <summary>The latest notable decisions (newest first; factory and engineer choices left out): text, tick and the
    /// manager that took each. Valid entries: <see cref="RecentCount"/>.</summary>
    public readonly string[] Recent = new string[RecentMax];
    public readonly int[] RecentTick = new int[RecentMax];
    public readonly AiManager[] RecentManager = new AiManager[RecentMax];
    public int RecentCount;
}

public sealed partial class SimSnapshot
{
    /// <summary>(A8) Intent views of the AI armies <see cref="SimRunner.IntentArmy"/> selects, by army index order; null
    /// = none selected or the viewer may not see them (a playing army under fog without sandbox or cheats). Shared,
    /// immutable arrays (rebuilt once per second), set by <see cref="SimRunner"/> only.</summary>
    public AiIntentView[]? AiIntents;
}
