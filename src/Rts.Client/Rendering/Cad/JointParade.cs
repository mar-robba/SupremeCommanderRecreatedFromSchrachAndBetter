namespace Rts.Client.Rendering.Cad;

/// <summary>Joints the parade moves at once, and for how long; <paramref name="Show"/> = seconds from its start to the moment that shows it best.</summary>
public sealed record JointGroup(string Name, int[] Nodes, double Seconds, double Show);

/// <summary>
/// (Track C, G1) Shows the joints nothing drives: each goes rest → lower limit → upper limit → rest, eased, in its own share of
/// the group's time. Joints that are copies of one another go together (<see cref="Key"/>), so 258 joints are ten turns, not 258.
/// Then all of them at once, half way to their farther limit. Pure functions; works from the names and limits alone.
/// </summary>
public static class JointParade
{
    public const float DegreesPerSecond = 110, MinSeconds = 2, MaxSeconds = 6, TogetherSeconds = 3, TogetherShare = 0.5f, TogetherMaxDegrees = 60;

    /// <summary>What copies share: each part of the name cut at its first digit or underscore (<c>v3/zampa_sx/femore</c> and
    /// <c>v7/zampa_dx/femore</c> → <c>v/zampa/femore</c>, <c>spina/4/beccheggio</c> → <c>spina/#/beccheggio</c>). No word list: any language.</summary>
    public static string Key(string joint) => string.Join('/', joint.Split('/').Select(part =>
    {
        int cut = part.IndexOfAny(['_', '0', '1', '2', '3', '4', '5', '6', '7', '8', '9']);
        return cut < 0 ? part : cut == 0 ? "#" : part[..cut];
    }));

    /// <summary>The groups of the joints <paramref name="takes"/> accepts that can move, in the order the sheet names them.</summary>
    public static JointGroup[] Groups(CadAsset a, Func<int, bool> takes) =>
        Enumerable.Range(1, a.Nodes.Length - 1).Where(n => takes(n) && a.Nodes[n].Max > a.Nodes[n].Min)
            .GroupBy(n => (Key(a.Nodes[n].Name), a.Nodes[n].Kind)).Select(g => Group(a, g.Key.Item1, g.ToArray())).ToArray();

    private static JointGroup Group(CadAsset a, string key, int[] nodes)
    {
        double seconds = a.Nodes[nodes[0]].Kind == CadJointKind.Translation ? MinSeconds
            : Math.Clamp(2 * nodes.Max(n => a.Nodes[n].Max - a.Nodes[n].Min) / DegreesPerSecond, MinSeconds, MaxSeconds);
        var first = a.Nodes[nodes[0]];
        double show = 0;
        float best = -1;
        for (int i = 0; i <= 200; i++)
            if (Shows(first, Value(first, i / 200.0)) is var s && s > best + 1e-3f) (best, show) = (s, i / 200.0);
        string name = nodes.Length == 1 ? first.Name : $"{key.Replace("/#", "")} x{nodes.Length}";
        return new JointGroup(name, nodes, seconds, show * seconds);
    }

    /// <summary>How well a value shows the joint: its distance from rest, a rotation's best at a quarter turn (half a turn of
    /// something round looks like none).</summary>
    private static float Shows(CadNode n, float v)
    {
        float d = MathF.Abs(v - n.Rest);
        if (n.Kind == CadJointKind.Translation) return d;
        d = MathF.Abs(MathF.IEEERemainder(d, 360));
        return d <= 90 ? d : 180 - d;
    }

    /// <summary>Joint <paramref name="n"/> at <paramref name="s"/> = 0..1 of its turn: rest at both ends, both limits touched, never passed.</summary>
    public static float Value(CadNode n, double s)
    {
        double down = n.Rest - n.Min, all = n.Max - n.Min, travel = 2 * all;
        if (s <= 0 || s >= 1 || travel <= 0) return n.Rest;
        double a = down / travel, b = a + all / travel;
        float v = s < a ? Mix(n.Rest, n.Min, s / a) : s < b ? Mix(n.Min, n.Max, (s - a) / (b - a)) : Mix(n.Max, n.Rest, (s - b) / (1 - b));
        return Math.Clamp(v, n.Min, n.Max);
    }

    /// <summary>The same for "all together": out to a share of the way to the farther limit, and back.</summary>
    public static float Together(CadNode n, double s)
    {
        float way = n.Max - n.Rest >= n.Rest - n.Min ? n.Max - n.Rest : n.Min - n.Rest;
        way *= TogetherShare;
        if (n.Kind == CadJointKind.Rotation) way = Math.Clamp(way, -TogetherMaxDegrees, TogetherMaxDegrees);
        return Math.Clamp(n.Rest + way * Choreography.Rate(s) / Choreography.Rate(0.5), n.Min, n.Max);
    }

    private static float Mix(float a, float b, double s) => a + (b - a) * Choreography.Ease(s);
}
