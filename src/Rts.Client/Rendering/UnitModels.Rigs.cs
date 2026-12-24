using System.Numerics;

namespace Rts.Client.Rendering;

/// <summary>(V5) One moving part of a unit model (docs/architecture/rendering.md "Unit parts and animation").</summary>
public sealed class UnitPart
{
    /// <summary>Contract name (rendering.md "Contracts of this area"): <c>barrel0</c>, <c>leg_l0</c>, <c>rotor0</c>, ...
    /// A part of the turret mesh is drawn once per turret pivot n (its weapon = n).</summary>
    public required string Name;
    /// <summary>gl's own; a part of <see cref="UnitModels.RigOf"/> has none.</summary>
    public InstancedMesh Mesh = null!;
    /// <summary>(R5) Its bone in the vertices of a <see cref="ModelMesh"/>; a leg's lower half has the next one. On a turret: of the first pivot, each other
    /// pivot's are <see cref="ModelRig.PerPivot"/> further.</summary>
    public int Bone;
    /// <summary>A leg that has its lower half.</summary>
    public bool TwoBones;
    /// <summary>(R5) How many it has: of a leg that stretches each end of each half is one, and the triangles between the two follow.</summary>
    public int Bones => Channel == RigChannel.Reach ? 4 : TwoBones ? 2 : 1;
    /// <summary>The lower bone of a leg (knee → foot); null for every other part.</summary>
    public InstancedMesh? Lower;
    /// <summary>Child of the turret (turret space, per pivot) instead of the body.</summary>
    public bool OnTurret;
    public RigChannel Channel;
    /// <summary>Pivot in the parent's model space (a leg: the hip).</summary>
    public Vector3 Pivot;
    /// <summary>Recoil distance (Pitch / Recoil), turn speed rad/s (Spin), cycle share 0..1 (Leg).</summary>
    public float Amount;
    /// <summary>Legs: rest knee, rest foot on the ground (model space), bone lengths and the knee's bend direction.</summary>
    public Vector3 Knee, Foot, Bend;
    public float UpperLen, LowerLen;
}

/// <summary>(R5) The moving parts of a model without a mesh: what <see cref="UnitBones"/> moves.</summary>
/// <param name="Bones">How many rows a unit of this model needs.</param>
/// <param name="Pivots">How many turrets it has, each with its own <paramref name="PerPivot"/> rows behind those of the body.</param>
/// <param name="Slack">How far a part gets out of the model as it was built, at most.</param>
public sealed record ModelRig(UnitPart[] Parts, float LegCycle, float FootSpan, int Bones, int Pivots, int PerPivot, float Slack)
{
    /// <summary>The size of a ship that walks ashore on its legs (<see cref="RigChannel.Reach"/>); zero: it is none.</summary>
    public Vector3 Ship { get; init; }
}

public static partial class UnitModels
{
    /// <summary>(R5) The parts marked on the builders of a model, and the bone of every vertex of the two (of a turret: at its first pivot). Null: nothing moves.</summary>
    /// <param name="still">Legs and treads never move.</param>
    /// <param name="ship">As <see cref="ModelRig.Ship"/>.</param>
    public static (ModelRig Rig, ushort[] Body, ushort[] Turret)? RigOf(ModelBuilders made, bool still, Vector3 ship = default)
    {
        int next = (int)ShaderData.UnitVertex.FirstMoving;
        var parts = new List<UnitPart>();
        ushort[] body = Bones(made.Body, false), turret = made.Turret == null ? [] : Bones(made.Turret, true);
        if (parts.Count == 0) return null;
        var (span, cycle) = NameLegs(parts);
        int perPivot = parts.Where(p => p.OnTurret).Sum(p => p.Bones), onBody = next - perPivot - (int)ShaderData.UnitVertex.FirstMoving;
        float slack = parts.Max(p => p.Channel switch
        {
            RigChannel.Leg => 0.25f * cycle + 0.6f * p.Pivot.Y, // a step, and ground that falls away
            RigChannel.Reach => ship.X + ship.Y + 0.25f * ship.Z, // from the hull's side out and down to the ground
            RigChannel.Pitch => made.Muzzles.Length == 0 ? 0 : 0.8f * made.Muzzles.Max(m => Vector3.Distance(m.Tip, p.Pivot)),
            RigChannel.Work or RigChannel.Pump or RigChannel.Recoil => MathF.Abs(p.Amount),
            _ => 0,
        });
        return (new ModelRig([.. parts], cycle, span, onBody + perPivot * made.Pivots.Length, made.Pivots.Length, perPivot, slack) { Ship = ship }, body, turret);

        ushort[] Bones(MeshBuilder of, bool onTurret)
        {
            var bones = new ushort[of.VertexCount];
            Array.Fill(bones, (ushort)(onTurret ? ShaderData.UnitVertex.TurretBone : 0));
            UnitPart? leg = null;
            foreach (PartMark mark in of.Parts ?? [])
            {
                bool reaches = ship != default && mark.Channel == RigChannel.Leg;
                if (still && !reaches && (mark.Channel is RigChannel.Leg or RigChannel.Tread)) continue;
                if (mark.Channel == RigChannel.Leg && mark.Name.EndsWith(".lower"))
                {
                    if (leg != null) leg.TwoBones = Take(mark) > 0;
                    leg = null;
                    continue;
                }
                UnitPart part = PartOf(mark, onTurret);
                if (reaches) part.Channel = RigChannel.Reach;
                part.Bone = Take(mark);
                parts.Add(part);
                if (mark.Channel == RigChannel.Leg) leg = part;
            }
            return bones;

            int Take(PartMark mark)
            {
                for (int v = mark.V0; v < mark.V1; v++) // as SplitOff: what two marks name belongs to the first
                    if (bones[v] < ShaderData.UnitVertex.FirstMoving) bones[v] = (ushort)(next + (AtItsEnd(of.Positions[v]) ? 1 : 0));
                int first = next;
                next += ship != default && mark.Channel == RigChannel.Leg ? 2 : 1;
                return first;

                bool AtItsEnd(Vector3 at)
                {
                    if (ship == default || mark.Channel != RigChannel.Leg) return false;
                    var (from, end) = mark.Name.EndsWith(".lower") ? (mark.Knee, mark.Foot) : (mark.Pivot, mark.Knee);
                    return Vector3.DistanceSquared(at, end) < Vector3.DistanceSquared(at, from);
                }
            }
        }
    }

    /// <summary>(V5) Splits the marked parts (<see cref="MeshBuilder.Part"/>) off the builders after the full meshes are
    /// uploaded: <see cref="UnitModel.BodyNear"/> / <see cref="UnitModel.TurretNear"/> = the rest, the parts their own
    /// meshes. The AO was baked on the whole mesh, so the near and far looks match. No mark = no rig (unchanged).</summary>
    private static void Rig(UnitModel model, MeshBuilder b, MeshBuilder? t)
    {
        if (model.Structure || model.Naval) // legs and treads of a structure or a ship never move: they stay in the body
        {
            b.Parts?.RemoveAll(mk => mk.Channel is RigChannel.Leg or RigChannel.Tread);
            if (b.Parts?.Count == 0) b.Parts = null;
        }
        if (b.Parts == null && t?.Parts == null) return;
        var parts = new List<UnitPart>();
        if (b.Parts != null) { SplitParts(b, false, parts); model.BodyNear = new InstancedMesh(b.Build()); }
        if (t?.Parts != null) { SplitParts(t, true, parts); model.TurretNear = new InstancedMesh(t.Build()); }
        parts.RemoveAll(p => p.Channel == RigChannel.Leg && !p.TwoBones);
        (model.FootSpan, model.LegCycle) = NameLegs(parts);
        model.Parts = parts.ToArray();
    }

    /// <summary>Marks a two-bone leg: upper bone = vertices [<paramref name="u0"/>, <paramref name="l0"/>), lower bone =
    /// [<paramref name="l0"/>, VertexCount) or, when <paramref name="lower0"/> ≥ 0, [<paramref name="lower0"/>, <paramref name="u0"/>)
    /// (a leg built foot first). <paramref name="foot"/> = the ground contact at rest.</summary>
    private static void MarkLeg(MeshBuilder b, int u0, int l0, Vector3 hip, Vector3 knee, Vector3 foot, int lower0 = -1)
    {
        b.Parts ??= new();
        int end = b.VertexCount;
        b.Parts.Add(new PartMark("leg", u0, l0, RigChannel.Leg, hip, 0, knee, foot));
        b.Parts.Add(lower0 >= 0 ? new PartMark("leg.lower", lower0, u0, RigChannel.Leg, hip, 0, knee, foot)
                                : new PartMark("leg.lower", l0, end, RigChannel.Leg, hip, 0, knee, foot));
    }

    /// <summary>(V5) Two crossed rotor blades of <paramref name="span"/> centred on <paramref name="hub"/> (just above a
    /// duct's top), marked as the Spin part <c>rotor&lt;n&gt;</c> (n = rotors of this model so far) turning at
    /// <paramref name="speed"/> rad/s (the sign = the direction).</summary>
    private static void Rotor(MeshBuilder b, Vector3 hub, float span, float thick, float speed)
    {
        int r0 = b.VertexCount, n = 0;
        if (b.Parts != null) foreach (var mk in b.Parts) if (mk.Name.StartsWith("rotor")) n++;
        b.Box(hub, new Vector3(span, thick, 0.15f * span), HullDark);
        b.Box(hub, new Vector3(0.15f * span, thick, span), HullDark);
        b.Part("rotor" + n, r0, RigChannel.Spin, hub, speed);
    }

    /// <summary>(V5) Family rule of factories and mass extractors: marks the faces added since <paramref name="v0"/> as
    /// the part <c>&lt;prefix&gt;&lt;n&gt;</c> (n = parts of that prefix so far) on <paramref name="channel"/>: factory
    /// <c>arm</c> (Work: slides ±amount along z while building), <c>light</c> (Blink: flashes while building), extractor
    /// <c>piston</c> (Pump: lifts by up to amount while running; the pivot's bearing sets the phase).</summary>
    private static void FamilyPart(MeshBuilder b, string prefix, int v0, RigChannel channel, Vector3 pivot, float amount = 0)
    {
        int n = 0;
        if (b.Parts != null) foreach (var mk in b.Parts) if (mk.Name.StartsWith(prefix)) n++;
        b.Part(prefix + n, v0, channel, pivot, amount);
    }

    /// <summary>(V5) Marks the track faces added since <paramref name="t0"/> as the tread part <c>tread_r</c> (side
    /// <paramref name="sd"/> &lt; 0) or <c>tread_l</c>: pivot = (centre x, half the track height = the split between the
    /// upper and lower runs, 0); the shader scrolls the track's detail texture by the distance travelled.</summary>
    private static void Tread(MeshBuilder b, int t0, int sd, float x, float th) =>
        b.Part(sd < 0 ? "tread_r" : "tread_l", t0, RigChannel.Tread, new Vector3(x, th / 2, 0));

    private static void SplitParts(MeshBuilder src, bool onTurret, List<UnitPart> parts)
    {
        UnitPart? leg = null;
        foreach (var mk in src.Parts!)
        {
            var piece = src.SplitOff(mk.V0, mk.V1);
            if (piece.TriangleCount == 0) continue;
            var mesh = new InstancedMesh(piece.Build(), wide: mk.Channel == RigChannel.Tread);
            if (mk.Channel == RigChannel.Leg && mk.Name.EndsWith(".lower") && leg != null) { (leg.Lower, leg.TwoBones) = (mesh, true); leg = null; continue; }
            var p = PartOf(mk, onTurret);
            p.Mesh = mesh;
            if (mk.Channel == RigChannel.Leg) leg = p;
            parts.Add(p);
        }
    }

    private static UnitPart PartOf(in PartMark mk, bool onTurret)
    {
        var p = new UnitPart { Name = mk.Name, OnTurret = onTurret, Channel = mk.Channel, Pivot = mk.Pivot, Amount = mk.Amount };
        if (mk.Channel != RigChannel.Leg) return p;
        p.Knee = mk.Knee; p.Foot = mk.Foot;
        p.UpperLen = Vector3.Distance(mk.Pivot, mk.Knee);
        p.LowerLen = Vector3.Distance(mk.Knee, mk.Foot);
        var d = Vector3.Normalize(mk.Foot - mk.Pivot);
        var bend = mk.Knee - mk.Pivot - d * Vector3.Dot(mk.Knee - mk.Pivot, d);
        p.Bend = bend.LengthSquared() > 1e-6f * p.UpperLen * p.UpperLen ? Vector3.Normalize(bend) : Vector3.UnitZ; // straight leg: knee forward
        return p;
    }

    /// <summary>Legs get their contract names (<c>leg_l0</c> front-left ...) and gait shares: per side front to back,
    /// alternate legs half a cycle apart and the two sides opposite (a biped alternates, a spider walks in tetrapods).</summary>
    private static (float FootSpan, float LegCycle) NameLegs(List<UnitPart> parts)
    {
        float reach = 0, span = 0;
        int n = 0;
        foreach (int sd in (ReadOnlySpan<int>)[-1, 1])
        {
            var side = parts.Where(p => p.Channel == RigChannel.Leg && p.TwoBones && (p.Pivot.X < 0 ? -1 : 1) == sd)
                            .OrderByDescending(p => p.Foot.Z).ToList();
            for (int i = 0; i < side.Count; i++)
            {
                side[i].Name = (sd < 0 ? "leg_r" : "leg_l") + i; // model +X = the unit's left (forward +Z, up +Y)
                side[i].Amount = ((i + (sd > 0 ? 1 : 0)) % 2) * 0.5f;
                reach += side[i].UpperLen + side[i].LowerLen;
                span = MathF.Max(span, new Vector2(side[i].Foot.X, side[i].Foot.Z).Length());
                n++;
            }
        }
        return (span, n > 0 ? 0.9f * reach / n : 0);
    }
}
