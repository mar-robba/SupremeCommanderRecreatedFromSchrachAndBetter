using System.Numerics;
using Raylib_cs;
using Rts.Client.Audio;
using Rts.Client.Input;
using Rts.Client.Menus;
using Rts.Client.Rendering;
using Rts.Client.UI;
using Rts.Sim;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Map;
using Rts.Sim.Orders;
using Rts.Sim.World;

namespace Rts.Client;

public static partial class GameApp
{
    public static void DrawSelection3D(GameContext ctx, SelectionController sel, Rts.Sim.Snapshot.SimSnapshot cur, Rts.Sim.Snapshot.SimSnapshot? prev, float alpha)
    {
        foreach (var h in sel.Selected)
        {
            if (!cur.TryGetUnit(h.Index, h.Generation, out var v)) continue;
            var bp = ctx.Db[v.Bp];
            var (pos, _) = UnitRenderer.Interpolate(v, prev, alpha);
            float r = MathF.Max(bp.Radius, MathF.Max(bp.Visual.Size.X, bp.Visual.Size.Z) * 0.6f) + 0.3f;
            Raylib.DrawCircle3D(pos + new Vector3(0, 0.15f, 0), r, Vector3.UnitX, 90, new Color(80, 255, 80, 255));
            // Queued orders as a polyline.
            var last = pos;
            for (int o = 0; o < v.OrderCount; o++)
            {
                var ov = cur.Orders[v.OrderStart + o];
                var c = ov.Type switch
                {
                    OrderType.Move => new Color(60, 220, 60, 200),
                    OrderType.AttackMove or OrderType.Attack => new Color(230, 60, 50, 200),
                    OrderType.Patrol => new Color(80, 170, 255, 200),
                    OrderType.Teleport => new Color(110, 225, 255, 200),
                    OrderType.Build or OrderType.Repair => new Color(240, 220, 60, 200),
                    _ => new Color(200, 200, 200, 200),
                };
                var p = ov.Pos + new Vector3(0, 0.3f, 0);
                Raylib.DrawLine3D(last + new Vector3(0, 0.3f, 0), p, c);
                last = p;
            }
        }
    }

    public static void DrawHealthBars(GameContext ctx, HashSet<long> selected, Rts.Sim.Snapshot.SimSnapshot cur, Rts.Sim.Snapshot.SimSnapshot? prev, float alpha)
    {
        if (ctx.Camera.Distance > IconRenderer.IconDistance) return;
        for (int k = 0; k < cur.UnitCount; k++)
        {
            ref var v = ref cur.Units[k];
            bool sel = selected.Contains(((long)v.Index << 32) | (uint)v.Gen);
            bool building = (v.Flags & UnitFlags.UnderConstruction) != 0;
            if (!sel && v.HealthFrac >= 0.999f && !building) continue;
            var bp = ctx.Db[v.Bp];
            var (pos, _) = UnitRenderer.Interpolate(v, prev, alpha);
            var sp = Raylib.GetWorldToScreen(pos + new Vector3(0, bp.Visual.Size.Y + 1.0f, 0), ctx.Camera.Camera);
            float w = Math.Clamp(bp.Visual.Size.X * 2400f / ctx.Camera.Distance / 40f, 16f, 60f);
            float f = building ? v.BuildFrac : v.HealthFrac;
            var col = building ? new Color(90, 170, 255, 255) : f > 0.5f ? new Color(70, 220, 70, 255) : f > 0.25f ? new Color(240, 200, 40, 255) : new Color(230, 50, 40, 255);
            Raylib.DrawRectangle((int)(sp.X - w / 2) - 1, (int)sp.Y - 1, (int)w + 2, 5, Color.Black);
            Raylib.DrawRectangle((int)(sp.X - w / 2), (int)sp.Y, (int)(w * f), 3, col);
            if (sel && !building) TransportOverlay.DrawFuelSliver(sp.X - w / 2, sp.Y, w, v.Fuel); // aircraft fuel
        }
    }
}
