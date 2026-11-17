using System.Numerics;
using Raylib_cs;
using Rts.Client.Rendering;
using Rts.Client.Input;
using Rts.Sim.Snapshot;
using Mode = Rts.Client.Input.SelectionController.CommandMode;

namespace Rts.Client.UI;

/// <summary>
/// SupCom-like HUD: top resource bar, bottom-left minimap, unit info panel, order buttons, construction menu
/// (engineers) / factory queue panel, placement ghost, mode hints, self-destruct confirmation, tooltips.
/// Immediate-mode: input for panels is handled while drawing. <see cref="MouseOverUi"/> must be called first
/// each frame (it computes the layout and blocks world input under every panel).
/// </summary>
public sealed class Hud : IDisposable
{
    private readonly GameContext _ctx;
    private readonly SelectionController _sel;
    /// <summary>Legacy unscaled top bar height (the real height is TopBarRect.Height).</summary>
    public const int TopBarHeight = 30;

    private readonly Minimap _minimap;
    private readonly UnitPanel _info;
    private readonly OrdersPanel _orders;
    private readonly BuildMenu _build;
    private readonly FactoryPanel _factory;
    private readonly UpgradePanel _upgrade;
    private readonly EnhancementPanel _enh;
    private readonly HelpOverlay _help;
    private readonly DiplomacyPanel _diplo; // (6b) F4
    private readonly IdleButtons _idle;
    private readonly UnitCapCounter _capCounter = new(); // (6b)
    private UiStartup? _startup;
    private TechDemo? _techDemo;

    private enum BuildKind { None, Engineer, Factory, Upgrade }
    private BuildKind _buildKind;
    private Rectangle _top, _mini, _infoR, _ordersR, _buildR, _dialogR, _helpR;
    private HudRects _rects; // (I5) this frame's UiLayout
    private bool _showSelectionPanels;
    private int _frame, _preFrame = -1, _dialogFrames;

    public Hud(GameContext ctx, SelectionController sel)
    {
        _ctx = ctx;
        _sel = sel;
        _minimap = new Minimap(ctx, sel);
        _info = new UnitPanel(ctx, sel);
        _orders = new OrdersPanel(ctx, sel);
        _build = new BuildMenu(ctx, sel);
        _factory = new FactoryPanel(ctx, sel);
        _upgrade = new UpgradePanel(ctx, sel);
        _enh = new EnhancementPanel(ctx, sel);
        _help = new HelpOverlay(ctx);
        _diplo = new DiplomacyPanel(ctx, sel);
        _idle = new IdleButtons(ctx, sel);
    }

    /// <summary>The F1 help overlay is open (Esc closes it instead of opening the pause menu).</summary>
    public bool HelpOpen => _help.Open;

    /// <summary>(6b) The F4 diplomacy panel is open (Esc closes it: <see cref="CloseDiplomacy"/>).</summary>
    public bool DiplomacyOpen => _diplo.Open;
    public void CloseDiplomacy() => _diplo.Close();

    public Rectangle TopBarRect => _top;

    /// <summary>Frees GPU resources (minimap texture) when the game ends.</summary>
    public void Dispose() => _minimap.Dispose();

    /// <summary>CLI helpers (--select, --ui-demo, --ui-place, --mouse, --help-overlay) for automated screenshots.</summary>
    public void ApplyStartupOptions(ClientOptions o)
    {
        if (o.Select != null || o.UiDemo || o.UiPlace != null || o.MousePos != null) _startup = new UiStartup(_ctx, _sel, o);
        if (o.TechDemo) _techDemo = new TechDemo(_ctx, _sel, o);
        if (o.HelpOverlay && !_help.Open) _help.Toggle();
        if (o.Diplomacy && !_diplo.Open) _diplo.Toggle();
    }

    /// <summary>True if the mouse is over a HUD panel (camera/selection should ignore it).</summary>
    public bool MouseOverUi()
    {
        PreFrame();
        Layout();
        if (_sel.PendingSelfDestruct != null || _minimap.Dragging || _help.Open) return true;
        var m = Ui.Mouse;
        // The outermost pixels belong to camera edge-scrolling, even over the top bar.
        if (m.X <= 3 || m.Y <= 3 || m.X >= Ui.Sw - 4 || m.Y >= Ui.Sh - 4) return false;
        bool Hit(Rectangle r) => r.Width > 0 && Raylib.CheckCollisionPointRec(m, r);
        if (Hit(_top) || Hit(_mini) || _idle.Hit(m) || _diplo.Hit(m)) return true;
        if (_showSelectionPanels && (Hit(_infoR) || (!_ctx.ReadOnly && Hit(_ordersR)))) return true;
        if (!_ctx.ReadOnly && _enh.Hit(m)) return true;
        return _buildKind != BuildKind.None && Hit(_buildR);
    }

    /// <summary>Once-per-frame work that must happen before world input (startup helpers, modal state).</summary>
    private void PreFrame()
    {
        if (_preFrame == _frame) return;
        _preFrame = _frame;
        Ui.BeginFrame();
        _startup?.Update();
        _techDemo?.Update();
        _help.Update();
        _diplo.Update(_ctx.Snapshots.Current);
        _sel.InputBlocked = _sel.PendingSelfDestruct != null || _help.Open;
    }

    private void Layout()
    {
        Ui.BeginFrame();
        var snap = _ctx.Snapshots.Current;
        _showSelectionPanels = false;
        foreach (var h in _sel.Selected)
            if (snap.TryGetUnit(h.Index, h.Generation, out _)) { _showSelectionPanels = true; break; }
        bool act = _showSelectionPanels && !_ctx.ReadOnly; // replays: info only, no orders / build / factory panels

        // (I5) Every rectangle from the one pure layout (settings "HUD layout", centre band, hidden panels).
        _rects = UiLayout.Compute(HudInput(_showSelectionPanels, act ? _orders.Refresh(snap) : OrdersPanel.Width, EnhancementPanel.Height));
        (_top, _mini, _infoR, _ordersR) = (_rects.Top, _rects.Minimap, _rects.Info, _rects.Orders);
        var slot = _rects.Build;
        Rectangle Fit(float desired) => new(slot.X, slot.Y, MathF.Round(MathF.Min(slot.Width, desired)), slot.Height);
        _buildKind = BuildKind.None;
        if (act && slot.Width > 0)
        {
            if (_build.Refresh(snap)) { _buildKind = BuildKind.Engineer; _buildR = Fit(_build.DesiredWidth()); }
            else if (_factory.Refresh(snap)) { _buildKind = BuildKind.Factory; _buildR = Fit(_factory.DesiredWidth()); }
            else if (_upgrade.Refresh(snap)) { _buildKind = BuildKind.Upgrade; _buildR = Fit(_upgrade.DesiredWidth()); }
        }
        _enh.Layout(snap, act, _rects.Enh, _rects.EnhX); // enhancement strip above the build panel
        _idle.Layout(snap, _rects.Idle);
    }

    /// <summary>(I5) The layout input of this frame (screen, scale, the player's HUD settings).</summary>
    public static HudLayoutInput HudInput(bool selection, float ordersWidth, float enhHeight)
    {
        var st = Menus.AppSettings.Current;
        return new HudLayoutInput(Ui.Sw, Ui.Sh, Ui.S, (HudLayout)st.HudLayout, st.HudCentreBand, (HudHide)st.HudHide,
            st.MinimapSize, selection, ordersWidth, enhHeight);
    }

    /// <summary>(V1) 3D overlays (placement ghost, queued build ghosts of the selection): drawn in the scene pass,
    /// before the post-fx composite, so the scene depth occludes them.</summary>
    public void Draw3D()
    {
        Raylib.BeginMode3D(_ctx.Camera.Camera);
        _sel.Placement.Draw3D(_sel.Selected);
        Raylib.EndMode3D();
    }

    public void Draw()
    {
        PreFrame();
        Ui.BeginDraw();
        Layout();
        var snap = _ctx.Snapshots.Current;

        _sel.Placement.DrawOverlay();
        FrameProfiler.Sub("hud:placement");

        bool dialog = _sel.PendingSelfDestruct != null;
        if (dialog) HandleDialogInput();
        else
        {
            _dialogFrames = 0;
            if (_sel.InputBlocked || _ctx.ReadOnly) { } // sandbox console typing / map tool / replay: no build hotkeys
            else if (_buildKind == BuildKind.Engineer) _build.HandleHotkeys();
            else if (_buildKind == BuildKind.Factory && !_sel.Placement.Active) _factory.HandleHotkeys(snap);
            if (!_sel.Placement.Active && !_ctx.ReadOnly) UpgradeUi.HandleHotkey(_ctx, _sel.Selected, snap);
        }

        DrawTopBar(snap);
        FrameProfiler.Sub("hud:topbar");
        if (_mini.Width > 0) _minimap.Draw(_mini);
        FrameProfiler.Sub("hud:minimap");
        _idle.Draw(snap);
        FrameProfiler.Sub("hud:idle");
        if (_showSelectionPanels)
        {
            if (_infoR.Width > 0) _info.Draw(_infoR, snap);
            FrameProfiler.Sub("hud:unitpanel");
            if (!_ctx.ReadOnly) _orders.Draw(_ordersR, snap);
            FrameProfiler.Sub("hud:orders");
        }
        if (_buildKind == BuildKind.Engineer) _build.Draw(_buildR, snap);
        else if (_buildKind == BuildKind.Factory) _factory.Draw(_buildR, snap);
        else if (_buildKind == BuildKind.Upgrade) _upgrade.Draw(_buildR, snap);
        _enh.Draw(snap);

        DrawModeHints();
        DrawEndOfGame(snap);
        if (dialog) DrawDialog();
        _diplo.Draw(snap);
        Ui.DrawTooltip();
        _help.Draw();
        _frame++;
    }

    // ------------------------------------------------------------------ top bar

    private void DrawTopBar(SimSnapshot snap)
    {
        var r = _top;
        float plateEnd = (uint)_ctx.LocalArmy < (uint)snap.Armies.Length // (I5) the skin's top bar: plates behind resources / buttons
            ? ResourceBar.RightEdge(r) + Ui.P(26) + Ui.Measure(UnitCapCounter.Format(snap.Armies[_ctx.LocalArmy].UnitCount, snap.Armies[_ctx.LocalArmy].UnitCap), Ui.F(12), true)
            : r.X + r.Width * 0.3f;
        Ui.TopBar(r, UiSkin.Current, plateEnd, r.X + r.Width - (r.Height - Ui.P(8)) - Ui.P(12) - (DiplomacyPanel.Available(_ctx, snap) ? Ui.P(90) : 0));
        float leftLimit = r.X + r.Width * 0.55f; // (I5) the stats never run into the resource bars / unit counter
        if ((uint)_ctx.LocalArmy < (uint)snap.Armies.Length)
        {
            var la = snap.Armies[_ctx.LocalArmy];
            ResourceBar.Draw(r, la);
            float capX = ResourceBar.RightEdge(r) + Ui.P(14);
            _capCounter.Draw(r, capX, snap, la); // (6b) units n/cap
            leftLimit = MathF.Max(leftLimit, capX + Ui.Measure(UnitCapCounter.Format(la.UnitCount, la.UnitCap), Ui.F(12), true) + Ui.P(12));
        }

        // Help button (far right) and stats.
        float hs = r.Height - Ui.P(8);
        _helpR = new Rectangle(r.X + r.Width - hs - Ui.P(6), Ui.P(4), hs, hs);
        var st = Ui.Button(_helpR, true, _help.Open);
        Ui.TextCentered("?", _helpR, Ui.F(13), Ui.TextColor, true);
        if (st.Left) _help.Toggle();
        if (st.Hover) Ui.Tooltip(_helpR, $"Controls  [{Hotkeys.Help.Label}]", "Every hotkey and mouse action", above: false);
        float statsRight = _helpR.X;
        if (DiplomacyPanel.Available(_ctx, snap))
        {
            var dr = new Rectangle(_helpR.X - Ui.P(90), _helpR.Y, Ui.P(84), hs);
            _diplo.DrawButton(dr);
            statsRight = dr.X;
        }

        int fs = Ui.F(11.5f);
        string speed = $"x{_ctx.Runner.Speed:0.##}{(_ctx.Runner.Paused ? "  PAUSED" : "")}";
        string stats = $"{Raylib.GetFPS()} fps  ·  tick {snap.Tick}  ·  sim {snap.TickDurationMs:F1} ms  ·  units {snap.UnitCount}  ·  {speed}";
        float sx = statsRight - Ui.P(10) - Ui.Measure(stats, fs);
        if (sx > leftLimit)
            Ui.Text(stats, sx, (r.Height - fs) * 0.5f - 1, fs, _ctx.Runner.Paused ? Ui.Warn : Ui.TextDim);
        else
        {
            string shortStats = $"{Raylib.GetFPS()} fps · {speed}";
            float shx = statsRight - Ui.P(10) - Ui.Measure(shortStats, fs);
            if (shx > leftLimit) Ui.Text(shortStats, shx, (r.Height - fs) * 0.5f - 1, fs, Ui.TextDim);
        }
    }

    // ------------------------------------------------------------------ mode hints

    private void DrawModeHints()
    {
        string? banner = null, cursor = null;
        var col = Ui.Warn;
        if (_sel.Placement.Active)
        {
            var bp = _sel.Placement.Blueprint!;
            banner = $"PLACE {bp.Name.ToUpperInvariant()}  ·  LMB place  ·  Shift+LMB queue  ·  Shift+drag line  ·  R rotate  ·  RMB / Esc cancel";
            col = new Color(140, 230, 150, 255);
            if (_sel.Placement.LineHint() is { } lineHint) cursor = lineHint;
            else if (_sel.Placement.HasPos && _sel.Placement.Error != PlacementError.None)
                cursor = PlacementGrid.Describe(_sel.Placement.Error);
        }
        else if (_sel.Mode != Mode.Normal)
        {
            (banner, cursor, col) = _sel.Mode switch
            {
                Mode.AttackMove => ("ATTACK-MOVE: click a target point or an enemy (Shift: queue, RMB cancel)", "Attack-move", new Color(255, 120, 100, 255)),
                Mode.Patrol => ("PATROL: click patrol point (Shift: add points, RMB cancel)", "Patrol", new Color(120, 190, 255, 255)),
                Mode.Move => ("MOVE: click destination (Shift: queue, RMB cancel)", "Move", new Color(130, 230, 130, 255)),
                Mode.Guard => ("GUARD / ASSIST: click a friendly unit (RMB cancel)", "Guard / assist", new Color(240, 210, 100, 255)),
                Mode.Capture => ("CAPTURE: click an enemy unit (Shift: queue, RMB cancel)",
                                 _sel.HoverAction.Kind == ContextKind.Capture ? null : "Capture: pick an enemy unit", CursorHint.CaptureColor),
                _ => TransportInput.ModeHint(_ctx, _sel) ?? (null, null, col),
            };
        }
        if (banner != null)
        {
            int fs = Ui.F(13);
            float w = Ui.Measure(banner, fs, true) + Ui.P(20);
            var br = new Rectangle(MathF.Round((Ui.Sw - w) * 0.5f), _top.Height + Ui.P(8), MathF.Round(w), fs + Ui.P(10));
            Raylib.DrawRectangleRec(br, new Color(10, 14, 20, 200));
            Raylib.DrawRectangleLinesEx(br, 1, ColorUtil.WithAlpha(col, 160));
            Ui.Text(banner, br.X + Ui.P(10), br.Y + Ui.P(5) - 1, fs, col, true);
        }
        if (cursor != null && !MouseOverPanels())
        {
            int fs = Ui.F(12);
            var m = Ui.Mouse;
            var tc = _sel.Placement.Active && !_sel.Placement.LineActive ? Ui.Bad : col;
            Ui.TextShadow(cursor, m.X + Ui.P(18), m.Y + Ui.P(14), fs, tc, true);
        }
    }

    private bool MouseOverPanels()
    {
        var m = Ui.Mouse;
        return Raylib.CheckCollisionPointRec(m, _mini) || Raylib.CheckCollisionPointRec(m, _top) || _idle.Hit(m)
            || (_showSelectionPanels && (Raylib.CheckCollisionPointRec(m, _infoR) || Raylib.CheckCollisionPointRec(m, _ordersR)))
            || (_buildKind != BuildKind.None && Raylib.CheckCollisionPointRec(m, _buildR)) || _enh.Hit(m);
    }

    // ------------------------------------------------------------------ self-destruct confirmation

    private (Rectangle yes, Rectangle no) DialogButtons()
    {
        float w = Ui.P(380), h = Ui.P(118);
        _dialogR = new Rectangle(MathF.Round((Ui.Sw - w) * 0.5f), MathF.Round(Ui.Sh * 0.36f - h * 0.5f), w, h);
        float bw = Ui.P(150), bh = Ui.P(30);
        float by = _dialogR.Y + h - bh - Ui.P(12);
        var yes = new Rectangle(_dialogR.X + w * 0.5f - bw - Ui.P(6), by, bw, bh);
        var no = new Rectangle(_dialogR.X + w * 0.5f + Ui.P(6), by, bw, bh);
        return (yes, no);
    }

    private void HandleDialogInput()
    {
        var (yes, no) = DialogButtons();
        bool first = _dialogFrames++ == 0;
        bool click = Raylib.IsMouseButtonPressed(MouseButton.Left);
        bool confirm = Hotkeys.DialogConfirm.Pressed() || (!first && Hotkeys.SelfDestruct.Pressed())
                       || (click && Raylib.CheckCollisionPointRec(Ui.Mouse, yes));
        bool cancel = Hotkeys.DialogCancel.Pressed()
                      || (click && Raylib.CheckCollisionPointRec(Ui.Mouse, no))
                      || Raylib.IsMouseButtonPressed(MouseButton.Right);
        if (confirm) _sel.ConfirmSelfDestruct();
        else if (cancel) _sel.PendingSelfDestruct = null;
        Ui.ConsumeClicks();
    }

    private void DrawDialog()
    {
        if (_sel.PendingSelfDestruct is not { } units) return;
        Raylib.DrawRectangle(0, 0, Ui.Sw, Ui.Sh, new Color(0, 0, 0, 110));
        var (yes, no) = DialogButtons();
        Ui.Panel(_dialogR);
        Raylib.DrawRectangleLinesEx(_dialogR, 2, new Color(200, 70, 60, 255));
        Ui.Text("SELF-DESTRUCT", _dialogR.X + Ui.P(14), _dialogR.Y + Ui.P(12), Ui.F(15), new Color(255, 120, 100, 255), true);
        Ui.Text($"Destroy {units.Length} selected unit{(units.Length == 1 ? "" : "s")}? This cannot be undone.", _dialogR.X + Ui.P(14), _dialogR.Y + Ui.P(36), Ui.F(12), Ui.TextColor);
        Ui.Button(yes, true, false, new Color(120, 40, 36, 255));
        Ui.TextCentered("Destroy  [Enter]", yes, Ui.F(12), Color.White, true);
        Ui.Button(no);
        Ui.TextCentered("Cancel  [Esc]", no, Ui.F(12), Ui.TextColor, true);
    }

    // ------------------------------------------------------------------ overlays

    private void DrawEndOfGame(SimSnapshot snap)
    {
        if (snap.WinningTeam >= 0 && (uint)_ctx.LocalArmy < (uint)snap.Armies.Length)
        {
            bool won = snap.Armies[_ctx.LocalArmy].Team == snap.WinningTeam;
            string t = won ? "VICTORY" : "DEFEAT";
            int fs = Ui.F(64);
            float w = Ui.Measure(t, fs, true);
            Ui.TextShadow(t, (Ui.Sw - w) * 0.5f, Ui.Sh / 3f, fs, won ? Color.Gold : Color.Red, true);
        }
        if (_ctx.Runner.Fault is Exception e)
        {
            int sh = Ui.Sh, sw = Ui.Sw;
            Raylib.DrawRectangle(0, sh / 2 - 40, sw, 120, new Color(80, 0, 0, 230));
            Ui.Text("SIMULATION CRASHED: " + e.GetType().Name + ": " + e.Message, 20, sh / 2 - 30, Ui.F(16), Color.White, true);
            Ui.Text((e.StackTrace ?? "").Split('\n').FirstOrDefault() ?? "", 20, sh / 2, Ui.F(13), Color.LightGray);
        }
    }
}
