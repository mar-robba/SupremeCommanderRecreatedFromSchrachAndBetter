# (M4) step 3: weapon rules at FA values. Usage: python3 -I m4data.py <worktree> [--dry]
# Sources: FAF 3810 spooky-db (.claude/faf/index.fat.json) weapon TargetPriorities, TurretYaw/TurretYawRange,
# Turreted/SlavedToBody, DamageFriendly, DoTPulses/DoTTime, ProjectileLifetime; per unit in .claude/faf/join.txt.
import json, sys, glob, os, re

root = sys.argv[1]
dry = "--dry" in sys.argv
U = os.path.join(root, "data/blueprints/units")

# ---- target priorities (FA lists mapped to our UnitCategory names; SUBMERSIBLE ~ "Mobile Naval AntiNaval -DirectFire",
# CRUISER ~ "Tech2 Naval AntiAir", CARRIER ~ "Tech3 Naval Factory"; ANTISHIELD / SNIPER / NUKE / ANTIMISSILE dropped)
AA = ["Tech3 Bomber", "Bomber", "Gunship", "Transport", "Air"]                      # AIR MOBILE TECH3 BOMBER|...|AIR MOBILE
AAX = ["Experimental"] + AA                                                         # EXPERIMENTAL|AIR MOBILE TECH3 BOMBER|...
FLAK = ["Experimental -Bomber", "Gunship", "Tech2 Bomber", "Tech1 Bomber", "Transport", "Bomber", "Air"]
SAM = ["Experimental", "Tech3 Bomber", "Tech3 Gunship", "Transport", "Tech2 Bomber", "Tech2 Gunship",
       "Tech3 AntiAir", "Tech1 Bomber", "Air"]
ART1 = ["Structure Experimental", "Tech3 Strategic Structure", "Tech3 Artillery Structure", "Tech3 PowerGenerator",
        "Tech3 MassFabricator", "Tech3 MassExtractor", "Tech2 PowerGenerator", "Tech2 MassExtractor", "Structure Defense",
        "Mobile Experimental", "Mobile Tech3", "Mobile Tech2"]
ART2 = ["Artillery -Tech1", "Shield Structure", "Experimental Mobile", "Tech3 PowerGenerator", "Tech2 PowerGenerator",
        "Tech3 MassExtractor", "Tech2 MassExtractor", "Tech3 Mobile", "Tech2 Mobile", "Structure Defense", "Commander",
        "Tech1 Mobile"]
ART3M = ["Artillery -Tech1", "Shield", "Structure Defense", "Tech3 Mobile", "Tech2 Mobile", "Tech1 Mobile"]
ARTH = ["Experimental Strategic", "Experimental Artillery", "Tech3 Strategic Structure", "Tech3 Artillery Structure",
        "Tech3 PowerGenerator", "Experimental Mobile", "Tech3 Structure", "Tech3 Mobile", "Structure"]
BOMB = ["Structure"]                                                                # STRUCTURE|ALLUNITS
SBOMB = ["Experimental", "Tech3 Structure", "Tech2 Structure", "Tech1 Structure"]  # TECH4|TECH3 STRUCTURE|...
TORPB = ["Tech2 Naval AntiAir", "Structure Defense AntiAir", "Tech3 Naval Factory", "Mobile Naval AntiNaval -DirectFire",
         "Tech2 Naval", "Tech3 Naval", "Mobile", "Structure Defense"]
MML = ["Structure Defense", "Shield", "Structure"]                                 # STRUCTURE DEFENSE|SNIPER|SHIELD|STRUCTURE
CRUISE_SUB = ["Tech3 Structure", "Tech2 Structure", "Tech1 Structure", "Naval Mobile"]
CRUISE_SHIP = ["Naval Mobile", "Tech3 Structure", "Tech2 Structure", "Tech1 Structure"]
SUBT = ["Mobile Naval AntiNaval -DirectFire", "Structure Defense -AntiAir", "Tech2 Mobile Naval -AntiAir", "AntiNaval", "Mobile"]
TLAUNCH = ["Mobile Naval AntiNaval -DirectFire", "Mobile DirectFire", "Mobile AntiNaval", "Structure Defense -AntiAir",
           "Mobile Tech3", "Mobile Tech2", "Mobile Tech1"]
SHIPT = ["Mobile Naval AntiNaval -DirectFire", "Mobile", "Structure Defense"]        # SUBMERSIBLE|MOBILE|(STRUCTURE*DEFENSE..)
MOBT = ["Mobile", "Structure Defense"]                                             # MOBILE|(STRUCTURE*DEFENSE-ANTIMISSILE)
MEGT = ["Mobile Naval AntiNaval -DirectFire", "Structure Defense", "Mobile"]

P = {
    ("cybran_t1_aa_turret", "Electron Flak"): AAX, ("uef_t1_aa_turret", "Flak"): AAX,
    ("cybran_t1_frigate", "Nanodart Launcher"): AA, ("uef_t1_frigate", "Linked Railgun"): AA,
    ("cybran_t1_mobile_aa", "Nanodart Launcher"): AA, ("uef_t1_mobile_aa", "AA Missile"): AA,
    ("cybran_t2_cruiser", "Nanodart Launcher"): AA, ("uef_t2_cruiser", "SAM Launcher"): AAX,
    ("cybran_t3_battleship", "Nanodart Launcher"): AA, ("uef_t3_battleship", "AA Railgun"): AA,
    ("cybran_x_megalith", "Nanodart Launcher"): AA, ("cybran_x_monkeylord", "Nanodart Launcher"): AA,
    ("uef_x_fatboy", "Flak Cannon"): AA, ("uef_x_atlantis", "SAM Launcher"): AAX,
    ("cybran_t2_aa_flak", "Flak Cannon"): FLAK, ("uef_t2_aa_flak", "Flak Cannon"): FLAK,
    ("cybran_t2_mobile_flak", "Electron Flak"): FLAK, ("uef_t2_mobile_flak", "Flak Cannon"): FLAK,
    ("cybran_t3_sam", "SAM"): SAM, ("uef_t3_sam", "SAM"): SAM,
    ("uef_t1_artillery", "Artillery Shell"): ART1, ("cybran_t1_artillery", "EMP Artillery Shell"): ART1,
    ("uef_t2_artillery_installation", "Heavy Artillery Shell"): ART2, ("cybran_t2_artillery_installation", "Heavy Artillery Shell"): ART2,
    ("uef_t3_mobile_artillery", "Heavy Artillery"): ART3M, ("cybran_t3_mobile_artillery", "Proton Artillery"): ART3M,
    ("uef_t3_heavy_artillery", "Strategic Artillery Shell"): ARTH, ("cybran_t3_heavy_artillery", "Strategic Artillery Shell"): ARTH,
    ("uef_x_mavor", "Mavor Strategic Cannon"): ARTH, ("cybran_x_scathis", "Proton Artillery"): ARTH,
    ("uef_t1_bomber", "Bomb"): BOMB, ("uef_t2_fighter_bomber", "Bomb"): BOMB,
    ("uef_t3_strategic_bomber", "Strategic Bomb"): SBOMB, ("cybran_t3_strategic_bomber", "Proton Bomb"): SBOMB,
    ("uef_t2_torpedo_bomber", "Torpedo Rack"): TORPB, ("cybran_t2_torpedo_bomber", "Nanite Torpedo Rack"): TORPB,
    ("uef_t2_mobile_missile", "Tactical Missile"): MML, ("cybran_t2_mobile_missile", "Loa Tactical Missile"): MML,
    ("uef_t3_strategic_missile_sub", "Cruise Missile Launcher"): CRUISE_SUB,
    ("uef_t3_strategic_missile_sub", "Cruise Missile Launcher (aft)"): CRUISE_SUB,
    ("cybran_t3_strategic_missile_sub", "Loa Tactical Missile Launcher"): CRUISE_SUB,
    ("uef_t2_cruiser", "Cruise Missile Launcher"): CRUISE_SHIP,
    ("uef_t1_sub", "Torpedo Launcher"): SUBT, ("cybran_t1_sub", "Nanite Torpedo"): SUBT, ("uef_x_atlantis", "Torpedo Launcher"): SUBT,
    ("uef_t1_torpedo_launcher", "Torpedo Launcher"): TLAUNCH, ("cybran_t1_torpedo_launcher", "Torpedo Launcher"): TLAUNCH,
    ("uef_t2_destroyer", "Torpedo Launcher"): SHIPT, ("cybran_t2_destroyer", "Nanite Torpedo"): SHIPT,
    ("cybran_t3_battleship", "Nanite Torpedo"): SHIPT,
    ("cybran_t3_armored_assault_bot", "Nanite Torpedo"): MOBT, ("cybran_t2_amphibious_tank", "Nanite Torpedo"): MOBT,
    ("cybran_x_megalith", "Nanite Torpedo Tubes"): MEGT,
}
# ---- FA DamageFriendly = false (only weapons with our DamageRadius > 0 are listed: on single-target weapons it does nothing)
NOFRIEND = [("uef_t1_artillery", "Artillery Shell"), ("cybran_t1_artillery", "EMP Artillery Shell"),
            ("uef_t2_aa_flak", "Flak Cannon"), ("cybran_t2_aa_flak", "Flak Cannon"),
            ("uef_t2_mobile_flak", "Flak Cannon"), ("cybran_t2_mobile_flak", "Electron Flak"),
            ("uef_t2_tactical_missile_launcher", "Tactical Cruise Missile"), ("cybran_t2_tactical_missile_launcher", "Tactical Cruise Missile"),
            ("uef_x_atlantis", "SAM Launcher")]
# ---- arcs (FA TurretYaw 0 ± TurretYawRange, symmetric only) and hull aim (FA SlavedToBody, Riotgun01)
ARC = {("uef_t1_frigate", "Gauss Cannon"): 160, ("cybran_t1_frigate", "Proton Cannon"): 160,
       ("uef_t2_destroyer", "Gauss Cannon"): 140, ("cybran_t2_destroyer", "Proton Cannon"): 145,
       ("uef_t2_cruiser", "Gauss Cannon"): 120, ("cybran_t2_cruiser", "Proton Cannon"): 135,
       ("uef_t3_battleship", "Gauss Artillery"): 140, ("cybran_t3_battleship", "Proton Cannon Battery"): 145,
       ("cybran_x_megalith", "Proton Cannon (L)"): 55, ("cybran_x_megalith", "Proton Cannon (R)"): 55,
       ("uef_t2_amphibious_tank", "Riot Gun"): 10}
HULL = [("uef_t2_amphibious_tank", "Riot Gun")]
# ---- DoT (FA DoTPulses, DoTTime; Interval = DoTTime / DoTPulses; our Damage divided by Pulses = same total per hit)
DOT = {("uef_t1_bomber", "Bomb"): (10, 4.2), ("uef_t2_fighter_bomber", "Bomb"): (10, 6),
       ("cybran_t1_sub", "Nanite Torpedo"): (5, 1), ("cybran_t1_torpedo_launcher", "Torpedo Launcher"): (5, 1),
       ("cybran_t2_torpedo_bomber", "Nanite Torpedo Rack"): (5, 1),
       ("cybran_t2_destroyer", "Nanite Torpedo"): (5, 0.5), ("cybran_t3_battleship", "Nanite Torpedo"): (5, 0.5),
       ("cybran_t3_armored_assault_bot", "Nanite Torpedo"): (5, 0.5), ("cybran_x_megalith", "Nanite Torpedo Tubes"): (5, 0.5)}
# ---- missile fuel = FA weapon ProjectileLifetime (s)
FUEL = {("cybran_t1_mobile_aa", "Nanodart Launcher"): 4.5, ("cybran_t2_cruiser", "Nanodart Launcher"): 6.5,
        ("cybran_t2_mobile_missile", "Loa Tactical Missile"): 20, ("cybran_t2_rocket_bot", "Rocket Pack"): 5,
        ("cybran_t3_air_superiority", "Nanodart Missiles"): 3, ("cybran_t3_heavy_gunship", "Nanodart Launcher"): 2.4,
        ("cybran_t3_sam", "SAM"): 4, ("cybran_t3_strategic_missile_sub", "Loa Tactical Missile Launcher"): 50,
        ("cybran_x_monkeylord", "Nanodart Launcher"): 7, ("cybran_x_soul_ripper", "Nanodart Launcher"): 7,
        ("uef_t2_cruiser", "Cruise Missile Launcher"): 20, ("uef_t2_cruiser", "SAM Launcher"): 4,
        ("uef_t2_mobile_missile", "Tactical Missile"): 20, ("uef_t3_sam", "SAM"): 6,
        ("uef_t3_strategic_missile_sub", "Cruise Missile Launcher"): 50,
        ("uef_t3_strategic_missile_sub", "Cruise Missile Launcher (aft)"): 50, ("uef_x_atlantis", "SAM Launcher"): 6}

cats = {}
for p in glob.glob(os.path.join(U, "*.json")):
    cats[os.path.basename(p)[:-5]] = set(c.lower() for c in json.load(open(p)).get("Categories", []))
for lst in {tuple(v) for v in P.values()}:
    for e in lst:
        req = [t.lower() for t in e.split() if not t.startswith("-")]
        exc = [t[1:].lower() for t in e.split() if t.startswith("-")]
        n = sum(1 for c in cats.values() if all(r in c for r in req) and not any(x in c for x in exc))
        if n == 0: print("WARN entry matches no unit:", e)

want = {}
def add(key, k, v):
    want.setdefault(key, {})[k] = v
for key, v in P.items(): add(key, "TargetPriorities", v)
for key in NOFRIEND: add(key, "DamageFriendly", False)
for key, a in ARC.items(): add(key, "YawMin", -a); add(key, "YawMax", a)
for key in HULL: add(key, "HullAimed", True)
for key, f in FUEL.items(): add(key, "FuelTime", f)

changed = 0
for path in sorted(glob.glob(os.path.join(U, "*.json"))):
    uid = os.path.basename(path)[:-5]
    text = open(path, encoding="utf-8").read()
    obj = json.loads(text)
    ws = obj.get("Weapons") or []
    names = [w.get("Name") for w in ws]
    assert len(names) == len(set(names)), uid
    edits = {}
    for w in ws:
        key = (uid, w["Name"])
        e = dict(want.pop(key, {}))
        if w.get("DamageRadius", 0) > 0 and w.get("ProjectileVisual") != "nuke": e["DamageFalloff"] = 0
        if key in DOT:
            n, t = DOT.pop(key)
            e["DoT"] = {"Pulses": n, "Interval": round(t / n, 3)}
            e["Damage"] = round(w["Damage"] / n, 2)
        if e: edits[w["Name"]] = e
    if not edits: continue
    wi = text.index('"Weapons"')
    for name, e in edits.items():
        tag = '"Name": ' + json.dumps(name, ensure_ascii=False)
        i = text.index(tag, wi)
        ls = text.rindex("\n", 0, i) + 1
        indent = text[ls:i]
        le = text.index("\n", i)
        inline = text[i + len(tag) + 1:le].strip() != ""
        assert text[i + len(tag)] == ",", (uid, name)
        if "Damage" in e:  # replace the number of the weapon's own Damage (the first after its Name)
            m = re.compile(r'"Damage": (-?[0-9.]+)').search(text, i)
            text = text[:m.start(1)] + json.dumps(e.pop("Damage")) + text[m.end(1):]
            le = text.index("\n", i)
        if inline:
            at = i + len(tag) + 1
            ins = "".join(" " + json.dumps(k) + ": " + json.dumps(v, ensure_ascii=False) + "," for k, v in e.items())
            text = text[:at] + ins + text[at:]
        else:
            ins = "".join("\n" + indent + json.dumps(k) + ": " + json.dumps(v, ensure_ascii=False) + "," for k, v in e.items())
            text = text[:le] + ins + text[le:]
    try: new = json.loads(text)
    except Exception: print(uid); print(text[800:1100]); raise
    for w in new["Weapons"]:
        assert w.get("Name") in names
    changed += 1
    if not dry: open(path, "w", encoding="utf-8").write(text)
assert not want, ("unmatched", list(want))
assert not DOT, ("unmatched DoT", list(DOT))
print("files changed", changed)
