using Raylib_cs;
using Rts.Client.Menus;
using Rts.Client.UI;
using Xunit;

namespace Rts.Client.Tests;

/// <summary>(I5) The HUD layout regression: every panel rectangle of <see cref="UiLayout"/> is on screen and no two
/// overlap, at 4 resolutions × 3 UI scales × 3 layouts × minimap sizes × hidden panels × centre band.</summary>
public class UiLayoutTests
{
    private static readonly (int W, int H)[] Screens = [(1280, 720), (1920, 1080), (2560, 1080), (3440, 1440)];
    private static readonly float[] UserScales = [0.8f, 1f, 1.5f];
    private static readonly HudHide[] Hides = [HudHide.None, HudHide.Minimap, HudHide.Info | HudHide.Idle, HudHide.Minimap | HudHide.Info | HudHide.Idle];

    /// <summary>The enhancement strip height of <see cref="EnhancementPanel.Height"/> at scale <paramref name="s"/>.</summary>
    private static float EnhHeight(float s)
    {
        float P(float v) => UiLayout.P(s, v);
        int F(float v) => Math.Max(9, (int)MathF.Round(v * s));
        return P(5) + F(11) + P(4) + F(10) + P(3) + P(40) + P(8);
    }

    private static IEnumerable<(HudLayoutInput In, string Tag)> Cases()
    {
        foreach (var (w, h) in Screens)
        foreach (float user in UserScales)
        foreach (HudLayout layout in Enum.GetValues<HudLayout>())
        foreach (float mini in UI.MinimapView.Sizes)
        foreach (var hide in Hides)
        foreach (bool band in new[] { false, true })
        foreach (int cols in new[] { 0, 3, 5 }) // 0 = nothing selected
        foreach (float players in new[] { 0f, 60f, 400f }) // (I1) players strip: none, collapsed-ish, long (perf lines above)
        {
            float s = UiLayout.AutoScale(w, h, user);
            float orders = cols * UiLayout.P(s, 48) + (cols + 1) * UiLayout.P(s, 6);
            var i = new HudLayoutInput(w, h, s, layout, band, hide, mini, cols > 0, orders, EnhHeight(s),
                players * s, players > 100 ? UiLayout.P(s, 40) : 0);
            yield return (i, $"{w}x{h} x{user} {layout} mini {mini} hide {hide} band {band} cols {cols} players {players}");
        }
    }

    private static bool Overlap(Rectangle a, Rectangle b) =>
        a.X < b.X + b.Width && b.X < a.X + a.Width && a.Y < b.Y + b.Height && b.Y < a.Y + a.Height;

    [Fact]
    public void PanelsAreOnScreenAndNeverOverlap()
    {
        int n = 0;
        foreach (var (i, tag) in Cases())
        {
            var r = UiLayout.Compute(i);
            var all = r.All().Where(p => p.R.Width > 0 && p.R.Height > 0).ToArray();
            foreach (var (name, q) in all)
            {
                Assert.True(q.X >= r.Band.X && q.Y >= 0 && q.X + q.Width <= r.Band.X + r.Band.Width && q.Y + q.Height <= i.Height,
                    $"{tag}: {name} {q.X},{q.Y} {q.Width}x{q.Height} leaves the HUD band");
                Assert.True(r.Band.X >= 0 && r.Band.X + r.Band.Width <= i.Width, $"{tag}: band off screen");
            }
            for (int a = 0; a < all.Length; a++)
                for (int b = a + 1; b < all.Length; b++)
                    Assert.False(Overlap(all[a].R, all[b].R), $"{tag}: {all[a].Name} overlaps {all[b].Name}");
            n++;
        }
        Assert.True(n > 1000);
    }

    [Fact]
    public void ShownPanelsGetTheirPlace()
    {
        foreach (var (i, tag) in Cases())
        {
            var r = UiLayout.Compute(i);
            Assert.True(r.Top.Width > 0, tag);
            Assert.Equal((i.Hide & HudHide.Minimap) == 0, r.Minimap.Width > 0);
            Assert.Equal((i.Hide & (HudHide.Idle | HudHide.Commander)) != (HudHide.Idle | HudHide.Commander), r.Avatars.Width > 0);
            Assert.True(r.Sandbox.Height >= UiLayout.P(i.Scale, UiLayout.SandboxMinH), $"{tag}: sandbox panel only {r.Sandbox.Height} px tall");
            if (!i.Selection) continue;
            Assert.Equal((i.Hide & HudHide.Info) == 0, r.Info.Width > 0);
            Assert.True(r.Orders.Width >= i.OrdersWidth, $"{tag}: orders squeezed to {r.Orders.Width}");
            Assert.True(r.Enh.Width > 0, $"{tag}: no room for the enhancement strip");
            // Up to 5 order columns, the build panel always has room (the minimap shrinks for it if it must).
            Assert.True(r.Build.Width >= UiLayout.P(i.Scale, UiLayout.BuildMin), $"{tag}: build slot {r.Build.Width}");
        }
    }

    [Fact]
    public void SandboxPanelIgnoresTheSelection()
    {
        foreach (var (i, tag) in Cases())
            Assert.Equal(UiLayout.Compute(i with { Selection = false, OrdersWidth = 0 }).Sandbox, UiLayout.Compute(i).Sandbox);
    }

    [Fact]
    public void CentreBandIsSixteenByNineOnUltrawide()
    {
        Assert.Equal(new Rectangle(0, 0, 1920, 1080), UiLayout.Band(1920, 1080, true));
        Assert.Equal(new Rectangle(0, 0, 2560, 1080), UiLayout.Band(2560, 1080, false));
        var b = UiLayout.Band(3440, 1440, true);
        Assert.Equal(2560, b.Width);
        Assert.Equal(440, b.X);
    }

    [Fact]
    public void DefaultLayoutMatchesTheClassicHud()
    {
        // SupCom bottom at 1280x720, scale 1, an engineer selected: the pre-I5 rectangles.
        var r = UiLayout.Compute(new HudLayoutInput(1280, 720, 1f, Selection: true, OrdersWidth: OrdersPanelWidth3(1f), EnhHeight: EnhHeight(1f)));
        Assert.Equal(new Rectangle(0, 0, 1280, 30), r.Top);
        Assert.Equal(new Rectangle(4, 544, 172, 172), r.Minimap);
        Assert.Equal(new Rectangle(181, 544, 272, 172), r.Info);
        Assert.Equal(new Rectangle(458, 544, 168, 172), r.Orders);
        Assert.Equal(631, r.Build.X);
        Assert.Equal(1276, r.Build.X + r.Build.Width);
        Assert.Equal(new Rectangle(4, 34, 44, 142), r.Avatars); // (I1) commander + idle avatars under the top bar
        Assert.Equal(53, r.Groups.X);
    }

    private static float OrdersPanelWidth3(float s) => 3 * UiLayout.P(s, 48) + 4 * UiLayout.P(s, 6);

    [Fact]
    public void HudSpecParses()
    {
        var s = new AppSettings();
        UiLayout.ApplySpec(s, "layout=compact,band=on,hide=minimap+idle,scale=1.45");
        Assert.Equal((int)HudLayout.CompactFaf, s.HudLayout);
        Assert.True(s.HudCentreBand);
        Assert.Equal((int)(HudHide.Minimap | HudHide.Idle), s.HudHide);
        Assert.Equal(1.5f, s.UiScale);
        Assert.Throws<ArgumentException>(() => UiLayout.ApplySpec(new AppSettings(), "layout=left"));
        Assert.Throws<ArgumentException>(() => UiLayout.ApplySpec(new AppSettings(), "colour=red"));
    }
}
