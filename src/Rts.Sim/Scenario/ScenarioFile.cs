using System.Globalization;
using System.Numerics;
using Rts.Sim.Data;
using Rts.Sim.Map;
using Rts.Sim.Orders;
using Rts.Sim.World;

namespace Rts.Sim.Scenario;

/// <summary>A scenario file that does not parse; the message starts with <c>path:line:</c>.</summary>
public sealed class ScenarioParseException(string message) : Exception(message);

/// <summary>What a unit selector picks among an army's active units.</summary>
public enum SelectKind : byte { All, Commander, Structures, Mobile, Blueprints, Selection }

/// <summary>Units of one army: a kind (or a blueprint set), optionally within Radius of Near, at most Max (0 = all).
/// Selection = the units the last <c>select</c> line picked.</summary>
public sealed record UnitSelector(int Army, SelectKind Kind, int[] Blueprints, Vector2? Near, float Radius, int Max, string Text);

/// <summary>The scenario verbs that are not console verbs (a player's commands).</summary>
public enum ScenarioVerb : byte
{
    Select, Order, Stop, Formation, FireState, Submerge, Paused, GiveUnits, GiveResources, Ping, Enqueue, Dequeue,
    Repeat, SelfDestruct, Enhance, Unenhance, Upgrade, CancelUpgrade, WaypointMove, WaypointDelete, Cheats, Leave,
    Return, DebugSpawn,
    /// <summary>(A14) `silo-auto ARMY on|off [sel=WHAT]` (Flag; a silo's auto-build).</summary>
    SiloAuto,
    /// <summary>(M2) `priority ARMY high|normal|low [sel=WHAT]` (Value = <see cref="Systems.EcoPriority"/>) and
    /// `fabpolicy ARMY T` (Mass = threshold, 0 = off).</summary>
    Priority, FabPolicy,
    /// <summary>(M5) `preset ARMY default|commander|engineers|structures|experimentals|antiair [sel=WHAT]` (Value =
    /// <see cref="Orders.TargetPreset"/>) and `autooc ARMY on|off [sel=WHAT]` (Flag; auto-Overcharge).</summary>
    Preset, AutoOvercharge,
    /// <summary>(M6) `area ARMY reclaim|repair|assist|capture|attack x,z R [mass] [queue] [sel=WHAT]` (an
    /// <see cref="Orders.AreaOrderCommand"/>: Order = type, P1 = centre, Mass = radius, Value 1 = mass only),
    /// `toggle ARMY shield|intel|jamming|stealth|cloak|production on|off [sel=WHAT]` (Value = <see cref="Orders.ToggleKind"/>,
    /// Flag = on) and `queue-edit ARMY front BP [N] | move I J | count I N [sel=WHAT]` (a <see cref="Orders.FactoryEditCommand"/>:
    /// Value = <see cref="Orders.FactoryEdit"/>, Index / ToIndex / Count).</summary>
    Area, Toggle, QueueEdit,
}

/// <summary>One parsed body step: a console action, or a scenario verb with its values (fields unused by a verb stay
/// default). Value = fire state / ping kind / enhancement slot / drop action / count; Flag = on/off or queue.</summary>
public sealed record ScenarioStep(ConsoleAction? Console, ScenarioVerb Verb = ScenarioVerb.Select, int Army = 0,
    UnitSelector? Sel = null, OrderType Order = OrderType.None, Vector2 P1 = default, Vector2 P2 = default,
    UnitSelector? Target = null, int Bp = -1, int Value = 0, bool Flag = false, int ToArmy = -1, float Mass = 0,
    float Energy = 0, string? Text = null, int Index = 0, int ToIndex = 0, int Count = 0);

/// <summary>A body line: at <see cref="Tick"/> (its commands go into the step from Tick to Tick+1).</summary>
public sealed record ScenarioLine(int Line, int Tick, string Text, ScenarioStep Step);

public enum ExpectWhen : byte { End, At, By, From }
public enum ExpectKind : byte { Dead, Alive, Count, Coverage, Resources, InsideMap, Invariants, Winner, Defeated }

/// <summary>An expectation: Kind over Sel / Key / Army compared with Op and Value, checked as When says.</summary>
public sealed record Expectation(int Line, string Text, ExpectWhen When, int Tick, ExpectKind Kind,
    UnitSelector? Sel = null, string? Key = null, string Op = ">=", double Value = 0, int Army = -1, bool Energy = false);

/// <summary>A parsed scenario (docs/architecture/scenario.md "Scenario files"): the skirmish to set up, the timed
/// lines to play and the expectations to check. Parsing needs the blueprints (roles and names resolve at parse time).</summary>
public sealed partial class ScenarioFile
{
    public string Name = "", Path = "", Description = "";
    public SkirmishSettings Settings = new() { AiPlayers = [false, false] };
    /// <summary>Victory / defeat ends the game (sandbox default off; the header <c>victory: on</c>).</summary>
    public bool Victory;
    /// <summary>Ticks the runner plays (header <c>ticks</c>, else the last line / expectation tick + 10).</summary>
    public int Ticks;
    /// <summary>Client scene framing (x, z, distance) and default tick; null / -1 = none.</summary>
    public Vector3? Camera;
    public int Shot = -1;
    public readonly List<ScenarioLine> Lines = new();
    public readonly List<Expectation> Expectations = new();

    /// <summary>The scenario library folder (<c>data/scenarios</c>).</summary>
    public static string DefaultFolder => System.IO.Path.Combine(DataPaths.FindDataRoot(), "scenarios");

    /// <summary>Every <c>*.txt</c> of the library, sorted by name.</summary>
    public static string[] LibraryFiles() =>
        Directory.Exists(DefaultFolder) ? Directory.GetFiles(DefaultFolder, "*.txt").OrderBy(f => f, StringComparer.Ordinal).ToArray() : [];

    /// <summary>A name (file stem in the library), a file name or a path.</summary>
    public static string Resolve(string nameOrPath)
    {
        if (File.Exists(nameOrPath)) return nameOrPath;
        string p = System.IO.Path.Combine(DefaultFolder, nameOrPath.EndsWith(".txt", StringComparison.Ordinal) ? nameOrPath : nameOrPath + ".txt");
        return File.Exists(p) ? p : throw new FileNotFoundException($"no scenario '{nameOrPath}' (looked in {DefaultFolder})");
    }

    public static ScenarioFile Load(string nameOrPath, BlueprintDb db)
    {
        string path = Resolve(nameOrPath);
        return Parse(File.ReadAllText(path), path, db);
    }

    public static ScenarioFile Parse(string text, string path, BlueprintDb db)
    {
        var f = new ScenarioFile { Path = path, Name = System.IO.Path.GetFileNameWithoutExtension(path) };
        var lines = text.Replace("\r", "").Split('\n');
        bool body = false;
        ConsoleContext? ctx = null;
        int maxTick = 0;
        for (int n = 0; n < lines.Length; n++)
        {
            string raw = lines[n];
            int hash = raw.IndexOf('#');
            string line = (hash >= 0 ? raw[..hash] : raw).Trim();
            if (line.Length == 0) continue;
            int no = n + 1;
            string Err(string m) => $"{path}:{no}: {m}";
            try
            {
                bool isAt = line.StartsWith("at ", StringComparison.OrdinalIgnoreCase);
                bool isExpect = line.StartsWith("expect", StringComparison.OrdinalIgnoreCase);
                if (!isAt && !isExpect)
                {
                    if (body) throw new ScenarioParseException(Err("a header line after the body (header lines come first)"));
                    int c = line.IndexOf(':');
                    if (c <= 0) throw new ScenarioParseException(Err($"expected 'key: value', 'at T: ...' or 'expect ...', got '{line}'"));
                    f.Header(line[..c].Trim().ToLowerInvariant(), line[(c + 1)..].Trim(), Err);
                    continue;
                }
                if (!body)
                {
                    body = true;
                    ctx = f.Begin(db);
                }
                if (isAt)
                {
                    int c = line.IndexOf(':');
                    if (c < 0) throw new ScenarioParseException(Err("expected 'at T: <line>'"));
                    int tick = ParseTick(line[3..c].Trim(), Err);
                    string rest = line[(c + 1)..].Trim();
                    f.Lines.Add(new ScenarioLine(no, tick, rest, f.ParseStep(rest, ctx!, db, Err)));
                    maxTick = Math.Max(maxTick, tick);
                }
                else
                {
                    var e = f.ParseExpect(line, no, ctx!, db, Err);
                    f.Expectations.Add(e);
                    maxTick = Math.Max(maxTick, e.Tick);
                }
            }
            catch (ScenarioParseException) { throw; }
            catch (Exception e) { throw new ScenarioParseException(Err(e.Message)); }
        }
        if (!body) f.Begin(db);
        if (f.Ticks <= 0) f.Ticks = maxTick + 10;
        if (f.Expectations.Count == 0) throw new ScenarioParseException($"{path}:1: a scenario needs at least one 'expect' line");
        return f;
    }

    private void Header(string key, string v, Func<string, string> err)
    {
        var s = Settings;
        switch (key)
        {
            case "name": Name = v; break;
            case "description": Description = v; break;
            case "map":
                if (v.StartsWith("file ", StringComparison.OrdinalIgnoreCase))
                {
                    string m = v[5..].Trim();
                    string mp = File.Exists(m) ? m : System.IO.Path.Combine(DataPaths.FindDataRoot(), "maps", m.EndsWith(".rtsmap", StringComparison.Ordinal) ? m : m + ".rtsmap");
                    s.MapFile = MapFile.Load(mp);
                }
                else s.MapSize = Int(v, err);
                break;
            case "seed": s.Seed = Int(v, err); break;
            case "armies":
                s.Players = Int(v, err);
                if (s.Players is < 1 or > 16) throw new ScenarioParseException(err("armies: 1..16"));
                s.AiPlayers = new bool[s.Players];
                break;
            case "factions": s.Factions = v.Split(',', StringSplitOptions.TrimEntries); break;
            case "teams": s.Teams = v.Split(',', StringSplitOptions.TrimEntries).Select(t => Int(t, err)).ToArray(); break;
            case "options": s.Options = GameOptions.Parse(v); break;
            case "preset":
                if (!Enum.TryParse<MapPreset>(v, true, out var preset)) throw new ScenarioParseException(err($"unknown preset '{v}'"));
                s.MapPreset = preset;
                break;
            case "water": s.WaterAmount = Float(v, err); break;
            case "mass": s.StartMass = Float(v, err); break;
            case "energy": s.StartEnergy = Float(v, err); break;
            case "ai":
                s.AiDifficulties = new AiDifficulty[s.Players];
                foreach (var part in v.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
                {
                    var kv = part.Split('=');
                    int a = Int(kv[0], err) - 1;
                    if ((uint)a >= (uint)s.Players) throw new ScenarioParseException(err($"ai: no army {kv[0]} (set 'armies' first)"));
                    s.AiPlayers[a] = true;
                    s.AiDifficulties[a] = kv.Length > 1 && Enum.TryParse<AiDifficulty>(kv[1], true, out var d) ? d : AiDifficulty.Normal;
                }
                break;
            case "victory":
                if (!ConsoleGrammar.TryOnOff(v, out Victory)) throw new ScenarioParseException(err("victory: on|off"));
                break;
            case "ticks": Ticks = ParseTick(v, err); break;
            case "shot": Shot = ParseTick(v, err); break;
            case "camera":
            {
                var p = v.Split(',', StringSplitOptions.TrimEntries);
                if (p.Length != 3) throw new ScenarioParseException(err("camera: x,z,dist"));
                Camera = new Vector3(Float(p[0], err), Float(p[1], err), Float(p[2], err));
                break;
            }
            default: throw new ScenarioParseException(err($"unknown header key '{key}'"));
        }
    }

    /// <summary>The header is complete: check it and build the console context for the body.</summary>
    private ConsoleContext Begin(BlueprintDb db)
    {
        var s = Settings;
        if (s.AiPlayers.Length != s.Players) s.AiPlayers = new bool[s.Players];
        if (s.Factions != null)
        {
            if (s.Factions.Length != s.Players) throw new ScenarioParseException($"{Path}:1: factions: one per army ({s.Players})");
            foreach (var fa in s.Factions)
                if (db.Factions.Get(fa) == null) throw new ScenarioParseException($"{Path}:1: unknown faction '{fa}' (random is not allowed in a scenario)");
        }
        if (s.Teams != null && s.Teams.Length != s.Players) throw new ScenarioParseException($"{Path}:1: teams: one per army ({s.Players})");
        return new ConsoleContext { Db = db, LocalArmy = 0, ArmyCount = s.Players, Teams = s.Teams, Groups = LoadGroups() };
    }

    internal static SandboxGroupFile? LoadGroups()
    {
        try { return SandboxGroupFile.Load(SandboxGroupFile.DefaultPath, out _); }
        catch (Exception) { return null; }
    }

    /// <summary>The faction of an army as the game will set it up (the header's, else the first faction).</summary>
    public string FactionOf(int army, BlueprintDb db) =>
        Settings.Factions != null && (uint)army < (uint)Settings.Factions.Length ? Settings.Factions[army] : db.Factions.All[0].Id;

    public static int ParseTick(string t, Func<string, string> err)
    {
        bool sec = t.EndsWith('s');
        if (!float.TryParse(sec ? t[..^1] : t, NumberStyles.Float, CultureInfo.InvariantCulture, out float v) || v < 0)
            throw new ScenarioParseException(err($"bad tick '{t}' (ticks, or seconds with 's')"));
        return sec ? (int)MathF.Round(v * 10) : (int)v;
    }

    private static int Int(string t, Func<string, string> err) =>
        int.TryParse(t, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : throw new ScenarioParseException(err($"expected a whole number, got '{t}'"));

    private static float Float(string t, Func<string, string> err) =>
        ConsoleGrammar.TryNum(t, out float v) ? v : throw new ScenarioParseException(err($"expected a number, got '{t}'"));
}
