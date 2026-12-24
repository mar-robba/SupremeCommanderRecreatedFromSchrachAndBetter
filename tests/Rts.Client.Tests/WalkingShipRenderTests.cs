using System.Numerics;
using Rts.Client.Rendering;
using Rts.Client.ShaderData;
using Rts.Sim.Data;

namespace Rts.Client.Tests;

/// <summary>Walking ships (Salem) ashore: hull lift, leg reach, gait amplitude and the leg-segment matrix.</summary>
public class WalkingShipRenderTests
{
    private const float MinY = -0.78f, H = 2.6f; // Salem: CyShipHull bottom = -0.3 h

    [Fact]
    public void AtSeaTheSnapshotHeightIsKept()
    {
        Assert.Equal(10f, UnitRenderer.WalkingShipY(10f, 4f, MinY, H));
        Assert.False(UnitRenderer.WalkingShipLegsOut(10f, 4f, MinY, H));
    }

    [Fact]
    public void OnLandTheKeelClearsTheGround()
    {
        float ground = 12f;
        float y = UnitRenderer.WalkingShipY(ground, ground, MinY, H);
        Assert.Equal(UnitRenderer.WalkClearance * H, y + MinY - ground, 4);
        Assert.True(UnitRenderer.WalkingShipLegsOut(y, ground, MinY, H));
    }

    [Fact]
    public void LiftIsContinuousFromShallowsToShore()
    {
        float water = 10f, last = float.MinValue;
        for (float g = 7f; g <= 11f; g += 0.05f)
        {
            float y = UnitRenderer.WalkingShipY(MathF.Max(g, water), g, MinY, H);
            Assert.True(y >= last - 1e-4f && y - last < 0.2f || last == float.MinValue, $"jump at ground {g}: {last} -> {y}");
            last = y;
        }
    }

    /// <summary>(R5) Out of deep water, up a beach and onto dry land, a frame at a time: the bones of its legs on vk against the places of gl's boxes, with
    /// gl's own lines written out; feet on the ground, and nothing jumps on the way.</summary>
    [Theory]
    [InlineData(1f)]
    [InlineData(0f)]
    public void ItsLegsCarryItAshore(float walk)
    {
        const float water = 10, heading = 0.3f, frameTime = 1 / 60f;
        var heights = new float[129 * 129];
        for (int i = 0; i < heights.Length; i++) heights[i] = Math.Clamp(3 + (i % 129 - 30) * 0.2f, 3, 14) + 0.2f * MathF.Sin(i / 129 * 0.8f);
        var beach = new Rts.Sim.Map.Terrain(128, 128, heights, water, [], [new Vector2(20, 20), new Vector2(100, 100)], 1);
        UnitBlueprint bp = PoseTableTests.Db[PoseTableTests.Db.IndexOf("cybran_t2_destroyer")];
        ModelMesh mesh = ModelMesh.Of(bp);
        ModelRig rig = mesh.Rig!;
        var (w, h, l) = (bp.Visual.Size.X, bp.Visual.Size.Y, bp.Visual.Size.Z);
        Assert.Equal(-UnitRenderer.WalkDraft * h, mesh.Row.MinY, 0.001f);
        UnitPart[] legs = [.. rig.Parts.Where(p => p.Channel == RigChannel.Reach)];
        Assert.Equal((4, 16), (legs.Length, rig.Bones));
        var used = new HashSet<uint>(mesh.Vertices[..(int)mesh.Row.Levels[1].FirstVertex].ToArray().Select(v => v.Bone));
        Assert.All(Enumerable.Range((int)UnitVertex.FirstMoving, 16), bone => Assert.Contains((uint)bone, used));

        var bones = new BoneRow[rig.Bones];
        var last = new Vector3[16];
        var (afloat, half, ashore) = (0, 0, 0);
        for (int frame = 0; frame < 2600; frame++)
        {
            float x = 25 + frame * 0.03f, time = frame * frameTime, ground = beach.GetHeight(x, 64);
            var at = new Vector3(x, UnitRenderer.WalkingShipY(MathF.Max(ground, water), ground, mesh.Row.MinY, h), 64);
            var row = new UnitRow { Position = at, Rotation = PoseRules.Rotation(heading, Vector3.UnitY), Scale = 1 };
            UnitBones.Body(rig, row, new PartsMotion(4, time, 0, walk, false, false), beach, bones);
            bool legsOut = UnitRenderer.WalkingShipLegsOut(at.Y, ground, mesh.Row.MinY, h);
            float down = UnitRenderer.WalkingShipLegsDown(at.Y, ground, h);
            Assert.Equal(legsOut, down > 0);
            int stand = 0;
            for (int k = 0; k < 4; k++)
            {
                UnitPart leg = legs[k];
                Span<BoneRow> own = bones.AsSpan(leg.Bone - (int)UnitVertex.FirstMoving, 4);
                Vector3 hip = End(own[0], leg.Pivot), knee = End(own[1], leg.Knee), foot = End(own[3], leg.Foot);
                Assert.True(Vector3.Distance(knee, End(own[2], leg.Knee)) < 0.001f, "the two halves meet at the knee");
                Along(own[0], leg.Knee - leg.Pivot, knee - hip);
                Along(own[1], leg.Knee - leg.Pivot, knee - hip);
                Along(own[2], leg.Foot - leg.Knee, foot - knee);
                Along(own[3], leg.Foot - leg.Knee, foot - knee);
                for (int e = 0; e < 3; e++)
                {
                    Vector3 end = e == 0 ? hip : e == 1 ? knee : foot;
                    if (frame > 0) Assert.True(Vector3.Distance(end, last[k * 4 + e]) < 0.12f, $"frame {frame}, x {x}, leg {k}, end {e}: {last[k * 4 + e]} -> {end}");
                    last[k * 4 + e] = end;
                }
                if (down <= 0)
                {
                    foreach (BoneRow bone in own) Assert.True(bone.Position.Length() < 0.001f && MathF.Abs(bone.Rotation.W) > 0.99999f, $"x {x}: afloat its legs are folded");
                    continue;
                }
                if (down < 1) continue;
                // gl's lines, as they were.
                int sd = leg.Pivot.X < 0 ? -1 : 1;
                float zf = leg.Pivot.Z > 0 ? 0.1f : -0.24f, ph = time * 4.2f + 4 * 0.9f + ((sd, zf) is (-1, 0.1f) or (1, -0.24f) ? 0 : MathF.PI);
                var fwd = new Vector3(MathF.Cos(heading), 0, MathF.Sin(heading));
                var right = new Vector3(MathF.Sin(heading), 0, -MathF.Cos(heading));
                var oldHip = at + right * (sd * 0.44f * w) + Vector3.UnitY * (0.21f * h) + fwd * (zf * l);
                var oldFoot = at + right * (sd * 1.5f * w) + fwd * (zf * l + (zf > 0 ? 0.07f : -0.07f) * l - walk * 0.1f * l * MathF.Cos(ph));
                oldFoot.Y = beach.GetHeight(oldFoot.X, oldFoot.Z) + walk * 0.16f * h * MathF.Max(0, MathF.Sin(ph));
                var oldKnee = Vector3.Lerp(oldHip, oldFoot, 0.5f);
                oldKnee.Y = MathF.Max(oldHip.Y, oldFoot.Y) + 0.42f * h;
                Matrix4x4 upper = UnitRenderer.Segment(oldHip, oldKnee, 0.09f * w), lower = UnitRenderer.Segment(oldKnee, oldFoot, 0.06f * w);
                Near(Vector3.Transform(Vector3.Zero, upper), hip, "hip");
                Near(Vector3.Transform(Vector3.UnitZ, upper), knee, "knee");
                Near(Vector3.Transform(Vector3.Zero, lower), knee, "knee below");
                Near(Vector3.Transform(Vector3.UnitZ, lower), foot, "foot");
                if (MathF.Abs(foot.Y - beach.GetHeight(foot.X, foot.Z)) < 0.01f) stand++;
            }
            if (down < 1) { if (down <= 0) afloat++; continue; }
            Assert.True(stand >= (walk > 0 ? 2 : 4), $"x {x}: only {stand} feet on the ground");
            Assert.True(at.Y + mesh.Row.MinY > ground);
            if (ground < water) half++; else ashore++;

            Vector3 End(BoneRow bone, Vector3 rest) => row.Placed(bone.Position + Vector3.Transform(rest, bone.Rotation));
            void Along(BoneRow bone, Vector3 rest, Vector3 now) =>
                Assert.True(Vector3.Dot(Vector3.Transform(Vector3.Normalize(rest), row.Rotation * bone.Rotation), Vector3.Normalize(now)) > 0.99999f, $"x {x}: a limb is turned off its own way");
            void Near(Vector3 rule, Vector3 found, string what) => Assert.True(Vector3.Distance(rule, found) < 0.01f, $"x {x}, {what}: {found}, not {rule}");
        }
        Assert.True(afloat > 300 && half > 200 && ashore > 300, $"{afloat} frames afloat, {half} in the shallows, {ashore} ashore");
    }

    [Fact]
    public void GaitAmplitudeFollowsSpeed()
    {
        Assert.Equal(0f, UnitRenderer.WalkAmplitude(0f, 1.6f));
        Assert.Equal(0.5f, UnitRenderer.WalkAmplitude(0.8f, 1.6f), 4);
        Assert.Equal(1f, UnitRenderer.WalkAmplitude(5f, 1.6f));
        Assert.Equal(0f, UnitRenderer.WalkAmplitude(1f, 0f));
    }

    [Fact]
    public void SegmentMapsTheUnitBoxOntoTheLeg()
    {
        var a = new Vector3(1, 3, 2);
        var b = new Vector3(2.5f, 0.5f, 2.8f);
        var m = UnitRenderer.Segment(a, b, 0.2f);
        Assert.True(Vector3.Distance(a, Vector3.Transform(Vector3.Zero, m)) < 1e-4f);
        Assert.True(Vector3.Distance(b, Vector3.Transform(Vector3.UnitZ, m)) < 1e-4f);
        var side = Vector3.Transform(Vector3.UnitX, m) - a;
        Assert.Equal(0.2f, side.Length(), 4);
        Assert.Equal(0f, Vector3.Dot(side, b - a), 3);
        var vertical = UnitRenderer.Segment(a, a - Vector3.UnitY, 0.1f); // straight down: still a valid frame
        Assert.True(Vector3.Distance(a - Vector3.UnitY, Vector3.Transform(Vector3.UnitZ, vertical)) < 1e-4f);
    }

    [Fact]
    public void TheSalemIsTheWalkingShip()
    {
        var db = BlueprintDb.LoadDirectory(DataPaths.UnitBlueprintDir);
        int i = db.IndexOf("cybran_t2_destroyer");
        Assert.True(i >= 0);
        Assert.True(Rts.Sim.Naval.WalkingShips.IsWalkingShip(db[i]));
        Assert.False(Rts.Sim.Naval.WalkingShips.IsWalkingShip(db[db.IndexOf("uef_t2_destroyer")]));
    }
}
