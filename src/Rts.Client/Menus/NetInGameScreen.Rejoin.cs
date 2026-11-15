using Raylib_cs;
using Rts.Client.UI;
using Rts.Net.Session;

namespace Rts.Client.Menus;

/// <summary>(12a-1) A client that lost the connection to the host: a "Connection lost" panel with Reconnect (joins the
/// same address with the same name: the host gives the army back after the catch-up), "Keep playing offline" and
/// Leave. <c>--net-lost-demo</c> shows the panel for screenshots.</summary>
public sealed partial class NetInGameScreen
{
    private string? _lostReason;
    private bool _lostDismissed;

    /// <summary>Called on <see cref="DisconnectedEvent"/> (a client only).</summary>
    private void OnConnectionLost(string reason)
    {
        _lostReason = reason;
        _lostDismissed = false;
    }

    /// <summary>Draws the panel while the connection is lost (true = the screen was left).</summary>
    private bool DrawConnectionLost()
    {
        if (_opt.NetLostDemo && _lostReason == null && _frames > 30) _lostReason = "connection reset by peer";
        if (_lostReason == null || _lostDismissed || _net.IsHost || _state == State.Stats) return false;
        int sw = Ui.Sw, sh = Ui.Sh;
        Raylib.DrawRectangle(0, 0, sw, sh, new Color(0, 0, 0, 120));
        float w = Ui.P(440), h = Ui.P(190);
        var p = Ui.R((sw - w) * 0.5f, (sh - h) * 0.4f, w, h);
        Ui.Panel(p);
        Ui.PanelTitle(p, "Connection lost");
        float x = p.X + Ui.P(22), y = p.Y + Ui.P(40);
        string where = _net is ClientSession c ? c.HostEndpoint : "the host";
        Ui.Text(Ui.Fit($"The connection to {where} was lost ({_lostReason}).", p.Width - Ui.P(44), Ui.F(12)), x, y, Ui.F(12), Ui.TextColor);
        Ui.Text(Ui.Fit(_game.IsObserver ? "Reconnect to watch the game again."
            : "Reconnect to command your army again (the AI may play it meanwhile).", p.Width - Ui.P(44), Ui.F(11)), x, y + Ui.P(22), Ui.F(11), Ui.TextDim);
        float bw = (p.Width - Ui.P(44) - Ui.P(20)) / 3f, by = p.Y + p.Height - Ui.P(54);
        if (MenuUi.BigButton(Ui.R(x, by, bw, Ui.P(36)), "Reconnect") && _net is ClientSession cs)
        {
            _app.Options.JoinAddress = cs.HostEndpoint; // MultiplayerScreen joins it once, with the same name
            _app.Options.PlayerName = cs.LocalName;
            _app.Go(new MultiplayerScreen(_app));
            return true;
        }
        if (MenuUi.BigButton(Ui.R(x + bw + Ui.P(10), by, bw, Ui.P(36)), "Play offline")) _lostDismissed = true;
        if (MenuUi.BigButton(Ui.R(x + 2 * (bw + Ui.P(10)), by, bw, Ui.P(36)), "Leave"))
        {
            _app.Go(new MultiplayerScreen(_app, "Connection lost: " + _lostReason));
            return true;
        }
        return false;
    }
}
