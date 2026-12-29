using System.Numerics;
using Rts.Sim.Core;
using Rts.Sim.World;

namespace Rts.Client.Rendering.Cad;

/// <summary>(Track C, C4) A barrel tip of a unit as drawn this frame: its world position and the world yaw its joint
/// points at, NaN = its mount is not turned by the weapon (missiles leave a fixed launcher whatever the bearing).</summary>
public readonly record struct CadTip(Vector3 Pos, float Yaw);

/// <summary>
/// (Track C, C4) The muzzles of a CAD model (rendering.md "CAD models"): the manifest's markers w0..w3 in barrel order,
/// each moved by its node's matrix. <see cref="Record"/> runs while the unit is being added (the node matrices are scratch
/// shared by all units of a model); <see cref="Find"/> answers the effects later in the frame. One per
/// <see cref="CadMesh"/>. Pure.
/// </summary>
public sealed class CadMuzzles
{
    private readonly record struct Mouth(Vector3 Rest, int Node, bool Aims, Vector3 Barrel);
    private readonly Mouth[] _mouths;
    /// <summary>Weapon w's mouths are _start[w].._start[w + 1].</summary>
    private readonly int[] _start = new int[UnitStore.MaxWeapons + 1];

    public CadMuzzles(CadPose pose)
    {
        var all = new List<Mouth>();
        for (int w = 0; w < UnitStore.MaxWeapons; w++)
        {
            foreach (var m in CadMarkers.OfWeapon(pose.Asset, w))
                foreach (var p in m.PointsMm)
                    all.Add(new Mouth(CadFrame.PointMm(p, pose.Scale), m.Node, pose.Drivers.YawNodeOf(m.Node, w) >= 0, pose.Drivers.ModelledBarrel(m.Node)));
            _start[w + 1] = all.Count;
        }
        _mouths = all.ToArray();
    }

    /// <summary>The number of barrels of a weapon.</summary>
    public int Barrels(int weapon) => _start[weapon + 1] - _start[weapon];

    /// <summary>Appends every tip of a unit in its pose of this frame to <paramref name="tips"/>.</summary>
    public void Record(ReadOnlySpan<Matrix4x4> world, in Matrix4x4 unit, List<CadTip> tips)
    {
        foreach (var m in _mouths)
        {
            float yaw = float.NaN;
            if (m.Aims)
            {
                var d = Vector3.TransformNormal(Vector3.TransformNormal(m.Barrel, world[m.Node]), unit);
                yaw = MathF.Atan2(d.Z, d.X);
            }
            tips.Add(new CadTip(Vector3.Transform(Vector3.Transform(m.Rest, world[m.Node]), unit), yaw));
        }
    }

    /// <summary>The tip of a barrel (taken modulo the weapon's barrels), <paramref name="first"/> = where the unit's tips
    /// start in <paramref name="tips"/>. False = no marker, or that barrel's own joints point more than
    /// <paramref name="tolerance"/> radians away from the weapon's yaw (stopped at a limit, still turning).</summary>
    public bool Find(List<CadTip> tips, int first, int weapon, int barrel, float weaponYaw, float tolerance, out Vector3 pos)
    {
        pos = default;
        int n = (uint)weapon < UnitStore.MaxWeapons ? Barrels(weapon) : 0;
        if (n == 0) return false;
        var t = tips[first + _start[weapon] + ((barrel % n) + n) % n];
        if (MathF.Abs(DMath.AngleDiff(weaponYaw, t.Yaw)) > tolerance) return false; // NaN passes
        pos = t.Pos;
        return true;
    }
}
