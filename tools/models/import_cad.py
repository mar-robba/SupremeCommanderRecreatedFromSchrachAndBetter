#!/usr/bin/env python3
"""Bring a model of the owner's CAD library into the game (track C, docs/roadmap2/track-C-cad-models.md).

Usage (from the repo root):
    python3 -I tools/models/import_cad.py SRC_DIR NAME [--dest data/models/cad] [--quality fine] [--check]

SRC_DIR is the model's output folder of the CAD library (e.g. /run/media/marco/RTSe3D/modelli3dRTS/uscite/carro_hover),
NAME the model (carro_hover). Copies NAME.glb and NAME.cinematica.txt byte for byte into DEST/NAME/, writes
DEST/NAME/source.txt (source paths, size, SHA-256 and mtime of both files, the import time, the tessellation quality
the source was exported at, as stated by --quality), validates both files against the contract of
docs/architecture/rendering.md "CAD models" (the same refusals as the C# loader, which stays the authority) and prints
their numbers: pieces, vertices, triangles, per joint, bounds, materials. The manifest DEST/NAME/model.json is
written by hand and never touched.

--check: copy nothing; exit 1 when the copies differ from source.txt or the source folder differs from the copies
(a re-export in the CAD library shows up here).

Reads the CAD library, never writes it (it has no git: the hashes are the provenance). Standard library only.
"""
import argparse
import datetime
import hashlib
import json
import math
import os
import shutil
import struct
import sys
from collections import Counter, defaultdict
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
MAGIC, CHUNK_JSON, CHUNK_BIN = 0x46546C67, 0x4E4F534A, 0x004E4942
COMP_SIZE = {5121: 1, 5123: 2, 5125: 4, 5126: 4}
EXPECTED_ROOT = (-math.sqrt(0.5), 0.0, 0.0, math.sqrt(0.5))  # -90 deg about X: CAD Z-up -> glTF Y-up


class Refused(Exception):
    pass


def sha256(path):
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for block in iter(lambda: f.read(1 << 20), b""):
            h.update(block)
    return h.hexdigest()


def mtime_utc(path):
    t = datetime.datetime.fromtimestamp(os.stat(path).st_mtime, datetime.timezone.utc)
    return t.replace(microsecond=0).isoformat().replace("+00:00", "Z")


# ------------------------------------------------------------------------------------------------------------- glb

def read_glb(path):
    """The pieces of a CAD glb: [(index, material, path, vertices, triangles, bounds min, bounds max)] (CAD frame, m)."""
    data = Path(path).read_bytes()
    name = Path(path).name
    if len(data) < 20:
        raise Refused(f"{name}: header: too short for a binary glTF")
    magic, version, length = struct.unpack_from("<III", data, 0)
    if magic != MAGIC:
        raise Refused(f"{name}: header: bad magic: not a binary glTF")
    if version != 2:
        raise Refused(f"{name}: header: glTF version {version}, 2 expected")
    if length != len(data):
        raise Refused(f"{name}: header: the length field says {length} bytes, the file has {len(data)}")
    jlen, jtype = struct.unpack_from("<II", data, 12)
    if jtype != CHUNK_JSON:
        raise Refused(f"{name}: chunk 0: the first chunk is not JSON")
    js = json.loads(data[20:20 + jlen])
    o = 20 + jlen
    bin_start, bin_len = 0, 0
    if o < len(data):
        blen, btype = struct.unpack_from("<II", data, o)
        if btype != CHUNK_BIN:
            raise Refused(f"{name}: chunk 1: the second chunk is not BIN")
        bin_start, bin_len = o + 8, blen
        if bin_start + blen != len(data):
            raise Refused(f"{name}: chunk 2: more than one JSON and one BIN chunk")
    if not str(js.get("asset", {}).get("version", "")).startswith("2."):
        raise Refused(f"{name}: asset: asset.version 2.x expected")
    if js.get("extensionsRequired"):
        raise Refused(f"{name}: extensionsRequired: required extensions are not supported")
    nodes, meshes, accs, views = js.get("nodes", []), js.get("meshes", []), js.get("accessors", []), js.get("bufferViews", [])
    for b in js.get("buffers", []):
        if "uri" in b:
            raise Refused(f"{name}: buffers: an external buffer (uri)")

    if js.get("scenes"):
        roots = js["scenes"][js.get("scene", 0)].get("nodes", [])
    else:
        children = {c for n in nodes for c in n.get("children", [])}
        roots = [i for i in range(len(nodes)) if i not in children]
    if len(roots) != 1:
        raise Refused(f"{name}: scene: {len(roots)} root nodes, one expected")
    root = nodes[roots[0]]
    if "mesh" in root:
        raise Refused(f"{name}: node {roots[0]}: the root node carries a mesh")
    q = root.get("rotation", [0, 0, 0, 1])
    if ("matrix" in root or any(abs(v) > 1e-9 for v in root.get("translation", [0, 0, 0]))
            or any(abs(v - 1) > 1e-9 for v in root.get("scale", [1, 1, 1]))
            or not (all(abs(a - b) <= 1e-4 for a, b in zip(q, EXPECTED_ROOT))
                    or all(abs(a + b) <= 1e-4 for a, b in zip(q, EXPECTED_ROOT)))):
        raise Refused(f"{name}: node {roots[0]}: the root transform is not the exporter's -90 deg rotation about X")

    def accessor(i, typ, comps, where):
        a = accs[i]
        if "sparse" in a:
            raise Refused(f"{name}: {where}: sparse accessors are not supported")
        if a.get("type") != typ or a.get("componentType") not in comps:
            raise Refused(f"{name}: {where}: {a.get('type')} / {a.get('componentType')} is not supported here")
        v = views[a["bufferView"]]
        if v.get("buffer", 0) != 0:
            raise Refused(f"{name}: {where}: a bufferView of another buffer")
        elem = (3 if typ == "VEC3" else 1) * COMP_SIZE[a["componentType"]]
        stride = v.get("byteStride", elem)
        off = v.get("byteOffset", 0) + a.get("byteOffset", 0)
        if v.get("byteOffset", 0) + v["byteLength"] > bin_len or (
                a["count"] > 0 and a.get("byteOffset", 0) + (a["count"] - 1) * stride + elem > v["byteLength"]):
            raise Refused(f"{name}: {where}: the accessor runs past its bufferView or the BIN chunk")
        return bin_start + off, stride, a["count"], a["componentType"]

    def quat(q):
        x, y, z, w = q
        return [[1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w)],
                [2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w)],
                [2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)]]

    def node_matrix(n):
        """Column-vector 4x4 (rows) of a node."""
        if "matrix" in n:
            m = n["matrix"]
            return [[m[c * 4 + r] for c in range(4)] for r in range(4)]
        s = n.get("scale", [1, 1, 1])
        r = quat(n.get("rotation", [0, 0, 0, 1]))
        t = n.get("translation", [0, 0, 0])
        return [[r[i][0] * s[0], r[i][1] * s[1], r[i][2] * s[2], t[i]] for i in range(3)] + [[0, 0, 0, 1]]

    def mul(a, b):
        return [[sum(a[i][k] * b[k][j] for k in range(4)) for j in range(4)] for i in range(4)]

    pieces = []
    stack = [(c, [[1, 0, 0, 0], [0, 1, 0, 0], [0, 0, 1, 0], [0, 0, 0, 1]]) for c in reversed(root.get("children", []))]
    seen = {roots[0]}
    while stack:
        ni, parent = stack.pop()
        if ni in seen:
            raise Refused(f"{name}: node {ni}: the node tree has a cycle or a node with two parents")
        seen.add(ni)
        n = nodes[ni]
        m = mul(parent, node_matrix(n))
        if "mesh" in n:
            nm = n.get("name", "")
            parts = nm.split("__", 2)
            if len(parts) != 3 or not parts[0] or not parts[1].isdigit() or not parts[2]:
                raise Refused(f"{name}: node {ni} '{nm}': a piece node name must read <material>__<NNNN>__<path>")
            verts = tris = 0
            lo, hi = [math.inf] * 3, [-math.inf] * 3
            for pi, p in enumerate(meshes[n["mesh"]]["primitives"]):
                where = f"node {ni} '{nm}' primitive {pi}"
                if p.get("mode", 4) != 4:
                    raise Refused(f"{name}: {where}: primitive mode {p.get('mode')}: only triangles (4) are read")
                at = p.get("attributes", {})
                if "POSITION" not in at:
                    raise Refused(f"{name}: {where}: no POSITION")
                if "NORMAL" not in at:
                    raise Refused(f"{name}: {where}: no NORMAL")
                off, stride, count, _ = accessor(at["POSITION"], "VEC3", (5126,), where + " POSITION")
                if accessor(at["NORMAL"], "VEC3", (5126,), where + " NORMAL")[2] != count:
                    raise Refused(f"{name}: {where}: normals and positions differ in number")
                if "indices" in p:
                    ioff, istride, icount, ictype = accessor(p["indices"], "SCALAR", (5121, 5123, 5125), where + " indices")
                    fmt = {5121: "<B", 5123: "<H", 5125: "<I"}[ictype]
                    top = max((struct.unpack_from(fmt, data, ioff + k * istride)[0] for k in range(icount)), default=0)
                    if icount and top >= count:
                        raise Refused(f"{name}: {where}: index {top} past the primitive's {count} vertices")
                else:
                    icount = count
                if icount % 3:
                    raise Refused(f"{name}: {where}: {icount} indices: not whole triangles")
                verts += count
                tris += icount // 3
                for k in range(count):
                    x, y, z = struct.unpack_from("<3f", data, off + k * stride)
                    for r in range(3):
                        w = m[r][0] * x + m[r][1] * y + m[r][2] * z + m[r][3]
                        lo[r] = min(lo[r], w)
                        hi[r] = max(hi[r], w)
            pieces.append((int(parts[1]), parts[0], parts[2], verts, tris, lo, hi))
        for c in reversed(n.get("children", [])):
            stack.append((c, m))
    idx = sorted(p[0] for p in pieces)
    if idx != list(range(len(pieces))):
        raise Refused(f"{name}: piece indices are not 0..{len(pieces) - 1} once each")
    return sorted(pieces)


# ----------------------------------------------------------------------------------------------- kinematic sheet

def number(s, where, what):
    try:
        v = float(s)
    except ValueError:
        raise Refused(f"{where}: {what} '{s}' is not a number (decimal point, not comma)")
    if not math.isfinite(v) or s.strip().lower() in ("nan", "inf", "-inf", "infinity"):
        raise Refused(f"{where}: {what} '{s}' is not a finite number")
    return v


def triple(s, where, what):
    p = s.split()
    if len(p) != 3:
        raise Refused(f"{where}: {what} '{s}': three numbers separated by spaces expected")
    return [number(x, where, what) for x in p]


def read_sheet(path, piece_count):
    """{'joints': [(name, parent, kind, pivot, axis, rest, min, max)], 'pieces': {idx: joint}, 'clips': {name: (dur, cyc)},
    'keys': n} with the refusals of the C# KinematicSheet."""
    name = Path(path).name
    joints, pieces, clips, keys, belts, pads = {}, {}, {}, [], {}, []
    for ln, line in enumerate(Path(path).read_text(encoding="utf-8").split("\n"), 1):
        line = line.rstrip("\r")
        if not line or line.startswith("#"):
            continue
        f = line.split("\t")
        where = f"{name}: line {ln}"

        def fields(n, grammar):
            if len(f) != n:
                raise Refused(f"{where}: {len(f)} tab-separated fields, {n} expected ({grammar})")
        if f[0] == "giunto":
            fields(9, "giunto NAME PARENT|- rotazione|traslazione PIVOT AXIS REST MIN MAX")
            if f[3] not in ("rotazione", "traslazione"):
                raise Refused(f"{where}: joint kind '{f[3]}': rotazione or traslazione expected")
            pivot, axis = triple(f[4], where, "pivot"), triple(f[5], where, "axis")
            rest, lo, hi = number(f[6], where, "rest"), number(f[7], where, "min"), number(f[8], where, "max")
            if math.sqrt(sum(a * a for a in axis)) < 1e-9:
                raise Refused(f"{where}: joint '{f[1]}' has a zero axis")
            if lo > hi or not lo <= rest <= hi:
                raise Refused(f"{where}: joint '{f[1]}': rest {rest} outside [{lo}, {hi}]")
            if f[1] in joints:
                raise Refused(f"{where}: joint '{f[1]}' declared twice")
            joints[f[1]] = (f[1], None if f[2] == "-" else f[2], f[3], pivot, axis, rest, lo, hi, ln)
        elif f[0] == "pezzo":
            fields(3, "pezzo INDEX JOINT")
            if not f[1].isdigit():
                raise Refused(f"{where}: '{f[1]}' is not a piece index")
            i = int(f[1])
            if i >= piece_count:
                raise Refused(f"{where}: piece {i} is not in the glb (pieces 0..{piece_count - 1})")
            if i in pieces:
                raise Refused(f"{where}: piece {i} listed twice")
            pieces[i] = (f[2], ln)
        elif f[0] == "clip":
            fields(4, "clip NAME DURATION CYCLIC")
            if f[3] not in ("0", "1"):
                raise Refused(f"{where}: cyclic flag '{f[3]}': 0 or 1 expected")
            if f[1] in clips:
                raise Refused(f"{where}: clip '{f[1]}' declared twice")
            dur = number(f[2], where, "duration")
            if dur < 0:
                raise Refused(f"{where}: clip '{f[1]}' has a negative duration")
            clips[f[1]] = (dur, f[3] == "1")
        elif f[0] == "chiave":
            fields(6, "chiave CLIP JOINT TIME VALUE lineare|morbida")
            if f[5] not in ("lineare", "morbida"):
                raise Refused(f"{where}: interpolation '{f[5]}': lineare or morbida expected")
            keys.append((f[1], f[2], number(f[3], where, "time"), number(f[4], where, "value"), ln))
        elif f[0] == "cingolo":
            fields(10, "cingolo NAME PARENT|- ORIGIN AHEAD UP PATH REST MIN MAX")
            if f[1] in belts:
                raise Refused(f"{where}: track '{f[1]}' declared twice")
            triple(f[3], where, "origin")
            for k, what in ((4, "ahead"), (5, "up")):
                if math.hypot(*triple(f[k], where, what)) < 1e-9:
                    raise Refused(f"{where}: track '{f[1]}' has a zero {what} axis")
            path = [p.split(",") for p in f[6].split(";")]
            if len(path) < 3 or any(len(p) != 2 for p in path):
                raise Refused(f"{where}: track '{f[1]}': a path of 3 or more x,z points expected")
            for p in path:
                for c in p:
                    number(c, where, "path")
            rest, lo, hi = (number(f[k], where, w) for k, w in ((7, "rest"), (8, "min"), (9, "max")))
            if not lo <= rest <= hi:
                raise Refused(f"{where}: track '{f[1]}': rest {rest} outside [{lo}, {hi}]")
            belts[f[1]] = (None if f[2] == "-" else f[2], ln)
        elif f[0] == "pattino":
            fields(7, "pattino TRACK PIECES S X0 Z0 ANGLE")
            for k, what in ((3, "arc length"), (4, "x0"), (5, "z0"), (6, "angle")):
                number(f[k], where, what)
            for s in f[2].split(","):
                if not s.isdigit() or int(s) >= piece_count:
                    raise Refused(f"{where}: '{s}' is not a piece of the glb")
                pads.append((f[1], int(s), ln))
        else:
            raise Refused(f"{where}: unknown record '{f[0]}' (giunto, pezzo, clip, chiave, cingolo, pattino)")
    for j in joints.values():
        if j[1] is not None and j[1] not in joints:
            raise Refused(f"{name}: line {j[8]}: joint '{j[0]}' has the unknown parent '{j[1]}'")
        seen, p = set(), j[0]
        while p is not None:
            if p in seen:
                raise Refused(f"{name}: line {j[8]}: joint '{j[0]}' is in a cycle of parents")
            seen.add(p)
            p = joints[p][1]
    for b, (parent, ln) in belts.items():
        if b in joints:
            raise Refused(f"{name}: line {ln}: track '{b}' has the name of a joint")
        if parent is not None and parent not in joints:
            raise Refused(f"{name}: line {ln}: track '{b}' has the unknown parent '{parent}'")
    listed = set(pieces)
    for b, i, ln in pads:  # a pad's pieces stand on the track's parent until something moves them
        if b not in belts:
            raise Refused(f"{name}: line {ln}: a pad of the unknown track '{b}'")
        if i in listed:
            raise Refused(f"{name}: line {ln}: piece {i} listed twice")
        listed.add(i)
        if belts[b][0] is not None:
            pieces[i] = (belts[b][0], ln)
    for i, (j, ln) in sorted(pieces.items()):
        if j not in joints:
            raise Refused(f"{name}: line {ln}: piece {i} names the unknown joint '{j}'")
    times = defaultdict(list)
    for clip, joint, t, _, ln in keys:
        if clip not in clips:
            raise Refused(f"{name}: line {ln}: a key of the unknown clip '{clip}'")
        if joint not in joints and joint not in belts:
            raise Refused(f"{name}: line {ln}: a key of the unknown joint '{joint}'")
        if not 0 <= t <= clips[clip][0] + 1e-6:
            raise Refused(f"{name}: line {ln}: key time {t} outside clip '{clip}' [0, {clips[clip][0]}]")
        if t in times[(clip, joint)]:
            raise Refused(f"{name}: line {ln}: clip '{clip}' joint '{joint}': two keys at {t} s")
        times[(clip, joint)].append(t)
    return {"joints": list(joints.values()), "pieces": {i: j for i, (j, _) in pieces.items()}, "clips": clips, "keys": len(keys),
            "belts": len(belts), "pads": len({ln for _, _, ln in pads})}


# ------------------------------------------------------------------------------------------------------------ main

def report(glb_path, sheet_path):
    pieces = read_glb(glb_path)
    sheet = read_sheet(sheet_path, len(pieces))
    per = defaultdict(lambda: [0, 0, 0])
    lo, hi = [math.inf] * 3, [-math.inf] * 3
    for idx, mat, path, v, t, a, b in pieces:
        s = per[sheet["pieces"].get(idx, "(static hull)")]
        s[0] += 1
        s[1] += v
        s[2] += t
        lo = [min(x, y) for x, y in zip(lo, a)]
        hi = [max(x, y) for x, y in zip(hi, b)]
    print(f"pieces {len(pieces)}, vertices {sum(p[3] for p in pieces):,}, triangles {sum(p[4] for p in pieces):,}")
    print(f"joints {len(sheet['joints'])}, piece lines {len(sheet['pieces'])}, clips {len(sheet['clips'])}, keys {sheet['keys']}"
          + (f", tracks {sheet['belts']} with {sheet['pads']} pads" if sheet["belts"] else ""))
    print("bounds CAD m: " + "  ".join(f"{'xyz'[k]} {lo[k]:.3f}..{hi[k]:.3f}" for k in range(3)))
    print("materials: " + ", ".join(f"{m} {n}" for m, n in Counter(p[1] for p in pieces).most_common()))
    print(f"{'joint':38s} pieces vertices triangles")
    for j, (n, v, t) in sorted(per.items(), key=lambda kv: -kv[1][1]):
        print(f"{j:38s} {n:6d} {v:8,d} {t:9,d}")


def files_of(src, name):
    return [Path(src) / f"{name}.glb", Path(src) / f"{name}.cinematica.txt"]


def read_source(path):
    out = {}
    for line in Path(path).read_text(encoding="utf-8").splitlines():
        f = line.split("\t")
        if f[0] == "file" and len(f) == 5:
            out[f[1]] = {"size": int(f[2]), "sha256": f[3], "mtime": f[4]}
    return out


def import_all(root, a):
    """--all: every subfolder NAME of root with NAME.glb and NAME.cinematica.txt; a refused one does not stop the others."""
    names = sorted(d.name for d in Path(root).resolve().iterdir() if d.is_dir() and all(p.is_file() for p in files_of(d, d.name)))
    bad = []
    for n in names:
        print(f"== {n}")
        extra = ["--check"] if a.check else ["--quality", a.quality]
        if main([str(Path(root) / n), n, "--dest", a.dest, *extra]) != 0:
            bad.append(n)
    print(f"{len(names) - len(bad)} of {len(names)} models " + ("checked" if a.check else "imported") + (f"; refused: {', '.join(bad)}" if bad else ""))
    return 1 if bad or not names else 0


def main(argv):
    ap = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    ap.add_argument("src", help="the model's folder, or with --all the folder of the models' folders")
    ap.add_argument("name", nargs="?")
    ap.add_argument("--all", action="store_true", help="every model under src (needs --dest: the heavy ones stay out of git, e.g. cadlab)")
    ap.add_argument("--dest")
    ap.add_argument("--quality", default="fine", help="the tessellation quality the source was exported at (recorded)")
    ap.add_argument("--check", action="store_true")
    a = ap.parse_args(argv)
    if a.all:
        if a.name or not a.dest:
            ap.error("--all takes SRC_ROOT and --dest DIR, no name")
        return import_all(a.src, a)
    if not a.name:
        ap.error("a model NAME is needed (or --all)")
    a.dest = a.dest or str(ROOT / "data" / "models" / "cad")
    src, dest = Path(a.src).resolve(), Path(a.dest).resolve() / a.name
    sources = files_of(src, a.name)
    for s in sources:
        if not s.is_file():
            print(f"missing source file {s}", file=sys.stderr)
            return 1
    if dest == src or dest.is_relative_to(src.parent):
        print("refusing to write into the CAD library's output folder", file=sys.stderr)
        return 1

    if a.check:
        record = dest / "source.txt"
        if not record.is_file():
            print(f"no {record}: import the model first", file=sys.stderr)
            return 1
        rec, bad = read_source(record), []
        for s in sources:
            copy = dest / s.name
            r = rec.get(s.name)
            if r is None:
                bad.append(f"{s.name}: not in source.txt")
                continue
            if not copy.is_file() or copy.stat().st_size != r["size"] or sha256(copy) != r["sha256"]:
                bad.append(f"{copy}: differs from source.txt")
            if s.stat().st_size != r["size"] or sha256(s) != r["sha256"]:
                bad.append(f"{s}: the source changed since the import (re-export in the CAD library?)")
        try:
            report(dest / sources[0].name, dest / sources[1].name)
        except Refused as e:
            bad.append(f"refused: {e}")
        for b in bad:
            print("CHECK: " + b)
        print("CHECK: " + ("ok" if not bad else f"{len(bad)} problem(s)"))
        return 1 if bad else 0

    try:
        report(sources[0], sources[1])
    except Refused as e:
        print(f"refused: {e}", file=sys.stderr)
        return 1
    dest.mkdir(parents=True, exist_ok=True)
    lines = [
        "# CAD asset copied by tools/models/import_cad.py (rendering.md \"CAD models\"). The CAD library has no git:",
        "# these hashes are the provenance. Fields: tab-separated; file NAME SIZE SHA256 SOURCE_MTIME_UTC.",
        f"name\t{a.name}",
        f"source_dir\t{src}",
        f"quality\t{a.quality}",
        "imported\t" + datetime.datetime.now(datetime.timezone.utc).replace(microsecond=0).isoformat().replace("+00:00", "Z"),
    ]
    for s in sources:
        shutil.copyfile(s, dest / s.name)
        if sha256(dest / s.name) != sha256(s):
            print(f"copy of {s.name} differs from its source", file=sys.stderr)
            return 1
        lines.append(f"file\t{s.name}\t{s.stat().st_size}\t{sha256(s)}\t{mtime_utc(s)}")
    (dest / "source.txt").write_text("\n".join(lines) + "\n", encoding="utf-8")
    print(f"copied into {dest}" + ("" if (dest / "model.json").is_file() else " (no model.json: `--stage` shows each joint and the clips without one; a unit of the game needs one, written by hand: rendering.md \"CAD models\")"))
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
