using System.Numerics;

namespace Rts.Client.Rendering.Cad;

/// <summary>
/// (Track C, C1) The CAD frame of the owner's models and its conversion to the game's model frame.
/// CAD: +X forward, +Y left, +Z up, millimetres in the kinematic sheet, metres in the glb's piece transforms.
/// Model frame (every unit model): +Z forward, +Y up, +X = the unit's left, origin on the ground.
/// The map is the cyclic permutation (x_g, y_g, z_g) = (Y_c, Z_c, X_c): a rotation (det +1), so the right-hand rule,
/// signs of joint angles and the triangle winding are kept. Pure, no raylib.
/// </summary>
public static class CadFrame
{
    public const float MmToM = 0.001f;

    /// <summary>The permutation as a row-vector matrix: <c>v_model = v_cad · P</c>.</summary>
    public static readonly Matrix4x4 P = new(
        0, 0, 1, 0,
        1, 0, 0, 0,
        0, 1, 0, 0,
        0, 0, 0, 1);

    /// <summary>The glb root's transform the exporter writes (CAD Z-up to glTF Y-up: −90° about X). Checked, then ignored.</summary>
    public static readonly Matrix4x4 ExpectedRoot = Matrix4x4.CreateRotationX(-MathF.PI / 2f);

    /// <summary>A CAD-frame vector in the model frame (no scale).</summary>
    public static Vector3 ToModel(Vector3 cad) => new(cad.Y, cad.Z, cad.X);

    /// <summary>A model-frame vector back in the CAD frame (no scale).</summary>
    public static Vector3 ToCad(Vector3 model) => new(model.Z, model.X, model.Y);

    /// <summary>A CAD point in millimetres (the sheet, the manifest) → model frame at <paramref name="scale"/> game units per metre.</summary>
    public static Vector3 PointMm(Vector3 cadMm, float scale) => ToModel(cadMm) * (MmToM * scale);

    /// <summary>A CAD point in metres (the glb) → model frame at <paramref name="scale"/> game units per metre.</summary>
    public static Vector3 PointM(Vector3 cadM, float scale) => ToModel(cadM) * scale;

    /// <summary>A CAD direction → a unit vector of the model frame.</summary>
    public static Vector3 Axis(Vector3 cadAxis) => Vector3.Normalize(ToModel(cadAxis));

    /// <summary>A piece's CAD transform (metres, row vectors) → the matrix that takes its local vertices into the model
    /// frame at <paramref name="scale"/>: <c>nodeLocal · P · S(scale)</c>.</summary>
    public static Matrix4x4 PieceToModel(Matrix4x4 nodeLocalCad, float scale) =>
        nodeLocalCad * P * Matrix4x4.CreateScale(scale);

    /// <summary>Whether a glb root transform is the expected −90° X rotation (within 1e-4 per element).</summary>
    public static bool IsExpectedRoot(Matrix4x4 root)
    {
        for (int r = 0; r < 4; r++)
            for (int c = 0; c < 4; c++)
                if (MathF.Abs(root[r, c] - ExpectedRoot[r, c]) > 1e-4f) return false;
        return true;
    }

    /// <summary>Uniform game units per metre that fit a fit box of <paramref name="boxWidthM"/> (CAD Y) ×
    /// <paramref name="boxLengthM"/> (CAD X) metres into a blueprint footprint <c>Visual.Size</c> X × Z
    /// (track C decision D9: the smaller of the two ratios).</summary>
    public static float FitScale(float sizeX, float sizeZ, float boxWidthM, float boxLengthM) =>
        MathF.Min(sizeX / MathF.Max(boxWidthM, 1e-6f), sizeZ / MathF.Max(boxLengthM, 1e-6f));
}
