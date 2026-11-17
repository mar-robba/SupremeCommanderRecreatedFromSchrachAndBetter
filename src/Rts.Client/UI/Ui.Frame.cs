using System.Numerics;
using Raylib_cs;

namespace Rts.Client.UI;

/// <summary>
/// (I5) The one procedural frame set of the interface: every HUD panel and menu panel is drawn by <see cref="Frame"/>
/// (through <see cref="Panel"/>) in the colours and corner shape of a <see cref="UiSkin"/>: a chamfered body, a bevel
/// (light top / left, dark bottom / right), an inner glow under the top edge, a header strip, and corner ornaments
/// per <see cref="FrameStyle"/>. Spacing tokens keep the padding of panels on one scale.
/// </summary>
public static partial class Ui
{
    /// <summary>Spacing tokens (base 4 / 8 / 14 px × <see cref="S"/>): between buttons, panel padding, between groups.</summary>
    public static float GapS => P(4);
    public static float GapM => P(8);
    public static float GapL => P(14);

    /// <summary>Tint of a selected tab / tier pill (between the skin's button and primary colours).</summary>
    public static Color TabActive => ColorUtil.Scale(ColorUtil.Lerp(UiSkin.Current.Button, UiSkin.Current.Primary, 0.45f), 1.3f);

    private static readonly Vector2[] _poly = new Vector2[10];

    /// <summary>Chamfer of each corner of a frame <paramref name="r"/> in pixels (never more than a quarter of the
    /// shorter side): top-left, top-right, bottom-right, bottom-left.</summary>
    public static (float Tl, float Tr, float Br, float Bl) FrameNotches(Rectangle r, UiSkin k, float scale)
    {
        float n = MathF.Min(MathF.Round(k.Notch * scale), MathF.Min(r.Width, r.Height) * 0.25f);
        var (tl, tr, br, bl) = UiSkin.Corners(k.Style);
        return (MathF.Round(tl * n), MathF.Round(tr * n), MathF.Round(br * n), MathF.Round(bl * n));
    }

    /// <summary>Draws the procedural frame of a panel.</summary>
    public static void Frame(Rectangle r, UiSkin k)
    {
        float x = MathF.Round(r.X), y = MathF.Round(r.Y), w = MathF.Round(r.Width), h = MathF.Round(r.Height);
        if (w < 4 || h < 4) return;
        var (tl, tr, br, bl) = FrameNotches(r, k, S);
        // Body: a convex octagon (corners with a zero chamfer collapse), drawn as a fan counter-clockwise on screen.
        var p = _poly;
        p[0] = new Vector2(x + w * 0.5f, y + h * 0.5f);
        p[1] = new Vector2(x + tl, y);
        p[2] = new Vector2(x, y + tl);
        p[3] = new Vector2(x, y + h - bl);
        p[4] = new Vector2(x + bl, y + h);
        p[5] = new Vector2(x + w - br, y + h);
        p[6] = new Vector2(x + w, y + h - br);
        p[7] = new Vector2(x + w, y + tr);
        p[8] = new Vector2(x + w - tr, y);
        p[9] = p[1];
        Raylib.DrawTriangleFan(p, 10, k.Panel);

        // Inner glow under the top edge (between the top chamfers, so it never leaves the body).
        int gh = (int)MathF.Min(h * 0.5f, P(26));
        Raylib.DrawRectangleGradientV((int)(x + tl + 1), (int)y + 1, (int)(w - tl - tr - 2), gh,
            ColorUtil.WithAlpha(k.Glow, 46), ColorUtil.WithAlpha(k.Glow, 0));

        // Outline, then the bevel one pixel inside it.
        Vector2 O(Vector2 v) => new(MathF.Min(v.X, x + w - 1) + 0.5f, MathF.Min(v.Y, y + h - 1) + 0.5f);
        for (int i = 1; i < 9; i++) Raylib.DrawLineV(O(p[i]), O(p[i + 1]), k.Border);
        var hi = ColorUtil.WithAlpha(k.Glow, 100);
        var lo = new Color(0, 0, 0, 120);
        Raylib.DrawLineV(Px(new Vector2(x + tl + 1, y + 1)), Px(new Vector2(x + w - tr - 1, y + 1)), hi);
        Raylib.DrawLineV(Px(new Vector2(x + 1, y + tl + 1)), Px(new Vector2(x + 1, y + h - bl - 1)), ColorUtil.WithAlpha(k.Glow, 50));
        Raylib.DrawLineV(Px(new Vector2(x + bl + 1, y + h - 2)), Px(new Vector2(x + w - br - 1, y + h - 2)), lo);
        Raylib.DrawLineV(Px(new Vector2(x + w - 2, y + tr + 1)), Px(new Vector2(x + w - 2, y + h - br - 1)), lo);

        // Chamfer edges in the ornament colour (2 px).
        float t = MathF.Max(1.5f, S * 1.5f);
        if (tl > 0) Raylib.DrawLineEx(p[1], p[2], t, k.Edge);
        if (tr > 0) Raylib.DrawLineEx(p[7], p[8], t, k.Edge);
        if (br > 0) Raylib.DrawLineEx(p[5], p[6], t, k.Edge);
        if (bl > 0) Raylib.DrawLineEx(p[3], p[4], t, k.Edge);

        // Header strip: a short bar on the top edge and a faint line to the far corner.
        float hx = x + tl + P(5), hw = MathF.Min(w * 0.3f, P(70));
        int ht = (int)MathF.Max(2, P(2));
        if (hw > P(10))
        {
            Raylib.DrawRectangle((int)hx, (int)y, (int)hw, ht, k.Edge);
            Raylib.DrawRectangle((int)(hx + hw + P(3)), (int)y, (int)MathF.Max(0, x + w - tr - P(8) - hx - hw - P(3)), 1, ColorUtil.WithAlpha(k.Edge, 70));
        }

        // Corner ornaments.
        int c = (int)MathF.Min(P(8), MathF.Min(w, h) * 0.3f), b = (int)MathF.Max(2, P(2));
        if (k.Style == FrameStyle.Angular)
        {
            // Slanted teeth on the top-right and a filled wedge in the bottom-left corner.
            float tx = x + w - P(7);
            for (int i = 0; i < 3 && w > P(80); i++, tx -= P(6))
                Raylib.DrawLineEx(new Vector2(tx - P(4), y + P(7)), new Vector2(tx, y + P(2)), t, ColorUtil.WithAlpha(k.Accent, 210));
            float wd = MathF.Min(P(10), MathF.Min(w, h) * 0.3f);
            Raylib.DrawTriangle(new Vector2(x, y + h - wd), new Vector2(x, y + h), new Vector2(x + wd, y + h), k.Edge);
        }
        else
        {
            // L-shaped brackets on the two square corners (top-left, bottom-right).
            if (tl <= 0)
            {
                Raylib.DrawRectangle((int)x, (int)y, c, b, k.Edge);
                Raylib.DrawRectangle((int)x, (int)y, b, c, k.Edge);
            }
            if (br <= 0)
            {
                Raylib.DrawRectangle((int)(x + w - c), (int)(y + h - b), c, b, k.Edge);
                Raylib.DrawRectangle((int)(x + w - b), (int)(y + h - c), b, c, k.Edge);
            }
        }
    }

    /// <summary>Pixel-centre of a 1 px line endpoint (crisp lines).</summary>
    private static Vector2 Px(Vector2 v) => new(v.X + 0.5f, v.Y + 0.5f);
}
