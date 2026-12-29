using System.Numerics;
using Rts.Sim.Orders;
using Rts.Sim.World;

namespace Rts.Sim.Snapshot;

public struct UnitView
{
    public int Index;
    public int Gen;
    public int Bp;
    public int Army;
    public Vector3 Pos;
    public float Heading;
    /// <summary>Yaw of the first weapon's turret (world space).</summary>
    public float TurretHeading;
    public float HealthFrac;
    public float BuildFrac;
    public UnitFlags Flags;
    /// <summary>Range in SimSnapshot.Orders.</summary>
    public int OrderStart, OrderCount;
    /// <summary>Length of the order queue; <see cref="OrderCount"/> is only the part copied (capped).</summary>
    public int OrdersQueued;
    /// <summary>Range in SimSnapshot.FactoryQueue.</summary>
    public int QueueStart, QueueCount;
    /// <summary>0..1 progress of what the unit is building (factory/engineer), -1 if none.</summary>
    public float WorkProgress;
    public bool FactoryRepeat;
    /// <summary>Units destroyed by this unit (veterancy kills, UnitStore.Kills).</summary>
    public int Kills;
    /// <summary>In-place structure upgrade in progress: target blueprint (-1 = not upgrading) and its 0..1 progress.</summary>
    public int UpgradeBp;
    public float UpgradeFrac;
    /// <summary>Effective max health (blueprint MaxHealth × veterancy bonus, see Combat/Veterancy).</summary>
    public float MaxHealth;
    /// <summary>What the unit's build power is doing (Build/Repair/Reclaim/Assist/Capture/Upgrade), None if idle.</summary>
    public BuilderMode WorkMode;
    /// <summary>0..1 progress of an enemy capturing this unit (0 = not being captured).</summary>
    public float CaptureFrac;
    /// <summary>Adjacency bonuses (fractions, see EconState): +mass production, +energy production, -energy use.</summary>
    public float AdjMassProd, AdjEnergyProd, AdjEnergyUse;
    /// <summary>(M1) Adjacency mass-use reduction (adjacent mass extractors / fabricators), 0.1 = -10%.</summary>
    public float AdjMassUse;
    /// <summary>Aircraft flight fuel 0..1 (-1 = the unit uses no fuel). See Transport/TransportSystem.</summary>
    public float Fuel;
    /// <summary>Active stealth/cloak/stealth-field and EMP stun state (see <see cref="UnitStatus"/>).</summary>
    public UnitStatus Status;
    /// <summary>Fire state (Combat/FireStates).</summary>
    public FireState FireState;
    /// <summary>(M5) Target preset (Combat/TargetPresets): what the unit's weapons shoot first.</summary>
    public TargetPreset TargetPreset;
    /// <summary>(M6) Toggles switched off (Economy/Toggles; the blueprint's <c>ToggleMask</c> says which exist).</summary>
    public ToggleMask ToggleOff;
    /// <summary>(M5) Veterancy level 0..5 and experience (FAF rule, Combat/Veterancy; thresholds
    /// <c>Veterancy.Threshold(bp, level)</c>).</summary>
    public byte VetLevel;
    public float VetExperience;
    /// <summary>(M5) Seconds until the Overcharge weapon may charge again (0 = off reload), -1 = no Overcharge weapon.
    /// Ready = 0 here and the army stores at least MinEnergy. Auto mode = <see cref="UnitFlags.AutoOvercharge"/>.</summary>
    public float OverchargeReload;
    /// <summary>Personal teleporter charge 0..1 of the current jump (Commander/TeleportSystem), -1 = not charging.
    /// Visible for enemy units too (orders are not).</summary>
    public float TeleportFrac;
    /// <summary>(M2) Economy priority of the unit (EconState.Priority); Normal for an enemy's unit under fog.</summary>
    public Systems.EcoPriority EcoPriority;
    /// <summary>(V6) What the unit's build power works on, for the build / reclaim / capture beams (enemy units too,
    /// whose orders are not in the snapshot): the slot index of the target unit (being built by this engineer or
    /// factory, assisted, repaired, reclaimed, captured, upgraded), <see cref="WorkOnProp"/> = a prop being reclaimed,
    /// -1 = nothing. <see cref="WorkPos"/> = the target unit's centre (position + half its Visual height) or the prop's
    /// ground point + 0.3.</summary>
    public int WorkTarget;
    public Vector3 WorkPos;
    public const int WorkOnProp = -2;
}

/// <summary>
/// Immutable (after publish) copy of the sim state for the render thread. Pooled and reused: the client must
/// return snapshots to SimRunner when done with them.
/// The fields are split by area into partial files (<c>SimSnapshot.*.cs</c>, see docs/architecture/core.md "Snapshot");
/// SnapshotWriter (also partial) fills them in a fixed order.
/// </summary>
public sealed partial class SimSnapshot
{
    public int Tick;
    /// <summary>Stopwatch timestamp when published (for interpolation).</summary>
    public long PublishedAt;
    public double TickDurationMs;
    public int WinningTeam;
    /// <summary>(6b) The world's game options (the same object as SimWorld.Options: read only, never changed).</summary>
    public GameOptions Options = new();

    public UnitView[] Units = new UnitView[256];
    public int UnitCount;
    /// <summary>Unit slot index -> position in Units[], or -1. Sized to the unit capacity.</summary>
    public int[] SlotToView = [];

    public bool TryGetUnit(int slot, int gen, out UnitView view)
    {
        if ((uint)slot < (uint)SlotToView.Length)
        {
            int v = SlotToView[slot];
            if (v >= 0 && Units[v].Gen == gen) { view = Units[v]; return true; }
        }
        view = default;
        return false;
    }
}
