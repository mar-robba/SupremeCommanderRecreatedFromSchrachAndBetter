using System.Diagnostics;
using System.Numerics;
using Rts.Sim;
using Rts.Sim.Snapshot;
using Rts.Sim.World;

namespace Rts.Client;

/// <summary>
/// Holds the previous and current sim snapshots and computes the interpolation factor so units move smoothly
/// at any framerate even though the sim ticks at 10 Hz (rendering is one tick behind the sim).
/// </summary>
public sealed class SnapshotInterpolator
{
    private readonly SimRunner _runner;
    public SimSnapshot? Prev { get; private set; }
    public SimSnapshot Current { get; private set; }
    /// <summary>Effects that arrived this frame (from all snapshots consumed since last frame).</summary>
    public readonly List<EffectEvent> NewEffects = new();
    /// <summary>(E4) Props and fog of the view, kept from the snapshot stream (the snapshots carry deltas): the prop and
    /// fog readers read this, never <c>Current.Props</c> / <c>Current.Fog</c>. Applied to every snapshot taken.</summary>
    public readonly SnapshotMirror Mirror = new();

    private Rendering.PoseTable? _poses;
    /// <summary>(R3) How every unit stands at <see cref="Prev"/> and <see cref="Current"/>: filled here, with each snapshot taken.</summary>
    public Rendering.PoseTable? Poses
    {
        get => _poses;
        set { _poses = value; value?.Build(Current, Prev); }
    }

    public SnapshotInterpolator(SimRunner runner)
    {
        _runner = runner;
        Current = runner.TakeLatest() ?? throw new InvalidOperationException("runner has no initial snapshot");
        ApplyMirror(Current);
    }

    /// <summary>(E4) A delta the mirror cannot follow (a gap): the runner sends everything next.</summary>
    private void ApplyMirror(SimSnapshot s)
    {
        if (!Mirror.Apply(s)) _runner.Stream.RequestFull();
    }

    public void Update()
    {
        Pump?.Frame();
        NewEffects.Clear();
        var s = _runner.TakeLatest();
        if (s == null) return;
        NewEffects.AddRange(s.Effects);
        ApplyMirror(s);
        if (Prev != null) _runner.Return(Prev);
        Prev = Current;
        Current = s;
        _poses?.Build(Current, Prev);
    }

    /// <summary>Horizontal jump (world units) between two snapshots above which a unit snaps instead of sliding
    /// (teleports; the fastest units move 25/s = 2.5 per tick).</summary>
    public const float SnapDistance = 20f;

    /// <summary>Interpolated unit position: lerp from a (prev) to b (cur), or b when the unit jumped further than
    /// <see cref="SnapDistance"/> horizontally (Personal Teleporter), so it never slides across the map.</summary>
    public static Vector3 LerpPos(Vector3 a, Vector3 b, float t) => Jumped(a, b) ? b : Vector3.Lerp(a, b, t);

    public static bool Jumped(Vector3 a, Vector3 b)
    {
        float dx = b.X - a.X, dz = b.Z - a.Z;
        return dx * dx + dz * dz > SnapDistance * SnapDistance;
    }

    /// <summary>(R1) Fixed clock: steps the runner and gives the factor; null = the real clock.</summary>
    public FixedPump? Pump;

    /// <summary>0..1 between Prev and Current.</summary>
    public float Alpha
    {
        get
        {
            if (Prev == null) return 1f;
            if (Pump != null) return _runner.Paused ? 1f : Pump.Alpha;
            double tickSec = 1.0 / (SimWorld.TicksPerSecond * Math.Max(0.05f, _runner.Speed));
            double elapsed = (Stopwatch.GetTimestamp() - Current.PublishedAt) / (double)Stopwatch.Frequency;
            return _runner.Paused ? 1f : (float)Math.Clamp(elapsed / tickSec, 0, 1);
        }
    }
}
