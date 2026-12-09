namespace Rts.Sim.Data;

/// <summary>
/// (U1) The SupCom "Abilities" lines of a unit (HUD / tooltips), derived from its blueprint at load by
/// <see cref="BlueprintSchemaV2.Resolve"/> into <see cref="UnitBlueprint.Abilities"/> (immutable, any thread). Each
/// line has exactly one source field; the order is fixed (the list below).
/// </summary>
public static class UnitAbilities
{
    public static string[] Derive(UnitBlueprint bp)
    {
        var a = new List<string>();
        var mv = bp.Movement.Layer;
        if (mv == MotionLayer.Amphibious) a.Add("Amphibious");
        if (mv == MotionLayer.Hover) a.Add("Hover");
        if (mv == MotionLayer.Sub) a.Add("Submersible");
        if (bp.IsMobile && bp.Movement.LandSpeedFactor != 1f && mv == MotionLayer.Water) a.Add("Walks on land");
        if (bp.Economy.BuildRate > 0 && bp.BuildIndices.Length > 0 && bp.IsMobile) a.Add("Engineering");
        if (bp.Economy.BuildRate > 0 && bp.IsMobile) a.Add("Reclaims");
        if (bp.Intel.RadarRadius > 0) a.Add("Radar");
        if (bp.Intel.SonarRadius > 0) a.Add("Sonar");
        if (bp.Intel.OmniRadius > 0) a.Add("Omni sensor");
        if (bp.Intel.Cloak) a.Add("Cloaking");
        else if (bp.Intel.RadarStealth || bp.Intel.SonarStealth) a.Add("Personal stealth");
        if (bp.Intel.StealthFieldRadius > 0) a.Add("Stealth field");
        if (bp.Intel.JamBlips > 0) a.Add("Radar jammer"); // (M7)
        if (bp.Shield != null) a.Add(bp.IsMobile ? "Personal shield" : "Shield dome");
        if (bp.Silo != null) a.Add("Missile silo");
        if (bp.MissileDefense != null) a.Add(bp.MissileDefense.Redirect ? "Missile deflection" : "Missile defense");
        if (bp.Teleport != null) a.Add("Teleporter");
        if (bp.Cargo != null) a.Add(bp.Cargo.RepairRate > 0 ? "Air staging" : "Transport");
        if (bp.Deploy != null) a.Add("Deploys");
        if (bp.RegenRate > 0) a.Add("Repairs itself");
        if (bp.Experimental is { CrushRadius: > 0 }) a.Add("Crushes units");
        if (bp.DeathWeapon != null) a.Add("Death explosion");
        foreach (var w in bp.Weapons)
        {
            if (w.Overcharge != null) Add(a, "Overcharge");
            if (w.StunDuration > 0) Add(a, "EMP");
            if (w.Beam != null) Add(a, "Beam weapon");
            if ((w.TargetMask & LayerMask.Sub) != 0) Add(a, "Anti-submarine");
            if ((w.TargetMask & LayerMask.Air) != 0) Add(a, "Anti-air");
            if (w.Ballistic && w.MuzzleVelocity > 0) Add(a, "Artillery");
        }
        return a.ToArray();
    }

    private static void Add(List<string> a, string s) { if (!a.Contains(s)) a.Add(s); }
}

/// <summary>(U1) Load-time resolution of the schema v2 fields (called at the end of <see cref="BlueprintDb.FinalizeDb"/>):
/// armour and damage-type names → indices of <see cref="BlueprintDb.Armor"/>, checks, <see cref="UnitAbilities"/>.</summary>
public static class BlueprintSchemaV2
{
    public static void Resolve(BlueprintDb db)
    {
        var t = db.Armor;
        foreach (var bp in db.All)
        {
            string armor = string.IsNullOrEmpty(bp.ArmorType) ? ArmorTable.DerivedClass(bp) : bp.ArmorType;
            int ai = t.ClassIndex(armor);
            if (ai < 0 && !string.IsNullOrEmpty(bp.ArmorType))
                throw new InvalidDataException($"Blueprint '{bp.Id}': unknown ArmorType '{bp.ArmorType}' (data/armor.json)");
            bp.ArmorIndex = (byte)Math.Max(0, ai); // a derived class the table lacks = Normal
            foreach (var w in bp.Weapons)
            {
                int ti = t.TypeIndex(string.IsNullOrEmpty(w.DamageType) ? ArmorTable.NormalName : w.DamageType);
                if (ti < 0) throw new InvalidDataException($"Blueprint '{bp.Id}' weapon '{w.Name}': unknown DamageType '{w.DamageType}' (data/armor.json)");
                w.DamageTypeIndex = (byte)ti;
                if (w.Salvo is { } sv && (sv.Count < 1 || sv.Delay < 0))
                    throw new InvalidDataException($"Blueprint '{bp.Id}' weapon '{w.Name}': Salvo needs Count >= 1 and Delay >= 0");
                if (w.Beam is { } bm && (bm.Duration <= 0 || bm.TickInterval <= 0))
                    throw new InvalidDataException($"Blueprint '{bp.Id}' weapon '{w.Name}': Beam needs Duration and TickInterval > 0");
            }
            if (bp.Deploy is { Time: < 0 }) throw new InvalidDataException($"Blueprint '{bp.Id}': Deploy.Time < 0");
            bp.Abilities = UnitAbilities.Derive(bp);
        }
    }
}
