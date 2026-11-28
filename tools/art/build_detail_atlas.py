#!/usr/bin/env python3
"""Build the unit detail atlas from tools/art/detail_manifest.json (offline, deterministic; DEV_GUIDE "Texture library
and detail atlas").

  python3 -I tools/art/build_detail_atlas.py [--lib DIR] [--only name,name]

Output: data/textures/units/detail.png (RGBA8, layers of 512x512 stacked vertically, N <= 32), detail.json (per layer:
index, name, class, alpha, tileWorld, sources, seam) and detail_preview.png (per layer: R G / B A, and a lit 2x2 tiling).
Channels: R = albedo detail (mean 0.5, shader multiplies colour by ~2R), G = height (mean 0.5), B = cavity/AO (1 = open),
A = mask by "alpha": wear (bare metal shows), emissive, decal, none (= 1).
Layer kinds: "procedural" (texgen.GENERATORS[gen](seed, **params)) or "photo" (a shortlisted CC0 asset in
<lib>/raw/<source>/<id>/, read only as image data).
"""
import glob, json, os, re, sys
import numpy as np
from PIL import Image, ImageDraw, ImageFont

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import texgen as T  # noqa: E402
import fetch_library as F  # noqa: E402  (paths and licence strings only)

ROOT = os.path.dirname(os.path.dirname(HERE))
OUT = os.path.join(ROOT, "data", "textures", "units")
LAYER = 512


def load(path, mode="L"):
    im = Image.open(path).convert(mode)
    if im.size != (T.N, T.N):
        im = im.resize((T.N, T.N), Image.LANCZOS)
    return np.asarray(im, np.float32) / 255


def find(d, *pats):
    for p in pats:
        hits = sorted(f for f in glob.glob(os.path.join(d, "*")) if re.search(p, os.path.basename(f), re.I))
        if hits:
            return hits[0]
    return None


def photo(L, lib):
    d = os.path.join(lib, "raw", L["source"], L["id"])
    col = find(d, r"_Color\.", r"_Diffuse_")
    disp = find(d, r"_Displacement")
    nrm = find(d, r"_NormalGL\.", r"_nor_gl_")
    ao = find(d, r"_AmbientOcclusion\.", r"_AO_")
    met = find(d, r"_Metalness\.", r"_Metal_")
    if not col:
        raise SystemExit(f"missing colour map in {d} (run fetch_library.py full)")
    crop = L.get("crop")  # [fx, fy, fsize] in fractions of the image

    def prep(p, mode="L"):
        im = Image.open(p).convert(mode)
        if crop:
            w, h = im.size
            im = im.crop((int(crop[0] * w), int(crop[1] * h), int((crop[0] + crop[2]) * w), int((crop[1] + crop[2]) * h)))
        im = im.resize((T.N, T.N), Image.LANCZOS)
        a = np.asarray(im, np.float32) / 255
        return np.rot90(a, L.get("rot90", 0)).copy() if L.get("rot90") else a
    rgb = prep(col, "RGB")
    lum = rgb @ np.array([0.299, 0.587, 0.114], np.float32)
    R = lum - T.blur(lum, L.get("r_highpass", 96)) + lum.mean()
    if disp and L.get("height", "disp") == "disp":
        G = prep(disp)
    elif nrm:
        G = T.height_from_normal(prep(nrm, "RGB"))
    else:
        G = lum.copy()
    if L.get("g_highpass"):
        G = G - T.blur(G, L["g_highpass"])
    G = T.fit(G, 0.5, 0.15)
    B = T.cavity(G, 5)
    if ao:
        a = prep(ao)
        B = B * np.clip(a / (np.percentile(a, 98) + 1e-6), 0, 1)
    src = L.get("alpha_from", "none")
    if src == "metalness" and met:
        A = T.smooth(0.35, 0.65, T.blur(prep(met), 0.7))
    elif src == "yellow":
        A = T.smooth(0.12, 0.3, rgb[..., 0] + rgb[..., 1] - 2 * rgb[..., 2])
    else:
        A = np.ones_like(G)
    if L.get("invert_alpha"):
        A = 1 - A
    chans = [R, G, B, A]
    if crop or max(T.seam_score(c) for c in chans[:2]) > 1.6:
        chans = T.tileable(chans)
    return dict(zip("RGBA", chans))


def finish(ch, L):
    R = T.fit(ch["R"], 0.5, L.get("r_std", 0.07), 0.2, 0.8)
    R = 0.5 + 0.22 * np.tanh((R - 0.5) / 0.22)  # soft clip: mostly 0.3-0.7
    G = T.fit(ch["G"], 0.5, L.get("g_std", 0.15)) if L["kind"] == "photo" else np.clip(ch["G"] - ch["G"].mean() + 0.5, 0, 1)
    B = np.clip(ch["B"] / (np.percentile(ch["B"], 98) + 1e-6), 0, 1)
    A = np.clip(ch["A"], 0, 1) if L["alpha"] != "none" else np.ones_like(R)
    out = [T.down2(np.asarray(c, np.float32)) for c in (R, G, B, A)]
    return out


def lit(ch, alpha):
    R, G, B, A = ch
    gy, gx = np.gradient(G * 6.0)
    n = np.dstack([-gx, -gy, np.ones_like(G)])
    n /= np.linalg.norm(n, axis=2, keepdims=True)
    sh = np.clip(n @ np.array([-0.5, -0.6, 0.62]) / 0.98, 0, 1) * 0.85 + 0.15
    base = np.broadcast_to(np.array([0.42, 0.46, 0.5], np.float32), R.shape + (3,))
    col = base * (2 * R)[..., None]
    if alpha == "wear":
        col = col * (1 - A[..., None]) + np.array([0.7, 0.7, 0.72]) * (2 * R)[..., None] * A[..., None]
    if alpha == "decal":
        col = col * (1 - A[..., None]) + np.array([0.9, 0.75, 0.15]) * A[..., None]
    col = col * (sh * B)[..., None]
    if alpha == "emissive":
        col = col + np.array([0.3, 0.8, 1.0]) * A[..., None]
    return np.clip(col, 0, 1)


def preview(layers, meta, path, t=112):
    per = 3
    rows = (len(layers) + per - 1) // per
    im = Image.new("RGB", (per * (4 * t + 12), rows * (2 * t + 18)), (22, 22, 26))
    d, font = ImageDraw.Draw(im), ImageFont.load_default(12)
    for i, (ch, m) in enumerate(zip(layers, meta)):
        x, y = (i % per) * (4 * t + 12), (i // per) * (2 * t + 18)
        d.text((x + 2, y + 2), f"{m['index']} {m['name']}  [{m['alpha']}, {m['tileWorld']}u]", fill=(255, 220, 120), font=font)
        y += 16
        for k, c in enumerate(ch):
            g = Image.fromarray((np.clip(c, 0, 1) * 255).astype(np.uint8)).resize((t, t), Image.BILINEAR)
            im.paste(g, (x + (k % 2) * t, y + (k // 2) * t))
        L = Image.fromarray((lit(ch, m["alpha"]) * 255).astype(np.uint8)).resize((t, t), Image.BILINEAR)
        for k in range(4):
            im.paste(L, (x + 2 * t + 4 + (k % 2) * t, y + (k // 2) * t))
    im.save(path)


def main():
    a = sys.argv[1:]
    lib = a[a.index("--lib") + 1] if "--lib" in a else F.LIB
    only = set(a[a.index("--only") + 1].split(",")) if "--only" in a else None
    man = json.load(open(os.path.join(HERE, "detail_manifest.json")))
    layers, meta = [], []
    assert len(man["layers"]) <= 32  # shader / DetailTextures arrays hold 32
    for i, L in enumerate(man["layers"]):
        if only and L["name"] not in only:
            continue
        if L["kind"] == "procedural":
            ch = T.GENERATORS[L["gen"]](L.get("seed", 1), **L.get("params", {}))
            ch = {k: np.asarray(v, np.float32) * np.ones((T.N, T.N), np.float32) for k, v in ch.items()}
            sources = [f"procedural texgen.{L['gen']} seed {L.get('seed', 1)} (original, project licence)"]
        else:
            ch = photo(L, lib)
            sources = [f"{L['source']}:{L['id']} {('https://ambientcg.com/view?id=' + L['id']) if L['source'] == 'ambientcg' else 'https://polyhaven.com/a/' + L['id']} {F.LICENCE[L['source']]}"]
        out = finish(ch, L)
        seam = max(T.seam_score(c) for c in out)
        layers.append(out)
        meta.append(dict(index=len(meta), name=L["name"], **{"class": L["class"]}, alpha=L["alpha"],
                         tileWorld=L["tileWorld"], sources=sources, seam=round(seam, 2)))
        R, G, B, A = out
        print(f"  {len(meta) - 1:2d} {L['name']:16s} R {R.mean():.2f}/{R.std():.3f} [{np.percentile(R, 2):.2f},{np.percentile(R, 98):.2f}]"
              f"  G {G.mean():.2f}/{G.std():.3f}  B {B.mean():.2f}  A {A.mean():.2f}  seam {seam:.2f}")
    if only:
        preview(layers, meta, os.path.join(OUT, "detail_preview_partial.png"))
        return
    os.makedirs(OUT, exist_ok=True)
    atlas = np.concatenate([np.dstack(c) for c in layers], 0)
    Image.fromarray((np.clip(atlas, 0, 1) * 255 + 0.5).astype(np.uint8), "RGBA").save(os.path.join(OUT, "detail.png"), optimize=True)
    json.dump(meta, open(os.path.join(OUT, "detail.json"), "w"), indent=1)
    preview(layers, meta, os.path.join(OUT, "detail_preview.png"))
    print(f"  {len(layers)} layers -> {os.path.relpath(OUT, ROOT)}/detail.png {os.path.getsize(os.path.join(OUT, 'detail.png')) // 1024} KB")


if __name__ == "__main__":
    main()
