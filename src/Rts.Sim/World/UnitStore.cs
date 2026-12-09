using System.Numerics;
using Rts.Sim.Core;
using Rts.Sim.Orders;

namespace Rts.Sim.World;

/// <summary>
/// Structure-of-arrays storage for all units, fixed capacity, slot reuse via free list with generations.
/// Iterate live units via <see cref="AliveList"/>[0..AliveCount) (sorted ascending, rebuilt each tick).
/// Spawning/freeing is only allowed in SEQUENTIAL phases (SimWorld.SpawnUnit / CleanupSystem).
/// </summary>
public sealed class UnitStore : Persistence.IAfterLoad
{
    public const int MaxWeapons = 4;

    public readonly int Capacity;

    // Core
    public readonly bool[] Alive;
    public readonly int[] Gen;
    public readonly int[] Bp;
    public readonly int[] Army;
    public readonly Vector2[] Pos;
    /// <summary>World Y of the unit's base (ground/water surface, or flight altitude).</summary>
    public readonly float[] Elevation;
    public readonly float[] Heading;
    public readonly float[] Health;
    /// <summary>0..1; 1 = complete.</summary>
    public readonly float[] BuildFraction;
    public readonly UnitFlags[] Flags;
    /// <summary>Tick of the last damage taken (UI/AI).</summary>
    public readonly int[] LastHitTick;
    /// <summary>Units this unit destroyed (kill counter for the UI and tools; veterancy uses
    /// <see cref="VetExperience"/>).</summary>
    public readonly int[] Kills;
    /// <summary>(M5) Veterancy level 0..5 and experience (mass of killed enemies × this unit's damage share, FAF rule,
    /// Combat/Veterancy). Not readonly: a save older than M5 lacks them; <see cref="AfterLoad"/> allocates them and
    /// <see cref="VetFromKills"/> asks Veterancy.MigrateKills to convert the old kill counts.</summary>
    public byte[] VetLevel;
    public float[] VetExperience;
    /// <summary>(M5) Set by <see cref="AfterLoad"/> on a save older than M5 (read once by Veterancy.MigrateKills).</summary>
    [Persistence.NoSave] public bool VetFromKills;
    /// <summary>(M5) Target preset per unit (Combat/TargetPresets). Not readonly: older saves lack it (AfterLoad).</summary>
    public Rts.Sim.Orders.TargetPreset[] TargetPresets;
    /// <summary>(M6) Separate toggles switched off (Economy/Toggles, bits of <see cref="Rts.Sim.Orders.ToggleMask"/>).
    /// Not readonly: older saves lack it (AfterLoad: every toggle on).</summary>
    public Rts.Sim.Orders.ToggleMask[] ToggleOff;
    /// <summary>Fire state (Fire at will / Return fire / Hold fire, see Combat/FireStates).</summary>
    public readonly FireState[] FireStates;

    // Modules
    public readonly MoveState[] Move;
    public readonly WeaponState[] Weapons;
    /// <summary>(U1) Deploy state per unit slot (Combat/Deploy). Not readonly: a save older than U1 lacks it and
    /// <see cref="AfterLoad"/> allocates it (every unit Packed).</summary>
    public DeployState[] Deploy;

    /// <summary>Arrays added after a save format: defaults for an old save.</summary>
    public void AfterLoad()
    {
        Deploy ??= new DeployState[Capacity];
        TargetPresets ??= new Rts.Sim.Orders.TargetPreset[Capacity];
        ToggleOff ??= new Rts.Sim.Orders.ToggleMask[Capacity]; // (M6)
        if (VetLevel == null) { VetLevel = new byte[Capacity]; VetFromKills = true; }
        VetExperience ??= new float[Capacity];
    }
    public readonly OrderQueue[] Orders;
    public readonly BuilderState[] Builder;
    public readonly FactoryState[] Factory;
    public readonly EconState[] Econ;
    /// <summary>In-place structure upgrade progress (owned by UpgradeSystem).</summary>
    public readonly UpgradeState[] Upgrade;

    /// <summary>Scratch buffer for double-buffered position writes in parallel systems.</summary>
    public readonly Vector2[] ScratchPos;

    public readonly int[] AliveList;
    public int AliveCount;

    private readonly Stack<int> _free;

    public UnitStore(int capacity)
    {
        Capacity = capacity;
        Alive = new bool[capacity];
        Gen = new int[capacity];
        Bp = new int[capacity];
        Army = new int[capacity];
        Pos = new Vector2[capacity];
        Elevation = new float[capacity];
        Heading = new float[capacity];
        Health = new float[capacity];
        BuildFraction = new float[capacity];
        Flags = new UnitFlags[capacity];
        LastHitTick = new int[capacity];
        Kills = new int[capacity];
        VetLevel = new byte[capacity];
        VetExperience = new float[capacity];
        TargetPresets = new Rts.Sim.Orders.TargetPreset[capacity];
        ToggleOff = new Rts.Sim.Orders.ToggleMask[capacity];
        FireStates = new FireState[capacity];
        Move = new MoveState[capacity];
        Weapons = new WeaponState[capacity * MaxWeapons];
        Deploy = new DeployState[capacity];
        Orders = new OrderQueue[capacity];
        for (int i = 0; i < capacity; i++) Orders[i] = new OrderQueue();
        Builder = new BuilderState[capacity];
        Factory = new FactoryState[capacity];
        Econ = new EconState[capacity];
        Upgrade = new UpgradeState[capacity];
        ScratchPos = new Vector2[capacity];
        AliveList = new int[capacity];
        _free = new Stack<int>(capacity);
        for (int i = capacity - 1; i >= 0; i--) _free.Push(i);
    }

    public int FreeSlots => _free.Count;

    public UnitHandle HandleOf(int index) => new(index, Gen[index]);

    /// <summary>True if the handle points to a live, not-dead unit.</summary>
    public bool IsActive(UnitHandle h) =>
        (uint)h.Index < (uint)Capacity && Alive[h.Index] && Gen[h.Index] == h.Generation && (Flags[h.Index] & UnitFlags.Dead) == 0;

    public bool IsActive(int index) => Alive[index] && (Flags[index] & UnitFlags.Dead) == 0;

    public bool IsComplete(int index) => (Flags[index] & UnitFlags.UnderConstruction) == 0;

    public Span<WeaponState> WeaponsOf(int index) => Weapons.AsSpan(index * MaxWeapons, MaxWeapons);

    /// <summary>Allocates a slot and resets core fields. Use SimWorld.SpawnUnit (which also initializes modules).</summary>
    internal int Allocate()
    {
        if (_free.Count == 0) return -1;
        int i = _free.Pop();
        Alive[i] = true;
        Gen[i]++;
        Flags[i] = UnitFlags.None;
        Elevation[i] = 0;
        LastHitTick[i] = -1000;
        Kills[i] = 0;
        VetLevel[i] = 0;
        VetExperience[i] = 0;
        TargetPresets[i] = Rts.Sim.Orders.TargetPreset.Default;
        ToggleOff[i] = Rts.Sim.Orders.ToggleMask.None;
        FireStates[i] = FireState.FireAtWill;
        Move[i] = default;
        Move[i].PathId = -1;
        Deploy[i] = default;
        WeaponsOf(i).Clear();
        for (int w = 0; w < MaxWeapons; w++) Weapons[i * MaxWeapons + w].Target = UnitHandle.None;
        Orders[i].Clear();
        Builder[i] = new BuilderState { Target = UnitHandle.None };
        var q = Factory[i].Queue;
        q?.Clear();
        Factory[i] = new FactoryState { Queue = q, Current = UnitHandle.None };
        Econ[i] = default;
        Upgrade[i] = default;
        return i;
    }

    /// <summary>Frees the slot (CleanupSystem only).</summary>
    internal void Free(int i)
    {
        Alive[i] = false;
        Flags[i] = UnitFlags.Dead;
        Orders[i].Clear();
        _free.Push(i);
    }

    /// <summary>Rebuilds AliveList (ascending index order = deterministic iteration order). Carried units (inside a
    /// transport/carrier) are alive but left out: they are off the map.</summary>
    public void RebuildAliveList()
    {
        int n = 0;
        for (int i = 0; i < Capacity; i++)
            if (Alive[i] && (Flags[i] & (UnitFlags.Dead | UnitFlags.Carried)) == 0) AliveList[n++] = i;
        AliveCount = n;
    }
}
