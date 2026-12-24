using System.Numerics;
using Rts.Client.Menus;
using Rts.Sim;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Orders;
using Rts.Sim.Systems;
using Rts.Sim.World;

namespace Rts.Client;

/// <summary>
/// (R1) <c>--scene crowd[:5k|:16k][:march|:fight|:corner]</c>: the fixed crowds the renderer is measured on. Same units on the same
/// places every run: blocks of 16 x 16 units two units apart, a plain mix of T1 / T2 land units, the first two factions.
/// march (default): one block whose squares belong to the two armies in turn, weapons held, walks along +x; its front starts
/// 40 u past the map centre, so for about 40 s the centre is always covered. fight: two blocks face to face, 40 u apart around
/// the centre, attack. corner: the block stands in the far corner of the map and the camera pans slowly over it at the
/// closest zoom (<see cref="CornerPan"/>), the place where float coordinates are coarsest: anything that trembles, trembles there.
/// Maps: 512 for 5k, 1024 for 16k, or --map. Fog is off, so both armies are drawn. Cells where nothing can stand are skipped
/// and the block grows at its back.
/// </summary>
public static class CrowdScene
{
    public const string Name = "crowd";
    private const int Side = 16;
    private const float Gap = 2f, Square = Side * Gap;
    private static readonly string[] Mix =
    [
        FactionRoles.TankT1, FactionRoles.TankT1, FactionRoles.HeavyTankT2, FactionRoles.ArtilleryT1, FactionRoles.TankT1,
        FactionRoles.MobileAaT1, FactionRoles.HeavyTankT2, FactionRoles.TankT1, FactionRoles.MmlT2, FactionRoles.ScoutT1,
    ];

    public static bool Matches(string? scene) => scene == Name || scene?.StartsWith(Name + ":") == true;

    /// <summary>Units and mode of a scene name; an unknown word is an error, never another scene.</summary>
    public static (int Units, string Mode) Parse(string scene)
    {
        int units = 5000;
        string mode = "march";
        foreach (var word in scene.Split(':').Skip(1))
            switch (word)
            {
                case "5k": units = 5000; break;
                case "16k": units = 16000; break; // the store holds 16,384: room for the bases and what a fight adds
                case "march" or "fight" or "corner": mode = word; break;
                default: throw new ArgumentException($"unknown scene {scene} (crowd[:5k|:16k][:march|:fight|:corner])");
            }
        return (units, mode);
    }

    public static void ApplyDefaults(ClientOptions o)
    {
        int units = Parse(o.Scene!).Units;
        if (!o.MapSizeGiven) o.MapSize = units > 5000 ? 1024 : 512;
        o.Players = 2;
        o.NoFog = true;
    }

    /// <summary>Before the skirmish is created: one army of each of the first two factions.</summary>
    public static void Configure(GameConfig cfg, FactionDb factions)
    {
        for (int a = 0; a < 2; a++) cfg.Slots[a].Faction = factions.All[a % factions.All.Count].Id;
    }

    public static void Setup(Simulation sim, GameConfig cfg)
    {
        var w = sim.World;
        var (count, mode) = Parse(cfg.Scene!);
        var centre = new Vector2(w.Terrain.Width, w.Terrain.Height) * 0.5f;
        var cmds = new List<Command>();
        int across = (int)MathF.Ceiling(MathF.Sqrt(count / (float)(Side * Side)));
        if (mode == "fight")
            for (int a = 0; a < 2; a++)
            {
                float dir = a == 0 ? 1 : -1;
                var front = centre - new Vector2(dir * 20, 0);
                foreach (var (_, units, at) in Block(w, front, dir, across, count / 2, _ => a))
                    cmds.Add(new IssueOrderCommand(a, units, Order.AttackMoveTo(w.Terrain.Clamp(at + new Vector2(dir * 160, 0), 8)), false));
            }
        else
        {
            bool corner = mode == "corner";
            var front = corner ? new Vector2(w.Terrain.Width - 12, w.Terrain.Height - 12 - across * Square * 0.5f) : centre + new Vector2(40, 0);
            foreach (var (army, units, at) in Block(w, front, 1, across, count, square => (square / across + square % across) & 1))
                if (!corner) cmds.Add(new IssueOrderCommand(army, units, Order.MoveTo(at + new Vector2(w.Terrain.Width - 24 - front.X, 0)), false));
            // The commanders too: the far corner is an enemy base.
            for (int a = 0; a < 2; a++)
                cmds.Add(new SetFireStateCommand(a, [.. Enumerable.Range(0, w.Units.Capacity).Where(i => w.Units.Alive[i] && w.Units.Army[i] == a).Select(w.Units.HandleOf)], FireState.HoldFire));
            if (corner) centre = new Vector2(w.Terrain.Width - 60, w.Terrain.Height - 13 - Square);
        }
        sim.Step(cmds);
        cfg.SceneCamera = new Vector3(centre.X, centre.Y, mode == "corner" ? CornerPan.Distance : 110);
    }

    /// <summary>Spawns <paramref name="count"/> units in squares from the front line back, <paramref name="across"/> squares per rank.</summary>
    private static List<(int Army, UnitHandle[] Units, Vector2 At)> Block(SimWorld w, Vector2 front, float dir, int across, int count, Func<int, int> armyOf)
    {
        var squares = new List<(int, UnitHandle[], Vector2)>();
        int placed = 0;
        for (int square = 0; placed < count; square++)
        {
            int army = armyOf(square);
            var corner = front + new Vector2(-dir * (square / across) * Square, (square % across - across * 0.5f) * Square);
            if (corner.X is < 0 || corner.X > w.Terrain.Width) throw new InvalidOperationException($"the map is too small for the crowd: {placed} of {count} units placed");
            var units = new List<UnitHandle>(Side * Side);
            for (int k = 0; k < Side * Side && placed < count; k++)
            {
                var p = corner + new Vector2(-dir * (k / Side + 0.5f) * Gap, (k % Side + 0.5f) * Gap);
                if (p.X < 2 || p.Y < 2 || p.X > w.Terrain.Width - 2 || p.Y > w.Terrain.Height - 2 || !MovementSystem.CanStand(w, MotionLayer.Land, p)) continue;
                int bp = w.Blueprints.Factions.RoleBlueprint(w.Armies[army].Faction, Mix[(k + k / Side * 3) % Mix.Length]);
                if (bp < 0) continue;
                var h = w.SpawnUnit(bp, army, p, dir > 0 ? 0 : MathF.PI);
                if (h.IsNone) throw new InvalidOperationException($"the unit store is full: {placed} of {count} units placed");
                units.Add(h);
                placed++;
            }
            if (units.Count > 0) squares.Add((army, units.ToArray(), corner + new Vector2(-dir, 1) * Square * 0.5f));
        }
        return squares;
    }

    /// <summary>The slow pan of <c>:corner</c>, or null for every other game.</summary>
    public static CornerPan? PanOf(GameConfig cfg) => Matches(cfg.Scene) && Parse(cfg.Scene!).Mode == "corner" ? new CornerPan() : null;

    /// <summary>Moves the camera's focus along +x. The place comes from the time as a double, never from adding small steps to a
    /// coarse float: a tremble on the screen is the renderer's.</summary>
    public sealed class CornerPan
    {
        public const float Speed = 0.5f, Distance = 3f;
        private double _time;
        private float _x = float.NaN;

        public void Frame(RtsCamera cam, float dt)
        {
            if (float.IsNaN(_x)) _x = cam.Focus.X;
            _time += dt;
            cam.LookAt((float)(_x + _time * Speed), cam.Focus.Z, cam.TargetDistance);
        }
    }
}
