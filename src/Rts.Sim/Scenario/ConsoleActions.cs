using System.Numerics;
using Rts.Sim.Data;
using Rts.Sim.Orders;
using Rts.Sim.World;

namespace Rts.Sim.Scenario;

/// <summary>What the console grammar needs to know about the game (read-only; filled by the client console or the
/// scenario runner).</summary>
public sealed class ConsoleContext
{
    public required BlueprintDb Db;
    /// <summary>Army index of the local player.</summary>
    public int LocalArmy;
    public int ArmyCount;
    /// <summary>Team per army (may be null = free for all).</summary>
    public int[]? Teams;
    /// <summary>The sandbox groups (data/sandbox/groups.json) for <c>group</c> and its completion; null = none.</summary>
    public SandboxGroupFile? Groups;
}

/// <summary>A parsed console / scenario line. Pure data: the client console or the scenario runner turns it into sim
/// commands (client-only actions such as the camera are defined in the client).</summary>
public abstract record ConsoleAction;

/// <summary>Spawn Count units of a blueprint for Army. At null = at the next map click. Site = construction sites.</summary>
public sealed record SpawnAction(int Blueprint, int Count, int Army, Vector2? At, bool Site) : ConsoleAction;

/// <summary>Nuke at a point; null = the next click picks the target. Default: a real strategic missile launched by the
/// local army; Instant: the blast right away, without a missile.</summary>
public sealed record NukeAction(Vector2? At, bool Instant = false) : ConsoleAction;

/// <summary>Cheat switch for Army (-1 = all armies). On null = flip.</summary>
public sealed record ToggleAction(SandboxToggle Toggle, int Army, bool? On) : ConsoleAction;

/// <summary>AI control of Army (-1 = every army except the local one); Difficulty null = keep.</summary>
public sealed record AiAction(int Army, bool On, AiDifficulty? Difficulty) : ConsoleAction;

/// <summary>Acts on the current selection (Amount: damage fraction; TargetArmy: new owner).</summary>
public sealed record UnitActionAction(SandboxUnitAction Action, float Amount = 0, int TargetArmy = -1) : ConsoleAction;

/// <summary>Remove every unit within Radius of At; null = the next click.</summary>
public sealed record ClearAction(float Radius, Vector2? At) : ConsoleAction;

/// <summary>Victory/defeat end of the game on/off.</summary>
public sealed record VictoryAction(bool On) : ConsoleAction;

/// <summary>Scripts: wait this many frames before the next line.</summary>
public sealed record WaitAction(int Frames) : ConsoleAction;

/// <summary>Result of parsing one console line: exactly one of Action/Error is non-null, except for an empty
/// (or comment) line where both are null.</summary>
public readonly record struct ParseResult(ConsoleAction? Action, string? Error)
{
    public static ParseResult Ok(ConsoleAction action) => new(action, null);
    public static ParseResult Fail(string error) => new(null, error);
}
