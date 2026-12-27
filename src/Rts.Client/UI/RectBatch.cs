using Rts.Platform;

namespace Rts.Client.UI;

/// <summary>
/// (I3) Axis-aligned screen rectangles of one 2D overlay pass, gathered here and drawn with one call of <see cref="Draw2D.Rectangles"/>.
/// Usage: <see cref="Begin"/>, any number of <see cref="Rect"/>, <see cref="End"/>; draw order inside one pass
/// is the order of the calls. Render thread only.
/// </summary>
public static class RectBatch
{
    private static FlatRect[] _rects = new FlatRect[1024];
    private static int _count;

    public static void Begin() => _count = 0;

    /// <summary>A filled rectangle in window pixels.</summary>
    public static void Rect(float x, float y, float w, float h, Colour c)
    {
        if (w <= 0f || h <= 0f || c.A == 0) return;
        if (_count == _rects.Length) Array.Resize(ref _rects, 2 * _count);
        _rects[_count++] = new FlatRect(x, y, w, h, c);
    }

    public static void End() => Draw2D.Rectangles(_rects.AsSpan(0, _count));
}
