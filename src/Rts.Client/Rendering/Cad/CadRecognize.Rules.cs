using System.Numerics;

namespace Rts.Client.Rendering.Cad;

public static partial class CadRecognize
{
    // ------------------------------------------------------------------ facts extraction

    private static PieceFacts[] BuildPieceFacts(GlbModel glb)
    {
        var list = new PieceFacts[glb.Pieces.Length];
        for (int i = 0; i < glb.Pieces.Length; i++)
        {
            var p = glb.Pieces[i];
            var lo = new Vector3(float.PositiveInfinity);
            var hi = new Vector3(float.NegativeInfinity);
            for (int v = 0; v < p.Positions.Length; v++)
            {
                var pt = Vector3.Transform(p.Positions[v], p.Local) / CadFrame.MmToM;
                lo = Vector3.Min(lo, pt);
                hi = Vector3.Max(hi, pt);
            }
            if (p.Positions.Length == 0) lo = hi = Vector3.Zero;
            list[i] = new PieceFacts
            {
                Piece = p,
                Tokens = Tokenize(p.Path),
                MinMm = lo,
                MaxMm = hi,
                CenterMm = (lo + hi) * 0.5f,
                ExtMm = hi - lo,
            };
        }
        // A barrel is the library's 'canna' material. A model that has none says it with the piece's name instead:
        // a metal piece called canne/canna/barrel/cannone, long along the forward axis.
        bool painted = list.Any(p => p.Piece.Material == "canna");
        foreach (var p in list)
            p.IsBarrel = painted ? p.Piece.Material == "canna"
                : p.Piece.Material.StartsWith("metallo", StringComparison.Ordinal)
                  && HasAny(Tokenize(p.Piece.Path[(p.Piece.Path.LastIndexOf('/') + 1)..]), NamedBarrelTokens)
                  && p.ExtMm.X >= 2f * p.ExtMm.Y && p.ExtMm.X >= p.ExtMm.Z; // Z grows when elevated at rest
        return list;
    }

    /// <summary>A slide that pushes its own pieces further out from its parent's pivot (a telescopic boom, a hydraulic
    /// stage, a launch rail) is not a gun sliding back: what it carries is no barrel.</summary>
    private static bool Extends(JointFacts f, JointFacts[] facts)
    {
        if (f.Joint.Kind != CadJointKind.Translation || f.Joint.ParentIndex < 0 || f.OwnPieces.Count == 0) return false;
        float way = MathF.Abs(f.Joint.Max) >= MathF.Abs(f.Joint.Min) ? MathF.Sign(f.Joint.Max) : -1f;
        var out_ = (f.OwnMinMm + f.OwnMaxMm) * 0.5f - facts[f.Joint.ParentIndex].Joint.PivotMm;
        return out_.LengthSquared() > 1f && Vector3.Dot(Vector3.Normalize(f.Joint.Axis) * way, Vector3.Normalize(out_)) > 0.7f;
    }

    private static JointFacts[] BuildJointFacts(KinematicSheet sheet, PieceFacts[] pieces)
    {
        var facts = new JointFacts[sheet.Joints.Length];
        var byName = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < sheet.Joints.Length; i++)
        {
            var j = sheet.Joints[i];
            byName[j.Name] = i;
            float absZ = MathF.Abs(j.Axis.Z);
            facts[i] = new JointFacts
            {
                Index = i,
                Joint = j,
                NameTokens = Tokenize(j.Name),
                IsVertical = absZ >= 0.85f,
                IsHorizontal = absZ <= 0.35f,
                IsDiagonal = absZ > 0.35f && absZ < 0.85f,
                OwnMinMm = new Vector3(float.PositiveInfinity),
                OwnMaxMm = new Vector3(float.NegativeInfinity),
            };
        }

        for (int i = 0; i < facts.Length; i++)
            if (facts[i].Joint.ParentIndex >= 0)
                facts[facts[i].Joint.ParentIndex].Children.Add(i);

        foreach (var pf in pieces)
        {
            if (sheet.PieceJoint.TryGetValue(pf.Piece.Index, out var jn) && byName.TryGetValue(jn, out int ji))
            {
                facts[ji].OwnPieces.Add(pf);
                facts[ji].OwnMinMm = Vector3.Min(facts[ji].OwnMinMm, pf.MinMm);
                facts[ji].OwnMaxMm = Vector3.Max(facts[ji].OwnMaxMm, pf.MaxMm);
            }
        }

        foreach (var b in sheet.Belts)
            if (b.Parent != null && byName.TryGetValue(b.Parent, out int bi))
                facts[bi].HasBeltAttached = true;

        foreach (var f in facts)
            if (Extends(f, facts) && !HasAny(f.NameTokens, RecoilTokens))
                foreach (var p in f.OwnPieces) p.IsBarrel = false;

        // What turns round and round about an axis across the model is a wheel: a hub painted or named as a barrel is
        // no gun. A spinning gun turns about the forward axis, along its barrels.
        foreach (var f in facts)
            if (f.Joint.Kind == CadJointKind.Rotation && f.ContinuousSpin && f.IsHorizontal && MathF.Abs(f.Joint.Axis.X) < 0.5f)
                foreach (var p in f.OwnPieces) p.IsBarrel = false;

        // Topological order ensures parents come before children; walk backward for subtrees.
        for (int i = facts.Length - 1; i >= 0; i--)
        {
            var f = facts[i];
            f.Subtree.Add(i);
            f.SubtreePieces.AddRange(f.OwnPieces);
            foreach (int c in f.Children)
            {
                f.Subtree.AddRange(facts[c].Subtree);
                f.SubtreePieces.AddRange(facts[c].SubtreePieces);
            }
            f.OwnPieceTokens = f.OwnPieces.SelectMany(p => p.Tokens).Distinct(StringComparer.Ordinal).ToArray();
            f.SubtreePieceTokens = f.SubtreePieces.SelectMany(p => p.Tokens).Distinct(StringComparer.Ordinal).ToArray();
            f.OwnHasBarrel = f.OwnPieces.Any(p => p.IsBarrel);
            f.SubHasBarrel = f.SubtreePieces.Any(p => p.IsBarrel);
            f.OwnHasSensor = f.OwnPieces.Any(p => p.Piece.Material == "sensore");
            f.SubHasSensor = f.SubtreePieces.Any(p => p.Piece.Material == "sensore");
            f.OwnHasEnergy = f.OwnPieces.Any(p => p.Piece.Material == "energia");
            f.OwnHasLight = f.OwnPieces.Any(p => p.Piece.Material == "luce");
            f.OwnHasMissileToken = HasAny(f.NameTokens, MissileTokens) || HasAny(f.OwnPieceTokens, MissileTokens);
            f.SubHasMissileToken = f.OwnHasMissileToken || HasAny(f.SubtreePieceTokens, MissileTokens);
            f.SubBarrelLengthMm = f.SubtreePieces.Where(p => p.IsBarrel).Select(p => p.LongMm).DefaultIfEmpty(0f).Max();
            if (f.OwnPieces.Count == 0) f.OwnMinMm = f.OwnMaxMm = f.Joint.PivotMm;
        }
        return facts;
    }

    // ------------------------------------------------------------------ classification passes

    private static void ClassifyPrismatic(JointFacts[] facts)
    {
        foreach (var f in facts)
        {
            if (f.Joint.Kind != CadJointKind.Translation) continue;
            bool nameHint = HasAny(f.NameTokens, RecoilTokens);
            bool barrel = f.OwnHasBarrel || (!Extends(f, facts) && HasAny(f.OwnPieceTokens, BarrelTokens));
            if (barrel && nameHint)
                Set(f, CadJointRole.Recoil, 0.96f, "prismatic joint carrying canna/barrel pieces with recoil name token", null);
            else if (barrel)
                Set(f, CadJointRole.Recoil, 0.85f, "prismatic joint carrying canna/barrel pieces", null);
            else if (nameHint)
                Set(f, CadJointRole.Recoil, 0.72f, "prismatic joint with recoil name token", null);
            else
                Set(f, CadJointRole.Unknown, 0.35f, "prismatic joint without barrel material or recoil token", "needs manual role");
        }
    }

    private static void ClassifyWheelsAndBelts(JointFacts[] facts, KinematicSheet sheet)
    {
        foreach (var f in facts)
        {
            if (f.Role != CadJointRole.Unknown || f.Joint.Kind != CadJointKind.Rotation) continue;
            if (f.ContinuousSpin && f.IsHorizontal && !f.OwnHasBarrel)
            {
                bool nameHint = HasAny(f.NameTokens, WheelTokens);
                Set(f, CadJointRole.Wheel, nameHint ? 0.95f : 0.82f,
                    nameHint ? FormattableString.Invariant($"continuous horizontal rotation ({f.Span:0}°) with wheel/roller name") : FormattableString.Invariant($"continuous horizontal rotation ({f.Span:0}°) without barrel"),
                    "driven by ground/belt speed (module G4)");
            }
        }
        bool HasWheelOrBelt(JointFacts f) => f.HasBeltAttached || f.Subtree.Any(i => facts[i].Role == CadJointRole.Wheel || facts[i].HasBeltAttached);
        foreach (var f in facts)
        {
            if (f.Role != CadJointRole.Unknown || f.Joint.Kind != CadJointKind.Rotation || f.SubHasBarrel) continue;
            if (!HasWheelOrBelt(f)) continue;
            if (f.IsVertical && f.Span <= 120f)
            {
                bool nameHint = HasAny(f.NameTokens, SteerTokens);
                Set(f, CadJointRole.Steering, nameHint ? 0.94f : 0.80f,
                    nameHint ? FormattableString.Invariant($"vertical steering joint (±{f.Span * 0.5f:0}°) above wheels/belt") : FormattableString.Invariant($"limited vertical joint (±{f.Span * 0.5f:0}°) above wheels/belt"),
                    "driven by turn signal (module G4)");
            }
            else if (f.IsHorizontal && f.Span <= 60f)
            {
                bool nameHint = HasAny(f.NameTokens, SuspTokens);
                Set(f, CadJointRole.Suspension, nameHint ? 0.90f : 0.76f,
                    nameHint ? FormattableString.Invariant($"limited horizontal pitch (±{f.Span * 0.5f:0}°) above wheels/belt with suspension/bogie name") : FormattableString.Invariant($"limited horizontal pitch (±{f.Span * 0.5f:0}°) above wheels/belt"),
                    "driven by terrain pitch / suspension (module G4)");
            }
        }
    }

    private static void ClassifyBarrelSpins(JointFacts[] facts)
    {
        foreach (var f in facts)
        {
            if (f.Role != CadJointRole.Unknown || f.Joint.Kind != CadJointKind.Rotation) continue;
            if (!f.Wraps || !f.OwnHasBarrel) continue;
            // Spinning axis aligns with the barrel's longest dimension.
            var barrel = f.OwnPieces.First(p => p.IsBarrel);
            int longAxis = barrel.ExtMm.X >= barrel.ExtMm.Y && barrel.ExtMm.X >= barrel.ExtMm.Z ? 0
                : barrel.ExtMm.Y >= barrel.ExtMm.Z ? 1 : 2;
            float align = MathF.Abs(f.Joint.Axis[longAxis]);
            if (align >= 0.70f)
            {
                bool nameHint = HasAny(f.NameTokens, ["rotazione", "spin", "canne", "minigun"]);
                Set(f, CadJointRole.BarrelSpin, nameHint ? 0.94f : 0.84f,
                    FormattableString.Invariant($"revolute joint ({f.Span:0}°) carrying canna along its long axis (align={align:0.00})"),
                    "continuous spin driver emitted; fire-gated spin waits for module G4");
            }
        }
    }

    private static void ClassifyLegChains(JointFacts[] facts)
    {
        // A leg chain is a serial chain of 3-4 revolute joints with no barrels/wheels/belts where the lower links
        // share near-parallel horizontal axes (works even on curved spines like centipiede_eroe).
        var used = new HashSet<int>();
        for (int i = 0; i < facts.Length; i++)
        {
            var root = facts[i];
            if (root.Role != CadJointRole.Unknown || used.Contains(i) || root.Joint.Kind != CadJointKind.Rotation) continue;
            if (root.SubHasBarrel || root.Subtree.Any(k => facts[k].Role == CadJointRole.Wheel || facts[k].HasBeltAttached)) continue;
            var chain = SingleChildChain(facts, i);
            if (chain.Count < 3 || chain.Count > 5) continue;
            if (chain.Any(k => facts[k].Role != CadJointRole.Unknown || facts[k].Joint.Kind != CadJointKind.Rotation)) continue;

            // Check that the last >= 2 links have horizontal, mutually parallel axes (dot >= 0.9).
            var lower = chain.Skip(chain.Count >= 4 ? 1 : 0).ToList();
            if (!lower.All(k => facts[k].IsHorizontal)) continue;
            var refAx = facts[lower[0]].Joint.Axis;
            if (!lower.All(k => MathF.Abs(Vector3.Dot(facts[k].Joint.Axis, refAx)) >= 0.90f)) continue;

            // Check name cues or downward geometry (leaf lower than root).
            bool nameLeg = chain.Any(k => HasAny(facts[k].NameTokens, LegGroupTokens) || HasAny(facts[k].NameTokens, LegCoxaTokens) ||
                HasAny(facts[k].NameTokens, LegFemurTokens) || HasAny(facts[k].NameTokens, LegKneeTokens) || HasAny(facts[k].NameTokens, LegAnkleTokens));
            bool downward = facts[chain[^1]].OwnMinMm.Z < facts[chain[0]].Joint.PivotMm.Z - 50f;
            if (!nameLeg && !downward) continue;

            float baseScore = nameLeg && downward ? 0.95f : downward ? 0.80f : 0.72f;
            for (int c = 0; c < chain.Count; c++)
            {
                var jf = facts[chain[c]];
                used.Add(chain[c]);
                CadJointRole role = (chain.Count, c) switch
                {
                    (4, 0) => CadJointRole.LegCoxa,
                    (4, 1) => CadJointRole.LegFemur,
                    (4, 2) => CadJointRole.LegKnee,
                    (4, 3) => CadJointRole.LegAnkle,
                    (3, 0) => CadJointRole.LegFemur,
                    (3, 1) => CadJointRole.LegKnee,
                    (3, 2) => CadJointRole.LegAnkle,
                    _ => c == 0 ? CadJointRole.LegCoxa : c == chain.Count - 1 ? CadJointRole.LegAnkle : c == 1 ? CadJointRole.LegFemur : CadJointRole.LegKnee,
                };
                string ev = nameLeg
                    ? $"link {c + 1}/{chain.Count} of parallel-axis leg chain (downward={downward}, leg name token)"
                    : $"link {c + 1}/{chain.Count} of serial chain with parallel horizontal axes reaching downward";
                Set(jf, role, baseScore, ev, "IK gait waits for module G3");
            }
        }
    }

    private static void ClassifySpineChains(JointFacts[] facts)
    {
        foreach (var f in facts)
        {
            if (f.Role != CadJointRole.Unknown || f.Joint.Kind != CadJointKind.Rotation) continue;
            bool nameHint = HasAny(f.NameTokens, SpineTokens);
            bool onSpineParent = f.Joint.ParentIndex >= 0 && facts[f.Joint.ParentIndex].Role is CadJointRole.SpineYaw or CadJointRole.SpinePitch;
            if (f.OwnHasBarrel && !(nameHint && onSpineParent)) continue;
            bool hasLegsDown = f.Subtree.Any(k => facts[k].Role is CadJointRole.LegCoxa or CadJointRole.LegFemur);
            bool smallLimit = f.Span <= 90f;
            if ((nameHint && smallLimit) || (hasLegsDown && smallLimit && f.Children.Any(c => facts[c].Subtree.Any(k => facts[k].Role == CadJointRole.LegCoxa))))
            {
                // Keep waist/torso out of spine: spine has multiple spine/segment links or explicit token.
                if (!nameHint && f.Subtree.Count(k => facts[k].Role == CadJointRole.LegCoxa) < 4) continue;
                string note = f.OwnHasBarrel ? "body follow waits for module G3; also carries fixed cannon(s)" : "body follow waits for module G3";
                if (f.IsVertical)
                    Set(f, CadJointRole.SpineYaw, nameHint ? 0.94f : 0.78f,
                        nameHint ? FormattableString.Invariant($"vertical spine link (±{f.Span * 0.5f:0}°) carrying segment subtree") : FormattableString.Invariant($"vertical segment link (±{f.Span * 0.5f:0}°) carrying leg pairs"),
                        note);
                else if (f.IsHorizontal)
                    Set(f, CadJointRole.SpinePitch, nameHint ? 0.94f : 0.78f,
                        nameHint ? FormattableString.Invariant($"horizontal spine link (±{f.Span * 0.5f:0}°) carrying segment subtree") : FormattableString.Invariant($"horizontal segment link (±{f.Span * 0.5f:0}°) carrying leg pairs"),
                        note);
            }
        }
    }

    private static void ClassifyTorsoHeadArms(JointFacts[] facts)
    {
        foreach (var f in facts)
        {
            if (f.Role != CadJointRole.Unknown || !f.IsVertical || f.Joint.Kind != CadJointKind.Rotation) continue;
            // Find symmetric left/right horizontal-axis child chains under this vertical joint.
            var horizKids = f.Children.Select(c => facts[c]).Where(c => c.Role == CadJointRole.Unknown && c.IsHorizontal && c.Joint.Kind == CadJointKind.Rotation).ToList();
            if (horizKids.Count < 2) continue;
            var left = horizKids.Where(c => c.Joint.PivotMm.Y > 80f).ToList();
            var right = horizKids.Where(c => c.Joint.PivotMm.Y < -80f).ToList();
            if (left.Count == 1 && right.Count == 1 &&
                MathF.Abs(left[0].Joint.PivotMm.Y + right[0].Joint.PivotMm.Y) < 50f &&
                MathF.Abs(left[0].Joint.PivotMm.Z - right[0].Joint.PivotMm.Z) < 50f)
            {
                bool hasElbowPair = left[0].Children.Any(c => facts[c].IsHorizontal) && right[0].Children.Any(c => facts[c].IsHorizontal);
                if (!hasElbowPair) continue;
                bool torsoHint = HasAny(f.NameTokens, TorsoTokens) || HasAny(f.OwnPieceTokens, TorsoTokens);
                Set(f, CadJointRole.TorsoYaw, torsoHint ? 0.93f : 0.80f,
                    "vertical root carrying symmetric left/right shoulder-elbow arm chains",
                    "torso aim/walk sway waits for module G4");
                foreach (var arm in new[] { left[0], right[0] })
                {
                    bool armHint = HasAny(arm.NameTokens, ArmTokens);
                    Set(arm, CadJointRole.ArmPitch, armHint ? 0.93f : 0.82f,
                        "symmetric horizontal shoulder joint under torso carrying elbow child",
                        "arm pose waits for module G4");
                    foreach (var ec in arm.Children.Select(i => facts[i]).Where(e => e.Role == CadJointRole.Unknown && e.IsHorizontal))
                    {
                        bool elbowHint = HasAny(ec.NameTokens, ElbowTokens);
                        Set(ec, CadJointRole.ArmElbow, elbowHint ? 0.92f : 0.80f,
                            "horizontal child joint of shoulder pitch carrying forearm/weapon",
                            "arm pose waits for module G4");
                    }
                }
                foreach (var hk in f.Children.Select(i => facts[i]).Where(k => k.Role == CadJointRole.Unknown && k.IsVertical))
                {
                    bool headHint = HasAny(hk.NameTokens, HeadTokens) || HasAny(hk.OwnPieceTokens, HeadTokens);
                    if (headHint || (hk.OwnHasSensor && !hk.SubHasBarrel && hk.Joint.PivotMm.Z > f.Joint.PivotMm.Z))
                        Set(hk, CadJointRole.HeadYaw, headHint && hk.OwnHasSensor ? 0.95f : 0.80f,
                            "vertical joint atop torso carrying head/visor/sensor pieces with no barrel",
                            "head look waits for module G4");
                }
            }
        }
    }

    private static void ClassifyWeaponAndUtilityMounts(JointFacts[] facts)
    {
        // Pass A: leaf / direct-piece horizontal joints (GunPitch, MissilePitch, Hatch)
        foreach (var f in facts)
        {
            if (f.Role != CadJointRole.Unknown || f.Joint.Kind != CadJointKind.Rotation || !f.IsHorizontal) continue;
            bool hasRecoilChild = f.Children.Any(i => facts[i].Role == CadJointRole.Recoil);
            bool directBarrel = f.OwnHasBarrel || hasRecoilChild;
            if (directBarrel)
            {
                bool nameHint = HasAny(f.NameTokens, ["elevazione", "pitch", "gun", "cannone", "brandeggio"]);
                Set(f, CadJointRole.GunPitch, nameHint ? 0.95f : 0.86f,
                    hasRecoilChild ? "horizontal pitch joint driving recoil barrel child(ren)" : "horizontal pitch joint carrying canna/barrel piece(s)",
                    null);
                continue;
            }
            bool launchRail = f.Children.Any(i => facts[i].Joint.Kind == CadJointKind.Translation && facts[i].OwnHasMissileToken);
            if ((f.OwnHasMissileToken || launchRail) && !f.SubHasBarrel)
            {
                Set(f, CadJointRole.MissilePitch, 0.92f,
                    "horizontal pitch joint carrying missile launcher pieces (no canna)", null);
                continue;
            }
            bool hatchName = HasAny(f.NameTokens, HatchTokens) || HasAny(f.OwnPieceTokens, HatchTokens);
            if (!f.SubHasBarrel && !f.SubHasMissileToken && f.Children.Count == 0 && f.Joint.Min >= -5f && f.Joint.Max >= 45f)
            {
                if (hatchName)
                    Set(f, CadJointRole.Hatch, 0.94f, FormattableString.Invariant($"one-way horizontal hinge ([{f.Joint.Min:0}..{f.Joint.Max:0}°]) with hatch/lid token"), null);
                else if (f.OwnPieces.Count <= 5)
                    Set(f, CadJointRole.Hatch, 0.62f, FormattableString.Invariant($"one-way upward horizontal hinge ([{f.Joint.Min:0}..{f.Joint.Max:0}°]) on small leaf piece group"), "verify: could be hatch or flap");
            }
        }

        // Pass B: vertical joints (SensorYaw, TurretYaw vs RemoteYaw)
        var weaponYaws = new List<JointFacts>();
        foreach (var f in facts)
        {
            if (f.Role != CadJointRole.Unknown || f.Joint.Kind != CadJointKind.Rotation || !f.IsVertical) continue;
            bool carriesWeapon = f.Subtree.Any(i => i != f.Index && facts[i].Role is CadJointRole.GunPitch or CadJointRole.MissilePitch or CadJointRole.Recoil) || f.OwnHasBarrel;
            if (carriesWeapon)
            {
                weaponYaws.Add(f);
                continue;
            }
            bool sensorHint = f.OwnHasSensor || f.SubHasSensor || HasAny(f.NameTokens, SensorTokens) || HasAny(f.OwnPieceTokens, SensorTokens);
            if (sensorHint && !f.SubHasBarrel)
                Set(f, CadJointRole.SensorYaw, f.OwnHasSensor ? 0.93f : 0.78f,
                    "vertical yaw joint carrying sensor/optic pieces without weapons", null);
        }

        // Distinguish TurretYaw (primary) from RemoteYaw (secondary/remote/smaller).
        if (weaponYaws.Count > 0)
        {
            // Explicit remote token OR child of another weapon yaw with smaller barrel length -> RemoteYaw.
            var ordered = weaponYaws.OrderByDescending(PrimaryScore).ThenBy(f => f.Index).ToList();
            float topBarrel = ordered[0].SubBarrelLengthMm;
            foreach (var f in weaponYaws)
            {
                bool remoteName = HasAny(f.NameTokens, RemoteTokens);
                bool childOfTurret = f.Joint.ParentIndex >= 0 && weaponYaws.Any(w => w.Index == f.Joint.ParentIndex);
                bool muchSmaller = topBarrel > 2000f && f.SubBarrelLengthMm > 0 && f.SubBarrelLengthMm < topBarrel * 0.45f;
                if (remoteName || childOfTurret || muchSmaller)
                {
                    string why = remoteName ? "vertical weapon mount with remote name token"
                        : childOfTurret ? "vertical secondary weapon mount mounted on parent turret"
                        : FormattableString.Invariant($"vertical weapon mount with shorter barrel ({f.SubBarrelLengthMm:0} mm vs primary {topBarrel:0} mm)");
                    Set(f, CadJointRole.RemoteYaw, remoteName ? 0.95f : 0.84f, why, null);
                }
                else
                {
                    bool nameHint = HasAny(f.NameTokens, TurretTokens);
                    Set(f, CadJointRole.TurretYaw, nameHint ? 0.96f : 0.86f,
                        nameHint ? FormattableString.Invariant($"primary vertical yaw turret (barrel {f.SubBarrelLengthMm:0} mm) with turret/brandeggio name")
                            : FormattableString.Invariant($"primary vertical yaw joint carrying weapon pitch subtree (barrel {f.SubBarrelLengthMm:0} mm)"),
                        null);
                }
            }
        }
    }

    private static void ClassifyGimbals(JointFacts[] facts)
    {
        foreach (var f in facts)
        {
            if (f.Role != CadJointRole.Unknown || f.Joint.Kind != CadJointKind.Rotation) continue;
            foreach (int ci in f.Children)
            {
                var c = facts[ci];
                if (c.Role != CadJointRole.Unknown || c.Joint.Kind != CadJointKind.Rotation) continue;
                float dist = Vector3.Distance(f.Joint.PivotMm, c.Joint.PivotMm);
                float dot = MathF.Abs(Vector3.Dot(f.Joint.Axis, c.Joint.Axis));
                if (dist <= 10f && dot < 0.35f)
                {
                    bool nameHint = HasAny(f.NameTokens, GimbalTokens) || HasAny(c.NameTokens, GimbalTokens) ||
                        HasAny(f.OwnPieceTokens, GimbalTokens) || HasAny(f.NameTokens, ["imbardata", "beccheggio"]);
                    float score = nameHint ? 0.90f : 0.78f;
                    var (y, p) = MathF.Abs(f.Joint.Axis.Z) >= MathF.Abs(c.Joint.Axis.Z) ? (f, c) : (c, f);
                    Set(y, CadJointRole.GimbalYaw, score, FormattableString.Invariant($"co-located orthogonal 2-axis pair (pivot dist {dist:0.#} mm, |dot|={dot:0.00})"), "passive gimbal joint");
                    Set(p, CadJointRole.GimbalPitch, score, FormattableString.Invariant($"co-located orthogonal 2-axis pair (pivot dist {dist:0.#} mm, |dot|={dot:0.00})"), "passive gimbal joint");
                }
            }
        }
    }

    private static void ClassifyRemainingMounts(JointFacts[] facts)
    {
        foreach (var f in facts)
        {
            if (f.Role != CadJointRole.Unknown || f.Joint.Kind != CadJointKind.Rotation) continue;
            if (f.IsVertical && f.Wraps && f.Children.Count == 0 && !f.SubHasBarrel && !f.SubHasSensor)
                Set(f, CadJointRole.MountYaw, HasAny(f.NameTokens, TurretTokens) ? 0.74f : 0.60f,
                    "unarmed vertical ±180° slew ring / mounting point (no barrel, sensor or wheel attached)",
                    "left undriven until payload is mounted");
            else if (f.Reason.Length == 0)
                Set(f, CadJointRole.Unknown, 0.30f,
                    FormattableString.Invariant($"unclassified {f.Joint.Kind.ToString().ToLowerInvariant()} joint (axis Z={f.Joint.Axis.Z:0.00}, range [{f.Joint.Min:0}..{f.Joint.Max:0}])"),
                    "needs manual role");
        }
    }

    // ------------------------------------------------------------------ virtual joints & sections

    private sealed record RecoilGroup(string Prefix, PieceFacts BarrelPiece, float BarrelLengthMm);

    private static List<RecoilGroup> GroupVirtualRecoilPieces(JointFacts pitch)
    {
        var result = new List<RecoilGroup>();
        // Group pieces with material 'canna' by their parent directory path.
        var barrels = pitch.OwnPieces.Where(p => p.IsBarrel).OrderBy(p => p.Piece.Index).ToList();
        foreach (var b in barrels)
        {
            int slash = b.Piece.Path.LastIndexOf('/');
            if (slash <= 0) continue;
            string prefix = b.Piece.Path[..slash];
            if (result.Any(r => r.Prefix == prefix)) continue;
            // Only create a virtual recoil joint when the group has at least one piece and stays inside pitch.
            result.Add(new RecoilGroup(prefix, b, b.LongMm));
        }
        return result;
    }

    private static float ComputeRecoilTravelMm(float barrelLengthMm)
    {
        // Round ~10% of barrel length to nearest 50 mm; compact remote barrels get at least 150 mm if >= 750 mm long.
        float raw = barrelLengthMm * 0.10f;
        float rounded = MathF.Round(raw / 50f) * 50f;
        if (barrelLengthMm >= 750f && rounded < 150f) rounded = 150f;
        return Math.Clamp(rounded, 50f, 1000f);
    }

    private static PieceFacts? FindMissileClusterPiece(IEnumerable<PieceFacts> pieces) =>
        pieces.FirstOrDefault(p => p.Tokens.Any(t => t is "missili" or "missile" or "razzi"))
        ?? pieces.FirstOrDefault(p => HasAny(p.Tokens, MissileTokens));

    private static List<GlbPiece> FindStaticMissilePieces(GlbModel glb, KinematicSheet sheet)
    {
        var hits = new List<GlbPiece>();
        foreach (var p in glb.Pieces)
        {
            string last = p.Path[(p.Path.LastIndexOf('/') + 1)..];
            if (!Tokenize(last).Any(t => t is "missili" or "missile" or "razzi")) continue;
            // Static relative to any MissilePitch or GunPitch joint (may sit on hull or on a TurretYaw).
            if (sheet.PieceJoint.TryGetValue(p.Index, out var jn))
            {
                var j = sheet.Joints.FirstOrDefault(x => x.Name == jn);
                if (j != null && MathF.Abs(j.Axis.Z) < 0.85f) continue; // already on a pitch joint
            }
            hits.Add(p);
        }
        return hits;
    }

    private sealed record AntennaGroup(string Prefix, string ParentJoint, PieceFacts SpringPiece, List<PieceFacts> UpperPieces, float WhipHeightMm, float Aspect);

    private static List<AntennaGroup> FindAntennaGroups(PieceFacts[] pieces, KinematicSheet sheet)
    {
        var result = new List<AntennaGroup>();
        var byFolder = pieces.Where(p => p.Piece.Path.Contains('/'))
            .GroupBy(p => p.Piece.Path[..p.Piece.Path.LastIndexOf('/')], StringComparer.Ordinal);
        foreach (var g in byFolder.OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            var spring = g.FirstOrDefault(p => HasAny(p.Tokens, SpringTokens));
            if (spring == null) continue;
            var whip = g.FirstOrDefault(p => p.ExtMm.Z >= 3f * MathF.Max(p.ExtMm.X, p.ExtMm.Y) &&
                (p.Tokens.Any(t => t is "stilo" or "whip" or "antenna") || p.MinMm.Z >= spring.MaxMm.Z - 10f));
            if (whip == null) continue;
            // Keep upper pieces strictly above spring base (exclude base plate, bolts, socket, core, spring).
            var upper = g.Where(p => p.Piece.Index != spring.Piece.Index &&
                (!HasAny(p.Tokens, AntennaBaseTokens) && (p.MinMm.Z >= spring.MaxMm.Z - 10f || HasAny(p.Tokens, WhipTokens))))
                .OrderBy(p => p.Piece.Index).ToList();
            if (upper.Count == 0) continue;
            string parentJoint = sheet.PieceJoint.TryGetValue(spring.Piece.Index, out var pj) ? pj : "";
            float aspect = whip.ExtMm.Z / MathF.Max(1f, MathF.Max(whip.ExtMm.X, whip.ExtMm.Y));
            result.Add(new AntennaGroup(g.Key, parentJoint, spring, upper, whip.ExtMm.Z, aspect));
        }
        return result;
    }

    private static string[] FindTeamCandidates(GlbModel glb, PieceFacts[] pieces, out string reason, out float score)
    {
        var hits = pieces.Where(p => p.Piece.Material == "corazza" && HasAny(p.Tokens, TeamTokens)).ToList();
        if (hits.Count >= 2)
        {
            var lastSegs = hits.Select(p => p.Piece.Path[(p.Piece.Path.LastIndexOf('/') + 1)..]).Distinct(StringComparer.Ordinal).ToArray();
            if (lastSegs.Length == 1 && hits.All(p => p.Piece.Path.Count(c => c == '/') == 1))
            {
                string glob = $"*/{lastSegs[0]}";
                if (pieces.All(p => !CadManifest.GlobMatch(glob, p.Piece.Path) || hits.Contains(p)))
                {
                    reason = $"paired armor pieces matching '{glob}' ({hits.Count} pieces, corazza)";
                    score = 0.85f;
                    return [glob];
                }
            }
            reason = $"armor pieces with side/sponson token ({hits.Count} pieces, corazza)";
            score = 0.72f;
            return hits.Select(p => p.Piece.Path).Order(StringComparer.Ordinal).ToArray();
        }
        return PickTeamBySurface(glb, pieces, out reason, out score);
    }

    private const float TeamShareMin = 0.15f, TeamShareMax = 0.25f;

    /// <summary>No paired side panels: the accent pieces (red armour, insignia), then armour pieces, biggest seen first,
    /// mirrored and numbered twins together, until the team colour covers 15-25 % of what is seen.</summary>
    private static string[] PickTeamBySurface(GlbModel glb, PieceFacts[] pieces, out string reason, out float score)
    {
        var (seen, total) = CadAsset.VisiblePixels(glb);
        var groups = pieces.Where(p => IsAccent(p.Piece.Material) || (p.Piece.Material.StartsWith("corazza", StringComparison.Ordinal)
                && CadManifest.FamilyPalette(p.Piece.Material) != "dark"))
            .GroupBy(p => (Accent: IsAccent(p.Piece.Material), Key: TwinKey(p.Piece.Path)))
            .Select(g => (g.Key.Accent, Pieces: g.ToArray(), Seen: g.Sum(p => seen[p.Piece.Index])))
            .Where(g => g.Seen > 0)
            .OrderByDescending(g => g.Accent).ThenByDescending(g => g.Seen).ThenBy(g => g.Pieces[0].Piece.Index).ToList();
        var chosen = new List<PieceFacts>();
        long sum = 0;
        int accents = 0;
        foreach (var g in groups)
        {
            // All the accents that fit; armour only until the lower bound is reached.
            if ((!g.Accent && sum >= TeamShareMin * total) || sum + g.Seen > TeamShareMax * total) continue;
            chosen.AddRange(g.Pieces);
            sum += g.Seen;
            if (g.Accent) accents += g.Pieces.Length;
        }
        // Armour in a few big shells only: the smallest of them is better than no team colour.
        if (sum == 0 && groups.Count > 0) { var g = groups[^1]; chosen.AddRange(g.Pieces); sum = g.Seen; }
        reason = FormattableString.Invariant($"{accents} accent and {chosen.Count - accents} armour piece(s), {(total == 0 ? 0 : 100.0 * sum / total):0}% of the visible surface");
        score = chosen.Count > 0 ? 0.60f : 0f;
        return chosen.Select(p => p.Piece.Path).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
    }

    private static bool IsAccent(string material) =>
        material == "insegna" || material.StartsWith("corazza_ross", StringComparison.Ordinal);

    private static string TwinKey(string path) => string.Join('/', path.Split('/', '_')
        .Select(s => s.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9'))
        .Where(s => s.Length > 0 && s is not ("sx" or "dx" or "sinistra" or "destra" or "sinistro" or "destro" or "left" or "right")));

    private static string? FindThrusterGlob(PieceFacts[] pieces, out string reason)
    {
        var hits = pieces.Where(p => p.Piece.Material == "energia" && HasAny(p.Tokens, ThrusterTokens)).ToList();
        if (hits.Count == 0) { reason = ""; return null; }
        // Try generalizing e.g. sinistra/propulsore_0/emettitore -> */propulsore_*/emettitore
        if (hits.Count >= 2 && hits.All(p => p.Piece.Path.Count(c => c == '/') == 2))
        {
            var seg1 = hits.Select(p => StripTrailingNumber(p.Piece.Path.Split('/')[1])).Distinct(StringComparer.Ordinal).ToArray();
            var seg2 = hits.Select(p => p.Piece.Path.Split('/')[2]).Distinct(StringComparer.Ordinal).ToArray();
            if (seg1.Length == 1 && seg2.Length == 1)
            {
                string glob = $"*/{seg1[0]}*/{seg2[0]}";
                if (pieces.All(p => !CadManifest.GlobMatch(glob, p.Piece.Path) || hits.Contains(p)))
                {
                    reason = $"{hits.Count} energia emitter piece(s) matching '{glob}'";
                    return glob;
                }
            }
        }
        if (hits.Count == 1)
        {
            reason = "1 energia emitter piece";
            return hits[0].Piece.Path;
        }
        string lastSeg = hits[0].Piece.Path[(hits[0].Piece.Path.LastIndexOf('/') + 1)..];
        if (hits.All(p => p.Piece.Path[(p.Piece.Path.LastIndexOf('/') + 1)..] == lastSeg))
        {
            string fallbackGlob = $"**/{lastSeg}";
            if (pieces.All(p => !CadManifest.GlobMatch(fallbackGlob, p.Piece.Path) || hits.Contains(p)))
            {
                reason = $"{hits.Count} energia emitter piece(s) matching '{fallbackGlob}'";
                return fallbackGlob;
            }
        }
        reason = $"{hits.Count} energia emitter piece(s) (no collision-free glob; first emitter only)";
        return hits[0].Piece.Path;
    }

    private static string? FindLightGlob(PieceFacts[] pieces, KinematicSheet sheet, JointFacts[] facts)
    {
        var recoilJoints = facts.Where(f => f.Role == CadJointRole.Recoil).Select(f => f.Joint.Name).ToHashSet(StringComparer.Ordinal);
        var hits = pieces.Where(p => p.Piece.Material == "luce" &&
            !(sheet.PieceJoint.TryGetValue(p.Piece.Index, out var jn) && recoilJoints.Contains(jn))).ToList();
        if (hits.Count == 0) return null;
        if (hits.Count >= 2 && hits.All(p => p.Piece.Path.Count(c => c == '/') == 1))
        {
            var seg0s = hits.Select(p => p.Piece.Path.Split('/')[0]).ToArray();
            int common = seg0s[0].Length;
            foreach (var s in seg0s)
            {
                common = Math.Min(common, s.Length);
                for (int i = 0; i < common; i++)
                    if (s[i] != seg0s[0][i]) { common = i; break; }
            }
            string prefix0 = common > 0 ? StripTrailingNumber(seg0s[0][..common]) : "";
            var seg1 = hits.Select(p => p.Piece.Path.Split('/')[1]).Distinct(StringComparer.Ordinal).ToArray();
            if (prefix0.Length > 0 && seg1.Length == 1 && hits.All(p => HasAny(p.Tokens, LightTokens)))
                return $"{prefix0}*/{seg1[0]}";
        }
        return hits[0].Piece.Path;
    }

    private static void AddDeferredNotes(JointFacts[] facts, KinematicSheet sheet, List<string> notes)
    {
        int legs = facts.Count(f => f.Role == CadJointRole.LegCoxa || (f.Role == CadJointRole.LegFemur && (f.Joint.ParentIndex < 0 || facts[f.Joint.ParentIndex].Role != CadJointRole.LegCoxa)));
        if (legs > 0) notes.Add($"{legs} leg chain(s) recognized (roles assigned, undriven until G3)");
        int spine = facts.Count(f => f.Role is CadJointRole.SpineYaw or CadJointRole.SpinePitch);
        if (spine > 0) notes.Add($"{spine} spine joint(s) recognized (undriven until G3)");
        int wheels = facts.Count(f => f.Role == CadJointRole.Wheel);
        if (wheels > 0) notes.Add($"{wheels} wheel/roller joint(s) recognized (undriven until G4)");
        if (sheet.Belts.Length > 0) notes.Add($"{sheet.Belts.Length} caterpillar belt(s) ({sheet.Belts.Sum(b => b.Pads.Length)} pads) present (undriven until G4)");
        int steer = facts.Count(f => f.Role == CadJointRole.Steering);
        int susp = facts.Count(f => f.Role == CadJointRole.Suspension);
        if (steer + susp > 0) notes.Add($"{steer} steering + {susp} suspension joint(s) recognized (undriven until G4)");
        int body = facts.Count(f => f.Role is CadJointRole.TorsoYaw or CadJointRole.HeadYaw or CadJointRole.ArmPitch or CadJointRole.ArmElbow);
        if (body > 0) notes.Add($"{body} torso/head/arm joint(s) recognized (undriven until G4)");
        int unk = facts.Count(f => f.Role == CadJointRole.Unknown);
        if (unk > 0) notes.Add($"{unk} joint(s) remain Unknown and need manual review");
    }

    // ------------------------------------------------------------------ helpers

    private static void Set(JointFacts f, CadJointRole role, float score, string reason, string? note)
    {
        f.Role = role;
        f.Score = score;
        f.Reason = reason;
        f.Note = note;
    }

    private static float PrimaryScore(JointFacts f) =>
        f.SubBarrelLengthMm * 10f
        + (f.Joint.ParentIndex < 0 ? 50000f : 0f)
        + (HasAny(f.NameTokens, RemoteTokens) ? -40000f : 0f)
        - MathF.Abs(f.Joint.PivotMm.Y);

    private static bool IsUnderAnother(JointFacts node, List<JointFacts> others, JointFacts[] facts)
    {
        for (int p = node.Joint.ParentIndex; p >= 0; p = facts[p].Joint.ParentIndex)
            if (others.Any(o => o.Index == p)) return true;
        return false;
    }

    private static List<int> SingleChildChain(JointFacts[] facts, int start)
    {
        var chain = new List<int> { start };
        int cur = start;
        while (facts[cur].Children.Count == 1)
        {
            cur = facts[cur].Children[0];
            chain.Add(cur);
        }
        return chain;
    }

    private static string[] Tokenize(string path) =>
        path.Split(['/', '_', '-'], StringSplitOptions.RemoveEmptyEntries)
            .Select(s => s.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9').ToLowerInvariant())
            .Where(s => s.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

    private static bool HasAny(string[] tokens, string[] wanted)
    {
        foreach (var t in tokens)
            foreach (var w in wanted)
                if (t == w) return true;
        return false;
    }

    private static string StripTrailingNumber(string s)
    {
        int end = s.Length;
        while (end > 0 && char.IsDigit(s[end - 1])) end--;
        return s[..end];
    }

    // ------------------------------------------------------------------ headless CLI

    /// <summary>
    /// Handles <c>--cad-recognize NAME|all [--cad-dir DIR] [--out DIR] [--compare FILE] [--write]</c> with no window
    /// or GPU (called from <c>Program.cs</c>). Returns true when the flag was present.
    /// </summary>
    public static bool TryRun(string[] args, out int exitCode)
    {
        exitCode = 0;
        int idx = Array.IndexOf(args, "--cad-recognize");
        if (idx < 0) return false;
        try
        {
            string target = idx + 1 < args.Length ? args[idx + 1] : throw new StageError("--cad-recognize NAME|all expected");
            string? extra = Opt(args, "--cad-dir");
            string? outDir = Opt(args, "--out");
            string? compare = Opt(args, "--compare");
            bool write = args.Contains("--write");
            string? oldExtra = CadAsset.ExtraRoot;
            try
            {
                CadAsset.ExtraRoot = extra ?? (Directory.Exists("cadlab") ? Path.GetFullPath("cadlab") : null);
                var names = target == "all" ? CadAsset.Names() : [target];
                if (names.Length == 0) throw new StageError("--cad-recognize: no model folders found (--cad-dir DIR)");
                foreach (var name in names)
                {
                    string dir = CadAsset.Dir(name);
                    var glb = GlbReader.Read(Path.Combine(dir, name + ".glb"));
                    var sheet = KinematicSheet.Load(Path.Combine(dir, name + ".cinematica.txt"), glb.Pieces.Length);
                    var res = Analyze(name, glb, sheet);
                    Console.WriteLine(res.FormatReport());
                    if (compare != null)
                    {
                        var cmp = Compare(CadManifest.Load(compare), res);
                        Console.WriteLine($"# compare vs {compare}: drivers={cmp.MatchedDriversExact}/{cmp.ExpectedDrivers} exact ({cmp.MatchedDriverKinds}/{cmp.ExpectedDrivers} role+weapon), virtual={cmp.MatchedVirtual}/{cmp.ExpectedVirtual}, markers={cmp.MatchedMarkerWeapons}/{cmp.ExpectedMarkerWeapons}, effects={cmp.MatchedEffects}/{cmp.ExpectedEffects}, team={cmp.MatchedTeam}/{cmp.ExpectedTeam}");
                        foreach (var d in cmp.Differences) Console.WriteLine($"# diff: {d}");
                    }
                    if (write)
                    {
                        string dest = outDir != null ? Path.Combine(outDir, name) : dir;
                        Directory.CreateDirectory(dest);
                        File.WriteAllText(Path.Combine(dest, "model.json"), res.DraftJson + "\n");
                        File.WriteAllText(Path.Combine(dest, "recognition.txt"), res.FormatReport());
                        Console.WriteLine($"# wrote {Path.Combine(dest, "model.json")} and recognition.txt");
                    }
                }
            }
            finally { CadAsset.ExtraRoot = oldExtra; }
        }
        catch (Exception e) when (e is StageError or IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine(e.Message);
            exitCode = 1;
        }
        return true;
    }

    private static string? Opt(string[] args, string flag)
    {
        int i = Array.IndexOf(args, flag);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }
}
