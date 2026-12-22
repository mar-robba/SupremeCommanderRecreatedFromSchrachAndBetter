using System.Numerics;

namespace Rts.Client.Rendering.Cad;

/// <summary>(Track C, C4) A thruster of a unit as drawn this frame: the centre of its emitter and the way it blows (world), its
/// radius in game units, the unit's speed as a share of its top speed (0..1).</summary>
public readonly record struct CadJet(Vector3 Pos, Vector3 Down, float Radius, float Speed);

/// <summary>(Track C, C4) The thrusters of a CAD model: the pieces of the manifest's <c>effects.thrusters</c>, moved with their
/// joints. <see cref="Record"/> runs while the unit is being added, like <see cref="CadMuzzles"/>. One per
/// <see cref="CadMesh"/>. Pure.</summary>
public sealed class CadJetSet
{
    private readonly (Vector3 Mid, Vector3 Down, float Radius, int Node)[] _jets;

    public int Count => _jets.Length;

    public CadJetSet(CadPose pose)
    {
        var a = pose.Asset;
        var list = new List<(Vector3, Vector3, float, int)>();
        foreach (var (effect, glob) in a.Manifest.Effects)
        {
            if (effect != "thrusters") continue;
            foreach (var p in a.Glb.Pieces)
            {
                if (!CadManifest.GlobMatch(glob, p.Path)) continue;
                Vector3 lo = new(float.MaxValue), hi = new(float.MinValue);
                foreach (var v in p.Positions) { lo = Vector3.Min(lo, v); hi = Vector3.Max(hi, v); }
                // the emitter is a disc, thin along its own z: its normal, on the side that looks down
                var n = Vector3.Normalize(Vector3.TransformNormal(Vector3.UnitZ, p.Local));
                if (n.Z > 0) n = -n;
                var mid = Vector3.Transform((lo + hi) / 2, p.Local) * 1000f;
                list.Add((CadFrame.PointMm(mid, pose.Scale), CadFrame.Axis(n), (hi.X - lo.X) / 2 * pose.Scale, a.NodeOfPiece[p.Index]));
            }
        }
        _jets = list.ToArray();
    }

    public void Record(ReadOnlySpan<Matrix4x4> world, in Matrix4x4 unit, float speed, List<CadJet> into)
    {
        foreach (var j in _jets)
            into.Add(new CadJet(Vector3.Transform(Vector3.Transform(j.Mid, world[j.Node]), unit),
                Vector3.TransformNormal(Vector3.TransformNormal(j.Down, world[j.Node]), unit), j.Radius, Math.Clamp(speed, 0f, 1f)));
    }
}
