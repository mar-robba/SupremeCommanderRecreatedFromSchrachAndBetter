using System.Numerics;

namespace Rts.Sim.Data;

/// <summary>
/// (owner session 2026-12-16) One collision box of a unit (Combat/Hitbox, combat.md "Hitboxes"): its size and the
/// position of its centre in model space (X to the unit's right, Y up from its elevation, Z forward along the
/// heading). The box turns with the hull heading.
/// </summary>
public sealed class HitboxBlueprint
{
    /// <summary>Full size along model X, Y, Z (world units).</summary>
    public Vector3 Size;
    /// <summary>Centre of the box in model space.</summary>
    public Vector3 Offset;
}

public sealed partial class UnitBlueprint
{
    /// <summary>(owner session 2026-12-16) Collision boxes that projectiles, torpedoes and beams hit (Combat/Hitbox).
    /// Empty in a blueprint file = filled at load from <c>data/hitboxes.json</c> (<see cref="HitboxFile"/>, generated
    /// from the drawn 3D models by the client's <c>--export-hitboxes</c>); still empty = one box of
    /// <see cref="VisualBlueprint.Size"/> standing on the ground.</summary>
    public HitboxBlueprint[] Hitboxes = [];
}
