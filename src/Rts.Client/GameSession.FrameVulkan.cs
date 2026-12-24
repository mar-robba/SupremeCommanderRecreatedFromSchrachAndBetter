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
    /// (VK4) <see cref="Frame"/> with <c>--gfx vk</c>: the same input, camera, selection, sound and 2D parts in the same order, and one place for
    /// the scene. A part that still speaks to raylib is not called here until its module ports it; VK8 deletes the other frame.
    /// </summary>
    private void FrameVulkan(float dt, bool interactive)
    {
        var ctx = Ctx;
        ctx.SyncTeamPalette(Menus.AppSettings.Current.TeamPalette);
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
        // THE SCENE (VK5): its passes, the last one into Gfx.Frame.Target.
        FrameView.Of(_camera.Camera, CameraZoomMath.NearPlane(_camera.Distance), CameraZoomMath.Far, GameWindow.Width(), GameWindow.Height());
        Atmosphere.Update(_camera.Distance);
        if (BareScene.Shows(ScenePart.Props)) // (VK7) before the effects: its flames show in this frame
        {
            _sceneMap!.Props!.Update(_interp.Mirror, prev, cur, alpha, FrameView.Current, _fx.Particles);
            _sceneMap.Wrecks!.Update(_interp.Mirror, cur.Tick, _sceneMap.Props.Tick, _sceneMap.Props.Part, FrameView.Current, _fx.Particles);
        }
        UnitPass? units = IconRenderer.MeshesVisible(_camera.Distance) && BareScene.Shows(ScenePart.Units) ? _units : null;
        _fx.Bones = units?.Bones; // (R5) shots leave the barrels of this frame
        units?.Bones.Begin(_interp.Poses!, prev, cur, alpha, Atmosphere.Time);
        _fx.Collect(dt, cur, prev, alpha, _interp.NewEffects); // (VK6) also the lights and the clock of clouds and water: before Record
        if (BareScene.Shows(ScenePart.Effects)) _fx.Upload(Gfx.Frame.Scene.EffectsDraw);
        if (_studio == null && BareScene.Shows(ScenePart.Shields))
        {
            _shields.Collect(dt, cur, alpha, _interp.NewEffects);
            Gfx.Frame.Scene.ShieldsDraw.Upload(_shields.Rows);
        }
        _prof.Lap("effects");
        // What Draw3D draws, collected for the world's last draw: the calls of the other frame, in its order.
        SelectionBrackets.DrawWorld(ctx, _selection, cur, alpha);
        _rangeRings.Draw(ctx, _selection, cur, alpha, interactive && (UserInput.KeyDown(Key.LeftShift) || UserInput.KeyDown(Key.RightShift)));
        OrderMarkers.DrawWorld(ctx, _selection);
        TransportOverlay.DrawWorld(ctx, _selectedSet, cur);
        HitboxOverlay.DrawWorld(ctx, cur, alpha);
        ctx.Feedback.Draw();
        _stratHud.DrawWorld(cur);
        TeleportHud.DrawWorld(ctx, _selection, cur);
        if (interactive) { _hud.DrawWorld(); _sandbox?.DrawTool3D(); }
        _prof.Lap("shapes3d");
        units?.SetArmies(ctx.ArmyColors);
        if (units != null)
        {
            units.Update(_interp.Poses!, cur);
            SpecialUnits.Collect(units, _interp.Poses!, prev, cur, alpha, Atmosphere.Time, _fx.Drones, _fx.Deaths);
            _gallery?.AddTo(units.OfFrame, units.Pool, Math.Max(1, ctx.ArmyColors.Length), Atmosphere.Time);
        }
        _prof.Lap("units");
        Gfx.Frame.Scene.Record(Gfx.Frame, _sceneMap!, _camera.Camera, CameraZoomMath.NearPlane(_camera.Distance), alpha, units);
        _prof.Lap("scene");
        if (!BareScene.Shows(ScenePart.Flat)) // (VK5) --bare
        {
            _prof.End();
            PerfLog.Tick(_prof, _perf, cur);
            _studio?.AfterFrame();
            _shot?.AfterFrame(_prof);
            return;
        }

        _fx.DrawOverlay(); // the nuke's white flash, over the finished picture
        OrderOverlay.DrawScreen(ctx, _selectedSet, _selection, cur, alpha, interactive && (UserInput.KeyDown(Key.LeftShift) || UserInput.KeyDown(Key.RightShift))); // (I3) order queues
        _prof.Lap("orders");
        SelectionBrackets.DrawScreen(ctx, _selection, cur, alpha); // (I3) corner brackets + control group digits
        _prof.Lap("brackets");

        float icons = IconRenderer.IconFade(_camera.Distance);
        _marks!.Update(_interp.Poses!, cur, _selectedSet, ctx.ArmyColors, Gfx.Frame.Width / (float)Math.Max(1, GameWindow.Width()));
        _marks.AddWrecks(_sceneMap!.Wrecks!.Rows, icons); // (VK7) under the icons
        _marks.Add(UnitMarks.Marks.Icons, icons);
        _prof.Lap("icons");
        _marks.AddBlips(FrameClock.Time);
        HealthBars.Zoom zoom = HealthBars.ZoomOf(_camera.Distance, IconRenderer.MeshesVisible(_camera.Distance)); // (R6)
        if (zoom == HealthBars.Zoom.Icon) _marks.Add(UnitMarks.Marks.Ticks, icons);
        else _marks.AddBars(_interp.Poses!.Lists, cur, _selectedSet, zoom, Menus.AppSettings.Current.AlwaysHealthBars); // (I3) health / shield / build bars, veterancy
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
        _perf.Draw(units == null ? default : (units.Seen.Units, units.Seen.Groups), _fx, cur, _hud.TopBarRect.Height, _hud.HelpOpen || _hud.DiplomacyOpen, units?.Bones.Count); // (I1) fps / tick / sim ms live here
        _prof.End();
        PerfLog.Tick(_prof, _perf, cur);
        _studio?.AfterFrame();
        _shot?.AfterFrame(_prof);
    }
}
