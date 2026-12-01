using Rts.Sim.Data;

namespace Rts.Sim.Snapshot;

/// <summary>(M8) Lobby rules for the client, computed from <see cref="Options"/> and <see cref="Tick"/> (no copied state).</summary>
public sealed partial class SimSnapshot
{
    /// <summary>Ticks left of the no-rush period (0 = over or off); the HUD shows the countdown.</summary>
    public int NoRushTicksLeft => Rules.NoRush.TicksLeft(Options, Tick);

    /// <summary>Is blueprint <paramref name="bp"/> banned by the lobby restrictions? (build menus grey it; track I).</summary>
    public bool IsRestricted(BlueprintDb db, int bp) =>
        Rules.Restrictions.MaskOrNull(db, Options) is { } m && (uint)bp < (uint)m.Length && m[bp];
}
