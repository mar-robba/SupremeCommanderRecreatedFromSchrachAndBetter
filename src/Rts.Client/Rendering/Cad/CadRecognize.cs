using System.Numerics;
using System.Text;
using System.Text.Json;
using Rts.Sim.World;

namespace Rts.Client.Rendering.Cad;

/// <summary>(Track C, G2) The mechanical role recognized for a CAD joint (or a proposed virtual joint).</summary>
public enum CadJointRole
{
    Unknown,
    TurretYaw,
    RemoteYaw,
    GunPitch,
    MissilePitch,
    Recoil,
    BarrelSpin,
    SensorYaw,
    Hatch,
    AntennaSway,
    MountYaw,
    TorsoYaw,
    HeadYaw,
    ArmPitch,
    ArmElbow,
    LegCoxa,
    LegFemur,
    LegKnee,
    LegAnkle,
    SpineYaw,
    SpinePitch,
    Wheel,
    Steering,
    Suspension,
    GimbalYaw,
    GimbalPitch,
}

/// <summary>Confidence band for a recognition decision.</summary>
public enum CadConfidence { Low, Medium, High }

/// <summary>One recognized joint (sheet or proposed virtual) with its score, confidence band, reason, and draft driver.</summary>
public sealed record CadJointDecision(
    string Joint,
    bool Virtual,
    CadJointRole Role,
    float Score,
    CadConfidence Confidence,
    string Reason,
    string? Driver,
    string? Note);

/// <summary>One draft manifest section line (marker, team glob, effect glob, fitBox) with its reason and confidence.</summary>
public sealed record CadSectionDecision(
    string Section,
    string Key,
    string Value,
    float Score,
    CadConfidence Confidence,
    string Reason);

/// <summary>The full output of <see cref="CadRecognize.Analyze"/>: a valid draft <see cref="CadManifest"/> plus explanations.</summary>
public sealed class CadRecognitionResult
{
    public string Name = "";
    public CadManifest Manifest = new();
    public CadJointDecision[] Joints = [];
    public CadSectionDecision[] Sections = [];
    public string[] Notes = [];
    public string DraftJson = "";

    public CadJointDecision? Joint(string name) => Joints.FirstOrDefault(j => j.Joint == name);

    /// <summary>Human-readable TSV/text report with role, confidence, score, reason, driver and notes per line.</summary>
    public string FormatReport()
    {
        var sb = new StringBuilder();
        sb.AppendLine($"# G2 recognition report: {Name}");
        sb.AppendLine($"# fitBox={Manifest.FitBox}  joints={Joints.Count(j => !j.Virtual)}  virtual={Joints.Count(j => j.Virtual)}  drivers={Manifest.Drivers.Count}  markers={Manifest.Markers.Count}");
        var byRole = Joints.GroupBy(j => j.Role).OrderBy(g => g.Key.ToString(), StringComparer.Ordinal)
            .Select(g => $"{g.Key}={g.Count()}");
        sb.AppendLine($"# roles: {string.Join(", ", byRole)}");
        sb.AppendLine("kind\tjoint\trole\tconfidence\tscore\tdriver\treason\tnote");
        foreach (var j in Joints)
        {
            sb.Append(j.Virtual ? "virtual" : "joint").Append('\t')
              .Append(j.Joint).Append('\t')
              .Append(j.Role).Append('\t')
              .Append(j.Confidence.ToString().ToLowerInvariant()).Append('\t')
              .Append(FormattableString.Invariant($"{j.Score:0.00}")).Append('\t')
              .Append(j.Driver ?? "-").Append('\t')
              .Append(j.Reason).Append('\t')
              .Append(j.Note ?? "-").AppendLine();
        }
        if (Sections.Length > 0)
        {
            sb.AppendLine();
            sb.AppendLine("section\tkey\tvalue\tconfidence\tscore\treason");
            foreach (var s in Sections)
            {
                sb.Append(s.Section).Append('\t')
                  .Append(s.Key).Append('\t')
                  .Append(s.Value).Append('\t')
                  .Append(s.Confidence.ToString().ToLowerInvariant()).Append('\t')
                  .Append(FormattableString.Invariant($"{s.Score:0.00}")).Append('\t')
                  .Append(s.Reason).AppendLine();
            }
        }
        if (Notes.Length > 0)
        {
            sb.AppendLine();
            sb.AppendLine("# notes:");
            foreach (var n in Notes) sb.Append("# - ").AppendLine(n);
        }
        return sb.ToString();
    }
}

/// <summary>Difference summary between a drafted manifest and a hand-written answer key.</summary>
public sealed class CadComparison
{
    public int ExpectedDrivers, MatchedDriversExact, MatchedDriverKinds, MissingDrivers, ExtraDrivers;
    public int ExpectedVirtual, MatchedVirtual;
    public int ExpectedMarkerWeapons, MatchedMarkerWeapons;
    public int ExpectedEffects, MatchedEffects;
    public int ExpectedTeam, MatchedTeam;
    public List<string> Differences = new();
}

/// <summary>
/// (Track C, G2) General automatic joint-role recognition and <c>model.json</c> drafting from kinematic tree, axes,
/// limits, rest poses, piece geometry, materials and path tokens (rendering.md "CAD models"). No model names are
/// hard-coded: geometry and kinematics lead, materials confirm, name tokens (Italian/English) disambiguate and are
/// always cited in the line's reason and confidence. Outputs only valid <see cref="CadManifest"/> entries (verified
/// with <see cref="CadManifest.Parse"/> and <see cref="CadManifest.Check"/>); roles whose drivers wait for G3 (legs,
/// spine) or G4 (tracks, wheels, steering, suspension) are reported with notes and left undriven. Pure, headless,
/// deterministic.
/// </summary>
public static partial class CadRecognize
{
    private const float Rad = MathF.PI / 180f;

    private static readonly string[] BarrelTokens = ["canna", "canne", "cannone", "rotaie", "tubo", "barrel", "gun", "arma", "weapon", "freno"];
    private static readonly string[] NamedBarrelTokens = ["canna", "canne", "cannone", "barrel", "barrels"];
    private static readonly string[] RecoilTokens = ["rinculo", "recoil", "slide"];
    private static readonly string[] TurretTokens = ["torretta", "turret", "brandeggio", "yaw", "ralla"];
    private static readonly string[] RemoteTokens = ["remota", "remoto", "remote", "rws", "pd"];
    private static readonly string[] MissileTokens = ["lanciamissili", "missili", "missile", "razzi", "rocket", "launcher", "pod"];
    private static readonly string[] SensorTokens = ["sensore", "sensor", "ottica", "optic", "radar", "visore", "camera", "lenti", "lens"];
    private static readonly string[] HatchTokens = ["botola", "hatch", "cerniera", "hinge", "coperchio", "lid", "portello", "door"];
    private static readonly string[] SpringTokens = ["molla", "spring"];
    private static readonly string[] WhipTokens = ["stilo", "whip", "puntale", "antenna", "colletto", "giunti", "tip"];
    private static readonly string[] AntennaBaseTokens = ["piastra", "plate", "bulloni", "bolt", "zoccolo", "base", "anima", "core", "molla", "spring"];
    private static readonly string[] HeadTokens = ["testa", "head", "casco", "helmet", "visiera", "visor", "collo", "neck"];
    private static readonly string[] ArmTokens = ["braccio", "arm", "spalla", "shoulder", "avambraccio", "forearm"];
    private static readonly string[] ElbowTokens = ["gomito", "elbow"];
    private static readonly string[] TorsoTokens = ["busto", "torso", "torace", "chest", "imbardata", "waist", "vita"];
    private static readonly string[] LegCoxaTokens = ["coxa", "hip", "anca"];
    private static readonly string[] LegFemurTokens = ["femore", "femur", "thigh", "coscia"];
    private static readonly string[] LegKneeTokens = ["ginocchio", "knee", "tibia", "shin"];
    private static readonly string[] LegAnkleTokens = ["caviglia", "ankle", "piede", "foot", "artiglio", "claw"];
    private static readonly string[] LegGroupTokens = ["zampa", "leg", "gamba"];
    private static readonly string[] SpineTokens = ["spina", "spine", "vertebra", "torso_seg"];
    private static readonly string[] WheelTokens = ["ruota", "rullo", "wheel", "roller", "sprocket", "idler", "motrice", "tendicingolo"];
    private static readonly string[] SteerTokens = ["sterzo", "steer"];
    private static readonly string[] SuspTokens = ["beccheggio", "sospensione", "suspension", "bogie", "carrello"];
    private static readonly string[] GimbalTokens = ["cardan", "gimbal", "giunto", "anello", "ring"];
    private static readonly string[] ThrusterTokens = ["propulsore", "thruster", "emettitore", "emitter", "exhaust", "ugello", "nozzle", "jet"];
    private static readonly string[] LightTokens = ["faro", "headlight", "lenti", "light", "lamp"];
    private static readonly string[] TeamTokens = ["sponsone", "sponson", "fiancata", "side_armor", "side"];

    private sealed class PieceFacts
    {
        public GlbPiece Piece = null!;
        public string Path => Piece.Path;
        public string[] Tokens = [];
        public Vector3 MinMm, MaxMm, CenterMm, ExtMm;
        public bool IsBarrel;
        public float LongMm => MathF.Max(ExtMm.X, MathF.Max(ExtMm.Y, ExtMm.Z));
    }

    private sealed class JointFacts
    {
        public int Index;
        public CadJoint Joint = null!;
        public List<int> Children = new();
        public List<int> Subtree = new();
        public List<PieceFacts> OwnPieces = new();
        public List<PieceFacts> SubtreePieces = new();
        public string[] NameTokens = [];
        public string[] OwnPieceTokens = [];
        public string[] SubtreePieceTokens = [];
        public bool OwnHasBarrel, SubHasBarrel;
        public bool OwnHasSensor, SubHasSensor;
        public bool OwnHasEnergy, OwnHasLight;
        public bool OwnHasMissileToken, SubHasMissileToken;
        public bool HasBeltAttached;
        public bool IsVertical, IsHorizontal, IsDiagonal;
        public float Span => Joint.Max - Joint.Min;
        public bool Wraps => Span >= 359f;
        public bool ContinuousSpin => Span >= 719f;
        public float SubBarrelLengthMm;
        public Vector3 OwnMinMm, OwnMaxMm;
        public CadJointRole Role = CadJointRole.Unknown;
        public float Score;
        public string Reason = "";
        public string? Note;
    }

    /// <summary>(Track C, G3) Lightweight classification of all sheet joints (no draft JSON or manifest validation),
    /// returning each joint's name, recognized role and confidence score in sheet order.</summary>
    public static (string Joint, CadJointRole Role, float Score)[] ClassifyRoles(GlbModel glb, KinematicSheet sheet)
    {
        var pieces = BuildPieceFacts(glb);
        var facts = BuildJointFacts(sheet, pieces);
        ClassifyAll(facts, sheet);
        var outArr = new (string, CadJointRole, float)[facts.Length];
        for (int i = 0; i < facts.Length; i++) outArr[i] = (facts[i].Joint.Name, facts[i].Role, facts[i].Score);
        return outArr;
    }

    private static void ClassifyAll(JointFacts[] facts, KinematicSheet sheet)
    {
        ClassifyPrismatic(facts);
        ClassifyWheelsAndBelts(facts, sheet);
        ClassifyBarrelSpins(facts);
        ClassifyLegChains(facts);
        ClassifySpineChains(facts);
        ClassifyTorsoHeadArms(facts);
        ClassifyWeaponAndUtilityMounts(facts);
        ClassifyGimbals(facts);
        ClassifyRemainingMounts(facts);
    }

    /// <summary>Analyzes <paramref name="name"/>'s glb and kinematic sheet and returns a verified draft manifest and report.</summary>
    public static CadRecognitionResult Analyze(string name, GlbModel glb, KinematicSheet sheet, string fallbackShape = "tank")
    {
        var pieces = BuildPieceFacts(glb);
        var facts = BuildJointFacts(sheet, pieces);
        var notes = new List<string>();

        ClassifyAll(facts, sheet);

        // Assign weapon slots and draft drivers, virtual joints and markers.
        var manifest = CadManifest.Default(name, glb, sheet, out var unknownMats);
        manifest.FallbackShape = string.IsNullOrWhiteSpace(fallbackShape) ? "tank" : fallbackShape;
        manifest.FitBox = pieces.Any(p => !sheet.PieceJoint.ContainsKey(p.Piece.Index)) ? "static" : "all";
        var sections = new List<CadSectionDecision>
        {
            new("fitBox", "fitBox", manifest.FitBox, 0.90f, CadConfidence.High,
                manifest.FitBox == "static" ? "model has static hull pieces outside all joints" : "all pieces belong to joints"),
        };
        if (unknownMats.Length > 0)
            notes.Add($"unknown materials mapped to '{CadManifest.NeutralPalette}': {string.Join(", ", unknownMats)}");

        var virtualJoints = new List<CadVirtualJoint>();
        var virtualDecisions = new List<CadJointDecision>();
        var driverMap = new Dictionary<string, string>(StringComparer.Ordinal);
        var driverOrder = new List<string>();
        void SetDriver(string joint, string rule)
        {
            if (!driverMap.ContainsKey(joint)) driverOrder.Add(joint);
            driverMap[joint] = rule;
        }

        // Group weapons cleanly into w0..w3 (UnitStore.MaxWeapons = 4).
        var turretYaws = facts.Where(f => f.Role == CadJointRole.TurretYaw).OrderByDescending(PrimaryScore).ThenBy(f => f.Index).ToList();
        var remoteYaws = facts.Where(f => f.Role == CadJointRole.RemoteYaw).OrderBy(f => f.Index).ToList();
        var sensorYaws = facts.Where(f => f.Role == CadJointRole.SensorYaw).OrderBy(f => f.Index).ToList();
        var missilePitches = facts.Where(f => f.Role == CadJointRole.MissilePitch).OrderBy(f => f.Index).ToList();
        var barrelSpins = facts.Where(f => f.Role == CadJointRole.BarrelSpin).OrderBy(f => f.Index).ToList();
        var hatches = facts.Where(f => f.Role == CadJointRole.Hatch).OrderBy(f => f.Index).ToList();

        // Check static roof launchers sitting on a turret next to a sensor pod.
        var staticMissileGroups = FindStaticMissilePieces(glb, sheet);

        var nextSlot = 0;
        var assignedTurrets = new List<(JointFacts Yaw, int Weapon)>();
        var assignedBarrels = new Dictionary<int, List<string>>(); // weapon -> barrel marker strings

        void AddMarker(int weapon, string marker, string reason, float score)
        {
            if (!assignedBarrels.TryGetValue(weapon, out var list)) assignedBarrels[weapon] = list = new();
            if (list.Contains(marker, StringComparer.Ordinal)) return;
            list.Add(marker);
            sections.Add(new("markers", $"w{weapon}", marker, score, Band(score), reason));
        }

        // Helper: find direct/subtree joints of a role under a root yaw joint.
        List<JointFacts> Under(JointFacts root, CadJointRole role) =>
            root.Subtree.Where(i => i != root.Index && facts[i].Role == role).Select(i => facts[i]).ToList();

        // Helper: add recoil drivers (sheet or virtual) for a GunPitch joint on a given weapon slot.
        int AddGunRecoils(JointFacts pitch, int weapon, int barrelOffset, string whyPrefix)
        {
            var sheetRecoils = pitch.Children.Select(i => facts[i]).Where(f => f.Role == CadJointRole.Recoil).OrderBy(f => f.Index).ToList();
            if (sheetRecoils.Count > 0)
            {
                int b = barrelOffset;
                foreach (var r in sheetRecoils)
                {
                    SetDriver(r.Joint.Name, $"weapon:{weapon}:recoil:{b}");
                    // barrels that spin are a joint of their own below the slide: then the first of them is the mouth
                    var barrels = r.OwnPieces.Where(p => p.IsBarrel).OrderBy(p => p.Piece.Index).ToList();
                    if (barrels.Count == 0)
                        barrels = r.Subtree.Where(i => i != r.Index).SelectMany(i => facts[i].OwnPieces).Where(p => p.IsBarrel).OrderBy(p => p.Piece.Index).Take(1).ToList();
                    foreach (var bp in barrels)
                        AddMarker(weapon, $"tip:+x:{bp.Piece.Path}", $"{whyPrefix} barrel on sheet recoil '{r.Joint.Name}'", 0.92f);
                    b++;
                }
                return b - barrelOffset;
            }

            // No sheet recoil joint: group pieces under this pitch joint by weapon prefix containing a 'canna' piece.
            var barrelGroups = GroupVirtualRecoilPieces(pitch);
            int added = 0;
            foreach (var group in barrelGroups)
            {
                string vName = $"{group.Prefix}/rinculo";
                if (facts.Any(f => f.Joint.Name == vName) || virtualJoints.Any(v => v.Name == vName)) continue;
                float restRad = pitch.Joint.Rest * Rad;
                // Pitch axis ~ -Y tilts +X toward +Z; barrel rest direction is (cos rest, 0, sin rest).
                float signY = pitch.Joint.Axis.Y < 0 ? 1f : -1f;
                var axis = Vector3.Normalize(new Vector3(-MathF.Cos(restRad), 0f, -signY * MathF.Sin(restRad)));
                // Also respect yaw rest if a turret is turned (e.g. centipiede_eroe curved spine).
                float travel = ComputeRecoilTravelMm(group.BarrelLengthMm);
                string glob = group.Prefix + "/*";
                virtualJoints.Add(new CadVirtualJoint
                {
                    Name = vName,
                    Parent = pitch.Joint.Name,
                    Kind = CadJointKind.Translation,
                    Pivot = new CadPoint(CadPointKind.Literal, Vector3.Zero, 0, 0, ""),
                    Axis = axis,
                    Rest = 0,
                    Min = 0,
                    Max = travel,
                    Pieces = [glob],
                });
                string drv = $"weapon:{weapon}:recoil:{barrelOffset + added}";
                SetDriver(vName, drv);
                string axisStr = FormattableString.Invariant($"({axis.X:0.###},{axis.Y:0.###},{axis.Z:0.###})");
                string reason = FormattableString.Invariant($"{whyPrefix} GunPitch '{pitch.Joint.Name}' has barrel group '{group.Prefix}' ({group.BarrelLengthMm:0} mm) with no prismatic recoil child; axis from rest={pitch.Joint.Rest:0.#}° {axisStr}, travel={travel:0} mm");
                virtualDecisions.Add(new CadJointDecision(vName, true, CadJointRole.Recoil, 0.85f, CadConfidence.High, reason, drv, null));
                AddMarker(weapon, $"tip:+x:{group.BarrelPiece.Path}", $"{whyPrefix} barrel '{group.BarrelPiece.Path}' (canna)", 0.90f);
                added++;
            }
            if (added == 0)
                foreach (var bp in pitch.OwnPieces.Where(p => p.IsBarrel).OrderBy(p => p.Piece.Index))
                    AddMarker(weapon, $"tip:+x:{bp.Piece.Path}", $"{whyPrefix} barrel piece '{bp.Piece.Path}'", 0.80f);
            return added;
        }

        // Slot w0: primary turret(s) (or standalone barrel spin like minigun).
        int primaryWeapon = -1;
        if (turretYaws.Count > 0)
        {
            primaryWeapon = nextSlot++;
            var primary = turretYaws[0];
            SetDriver(primary.Joint.Name, $"weapon:{primaryWeapon}:yaw");
            assignedTurrets.Add((primary, primaryWeapon));
            int barrelCursor = 0;
            foreach (var gp in Under(primary, CadJointRole.GunPitch).Where(g => !IsUnderAnother(g, remoteYaws, facts)))
            {
                SetDriver(gp.Joint.Name, $"weapon:{primaryWeapon}:pitch");
                barrelCursor += AddGunRecoils(gp, primaryWeapon, barrelCursor, "primary turret");
            }
            if (turretYaws.Count > 1)
            {
                // Repeated turrets (e.g. centipiede / centipiede_eroe) share w0 or are listed clearly in notes.
                notes.Add($"{turretYaws.Count - 1} additional primary-class turret(s) share weapon slot w{primaryWeapon} ({string.Join(", ", turretYaws.Skip(1).Select(t => t.Joint.Name))}); multi-turret slot allocation stays for user review");
                foreach (var extra in turretYaws.Skip(1))
                {
                    SetDriver(extra.Joint.Name, $"weapon:{primaryWeapon}:yaw");
                    foreach (var gp in Under(extra, CadJointRole.GunPitch).Where(g => !IsUnderAnother(g, remoteYaws, facts)))
                    {
                        SetDriver(gp.Joint.Name, $"weapon:{primaryWeapon}:pitch");
                        barrelCursor += AddGunRecoils(gp, primaryWeapon, barrelCursor, "extra turret");
                    }
                }
            }
        }
        else if (barrelSpins.Count > 0)
        {
            primaryWeapon = nextSlot++;
            foreach (var bs in barrelSpins)
            {
                SetDriver(bs.Joint.Name, "spin:720");
                var bp = bs.OwnPieces.FirstOrDefault(p => p.IsBarrel);
                if (bp != null) AddMarker(primaryWeapon, $"tip:+x:{bp.Piece.Path}", $"spinning barrel piece '{bp.Piece.Path}' (canna)", 0.85f);
            }
        }

        // Slot w1: missile pod(s)
        var activeMissiles = missilePitches.ToList();
        if (activeMissiles.Count > 0 && nextSlot < UnitStore.MaxWeapons)
        {
            int mw = nextSlot++;
            foreach (var mp in activeMissiles)
            {
                float raise = Math.Clamp(20f, mp.Joint.Min, mp.Joint.Max);
                SetDriver(mp.Joint.Name, FormattableString.Invariant($"weapon:{mw}:raise:{raise:0.#} | rest"));
                var mPiece = FindMissileClusterPiece(mp.OwnPieces);
                if (mPiece != null) AddMarker(mw, $"tips:+x:{mPiece.Piece.Path}", $"missile cluster piece '{mPiece.Piece.Path}' on '{mp.Joint.Name}'", 0.86f);
                else
                    foreach (var rail in mp.Children.Select(i => facts[i]).Where(c => c.Joint.Kind == CadJointKind.Translation && c.OwnHasMissileToken))
                    {
                        var body = rail.OwnPieces.OrderByDescending(p => p.LongMm).ThenBy(p => p.Piece.Index).FirstOrDefault();
                        if (body != null) AddMarker(mw, $"tip:+x:{body.Piece.Path}", $"missile '{body.Piece.Path}' on launch rail '{rail.Joint.Name}'", 0.80f);
                    }
            }
        }

        // Slot w2: remote gun mounts
        if (remoteYaws.Count > 0 && nextSlot < UnitStore.MaxWeapons)
        {
            int rw = nextSlot++;
            int bCursor = 0;
            for (int ri = 0; ri < remoteYaws.Count; ri++)
            {
                var rem = remoteYaws[ri];
                bool onTurret = rem.Joint.ParentIndex >= 0 && facts[rem.Joint.ParentIndex].Role == CadJointRole.TurretYaw;
                float amp = onTurret ? 50f : 70f;
                float phase = remoteYaws.Count == 1 ? 0f : MathF.Round((float)ri / remoteYaws.Count * 100f) / 100f;
                string phaseStr = phase == 0f ? "0" : FormattableString.Invariant($"{phase:0.##}");
                SetDriver(rem.Joint.Name, FormattableString.Invariant($"weapon:{rw}:yaw | scan:9:{amp:0}:{phaseStr}"));
                foreach (var gp in Under(rem, CadJointRole.GunPitch))
                {
                    SetDriver(gp.Joint.Name, $"weapon:{rw}:pitch | rest");
                    bCursor += AddGunRecoils(gp, rw, bCursor, "remote mount");
                }
            }
        }

        // Slot w3 (or next free): sensor pod + any static roof missile launcher beside it
        if (sensorYaws.Count > 0)
        {
            int sw = nextSlot < UnitStore.MaxWeapons ? nextSlot++ : -1;
            foreach (var sy in sensorYaws)
            {
                if (sw >= 0) SetDriver(sy.Joint.Name, $"weapon:{sw}:yaw | scan:7:60");
                else SetDriver(sy.Joint.Name, "scan:7:60");
            }
            if (sw >= 0 && staticMissileGroups.Count > 0)
            {
                foreach (var sm in staticMissileGroups)
                    AddMarker(sw, $"tips:+x:{sm.Path}", $"static missile cluster '{sm.Path}' mounted beside sensor", 0.72f);
            }
        }
        else if (staticMissileGroups.Count > 0 && nextSlot < UnitStore.MaxWeapons)
        {
            int sw = nextSlot++;
            foreach (var sm in staticMissileGroups)
                AddMarker(sw, $"tips:+x:{sm.Path}", $"static missile cluster '{sm.Path}'", 0.70f);
        }

        // Barrel spins on armed humanoid arms (when turrets weren't absent)
        if (turretYaws.Count > 0 || barrelSpins.Count > 0)
        {
            foreach (var bs in barrelSpins)
                if (!driverMap.ContainsKey(bs.Joint.Name)) SetDriver(bs.Joint.Name, "spin:720");
        }

        // Hatches
        foreach (var h in hatches)
        {
            float open = MathF.Min(80f, h.Joint.Max);
            SetDriver(h.Joint.Name, FormattableString.Invariant($"state:hatch:{open:0.#}"));
        }

        // Virtual antenna sway joints (static or attached to a yaw turret)
        foreach (var ant in FindAntennaGroups(pieces, sheet))
        {
            string baseX = $"{ant.Prefix}/oscilla_x";
            string baseY = $"{ant.Prefix}/oscilla_y";
            if (facts.Any(f => f.Joint.Name == baseX || f.Joint.Name == baseY) || virtualJoints.Any(v => v.Name == baseX || v.Name == baseY))
                continue;
            string pivot = $"top:{ant.SpringPiece.Path}";
            virtualJoints.Add(new CadVirtualJoint
            {
                Name = baseX, Parent = ant.ParentJoint, Kind = CadJointKind.Rotation,
                Pivot = CadManifest.Point(pivot, name, "virtualJoints", allowLiteral: true),
                Axis = Vector3.UnitX, Rest = 0, Min = -12, Max = 12, Pieces = [],
            });
            virtualJoints.Add(new CadVirtualJoint
            {
                Name = baseY, Parent = baseX, Kind = CadJointKind.Rotation,
                Pivot = CadManifest.Point(pivot, name, "virtualJoints", allowLiteral: true),
                Axis = Vector3.UnitY, Rest = 0, Min = -12, Max = 12, Pieces = ant.UpperPieces.Select(p => p.Piece.Path).ToArray(),
            });
            SetDriver(baseX, "sway:12");
            SetDriver(baseY, "sway:12");
            virtualDecisions.Add(new CadJointDecision(baseX, true, CadJointRole.AntennaSway, 0.86f, CadConfidence.High,
                FormattableString.Invariant($"spring '{ant.SpringPiece.Path}' under slender whip ({ant.WhipHeightMm:0} mm tall, aspect {ant.Aspect:0.0}:1)"), "sway:12", null));
            virtualDecisions.Add(new CadJointDecision(baseY, true, CadJointRole.AntennaSway, 0.86f, CadConfidence.High,
                $"2nd sway axis carrying {ant.UpperPieces.Count} upper antenna piece(s) above '{ant.SpringPiece.Path}'", "sway:12", null));
        }

        // Team colour candidates
        var teamGlobs = FindTeamCandidates(glb, pieces, out var teamReason, out float teamScore);
        if (teamGlobs.Length > 0)
        {
            manifest.Team = teamGlobs;
            foreach (var tg in teamGlobs) sections.Add(new("team", "team", tg, teamScore, Band(teamScore), teamReason));
        }
        else
        {
            notes.Add("no team-colour piece proposed: the model has no armour, accent or insignia material");
        }

        // Effects: thrusters (and report lights as a hint)
        var thrusterGlob = FindThrusterGlob(pieces, out var thrusterReason);
        if (thrusterGlob != null)
        {
            manifest.Effects.Add(("thrusters", thrusterGlob));
            sections.Add(new("effects", "thrusters", thrusterGlob, 0.88f, CadConfidence.High, thrusterReason));
        }
        var lightGlob = FindLightGlob(pieces, sheet, facts);
        if (lightGlob != null)
            sections.Add(new("effects (hint)", "lights", lightGlob, 0.60f, CadConfidence.Medium,
                "luce material pieces outside weapon barrels (already glow by material; omit unless V7 point lights desired)"));

        manifest.VirtualJoints = virtualJoints.ToArray();
        foreach (var (w, list) in assignedBarrels.OrderBy(k => k.Key))
            manifest.Markers[w] = list.Select(s => CadManifest.Point(s, name, $"markers.w{w}", allowLiteral: false)).ToArray();
        manifest.Drivers = driverOrder.Select(j => (j, CadManifest.Rule(driverMap[j], name, $"drivers.{j}"))).ToList();

        // Add deferred notes for recognized G3/G4 families.
        AddDeferredNotes(facts, sheet, notes);

        // (G3) Draft locomotion section when legs or spine are recognized with sufficient confidence.
        manifest.Locomotion = BuildDraftLocomotion(facts, sheet);

        // Validate drafted manifest strictly through the real loader contract!
        string draftJson = SerializeManifest(manifest);
        var reparsed = CadManifest.Parse(draftJson, name + ".draft.model.json");
        reparsed.Check(glb, sheet);

        var jointDecisions = facts.Select(f =>
        {
            driverMap.TryGetValue(f.Joint.Name, out var drv);
            return new CadJointDecision(f.Joint.Name, false, f.Role, f.Score, Band(f.Score), f.Reason, drv, f.Note);
        }).Concat(virtualDecisions).ToArray();

        return new CadRecognitionResult
        {
            Name = name,
            Manifest = reparsed,
            Joints = jointDecisions,
            Sections = sections.ToArray(),
            Notes = notes.ToArray(),
            DraftJson = draftJson,
        };
    }

    /// <summary>Compares a drafted recognition result against a hand-written answer-key manifest (e.g. <c>carro_hover/model.json</c>).</summary>
    public static CadComparison Compare(CadManifest expected, CadRecognitionResult actual)
    {
        var cmp = new CadComparison();
        var expDrv = expected.Drivers.ToDictionary(d => d.Joint, d => d.Rule, StringComparer.Ordinal);
        var actDrv = actual.Manifest.Drivers.ToDictionary(d => d.Joint, d => d.Rule, StringComparer.Ordinal);
        cmp.ExpectedDrivers = expDrv.Count;

        foreach (var (j, er) in expDrv)
        {
            if (!actDrv.TryGetValue(j, out var ar))
            {
                cmp.MissingDrivers++;
                cmp.Differences.Add($"missing driver: {j} (expected {FormatRule(er)})");
                continue;
            }
            if (er.Primary.Kind == ar.Primary.Kind && er.Primary.Weapon == ar.Primary.Weapon)
            {
                cmp.MatchedDriverKinds++;
                if (SameRule(er, ar)) cmp.MatchedDriversExact++;
                else cmp.Differences.Add($"driver differs slightly: {j} expected={FormatRule(er)} actual={FormatRule(ar)}");
            }
            else cmp.Differences.Add($"driver role differs: {j} expected={FormatRule(er)} actual={FormatRule(ar)}");
        }
        foreach (var (j, ar) in actDrv)
            if (!expDrv.ContainsKey(j)) { cmp.ExtraDrivers++; cmp.Differences.Add($"extra driver: {j} ({FormatRule(ar)})"); }

        var expV = expected.VirtualJoints.Select(v => v.Name).ToHashSet(StringComparer.Ordinal);
        var actV = actual.Manifest.VirtualJoints.Select(v => v.Name).ToHashSet(StringComparer.Ordinal);
        cmp.ExpectedVirtual = expV.Count;
        cmp.MatchedVirtual = expV.Count(actV.Contains);
        foreach (var v in expV.Except(actV)) cmp.Differences.Add($"missing virtualJoint: {v}");
        foreach (var v in actV.Except(expV)) cmp.Differences.Add($"extra virtualJoint: {v}");

        cmp.ExpectedMarkerWeapons = expected.Markers.Count;
        foreach (var (w, pts) in expected.Markers)
        {
            if (actual.Manifest.Markers.TryGetValue(w, out var apts) &&
                pts.Select(p => p.ToString()).SequenceEqual(apts.Select(p => p.ToString())))
                cmp.MatchedMarkerWeapons++;
            else cmp.Differences.Add($"markers differ for w{w}: expected=[{string.Join(", ", pts)}] actual=[{(actual.Manifest.Markers.TryGetValue(w, out var x) ? string.Join(", ", x) : "")}]");
        }

        cmp.ExpectedEffects = expected.Effects.Count;
        var actEf = actual.Manifest.Effects.ToDictionary(e => e.Effect, e => e.Glob, StringComparer.Ordinal);
        foreach (var (e, g) in expected.Effects)
            if (actEf.TryGetValue(e, out var ag) && ag == g) cmp.MatchedEffects++;
            else cmp.Differences.Add($"effect differs: {e} expected={g} actual={(actEf.TryGetValue(e, out var y) ? y : "-")}");

        cmp.ExpectedTeam = expected.Team.Length;
        cmp.MatchedTeam = expected.Team.Count(t => actual.Manifest.Team.Contains(t, StringComparer.Ordinal));
        if (cmp.MatchedTeam != cmp.ExpectedTeam || actual.Manifest.Team.Length != expected.Team.Length)
            cmp.Differences.Add($"team differs: expected=[{string.Join(", ", expected.Team)}] actual=[{string.Join(", ", actual.Manifest.Team)}]");

        return cmp;
    }

    private static bool SameRule(CadDriverRule a, CadDriverRule b) =>
        SameDriver(a.Primary, b.Primary) && ((a.Fallback == null && b.Fallback == null) ||
        (a.Fallback != null && b.Fallback != null && SameDriver(a.Fallback, b.Fallback)));

    private static bool SameDriver(CadDriver a, CadDriver b) =>
        a.Kind == b.Kind && a.Weapon == b.Weapon && a.Barrel == b.Barrel &&
        MathF.Abs(a.A - b.A) < 0.05f && MathF.Abs(a.B - b.B) < 0.05f && MathF.Abs(a.C - b.C) < 0.05f && a.Clip == b.Clip;

    private static string FormatRule(CadDriverRule r) =>
        r.Fallback == null ? FormatDriver(r.Primary) : $"{FormatDriver(r.Primary)} | {FormatDriver(r.Fallback)}";

    private static string FormatDriver(CadDriver d) => d.Kind switch
    {
        CadDriverKind.WeaponYaw => $"weapon:{d.Weapon}:yaw",
        CadDriverKind.WeaponPitch => $"weapon:{d.Weapon}:pitch",
        CadDriverKind.WeaponRecoil => $"weapon:{d.Weapon}:recoil:{d.Barrel}",
        CadDriverKind.WeaponRaise => FormattableString.Invariant($"weapon:{d.Weapon}:raise:{d.A:0.#}"),
        CadDriverKind.Scan => d.C != 0
            ? FormattableString.Invariant($"scan:{d.A:0.#}:{d.B:0.#}:{d.C:0.##}")
            : FormattableString.Invariant($"scan:{d.A:0.#}:{d.B:0.#}"),
        CadDriverKind.Hatch => FormattableString.Invariant($"state:hatch:{d.A:0.#}"),
        CadDriverKind.Sway => FormattableString.Invariant($"sway:{d.A:0.#}"),
        CadDriverKind.Spin => FormattableString.Invariant($"spin:{d.A:0.#}"),
        CadDriverKind.Fixed => FormattableString.Invariant($"fixed:{d.A:0.#}"),
        CadDriverKind.Rest => "rest",
        CadDriverKind.Clip => $"clip:{d.Clip}",
        _ => d.Kind.ToString(),
    };

    /// <summary>Serializes a <see cref="CadManifest"/> as clean plain JSON accepted by <see cref="CadManifest.Parse"/>.</summary>
    public static string SerializeManifest(CadManifest m)
    {
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms, new JsonWriterOptions { Indented = true }))
        {
            w.WriteStartObject();
            w.WriteNumber("format", m.Format);
            w.WriteString("name", m.Name);
            w.WriteString("fitBox", m.FitBox);
            w.WriteString("fallbackShape", m.FallbackShape);
            if (!string.IsNullOrEmpty(m.StandIn)) w.WriteString("standIn", m.StandIn);

            w.WriteStartObject("materials");
            foreach (var (s, p) in m.Materials) w.WriteString(s, p);
            w.WriteEndObject();

            if (m.Team.Length > 0)
            {
                w.WriteStartArray("team");
                foreach (var t in m.Team) w.WriteStringValue(t);
                w.WriteEndArray();
            }

            if (m.VirtualJoints.Length > 0)
            {
                w.WriteStartArray("virtualJoints");
                foreach (var v in m.VirtualJoints)
                {
                    w.WriteStartObject();
                    w.WriteString("name", v.Name);
                    w.WriteString("parent", v.Parent);
                    w.WriteString("kind", v.Kind == CadJointKind.Rotation ? "rotazione" : "traslazione");
                    w.WriteString("pivot", v.Pivot.ToString());
                    w.WriteString("axis", FormattableString.Invariant($"{v.Axis.X:0.#######} {v.Axis.Y:0.#######} {v.Axis.Z:0.#######}"));
                    w.WriteNumber("rest", v.Rest);
                    w.WriteNumber("min", v.Min);
                    w.WriteNumber("max", v.Max);
                    w.WriteStartArray("pieces");
                    foreach (var p in v.Pieces) w.WriteStringValue(p);
                    w.WriteEndArray();
                    w.WriteEndObject();
                }
                w.WriteEndArray();
            }

            if (m.Markers.Count > 0)
            {
                w.WriteStartObject("markers");
                foreach (var (wk, pts) in m.Markers.OrderBy(k => k.Key))
                {
                    w.WriteStartArray("w" + wk);
                    foreach (var pt in pts) w.WriteStringValue(pt.ToString());
                    w.WriteEndArray();
                }
                w.WriteEndObject();
            }

            if (m.Drivers.Count > 0)
            {
                w.WriteStartObject("drivers");
                foreach (var (j, r) in m.Drivers) w.WriteString(j, FormatRule(r));
                w.WriteEndObject();
            }

            if (m.Effects.Count > 0)
            {
                w.WriteStartObject("effects");
                foreach (var (e, g) in m.Effects) w.WriteString(e, g);
                w.WriteEndObject();
            }

            if (m.Clips.Count > 0)
            {
                w.WriteStartObject("clips");
                foreach (var (e, c) in m.Clips) w.WriteString(e, c);
                w.WriteEndObject();
            }
            if (m.Locomotion != null)
            {
                w.WriteStartObject("locomotion");
                if (m.Locomotion.Legs.Length > 0)
                {
                    w.WriteStartArray("legs");
                    foreach (var chain in m.Locomotion.Legs)
                    {
                        w.WriteStartArray();
                        foreach (var jn in chain) w.WriteStringValue(jn);
                        w.WriteEndArray();
                    }
                    w.WriteEndArray();
                }
                if (m.Locomotion.Spine.Count > 0)
                {
                    w.WriteStartObject("spine");
                    foreach (var (jn, role) in m.Locomotion.Spine)
                        w.WriteString(jn, role == CadJointRole.SpineYaw ? "yaw" : "pitch");
                    w.WriteEndObject();
                }
                w.WriteEndObject();
            }
            w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(ms.ToArray());
    }

    private static CadLocomotionManifest? BuildDraftLocomotion(JointFacts[] facts, KinematicSheet sheet)
    {
        bool IsLegRole(CadJointRole r) => r is CadJointRole.LegCoxa or CadJointRole.LegFemur or CadJointRole.LegKnee or CadJointRole.LegAnkle;
        var legChains = new List<string[]>();
        var visited = new HashSet<int>();
        for (int i = 0; i < facts.Length; i++)
        {
            var f = facts[i];
            if (visited.Contains(i) || !IsLegRole(f.Role) || f.Score < CadLocomotionRig.MinConfidence) continue;
            if (f.Joint.ParentIndex >= 0 && IsLegRole(facts[f.Joint.ParentIndex].Role)) continue;
            var chain = new List<string>();
            int cur = i;
            bool ok = true;
            while (cur >= 0 && IsLegRole(facts[cur].Role))
            {
                if (facts[cur].Score < CadLocomotionRig.MinConfidence) { ok = false; break; }
                visited.Add(cur);
                chain.Add(facts[cur].Joint.Name);
                int next = facts[cur].Children.FirstOrDefault(c => IsLegRole(facts[c].Role), -1);
                cur = next;
            }
            if (ok && chain.Count >= 3 && chain.Count <= 5) legChains.Add(chain.ToArray());
        }
        var spine = new List<(string, CadJointRole)>();
        for (int i = 0; i < facts.Length; i++)
        {
            var f = facts[i];
            if (f.Role is CadJointRole.SpineYaw or CadJointRole.SpinePitch && f.Score >= CadLocomotionRig.MinConfidence)
                spine.Add((f.Joint.Name, f.Role));
        }
        if (legChains.Count == 0 && spine.Count == 0) return null;
        return new CadLocomotionManifest { Legs = legChains.ToArray(), Spine = spine };
    }

    private static CadConfidence Band(float score) =>
        score >= 0.80f ? CadConfidence.High : score >= 0.55f ? CadConfidence.Medium : CadConfidence.Low;
}
