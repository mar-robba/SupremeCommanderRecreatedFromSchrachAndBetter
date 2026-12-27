using System.Numerics;
using Rts.Platform;

namespace Rts.Client.Rendering;

/// <summary>
/// (Owner session 2026-12-01) The UEF Fatboy from the owner's mesh <c>data/models/fatboy.stl</c> (one welded
/// mesh, about 18,600 triangles, no colours; it replaces the procedural "land dreadnought" of 2026-11-17). The file is
/// read by <see cref="StlMesh"/>, scaled uniformly to the design length 8.5 (<see cref="FatboyDesignSize"/>) and then,
/// like every model, by Visual.Size / FatboyDesignSize. The guns are part of the welded mesh, so the model has no
/// turning turret. Colours (materials) come from each triangle's facing and height (<see cref="FbColour"/>).
/// </summary>
public static partial class UnitModels
{
    // Fatboy-only palette (the shared UEF colours are in UnitModels.cs).
    private static readonly Colour FbSteel = Mat.M(78, 82, 88);       // armour plate
    private static readonly Colour FbSteelTop = Mat.M(94, 98, 104);   // upward faces of the armour
    private static readonly Colour FbGraphite = Mat.M(50, 52, 56);    // lower hull, undersides
    private static readonly Colour FbTread = Mat.M(40, 38, 36);       // running gear near the ground

    /// <summary>File of the mesh under data/models/.</summary>
    private const string FbFile = "fatboy.stl";
    /// <summary>The file's front is its -Y end (else +Y).</summary>
    private const bool FbFrontIsMinusY = false;

    /// <summary>Size the Fatboy is designed at; the model is scaled by Visual.Size / this.</summary>
    public static readonly Vector3 FatboyDesignSize = new(6f, 4.2f, 8.5f);
    /// <summary>Nanolathe emitters (design units) for the build beams of EffectsRenderer.Fatboy.cs. Empty: the unit
    /// being built rides at the model origin, inside this hull, so a beam would only run into the armour.</summary>
    public static readonly Vector3[] FatboyEmitters = [];
    /// <summary>Exhaust points (design units) for the smoke of EffectsRenderer.Fatboy.cs. Empty: the mesh has no
    /// funnels.</summary>
    public static readonly Vector3[] FatboyStackTops = [];

    /// <summary>Fatboy: the whole mesh into <paramref name="b"/>; no turret.</summary>
    private static MeshBuilder? Fatboy(MeshBuilder b, List<Vector3> pivots, float w, float h, float l)
    {
        var v = StlMesh.Load(StlMesh.PathOf(FbFile), FatboyDesignSize.Z, FbFrontIsMinusY);
        b.Transform = Matrix4x4.CreateScale(new Vector3(w, h, l) / FatboyDesignSize);
        FbSkins(b);
        for (int i = 0; i + 2 < v.Length; i += 3)
            b.Triangle(v[i], v[i + 1], v[i + 2], FbColour(v[i], v[i + 1], v[i + 2]));
        b.Transform = Matrix4x4.Identity;
        return null;
    }

    /// <summary>Material of a triangle (design units) from its facing and height: undersides graphite, low parts
    /// tread, upward faces lighter armour except the tops of the four side crawler pods (|x| 2.0..2.8), which carry
    /// the team colour, the rest armour.</summary>
    private static Colour FbColour(Vector3 a, Vector3 b, Vector3 c)
    {
        var n = Vector3.Normalize(Vector3.Cross(b - a, c - a));
        float y = (a.Y + b.Y + c.Y) / 3f;
        if (n.Y < -0.5f) return FbGraphite;
        if (y < 0.35f) return FbTread;
        float x = MathF.Abs(a.X + b.X + c.X) / 3f;
        if (n.Y > 0.7f) return x > 2.0f && x < 2.8f ? Team : FbSteelTop; // tops of the side crawler pods: team colour
        return FbSteel;
    }

    /// <summary>Test hook (nothing uploaded): vertex and triangle counts of the Fatboy body, lowest and highest point.</summary>
    public static (int BodyVerts, int BodyTris, float MinY, float MaxY) FatboyMeshStats(float w = 6f, float h = 4.2f, float l = 8.5f)
    {
        var b = new MeshBuilder();
        Fatboy(b, new List<Vector3>(), w, h, l);
        var (minY, maxY, _) = b.Bounds();
        return (b.VertexCount, b.TriangleCount, minY, maxY);
    }

    /// <summary>The palette as materials: each colour gets a layer of the detail atlas (DetailLayers) and a tile size
    /// in world units.</summary>
    private static void FbSkins(MeshBuilder m)
    {
        m.MapSkin(FbSteel, Skin.Of("panels_large", 4.5f));
        m.MapSkin(FbSteelTop, Skin.Of("panels_large", 5f, Deg(90)));
        m.MapSkin(FbGraphite, Skin.Of("octa_panels", 1.6f));
        m.MapSkin(FbTread, Skin.Of("track_links", 1.6f));
        m.MapSkin(Team, Skin.Of("paint_wear", 2.5f));
    }

    private static float Deg(float d) => d * MathF.PI / 180f;
}
