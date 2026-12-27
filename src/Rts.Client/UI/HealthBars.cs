using System.Numerics;
using Rts.Platform;
using Rts.Client.Rendering;
using Rts.Sim.Combat;
using Rts.Sim.Snapshot;
using Rts.Sim.World;

namespace Rts.Client.UI;

/// <summary>
/// (I3) Unit health bars as in SupCom: a bar above each unit (width by unit size, height by <see cref="Ui.S"/>), the shield
/// bar above it (blue, grey while recharging), a blue build bar for units under construction, veterancy pips at the right
/// end, the fuel sliver of selected aircraft below. Which units get one depends on the zoom (<see cref="ZoomOf"/>,
/// <see cref="Show"/>, pure and tested): close = damaged / selected / building units, mid = selected units only, icon zoom
/// = no bars, a health tick under the icon of damaged units. Settings → Gameplay "Always show health bars"
/// (<see cref="Menus.AppSettings.AlwaysHealthBars"/>) = every unit at close and mid zoom. All pieces go through one
/// <see cref="RectBatch"/>.
/// </summary>
public static class HealthBars
{
    public enum Zoom { Close, Mid, Icon }

    /// <summary>Camera distance up to which damaged units show their bar (beyond: selected only, then icons).</summary>
    public const float CloseDistance = 95f;

    /// <summary>Health fraction below which a unit counts as damaged.</summary>
    public const float DamagedBelow = 0.999f;

    public static readonly Colour ShieldCol = new(90, 190, 255, 255);
    public static readonly Colour ShieldDownCol = new(120, 120, 150, 255);

    /// <summary>Zoom band of the camera (pure).</summary>
    public static Zoom ZoomOf(float camDistance, bool meshesVisible) =>
        !meshesVisible || camDistance > IconRenderer.IconDistance ? Zoom.Icon : camDistance > CloseDistance ? Zoom.Mid : Zoom.Close;

    /// <summary>Bar width in pixels (pure): the unit's size class (world radius, scaled by the UI scale) sets a band
    /// of 0.5-1.6 × a base width; within it the bar follows the unit's screen size, so it stays readable at mid zoom
    /// and does not dwarf the unit up close. 1.2 × the screen radius ≈ the unit's width: a packed blob spaces units
    /// ~1.8 radii apart, so neighbouring bars keep a gap (1.7 × fused 500 tanks into solid stripes, I3 agent 3).</summary>
    public static float Width(float worldRadius, float screenRadius, float uiScale)
    {
        float b = Math.Clamp(14f + worldRadius * 6f, 18f, 60f) * uiScale;
        return MathF.Round(Math.Clamp(screenRadius * 1.2f, b * 0.5f, b * 1.6f));
    }

    /// <summary>Bar height in pixels (pure).</summary>
    public static float Height(float uiScale) => MathF.Max(2f, MathF.Round(3f * uiScale));

    /// <summary>Health colour: green above half, amber above a quarter, red below (the HUD's Good / Warn / Bad).</summary>
    public static Colour HealthColor(float f) => f > 0.5f ? Ui.Good : f > 0.25f ? Ui.Warn : Ui.Bad;

    /// <summary>Top-left of the health bar of a unit centred at <paramref name="s"/> with screen radius
    /// <paramref name="screenRadius"/>: just above its selection bracket (pure).</summary>
    public static Vector2 BarOrigin(Vector2 s, float screenRadius, float width, float uiScale)
    {
        float top = s.Y - MathF.Max(screenRadius * 1.1f, 6f * uiScale) - MathF.Round(2f * uiScale) - Height(uiScale);
        return new Vector2(MathF.Round(s.X - width * 0.5f), MathF.Round(top));
    }

    private static readonly SlotSet Visit = new(), Shielded = new();
    private static int[] _shieldOf = []; // by slot, for those of Shielded
    private static readonly Colour Back = new(0, 0, 0, 200);
    private static readonly Colour Empty = new(40, 40, 40, 200);

    /// <summary>2D pass, after the icons: bars or icon ticks of the units in <paramref name="cur"/>.</summary>
    public static void Draw(GameContext ctx, SlotSet selected, SimSnapshot cur, float alpha)
    {
        float dist = ctx.Camera.Distance;
        var zoom = ZoomOf(dist, IconRenderer.MeshesVisible(dist));
        bool always = Menus.AppSettings.Current.AlwaysHealthBars;
        var cam = ctx.Camera.Camera;
        float sw = GameWindow.Width(), sh = GameWindow.Height();
        var pj = OrderOverlay.ScreenProjector.From(cam, sw, sh);
        if (zoom == Zoom.Icon) { DrawTicks(ctx, cur, alpha, pj); return; }
        if (!always && zoom == Zoom.Mid && selected.Next(0) < 0) return;
        var right = Vector3.Normalize(Vector3.Cross(cam.Target - cam.Position, cam.Up));
        var poses = ctx.Snapshots.Poses!;
        Shielded.Clear();
        if (_shieldOf.Length < cur.SlotToView.Length) _shieldOf = new int[cur.SlotToView.Length];
        for (int i = 0; i < cur.ShieldCount; i++)
        {
            Shielded.Add(cur.Shields[i].Unit);
            _shieldOf[cur.Shields[i].Unit] = i;
        }
        Candidates(Visit, poses.Lists, cur, selected, zoom, always);
        float S = Ui.S, h = Height(S), sh2 = MathF.Max(2f, MathF.Round(2f * S)), pip = MathF.Max(2f, MathF.Round(3f * S));
        RectBatch.Begin();
        using (Rendering.LoopTimer.Time(Rendering.UnitLoop.HealthBars)) // (R1)
        for (int slot = Visit.Next(0); slot >= 0; slot = Visit.Next(slot + 1))
        {
            ref var v = ref cur.At(slot);
            bool sel = selected.Contains(slot), hasShield = Shielded.Contains(slot);
            bool building = (v.Flags & UnitFlags.UnderConstruction) != 0;
            int si = hasShield ? _shieldOf[slot] : -1;
            var bp = ctx.Db[v.Bp];
            var pos = poses.PlaceAt(slot, alpha);
            var centre = pos + new Vector3(0, bp.Visual.Size.Y * 0.5f, 0);
            if (!pj.Project(centre, out var s) || !pj.OnScreen(s, 80)) continue;
            float wr = SelectionBrackets.Radius(bp), rpx = wr * pj.PixelsPerUnit(centre, right);
            float w = Width(wr, rpx, S);
            var o = BarOrigin(s, rpx, w, S);
            float f = Math.Clamp(building ? v.BuildFrac : v.HealthFrac, 0f, 1f);
            RectBatch.Rect(o.X - 1, o.Y - 1, w + 2, h + 2, Back);
            RectBatch.Rect(o.X, o.Y, w, h, Empty);
            RectBatch.Rect(o.X, o.Y, MathF.Round(w * f), h, building ? Ui.BuildBlue : HealthColor(f));
            if (hasShield && !building)
            {
                ref var sv = ref cur.Shields[si];
                float y = o.Y - 2 - sh2;
                RectBatch.Rect(o.X - 1, y - 1, w + 2, sh2 + 1, Back);
                RectBatch.Rect(o.X, y, MathF.Round(w * Math.Clamp(sv.Up ? sv.HpFrac : sv.RechargeFrac, 0f, 1f)), sh2, sv.Up ? ShieldCol : ShieldDownCol);
            }
            int vet = building ? 0 : v.VetLevel; // (M5)
            for (int p = 0; p < vet; p++)
            {
                float px = o.X + w + 2 + p * (pip + 1);
                RectBatch.Rect(px - 1, o.Y + h * 0.5f - pip * 0.5f - 1, pip + 2, pip + 2, Back);
                RectBatch.Rect(px, o.Y + h * 0.5f - pip * 0.5f, pip, pip, Ui.EnergyColor);
            }
            if (sel && !building && v.Fuel >= 0) // aircraft fuel, below the bar
            {
                float y = o.Y + h + 2;
                RectBatch.Rect(o.X - 1, y - 1, w + 2, sh2 + 2, Back);
                RectBatch.Rect(o.X, y, MathF.Round(w * Math.Clamp(v.Fuel, 0f, 1f)), sh2, v.Fuel > 0.25f ? new Colour(235, 165, 60, 255) : new Colour(235, 70, 50, 255));
            }
        }
        RectBatch.End();
    }

    /// <summary>The units that get a bar, on the screen or not (pure): none at icon zoom; "always" = every unit; close = selected, damaged
    /// (the shield too) or under construction; mid = selected.</summary>
    public static void Candidates(SlotSet into, UnitLists lists, SimSnapshot cur, SlotSet selected, Zoom zoom, bool always)
    {
        into.Clear();
        if (zoom == Zoom.Icon) return;
        if (always)
        {
            into.Add(lists[UnitList.Structures]);
            into.Add(lists[UnitList.Mobiles]);
            return;
        }
        for (int s = selected.Next(0); s >= 0; s = selected.Next(s + 1)) into.Add(s);
        if (zoom != Zoom.Close) return;
        into.Add(lists[UnitList.Hurt]);
        for (int i = 0; i < cur.ShieldCount; i++)
            if (!cur.Shields[i].Up || cur.Shields[i].HpFrac < DamagedBelow) into.Add(cur.Shields[i].Unit);
    }

    /// <summary>Icon zoom: a thin health tick under the icon of each damaged or building unit.</summary>
    private static void DrawTicks(GameContext ctx, SimSnapshot cur, float alpha, OrderOverlay.ScreenProjector pj)
    {
        float fade = IconRenderer.IconFade(ctx.Camera.Distance);
        if (fade <= 0.02f) return;
        float th = MathF.Max(2f, MathF.Round(2f * Ui.S));
        byte a = (byte)(230 * fade);
        RectBatch.Begin();
        var poses = ctx.Snapshots.Poses!;
        using (Rendering.LoopTimer.Time(Rendering.UnitLoop.HealthTicks)) // (R1)
        foreach (int slot in poses.Lists[UnitList.Hurt])
        {
            if (!pj.Project(poses.PlaceAt(slot, alpha), out var s) || !pj.OnScreen(s, 40)) continue;
            ref var v = ref cur.At(slot);
            bool building = (v.Flags & UnitFlags.UnderConstruction) != 0;
            float size = IconRenderer.SizeOf(v.Bp), w = MathF.Round(size * 0.7f);
            float x = MathF.Round(s.X - w * 0.5f), y = MathF.Round(s.Y + size * 0.5f + 1);
            float f = Math.Clamp(building ? v.BuildFrac : v.HealthFrac, 0f, 1f);
            var col = building ? Ui.BuildBlue : HealthColor(f);
            RectBatch.Rect(x - 1, y - 1, w + 2, th + 2, new Colour((byte)0, (byte)0, (byte)0, (byte)(180 * fade)));
            RectBatch.Rect(x, y, MathF.Round(w * f), th, new Colour(col.R, col.G, col.B, a));
        }
        RectBatch.End();
    }
}
