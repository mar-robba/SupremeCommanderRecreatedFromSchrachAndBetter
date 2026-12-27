using System.Globalization;
using System.Text.Json;
using Rts.Platform;

namespace Rts.Client.UI;

/// <summary>(I5) Shape family of the procedural panel frame (<see cref="Ui.Panel"/>).</summary>
public enum FrameStyle
{
    /// <summary>Small chamfers top-right / bottom-left, L-shaped steel brackets on the square corners (UEF, the default).</summary>
    Bracket = 0,
    /// <summary>Large chamfers top-left / bottom-right, slanted teeth and a filled corner wedge (Cybran).</summary>
    Angular = 1,
}

/// <summary>
/// (I5) Colours and corner ornaments of the interface frames for the local player's faction. The values come from the
/// optional <c>"Skin"</c> object of <c>data/factions/&lt;id&gt;.json</c> (never from a faction id in code, hard rule 10);
/// a missing object or field keeps <see cref="Default"/>, which is the pre-I5 look. <see cref="Parse"/> is pure
/// (<c>UiSkinTests</c>); <see cref="Use"/> reads the file once per faction and sets <see cref="Current"/>, which
/// <see cref="Ui"/>'s panel colours read.
/// </summary>
public sealed record UiSkin
{
    public Colour Panel { get; init; } = new(16, 22, 30, 232);
    public Colour PanelLight { get; init; } = new(28, 37, 49, 240);
    public Colour Border { get; init; } = new(78, 98, 120, 255);
    /// <summary>Corner ornaments, chamfer edges and the header strip.</summary>
    public Colour Edge { get; init; } = new(140, 170, 200, 255);
    public Colour Accent { get; init; } = new(110, 180, 245, 255);
    /// <summary>Inner glow and bevel highlight.</summary>
    public Colour Glow { get; init; } = new(150, 180, 210, 255);
    /// <summary>Base colour of untinted buttons.</summary>
    public Colour Button { get; init; } = new(44, 58, 76, 255);
    /// <summary>Tint of primary / "on" buttons and of the selected tab.</summary>
    public Colour Primary { get; init; } = new(38, 88, 146, 255);
    public FrameStyle Style { get; init; } = FrameStyle.Bracket;
    /// <summary>Chamfer size of the notched corners, base pixels (× <see cref="Ui.S"/>).</summary>
    public float Notch { get; init; } = 6;

    public static readonly UiSkin Default = new();

    /// <summary>The skin every panel draws with (UI thread only).</summary>
    public static UiSkin Current { get; private set; } = Default;

    /// <summary>Faction whose skin is <see cref="Current"/> ("" = <see cref="Default"/>).</summary>
    public static string CurrentFaction { get; private set; } = "";

    private static readonly Dictionary<string, UiSkin> _cache = new();

    /// <summary>Sets <see cref="Current"/> to the skin of a faction id from the game data (army / slot faction);
    /// null, "random" or an unknown id = <see cref="Default"/>.</summary>
    public static void Use(string? factionId)
    {
        string id = (factionId ?? "").Trim().ToLowerInvariant();
        if (id == CurrentFaction) return;
        CurrentFaction = id;
        if (!_cache.TryGetValue(id, out var skin))
        {
            skin = Default;
            if (id.Length > 0 && id.All(ch => char.IsAsciiLetterOrDigit(ch) || ch == '_' || ch == '-'))
                try
                {
                    string path = Path.Combine(Rts.Sim.Data.DataPaths.FindDataRoot(), "factions", id + ".json");
                    if (File.Exists(path)) skin = FromFactionJson(File.ReadAllText(path));
                }
                catch (Exception e)
                {
                    Console.Error.WriteLine($"WARNING: UI skin of faction '{id}': {e.Message}");
                }
            _cache[id] = skin;
        }
        Current = skin;
    }

    /// <summary>The skin of a whole faction file (its "Skin" object; none = <see cref="Default"/>).</summary>
    public static UiSkin FromFactionJson(string json)
    {
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        return doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("Skin", out var s) ? Parse(s) : Default;
    }

    /// <summary>A "Skin" object: colours as "#RRGGBB" or "#RRGGBBAA", "Style": "bracket" | "angular", "Notch": base px.
    /// Missing or malformed fields keep the default.</summary>
    public static UiSkin Parse(JsonElement s)
    {
        var d = Default;
        if (s.ValueKind != JsonValueKind.Object) return d;
        Colour C(string name, Colour def) => s.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String && TryHex(v.GetString(), out var c) ? c : def;
        var style = d.Style;
        if (s.TryGetProperty("Style", out var st) && st.ValueKind == JsonValueKind.String
            && Enum.TryParse<FrameStyle>(st.GetString(), ignoreCase: true, out var fs) && Enum.IsDefined(fs)) style = fs;
        float notch = d.Notch;
        if (s.TryGetProperty("Notch", out var n) && n.ValueKind == JsonValueKind.Number) notch = Math.Clamp(n.GetSingle(), 0f, 16f);
        return new UiSkin
        {
            Panel = C("Panel", d.Panel), PanelLight = C("PanelLight", d.PanelLight), Border = C("Border", d.Border),
            Edge = C("Edge", d.Edge), Accent = C("Accent", d.Accent), Glow = C("Glow", d.Glow), Button = C("Button", d.Button),
            Primary = C("Primary", d.Primary),
            Style = style, Notch = notch,
        };
    }

    /// <summary>"#RRGGBB" (alpha 255) or "#RRGGBBAA".</summary>
    public static bool TryHex(string? hex, out Colour c)
    {
        c = default;
        if (hex == null || hex.Length is not (7 or 9) || hex[0] != '#'
            || !uint.TryParse(hex.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint v)) return false;
        if (hex.Length == 7) v = (v << 8) | 0xFF;
        c = new Colour((byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v);
        return true;
    }

    /// <summary>Chamfer of each corner (top-left, top-right, bottom-right, bottom-left) as a fraction of
    /// <see cref="Notch"/>: the shape of the frame family.</summary>
    public static (float Tl, float Tr, float Br, float Bl) Corners(FrameStyle style) => style switch
    {
        FrameStyle.Angular => (1f, 0f, 1f, 0f),
        _ => (0f, 1f, 0f, 1f),
    };
}
