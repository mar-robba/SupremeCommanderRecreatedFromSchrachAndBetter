using System.Numerics;
using Rts.Client.Menus;
using Rts.Sim;
using Rts.Sim.Core;
using Rts.Sim.Map;
using Rts.Sim.Orders;
using Rts.Sim.Systems;
using Rts.Sim.Transport;
using Rts.Sim.World;

namespace Rts.Client;

/// <summary>
/// <c>--scene looks[:fog|:deep]</c>: every unit that is not drawn as a plain solid one, standing still so that two pictures can be compared (R5): structures
/// half built, two upgrades, one's own cloaked units one behind the other, tanks under a C-6 in the air (around the start of army 0); <b>fog</b>: structures of
/// army 1 seen once and now in the fog; <b>deep</b>: amphibious tanks on the sea bed, deeper and deeper. Who dies: <see cref="DeathScene"/>; who arrives: its
/// <c>warp</c>. Archipelago preset, map 256, 2 players, no AI, fog on.
/// </summary>
public static class LooksScene
{
    public const string Name = "looks";
    private static readonly string[] Variants = ["", "fog", "deep"];

    public static void ApplyDefaults(ClientOptions o)
    {
        if (!Variants.Contains(Variant(o.Scene!))) throw new ArgumentException("unknown scene " + o.Scene + " (looks[:fog|:deep])");
        if (!o.PresetGiven) o.Preset = MapPreset.Archipelago;
        if (!o.MapSizeGiven) o.MapSize = 256;
        o.GameOptions ??= "victory=sandbox";
        o.Players = 2;
    }

    private static string Variant(string scene) => scene.Contains(':') ? scene[(scene.IndexOf(':') + 1)..] : "";

    public static void Setup(Simulation sim, GameConfig cfg)
    {
        SimWorld w = sim.World;
        Terrain t = w.Terrain;
        foreach (var a in w.Armies) a.IsAI = false;
        w.Armies[0].Eco.Energy = 1e4f;
        w.Armies[0].Eco.Mass = 0; // without it the upgrades stand still
        Vector2 home = t.StartPositions[0];
        const float South = MathF.PI / 2;
        UnitHandle Unit(string id, Vector2 at, int army = 0, float built = 1)
        {
            UnitHandle h = w.SpawnUnit(w.Blueprints.IndexOf(id), army, t.Clamp(at, 4f), South, complete: built >= 1);
            if (built < 1 && !h.IsNone) w.Units.BuildFraction[h.Index] = built;
            return h;
        }

        Unit("uef_t3_power_generator", home + new Vector2(0, 24)); // for the cloaks
        Unit("uef_t1_land_factory", home + new Vector2(-15, -10), built: 0.5f);
        Unit("cybran_t2_shield_ed1", home + new Vector2(-5, -9), built: 0.25f);
        Unit("uef_t3_power_generator", home + new Vector2(5, -10), built: 0.8f);
        UnitHandle[] upgraded = [Unit("uef_t1_land_factory", home + new Vector2(16, -10)), Unit("uef_t1_radar", home + new Vector2(-13, 3))];
        Unit("cybran_commander+CloakingGenerator", home + new Vector2(6, 5));
        Unit("cybran_commander+CloakingGenerator", home + new Vector2(6.7f, 3.4f));
        Unit("cybran_t1_scout", home + new Vector2(11, 6));
        Unit("cybran_t1_assault_bot", home + new Vector2(11.3f, 4.6f));
        UnitHandle transport = Unit("uef_t1_transport", home + new Vector2(-4, 6));
        UnitHandle[] cargo = [.. Enumerable.Range(0, 4).Select(k => Unit("uef_t1_tank", home + new Vector2(-6 + k, 6)))];

        // Seen once: an eye beside them for one tick, then gone.
        Vector2 far = Nearest(t, new Vector2(t.Width, t.Height) - home, p => t.GetHeight(p.X, p.Y) > t.WaterLevel + 0.5f && Vector2.Distance(p, home) > 90);
        Unit("uef_t2_land_factory", far + new Vector2(-6, 0), army: 1);
        Unit("cybran_t2_power_generator", far + new Vector2(3, 1), army: 1);
        Unit("uef_t2_point_defense", far + new Vector2(9, 2), army: 1);
        UnitHandle eye = Unit("uef_t1_scout", far + new Vector2(2, 6));

        float deepest = 0;
        for (int z = 8; z < t.Height - 8; z += 2)
            for (int x = 8; x < t.Width - 8; x += 2) deepest = MathF.Max(deepest, t.WaterLevel - t.GetHeight(x, z));
        Vector2 deep = default;
        for (int k = 0; k < 5; k++) // from half a unit's height under water to the deepest place there is
        {
            float depth = 1.2f + (deepest * 0.95f - 1.2f) * k / 4;
            deep = Nearest(t, k == 0 ? home : deep, p => t.WaterLevel - t.GetHeight(p.X, p.Y) >= depth);
            Unit("cybran_t2_amphibious_tank", deep);
            Console.WriteLine($"looks scene: tank at depth {t.WaterLevel - t.GetHeight(deep.X, deep.Y):0.0}: --camera {deep.X:0},{deep.Y:0},14");
        }

        sim.Step([new UpgradeCommand(0, upgraded)]);
        foreach (UnitHandle h in upgraded) w.Units.Upgrade[h.Index].Fraction = 0.5f;
        foreach (UnitHandle h in cargo)
            if (TransportSystem.CanCarry(w, transport.Index, h.Index)) TransportSystem.Board(w, transport.Index, h.Index);
        w.KillUnit(eye.Index, UnitHandle.None);
        for (int k = 0; k < 10; k++) sim.Step();

        cfg.SceneCamera = Variant(cfg.Scene!) switch
        {
            "fog" => new(far.X, far.Y + 2, 34),
            "deep" => new(deep.X, deep.Y, 20),
            _ => new(home.X, home.Y, 40),
        };
        Console.WriteLine($"looks scene: start {home.X:0},{home.Y:0}, seen once {far.X:0},{far.Y:0}, deepest {deep.X:0},{deep.Y:0}; the camera takes a tilt too: --camera x,z,dist,degrees");
    }

    /// <summary>The place nearest to <paramref name="from"/> where <paramref name="fits"/> holds, in steps of 2.</summary>
    private static Vector2 Nearest(Terrain t, Vector2 from, Func<Vector2, bool> fits)
    {
        Vector2 best = from;
        float least = float.MaxValue;
        for (int z = 12; z < t.Height - 12; z += 2)
            for (int x = 12; x < t.Width - 12; x += 2)
            {
                var p = new Vector2(x, z);
                float d = Vector2.DistanceSquared(p, from);
                if (d < least && fits(p)) (best, least) = (p, d);
            }
        return best;
    }
}
