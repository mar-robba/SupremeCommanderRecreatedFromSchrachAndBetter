using System.Reflection;
using Rts.Client.Menus;
using Rts.Client.Rendering;
using Rts.Platform;
using Rts.Platform.Media;
using Rts.Sim;
using Rts.Sim.Data;

namespace Rts.Client.Tests;

/// <summary>
/// (VK7) Every option of the settings menu that changes the picture does so on Vulkan, while the game runs, and turning it back brings the first picture back.
/// One game on the processor-only driver, held still, seen through <see cref="GameSession.Frame"/> as the player sees it.
/// </summary>
[Collection("HotkeyTable")] // the doors are shared by the whole process
[Trait("Category", "slow")]
public class SettingsOnVulkanTests
{
    /// <summary>An option, another value for it, and the share of the picture (in thousandths) that has to change with the camera at this distance.</summary>
    private static readonly (string Option, object Value, float Distance, double Least)[] Seen =
    [
        (nameof(AppSettings.Shadows), false, 40, 1),
        (nameof(AppSettings.TerrainShadows), false, 150, 5),
        (nameof(AppSettings.TerrainDetail), 3, 150, 5),
        (nameof(AppSettings.UnitLod), false, 150, 0.1),
        (nameof(AppSettings.PostFxQuality), 0, LastDistance, 5), // not in the menu, but in the settings file
        (nameof(AppSettings.RenderScale), 0.5f, 40, 5), // the same
        (nameof(AppSettings.UiScale), 1.5f, 40, 20),
        (nameof(AppSettings.HudLayout), 1, 40, 20),
        (nameof(AppSettings.HudHide), (int)UI.HudHide.Minimap, 40, 20),
        (nameof(AppSettings.TeamPalette), 1, 40, 0.5),
        (nameof(AppSettings.AlwaysHealthBars), true, 40, 0.5),
        (nameof(AppSettings.RangeRings), false, 40, 0.5),
        (nameof(AppSettings.MinimapSize), 1.5f, 40, 20),
        (nameof(AppSettings.MinimapZoom), 3f, 40, 10),
        (nameof(AppSettings.MinimapResources), false, 40, 0.1),
        (nameof(AppSettings.MinimapUnits), false, 40, 0.1),
        (nameof(AppSettings.MinimapTrees), true, 40, 0.1),
    ];

    /// <summary>The lowest quality puts out the trails and the lights, which come back only with time: tried last, and not asked to come back.</summary>
    private const float LastDistance = 41;

    /// <summary>What no still picture of a game can show: sound, input, the lobby's choices; <c>HudCentreBand</c> needs a screen wider than 16:9, and the window's own
    /// (size, full screen, VSync, frame cap) are tried by <c>LAB resize</c> and <c>SwapchainTests</c>. The amount of particles is <see cref="FewerParticlesAreMade"/>.</summary>
    private static readonly string[] NotSeen =
    [
        nameof(AppSettings.MasterVolume), nameof(AppSettings.SfxVolume), nameof(AppSettings.MusicVolume), nameof(AppSettings.VoiceOn), nameof(AppSettings.UnitResponses),
        nameof(AppSettings.VoiceVolume), nameof(AppSettings.UiVolume), nameof(AppSettings.AmbienceVolume), nameof(AppSettings.AudioMixer),
        nameof(AppSettings.MapSize), nameof(AppSettings.Preset), nameof(AppSettings.WaterAmount), nameof(AppSettings.PlayerName), nameof(AppSettings.JoinAddress), nameof(AppSettings.HostPort),
        nameof(AppSettings.EdgeScroll), nameof(AppSettings.PanSpeed), nameof(AppSettings.ZoomSpeed), nameof(AppSettings.ZoomMode), nameof(AppSettings.Autosave), nameof(AppSettings.KeyBindings),
        nameof(AppSettings.Fullscreen), nameof(AppSettings.Width), nameof(AppSettings.Height), nameof(AppSettings.VSync), nameof(AppSettings.FpsCap),
        nameof(AppSettings.HudCentreBand), nameof(AppSettings.ParticleQuality),
    ];

    private static readonly BlueprintDb Db = BlueprintDb.LoadDirectory(DataPaths.UnitBlueprintDir);

    private static T Part<T>(GameSession session, string field) => (T)typeof(GameSession).GetField(field, BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(session)!;

    private static PropertyInfo Property(string option) => typeof(AppSettings).GetProperty(option)!;

    [Fact]
    public void NoOptionIsForgotten()
    {
        var named = Seen.Select(o => o.Option).Concat(NotSeen).Order();
        Assert.Equal(typeof(AppSettings).GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(p => p.CanWrite).Select(p => p.Name).Order(), named);
    }

    [Fact]
    public void EveryOptionChangesThePictureAndBack() => InAGame((frame, session, window) =>
    {
        AppSettings now = AppSettings.Current;
        Frames(session, 1, 0);
        List<string> faults = [];
        foreach (var here in Seen.GroupBy(o => o.Distance).OrderBy(g => g.Key == LastDistance))
        {
            var focus = session.Ctx.Camera.Focus;
            session.Ctx.Camera.LookAt(focus.X, focus.Z, here.Key);
            Picture first = Still(frame, session);
            foreach (var (option, value, _, least) in here)
            {
                var property = Property(option);
                object was = property.GetValue(now)!;
                Assert.NotEqual(was, value);
                property.SetValue(now, value);
                GraphicsSettings.Apply(now);
                double changed = Changed(first, Still(frame, session));
                property.SetValue(now, was);
                GraphicsSettings.Apply(now);
                double left = Changed(first, Still(frame, session));
                if (changed < least || left > 0 && here.Key != LastDistance) faults.Add($"{option} = {value} at {here.Key}: {changed:F2} thousandths of the picture change, {left:F2} stay after turning it back");
            }
        }
        FewerParticlesAreMade(session, window, faults);
        Assert.True(faults.Count == 0, string.Join("\n", faults));
    });

    private static void FewerParticlesAreMade(GameSession session, SizeOnlyWindow window, List<string> faults)
    {
        var effects = Part<EffectsRenderer>(session, "_fx");
        (session.Runner.Paused, window.Stopped) = (false, null);
        int Most()
        {
            int most = 0;
            for (int i = 0; i < 24; i++) { Frames(session, 1, 1 / 20f); most = Math.Max(most, effects.ParticleCount); }
            return most;
        }
        int With(int quality)
        {
            AppSettings.Current.ParticleQuality = quality;
            GraphicsSettings.Apply(AppSettings.Current);
            Frames(session, 40, 1 / 10f); // what was there burns out
            return Most();
        }
        int full = AppSettings.Current.ParticleQuality, all = Most(), few = With(0), again = With(full); // again: the fight may just die down
        if (Math.Min(all, again) <= 100 || few >= Math.Min(all, again) * 0.7) faults.Add($"{all} particles with all of them, {few} with a third, {again} with all again");
    }

    /// <summary>A small fight on hills under a low sun, after four seconds, with my tanks selected; then the clock stands.</summary>
    private static void InAGame(Action<VulkanFrame, GameSession, SizeOnlyWindow> body)
    {
        bool writes = Persistence.GameRecording.AutoWriteReplays;
        Persistence.GameRecording.AutoWriteReplays = false; // else the end writes a replay into the player's folder
        var doors = (UserInput.Backend, UserInput.Cursor, UserInput.Clipboard, Draw3D.Backend);
        string before = System.Text.Json.JsonSerializer.Serialize(AppSettings.Current);
        try
        {
            var window = new SizeOnlyWindow();
            Draw3D.Backend = new VulkanDraw3D(); // before the window opens, as Gfx.Choose does: the frame draws the shapes of the one it finds then
            InterfaceSheetTests.Run(640, 360, frame =>
            {
                using var asInTheGame = new ShieldsDrawTests.OnVulkan();
                UI.Ui.ForgetLetters(); // of another test's window
                var nobody = new NoInput();
                (UserInput.Backend, UserInput.Cursor, UserInput.Clipboard) = (nobody, nobody, nobody);
                var opt = ClientOptions.Parse(["--sandbox", "--nofog", "--seed", "42", "--preset", "highlands", "--sun-elevation", "15", "--hidden", "--screenshot", "none.png",
                    "--camera", "128,128,40", "--exec", "spawn tank 14 enemy at 137,128; spawn tank 14 me at 119,128; spawn mobile_artillery 4 enemy at 142,124; panel off"]);
                var cfg = GameConfig.FromOptions(opt);
                Simulation sim = GameSession.CreateSimulation(Db, cfg, out int local);
                using var session = new GameSession(Db, sim, cfg, local, opt);
                session.Runner.Stop();
                session.Snapshots.Pump = new FixedPump(session.Runner);
                GraphicsSettings.Apply(AppSettings.Current);
                Frames(session, 3, 1 / 60f); // the console's commands
                for (int i = 0; i < 38 * FrameClock.FramesPerTick; i++) session.Snapshots.Update(); // the fight begins, nothing is drawn
                Frames(session, 12, 1 / 60f);
                var seen = session.Snapshots.Current;
                for (int i = 0; i < seen.UnitCount; i++) // the tanks, for the range rings
                    if (seen.Units[i].Army == local && Db[seen.Units[i].Bp].Id == "uef_t1_tank") Part<Input.SelectionController>(session, "_selection").Selected.Add(new(seen.Units[i].Index, seen.Units[i].Gen));
                session.Runner.Paused = true;
                window.Stopped = window.Time();
                body(frame, session, window);
            }, window: window);
        }
        finally
        {
            UI.Ui.ForgetLetters();
            Persistence.GameRecording.AutoWriteReplays = writes;
            (UserInput.Backend, UserInput.Cursor, UserInput.Clipboard, Draw3D.Backend) = doors;
            var old = System.Text.Json.JsonSerializer.Deserialize<AppSettings>(before)!;
            foreach (string option in Seen.Select(o => o.Option).Concat(NotSeen)) Property(option).SetValue(AppSettings.Current, Property(option).GetValue(old));
            GraphicsSettings.Apply(AppSettings.Current);
            TerrainRenderer.SetSunElevation(null); // --sun-elevation stays for the whole process: the shadows of later tests would fall elsewhere
        }
    }

    private static void Frames(GameSession session, int count, float dt)
    {
        for (int i = 0; i < count; i++)
        {
            GameWindow.BeginFrame();
            session.Frame(dt, interactive: true);
            GameWindow.EndFrame();
        }
    }

    /// <summary>The picture after two frames without time: the first takes the new option in.</summary>
    private static Picture Still(VulkanFrame frame, GameSession session)
    {
        Frames(session, 2, 0);
        GameWindow.BeginFrame();
        session.Frame(0, interactive: true);
        Picture picture = frame.ReadScreen();
        GameWindow.EndFrame();
        return picture;
    }

    private static double Changed(Picture a, Picture b)
    {
        int changed = 0;
        for (int i = 0; i < a.Rgba.Length; i += 4)
            if (Math.Abs(a.Rgba[i] - b.Rgba[i]) > 8 || Math.Abs(a.Rgba[i + 1] - b.Rgba[i + 1]) > 8 || Math.Abs(a.Rgba[i + 2] - b.Rgba[i + 2]) > 8) changed++;
        return 4000.0 * changed / a.Rgba.Length;
    }
}
