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
            ColorUtil.WithAlpha(k.Glow, 58), ColorUtil.WithAlpha(k.Glow, 0));

        // Outline, then the bevel one pixel inside it.
        Vector2 O(Vector2 v) => new(MathF.Min(v.X, x + w - 1) + 0.5f, MathF.Min(v.Y, y + h - 1) + 0.5f);
        for (int i = 1; i < 9; i++) Raylib.DrawLineV(O(p[i]), O(p[i + 1]), k.Border);
        var hi = ColorUtil.WithAlpha(ColorUtil.Lerp(k.Glow, Color.White, 0.35f), 175);
        var lo = new Color(0, 0, 0, 120);
        Raylib.DrawLineV(Px(new Vector2(x + tl + 1, y + 1)), Px(new Vector2(x + w - tr - 1, y + 1)), hi);
        Raylib.DrawLineV(Px(new Vector2(x + tl + 2, y + 2)), Px(new Vector2(x + w - tr - 2, y + 2)), ColorUtil.WithAlpha(k.Glow, 45));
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
        float hx = x + MathF.Max(tl, k.Style == FrameStyle.Angular ? 0 : P(13)) + P(6), hw = MathF.Min(w * 0.3f, P(70));
        int ht = (int)MathF.Max(2, P(2));
        if (hw > P(10))
        {
            Raylib.DrawRectangle((int)hx, (int)y, (int)hw, ht, k.Edge);
            Raylib.DrawRectangle((int)(hx + hw + P(3)), (int)y, (int)MathF.Max(0, x + w - tr - P(8) - hx - hw - P(3)), 1, ColorUtil.WithAlpha(k.Edge, 70));
        }

        // Corner ornaments.
        int c = (int)MathF.Min(P(13), MathF.Min(w, h) * 0.3f), b = (int)MathF.Max(2, P(2));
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
            // Caps on the chamfered corners: the chamfer line continues a little along both edges.
            float cap = MathF.Min(P(6), MathF.Min(w, h) * 0.2f);
            var ce = ColorUtil.WithAlpha(k.Edge, 190);
            if (tr > 0)
            {
                Raylib.DrawLineEx(new Vector2(x + w - tr - cap, y + 0.5f), new Vector2(x + w - tr, y + 0.5f), t, ce);
                Raylib.DrawLineEx(new Vector2(x + w - 0.5f, y + tr), new Vector2(x + w - 0.5f, y + tr + cap), t, ce);
            }
            if (bl > 0)
            {
                Raylib.DrawLineEx(new Vector2(x + 0.5f, y + h - bl - cap), new Vector2(x + 0.5f, y + h - bl), t, ce);
                Raylib.DrawLineEx(new Vector2(x + bl, y + h - 0.5f), new Vector2(x + bl + cap, y + h - 0.5f), t, ce);
            }
        }
    }

    /// <summary>Header strip behind a panel title (<see cref="PanelTitle"/>): a band in the skin's primary colour that
    /// fades to the right, starting after the top-left chamfer, with an ornament-coloured tick on its left end and a
    /// faint underline. <paramref name="textW"/> = the title's width; <paramref name="h"/> = the band's height.
    /// Returns the x where the title text starts.</summary>
    public static float HeaderStrip(Rectangle r, UiSkin k, float textW, float h)
    {
        var (tl, _, _, _) = FrameNotches(r, k, S);
        float x0 = MathF.Round(r.X + 1 + MathF.Max(tl * 0.5f, 0)), y0 = MathF.Round(r.Y + 2);
        float w = MathF.Min(r.Width - (x0 - r.X) - P(10), textW + P(46));
        if (w < P(20) || h < 4) return r.X + P(8);
        Raylib.DrawRectangleGradientH((int)x0, (int)y0, (int)w, (int)h,
            ColorUtil.WithAlpha(ColorUtil.Scale(k.Primary, 1.25f), 150), ColorUtil.WithAlpha(k.Primary, 0));
        Raylib.DrawRectangleGradientH((int)x0, (int)(y0 + h), (int)w, 1, ColorUtil.WithAlpha(k.Edge, 120), ColorUtil.WithAlpha(k.Edge, 0));
        int tick = (int)MathF.Max(2, P(2));
        if (k.Style == FrameStyle.Angular)
        {
            Raylib.DrawTriangle(new Vector2(x0 + P(5), y0), new Vector2(x0, y0 + h), new Vector2(x0 + P(5) + tick, y0 + h), ColorUtil.WithAlpha(k.Accent, 200));
            return x0 + P(5) + tick + P(5);
        }
        float bx = x0 + (tl > 0 ? 0 : tick + 1);
        Raylib.DrawRectangle((int)bx, (int)(y0 + P(2)), tick, (int)(h - P(4)), k.Edge);
        return bx + tick + P(5);
    }

    /// <summary>The HUD top bar in the skin: the body gradient, a plate tinted in the skin's primary colour behind the
    /// resource section (left of <paramref name="leftPlateEnd"/>) and the buttons (right of
    /// <paramref name="rightPlateStart"/>), each ending in the frame family's shape (a slant for an angular skin, a
    /// bracket otherwise), and the bottom edge in the border colour with the ornament colour under the plates.</summary>
    public static void TopBar(Rectangle r, UiSkin k, float leftPlateEnd, float rightPlateStart)
    {
        float x = MathF.Round(r.X), y = MathF.Round(r.Y), w = MathF.Round(r.Width), h = MathF.Round(r.Height);
        if (w < 16 || h < 6) return;
        Raylib.DrawRectangleGradientV((int)x, (int)y, (int)w, (int)h, k.PanelLight, ColorUtil.Scale(k.Panel, 0.75f));
        Raylib.DrawRectangleGradientV((int)x, (int)y, (int)w, (int)(h * 0.55f), ColorUtil.WithAlpha(k.Glow, 26), ColorUtil.WithAlpha(k.Glow, 0));
        float lp = MathF.Round(Math.Clamp(leftPlateEnd, x, x + w * 0.75f));
        float rp = MathF.Round(Math.Clamp(rightPlateStart, lp + P(40), x + w));
        bool ang = k.Style == FrameStyle.Angular;
        float sl = ang ? MathF.Round(h * 0.55f) : 0;
        float t = MathF.Max(1.5f, S * 1.5f);
        int e = (int)MathF.Max(2, P(2));
        var pa = ColorUtil.WithAlpha(k.Primary, 92);
        var pb = ColorUtil.WithAlpha(k.Primary, 30);
        // Left plate (fades towards its end) and right plate (flat, faint).
        Raylib.DrawRectangleGradientH((int)x, (int)y, (int)(lp - x), (int)h, pa, pb);
        if (sl > 0) Raylib.DrawTriangle(new Vector2(lp, y), new Vector2(lp, y + h), new Vector2(lp + sl, y), pb);
        // The right plate starts at rp on its top edge; an angular one slants inwards to rp + sl at the bottom.
        if (rp + sl < x + w) Raylib.DrawRectangle((int)(rp + sl), (int)y, (int)(x + w - rp - sl), (int)h, pb);
        if (sl > 0 && rp + sl < x + w) Raylib.DrawTriangle(new Vector2(rp, y), new Vector2(rp + sl, y + h), new Vector2(rp + sl, y), pb);
        // Bottom edge: the border line, the ornament colour under both plates.
        Raylib.DrawRectangle((int)x, (int)(y + h - 1), (int)w, 1, k.Border);
        Raylib.DrawRectangle((int)x, (int)(y + h - e), (int)(lp - x), e, k.Edge);
        if (rp + sl < x + w) Raylib.DrawRectangle((int)(rp + sl), (int)(y + h - e), (int)(x + w - rp - sl), e, k.Edge);
        if (ang)
        {
            Raylib.DrawLineEx(new Vector2(lp + sl, y), new Vector2(lp, y + h), t, k.Edge);
            Raylib.DrawLineEx(new Vector2(rp, y), new Vector2(rp + sl, y + h), t, k.Edge);
            // Slanted teeth after the left plate.
            for (int i = 0; i < 3; i++)
            {
                float tx = lp + sl + P(8) + i * P(6);
                Raylib.DrawLineEx(new Vector2(tx, y + h - P(4)), new Vector2(tx + P(4), y + h - P(9)), t, ColorUtil.WithAlpha(k.Accent, 200));
            }
        }
        else
        {
            // Square plate ends: a border line and a bracket rising from the bottom edge.
            int c = (int)MathF.Min(P(11), h * 0.5f);
            Raylib.DrawRectangle((int)lp, (int)y, 1, (int)h, ColorUtil.WithAlpha(k.Border, 200));
            Raylib.DrawRectangle((int)lp - e, (int)(y + h - c), e, c, k.Edge);
            if (rp < x + w)
            {
                Raylib.DrawRectangle((int)rp - 1, (int)y, 1, (int)h, ColorUtil.WithAlpha(k.Border, 200));
                Raylib.DrawRectangle((int)rp, (int)(y + h - c), e, c, k.Edge);
            }
        }
    }

    /// <summary>Pixel-centre of a 1 px line endpoint (crisp lines).</summary>
    private static Vector2 Px(Vector2 v) => new(v.X + 0.5f, v.Y + 0.5f);
}
