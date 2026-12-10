using Raylib_cs;
using Rts.Client.UI;

namespace Rts.Client.Menus;

/// <summary>Main menu: Skirmish, Settings, Quit over the animated map backdrop.</summary>
public sealed class MainMenuScreen : IScreen
{
    private readonly AppHost _app;

    private int _frames;

    public MainMenuScreen(AppHost app) => _app = app;

    public void Frame(float dt)
    {
        _app.Backdrop.Draw(dt);
        MenuUi.BeginFrame();
        int big = Ui.F(54);
        // Start higher on short windows so the last entry stays above the footer line (8 entries).
        float x = Ui.P(80), y = MathF.Min(Ui.Sh * 0.17f, Ui.Sh - Ui.P(44) - big - Ui.P(70) - 8 * Ui.P(66));

        Ui.TextShadow("RTS", x, y, big, Ui.TextColor, true);
        float tw = Ui.Measure("RTS", big, true);
        Raylib.DrawRectangle((int)x, (int)(y + big + Ui.P(4)), (int)(tw + Ui.P(150)), (int)Ui.P(3), Ui.Accent);
        Ui.TextShadow("SUPREME COMMANDER-LIKE STRATEGY", x, y + big + Ui.P(14), Ui.F(14), Ui.TextDim, true);

        float w = Ui.P(330), h = Ui.P(56), gap = Ui.P(10);
        float by = y + big + Ui.P(70);
        if (MenuUi.MenuEntry(Ui.R(x, by, w, h), "Skirmish", "Play against AI on a generated map")) _app.Go(new SkirmishSetupScreen(_app));
        by += h + gap;
        if (MenuUi.MenuEntry(Ui.R(x, by, w, h), "Multiplayer", "Host or join a game over the network")) _app.Go(new MultiplayerScreen(_app));
        by += h + gap;
        if (MenuUi.MenuEntry(Ui.R(x, by, w, h), "Sandbox", "Test freely: spawn anything, cheats, nukes")) _app.Go(new SkirmishSetupScreen(_app, sandbox: true));
        by += h + gap;
        if (MenuUi.MenuEntry(Ui.R(x, by, w, h), "Load Game", "Continue a saved game")) _app.Go(new SaveListScreen(_app, replays: false));
        by += h + gap;
        if (MenuUi.MenuEntry(Ui.R(x, by, w, h), "Replays", "Watch recorded games")) _app.Go(new SaveListScreen(_app, replays: true));
        by += h + gap;
        if (MenuUi.MenuEntry(Ui.R(x, by, w, h), "Unit Database", "Every unit of every faction: cards, matchups")) _app.Go(new UnitDatabaseScreen(_app)); // (I4)
        by += h + gap;
        if (MenuUi.MenuEntry(Ui.R(x, by, w, h), "Settings", "Volume, fullscreen, resolution")) _app.Go(new SettingsScreen(_app));
        by += h + gap;
        if (MenuUi.MenuEntry(Ui.R(x, by, w, h), "Quit", "Back to the desktop")) _app.QuitRequested = true;

        if (CrashLog.PreviousCrash is string crashLog) // the previous run crashed (CrashLog): say where the log is
            Ui.Text("The game crashed last time: " + crashLog, x, Ui.Sh - Ui.P(34), Ui.F(11), Ui.Warn);
        else
            Ui.Text("Prototype · C# / .NET 10 · raylib", x, Ui.Sh - Ui.P(34), Ui.F(11), Ui.TextFaint);
        string version = AppVersion.Label;
        Ui.Text(version, Ui.Sw - Ui.Measure(version, Ui.F(11)) - Ui.P(24), Ui.Sh - Ui.P(34), Ui.F(11), Ui.TextFaint);
        if (MenuUi.Key(KeyboardKey.Enter) || MenuUi.Key(KeyboardKey.KpEnter) || (_app.Options.FlowTest && ++_frames == 20))
            _app.Go(new SkirmishSetupScreen(_app));
        Ui.DrawTooltip();
    }

    public void Dispose() { }
}
