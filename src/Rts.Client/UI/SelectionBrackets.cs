using System.Numerics;
using Raylib_cs;
using Rts.Client.Input;
using Rts.Client.Rendering;
using Rts.Sim.Core;
using Rts.Sim.Snapshot;

namespace Rts.Client.UI;

/// <summary>
/// (I3) Selection marks as in SupCom: four screen-space corner brackets round each selected mobile unit, sized by its
/// screen radius, tinted with its army colour (<see cref="GameContext.ArmyColors"/>, i.e. through <see cref="TeamPalette"/>),
/// with the unit's control group digit at the top-right corner. Structures keep a ground circle (<see cref="Draw3D"/>).
/// Brackets fade out with the icon crossfade (icons mark selection with their white border). Sizing and the group tag
/// order are pure (<see cref="Size"/>, <see cref="BuildTags"/>), tested in InWorldFeedbackTests.
/// </summary>
public static class SelectionBrackets
{
    /// <summary>Half side, arm length and thickness of one bracket box, window pixels.</summary>
    public readonly record struct Box(float Half, float Arm, float Thick);

    /// <summary>Control groups claim a unit's tag in keyboard order: 1..9, then 0.</summary>
    public static readonly int[] TagOrder = [1, 2, 3, 4, 5, 6, 7, 8, 9, 0];

    /// <summary>At most this many group digits per frame (text is the costly part of a bracket).</summary>
    public const int MaxTags = 120;

    /// <summary>Selections up to this size get a dark 1 px under-stroke on every arm (legible on snow and sand).</summary>
    public const int ShadowUpTo = 120;

    /// <summary>Bracket box of a unit whose screen radius is <paramref name="screenRadius"/> pixels (pure).</summary>
    public static Box Size(float screenRadius, float uiScale)
    {
        float half = Math.Clamp(screenRadius * 1.1f, 6f * uiScale, 180f * uiScale);
        float arm = MathF.Max(3f * uiScale, half * 0.38f);
        float thick = half < 11f * uiScale ? 1f : MathF.Max(1f, MathF.Round(2f * uiScale));
        return new Box(half, arm, thick);
    }

    /// <summary>Unit key → control group digit, the first group in <see cref="TagOrder"/> holding it (pure).</summary>
    public static void BuildTags(Func<int, IReadOnlyList<UnitHandle>> group, Dictionary<long, int> into)
    {
        into.Clear();
        foreach (int g in TagOrder)
            foreach (var h in group(g)) into.TryAdd(Key(h.Index, h.Generation), g);
    }

    public static long Key(int index, int gen) => ((long)index << 32) | (uint)gen;

    /// <summary>World radius the marks enclose (the old selection circle's, without its margin).</summary>
    public static float Radius(Rts.Sim.Data.UnitBlueprint bp) => MathF.Max(bp.Radius, MathF.Max(bp.Visual.Size.X, bp.Visual.Size.Z) * 0.6f);

    private static readonly Dictionary<long, int> Tags = new();
    private static readonly string[] Digits = ["0", "1", "2", "3", "4", "5", "6", "7", "8", "9"];
    private static readonly List<(Vector2 At, int Digit, Color Col)> TagList = new();

    /// <summary>3D pass: a ground circle under each selected structure (mobile units get brackets in 2D).</summary>
    public static void Draw3D(GameContext ctx, SelectionController sel, SimSnapshot cur, SimSnapshot? prev, float alpha)
    {
        foreach (var h in sel.Selected)
        {
            if (!cur.TryGetUnit(h.Index, h.Generation, out var v)) continue;
            var bp = ctx.Db[v.Bp];
            if (bp.IsMobile) continue;
            var (pos, _) = UnitRenderer.Interpolate(v, prev, alpha);
            float r = Radius(bp) + 0.3f;
            Raylib.DrawCircle3D(pos + new Vector3(0, 0.15f, 0), r, Vector3.UnitX, 90, new Color(80, 255, 80, 255));
        }
    }

    /// <summary>2D pass, after the scene composite: brackets and group digits of the selected mobile units.</summary>
    public static void Draw2D(GameContext ctx, SelectionController sel, SimSnapshot cur, SimSnapshot? prev, float alpha)
    {
        if (sel.Selected.Count == 0 || !IconRenderer.MeshesVisible(ctx.Camera.Distance)) return;
        float fade = 1f - IconRenderer.IconFade(ctx.Camera.Distance);
        if (fade <= 0.02f) return;
        var cam = ctx.Camera.Camera;
        var pj = OrderOverlay.ScreenProjector.From(cam, Raylib.GetScreenWidth(), Raylib.GetScreenHeight());
        var right = Vector3.Normalize(Vector3.Cross(cam.Target - cam.Position, cam.Up));
        BuildTags(sel.Group, Tags);
        TagList.Clear();
        bool shadow = sel.Selected.Count <= ShadowUpTo;
        var shade = new Color((byte)0, (byte)0, (byte)0, (byte)(150 * fade));
        RectBatch.Begin();
        foreach (var h in sel.Selected)
        {
            if (!cur.TryGetUnit(h.Index, h.Generation, out var v)) continue;
            var bp = ctx.Db[v.Bp];
            if (!bp.IsMobile) continue;
            var (pos, _) = UnitRenderer.Interpolate(v, prev, alpha);
            var centre = pos + new Vector3(0, bp.Visual.Size.Y * 0.5f, 0);
            if (!pj.Project(centre, out var s) || !pj.OnScreen(s, 60)) continue;
            var box = Size(Radius(bp) * pj.PixelsPerUnit(centre, right), Ui.S);
            var army = (uint)v.Army < (uint)ctx.ArmyColors.Length ? ctx.ArmyColors[v.Army] : Color.White;
            var col = new Color((byte)((army.R + 255) / 2), (byte)((army.G + 255) / 2), (byte)((army.B + 255) / 2), (byte)(235 * fade));
            if (shadow) Corners(s + Vector2.One, box, shade);
            Corners(s, box, col);
            if (TagList.Count < MaxTags && box.Half >= 8f * Ui.S && Tags.TryGetValue(Key(h.Index, h.Generation), out int g))
                TagList.Add((new Vector2(s.X + box.Half + Ui.P(2), s.Y - box.Half - Ui.P(4)), g, col));
        }
        RectBatch.End();
        int fs = Ui.F(11);
        foreach (var (at, digit, c) in TagList) Ui.TextShadow(Digits[digit], at.X, at.Y, fs, c, bold: true);
    }

    /// <summary>The four L-shaped corners of a box centred on <paramref name="s"/> (eight rectangles).</summary>
    private static void Corners(Vector2 s, Box b, Color c)
    {
        float x0 = s.X - b.Half, x1 = s.X + b.Half, y0 = s.Y - b.Half, y1 = s.Y + b.Half, t = b.Thick, a = b.Arm;
        RectBatch.Rect(x0, y0, a, t, c); RectBatch.Rect(x0, y0 + t, t, a - t, c);           // top-left
        RectBatch.Rect(x1 - a, y0, a, t, c); RectBatch.Rect(x1 - t, y0 + t, t, a - t, c);   // top-right
        RectBatch.Rect(x0, y1 - t, a, t, c); RectBatch.Rect(x0, y1 - a, t, a - t, c);       // bottom-left
        RectBatch.Rect(x1 - a, y1 - t, a, t, c); RectBatch.Rect(x1 - t, y1 - a, t, a - t, c); // bottom-right
    }
}
