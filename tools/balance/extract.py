#!/usr/bin/env python3
"""One-off: the FAF unit database JSON -> docs/balance/reference-faf3810.csv (docs/balance/README.md).

Usage (from the repo root; the JSON is untrusted data, downloaded into its own directory, never run):
    python3 -I tools/balance/extract.py <index.fat.json> [out.csv]

Keeps the UEF and Cybran units (SC1 + FA + DL + FAF), numbers only, one row per unit, sorted by SupCom id.
Weapons are flattened: the main weapon (highest estimated DPS), the count of combat weapons and their total DPS;
a weapon the database lists once with WeaponNumber n (n identical turrets, e.g. the Summit's three Gauss cannons)
counts n times in both (U4).
The DPS estimate is rough (FAF salvos, racks, beams and DoT; see dps() below), the same rules for every unit.
"""
import csv
import json
import math
import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
DEFAULT_OUT = ROOT / "docs" / "balance" / "reference-faf3810.csv"
FACTIONS = {"UEF": "uef", "Cybran": "cybran"}

COLUMNS = ["id", "name", "faction", "tech", "kind", "product", "mass", "energy", "build_time", "health", "regen",
           "speed", "max_range", "weapons", "dps", "main_weapon", "main_damage", "main_rof", "main_salvo", "main_dps",
           "vision", "radar", "sonar", "omni", "shield_hp", "shield_size", "footprint_x", "footprint_z",
           "size_x", "size_z"]

KIND_BY_MOTION = {"RULEUMT_Land": "land", "RULEUMT_Amphibious": "amphibious", "RULEUMT_AmphibiousFloating": "amphibious",
                  "RULEUMT_Hover": "hover", "RULEUMT_Water": "naval", "RULEUMT_SurfacingSub": "sub",
                  "RULEUMT_Air": "air"}
NOT_COMBAT = {"Death", "Teleport", "Defense"}


def num(v):
    """Diff-friendly number: integers without a dot, others with at most 3 decimals; None/0 -> ''."""
    if v is None:
        return ""
    v = float(v)
    if v == 0:
        return ""
    if abs(v - round(v)) < 1e-6:
        return str(int(round(v)))
    return f"{v:.3f}".rstrip("0").rstrip(".")


def combat_weapon(w):
    """A weapon that deals damage in a fight: not a death / teleport / anti-missile weapon, a dummy, Overcharge
    or an enhancement weapon."""
    if w.get("WeaponCategory") in NOT_COMBAT or w.get("DummyWeapon") or w.get("FireOnDeath"):
        return False
    if w.get("OverChargeWeapon") or w.get("EnabledByEnhancement"):
        return False
    label = (w.get("Label") or "").lower()
    # "death" names death weapons (DeathWeapon, SpiderDeath, DeathImpact), not the Novax satellite's
    # OrbitalDeathLaserWeapon, its only gun (U4).
    if ("death" in label and "laser" not in label) or "dummy" in label or "overcharge" in label:
        return False
    return shot_damage(w) > 0


def shot_damage(w):
    """Damage of one projectile / beam pulse: Damage x DoT pulses + initial damage; nukes: both rings."""
    if w.get("NukeWeapon"):
        return (w.get("NukeInnerRingDamage") or 0) + (w.get("NukeOuterRingDamage") or 0)
    pulses = w.get("DoTPulses") or 1
    return (w.get("Damage") or 0) * pulses + (w.get("InitialDamage") or 0)


def shots_per_cycle(w):
    """Projectiles (or beam pulses) per firing cycle: muzzle salvo x racks firing together; beams: pulses per beam."""
    racks = len(w.get("RackBones") or []) or 1
    shots = (w.get("MuzzleSalvoSize") or 1) * (racks if w.get("RackFireTogether") else 1)
    tick = 0.1 + (w.get("BeamCollisionDelay") or 0)
    if w.get("ContinuousBeam"):
        return 1
    if (w.get("BeamLifetime") or 0) > 0:
        shots *= max(1, math.floor(w["BeamLifetime"] / tick + 1e-6))
    return shots


def cycle_seconds(w):
    """Seconds per firing cycle: 1 / RateOfFire on the 0.1 s tick, plus rack salvo charge and reload."""
    rof = w.get("RateOfFire") or 1
    if w.get("ContinuousBeam"):
        return 0.1 + (w.get("BeamCollisionDelay") or 0)
    cycle = max(0.1, round(10.0 / rof) / 10.0)
    return cycle + (w.get("RackSalvoChargeTime") or 0) + (w.get("RackSalvoReloadTime") or 0)


def dps(w):
    return shot_damage(w) * shots_per_cycle(w) / cycle_seconds(w)


def copies(w):
    """Identical weapons the database lists once (WeaponNumber, e.g. 3 for the Summit's Gauss turrets)."""
    return w.get("WeaponNumber") or 1


def tech_of(cats):
    for cat, t in (("EXPERIMENTAL", 4), ("TECH3", 3), ("TECH2", 2), ("TECH1", 1)):
        if cat in cats:
            return t
    if "SUBCOMMANDER" in cats:
        return 3
    return 1


def row_of(u):
    cats = {c for c in u.get("Categories") or [] if c}
    gen = u.get("General") or {}
    eco = u.get("Economy") or {}
    phys = u.get("Physics") or {}
    dfn = u.get("Defense") or {}
    intel = u.get("Intel") or {}
    shield = dfn.get("Shield") or {}
    foot = u.get("Footprint") or {}
    structure = "STRUCTURE" in cats
    kind = "structure" if structure else KIND_BY_MOTION.get(phys.get("MotionType"), "other")
    speed = None
    if not structure:
        speed = (u.get("Air") or {}).get("MaxAirspeed") if kind == "air" else phys.get("MaxSpeed")
    weapons = [w for w in u.get("Weapon") or [] if combat_weapon(w)]
    main = max(weapons, key=dps) if weapons else None
    name = re.sub(r"<LOC[^>]*>", "", gen.get("UnitName") or u.get("Description") or "").strip()
    product = next((c[len("PRODUCT"):] for c in sorted(cats) if c.startswith("PRODUCT")), "FAF")
    return {
        "id": u["Id"].lower(), "name": name, "faction": FACTIONS[gen["FactionName"]], "tech": tech_of(cats),
        "kind": kind, "product": product,
        "mass": num(eco.get("BuildCostMass")), "energy": num(eco.get("BuildCostEnergy")),
        "build_time": num(eco.get("BuildTime")), "health": num(dfn.get("MaxHealth")), "regen": num(dfn.get("RegenRate")),
        "speed": num(speed), "max_range": num(max((w.get("MaxRadius") or 0 for w in weapons), default=0)),
        "weapons": num(sum(copies(w) for w in weapons)), "dps": num(sum(dps(w) * copies(w) for w in weapons)),
        "main_weapon": re.sub(r"<LOC[^>]*>", "", (main.get("DisplayName") or main.get("Label") or "")) if main else "",
        "main_damage": num(shot_damage(main)) if main else "", "main_rof": num(main.get("RateOfFire")) if main else "",
        "main_salvo": num(shots_per_cycle(main)) if main else "", "main_dps": num(dps(main)) if main else "",
        "vision": num(intel.get("VisionRadius")), "radar": num(intel.get("RadarRadius")),
        "sonar": num(intel.get("SonarRadius")), "omni": num(intel.get("OmniRadius")),
        "shield_hp": num(shield.get("ShieldMaxHealth")), "shield_size": num(shield.get("ShieldSize")),
        "footprint_x": num(foot.get("SizeX")), "footprint_z": num(foot.get("SizeZ")),
        "size_x": num(u.get("SizeX")), "size_z": num(u.get("SizeZ")),
    }


def main(argv):
    if len(argv) < 2:
        print(__doc__)
        return 2
    data = json.loads(Path(argv[1]).read_text(encoding="utf-8"))
    out = Path(argv[2]) if len(argv) > 2 else DEFAULT_OUT
    rows = [row_of(u) for u in data["units"] if (u.get("General") or {}).get("FactionName") in FACTIONS]
    rows.sort(key=lambda r: r["id"])
    out.parent.mkdir(parents=True, exist_ok=True)
    with out.open("w", encoding="utf-8", newline="") as f:
        f.write(f"# FAF unit database, balance version {data.get('version')}: UEF and Cybran units, numbers only "
                f"(docs/balance/README.md; tools/balance/extract.py)\n")
        w = csv.DictWriter(f, fieldnames=COLUMNS, lineterminator="\n")
        w.writeheader()
        w.writerows(rows)
    print(f"{out}: {len(rows)} units, balance {data.get('version')}")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
