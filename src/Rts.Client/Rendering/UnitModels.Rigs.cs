using System.Numerics;

namespace Rts.Client.Rendering;

/// <summary>(V5) One moving part of a unit model (docs/architecture/rendering.md "Unit parts and animation").</summary>
public sealed class UnitPart
{
    /// <summary>Contract name (rendering.md "Contracts of this area"): <c>barrel0</c>, <c>leg_l0</c>, <c>rotor0</c>, ...
    /// A part of the turret mesh is drawn once per turret pivot n (its weapon = n).</summary>
    public required string Name;
    public required InstancedMesh Mesh;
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

public static partial class UnitModels
{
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
        if (b.Parts != null) { SplitParts(b, false, parts); model.BodyNear = new InstancedMesh(b.Upload()); }
        if (t?.Parts != null) { SplitParts(t, true, parts); model.TurretNear = new InstancedMesh(t.Upload()); }
        NameLegs(parts, model);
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
            var mesh = new InstancedMesh(piece.Upload(), wide: mk.Channel == RigChannel.Tread);
            if (mk.Channel == RigChannel.Leg && mk.Name.EndsWith(".lower") && leg != null) { leg.Lower = mesh; leg = null; continue; }
            var p = new UnitPart { Name = mk.Name, Mesh = mesh, OnTurret = onTurret, Channel = mk.Channel, Pivot = mk.Pivot, Amount = mk.Amount };
            if (mk.Channel == RigChannel.Leg)
            {
                p.Knee = mk.Knee; p.Foot = mk.Foot;
                p.UpperLen = Vector3.Distance(mk.Pivot, mk.Knee);
                p.LowerLen = Vector3.Distance(mk.Knee, mk.Foot);
                var d = Vector3.Normalize(mk.Foot - mk.Pivot);
                var bend = mk.Knee - mk.Pivot - d * Vector3.Dot(mk.Knee - mk.Pivot, d);
                p.Bend = bend.LengthSquared() > 1e-6f * p.UpperLen * p.UpperLen ? Vector3.Normalize(bend) : Vector3.UnitZ; // straight leg: knee forward
                leg = p;
            }
            parts.Add(p);
        }
    }

    /// <summary>Legs get their contract names (<c>leg_l0</c> front-left ...) and gait shares: per side front to back,
    /// alternate legs half a cycle apart and the two sides opposite (a biped alternates, a spider walks in tetrapods).</summary>
    private static void NameLegs(List<UnitPart> parts, UnitModel model)
    {
        float reach = 0;
        int n = 0;
        foreach (int sd in (ReadOnlySpan<int>)[-1, 1])
        {
            var side = parts.Where(p => p.Channel == RigChannel.Leg && p.Lower != null && (p.Pivot.X < 0 ? -1 : 1) == sd)
                            .OrderByDescending(p => p.Foot.Z).ToList();
            for (int i = 0; i < side.Count; i++)
            {
                side[i].Name = (sd < 0 ? "leg_r" : "leg_l") + i; // model +X = the unit's left (forward +Z, up +Y)
                side[i].Amount = ((i + (sd > 0 ? 1 : 0)) % 2) * 0.5f;
                reach += side[i].UpperLen + side[i].LowerLen;
                model.FootSpan = MathF.Max(model.FootSpan, new Vector2(side[i].Foot.X, side[i].Foot.Z).Length());
                n++;
            }
        }
        parts.RemoveAll(p => p.Channel == RigChannel.Leg && p.Lower == null);
        if (n > 0) model.LegCycle = 0.9f * reach / n;
    }
}
