using System.Numerics;
using Raylib_cs;
using Rts.Platform;
using Rts.Sim.Data;
using Rts.Sim.Snapshot;
using Rts.Sim.World;

namespace Rts.Client.Rendering;

/// <summary>
/// SupCom strategic zoom: when zoomed out, units are drawn as constant-size screen-space icons from the
/// procedural <see cref="IconAtlas"/> (frame shape = domain, glyph = role from Visual.Icon, pips = tech level,
/// white border = selected), tinted with the army color. Icons fade in while meshes dither out (crossfade).
/// All icons are drawn in one batched draw call, structures first and air on top.
/// </summary>
public static unsafe class IconRenderer
{
    /// <summary>Camera distance above which icons start fading in.</summary>
    public const float IconDistance = 140f;
    /// <summary>Camera distance above which 3D meshes are hidden (they dither out over the last 70 units).</summary>
    public const float HideMeshDistance = 260f;

    private static QuadBatch? _batch;
    private static int[] _kind = [];
    private static float[] _size = [];
    private static int[] _layer = [];
    private static readonly List<int>[] Buckets = [new(), new(), new(), new()];

    /// <summary>(Owner session 2026-12-01) Strategic icons on (default) / off (<see cref="Input.Hotkeys.StrategicIcons"/>,
    /// F2): off = no icons nor wreck dots, and units stay 3D models at any zoom (<see cref="MeshesVisible"/>,
    /// <c>UnitRenderer.UnitMeshFade</c>). Client view state, kept for the run.</summary>
    public static bool Enabled = true;

    public static float IconFade(float camDistance) => Enabled ? Math.Clamp((camDistance - IconDistance) / 50f, 0, 1) : 0f;

    /// <summary>Unit meshes are drawn at this camera distance (always when the icons are off).</summary>
    /// <summary>(I3) Icon side in pixels of blueprint <paramref name="bp"/> (health ticks under the icon).</summary>
    public static float SizeOf(int bp) => (uint)bp < (uint)_size.Length ? _size[bp] : 24f;

    public static bool MeshesVisible(float camDistance) => !Enabled || camDistance < HideMeshDistance;

    private static void Init(BlueprintDb db)
    {
        _batch ??= new QuadBatch(Shaders.Icon.Shader);
        _batch.Material.Maps[(int)MaterialMapIndex.Albedo].Texture = IconAtlas.Texture.Rl();
        int n = db.Count;
        _kind = new int[n];
        _size = new float[n];
        _layer = new int[n];
        for (int i = 0; i < n; i++)
        {
            var bp = db[i];
            _kind[i] = IconAtlas.KindOf(bp.Visual.Icon);
            float s = bp.Has(UnitCategory.Experimental) ? 54
                : bp.Has(UnitCategory.Commander) ? 40
                : bp.Visual.Icon == "scu" ? 35
                : bp.IsStructure ? (bp.Has(UnitCategory.Factory) ? 34 : 28)
                : 23 + (bp.Tech - 1) * 4;
            _size[i] = s;
            _layer[i] = bp.Has(UnitCategory.Commander) || bp.Has(UnitCategory.Experimental) || bp.Visual.Icon == "scu" ? 3
                : bp.IsStructure ? 0
                : bp.Movement.Layer is MotionLayer.Air or MotionLayer.Orbital ? 2 : 1;
        }
    }

    public static void Draw(GameContext ctx, SimSnapshot cur, SimSnapshot? prev, float alpha, HashSet<long> selected)
    {
        float fade = IconFade(ctx.Camera.Distance);
        if (fade <= 0.001f) return;
        if (_batch == null || _kind.Length != ctx.Db.Count) Init(ctx.Db);
        var fv = FrameView.Current;
        foreach (var b in Buckets) b.Clear();
        using (LoopTimer.Time(UnitLoop.Icons)) // (R1)
        for (int k = 0; k < cur.UnitCount; k++)
        {
            int bp = cur.Units[k].Bp;
            Buckets[(uint)bp < (uint)_layer.Length ? _layer[bp] : 1].Add(k);
        }

        var batch = _batch!;
        batch.Begin();
        byte a = (byte)(255 * fade);
        // Fog of war: last-seen enemy structures ("ghosts"), dimmed, under the live icons.
        for (int k = 0; k < cur.GhostCount; k++)
        {
            ref var g = ref cur.Ghosts[k];
            if (!fv.WorldToScreen(g.Pos, out var gp)) continue;
            var gcol = ColorUtil.Lerp(ctx.ArmyColors[g.Army], new Colour(120, 120, 120, 255), 0.55f);
            batch.Screen(new Vector2(MathF.Round(gp.X), MathF.Round(gp.Y)), _size[g.Bp], ColorUtil.WithAlpha(gcol, (byte)(a * 0.75f)), IconAtlas.Uv(_kind[g.Bp], ctx.Db[g.Bp].Tech, false));
        }
        using (LoopTimer.Time(UnitLoop.Icons)) // (R1)
        foreach (var bucket in Buckets)
        foreach (int k in bucket)
        {
            ref var v = ref cur.Units[k];
            var (pos, _) = UnitRenderer.Interpolate(v, prev, alpha);
            if (!fv.WorldToScreen(pos, out var sp)) continue;
            float s = _size[v.Bp];
            if (sp.X < -s || sp.Y < -s || sp.X > fv.ScreenW + s || sp.Y > fv.ScreenH + s) continue;
            bool sel = selected.Contains(((long)v.Index << 32) | (uint)v.Gen);
            var bp = ctx.Db[v.Bp];
            var col = ctx.ArmyColors[v.Army];
            if ((v.Flags & UnitFlags.UnderConstruction) != 0) col = ColorUtil.Lerp(col, new Colour(150, 210, 255, 255), 0.6f);
            batch.Screen(new Vector2(MathF.Round(sp.X), MathF.Round(sp.Y)), s, ColorUtil.WithAlpha(col, a), IconAtlas.Uv(_kind[v.Bp], bp.Tech, sel));
        }
        Rlgl.DrawRenderBatchActive();
        Rlgl.DisableBackfaceCulling();
        batch.Draw();
        Rlgl.EnableBackfaceCulling();
    }
}
