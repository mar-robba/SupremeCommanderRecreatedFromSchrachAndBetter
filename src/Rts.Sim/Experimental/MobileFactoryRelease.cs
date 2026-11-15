using Rts.Sim.Data;
using Rts.Sim.World;

namespace Rts.Sim.Experimental;

/// <summary>
/// Production of an amphibious mobile factory (Cybran Megalith: a seabed walker with the <c>Factory</c> category and a
/// <c>BuildListFrom</c> land factory list). While it walks on the seabed it would drop a land-only unit under water,
/// so it holds that unit's construction (the unit stays inside, unfinished, carried by
/// <c>ExperimentalSystem.CarryCurrent</c>) until it is back on dry ground; units that can stand under water
/// (amphibious, hover) or fly go on being built. Reads only immutable data and the two units (SEQUENTIAL caller).
/// </summary>
public static class MobileFactoryRelease
{
    /// <summary>The mobile factory <paramref name="f"/> waits: it is on the seabed and <paramref name="unit"/> is a
    /// land-only unit.</summary>
    public static bool WaitsForLand(SimWorld w, int f, UnitBlueprint fbp, int unit) =>
        fbp.IsMobile && w.BpOf(unit).Movement.Layer == MotionLayer.Land && Naval.Submarines.IsOnSeabed(w, f);
}
