using System.Numerics;
using Rts.Client.Rendering.Cad;
using Rts.Client.ShaderData;
using Rts.Sim.Snapshot;
using Rts.Sim.World;

namespace Rts.Client.Rendering;

/// <summary>
/// The units drawn with a jointed CAD model (<see cref="JointedModels"/>): the pose of <see cref="CadAnimator"/> as bones, the nodes of <see cref="CadSkeleton"/>, at every distance. A unit is posed
/// once a frame, by whoever asks first: its thrusters, a shot that leaves its barrel, or the list that draws it. So all three see one pose.
/// </summary>
public sealed partial class UnitBones
{
    struct Posed { public int Gen, Frame, FirstBone, FirstTip; }

    Posed[] _posed = [];
    BoneRow[] _nodes = new BoneRow[256];
    int _nodeCount, _frame;
    bool _sameFrame;
    readonly List<CadTip> _tips = [];
    readonly List<CadJet> _jets = [];

    public JointedModels Joints { get; } = new(pool);
    Func<float, float, float>? _ground;

    /// <summary>The joint values of the units on screen; the sandbox asks it for clips.</summary>
    public CadAnimator Animator { get; } = new();

    /// <summary>As <see cref="UnitRenderer.LastShot"/>.</summary>
    public Func<int, int, int, int, CadShot>? LastShot { get; set; }

    /// <summary><see cref="UnitSelection.LookOf"/>; null: every unit is built and solid.</summary>
    public Func<UnitView, UnitLook>? LookOf { get; set; }

    /// <summary>Whether a unit on its finest level is drawn from bones: one question for the lists that draw it and for the shots that leave its barrels.
    /// A jointed model always is, and a ship ashore stands on its legs as far as they can be seen; the others near the camera.</summary>
    /// <param name="number">Of the model in the pool.</param>
    /// <param name="squared">The distance from the camera, times itself.</param>
    public bool Moves(int number, float squared) => Begun && (number >= pool.FirstJointed
        || UnitRenderer.AnimOn && pool.RigOf(number) is { } rig && (rig.Ship != default || squared <= UnitRenderer.AnimNearDistance * UnitRenderer.AnimNearDistance));

    /// <summary><see cref="SpecialUnits"/> begins a second time in the same frame: the poses stay.</summary>
    void BeginJointed(SimSnapshot? before, SimSnapshot now, float part)
    {
        if (_sameFrame && ReferenceEquals(now, _now) && part == _part) return;
        _sameFrame = true;
        _frame++;
        _nodeCount = 0;
        _tips.Clear();
        _jets.Clear();
        (UnitRenderer.CadUnits, UnitRenderer.CadTriangles) = (0, 0);
        Joints.Sync();
        (Animator.Held, Animator.Forced) = (CadDebug.Pose, CadDebug.Clip);
        Animator.BeginFrame(before == null ? now.Tick : before.Tick + (double)(now.Tick - before.Tick) * part); // at a high game speed the two are several ticks apart
        CadDebug.BeginFrame();
    }

    /// <summary>A node's matrix is a turn and a shift (<see cref="CadPose"/>): all of it goes into a row of bones.</summary>
    public static BoneRow Bone(in Matrix4x4 node) => new() { Rotation = Quaternion.CreateFromRotationMatrix(node), Position = node.Translation, Scale = 1 };

    Posed Pose(int slot, JointedModel model)
    {
        if (slot >= _posed.Length) Array.Resize(ref _posed, Math.Max(slot + 1, _posed.Length * 2));
        ref Posed posed = ref _posed[slot];
        int k = _now!.SlotToView[slot], gen = _now.Units[k].Gen;
        if (posed.Frame == _frame && posed.Gen == gen) return posed;
        posed = new Posed { Gen = gen, Frame = _frame, FirstBone = _nodeCount, FirstTip = _tips.Count };

        UnitRow row = Placed(slot, pool[model.Number], null);
        Matrix4x4 stands = Matrix4x4.CreateScale(row.Scale) * Matrix4x4.CreateFromQuaternion(row.Rotation) * Matrix4x4.CreateTranslation(row.Position);
        CadMesh mesh = model.Mesh;
        var signals = GameSignals.Of(_before, _now, k, _before == null ? _now.Tick : _before.Tick + _part, pool.Blueprints, stands, LastShot);
        Animator.Ground = (PoseKind)pool[model.Number].Kind == PoseKind.Ground ? _ground ??= terrain == null ? null : terrain.GetHeight : null; // (G3) feet and spine
        CadUnitState state = Animator.Animate(mesh.Pose, slot, gen, signals, mesh.World);
        mesh.Muzzles.Record(mesh.World, stands, _tips);
        mesh.Jets.Record(mesh.World, signals, _jets);
        if (CadDebug.Joints) CadDebug.Record(mesh.Pose, state.Values, mesh.World, stands);
        int[] bones = mesh.Asset.Skeleton.NodeOfBone;
        while (_nodes.Length < _nodeCount + bones.Length) Array.Resize(ref _nodes, _nodes.Length * 2);
        foreach (int node in bones) _nodes[_nodeCount++] = Bone(mesh.World[node]);
        return posed;
    }

    uint TakeJointed(int slot, JointedModel model)
    {
        Posed posed = Pose(slot, model);
        int bones = model.Mesh.Asset.Skeleton.Bones;
        while (_rows.Length < Count + bones) Array.Resize(ref _rows, _rows.Length * 2);
        _nodes.AsSpan(posed.FirstBone, bones).CopyTo(_rows.AsSpan(Count));
        ref readonly UnitView unit = ref _now!.At(slot);
        UnitRow row = Placed(slot, pool[model.Number], null);
        ref UnitRow drawn = ref frame.Add(model.Number, unit.Army, row.Position, row.Rotation, scale: row.Scale);
        (drawn.Damage, drawn.Tint, drawn.Bones) = (row.Damage, row.Tint, (uint)Count | (uint)bones << 22);
        Count += bones;
        UnitRenderer.CadUnits++;
        UnitRenderer.CadTriangles += model.Mesh.Triangles;
        return UnitEntry.FrameRow | (uint)(frame.Count - 1);
    }

    /// <summary>Null: this unit is not drawn with its jointed model.</summary>
    JointedModel? JointedOf(in UnitView unit) => Joints.Of(unit.Bp) is { } model && (LookOf == null || LookOf(unit) == UnitLook.Cad) ? model : null;

    /// <summary>The units of the tick that have thrusters, as sim slots: filled by <see cref="UnitSelection.Update"/>.</summary>
    internal List<int> Hovering { get; } = [];

    /// <summary>The thrusters of the units in the picture, in the pose of this frame.</summary>
    public List<CadJet> JetsIn(FrameView view)
    {
        foreach (int slot in Hovering)
        {
            if (!Begun || _now!.SlotToView[slot] < 0) continue; // the list may be of the tick before
            ref readonly UnitView unit = ref _now.At(slot);
            if (JointedOf(unit) is { Mesh.Jets.Count: > 0 } model && view.SphereVisible(unit.Pos, 2 * pool[model.Number].Radius)) Pose(slot, model);
        }
        return _jets;
    }

    /// <summary>Each weapon's own joints, never the unit's turret heading.</summary>
    bool TryJointedMuzzle(int slot, in UnitView unit, JointedModel model, int weapon, int barrel, out Vector3 tip)
    {
        Posed posed = Pose(slot, model);
        weapon = Math.Clamp(weapon, 0, Math.Clamp(pool.Blueprints[unit.Bp].Weapons.Length, 1, UnitStore.MaxWeapons) - 1);
        return model.Mesh.Muzzles.Find(_tips, posed.FirstTip, weapon, barrel, _now!.WeaponOf(_now.SlotToView[slot], weapon).Yaw, UnitRenderer.MuzzleYawTolerance, out tip);
    }
}
