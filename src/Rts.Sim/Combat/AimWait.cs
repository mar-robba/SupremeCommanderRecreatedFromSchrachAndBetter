using System.Runtime.CompilerServices;
using Rts.Sim.World;

namespace Rts.Sim.Combat;

/// <summary>
/// (Track C, G6) The wait of a weapon whose drawn barrels may still be on their way when it gets a target
/// (<see cref="Data.WeaponBlueprint.AimDelay"/>: an idle mount that scans can start half a turn from where the simulation's turret
/// is). From the tick the weapon gets a target after having none, its shot waits until it has been on the aim point (yaw, and
/// elevation where limited) for that long; a change of target or losing the aim restarts nothing, a tick without a target does.
/// Per-world, saved; the table exists only in worlds that have such a unit. Each unit reads and writes its own slots only
/// (WeaponSystem's parallel pass).
/// </summary>
public sealed class AimWait
{
    private static readonly ConditionalWeakTable<SimWorld, AimWait> Table = new();

    public static AimWait Of(SimWorld w) => Table.GetValue(w, static w => new AimWait(w.Units.Capacity));

    /// <summary>Unit slot × <see cref="UnitStore.MaxWeapons"/> + weapon: 0 = no target, n = n − 1 ticks on target still to wait.</summary>
    private readonly int[] _ticks;

    private AimWait(int capacity) => _ticks = new int[capacity * UnitStore.MaxWeapons];

    /// <summary>The weapon has no target (or its slot has a new unit).</summary>
    public void Reset(int unit, int weapon) => _ticks[unit * UnitStore.MaxWeapons + weapon] = 0;

    /// <summary>A tick with a target: counts it when <paramref name="onTarget"/>; true while the shot still has to wait.</summary>
    public bool Waits(int unit, int weapon, float delay, bool onTarget)
    {
        ref int t = ref _ticks[unit * UnitStore.MaxWeapons + weapon];
        // one tick more than the delay: the game draws between the last two ticks
        if (t == 0) t = (int)MathF.Ceiling(delay / SimWorld.Dt) + 2;
        if (onTarget && t > 1) t--;
        return t > 1;
    }
}
