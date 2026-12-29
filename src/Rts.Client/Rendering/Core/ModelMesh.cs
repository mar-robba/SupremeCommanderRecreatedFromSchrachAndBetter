using System.Numerics;
using System.Runtime.InteropServices;
using Rts.Client.Rendering.Materials;
using Rts.Client.ShaderData;
using Rts.Platform;
using Rts.Platform.Media;
using Rts.Sim.Data;

namespace Rts.Client.Rendering;

/// <summary>
/// A blueprint's model as the card wants it (<c>units.glsl</c>), before any card has it: its levels one after the other, in each the body and then the
/// turret once for every pivot. Made from the same builders as gl's meshes. Holds no card and shares nothing: any thread makes one.
/// </summary>
public sealed class ModelMesh
{
    /// <summary>(V13) Bodies in the tone of their faction's palette. gl draws them without, by an old order of two lines: false = as gl.</summary>
    public const bool ToneFirst = true;

    readonly List<UnitVertex> _vertices = [];
    readonly List<SkinVertex> _skins = [];
    readonly List<uint> _indices = [];

    /// <summary>Its levels count from the beginning of this mesh; the pool adds the place it gives them.</summary>
    public ModelRow Row;

    /// <summary>Its moving parts, bones of the finest level only; null: none.</summary>
    public ModelRig? Rig { get; private set; }

    /// <summary>The mouths of the barrels of one turret, from its pivot, and how many turrets there are.</summary>
    public (MuzzleTip[] OfOne, int Turrets) Muzzles { get; private set; } = ([], 0);

    public ReadOnlySpan<UnitVertex> Vertices => CollectionsMarshal.AsSpan(_vertices);
    public ReadOnlySpan<SkinVertex> Skins => CollectionsMarshal.AsSpan(_skins);
    public ReadOnlySpan<uint> Indices => CollectionsMarshal.AsSpan(_indices);

    ModelMesh() { }

    /// <summary>(TX1) The glTF materials of a textured CAD model; a corner of <see cref="Skins"/> names one by its place here + 1,
    /// which <see cref="MeshPool"/> turns into the number of its row.</summary>
    public readonly List<Cad.CadSurface> Surfaces = [];

    public static ModelMesh Of(UnitBlueprint blueprint)
    {
        var size = blueprint.Visual.Size;
        float longest = MathF.Max(MathF.Max(size.X, size.Y), MathF.Max(size.Z, 0.1f));
        var style = UnitMaterials.StyleOf(blueprint.Faction, UnitModels.DrawnShape(blueprint));
        UnitModels.ModelBuilders made;
        MeshData body;
        MeshData? turret;
        using (MeshBuilder.BeginAuto(style, longest))
        {
            made = UnitModels.Builders(blueprint);
            body = made.Body.Build(ToneFirst);
            turret = made.Turret?.Build(ToneFirst);
        }
        if (made.Pivots.Length > ModelRow.MaxPivots) throw new InvalidDataException($"{blueprint.Id}: {made.Pivots.Length} turrets, a model has room for {ModelRow.MaxPivots}");

        var mesh = new ModelMesh();
        ref ModelRow row = ref mesh.Row;
        row.MinY = made.MinY;
        row.MaxY = MathF.Max(made.MaxY, size.Y);
        row.Detail = UnitMaterials.DetailScale(longest);
        row.Style = (uint)style;
        row.Kind = (uint)PoseRules.KindOf(blueprint);
        row.Turret = (uint)made.Mode;
        row.Spin = made.Spin;
        for (int i = 0; i < made.Pivots.Length; i++) row.Pivots[i] = new Vector4(made.Pivots[i], 0);
        var moving = UnitModels.RigOf(made, still: blueprint.IsStructure || PoseRules.IsNaval(blueprint),
            ship: Rts.Sim.Naval.WalkingShips.IsWalkingShip(blueprint) ? size : default);
        (mesh.Rig, mesh.Muzzles) = (moving?.Rig, (made.Muzzles, made.Pivots.Length));
        mesh.Add(body, turret, made.Pivots, error: 0, moving?.Body, moving?.Turret);
        (row.Middle, row.Radius) = mesh.Sphere(made.Pivots);
        (row.Slack, row.TrackMiddle) = (mesh.Rig?.Slack ?? 0, mesh.Rig?.Parts.FirstOrDefault(p => p.Channel == RigChannel.Tread)?.Pivot.Y ?? 0);
        row.BoneCount = (uint)(mesh.Rig?.Bones ?? 0);

        // The far level only when it saves something (as gl). It switches where gl's does; R7 measures real errors.
        var (farBody, farTurret) = (Simplified(body), turret == null ? null : Simplified(turret));
        if (farTurret?.Triangles == 0) farTurret = turret;
        int far = farBody.Triangles + (farTurret?.Triangles ?? 0), full = body.Triangles + (turret?.Triangles ?? 0);
        if (farBody.Triangles > 0 && far <= full * UnitRenderer.LodMaxTriFraction) mesh.Add(farBody, farTurret, made.Pivots, made.Radius / UnitLod.PixelRadius);
        return mesh;
    }

    /// <summary>A blueprint's jointed CAD model: every corner has the number of its bone (<see cref="Cad.CadSkeleton"/>), the still hull too, whose matrix
    /// lifts the model off the ground. So it is drawn with its row of bones or not at all. No turret; (S3) one level, or those of the model's table.
    /// Empties <see cref="Cad.CadMesh.Kept"/> and <see cref="Cad.CadMesh.Coarse"/>.</summary>
    public static ModelMesh Jointed(UnitBlueprint blueprint, Cad.CadMesh cad)
    {
        var size = blueprint.Visual.Size;
        var mesh = new ModelMesh();
        void Chunks(List<Cad.CadChunkData> chunks, uint levelStart)
        {
            foreach (Cad.CadChunkData chunk in chunks)
            {
                MeshData part = chunk.Builder.Build();
                var bones = new ushort[part.Positions.Length];
                Array.Fill(bones, (ushort)(UnitVertex.FirstMoving + cad.BoneOfNode[chunk.Node]));
                int first = mesh._skins.Count;
                mesh.Add(part, -1, levelStart, bones);
                for (int i = 0; chunk.Surfaces != null && i < chunk.Surfaces.Length; i++)
                {
                    if (chunk.Surfaces[i] is not { } surface) continue;
                    int at = mesh.Surfaces.IndexOf(surface);
                    if (at < 0)
                    {
                        at = mesh.Surfaces.Count;
                        mesh.Surfaces.Add(surface);
                    }
                    mesh._skins[first + i] = SkinVertex.Textured(at + 1, chunk.Uvs![i]);
                }
            }
        }
        Chunks(cad.Kept, 0);
        cad.Kept = []; // a heavy model has them by the hundred megabytes
        ref ModelRow row = ref mesh.Row;
        row.Levels[0] = new LevelRow { IndexCount = (uint)mesh._indices.Count };
        row.LevelCount = 1;
        row.BoneCount = (uint)cad.NodeOfBone.Length;
        row.Detail = UnitMaterials.DetailScale(MathF.Max(MathF.Max(size.X, size.Y), MathF.Max(size.Z, 0.1f)));
        row.Style = (uint)UnitMaterials.StyleOf(blueprint.Faction, UnitModels.DrawnShape(blueprint));
        row.Kind = (uint)PoseRules.KindOf(blueprint);
        row.Clean = 1;
        (row.Middle, row.Radius) = mesh.Sphere([]);
        float up = cad.Pose.Root.Translation.Y;
        (row.MinY, row.MaxY) = (mesh._vertices.Min(v => v.Y) + up, mesh._vertices.Max(v => v.Y) + up);
        row.Middle.Y += up;
        row.Slack = MathF.Max(0, UnitModels.CadRadius(blueprint, UnitModels.ShapeOf(blueprint), row.Middle.Y, row.Middle.Y) - row.Radius);
        // (S3) The coarse levels last: sphere and heights above are the full model's, as without levels.
        foreach (Cad.CadMeshLevel coarse in cad.Coarse.Take(ModelRow.MaxLevels - 1))
        {
            var level = new LevelRow { FirstVertex = (uint)mesh._vertices.Count, FirstIndex = (uint)mesh._indices.Count, Error = coarse.Error };
            Chunks(coarse.Chunks, level.FirstVertex);
            level.IndexCount = (uint)mesh._indices.Count - level.FirstIndex;
            row.Levels[(int)row.LevelCount++] = level;
        }
        cad.Coarse = [];
        return mesh;
    }

    /// <summary>The wreck of no unit: a heap of plates, about 1 map unit around the origin.</summary>
    public static ModelMesh Rubble()
    {
        MeshBuilder heap = PropRenderer.RubbleShape();
        var (low, high, _) = heap.Bounds();
        var mesh = new ModelMesh();
        (mesh.Row.MinY, mesh.Row.MaxY, mesh.Row.Detail) = (low, high, 1);
        mesh.Add(heap.Build(), null, [], error: 0);
        (mesh.Row.Middle, mesh.Row.Radius) = mesh.Sphere([]);
        return mesh;
    }

    /// <summary>The drone of the Kennel, a machine of the UEF.</summary>
    public static ModelMesh OfDrone()
    {
        const float longest = 0.56f;
        var style = UnitMaterials.StyleOf("uef", "");
        MeshData body;
        using (MeshBuilder.BeginAuto(style, longest)) body = UnitModels.KennelDroneMesh().Build(ToneFirst);
        var mesh = new ModelMesh();
        ref ModelRow row = ref mesh.Row;
        (row.MinY, row.MaxY) = (body.Positions.Min(p => p.Y), body.Positions.Max(p => p.Y));
        (row.Detail, row.Style, row.Kind) = (UnitMaterials.DetailScale(longest), (uint)style, (uint)PoseKind.Structure);
        mesh.Add(body, null, [], error: 0);
        (row.Middle, row.Radius) = mesh.Sphere([]);
        return mesh;
    }

    static MeshData Simplified(MeshData mesh) => MeshLod.Simplify(mesh.Positions, mesh.Normals, mesh.Colours, mesh.Indices);

    void Add(MeshData body, MeshData? turret, Vector3[] pivots, float error, ushort[]? bodyBones = null, ushort[]? turretBones = null)
    {
        var level = new LevelRow { FirstVertex = (uint)_vertices.Count, FirstIndex = (uint)_indices.Count, Error = error };
        Add(body, -1, level.FirstVertex, bodyBones);
        for (int pivot = 0; turret != null && pivot < pivots.Length; pivot++) Add(turret, pivot, level.FirstVertex, turretBones);
        level.IndexCount = (uint)_indices.Count - level.FirstIndex;
        Row.Levels[(int)Row.LevelCount++] = level;
    }

    /// <param name="pivot">Of the turret; -1: the body.</param>
    void Add(MeshData mesh, int pivot, uint levelStart, ushort[]? bones)
    {
        uint further = (uint)(Math.Max(pivot, 0) * (Rig?.PerPivot ?? 0));
        uint first = (uint)_vertices.Count - levelStart;
        for (int i = 0; i < mesh.Positions.Length; i++)
        {
            Colour c = mesh.Colours![i];
            _vertices.Add(new UnitVertex
            {
                Position = mesh.Positions[i], Normal = UnitVertex.PackedNormal(mesh.Normals![i]), Color = (uint)(c.R | c.G << 8 | c.B << 16) | (uint)c.A << 24,
                BoneAndPivot = pivot < 0 ? bones?[i] ?? 0u : UnitVertex.OnTurret(pivot, bones != null && bones[i] >= UnitVertex.FirstMoving ? bones[i] + further : UnitVertex.TurretBone),
            });
            _skins.Add(Skin(mesh, i));
        }
        foreach (ushort corner in mesh.Indices!) _indices.Add(first + corner);
    }

    /// <summary>The far levels have none: numbers without a skin, so that both vertex buffers keep one numbering.</summary>
    static SkinVertex Skin(MeshData mesh, int i)
    {
        if (mesh.Uv2 == null) return new SkinVertex { Edges01 = SkinVertex.Halves(1000, 1000), Edges23 = SkinVertex.Halves(1000, 1000) };
        var (code, occlusion) = UnitAo.Unpack(mesh.Uv2[i].X);
        Vector4 edges = mesh.Tangents![i];
        return new SkinVertex
        {
            Place = SkinVertex.Halves(mesh.Uv![i].X, mesh.Uv[i].Y), Skin = SkinVertex.PackedSkin((int)MathF.Abs(code), occlusion, code < 0, mesh.Uv2[i].Y),
            Edges01 = SkinVertex.Halves(edges.X, edges.Y), Edges23 = SkinVertex.Halves(edges.Z, edges.W),
        };
    }

    /// <summary>Around every corner, with the turrets at any yaw. Its middle stands over the model's origin, so that a turn of the unit leaves it there.</summary>
    (Vector3, float) Sphere(Vector3[] pivots)
    {
        float low = float.MaxValue, high = float.MinValue, most = 0;
        foreach (ref readonly UnitVertex v in Vertices)
        {
            float y = Reach(v).Up;
            (low, high) = (MathF.Min(low, y), MathF.Max(high, y));
        }
        float middle = (low + high) / 2;
        foreach (ref readonly UnitVertex v in Vertices)
        {
            var (aside, up) = Reach(v);
            most = MathF.Max(most, aside * aside + (up - middle) * (up - middle));
        }
        return (new Vector3(0, middle, 0), MathF.Sqrt(most));

        (float Aside, float Up) Reach(in UnitVertex v)
        {
            float aside = MathF.Sqrt(v.X * v.X + v.Z * v.Z);
            if (v.Pivot < 0) return (aside, v.Y);
            Vector3 pivot = pivots[v.Pivot];
            return (aside + MathF.Sqrt(pivot.X * pivot.X + pivot.Z * pivot.Z), v.Y + pivot.Y);
        }
    }
}
