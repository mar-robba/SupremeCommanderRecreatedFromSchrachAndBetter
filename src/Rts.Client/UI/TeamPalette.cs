using Rts.Platform;

namespace Rts.Client.UI;

/// <summary>(I5) Shape of a unit dot on the minimap with the colour-blind palette: the team (or army) shows twice, by
/// colour and by shape.</summary>
public enum DotMark { Circle = 0, Square = 1, Diamond = 2, Triangle = 3 }

/// <summary>
/// (I5) Team colours option (client only, never sent to the sim): <see cref="Lobby"/> keeps the colours picked in the
/// lobby; <see cref="ColourBlind"/> replaces army i's colour by the i-th colour of an Okabe-Ito based palette (8 colours,
/// black replaced by light grey for a dark map), whose minimum pairwise CIE Lab ΔE76 under simulated deuteranopia /
/// protanopia (Machado 2009, severity 1) is tested in <c>TeamPaletteTests</c>. Pure (no raylib calls).
/// </summary>
public static class TeamPalette
{
    public const int Lobby = 0, ColourBlind = 1;

    /// <summary>Okabe-Ito: orange, sky blue, bluish green, yellow, blue, vermillion, reddish purple, light grey (for black).</summary>
    public static readonly Colour[] OkabeIto =
    [
        new(0xE6, 0x9F, 0x00, 255), new(0x56, 0xB4, 0xE9, 255), new(0x00, 0x9E, 0x73, 255), new(0xF0, 0xE4, 0x42, 255),
        new(0x00, 0x72, 0xB2, 255), new(0xD5, 0x5E, 0x00, 255), new(0xCC, 0x79, 0xA7, 255), new(0xBB, 0xBB, 0xBB, 255),
    ];

    /// <summary>The colour the client draws army <paramref name="army"/> with.</summary>
    public static Colour ArmyColor(int palette, int army, Colour lobby) =>
        palette == ColourBlind && army >= 0 ? OkabeIto[army % OkabeIto.Length] : lobby;

    /// <summary>Minimap dot shape: by team when the army has one (allies share the shape), else by army.</summary>
    public static DotMark MarkOf(int army, int team) => (DotMark)(((team > 0 ? team - 1 : army) % 4 + 4) % 4);
}
