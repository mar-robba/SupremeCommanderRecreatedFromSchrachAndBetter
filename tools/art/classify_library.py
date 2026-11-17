#!/usr/bin/env python3
"""Classify the texture library (offline): image metrics on the thumbnails + tags -> class, catalog and contact sheets
(DEV_GUIDE "Texture library and detail atlas").

  python3 -I tools/art/classify_library.py [--lib DIR]

Writes <lib>/catalog.csv, a copy in tools/art/library_catalog.csv, and <lib>/sheets/<class>.png (numbered thumbnails;
the number is the `sheet_no` column). Class = best tag score (CLASS_WORDS, matched on tags, name and the CamelCase
words of the id) plus metric boosts; `class_override` in tools/art/shortlist.json wins (manual verdict from the sheets).
Metrics (128 px grey): mean, contrast = std, sat = mean HSV saturation, edges = share of strong gradients,
axis = gradient energy within 10 deg of the x/y axes, h2/h4/h6 = 2/4/6-fold harmonics of the gradient orientation
(streaks / square grids / hexagons), peak = strongest periodic peak of the power spectrum (share of power).
"""
import csv, json, os, re, sys
import numpy as np
from PIL import Image, ImageDraw, ImageFont

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import fetch_library as F  # noqa: E402  (metadata loader only; no network here)

HERE = os.path.dirname(os.path.abspath(__file__))
CLASSES = ["panels_large", "panels_fine", "vents_grilles", "deck_tread", "hex_tech", "metal_grain", "paint_wear",
           "grime_streaks", "mechanical", "track_links", "other"]
# word -> {class: weight}; words are matched as whole tags or id/name words.
CLASS_WORDS = {
    "panels_large": {"metal plates": 3, "metalplates": 3, "plates": 2, "plate": 1, "sheet metal": 2, "sheetmetal": 3,
                     "metal sheet": 2, "corrugated": 2, "corrugatedsteel": 3, "panel": 2, "panels": 2, "armor": 3,
                     "riveted": 2, "rivets": 2},
    "panels_fine": {"tiles": 1, "square tiles": 2, "grid": 1, "tiled": 1, "sci-fi": 2, "scifi": 2, "futuristic": 2,
                    "pattern": 1},
    "vents_grilles": {"grate": 4, "grating": 4, "grill": 4, "grille": 4, "mesh": 3, "perforated": 4, "vent": 4,
                      "louver": 4, "fence": 3, "chainmail": 3, "walkway": 2, "metalwalkway": 3, "chain link": 3},
    "deck_tread": {"diamond plate": 5, "diamondplate": 5, "diamond": 2, "tread": 3, "anti slip": 4, "checker": 3},
    "hex_tech": {"hexagon": 4, "hex": 4, "hexagonal": 4, "honeycomb": 4, "circuit": 3, "solar": 2, "solarpanel": 3,
                 "tech": 2},
    "metal_grain": {"brushed": 3, "scratched": 1, "scratches": 2, "metal": 1, "steel": 1, "iron": 1, "aluminium": 2,
                    "aluminum": 2, "silver": 1, "foil": 2, "bare metal": 3},
    "paint_wear": {"painted metal": 4, "paintedmetal": 4, "painted": 2, "paint": 2, "chipped": 3, "peeling": 3,
                   "flaking": 3},
    "grime_streaks": {"smear": 4, "smudge": 3, "fingerprints": 3, "stain": 3, "stained": 2, "leak": 4, "dirt": 1,
                      "dirty": 1, "grunge": 3, "surface imperfections": 4, "surfaceimperfections": 4,
                      "imperfections": 2, "rust": 2, "rusty": 2, "rusted": 2, "streaks": 4},
    "mechanical": {"pipe": 3, "pipes": 3, "cable": 3, "cables": 3, "wire": 2, "machine": 3, "greeble": 4, "bolt": 2,
                   "bolts": 2},
    "track_links": {"tank track": 5, "caterpillar": 5, "tire": 2, "tyre": 2, "track": 2},
}
OFF_TOPIC = {"wood", "fabric", "ground", "rock", "bark", "leather", "planks", "moss", "grass", "concrete", "plaster",
             "marble", "porcelain", "styrofoam", "paper", "cardboard", "carpet"}


def words_of(m):
    ws = set(m["tags"]) | {m["name"].lower()}
    ws |= {w.lower() for w in re.findall(r"[A-Z][a-z]+|[a-z]+", m["id"])}
    ws.add(re.sub(r"[\d_]+[a-z]?$", "", m["id"]).lower().replace("_", ""))
    ws |= set(m["id"].lower().split("_"))
    return ws


def _img(path, sphere):
    im = Image.open(path).convert("RGB")
    if sphere:  # sphere render: keep the nearly flat centre
        w, h = im.size
        im = im.crop((w * 0.3, h * 0.3, w * 0.7, h * 0.7))
    return np.asarray(im.resize((128, 128), Image.BILINEAR), np.float32) / 255


def metrics(path, lib, key):
    """Colour metrics from the flat colour preview, structure metrics from the flat height (or the height integrated
    from the normal map); without flat previews (not fetched) both from the centre of the sphere thumbnail."""
    fc, fh, fn = (os.path.join(lib, "flat", f"{key}__{n}.png") for n in ("color", "height", "normal"))
    a = _img(fc, False) if os.path.exists(fc) else _img(path, True)
    g = a @ np.array([0.299, 0.587, 0.114], np.float32)
    mx, mn = a.max(2), a.min(2)
    sat = float(np.mean((mx - mn) / np.maximum(mx, 1e-3)))
    if os.path.exists(fh):
        g = _img(fh, False)[..., 0]
    elif os.path.exists(fn):
        import texgen
        g = texgen.height_from_normal(_img(fn, False))
        g = (g - g.min()) / (np.ptp(g) + 1e-6)
    gy, gx = np.gradient(g)
    mag2 = gx * gx + gy * gy
    th = np.arctan2(gy, gx)
    w = mag2.sum() + 1e-9
    hn = {n: float(abs((mag2 * np.exp(1j * n * th)).sum()) / w) for n in (2, 4, 6)}
    ang = np.abs(((th + np.pi / 4) % (np.pi / 2)) - np.pi / 4)
    axis = float(mag2[ang < np.radians(10)].sum() / w)
    edges = float(np.mean(np.sqrt(mag2) > 0.08))
    win = np.outer(np.hanning(128), np.hanning(128))
    p = np.abs(np.fft.fftshift(np.fft.fft2((g - g.mean()) * win))) ** 2
    yy, xx = np.mgrid[-64:64, -64:64]
    p[(xx * xx + yy * yy) < 16] = 0
    peak = float(np.sort(p.ravel())[-4:].sum() / (p.sum() + 1e-9))
    return dict(mean=float(g.mean()), contrast=float(g.std()), sat=sat, edges=edges, axis=axis,
                h2=hn[2], h4=hn[4], h6=hn[6], peak=peak)


def classify(ws, mt):
    sc = {c: 0.0 for c in CLASSES}
    for c, d in CLASS_WORDS.items():
        for wd, wt in d.items():
            if wd in ws:
                sc[c] += wt
    if mt["h6"] > 0.25 and mt["h4"] < 0.2:
        sc["hex_tech"] += 2
    if mt["axis"] > 0.45 and mt["h4"] > 0.25:
        sc["panels_fine" if mt["edges"] > 0.12 else "panels_large"] += 1.5
    if mt["h2"] > 0.35 and mt["contrast"] < 0.12:
        sc["metal_grain"] += 1.5
    if mt["sat"] > 0.35 and mt["contrast"] > 0.12:
        sc["paint_wear"] += 1
    if ws & OFF_TOPIC and sc["deck_tread"] + sc["vents_grilles"] + sc["panels_large"] < 3:
        return "other", 0.0
    best = max(CLASSES[:-1], key=lambda c: sc[c])
    return (best, sc[best]) if sc[best] >= 1.5 else ("other", sc[best])


def sheet(name, items, path, cols=12, tile=128):
    font = ImageFont.load_default(11)
    rows = (len(items) + cols - 1) // cols
    im = Image.new("RGB", (cols * (tile + 4), 18 + rows * (tile + 16)), (24, 24, 28))
    d = ImageDraw.Draw(im)
    d.text((4, 3), f"{name}  ({len(items)})", fill=(255, 220, 120), font=font)
    for i, (no, key, thumb) in enumerate(items):
        x, y = (i % cols) * (tile + 4), 18 + (i // cols) * (tile + 16)
        try:
            im.paste(Image.open(thumb).convert("RGB").resize((tile, tile), Image.BILINEAR), (x + 2, y))
        except Exception:
            pass
        d.text((x + 2, y + tile + 1), f"{no} {key.split('__')[1][:17]}", fill=(230, 230, 230), font=font)
    im.save(path)


def main(lib):
    meta = F.load_meta()
    sl_path = os.path.join(HERE, "shortlist.json")
    short = {e["source"] + "__" + e["id"]: e for e in (json.load(open(sl_path)) if os.path.exists(sl_path) else [])}
    rows = []
    for fn in sorted(os.listdir(os.path.join(lib, "thumbs"))):
        k = fn[:-4]
        if k not in meta:
            continue
        m, mt = meta[k], metrics(os.path.join(lib, "thumbs", fn), lib, k)
        cls, score = classify(words_of(m), mt)
        e = short.get(k, {})
        cls = e.get("class_override") or e.get("class") or cls
        rows.append(dict(id=m["id"], source=m["source"], url=m["url"], licence=F.LICENCE[m["source"]], name=m["name"],
                         **{"class": cls}, score=round(score, 1), tags=";".join(m["tags"]),
                         **{k2: round(v, 3) for k2, v in mt.items()},
                         shortlisted=int(k in short), note=e.get("why", ""), thumb=fn))
    os.makedirs(os.path.join(lib, "sheets"), exist_ok=True)
    for c in CLASSES:
        rs = sorted([r for r in rows if r["class"] == c], key=lambda r: (-r["score"], r["id"]))
        for i, r in enumerate(rs):
            r["sheet_no"] = f"{c[:2]}{i}"
        if rs:
            sheet(c, [(r["sheet_no"], r["source"] + "__" + r["id"], os.path.join(lib, "thumbs", r["thumb"]))
                      for r in rs], os.path.join(lib, "sheets", c + ".png"))
    cols = ["id", "source", "url", "licence", "name", "class", "sheet_no", "score", "tags", "mean", "contrast", "sat",
            "edges", "axis", "h2", "h4", "h6", "peak", "shortlisted", "note"]
    for p in (os.path.join(lib, "catalog.csv"), os.path.join(HERE, "library_catalog.csv")):
        with open(p, "w", newline="") as f:
            wr = csv.DictWriter(f, cols, extrasaction="ignore")
            wr.writeheader()
            wr.writerows(sorted(rows, key=lambda r: (r["class"], r["sheet_no"])))
    from collections import Counter
    cc = Counter((r["class"], r["source"]) for r in rows)
    for c in CLASSES:
        print(f"  {c:14s} ambientcg {cc[(c, 'ambientcg')]:4d}  polyhaven {cc[(c, 'polyhaven')]:4d}")
    print(f"  total {len(rows)}, shortlisted {sum(r['shortlisted'] for r in rows)}")


if __name__ == "__main__":
    a = sys.argv[1:]
    main(a[a.index("--lib") + 1] if "--lib" in a else F.LIB)
