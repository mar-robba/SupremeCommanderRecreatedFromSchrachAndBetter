using System.Numerics;

namespace Rts.Client.Rendering.Cad;

/// <summary>What a unit's clip layer is asked to play: a clip of its sheet on a loop, or held at
/// <paramref name="Hold"/> seconds (NaN = loop, <see cref="Here"/> = where it is now). "" = nothing.</summary>
public readonly record struct CadClipRequest(string Clip, float Hold = float.NaN)
{
    public const float Here = -1f;
    public static readonly CadClipRequest None = new("");
}

/// <summary>(Track C, C3) What the animator keeps for one unit on screen.</summary>
public sealed class CadUnitState
{
    public int Gen;
    public CadPose Pose = null!;
    /// <summary>The render tick of the unit's last frame.</summary>
    public double Tick;
    /// <summary>Node index → the value drawn last (degrees or mm, inside the limits).</summary>
    public float[] Values = [];
    /// <summary>Node index → the value <c>--cad-pose</c> holds, NaN = free; null = none held.</summary>
    public float[]? Held;
    /// <summary>The clip layer: the clip playing, its own time in seconds and its weight 0..1.</summary>
    public CadClip? Clip;
    public double ClipTime;
    public float Weight;
}

/// <summary>
/// (Track C, C3) The joint values of every CAD unit on screen, frame by frame (rendering.md "CAD models"). Layers, in
/// order: L0 rest; (C4: L1 the manifest's drivers, L2 recoil and sway, between the two marked lines of
/// <see cref="Animate"/>); L3 a playing clip, over the joints it keys, its weight ramping over
/// <see cref="BlendSeconds"/> at its start and end; the values held by <c>--cad-pose</c>; the limits; the matrices
/// (<see cref="CadPose"/>). Time is the render tick (0.1 s each): frozen in a pause, the same at any replay speed.
/// State is kept per unit index + generation, dropped after <see cref="PruneTicks"/> unseen. A unit seen for the first
/// time, a rewind and a jump of more than <see cref="JumpTicks"/> start at their targets, without a ramp. Allocates
/// only when a unit appears or its clip changes. Headless; main thread only.
/// </summary>
public sealed class CadAnimator
{
    public const float BlendSeconds = 0.25f, MaxStepSeconds = 0.25f, SecondsPerTick = 0.1f;
    public const double JumpTicks = 10, PruneTicks = 20;

    private readonly Dictionary<int, CadUnitState> _units = new();
    private readonly Dictionary<string, CadClipRequest> _ofModel = new(StringComparer.Ordinal);
    private readonly Dictionary<(int Index, int Gen), CadClipRequest> _ofUnit = new();
    private double _tick, _pruned;

    /// <summary>Joint values held on every unit whose model has the joint (<c>--cad-pose</c>); read when a unit appears.</summary>
    public (string Joint, float Value)[] Held = [];
    /// <summary>A clip every unit shows at full weight, at once, over the requests (the studio, <c>--cad-clip</c>).</summary>
    public CadClipRequest Forced = CadClipRequest.None;

    public int Units => _units.Count;
    public CadUnitState? StateOf(int index, int gen) => _units.TryGetValue(index, out var s) && s.Gen == gen ? s : null;

    /// <summary>Asks for a clip on every unit drawn with <paramref name="model"/>, those to come included; forgets the
    /// single units' requests.</summary>
    public void Play(string model, CadClipRequest r)
    {
        _ofModel[model] = r;
        _ofUnit.Clear();
    }

    /// <summary>Asks for a clip on one unit (<see cref="CadClipRequest.None"/> = none, whatever its model plays).</summary>
    public void Play(int index, int gen, CadClipRequest r) => _ofUnit[(index, gen)] = r;

    /// <summary>What a unit is asked to play now.</summary>
    public CadClipRequest RequestOf(string model, int index, int gen) =>
        _ofUnit.TryGetValue((index, gen), out var r) || _ofModel.TryGetValue(model, out r) ? r : CadClipRequest.None;

    /// <summary>Start of a frame at render tick <paramref name="tick"/>: units unseen for 2 s are forgotten.</summary>
    public void BeginFrame(double tick)
    {
        _tick = tick;
        if (Math.Abs(tick - _pruned) < PruneTicks / 2) return;
        _pruned = tick;
        foreach (var (index, s) in _units)
            if (Math.Abs(tick - s.Tick) > PruneTicks) _units.Remove(index);
    }

    /// <summary>The pose of a unit this frame, into <paramref name="world"/> (one matrix per pose node).</summary>
    public CadUnitState Animate(CadPose pose, int index, int gen, Span<Matrix4x4> world)
    {
        bool snap = false;
        if (!_units.TryGetValue(index, out var s) || s.Gen != gen || s.Pose != pose)
        {
            if (s != null && s.Gen != gen) _ofUnit.Remove((index, s.Gen));
            _units[index] = s = new CadUnitState { Gen = gen, Pose = pose, Tick = _tick, Values = new float[pose.Asset.Nodes.Length], Held = HeldOn(pose.Asset) };
            snap = true;
        }
        double ticks = _tick - s.Tick;
        if (ticks <= -1 || ticks > JumpTicks) { snap = true; ticks = 0; } // a seek; less than a tick back is interpolation jitter
        else if (ticks < 0) ticks = 0;
        else s.Tick = _tick;
        if (snap) s.Tick = _tick;
        double seconds = ticks * SecondsPerTick;
        float dt = (float)Math.Min(seconds, MaxStepSeconds);

        var v = s.Values;
        pose.Rest(v); // L0
        // --- C4: L1 (drivers toward their targets, at most dt; at once when snap) and L2 (recoil, sway) write v here ---
        ClipLayer(s, pose, v, dt, seconds, snap, index);
        // --- limits last ---
        var nodes = pose.Asset.Nodes;
        for (int n = 1; n < v.Length; n++)
        {
            if (s.Held != null && !float.IsNaN(s.Held[n])) v[n] = s.Held[n];
            v[n] = CadPose.Limit(nodes[n], v[n]);
        }
        pose.Compute(v, world);
        return s;
    }

    /// <summary>L3: <c>v = blend(v, clip, weight)</c> on the joints the clip keys. Another clip starts when the one
    /// playing has faded out; the same clip goes on from its time (loop ↔ hold).</summary>
    private void ClipLayer(CadUnitState s, CadPose pose, float[] v, float dt, double seconds, bool snap, int index)
    {
        bool forced = Forced.Clip.Length > 0;
        var r = forced ? Forced : RequestOf(pose.Asset.Name, index, s.Gen);
        snap |= forced;
        bool same = s.Clip != null && s.Clip.Name == r.Clip;
        if (!same && (s.Clip == null || snap || s.Weight <= 0))
        {
            s.Clip = r.Clip.Length > 0 ? CadClip.Of(pose.Asset, r.Clip) : null; // a clip this model lacks = none
            s.ClipTime = 0;
            s.Weight = 0;
            seconds = 0;
            same = s.Clip != null;
        }
        if (s.Clip == null) return;
        float step = dt / BlendSeconds;
        s.Weight = snap ? (same ? 1 : 0) : Math.Clamp(s.Weight + (same ? step : -step), 0, 1);
        if (!same || float.IsNaN(r.Hold)) s.ClipTime = s.Clip.TimeAt(s.ClipTime + seconds, loop: true);
        else if (r.Hold >= 0) s.ClipTime = Math.Min(r.Hold, s.Clip.Duration);
        for (int k = 0; k < s.Clip.Nodes.Length; k++)
        {
            int n = s.Clip.Nodes[k];
            v[n] = CadPose.Blend(pose.Asset.Nodes[n], v[n], s.Clip.Value(k, s.ClipTime), s.Weight);
        }
    }

    private float[]? HeldOn(CadAsset a)
    {
        float[]? held = null;
        foreach (var (joint, value) in Held)
        {
            int n = a.NodeIndex(joint);
            if (n <= 0) continue;
            if (held == null) { held = new float[a.Nodes.Length]; Array.Fill(held, float.NaN); }
            held[n] = value;
        }
        return held;
    }
}
