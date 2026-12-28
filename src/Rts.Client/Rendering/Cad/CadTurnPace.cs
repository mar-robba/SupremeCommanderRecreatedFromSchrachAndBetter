using System.Numerics;

namespace Rts.Client.Rendering.Cad;

/// <summary>(Track C, G3) Whether a rig's legs can follow a body that walks forward and turns at once, asked before it moves (the
/// <see cref="Choreography"/> sets the pace of its turn by it). Each foot's rest point goes over the ground at its own velocity; the
/// body needs one gait cycle for every stride the leg has that way (the gait's own ellipse), divided by the stance share. A stride
/// across is never counted as faster than the straight walk at <see cref="CadLocomotionRig.MaxWalkSpeed"/>: strides are walked at
/// load along the two axes only, and the diagonals a turn takes did not hold on the ellipse alone.</summary>
public static class CadTurnPace
{
    /// <summary>The cycle rate asked, as a share of <see cref="CadLocomotionRig.MaxCycleRate"/>: above 1 the planted feet slip.
    /// <paramref name="speed"/> = forward (+z), units a second; <paramref name="yawRate"/> = radians a second about +y (positive
    /// turns to the left), about the model's origin. The pose is the rest one.</summary>
    public static float Demand(CadPose pose, CadLocomotionRig rig, float speed, float yawRate)
    {
        float most = 0;
        foreach (var leg in rig.Legs)
        {
            var at = Vector3.Transform(leg.FootRest, pose.Root);
            float x = yawRate * at.Z, z = speed - yawRate * at.X, going = MathF.Sqrt(x * x + z * z);
            if (going <= 0) continue;
            // the ellipse of the leg's strides, as CadGait.HalfStride
            float floor = CadGait.MinHalfStrideShare * leg.LinkLength;
            float ex = x / (going * MathF.Max(leg.HalfStrideX, floor)), ez = z / (going * MathF.Max(leg.HalfStrideZ, floor));
            most = MathF.Max(most, going * MathF.Sqrt(ex * ex + ez * ez) * rig.Duty / 2);
            if (rig.MaxWalkSpeed > 0) most = MathF.Max(most, going / rig.MaxWalkSpeed * rig.MaxCycleRate);
        }
        return rig.MaxCycleRate > 0 ? most / rig.MaxCycleRate : 0;
    }
}
