using Rts.Sim.Snapshot;
using Rts.Sim.Systems;
using Rts.Sim.World;

namespace Rts.Sim.AI;

/// <summary>
/// (A8) The snapshot side channel of the intent log: builds <see cref="AiIntentView"/>s of the selected AI armies once
/// per second, only for a viewer that may see them (<see cref="Allowed"/>). Read-only on the sim: it reads the brains'
/// logs and groups, creates no brain and changes nothing, so it cannot change a result.
/// </summary>
public static class AiIntentSnapshotWriter
{
    /// <summary>Selection values of <see cref="SimRunner.IntentArmy"/> besides an army index.</summary>
    public const int Off = -1, AllArmies = -2;

    /// <summary>Ticks between two rebuilds of the views (1 Hz).</summary>
    public const int RefreshTicks = 10;

    /// <summary>The privacy rule: intent data goes to observers, replays and "reveal all" views (no fog filter,
    /// <paramref name="viewArmy"/> &lt; 0), to sandbox games and to games with cheats on; never to a playing army
    /// under fog.</summary>
    public static bool Allowed(SimWorld w, int viewArmy) => viewArmy < 0 || SandboxSystem.IsEnabled(w) || w.CheatsEnabled;

    /// <summary>The views of the AI armies <paramref name="selection"/> names (<see cref="AllArmies"/> = every AI army
    /// with a brain, an index = that army if it is an AI), or null (off, not allowed, none). Builds new objects.</summary>
    public static AiIntentView[]? Build(SimWorld w, int viewArmy, int selection)
    {
        if (selection == Off || !Allowed(w, viewArmy)) return null;
        var s = AiSystem.StateOf(w);
        if (s == null) return null;
        var list = new List<AiIntentView>();
        for (int a = 0; a < w.Armies.Length; a++)
        {
            if (selection != AllArmies && selection != a) continue;
            if (!w.Armies[a].IsAI || s.BrainOrNull(a) is not { } brain) continue;
            list.Add(ViewOf(w, brain));
        }
        return list.Count > 0 ? list.ToArray() : null;
    }

    /// <summary>The view of one brain (its log may be empty or absent).</summary>
    public static AiIntentView ViewOf(SimWorld w, AiBrain b)
    {
        var v = new AiIntentView
        {
            Army = b.Army, Tick = w.Tick,
            MassRatio = b.Economy.MassRatio, EnergyRatio = b.Economy.EnergyRatio,
            Groups = b.Military.Groups.Count,
        };
        if (b.Military.Army is { } g)
        {
            v.HasMainArmy = true;
            v.ArmyState = g.State;
            v.ArmyMembers = g.Members.Count;
            v.ArmyTarget = g.Target;
            v.ArmyCentroid = g.LastCentroid;
        }
        var log = b.Intents;
        if (log == null) return v;
        v.Total = log.Total;
        v.Phase = log.Phase;
        v.Objective = log.Objective;
        v.ObjectiveOwn = log.ObjectiveOwn;
        v.ObjectiveRequired = log.ObjectiveRequired;
        v.ObjectiveTick = log.ObjectiveTick;
        v.LastQueued = log.LastQueued;
        v.LastQueuedRunnerUp = log.LastQueuedRunnerUp;
        for (int k = 0; k < log.Count; k++)
        {
            ref readonly var r = ref log.Latest(k);
            if (r.Decision == AiDecision.Build)
            {
                if (v.LastBuild < 0) { v.LastBuild = r.Build; v.LastBuildRunnerUp = r.RunnerUp; }
                continue;
            }
            if (!AiIntentText.Traced(r.Decision) || v.RecentCount == AiIntentView.RecentMax) continue;
            v.Recent[v.RecentCount] = AiIntentText.Format(r, w.Blueprints);
            v.RecentTick[v.RecentCount] = r.Tick;
            v.RecentManager[v.RecentCount] = r.Manager;
            v.RecentCount++;
        }
        return v;
    }
}

/// <summary>(A8) The views of the last rebuild, shared by the snapshots until the next one (<see cref="SimRunner"/>
/// holds one; not sim state).</summary>
public sealed class AiIntentViewCache
{
    private AiIntentView[]? _views;
    private int _tick = int.MinValue, _selection = AiIntentSnapshotWriter.Off;

    /// <summary>The views for this snapshot: null when off or not allowed (checked every call, never served from the
    /// cache); rebuilt when the selection changes, after <see cref="AiIntentSnapshotWriter.RefreshTicks"/> ticks or
    /// when the tick goes back (a replay seek).</summary>
    public AiIntentView[]? Get(SimWorld w, int viewArmy, int selection)
    {
        if (selection == AiIntentSnapshotWriter.Off || !AiIntentSnapshotWriter.Allowed(w, viewArmy))
        {
            _views = null;
            _selection = AiIntentSnapshotWriter.Off;
            return null;
        }
        if (selection != _selection || w.Tick >= _tick + AiIntentSnapshotWriter.RefreshTicks || w.Tick < _tick)
        {
            _views = AiIntentSnapshotWriter.Build(w, viewArmy, selection);
            _tick = w.Tick;
            _selection = selection;
        }
        return _views;
    }
}
