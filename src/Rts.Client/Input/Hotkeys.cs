using Rts.Platform;

namespace Rts.Client.Input;

/// <summary>Where a hotkey is active. See <see cref="Hotkeys.Overlaps"/> for which scopes can be active together.</summary>
public enum HotkeyScope : byte
{
    /// <summary>Always in a game or replay (camera, fog, help, sound).</summary>
    Game,
    /// <summary>A game you play (not a replay): speed, pause, saves, idle buttons.</summary>
    Play,
    /// <summary>Own units selected: orders and toggles.</summary>
    Units,
    /// <summary>The engineer build menu is shown (engineers / commander selected).</summary>
    BuildMenu,
    /// <summary>The factory panel is shown (factories selected, no build menu).</summary>
    Factory,
    /// <summary>Placing a structure.</summary>
    Placement,
    /// <summary>A modal dialog (self-destruct confirmation): every other key is blocked.</summary>
    Dialog,
    /// <summary>The replay viewer.</summary>
    Replay,
    /// <summary>Sandbox mode (panel, console).</summary>
    Sandbox,
    /// <summary>Debug keys (effect tests), off in the sandbox.</summary>
    Debug,
    /// <summary>(I6a) The family keys of the Hotbuild scheme: live with the engineer build menu, inactive in SupCom.</summary>
    Hotbuild,
}

/// <summary>(I6a) Which base bindings the table has (Keys tab).</summary>
public enum KeyScheme : byte { SupCom, Hotbuild }

[Flags]
public enum KeyMods : byte { None = 0, Shift = 1, Ctrl = 2, Alt = 4 }

/// <summary>
/// One entry of the hotkey table: keys (several = a row of slots, e.g. Z X C V B N, or alternatives such as = and
/// keypad +), modifiers, scope, help group and text. <see cref="Share"/>: keys deliberately bound to several actions
/// in overlapping scopes (what they do depends on the selection, e.g. D = dive AND dock, see SharedHotkeys) carry the
/// same Share tag; anything else with the same key + modifiers in overlapping scopes is a clash (HotkeyTableTests).
/// (10b-1) <see cref="Keys"/> / <see cref="Mods"/> are the EFFECTIVE binding (the player's override, see
/// Hotkeys.Bindings.cs); <see cref="DefaultKeys"/> / <see cref="DefaultMods"/> are the table's values, never changed.
/// <see cref="Id"/> = the field name in <see cref="Hotkeys"/> (stable: the settings file stores bindings by it).
/// </summary>
public sealed class Hotkey
{
    public readonly Key[] DefaultKeys;
    public readonly KeyMods DefaultMods;
    public readonly HotkeyScope Scope;
    public readonly string Group;
    public readonly string Action;
    public readonly string? Share;
    /// <summary>Several keys are alternatives (= and keypad +, T / Tab): a rebind sets one key. Otherwise several keys
    /// are a row of slots (index = slot: arrows, digits, Z X C V B N) that rebinds as a whole row.</summary>
    public readonly bool Alternatives;
    private readonly string? _defaultLabel;
    private string _label;

    public Hotkey(Key[] keys, KeyMods mods, HotkeyScope scope, string group, string action, string? share = null, string? label = null, bool alt = false)
    {
        DefaultKeys = BaseKeys = Keys = keys;
        DefaultMods = BaseMods = Mods = mods;
        Scope = scope;
        Group = group;
        Action = action;
        Share = share;
        Alternatives = alt;
        _defaultLabel = label;
        _label = MakeLabel();
        _slots = MakeSlots();
    }

    public Hotkey(Key key, KeyMods mods, HotkeyScope scope, string group, string action, string? share = null, string? label = null)
        : this([key], mods, scope, group, action, share, label) { }

    /// <summary>Effective keys (the player's binding or the default).</summary>
    public Key[] Keys { get; private set; }
    /// <summary>Effective modifiers.</summary>
    public KeyMods Mods { get; private set; }
    /// <summary>Stable id (the field name in <see cref="Hotkeys"/>; "" for entries made outside the table).</summary>
    public string Id { get; internal set; } = "";

    public Key Key => Keys.Length > 0 ? Keys[0] : Key.Null;
    /// <summary>The <see cref="Hotkeys.BindingsVersion"/> that added this entry. A player's older binding on its default
    /// key wins: the entry is left with no key (<see cref="Keys"/> empty) until the player gives it one.</summary>
    public int Since { get; init; } = 1;
    /// <summary>A row of slots (several keys, not alternatives).</summary>
    public bool IsRow => DefaultKeys.Length > 1 && !Alternatives;
    /// <summary>Entries on Esc stay fixed (Esc is the universal back key and cancels the key capture).</summary>
    public bool Rebindable => !DefaultKeys.Contains(Key.Escape);
    /// <summary>The binding of the current scheme without the player's override (SupCom: the table's).</summary>
    public Key[] BaseKeys { get; private set; }
    public KeyMods BaseMods { get; private set; }
    /// <summary>Hotbuild gives the key to a structure family: this entry then takes Alt.</summary>
    public bool HotbuildAlt { get; init; }
    /// <summary>A family key: exists only in the Hotbuild scheme.</summary>
    public bool SchemeOnly => Scope == HotkeyScope.Hotbuild;
    public bool SchemeDependent => SchemeOnly || HotbuildAlt;
    public bool Active => !SchemeOnly || Hotkeys.Scheme == KeyScheme.Hotbuild;
    /// <summary>On the binding of the current scheme.</summary>
    public bool IsDefault => Mods == BaseMods && Keys.AsSpan().SequenceEqual(BaseKeys);

    internal void SetScheme(KeyScheme s)
    {
        BaseKeys = DefaultKeys;
        BaseMods = s == KeyScheme.Hotbuild && HotbuildAlt ? DefaultMods | KeyMods.Alt : DefaultMods;
    }

    /// <summary>Badge of slot <paramref name="index"/> of a row ("Z", "Alt+Z"), or null. Cached.</summary>
    public string? SlotLabel(int index) => index < _slots.Length ? _slots[index] : null;
    private string[] _slots = [];

    /// <summary>Text for badges, tooltips and the help overlay, e.g. "S", "Ctrl+K", "Z X C V B N" (follows the
    /// binding; cached, no per-frame allocation).</summary>
    public string Label => _label;

    /// <summary>Sets the effective binding (no checks: <see cref="Hotkeys.TryBind"/> does them).</summary>
    internal void SetBinding(Key[] keys, KeyMods mods)
    {
        Keys = keys;
        Mods = mods;
        _label = MakeLabel();
        _slots = MakeSlots();
    }

    private string MakeLabel() => Keys.Length == 0 ? "none"
        : _defaultLabel != null && Mods == DefaultMods && Keys.AsSpan().SequenceEqual(DefaultKeys) ? _defaultLabel
        : Hotkeys.ModsPrefix(Mods) + string.Join(" ", Keys.Select(Hotkeys.KeyName));
    private string[] MakeSlots() => Keys.Select(k => Hotkeys.ModsPrefix(Mods) + Hotkeys.KeyName(k)).ToArray();

    /// <summary>
    /// Pressed this frame with the right modifiers: Ctrl must match exactly; Shift / Alt must be held when
    /// <see cref="Mods"/> has them, otherwise they are free (Shift = queue / add / reverse for most keys).
    /// </summary>
    public bool Pressed() => PressedIndex() >= 0;

    /// <summary>Index in <see cref="Keys"/> of the key pressed this frame (with the right modifiers), or -1.</summary>
    public int PressedIndex()
    {
        if (!Active || !ModsHeld()) return -1;
        var input = Hotkeys.Input;
        for (int i = 0; i < Keys.Length; i++)
            if (input.Pressed(Keys[i])) return i;
        return -1;
    }

    /// <summary>Key <paramref name="index"/> of the row held down with the right modifiers (camera pan / rotation).</summary>
    public bool Down(int index) => index < Keys.Length && ModsHeld() && Hotkeys.Input.Down(Keys[index]);

    private bool ModsHeld()
    {
        var k = Hotkeys.Input;
        bool ctrl = k.Down(Key.LeftControl) || k.Down(Key.RightControl);
        if (ctrl != ((Mods & KeyMods.Ctrl) != 0)) return false;
        if ((Mods & KeyMods.Shift) != 0 && !(k.Down(Key.LeftShift) || k.Down(Key.RightShift))) return false;
        if ((Mods & KeyMods.Alt) != 0 && !(k.Down(Key.LeftAlt) || k.Down(Key.RightAlt))) return false;
        // A family letter is the bare letter: Alt + letter belongs to the order the scheme moved there.
        if (SchemeOnly && (Mods & KeyMods.Alt) == 0 && (k.Down(Key.LeftAlt) || k.Down(Key.RightAlt))) return false;
        return true;
    }
}

/// <summary>Where <see cref="Hotkey"/> reads the keyboard (<see cref="UserInput"/>; tests inject a fake).</summary>
public interface IKeyState
{
    bool Down(Key k);
    bool Pressed(Key k);
}

public sealed class RaylibKeyState : IKeyState
{
    public static readonly RaylibKeyState Instance = new();
    public bool Down(Key k) => UserInput.KeyDown(k);
    public bool Pressed(Key k) => UserInput.KeyPressed(k);
}

/// <summary>A mouse action listed in the help overlay (not a key; never part of the clash check).</summary>
public readonly record struct MouseHelp(string Group, string Input, string Action);

/// <summary>
/// THE hotkey table: every key the game reacts to is listed here once. Input code reads its keys from these entries
/// (<see cref="Hotkey.Pressed"/>, <see cref="Hotkey.Key"/>), the order buttons / tooltips show <see cref="Hotkey.Label"/>,
/// and the F1 help overlay (UI/HelpOverlay) is generated from <see cref="All"/> + <see cref="Mouse"/>.
/// Adding a key: add an entry here (a free key: see the help overlay or <c>HotkeyTableTests</c>, which fails on clashes
/// and on any <c>Key</c> polled in the client sources that is missing from this table).
/// Menus and text fields (Enter, Backspace, arrows in lists, Ctrl+V…) are not listed.
/// </summary>
public static partial class Hotkeys
{
    private const KeyMods N = KeyMods.None, C = KeyMods.Ctrl, S = KeyMods.Shift, Al = KeyMods.Alt;
    private const HotkeyScope G = HotkeyScope.Game, Pl = HotkeyScope.Play, U = HotkeyScope.Units;

    // ---------------------------------------------------------------- camera
    public static readonly Hotkey Pan = new([Key.Up, Key.Down, Key.Left, Key.Right], N, G, "Camera", "Pan the camera (also screen edge / middle drag)", label: "Arrows");
    public static readonly Hotkey Rotate = new([Key.PageUp, Key.PageDown], N, G, "Camera", "Rotate the camera (also Alt + middle drag)", label: "PgUp / PgDn");
    public static readonly Hotkey ResetRotation = new(Key.Home, N, G, "Camera", "Reset the camera rotation");
    public static readonly Hotkey ResetTilt = new(Key.End, N, G, "Camera", "Reset the camera tilt (BAR wheel zoom; Ctrl + wheel tilts)");
    public static readonly Hotkey FreeLook = new(Key.W, N, G, "Camera", "Hold + move the mouse: free look as in Supreme Commander (left / right rotates, up tilts down to ground level, down to top-down; BAR wheel zoom; the view stays, Home / End reset)");
    public static readonly Hotkey FollowUnit = new(Key.F, C, G, "Camera", "Follow the selected units (again or any pan: stop)");
    public static readonly Hotkey Cinematic = new(Key.F3, N, G, "Camera", "Cinematic camera: auto-director, letterbox (replays, observers; again: off)");
    public static readonly Hotkey BookmarkRecall = new(Digits(1, 5), Al, G, "Camera", "Go to a camera bookmark (position, zoom, rotation)", label: "Alt+1-5");
    public static readonly Hotkey BookmarkSave = new(Digits(1, 5), C | Al, G, "Camera", "Save the view as a camera bookmark", label: "Ctrl+Alt+1-5");
    public static readonly Hotkey JumpToAlert = new(Key.Backspace, N, G, "Camera", "Jump to the last alert (again: the one before; also pings)");

    // ---------------------------------------------------------------- selection
    public static readonly Hotkey GroupRecall = new(Digits(), N, G, "Selection", "Recall control group (Shift: add; press twice: center the camera on it)", label: "0-9");
    public static readonly Hotkey GroupSet = new(Digits(), C, G, "Selection", "Set control group to the selection", label: "Ctrl+0-9");
    public static readonly Hotkey IdleEngineer = new(Key.Period, N, Pl, "Selection", "Next idle engineer (Shift: all idle engineers)", label: ".");
    public static readonly Hotkey IdleFactory = new(Key.Comma, N, Pl, "Selection", "Next idle factory (Shift: all idle factories)", label: ",");
    public static readonly Hotkey SelectSameTypes = new(Key.Z, C, G, "Selection", "Add every unit of the selected types on screen");
    public static readonly Hotkey SelectSameTypesMap = new(Key.Z, C | S, G, "Selection", "Add every unit of the selected types on the whole map");
    public static readonly Hotkey SelectCombat = new(Key.A, C, G, "Selection", "All combat units (armed, mobile; no engineers / commander)");
    public static readonly Hotkey SelectDomain = new([Key.L, Key.A, Key.N, Key.E], C | S, G, "Selection", "All land / air / naval units / engineers", label: "Ctrl+Shift+L / A / N / E");
    public static readonly Hotkey SelectCommander = new(Key.C, C, G, "Selection", "Select the commander and center the camera on it (Shift: add it)");

    // ---------------------------------------------------------------- orders
    public static readonly Hotkey Stop = new(Key.S, N, U, "Orders", "Stop: clear all orders (also cancels an enhancement)");
    public static readonly Hotkey Move = new(Key.M, N, U, "Orders", "Move mode", share: "M");
    public static readonly Hotkey AttackMove = new(Key.A, N, U, "Orders", "Attack-move mode (click an enemy: attack it)");
    public static readonly Hotkey Patrol = new(Key.P, N, U, "Orders", "Patrol mode (Shift: add points)") { HotbuildAlt = true };
    public static readonly Hotkey Guard = new(Key.G, N, U, "Orders", "Guard / assist mode");
    public static readonly Hotkey Launch = new(Key.L, N, U, "Orders", "Launch mode (missile launchers: click a ground target)") { HotbuildAlt = true };
    public static readonly Hotkey Teleport = new(Key.J, N, U, "Orders", "Teleport mode (commander with Personal Teleporter: click a ground point)");
    public static readonly Hotkey SelfDestruct = new(Key.K, C, U, "Orders", "Self-destruct (asks for confirmation)");
    public static readonly Hotkey PingAlert = new(Key.Y, N, Pl, "Orders", "Alert ping at the cursor (map or minimap; allies see it)");
    public static readonly Hotkey DeleteWaypoint = new(Key.Delete, N, U, "Orders", "Delete the waypoint under the cursor (selected units' queued orders)", label: "Del");

    // ---------------------------------------------------------------- toggles
    public static readonly Hotkey FireState = new(Key.Q, N, U, "Toggles", "Fire state: fire at will → return fire → hold fire (Shift: back)");
    public static readonly Hotkey Pause = new(Key.H, N, U, "Toggles", "Pause / resume production, construction, upgrades, upkeep");
    public static readonly Hotkey Dive = new(Key.D, N, U, "Toggles", "Dive / surface (submarines, Atlantis)", share: "D");
    public static readonly Hotkey Overcharge = new(Key.O, N, U, "Toggles", "Overcharge on / off (commander: shots spend stored energy, auto-fire while on)");
    public static readonly Hotkey Capture = new(Key.E, N, U, "Toggles", "Capture mode (engineers / commander; with transports selected the same key = transport to)", share: "E") { HotbuildAlt = true };

    // ---------------------------------------------------------------- transports
    public static readonly Hotkey Unload = new(Key.U, N, U, "Transports", "Unload (air carrier: launch); structures selected: upgrade", share: "U");
    public static readonly Hotkey TransportTo = new(Key.E, N, U, "Transports", "Transport to (shares its key with capture: transports win)", share: "E") { HotbuildAlt = true };
    public static readonly Hotkey Ferry = new(Key.F, N, U, "Transports", "Ferry: pickup beacon, then drop point") { HotbuildAlt = true };
    public static readonly Hotkey Dock = new(Key.D, N, U, "Transports", "Dock aircraft at the nearest air staging / carrier (shares D with dive)", share: "D");

    // ---------------------------------------------------------------- building
    public static readonly Hotkey BuildSlots = new([Key.Z, Key.X, Key.C, Key.V, Key.B, Key.N], N, HotkeyScope.BuildMenu, "Building", "Pick a structure of the current category") { HotbuildAlt = true };
    public static readonly Hotkey BuildCategory = new(Key.Tab, N, HotkeyScope.BuildMenu, "Building", "Next structure category (Shift: previous)");
    public static readonly Hotkey BuildTier = new(Key.T, N, HotkeyScope.BuildMenu, "Building", "Next tech tier (Shift: previous)") { HotbuildAlt = true };
    public static readonly Hotkey Rotate90 = new(Key.R, N, HotkeyScope.Placement, "Building", "Rotate the structure (placing; Shift+drag lays a line)");
    public static readonly Hotkey BuildGap = new(Key.K, N, HotkeyScope.Placement, "Building", "Gap between the copies of a rectangle: 0 / 1 cell (placing)") { Since = 2 }; // (I6a)
    public static readonly Hotkey Upgrade = new(Key.U, N, U, "Building", "Upgrade the selected structures (factory, mex, radar…)", share: "U");

    // ---------------------------------------------------------------- hotbuild scheme (I6a), see Input/Hotbuild.cs
    public static readonly Hotkey HotExtractor = new(Key.E, N, HotkeyScope.Hotbuild, "Building", "Hotbuild: Mass extractor (again: next one)") { Since = 3 };
    public static readonly Hotkey HotPower = new(Key.P, N, HotkeyScope.Hotbuild, "Building", "Hotbuild: Power generator (again: next one)") { Since = 3 };
    public static readonly Hotkey HotStorage = new(Key.B, N, HotkeyScope.Hotbuild, "Building", "Hotbuild: Storage / mass fabricator / engineering station / air staging (again: next one)") { Since = 3 };
    public static readonly Hotkey HotFactory = new(Key.F, N, HotkeyScope.Hotbuild, "Building", "Hotbuild: Factory (again: next one)") { Since = 3 };
    public static readonly Hotkey HotTurret = new(Key.T, N, HotkeyScope.Hotbuild, "Building", "Hotbuild: Turret: point defense / torpedo (again: next one)") { Since = 3 };
    public static readonly Hotkey HotAntiAir = new(Key.V, N, HotkeyScope.Hotbuild, "Building", "Hotbuild: Anti-air (again: next one)") { Since = 3 };
    public static readonly Hotkey HotShield = new(Key.C, N, HotkeyScope.Hotbuild, "Building", "Hotbuild: Shield / stealth (again: next one)") { Since = 3 };
    public static readonly Hotkey HotLauncher = new(Key.L, N, HotkeyScope.Hotbuild, "Building", "Hotbuild: Artillery / missile launcher / missile defense (again: next one)") { Since = 3 };
    public static readonly Hotkey HotIntel = new(Key.N, N, HotkeyScope.Hotbuild, "Building", "Hotbuild: Radar / sonar (again: next one)") { Since = 3 };
    public static readonly Hotkey HotWall = new(Key.Z, N, HotkeyScope.Hotbuild, "Building", "Hotbuild: Wall (again: next one)") { Since = 3 };
    public static readonly Hotkey HotExperimental = new(Key.X, N, HotkeyScope.Hotbuild, "Building", "Hotbuild: Experimental (again: next one)") { Since = 3 };

    // ---------------------------------------------------------------- factory
    public static readonly Hotkey FactorySlots = new([Key.Z, Key.X, Key.C, Key.V, Key.B, Key.N], N, HotkeyScope.Factory, "Factory", "Queue a unit (Shift: 5)");
    public static readonly Hotkey FactoryRepeat = new(Key.R, N, HotkeyScope.Factory, "Factory", "Repeat build on / off");
    public static readonly Hotkey FactoryTier = new([Key.T, Key.Tab], N, HotkeyScope.Factory, "Factory", "Next tech tier (Shift: previous)", label: "T / Tab", alt: true);

    // ---------------------------------------------------------------- game
    public static readonly Hotkey Help = new(Key.F1, N, G, "Game", "This help (F1 or Esc closes it)");
    public static readonly Hotkey PauseGame = new(Key.Space, N, Pl, "Game", "Pause / resume the game");
    public static readonly Hotkey SpeedUp = new([Key.Equal, Key.KpAdd], N, Pl, "Game", "Game speed up", label: "+", alt: true);
    public static readonly Hotkey SpeedDown = new([Key.Minus, Key.KpSubtract], N, Pl, "Game", "Game speed down", label: "-", alt: true);
    public static readonly Hotkey Menu = new(Key.Escape, N, G, "Game", "Cancel the order mode / placement / help; nothing selected: menu");
    public static readonly Hotkey QuickSave = new(Key.F5, N, Pl, "Game", "Quicksave");
    public static readonly Hotkey QuickLoad = new(Key.F6, N, Pl, "Game", "Quickload");
    public static readonly Hotkey Diplomacy = new(Key.F4, N, Pl, "Game", "Diplomacy: players, teams; give units / resources to allies");
    public static readonly Hotkey Chat = new([Key.Enter, Key.KpEnter], N, Pl, "Game", "Multiplayer: chat (Shift+Enter: to allies; Enter sends, Esc cancels)", label: "Enter", alt: true);
    public static readonly Hotkey StrategicIcons = new(Key.F2, N, G, "Game", "Strategic icons on / off (off: units stay 3D models at any zoom)");
    public static readonly Hotkey Fog = new(Key.F7, N, G, "Game", "Fog of war on / off (reveal all)");
    public static readonly Hotkey Perf = new(Key.F8, N, G, "Game", "Performance overlay");
    public static readonly Hotkey Hitboxes = new(Key.F8, C, G, "Game", "Hitboxes on / off: the boxes shots hit (debug view, also --hitboxes)"); // (owner session 2026-12-16)
    public static readonly Hotkey AiIntent = new(Key.F11, N, G, "Game", "AI intent overlay: plans, objectives, decisions (observers, replays, sandbox, cheats on)"); // (A8)
    public static readonly Hotkey UnitDatabase = new(Key.F12, N, G, "Game", "Unit database: every unit, cards, matchups (pauses single player)"); // (I4)
    public static readonly Hotkey RangeRings = new(Key.I, N, Pl, "Game", "Range / intel rings of the selection on / off (hold Shift: also allied structures)"); // (10b-2)
    public static readonly Hotkey MinimapZoomIn = new([Key.Equal, Key.KpAdd], C, Pl, "Game", "Minimap zoom in", label: "Ctrl++", alt: true); // (10b-2)
    public static readonly Hotkey MinimapZoomOut = new([Key.Minus, Key.KpSubtract], C, Pl, "Game", "Minimap zoom out", label: "Ctrl+-", alt: true); // (10b-2)
    public static readonly Hotkey Mute = new(Key.M, N, G, "Game", "Mute (nothing selected; Ctrl+M always)", share: "M");
    public static readonly Hotkey MuteCtrl = new(Key.M, C, G, "Game", "Mute / unmute the sound");
    public static readonly Hotkey Music = new(Key.M, C | S, G, "Game", "Music on / off");

    // ---------------------------------------------------------------- dialog / replay / sandbox / debug
    public static readonly Hotkey DialogConfirm = new([Key.Enter, Key.KpEnter, Key.Y], N, HotkeyScope.Dialog, "Dialogs", "Confirm (self-destruct: Ctrl+K again too)", label: "Enter / Y", alt: true);
    public static readonly Hotkey DialogCancel = new([Key.Escape, Key.N], N, HotkeyScope.Dialog, "Dialogs", "Cancel", label: "Esc / N", alt: true);
    public static readonly Hotkey ReplayPause = new(Key.Space, N, HotkeyScope.Replay, "Replay", "Play / pause");
    public static readonly Hotkey ReplaySpeedUp = new([Key.Equal, Key.KpAdd], N, HotkeyScope.Replay, "Replay", "Faster (up to 16x)", label: "+", alt: true);
    public static readonly Hotkey ReplaySpeedDown = new([Key.Minus, Key.KpSubtract], N, HotkeyScope.Replay, "Replay", "Slower (down to 0.5x)", label: "-", alt: true);
    public static readonly Hotkey SandboxPanel = new(Key.F9, N, HotkeyScope.Sandbox, "Sandbox", "Sandbox panel (sandbox, or a game with cheats on)");
    public static readonly Hotkey SandboxConsole = new([Key.F10, Key.Grave], N, HotkeyScope.Sandbox, "Sandbox", "Sandbox console (sandbox, or a game with cheats on)", label: "F10 / `", alt: true);
    public static readonly Hotkey DebugSpawnOwn = new(Key.F1, C, Pl, "Debug", "Spawn 10 own tanks at the cursor (cheats on)");
    public static readonly Hotkey DebugSpawnEnemy = new(Key.F2, C, Pl, "Debug", "Spawn 10 enemy tanks at the cursor (cheats on)");
    public static readonly Hotkey DebugFakeBattle = new(Key.F9, N, HotkeyScope.Debug, "Debug", "Fake battle effects (only with --fxtest)");
    public static readonly Hotkey DebugExplosion = new(Key.F10, N, HotkeyScope.Debug, "Debug", "Explosion at the cursor (only with --fxtest)");

    /// <summary>Every hotkey, in help order.</summary>
    public static readonly Hotkey[] All =
    [
        Pan, Rotate, ResetRotation, ResetTilt, FreeLook, FollowUnit, Cinematic, BookmarkRecall, BookmarkSave, JumpToAlert,
        GroupRecall, GroupSet, IdleEngineer, IdleFactory,
        SelectSameTypes, SelectSameTypesMap, SelectCombat, SelectDomain, SelectCommander,
        Stop, Move, AttackMove, Patrol, Guard, Launch, Teleport, SelfDestruct, DeleteWaypoint, PingAlert,
        FireState, Pause, Dive, Overcharge, Capture,
        Unload, TransportTo, Ferry, Dock,
        BuildSlots, BuildCategory, BuildTier, Rotate90, BuildGap, Upgrade,
        HotExtractor, HotPower, HotStorage, HotFactory, HotTurret, HotAntiAir, HotShield, HotLauncher, HotIntel, HotWall, HotExperimental,
        FactorySlots, FactoryRepeat, FactoryTier,
        Help, PauseGame, SpeedUp, SpeedDown, Menu, QuickSave, QuickLoad, Diplomacy, Chat, StrategicIcons, Fog, Perf, Hitboxes, AiIntent, UnitDatabase, RangeRings, MinimapZoomIn, MinimapZoomOut, Mute, MuteCtrl, Music,
        DialogConfirm, DialogCancel, ReplayPause, ReplaySpeedUp, ReplaySpeedDown,
        SandboxPanel, SandboxConsole, DebugSpawnOwn, DebugSpawnEnemy, DebugFakeBattle, DebugExplosion,
    ];

    /// <summary>Mouse actions for the help overlay.</summary>
    public static readonly MouseHelp[] Mouse =
    [
        new("Selection", "Click / drag", "Select (box: mobile units first; Shift: add / toggle)"),
        new("Selection", "Double-click", "Every unit of that type on screen (also Ctrl+click; Shift or Ctrl+Shift: add them)"),
        new("Selection", "Unit panel icon", "Click: only that type · Shift / right-click: remove it · Ctrl: that type on screen"),
        new("Selection", "Idle buttons", "Above the minimap: click = next idle engineer / factory, Shift+click = all"),
        new("Orders", "Right click", "Move / attack / assist / reclaim / repair / capture / load (Shift: queue)"),
        new("Orders", "Right click (factory)", "Set the rally point"),
        new("Orders", "Right drag", "Line formation along the drag, facing away from the camera when dragged left to right (Shift: queue; attack-move mode: attack-move)"),
        new("Orders", "Drag a waypoint", "Left-drag a selected unit's waypoint marker to move it (Del over it: delete it)"),
        new("Orders", "Alt + click", "Map ping (map or minimap; allies see it): Alt+left = alert, Alt+Shift+left = attack, Alt+right = move (placing a structure, Shift+Alt+left is the rectangle drag, not a ping)"),
        new("Orders", "Minimap", "Left: camera; in an order mode: give it there · right: move"),
        new("Building", "Shift + drag", "Placing: a line of copies"),
        new("Building", "Shift+Alt + drag", "Placing: a rectangle of copies, split among the selected engineers"),
        new("Building", "Drag (wall section)", "A wall without holes from the press to the cursor"),
        new("Camera", "Wheel", "Zoom to the cursor (zoomed out: strategic icons, F2 turns them off)"),
        new("Camera", "Ctrl + wheel", "Tilt the camera, ground level to top-down (BAR wheel zoom, the default; End resets)"),
        new("Factory", "Right-click", "On a unit button: remove one from the queue (Shift: 5)"),
    ];

    /// <summary>Help group order.</summary>
    public static readonly string[] Groups = ["Camera", "Selection", "Orders", "Toggles", "Transports", "Building", "Factory", "Game", "Dialogs", "Replay", "Sandbox", "Debug"];

    /// <summary>(10b-1) Gives every entry its field name as <see cref="Hotkey.Id"/> (runs after the fields above).</summary>
    private static readonly int IdCount = AssignIds();

    /// <summary>
    /// Can two scopes be active in the same frame? Dialogs are modal; replays have no orders, building or sandbox;
    /// the build menu and the factory panel are never shown together; factory keys are off while placing.
    /// </summary>
    public static bool Overlaps(HotkeyScope a, HotkeyScope b)
    {
        // (I6a) The family keys are live exactly when the build menu is.
        if (a == HotkeyScope.Hotbuild) a = HotkeyScope.BuildMenu;
        if (b == HotkeyScope.Hotbuild) b = HotkeyScope.BuildMenu;
        if (a == b) return true;
        if (a == HotkeyScope.Dialog || b == HotkeyScope.Dialog) return false;
        if (a > b) (a, b) = (b, a);
        return (a, b) switch
        {
            (HotkeyScope.BuildMenu, HotkeyScope.Factory) => false,
            (HotkeyScope.Factory, HotkeyScope.Placement) => false,
            (HotkeyScope.Play or HotkeyScope.Units or HotkeyScope.BuildMenu or HotkeyScope.Factory or HotkeyScope.Placement, HotkeyScope.Replay) => false,
            (HotkeyScope.Replay, HotkeyScope.Sandbox) => false,
            (HotkeyScope.Sandbox, HotkeyScope.Debug) => false,
            _ => true,
        };
    }

    /// <summary>Pairs of entries that clash: same key and modifiers, overlapping scopes, no common Share tag.</summary>
    public static List<(Hotkey A, Hotkey B, Key Key)> Clashes(IReadOnlyList<Hotkey> table)
    {
        var res = new List<(Hotkey, Hotkey, Key)>();
        for (int i = 0; i < table.Count; i++)
        for (int j = i + 1; j < table.Count; j++)
        {
            var a = table[i];
            var b = table[j];
            if (!a.Active || !b.Active) continue;
            if (a.Mods != b.Mods || !Overlaps(a.Scope, b.Scope)) continue;
            if (a.Share != null && a.Share == b.Share) continue;
            foreach (var k in a.Keys)
                if (b.Keys.Contains(k)) { res.Add((a, b, k)); break; }
        }
        return res;
    }

    public static string ModsPrefix(KeyMods m) =>
        ((m & KeyMods.Ctrl) != 0 ? "Ctrl+" : "") + ((m & KeyMods.Shift) != 0 ? "Shift+" : "") + ((m & KeyMods.Alt) != 0 ? "Alt+" : "");

    public static string KeyName(Key k) => k switch
    {
        >= Key.Zero and <= Key.Nine => ((int)(k - Key.Zero)).ToString(),
        >= Key.A and <= Key.Z => ((char)('A' + (k - Key.A))).ToString(),
        Key.Period => ".",
        Key.Comma => ",",
        Key.Equal or Key.KpAdd => "+",
        Key.Minus or Key.KpSubtract => "-",
        Key.Escape => "Esc",
        Key.Grave => "`",
        Key.PageUp => "PgUp",
        Key.PageDown => "PgDn",
        Key.KpEnter => "Enter",
        _ => k.ToString(),
    };

    private static Key[] Digits() => Enumerable.Range(0, 10).Select(i => Key.Zero + i).ToArray();

    /// <summary>The digit keys first..last (index 0 = <paramref name="first"/>).</summary>
    private static Key[] Digits(int first, int last) => Enumerable.Range(first, last - first + 1).Select(i => Key.Zero + i).ToArray();
}
