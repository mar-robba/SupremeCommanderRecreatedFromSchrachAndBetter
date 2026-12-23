using System.Numerics;
using Rts.Client.Rendering;
using Rts.Client.ShaderData;
using Rts.Sim.Data;
using Rts.Sim.Map;

namespace Rts.Client.Tests;

/// <summary>(R3) <see cref="PoseRules"/> against the code they were taken from: <see cref="Old"/> is a copy of the lines of
/// <c>UnitRenderer.AddUnit</c> before R3 (2026-12-23), and stays as it is.</summary>
public class PoseRulesTests(Xunit.Abstractions.ITestOutputHelper output)
{
    private static readonly BlueprintDb Db = BlueprintDb.LoadDirectory(DataPaths.UnitBlueprintDir);
    private static readonly Terrain Hills = MakeHills();

    internal static Terrain MakeHills()
    {
        const int n = 128;
        var h = new float[(n + 1) * (n + 1)];
        for (int z = 0; z <= n; z++)
            for (int x = 0; x <= n; x++)
                h[z * (n + 1) + x] = 10 + 6 * MathF.Sin(x * 0.19f) * MathF.Cos(z * 0.23f) + 1.5f * MathF.Sin(x * 0.7f + z * 0.4f);
        return new Terrain(n, n, h, 9f, [], [new Vector2(20, 20), new Vector2(100, 100)], 1);
    }

    internal readonly record struct OldPose(Matrix4x4 Body, Matrix4x4 Turret);

    /// <summary>The code before R3: body and turret (without pivot) of one unit. <paramref name="pitch"/> null = no flight pitch.</summary>
    internal static OldPose Old(UnitBlueprint bp, int index, Vector3 pos, float heading, float turretYaw, float turnPerTick, (Vector3 before, Vector3 now)? flight, float time, Terrain? terrain)
    {
        bool air = bp.Movement.Layer == MotionLayer.Air || (bp.Has(UnitCategory.Air) && bp.IsMobile);
        bool naval = bp.Movement.Layer is MotionLayer.Water or MotionLayer.Sub || UnitModels.BaseShape(bp.Visual.Shape) is "frigate" or "destroyer" or "cruiser" or "sub";
        var fwd = new Vector3(MathF.Cos(heading), 0, MathF.Sin(heading));
        var up = Vector3.UnitY;
        if (air)
        {
            pos.Y += MathF.Sin(time * 1.7f + index * 0.37f) * 0.08f;
            float bank = Math.Clamp(turnPerTick * 4.5f, -0.75f, 0.75f);
            var side0 = Vector3.Cross(up, fwd);
            up = Vector3.Normalize(up * MathF.Cos(bank) - side0 * MathF.Sin(bank));
            if (flight is var (before, now))
            {
                float vh = new Vector2(now.X - before.X, now.Z - before.Z).Length() / UnitRig.TickSeconds;
                float vy = (now.Y - before.Y) / UnitRig.TickSeconds;
                float pitch = bp.Has(UnitCategory.Gunship) || bp.IsVtol ? -UnitRig.HoverTilt(vh, bp.Movement.MaxSpeed) : UnitRig.ClimbPitch(vy, vh);
                if (MathF.Abs(pitch) >= 1e-3f) up = Vector3.Normalize(up * MathF.Cos(pitch) - fwd * MathF.Sin(pitch));
            }
        }
        else if (naval)
        {
            float t = time * 1.3f + index * 0.61f;
            pos.Y += MathF.Sin(t) * 0.05f;
            var side0 = Vector3.Cross(up, fwd);
            up = Vector3.Normalize(up + side0 * (MathF.Sin(t * 0.8f) * 0.03f) + fwd * (MathF.Sin(t * 1.1f) * 0.02f));
        }
        else if (!bp.IsStructure && terrain != null)
        {
            var n = terrain.GetNormal(pos.X, pos.Z);
            if (pos.Y > terrain.WaterLevel + 0.05f || bp.Movement.Layer != MotionLayer.Hover) up = Vector3.Normalize(Vector3.Lerp(Vector3.UnitY, n, 0.85f));
        }
        var z = Vector3.Normalize(fwd - up * Vector3.Dot(fwd, up));
        var x = Vector3.Cross(up, z);
        var tf = new Vector3(MathF.Cos(turretYaw), 0, MathF.Sin(turretYaw));
        var tz = tf - up * Vector3.Dot(tf, up);
        tz = tz.LengthSquared() > 1e-6f ? Vector3.Normalize(tz) : z;
        var tx = Vector3.Cross(up, tz);
        return new OldPose(new Matrix4x4(x.X, x.Y, x.Z, 0, up.X, up.Y, up.Z, 0, z.X, z.Y, z.Z, 0, pos.X, pos.Y, pos.Z, 1),
                           new Matrix4x4(tx.X, tx.Y, tx.Z, 0, up.X, up.Y, up.Z, 0, tz.X, tz.Y, tz.Z, 0, 0, 0, 0, 1));
    }

    /// <summary>The largest angle between the axes of two bases, in degrees, and the distance of their places.</summary>
    internal static (float degrees, float units) Apart(in Matrix4x4 a, in Matrix4x4 b)
    {
        static float Angle(Vector3 p, Vector3 q) => 2 * MathF.Asin(Math.Clamp((p - q).Length() / 2, 0, 1)) * 180 / MathF.PI;
        float deg = MathF.Max(Angle(new(a.M11, a.M12, a.M13), new(b.M11, b.M12, b.M13)),
                    MathF.Max(Angle(new(a.M21, a.M22, a.M23), new(b.M21, b.M22, b.M23)), Angle(new(a.M31, a.M32, a.M33), new(b.M31, b.M32, b.M33))));
        return (deg, (new Vector3(a.M41, a.M42, a.M43) - new Vector3(b.M41, b.M42, b.M43)).Length());
    }

    internal static void Same(in Matrix4x4 old, in Matrix4x4 now, string what)
    {
        var (deg, units) = Apart(old, now);
        Assert.True(deg <= 0.05f && units <= 0.001f, $"{what}: {deg:F4} degrees, {units:F5} units apart");
    }

    /// <summary>Every blueprint, many places, headings, turns and climbs: the row's rotation gives the old matrices.</summary>
    [Fact]
    public void EveryBlueprintStandsAsBefore()
    {
        var rng = new Random(5);
        float F(float a, float b) => a + (b - a) * rng.NextSingle();
        var kinds = new int[5];
        foreach (var bp in Db.All)
            for (int k = 0; k < 40; k++)
            {
                var kind = PoseRules.KindOf(bp);
                kinds[(int)kind]++;
                var now = new Vector3(F(2, 126), 0, F(2, 126));
                now.Y = kind == PoseKind.Hover && k % 2 == 0 ? Hills.WaterLevel : Hills.GetHeight(now.X, now.Z) + (kind == PoseKind.Air ? 5 : 0);
                var before = now - new Vector3(F(-2.5f, 2.5f), F(-1, 1), F(-2.5f, 2.5f));
                float heading = F(-MathF.PI, MathF.PI), yaw = F(-9, 9), turn = k % 3 == 0 ? 0 : F(-0.4f, 0.4f), time = F(0, 500);
                int slot = rng.Next(16000);
                bool moved = k % 4 != 0;
                var old = Old(bp, slot, now, heading, yaw, turn, moved ? (before, now) : null, time, Hills);

                float pitch = moved && kind == PoseKind.Air ? PoseRules.FlightPitch(bp, before, now) : 0;
                var rotation = PoseRules.Rotation(heading, PoseRules.Up(kind, now, heading, PoseRules.Bank(turn), pitch, Hills));
                var place = now + new Vector3(0, PoseRules.Bob(kind, time, slot), 0);
                var body = kind == PoseKind.Naval ? PoseRules.Body(place, heading, PoseRules.Rock(heading, time, slot)) : PoseRules.Body(place, rotation);
                Same(old.Body, body, $"{bp.Id} ({kind}) body");
                Same(old.Turret, PoseRules.Turret(body, yaw), $"{bp.Id} ({kind}) turret");
            }
        Assert.All(kinds, n => Assert.True(n > 0, "a kind of unit without a blueprint: " + string.Join(' ', kinds)));
    }

    [Fact]
    public void WithoutATerrainEverythingButAircraftIsUpright()
    {
        foreach (var kind in new[] { PoseKind.Ground, PoseKind.Hover, PoseKind.Structure, PoseKind.Naval })
            Assert.Equal(Vector3.UnitY, PoseRules.Up(kind, new Vector3(3, 1, 4), 1, 0.5f, 0.5f, null));
        Assert.NotEqual(Vector3.UnitY, PoseRules.Up(PoseKind.Air, new Vector3(3, 1, 4), 1, 0.5f, 0, null));
    }

    /// <summary>A yaw straight along the body's up has no direction in its plane: the turret then looks where the body looks.</summary>
    [Fact]
    public void ATurretWithoutADirectionLooksAhead()
    {
        var body = new Matrix4x4(0, 1, 0, 0, 1, 0, 0, 0, 0, 0, -1, 0, 0, 0, 0, 1); // up = +X
        var t = PoseRules.Turret(body, 0);
        Assert.Equal(new Vector3(0, 0, -1), new Vector3(t.M31, t.M32, t.M33));
    }

    /// <summary>The tilt is taken at the two ends of a tick and mixed, before R3 it was taken where the unit is. How far apart the two are
    /// on generated maps, where a unit can stand, for a hull 1.4 long: its end.</summary>
    [Fact]
    public void TiltMixedBetweenTwoTicksStaysNearTheGround()
    {
        float most = 0, degrees = 0; string where = "";
        int over = 0, asked = 0;
        foreach (var preset in Enum.GetValues<MapPreset>())
        {
            var map = MapGenerator.Generate(new MapGenSettings { Seed = 42, Preset = preset });
            var rng = new Random(9);
            bool Steep(Vector3 p) => map.GetNormal(p.X, p.Z).Y < 1 / MathF.Sqrt(1 + Terrain.DefaultMaxSlope * Terrain.DefaultMaxSlope); // nobody stands there
            for (int i = 0; i < 40_000; i++)
            {
                float heading = rng.NextSingle() * MathF.Tau;
                var a = new Vector3(4 + rng.NextSingle() * (map.Width - 8), 0, 4 + rng.NextSingle() * (map.Height - 8));
                var b = a + PoseRules.Forward(heading) * 0.48f; // 4.8 a second, the fastest on land
                if (Steep(a) || Steep(b) || Steep((a + b) / 2)) continue;
                UnitRow At(Vector3 p) => new() { Rotation = PoseRules.Rotation(heading, PoseRules.Up(PoseKind.Ground, p, heading, 0, 0, map)) };
                var mixed = UnitRow.Between(new View { Part = 0.5f }, At(a), At(b)).Rotation;
                var (deg, _) = Apart(PoseRules.Body(default, At((a + b) / 2).Rotation), PoseRules.Body(default, mixed));
                float units = deg * MathF.PI / 180 * 0.7f;
                asked++;
                if (units > OnePixelAt40) over++;
                if (units > most) (most, degrees, where) = (units, deg, $"{preset} {a.X:F1},{a.Z:F1}");
            }
        }
        output.WriteLine($"largest {most:F4} units = {most / OnePixelAt40:F2} pixels at camera 40, {degrees:F2} degrees, {where}; over one pixel {over} of {asked}");
        Assert.True(most < 0.25f && over < asked / 100, where); // 2026-12-23: 0.23 units on one edge of Highlands, 0.8 % of the places over a pixel
    }

    /// <summary>1080 lines, 45 degrees.</summary>
    private static readonly float OnePixelAt40 = 40 * 2 * MathF.Tan(MathF.PI / 8) / 1080;
}
