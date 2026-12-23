namespace Rts.Client.Rendering;

/// <summary>What a frame shows beside the empty map, for <see cref="BareScene"/>.</summary>
[Flags]
public enum ScenePart { None = 0, Units = 1, Props = 2, Water = 4, Effects = 8, Shields = 16, Overlays = 32, Flat = 64 }

/// <summary>
/// (VK5) <c>--bare</c>: the frame of OpenGL without what the frame of Vulkan does not draw yet, so that the two can be compared to the
/// pixel; no scene of the game is empty by itself. Who brings a part to Vulkan takes it out of <see cref="NotOnVulkan"/>:
/// water, effects and shields VK6, props VK7. Of the units it leaves out, with or without the flag, the looks that are not solid (<see cref="UnitLook"/>), ghosts,
/// cargo, drones and the dying, R5 and VK6; a commander that warps in is solid until VK6 brings <see cref="DeathAnimator"/>. Without the flag nothing is left out. It leaves with OpenGL (VK8).
/// </summary>
public static class BareScene
{
    /// <summary>The parts that <c>--gfx vk</c> does not draw. <see cref="ScenePart.Flat"/> = icons, text and panels.</summary>
    public const ScenePart NotOnVulkan = ScenePart.Props | ScenePart.Water | ScenePart.Effects | ScenePart.Shields | ScenePart.Flat;

    /// <summary>The flag of the command line.</summary>
    public static bool On;

    public static bool Shows(ScenePart part) => !On || (NotOnVulkan & part) == 0;
}
