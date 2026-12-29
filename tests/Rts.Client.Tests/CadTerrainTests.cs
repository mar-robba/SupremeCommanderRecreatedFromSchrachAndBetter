using System.Diagnostics;
using System.Numerics;
using Rts.Client.Rendering;
using Rts.Client.Rendering.Cad;
using Rts.Client.ShaderData;
using Rts.Sim.Map;
using Xunit.Abstractions;

namespace Rts.Client.Tests;

/// <summary>(Track C, G3) A walking unit on a hilly map, posed by the call the renderer makes: <see cref="CadAnimator.Animate"/> with
/// <see cref="CadAnimator.Ground"/> = the terrain's height and the unit matrix of a land unit's row (terrain height, lean, heading).
/// The feet are read from the matrices drawn. The second test does the same with the models in <c>cadlab/</c> (skipped without).</summary>
public class CadTerrainTests(ITestOutputHelper output)
{
    private const float Dt = 1f / 60f;

    /// <summary>Gentle hills: slopes up to 15 %, 30 units from one crest to the next.</summary>
    private static Terrain Hills(int size)
    {
        var h = new float[(size + 1) * (size + 1)];
        const float wave = 30f, height = 0.15f * wave / MathF.Tau;
        for (int z = 0; z <= size; z++)
            for (int x = 0; x <= size; x++)
                h[z * (size + 1) + x] = 10f + height * MathF.Sin(MathF.Tau * z / wave) * MathF.Cos(MathF.Tau * x / (2.3f * wave));
        return new Terrain(size, size, h, 0f, [], [], 1);
    }

    /// <summary>Worst planted slide, depth and height off the ground (% of the leg) and largest spine bend (degrees).</summary>
    private sealed record Walked(float Slide, float Depth, float Off, float Yaw, float Pitch, double Microseconds)
    {
        public override string ToString() => FormattableString.Invariant(
            $"slide {Slide:0.00}% depth {Depth:0.00}% above {Off:0.00}% yaw {Yaw:0.0} deg pitch {Pitch:0.0} deg {Microseconds:0} us/frame");
    }

    /// <summary>Sets off, walks at the rig's own top speed (turning: at 0.6 of it, the turn adding 0.3 to the farthest foot, which
    /// so stays under the top speed) and stops.</summary>
    private static Walked Walk(CadPose pose, Terrain? terrain, bool turns, float walkSeconds)
    {
        var rig = pose.Locomotion!;
        var animator = new CadAnimator { Ground = terrain == null ? null : terrain.GetHeight };
        var world = new Matrix4x4[pose.Asset.Nodes.Length];
        float footRadius = rig.Legs.Max(l => new Vector2(l.StraightFoot.X, l.StraightFoot.Z).Length());
        float rate = turns ? 0.3f * rig.MaxWalkSpeed / footRadius : 0f;
        float top = (turns ? 0.6f : 1f) * rig.MaxWalkSpeed;
        var at = new Vector2(128f, 80f);
        float heading = MathF.PI * 0.5f;
        var down = new Vector3[rig.Legs.Length];
        var planted = new bool[rig.Legs.Length];
        float slide = 0, depth = 0, off = 0, yaw = 0, pitch = 0;
        int frames = (int)(walkSeconds / Dt), stop = frames + 180, timed = 0;
        var clock = new Stopwatch();
        double tick = 0;
        for (int f = 0; f <= stop; f++, tick += Dt / CadAnimator.SecondsPerTick)
        {
            float speed = top * Math.Clamp(MathF.Min(f, frames - f) / 30f, 0, 1); // half a second to get going and to stop
            if (f > frames / 3) heading += rate * speed / top * Dt;
            at += speed * Dt * new Vector2(MathF.Cos(heading), MathF.Sin(heading));
            var pos = new Vector3(at.X, terrain?.GetHeight(at.X, at.Y) ?? 0f, at.Y);
            var unit = Matrix4x4.CreateFromQuaternion(PoseRules.Rotation(heading, PoseRules.Up(PoseKind.Ground, pos, heading, 0, 0, terrain)))
                       * Matrix4x4.CreateTranslation(pos);
            animator.BeginFrame(tick);
            if (f > 30) { clock.Start(); timed++; }
            var state = animator.Animate(pose, 0, 1, MotionSignals.Still(unit), world);
            clock.Stop();
            for (int s = 0; s < rig.Spine.Length; s++)
            {
                float bend = MathF.Abs(state.Walk!.Spine.Q[s] - rig.Spine[s].StraightValue);
                if (rig.Spine[s].Role == CadJointRole.SpineYaw) yaw = MathF.Max(yaw, bend);
                else pitch = MathF.Max(pitch, bend);
            }
            for (int i = 0; i < rig.Legs.Length; i++)
            {
                var leg = rig.Legs[i];
                var foot = Vector3.Transform(leg.FootRest, world[leg.Nodes[^1]] * unit);
                bool stands = !state.Walk!.Legs[i].Swinging;
                if (stands)
                {
                    float percent = 100f / leg.LinkLength;
                    float there = (terrain?.GetHeight(foot.X, foot.Z) ?? unit.M42) + pose.Root.M42 + leg.FootRest.Y;
                    depth = MathF.Max(depth, (there - foot.Y) * percent);
                    off = MathF.Max(off, (foot.Y - there) * percent);
                    if (!planted[i]) down[i] = foot;
                    else slide = MathF.Max(slide, new Vector2(foot.X - down[i].X, foot.Z - down[i].Z).Length() * percent);
                }
                planted[i] = stands;
            }
        }
        return new Walked(slide, depth, off, yaw, pitch, clock.Elapsed.TotalMicroseconds / Math.Max(1, timed));
    }

    [Theory]
    [InlineData(4)]
    [InlineData(8)]
    [InlineData(12)]
    public void PlantedFeetStayOnTheTerrainAndDoNotSlide(int legs)
    {
        var asset = LegTestModels.CreateAsset($"terrain_{legs}", legs, 4, withSpine: legs >= 6, explicitManifest: true);
        var pose = new CadPose(asset, 1f);
        var w = Walk(pose, Hills(256), turns: false, walkSeconds: 20f);
        output.WriteLine($"{legs} legs: {w}");
        Assert.True(w.Slide <= 1f && w.Depth <= 1f && w.Off <= 1f, w.ToString());
    }

    [Theory]
    [InlineData("zampa")]
    [InlineData("centipiede_tronco")]
    [InlineData("centipiede")]
    [InlineData("centipiede_eroe")]
    public void TheModelsOfTheLabWalk(string name)
    {
        string dir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../cadlab", name));
        if (!File.Exists(Path.Combine(dir, name + ".glb"))) { output.WriteLine($"cadlab absent at {dir}: skipped"); return; }
        var asset = CadAsset.Load(name, dir);
        var bp = CadTestUnits.Make(asset, dir);
        float scale = asset.FitScale(bp.Visual.Size); // as the game draws it
        var clock = Stopwatch.StartNew();
        var pose = new CadPose(asset, scale);
        double build = clock.Elapsed.TotalMilliseconds;
        pose.Root = Matrix4x4.CreateTranslation(0, CadAsset.LiftM(asset.Glb.BoundsCad().Min.Z) * scale, 0);
        var rig = pose.Locomotion!;
        output.WriteLine(FormattableString.Invariant(
            $"{name}: {rig.Legs.Length} legs, leg {rig.AvgLegLength:0.00} u, {rig.Spine.Length} spine joints, scale {scale:0.000} u/m, rig {build:0} ms, walk {rig.MaxWalkSpeed:0.00} u/s, unit speed {bp.Movement.MaxSpeed:0.00} u/s"));
        var terrain = Hills(256);
        float seconds = MathF.Min(60f, MathF.Max(20f, 4f / rig.MaxCycleRate));
        foreach (var (what, ground, turns) in new[] { ("flat straight", null, false), ("flat turning", null, true), ("hills straight", terrain, false), ("hills turning", terrain, true) })
        {
            var w = Walk(pose, ground, turns, seconds);
            output.WriteLine($"  {what}: {w}");
            Assert.True(w.Slide <= 1f && w.Depth <= 1f && w.Off <= 1f, $"{name} {what}: {w}");
        }
    }
}
