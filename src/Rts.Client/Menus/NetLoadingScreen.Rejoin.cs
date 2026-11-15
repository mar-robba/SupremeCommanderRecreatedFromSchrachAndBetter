using Rts.Net.Session;
using Rts.Sim;
using Rts.Sim.Persistence;

namespace Rts.Client.Menus;

/// <summary>(12a-1) Joining a running game (a dropped player coming back, or a late observer): the world is the host's
/// captured state (downloaded in chunks), loaded like a multiplayer save; then the sim runs unthrottled through the
/// turns since the capture. The screen shows "Downloading n %" and "Catching up tick a / b" and goes in game when the
/// joiner has caught up.</summary>
public sealed partial class NetLoadingScreen
{
    /// <summary>Worker thread: waits for the captured state and decodes it (the replay goes on from the host's).</summary>
    private static (Simulation sim, ulong hash, Rts.Sim.Map.MapFile? map, LoadedGame? loaded) LoadRejoin(AppHost app, NetSession session, NetGame game)
    {
        var r = game.Rejoin!;
        if (!game.WaitRejoinState(300_000)) throw new InvalidOperationException(r.Error ?? "The game state did not arrive");
        var g = game.LoadRejoin(app.Db, session.MapDir);
        return (g.Sim, g.Sim.StateHash(), null, g);
    }

    /// <summary>The stage line of a joiner (null = not joining a running game).</summary>
    private string? RejoinStage()
    {
        if (_game.Rejoin is not { } r) return null;
        if (!_task.IsCompleted)
            return r.Ready ? "Loading the game state…"
                : r.TotalBytes > 0 ? $"Downloading the game state {r.Download * 100:0} % ({r.TotalBytes / 1024} KB)"
                : "Waiting for the host to capture the game…";
        if (_session == null) return "Preparing graphics…";
        if (!_goSeen) return "Checking the game state with the host…";
        return $"Catching up: tick {_session.Runner.Tick} / {_game.CatchUpTarget}";
    }

    private string Title => _game.Rejoin is { AsPlayer: true } ? "Rejoining the game"
        : _game.Rejoin != null ? "Joining the game as an observer"
        : _game.Start.Lobby.IsLoad ? "Loading multiplayer save" : "Starting multiplayer game";
}
