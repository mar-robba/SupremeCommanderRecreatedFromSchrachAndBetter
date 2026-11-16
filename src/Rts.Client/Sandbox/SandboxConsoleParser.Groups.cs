using System.Numerics;

namespace Rts.Client.Sandbox;

/// <summary>Place a ready-made group (data/sandbox/groups.json) for Army in Faction's units (null = the army's
/// faction); At null = the next map click; Mirror = the same group for an enemy army ahead, facing back.</summary>
public sealed record GroupAction(string GroupId, string? Faction, int Army, Vector2? At, bool Mirror) : ConsoleAction;

/// <summary>Print the group ids by section.</summary>
public sealed record GroupsListAction : ConsoleAction;

public static partial class SandboxConsoleParser
{
    private static ParseResult ParseGroup(Cmd c, List<string> a, ConsoleContext ctx)
    {
        if (a.Count == 0) return Fail("group: missing group id (type groups for the list)");
        var g = ctx.Groups?.Find(a[0]);
        if (g == null) return Fail($"unknown group '{a[0]}' - type groups");
        string? faction = null;
        int army = ctx.LocalArmy;
        bool armySet = false, mirror = false;
        Vector2? at = null;
        for (int i = 1; i < a.Count;)
        {
            string t = a[i];
            if (t == "mirror") { mirror = true; i++; }
            else if (t == "at")
            {
                i++;
                if (!TryPos(a, ref i, true, out var p)) return Fail("group: 'at' needs a position (at x,z)");
                at = p;
            }
            else if (t.Contains(','))
            {
                if (!TryPos(a, ref i, false, out var p)) return Fail($"group: bad position '{t}' (use x,z)");
                at = p;
            }
            else if (ctx.Db.Factions.Get(t) is { } f)
            {
                if (!g.OfferedFor(f.Id)) return Fail($"group: {g.Id} is not offered for {f.Name}");
                faction = f.Id;
                i++;
            }
            else
            {
                var k = ParseArmy(t, ctx, false, out int ar, out string? err);
                if (k == ArmyParse.Error) return Fail("group: " + err);
                if (k == ArmyParse.NotArmy) return Unexpected(c, t);
                if (armySet) return Fail($"group: army given twice ('{t}')");
                army = ar;
                armySet = true;
                i++;
            }
        }
        return ParseResult.Ok(new GroupAction(g.Id, faction, army, at, mirror));
    }

    private static readonly string[] PanelWords = ["on", "off", "units", "groups", "tools"];

    private static ParseResult ParsePanel(Cmd c, List<string> a, ConsoleContext ctx)
    {
        if (a.Count == 1 && a[0] is "units" or "groups" or "tools") return ParseResult.Ok(new PanelAction(true, a[0]));
        return ParseOptionalOnOff(c, a, on => new PanelAction(on));
    }

    /// <summary>Group ids starting with the typed text (completion of <c>group</c>'s first word).</summary>
    private static List<string> GroupCandidates(ConsoleContext ctx, string partial)
    {
        var res = new List<string>();
        if (ctx.Groups == null) return res;
        foreach (var g in ctx.Groups.Groups)
            if (g.Id.StartsWith(partial, StringComparison.OrdinalIgnoreCase)) res.Add(g.Id);
        return res;
    }
}
