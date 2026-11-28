using System.Numerics;

namespace Rts.Client.Rendering;

/// <summary>(V5) A part marked while a model is built: the faces added since vertex <see cref="V0"/> up to
/// <see cref="V1"/> move as one rigid piece driven by <see cref="Channel"/> about <see cref="Pivot"/> (model space of the
/// builder). A leg (<see cref="RigChannel.Leg"/>) is two marks: the upper bone (hip <see cref="Pivot"/> → <see cref="Knee"/>)
/// and the lower bone (name ending in <c>.lower</c>, knee → <see cref="Foot"/> on the ground).</summary>
public readonly record struct PartMark(string Name, int V0, int V1, RigChannel Channel, Vector3 Pivot, float Amount,
                                       Vector3 Knee = default, Vector3 Foot = default);

public sealed partial class MeshBuilder
{
    /// <summary>(V5) Parts marked on this builder (null = none); split off by <c>UnitModels.Rig</c>.</summary>
    public List<PartMark>? Parts;

    /// <summary>(V5) Marks the faces added since vertex <paramref name="v0"/> (<see cref="VertexCount"/> before them)
    /// as a part (docs/architecture/rendering.md "Unit parts and animation": the part-name contract).</summary>
    public void Part(string name, int v0, RigChannel channel, Vector3 pivot, float amount = 0, Vector3 knee = default, Vector3 foot = default)
    {
        if (_pos.Count > v0) (Parts ??= new()).Add(new PartMark(name, v0, _pos.Count, channel, pivot, amount, knee, foot));
    }

    /// <summary>(V5) Moves the triangles whose vertices all lie in [<paramref name="v0"/>, <paramref name="v1"/>) into a new
    /// builder (vertices re-based, every attribute and the baked AO kept); the vertices stay here unreferenced.</summary>
    public MeshBuilder SplitOff(int v0, int v1)
    {
        var p = new MeshBuilder();
        for (int i = v0; i < v1; i++)
        {
            p._pos.Add(_pos[i]); p._nrm.Add(_nrm[i]); p._col.Add(_col[i]);
            p._uv.Add(_uv[i]); p._sk.Add(_sk[i]); p._edge.Add(_edge[i]);
        }
        p._hasSkin = _hasSkin;
        p._aoBaked = true;
        int w = 0;
        for (int t = 0; t + 2 < _idx.Count; t += 3)
        {
            ushort a = _idx[t], b = _idx[t + 1], c = _idx[t + 2];
            if (a >= v0 && a < v1 && b >= v0 && b < v1 && c >= v0 && c < v1)
            {
                p._idx.Add((ushort)(a - v0)); p._idx.Add((ushort)(b - v0)); p._idx.Add((ushort)(c - v0));
            }
            else { _idx[w++] = a; _idx[w++] = b; _idx[w++] = c; }
        }
        _idx.RemoveRange(w, _idx.Count - w);
        return p;
    }
}
