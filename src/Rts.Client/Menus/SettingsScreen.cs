using Rts.Platform;
using Rts.Client.UI;

namespace Rts.Client.Menus;

/// <summary>Settings, three tabs: Audio &amp; Display (volumes applied live to the app-wide audio, fullscreen
/// (borderless), window resolution), Graphics (shadows, particles, terrain detail, VSync, FPS cap, UI scale) and
/// Gameplay (edge scroll, pan / zoom speed, autosave). Everything applies immediately (<see cref="GraphicsSettings"/>)
/// and is saved when the screen closes. Opened from the pause menu it owns the paused game (<c>returnTo</c>): Back
/// returns to it.</summary>
public sealed partial class SettingsScreen : IScreen
{
    public static readonly string[] TabNames = ["Audio & Display", "Graphics", "Gameplay", "Minimap", "Keys"];
    /// <summary>Selected tab (kept for the session; <c>--settings-tab</c> sets it for screenshots).</summary>
    public static int Tab;

    private readonly AppHost _app;
    private readonly AppSettings _s = AppSettings.Current;
    private readonly IScreen? _returnTo;
    private bool _returned;
    private bool _dirty;
    private readonly KeyBindingsScreen _keys = new(); // (10b-1) Keys tab

    public SettingsScreen(AppHost app, IScreen? returnTo = null)
    {
        _app = app;
        _returnTo = returnTo;
    }

    public static int ParseTab(string s) => s.ToLowerInvariant() switch
    {
        "audio" or "display" => 0,
        "graphics" => 1,
        "gameplay" => 2,
        "minimap" => 3,
        "keys" => 4,
        _ => throw new ArgumentException("unknown settings tab " + s + " (audio, graphics, gameplay, minimap, keys)"),
    };

    // Layout of the current frame.
    private float _lx, _cx, _cw, _rowH, _ry, _rowW, _gap;

    public void Frame(float dt)
    {
        _app.Backdrop.Draw(dt, 0.75f);
        MenuUi.BeginFrame();
        bool keysTab = Tab == 4, keysBusy = _keys.Capturing; // (10b-1) bigger panel; Esc belongs to the key capture
        float panelW = Ui.P(keysTab ? 820 : 620), panelH = Ui.P(340), tabsH = Ui.P(30);
        if (Tab == 2) panelH = Ui.P(GameplayRows * 39 + 31); // (I3) 20 top + rows of 30 + 9 gap + 20 bottom
        if (Tab == 0) panelH = Ui.P(AudioRows * 39 + 31); // (I10) 11 rows
        if (keysTab) panelH = MathF.Max(panelH, MathF.Min(Ui.P(560), Ui.Sh - Ui.P(72) - tabsH - Ui.P(90) - Ui.P(16)));
        float x = Ui.P(80);
        // Title, tabs, panel, Back button; moved up when a large UI scale would push the button off a small window.
        float total = Ui.P(72) + tabsH + Ui.P(10) + panelH + Ui.P(20) + Ui.P(40);
        float y = MathF.Max(Ui.P(8), MathF.Min(Ui.Sh * 0.12f, Ui.Sh - total - Ui.P(8)));
        MenuUi.ScreenTitle("Settings", "Changes apply immediately and are saved", x, y);

        int tab = MenuUi.Segmented(Ui.R(x, y + Ui.P(72), Ui.P(560), tabsH), TabNames, Math.Clamp(Tab, 0, TabNames.Length - 1), true, 12.5f);
        Tab = tab;

        var panel = Ui.R(x, y + Ui.P(72) + tabsH + Ui.P(10), panelW, panelH);
        Ui.Panel(panel);
        _lx = panel.X + Ui.P(20);
        _cx = panel.X + Ui.P(210);
        _cw = panel.X + panel.Width - Ui.P(20) - _cx;
        _rowW = panel.Width - Ui.P(40);
        _rowH = Ui.P(30);
        _ry = panel.Y + Ui.P(20);
        _gap = Ui.P(tab is 0 or 1 or 2 ? 9 : 14); // Graphics has 8 rows, Audio AudioRows (I10, taller panel), Gameplay GameplayRows (taller panel)

        switch (tab)
        {
            case 0: AudioDisplayTab(); break;
            case 1: GraphicsTab(); break;
            case 3: MinimapTab(); break;
            case 4: _keys.Draw(panel); break;
            default: GameplayTab(); break;
        }

        string back = _returnTo != null ? "Back to Game" : "Back";
        if (MenuUi.BigButton(Ui.R(x, panel.Y + panel.Height + Ui.P(20), Ui.P(160), Ui.P(40)), back, !keysBusy) && !keysBusy || !keysBusy && !_keys.Capturing && MenuUi.KeyPressed(Key.Escape)) Back();
        Ui.DrawTooltip();
    }

    // ------------------------------------------------------------------ tabs

    private void AudioDisplayTab()
    {
        float master = VolumeRow(1, "Master volume", _s.MasterVolume);
        float sfx = VolumeRow(2, "Effects volume", _s.SfxVolume);
        float music = VolumeRow(3, "Music volume", _s.MusicVolume);
        float amb = VolumeRow(7, "Ambience volume", _s.AmbienceVolume); // (I10) wind, biome bed
        float ui = VolumeRow(8, "Interface volume", _s.UiVolume);
        if (master != _s.MasterVolume || sfx != _s.SfxVolume || music != _s.MusicVolume || amb != _s.AmbienceVolume || ui != _s.UiVolume)
        {
            (_s.MasterVolume, _s.SfxVolume, _s.MusicVolume, _s.AmbienceVolume, _s.UiVolume) = (master, sfx, music, amb, ui);
            _s.ApplyVolume(_app.Audio.Settings);
            _dirty = true;
        }
        VoiceRows(); // (11b-1) SettingsScreen.Voice.cs
        Row("Audio mixer", "On: buses, distance muffling, reverb, ducking under the announcer,\nadaptive battle music and biome ambience. Off: the simpler pre-mixer\nsound path for a weak machine. Applies at the next start.");
        bool mix = ToggleControl(_s.AudioMixer); // (I10)
        if (mix != _s.AudioMixer) { _s.AudioMixer = mix; _dirty = true; }
        NextRow();

        Row("Fullscreen", "Borderless window covering the whole monitor.");
        bool fs = MenuUi.Toggle(Ui.R(_cx, _ry, Ui.P(90), _rowH), _s.Fullscreen);
        if (fs != _s.Fullscreen)
        {
            _s.Fullscreen = fs;
            _s.ApplyFullscreen();
            if (!fs) _s.ApplyResolution();
            _dirty = true;
        }
        NextRow();

        Row("Resolution", "Window size when fullscreen is off.");
        var res = AppSettings.Resolutions;
        int cur = Array.FindIndex(res, r => r.w == _s.Width && r.h == _s.Height);
        int sel = MenuUi.Segmented(Ui.R(_cx, _ry, _cw, _rowH), res.Select(r => $"{r.w}×{r.h}").ToArray(), cur, !_s.Fullscreen, 11f);
        if (sel != cur && sel >= 0)
        {
            (_s.Width, _s.Height) = res[sel];
            _s.ApplyResolution();
            _dirty = true;
        }
        if (_s.Fullscreen) Note("Window resolution is used when fullscreen is off.");
    }

    private void GraphicsTab()
    {
        Row("Shadows", "Unit shadows on the terrain, props and other units.\nOff saves a depth pass every frame.");
        bool shadows = ToggleControl(_s.Shadows);
        if (shadows != _s.Shadows) { _s.Shadows = shadows; Changed(); }
        NextRow();

        Row("Particles", "Amount of explosion, smoke, spark and wake particles.\nHigh = full effects; Low = about a third.");
        int pq = MenuUi.Segmented(Ui.R(_cx, _ry, Ui.P(240), _rowH), GraphicsSettings.ParticleNames, _s.ParticleQuality);
        if (pq != _s.ParticleQuality) { _s.ParticleQuality = pq; Changed(); }
        NextRow();

        Row("Terrain detail", "Terrain mesh resolution. Auto picks the detail per chunk from its distance;\n"
            + "Max..Low force one level everywhere (Max = full detail, Low = cheapest).");
        bool lodCli = GraphicsSettings.TerrainLodFromCli;
        int td = MenuUi.Segmented(Ui.R(_cx, _ry, _cw, _rowH), GraphicsSettings.TerrainNames, _s.TerrainDetail + 1, !lodCli) - 1;
        if (!lodCli && td != _s.TerrainDetail) { _s.TerrainDetail = td; Changed(); }
        if (lodCli) Note("--terrain-lod given: that level is used for this run.");
        NextRow();

        Row("VSync", "Synchronize frames with the monitor refresh (no tearing).");
        bool vsync = ToggleControl(_s.VSync);
        if (vsync != _s.VSync) { _s.VSync = vsync; Changed(); }
        if (GraphicsSettings.VsyncFromCli) Note("--novsync given: VSync stays off for this run.", Ui.P(110));
        NextRow();

        Row("FPS cap", "Upper limit on frames per second (Off = no limit besides VSync).");
        var caps = GraphicsSettings.FpsCaps;
        int ci = MenuUi.Segmented(Ui.R(_cx, _ry, _cw, _rowH), FpsLabels, Array.IndexOf(caps, _s.FpsCap));
        if (ci >= 0 && caps[ci] != _s.FpsCap) { _s.FpsCap = caps[ci]; Changed(); }
        NextRow();

        Row("UI scale", "Size of menus and the in-game interface, on top of the automatic\nscaling with the window size.");
        var scales = GraphicsSettings.UiScales;
        int si = MenuUi.Segmented(Ui.R(_cx, _ry, _cw, _rowH), ScaleLabels, AppSettings.NearestIndex(scales, _s.UiScale), true, 11.5f);
        if (scales[si] != _s.UiScale) { _s.UiScale = scales[si]; Changed(); }
        NextRow();

        // (9b-2)
        Row("Terrain shadows", "Hills cast shadows on the valleys and on the units in them\n(baked once per map from the sun direction).");
        bool ts = ToggleControl(_s.TerrainShadows);
        if (ts != _s.TerrainShadows) { _s.TerrainShadows = ts; Changed(); }
        if (Rendering.TerrainRenderer.SelfShadowsCli != null) Note("--terrain-shadows given: kept for this run.", Ui.P(110));
        NextRow();

        Row("Unit detail LOD", "Far units use simplified low-poly models (faster with\nthousands of units on screen; same look at a distance).");
        bool lod = ToggleControl(_s.UnitLod);
        if (lod != _s.UnitLod) { _s.UnitLod = lod; Changed(); }
        if (Rendering.UnitRenderer.LodCli != null) Note("--unit-lod given: kept for this run.", Ui.P(110));
        NextRow();
    }

    private static readonly string[] MinimapSizeLabels = MinimapView.Sizes.Select(v => $"{v * 100:0}%").ToArray();
    private static readonly string[] MinimapZoomLabels = MinimapView.Zooms.Select(v => v.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + "×").ToArray();

    /// <summary>(9b-2) Minimap size, zoom and layers; also changed in game with the buttons on the minimap.</summary>
    private void MinimapTab()
    {
        Row("Size", "Minimap size (100% = default).");
        int si = MenuUi.Segmented(Ui.R(_cx, _ry, _cw, _rowH), MinimapSizeLabels, AppSettings.NearestIndex(MinimapView.Sizes, _s.MinimapSize), true, 11.5f);
        if (MinimapView.Sizes[si] != _s.MinimapSize) { _s.MinimapSize = MinimapView.Sizes[si]; Changed(); }
        NextRow();

        Row("Zoom", "1× shows the whole map; higher zooms follow the camera.\nIn game: mouse wheel over the minimap.");
        int zi = MenuUi.Segmented(Ui.R(_cx, _ry, _cw, _rowH), MinimapZoomLabels, AppSettings.NearestIndex(MinimapView.Zooms, _s.MinimapZoom), true, 11.5f);
        if (MinimapView.Zooms[zi] != _s.MinimapZoom) { _s.MinimapZoom = MinimapView.Zooms[zi]; Changed(); }
        NextRow();

        Row("Resources", "Mass and hydrocarbon deposits.");
        bool res = ToggleControl(_s.MinimapResources);
        if (res != _s.MinimapResources) { _s.MinimapResources = res; Changed(); }
        NextRow();

        Row("Units", "Unit and structure dots (radar contacts and pings stay).");
        bool units = ToggleControl(_s.MinimapUnits);
        if (units != _s.MinimapUnits) { _s.MinimapUnits = units; Changed(); }
        NextRow();

        Row("Trees", "Forests as dark green dots.");
        bool trees = ToggleControl(_s.MinimapTrees);
        if (trees != _s.MinimapTrees) { _s.MinimapTrees = trees; Changed(); }
        NextRow();

        // (I5) UI/TeamPalette.cs
        Row("Team colours", "Lobby: the colours picked in the lobby. Colour-blind: an Okabe-Ito\npalette, and minimap units drawn as one shape per team.");
        int tp = MenuUi.Segmented(Ui.R(_cx, _ry, Ui.P(240), _rowH), TeamPaletteNames, _s.TeamPalette);
        if (tp >= 0 && tp != _s.TeamPalette) { _s.TeamPalette = tp; Changed(); }
        NextRow();
    }

    private static readonly string[] ZoomModeNames = ["BAR", "Recentre", "Keep under cursor"];
    private static readonly ZoomToCursorMode[] ZoomModeValues = [ZoomToCursorMode.Bar, ZoomToCursorMode.Recentre, ZoomToCursorMode.KeepUnderCursor];
    private static readonly string[] TeamPaletteNames = ["Lobby", "Colour-blind"];
    private static readonly string[] FpsLabels = GraphicsSettings.FpsCaps.Select(c => c == 0 ? "Off" : c.ToString()).ToArray();
    private static readonly string[] ScaleLabels = GraphicsSettings.UiScales.Select(v => $"{v * 100:0}%").ToArray();

    /// <summary>(I10) Rows of <see cref="AudioDisplayTab"/> (volumes, voice, unit responses, mixer, fullscreen, resolution).</summary>
    private const int AudioRows = 11;

    /// <summary>Rows of <see cref="GameplayTab"/>: the panel height follows it (I3: 10 rows did not fit the 340 px panel).</summary>
    private const int GameplayRows = 11;

    private void GameplayTab()
    {
        Row("Edge scroll", "Pan the camera when the mouse touches the screen edge.");
        bool edge = ToggleControl(_s.EdgeScroll);
        if (edge != _s.EdgeScroll) { _s.EdgeScroll = edge; Changed(); }
        NextRow();

        Row("Camera pan speed", "Arrow-key and edge panning speed (100% = default).");
        float pan = SpeedSlider(4, _s.PanSpeed);
        if (pan != _s.PanSpeed) { _s.PanSpeed = pan; Changed(); }
        NextRow();

        Row("Zoom speed", "Mouse-wheel zoom step (100% = default).");
        float zoom = SpeedSlider(5, _s.ZoomSpeed);
        if (zoom != _s.ZoomSpeed) { _s.ZoomSpeed = zoom; Changed(); }
        NextRow();

        // (V11) RtsCamera / CameraSettings.ZoomToCursor
        Row("Wheel zoom", "BAR: zooming in moves towards the cursor (the point stays under it),\nzooming out from the centre; Ctrl + wheel tilts, End resets the tilt;\nhold " + Input.Hotkeys.FreeLook.Label + " and move the mouse: free look down to ground level.\nRecentre: the point under the cursor slides to the centre.\nKeep under cursor: the point stays under the cursor, tilt follows the zoom.");
        int zi = Array.IndexOf(ZoomModeValues, (ZoomToCursorMode)_s.ZoomMode);
        int zm = MenuUi.Segmented(Ui.R(_cx, _ry, _cw, _rowH), ZoomModeNames, zi);
        if (zm >= 0 && zm != zi) { _s.ZoomMode = (int)ZoomModeValues[zm]; Changed(); }
        NextRow();

        Row("Autosave", "Every 5 minutes of game time, 3 rolling slots.");
        bool autosave = ToggleControl(_s.Autosave);
        if (autosave != _s.Autosave) { _s.Autosave = autosave; _dirty = true; }
        NextRow();

        // (10b-2)
        Row("Range rings", "Weapon, radar, sonar, omni, shield and stealth rings around the\nselected units (hold Shift: also allied structures). Key I toggles.");
        bool rr = ToggleControl(_s.RangeRings);
        if (rr != _s.RangeRings) { _s.RangeRings = rr; Changed(); }
        NextRow();

        // (I3) UI/HealthBars.cs
        Row("Always show health bars", "Health bars over every unit when zoomed in. Off: damaged units\nwhen close, selected units at mid zoom; icons get a health tick.");
        bool hb = ToggleControl(_s.AlwaysHealthBars);
        if (hb != _s.AlwaysHealthBars) { _s.AlwaysHealthBars = hb; Changed(); }
        NextRow();

        // (I5) HUD layout (UI/UiLayout.cs)
        Row("HUD layout", "SupCom: minimap bottom-left, panels along the bottom.\nCompact: minimap top-left. Minimap right: minimap bottom-right.");
        int li = MenuUi.Segmented(Ui.R(_cx, _ry, _cw, _rowH), UI.UiLayout.LayoutNames, _s.HudLayout);
        if (li >= 0 && li != _s.HudLayout) { _s.HudLayout = li; Changed(); }
        NextRow();

        Row("HUD centre band", "On screens wider than 16:9 keep the HUD panels in a\ncentred 16:9 band instead of the screen corners.");
        bool band = ToggleControl(_s.HudCentreBand);
        if (band != _s.HudCentreBand) { _s.HudCentreBand = band; Changed(); }
        NextRow();

        // (I1) Six panels in two rows of three, bit k of HudHide each (UI.HudHide).
        string[] names = ["Minimap", "Unit info", "Idle avatars", "Commander", "Control groups", "Players"];
        float bw = MathF.Round((_cw - 2 * Ui.P(6)) / 3f);
        for (int row = 0; row < 2; row++)
        {
            if (row == 0) Row("Shown panels", "Click to hide or show the minimap, the unit info panel\nand the idle engineer / factory avatars.");
            else Row("", "Click to hide or show the commander avatar, the control-group bar\nand the players / score strip.");
            for (int c = 0; c < 3; c++)
            {
                int k = row * 3 + c;
                var br = Ui.R(_cx + c * (bw + Ui.P(6)), _ry, bw, _rowH);
                bool shown = (_s.HudHide & (1 << k)) == 0;
                var st = Ui.Button(br, true, shown);
                Ui.TextCentered(names[k], br, Ui.F(12), shown ? Ui.TextColor : Ui.TextFaint);
                if (st.Clicked) { _s.HudHide ^= 1 << k; Changed(); }
            }
            NextRow();
        }
    }

    // ------------------------------------------------------------------ rows

    /// <summary>Label of the current row; hovering the row shows <paramref name="tip"/>.</summary>
    private void Row(string label, string tip)
    {
        MenuUi.Label(label, _lx, _ry, _rowH);
        var r = Ui.R(_lx, _ry, _cx - _lx - Ui.P(10), _rowH);
        if (Ui.Hover(r)) Ui.Tooltip(r, label, tip);
    }

    private void NextRow() => _ry += _rowH + _gap;

    private void Note(string text, float dx = 0) =>
        Ui.Text(text, _cx + dx, dx > 0 ? _ry + (_rowH - Ui.F(10.5f)) * 0.5f : _ry + _rowH + Ui.P(3), Ui.F(10.5f), Ui.TextFaint);

    private bool ToggleControl(bool on) => MenuUi.Toggle(Ui.R(_cx, _ry, Ui.P(90), _rowH), on);

    /// <summary>A graphics/gameplay value changed: apply it live, save on close.</summary>
    private void Changed()
    {
        GraphicsSettings.Apply(_s);
        _dirty = true;
    }

    private float VolumeRow(int id, string label, float value)
    {
        MenuUi.Label(label, _lx, _ry, _rowH);
        float v = MenuUi.Slider(id, Ui.R(_cx, _ry + Ui.P(9), Ui.P(250), Ui.P(12)), value, $"{value * 100:0}%");
        NextRow();
        return MathF.Abs(v - value) > 1e-4f ? v : value;
    }

    /// <summary>50%..200% in 10% steps.</summary>
    private float SpeedSlider(int id, float value)
    {
        float t = (value - 0.5f) / 1.5f;
        float nt = MenuUi.Slider(id, Ui.R(_cx, _ry + Ui.P(9), Ui.P(250), Ui.P(12)), t, $"{value * 100:0}%");
        if (MathF.Abs(nt - t) <= 1e-4f) return value;
        return MathF.Round((0.5f + 1.5f * nt) * 10f) / 10f;
    }

    /// <summary>The Back button.</summary>
    public void Back()
    {
        _returned = _returnTo != null;
        if (_returnTo != null) _app.Go(_returnTo);
        else _app.ToMainMenu();
    }

    public string? SaveAtTheEnd(Action<string?> done) => _returned ? null : _returnTo?.SaveAtTheEnd(done);

    public void Dispose()
    {
        if (_keys.Changed) _s.KeyBindings = Input.Hotkeys.ExportBindings(); // (10b-1)
        if (_dirty || _keys.Changed) _s.Save();
        if (!_returned) _returnTo?.Dispose();
    }
}
