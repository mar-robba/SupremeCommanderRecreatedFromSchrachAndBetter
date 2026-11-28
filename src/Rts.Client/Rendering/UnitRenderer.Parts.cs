namespace Rts.Client.Rendering;

/// <summary>
/// (V5) Unit parts and animation in the renderer (docs/architecture/rendering.md "Unit parts and animation"): the
/// <c>--anim on|off</c> switch. Off (Low) = today's rigid path at today's cost.
/// </summary>
public sealed unsafe partial class UnitRenderer
{
    /// <summary>The graphics preset's value (<see cref="Menus.GraphicsSettings"/>: Medium and up); the CLI wins.</summary>
    public static bool AnimPreset = true;
    /// <summary>CLI <c>--anim on|off</c> (null = the preset decides).</summary>
    public static bool? AnimCli;
    public static bool AnimOn => AnimCli ?? AnimPreset;

    /// <summary>Preset rule of the animation switch: on from Medium (the materials' rule).</summary>
    public static bool AnimPresetOn(int quality, string? postFxSpec = null) =>
        Materials.TerrainStrataRules.PresetLevel(quality, postFxSpec) >= 1;
}
