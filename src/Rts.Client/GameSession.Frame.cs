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
using Rts.Sim.Snapshot;
using Rts.Sim.Systems;

namespace Rts.Client;

public sealed partial class GameSession
{
    /// <summary>
    /// One frame (call between GameWindow.BeginFrame/EndFrame). interactive = false (pause menu / end screen open):
    /// no camera/selection/HUD input and the HUD is hidden; the world keeps rendering.
    /// </summary>
    public void Frame(float dt, bool interactive = true)
    {
        if (!interactive) _camera.EndFreeLook(); // a menu or the end of the game comes while the key is held: it needs the pointer
        if (Gfx.Vulkan) { FrameVulkan(dt, interactive); return; } // (VK4) GameSession.FrameVulkan.cs
        var ctx = Ctx;
        ctx.SyncTeamPalette(Menus.AppSettings.Current.TeamPalette); // (I5) team colours option (also changed in game)
        if (!_faultLogged && Runner.Fault is Exception fault) { _faultLogged = true; CrashLog.Record(fault, "sim thread", fatal: false); }
        _perf.BeginFrame();
        if (_studio != null) interactive = _studio.Frame(_camera); // (owner session) model photo studio: no HUD
        _pan?.Frame(_camera, dt); // (R1)
        if (_shot != null) interactive = _shot.Frame(Runner, _camera, _prof); // (V13) shot list child: no HUD
        _prof.Begin();
        _interp.Update();
        _prof.Lap("interp");
        _fog.Update(_interp, keys: interactive && _sandbox?.TextFocused != true && NetKeys == null && !KeyboardCaptured);
        _aiIntent.Update(interactive && _sandbox?.TextFocused != true && !KeyboardCaptured); // (A8)
        if (interactive && _sandbox?.TextFocused != true && !KeyboardCaptured && Hotkeys.StrategicIcons.Pressed())
            IconRenderer.Enabled = !IconRenderer.Enabled; // (owner session 2026-12-01) F2: strategic icons on / off
        _prof.Lap("fog");
        bool overUi = interactive && (_hud.MouseOverUi() | MouseOverExtraUi?.Invoke() == true);
        if (_sandbox == null) CheatToolKeys(interactive);
        if (_sandbox != null) overUi |= _sandbox.Update(dt, interactive, overUi);
        if (KeyboardCaptured) _selection.InputBlocked = true;
        if (interactive)
        {
            CameraFrame(dt, overUi); // (V11) follow / cinematic, GameSession.Camera.cs
            _ordersDemo?.Update();
            _selection.Update(overUi);
        }
        _audio.Update(dt, _interp, _selection.Selected.Count, inputBlocked: !interactive || _selection.InputBlocked);
        _alerts.Poll(_interp.Prev, _interp.Current, _interp.Poses!.Lists[UnitList.Hit], _interp.NewEffects, ctx.LocalArmy, ctx.IsEnemy, GameAudio.OnScreen, FrameClock.Time, _audio.Notify);
        if (interactive && _sandbox?.TextFocused != true && !ctx.ReadOnly && !KeyboardCaptured)
        {
            if (NetKeys != null) NetKeys();
            else GameApp.DebugKeys(ctx);
            if (Hotkeys.RangeRings.Pressed()) SelectionRangeOverlay.Enabled = !SelectionRangeOverlay.Enabled; // (10b-2)
            Minimap.HandleZoomKeys(); // (10b-2) Ctrl+= / Ctrl+-
        }
        _prof.Lap("input+audio");

        var cur = _interp.Current;
        var prev = _interp.Prev;
        float alpha = _interp.Alpha;
        _selectedSet.Fill(cur, _selection.Selected);

        Draw2D.Clear(new Colour(118, 150, 185, 255));
        PostFx.BeginScene(new Colour(118, 150, 185, 255)); // (V1) HDR scene target (off = straight into the window)
        Draw3D.ClipPlanes(CameraZoomMath.NearPlane(_camera.Distance), CameraZoomMath.Far); // close-ups: a nearer near plane
        Draw3D.Begin(_camera.Camera);
        _terrainR.Draw(_camera.Camera);
        _terrainR.DrawDeposits(_fog.Active ? _interp.Mirror : null); // (10b-2) unexplored deposits hidden
        _prof.Lap("terrain");
        bool meshes = IconRenderer.MeshesVisible(_camera.Distance) && BareScene.Shows(ScenePart.Units); // (VK5) BareScene: --bare
        if (meshes) _unitR.Draw(_interp.Poses!, cur, prev, alpha, ctx.ArmyColors);
        _prof.Lap("units");
        if (BareScene.Shows(ScenePart.Props)) _props.Draw(cur, dt);
        if (BareScene.Shows(ScenePart.Overlays))
        {
            SelectionBrackets.DrawWorld(ctx, _selection, cur, alpha); // (I3) structures: ground circle; mobile units: 2D brackets
            _prof.Lap("props+sel3d");
            _rangeRings.Draw(ctx, _selection, cur, alpha, interactive && (UserInput.KeyDown(Key.LeftShift) || UserInput.KeyDown(Key.RightShift))); // (10b-2)
            _prof.Lap("rings");
            OrderMarkers.DrawWorld(ctx, _selection); // (7b) waypoint markers, formation drag preview
            TransportOverlay.DrawWorld(ctx, _selectedSet, cur); // ferry routes, cargo/dock lines
            HitboxOverlay.DrawWorld(ctx, cur, alpha); // (owner session 2026-12-16) --hitboxes / Ctrl+F8
            ctx.Feedback.Draw();
            _stratHud.DrawWorld(cur);
            TeleportHud.DrawWorld(ctx, _selection, cur);
        }
        _prof.Lap("props+sel3d");
        if (BareScene.Shows(ScenePart.Water)) _terrainR.DrawWater();
        if (meshes) _unitR.DrawSubmerged(); // subs seen through the water
        if (meshes) _unitR.DrawStatus(_interp.Poses!, cur, alpha, ctx.ArmyColors); // cloak/EMP/stealth field
        _prof.Lap("water+subs");
        if (BareScene.Shows(ScenePart.Effects)) { _fx.Collect(dt, cur, prev, alpha, _interp.NewEffects); _fx.Draw(); }
        if (_studio == null && BareScene.Shows(ScenePart.Shields)) { _shields.Collect(dt, cur, alpha, _interp.NewEffects); _shields.Draw(); }
        Draw3D.End();
        _prof.Lap("effects");
        if (interactive && BareScene.Shows(ScenePart.Overlays)) { _hud.DrawWorld(); _sandbox?.DrawTool3D(); } // (V1) 3D overlays inside the scene target
        _prof.Lap("hud:placement");
        PostFx.EndScene(); // (V1) resolve, bloom, tone map, grading, upscale into the window
        _prof.Lap("postfx");
        if (BareScene.Shows(ScenePart.Flat)) FlatOfFrame(dt, interactive, overUi, cur, prev, alpha);
        _prof.End();
        PerfLog.Tick(_prof, _perf, cur);
        _studio?.AfterFrame();
        _shot?.AfterFrame(_prof);
    }

    /// <summary>What is drawn over the finished picture of the scene, in pixels of the window.</summary>
    private void FlatOfFrame(float dt, bool interactive, bool overUi, SimSnapshot cur, SimSnapshot prev, float alpha)
    {
        var ctx = Ctx;
        _fx.DrawOverlay(); // nuke screen flash (NukeFx), 2D in window pixels: after the composite
        OrderOverlay.DrawScreen(ctx, _selectedSet, _selection, cur, alpha, interactive && (UserInput.KeyDown(Key.LeftShift) || UserInput.KeyDown(Key.RightShift))); // (I3) order queues
        _prof.Lap("orders");
        SelectionBrackets.DrawScreen(ctx, _selection, cur, alpha); // (I3) corner brackets + control group digits
        _prof.Lap("brackets");

        _props.DrawStrategic(cur);
        IconRenderer.Draw(ctx, _interp.Poses!, cur, alpha, _selectedSet);
        _prof.Lap("icons");
        _fog.DrawBlips(cur, alpha);
        HealthBars.Draw(ctx, _selectedSet, cur, alpha); // (I3) health / shield / build bars, veterancy, icon ticks
        UpgradeOverlay.Draw(ctx, _interp.Poses!, cur, alpha);
        Rendering.Cad.CadDebug.DrawJoints(ctx.Camera.Camera); // (track C, C3) --cad-joints
        PingMarkers.DrawScreen(ctx, cur); // (7b) map pings
        if (_shot == null) _aiIntent.DrawScreen(cur); // (A8) AI intent overlay
        _prof.Lap("overlays2d");
        if (interactive)
        {
            if (_selection.IsDragging)
            {
                var r = _selection.DragRect;
                Draw2D.RectangleRec(r, new Colour(80, 200, 80, 40));
                Draw2D.RectangleLinesEx(r, 1, new Colour(120, 255, 120, 220));
            }
            UnitCard.HoverWorld(ctx, _selection, overUi || _cinematic.Active); // (I4) live card of the unit under the resting mouse
            if (_cinematic.Active) CinematicCamera.DrawLetterbox(); else _hud.Draw(); // (V11)
            _prof.Lap("hud");
            _sandbox?.Draw();
            CursorHint.Draw(ctx, _selection, overUi);
            OrderMarkers.DrawScreen(ctx, _selection, overUi);
            TeleportHud.DrawScreen(ctx, _selection, overUi);
        }
        _prof.Lap("cursor");
        if (_shot == null) _stratHud.DrawScreen(cur, dt); // (V13) shot-list frames: no banners
        _prof.Lap("strathud2d");
        if (_shot == null) _expAlert.DrawScreen(cur, dt);
        _audio.DrawOverlay();
        Cursors.Frame(ctx, _selection, overUi, interactive); // (I3) context cursor sprite, last 2D draw
        _prof.Lap("alerts");
        _perf.Draw((_unitR.DrawnUnits, _unitR.DrawCalls), _fx, cur, _hud.TopBarRect.Height, _hud.HelpOpen || _hud.DiplomacyOpen); // (I1) fps / tick / sim ms live here
    }
}
