using Rts.Net.Lockstep;
using Rts.Sim;
using Rts.Sim.Persistence;

namespace Rts.Net.Session;

/// <summary>
/// (E12) What a peer does after a desync: at the dump tick the host chose (<see cref="LockstepHooks.ScheduleDumpAfterTurns"/>,
/// sent in the Desync message) it writes its whole state as a save file (<c>desync_&lt;time&gt;_t&lt;tick&gt;_&lt;name&gt;.rtssave</c>
/// in <see cref="NetSession.DesyncDir"/>, by default next to the replays) and its Hash message of that tick carries the
/// per-system sub-hashes; the host compares them and announces the differing systems
/// (<see cref="DesyncSystems"/>). Two dumps of one tick go into <c>Rts.Bench -- desync a b</c> (the first differing
/// field paths).
/// </summary>
public sealed partial class NetGame
{
    private int _dumpTick = -1;

    /// <summary>The desync dump tick (-1 = none scheduled).</summary>
    public int DesyncDumpTick => _dumpTick;

    /// <summary>Full path of this peer's desync dump once written (null before).</summary>
    public string? DesyncDumpPath { get; private set; }

    /// <summary>The differing systems per peer, as the host announced them ("Bob: props; Ann: units"; "" before).</summary>
    public string DesyncSystems { get; private set; } = "";

    /// <summary>Under the game lock, from <see cref="CreateHooks"/>.</summary>
    private void SetupDesync(LockstepHooks h)
    {
        h.DumpDue = OnDumpDue;
        if (_dumpTick >= 0) h.ScheduleDump(_dumpTick);
    }

    /// <summary>Schedules this peer's dump at <paramref name="tick"/> (the host's order; the host after picking it).
    /// The first order counts. False when this peer had already passed the tick (no dump then).</summary>
    internal bool ScheduleDesyncDump(int tick)
    {
        lock (_lock)
        {
            if (_dumpTick >= 0) return _dumpTick == tick;
            _dumpTick = tick;
            return Hooks == null || Hooks.ScheduleDump(tick);
        }
    }

    /// <summary>The host's announcement of the differing systems (replaces the earlier text). True when it changed.</summary>
    internal bool SetDesyncSystems(string systems)
    {
        lock (_lock)
        {
            if (systems.Length == 0 || systems == DesyncSystems) return false;
            DesyncSystems = systems;
            return true;
        }
    }

    /// <summary>Sim thread: capture at the dump tick, encode and write on a worker (the game goes on meanwhile).</summary>
    private void OnDumpDue(Simulation sim, int tick, ulong[] parts)
    {
        SaveGame.Captured c;
        try { c = SaveGame.Capture(sim, new GameInfo(), null, $"Desync dump t{tick}"); }
        catch (Exception e) { Console.Error.WriteLine($"desync dump capture failed: {e.Message}"); return; }
        string dir = _session.DesyncDir;
        string name = SaveStore.Sanitize(_session.LocalName.Length > 0 ? _session.LocalName : "peer");
        string file = $"desync_{DateTime.Now:yyyyMMdd_HHmmss}_t{tick}_{name}{SaveStore.SaveExt}";
        Task.Run(() =>
        {
            try
            {
                var bytes = SaveGame.Encode(c);
                Directory.CreateDirectory(dir);
                string path = Path.GetFullPath(Path.Combine(dir, file));
                SaveStore.WriteAtomic(path, bytes);
                DesyncDumpPath = path;
                _session.RaiseDesyncEvent(new DesyncDumpEvent(tick, path));
            }
            catch (Exception e) { Console.Error.WriteLine($"desync dump not written: {e.Message}"); }
        });
    }
}

public abstract partial class NetSession
{
    /// <summary>(E12) Folder of the desync dumps (default: the replays folder, where the desync replay goes too).</summary>
    public string DesyncDir = SaveStore.ReplaysDir;

    internal void RaiseDesyncEvent(NetEvent e) => Raise(e);

    /// <summary>The Hash message body (<see cref="Wire.MsgType.Hash"/>).</summary>
    internal static void WriteHash(ByteWriter w, int tick, ulong hash, ulong[]? parts)
    {
        w.VarU((ulong)tick);
        w.Raw(hash);
        w.VarU((ulong)(parts?.Length ?? 0));
        if (parts != null) foreach (ulong p in parts) w.Raw(p);
    }

    /// <summary>Reads a Hash message body; parts = null when the peer sent none.</summary>
    internal static (int tick, ulong hash, ulong[]? parts) ReadHash(ByteReader r)
    {
        int tick = r.Count(int.MaxValue);
        ulong hash = r.Raw<ulong>();
        int n = r.Count(64);
        ulong[]? parts = n > 0 ? new ulong[n] : null;
        for (int i = 0; i < n; i++) parts![i] = r.Raw<ulong>();
        return (tick, hash, parts);
    }
}
