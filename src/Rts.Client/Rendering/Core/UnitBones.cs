using System.Numerics;
using Rts.Client.ShaderData;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Map;
using Rts.Sim.Snapshot;
using Rts.Sim.World;

namespace Rts.Client.Rendering;

/// <summary>What moves the parts of one unit in one frame, beside where it stands.</summary>
/// <param name="Slot">Only shifts what repeats, so that units do not move in step.</param>
/// <param name="Travelled">Map units on its way: the step of its legs.</param>
/// <param name="Ahead">Map units ahead, less those back.</param>
/// <param name="Turned">Radians to the right, less those to the left: with <paramref name="Ahead"/> how far each tread ran.</param>
/// <param name="Walk">0 to 1: how much of a whole step its legs make.</param>
/// <param name="Works">A factory that builds.</param>
/// <param name="Runs">An extractor that is not paused.</param>
public readonly record struct PartsMotion(int Slot, float Time, float Travelled, float Walk, bool Works, bool Runs, float Ahead = 0, float Turned = 0);

/// <summary>
/// (R5) The moving parts of the units near the camera (V5's rigs, the rules of <see cref="UnitRig"/>): a unit in view that has any is drawn from a row of
/// the frame (<see cref="FrameUnits"/>) with a run of <see cref="BoneRow"/>, one a part, instead of from its row of the tick. The model is the same one,
/// so nothing jumps where that begins. <see cref="Begin"/> once a frame; <see cref="UnitSelection"/> then asks for the units it draws (<see cref="Take"/>).
/// </summary>
public sealed partial class UnitBones(MeshPool pool, FrameUnits frame, Terrain? terrain)
{
    /// <summary>Per slot: how far this unit came since it was first seen near.</summary>
    struct Way { public int Gen; public Vector3 At; public float Heading, Length, Ahead, Turned; }

    BoneRow[] _rows = new BoneRow[256];
    Way[] _ways = [];
    PoseTable? _poses;
    SimSnapshot? _before, _now;
    float _part, _time;

    public int Count { get; private set; }
    public ReadOnlySpan<BoneRow> Rows => _rows.AsSpan(0, Count);

    /// <summary>Whether parts move this frame; false without <see cref="Begin"/>, or with <c>--anim off</c>.</summary>
    public bool On => Begun && UnitRenderer.AnimOn;
    public bool Begun => _poses != null;

    /// <param name="part">Of the tick, 0 to 1.</param>
    /// <param name="time">As <see cref="UnitPass.Draw"/> gets it.</param>
    public void Begin(PoseTable poses, SimSnapshot? before, SimSnapshot now, float part, float time)
    {
        BeginJointed(before, now, part);
        (_poses, _before, _now, _part, _time, Count) = (poses, before, now, part, time, 0);
    }

    /// <summary>The snapshots are not kept past the frame.</summary>
    public void End() => (_poses, _before, _now, _sameFrame) = (null, null, null, false);

    /// <summary>Writes the unit's row and bones; returns its entry for the list of visible units.</summary>
    /// <param name="number">Of the model in the pool: the blueprint's own, or its jointed one.</param>
    public uint Take(int slot, int number)
    {
        if (number >= pool.FirstJointed) return TakeJointed(slot, Joints.Numbered(number));
        ref readonly UnitView unit = ref _now!.At(slot);
        ref readonly ModelRow model = ref pool[unit.Bp];
        ModelRig rig = pool.RigOf(unit.Bp)!;
        UnitRow row = Placed(slot, model, rig);
        if (model.Turret == (uint)TurretMode.Spin) row.TurretYaw = _time * model.Spin + slot * 0.7f; // as Stand of units.glsl

        float walk = 0;
        bool known = _before != null && _before.TryGetUnit(slot, unit.Gen, out _);
        if ((rig.LegCycle > 0 || rig.Ship != default) && known)
        {
            Vector3 moved = unit.Pos - _before!.At(slot).Pos;
            MovementBlueprint how = pool.Blueprints[unit.Bp].Movement;
            walk = UnitRenderer.WalkAmplitude(new Vector2(moved.X, moved.Z).Length() / UnitRig.TickSeconds, how.MaxSpeed * how.LandSpeedFactor);
        }
        bool paused = (unit.Flags & UnitFlags.Paused) != 0;
        Way way = Travelled(slot, unit.Gen, row.Position, _poses!.HeadingAt(slot, _part));
        var motion = new PartsMotion(slot, _time, way.Length, walk, unit.WorkMode == BuilderMode.Build && unit.WorkProgress >= 0 && !paused, !paused, way.Ahead, way.Turned);

        while (_rows.Length < Count + rig.Bones) Array.Resize(ref _rows, _rows.Length * 2);
        Span<BoneRow> bones = _rows.AsSpan(Count, rig.Bones);
        Body(rig, row, motion, terrain, bones);
        int weapons = Math.Min(pool.Blueprints[unit.Bp].Weapons.Length, UnitStore.MaxWeapons);
        for (int pivot = 0; rig.PerPivot > 0 && pivot < rig.Pivots; pivot++)
        {
            float pitch = 0, since = float.PositiveInfinity;
            if (weapons > 0) (pitch, since) = Aim(slot, Math.Min(pivot, weapons - 1), known);
            Turret(rig, pivot, motion, pitch, since, bones);
        }

        ref UnitRow drawn = ref frame.Add(unit.Bp, unit.Army, row.Position, row.Rotation, scale: row.Scale);
        (drawn.TurretYaw, drawn.TurretPitch, drawn.Damage, drawn.Built, drawn.Tint) = (row.TurretYaw, row.TurretPitch, row.Damage, row.Built, row.Tint);
        drawn.Bones = (uint)Count | (uint)rig.Bones << 22;
        Count += rig.Bones;
        return UnitEntry.FrameRow | (uint)(frame.Count - 1);
    }

    /// <summary>Where a unit near the camera stands in this frame, with what the shader adds to a row of the tick.</summary>
    UnitRow Placed(int slot, in ModelRow model, ModelRig? rig)
    {
        UnitRow row = _poses!.At(slot, _part);
        bool onFeet = rig is { LegCycle: > 0 } && (PoseKind)model.Kind is PoseKind.Ground or PoseKind.Hover && StandOnFeet(rig, terrain, _poses.HeadingAt(slot, _part), ref row);
        return onFeet ? row : SpecialUnits.Moving(row, model, _time, slot);
    }

    (float Pitch, float Since) Aim(int slot, int weapon, bool known)
    {
        WeaponView aims = _now!.WeaponOf(_now.SlotToView[slot], weapon);
        return (known ? UnitRig.LerpAngle(_before!.WeaponOf(_before.SlotToView[slot], weapon).Pitch, aims.Pitch, _part) : aims.Pitch,
            UnitRig.SinceShot(aims.ShotTick, _before != null ? _before.Tick + _part : _now.Tick));
    }

    /// <summary>The mouth of a barrel in the pose of this frame, where a shot, its flash, its light and a beam begin. Worked out when one asks; only
    /// <see cref="Begin"/> must have been called. Where nothing of it <see cref="Moves"/>, on the turret as it was built.</summary>
    /// <param name="barrel">Taken modulo the turret's barrels.</param>
    /// <returns>False: no such unit or no barrels, or this weapon does not aim where the turret points (the shot then starts where the sim says).</returns>
    public bool TryMuzzle(UnitHandle of, int weapon, int barrel, Vector3 camera, out Vector3 tip)
    {
        tip = default;
        int slot = of.Index;
        if (_poses == null || of.Generation == 0 || !_now!.TryGetUnit(slot, of.Generation, out UnitView unit)) return false;
        if (JointedOf(unit) is { } jointed) return TryJointedMuzzle(slot, unit, jointed, weapon, barrel, out tip);
        ref readonly ModelRow model = ref pool[unit.Bp];
        var (muzzles, pivots) = pool.MuzzlesOf(unit.Bp);
        int weapons = Math.Min(pool.Blueprints[unit.Bp].Weapons.Length, UnitStore.MaxWeapons);
        if (muzzles is not { Length: > 0 } || weapons == 0 || pivots == 0 || model.Turret != (uint)TurretMode.Weapon) return false;
        weapon = Math.Clamp(weapon, 0, weapons - 1);
        if (MathF.Abs(DMath.AngleDiff(_now.WeaponOf(_now.SlotToView[slot], weapon).Yaw, unit.TurretHeading)) > UnitRenderer.MuzzleYawTolerance) return false;

        UnitRow row = Placed(slot, model, null);
        MuzzleTip muzzle = muzzles[(barrel % muzzles.Length + muzzles.Length) % muzzles.Length];
        int pivot = Math.Min(weapon, pivots - 1);
        Vector3 onTurret = muzzle.Tip;
        Vector4 sphere = UnitSelection.Around(model, _poses.Before[slot], _poses.Now[slot]); // the distance that the lists take
        if (Moves(unit.Bp, Vector3.DistanceSquared(new(sphere.X, sphere.Y, sphere.Z), camera)))
        {
            ModelRig rig = pool.RigOf(unit.Bp)!;
            row = Placed(slot, model, rig);
            bool known = _before != null && _before.TryGetUnit(slot, unit.Gen, out _);
            var (pitch, since) = Aim(slot, Math.Min(pivot, weapons - 1), known);
            onTurret = OnBarrel(rig, muzzle, pitch, since);
        }
        Vector4 at = model.Pivots[pivot];
        tip = row.Placed(new(at.X, at.Y, at.Z)) + Vector3.TransformNormal(onTurret * row.Scale, PoseRules.Turret(PoseRules.Body(row.Position, row.Rotation), row.TurretYaw));
        return true;
    }

    /// <summary>From its pivot, where its barrel has it: raised, and back after a shot.</summary>
    public static Vector3 OnBarrel(ModelRig rig, in MuzzleTip muzzle, float pitch, float since)
    {
        foreach (UnitPart part in rig.Parts)
        {
            if (!part.OnTurret || part.Pivot != muzzle.Pivot || part.Channel is not (RigChannel.Pitch or RigChannel.Recoil)) continue;
            BoneRow bone = Slid(part, part.Channel == RigChannel.Pitch ? Raised(pitch) : Quaternion.Identity, since);
            return bone.Position + Vector3.Transform(muzzle.Tip, bone.Rotation);
        }
        return muzzle.Tip;
    }

    static Quaternion Raised(float pitch) => Quaternion.CreateFromAxisAngle(Vector3.UnitX, -pitch);

    Way Travelled(int slot, int gen, Vector3 at, float heading)
    {
        if (slot >= _ways.Length) Array.Resize(ref _ways, Math.Max(slot + 1, _ways.Length * 2));
        ref Way way = ref _ways[slot];
        if (way.Gen != gen) way = new Way { Gen = gen, At = at, Heading = heading };
        var moved = new Vector2(at.X - way.At.X, at.Z - way.At.Z);
        if (moved.Length() < 8) // a jump (teleport, back from far) does not spin the legs
        {
            way.Length += moved.Length();
            way.Ahead += moved.X * MathF.Cos(heading) + moved.Y * MathF.Sin(heading);
            way.Turned += DMath.AngleDiff(way.Heading, heading);
        }
        (way.At, way.Heading) = (at, heading);
        return way;
    }

    /// <summary>A walker stands on the plane under its feet (<see cref="UnitRig.GroundPlane"/>), not on the bump under its middle; the feet reach the rest.</summary>
    /// <returns>False: it stands as its row says.</returns>
    public static bool StandOnFeet(ModelRig rig, Terrain? terrain, float heading, ref UnitRow row)
    {
        if (terrain == null || rig.FootSpan < 0.8f || row.Position.Y < terrain.WaterLevel) return false;
        Footing feet = Footing.Mine;
        feet.Terrain = terrain;
        var (height, normal) = UnitRig.GroundPlane(feet.Height, row.Position.X, row.Position.Z, rig.FootSpan);
        feet.Terrain = null;
        row.Position.Y += height - terrain.GetHeight(row.Position.X, row.Position.Z);
        row.Rotation = PoseRules.Rotation(heading, PoseRules.Lean(normal));
        return true;
    }

    /// <summary>The ground as <see cref="UnitRig"/> asks for it: one object a thread, filled before a question. A closure at the call would allocate for each unit in each frame.</summary>
    sealed class Footing
    {
        [ThreadStatic] static Footing? _mine;
        public static Footing Mine => _mine ??= new();

        public readonly Func<float, float, float> Height, UnderFoot;
        public Terrain? Terrain; // not kept past the question
        public UnitRow Row;
        public float Hip;

        Footing() => (Height, UnderFoot) = ((x, z) => Terrain!.GetHeight(x, z), Under);

        float Under(float x, float z)
        {
            if (Terrain == null) return 0;
            Vector3 at = Row.Placed(new(x, 0, z)), up = Vector3.Transform(Vector3.UnitY, Row.Rotation);
            return UnitRig.FootGround((Terrain.GetHeight(at.X, at.Z) - at.Y) / MathF.Max(0.3f, up.Y), Hip);
        }
    }

    /// <summary>The bones that hang on the body, in the model's space.</summary>
    public static void Body(ModelRig rig, UnitRow row, in PartsMotion motion, Terrain? terrain, Span<BoneRow> bones)
    {
        foreach (UnitPart part in rig.Parts)
        {
            if (part.OnTurret) continue;
            ref BoneRow bone = ref bones[part.Bone - (int)UnitVertex.FirstMoving];
            bone = BoneRow.Rest;
            float phase = UnitRig.PartPhase(part.Pivot);
            switch (part.Channel)
            {
                case RigChannel.Leg when part.TwoBones:
                    float cycle = MathF.Max(0.05f, rig.LegCycle), hip = part.Pivot.Y;
                    Footing feet = Footing.Mine;
                    (feet.Terrain, feet.Row, feet.Hip) = (terrain, row, hip);
                    Vector3 foot = UnitRig.Foot(part.Foot, Vector3.UnitZ, 0.5f * cycle, 0.35f * hip, motion.Walk, UnitRig.GaitPhase(motion.Travelled, cycle, part.Amount), feet.UnderFoot);
                    feet.Terrain = null;
                    Vector3 knee = UnitRig.Knee(part.Pivot, ref foot, part.UpperLen, part.LowerLen, part.Bend);
                    bone = Between(part.Pivot, part.Knee, part.Pivot, knee);
                    bones[part.Bone + 1 - (int)UnitVertex.FirstMoving] = Between(part.Knee, part.Foot, knee, foot);
                    break;
                case RigChannel.Reach:
                    Reach(rig, part, row, motion, terrain, bones[(part.Bone - (int)UnitVertex.FirstMoving)..]);
                    break;
                case RigChannel.Spin:
                    bone = Spun(part, motion);
                    break;
                case RigChannel.Tread: // +X is its left: the outer one runs further, and on the spot the two run against each other
                    bone.Rotation.W = UnitRig.TreadPhase(motion.Ahead + motion.Turned * part.Pivot.X);
                    break;
                case RigChannel.Work:
                    bone.Position.Z = UnitRig.WorkSlide(motion.Time, part.Amount, motion.Slot, motion.Works);
                    break;
                case RigChannel.Blink: // a light that is off is not there
                    bone.Scale = UnitRig.LightOn(motion.Time, motion.Slot, phase, motion.Works) ? 1 : 0;
                    break;
                case RigChannel.Pump:
                    bone.Position.Y = UnitRig.PumpLift(motion.Time, part.Amount, motion.Slot, phase, motion.Runs);
                    break;
            }
        }
    }

    /// <summary>A leg of a ship that walks ashore: the ends of its two limbs, folded as built (at sea) or where <see cref="UnitRenderer.WalkingShipLeg"/> says.</summary>
    static void Reach(ModelRig rig, UnitPart part, in UnitRow row, in PartsMotion motion, Terrain? terrain, Span<BoneRow> bones)
    {
        Vector3 knee = part.Knee, foot = part.Foot, size = rig.Ship;
        float down = terrain == null ? 0 : UnitRenderer.WalkingShipLegsDown(row.Position.Y, terrain.GetHeight(row.Position.X, row.Position.Z), size.Y);
        if (down > 0)
        {
            Vector3 ahead = Vector3.Transform(Vector3.UnitZ, row.Rotation);
            var stands = UnitRenderer.WalkingShipLeg(row.Position, MathF.Atan2(ahead.Z, ahead.X), row.Placed(part.Pivot), size, MathF.Sign(part.Pivot.X), part.Pivot.Z / size.Z,
                motion.Walk, UnitRenderer.WalkingShipPhase(motion.Time, motion.Slot), terrain!);
            (knee, foot) = (Vector3.Lerp(knee, row.InModel(stands.Knee), down), Vector3.Lerp(foot, row.InModel(stands.Foot), down));
        }
        Quaternion upper = UnitRig.FromTo(Vector3.Normalize(part.Knee - part.Pivot), Vector3.Normalize(knee - part.Pivot)),
            lower = UnitRig.FromTo(Vector3.Normalize(part.Foot - part.Knee), Vector3.Normalize(foot - knee));
        (bones[0], bones[1], bones[2], bones[3]) = (Onto(part.Pivot, part.Pivot, upper), Onto(part.Knee, knee, upper), Onto(part.Knee, knee, lower), Onto(part.Foot, foot, lower));
    }

    /// <summary>The bones that hang on the turret at one pivot, from that pivot.</summary>
    /// <param name="since">Seconds since its weapon's last shot.</param>
    public static void Turret(ModelRig rig, int pivot, in PartsMotion motion, float pitch, float since, Span<BoneRow> bones)
    {
        foreach (UnitPart part in rig.Parts)
        {
            if (!part.OnTurret) continue;
            bones[part.Bone + pivot * rig.PerPivot - (int)UnitVertex.FirstMoving] = part.Channel switch
            {
                RigChannel.Pitch => Slid(part, Raised(pitch), since),
                RigChannel.Recoil => Slid(part, Quaternion.Identity, since),
                RigChannel.Spin => Spun(part, motion),
                _ => BoneRow.Rest,
            };
        }
    }

    /// <summary>Back along its own barrel, then up.</summary>
    static BoneRow Slid(UnitPart part, Quaternion up, float since) =>
        BoneRow.About(part.Pivot, up, Vector3.Transform(new Vector3(0, 0, -UnitRig.Recoil(since, part.Amount)), up));

    static BoneRow Spun(UnitPart part, in PartsMotion motion) =>
        BoneRow.About(part.Pivot, Quaternion.CreateFromAxisAngle(Vector3.UnitY, UnitRig.Spin(motion.Time, part.Amount, motion.Slot)));

    /// <summary><see cref="UnitRig.Bone"/> as a row.</summary>
    static BoneRow Between(Vector3 from, Vector3 end, Vector3 to, Vector3 newEnd)
    {
        return Onto(from, to, UnitRig.FromTo(Vector3.Normalize(end - from), Vector3.Normalize(newEnd - to)));
    }

    static BoneRow Onto(Vector3 from, Vector3 to, Quaternion turn) => new() { Rotation = turn, Position = to - Vector3.Transform(from, turn), Scale = 1 };
}
