using System.Globalization;
using System.Numerics;
using Raylib_cs;
using Rts.Client.UI;

namespace Rts.Client.Rendering.Cad;

/// <summary>
/// (Track C, C3) The debug tools of the jointed CAD models (rendering.md "CAD models"): <c>--cad-pose JOINT=V[,...]</c>
/// holds joint values, <c>--cad-clip NAME[@T]</c> plays a clip on a loop or holds it at T seconds, on every CAD unit of
/// the session, <c>--cad-joints</c> draws pivots, axes and names over the models. The specs are parsed here (pure); the
/// statics are set by the command line and by the studio (<c>--studio-clip</c>) and read by <see cref="UnitRenderer"/>.
/// </summary>
public static class CadDebug
{
    /// <summary>Values held by <c>--cad-pose</c> (the sheet's units).</summary>
    public static (string Joint, float Value)[] Pose = [];
    /// <summary>The clip every CAD unit shows at once (<c>--cad-clip</c>, the studio's frame).</summary>
    public static CadClipRequest Clip = CadClipRequest.None;
    /// <summary><c>--cad-joints</c>.</summary>
    public static bool Joints;
    /// <summary>Most units labelled per frame.</summary>
    public const int MaxLabelled = 4;

    /// <summary><c>JOINT=V[,JOINT=V...]</c>.</summary>
    public static (string Joint, float Value)[] ParsePose(string spec)
    {
        var parts = spec.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0) throw new ArgumentException($"--cad-pose '{spec}': JOINT=VALUE[,...] expected");
        return parts.Select(part =>
        {
            int eq = part.LastIndexOf('=');
            if (eq <= 0) throw new ArgumentException($"--cad-pose '{part}': JOINT=VALUE expected");
            return (part[..eq].Trim(), Number(part[(eq + 1)..], "--cad-pose"));
        }).ToArray();
    }

    /// <summary><c>NAME</c> (loop) or <c>NAME@T</c> (held at T seconds).</summary>
    public static CadClipRequest ParseClip(string spec)
    {
        int at = spec.LastIndexOf('@');
        if (at == 0 || spec.Length == 0) throw new ArgumentException($"--cad-clip '{spec}': NAME[@T] expected");
        return at < 0 ? new CadClipRequest(spec) : new CadClipRequest(spec[..at], Number(spec[(at + 1)..], "--cad-clip"));
    }

    /// <summary><c>NAME@T[,T...]</c> or <c>NAME@FROM-TO:FPS</c>: the clip and its times (both ends included).</summary>
    public static (string Clip, float[] Times) ParseTimes(string spec)
    {
        const string opt = "--studio-clip";
        int at = spec.LastIndexOf('@');
        if (at <= 0) throw new ArgumentException($"{opt} '{spec}': NAME@T[,T...] or NAME@FROM-TO:FPS expected");
        string name = spec[..at], times = spec[(at + 1)..];
        int dash = times.IndexOf('-'), colon = times.IndexOf(':');
        if (dash <= 0 || colon < dash) return (name, times.Split(',').Select(t => Number(t, opt)).ToArray());
        float from = Number(times[..dash], opt), to = Number(times[(dash + 1)..colon], opt), fps = Number(times[(colon + 1)..], opt);
        if (to < from || fps <= 0) throw new ArgumentException($"{opt} '{spec}': an empty range");
        return (name, Enumerable.Range(0, (int)MathF.Round((to - from) * fps) + 1).Select(k => from + k / fps).ToArray());
    }

    /// <summary>What of a pose and a clip asked for a model cannot show, one message each, with what it has: printed
    /// once when the model loads (<see cref="UnitModels"/>), because the animator passes over it in silence.</summary>
    public static List<string> Problems(CadAsset a, (string Joint, float Value)[] pose, CadClipRequest clip)
    {
        var list = new List<string>();
        foreach (var (joint, value) in pose)
        {
            int n = joint.Length == 0 ? -1 : a.NodeIndex(joint);
            if (n <= 0)
            {
                list.Add($"{a.Name} has no joint '{joint}' (joints: {string.Join(", ", a.Nodes.Skip(1).Select(k => k.Name))})");
                continue;
            }
            float drawn = CadPose.Limit(a.Nodes[n], value);
            if (!CadPose.Wraps(a.Nodes[n]) && drawn != value)
                list.Add(string.Create(CultureInfo.InvariantCulture, $"{a.Name}: {joint}={value} is outside {a.Nodes[n].Min}..{a.Nodes[n].Max}, drawn at {drawn}"));
        }
        if (clip.Clip.Length == 0) return list;
        if (a.Sheet.Clip(clip.Clip) is not { } def)
            list.Add($"{a.Name} has no clip '{clip.Clip}' (clips: {string.Join(", ", a.Sheet.Clips.Select(c => c.Name))})");
        else if (clip.Hold > def.Duration)
            list.Add(string.Create(CultureInfo.InvariantCulture, $"{a.Name}: {def.Name}@{clip.Hold} is past the clip's end, held at {def.Duration} s"));
        return list;
    }

    private static float Number(string s, string option) =>
        float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out float v) && float.IsFinite(v) && (v >= 0 || option == "--cad-pose")
            ? v : throw new ArgumentException($"{option}: '{s}' is not a {(option == "--cad-pose" ? "number" : "time in seconds")}");

    // ------------------------------------------------------------------ the joint overlay

    private readonly record struct Mark(int Unit, Vector3 Pivot, Vector3 End, string Text, bool Virtual);
    private static readonly List<Mark> Marks = new();
    private static int _labelled;

    public static void BeginFrame()
    {
        Marks.Clear();
        _labelled = 0;
    }

    /// <summary>Records the joints of a unit drawn at <paramref name="unit"/> in this pose (its node matrices).</summary>
    public static void Record(CadPose pose, float[] values, Matrix4x4[] world, in Matrix4x4 unit)
    {
        if (_labelled++ >= MaxLabelled) return;
        var nodes = pose.Asset.Nodes;
        float length = 0.8f * pose.Scale; // 0.8 m of the model
        for (int n = 1; n < nodes.Length; n++)
        {
            var m = world[n] * unit;
            string v = values[n].ToString("0.#", CultureInfo.InvariantCulture) + (nodes[n].Kind == CadJointKind.Rotation ? "°" : " mm");
            Marks.Add(new Mark(_labelled, Vector3.Transform(pose.Pivots[n], m), Vector3.Transform(pose.Pivots[n] + pose.Axes[n] * length, m), $"{nodes[n].Name} {v}", nodes[n].Virtual));
        }
    }

    /// <summary>Pivots (dots), positive axes (lines) and, in a column right of the model, "name value", over the
    /// finished scene and through the model.</summary>
    public static void DrawJoints(Camera3D cam)
    {
        if (!Joints) return;
        var forward = cam.Target - cam.Position;
        foreach (var unit in Marks.Where(k => Vector3.Dot(k.Pivot - cam.Position, forward) > 0)
                     .Select(k => (Mark: k, A: Raylib.GetWorldToScreen(k.Pivot, cam), B: Raylib.GetWorldToScreen(k.End, cam))).GroupBy(k => k.Mark.Unit))
        {
            float x = unit.Max(k => MathF.Max(k.A.X, k.B.X)) + Ui.F(70), labelY = float.MinValue;
            foreach (var (k, a, b) in unit.OrderBy(k => k.A.Y))
            {
                var c = k.Virtual ? new Color(255, 120, 220, 255) : new Color(255, 220, 60, 255);
                Raylib.DrawLineEx(a, b, 2, c);
                Raylib.DrawCircleV(a, 4, c);
                labelY = MathF.Max(a.Y - Ui.F(6), labelY + Ui.F(14)); // names never overlap: each at least a line below the last
                Raylib.DrawLineEx(a, new Vector2(x - 4, labelY + Ui.F(6)), 1, new Color(c.R, c.G, c.B, (byte)110));
                Raylib.DrawRectangleRec(new Rectangle(x - 4, labelY - 1, Ui.Measure(k.Text, Ui.F(11), true) + 8, Ui.F(14)), new Color(12, 16, 22, 190));
                Ui.Text(k.Text, x, labelY, Ui.F(11), c, true);
            }
        }
    }
}
