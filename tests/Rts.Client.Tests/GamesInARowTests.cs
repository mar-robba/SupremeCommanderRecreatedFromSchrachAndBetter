using Rts.Client.Menus;
using Rts.Client.Persistence;
using Rts.Client.Rendering;
using Rts.Platform;
using Rts.Sim;
using Rts.Sim.Data;
using Rts.Sim.Persistence;

namespace Rts.Client.Tests;

/// <summary>
/// (VK6) Whole games one after the other on Vulkan as the menus start and end them (<see cref="GameSession"/>: ground, fog of war, units, effects, shields, what lies
/// flat on the screen), on the processor-only driver, without a window. <see cref="InterfaceSheetTests.Run"/> fails on a pipeline made after loading.
/// </summary>
[Collection("HotkeyTable")] // the doors are shared by the whole process
[Trait("Category", "slow")]
public class GamesInARowTests
{
    private static readonly BlueprintDb Db = BlueprintDb.LoadDirectory(DataPaths.UnitBlueprintDir);

    private enum Who { Player, Replay, Observer }

    /// <summary>Shields under fire, seen by <paramref name="who"/>; a screenshot's options: no sound, nothing of the mouse.</summary>
    private static GameSession Start(Who who)
    {
        var opt = ClientOptions.Parse(["--scene", "strategic:shields", "--seed", "42", "--hidden", "--screenshot", "none.png"]);
        var cfg = GameConfig.FromOptions(opt);
        Simulation sim = GameSession.CreateSimulation(Db, cfg, out int local);
        ReplayPlayer? replay = null;
        if (who == Who.Replay)
        {
            var info = GameInfo.ForSkirmish(cfg.ToSkirmish(out _), sim, local, cfg.Sandbox);
            var recorder = new ReplayRecorder(null);
            var pump = new FixedPump(new SimRunner(sim) { Hooks = recorder });
            for (int i = 0; i < 40 * FrameClock.FramesPerTick; i++) pump.Frame();
            replay = new ReplayPlayer(info, recorder.Snapshot(), Db, sim.World.Terrain);
            sim = replay.Sim;
        }
        var session = new GameSession(Db, sim, cfg, local, opt, replay: replay, observer: who == Who.Observer);
        // The frames step the sim, as with --fixed-clock: how many ticks a game has does not depend on the machine.
        session.Runner.Stop();
        session.Snapshots.Pump = new FixedPump(session.Runner);
        return session;
    }

    private static void Frames(GameSession session, int count)
    {
        for (int i = 0; i < count; i++)
        {
            GameWindow.BeginFrame();
            session.Frame(1 / 60f, interactive: false);
            GameWindow.EndFrame();
        }
    }

    [Fact]
    public void TenGamesLeaveNothingOnTheCard()
    {
        bool writes = GameRecording.AutoWriteReplays;
        GameRecording.AutoWriteReplays = false; // else each end writes a replay into the player's folder
        try
        {
            InterfaceSheetTests.Run(320, 200, frame =>
            {
                using var asInTheGame = new ShieldsDrawTests.OnVulkan();
                int after = 0;
                for (int game = 0; game <= 10; game++)
                {
                    var who = (Who)(game % 3);
                    using (GameSession session = Start(who))
                    {
                        for (int i = 0; i < 25 * FrameClock.FramesPerTick; i++) session.Snapshots.Update(); // the domes are up
                        Frames(session, 4);
                        var seen = session.Snapshots.Current;
                        Assert.True(seen.ShieldCount > 0 && seen.Shields[0].Up, $"game {game}: no dome in the picture");
                        Assert.True(session.Units!.Seen.Groups > 0 && session.Units.Shading.Groups > 0, $"game {game}: no unit in the picture, or none in the sun's shadow map");
                        Assert.True(seen.ViewArmy == (who == Who.Player ? session.LocalArmy : -1), $"game {game}, {who}: seen by army {seen.ViewArmy}");
                        Assert.Equal(who == Who.Player, session.Fog.Active);
                        if (game == 0) AWarmFrameAllocatesNothing(session);
                    }
                    if (game == 0) after = frame.Device.LiveResourceCount; // the first game brings what the program keeps
                    Assert.True(after == frame.Device.LiveResourceCount, $"after game {game}: {frame.Device.LiveResourceCount} things on the card, {after} after the first");
                }
            });
        }
        finally { GameRecording.AutoWriteReplays = writes; }
    }

    /// <summary>Per frame, older than this path and the same on OpenGL, all of them delegates and closures made at the call: AlertMonitor.Poll 128,
    /// FeedbackMarkers.Draw 88, GameAudio.DrawOverlay 88, CadDebug.DrawJoints 88. Everything else of a frame allocates nothing.</summary>
    private const int SharedWithOpenGl = 128 + 88 + 88 + 88;

    /// <summary>The sim is held: a tick is not a part of the frame, it runs on its own thread in a game.</summary>
    private static void AWarmFrameAllocatesNothing(GameSession session)
    {
        session.Runner.Paused = true;
        Frames(session, 60);
        long bytes = Allocations.Of(() => Frames(session, 10));
        Assert.True(bytes <= 10 * SharedWithOpenGl, $"{bytes} bytes in ten frames, {10 * SharedWithOpenGl} of them known");
    }
}
