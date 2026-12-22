using System.Numerics;
using Rts.Client.Rendering;
using Rts.Sim.Data;
using Xunit.Abstractions;

namespace Rts.Client.Tests;

/// <summary>
/// (owner session 2026-12-16) The unit hitboxes fitted to the drawn models (Rendering/HitboxFit, combat.md "Hitboxes"):
/// <c>data/hitboxes.json</c> is what the models give today, and the fit itself behaves (one box round a plain block,
/// split boxes overlapping a little at their seams). Built without the GPU.
/// </summary>
public class HitboxFitTests
{
    private readonly ITestOutputHelper _out;
    public HitboxFitTests(ITestOutputHelper output) => _out = output;

    [Fact]
    public void HitboxFileMatchesTheModels()
    {
        var db = BlueprintDb.LoadDirectory(DataPaths.UnitBlueprintDir);
        var fitted = HitboxFit.FitAll(db);
        Assert.All(db.All.Where(b => !b.Id.Contains('+')), b => Assert.True(fitted.ContainsKey(b.Id) && fitted[b.Id].Length > 0, b.Id));
        string path = HitboxFile.PathFor(DataPaths.UnitBlueprintDir);
        var want = HitboxFile.Write(fitted).Split('\n');
        var have = File.ReadAllText(path).Replace("\r\n", "\n").Split('\n');
        var diff = new List<string>();
        for (int i = 0; i < Math.Max(want.Length, have.Length); i++)
        {
            string w = i < want.Length ? want[i] : "", h = i < have.Length ? have[i] : "";
            if (w != h) diff.Add($"  file: {h.Trim()}\n  fit:  {w.Trim()}");
        }
        foreach (var d in diff.Take(10)) _out.WriteLine(d);
        Assert.True(diff.Count == 0,
            $"data/hitboxes.json differs from the models on {diff.Count} lines (a model changed?): run " +
            "dotnet run --project src/Rts.Client -- --export-hitboxes\n" + string.Join("\n", diff.Take(5)));
    }

    [Fact]
    public void APlainBlockGetsOneTightBox()
    {
        var tris = Block(new Vector3(-1, 0, -2), new Vector3(1, 1.5f, 2));
        var boxes = HitboxFit.Fit(tris);
        Assert.Single(boxes);
        Assert.True(Vector3.Distance(new Vector3(2, 1.5f, 4), boxes[0].Size) < 0.01f, $"size {boxes[0].Size}");
        Assert.True(Vector3.Distance(new Vector3(0, 0.75f, 0), boxes[0].Offset) < 0.01f, $"centre {boxes[0].Offset}");
    }

    [Fact]
    public void AnLShapedBuildingSplitsIntoOverlappingBoxes()
    {
        // A pad 8 x 8 x 0.4 with a tower 2 x 4 x 2 on one corner: one box would be mostly air.
        var tris = Block(new Vector3(-4, 0, -4), new Vector3(4, 0.4f, 4));
        tris.AddRange(Block(new Vector3(2, 0.4f, 2), new Vector3(4, 4.4f, 4)));
        var boxes = HitboxFit.Fit(tris);
        foreach (var b in boxes) _out.WriteLine($"box {b.Size} at {b.Offset}");
        Assert.InRange(boxes.Length, 2, HitboxFit.MaxBoxes);
        float vol = boxes.Sum(b => b.Size.X * b.Size.Y * b.Size.Z);
        Assert.True(vol < 0.8f * 8 * 8 * 4.4f, $"split volume {vol}");
        // Neighbouring boxes overlap at their seam, so the file's rounding cannot open a gap.
        var pad = boxes.OrderByDescending(b => b.Size.X * b.Size.Z).First();
        var tower = boxes.OrderByDescending(b => b.Size.Y).First();
        float padTop = pad.Offset.Y + pad.Size.Y * 0.5f, towerBottom = tower.Offset.Y - tower.Size.Y * 0.5f;
        Assert.True(towerBottom < padTop, $"tower bottom {towerBottom} vs pad top {padTop}");
        Assert.True(padTop - towerBottom <= 2 * HitboxFit.SeamOverlap + 0.2f, "the overlap stays small");
        // No slab of the tower is lost at the seam: the tower box reaches down into the pad box (the pad's top is 0.4).
        Assert.True(towerBottom <= 0.5f, $"tower bottom {towerBottom}");
        // Its top may lose one cell (8 / 32): seen from the whole unit, the tower's top slab is a thin protrusion and
        // the trim budget allows one slab before the split.
        float towerTop = tower.Offset.Y + tower.Size.Y * 0.5f;
        Assert.InRange(towerTop, 4.4f - 8f / HitboxFit.Cells - 0.03f, 4.4f + 0.01f);
        Assert.True(MathF.Abs(tower.Size.X - 2) < 0.05f && MathF.Abs(tower.Size.Z - 2) < 0.05f, $"tower {tower.Size}");
    }

    /// <summary>The 12 triangles of an axis-aligned block.</summary>
    private static List<Vector3> Block(Vector3 mn, Vector3 mx)
    {
        Vector3 P(int i) => new((i & 1) != 0 ? mx.X : mn.X, (i & 2) != 0 ? mx.Y : mn.Y, (i & 4) != 0 ? mx.Z : mn.Z);
        int[] q = [0, 1, 3, 2, 4, 5, 7, 6, 0, 1, 5, 4, 2, 3, 7, 6, 0, 2, 6, 4, 1, 3, 7, 5];
        var r = new List<Vector3>();
        for (int f = 0; f < 6; f++)
        {
            var a = P(q[f * 4]); var b = P(q[f * 4 + 1]); var c = P(q[f * 4 + 2]); var d = P(q[f * 4 + 3]);
            r.AddRange([a, b, c, a, c, d]);
        }
        return r;
    }
}
