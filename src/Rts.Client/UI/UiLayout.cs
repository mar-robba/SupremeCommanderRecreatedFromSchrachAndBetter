using Raylib_cs;

namespace Rts.Client.UI;

/// <summary>(I5) HUD arrangement (settings "HUD layout", <c>--hud layout=</c>). Append-only: saved as an int.</summary>
public enum HudLayout
{
    /// <summary>SupCom: minimap bottom-left, then unit info, orders and build panel along the bottom (the classic look).</summary>
    SupComBottom = 0,
    /// <summary>FAF compact: minimap top-left under the top bar, the bottom row from the left edge.</summary>
    CompactFaf = 1,
    /// <summary>Bottom row from the left, minimap bottom-right.</summary>
    MinimapRight = 2,
}

/// <summary>(I5) HUD panels the player may hide (settings "Hidden panels", <c>--hud hide=</c>). Append-only flags.</summary>
[Flags]
public enum HudHide
{
    None = 0,
    Minimap = 1,
    Info = 2,
    /// <summary>The idle engineer / factory avatars (I1: under the top bar, left).</summary>
    Idle = 4,
    /// <summary>(I1) The commander avatar.</summary>
    Commander = 8,
    /// <summary>(I1) The control-group bar.</summary>
    Groups = 16,
    /// <summary>(I1) The players / score strip.</summary>
    Players = 32,
    /// <summary>Every flag (settings validation).</summary>
    All = Minimap | Info | Idle | Commander | Groups | Players,
}

/// <summary>(I5) What the HUD layout depends on. <see cref="Scale"/> is the final UI scale (<see cref="UiLayout.AutoScale"/>);
/// <see cref="OrdersWidth"/> is this frame's orders panel width (it grows with the button count) and
/// <see cref="EnhHeight"/> the enhancement strip height (fonts make it scale-dependent, so the panel reports it).</summary>
public record struct HudLayoutInput(
    float Width, float Height, float Scale, HudLayout Layout = HudLayout.SupComBottom, bool CentreBand = false,
    HudHide Hide = HudHide.None, float MinimapSize = 1f, bool Selection = false, float OrdersWidth = 0f, float EnhHeight = 0f,
    float PlayersHeight = 0f, float TopReserve = 0f);

/// <summary>(I5) Every HUD panel rectangle of one frame. An empty rectangle (Width 0) = the panel is not shown.
/// <see cref="Build"/> is the SLOT the build / factory / upgrade panel fills from its left edge (min(slot, desired width));
/// <see cref="Enh"/> the slot of the enhancement strip, which starts at <see cref="EnhX"/> (above the build slot) and slides
/// left inside the slot when it is wider than the room on its right; (I1) <see cref="Avatars"/> is the column of avatars
/// under the top bar (commander, then idle engineers and idle factories, <see cref="UiLayout.AvatarSide"/> squares),
/// <see cref="Groups"/> the slot of the control-group chips (a row right of the avatars, the bar uses its left part),
/// <see cref="Players"/> the players strip (top right, <see cref="HudLayoutInput.PlayersHeight"/> tall, below
/// <see cref="HudLayoutInput.TopReserve"/> = the F8 perf lines); <see cref="Sandbox"/> is the sandbox panel (F9), which
/// never depends on the selection.</summary>
public struct HudRects
{
    public Rectangle Band, Top, Minimap, Avatars, Groups, Players, Info, Orders, Build, Enh, Sandbox;
    public float EnhX;

    /// <summary>All panel rectangles with their names (tests, gallery).</summary>
    public readonly (string Name, Rectangle R)[] All() =>
        [("top", Top), ("minimap", Minimap), ("avatars", Avatars), ("groups", Groups), ("players", Players), ("info", Info),
         ("orders", Orders), ("build", Build), ("enh", Enh), ("sandbox", Sandbox)];
}

/// <summary>(I5) The one pure function that places the HUD: (width, height, scale, layout, options) → rectangles.
/// No raylib calls; <c>UiLayoutTests</c> proves no overlap and on screen for 4 resolutions × 3 UI scales × 3 layouts.</summary>
public static class UiLayout
{
    /// <summary>The automatic UI scale (window vs 1280×720, clamped) times the user's multiplier: <see cref="Ui.S"/>.</summary>
    public static float AutoScale(float w, float h, float user) => Math.Clamp(MathF.Min(w / 1280f, h / 720f), 0.75f, 2.5f) * user;

    /// <summary>Scaled pixels, the same rounding as <see cref="Ui.P"/>.</summary>
    public static float P(float s, float basePx) => MathF.Round(basePx * s);

    /// <summary>Base sizes (unscaled px).</summary>
    public const float RowH = 172, Margin = 4, Gap = 5, TopH = 30, InfoW = 272, SandboxW = 290, SandboxTop = 58;
    /// <summary>(I1) Avatar square, control-group chip, players strip width (unscaled px).</summary>
    public const float AvatarSide = 44, ChipW = 40, ChipH = 34, PlayersW = 236;
    /// <summary>Width kept free for the build panel when the minimap shrinks to make room (about 3 build buttons).</summary>
    public const float BuildReserve = 200;
    /// <summary>A narrower build slot is not shown (the old HUD's threshold).</summary>
    public const float BuildMin = 120;
    /// <summary>The sandbox panel's minimum height in the minimap-right layout (a big minimap shrinks for it).</summary>
    public const float SandboxMinH = 140;

    /// <summary>The HUD area: the whole screen, or with <paramref name="centreBand"/> on a screen wider than 16:9 a centred
    /// 16:9 band (ultrawide: the panels stay near the middle of the view).</summary>
    public static Rectangle Band(float w, float h, bool centreBand)
    {
        if (!centreBand || w <= h * 16f / 9f + 0.5f) return new Rectangle(0, 0, w, h);
        float bw = MathF.Round(h * 16f / 9f);
        return new Rectangle(MathF.Round((w - bw) * 0.5f), 0, bw, h);
    }

    /// <summary>Settings names of the layouts (settings row, <c>--hud layout=</c>), in <see cref="HudLayout"/> order.</summary>
    public static readonly string[] LayoutNames = ["SupCom", "Compact", "Minimap right"];
    private static readonly string[] LayoutKeys = ["supcom", "compact", "right"];

    /// <summary>CLI <c>--hud layout=supcom|compact|right,band=on|off,hide=minimap+info+idle|none,scale=X,palette=lobby|cvd</c> → settings
    /// (any subset; scale snaps to <see cref="Menus.GraphicsSettings.UiScales"/>). Throws <see cref="ArgumentException"/>
    /// on unknown keys or values.</summary>
    public static void ApplySpec(Menus.AppSettings s, string spec)
    {
        foreach (var part in spec.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            int eq = part.IndexOf('=');
            if (eq <= 0) throw new ArgumentException("--hud: expected key=value, got " + part);
            string key = part[..eq].ToLowerInvariant(), val = part[(eq + 1)..].ToLowerInvariant();
            switch (key)
            {
                case "layout":
                    int li = Array.IndexOf(LayoutKeys, val);
                    s.HudLayout = li >= 0 ? li : throw new ArgumentException("--hud layout: supcom, compact or right, got " + val);
                    break;
                case "band":
                    s.HudCentreBand = val switch
                    {
                        "on" or "true" or "1" => true,
                        "off" or "false" or "0" => false,
                        _ => throw new ArgumentException("--hud band: on or off, got " + val),
                    };
                    break;
                case "palette":
                    s.TeamPalette = val switch
                    {
                        "lobby" => TeamPalette.Lobby,
                        "cvd" or "colourblind" or "colorblind" => TeamPalette.ColourBlind,
                        _ => throw new ArgumentException("--hud palette: lobby or cvd, got " + val),
                    };
                    break;
                case "hide":
                    var hide = HudHide.None;
                    foreach (var p in val.Split('+', StringSplitOptions.RemoveEmptyEntries))
                        hide |= p switch
                        {
                            "minimap" => HudHide.Minimap,
                            "info" => HudHide.Info,
                            "idle" => HudHide.Idle,
                            "commander" => HudHide.Commander,
                            "groups" => HudHide.Groups,
                            "players" => HudHide.Players,
                            "none" => HudHide.None,
                            _ => throw new ArgumentException("--hud hide: minimap, info, idle, commander, groups, players or none (joined by +), got " + p),
                        };
                    s.HudHide = (int)hide;
                    break;
                case "scale":
                    if (!float.TryParse(val, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var f) || !float.IsFinite(f))
                        throw new ArgumentException("--hud scale: number expected, got " + val);
                    var scales = Menus.GraphicsSettings.UiScales;
                    s.UiScale = scales[Menus.AppSettings.NearestIndex(scales, f)];
                    break;
                default: throw new ArgumentException("--hud: unknown key " + key + " (layout, band, hide, scale, palette)");
            }
        }
    }

    /// <summary>(I1) Height of what sits under the top bar on the left: the avatar column and the control-group row
    /// (0 when both are hidden). The bottom-left minimap stays below it.</summary>
    public static float TopLeftBlockH(in HudLayoutInput i, float s, float gap)
    {
        int n = AvatarCount(i.Hide);
        float col = n > 0 ? n * P(s, AvatarSide) + (n - 1) * gap : 0;
        float groups = (i.Hide & HudHide.Groups) == 0 ? P(s, ChipH) : 0;
        return MathF.Max(col, groups);
    }

    /// <summary>(I1) Squares in the avatar column: the commander, then idle engineers and idle factories.</summary>
    public static int AvatarCount(HudHide hide) => ((hide & HudHide.Commander) == 0 ? 1 : 0) + ((hide & HudHide.Idle) == 0 ? 2 : 0);

    public static HudRects Compute(in HudLayoutInput i)
    {
        float s = i.Scale, w = i.Width, h = i.Height;
        float H = P(s, RowH), m = P(s, Margin), gap = P(s, Gap), topH = P(s, TopH);
        bool miniOn = (i.Hide & HudHide.Minimap) == 0, infoOn = (i.Hide & HudHide.Info) == 0;
        var r = new HudRects { Band = Band(w, h, i.CentreBand) };
        float left = r.Band.X, right = r.Band.X + r.Band.Width;
        r.Top = new Rectangle(left, 0, r.Band.Width, topH);

        float rowY = h - m - H, infoW = infoOn ? P(s, InfoW) : 0;
        float ordersMin = P(s, 48) * 3 + P(s, 6) * 4; // OrdersPanel.Width: 3 columns
        float enhH = MathF.Max(0, i.EnhHeight);
        float enhTop = rowY - gap - enhH;

        // Minimap side: the user's size, then clamped so it fits vertically and (in the bottom-row layouts) leaves the
        // info + this frame's orders + a build reserve on the row (only a cramped row, e.g. 1280x720 at UI scale 1.5
        // with a big selection, shrinks it). Never below the smallest size step.
        float minSide = MathF.Round(H * MinimapView.Sizes[0]);
        float side = MathF.Round(H * Math.Clamp(i.MinimapSize, MinimapView.Sizes[0], MinimapView.Sizes[^1]));
        float maxSide;
        if (i.Layout == HudLayout.CompactFaf)
            maxSide = rowY - gap - (topH + m); // between the top bar and the bottom row
        else
        {
            float vertical = h - m - gap - topH; // minimap under the top bar
            if (i.Layout != HudLayout.MinimapRight) // (I1) ... and under the avatar column / control-group row
                vertical = MathF.Min(vertical, h - m - gap - (topH + m + TopLeftBlockH(i, s, gap)));
            if (i.Layout == HudLayout.MinimapRight) // ... and under a sandbox panel of at least SandboxMinH in that column
                vertical = MathF.Min(vertical, h - m - gap - P(s, SandboxTop) - P(s, SandboxMinH));
            float row = r.Band.Width - (2 * m + 3 * gap + (infoOn ? infoW + gap : 0) + MathF.Max(ordersMin, i.OrdersWidth) + P(s, BuildReserve));
            maxSide = MathF.Min(vertical, row);
        }
        side = MathF.Max(minSide, MathF.Min(side, maxSide));

        // Corner slot: the minimap (hidden: the panels do not move).
        float cornerW = miniOn ? side : 0;
        float rowL = left + m, rowR = right - m;
        switch (i.Layout)
        {
            case HudLayout.CompactFaf:
                if (miniOn) r.Minimap = new Rectangle(left + m, topH + m, side, side);
                break;
            case HudLayout.MinimapRight:
                if (miniOn) r.Minimap = new Rectangle(right - m - side, h - m - side, side, side);
                if (cornerW > 0) rowR = right - m - cornerW - gap;
                break;
            default:
                if (miniOn) r.Minimap = new Rectangle(left + m, h - m - side, side, side);
                if (cornerW > 0) rowL = left + m + cornerW + gap;
                break;
        }

        // (I1) Under the top bar: the avatar column on the left (compact: right of the minimap), the control-group row
        // right of it, the players strip in the right column (above the sandbox panel).
        int avatarN = AvatarCount(i.Hide);
        float av = P(s, AvatarSide), underTop = topH + m;
        float avX = i.Layout == HudLayout.CompactFaf && miniOn ? left + m + side + gap : left + m;
        if (avatarN > 0) r.Avatars = new Rectangle(avX, underTop, av, avatarN * av + (avatarN - 1) * gap);
        float sbW = P(s, SandboxW), colL = right - m - sbW;
        if ((i.Hide & HudHide.Groups) == 0)
        {
            float gx = avatarN > 0 ? avX + av + gap : avX, gw = MathF.Min(10 * P(s, ChipW) + 9 * P(s, 3), colL - gap - gx);
            if (gw >= P(s, ChipW)) r.Groups = new Rectangle(gx, underTop, gw, P(s, ChipH));
        }

        // Bottom row: info, orders, build slot; the enhancement slot sits above the build slot.
        float x = rowL;
        if (i.Selection)
        {
            if (infoOn) { r.Info = new Rectangle(x, rowY, infoW, H); x += infoW + gap; }
            float ow = MathF.Round(MathF.Min(MathF.Max(i.OrdersWidth, ordersMin), rowR - x));
            r.Orders = new Rectangle(x, rowY, MathF.Max(0, ow), H);
            x += r.Orders.Width + gap;
            if (rowR - x > P(s, BuildMin)) r.Build = new Rectangle(x, rowY, rowR - x, H);
            // The strip may slide left over the info / orders panels (free space above the row), but not under a
            // minimap that reaches down to it (compact layout).
            float enhL = rowL;
            if (i.Layout == HudLayout.CompactFaf && miniOn && r.Minimap.Y + r.Minimap.Height > enhTop - gap) enhL = MathF.Max(enhL, r.Minimap.X + r.Minimap.Width + gap);
            if (enhH > 0 && rowR - x > 0) { r.Enh = new Rectangle(enhL, enhTop, rowR - enhL, enhH); r.EnhX = x; }
        }

        // Sandbox panel: right column from under the perf row down to above the enhancement slot (reserved whether or
        // not anything is selected, so its height never changes with the selection) and above the corner slot when
        // that is on the right.
        float sbBottom = enhTop - gap;
        if (i.Layout == HudLayout.MinimapRight && cornerW > 0) sbBottom = MathF.Min(sbBottom, r.Minimap.Y - gap);
        // (I1) The players strip on top of that column, shortened so the sandbox panel keeps SandboxMinH below it (the
        // strip then shows the rows that fit); too short for a row: not shown.
        float sbTop = P(s, SandboxTop);
        if ((i.Hide & HudHide.Players) == 0 && i.PlayersHeight > 0)
        {
            float pw = P(s, PlayersW), py = underTop + MathF.Max(0, i.TopReserve);
            float ph = MathF.Min(i.PlayersHeight, sbBottom - P(s, SandboxMinH) - gap - py);
            if (ph >= MathF.Min(i.PlayersHeight, P(s, 40))) // the header alone (collapsed) or the header and one row at least
            {
                r.Players = new Rectangle(right - m - pw, py, pw, ph);
                sbTop = MathF.Max(sbTop, py + ph + gap);
            }
        }
        r.Sandbox = new Rectangle(right - m - sbW, sbTop, sbW, MathF.Max(0, sbBottom - sbTop));
        return r;
    }
}
