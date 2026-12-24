using Rts.Platform.Media;

namespace Rts.Client;

/// <summary>(VK1) The door to the loudspeakers. What each call means: <see cref="ISoundOut"/>.</summary>
public static class SoundOut
{
    /// <summary>The library behind the door: <see cref="Gfx.ChooseSound"/>.</summary>
    public static ISoundOut Backend = new RaylibSoundOut();
}
