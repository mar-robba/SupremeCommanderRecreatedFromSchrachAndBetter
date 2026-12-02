using System.Numerics;
using Raylib_cs;

namespace Rts.Client.UI;

/// <summary>
/// (I5) <c>--ui-gallery FILE.png</c>: a contact sheet of the interface look, then exit. One tile per HUD layout
/// (<see cref="UiLayout.LayoutNames"/>, columns) × faction skin (rows, <c>data/factions</c>), each the window size at the
/// current UI scale, drawn with the real frame set (<see cref="Ui.TopBar"/>, <see cref="Ui.Panel"/>,
/// <see cref="Ui.PanelTitle"/>, buttons, bars, tabs) into the rectangles of <see cref="UiLayout.Compute"/>, and scaled to
/// half size on the sheet. No game, no sim.
/// </summary>
public static class UiGallery
{
    public static void Render(string path, IReadOnlyList<string> factionIds)
    {
        int tw = Raylib.GetScreenWidth(), th = Raylib.GetScreenHeight();
        int cols = UiLayout.LayoutNames.Length, rows = Math.Max(1, factionIds.Count);
        int sw = tw / 2, sh = th / 2, pad = 8;
        var sheet = Raylib.GenImageColor(cols * (sw + pad) + pad, rows * (sh + pad) + pad, new Color(12, 14, 18, 255));
        var rt = Raylib.LoadRenderTexture(tw, th);
        for (int row = 0; row < rows; row++)
            for (int col = 0; col < cols; col++)
            {
                string? fid = factionIds.Count > 0 ? factionIds[row] : null;
                UiSkin.Use(fid);
                Raylib.BeginTextureMode(rt);
                Ui.BeginDraw();
                Tile((HudLayout)col, $"{UiLayout.LayoutNames[col]}  ·  {fid ?? "default"}  ·  UI scale {Ui.S:0.##}");
                Raylib.EndTextureMode();
                var img = Raylib.LoadImageFromTexture(rt.Texture);
                Raylib.ImageFlipVertical(ref img);
                Raylib.ImageResize(ref img, sw, sh);
                Raylib.ImageDraw(ref sheet, img, new Rectangle(0, 0, sw, sh),
                    new Rectangle(pad + col * (sw + pad), pad + row * (sh + pad), sw, sh), Color.White);
                Raylib.UnloadImage(img);
            }
        Raylib.UnloadRenderTexture(rt);
        string? dir = Path.GetDirectoryName(Path.GetFullPath(path));
        if (dir != null) Directory.CreateDirectory(dir);
        Raylib.ExportImage(sheet, path);
        Raylib.UnloadImage(sheet);
        UiSkin.Use(null);
        Console.WriteLine($"UI gallery saved: {Path.GetFullPath(path)} ({cols} layouts × {rows} skins)");
    }

    /// <summary>One mock screen: a ground gradient and every HUD panel of <paramref name="layout"/> in the current skin.</summary>
    private static void Tile(HudLayout layout, string caption)
    {
        Raylib.ClearBackground(new Color(40, 52, 36, 255));
        Raylib.DrawRectangleGradientV(0, 0, Ui.Sw, Ui.Sh, new Color(58, 74, 48, 255), new Color(34, 44, 30, 255));
        var r = UiLayout.Compute(new HudLayoutInput(Ui.Sw, Ui.Sh, Ui.S, layout, Selection: true,
            OrdersWidth: Ui.P(4 * 54 + 12), EnhHeight: Ui.P(80)));
        Ui.TopBar(r.Top, UiSkin.Current, r.Top.X + Ui.P(420), r.Top.X + r.Top.Width - Ui.P(130));
        Ui.Bar(Ui.R(r.Top.X + Ui.P(28), r.Top.Y + Ui.P(7), Ui.P(150), r.Top.Height - Ui.P(14)), 0.8f, Ui.MassColor, "650 / 800");
        Ui.Bar(Ui.R(r.Top.X + Ui.P(220), r.Top.Y + Ui.P(7), Ui.P(150), r.Top.Height - Ui.P(14)), 0.55f, Ui.EnergyColor, "2200 / 4000");
        Ui.Text(caption, r.Top.X + Ui.P(440), r.Top.Y + (r.Top.Height - Ui.F(12)) * 0.5f, Ui.F(12), Ui.TextColor, true);

        if (r.Minimap.Width > 0)
        {
            Ui.Panel(r.Minimap);
            var m = Ui.Inset(r.Minimap, Ui.P(6));
            Raylib.DrawRectangleGradientV((int)m.X, (int)m.Y, (int)m.Width, (int)m.Height, new Color(76, 96, 60, 255), new Color(52, 66, 44, 255));
        }
        if (r.Info.Width > 0)
        {
            Ui.Panel(r.Info);
            float y = Ui.PanelTitle(r.Info, "Unit");
            Ui.Bar(Ui.R(r.Info.X + Ui.GapM, y + Ui.GapS, r.Info.Width - 2 * Ui.GapM, Ui.P(14)), 0.7f, Ui.Good, "7700 / 11000");
            Ui.Text("Order:  Idle", r.Info.X + Ui.GapM, y + Ui.P(26), Ui.F(12), Ui.TextDim);
        }
        if (r.Orders.Width > 0)
        {
            Ui.Panel(r.Orders);
            float y = Ui.PanelTitle(r.Orders, "Orders"), bs = Ui.P(48);
            for (int i = 0; i < 8; i++)
            {
                var b = Ui.R(r.Orders.X + Ui.GapM + (i % 4) * (bs + Ui.P(6)), y + (i / 4) * (bs + Ui.P(6)), bs, bs);
                if (b.Y + b.Height > r.Orders.Y + r.Orders.Height) break;
                Ui.Button(b, true, i == 1);
            }
        }
        if (r.Build.Width > 0)
        {
            var b = r.Build with { Width = MathF.Min(r.Build.Width, Ui.P(420)) };
            Ui.Panel(b);
            string[] tabs = ["Economy", "Factory", "Defense", "Intel"];
            float x = b.X + Ui.GapM;
            for (int i = 0; i < tabs.Length; i++)
            {
                float w = Ui.Measure(tabs[i], Ui.F(12), true) + Ui.P(16);
                var tr = Ui.R(x, b.Y + Ui.GapM, w, Ui.P(22));
                Ui.Button(tr, true, i == 0, i == 0 ? Ui.TabActive : null);
                Ui.TextCentered(tabs[i], tr, Ui.F(12), Ui.TextColor, true);
                x += w + Ui.GapS;
            }
        }
        if (r.Enh.Width > 0)
        {
            var e = new Rectangle(r.EnhX, r.Enh.Y, MathF.Min(r.Enh.Width - (r.EnhX - r.Enh.X), Ui.P(360)), r.Enh.Height);
            Ui.Panel(e);
            Ui.PanelTitle(e, "Enhancements");
        }
        TopBarGallery.Tile(r); // (I1) avatars, control groups, players strip
        Raylib.DrawRectangleLinesEx(new Rectangle(0, 0, Ui.Sw, Ui.Sh), 1, new Color(0, 0, 0, 255));
    }
}
