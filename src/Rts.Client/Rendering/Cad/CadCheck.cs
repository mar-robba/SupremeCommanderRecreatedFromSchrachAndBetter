using System.Globalization;
using System.Numerics;

namespace Rts.Client.Rendering.Cad;

public enum CadVerdict { Pass, Fail, NotApplicable }

/// <summary>One check of <see cref="CadCheck"/> on one model: the verdict, one line that sums it up and, for a failure, the faults
/// (worst first).</summary>
public sealed record CadCheckResult(string Check, CadVerdict Verdict, string Detail, IReadOnlyList<string> Faults);

/// <summary>
/// (Track C, G5) <c>--cad-check NAME|FOLDER|all [--cad-dir DIR]</c>: the automatic motion checks of a CAD model, headless
/// (docs/CAD_MOTION.md says what each means and what to do when it fails). <c>limits</c>: nothing asks a joint for a value outside
/// its limits (the animator would clamp it and the motion would be lost). <c>jumps</c>: no joint moves faster than a mechanism can
/// between two pictures, in the scripted life of the model and in its clips. <c>feet</c>: a foot that is down stays where it was put
/// and on the ground. <c>pivots</c>: a part moved through its limits stays attached to what carries it. Everything runs through the
/// same <see cref="CadAnimator"/> the game draws with; no window, no card.
/// </summary>
public static partial class CadCheck
{
    /// <summary>Pictures a second of the walk through the scripted life.</summary>
    public const int Fps = 30;
    /// <summary>The fastest a rotation may go between two pictures: the cap the gait holds its own legs to.</summary>
    public const float MaxDegPerSec = CadGait.MaxJointRateDegPerSec;
    /// <summary>The fastest a rotor (an all-round joint with a spin driver) may turn: a quarter turn between two pictures of the
    /// scripted life, beyond which the eye cannot follow which way it goes. Its speed is its design, not a mechanism's.</summary>
    public const float MaxSpinDegPerSec = 90 * Fps;
    /// <summary>The fastest a slide may go, in longest sides of the model a second (a recoil driver is a kick by design and is not asked).</summary>
    public const float MaxSlideLengthsPerSec = 2;
    /// <summary>A foot that is down may move this far over the ground, and stand this far off it, as shares of its leg's length.</summary>
    public const float MaxSlideShare = 0.02f, MaxSinkShare = 0.01f;
    /// <summary>Faults named per check (the rest are counted).</summary>
    public const int Named = 8;

    /// <summary>Say how long each check took, on the error stream.</summary>
    public static bool Verbose;

    /// <summary>All the checks of a model, at the stage's scale (the unit is the metre).</summary>
    public static CadCheckResult[] Run(CadAsset a)
    {
        var pose = new CadPose(a, 1);
        float length = Length(a);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        CadCheckResult Timed(CadCheckResult r)
        {
            if (Verbose) Console.Error.WriteLine(F($"cad-check: {a.Name}: {r.Check} {sw.Elapsed.TotalSeconds:0.0} s"));
            sw.Restart();
            return r;
        }
        return [Timed(Limits(a)), Timed(Jumps(a, pose, length)), Timed(Feet(a, pose, length)), Timed(Pivots(a, pose))];
    }

    /// <summary>The longest side of the model at rest, metres.</summary>
    private static float Length(CadAsset a)
    {
        var (min, max) = a.Glb.BoundsCad();
        var e = max - min;
        return MathF.Max(0.01f, MathF.Max(e.X, MathF.Max(e.Y, e.Z)));
    }

    private static CadCheckResult Result(string check, string detail, List<(float Weight, string Text)> faults)
    {
        var named = faults.OrderByDescending(f => f.Weight).Select(f => f.Text).Take(Named).ToList();
        if (faults.Count > Named) named.Add($"... and {faults.Count - Named} more");
        return new CadCheckResult(check, faults.Count == 0 ? CadVerdict.Pass : CadVerdict.Fail, detail, named);
    }

    private static string F(FormattableString s) => FormattableString.Invariant(s);

    // ------------------------------------------------------------------ limits

    /// <summary>Every value a clip key or a manifest driver asks for is inside its joint's limits (an all-round joint takes any).</summary>
    public static CadCheckResult Limits(CadAsset a)
    {
        var faults = new List<(float, string)>();
        int asked = 0;
        const float slack = 1e-3f;
        void Ask(int n, float v, string who)
        {
            var node = a.Nodes[n];
            asked++;
            if (CadPose.Wraps(node) || (v >= node.Min - slack && v <= node.Max + slack)) return;
            float over = v > node.Max ? v - node.Max : node.Min - v;
            faults.Add((over, F($"{node.Name}: {who} asks {v:0.##}, the limits are {node.Min:0.##} to {node.Max:0.##}")));
        }
        foreach (var clip in a.Sheet.Clips)
            foreach (var (joint, keys) in clip.Tracks)
            {
                int n = a.NodeIndex(joint);
                if (n <= 0 || keys.Length == 0) continue;
                // the worst key of the track
                var node = a.Nodes[n];
                var worst = keys.MaxBy(k => MathF.Max(k.Value - node.Max, node.Min - k.Value));
                Ask(n, worst.Value, F($"clip {clip.Name} at {worst.Time:0.##} s"));
            }
        foreach (var (joint, rule) in a.Manifest.Drivers)
        {
            int n = a.NodeIndex(joint);
            if (n <= 0) continue;
            var node = a.Nodes[n];
            foreach (var d in new[] { rule.Primary, rule.Fallback })
                switch (d?.Kind)
                {
                    case CadDriverKind.Fixed: Ask(n, d.A, "driver fixed"); break;
                    case CadDriverKind.WeaponRaise: Ask(n, d.A, "driver weapon raise"); break;
                    case CadDriverKind.Hatch: Ask(n, d.A, "driver hatch"); break;
                    case CadDriverKind.Scan: Ask(n, node.Rest + MathF.Abs(d.B), "driver scan"); Ask(n, node.Rest - MathF.Abs(d.B), "driver scan"); break;
                    case CadDriverKind.Sway: Ask(n, node.Rest + MathF.Abs(d.A), "driver sway"); Ask(n, node.Rest - MathF.Abs(d.A), "driver sway"); break;
                    case CadDriverKind.Spin when !CadPose.Wraps(node): faults.Add((360, $"{node.Name}: a spin driver on a joint that does not turn all round stops at its limit")); break;
                    case CadDriverKind.WeaponRecoil when MathF.Abs(CadDrivers.RecoilTravel(node)) <= slack: faults.Add((1, $"{node.Name}: a recoil driver on a joint with no travel from its rest")); break;
                }
        }
        return Result("limits", $"{asked} values asked by clips and drivers", faults);
    }

    // ------------------------------------------------------------------ jumps

    /// <summary>No joint changes faster than a mechanism can: between two pictures of the scripted life (<see cref="Choreography"/>, the
    /// whole <see cref="CadAnimator"/>), and inside each clip, the seam of a looping one included.</summary>
    public static CadCheckResult Jumps(CadAsset a, CadPose pose, float length)
    {
        int count = a.Nodes.Length;
        var fastest = new float[count]; // share of the cap, the worst seen
        var where = new string[count];
        var degMm = new float[count];
        float slideCap = MaxSlideLengthsPerSec * length * 1000; // mm a second
        var rotor = new bool[count];
        for (int n = 1; n < count; n++)
            rotor[n] = CadPose.Wraps(a.Nodes[n]) && pose.Drivers.Rules[n] is { } r
                && (r.Primary.Kind == CadDriverKind.Spin || r.Fallback?.Kind == CadDriverKind.Spin);
        var capOf = new float[count]; // the cap the worst was measured against
        void See(int n, float from, float to, float seconds, string at, bool seam = false)
        {
            var node = a.Nodes[n];
            float d = to - from;
            if (CadPose.Wraps(node)) d -= 360 * MathF.Round(d / 360);
            float rate = MathF.Abs(d) / seconds;
            // the seam of a loop is a step, not a motion: a rotor gets no more room there
            float cap = node.Kind == CadJointKind.Translation ? slideCap : rotor[n] && !seam ? MaxSpinDegPerSec : MaxDegPerSec;
            float share = float.IsFinite(to) ? rate / cap : float.MaxValue;
            if (share <= fastest[n]) return;
            (fastest[n], where[n], degMm[n], capOf[n]) = (share, at, rate, cap);
        }

        int pictures = 0;
        if (Script(a, pose, length) is { } script)
        {
            var animator = new CadAnimator();
            var world = new Matrix4x4[count];
            var last = new float[count];
            for (int i = 0; i <= (int)(script.Duration * Fps); i++)
            {
                double t = i / (double)Fps;
                animator.BeginFrame(t * 10);
                var unit = animator.Animate(pose, 0, 1, script.At(t), world);
                if (i > 0)
                    for (int n = 1; n < count; n++)
                        if (pose.Drivers.Added[n]?.Kind != CadDriverKind.WeaponRecoil)
                            See(n, last[n], unit.Values[n], 1f / Fps, F($"at {t:0.00} s of the scripted life ({script.Phases[script.PhaseAt(t)].Name})"));
                unit.Values.CopyTo(last, 0);
                pictures++;
            }
        }
        const int rate60 = 60;
        foreach (var def in a.Sheet.Clips)
        {
            if (def.Duration <= 0) continue;
            var clip = new CadClip(a, def);
            for (int k = 0; k < clip.Nodes.Length; k++)
            {
                int n = clip.Nodes[k];
                if (n <= 0) continue;
                int steps = Math.Max(1, (int)Math.Ceiling(def.Duration * rate60));
                float step = def.Duration / steps, was = clip.Value(k, 0);
                for (int i = 1; i <= steps; i++)
                {
                    float v = clip.Value(k, i * step);
                    See(n, was, v, step, F($"at {i * step:0.00} s of the clip {def.Name}"));
                    was = v;
                }
                if (def.Cyclic) See(n, was, clip.Value(k, 0), 1f / rate60, $"at the seam of the looping clip {def.Name} (its end is not its start)", seam: true);
            }
        }
        var faults = new List<(float, string)>();
        for (int n = 1; n < count; n++)
            if (fastest[n] > 1.001f)
            {
                string unit = a.Nodes[n].Kind == CadJointKind.Translation ? "mm/s" : "deg/s";
                faults.Add((fastest[n], F($"{a.Nodes[n].Name}: {degMm[n]:0} {unit} ({fastest[n]:0.0} times the cap of {capOf[n]:0}) {where[n]}")));
            }
        // the samples are wrapped to half a turn, so a spin driver fast enough would read slow: its own rate is asked too
        for (int n = 1; n < count; n++)
            if (pose.Drivers.Rules[n] is { } rule)
                foreach (var d in new[] { rule.Primary, rule.Fallback })
                    if (d is { Kind: CadDriverKind.Spin } && MathF.Abs(d.A) > MaxSpinDegPerSec)
                        faults.Add((MathF.Abs(d.A) / MaxSpinDegPerSec,
                            F($"{a.Nodes[n].Name}: the spin driver turns {MathF.Abs(d.A):0} deg/s, the cap of a rotor is {MaxSpinDegPerSec:0}")));
        return pictures == 0 && a.Sheet.Clips.Length == 0
            ? new CadCheckResult("jumps", CadVerdict.NotApplicable, "nothing moves it: no driver, no leg, no clip", [])
            : Result("jumps", $"{pictures} pictures of the scripted life, {a.Sheet.Clips.Length} clips", faults);
    }

    /// <summary>The scripted life the stage gives the model; null = no driver and no leg, so nothing moves.</summary>
    private static Choreography? Script(CadAsset a, CadPose pose, float length) => new StageProgram(pose, length).Script;

    // ------------------------------------------------------------------ feet

    /// <summary>Over the scripted life, every foot that the gait holds down stays where it came down, at the height it was modelled.</summary>
    public static CadCheckResult Feet(CadAsset a, CadPose pose, float length)
    {
        var rig = pose.Locomotion;
        // a limb that looks like a leg and that no leg walks is a miss, not a model without legs: it would slide in the game
        var missed = new List<(float, string)>();
        foreach (var limb in CadRecognize.LegLikeLimbs(a.Glb, a.Sheet))
            if (rig == null || !limb.Any(j => a.NodeIndex(j) is var n and > 0 && rig.LegOfNode[n] >= 0))
                missed.Add((2, $"limb from {limb[0]} ({limb.Length} hinges, down to the ground): no leg walks it"));
        if (rig == null || rig.Legs.Length == 0 || Script(a, pose, length) is not { } script)
        {
            if (missed.Count > 0) return Result("feet", $"{missed.Count} leg-like limbs, no leg it could walk", missed);
            return new CadCheckResult("feet", CadVerdict.NotApplicable,
                rig?.Warnings.Length > 0 ? $"no leg it could walk: {rig.Warnings[0]}" : "no legs found", []);
        }
        int legs = rig.Legs.Length;
        var animator = new CadAnimator();
        var world = new Matrix4x4[a.Nodes.Length];
        var anchor = new Vector3[legs];
        var down = new bool[legs];
        var slide = new float[legs];
        var off = new float[legs];
        var when = new double[legs];
        int stances = 0;
        for (int i = 0; i <= (int)(script.Duration * Fps); i++)
        {
            double t = i / (double)Fps;
            var signals = script.At(t);
            animator.BeginFrame(t * 10);
            var unit = animator.Animate(pose, 0, 1, signals, world);
            for (int k = 0; k < legs; k++)
            {
                var leg = rig.Legs[k];
                if (unit.Walk!.Legs[k].Swinging) { down[k] = false; continue; }
                var foot = Vector3.Transform(Vector3.Transform(leg.FootRest, world[leg.Nodes[^1]]), signals.Unit);
                if (!down[k]) { down[k] = true; anchor[k] = foot; stances++; }
                var d = foot - anchor[k];
                float along = MathF.Sqrt(d.X * d.X + d.Z * d.Z) / leg.LinkLength;
                float high = MathF.Abs(foot.Y - (pose.Root.M42 + leg.FootRest.Y)) / leg.LinkLength;
                if (along > slide[k]) { slide[k] = along; if (along > MaxSlideShare) when[k] = t; }
                if (high > off[k]) { off[k] = high; if (high > MaxSinkShare) when[k] = t; }
            }
        }
        var faults = missed;
        for (int k = 0; k < legs; k++)
        {
            if (slide[k] <= MaxSlideShare && off[k] <= MaxSinkShare) continue;
            faults.Add((MathF.Max(slide[k] / MaxSlideShare, off[k] / MaxSinkShare),
                F($"leg from {a.Nodes[rig.Legs[k].Nodes[0]].Name}: slides {slide[k] * 100:0.0} % of the leg, off the ground height {off[k] * 100:0.0} % (at {when[k]:0.00} s, {script.Phases[script.PhaseAt(when[k])].Name})")));
        }
        foreach (string w in rig.Warnings.Where(w => w.StartsWith("skipped leg", StringComparison.Ordinal))) faults.Add((1, w));
        return Result("feet",
            F($"{legs} legs, {stances} stances, worst slide {slide.Max() * 100:0.00} % and height error {off.Max() * 100:0.00} % of a leg"), faults);
    }

    // ------------------------------------------------------------------ the command

    /// <summary>The report of one model, one line per check and one per fault.</summary>
    public static string Report(string name, IReadOnlyList<CadCheckResult> results)
    {
        var text = new System.Text.StringBuilder();
        foreach (var r in results)
        {
            string verdict = r.Verdict switch { CadVerdict.Pass => "PASS", CadVerdict.Fail => "FAIL", _ => "n/a" };
            text.Append(CultureInfo.InvariantCulture, $"{name}\t{r.Check}\t{verdict}\t{r.Detail}\n");
            foreach (string f in r.Faults) text.Append(CultureInfo.InvariantCulture, $"{name}\t{r.Check}\t  -\t{f}\n");
        }
        return text.ToString();
    }

    /// <summary>Called from <c>Program.cs</c>; true when the flag was there. Exit 1 = a check failed or a model cannot load.</summary>
    public static bool TryRun(string[] args, out int exitCode)
    {
        exitCode = 0;
        int at = Array.IndexOf(args, "--cad-check");
        if (at < 0) return false;
        int dir = Array.IndexOf(args, "--cad-dir");
        string? extra = dir >= 0 && dir + 1 < args.Length ? Path.GetFullPath(args[dir + 1]) : Directory.Exists("cadlab") ? Path.GetFullPath("cadlab") : null;
        string? old = CadAsset.ExtraRoot;
        CadAsset.ExtraRoot = extra;
        Verbose = true;
        try
        {
            string what = at + 1 < args.Length ? args[at + 1] : "";
            string[] names = what.Length == 0 ? [] : what == "all" ? CadAsset.Names() : [what];
            if (names.Length == 0) { Console.Error.WriteLine("--cad-check NAME|FOLDER|all [--cad-dir DIR]: no model"); exitCode = 1; }
            int failed = 0;
            foreach (string one in names)
            {
                try
                {
                    // a folder, else a name looked up like everywhere else
                    bool folder = what != "all" && CadAsset.IsModelFolder(Path.GetFullPath(one));
                    string full = folder ? Path.TrimEndingDirectorySeparator(Path.GetFullPath(one)) : CadAsset.Dir(one);
                    string name = folder ? Path.GetFileName(full) : one;
                    var results = Run(CadAsset.Load(name, full));
                    Console.Write(Report(name, results));
                    if (results.Any(r => r.Verdict == CadVerdict.Fail)) failed++;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or CadFormatException)
                {
                    Console.Error.WriteLine($"{one}\tload\tFAIL\t{e.Message}");
                    failed++;
                }
            }
            if (names.Length > 0) Console.WriteLine($"cad-check: {names.Length} models, {failed} with a failed check");
            if (failed > 0) exitCode = 1;
        }
        finally { CadAsset.ExtraRoot = old; }
        return true;
    }
}
