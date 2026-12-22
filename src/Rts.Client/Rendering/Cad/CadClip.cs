namespace Rts.Client.Rendering.Cad;

/// <summary>
/// (Track C, C3) A clip of the kinematic sheet bound to a model's pose nodes, and its sampling, which is the owner's
/// library's (<c>Traccia.valore</c>, pinned by the golden fixture): before the first key its value, after the last the
/// last one's; the mode of the key at a segment's start governs it, smoothstep <c>u·u·(3 − 2u)</c> or linear. Tracks never
/// wrap: a player loops a cyclic clip by time modulo its duration (<see cref="TimeAt"/>). Pure.
/// </summary>
public sealed class CadClip
{
    public readonly string Name;
    public readonly float Duration;
    public readonly bool Cyclic;
    /// <summary>The nodes this clip keys and, in the same order, their keys.</summary>
    public readonly int[] Nodes;
    private readonly CadKey[][] _keys;

    public CadClip(CadAsset a, CadClipDef def)
    {
        Name = def.Name;
        Duration = def.Duration;
        Cyclic = def.Cyclic;
        Nodes = def.Tracks.Select(t => a.NodeIndex(t.Joint)).ToArray();
        _keys = def.Tracks.Select(t => t.Keys).ToArray();
    }

    /// <summary>The clip named <paramref name="name"/> of the asset's sheet, null = it has none.</summary>
    public static CadClip? Of(CadAsset a, string name) => a.Sheet.Clip(name) is { } def ? new CadClip(a, def) : null;

    /// <summary>The value of a track at <paramref name="t"/> seconds.</summary>
    public static float Sample(ReadOnlySpan<CadKey> keys, double t)
    {
        if (t <= keys[0].Time) return keys[0].Value;
        for (int i = 1; i < keys.Length; i++)
        {
            if (t > keys[i].Time) continue;
            var a = keys[i - 1];
            double u = (t - a.Time) / ((double)keys[i].Time - a.Time);
            if (a.Interp == CadInterp.Smooth) u = u * u * (3 - 2 * u);
            return (float)(a.Value + ((double)keys[i].Value - a.Value) * u);
        }
        return keys[^1].Value;
    }

    /// <summary>The value of the <paramref name="track"/>-th node of <see cref="Nodes"/> at <paramref name="t"/> seconds.</summary>
    public float Value(int track, double t) => Sample(_keys[track], t);

    /// <summary>(C4) The index in <see cref="Nodes"/> of pose node <paramref name="node"/>, −1 = the clip does not key it.</summary>
    public int TrackOf(int node) => Array.IndexOf(Nodes, node);

    /// <summary>The clip time <paramref name="elapsed"/> seconds after its start: looped, or held at the end when the
    /// clip is not cyclic and <paramref name="loop"/> does not force it.</summary>
    public double TimeAt(double elapsed, bool loop = false)
    {
        if (elapsed <= 0 || Duration <= 0) return 0;
        return Cyclic || loop ? elapsed % Duration : Math.Min(elapsed, Duration);
    }
}
