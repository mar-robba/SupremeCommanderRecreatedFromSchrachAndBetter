using System.Runtime.CompilerServices;
using Rts.Client.ShaderData;
using Rts.Gpu;
using Rts.Sim.Data;

namespace Rts.Client.Rendering;

/// <summary>
/// The models of all blueprints on the card: one buffer of vertices, one of their skins, one of indices, and a table of <see cref="ModelRow"/> with the
/// blueprint's number. A model comes in at its first use, or before (<see cref="Fill"/>), and stays; there is no copy of it in memory. When a buffer is
/// full it becomes twice as large by a copy on the card, and its handle changes: ask for the handles after the last model of the frame.
/// </summary>
public sealed class MeshPool : IDisposable
{
    /// <summary>24 MB. All 356 models with both levels are 788,285 vertices and 1,240,926 indices, 36 MB; a battle uses a part of them.</summary>
    public const int StartVertices = 512 << 10, StartIndices = 768 << 10;

    readonly GpuDevice _device;
    readonly BlueprintDb _blueprints;
    readonly ModelRow[] _rows;
    readonly ModelRig?[] _rigs;
    readonly (MuzzleTip[] OfOne, int Turrets)[] _muzzles;
    readonly UnitBlueprint[] _extra;
    long _vertexRoom, _indexRoom;

    /// <param name="extra">Models that no blueprint of the game has (<see cref="UnitGallery"/>): their numbers begin at <see cref="FirstExtra"/>.</param>
    public MeshPool(GpuDevice device, BlueprintDb blueprints, int vertices = StartVertices, int indices = StartIndices, UnitBlueprint[]? extra = null)
    {
        (_device, _blueprints, _vertexRoom, _indexRoom, _extra) = (device, blueprints, vertices, indices, extra ?? []);
        _rows = new ModelRow[FirstExtra + _extra.Length];
        (_rigs, _muzzles) = (new ModelRig?[_rows.Length], new (MuzzleTip[], int)[_rows.Length]);
        Vertices = device.CreateBuffer("units", "model vertices", _vertexRoom * Unsafe.SizeOf<UnitVertex>());
        Skins = device.CreateBuffer("units", "model skins", _vertexRoom * Unsafe.SizeOf<SkinVertex>());
        Indices = device.CreateBuffer("units", "model indices", _indexRoom * sizeof(uint));
        Models = device.CreateBuffer("units", "models", (long)_rows.Length * Unsafe.SizeOf<ModelRow>());
        device.Upload<ModelRow>(Models, 0, _rows);
    }

    public BlueprintDb Blueprints => _blueprints;

    /// <summary>How many models there can be: one a blueprint under its number, then <see cref="Drone"/> and <see cref="Rubble"/>, then the extra ones.</summary>
    public int Count => _rows.Length;

    /// <summary>The model of the Kennel's drones, which have no blueprint.</summary>
    public int Drone => _blueprints.Count;

    /// <summary>The model of a wreck that is of no blueprint.</summary>
    public int Rubble => RubbleOf(_blueprints);

    public int FirstExtra => CountOf(_blueprints);

    /// <summary><see cref="Rubble"/> and <see cref="Count"/> (without extra ones) for who has no pool.</summary>
    public static int RubbleOf(BlueprintDb blueprints) => blueprints.Count + 1;
    public static int CountOf(BlueprintDb blueprints) => blueprints.Count + 2;

    ModelMesh Make(int model) => model == Drone ? ModelMesh.OfDrone() : model == Rubble ? ModelMesh.Rubble() : ModelMesh.Of(model >= FirstExtra ? _extra[model - FirstExtra] : _blueprints[model]);

    public BufferHandle Vertices { get; private set; }
    public BufferHandle Skins { get; private set; }
    public BufferHandle Indices { get; private set; }

    /// <summary>Its rows are zero where the model is not here yet.</summary>
    public BufferHandle Models { get; }

    public long UsedVertices { get; private set; }
    public long UsedIndices { get; private set; }

    public bool Has(int model) => _rows[model].LevelCount != 0;

    /// <summary>The row of a model; one that is not here yet is made now, on this thread (the largest take several frames: <see cref="Fill"/>).</summary>
    public ref readonly ModelRow this[int model]
    {
        get
        {
            if (!Has(model)) Place(model, Make(model));
            return ref _rows[model];
        }
    }

    /// <summary>The moving parts of a model that is here; null: none.</summary>
    public ModelRig? RigOf(int model) => _rigs[model];
    /// <summary>As <see cref="ModelMesh.Muzzles"/>; none before the model is here.</summary>
    public (MuzzleTip[]? OfOne, int Turrets) MuzzlesOf(int model) => _muzzles[model];

    /// <summary>While a game loads: makes the models that are not here yet, on all threads, and places them in the order asked.</summary>
    public void Fill(IEnumerable<int> models)
    {
        int[] missing = models.Distinct().Where(m => !Has(m)).ToArray();
        foreach (var (model, mesh) in missing.AsParallel().AsOrdered().Select(m => (m, Make(m)))) Place(model, mesh);
    }

    /// <summary>The models of some factions, those that a game between them can show.</summary>
    public static IEnumerable<int> Of(BlueprintDb blueprints, IReadOnlyCollection<string> factions) =>
        Enumerable.Range(0, blueprints.Count).Where(i => factions.Contains(blueprints[i].Faction));

    void Place(int model, ModelMesh mesh)
    {
        if (UsedVertices + mesh.Vertices.Length > _vertexRoom)
        {
            long room = Room(_vertexRoom, UsedVertices + mesh.Vertices.Length);
            Vertices = Grown(Vertices, "model vertices", UsedVertices, room, Unsafe.SizeOf<UnitVertex>());
            Skins = Grown(Skins, "model skins", UsedVertices, room, Unsafe.SizeOf<SkinVertex>());
            _vertexRoom = room;
        }
        if (UsedIndices + mesh.Indices.Length > _indexRoom)
        {
            long room = Room(_indexRoom, UsedIndices + mesh.Indices.Length);
            Indices = Grown(Indices, "model indices", UsedIndices, room, sizeof(uint));
            _indexRoom = room;
        }
        _device.Upload(Vertices, UsedVertices * Unsafe.SizeOf<UnitVertex>(), mesh.Vertices);
        _device.Upload(Skins, UsedVertices * Unsafe.SizeOf<SkinVertex>(), mesh.Skins);
        _device.Upload(Indices, UsedIndices * sizeof(uint), mesh.Indices);
        ModelRow row = mesh.Row;
        for (int i = 0; i < row.LevelCount; i++)
        {
            row.Levels[i].FirstVertex += (uint)UsedVertices;
            row.Levels[i].FirstIndex += (uint)UsedIndices;
        }
        _device.Upload<ModelRow>(Models, (long)model * Unsafe.SizeOf<ModelRow>(), [row]);
        _rows[model] = row;
        (_rigs[model], _muzzles[model]) = (mesh.Rig, mesh.Muzzles);
        UsedVertices += mesh.Vertices.Length;
        UsedIndices += mesh.Indices.Length;
    }

    static long Room(long now, long needed)
    {
        while (now < needed) now *= 2;
        return now;
    }

    BufferHandle Grown(BufferHandle full, string name, long used, long room, int stride)
    {
        BufferHandle larger = _device.CreateBuffer("units", name, room * stride);
        if (used > 0) _device.Copy(full, larger, used * stride);
        _device.Destroy(full);
        return larger;
    }

    public void Dispose()
    {
        foreach (BufferHandle buffer in (BufferHandle[])[Vertices, Skins, Indices, Models]) _device.Destroy(buffer);
    }
}
