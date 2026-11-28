using Rts.Client.Rendering.Materials;

namespace Rts.Client.Rendering;

/// <summary>
/// (V3) Unit materials: the switch (<c>--materials on|off</c>, the graphics presets: Medium and up) and the material
/// inputs of the unit shader (automatic skins of <see cref="MeshBuilder"/>, surface classes of
/// <see cref="UnitMaterials"/>, the model's style and size per draw). Off = the shader path and meshes of before V3
/// (only hand skins); the models are rebuilt when the switch changes, since automatic skins live in the meshes.
/// </summary>
public sealed unsafe partial class UnitRenderer
{
    /// <summary>The graphics preset's value (<see cref="Menus.GraphicsSettings"/>); the CLI wins.</summary>
    public static bool MaterialsPreset = true;
    /// <summary>CLI <c>--materials on|off</c> (null = the preset decides).</summary>
    public static bool? MaterialsCli;
    public static bool MaterialsOn => MaterialsCli ?? MaterialsPreset;

    private bool _modelsWithMaterials = MaterialsOn;
    private static float[]? _matRough, _matMetal;

    /// <summary>Drops every built model when the switch changed since they were built (they rebuild lazily).</summary>
    private void SyncMaterialModels()
    {
        if (_modelsWithMaterials == MaterialsOn) return;
        _modelsWithMaterials = MaterialsOn;
        foreach (var m in _models.Values)
        {
            m.Body.Dispose();
            m.Turret?.Dispose();
            m.LodBody?.Dispose();
            m.LodTurret?.Dispose();
        }
        _models.Clear();
        _active.Clear();
        _gallery = null;
    }

    /// <summary>Material uniforms shared by every model of a pass.</summary>
    private static void BindMaterials(ShaderProgram sp)
    {
        sp.Set("materialsOn", MaterialsOn ? 1f : 0f);
        if (!MaterialsOn) return;
        if (_matRough == null)
        {
            var r = new float[UnitMaterials.ClassCount];
            var mt = new float[UnitMaterials.ClassCount];
            for (int i = 0; i < r.Length; i++) (r[i], mt[i]) = UnitMaterials.Surface(i);
            (_matRough, _matMetal) = (r, mt);
        }
        SetArray(sp, "matRough[0]", _matRough);
        SetArray(sp, "matMetal[0]", _matMetal!);
    }

    /// <summary>Per-model material uniforms (style, size scale of the automatic skins' bevels and rivets).</summary>
    private static void BindModelMaterial(ShaderProgram sp, UnitModel m)
    {
        if (!MaterialsOn) return;
        sp.Set("matStyle", (float)m.Style);
        sp.Set("autoScale", UnitMaterials.DetailScale(m.MaxDim));
    }

    private static void SetArray(ShaderProgram p, string name, float[] values)
    {
        int loc = p.Loc(name);
        if (loc >= 0) Raylib_cs.Raylib.SetShaderValueV(p.Shader, loc, values, Raylib_cs.ShaderUniformDataType.Float, values.Length);
    }
}
