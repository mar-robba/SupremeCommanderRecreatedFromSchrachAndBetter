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
    /// <summary>(C4) L1, node index → the driven value (before the additive layer, clips and held values), the source it
    /// comes from (<see cref="CadTarget.Source"/>) and whether it follows it exactly.</summary>
    public float[] Driven = [];
    public byte[] Source = [];
    public bool[] Locked = [];
    /// <summary>(C4) L2, node index → the recoil or sway of a joint.</summary>
    public CadJointMotion[] Motion = [];
    /// <summary>(C4) Seconds the unit has been still without a target, and whether its hatch is open.</summary>
    public float Still;
    public bool HatchOpen;
    /// <summary>(C4) The clip to play once (<c>clips.onBuilt</c>), "" = none or over; a requested clip replaces it.</summary>
    public string Once = "";
    /// <summary>The clip layer: the clip playing, its own time in seconds and its weight 0..1.</summary>
    public CadClip? Clip;
    public double ClipTime;
    public float Weight;
    /// <summary>The clip played once is over and fades out.</summary>
    public bool Ended;
    /// <summary>(G3) The gait and spine of a model with legs or a spine, null without; goes with the unit's state.</summary>
    public CadLocomotionState? Walk;
}

/// <summary>
/// (Track C, C3) The joint values of every CAD unit on screen, frame by frame (rendering.md "CAD models"). Layers, in
/// order: L0 rest, or for a leg's joint what the gait asks (<see cref="CadGait"/>); L1 the manifest's drivers (<see cref="CadDrivers"/>: weapon aim, scans); L2 what is added to it
/// (<see cref="CadMotion"/>: recoil, sway); L3 a playing clip, over the joints it keys, its weight ramping over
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
    private readonly Dictionary<int, (int Gen, double Tick)> _building = new();
    private double _tick, _pruned;

    /// <summary>Joint values held on every unit whose model has the joint (<c>--cad-pose</c>); read when a unit appears.</summary>
    public (string Joint, float Value)[] Held = [];
    /// <summary>(G3) The ground's height at world (x, z), for the feet; null = flat, at the unit's own height.</summary>
    public Func<float, float, float>? Ground;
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
        foreach (var (index, b) in _building)
            if (Math.Abs(tick - b.Tick) > PruneTicks) _building.Remove(index);
    }

    /// <summary>(C4) A unit is on screen still under construction: when the animator first draws it finished within
    /// <see cref="JumpTicks"/> (no seek between), it plays its model's <c>clips.onBuilt</c> once.</summary>
    public void SeenBuilding(int index, int gen) => _building[index] = (gen, _tick);

    private string OnBuilt(CadAsset a, int index, int gen)
    {
        if (!_building.Remove(index, out var b) || b.Gen != gen || _tick < b.Tick || _tick - b.Tick > JumpTicks) return "";
        foreach (var (e, clip) in a.Manifest.Clips) if (e == "onBuilt") return clip;
        return "";
    }

    /// <summary>A unit's own share of a scan period (0..1), so a group does not scan in step.</summary>
    public static float ScanPhase(int index) => (index * 0.618034f) % 1f;

    /// <summary>The pose of a level unit at rest that aims nothing.</summary>
    public CadUnitState Animate(CadPose pose, int index, int gen, Span<Matrix4x4> world) =>
        Animate(pose, index, gen, MotionSignals.Still(Matrix4x4.Identity), world);

    /// <summary>The pose of a unit this frame, into <paramref name="world"/> (one matrix per pose node).</summary>
    public CadUnitState Animate(CadPose pose, int index, int gen, in MotionSignals signals, Span<Matrix4x4> world)
    {
        bool snap = false;
        if (!_units.TryGetValue(index, out var s) || s.Gen != gen || s.Pose != pose)
        {
            if (s != null && s.Gen != gen) _ofUnit.Remove((index, s.Gen));
            _units[index] = s = new CadUnitState { Gen = gen, Pose = pose, Tick = _tick, Held = HeldOn(pose.Asset) };
            int count = pose.Asset.Nodes.Length;
            s.Values = new float[count];
            s.Driven = new float[count];
            s.Source = new byte[count];
            s.Locked = new bool[count];
            s.Motion = new CadJointMotion[count];
            if (pose.Locomotion is { } walker) s.Walk = new CadLocomotionState(walker);
            pose.Rest(s.Driven);
            s.Once = OnBuilt(pose.Asset, index, gen);
            snap = true;
        }
        double ticks = _tick - s.Tick;
        if (ticks <= -1 || ticks > JumpTicks) { snap = true; ticks = 0; s.Once = ""; } // a seek; less than a tick back is interpolation jitter
        else if (ticks < 0) ticks = 0;
        else s.Tick = _tick;
        if (snap)
        {
            s.Tick = _tick;
            s.Still = 0;
            Array.Fill(s.Motion, CadMotion.Still);
        }
        double seconds = ticks * SecondsPerTick;
        float dt = (float)Math.Min(seconds, MaxStepSeconds);

        ClipLayer(s, pose, dt, seconds, snap, index);
        var v = s.Values;
        var nodes = pose.Asset.Nodes;
        var frame = new Frame(_tick, dt, snap, ScanPhase(index), CadMotion.SwayArm * pose.Scale);
        s.HatchOpen = CadMotion.Hatch(ref s.Still, signals.Speed, signals.Engaged, (float)seconds, frame.Phase);
        world[0] = pose.Root;
        var rig = s.Walk != null ? pose.Locomotion : null;
        // (G3) the spine is bent first: the legs hang from it
        if (rig != null) CadSpine.Step(pose, rig, s.Walk!.Spine, world, signals.Unit, dt, snap, Ground);
        for (int n = 1; n < v.Length; n++) // parents first: a driver aims from its parent's matrix of this frame
        {
            if (rig != null && rig.AfterLegs[n]) continue;
            int bone = rig != null ? rig.SpineAtNode[n] : -1;
            Node(s, pose, n, bone >= 0 ? s.Walk!.Spine.Q[bone] : nodes[n].Rest, signals, frame, world);
        }
        if (rig != null)
        {
            // (G3) the legs stand on the body as it is posed above, then they and all that hangs from them are posed
            CadGait.Step(pose, rig, s.Walk!, world, signals.Unit, dt, snap, Ground);
            for (int n = 1; n < v.Length; n++)
            {
                if (!rig.AfterLegs[n]) continue;
                int leg = rig.LegOfNode[n];
                float rest = nodes[n].Rest;
                if (leg >= 0) rest = s.Walk!.LegQSpan(leg)[Array.IndexOf(rig.Legs[leg].Nodes, n)];
                else if (rig.SpineAtNode[n] >= 0) rest = s.Walk!.Spine.Q[rig.SpineAtNode[n]];
                Node(s, pose, n, rest, signals, frame, world);
            }
        }
        return s;
    }

    /// <summary>What every node of one unit's frame shares.</summary>
    private readonly record struct Frame(double Tick, float Dt, bool Snap, float Phase, float Arm);

    /// <summary>One node's value through the layers, from <paramref name="x"/> (L0), and its matrix.</summary>
    private static void Node(CadUnitState s, CadPose pose, int n, float x, in MotionSignals signals, in Frame f, Span<Matrix4x4> world)
    {
        var node = pose.Asset.Nodes[n];
        var drivers = pose.Drivers;
        if (drivers.Rules[n] != null) // L1
        {
            var target = drivers.Target(n, s.Driven[n], signals, world[node.Parent], f.Tick * SecondsPerTick, f.Phase, f.Dt, s.HatchOpen);
            x = s.Driven[n] = CadDrivers.Step(node, s.Driven[n], target, f.Dt, f.Snap, ref s.Source[n], ref s.Locked[n]);
        }
        if (drivers.Added[n] != null) // L2: recoil, sway
        {
            ref readonly var parent = ref world[node.Parent];
            var at = Vector3.Transform(Vector3.Transform(pose.Pivots[n], parent), signals.Unit);
            x += drivers.Add(n, ref s.Motion[n], signals, at, parent, f.Arm, f.Tick);
        }
        if (s.Clip != null && s.Clip.TrackOf(n) is >= 0 and var track) // L3: x = blend(x, clip, weight)
            x = CadPose.Blend(node, x, s.Clip.Value(track, s.ClipTime), s.Weight);
        if (s.Held != null && !float.IsNaN(s.Held[n])) x = s.Held[n];
        s.Values[n] = CadPose.Limit(node, x);
        pose.ComputeNode(n, s.Values[n], world);
    }

    /// <summary>L3's clip, time and weight this frame (the joints it keys are blended to it in the loop). Another clip starts when the one
    /// playing has faded out; the same clip goes on from its time (loop ↔ hold).</summary>
    private void ClipLayer(CadUnitState s, CadPose pose, float dt, double seconds, bool snap, int index)
    {
        bool forced = Forced.Clip.Length > 0;
        var r = forced ? Forced : RequestOf(pose.Asset.Name, index, s.Gen);
        snap |= forced;
        if (r.Clip.Length > 0) s.Once = "";
        else if (s.Once.Length > 0) r = new CadClipRequest(s.Once);
        bool once = s.Once.Length > 0;
        bool same = s.Clip != null && s.Clip.Name == r.Clip;
        if (!same && (s.Clip == null || snap || s.Weight <= 0))
        {
            s.Clip = r.Clip.Length > 0 ? CadClip.Of(pose.Asset, r.Clip) : null; // a clip this model lacks = none
            s.ClipTime = 0;
            s.Weight = 0;
            s.Ended = false;
            seconds = 0;
            same = s.Clip != null;
        }
        if (s.Clip == null) return;
        float step = dt / BlendSeconds;
        s.Weight = snap ? (same ? 1 : 0) : Math.Clamp(s.Weight + (same ? step : -step), 0, 1);
        if (once && same)
        {
            s.ClipTime = Math.Min(s.ClipTime + seconds, s.Clip.Duration);
            if (s.ClipTime >= s.Clip.Duration) { s.Once = ""; s.Ended = true; } // held at its end while it fades out
        }
        else if (!same && s.Ended) return;
        else if (!same || float.IsNaN(r.Hold)) s.ClipTime = s.Clip.TimeAt(s.ClipTime + seconds, loop: true);
        else if (r.Hold >= 0) s.ClipTime = Math.Min(r.Hold, s.Clip.Duration);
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
