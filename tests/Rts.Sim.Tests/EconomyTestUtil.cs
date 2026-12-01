using System.Numerics;
using Rts.Sim.Map;
using Rts.Sim.World;

namespace Rts.Sim.Tests;

/// <summary>Helpers for economy/construction tests: thin forwards to <see cref="TestWorld"/> (A7).</summary>
internal static class EconomyTestUtil
{
    public static int Bp(string id) => TestUtil.Db.IndexOf(id);

    public static void Ticks(Simulation sim, int n)
    {
        for (int t = 0; t < n; t++) sim.Step();
    }

    public static Vector2 NearestDeposit(SimWorld w, Vector2 p, DepositType type) => TestWorld.NearestDeposit(w, p, type);

    /// <summary>A valid (CanPlace) snapped site for the structure within maxDist of `near` (TestWorld.FindSite).</summary>
    public static Vector2 FindSite(SimWorld w, string bpId, Vector2 near, float minDist = 0, float maxDist = 30) =>
        TestWorld.FindSite(w, bpId, near, minDist, maxDist);

    public static List<int> UnitsOf(SimWorld w, int army, string bpId)
    {
        int bp = Bp(bpId);
        var list = new List<int>();
        for (int i = 0; i < w.Units.Capacity; i++)
            if (w.Units.IsActive(i) && w.Units.Army[i] == army && w.Units.Bp[i] == bp) list.Add(i);
        return list;
    }

    public static Vector2 CommanderPos(SimWorld w, int army = 0) => TestWorld.CommanderPos(w, army);
}
