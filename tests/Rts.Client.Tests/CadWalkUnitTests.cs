using System.Numerics;
using Rts.Client.Rendering;
using Rts.Client.Rendering.Cad;
using Rts.Client.ShaderData;
using Rts.Sim;
using Rts.Sim.Data;
using Rts.Sim.Map;
using Rts.Sim.Orders;
using Rts.Sim.World;
using Xunit.Abstractions;

namespace Rts.Client.Tests;

/// <summary>(Track C, G3) The test unit of a model with legs, moved by the simulation: a move order straight ahead, then one to
/// its left. It drives no faster than its legs, so the planted feet stay where they are put. The unit matrix is the ticks' place and
/// heading blended at 60 fps. The second test does the same with the models in <c>cadlab/</c> (skipped without).</summary>
public class CadWalkUnitTests(ITestOutputHelper output)
{
    private const int FramesPerTick = 6, Size = 256;
    private const float Height = 10f;

    private void Drive(string name, CadAsset asset, string dir)
    {
        var unit = CadTestUnits.Make(asset, dir);
        float scale = asset.FitScale(unit.Visual.Size);
        var pose = new CadPose(asset, scale);
        pose.Root = Matrix4x4.CreateTranslation(0, CadAsset.LiftM(asset.Glb.BoundsCad().Min.Z) * scale, 0);
        var rig = pose.Locomotion!;

        var db = new BlueprintDb { Armor = ArmorTable.LoadFor(DataPaths.UnitBlueprintDir) };
        db.Add(unit);
        db.FinalizeDb();
        var heights = new float[(Size + 1) * (Size + 1)];
        Array.Fill(heights, Height);
        var terrain = new Terrain(Size, Size, heights, 0f, [], [new Vector2(10, 10)], 1);
        var world = new SimWorld(db, terrain, [new Army { Index = 0, Team = 0 }], 7, unitCapacity: 4, projectileCapacity: 4);
        var sim = new Simulation(world);
        var me = world.SpawnUnit(db.IndexOf(unit.Id), 0, new Vector2(128, 64), MathF.PI / 2);

        var animator = new CadAnimator { Ground = terrain.GetHeight };
        var nodes = new Matrix4x4[asset.Nodes.Length];
        var down = new Vector3[rig.Legs.Length];
        var planted = new bool[rig.Legs.Length];
        double tick = 0;
        var (pos, heading) = (world.Units.Pos[me.Index], world.Units.Heading[me.Index]);
        float fastest = 0;

        float Run(Command? order, float seconds)
        {
            float slide = 0;
            for (int t = 0; t < (int)(seconds * 10); t++)
            {
                sim.Step(order != null && t == 0 ? [order] : []);
                var (next, nextHeading) = (world.Units.Pos[me.Index], world.Units.Heading[me.Index]);
                float turned = MathF.IEEERemainder(nextHeading - heading, MathF.Tau);
                fastest = MathF.Max(fastest, Vector2.Distance(pos, next) * 10);
                for (int f = 1; f <= FramesPerTick; f++)
                {
                    float share = f / (float)FramesPerTick, h = heading + turned * share;
                    var at = Vector2.Lerp(pos, next, share);
                    var place = new Vector3(at.X, Height, at.Y);
                    var matrix = Matrix4x4.CreateFromQuaternion(PoseRules.Rotation(h, PoseRules.Up(PoseKind.Ground, place, h, 0, 0, terrain)))
                                 * Matrix4x4.CreateTranslation(place);
                    animator.BeginFrame(tick += 1.0 / 60 / CadAnimator.SecondsPerTick);
                    var state = animator.Animate(pose, 0, 1, MotionSignals.Still(matrix), nodes);
                    for (int i = 0; i < rig.Legs.Length; i++)
                    {
                        var leg = rig.Legs[i];
                        var foot = Vector3.Transform(leg.FootRest, nodes[leg.Nodes[^1]] * matrix);
                        bool stands = !state.Walk!.Legs[i].Swinging;
                        if (stands && !planted[i]) down[i] = foot;
                        else if (stands) slide = MathF.Max(slide, 100f / leg.LinkLength * new Vector2(foot.X - down[i].X, foot.Z - down[i].Z).Length());
                        planted[i] = stands;
                    }
                }
                (pos, heading) = (next, nextHeading);
            }
            return slide;
        }

        float speed = unit.Movement.MaxSpeed, rate = unit.Movement.TurnRate;
        float seconds = MathF.Min(60f, MathF.Max(20f, 4f / rig.MaxCycleRate));
        float straight = Run(new IssueOrderCommand(0, [me], Order.MoveTo(new Vector2(128, 240)), false), seconds);
        float went = heading;
        float turn = Run(new IssueOrderCommand(0, [me], Order.MoveTo(new Vector2(16, pos.Y)), false), MathF.Min(90f, 90f / rate + seconds / 2));
        float turnedBy = float.RadiansToDegrees(MathF.Abs(MathF.IEEERemainder(heading - went, MathF.Tau)));
        output.WriteLine(FormattableString.Invariant(
            $"{name}: {rig.Legs.Length} legs, gait {rig.MaxWalkSpeed:0.000} u/s; unit {speed:0.000} u/s {rate:0.0} deg/s, driven {fastest:0.000} u/s, turned {turnedBy:0} deg: slide straight {straight:0.00}% turn {turn:0.00}%"));
        Assert.InRange(speed, 0.01f, CadTestUnits.WalkSpeedShare * rig.MaxWalkSpeed + 1e-4f);
        Assert.InRange(fastest, 0.9f * speed, 1.01f * speed);
        Assert.InRange(turnedBy, 60f, 120f);
        Assert.True(straight <= 1f && turn <= 1f, $"{name}: slide straight {straight:0.00}% turn {turn:0.00}%");
    }

    [Theory]
    [InlineData(8)]
    public void ATestUnitWalksNoFasterThanItsLegs(int legs)
    {
        var asset = LegTestModels.CreateAsset($"unit_{legs}", legs, 4, withSpine: true, explicitManifest: true);
        Drive($"{legs} legs", asset, Path.Combine(AppContext.BaseDirectory, "no_such_model_folder"));
    }

    [Theory]
    [InlineData("zampa")]
    [InlineData("centipiede_tronco")]
    [InlineData("centipiede")]
    [InlineData("centipiede_eroe")]
    public void TheModelsOfTheLabDoToo(string name)
    {
        string dir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../cadlab", name));
        if (!File.Exists(Path.Combine(dir, name + ".glb"))) { output.WriteLine($"cadlab absent at {dir}: skipped"); return; }
        Drive(name, CadAsset.Load(name, dir), dir);
    }
}
