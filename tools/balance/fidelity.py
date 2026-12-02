#!/usr/bin/env python3
"""Drift of our unit numbers from FAF 3810 (docs/balance/README.md).

Usage (from the repo root):
    python3 -I tools/balance/fidelity.py [--unit TEXT] [--role ROLE|CLASS] [--field F] [--csv] [--top N]

Reads data/blueprints/units/*.json (their SupComId), data/factions/*.json (roles), docs/balance/role-classes.csv and
docs/balance/reference-faf3810.csv. Prints one row per unit (ours / FAF and the drift in %) and the summary: per field
the median absolute drift, the count within 2 % and over 50 %; per class the median drift of each field.
--field F lists every unit for one field, largest drift first; --csv prints the long table (unit, field, ours, FAF, ratio,
pct) instead. DPS: ours = sum of Damage x ProjectilesPerShot x shots per trigger pull (Salvo Count or Beam pulses)
(x DoT Pulses) / (1 / RateOfFire + RackReload), the sim's weapon cycle (combat.md "Weapon timing"); FAF = the rough
estimate of extract.py.
"""
import csv
import json
import re
import statistics
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
FIELDS = ["mass", "energy", "build_time", "health", "speed", "max_range", "dps", "vision", "radar", "sonar", "omni",
          "shield_hp"]
SHOWN = ["mass", "health", "max_range", "dps", "speed"]


def load_json(path):
    text = re.sub(r"^\s*//.*$", "", path.read_text(encoding="utf-8"), flags=re.M)
    return json.loads(re.sub(r",(\s*[}\]])", r"\1", text))


def read_csv(path):
    with path.open(encoding="utf-8") as f:
        return list(csv.DictReader(line for line in f if not line.startswith("#")))


def weapon_dps(w):
    """Our DPS of one weapon: damage per trigger pull (projectiles x salvo shots or beam pulses x DoT pulses) over the
    cycle 1 / RateOfFire + RackReload (Combat/CombatCatalog: Reload, SalvoCount)."""
    rof = w.get("RateOfFire", 1)
    if rof <= 0:
        return 0
    beam = w.get("Beam")
    shots = max(1, round(beam.get("Duration", 1) / beam.get("TickInterval", 0.1))) if beam else \
        max(1, (w.get("Salvo") or {}).get("Count", 1))
    return (w.get("Damage", 10) * w.get("ProjectilesPerShot", 1) * shots * (w.get("DoT") or {}).get("Pulses", 1)
            / (1 / rof + w.get("RackReload", 0)))


def ours_of(bp):
    eco, mov, intel = bp.get("Economy", {}), bp.get("Movement", {}), bp.get("Intel", {})
    weapons = [w for w in bp.get("Weapons", []) if w.get("Damage", 10) > 0]
    shield = bp.get("Shield") or {}
    return {
        "mass": eco.get("BuildCostMass", 0), "energy": eco.get("BuildCostEnergy", 0),
        "build_time": eco.get("BuildTime", 1), "health": bp.get("MaxHealth", 100), "speed": mov.get("MaxSpeed", 0),
        "max_range": max((w.get("Range", 10) for w in weapons), default=0),
        "dps": sum(weapon_dps(w) for w in weapons),
        "vision": intel.get("VisionRadius", 10), "radar": intel.get("RadarRadius", 0),
        "sonar": intel.get("SonarRadius", 0), "omni": intel.get("OmniRadius", 0),
        "shield_hp": shield.get("MaxHealth", 1000) if shield else 0,
    }


def rows():
    ref = {r["id"]: r for r in read_csv(ROOT / "docs/balance/reference-faf3810.csv")}
    classes = {r["role"]: r["class"] for r in read_csv(ROOT / "docs/balance/role-classes.csv")}
    roles = {}
    for f in sorted((ROOT / "data/factions").glob("*.json")):
        fac = load_json(f)
        roles[fac["Commander"]] = "commander"
        roles.update({bp: role for role, bp in fac["Roles"].items()})
    out = []
    for p in sorted((ROOT / "data/blueprints/units").glob("*.json")):
        bp = load_json(p)
        sid = bp.get("SupComId")
        if not sid or sid not in ref:
            continue
        role = roles.get(bp["Id"], "")
        faf = {k: float(ref[sid][k] or 0) for k in FIELDS}
        out.append({"id": bp["Id"], "supcom": sid, "faf_name": ref[sid]["name"], "role": role,
                    "class": classes.get(role, ""), "ours": ours_of(bp), "faf": faf})
    return out


def pct(ours, faf):
    return None if not ours or not faf else (ours - faf) / faf * 100.0


def fmt(v):
    return "-" if not v else (f"{v:.0f}" if abs(v) >= 100 or v == int(v) else f"{v:.1f}")


def cell(r, k):
    o, f = r["ours"][k], r["faf"][k]
    d = pct(o, f)
    return f"{fmt(o)}/{fmt(f)}" + ("" if d is None else f" {d:+.0f}%")


def main(argv):
    args = {"--unit": None, "--role": None, "--field": None, "--top": None}
    flags = set()
    it = iter(argv[1:])
    for a in it:
        if a in args:
            args[a] = next(it, None)
        elif a in ("--csv", "-h", "--help"):
            flags.add(a)
        else:
            print(f"unknown argument {a}\n{__doc__}")
            return 2
    if flags & {"-h", "--help"}:
        print(__doc__)
        return 0
    rs = rows()
    if args["--unit"]:
        rs = [r for r in rs if args["--unit"] in r["id"] or args["--unit"] == r["supcom"]]
    if args["--role"]:
        rs = [r for r in rs if args["--role"] in (r["role"], r["class"])]
    field = args["--field"]
    if field and field not in FIELDS:
        print(f"unknown field {field}; fields: {' '.join(FIELDS)}")
        return 2
    if "--csv" in flags:
        w = csv.writer(sys.stdout, lineterminator="\n")
        w.writerow(["unit", "supcom", "role", "class", "field", "ours", "faf", "ratio", "pct"])
        for r in rs:
            for k in [field] if field else FIELDS:
                o, f = r["ours"][k], r["faf"][k]
                d = pct(o, f)
                w.writerow([r["id"], r["supcom"], r["role"], r["class"], k, fmt(o), fmt(f),
                            "" if d is None else f"{o / f:.3f}", "" if d is None else f"{d:.1f}"])
        return 0
    if field:
        rs = sorted((r for r in rs if pct(r["ours"][field], r["faf"][field]) is not None),
                    key=lambda r: -abs(pct(r["ours"][field], r["faf"][field])))
        if args["--top"]:
            rs = rs[:int(args["--top"])]
        print(f"{'unit':38} {'supcom':8} {'role':22} {field} ours/FAF drift")
        for r in rs:
            print(f"{r['id']:38} {r['supcom']:8} {r['role']:22} {cell(r, field)}")
        return 0
    print(f"{'unit':38} {'supcom':8} {'role':22} " + " ".join(f"{k:>18}" for k in SHOWN))
    for r in rs:
        print(f"{r['id']:38} {r['supcom']:8} {r['role']:22} " + " ".join(f"{cell(r, k):>18}" for k in SHOWN))
    print(f"\n{len(rs)} units. Per field: n, median |drift|, within 2 %, over 50 %")
    for k in FIELDS:
        ds = [abs(d) for d in (pct(r["ours"][k], r["faf"][k]) for r in rs) if d is not None]
        if ds:
            print(f"  {k:11} n={len(ds):3}  median {statistics.median(ds):5.1f} %  within 2 %: {sum(d <= 2 for d in ds):3}"
                  f"  over 50 %: {sum(d > 50 for d in ds):3}")
    print("\nMedian drift per class (signed %, n):")
    for c in sorted({r["class"] for r in rs}):
        parts = []
        for k in SHOWN:
            ds = [d for d in (pct(r["ours"][k], r["faf"][k]) for r in rs if r["class"] == c) if d is not None]
            if ds:
                parts.append(f"{k} {statistics.median(ds):+.0f} ({len(ds)})")
        print(f"  {c:15} " + ", ".join(parts))
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
