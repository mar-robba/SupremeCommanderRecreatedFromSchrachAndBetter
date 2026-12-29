using System.Numerics;

namespace Rts.Client.Rendering.Cad;

/// <summary>
/// (Track C, C4) The aim solver (rendering.md "CAD models"): the joint value that turns a joint toward a world
/// direction. A value is an angle from "straight ahead" of the joint's parent (model +Z at rest) about the joint's axis, in
/// degrees; the sheet's rest is one of these values, so it is never subtracted (the launcher, modelled 8° up, rests at
/// 8). The parent's matrix is this frame's, the unit's tilt included: stacked joints and slopes need nothing else. Pure.
/// </summary>
public static class CadAim
{
    private const float Deg = 180f / MathF.PI;

    /// <summary>The world direction of a weapon's yaw and pitch (radians, the sim's: yaw from +x toward +z).</summary>
    public static Vector3 Direction(float yaw, float pitch)
    {
        float c = MathF.Cos(pitch);
        return new Vector3(MathF.Cos(yaw) * c, MathF.Sin(pitch), MathF.Sin(yaw) * c);
    }

    /// <summary>A world direction in the frame of a parent whose matrices are <paramref name="parent"/> (model frame) and
    /// <paramref name="unit"/> (both rigid, row vectors: the inverse is the dot product with the rows).</summary>
    public static Vector3 ToParent(Vector3 world, in Matrix4x4 parent, in Matrix4x4 unit) => Unrotate(Unrotate(world, unit), parent);

    private static Vector3 Unrotate(Vector3 d, in Matrix4x4 m) => new(
        d.X * m.M11 + d.Y * m.M12 + d.Z * m.M13,
        d.X * m.M21 + d.Y * m.M22 + d.Z * m.M23,
        d.X * m.M31 + d.Y * m.M32 + d.Z * m.M33);

    /// <summary>The value of a yaw joint: the signed angle about <paramref name="axis"/> from ahead to the direction's
    /// projection, −180..180. NaN = the direction lies on the axis (any value is right: keep the one drawn).</summary>
    public static float Yaw(Vector3 axis, Vector3 dir)
    {
        var ahead = Ahead(axis);
        float s = Vector3.Dot(axis, Vector3.Cross(ahead, dir)), c = Vector3.Dot(ahead, dir);
        return s * s + c * c < 1e-6f ? float.NaN : MathF.Atan2(s, c) * Deg;
    }

    /// <summary>The value of a pitch joint: the direction's elevation over the plane of the axis and ahead, −90..90. Not the
    /// projection the yaw takes: while the mount below still turns toward its target, that one would raise the barrel to
    /// the vertical and over; the two agree once the mount points at it.</summary>
    public static float Pitch(Vector3 axis, Vector3 dir)
    {
        float up = Vector3.Dot(dir, Vector3.Cross(axis, Ahead(axis)));
        return MathF.Asin(Math.Clamp(up, -1f, 1f)) * Deg;
    }

    /// <summary>Model +Z made square to the axis (it is, for every joint of a level mount).</summary>
    private static Vector3 Ahead(Vector3 axis)
    {
        var z = Vector3.UnitZ - axis * axis.Z;
        return z.LengthSquared() > 1e-6f ? Vector3.Normalize(z) : Vector3.UnitY;
    }
}

/// <summary>What a driver asks of its joint this frame. <paramref name="Value"/> is inside the joint's limits.</summary>
/// <param name="Rate">Degrees (mm) per second of the way to it after a change of source, or while <paramref name="Held"/>.</param>
/// <param name="Held">The value wanted is outside the limits: the joint waits at one of them and goes there at its rate.</param>
/// <param name="Source">1 = the rule's first driver, 2 = its fallback, 3 = rest (no driver applies), 4 = a closed hatch.</param>
public readonly record struct CadTarget(float Value, float Rate, bool Held, byte Source);

/// <summary>
/// (Track C, C4) The drivers of a CAD model's manifest, by pose node (rendering.md "CAD models"; the grammar:
/// <see cref="CadManifest.Driver"/>). <see cref="Target"/> evaluates a rule: the first driver while it applies (a weapon
/// driver without a fallback always does, with one while its weapon is engaged), else the fallback, else rest; a weapon
/// (aim channel) the signals lack never applies. <see cref="Step"/> is layer L1: the way of a joint to its target. Pure, no
/// allocation per call; one per <see cref="CadPose"/>.
/// </summary>
public sealed class CadDrivers
{
    public const float YawRate = 90, PitchRate = 60, ScanRate = 40, OtherRate = 60;

    /// <summary>Node index → its rule, null = no driver: the joint stays at rest.</summary>
    public readonly CadDriverRule?[] Rules;
    /// <summary>(L2) Node index → the recoil or sway driver whose motion is added to the joint, null = none.</summary>
    public readonly CadDriver?[] Added;
    private readonly int[] _barrels = new int[Rts.Sim.World.UnitStore.MaxWeapons];
    private readonly CadNode[] _nodes;
    private readonly Vector3[] _axes;
    private readonly Dictionary<string, CadClip> _clips = new(StringComparer.Ordinal);

    public CadDrivers(CadAsset a, Vector3[] axes)
    {
        _nodes = a.Nodes;
        _axes = axes;
        Rules = new CadDriverRule?[a.Nodes.Length];
        Added = new CadDriver?[a.Nodes.Length];
        foreach (var (joint, rule) in a.Manifest.Drivers)
        {
            Rules[a.NodeIndex(joint)] = rule;
            if (rule.Primary.Kind is CadDriverKind.WeaponRecoil or CadDriverKind.Sway) Added[a.NodeIndex(joint)] = rule.Primary;
            if (rule.Primary.Kind == CadDriverKind.WeaponRecoil && _barrels[rule.Primary.Weapon] == 0)
                _barrels[rule.Primary.Weapon] = CadMarkers.OfWeapon(a, rule.Primary.Weapon).Sum(m => m.PointsMm.Length);
            foreach (var d in new[] { rule.Primary, rule.Fallback })
                if (d is { Kind: CadDriverKind.Clip } && CadClip.Of(a, d.Clip) is { } clip) _clips[d.Clip] = clip;
        }
    }

    /// <summary>The node of the nearest joint, from <paramref name="node"/> down to the hull, that weapon
    /// <paramref name="weapon"/>'s own yaw turns; −1 = none (a launcher fixed on its mount).</summary>
    public int YawNodeOf(int node, int weapon)
    {
        for (int n = node; n > 0; n = _nodes[n].Parent)
            if (Rules[n] is { } r && (Turns(r.Primary, weapon) || Turns(r.Fallback, weapon))) return n;
        return -1;
    }

    /// <summary>L2: what the recoil or the sway of joint <paramref name="n"/> (it has an <see cref="Added"/> driver) adds this frame, mm or
    /// degrees. A recoil slides from rest by <see cref="RecoilTravel"/>.</summary>
    /// <param name="at">The joint's pivot in the world; <paramref name="arm"/> = <see cref="CadMotion.SwayArm"/> in game units.</param>
    public float Add(int n, ref CadJointMotion m, in MotionSignals s, Vector3 at, in Matrix4x4 parent, float arm, double tick)
    {
        var d = Added[n]!;
        if (d.Kind == CadDriverKind.Sway) return CadMotion.Sway(ref m, at, _axes[n], parent, s.Unit, arm, d.A, tick * UnitRig.TickSeconds);
        if ((uint)d.Weapon >= (uint)s.Aims.Length) return 0;
        var shot = s.Aims[d.Weapon].Shot;
        float travel = RecoilTravel(_nodes[n]);
        return MathF.CopySign(CadMotion.Recoil(ref m, CadMotion.Uses(shot, d.Barrel, _barrels[d.Weapon]), shot.Tick, tick, MathF.Abs(travel)), travel);
    }

    /// <summary>How far a recoil joint kicks from rest, signed: to the limit that leaves it the longer way (a sheet may draw its
    /// slide's axis forwards, with the travel below rest, or backwards, with it above).</summary>
    public static float RecoilTravel(CadNode node) =>
        node.Max - node.Rest >= node.Rest - node.Min ? node.Max - node.Rest : node.Min - node.Rest;

    /// <summary>The heading (degrees about model up, from model +Z) node <paramref name="node"/> is modelled at: the rests of
    /// the vertical joints from it down to the hull. A turret on a spine curved at rest does not have "ahead" along +Z.</summary>
    public float RestHeading(int node)
    {
        float h = 0;
        for (int n = node; n > 0; n = _nodes[n].Parent)
            if (_nodes[n].Kind == CadJointKind.Rotation && MathF.Abs(_axes[n].Y) > 0.9f) h += MathF.Sign(_axes[n].Y) * _nodes[n].Rest;
        return h;
    }

    /// <summary>The direction (model frame) a barrel on node <paramref name="node"/> is modelled along: the axis its barrels
    /// spin about, if it has one; else its <see cref="RestHeading"/>, raised by the rests of the pitch joints.</summary>
    public Vector3 ModelledBarrel(int node)
    {
        const float Rad = MathF.PI / 180;
        float yaw = RestHeading(node) * Rad, pitch = 0;
        var ahead = new Vector3(MathF.Sin(yaw), 0, MathF.Cos(yaw));
        for (int n = node; n > 0; n = _nodes[n].Parent)
        {
            if (Rules[n]?.Primary.Kind == CadDriverKind.Spin) return Vector3.Dot(_axes[n], ahead) < 0 ? -_axes[n] : _axes[n];
            if (Rules[n]?.Primary.Kind == CadDriverKind.WeaponPitch)
                pitch += MathF.Sign(Vector3.Cross(_axes[n], Vector3.UnitZ).Y) * _nodes[n].Rest * Rad;
        }
        return new Vector3(ahead.X * MathF.Cos(pitch), MathF.Sin(pitch), ahead.Z * MathF.Cos(pitch));
    }

    private static bool Turns(CadDriver? d, int weapon) => d is { Kind: CadDriverKind.WeaponYaw } && d.Weapon == weapon;

    /// <summary>The target of joint <paramref name="n"/> (it has a rule).</summary>
    /// <param name="driven">Its value before the additive layer and the clips.</param>
    /// <param name="parent">Its parent's matrix of this frame, model frame.</param>
    /// <param name="time">Seconds of game time; <paramref name="phase"/> = the unit's own share of a scan period, 0..1.</param>
    /// <param name="hatchOpen">The unit's hatch state (<see cref="CadMotion.Hatch"/>).</param>
    public CadTarget Target(int n, float driven, in MotionSignals s, in Matrix4x4 parent, double time, float phase, float dt, bool hatchOpen = false)
    {
        var weapons = s.Aims;
        var rule = Rules[n]!;
        var d = rule.Primary;
        byte source = 1;
        if (!Applies(d, weapons, rule.Fallback != null))
        {
            d = rule.Fallback;
            source = 2;
            if (d == null || !Applies(d, weapons, false)) return new CadTarget(_nodes[n].Rest, OtherRate, false, 3);
        }
        var node = _nodes[n];
        float v, rate = OtherRate;
        switch (d.Kind)
        {
            case CadDriverKind.WeaponYaw:
            case CadDriverKind.WeaponPitch:
            {
                ref readonly var w = ref weapons[d.Weapon];
                bool yaw = d.Kind == CadDriverKind.WeaponYaw;
                var dir = CadAim.ToParent(CadAim.Direction(w.Yaw, w.Pitch), parent, s.Unit);
                // a yaw value counts from the parent's ahead, which the parent may be modelled turned from +Z
                v = yaw ? CadAim.Yaw(_axes[n], dir) - MathF.Sign(_axes[n].Y) * RestHeading(node.Parent) : CadAim.Pitch(_axes[n], dir);
                if (float.IsNaN(v)) v = driven;
                rate = yaw ? YawRate : PitchRate;
                break;
            }
            case CadDriverKind.WeaponRaise: v = d.A; break;
            case CadDriverKind.Scan:
                v = node.Rest + d.B * (float)Math.Sin(2 * Math.PI * (time / d.A + d.C + phase));
                rate = ScanRate;
                break;
            case CadDriverKind.Spin: v = driven + d.A * dt; break;
            case CadDriverKind.Fixed: v = d.A; break;
            case CadDriverKind.Clip: v = ClipValue(d.Clip, n, time, node.Rest); break;
            case CadDriverKind.Hatch:
                v = hatchOpen ? d.A : node.Rest;
                if (!hatchOpen) source = 4; // another source: the lid travels both ways at its rate
                break;
            default: v = node.Rest; break; // rest; recoil and sway are L2: Add
        }
        float value = InLimits(node, v, out bool held);
        return new CadTarget(value, rate, held, source);
    }

    private static bool Applies(CadDriver d, ReadOnlySpan<AimChannel> weapons, bool whileEngaged) =>
        d.Kind switch
        {
            CadDriverKind.WeaponRaise => (uint)d.Weapon < (uint)weapons.Length && weapons[d.Weapon].Engaged,
            CadDriverKind.WeaponYaw or CadDriverKind.WeaponPitch => (uint)d.Weapon < (uint)weapons.Length && (!whileEngaged || weapons[d.Weapon].Engaged),
            _ => true,
        };

    private float ClipValue(string name, int n, double time, float rest)
    {
        if (!_clips.TryGetValue(name, out var clip)) return rest;
        int k = clip.TrackOf(n);
        return k < 0 ? rest : clip.Value(k, clip.TimeAt(time, loop: true));
    }

    /// <summary>A wanted value inside the joint's limits: an all-round joint wraps, another takes the turn nearest the
    /// middle of its limits and stops at the nearer end (<paramref name="held"/>).</summary>
    public static float InLimits(CadNode node, float v, out bool held)
    {
        held = false;
        if (node.Kind == CadJointKind.Rotation && !CadPose.Wraps(node))
        {
            float mid = (node.Min + node.Max) / 2;
            v -= 360f * MathF.Round((v - mid) / 360f);
        }
        float value = CadPose.Limit(node, v);
        held = !CadPose.Wraps(node) && MathF.Abs(value - v) > 1e-3f;
        return value;
    }

    /// <summary>L1: the joint's next value. It goes to its target at the target's rate, by the shorter arc, until it is
    /// there; from then on (<paramref name="locked"/>) it follows it exactly, however fast, as long as the source stays
    /// the same and the target is not held at a limit. A new target is a new source: <paramref name="source"/>.</summary>
    public static float Step(CadNode node, float driven, in CadTarget t, float dt, bool snap, ref byte source, ref bool locked)
    {
        if (source != t.Source) locked = false;
        source = t.Source;
        if (t.Held) locked = false;
        if (snap || locked) { locked = !t.Held; return t.Value; }
        float d = t.Value - driven;
        if (CadPose.Wraps(node)) d -= 360f * MathF.Round(d / 360f);
        float step = t.Rate * dt;
        if (MathF.Abs(d) <= step) { locked = !t.Held; return t.Value; }
        return CadPose.Limit(node, driven + MathF.CopySign(step, d));
    }
}
