using System.Numerics;
using Rts.Platform;
using Rts.Client.Audio;
using Rts.Client.Input;
using Rts.Client.Menus;
using Rts.Client.Persistence;
using Rts.Client.Rendering;
using Rts.Client.Sandbox;
using Rts.Client.UI;
using Rts.Sim;
using Rts.Sim.Data;
using Rts.Sim.Orders;
using Rts.Sim.Persistence;
using Rts.Sim.Systems;

namespace Rts.Client;

public sealed partial class GameSession
{
    /// <summary>
    /// True if Esc should open the pause menu: no command mode, no placement, no dialog. With units selected Esc
    /// first clears the selection (returns false then).
    /// </summary>
    public bool HandleEscapeForPause()
    {
        if (!MenuUi.KeyPressed(Key.Escape)) return false;
        if (_sandbox != null && _sandbox.WantsEscape) return false; // closes the console / cancels the sandbox tool
        if (_hud.HelpOpen) return false; // Esc closes the F1 help (Hud)
        if (_hud.DiplomacyOpen) { _hud.CloseDiplomacy(); return false; } // (6b) Esc closes the F4 diplomacy panel
        var s = _selection;
        if (s.Mode != SelectionController.CommandMode.Normal || s.Placement.Active || s.PendingSelfDestruct != null) return false;
        if (s.Selected.Count > 0)
        {
            s.Selected.Clear();
            return false;
        }
        return true;
    }

    /// <summary>
    /// (6b) Cheat tools in a normal game: with the Cheats option on, F9 / F10 send <c>EnableCheatToolsCommand</c> and open
    /// the sandbox panel / console once the snapshot shows the sandbox status; cheats off = a toast, nothing else.
    /// </summary>
    private void CheatToolKeys(bool interactive)
    {
        var snap = _interp.Current;
        if (_cheatToolsPending != 0)
        {
            if (snap?.Sandbox == null) return;
            _sandbox = new SandboxController(Ctx, _selection, _opt);
            if (_cheatToolsPending == 1) _sandbox.TogglePanel();
            else _sandbox.ToggleConsole();
            _cheatToolsPending = 0;
            return;
        }
        if (!interactive || Ctx.ReadOnly || KeyboardCaptured || EffectsRenderer.DebugKeysEnabled || snap == null) return;
        bool panel = Hotkeys.SandboxPanel.Pressed(), console = Hotkeys.SandboxConsole.PressedIndex() == 0;
        if (!panel && !console) return;
        if (!snap.Options.Cheats && snap.Sandbox == null)
        {
            Toasts.Show("Cheats are off in this game");
            return;
        }
        _cheatToolsPending = panel ? 1 : 2;
        if (snap.Sandbox == null) Runner.Enqueue(new EnableCheatToolsCommand(LocalArmy));
    }
}
