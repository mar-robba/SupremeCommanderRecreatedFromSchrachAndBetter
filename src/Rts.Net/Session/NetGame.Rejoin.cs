using Rts.Net.Lockstep;
using Rts.Sim;
using Rts.Sim.Data;
using Rts.Sim.Orders;
using Rts.Sim.Persistence;

namespace Rts.Net.Session;

/// <summary>(12a-1) A joiner's download of the running game (architecture/multiplayer.md "Reconnect and late join").</summary>
public sealed class RejoinState
{
    /// <summary>Tick of the captured state; every turn after it comes from the host.</summary>
    public readonly int CaptureTick;
    /// <summary>True = this peer is a dropped player coming back (it observes until the host announces its return).</summary>
    public readonly bool AsPlayer;
    public readonly RejoinTable Table;
    internal byte[]? Buffer;
    internal long ReceivedBytes;
    internal ulong Hash;
    private volatile bool _ready;
    public long TotalBytes { get; internal set; }
    public bool Ready { get => _ready; internal set => _ready = value; }
    public string? Error { get; internal set; }
    /// <summary>0..1 of the state download.</summary>
    public float Download => TotalBytes <= 0 ? 0 : (float)Interlocked.Read(ref ReceivedBytes) / TotalBytes;
    public byte[]? Bytes => Ready ? Buffer : null;

    internal RejoinState(int captureTick, bool asPlayer, RejoinTable table)
    {
        CaptureTick = captureTick;
        AsPlayer = asPlayer;
        Table = table;
    }
}

public sealed partial class NetGame
{
    private enum BacklogKind : byte { Turn, Decoded, Drop, Return, DefeatAt, RunTo }

    /// <summary>Something that arrived before the hooks existed (applied in arrival order by <see cref="CreateHooks"/>).</summary>
    private readonly record struct Backlog(BacklogKind Kind, int Turn, int Tick, byte[]? Payload, Command[]? Cmds, DropAction Action, bool Command);

    private readonly List<Backlog> _backlog = new();
    /// <summary>Host: the tick of the capture in flight (-1 = none).</summary>
    private volatile int _captureTick = -1;
    /// <summary>Host: army defeated flags as of the last step (sim thread writes, the session reads).</summary>
    private volatile bool[] _defeated = [];
    private volatile bool _catchingUp;
    private bool _caughtUpSent;

    /// <summary>(12a-1) Set on a peer that joined the running game (null = it was there from the start).</summary>
    public RejoinState? Rejoin { get; internal set; }

    /// <summary>A joiner steps the turns it got as fast as it can (no throttle, no pause) until it reaches them.</summary>
    public bool CatchingUp => _catchingUp;

    /// <summary>The tick a joiner catches up to (the turns of every needed player are in up to it).</summary>
    public int CatchUpTarget => Hooks?.ReadyTick() ?? Rejoin?.CaptureTick ?? 0;

    internal bool ArmyDefeated(int army)
    {
        var d = _defeated;
        return (uint)army < (uint)d.Length && d[army];
    }

    /// <summary>Under the game lock, from <see cref="CreateHooks"/>.</summary>
    private void SetupRejoin(LockstepHooks h)
    {
        h.Stepped = OnStepped;
        _session.HooksCreated(h);
        if (Rejoin is not { } r) return;
        h.ApplyTable(r.Table);
        _catchingUp = true;
    }

    /// <summary>Under the game lock.</summary>
    private void ReplayBacklog(LockstepHooks h)
    {
        foreach (var b in _backlog)
            switch (b.Kind)
            {
                case BacklogKind.Turn: h.AddTurn(b.Turn, b.Tick, b.Payload!); break;
                case BacklogKind.Decoded: h.AddTurnDecoded(b.Turn, b.Tick, b.Cmds!); break;
                case BacklogKind.Drop: h.Drop(b.Turn, b.Tick, b.Action, b.Command); break;
                case BacklogKind.Return: h.Return(b.Turn, b.Tick); break;
                case BacklogKind.DefeatAt: h.DefeatAt(b.Turn, b.Tick); break;
                case BacklogKind.RunTo: h.ScheduleSave(b.Tick); break;
            }
        _backlog.Clear();
    }

    private void AddRejoinTurn(int turn, int tick, byte[] payload)
    {
        if (tick <= Rejoin!.CaptureTick) return; // in the captured state already
        var cmds = TurnCodec.Decode(payload);
        lock (_lock)
            if (Hooks == null) { _backlog.Add(new Backlog(BacklogKind.Decoded, turn, tick, null, cmds, default, false)); return; }
        Hooks.AddTurnDecoded(turn, tick, cmds);
    }

    /// <summary>The host announced that a dropped player's turns are needed again from <paramref name="firstTick"/>.</summary>
    internal bool ApplyReturn(int turn, int firstTick)
    {
        lock (_lock)
        {
            if (Hooks != null) return Hooks.Return(turn, firstTick);
            _backlog.Add(new Backlog(BacklogKind.Return, turn, firstTick, null, null, default, false));
            return true;
        }
    }

    /// <summary>The grace time of a dropped player ended: its army is defeated at <paramref name="tick"/>.</summary>
    internal void ApplyDefeatAt(int turn, int tick)
    {
        lock (_lock)
        {
            if (Hooks != null) Hooks.DefeatAt(turn, tick);
            else _backlog.Add(new Backlog(BacklogKind.DefeatAt, turn, tick, null, null, DropAction.Defeat, true));
        }
    }

    /// <summary>A paused game steps up to <paramref name="tick"/> (the host captures the state there for a joiner).</summary>
    internal void RunTo(int tick)
    {
        lock (_lock)
        {
            if (Hooks != null) Hooks.ScheduleSave(tick);
            else _backlog.Add(new Backlog(BacklogKind.RunTo, 0, tick, null, null, default, false));
        }
        ApplyPause();
    }

    /// <summary>Host: schedules the capture for a joiner (the sim thread captures after stepping the returned tick).</summary>
    internal int ScheduleCapture(out RejoinTable table)
    {
        var h = Hooks ?? throw new InvalidOperationException("no hooks");
        int t = h.ScheduleCapture(out table);
        _captureTick = t;
        ApplyPause();
        return t;
    }

    internal bool CaptureInFlight => _captureTick >= 0;

    /// <summary>Host, sim thread, right after the step to <paramref name="tick"/>.</summary>
    private void CaptureForRejoin(Simulation sim, int tick)
    {
        _captureTick = -1;
        SaveGame.Captured c;
        ulong hash;
        try
        {
            c = CaptureSave?.Invoke(sim, "Rejoin") ?? SaveGame.Capture(sim, new GameInfo(), null, "Rejoin");
            if (c.Info.Map != null) c.Terrain = null; // (E13) the joiner runs this build: it regenerates (smaller transfer)
            hash = sim.StateHash();
        }
        catch (Exception e)
        {
            _session.RejoinCaptured(this, tick, null, 0, "capture failed: " + e.Message);
            return;
        }
        Task.Run(() =>
        {
            try { _session.RejoinCaptured(this, tick, SaveGame.Encode(c), hash, null); }
            catch (Exception e) { _session.RejoinCaptured(this, tick, null, 0, "capture failed: " + e.Message); }
        });
    }

    /// <summary>Sim thread, after every step.</summary>
    private void OnStepped(Simulation sim)
    {
        var armies = sim.World.Armies;
        var d = _defeated;
        if (d.Length != armies.Length) d = new bool[armies.Length];
        for (int a = 0; a < armies.Length; a++) d[a] = armies[a].Defeated;
        _defeated = d;
        if (!_catchingUp || Hooks is not { } h) return;
        int tick = sim.World.Tick;
        if (h.ReadyTick() - tick > h.Delay + 3)
        {
            if (_runner is { } r) r.Speed = 1000f; // as fast as the machine can
            return;
        }
        _catchingUp = false;
        if (_runner is { } run) run.Speed = Speed;
        ApplyPause();
        if (_caughtUpSent) return;
        _caughtUpSent = true;
        _session.ReportRejoinStatus(this, RejoinStatusKind.CaughtUp, 0, tick, "");
    }

    /// <summary>Joiner: builds the simulation from the downloaded state (pure sim work: safe on a background thread).</summary>
    public LoadedGame LoadRejoin(BlueprintDb db, string? mapDir = null)
    {
        var r = Rejoin ?? throw new InvalidOperationException("not a rejoin");
        var bytes = r.Bytes ?? throw new InvalidOperationException("the game state is not here yet");
        var map = NetGameSetup.LoadMap(Start, mapDir);
        var g = SaveGame.Decode(bytes, db, map);
        if (g.Sim.World.Tick != r.CaptureTick) throw new SaveFormatException($"The game state is at tick {g.Sim.World.Tick}, the host said {r.CaptureTick}");
        return g;
    }

    /// <summary>Joiner: waits until the state is downloaded (false = timeout, refused or connection closed).</summary>
    public bool WaitRejoinState(int timeoutMs)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (Rejoin is { Ready: false, Error: null } && sw.ElapsedMilliseconds < timeoutMs && _session.Phase != NetPhase.Closed) Thread.Sleep(5);
        return Rejoin is { Ready: true };
    }
}

/// <summary>(12a-1) Joiner → host progress (MsgType.RejoinStatus).</summary>
public enum RejoinStatusKind : byte { Receiving = 0, Loaded = 1, CaughtUp = 2, Failed = 3 }
