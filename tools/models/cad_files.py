"""Files of simplify_cad.py: the glb (read, write), the kinematic sheet (indices rewritten), the manifest (its names resolved).
Formats: docs/architecture/rendering.md "CAD models". The C# reader is the authority; import_cad.py validates what is written."""
import functools
import hashlib
import json
import re
import struct
import numpy as np
import import_cad

COMP = {5121: np.uint8, 5123: np.uint16, 5125: np.uint32, 5126: np.float32}
WIDTH = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4}
ROOT_ROTATION = [-0.7071067811865475, 0.0, 0.0, 0.7071067811865475]
SLOTS = ("corazza", "corazza_secondaria", "metallo_scuro", "metallo_lucido", "canna", "gomma", "pericolo", "luce", "energia", "sensore")  # CadManifest.LibrarySlots
GLOW = ("luce", "energia")  # the glowing ones, for a folder without model.json
BAND_MM = 10.0
FACE_VERTICES = 60000  # the game packs a piece past 65,535 vertices by its primitives


class Piece:
    __slots__ = ("index", "material", "path", "local", "V", "F", "key")


def matrix(node):
    if "matrix" in node:
        return np.array(node["matrix"], float).reshape(4, 4).T
    M = np.eye(4)
    if "rotation" in node:
        x, y, z, w = np.array(node["rotation"], float) / np.linalg.norm(node["rotation"])
        M[:3, :3] = [[1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w)],
                     [2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w)],
                     [2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)]]
    M[:3, :3] = M[:3, :3] * np.array(node.get("scale", [1, 1, 1]), float)
    M[:3, 3] = node.get("translation", [0, 0, 0])
    return M


def read_glb(path):
    """The pieces by index: local float32 positions and triangles, the node's matrix in the CAD frame, a key equal for equal meshes."""
    data = memoryview(path.read_bytes())
    size = struct.unpack_from("<I", data, 12)[0]
    doc, body = json.loads(bytes(data[20:20 + size])), data[28 + size:]

    def accessor(i):
        a = doc["accessors"][i]
        view, t, w = doc["bufferViews"][a["bufferView"]], np.dtype(COMP[a["componentType"]]), WIDTH[a["type"]]
        at = view.get("byteOffset", 0) + a.get("byteOffset", 0)
        return np.ndarray((a["count"], w), t, body, at, (view.get("byteStride") or t.itemsize * w, t.itemsize))

    pieces = []

    def visit(node, M):
        for child in node.get("children", []):
            c = doc["nodes"][child]
            T = M @ matrix(c)
            if "mesh" in c:
                p, vs, fs, n = Piece(), [], [], 0
                for prim in doc["meshes"][c["mesh"]]["primitives"]:
                    v = accessor(prim["attributes"]["POSITION"])
                    f = accessor(prim["indices"]).reshape(-1) if "indices" in prim else np.arange(len(v))
                    vs.append(v)
                    fs.append(f.astype(np.int64).reshape(-1, 3) + n)
                    n += len(v)
                p.material, index, p.path = c["name"].split("__", 2)
                p.index, p.local, p.V, p.F = int(index), T, np.concatenate(vs), np.concatenate(fs)
                if np.linalg.det(T[:3, :3]) < 0:  # a mirrored node: the mirror goes into the mesh (its x), the matrix stays a plain motion
                    p.local, p.V, p.F = T @ np.diag([-1.0, 1, 1, 1]), p.V * np.float32([-1, 1, 1]), p.F[:, ::-1]
                p.key = hashlib.blake2b(p.V.tobytes() + p.F.astype(np.uint32).tobytes(), digest_size=16).digest()
                pieces.append(p)
            visit(c, T)

    roots = doc["scenes"][doc.get("scene", 0)]["nodes"] if doc.get("scenes") else [0]
    visit(doc["nodes"][roots[0]], np.eye(4))
    return sorted(pieces, key=lambda p: p.index)


def write_glb(path, name, pieces):
    """pieces = (material, path, positions, normals, triangles, matrix or None), in index order."""
    blobs, at = [], 0
    doc = {"asset": {"version": "2.0", "generator": "tools/models/simplify_cad.py"}, "scene": 0, "scenes": [{"nodes": [0]}],
           "nodes": [{"name": name, "rotation": ROOT_ROTATION, "children": list(range(1, len(pieces) + 1))}],
           "meshes": [], "accessors": [], "bufferViews": [], "buffers": []}

    def add(array, kind, target, **more):
        nonlocal at
        raw = array.tobytes()
        doc["bufferViews"].append({"buffer": 0, "byteOffset": at, "byteLength": len(raw), "target": target})
        doc["accessors"].append({"bufferView": len(doc["bufferViews"]) - 1, "componentType": 5126 if kind == "VEC3" else 5125,
                                 "count": len(array), "type": kind, **more})
        blobs.append(raw)
        at += len(raw)
        return len(doc["accessors"]) - 1

    for i, (material, piece, V, N, F, M) in enumerate(pieces):
        prims = []
        step = len(F) if len(V) <= FACE_VERTICES else FACE_VERTICES // 3
        for k in range(0, len(F), step):
            used, f = np.unique(F[k:k + step], return_inverse=True)
            v = V[used].astype(np.float32)
            prims.append({"attributes": {"POSITION": add(v, "VEC3", 34962, min=v.min(0).tolist(), max=v.max(0).tolist()),
                                         "NORMAL": add(N[used].astype(np.float32), "VEC3", 34962)},
                          "indices": add(f.reshape(-1).astype(np.uint32), "SCALAR", 34963), "mode": 4})
        doc["meshes"].append({"primitives": prims})
        node = {"name": f"{material}__{i:04d}__{piece}", "mesh": i}
        if M is not None:
            node["matrix"] = M.T.reshape(-1).tolist()
        doc["nodes"].append(node)
    doc["buffers"].append({"byteLength": at})
    text = json.dumps(doc, separators=(",", ":"), ensure_ascii=False).encode()
    text += b" " * (-len(text) % 4)
    path.write_bytes(struct.pack("<III", 0x46546C67, 2, 28 + len(text) + at) + struct.pack("<II", len(text), 0x4E4F534A) + text
                     + struct.pack("<II", at, 0x004E4942) + b"".join(blobs))


# ---------------------------------------------------------------- the sheet

class Sheet:
    """The lines of a sheet, of which only the piece indices matter here."""

    def __init__(self, path):
        self.lines = path.read_text(encoding="utf-8").split("\n")
        self.joints, self.joint_of, self.pads = {}, {}, []  # name -> parent; piece -> joint; (line, belt, pieces)
        belts = {}
        for n, line in enumerate(self.lines):
            f = line.rstrip("\r").split("\t")
            if f[0] == "giunto":
                self.joints[f[1]] = None if f[2] == "-" else f[2]
            elif f[0] == "pezzo":
                self.joint_of[int(f[1])] = f[2]
            elif f[0] == "cingolo":
                belts[f[1]] = f[2]
            elif f[0] == "pattino":
                self.pads.append((n, f[1], [int(i) for i in f[2].split(",")]))

    def rewrite(self, joint_of, pads):
        """The same text with the new `pezzo` lines where the first one stood and the new indices in the `pattino` lines."""
        out, done = [], not joint_of
        new = [f"pezzo\t{i}\t{j}" for i, j in sorted(joint_of.items())]
        for n, line in enumerate(self.lines):
            f = line.split("\t")
            if f[0] == "pezzo":
                if not done:
                    out += new
                done = True
                continue
            if f[0] == "pattino":
                f[2] = ",".join(map(str, pads[n]))
            out.append("\t".join(f))
        return "\n".join(out if done else out + new)


# ---------------------------------------------------------------- the manifest

def glob(pattern):
    """The manifest's path globs: * inside a segment, ** = any number of whole segments."""
    out = ""
    for i, s in enumerate(pattern.split("/")):
        last = i == pattern.count("/")
        out += ("(?:[^/]+/)*" if not last else "(?:[^/]+(?:/[^/]+)*)?") if s == "**" else "[^/]*".join(map(re.escape, s.split("*"))) + ("" if last else "/")
    return re.compile(out + r"\Z")


def marker_points(piece, axis, sign, split):
    """CadMarkers.Points: the extreme point(s) of a piece along an axis, CAD mm at rest."""
    from cad_shell import components
    pos = (piece.V.astype(float) @ piece.local[:3, :3].T + piece.local[:3, 3]) * 1000
    u, v = (1 if axis == 0 else 0), (1 if axis == 2 else 2)
    lab = np.zeros(len(pos), np.int64)
    if split:
        same = np.unique(np.round(pos * 100).astype(np.int64), axis=0, return_inverse=True)[1].ravel()
        lab = components(same.max() + 1, same[piece.F])[same]
    x = sign * pos[:, axis]
    top = np.full(lab.max() + 1, -np.inf)
    np.maximum.at(top, lab[piece.F.ravel()], x[piece.F.ravel()])
    boxes = []
    for t in piece.F[(x[piece.F] >= top[lab[piece.F]] - BAND_MM).any(1)]:
        q = pos[t[x[t] >= top[lab[t[0]]] - BAND_MM]][:, [u, v]]
        b = [q.min(0), q.max(0), top[lab[t[0]]]]
        k = 0
        while k < len(boxes):
            o = boxes[k]
            if not split or ((b[0] <= o[1] + 0.1) & (b[1] >= o[0] - 0.1)).all():
                b = [np.minimum(b[0], o[0]), np.maximum(b[1], o[1]), max(b[2], o[2])]
                boxes.pop(k)
                k = 0
            else:
                k += 1
        boxes.append(b)
    points = np.zeros((len(boxes), 3))
    for p, b in zip(points, boxes):
        p[axis] = sign * b[2]
        p[[u, v]] = (b[0] + b[1]) / 2
    order = lambda p, q: (p[u] > q[u]) - (p[u] < q[u]) if abs(p[u] - q[u]) > BAND_MM else (p[v] > q[v]) - (p[v] < q[v])
    return sorted(points.tolist(), key=functools.cmp_to_key(order))


def text_of(point):
    return " ".join(repr(round(float(c), 4) + 0.0) for c in point)


class Manifest:
    """model.json with every name of an original piece resolved: which joint moves a piece once the virtual joints took theirs,
    which pieces wear the team's colour or carry an effect, where the muzzles are."""

    def __init__(self, path, pieces, sheet):
        self.doc = json.loads(path.read_text(encoding="utf-8")) if path.exists() else None
        d = self.doc or {}
        hits = lambda g: [p for p in pieces if glob(g).match(p.path)]
        self.node_of = {p.index: sheet.joint_of.get(p.index, "") for p in pieces}
        self.sheet_joint = {"": ""} | {j: j for j in sheet.joints}  # node -> the sheet's joint it hangs from
        for v in d.get("virtualJoints", []):
            self.sheet_joint[v["name"]] = self.sheet_joint[v["parent"]]
            for p in (p for g in v.get("pieces", []) for p in hits(g)):
                self.node_of[p.index] = v["name"]
        self.team = {p.index for g in d.get("team", []) for p in hits(g)}
        self.effect = {}  # piece -> its effects
        for e, g in d.get("effects", {}).items():
            for p in hits(g):
                self.effect.setdefault(p.index, []).append(e)
        points = [m.split(":") for ms in d.get("markers", {}).values() for m in ms] + [v["pivot"].split(":") for v in d.get("virtualJoints", [])]
        pointed = {f[-1] for f in points if f[0] in ("top", "tip", "tips")}
        self.named = self.team | set(self.effect) | {p.index for p in pieces if p.path in pointed}  # never dropped as details
        self.materials = {p.material for p in pieces}
        palette = d.get("materials") or {m: "glow" for m in GLOW}
        self.glow = {m for m, c in palette.items() if c.startswith("glow")}
        self.by_path = {}
        for p in pieces:
            self.by_path.setdefault(p.path, p)

    def point(self, text):
        """[(point mm, joint)] of a marker of the source manifest; a literal has the joint None."""
        kind, _, rest = text.partition(":")
        if kind == "at":
            xyz, _, joint = rest.partition(":")
            return [(np.array(xyz.split(), float), "" if joint == "-" else joint)]
        if kind not in ("top", "tip", "tips"):
            return [(np.array(text.split(), float), None)]
        axis, path = ("+z", rest) if kind == "top" else rest.split(":", 1)
        p = self.by_path[path]
        return [(q, self.node_of[p.index]) for q in marker_points(p, "xyz".index(axis[1]), 1 if axis[0] == "+" else -1, kind == "tips")]

    def light(self, paths_of_node, written):
        """(the manifest of the light model, what it no longer names); paths_of_node: virtual joint -> the paths of its new pieces;
        written = (material, path) of the new pieces. A colour whose last solid ended up inside other solids of its own rigid part
        cannot be seen in any pose, so the manifest is made to match (the alternative, keeping the solid apart, would draw
        triangles nobody can see): its team globs or its material key go. What the source itself named wrongly stays, and is refused."""
        d, gone = dict(self.doc), []
        if d.get("team"):
            d["team"] = ["**/*_squadra"]
            if self.team and not any(p.endswith("_squadra") for _, p in written):
                d["team"], gone = [], ["team"]
        lost = self.materials - {m for m, _ in written} - set(SLOTS)
        if lost and d.get("materials"):
            d["materials"] = {m: c for m, c in d["materials"].items() if m not in lost}
            gone += sorted(lost)
        if d.get("virtualJoints"):
            d["virtualJoints"] = [v | {"pivot": text_of(self.point(v["pivot"])[0][0]), "pieces": sorted(set(paths_of_node.get(v["name"], [])))}
                                  for v in d["virtualJoints"]]
        if d.get("markers"):
            d["markers"] = {w: [f"at:{text_of(q)}:{j or '-'}" for m in ms for q, j in self.point(m)] for w, ms in d["markers"].items()}
        if d.get("effects"):
            d["effects"] = {e: f"**/*effetto_{e}_*" for e in d["effects"]}
        return json.dumps(d, indent=2, ensure_ascii=False) + "\n", gone


def check(d, pieces, sheet, name):
    """The refusals of the game's CadManifest.Check (the authority), so that no folder it would refuse is written.
    pieces = (index, material, path), sheet = what import_cad.read_sheet returns."""
    def refuse(where, what):
        raise import_cad.Refused(f"{name}: {where}: {what}")

    def must(pattern, where):
        hits = [i for i, _, p in pieces if glob(pattern).match(p)]
        return hits or refuse(where, f"'{pattern}' matches no piece")

    def point(text, where):
        kind, _, rest = text.partition(":")
        if kind in ("top", "tip", "tips") and (path := rest if kind == "top" else rest.partition(":")[2]) not in paths:
            refuse(where, f"no piece '{path}'")
        if kind == "at" and (joint := rest.partition(":")[2]) != "-" and joint not in parent:
            refuse(where, f"'{text}': unknown joint '{joint}'")

    used, keys, paths = {m for _, m, _ in pieces}, d.get("materials", {}), {p for _, _, p in pieces}
    for m in sorted(used - set(keys)):
        refuse("materials", f"no palette entry for the material '{m}' the pieces use")
    for m in sorted(set(keys) - used - set(SLOTS)):
        refuse("materials." + m, "neither a material of the pieces nor a slot of the CAD library")
    for g in d.get("team", []):
        must(g, "team")
    for e, g in d.get("effects", {}).items():
        must(g, "effects." + e)
    parent, joint_of = {j[0]: j[1] for j in sheet["joints"]}, dict(sheet["pieces"])
    for v in d.get("virtualJoints", []):
        where = f"virtual joint '{v['name']}'"
        if v["name"] in parent:
            refuse(where, "a joint of that name already exists")
        if v["parent"] not in parent:
            refuse(where, f"unknown parent joint '{v['parent']}'")
        point(v["pivot"], where)
        above, up = {None}, v["parent"]
        while up is not None:
            above.add(up)
            up = parent[up]
        for i in (i for g in v.get("pieces", []) for i in must(g, where)):
            if joint_of.get(i) not in above:
                refuse(where, f"piece {i} sits on '{joint_of[i]}', which the parent '{v['parent']}' does not descend from")
            joint_of[i] = v["name"]
        parent[v["name"]] = v["parent"]
    for w, ms in d.get("markers", {}).items():
        for m in ms:
            point(m, "markers." + w)
    clips = [("clips." + e, c) for e, c in d.get("clips", {}).items()]
    for joint, rule in d.get("drivers", {}).items():
        if joint not in parent:
            refuse("drivers." + joint, "unknown joint")
        clips += [("drivers." + joint, r.strip()[5:]) for r in rule.split("|") if r.strip().startswith("clip:")]
    for where, c in clips:
        if c not in sheet["clips"]:
            refuse(where, f"unknown clip '{c}'")
