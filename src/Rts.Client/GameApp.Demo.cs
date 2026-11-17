using System.Numerics;
using Raylib_cs;
using Rts.Client.Audio;
using Rts.Client.Input;
using Rts.Client.Menus;
using Rts.Client.Rendering;
using Rts.Client.UI;
using Rts.Sim;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Map;
using Rts.Sim.Orders;
using Rts.Sim.World;

namespace Rts.Client;

public static partial class GameApp
{
    /// <summary>Demo battle: two groups of mixed T1 units per army near each base, attack-moving at each other.</summary>
    public static void SpawnDemo(Simulation sim, int stress = 0)
    {
        var w = sim.World;
        var db = w.Blueprints;
        string[] kinds = ["uef_t1_tank", "uef_t1_tank", "uef_t1_artillery", "uef_t1_mobile_aa", "uef_t1_scout"];
        var center = new Vector2(w.Terrain.Width * 0.5f, w.Terrain.Height * 0.5f);
        var cmds = new List<Command>();
        for (int a = 0; a < w.Armies.Length; a++)
        {
            var sp = w.Terrain.StartPositions[a];
            var dir = Vector2.Normalize(center - sp);
            var right = new Vector2(-dir.Y, dir.X);
            var units = new List<UnitHandle>();
            for (int k = 0; k < 60; k++)
            {
                var p = sp + dir * (14 + (k / 12) * 2.2f) + right * ((k % 12) - 5.5f) * 2.2f;
                var h = w.SpawnUnit(db.IndexOf(kinds[k % kinds.Length]), a, p, DMath.HeadingOf(dir));
                if (!h.IsNone) units.Add(h);
            }
            cmds.Add(new IssueOrderCommand(a, units.ToArray(), Order.AttackMoveTo(center), false));
            if (stress > 0) cmds.Add(SpawnStress(w, a, sp, dir, right, center, stress));
        }
        sim.Step(cmds);
    }

    /// <summary>--stress N: N extra mixed mobile units for army a in a grid in front of its base (perf testing).</summary>
    private static Command SpawnStress(SimWorld w, int a, Vector2 sp, Vector2 dir, Vector2 right, Vector2 center, int n)
    {
        var db = w.Blueprints;
        var kinds = db.All.Where(b => b.IsMobile && !b.Has(UnitCategory.Commander)).Select(b => b.Index).ToArray();
        int side = (int)MathF.Ceiling(MathF.Sqrt(n));
        var units = new List<UnitHandle>(n);
        for (int k = 0; k < n; k++)
        {
            var p = w.Terrain.Clamp(sp + dir * (24 + (k / side) * 1.9f) + right * ((k % side) - side * 0.5f) * 1.9f, 2f);
            var h = w.SpawnUnit(kinds[k % kinds.Length], a, p, DMath.HeadingOf(dir));
            if (!h.IsNone) units.Add(h);
        }
        return new IssueOrderCommand(a, units.ToArray(), Order.AttackMoveTo(center), false);
    }

    public static void DebugKeys(GameContext ctx)
    {
        if (Input.Hotkeys.PauseGame.Pressed()) ctx.Runner.Paused = !ctx.Runner.Paused;
        // (6b) Game options: a locked speed ignores + / - (pause still works); debug spawns only with cheats (or sandbox).
        var snap = ctx.Snapshots.Current;
        bool up = Input.Hotkeys.SpeedUp.Pressed(), down = Input.Hotkeys.SpeedDown.Pressed();
        if ((up || down) && snap?.Options.LockedSpeed is float locked) Persistence.Toasts.Show($"Game speed is locked at {locked:0.#}x");
        else
        {
            if (up) ctx.Runner.Speed = MathF.Min(8f, ctx.Runner.Speed * 2f);
            if (down) ctx.Runner.Speed = MathF.Max(0.125f, ctx.Runner.Speed * 0.5f);
        }
        // F1 = help overlay (UI/HelpOverlay); the debug tank spawns are Ctrl+F1 / Ctrl+F2.
        bool f1 = Input.Hotkeys.DebugSpawnOwn.Pressed(), f2 = Input.Hotkeys.DebugSpawnEnemy.Pressed();
        if ((f1 || f2) && (snap?.Options.Cheats == true || snap?.Sandbox != null) && ctx.PickGround(Raylib.GetMousePosition()) is Vector3 g)
        {
            int army = f1 ? ctx.LocalArmy : (ctx.LocalArmy + 1) % ctx.ArmyColors.Length;
            ctx.Runner.Enqueue(new DebugSpawnCommand(army, ctx.Db.IndexOf("uef_t1_tank"), new Vector2(g.X, g.Z), 10));
        }
    }
}
