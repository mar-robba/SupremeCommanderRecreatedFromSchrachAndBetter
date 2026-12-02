using Rts.Sim.World;

namespace Rts.Sim.Systems;

/// <summary>
/// (M7) Identified contacts (SupCom: a radar blip shows the unit's icon once the unit was seen and while the radar
/// keeps it): per team, <see cref="TeamIntel.IdentGen"/>[slot] = the unit's generation while it is identified.
/// <list type="bullet">
/// <item>Identified: the unit is visible to the team (<see cref="IntelService.IsVisible"/>: vision, stealth and
/// submersion rules) or inside the team's omni coverage (assumption, not verified against SC1: omni identifies).</item>
/// <item>Kept while the unit stays detected (radar / sonar blip) without a break; lost (0) when the contact breaks.</item>
/// </list>
/// Runs per team in the parallel team pass of <see cref="IntelSystem"/> after the grids (writes only that team's
/// array). Display state for the snapshot (<c>BlipView.Bp</c>); not in StateHash.
/// </summary>
internal static class Identification
{
    /// <summary>Updates team t's identities; returns how many identified contacts are blips (out of sight).</summary>
    internal static int Update(SimWorld w, int t, TeamIntel ti)
    {
        var id = ti.IdentGen;
        if (id == null) return 0;
        var u = w.Units;
        var intel = w.Intel;
        bool omni = ti.OmniUsed;
        int blips = 0;
        for (int k = 0; k < u.AliveCount; k++)
        {
            int i = u.AliveList[k];
            if (intel.TeamOf(u.Army[i]) == t || (u.Flags[i] & UnitFlags.Dead) != 0) continue;
            int gen = u.Gen[i];
            int bit = intel.BitIndex(u.Pos[i]);
            bool known = id[i] == gen;
            if (!known && !IntelService.Test(ti.Vision, bit) && !(omni && IntelService.Test(ti.Omni, bit))) continue; // fast path
            bool visible = intel.IsVisibleToTeam(t, i);
            if (visible || (omni && IntelService.Test(ti.Omni, bit))) { id[i] = gen; if (!visible) blips++; }
            else if (known && intel.IsDetectedByTeam(t, i)) blips++;
            else id[i] = 0;
        }
        return blips;
    }
}
