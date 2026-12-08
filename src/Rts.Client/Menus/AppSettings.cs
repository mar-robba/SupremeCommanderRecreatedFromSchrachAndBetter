using System.Text.Json;
using Raylib_cs;
using Rts.Client.Audio;

namespace Rts.Client.Menus;

/// <summary>
/// User settings (persisted as JSON in the user's config folder): volumes, fullscreen, window resolution, the
/// last skirmish setup, graphics and gameplay options (applied by <see cref="GraphicsSettings"/>). Volumes are copied into the live <see cref="AudioSettings"/> with <see cref="ApplyVolume"/>
/// (the app-wide <see cref="AudioSystem"/> applies them every frame).
/// </summary>
public sealed class AppSettings
{
    public static readonly (int w, int h)[] Resolutions = [(1280, 720), (1600, 900), (1920, 1080), (2560, 1440)];

    public float MasterVolume { get; set; } = 0.8f;
    public float SfxVolume { get; set; } = 1f;
    public float MusicVolume { get; set; } = 0.45f;
    /// <summary>(11b-1) Voice announcer on/off and its volume (AudioSettings.VoiceOn / Voice).</summary>
    public bool VoiceOn { get; set; } = true;
    /// <summary>(I9) Unit responses (selection / order chirps; AudioSettings.UnitResponses).</summary>
    public bool UnitResponses { get; set; } = true;
    public float VoiceVolume { get; set; } = 0.9f;
    /// <summary>(I10) Interface (UI bus) and ambience volumes (AudioSettings.Ui / Ambient); an older file loads today's.</summary>
    public float UiVolume { get; set; } = 1f;
    public float AmbienceVolume { get; set; } = 0.55f;
    /// <summary>(I10) The mixer (buses, distance filter, reverb, ducking, adaptive music); off = the pre-I10 path
    /// (AudioSettings.Mixer, read when the audio device opens: applies at the next start).</summary>
    public bool AudioMixer { get; set; } = true;
    public bool Fullscreen { get; set; }
    public int Width { get; set; } = 1600;
    public int Height { get; set; } = 900;
    // Last skirmish setup.
    public int MapSize { get; set; } = 256;
    public string Preset { get; set; } = "Plains";
    public float WaterAmount { get; set; } = -1;
    // Multiplayer (Menus/MultiplayerScreen.cs): player name ("" = the OS user name), last address joined, host port.
    public string PlayerName { get; set; } = "";
    public string JoinAddress { get; set; } = "";
    public int HostPort { get; set; } = 47624;
    // Graphics (wave 7a, applied by GraphicsSettings.Apply; defaults = the behavior before these settings existed).
    public bool Shadows { get; set; } = true;
    /// <summary>0 Low, 1 Medium, 2 High (= <see cref="GraphicsSettings.ParticleScales"/> index).</summary>
    public int ParticleQuality { get; set; } = 2;
    /// <summary>-1 = automatic terrain LOD, 0..3 = force that LOD (0 = full detail).</summary>
    public int TerrainDetail { get; set; } = -1;
    public bool VSync { get; set; } = true;
    /// <summary>Frame-rate cap, 0 = off (one of <see cref="GraphicsSettings.FpsCaps"/>).</summary>
    public int FpsCap { get; set; }
    /// <summary>Multiplier on the automatic UI scale (one of <see cref="GraphicsSettings.UiScales"/>).</summary>
    public float UiScale { get; set; } = 1f;
    // Gameplay.
    public bool EdgeScroll { get; set; } = true;
    /// <summary>Camera keyboard/edge pan speed multiplier (0.5..2).</summary>
    public float PanSpeed { get; set; } = 1f;
    /// <summary>Mouse-wheel zoom step multiplier (0.5..2).</summary>
    public float ZoomSpeed { get; set; } = 1f;
    /// <summary>(V11) Wheel-zoom mode, a <see cref="ZoomToCursorMode"/> as int (default Bar).</summary>
    public int ZoomMode { get; set; } = (int)ZoomToCursorMode.Bar;
    /// <summary>Autosave every 5 minutes of game time into 3 rolling slots (the autosave itself: Persistence).</summary>
    public bool Autosave { get; set; } = true;
    /// <summary>(9b-2) Terrain self-shadows (hills shade the valleys and the units in them), TerrainRenderer.Shadow.cs.</summary>
    public bool TerrainShadows { get; set; } = true;
    /// <summary>(9b-2) Low-poly meshes for far units (UnitRenderer.Lod.cs).</summary>
    public bool UnitLod { get; set; } = true;
    /// <summary>(9b-2) Minimap size multiplier, one of <see cref="UI.MinimapView.Sizes"/>.</summary>
    public float MinimapSize { get; set; } = 1f;
    /// <summary>(9b-2) Minimap zoom (1 = whole map .. <see cref="UI.MinimapView.MaxZoom"/>), centred on the camera.</summary>
    public float MinimapZoom { get; set; } = 1f;
    /// <summary>(9b-2) Minimap layers: mass/hydrocarbon deposits, unit dots, trees.</summary>
    public bool MinimapResources { get; set; } = true;
    public bool MinimapUnits { get; set; } = true;
    public bool MinimapTrees { get; set; }
    /// <summary>(10b-2) Range / intel rings of the selection (Rendering/SelectionRangeOverlay.cs; key I flips it per session).</summary>
    public bool RangeRings { get; set; } = true;
    /// <summary>(I3) Health bars over every unit at close and mid zoom (UI/HealthBars.cs); off = damaged / selected only.</summary>
    public bool AlwaysHealthBars { get; set; }
    /// <summary>(10b-1) Rebound keys, "v1;Id=Spec;..." (only non-default entries; Input/Hotkeys.Bindings.cs).</summary>
    public string KeyBindings { get; set; } = "";
    /// <summary>(V1) Frame pipeline preset, 0 Low (no post-fx, today's path) .. 3 Ultra (<see cref="Rendering.PostFxMath.Preset"/>).</summary>
    public int PostFxQuality { get; set; } = 2;
    /// <summary>(V1) Render scale 0.5..1 of the 3D scene; 0 = the preset's.</summary>
    public float RenderScale { get; set; }
    /// <summary>(I5) HUD arrangement, a <see cref="UI.HudLayout"/> value (UI/UiLayout.cs).</summary>
    public int HudLayout { get; set; }
    /// <summary>(I5) On screens wider than 16:9 keep the HUD in a centred 16:9 band.</summary>
    public bool HudCentreBand { get; set; }
    /// <summary>(I5) Hidden HUD panels, <see cref="UI.HudHide"/> flags.</summary>
    public int HudHide { get; set; }
    /// <summary>(I5) Team colours: <see cref="UI.TeamPalette.Lobby"/> (0) or <see cref="UI.TeamPalette.ColourBlind"/> (1).</summary>
    public int TeamPalette { get; set; }

    /// <summary>The settings in use (loaded at startup).</summary>
    public static AppSettings Current { get; private set; } = new();

    /// <summary><c>$XDG_CONFIG_HOME/RtsGame/settings.json</c> (default ~/.config; Windows %APPDATA%), see <see cref="Rts.Sim.Persistence.UserDirs"/>.</summary>
    public static string FilePath => Path.Combine(Rts.Sim.Persistence.UserDirs.Current.ConfigDir, "settings.json");

    /// <summary>Automated runs (screenshots) never read or write the user's file.</summary>
    public static bool Persist = true;

    public static AppSettings Load()
    {
        if (Persist) Current = LoadFrom(FilePath);
        Input.Hotkeys.LoadBindings(Current.KeyBindings); // (10b-1) bad entries are skipped
        return Current;
    }

    /// <summary>Reads a settings file (missing file or fields → defaults, out-of-range values clamped); never throws.</summary>
    public static AppSettings LoadFrom(string path)
    {
        try
        {
            if (File.Exists(path)) return (JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path)) ?? new AppSettings()).Normalize();
        }
        catch (Exception e)
        {
            Console.Error.WriteLine("Settings not loaded: " + e.Message);
        }
        return new AppSettings();
    }

    public void Save()
    {
        if (Persist) SaveTo(FilePath);
    }

    public void SaveTo(string path)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            File.WriteAllText(path, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception e)
        {
            Console.Error.WriteLine("Settings not saved: " + e.Message);
        }
    }

    /// <summary>Clamps every value into its valid range (hand-edited or corrupt files); returns this.</summary>
    public AppSettings Normalize()
    {
        var d = new AppSettings();
        static float Clamp(float v, float lo, float hi, float def) => float.IsFinite(v) ? Math.Clamp(v, lo, hi) : def;
        MasterVolume = Clamp(MasterVolume, 0f, 1f, d.MasterVolume);
        SfxVolume = Clamp(SfxVolume, 0f, 1f, d.SfxVolume);
        MusicVolume = Clamp(MusicVolume, 0f, 1f, d.MusicVolume);
        VoiceVolume = Clamp(VoiceVolume, 0f, 1f, d.VoiceVolume);
        UiVolume = Clamp(UiVolume, 0f, 1f, d.UiVolume); // (I10)
        AmbienceVolume = Clamp(AmbienceVolume, 0f, 1f, d.AmbienceVolume);
        ParticleQuality = Math.Clamp(ParticleQuality, 0, GraphicsSettings.ParticleScales.Length - 1);
        TerrainDetail = Math.Clamp(TerrainDetail, -1, 3);
        FpsCap = Nearest(GraphicsSettings.FpsCaps, FpsCap <= 0 ? 0 : FpsCap);
        UiScale = GraphicsSettings.UiScales[NearestIndex(GraphicsSettings.UiScales, Clamp(UiScale, 0f, 10f, d.UiScale))];
        PanSpeed = MathF.Round(Clamp(PanSpeed, 0.5f, 2f, d.PanSpeed) * 10f) / 10f;
        ZoomSpeed = MathF.Round(Clamp(ZoomSpeed, 0.5f, 2f, d.ZoomSpeed) * 10f) / 10f;
        if (!Enum.IsDefined((ZoomToCursorMode)ZoomMode)) ZoomMode = d.ZoomMode;
        MinimapSize = UI.MinimapView.Sizes[NearestIndex(UI.MinimapView.Sizes, Clamp(MinimapSize, 0f, 10f, d.MinimapSize))];
        KeyBindings ??= "";
        PostFxQuality = Math.Clamp(PostFxQuality, 0, Rendering.PostFxMath.PresetNames.Length - 1); // (V1)
        RenderScale = RenderScale > 0 && float.IsFinite(RenderScale) ? Rendering.PostFxMath.QuantizeScale(RenderScale) : 0f;
        MinimapZoom = UI.MinimapView.ClampZoom(Clamp(MinimapZoom, 1f, UI.MinimapView.MaxZoom, d.MinimapZoom));
        HudLayout = Enum.IsDefined((UI.HudLayout)HudLayout) ? HudLayout : d.HudLayout; // (I5)
        HudHide &= (int)UI.HudHide.All; // (I1) + commander, groups, players
        TeamPalette = TeamPalette is UI.TeamPalette.Lobby or UI.TeamPalette.ColourBlind ? TeamPalette : d.TeamPalette;
        return this;
    }

    private static int Nearest(int[] values, int v)
    {
        int best = values[0];
        foreach (int x in values) if (Math.Abs(x - v) < Math.Abs(best - v)) best = x;
        return best;
    }

    /// <summary>Index of the value closest to <paramref name="v"/>.</summary>
    public static int NearestIndex(float[] values, float v)
    {
        int best = 0;
        for (int i = 1; i < values.Length; i++) if (MathF.Abs(values[i] - v) < MathF.Abs(values[best] - v)) best = i;
        return best;
    }

    /// <summary>Copies the saved volumes into the live audio settings.</summary>
    public void ApplyVolume(AudioSettings audio)
    {
        audio.Master = Math.Clamp(MasterVolume, 0f, 1f);
        audio.Sfx = Math.Clamp(SfxVolume, 0f, 1f);
        audio.Music = Math.Clamp(MusicVolume, 0f, 1f);
        audio.Ui = Math.Clamp(UiVolume, 0f, 1f); // (I10)
        audio.Ambient = Math.Clamp(AmbienceVolume, 0f, 1f);
        ApplyVoice(audio);
    }

    /// <summary>(11b-1) Copies the voice announcer settings (also when --volume overrides the other volumes).</summary>
    public void ApplyVoice(AudioSettings audio)
    {
        audio.VoiceOn = VoiceOn;
        audio.UnitResponses = UnitResponses;
        audio.Voice = Math.Clamp(VoiceVolume, 0f, 1f);
        audio.Mixer = AudioMixer; // (I10) also with --volume
    }

    /// <summary>Applies fullscreen (borderless) on/off.</summary>
    public void ApplyFullscreen()
    {
        bool isFs = Raylib.IsWindowState(ConfigFlags.BorderlessWindowMode);
        if (isFs != Fullscreen) Raylib.ToggleBorderlessWindowed();
    }

    /// <summary>Applies the window resolution (ignored while fullscreen).</summary>
    public void ApplyResolution()
    {
        if (Fullscreen) return;
        Raylib.SetWindowSize(Width, Height);
        int m = Raylib.GetCurrentMonitor();
        int mw = Raylib.GetMonitorWidth(m), mh = Raylib.GetMonitorHeight(m);
        if (mw > 0 && mh > 0) Raylib.SetWindowPosition(Math.Max(0, (mw - Width) / 2), Math.Max(0, (mh - Height) / 2));
    }
}
