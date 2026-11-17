#!/usr/bin/env python3
"""Fetch the CC0 texture library for the unit detail atlas (the only network tool of tools/art; DEV_GUIDE
"Texture library and detail atlas").

  python3 -I tools/art/fetch_library.py [--lib DIR] [meta] [thumbs] [full]

No step = all three. Sources: ambientCG (CC0) and Poly Haven (CC0); nothing else.
  meta    all material metadata -> <lib>/meta/{ambientcg,polyhaven}.json (+ polyhaven_files/<id>.json for finalists)
  thumbs  256 px thumbnails of the candidates -> <lib>/thumbs/<source>__<id>.png. Candidates = ids of
          tools/art/library_catalog.csv when it exists (re-fetch), plus every asset whose tags/name match KEYWORDS.
  full    1K maps of the finalists (tools/art/shortlist.json) -> <lib>/raw/<source>/<id>/ (zip extracted, images only)
Downloads are untrusted data: images are only opened with PIL/numpy by the other scripts, nothing is executed.
"""
import csv, io, json, os, re, sys, time, urllib.request, zipfile
from concurrent.futures import ThreadPoolExecutor

HERE = os.path.dirname(os.path.abspath(__file__))
LIB = "/run/media/marco/docs2RTS/art-library"
UA = {"User-Agent": "rts-texture-fetch/1.0"}
LICENCE = {"ambientcg": "CC0-1.0 (ambientcg.com/license)", "polyhaven": "CC0-1.0 (polyhaven.com/license)"}
# A material is a candidate when one of these words is in its tags, categories or name (lower case).
KEYWORDS = ["metal", "steel", "iron", "alumin", "plate", "panel", "sci-fi", "scifi", "sci fi", "futur", "tech",
            "grate", "grating", "grill", "mesh", "perforat", "vent", "louv", "fence", "chain", "diamond", "tread",
            "anti slip", "non slip", "checker", "hex", "honeycomb", "rivet", "bolt", "rust", "paint", "chipped",
            "peel", "scratch", "brushed", "corrugat", "sheet", "pipe", "cable", "wire", "machine", "industrial",
            "carbon fiber", "carbon fibre", "rubber", "track", "tire", "tyre", "grime", "dirt", "stain", "leak",
            "smear", "streak", "grunge", "decal", "camo", "military", "armor", "armour", "hexagon", "imperfection",
            "fingerprint", "smudge", "grid", "tiles", "plastic", "solar", "foil", "ceramic"]
SKIP = ["wood", "fabric", "leather", "food", "ground", "grass", "rock", "gravel", "planks", "bark", "moss", "snow",
        "brick", "paving", "pavement", "marble", "plaster", "asphalt", "road", "stone", "mosaic", "clay", "lunar",
        "bathroom", "kitchen", "pool", "roofing", "terracotta", "carpet", "wicker", "sand", "soil", "concrete"]


def get(url, tries=3):
    for t in range(tries):
        try:
            with urllib.request.urlopen(urllib.request.Request(url, headers=UA), timeout=60) as r:
                return r.read()
        except Exception as e:  # network hiccup: retry politely
            if t == tries - 1:
                print("  fail", url, e)
                return None
            time.sleep(2 + 3 * t)


def lib_path(*p):
    return os.path.join(LIB, *p)


def step_meta():
    os.makedirs(lib_path("meta"), exist_ok=True)
    assets, url = [], ("https://ambientcg.com/api/v2/full_json?type=Material&limit=250&offset=0"
                       "&include=tagData,displayData,downloadData,imageData")
    while url:
        d = json.loads(get(url))
        assets += d["foundAssets"]
        url = d.get("nextPageHttp") or None
        print(f"  ambientCG {len(assets)}/{d['numberOfResults']}")
        time.sleep(0.5)
    json.dump(assets, open(lib_path("meta", "ambientcg.json"), "w"))
    ph = json.loads(get("https://api.polyhaven.com/assets?t=textures"))
    json.dump(ph, open(lib_path("meta", "polyhaven.json"), "w"))
    print(f"  Poly Haven {len(ph)}")


def load_meta():
    """-> {key: dict(source, id, name, tags, url, thumb)} for every material of both sources."""
    out = {}
    for a in json.load(open(lib_path("meta", "ambientcg.json"))):
        tags = sorted(set([t.lower() for t in a.get("tags") or []] + [(a.get("displayCategory") or "").lower()]))
        out["ambientcg__" + a["assetId"]] = dict(
            source="ambientcg", id=a["assetId"], name=a.get("displayName") or a["assetId"], tags=tags,
            url="https://ambientcg.com/view?id=" + a["assetId"], thumb=(a.get("previewImage") or {}).get("256-PNG"),
            downloads=a.get("downloadFolders"))
    for k, a in json.load(open(lib_path("meta", "polyhaven.json"))).items():
        tags = sorted(set([t.lower() for t in (a.get("tags") or []) + (a.get("categories") or [])]))
        out["polyhaven__" + k] = dict(source="polyhaven", id=k, name=a.get("name", k), tags=tags,
                                      url="https://polyhaven.com/a/" + k,
                                      thumb=f"https://cdn.polyhaven.com/asset_img/thumbs/{k}.png?height=256")
    return out


def is_candidate(m):
    text = " ".join(m["tags"] + [m["name"].lower(), m["id"].lower()])
    hit = any(k in text for k in KEYWORDS)
    metalish = any(k in text for k in ["metal", "steel", "iron", "alumin", "rust", "sci-fi", "scifi", "panel",
                                        "plate", "grate", "diamond", "tread", "hexagon", "imperfection", "smear"])
    return hit and (metalish or not any(s in text for s in SKIP))


def catalog_ids():
    p = os.path.join(HERE, "library_catalog.csv")
    if not os.path.exists(p):
        return set()
    return {r["source"] + "__" + r["id"] for r in csv.DictReader(open(p))}


def step_thumbs():
    meta = load_meta()
    keys = sorted(catalog_ids() | {k for k, m in meta.items() if is_candidate(m)})
    os.makedirs(lib_path("thumbs"), exist_ok=True)
    todo = [k for k in keys if k in meta and meta[k]["thumb"] and not os.path.exists(lib_path("thumbs", k + ".png"))]
    print(f"  candidates {len(keys)}, thumbnails to fetch {len(todo)}")

    def one(k):
        b = get(meta[k]["thumb"])
        if b and b[:8] == b"\x89PNG\r\n\x1a\n" or (b and b[:3] == b"\xff\xd8\xff"):
            open(lib_path("thumbs", k + ".png"), "wb").write(b)
    with ThreadPoolExecutor(4) as ex:
        list(ex.map(one, todo))
    # Flat previews for the image metrics (the thumbnails are sphere renders): colour + height (ambientCG surface
    # previews) or colour + GL normal (Poly Haven 1k maps), stored downscaled to 256 px PNG in <lib>/flat/.
    os.makedirs(lib_path("flat"), exist_ok=True)
    todo = [k for k in keys if k in meta and not os.path.exists(lib_path("flat", k + "__color.png"))]
    print(f"  flat previews to fetch {len(todo)}")

    def save256(b, path):
        from PIL import Image
        try:
            Image.open(io.BytesIO(b)).convert("RGB").resize((256, 256), Image.LANCZOS).save(path)
        except Exception as e:
            print("  bad image", path, e)

    def flat(k):
        m = meta[k]
        if m["source"] == "ambientcg":
            base = f"https://f003.backblazeb2.com/file/ambientCG-Web/media/surface-preview/{m['id']}/{m['id']}_SQ_"
            urls = {"height": base + "Displacement.jpg", "color": base + "Color.jpg"}
        else:
            fj = get("https://api.polyhaven.com/files/" + m["id"])
            files = json.loads(fj) if fj else {}
            urls = {n: ((files.get(mp) or {}).get("1k") or {}).get("jpg", {}).get("url")
                    for n, mp in (("normal", "nor_gl"), ("color", "Diffuse"))}
        for n, u in urls.items():  # colour last: its file marks the asset as done
            b = get(u) if u else None
            if b:
                save256(b, lib_path("flat", f"{k}__{n}.png"))
    with ThreadPoolExecutor(4) as ex:
        list(ex.map(flat, todo))


IMG = re.compile(r"\.(png|jpe?g)$", re.I)


def safe_extract(zbytes, dest):
    with zipfile.ZipFile(io.BytesIO(zbytes)) as z:
        for n in z.namelist():
            base = os.path.basename(n)
            if IMG.search(base) and "/" not in base and not base.startswith("."):
                open(os.path.join(dest, base), "wb").write(z.read(n))


def step_full():
    meta = load_meta()
    short = json.load(open(os.path.join(HERE, "shortlist.json")))
    for e in short:
        k = e["source"] + "__" + e["id"]
        dest = lib_path("raw", e["source"], e["id"])
        if os.path.isdir(dest) and any(IMG.search(f) for f in os.listdir(dest)):
            continue
        os.makedirs(dest, exist_ok=True)
        m = meta[k]
        if e["source"] == "ambientcg":
            try:
                dl = m["downloads"]["default"]["downloadFiletypeCategories"]["zip"]["downloads"]
                by = {d["attribute"]: d["downloadLink"] for d in dl}
            except (TypeError, KeyError):  # metadata without download list: the documented direct link
                by = {"1K-JPG": f"https://ambientcg.com/get?file={e['id']}_1K-JPG.zip"}
            b = get(by.get("1K-JPG") or by.get("1K-PNG") or "")
            if b:
                safe_extract(b, dest)
        else:
            fj = get("https://api.polyhaven.com/files/" + e["id"])
            if not fj:
                continue
            os.makedirs(lib_path("meta", "polyhaven_files"), exist_ok=True)
            open(lib_path("meta", "polyhaven_files", e["id"] + ".json"), "wb").write(fj)
            files = json.loads(fj)
            for mp in ["Diffuse", "nor_gl", "Rough", "AO", "Displacement", "Metal"]:
                res = (files.get(mp) or {}).get("1k") or {}
                f = res.get("png" if mp == "Displacement" else "jpg") or res.get("jpg") or res.get("png")
                if f:
                    b = get(f["url"])
                    if b:
                        open(os.path.join(dest, f"{e['id']}_{mp}_1k." + f["url"].rsplit(".", 1)[1]), "wb").write(b)
        print("  full", k, sum(os.path.getsize(os.path.join(dest, f)) for f in os.listdir(dest)) // 1024, "KB")
        time.sleep(0.3)


if __name__ == "__main__":
    args = sys.argv[1:]
    if "--lib" in args:
        i = args.index("--lib")
        LIB = args[i + 1]
        del args[i:i + 2]
    steps = args or ["meta", "thumbs", "full"]
    for s in steps:
        print(s)
        {"meta": step_meta, "thumbs": step_thumbs, "full": step_full}[s]()
