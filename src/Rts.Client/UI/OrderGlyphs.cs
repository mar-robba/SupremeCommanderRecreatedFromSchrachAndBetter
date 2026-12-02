using System.Numerics;
using Raylib_cs;
using Rts.Client.Input;
using Rts.Sim.Orders;

namespace Rts.Client.UI;

/// <summary>The order symbols drawn on the ground by the order overlay and as the context cursors (I3; I2 reuses them).</summary>
public enum OrderGlyph : byte { None, Move, Attack, AttackMove, Patrol, Guard, Assist, Reclaim, Repair, Capture, Load, Unload, Teleport, Launch, Build, Ferry, Dock, Rally, Invalid }

/// <summary>
/// (I3) The glyph set of orders: which glyph an order type takes (<see cref="For"/>, pure), its colour and a procedural
/// 2D drawing (lines and triangles, no texture) centred on a point with a half-size <c>s</c> in pixels. Used by
/// <see cref="Rendering.OrderOverlay"/> (a glyph per queued order) and <see cref="Cursors"/> (the cursor sprites).
/// </summary>
public static class OrderGlyphs
{
    /// <summary>The glyph of a queued order type (pure).</summary>
    public static OrderGlyph For(OrderType t) => t switch
    {
        OrderType.Move => OrderGlyph.Move,
        OrderType.AttackMove => OrderGlyph.AttackMove,
        OrderType.Attack => OrderGlyph.Attack,
        OrderType.Patrol => OrderGlyph.Patrol,
        OrderType.Guard => OrderGlyph.Guard,
        OrderType.Build => OrderGlyph.Build,
        OrderType.Repair => OrderGlyph.Repair,
        OrderType.Reclaim => OrderGlyph.Reclaim,
        OrderType.Capture => OrderGlyph.Capture,
        OrderType.Launch => OrderGlyph.Launch,
        OrderType.Load or OrderType.TransportTo => OrderGlyph.Load,
        OrderType.Unload => OrderGlyph.Unload,
        OrderType.Ferry => OrderGlyph.Ferry,
        OrderType.Dock => OrderGlyph.Dock,
        OrderType.Teleport => OrderGlyph.Teleport,
        _ => OrderGlyph.None,
    };

    public static readonly Color MoveCol = new(70, 225, 80, 255), AttackCol = new(240, 70, 55, 255), PatrolCol = new(80, 170, 255, 255),
        GuardCol = new(120, 190, 255, 255), BuildCol = new(245, 210, 90, 255), ReclaimCol = new(130, 235, 120, 255),
        TeleportCol = new(110, 225, 255, 255), LaunchCol = new(255, 150, 40, 255), InvalidCol = new(235, 40, 40, 255);

    public static Color ColorOf(OrderGlyph g) => g switch
    {
        OrderGlyph.Move or OrderGlyph.Rally => MoveCol,
        OrderGlyph.Attack or OrderGlyph.AttackMove => AttackCol,
        OrderGlyph.Patrol => PatrolCol,
        OrderGlyph.Guard => GuardCol,
        OrderGlyph.Reclaim => ReclaimCol,
        OrderGlyph.Capture => CursorHint.CaptureColor,
        OrderGlyph.Load or OrderGlyph.Unload or OrderGlyph.Ferry or OrderGlyph.Dock => TransportInput.Cyan,
        OrderGlyph.Teleport => TeleportCol,
        OrderGlyph.Launch => LaunchCol,
        OrderGlyph.Invalid => InvalidCol,
        OrderGlyph.None => new Color(200, 200, 200, 255),
        _ => BuildCol, // build, repair, assist
    };

    private static readonly Color Shadow = new(0, 0, 0, 150);

    /// <summary>The glyph with a dark 1 px shadow under it (readable on any ground).</summary>
    public static void DrawShadowed(OrderGlyph g, Vector2 c, float s, Color col)
    {
        Draw(g, c + new Vector2(1, 1), s, ColorUtil.WithAlpha(Shadow, (byte)(Shadow.A * col.A / 255)));
        Draw(g, c, s, col);
    }

    /// <summary>Draws glyph <paramref name="g"/> centred on <paramref name="c"/>, half-size <paramref name="s"/> px.</summary>
    public static void Draw(OrderGlyph g, Vector2 c, float s, Color col)
    {
        float t = MathF.Max(1.5f, s * 0.22f);
        switch (g)
        {
            case OrderGlyph.Move: // two chevrons pointing down (towards the ground point)
                Chevron(c + new Vector2(0, -s * 0.45f), s, t, col);
                Chevron(c + new Vector2(0, s * 0.25f), s, t, col);
                break;
            case OrderGlyph.Rally: // flag on a pole
                CursorHint.DrawFlag(c, s, col);
                break;
            case OrderGlyph.Attack: // crosshair
                Raylib.DrawRing(c, s * 0.62f - t * 0.5f, s * 0.62f + t * 0.5f, 0, 360, 20, col);
                Raylib.DrawLineEx(c - new Vector2(s * 1.1f, 0), c - new Vector2(s * 0.3f, 0), t, col);
                Raylib.DrawLineEx(c + new Vector2(s * 0.3f, 0), c + new Vector2(s * 1.1f, 0), t, col);
                Raylib.DrawLineEx(c - new Vector2(0, s * 1.1f), c - new Vector2(0, s * 0.3f), t, col);
                Raylib.DrawLineEx(c + new Vector2(0, s * 0.3f), c + new Vector2(0, s * 1.1f), t, col);
                break;
            case OrderGlyph.AttackMove: // chevron + cross
                Chevron(c + new Vector2(0, s * 0.3f), s, t, col);
                Raylib.DrawLineEx(c + new Vector2(-s * 0.55f, -s * 1.0f), c + new Vector2(s * 0.55f, -s * 0.1f), t, col);
                Raylib.DrawLineEx(c + new Vector2(s * 0.55f, -s * 1.0f), c + new Vector2(-s * 0.55f, -s * 0.1f), t, col);
                break;
            case OrderGlyph.Patrol: // loop with an arrow head
                Raylib.DrawRing(c, s * 0.75f - t * 0.5f, s * 0.75f + t * 0.5f, 40, 330, 18, col);
                Raylib.DrawTriangle(c + new Vector2(s * 0.75f, -s * 0.05f), c + new Vector2(s * 0.3f, -s * 0.55f), c + new Vector2(s * 1.15f, -s * 0.6f), col);
                break;
            case OrderGlyph.Guard: // shield
                Raylib.DrawTriangle(c + new Vector2(-s * 0.85f, -s * 0.2f), c + new Vector2(0, s * 1.1f), c + new Vector2(s * 0.85f, -s * 0.2f), col);
                Raylib.DrawRectangleV(c - new Vector2(s * 0.85f, s * 0.95f), new Vector2(s * 1.7f, s * 0.8f), col);
                break;
            case OrderGlyph.Assist: // up arrow (adds build power)
                Raylib.DrawTriangle(c + new Vector2(0, -s * 1.1f), c + new Vector2(-s * 0.85f, 0), c + new Vector2(s * 0.85f, 0), col);
                Raylib.DrawRectangleV(c - new Vector2(s * 0.3f, 0), new Vector2(s * 0.6f, s * 1.05f), col);
                break;
            case OrderGlyph.Reclaim: // arrow down into a tray
                Raylib.DrawLineEx(c + new Vector2(0, -s * 1.1f), c + new Vector2(0, s * 0.2f), t * 1.2f, col);
                Raylib.DrawTriangle(c + new Vector2(-s * 0.6f, 0), c + new Vector2(0, s * 0.75f), c + new Vector2(s * 0.6f, 0), col);
                Raylib.DrawLineEx(c + new Vector2(-s, s * 1.05f), c + new Vector2(s, s * 1.05f), t, col);
                break;
            case OrderGlyph.Repair: // plus
                Raylib.DrawRectangleV(c - new Vector2(s * 0.25f, s), new Vector2(s * 0.5f, s * 2), col);
                Raylib.DrawRectangleV(c - new Vector2(s, s * 0.25f), new Vector2(s * 2, s * 0.5f), col);
                break;
            case OrderGlyph.Build: // a square footprint with a corner mark
                Raylib.DrawRectangleLinesEx(new Rectangle(c.X - s * 0.8f, c.Y - s * 0.8f, s * 1.6f, s * 1.6f), t, col);
                Raylib.DrawRectangleV(c - new Vector2(s * 0.35f, s * 0.35f), new Vector2(s * 0.7f, s * 0.7f), col);
                break;
            case OrderGlyph.Capture: CursorHint.DrawFlag(c, s, col); break;
            case OrderGlyph.Load or OrderGlyph.Unload or OrderGlyph.Ferry: // open box + arrow in / out
            {
                bool down = g != OrderGlyph.Unload;
                Raylib.DrawLineEx(c + new Vector2(-s, s * 0.1f), c + new Vector2(-s, s), t, col);
                Raylib.DrawLineEx(c + new Vector2(-s, s), c + new Vector2(s, s), t, col);
                Raylib.DrawLineEx(c + new Vector2(s, s), c + new Vector2(s, s * 0.1f), t, col);
                Raylib.DrawLineEx(c + new Vector2(0, down ? -s * 1.1f : -s * 0.2f), c + new Vector2(0, down ? s * 0.2f : s * 0.75f), t * 1.2f, col);
                if (down) Raylib.DrawTriangle(c + new Vector2(-s * 0.5f, 0), c + new Vector2(0, s * 0.65f), c + new Vector2(s * 0.5f, 0), col);
                else Raylib.DrawTriangle(c + new Vector2(0, -s * 1.15f), c + new Vector2(-s * 0.5f, -s * 0.45f), c + new Vector2(s * 0.5f, -s * 0.45f), col);
                if (g == OrderGlyph.Ferry) Raylib.DrawLineEx(c + new Vector2(-s * 1.3f, -s * 0.9f), c + new Vector2(s * 1.3f, -s * 0.9f), t, col);
                break;
            }
            case OrderGlyph.Dock: // landing pad: H in a ring
                Raylib.DrawRing(c, s * 1.05f - t * 0.5f, s * 1.05f + t * 0.5f, 0, 360, 20, col);
                Raylib.DrawLineEx(c + new Vector2(-s * 0.45f, -s * 0.6f), c + new Vector2(-s * 0.45f, s * 0.6f), t, col);
                Raylib.DrawLineEx(c + new Vector2(s * 0.45f, -s * 0.6f), c + new Vector2(s * 0.45f, s * 0.6f), t, col);
                Raylib.DrawLineEx(c + new Vector2(-s * 0.45f, 0), c + new Vector2(s * 0.45f, 0), t, col);
                break;
            case OrderGlyph.Teleport: // ring + four inward ticks (a warp)
                Raylib.DrawRing(c, s * 0.5f - t * 0.5f, s * 0.5f + t * 0.5f, 0, 360, 18, col);
                for (int k = 0; k < 4; k++)
                {
                    var d = new Vector2(MathF.Cos(k * MathF.PI / 2 + MathF.PI / 4), MathF.Sin(k * MathF.PI / 2 + MathF.PI / 4));
                    Raylib.DrawLineEx(c + d * s * 1.15f, c + d * s * 0.7f, t, col);
                }
                break;
            case OrderGlyph.Launch: // missile pointing up over a ring
                Raylib.DrawRing(c + new Vector2(0, s * 0.55f), s * 0.55f - t * 0.5f, s * 0.55f + t * 0.5f, 0, 360, 16, col);
                Raylib.DrawRectangleV(c + new Vector2(-s * 0.18f, -s * 0.6f), new Vector2(s * 0.36f, s * 1.1f), col);
                Raylib.DrawTriangle(c + new Vector2(0, -s * 1.2f), c + new Vector2(-s * 0.3f, -s * 0.55f), c + new Vector2(s * 0.3f, -s * 0.55f), col);
                break;
            case OrderGlyph.Invalid: // red slashed ring
                Raylib.DrawRing(c, s * 0.85f - t * 0.6f, s * 0.85f + t * 0.6f, 0, 360, 24, col);
                Raylib.DrawLineEx(c + new Vector2(-s * 0.6f, -s * 0.6f), c + new Vector2(s * 0.6f, s * 0.6f), t * 1.2f, col);
                break;
            default:
                Raylib.DrawCircleV(c, s * 0.35f, col);
                break;
        }
    }

    private static void Chevron(Vector2 c, float s, float t, Color col)
    {
        Raylib.DrawLineEx(c + new Vector2(-s * 0.8f, -s * 0.35f), c + new Vector2(0, s * 0.35f), t, col);
        Raylib.DrawLineEx(c + new Vector2(0, s * 0.35f), c + new Vector2(s * 0.8f, -s * 0.35f), t, col);
    }
}
