using System.Diagnostics;
using System.Globalization;
using System.Numerics;

namespace Rts.Client.Rendering.Cad;

/// <summary>(Track C, G1) One model on the stage: loaded on its own (not the session cache), so it can be freed before the next.</summary>
public sealed class StageModel : IDisposable
{
    public const float Scale = 1; // the stage's unit is the metre
    public const double FrameEase = 0.6;

    public readonly string Name;
    public readonly CadMesh Mesh;
    public readonly StageHull Hull;
    public readonly StageProgram Program;
    /// <summary>Longest side at rest, metres.</summary>
    public readonly float Length;
    public StagePlayer Player;
    /// <summary>(VK7) What <see cref="StageVulkan"/> uploaded of it.</summary>
    public StageOnCard? OnCard;
    private readonly (Vector3 Min, Vector3 Max)[] _framings;
    private readonly double[] _frameStart;
    private readonly (Vector3 Min, Vector3 Max) _rest;

    /// <param name="keep">The chunks stay in <see cref="CadMesh.Kept"/> for <see cref="StageVulkan"/>; else they become raylib's meshes.</param>
    /// <param name="alone">The only model on the stage: (G1b) its program ends with the simulation.</param>
    public StageModel(string name, string dir, bool keep, bool alone = false)
    {
        Name = name;
        var a = CadAsset.Load(name, dir);
        Mesh = CadMesh.Build(a, Scale, UnitModels.CadColors(a), keep, keep ? CadLevels.Drawable(a) : []);
        var sw = Stopwatch.StartNew();
        Hull = new StageHull(a, Scale);
        var rest = new Matrix4x4[a.Nodes.Length];
        Array.Fill(rest, Matrix4x4.Identity);
        var (lo, hi) = Hull.Bounds(rest, Matrix4x4.Identity);
        var size = hi - lo;
        Length = MathF.Max(size.X, MathF.Max(size.Y, size.Z));
        Program = new StageProgram(Mesh.Pose, Length, StageFight.For(a, dir, alone));
        _framings = StagePlayer.Framings(Program, Mesh.Pose, Hull);
        _frameStart = new double[_framings.Length];
        foreach (var s in Enumerable.Reverse(Program.Steps)) _frameStart[s.Frame] = s.Start;
        Player = new StagePlayer(Program, Mesh.Pose, Hull);
        _rest = Player.Bounds();

        string json = Path.Combine(dir, "model.json");
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"stage: {name}: {(File.Exists(json) ? json : $"no model.json in {dir}, the default manifest")}: {a.Manifest.Drivers.Count} drivers, {a.Nodes.Length - 1} joints ({Program.Undriven.Length} without a driver), {a.Sheet.Clips.Length} clips"));
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"stage: {name}: {size.Z:F2} x {size.X:F2} x {size.Y:F2} m, {a.Glb.Pieces.Length:N0} pieces, {Mesh.Triangles:N0} triangles, {Mesh.Chunks.Length} chunks, {1 + Mesh.Coarse.Length} levels of detail; load {a.LoadMs:F0} ms, chunks {Mesh.BuildMs:F0} ms, upload {Mesh.UploadMs:F0} ms, hull and framing {sw.Elapsed.TotalMilliseconds:F0} ms; program {Program.Steps.Length} steps, {Program.Duration:F1} s"));
    }

    public void Restart() => Player = new StagePlayer(Program, Mesh.Pose, Hull);

    /// <summary>What the camera frames now, about the unit's own place. A still picture: the pose it shows and the rest pose (a long part
    /// that swings right round would make the model small in its tile). A running one: all that its step sweeps, so the camera stands
    /// still, eased from one framing to the next.</summary>
    public (Vector3 Min, Vector3 Max) Framing(bool running)
    {
        if (!running)
        {
            var (lo, hi) = Player.Bounds();
            if (Player.Fight != null) return (lo, hi); // a model that drove off, and its target: nothing is at the start any more
            return (Vector3.Min(lo, _rest.Min), Vector3.Max(hi, _rest.Max));
        }
        double t = Player.Time;
        int f = Program.Steps[Program.StepAt(t)].Frame;
        var to = _framings[f];
        if (f == 0) return to;
        float s = Choreography.Ease((t - _frameStart[f]) / FrameEase);
        return (Vector3.Lerp(_framings[f - 1].Min, to.Min, s), Vector3.Lerp(_framings[f - 1].Max, to.Max, s));
    }

    public void Dispose()
    {
        OnCard?.Dispose();
        Mesh.Dispose();
    }
}
