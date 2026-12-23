using System.Numerics;
using Rts.Platform;
using Rts.Sim.Map;

namespace Rts.Client;

/// <summary>(VK4) Where a ray meets the ground or the water, from the map alone: no renderer is needed.</summary>
public static class GroundPick
{
    public static Vector3? Hit(Terrain t, Ray3 ray, float maxDist)
    {
        float step = 1.0f;
        float prevT = 0;
        bool prevAbove = Above(t, ray.Position);
        for (float d = step; d < maxDist; d += step)
        {
            var p = ray.Position + ray.Direction * d;
            bool above = Above(t, p);
            if (prevAbove && !above)
            {
                float lo = prevT, hi = d;
                for (int i = 0; i < 12; i++)
                {
                    float mid = (lo + hi) * 0.5f;
                    if (Above(t, ray.Position + ray.Direction * mid)) lo = mid; else hi = mid;
                }
                var hit = ray.Position + ray.Direction * hi;
                if (hit.X < 0 || hit.Z < 0 || hit.X > t.Width || hit.Z > t.Height) return null;
                return hit;
            }
            prevAbove = above;
            prevT = d;
            if (d > 50) step = 2f;
        }
        return null;
    }

    private static bool Above(Terrain t, Vector3 p) => p.Y > MathF.Max(t.GetHeight(p.X, p.Z), t.WaterLevel);
}
