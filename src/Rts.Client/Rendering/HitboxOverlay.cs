using System.Numerics;
using Raylib_cs;
using Rts.Sim.Combat;
using Rts.Sim.Data;
using Rts.Sim.Snapshot;

namespace Rts.Client.Rendering;

/// <summary>
/// (owner session 2026-12-16) Debug view of the unit hitboxes (combat.md "Hitboxes", rendering.md "Hitboxes from the
/// models"): the edges of every box the sim's shots hit, drawn through the models (no depth test) in the sim's frame:
/// the snapshot position and elevation, the hull heading, no terrain tilt or bobbing (the sim has none). The main box
/// (the aim box) is yellow, the others orange; a small cross marks the aim point. <c>--hitboxes</c> turns it on at
/// start, <see cref="Input.Hotkeys.Hitboxes"/> (Ctrl+F8) in game.
/// </summary>
public static class HitboxOverlay
{
    /// <summary>Drawn (set by <c>--hitboxes</c>, toggled by the key).</summary>
    public static bool On;
    private static HitBox[][]? _boxes;
    private static BlueprintDb? _db;
    private static readonly Color Main = new(255, 225, 60, 255);
    private static readonly Color Other = new(255, 140, 40, 255);
    private static readonly Color Aim = new(255, 70, 60, 255);

    public static void Draw3D(GameContext ctx, SimSnapshot cur, SimSnapshot? prev, float alpha)
    {
        if (Input.Hotkeys.Hitboxes.Pressed()) On = !On;
        if (!On) return;
        if (_boxes == null || _db != ctx.Db)
        {
            _db = ctx.Db;
            _boxes = new HitBox[ctx.Db.Count][];
            for (int b = 0; b < _boxes.Length; b++) _boxes[b] = Hitbox.Compile(ctx.Db[b]);
        }
        Rlgl.DrawRenderBatchActive();
        Rlgl.DisableDepthTest();
        Span<Vector3> c = stackalloc Vector3[8];
        for (int k = 0; k < cur.UnitCount; k++)
        {
            ref var v = ref cur.Units[k];
            if ((uint)v.Bp >= (uint)_boxes.Length) continue;
            var (pos, heading) = UnitRenderer.Interpolate(in v, prev, alpha);
            var (s, co) = MathF.SinCos(heading);
            var p2 = new Vector2(pos.X, pos.Z);
            var boxes = _boxes[v.Bp];
            int main = Hitbox.MainBox(boxes);
            for (int i = 0; i < boxes.Length; i++)
            {
                var (mn, mx) = (boxes[i].Min, boxes[i].Max);
                for (int n = 0; n < 8; n++)
                    c[n] = Hitbox.ToWorld(new Vector3((n & 1) != 0 ? mx.X : mn.X, (n & 2) != 0 ? mx.Y : mn.Y, (n & 4) != 0 ? mx.Z : mn.Z), p2, pos.Y, co, s);
                var col = i == main ? Main : Other;
                for (int n = 0; n < 8; n++)
                    for (int bit = 1; bit < 8; bit <<= 1)
                        if ((n & bit) == 0) Raylib.DrawLine3D(c[n], c[n | bit], col); // the 12 edges
            }
            var aim = new Vector3(pos.X, pos.Y + boxes[main].Centre.Y, pos.Z);
            const float a = 0.25f;
            Raylib.DrawLine3D(aim - new Vector3(a, 0, 0), aim + new Vector3(a, 0, 0), Aim);
            Raylib.DrawLine3D(aim - new Vector3(0, a, 0), aim + new Vector3(0, a, 0), Aim);
            Raylib.DrawLine3D(aim - new Vector3(0, 0, a), aim + new Vector3(0, 0, a), Aim);
        }
        Rlgl.DrawRenderBatchActive();
        Rlgl.EnableDepthTest();
    }
}
