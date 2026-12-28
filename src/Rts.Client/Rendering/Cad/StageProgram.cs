using System.Numerics;

namespace Rts.Client.Rendering.Cad;

public enum StageKind { Rest, Choreography, Joints, Together, Clip, Simulation }

/// <summary>One labelled part of a <see cref="StageProgram"/>; <paramref name="Show"/> = the time of its tile (seconds of the
/// program), <paramref name="Frame"/> = the steps with the same number share one framing.</summary>
public sealed record StageStep(StageKind Kind, string Label, double Start, double Length, double Show, int Frame, JointGroup? Group = null, string Clip = "")
{
    public double End => Start + Length;
}

/// <summary>
/// (Track C, G1) What the stage shows of one model, made from its folder alone: the <see cref="Choreography"/> when its manifest
/// has drivers or the model has legs (without either only the whole body would slide about: a rest instead), the <see cref="JointParade"/> of the joints
/// nothing drives, all of those together, each clip of the sheet, then the <see cref="StageFight"/> (one model alone on the stage).
/// </summary>
public sealed class StageProgram
{
    public const double RestSeconds = 1, ClipMinSeconds = 3;

    public readonly StageStep[] Steps;
    public readonly double Duration;
    /// <summary>Null = the manifest drives nothing and the model has no legs.</summary>
    public readonly Choreography? Script;
    /// <summary>The joints the parade moves: those without a driver.</summary>
    public readonly int[] Undriven;
    /// <summary>The step that stands for the model when it has one tile: moved by its drivers, else by its last clip, else all joints.</summary>
    public readonly int Best;

    /// <summary>(G1b) The simulation, null = none; its first tick on the program's clock.</summary>
    public readonly StageFight? Fight;
    public readonly int FightTick;
    /// <summary>(G1b) The barrels the simulation's shots leave; null without one.</summary>
    public readonly CadMuzzles? Muzzles;

    /// <param name="simulate">Makes the simulation, given the matrix the model stands with when it begins; null = none is asked for.</param>
    public StageProgram(CadPose pose, float length, Func<Matrix4x4, StageFight?>? simulate = null)
    {
        var a = pose.Asset;
        var steps = new List<StageStep>();
        double t = 0;
        int frame = 0;
        void Add(StageKind kind, string label, double seconds, double show, JointGroup? group = null, string clip = "")
        {
            steps.Add(new StageStep(kind, label, t, seconds, t + show, frame, group, clip));
            t += seconds;
        }
        Undriven = Enumerable.Range(1, a.Nodes.Length - 1).Where(n => pose.Drivers.Rules[n] == null && pose.Drivers.Added[n] == null).ToArray();
        var walker = pose.Locomotion; // legs or a spine alone
        if (a.Manifest.Drivers.Count > 0 || walker != null)
        {
            // (G3) legs set their own top speed and turn rate: faster, the planted feet would slip
            var legs = walker is { Legs.Length: > 0 } ? walker : null;
            Script = new Choreography(length, AimsOf(a.Manifest), legs?.MaxWalkSpeed ?? float.PositiveInfinity,
                legs == null ? null : (speed, yaw) => CadTurnPace.Demand(pose, legs, speed, yaw));
            foreach (var p in Script.Phases) Add(StageKind.Choreography, p.Name, p.Length, p.Show - p.Start);
            Best = a.Manifest.Drivers.Count > 0 ? Choreography.Left : Choreography.Cruise; // nothing looks about without drivers
        }
        else Add(StageKind.Rest, "rest", RestSeconds, RestSeconds / 2);
        var groups = JointParade.Groups(a, n => Array.BinarySearch(Undriven, n) >= 0);
        foreach (var g in groups) { frame++; Add(StageKind.Joints, g.Name, g.Seconds, g.Show, g); }
        if (groups.Length > 1)
        {
            frame++;
            Add(StageKind.Together, $"all {groups.Sum(g => g.Nodes.Length)} joints", JointParade.TogetherSeconds, JointParade.TogetherSeconds / 2);
        }
        foreach (var def in a.Sheet.Clips)
        {
            if (def.Duration <= 0) continue;
            frame++;
            double seconds = def.Cyclic ? Math.Ceiling(ClipMinSeconds / def.Duration) * def.Duration : def.Duration;
            Add(StageKind.Clip, $"clip {def.Name}", seconds, Farthest(new CadClip(a, def), a), clip: def.Name);
        }
        if (Script == null) Best = steps.Count - 1;
        if (simulate != null)
        {
            // its ticks fall on whole ticks of the program's clock, which the animation counts shots by: the step before lasts up to 0.1 s more
            double whole = Math.Ceiling(t * 10 - 1e-6) / 10;
            Fight = simulate(SignalsAt(whole).Unit);
            if (Fight != null)
            {
                steps[^1] = steps[^1] with { Length = whole - steps[^1].Start };
                (t, FightTick) = (whole, (int)Math.Round(whole * 10));
                Muzzles = new CadMuzzles(pose);
                frame++;
                Add(StageKind.Simulation, "simulation", Fight.Seconds, Fight.Show);
            }
        }
        frame++;
        if (steps[^1].Kind != StageKind.Choreography) Add(StageKind.Rest, "end", RestSeconds, RestSeconds / 2); // the loop closes at rest
        Steps = steps.ToArray();
        Duration = t;
    }

    public int StepAt(double t)
    {
        for (int i = Steps.Length - 1; i > 0; i--) if (t >= Steps[i].Start) return i;
        return 0;
    }

    /// <summary>What the drivers are told at time <paramref name="t"/>: the script, and rest once it is over.</summary>
    public MotionSignals SignalsAt(double t)
    {
        if (Script == null) return MotionSignals.Still(Matrix4x4.Identity);
        return Script.At(t);
    }

    /// <summary>The aim channels a manifest speaks of: its highest <c>weapon:N</c> + 1.</summary>
    public static int AimsOf(CadManifest m) =>
        m.Drivers.SelectMany(d => new[] { d.Rule.Primary.Weapon, d.Rule.Fallback?.Weapon ?? -1 }).Append(-1).Max() + 1;

    /// <summary>When, in the first period of a clip and clear of its fades, its joints are farthest from rest, each as a share of its range.</summary>
    private static double Farthest(CadClip clip, CadAsset a)
    {
        double from = CadAnimator.BlendSeconds, to = clip.Duration - CadAnimator.BlendSeconds, best = clip.Duration / 2;
        float most = -1;
        for (int i = 0; i <= 60 && to > from; i++)
        {
            double t = from + (to - from) * i / 60;
            float sum = 0;
            for (int k = 0; k < clip.Nodes.Length; k++)
                if (clip.Nodes[k] is > 0 and var n && a.Nodes[n].Max > a.Nodes[n].Min)
                    sum += MathF.Abs(clip.Value(k, t) - a.Nodes[n].Rest) / (a.Nodes[n].Max - a.Nodes[n].Min);
            if (sum > most + 1e-4f) (most, best) = (sum, t);
        }
        return best;
    }
}

/// <summary>
/// (Track C, G1) Plays a <see cref="StageProgram"/> through the game's own <see cref="CadAnimator"/>: signals → drivers → clips, then
/// the parade on the joints without a driver. Time goes on by the steps the caller asks for, so equal steps give equal poses.
/// It also stands the model on the ground (<see cref="Lift"/>). Headless.
/// </summary>
public sealed class StagePlayer
{
    public readonly StageProgram Program;
    public readonly CadPose Pose;
    public readonly Matrix4x4[] World;
    public readonly float[] Values;
    public MotionSignals Signals;
    /// <summary>(G3) The walking state behind the pose; null for a model without legs.</summary>
    public CadLocomotionState? Walk { get; private set; }
    public double Time { get; private set; }
    /// <summary>The model's height above where it was modelled. The author's ground (z = 0) holds unless the model reaches under it or
    /// floats high above it at rest; in a pose that would reach under the ground, the model rises: a leg that goes down pushes it up.
    /// (G3) A model whose legs walk keeps its standing height while the gait moves them (choreography and rests): a foot that lifts or
    /// reaches must not make the body hop.</summary>
    public float Lift { get; private set; }
    /// <summary>The place on the ground the picture is about: the unit's own, in the simulation where it began.</summary>
    public Vector3 Focus { get; private set; }
    /// <summary>(G1b) The simulation at this time; null outside its step.</summary>
    public StageFight.Moment? Fight { get; private set; }
    /// <summary>(G1b) The simulation's shots as they are drawn (metres).</summary>
    public readonly List<(Vector3 Tail, Vector3 Head)> Shots = [];

    private readonly List<CadTip> _tips = [];
    /// <summary>By shot: the way from the sim's muzzle to the drawn barrel it left, and the flight over which that is made good.</summary>
    private readonly Dictionary<int, (Vector3 Offset, float Fade)> _offsets = [];
    private int _lastFightTick = -1;
    private bool _replaying;
    private readonly CadAnimator _animator = new();
    private readonly StageHull _hull;
    private readonly float _stand;

    public StagePlayer(StageProgram program, CadPose pose, StageHull hull)
    {
        (Program, Pose, _hull) = (program, pose, hull);
        World = new Matrix4x4[pose.Asset.Nodes.Length];
        Values = new float[World.Length];
        Array.Fill(World, Matrix4x4.Identity);
        _stand = Stand(hull.Bounds(World, Matrix4x4.Identity));
        To(0);
    }

    /// <summary>How far a model at rest is moved up or down to stand: 0 while its lowest point is within 1 % under and 15 % over the
    /// author's ground, of its longest side (a hovering hull keeps its gap).</summary>
    public static float Stand((Vector3 Min, Vector3 Max) rest)
    {
        var size = rest.Max - rest.Min;
        float length = MathF.Max(size.X, MathF.Max(size.Y, size.Z)), low = rest.Min.Y;
        return low < -0.01f * length || low > 0.15f * length ? -low : 0;
    }

    /// <summary>The pose at <paramref name="t"/>, from the one before: call it with small, equal steps. Inside the simulation, a jump forward or back
    /// replays the missed fight ticks at tick cadence so <see cref="_offsets"/> stays populated for every in-flight shot.</summary>
    public void To(double t)
    {
        var step = Program.Steps[Program.StepAt(t)];
        bool fight = step.Kind == StageKind.Simulation;
        if (!_replaying && fight)
        {
            int curTick = (int)Math.Floor((t - step.Start) * 10 + 1e-6);
            if (curTick < _lastFightTick) { _offsets.Clear(); _lastFightTick = -1; }
            if (curTick > _lastFightTick + 1)
            {
                _replaying = true;
                try
                {
                    for (int k = _lastFightTick + 1; k < curTick; k++) To(step.Start + k * CadAnimator.SecondsPerTick);
                }
                finally { _replaying = false; }
            }
            _lastFightTick = curTick;
        }
        else if (!_replaying && !fight && _lastFightTick >= 0)
        {
            _offsets.Clear();
            _lastFightTick = -1;
        }
        Time = t;
        Fight = fight ? Program.Fight!.At(t - step.Start, Program.FightTick) : null;
        Signals = Fight?.Signals ?? Program.SignalsAt(t);
        // a clip is let go early, so it has faded out when its step ends
        bool clip = step.Kind == StageKind.Clip && t < step.End - CadAnimator.BlendSeconds - 1e-6;
        _animator.Play(Pose.Asset.Name, clip ? new CadClipRequest(step.Clip) : CadClipRequest.None);
        _animator.BeginFrame(t / CadAnimator.SecondsPerTick);
        // after the simulation another generation: the model is back where it began, which its springs must not take for a move
        var unit = _animator.Animate(Pose, 0, Program.Fight != null && !fight && t * 10 >= Program.FightTick ? 1 : 0, Signals, World);
        unit.Values.CopyTo(Values, 0);
        Walk = unit.Walk;
        double share = (t - step.Start) / step.Length;
        if (step.Kind == StageKind.Joints) foreach (int n in step.Group!.Nodes) Values[n] = JointParade.Value(Pose.Asset.Nodes[n], share);
        if (step.Kind == StageKind.Together) foreach (int n in Program.Undriven) Values[n] = JointParade.Together(Pose.Asset.Nodes[n], share);
        if (step.Kind is StageKind.Joints or StageKind.Together) Pose.Compute(Values, World);
        // the simulation: as the game lifts it, or shots would miss what is drawn
        bool walks = Pose.Locomotion is { Legs.Length: > 0 } && step.Kind is StageKind.Choreography or StageKind.Rest;
        Lift = fight ? Program.Fight!.Lift
            : walks ? _stand : _stand + MathF.Max(0, -(_stand + _hull.Bounds(World, Signals.Unit).Min.Y));
        Focus = fight ? Program.Fight!.Home : new Vector3(Signals.Unit.M41, 0, Signals.Unit.M43);
        Shots.Clear();
        if (fight) Fly();
    }

    /// <summary>The shots from the sim's path to the drawn barrels, by the game's rule (<see cref="MuzzleMath"/>, EffectsRenderer.Muzzle.cs):
    /// held at the tip for the tick they are fired in, then bent onto the path. The rule counts in world units.</summary>
    private void Fly()
    {
        var fight = Program.Fight!;
        _tips.Clear();
        Program.Muzzles!.Record(World, Signals.Unit * Matrix4x4.CreateTranslation(0, Lift, 0), _tips);
        foreach (var s in Fight!.Shots)
        {
            bool known = _offsets.TryGetValue(s.Id, out var o);
            if (s.Held && s.Weapon >= 0 && Program.Muzzles.Find(_tips, 0, s.Weapon, s.Barrel, Signals.Aims[s.Weapon].Yaw, UnitRenderer.MuzzleYawTolerance, out var tip))
            {
                o = (tip - s.Start, known ? o.Fade : MuzzleMath.FadeLength((tip - s.Start).Length() * fight.Scale, fight.Unit.Weapons[s.Weapon].Range));
                _offsets[s.Id] = o;
            }
            Vector3 from = s.Start + o.Offset, head = s.Head + o.Offset * MuzzleMath.OffsetShare(Vector3.Distance(s.Start, s.Head) * fight.Scale, o.Fade);
            float way = Vector3.Distance(from, head);
            Shots.Add((way > s.Streak ? head + (from - head) * (s.Streak / way) : from, head));
        }
    }

    /// <summary>The matrix to draw node <paramref name="n"/> with.</summary>
    public Matrix4x4 Node(int n) => World[n] * Signals.Unit * Matrix4x4.CreateTranslation(0, Lift, 0);

    /// <summary>The bounds of the pose (in the simulation with its target), seen from <see cref="Focus"/>.</summary>
    public (Vector3 Min, Vector3 Max) Bounds()
    {
        var up = new Vector3(-Focus.X, Lift, -Focus.Z);
        var (lo, hi) = _hull.Bounds(World, Signals.Unit);
        (lo, hi) = (lo + up, hi + up);
        if (Fight == null) return (lo, hi);
        var (a, b) = Program.Fight!.TargetBounds(Fight.Target);
        return (Vector3.Min(lo, a - Focus), Vector3.Max(hi, b - Focus));
    }

    /// <summary>The bounds of everything shown under each framing number: a dry run of the program.</summary>
    public static (Vector3 Min, Vector3 Max)[] Framings(StageProgram program, CadPose pose, StageHull hull, double dt = 1 / 15.0)
    {
        var p = new StagePlayer(program, pose, hull);
        var all = new (Vector3 Min, Vector3 Max)[program.Steps[^1].Frame + 1];
        Array.Fill(all, (new Vector3(float.MaxValue), new Vector3(float.MinValue)));
        for (int i = 0; i * dt <= program.Duration; i++)
        {
            p.To(i * dt);
            var (lo, hi) = p.Bounds();
            ref var f = ref all[program.Steps[program.StepAt(i * dt)].Frame];
            f = (Vector3.Min(f.Min, lo), Vector3.Max(f.Max, hi));
        }
        return all;
    }
}

/// <summary>(Track C, G1) A few outermost points of every pose node: enough to bound any pose of a model of millions of triangles, each frame.</summary>
public sealed class StageHull
{
    private static readonly Vector3[] Directions = (from x in new[] { -1, 0, 1 } from y in new[] { -1, 0, 1 } from z in new[] { -1, 0, 1 }
        where x != 0 || y != 0 || z != 0 select Vector3.Normalize(new Vector3(x, y, z))).ToArray();
    private readonly Vector3[][] _points; // by node, model frame at rest

    public StageHull(CadAsset a, float scale)
    {
        _points = new Vector3[a.Nodes.Length][];
        Parallel.For(0, _points.Length, n =>
        {
            var best = new Vector3[Directions.Length];
            var far = new float[Directions.Length];
            Array.Fill(far, float.MinValue);
            foreach (int k in a.Nodes[n].Pieces)
            {
                var piece = a.Glb.Pieces[k];
                var xf = CadFrame.PieceToModel(piece.Local, scale);
                foreach (var p in piece.Positions)
                {
                    var v = Vector3.Transform(p, xf);
                    for (int d = 0; d < far.Length; d++)
                        if (Vector3.Dot(v, Directions[d]) is var f && f > far[d]) (far[d], best[d]) = (f, v);
                }
            }
            _points[n] = a.Nodes[n].Pieces.Length == 0 ? [] : best.Distinct().ToArray();
        });
    }

    public (Vector3 Min, Vector3 Max) Bounds(ReadOnlySpan<Matrix4x4> world, in Matrix4x4 unit)
    {
        Vector3 lo = new(float.MaxValue), hi = new(float.MinValue);
        for (int n = 0; n < _points.Length; n++)
        {
            var m = world[n] * unit;
            foreach (var p in _points[n])
            {
                var v = Vector3.Transform(p, m);
                (lo, hi) = (Vector3.Min(lo, v), Vector3.Max(hi, v));
            }
        }
        return (lo, hi);
    }
}
