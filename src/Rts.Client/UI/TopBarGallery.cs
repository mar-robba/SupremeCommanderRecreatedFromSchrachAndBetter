using Raylib_cs;

namespace Rts.Client.UI;

/// <summary>(I1) The I1 frames in a <see cref="UiGallery"/> tile: the avatar column, three control-group chips and the
/// players strip, in their <see cref="UiLayout"/> slots with the current skin.</summary>
public static class TopBarGallery
{
    public static void Tile(HudRects r)
    {
        if (r.Avatars.Width > 0)
        {
            float s = r.Avatars.Width, gap = Ui.P(UiLayout.Gap);
            for (float y = r.Avatars.Y; y + s <= r.Avatars.Y + r.Avatars.Height + 0.5f; y += s + gap)
                Ui.Button(new Rectangle(r.Avatars.X, y, s, s));
        }
        if (r.Groups.Width > 0)
        {
            float cw = Ui.P(UiLayout.ChipW), gap = Ui.P(3);
            for (int k = 0; k < 3 && (k + 1) * (cw + gap) - gap <= r.Groups.Width; k++)
            {
                var c = new Rectangle(r.Groups.X + k * (cw + gap), r.Groups.Y, cw, r.Groups.Height);
                Ui.Button(c, true, k == 0);
                Ui.Text((k + 1).ToString(), c.X + Ui.P(3), c.Y + Ui.P(1), Ui.F(11), Ui.Accent, true);
            }
        }
        if (r.Players.Width > 0)
        {
            Ui.Panel(r.Players);
            Ui.PanelTitle(r.Players, "Players");
        }
    }
}
