using System.Numerics;
using Rts.Sim.Core;
using Rts.Sim.Orders;
using Rts.Sim.World;

namespace Rts.Sim.Testing;

/// <summary>What a <see cref="FuzzPlayer"/> sends (docs/architecture/testing.md "Fuzz player").</summary>
public enum FuzzMode : byte
{
    /// <summary>Own units, legal targets and blueprints, positions on the map: a long game that keeps playing.</summary>
    Plausible,
    /// <summary>Every field may be wrong: armies out of range, enemy / dead / stale / out-of-range handles, positions
    /// off the map or not finite, orders the units cannot do, blueprints they cannot build, unknown enhancements,
    /// enum values out of range, counts and amounts negative or huge.</summary>
    Invalid,
    /// <summary>Each command is <see cref="Invalid"/> with probability <see cref="FuzzPlayer.InvalidShare"/>, else
    /// <see cref="Plausible"/>.</summary>
    Mixed,
}

/// <summary>
/// (A3) A player that sends random commands of all 31 command types for one army, to find crashes and broken state
/// in command validation and the systems behind it. Sim-side, deterministic: its own <see cref="DetRandom"/> (never the
/// world's), reads the world between ticks on the sim thread and never writes it, so a run with the same seed sends
/// the same commands. Not part of the game: not saved, not hashed; the commands it returns go through the normal path
/// (runner / replay recorder / lockstep), so a replay of a fuzz run reproduces it without the player.
/// Command builders: <c>FuzzPlayer.Commands.cs</c>.
/// </summary>
public sealed partial class FuzzPlayer
{
    /// <summary>Number of command kinds (= concrete <see cref="Command"/> records of the sim, see <see cref="KindNames"/>).</summary>
    public static int Kinds => KindNames.Length;

    public readonly int Army;
    public FuzzMode Mode;
    /// <summary><see cref="FuzzMode.Mixed"/>: share of invalid commands.</summary>
    public float InvalidShare = 0.3f;
    /// <summary>Invalid commands may carry another valid army's index (a lockstep peer drops them; applied straight to
    /// a world they would just play that army, so off by default).</summary>
    public bool ForeignArmy;
    /// <summary>Plausible mode never self-destructs or gives away the army's commander (the game would end).</summary>
    public bool SpareCommander = true;
    /// <summary>Commands built per kind (index = kind, <see cref="KindNames"/>).</summary>
    public readonly int[] Generated = new int[Kinds];
    public int InvalidCount;

    private DetRandom _rng;
    private bool _bad; // the command being built is an invalid one
    private readonly List<int> _own = new();
    private readonly List<int> _other = new();
    private int _listTick = int.MinValue;
    private int _listCount = -1;

    public FuzzPlayer(int army, ulong seed, FuzzMode mode = FuzzMode.Mixed)
    {
        Army = army;
        Mode = mode;
        _rng = new DetRandom(DetRandom.Mix(seed ^ ((ulong)(uint)army << 40) ^ 0xF022_A3UL));
    }

    /// <summary>Kind names, in kind order (the command record names).</summary>
    public static readonly string[] KindNames =
    [
        nameof(IssueOrderCommand), nameof(StopCommand), nameof(FactoryEnqueueCommand), nameof(FactoryDequeueCommand),
        nameof(FactoryRepeatCommand), nameof(SelfDestructCommand), nameof(DebugSpawnCommand), nameof(GiveUnitsCommand),
        nameof(GiveResourcesCommand), nameof(EnableCheatToolsCommand), nameof(EnhanceCommand), nameof(RemoveEnhancementCommand),
        nameof(SetFireStateCommand), nameof(SetPausedCommand), nameof(SetSubmergedCommand), nameof(PlayerLeftCommand),
        nameof(PlayerReturnedCommand), nameof(SetOverchargeCommand), nameof(MapPingCommand), nameof(MoveWaypointCommand),
        nameof(DeleteWaypointCommand), nameof(FormationMoveCommand), nameof(SandboxSpawnCommand), nameof(SandboxToggleCommand),
        nameof(SandboxSetAiCommand), nameof(SandboxSetVictoryCommand), nameof(SandboxUnitActionCommand),
        nameof(SandboxClearAreaCommand), nameof(SandboxNukeCommand), nameof(UpgradeCommand), nameof(CancelUpgradeCommand),
        nameof(SetSiloAutoCommand), nameof(SetEcoPriorityCommand), nameof(SetFabricatorPolicyCommand),
        nameof(SetTargetPresetCommand), nameof(SetAutoOverchargeCommand), // (M5)
        nameof(AreaOrderCommand), nameof(SetToggleCommand), nameof(FactoryEditCommand), // (M6)
    ];

    // Relative weights per kind (same order as KindNames): plausible play is mostly orders and factory queues.
    private static readonly int[] PlausibleWeights =
        [40, 4, 14, 3, 2, 1, 1, 1, 1, 1, 3, 1, 3, 2, 2, 0, 1, 2, 2, 2, 2, 4, 1, 1, 0, 0, 1, 0, 0, 3, 1, 1, 2, 1, 1, 1, 3, 2, 2];
    private static readonly int[] InvalidWeights =
        [20, 3, 6, 4, 2, 3, 2, 3, 3, 2, 5, 3, 3, 3, 3, 2, 2, 3, 3, 3, 3, 5, 2, 2, 1, 1, 2, 1, 1, 3, 2, 2, 3, 3, 2, 2, 3, 3, 3];

    // (M6) The three lists are parallel: a kind without a weight was silently never generated (M5's two commands were).
    static FuzzPlayer()
    {
        if (PlausibleWeights.Length != KindNames.Length || InvalidWeights.Length != KindNames.Length)
            throw new InvalidOperationException("FuzzPlayer: one weight per kind of KindNames");
    }

    /// <summary>One random command, or null when there is nothing to send (the army has no unit left).</summary>
    public Command? Next(SimWorld w)
    {
        RefreshLists(w);
        if (_own.Count == 0 && Mode == FuzzMode.Plausible) return null;
        _bad = Mode == FuzzMode.Invalid || (Mode == FuzzMode.Mixed && _rng.Chance(InvalidShare)) || _own.Count == 0;
        var weights = _bad ? InvalidWeights : PlausibleWeights;
        int kind = PickWeighted(weights);
        var c = Build(w, kind);
        if (c == null) return null;
        Generated[kind]++;
        if (_bad) InvalidCount++;
        return c;
    }

    /// <summary>Appends up to <paramref name="count"/> commands.</summary>
    public void Generate(SimWorld w, int count, List<Command> into)
    {
        for (int k = 0; k < count; k++)
            if (Next(w) is { } c) into.Add(c);
    }

    private int PickWeighted(int[] weights)
    {
        int total = 0;
        foreach (int x in weights) total += x;
        int r = _rng.Range(0, total);
        for (int k = 0; k < weights.Length; k++)
        {
            r -= weights[k];
            if (r < 0) return k;
        }
        return 0;
    }

    /// <summary>Own / other alive units, rebuilt once per tick (AliveList order = deterministic).</summary>
    private void RefreshLists(SimWorld w)
    {
        var u = w.Units;
        if (_listTick == w.Tick && _listCount == u.AliveCount) return;
        _listTick = w.Tick;
        _listCount = u.AliveCount;
        _own.Clear();
        _other.Clear();
        for (int k = 0; k < u.AliveCount; k++)
        {
            int i = u.AliveList[k];
            if (!u.IsActive(i)) continue;
            (u.Army[i] == Army ? _own : _other).Add(i);
        }
    }

    // ---- field generators -------------------------------------------------------------------------------------

    private int CmdArmy(SimWorld w)
    {
        if (!_bad || !_rng.Chance(0.25f)) return Army;
        return _rng.Range(0, 4) switch
        {
            0 => -1,
            1 => w.Armies.Length,
            2 when ForeignArmy && w.Armies.Length > 1 => (Army + 1 + _rng.Range(0, w.Armies.Length - 1)) % w.Armies.Length,
            _ => 1000 + _rng.Range(0, 1000),
        };
    }

    private int OwnUnit() => _own.Count == 0 ? -1 : _own[_rng.Range(0, _own.Count)];

    /// <summary>A handle: own unit when plausible; when invalid also enemy, stale (other generation), free slot,
    /// out-of-range and None handles.</summary>
    private UnitHandle Handle(SimWorld w)
    {
        var u = w.Units;
        if (!_bad || _rng.Chance(0.3f))
        {
            int i = OwnUnit();
            return i < 0 ? UnitHandle.None : u.HandleOf(i);
        }
        switch (_rng.Range(0, 6))
        {
            case 0 when _other.Count > 0: return u.HandleOf(_other[_rng.Range(0, _other.Count)]);
            case 1 when _own.Count > 0:
            {
                int i = OwnUnit();
                return new UnitHandle(i, u.Gen[i] + (_rng.Chance(0.5f) ? 1 : -1)); // stale generation
            }
            case 2:
            {
                int i = _rng.Range(0, u.Capacity);
                return new UnitHandle(i, u.Gen[i]); // often a free slot
            }
            case 3: return new UnitHandle(u.Capacity + _rng.Range(0, 100), 0);
            case 4: return new UnitHandle(-2 - _rng.Range(0, 100), 0);
            default: return UnitHandle.None;
        }
    }

    /// <summary>A target handle: plausible = an enemy or own unit; invalid = any handle.</summary>
    private UnitHandle Target(SimWorld w)
    {
        if (_bad) return Handle(w);
        var u = w.Units;
        if (_other.Count > 0 && _rng.Chance(0.6f)) return u.HandleOf(_other[_rng.Range(0, _other.Count)]);
        int i = OwnUnit();
        return i < 0 ? UnitHandle.None : u.HandleOf(i);
    }

    private UnitHandle[] Handles(SimWorld w, int max = 6)
    {
        if (_bad && _rng.Chance(0.1f)) return _rng.Chance(0.5f) ? [] : Repeat(Handle(w), 200);
        int n = 1 + _rng.Range(0, max);
        var hs = new UnitHandle[n];
        for (int k = 0; k < n; k++) hs[k] = Handle(w);
        if (_bad && n > 1 && _rng.Chance(0.2f)) hs[n - 1] = hs[0]; // duplicate
        return hs;
    }

    /// <summary>Own units that pass a filter (plausible); invalid mode mixes in any handle.</summary>
    private UnitHandle[] HandlesWhere(SimWorld w, Func<int, bool> ok, int max = 4)
    {
        if (_bad) return Handles(w, max);
        var pick = new List<UnitHandle>(max);
        for (int tries = 0; tries < 24 && pick.Count < max; tries++)
        {
            int i = OwnUnit();
            if (i >= 0 && ok(i)) pick.Add(w.Units.HandleOf(i));
            if (pick.Count > 0 && _rng.Chance(0.4f)) break;
        }
        return pick.ToArray();
    }

    private static UnitHandle[] Repeat(UnitHandle h, int n)
    {
        var a = new UnitHandle[n];
        Array.Fill(a, h);
        return a;
    }

    /// <summary>A position: plausible = near an own unit, inside the map; invalid = also off the map, NaN, infinite or huge.</summary>
    private Vector2 Pos(SimWorld w)
    {
        float W = w.Terrain.Width, H = w.Terrain.Height;
        if (_bad && _rng.Chance(0.5f))
        {
            return _rng.Range(0, 6) switch
            {
                0 => new Vector2(float.NaN, _rng.Range(0, H)),
                1 => new Vector2(float.PositiveInfinity, float.NegativeInfinity),
                2 => new Vector2(-_rng.Range(1f, 500f), _rng.Range(0, H)),
                3 => new Vector2(_rng.Range(0, W), H + _rng.Range(0f, 500f)),
                4 => new Vector2(1e30f, -1e30f),
                _ => new Vector2(W, H), // exactly on the far edge
            };
        }
        int i = OwnUnit();
        var c = i >= 0 && _rng.Chance(0.7f) ? w.Units.Pos[i] : new Vector2(_rng.Range(0, W), _rng.Range(0, H));
        var p = c + new Vector2(_rng.Range(-40f, 40f), _rng.Range(-40f, 40f));
        return Vector2.Clamp(p, new Vector2(2), new Vector2(W - 2, H - 2));
    }

    /// <summary>A float amount: plausible in [lo, hi]; invalid also negative, NaN, infinite or huge.</summary>
    private float Amount(float lo, float hi)
    {
        if (_bad && _rng.Chance(0.5f))
            return _rng.Range(0, 5) switch { 0 => float.NaN, 1 => float.PositiveInfinity, 2 => -hi, 3 => float.MaxValue, _ => 0 };
        return _rng.Range(lo, hi);
    }

    /// <summary>A count: plausible in [1, max]; invalid also 0, negative or huge.</summary>
    private int Count(int max)
    {
        if (_bad && _rng.Chance(0.5f))
            return _rng.Range(0, 4) switch { 0 => 0, 1 => -_rng.Range(1, 100), 2 => int.MaxValue, _ => 100000 };
        return 1 + _rng.Range(0, max);
    }

    /// <summary>An enum value: plausible in range; invalid sometimes out of range.</summary>
    private T Enum<T>(int values) where T : struct, System.Enum
    {
        int v = _bad && _rng.Chance(0.3f) ? values + _rng.Range(0, 200) : _rng.Range(0, values);
        return (T)(object)(byte)v;
    }

    /// <summary>A blueprint index: plausible = one of <paramref name="options"/>; invalid = also any index, -1 or out of range.</summary>
    private int Blueprint(SimWorld w, int[] options)
    {
        if ((_bad && _rng.Chance(0.6f)) || options.Length == 0)
            return _rng.Range(0, 4) switch
            {
                0 => -1 - _rng.Range(0, 10),
                1 => w.Blueprints.Count + _rng.Range(0, 10),
                _ => _rng.Range(0, w.Blueprints.Count), // may be unbuildable by this unit, or an enhancement variant
            };
        return options[_rng.Range(0, options.Length)];
    }

    private int OtherArmy(SimWorld w)
    {
        if (_bad && _rng.Chance(0.4f)) return _rng.Chance(0.5f) ? -1 - _rng.Range(0, 5) : w.Armies.Length + _rng.Range(0, 5);
        return _rng.Range(0, w.Armies.Length);
    }
}
