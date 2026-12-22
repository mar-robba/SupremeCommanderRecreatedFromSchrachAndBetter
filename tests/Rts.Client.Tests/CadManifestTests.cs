using System.Text.Json.Nodes;
using Rts.Client.Rendering.Cad;
using Xunit.Abstractions;

namespace Rts.Client.Tests;

/// <summary>
/// (Track C, C1) <see cref="CadManifest"/>, the hand-written <c>model.json</c> beside a CAD asset (rendering.md "CAD
/// models"): the hover tank's first manifest parses and checks against its glb and sheet; the globs, points and driver
/// strings mean what the contract says; every unknown key, bad value and dangling reference is refused.
/// </summary>
public class CadManifestTests
{
    private readonly ITestOutputHelper _out;
    public CadManifestTests(ITestOutputHelper output) => _out = output;

    private static string ManifestText => File.ReadAllText(Path.Combine(CadTestAsset.Dir, "model.json"));

    [Fact]
    public void TheHoverTankManifestChecksAgainstItsAsset()
    {
        var a = CadTestAsset.Asset; // CadAsset.Load = read + Check
        var m = a.Manifest;
        Assert.Equal(("carro_hover", "static", "nitrous"), (m.Name, m.FitBox, m.FallbackShape));
        Assert.Equal(10, m.Materials.Count);
        Assert.Equal("barrel", m.PaletteOf("canna"));
        Assert.Equal("glow_energy", m.PaletteOf("energia"));
        Assert.Null(m.PaletteOf("legno"));
        Assert.Equal(new[] { "*/sponsone" }, m.Team); // C2: the sponsons only (22 % of the visible surface)
        Assert.Equal(new[] { "torretta/brandeggio", "torretta/elevazione" }, m.Drivers.Take(2).Select(d => d.Joint)); // C2: the proxy's turret and barrels
        Assert.Equal(20, m.Drivers.Count); // C4: the launcher, the three remotes, the sensor pod, five recoils, the hatch, four sways
        Assert.Equal(new[] { 2, 1, 3, 1 }, m.Markers.Values.Select(p => p.Length));
        Assert.All(a.Glb.Pieces, p => Assert.NotNull(m.PaletteOf(p.Material)));
        var team = a.Glb.Pieces.Where(p => m.Team.Any(g => CadManifest.GlobMatch(g, p.Path))).Select(p => p.Path).ToArray();
        _out.WriteLine("team colour pieces: " + string.Join(", ", team));
        Assert.Equal(new[] { "sinistra/sponsone", "destra/sponsone" }, team);
    }

    [Theory]
    [InlineData("*/sponsone", "sinistra/sponsone", true)]
    [InlineData("*/sponsone", "a/b/sponsone", false)]
    [InlineData("*/sponsone", "sponsone", false)]
    [InlineData("**/rotaie", "torretta/cannone_sx/rotaie", true)]
    [InlineData("**/rotaie", "rotaie", true)]
    [InlineData("torretta/**", "torretta/cannone_sx/rotaie", true)]
    [InlineData("torretta/**", "torretta", true)]
    [InlineData("torretta/**", "remota_sinistra/arma", false)]
    [InlineData("torretta/cannone_*/rotaie", "torretta/cannone_dx/rotaie", true)]
    [InlineData("torretta/cannone_*/rotaie", "torretta/cannone_dx/bobine", false)]
    [InlineData("*_sinistra/**/nucleo", "remota_sinistra/arma/nucleo", true)]
    [InlineData("scafo/nucleo", "scafo/nucleo", true)]
    [InlineData("scafo/nucleo", "scafo/nucleo2", false)]
    public void GlobsMatchWholePathSegments(string glob, string path, bool match) =>
        Assert.Equal(match, CadManifest.GlobMatch(glob, path));

    [Fact]
    public void DriverStringsMeanWhatTheContractSays()
    {
        CadDriverRule R(string s) => CadManifest.Rule(s, "m.json", "drivers.x");
        var aim = R("weapon:0:yaw | scan:6:20");
        Assert.Equal(new CadDriver(CadDriverKind.WeaponYaw, 0), aim.Primary);
        Assert.Equal(new CadDriver(CadDriverKind.Scan, A: 6, B: 20), aim.Fallback);
        Assert.Equal(new CadDriver(CadDriverKind.Scan, A: 6, B: 20, C: 0.25f), R("scan:6:20:0.25").Primary);
        Assert.Equal(new CadDriver(CadDriverKind.WeaponPitch, 3), R("weapon:3:pitch|rest").Primary);
        Assert.Equal(new CadDriver(CadDriverKind.WeaponRecoil, 1, 0), R("weapon:1:recoil:0").Primary);
        Assert.Equal(new CadDriver(CadDriverKind.Hatch, A: 80), R("state:hatch").Primary);
        Assert.Equal(new CadDriver(CadDriverKind.Hatch, A: 95), R("state:hatch:95").Primary);
        Assert.Equal(new CadDriver(CadDriverKind.Sway, A: 3), R("sway:3").Primary);
        Assert.Equal(new CadDriver(CadDriverKind.Spin, A: -90), R("spin:-90").Primary);
        Assert.Equal(new CadDriver(CadDriverKind.Fixed, A: 5), R("fixed:5").Primary);
        Assert.Equal(new CadDriver(CadDriverKind.Rest), R("rest").Primary);
        Assert.Equal(new CadDriver(CadDriverKind.Clip, Clip: "brandeggio"), R("clip:brandeggio").Primary);
        Assert.Null(R("rest").Fallback);

        var top = CadManifest.Point("top:torretta/antenna_sinistra/puntale", "m.json", "p", allowLiteral: false);
        Assert.Equal(new CadPoint(CadPointKind.Top, default, 2, 1, "torretta/antenna_sinistra/puntale"), top);
        var tips = CadManifest.Point("tips:+x:torretta/cannone_sx/rotaie", "m.json", "p", allowLiteral: false);
        Assert.Equal((CadPointKind.Tips, 0, 1), (tips.Kind, tips.Axis, tips.Sign));
        var tip = CadManifest.Point("tip:-y:a/b", "m.json", "p", allowLiteral: false);
        Assert.Equal((CadPointKind.Tip, 1, -1, "a/b"), (tip.Kind, tip.Axis, tip.Sign, tip.Piece));
        var lit = CadManifest.Point("100 -20.5 3e2", "m.json", "p", allowLiteral: true);
        Assert.Equal(new System.Numerics.Vector3(100, -20.5f, 300), lit.LiteralMm);
    }

    [Theory]
    [InlineData("scan:6:20 | rest", "always applies")]
    [InlineData("weapon:0:yaw | rest | rest", "one '|' at most")]
    [InlineData("weapon:4:yaw", "weapon 0..3 expected")]
    [InlineData("weapon:0:roll", "weapon:N:yaw, weapon:N:pitch, weapon:N:recoil:B or weapon:N:raise:V expected")]
    [InlineData("weapon:0:recoil", "3..3 arguments expected")]
    [InlineData("weapon:0:recoil:x", "barrel 0..63 expected")]
    [InlineData("weapon:0:yaw:1", "2..2 arguments expected")]
    [InlineData("scan:0:10", "the period must be positive")]
    [InlineData("scan:6", "2..3 arguments expected")]
    [InlineData("sway:1,5", "is not a number")]
    [InlineData("spin", "1..1 arguments expected")]
    [InlineData("state:open", "state:hatch[:OPEN] expected")]
    [InlineData("clip:", "a clip name expected")]
    [InlineData("wobble:1", "unknown kind")]
    public void BadDriverStringsAreRefused(string driver, string message)
    {
        var e = Assert.Throws<CadFormatException>(() => CadManifest.Rule(driver, "m.json", "drivers.x"));
        _out.WriteLine(e.Message);
        Assert.Contains(message, e.Message);
        Assert.StartsWith("m.json: drivers.x: ", e.Message);
    }

    public static TheoryData<string, string> ParseRefusals => new()
    {
        { """{"format": 1, "name": "x", "fallbackShape": "n", "colour": "red"}""", "colour: unknown key" },
        { """{"format": 2, "name": "x", "fallbackShape": "n"}""", "\"format\": 1 expected" },
        { """{"name": "x", "fallbackShape": "n"}""", "\"format\": 1 expected" },
        { """{"format": 1, "fallbackShape": "n"}""", "name" },
        { """{"format": 1, "name": "x"}""", "fallbackShape" },
        { """{"format": 1, "name": "x", "name": "y", "fallbackShape": "n"}""", "manifest.name: the key appears twice" },
        { """{"format": 1, "name": "x", "fallbackShape": "n", "fitBox": "box"}""", "'box': static or all expected" },
        { """{"format": 1, "name": "x", "fallbackShape": "n", "materials": {"canna": "steel"}}""", "unknown palette entry 'steel'" },
        { """{"format": 1, "name": "x", "fallbackShape": "n", "materials": {"canna": "barrel", "canna": "hull"}}""", "materials.canna: the key appears twice" },
        { """{"format": 1, "name": "x", "fallbackShape": "n", "team": ["a/**b"]}""", "** must be a whole segment" },
        { """{"format": 1, "name": "x", "fallbackShape": "n", "team": ["/a"]}""", "is not a path glob" },
        { """{"format": 1, "name": "x", "fallbackShape": "n", "markers": {"w4": ["top:a"]}}""", "a marker key is w0..w3" },
        { """{"format": 1, "name": "x", "fallbackShape": "n", "markers": {"x0": ["top:a"]}}""", "a marker key is w0..w3" },
        { """{"format": 1, "name": "x", "fallbackShape": "n", "markers": {"w0": ["1 2 3"]}}""", "a marker is top:PIECE" },
        { """{"format": 1, "name": "x", "fallbackShape": "n", "markers": {"w0": ["tip:+x:torretta/*"]}}""", "names one piece path (no glob)" },
        { """{"format": 1, "name": "x", "fallbackShape": "n", "markers": {"w0": ["tip:x:a"]}}""", "tip:+x|-x|+y|-y|+z|-z:PIECE expected" },
        { """{"format": 1, "name": "x", "fallbackShape": "n", "markers": {"w0": []}}""", "no markers" },
        { """{"format": 1, "name": "x", "fallbackShape": "n", "effects": {"smoke": "a"}}""", "effects.smoke: unknown effect" },
        { """{"format": 1, "name": "x", "fallbackShape": "n", "clips": {"onDeath": "a"}}""", "clips.onDeath: unknown clip event" },
        { """{"format": 1, "name": "x", "fallbackShape": "n", "drivers": {"a": 5}}""", "drivers.a: a string expected" },
        { """{"format": 1, "name": "x", "fallbackShape": "n", "virtualJoints": [{"name": "v", "parent": "p", "kind": "rotazione", "pivot": "0 0 0", "axis": "0 0 1", "rest": 0, "min": -1, "max": 1, "speed": 3}]}""", "virtualJoints[0].speed: unknown key" },
        { """{"format": 1, "name": "x", "fallbackShape": "n", "virtualJoints": [{"name": "v", "parent": "p", "kind": "molla", "pivot": "0 0 0", "axis": "0 0 1", "rest": 0, "min": -1, "max": 1}]}""", "'molla': rotazione or traslazione expected" },
        { """{"format": 1, "name": "x", "fallbackShape": "n", "virtualJoints": [{"name": "v", "parent": "p", "kind": "rotazione", "pivot": "0 0 0", "axis": "0 0 0", "rest": 0, "min": -1, "max": 1}]}""", "a zero axis" },
        { """{"format": 1, "name": "x", "fallbackShape": "n", "virtualJoints": [{"name": "v", "parent": "p", "kind": "rotazione", "pivot": "0 0 0", "axis": "0 0 1", "rest": 5, "min": -1, "max": 1}]}""", "rest 5 outside" },
        { """[1, 2]""", "not a JSON object" },
        { """{"format": 1,""", "JSON" },
    };

    [Theory]
    [MemberData(nameof(ParseRefusals))]
    public void BadManifestsAreRefusedWhereTheyBreak(string json, string message)
    {
        var e = Assert.Throws<CadFormatException>(() => CadManifest.Parse(json, "m.json"));
        _out.WriteLine(e.Message);
        Assert.Contains(message, e.Message);
        Assert.StartsWith("m.json: ", e.Message);
    }

    [Fact]
    public void AValidVirtualJointParsesAndChecks()
    {
        var m = Manifest(j =>
        {
            j["virtualJoints"] = Vj("torretta/antenna_sinistra/oscillazione", "torretta/brandeggio",
                "torretta/antenna_sinistra/stilo", "torretta/antenna_sinistra/puntale");
            j["drivers"] = new JsonObject(); // the shipped ones name the shipped virtual joints
        });
        m.Check(CadTestAsset.Asset.Glb, CadTestAsset.Asset.Sheet);
        var v = Assert.Single(m.VirtualJoints);
        Assert.Equal(CadPointKind.Top, v.Pivot.Kind);
        Assert.Equal(System.Numerics.Vector3.UnitX, v.Axis);
        Assert.Equal(2, v.Pieces.Length);
    }

    public static TheoryData<string, string> CheckRefusals => new()
    {
        { "nocanna", "no palette entry for the material 'canna'" },
        { "unusedslot", "materials.legno: neither a material of the pieces nor a slot of the CAD library" },
        { "teamnothing", "team: 'torretta/cofano' matches no piece" },
        { "effectnothing", "effects.lights: '**/fanale' matches no piece" },
        { "markerpiece", "markers.w0: no piece 'torretta/cannone_sx/canna'" },
        { "vjtaken", "a joint of that name already exists" },
        { "vjparent", "unknown parent joint 'torretta/antenna'" },
        { "vjpivot", "pivot: no piece 'torretta/antenna_sinistra/cima'" },
        { "vjnothing", "pieces: 'torretta/antenna_destra/stilo_*' matches no piece" },
        { "vjmotion", "piece 'torretta/antenna_sinistra/stilo' sits on 'torretta/brandeggio', which the parent 'remota_sinistra/brandeggio' does not descend from" },
        { "driverjoint", "drivers.torretta/cannone: unknown joint" },
        { "driverclip", "drivers.torretta/brandeggio: unknown clip 'danza'" },
        { "clipevent", "clips.onBuilt: unknown clip 'apertura'" },
    };

    [Theory]
    [MemberData(nameof(CheckRefusals))]
    public void ReferencesTheAssetCannotBackAreRefused(string kind, string message)
    {
        var m = Manifest(j =>
        {
            switch (kind)
            {
                case "nocanna": j["materials"]!.AsObject().Remove("canna"); break;
                case "unusedslot": j["materials"]!["legno"] = "hull"; break;
                case "teamnothing": j["team"]!.AsArray().Add("torretta/cofano"); break;
                case "effectnothing": j["effects"] = new JsonObject { ["lights"] = "**/fanale" }; break;
                case "markerpiece": j["markers"] = new JsonObject { ["w0"] = new JsonArray("tips:+x:torretta/cannone_sx/canna") }; break;
                case "vjtaken": j["virtualJoints"] = Vj("torretta/brandeggio", "torretta/brandeggio", "torretta/antenna_sinistra/stilo"); break;
                case "vjparent": j["virtualJoints"] = Vj("v", "torretta/antenna", "torretta/antenna_sinistra/stilo"); break;
                case "vjpivot": j["virtualJoints"] = VjAt("v", "torretta/brandeggio", "torretta/antenna_sinistra/stilo", "top:torretta/antenna_sinistra/cima"); break;
                case "vjnothing": j["virtualJoints"] = Vj("v", "torretta/brandeggio", "torretta/antenna_destra/stilo_*"); break;
                case "vjmotion": j["virtualJoints"] = Vj("v", "remota_sinistra/brandeggio", "torretta/antenna_sinistra/stilo"); break;
                case "driverjoint": j["drivers"] = new JsonObject { ["torretta/cannone"] = "rest" }; break;
                case "driverclip": j["drivers"] = new JsonObject { ["torretta/brandeggio"] = "weapon:0:yaw | clip:danza" }; break;
                case "clipevent": j["clips"] = new JsonObject { ["onBuilt"] = "apertura" }; break;
                default: throw new ArgumentException(kind);
            }
        });
        var e = Assert.Throws<CadFormatException>(() => m.Check(CadTestAsset.Asset.Glb, CadTestAsset.Asset.Sheet));
        _out.WriteLine(e.Message);
        Assert.Contains(message, e.Message);
        Assert.StartsWith("model.json: ", e.Message);
    }

    [Fact]
    public void AVirtualJointMayHangBelowAnotherOneDeclaredEarlier()
    {
        var m = Manifest(j =>
        {
            var list = Vj("molla", "torretta/brandeggio", "torretta/antenna_sinistra/stilo", "torretta/antenna_sinistra/puntale");
            list.Add(Vj("cima", "molla", "torretta/antenna_sinistra/puntale")[0]!.DeepClone());
            j["virtualJoints"] = list;
            j["drivers"] = new JsonObject();
        });
        m.Check(CadTestAsset.Asset.Glb, CadTestAsset.Asset.Sheet);
        Assert.Equal(new[] { "molla", "cima" }, m.VirtualJoints.Select(v => v.Name).ToArray());

        // the reverse order names a parent not declared yet
        var bad = Manifest(j =>
        {
            var list = Vj("cima", "molla", "torretta/antenna_sinistra/puntale");
            list.Add(Vj("molla", "torretta/brandeggio", "torretta/antenna_sinistra/stilo")[0]!.DeepClone());
            j["virtualJoints"] = list;
        });
        var e = Assert.Throws<CadFormatException>(() => bad.Check(CadTestAsset.Asset.Glb, CadTestAsset.Asset.Sheet));
        Assert.Contains("unknown parent joint 'molla'", e.Message);
    }

    private static CadManifest Manifest(Action<JsonObject> edit)
    {
        var j = JsonNode.Parse(ManifestText)!.AsObject();
        edit(j);
        return CadManifest.Parse(j.ToJsonString(), "model.json");
    }

    private static JsonArray Vj(string name, string parent, params string[] pieces) => VjAt(name, parent, pieces, "top:torretta/antenna_sinistra/molla");

    private static JsonArray VjAt(string name, string parent, string piece, string pivot) => VjAt(name, parent, [piece], pivot);

    private static JsonArray VjAt(string name, string parent, string[] pieces, string pivot) => new(new JsonObject
    {
        ["name"] = name, ["parent"] = parent, ["kind"] = "rotazione", ["pivot"] = pivot, ["axis"] = "1 0 0",
        ["rest"] = 0, ["min"] = -15, ["max"] = 15, ["pieces"] = new JsonArray(pieces.Select(p => (JsonNode?)p).ToArray()),
    });
}
