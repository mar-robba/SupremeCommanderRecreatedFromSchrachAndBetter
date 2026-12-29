using Rts.Client.Rendering.Cad;

namespace Rts.Client.Rendering;

/// <summary>A blueprint's jointed CAD model: its number in the pool, and the maths of its poses.</summary>
public sealed record JointedModel(int Number, CadMesh Mesh);

/// <summary>
/// Which blueprints of a game are drawn with a jointed CAD model (the shape <c>cad:NAME</c>, its own or by a swap, while <see cref="UnitRenderer.CadOn"/>): each is
/// one more model of the pool, whose bones are its <see cref="CadSkeleton"/>'s; under the blueprint's own number stays the stand-in for all that is not built and solid. A model is made
/// when it is first asked for. The switch and the swaps change in a running game (<see cref="Sync"/>); a model that is out of use stays on the card.
/// </summary>
public sealed class JointedModels
{
    readonly MeshPool _pool;
    readonly string[] _shapes; // by blueprint, as its models were made
    readonly JointedModel?[] _of;
    readonly bool[] _asked;
    readonly Dictionary<(int, string), JointedModel?> _made = [];
    readonly List<JointedModel> _numbered = [];
    int _swaps = UnitModels.SwapVersion;
    bool _on = UnitRenderer.CadOn;

    public JointedModels(MeshPool pool)
    {
        _pool = pool;
        _shapes = [.. pool.Blueprints.All.Select(UnitModels.ShapeOf)];
        (_of, _asked) = (new JointedModel?[_shapes.Length], new bool[_shapes.Length]);
    }

    /// <summary>Another number after every change of the switch or a swap: also in a pause the lists are then made anew.</summary>
    public int Changes { get; private set; }

    /// <summary>Null: it has none, or its files cannot be read, or the switch is off.</summary>
    public JointedModel? Of(int blueprint)
    {
        if (_asked[blueprint]) return _of[blueprint];
        _asked[blueprint] = true;
        string shape = _shapes[blueprint];
        if (!_on || !UnitModels.IsCadShape(shape, out _)) return _of[blueprint] = null;
        if (!_made.TryGetValue((blueprint, shape), out JointedModel? model))
        {
            if (UnitModels.KeptJointed(_pool.Blueprints[blueprint]) is { } mesh) (_, model) = Numbering(blueprint, mesh);
            _made[(blueprint, shape)] = model;
        }
        return _of[blueprint] = model;
    }

    /// <summary>For tests: from now on <paramref name="blueprint"/> is drawn with <paramref name="cad"/>, whatever its shape says; a model made in a test has no name to load it by.</summary>
    /// <returns>What went to the card.</returns>
    public ModelMesh Give(int blueprint, CadMesh cad)
    {
        var (mesh, model) = Numbering(blueprint, cad);
        (_of[blueprint], _asked[blueprint]) = (model, true);
        return mesh;
    }

    (ModelMesh, JointedModel) Numbering(int blueprint, CadMesh cad)
    {
        ModelMesh mesh = ModelMesh.Jointed(_pool.Blueprints[blueprint], cad);
        var model = new JointedModel(_pool.AddJointed(mesh), cad);
        _numbered.Add(model);
        return (mesh, model);
    }

    /// <summary>By its number in the pool, also when its blueprint has another by now: the lists of a tick live on for some frames.</summary>
    public JointedModel Numbered(int number) => _numbered[number - _pool.FirstJointed];

    /// <summary>At session start, so that the first sight of such a unit does not hitch; not for the many test units of <c>--cad-test all</c>.</summary>
    public void Preload()
    {
        bool tests = _pool.Blueprints.All.Count(CadTestUnits.Is) <= CadTestUnits.PreloadMax;
        for (int i = 0; i < _shapes.Length; i++)
            if (tests || !CadTestUnits.Is(_pool.Blueprints[i])) Of(i);
    }

    /// <summary>Once a frame, before passes: after a change of the switch or of a swap the blueprints it touches get their models anew.</summary>
    public void Sync()
    {
        bool switched = _on != UnitRenderer.CadOn;
        if (!switched && _swaps == UnitModels.SwapVersion) return;
        (_on, _swaps) = (UnitRenderer.CadOn, UnitModels.SwapVersion);
        Changes++;
        for (int i = 0; i < _shapes.Length; i++)
        {
            string shape = UnitModels.ShapeOf(_pool.Blueprints[i]);
            if (shape == _shapes[i] && !(switched && UnitModels.IsCadShape(shape, out _))) continue;
            (_shapes[i], _asked[i]) = (shape, false);
            _pool.Remake(i);
        }
    }
}
