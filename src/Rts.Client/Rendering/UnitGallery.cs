using System.Diagnostics;
using System.Numerics;
using Rts.Sim.Data;
using Rts.Sim.Map;

namespace Rts.Client.Rendering;

/// <summary>
/// <c>--gallery</c>: every shape that the program builds by itself, once, in rows beside the first start place. Their turrets sweep, and the third one is a
/// building site that rises and falls. They are no units of the game: blueprints made here, that no table of blueprints knows.
/// </summary>
public sealed class UnitGallery
{
    public const float Heading = MathF.PI * 0.5f - 0.6f;
    const int BuildingSite = 2;

    public (UnitBlueprint Bp, Vector3 At)[] Things { get; }

    /// <summary>Alone, for who makes the models (<see cref="MeshPool"/>: they come after all others, in this order).</summary>
    public UnitBlueprint[] Blueprints => Array.ConvertAll(Things, thing => thing.Bp);

    public UnitGallery(Terrain terrain)
    {
        var shapes = new (string shape, Vector3 size, UnitCategory cats)[]
        {
            ("commander", new(2, 2.6f, 2), UnitCategory.Commander), ("engineer", new(0.8f, 0.6f, 1), 0),
            ("tank", new(1, 0.7f, 1.4f), 0), ("bot", new(0.9f, 1.2f, 0.8f), 0), ("artillery", new(1, 0.7f, 1.4f), 0),
            ("aa", new(1, 0.8f, 1.3f), UnitCategory.AntiAir), ("scout", new(0.6f, 0.5f, 0.9f), 0),
            ("fighter", new(1.4f, 0.5f, 1.6f), 0), ("bomber", new(1.8f, 0.6f, 2), 0), ("gunship", new(1.6f, 0.7f, 1.8f), 0),
            ("transport", new(2.2f, 0.9f, 3.2f), 0), ("factory", new(6, 2.2f, 6), 0), ("factory", new(6, 1.8f, 6), UnitCategory.Air),
            ("mex", new(1.8f, 1.2f, 1.8f), 0), ("pgen", new(1.8f, 1.6f, 1.8f), 0), ("pgen", new(3.6f, 2.4f, 3.6f), UnitCategory.HydroCarbon),
            ("storage", new(1.8f, 1.0f, 1.8f), UnitCategory.MassStorage), ("storage", new(1.8f, 1.4f, 1.8f), UnitCategory.EnergyStorage),
            ("defense", new(1.6f, 1.6f, 1.6f), 0), ("defense", new(1.6f, 1.4f, 1.6f), UnitCategory.AntiAir), ("radar", new(1.4f, 3, 1.4f), 0),
            ("wall", new(1, 1, 1), 0), ("frigate", new(2.2f, 2.2f, 7), 0), ("destroyer", new(3, 2.6f, 10), 0), ("cruiser", new(3.4f, 3, 12), 0),
            ("sub", new(1.6f, 1.2f, 6), 0), ("experimental", new(9, 7, 10), 0), ("box", new(1, 1, 1), 0),
            ("battleship", new(5, 4.2f, 18), 0), ("sonar", new(1.4f, 2.2f, 1.4f), UnitCategory.Sonar), ("sonar", new(1.7f, 3, 1.7f), UnitCategory.Sonar | UnitCategory.Tech2),
            ("torpedo_launcher", new(1.6f, 1, 1.6f), UnitCategory.AntiNaval), ("torpedo_bomber", new(1.9f, 0.6f, 2.2f), UnitCategory.Air | UnitCategory.AntiNaval),
            ("naval_factory", new(10, 3.4f, 10), UnitCategory.Naval | UnitCategory.Tech3),
        };
        var origin = terrain.StartPositions[0] + new Vector2(22, -10);
        Console.WriteLine($"Gallery origin: {origin}");
        Things = new (UnitBlueprint, Vector3)[shapes.Length];
        for (int i = 0; i < shapes.Length; i++)
        {
            var (shape, size, cats) = shapes[i];
            bool air = shape is "fighter" or "bomber" or "gunship" or "transport";
            bool structure = shape is "factory" or "mex" or "pgen" or "storage" or "defense" or "radar" or "wall";
            var bp = new UnitBlueprint
            {
                Id = "gallery_" + i, Index = -1000 - i,
                Visual = new VisualBlueprint { Shape = shape, Size = size },
                CategoryFlags = cats | (structure ? UnitCategory.Structure : UnitCategory.Mobile) | (air ? UnitCategory.Air : 0),
                Weapons = shape is "engineer" or "factory" or "mex" or "pgen" or "storage" or "radar" or "wall" ? [] : [new WeaponBlueprint()],
            };
            if (air) bp.Movement.Layer = MotionLayer.Air;
            var p = origin + new Vector2(i % 7 * 9f, i / 7 * 12f);
            float y = terrain.GetHeight(p) + (air ? 4f : 0f);
            if (shape is "frigate" or "destroyer" or "cruiser" or "sub") y = MathF.Max(y, terrain.WaterLevel);
            Things[i] = (bp, new Vector3(p.X, y, p.Y));
        }
    }

    /// <summary>How far the turrets are turned from the front of the body.</summary>
    public static float Turn(float time) => MathF.Sin(time) * 0.8f;

    /// <summary>1 = whole.</summary>
    public static float Built(int thing, float time) => thing == BuildingSite ? 0.25f + 0.5f * (MathF.Sin(time) * 0.5f + 0.5f) : 1f;

    /// <summary>On Vulkan: a row of the frame for each.</summary>
    /// <param name="pool">Made with <see cref="Blueprints"/>.</param>
    public void AddTo(FrameUnits rows, MeshPool pool, int armies, float time)
    {
        for (int i = 0; i < Things.Length; i++)
            rows.Add(pool.FirstExtra + i, i % armies, Things[i].At, PoseRules.Rotation(Heading, Vector3.UnitY), Turn(time)).Built = Built(i, time);
    }

    /// <summary>(V3) With <c>--perf-log</c>: builds the models one after the other and prints how long it took, the number that the unit materials (baked AO) are
    /// checked against.</summary>
    public static void PrintBuildTimes(IEnumerable<UnitBlueprint> blueprints, Action<UnitBlueprint> build)
    {
        double total = 0, max = 0;
        string slowest = "";
        int n = 0;
        foreach (UnitBlueprint bp in blueprints)
        {
            long start = Stopwatch.GetTimestamp();
            build(bp);
            double ms = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            (total, n) = (total + ms, n + 1);
            if (ms > max) (max, slowest) = (ms, bp.Id);
        }
        Console.WriteLine($"model build: {n} models, total {total:F0} ms, mean {total / Math.Max(1, n):F2} ms, slowest {max:F1} ms ({slowest}); ao raster {Materials.UnitAo.RasterTicks * 1000.0 / Stopwatch.Frequency:F0} ms, march {Materials.UnitAo.MarchTicks * 1000.0 / Stopwatch.Frequency:F0} ms");
    }
}
