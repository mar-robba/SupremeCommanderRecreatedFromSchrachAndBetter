using System.Numerics;
using Raylib_cs;
using Rts.Client.Input;
using Rts.Client.Rendering;
using Mode = Rts.Client.Input.SelectionController.CommandMode;

namespace Rts.Client.UI;

/// <summary>What the cursor shows (I3). <see cref="Os"/> = the OS arrow (no selection, over HUD panels / menus).</summary>
public enum CursorKind : byte { Os, Move, Attack, AttackMove, Patrol, Guard, Assist, Reclaim, Repair, Capture, Load, Unload, Teleport, Launch, Ferry, Invalid }

/// <summary>Inputs of <see cref="Cursors.Choose"/> (pure).</summary>
public readonly record struct CursorInput(bool Interactive, bool OverUi, bool FreeLook, bool HasSelection, bool ReadOnly,
    bool Placement, Mode Mode, ContextKind Hover, bool OnMap);

/// <summary>
/// (I3) Context cursors: over the world with a selection the OS cursor is hidden (<c>HideCursor</c>) and a procedural
/// sprite (an <see cref="OrderGlyphs"/> glyph, with a small pointer for the ground orders) says what a click does, chosen
/// from <see cref="SelectionController.HoverAction"/> (<see cref="ContextOrders"/>) and the command mode by the pure
/// <see cref="Choose"/>. Over HUD panels, menus, while placing a structure or free-looking the OS cursor is back.
/// <see cref="CursorHint"/> keeps its badge (labels with numbers, e.g. Reclaim +N mass). Screenshot runs never hide the
/// cursor; <c>--ui-cursor KIND</c> draws that sprite at the screen centre, <c>--ui-cursor all</c> a labelled sheet of all.
/// </summary>
public static class Cursors
{
    private static bool _screenshot;
    private static string? _forced;

    /// <summary>Session start: screenshot run and the --ui-cursor hook.</summary>
    public static void Configure(bool screenshot, string? uiCursor) { _screenshot = screenshot; _forced = uiCursor; }

    /// <summary>The cursor for a frame (pure).</summary>
    public static CursorKind Choose(in CursorInput i)
    {
        if (!i.Interactive || i.OverUi || i.FreeLook || i.Placement || i.ReadOnly || !i.HasSelection) return CursorKind.Os;
        if (!i.OnMap && i.Mode != Mode.Normal) return CursorKind.Invalid;
        return i.Mode switch
        {
            Mode.AttackMove => CursorKind.AttackMove,
            Mode.Patrol => CursorKind.Patrol,
            Mode.Move => CursorKind.Move,
            Mode.Guard => CursorKind.Guard,
            Mode.Launch => CursorKind.Launch,
            Mode.Teleport => CursorKind.Teleport,
            Mode.Capture => i.Hover == ContextKind.Capture ? CursorKind.Capture : CursorKind.Invalid,
            Mode.Unload => CursorKind.Unload,
            Mode.TransportTo => CursorKind.Load,
            Mode.Ferry => CursorKind.Ferry,
            _ => i.Hover switch
            {
                ContextKind.Move => CursorKind.Move,
                ContextKind.Attack => CursorKind.Attack,
                ContextKind.Guard => CursorKind.Guard,
                ContextKind.Assist or ContextKind.Finish => CursorKind.Assist,
                ContextKind.Repair => CursorKind.Repair,
                ContextKind.Reclaim => CursorKind.Reclaim,
                ContextKind.Capture => CursorKind.Capture,
                ContextKind.Load or ContextKind.PickUp or ContextKind.Dock => CursorKind.Load,
                ContextKind.Unload => CursorKind.Unload,
                _ => i.OnMap ? CursorKind.Os : CursorKind.Invalid,
            },
        };
    }

    public static OrderGlyph GlyphOf(CursorKind k) => k switch
    {
        CursorKind.Move => OrderGlyph.Move, CursorKind.Attack => OrderGlyph.Attack, CursorKind.AttackMove => OrderGlyph.AttackMove,
        CursorKind.Patrol => OrderGlyph.Patrol, CursorKind.Guard => OrderGlyph.Guard, CursorKind.Assist => OrderGlyph.Assist,
        CursorKind.Reclaim => OrderGlyph.Reclaim, CursorKind.Repair => OrderGlyph.Repair, CursorKind.Capture => OrderGlyph.Capture,
        CursorKind.Load => OrderGlyph.Load, CursorKind.Unload => OrderGlyph.Unload, CursorKind.Teleport => OrderGlyph.Teleport,
        CursorKind.Launch => OrderGlyph.Launch, CursorKind.Ferry => OrderGlyph.Ferry, CursorKind.Invalid => OrderGlyph.Invalid,
        _ => OrderGlyph.None,
    };

    /// <summary>Kinds whose glyph sits on the hotspot (targets); the others get a pointer with the glyph beside it.</summary>
    public static bool Centred(CursorKind k) => k is CursorKind.Attack or CursorKind.Invalid or CursorKind.Teleport or CursorKind.Launch;

    /// <summary>Parses a --ui-cursor value (case-insensitive kind name); null = unknown.</summary>
    public static CursorKind? Parse(string s) => Enum.TryParse<CursorKind>(s, true, out var k) && k != CursorKind.Os ? k : null;

    /// <summary>Last thing of the frame: choose, hide / show the OS cursor, draw the sprite.</summary>
    public static void Frame(GameContext ctx, SelectionController sel, bool overUi, bool interactive)
    {
        if (_forced != null) { DrawForced(); return; }
        if (_screenshot) return;
        var m = Raylib.GetMousePosition();
        bool onMap = sel.Mode == Mode.Normal || ctx.PickGround(m) != null;
        var kind = Choose(new CursorInput(interactive, overUi, ctx.Camera.FreeLooking, sel.Selected.Count > 0, ctx.ReadOnly,
            sel.Placement.Active, sel.Mode, sel.HoverAction.Kind, onMap));
        if (ctx.Camera.FreeLooking) return; // RtsCamera hides and restores the cursor itself
        if (kind == CursorKind.Os) { if (Raylib.IsCursorHidden()) Raylib.ShowCursor(); return; }
        if (!Raylib.IsCursorHidden()) Raylib.HideCursor();
        Draw(kind, m, 1f);
    }

    /// <summary>Shows the OS cursor again (session end).</summary>
    public static void Reset() { if (Raylib.IsCursorHidden()) Raylib.ShowCursor(); }

    /// <summary>Draws the sprite of <paramref name="k"/> with its hotspot at <paramref name="at"/>.</summary>
    public static void Draw(CursorKind k, Vector2 at, float scale)
    {
        var g = GlyphOf(k);
        var col = OrderGlyphs.ColorOf(g);
        float s = Ui.P(9) * scale;
        if (Centred(k)) { OrderGlyphs.DrawShadowed(g, at, s * 1.15f, col); return; }
        // Pointer: a dark-outlined arrow in the order colour, tip on the hotspot.
        float p = Ui.P(15) * scale;
        Vector2 a = at, b = at + new Vector2(0, p), c = at + new Vector2(p * 0.72f, p * 0.72f);
        var o1 = new Vector2(-1.5f, -2f) * scale; var o2 = new Vector2(-1.5f, 2.5f) * scale; var o3 = new Vector2(2.5f, 1f) * scale;
        Raylib.DrawTriangle(a + o1, b + o2, c + o3, new Color(0, 0, 0, 200));
        Raylib.DrawTriangle(a, b, c, col);
        OrderGlyphs.DrawShadowed(g, at + new Vector2(p * 1.05f, p * 1.15f), s, col);
    }

    private static void DrawForced()
    {
        var c = new Vector2(Raylib.GetScreenWidth() * 0.5f, Raylib.GetScreenHeight() * 0.42f);
        if (Parse(_forced!) is CursorKind one) { Draw(one, c, 1f); return; }
        var kinds = Enum.GetValues<CursorKind>().Where(k => k != CursorKind.Os).ToArray();
        const int cols = 5;
        float cw = Ui.P(120), rh = Ui.P(90);
        int rows = (kinds.Length + cols - 1) / cols;
        var r = new Rectangle(c.X - cw * cols * 0.5f - Ui.P(10), c.Y - rh * rows * 0.5f - Ui.P(10), cw * cols + Ui.P(20), rh * rows + Ui.P(20));
        Raylib.DrawRectangleRec(r, new Color(20, 26, 34, 225));
        for (int i = 0; i < kinds.Length; i++)
        {
            var cell = new Vector2(r.X + Ui.P(10) + (i % cols) * cw + cw * 0.4f, r.Y + Ui.P(10) + (i / cols) * rh + rh * 0.35f);
            Draw(kinds[i], cell, 1.4f);
            Ui.TextShadow(kinds[i].ToString(), cell.X - Ui.P(30), cell.Y + Ui.P(36), Ui.F(12), Ui.TextColor);
        }
    }
}
