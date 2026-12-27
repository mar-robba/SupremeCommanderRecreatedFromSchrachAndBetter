namespace Rts.Client.Rendering;

/// <summary>(R1) Times of the last <paramref name="capacity"/> frames and their percentiles. Adding allocates nothing. Pure.</summary>
public sealed class FrameTimes(int capacity = 1 << 16)
{
    private readonly float[] _ms = new float[capacity];
    private int _n;

    public int Count => Math.Min(_n, _ms.Length);
    public double Max { get; private set; }

    /// <summary>True when this frame is the slowest so far.</summary>
    public bool Add(double ms)
    {
        _ms[_n++ % _ms.Length] = (float)ms;
        if (ms <= Max) return false;
        Max = ms;
        return true;
    }

    /// <summary>Nearest-rank percentile (p in 0..100) of the frames kept; 0 when there is none.</summary>
    public static double Percentile(ReadOnlySpan<float> sorted, double p)
        => sorted.Length == 0 ? 0 : sorted[Math.Clamp((int)Math.Ceiling(p / 100 * sorted.Length) - 1, 0, sorted.Length - 1)];

    public override string ToString()
    {
        var s = _ms.AsSpan(0, Count).ToArray();
        Array.Sort(s);
        return $"p50={Percentile(s, 50):F2} p95={Percentile(s, 95):F2} p99={Percentile(s, 99):F2} max={Max:F2}";
    }
}
