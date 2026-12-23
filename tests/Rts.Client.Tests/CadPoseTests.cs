using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Rts.Client.Rendering.Cad;
using Xunit.Abstractions;

namespace Rts.Client.Tests;

/// <summary>(Track C, C3) The pose maths, the markers and the golden values of the owner's CAD library
/// (rendering.md "CAD models"), headless.</summary>
public sealed class CadPoseTests(ITestOutputHelper output)
{
    private static readonly Lazy<CadAsset> Tank = new(() => CadAsset.Load("carro_hover"));
    /// <summary>The tank with the virtual joints and markers of the plan's section 3.4: a test manifest beside the real files.</summary>
    private static readonly Lazy<CadAsset> Rigged = new(LoadRigged);

    private const string Yaw = "torretta/brandeggio", Pitch = "torretta/elevazione";
    private static readonly Vector3 BarrelTipMm = new(8600, 600, 3400);

    private static CadAsset LoadRigged()
    {
        var dir = Directory.CreateTempSubdirectory("rts-cad-pose-").FullName;
        try
        {
            foreach (var f in new[] { "carro_hover.glb", "carro_hover.cinematica.txt" }) File.Copy(Path.Combine(CadAsset.Dir("carro_hover"), f), Path.Combine(dir, f));
            var m = JsonNode.Parse(File.ReadAllText(Path.Combine(CadAsset.Dir("carro_hover"), "model.json")))!.AsObject();
            m["virtualJoints"] = JsonNode.Parse("""
                [
                  { "name": "torretta/cannone_sx/rinculo", "parent": "torretta/elevazione", "kind": "traslazione", "pivot": "0 0 0",
                    "axis": "-1 0 0", "rest": 0, "min": 0, "max": 480, "pieces": ["torretta/cannone_sx/*"] },
                  { "name": "torretta/antenna_sinistra/oscilla_x", "parent": "torretta/brandeggio", "kind": "rotazione",
                    "pivot": "top:torretta/antenna_sinistra/molla", "axis": "1 0 0", "rest": 0, "min": -12, "max": 12, "pieces": [] },
                  { "name": "torretta/antenna_sinistra/oscilla_y", "parent": "torretta/antenna_sinistra/oscilla_x", "kind": "rotazione",
                    "pivot": "top:torretta/antenna_sinistra/molla", "axis": "0 1 0", "rest": 0, "min": -12, "max": 12,
                    "pieces": ["torretta/antenna_sinistra/stilo", "torretta/antenna_sinistra/puntale"] }
                ]
                """);
            m["drivers"] = new JsonObject(); // the shipped ones name joints this list leaves out
            m["markers"] = JsonNode.Parse("""
                { "w0": ["tip:+x:torretta/cannone_sx/rotaie", "tip:+x:torretta/cannone_dx/rotaie"],
                  "w1": ["tips:+x:torretta/lanciamissili/missili"], "w3": ["tips:+x:torretta/sensore/missili/missili"] }
                """);
            File.WriteAllText(Path.Combine(dir, "model.json"), m.ToJsonString());
            return CadAsset.Load("carro_hover", dir);
        }
        finally { Directory.Delete(dir, true); }
    }

    /// <summary>The node matrices with the named joints set and the others at rest.</summary>
    private static Matrix4x4[] World(CadPose p, params (string Joint, float Value)[] set)
    {
        var v = new float[p.Asset.Nodes.Length];
        p.Rest(v);
        foreach (var (j, x) in set) v[p.Asset.NodeIndex(j)] = x;
        var w = new Matrix4x4[v.Length];
        p.Compute(v, w);
        return w;
    }

    private static void Near(Vector3 want, Vector3 got, float tol) =>
        Assert.True(Vector3.Distance(want, got) <= tol, $"want {want}, got {got}, {Vector3.Distance(want, got)} apart");

    [Fact]
    public void EveryJointAtRestIsExactlyTheIdentity()
    {
        foreach (var a in new[] { Tank.Value, Rigged.Value })
            Assert.All(World(new CadPose(a, 0.21f)), m => Assert.Equal(Matrix4x4.Identity, m));
    }

    [Fact]
    public void APivotStaysFixedUnderItsOwnRotation()
    {
        var p = new CadPose(Rigged.Value, 1f);
        for (int n = 1; n < p.Asset.Nodes.Length; n++)
        {
            var node = p.Asset.Nodes[n];
            if (node.Kind != CadJointKind.Rotation) continue;
            var w = World(p, (node.Name, node.Max));
            Near(p.Pivots[n], Vector3.Transform(p.Pivots[n], w[n]), 1e-5f);
            Assert.NotEqual(Matrix4x4.Identity, w[n]);
        }
    }

    [Fact]
    public void PositiveYawTurnsLeftPositiveElevationRaisesAndChildrenFollow()
    {
        var a = Tank.Value;
        var p = new CadPose(a, 1f);
        int barrel = a.NodeIndex(Pitch);
        var rest = p.Point(BarrelTipMm, barrel, World(p));
        Near(new Vector3(0.6f, 3.4f, 8.6f), rest, 1e-5f);
        var yawed = p.Point(BarrelTipMm, barrel, World(p, (Yaw, 10))); // a child of the yaw joint, itself at rest
        Assert.True(yawed.X > rest.X + 1 && MathF.Abs(yawed.Y - rest.Y) < 1e-5f, $"{yawed}");
        var raised = p.Point(BarrelTipMm, barrel, World(p, (Pitch, 10)));
        Assert.True(raised.Y > rest.Y + 1 && MathF.Abs(raised.X - rest.X) < 1e-5f, $"{raised}");
        Assert.Equal(Matrix4x4.Identity, World(p, (Pitch, 10))[a.NodeIndex(Yaw)]); // the parent does not follow its child
    }

    [Fact]
    public void ATranslationMovesByMillimetresAlongItsAxis()
    {
        var a = Rigged.Value;
        var p = new CadPose(a, 0.5f);
        int recoil = a.NodeIndex("torretta/cannone_sx/rinculo");
        Assert.Equal(4, a.Nodes[recoil].Pieces.Length);
        var rest = p.Point(BarrelTipMm, recoil, World(p));
        Near(rest - new Vector3(0, 0, 0.2f), p.Point(BarrelTipMm, recoil, World(p, ("torretta/cannone_sx/rinculo", 400))), 1e-5f);
        Near(rest - new Vector3(0, 0, 0.24f), p.Point(BarrelTipMm, recoil, World(p, ("torretta/cannone_sx/rinculo", 900))), 1e-5f); // clamped to 480
    }

    [Fact]
    public void LimitsClampAndAllRoundJointsWrap()
    {
        var a = Tank.Value;
        var yaw = a.Nodes[a.NodeIndex(Yaw)];
        var round = a.Nodes[a.NodeIndex("remota_sinistra/brandeggio")];
        Assert.False(CadPose.Wraps(yaw));
        Assert.True(CadPose.Wraps(round));
        Assert.Equal(20, CadPose.Limit(yaw, 33));
        Assert.Equal(-20, CadPose.Limit(yaw, -90));
        Assert.Equal(-170, CadPose.Limit(round, 190), 3);
        Assert.Equal(170, CadPose.Limit(round, -550), 3);
        Assert.Equal(180, CadPose.Limit(round, 180));
        Assert.Equal(180, MathF.Abs(CadPose.Limit(round, CadPose.Blend(round, 170, -170, 0.5f))), 3); // the short way round
        Assert.Equal(0, CadPose.Blend(yaw, 10, -10, 0.5f), 4);
    }

    [Fact]
    public void TheLauncherIsBuiltAtItsRestElevation()
    {
        var a = Tank.Value;
        // the tube axis = the mean normal of the pod's front (the triangles that face within 20° of forward)
        var piece = a.Glb.Pieces.Single(p => p.Path == "torretta/lanciamissili/scatola");
        var sum = Vector3.Zero;
        for (int t = 0; t < piece.Indices.Length; t += 3)
        {
            Vector3 At(int c) => Vector3.Transform(piece.Positions[piece.Indices[t + c]], piece.Local);
            var area = Vector3.Cross(At(1) - At(0), At(2) - At(0));
            if (area.X > 0.94f * area.Length()) sum += area;
        }
        float deg = MathF.Atan2(sum.Z, sum.X) * 180 / MathF.PI;
        output.WriteLine($"launcher axis {deg:F2} deg");
        Assert.InRange(deg, 7f, 9f);
        Assert.Equal(8, a.Nodes[a.NodeIndex("torretta/lanciamissili/elevazione")].Rest);
    }

    [Fact]
    public void MarkersAndMarkerPivotsResolveOnTheRestPose()
    {
        var a = Rigged.Value;
        var guns = CadMarkers.OfWeapon(a, 0);
        Assert.Equal(2, guns.Length);
        Near(BarrelTipMm, guns[0].PointsMm.Single(), 15);
        Near(BarrelTipMm with { Y = -600 }, guns[1].PointsMm.Single(), 15);
        Assert.Equal(a.NodeIndex("torretta/cannone_sx/rinculo"), guns[0].Node); // the innermost joint after the virtual ones
        Assert.Equal(a.NodeIndex(Pitch), guns[1].Node);
        foreach (int w in new[] { 1, 3 })
        {
            var pod = Assert.Single(CadMarkers.OfWeapon(a, w));
            output.WriteLine($"w{w}: {pod.PointsMm.Length} tips, {string.Join("  ", pod.PointsMm.Select(v => v.ToString("F0", CultureInfo.InvariantCulture)))}");
            Assert.Equal(w == 1 ? 6 : 4, pod.PointsMm.Length); // the pod (tilted 8° at rest: 2 x 3) and the 2 x 2 roof launcher
        }
        Assert.Empty(CadMarkers.OfWeapon(a, 2));

        var x = a.Nodes[a.NodeIndex("torretta/antenna_sinistra/oscilla_x")];
        var y = a.Nodes[a.NodeIndex("torretta/antenna_sinistra/oscilla_y")];
        var spring = a.Glb.Pieces.Single(p => p.Path == "torretta/antenna_sinistra/molla").BoundsCad();
        Assert.Equal(x.PivotMm, y.PivotMm);
        Assert.Equal(spring.Max.Z * 1000, x.PivotMm.Z, 1);
        // swaying moves the whip's tip, not its foot
        var p = new CadPose(a, 1f);
        var world = World(p, (y.Name, 12f));
        int node = a.NodeIndex(y.Name);
        var tip = CadMarkers.Points(a.Glb.Pieces.Single(q => q.Path == "torretta/antenna_sinistra/puntale"), 2, 1, false)[0];
        Assert.True(Vector3.Distance(p.Point(tip, node, world), CadFrame.PointMm(tip, 1)) > 0.2f);
        Near(CadFrame.PointMm(y.PivotMm, 1), p.Point(y.PivotMm, node, world), 1e-5f);
    }

    // ------------------------------------------------------------------ the owner's library's own numbers

    /// <summary>Largest distance (mm) accepted between our posed point and the library's. A float32 at 8,600 mm steps
    /// by 0.001 mm and a stacked joint multiplies three matrices for each level, so 0.005 mm is what
    /// the arithmetic supports (measured: 0.0007).</summary>
    private const float PointTolMm = 0.005f;

    private static string[][] Golden(string kind) =>
        File.ReadAllLines(GoldenPath).Where(l => l.StartsWith(kind + "\t", StringComparison.Ordinal)).Select(l => l.Split('\t')).ToArray();

    private static string GoldenPath => Path.Combine(Rts.Sim.Data.DataPaths.FindDataRoot(), "..", "tests", "Rts.Client.Tests", "Fixtures", "cad", "carro_hover.golden.txt");

    private static float F(string s) => float.Parse(s, CultureInfo.InvariantCulture);
    private static Vector3 V(string s) { var c = s.Split(' '); return new Vector3(F(c[0]), F(c[1]), F(c[2])); }

    [Fact]
    public void TheGoldenFixtureIsOfTheSheetWeShip()
    {
        string sheet = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(Path.Combine(CadAsset.Dir("carro_hover"), "carro_hover.cinematica.txt"))));
        Assert.True(File.ReadAllLines(GoldenPath)[1] == "# sheet-sha256 " + sheet, "stale golden values: run python3 -I tools/models/cad_golden.py");
    }

    [Fact]
    public void PosedPointsMatchTheCadLibrary()
    {
        var a = Tank.Value;
        var p = new CadPose(a, 1f);
        var worlds = Golden("posa").ToDictionary(f => f[1], f => World(p, f.Skip(2).Select(s => s.Split('=')).Select(s => (s[0], F(s[1]))).ToArray()));
        var points = Golden("punto");
        float worst = 0, moved = 0;
        foreach (var f in points)
        {
            int piece = int.Parse(f[2], CultureInfo.InvariantCulture);
            Assert.Equal(f[3], a.Glb.Pieces[piece].Path);
            var got = CadFrame.ToCad(p.Point(V(f[4]), a.NodeOfPiece[piece], worlds[f[1]])) / CadFrame.MmToM;
            worst = MathF.Max(worst, Vector3.Distance(V(f[5]), got));
            moved = MathF.Max(moved, Vector3.Distance(V(f[5]), V(f[4])));
            Assert.True(Vector3.Distance(V(f[5]), got) <= PointTolMm, $"{f[1]} {f[3]}: want {f[5]}, got {got}");
        }
        output.WriteLine($"{points.Length} points in {worlds.Count} poses, largest error {worst:F5} mm (largest move {moved:F0} mm)");
        Assert.Equal(128, points.Length);
    }

    [Fact]
    public void ClipValuesMatchTheCadLibrary()
    {
        var a = Tank.Value;
        var rows = Golden("valore");
        float worst = 0;
        foreach (var f in rows)
        {
            var clip = CadClip.Of(a, f[1])!;
            int track = Array.IndexOf(clip.Nodes, a.NodeIndex(f[2]));
            Assert.True(track >= 0, $"{f[1]} keys {f[2]}");
            worst = MathF.Max(worst, MathF.Abs(clip.Value(track, F(f[3])) - F(f[4])));
        }
        output.WriteLine($"{rows.Length} clip values, largest error {worst:G3}");
        Assert.InRange(worst, 0, 1e-3f);
        Assert.Equal(a.Sheet.Clips.Select(c => (c.Name, c.Tracks.Count)), rows.GroupBy(f => f[1]).Select(g => (g.Key, g.Select(f => f[2]).Distinct().Count())));
    }

    /// <summary>(C3) What a CAD unit costs per frame on the main thread before its instances are added: printed, not
    /// gated (C7 gates performance). No allocation once the unit is known.</summary>
    [Fact]
    public void APoseIsCheapAndAllocatesNothing()
    {
        const int units = 200, frames = 300;
        var pose = new CadPose(Tank.Value, 0.1393f);
        var world = new Matrix4x4[Tank.Value.Nodes.Length];
        var an = new CadAnimator();
        an.Play("carro_hover", new CadClipRequest("dimostrazione"));
        var aim = new AimChannel[4];
        void Frame(double tick)
        {
            an.BeginFrame(tick);
            for (int k = 0; k < 4; k++) aim[k] = new AimChannel((float)(tick * 0.1 + k), 0.1f, (int)(tick / 5) % 2 == k % 2); // (C4) engaged and idle in turn
            for (int u = 0; u < units; u++) an.Animate(pose, u, 1, MotionSignals.Still(Matrix4x4.Identity).With(aim), world);
        }
        double t = 0;
        for (; t < 20; t += 0.1) Frame(t); // 200 frames: tiered compilation, the states, the first pruning
        var clock = new System.Diagnostics.Stopwatch();
        int drawn = 0;
        long bytes = Allocations.Of(() =>
        {
            clock.Start();
            for (int f = 0; f < frames; f++, drawn++) Frame(t += 0.1);
            clock.Stop();
        });
        double us = clock.Elapsed.TotalMicroseconds / (drawn * units);
        Assert.Equal(0, bytes);
        output.WriteLine($"pose of carro_hover ({world.Length} nodes, a clip of {CadClip.Of(Tank.Value, "dimostrazione")!.Nodes.Length} tracks): {us:0.00} us per unit and frame");
    }
}
