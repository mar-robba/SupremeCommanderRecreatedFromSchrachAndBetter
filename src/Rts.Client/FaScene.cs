using System.Numerics;
using Rts.Client.Menus;
using Rts.Sim;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Map;
using Rts.Sim.Orders;
using Rts.Sim.Systems;
using Rts.Sim.Transport;
using Rts.Sim.World;

namespace Rts.Client;

/// <summary>
/// <c>--scene fa[:air|:land|:megalith]</c>: the Forged Alliance units of (12b-1), laid out for screenshots.
/// <list type="bullet">
/// <item><b>air</b>: UEF Broadswords and Cybran Wailers (army 0, one of each for army 1), a Continental carrying
/// T1-T3 land units and a second, empty one.</item>
/// <item><b>land</b>: Cybran Hoplite rocket bots and Brick assault bots (army 0, a few of army 1 for the other
/// colour).</item>
/// <item><b>megalith</b>: a Megalith next to a Monkeylord for scale, a second Megalith of army 1.</item>
/// </list>
/// Archipelago preset (map 512 unless given), 2 players, no AI, fog off; army 0 has infinite resources; everything
/// holds fire. The suffix picks the default camera (no suffix = air); every group's position and a
/// <c>--camera x,z,dist</c> for it are printed to the console. Placement helpers: <see cref="Units8aScene"/>.
/// </summary>
public static class FaScene
{
    public const string Name = "fa";
    private static readonly string[] Variants = ["", "air", "land", "megalith"];

    /// <summary>Scene defaults for options not given on the command line (call after parsing).</summary>
    public static void ApplyDefaults(ClientOptions o)
    {
        if (!Variants.Contains(Variant(o.Scene!)))
            throw new ArgumentException("unknown scene " + o.Scene + " (fa[:air|:land|:megalith])");
        if (!o.PresetGiven) o.Preset = MapPreset.Archipelago;
        if (!o.MapSizeGiven) o.MapSize = 512;
        o.Players = 2;
        o.NoFog = true;
    }

    /// <summary>True for "fa" and "fa:...": not for other scenes whose name starts with "fa".</summary>
    public static bool Matches(string? scene) => scene == Name || scene?.StartsWith(Name + ":") == true;

    private static string Variant(string scene) => scene.Contains(':') ? scene[(scene.IndexOf(':') + 1)..] : "";

    public static void Setup(Simulation sim, GameConfig cfg)
    {
        var w = sim.World;
        var t = w.Terrain;
        var db = w.Blueprints;
        string variant = Variant(cfg.Scene!);
        foreach (var a in w.Armies) a.IsAI = false;
        SandboxSystem.Enable(w).InfiniteResources[0] = true;
        const float face = MathF.PI * 0.5f + 0.55f; // towards the default camera (+z), turned for a 3/4 view
        var all = new List<UnitHandle>[2] { [], [] };
        UnitHandle Spawn(string id, int army, Vector2 p, float heading)
        {
            if (!db.TryGet(id, out var bp)) { Console.WriteLine($"fa scene: no blueprint {id}"); return UnitHandle.None; }
            var h = w.SpawnUnit(bp.Index, army, t.Clamp(p, 4f), heading);
            if (!h.IsNone) all[army].Add(h);
            return h;
        }
        var taken = new List<(Vector2 Min, Vector2 Max)>();
        var cams = new List<(string Name, Vector2 At, float Dist)>();
        var mid = new Vector2(t.Width * 0.5f, t.Height * 0.5f);
        Vector2 LandRect(Vector2 half) => Units8aScene.FindRect(t, half, mid, taken, Units8aScene.Land) ?? mid;

        // Air: two rows of heavy gunships, the Continentals behind them (one loaded).
        var ac = LandRect(new Vector2(16f, 12f));
        for (int k = 0; k < 3; k++)
        {
            Spawn("uef_t3_heavy_gunship", k < 2 ? 0 : 1, ac + new Vector2(-10f + k * 5f, 4f), face);
            Spawn("cybran_t3_heavy_gunship", k < 2 ? 0 : 1, ac + new Vector2(-10f + k * 5f, -2f), face);
        }
        var loaded = Spawn("uef_t3_transport", 0, ac + new Vector2(7f, 2f), face);
        Spawn("uef_t3_transport", 0, ac + new Vector2(12f, -5f), face);
        var cargo = new List<UnitHandle>();
        foreach (var (id, n) in (ReadOnlySpan<(string, int)>)[("uef_t1_tank", 8), ("uef_t2_heavy_tank", 4), ("uef_t3_assault_bot", 2)])
            for (int k = 0; k < n; k++) cargo.Add(Spawn(id, 0, ac + new Vector2(7f, 2f), face));
        cams.Add(("air", ac - new Vector2(0, 12f), 46f)); // aircraft fly high: aim north of them, from further away

        // Land: Hoplites in rows, Bricks beside them; a few of army 1.
        var lc = LandRect(new Vector2(14f, 10f));
        for (int k = 0; k < 8; k++) Spawn("cybran_t2_rocket_bot", 0, lc + new Vector2(-10f + (k % 4) * 1.8f, -2f + (k / 4) * 2f), face);
        for (int k = 0; k < 3; k++) Spawn("cybran_t2_rocket_bot", 1, lc + new Vector2(-9f + k * 1.8f, 4.5f), face);
        for (int k = 0; k < 3; k++) Spawn("cybran_t3_armored_assault_bot", 0, lc + new Vector2(2f + k * 3f, -1f), face);
        Spawn("cybran_t3_armored_assault_bot", 1, lc + new Vector2(5f, 4.5f), face);
        cams.Add(("land", lc, 26f));

        // Megalith: one of each army, a Monkeylord for scale.
        var mc = LandRect(new Vector2(22f, 14f));
        Spawn("cybran_x_megalith", 0, mc + new Vector2(-9f, 0), face);
        Spawn("cybran_x_monkeylord", 0, mc + new Vector2(2f, 2f), face);
        Spawn("cybran_x_megalith", 1, mc + new Vector2(12f, -2f), face);
        cams.Add(("megalith", mc, 44f));

        // One tick so every unit is alive, then load the Continental and hold fire.
        sim.Step();
        int boarded = 0;
        if (!loaded.IsNone)
            foreach (var c in cargo)
                if (!c.IsNone && TransportSystem.CanCarry(w, loaded.Index, c.Index)) { TransportSystem.Board(w, loaded.Index, c.Index); boarded++; }
        Console.WriteLine($"fa scene: {boarded}/{cargo.Count} land units aboard the Continental");
        var cmds = new List<Command>();
        for (int a = 0; a < 2 && a < w.Armies.Length; a++)
            if (all[a].Count > 0) cmds.Add(new SetFireStateCommand(a, all[a].ToArray(), FireState.HoldFire));
        sim.Step(cmds);
        for (int k = 0; k < 20; k++) sim.Step();

        var cam = new Vector3(ac.X, ac.Y + 2f, 34f);
        string want = variant == "" ? "air" : variant;
        foreach (var (name, at, dist) in cams)
        {
            Console.WriteLine($"fa scene: {name} at {at.X:0},{at.Y:0} (--camera {at.X:0},{at.Y + 2:0},{dist:0})");
            if (name == want) cam = new Vector3(at.X, at.Y + 2f, dist);
        }
        cfg.SceneCamera = cam;
        Console.WriteLine($"fa scene '{(variant == "" ? "default" : variant)}': default camera {cam.X:0},{cam.Y:0},{cam.Z:0}");
    }
}
