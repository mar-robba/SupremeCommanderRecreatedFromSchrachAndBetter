using System.Numerics;
using Rts.Sim.Scenario;
using static Rts.Sim.Scenario.ConsoleGrammar;

namespace Rts.Client.Sandbox;

/// <summary>Fog of war on/off (On = fog enabled); null = flip.</summary>
public sealed record FogAction(bool? On) : ConsoleAction;
/// <summary>Game speed multiplier (0.125..8).</summary>
public sealed record SpeedAction(float Speed) : ConsoleAction;
/// <summary>Pause on/off; null = flip.</summary>
public sealed record PauseAction(bool? On) : ConsoleAction;
/// <summary>Move the camera to a ground point, optionally setting its distance.</summary>
public sealed record CameraAction(Vector2 At, float? Distance) : ConsoleAction;
public sealed record HelpAction : ConsoleAction;
/// <summary>Sandbox panel visible on/off; null = flip. Tab: "units" / "groups" / "tools" opens that tab.</summary>
public sealed record PanelAction(bool? On, string? Tab = null) : ConsoleAction;
/// <summary>Show / hide the console (null = toggle). Opened from a script it stays unfocused.</summary>
public sealed record ShowConsoleAction(bool? On) : ConsoleAction;
/// <summary>Clear the console log.</summary>
public sealed record ClearLogAction : ConsoleAction;
/// <summary>Print the group ids by section.</summary>
public sealed record GroupsListAction : ConsoleAction;
/// <summary>(Track C, C2) <c>cad</c>: list the CAD models (name, pieces, vertices, the blueprint drawn with each).</summary>
public sealed record CadListAction : ConsoleAction;
/// <summary>(Track C, C3) <c>cad clip NAME [T]</c>: play a clip on a loop (<paramref name="Hold"/> null) or hold it at T
/// seconds; <c>cad stop</c> = <paramref name="Clip"/> "". On the selected CAD units, on all of them when none is.</summary>
public sealed record CadClipAction(string Clip, float? Hold) : ConsoleAction;

/// <summary>
/// The sandbox console's grammar (A2): the sim verbs of <see cref="ConsoleGrammar"/> (spawn, nuke, kill, teleport,
/// overcharge, group, wait...; shared with the scenario runner and the bench) plus the client-only verbs (fog, speed,
/// pause, camera, help, groups, panel, console, cls), in one table in help order.
/// </summary>
public static class SandboxConsoleParser
{
    public const float DefaultDamage = ConsoleGrammar.DefaultDamage;
    public const float DefaultClearRadius = ConsoleGrammar.DefaultClearRadius;
    public const float MinClearRadius = ConsoleGrammar.MinClearRadius, MaxClearRadius = ConsoleGrammar.MaxClearRadius;
    public const float DefaultKillRadius = ConsoleGrammar.DefaultKillRadius;
    public const float MinSpeed = 0.125f, MaxSpeed = 8f;

    private static readonly string[] PanelWords = ["on", "off", "units", "groups", "tools", "cad"];

    private static readonly string[] CadWords = ["clip", "stop"];

    private static readonly Table Grammar = new(
    [
        SimVerb("spawn"), SimVerb("nuke"), SimVerb("money"), SimVerb("instabuild"), SimVerb("buildanywhere"),
        new("fog", [], "fog [on|off]", "fog of war", OnOff, (c, a, x) => ParseOptionalOnOff(c, a, on => new FogAction(on))),
        new("reveal", [], "reveal", "reveal the map (fog off)", OnOff,
            (c, a, x) => ParseOptionalOnOff(c, a, on => new FogAction(on == null ? false : !on.Value))),
        SimVerb("ai"), SimVerb("kill"), SimVerb("overcharge"), SimVerb("teleport"), SimVerb("delete"), SimVerb("heal"),
        SimVerb("damage"), SimVerb("give"), SimVerb("complete"), SimVerb("clear"),
        new("speed", [], "speed <x>", "game speed (0.125..8)", [], ParseSpeed),
        new("pause", [], "pause [on|off]", "pause the game", OnOff, (c, a, x) => ParseOptionalOnOff(c, a, on => new PauseAction(on))),
        SimVerb("victory"),
        new("camera", ["cam"], "camera x,z [dist]", "move the camera", [], ParseCamera),
        SimVerb("wait"),
        new("help", ["?", "h"], "help", "list commands (armies: me, enemy, enemy2, p2, all)", [], (c, a, x) => ParseResult.Ok(new HelpAction())),
        SimVerb("group"),
        new("groups", [], "groups", "list the group ids by section", [], (c, a, x) => NoArgs(c, a, new GroupsListAction())),
        new("cad", [], "cad [clip <name> [t] | stop]", "list the CAD models; play a clip (t = hold at t s) on the selected ones / all", CadWords, ParseCad),
        new("panel", [], "panel [on|off|units|groups|tools|cad]", "sandbox panel (a tab name opens that tab)", PanelWords, ParsePanel),
        new("console", [], "console [on|off]", "show / hide this console", OnOff, (c, a, x) => ParseOptionalOnOff(c, a, on => new ShowConsoleAction(on))),
        new("cls", [], "cls", "clear the console log", [], (c, a, x) => NoArgs(c, a, new ClearLogAction())),
    ]);

    public static IReadOnlyList<string> HelpLines => Grammar.HelpLines;
    public static IReadOnlyList<string> CommandNames => Grammar.CommandNames;

    public static ParseResult Parse(string line, ConsoleContext ctx) => Grammar.Parse(line, ctx);
    public static string? Complete(string input, ConsoleContext ctx) => Grammar.Complete(input, ctx);
    public static List<string> Suggestions(string input, ConsoleContext ctx, int max = 6) => Grammar.Suggestions(input, ctx, max);
    public static List<string> SplitScript(string script) => ConsoleGrammar.SplitScript(script);
    public static bool TryParseArmy(string token, ConsoleContext ctx, out int army, out string? error)
        => ConsoleGrammar.TryParseArmy(token, ctx, out army, out error);

    private static ParseResult ParseSpeed(Verb c, List<string> a, ConsoleContext ctx)
    {
        if (a.Count == 0) return Fail("speed: expected a number (e.g. speed 2, speed 0.5)");
        if (a.Count > 1) return Unexpected(c, a[1]);
        string t = a[0].Trim('x');
        if (!TryNum(t, out float v)) return Fail("speed: expected a number (e.g. speed 2, speed 0.5)");
        if (v <= 0) return Fail("speed: expected a number > 0 (use pause to stop)");
        return ParseResult.Ok(new SpeedAction(Math.Clamp(v, MinSpeed, MaxSpeed)));
    }

    private static ParseResult ParseCamera(Verb c, List<string> a, ConsoleContext ctx)
    {
        int i = 0;
        // "x,z,dist" in one token (same format as --camera).
        if (a.Count == 1 && a[0].Split(',') is { Length: 3 } xyz && TryNum(xyz[0], out float cx) && TryNum(xyz[1], out float cz)
            && TryNum(xyz[2], out float cd) && cd > 0)
            return ParseResult.Ok(new CameraAction(new Vector2(cx, cz), cd));
        if (!TryPos(a, ref i, true, out var p)) return Fail("camera: expected x,z [distance] (e.g. camera 128,128 90)");
        float? dist = null;
        if (i < a.Count)
        {
            if (!TryNum(a[i], out float d) || d <= 0) return Fail($"camera: bad distance '{a[i]}'");
            dist = d;
            i++;
        }
        if (i < a.Count) return Unexpected(c, a[i]);
        return ParseResult.Ok(new CameraAction(p, dist));
    }

    private static ParseResult ParseCad(Verb c, List<string> a, ConsoleContext ctx)
    {
        if (a.Count == 0) return ParseResult.Ok(new CadListAction());
        if (a[0] == "stop") return a.Count > 1 ? Unexpected(c, a[1]) : ParseResult.Ok(new CadClipAction("", null));
        if (a[0] != "clip") return Unexpected(c, a[0]);
        if (a.Count == 1) return Fail("cad clip: expected a clip name (e.g. cad clip dimostrazione, cad clip dimostrazione 4)");
        if (a.Count > 3) return Unexpected(c, a[3]);
        if (a.Count == 2) return ParseResult.Ok(new CadClipAction(a[1], null));
        if (!TryNum(a[2], out float t) || t < 0) return Fail($"cad clip: '{a[2]}' is not a time in seconds");
        return ParseResult.Ok(new CadClipAction(a[1], t));
    }

    private static ParseResult ParsePanel(Verb c, List<string> a, ConsoleContext ctx)
    {
        if (a.Count == 1 && a[0] is "units" or "groups" or "tools" or "cad") return ParseResult.Ok(new PanelAction(true, a[0]));
        return ParseOptionalOnOff(c, a, on => new PanelAction(on));
    }
}
