"""Levels of detail of a light CAD model (track C, S3; `simplify_cad.py --levels`): lighter and lighter copies of level 1
(S1's shells), each with the largest distance it can be from the original, for the game to choose by size on screen.

A level has a tolerance T. A joint (or a belt) whose motion moves no point further than T is frozen: its pieces join its
parent's part at rest. Each part left is rebuilt from its solids: what is out of sight or within T of the large solids goes,
and clusters of solids become their convex hull, or one solid its own collapsed mesh, whichever needs fewer triangles
within T. The error written is measured again on the whole level: from samples of what can be seen (VIEWS directions),
both ways, against level 1, plus level 1's own deviation. Lengths are metres in the CAD frame."""
import numpy as np
import manifold3d as m3
import cad_files
import cad_shell as cs

TOLERANCES = (0.4, 1.0)         # % of the longest side: the levels after the first
BUDGETS = (4000, 500, 100)      # triangles of the levels after those
FEWER = 0.4                     # a level is written when it has at most this much of the one before
MOST = 6                        # levels, the first included
COARSEST = 0.4                  # of the longest side: no tolerance beyond this
GRID = 384                      # pixels across the longest side, for what can be seen and for the outline
SEEN = 40000                    # points of level 1's visible surface the error is measured from
SHARE = 0.005                   # a material with this share of level 1's surface is on every level; the team's always
VIEWS = [np.array(v, float) / np.linalg.norm(v) for v in
         [(1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1)] + [(x, y, z) for x in (1, -1) for y in (1, -1) for z in (1, -1)]]


class Piece:
    """One (part, material) of level 1: CAD-frame mesh, its joint node, its belt pad (or None)."""

    def __init__(self, V, F, kind, node, pad):
        self.V, self.F, self.kind, self.node, self.pad = V, F, kind, node, pad


# ---------------------------------------------------------------- what can be seen

def spread(T, step, rng):
    """(points, triangle of each) over the triangles `T`, at least one per triangle and one per step^2."""
    a = np.linalg.norm(np.cross(T[:, 1] - T[:, 0], T[:, 2] - T[:, 0]), axis=1) / 2
    n = np.clip(np.ceil(a / step ** 2), 1, 20000).astype(np.int64)
    who = np.repeat(np.arange(len(T)), n)
    r, s = np.sqrt(rng.random(len(who)))[:, None], rng.random(len(who))[:, None]
    return (1 - r) * T[who, 0] + r * (1 - s) * T[who, 1] + r * s * T[who, 2], who


def look(P, origin, pix):
    """Seen from VIEWS: (which points are seen from one at least, the silhouette of each view as a bool image)."""
    seen, masks = np.zeros(len(P), bool), []
    size = 2 * GRID
    for d in VIEWS:
        u = np.cross(d, (0.0, 0, 1) if abs(d[2]) < 0.9 else (1.0, 0, 0))
        u /= np.linalg.norm(u)
        v = np.cross(d, u)
        Q = P - origin
        x = np.clip(np.floor(Q @ u / pix).astype(np.int64) + size // 2, 1, size - 2)
        y = np.clip(np.floor(Q @ v / pix).astype(np.int64) + size // 2, 1, size - 2)
        at, depth = y * size + x, Q @ d
        z = np.full(size * size, np.inf)
        np.minimum.at(z, at, depth)
        seen |= depth <= z[at] + 2 * pix
        full = np.isfinite(z).reshape(size, size)
        grown = full
        for axis in (0, 1):  # holes of the sampling: grown by one pixel, then shrunk again
            grown = grown | np.roll(grown, 1, axis) | np.roll(grown, -1, axis)
        for axis in (0, 1):
            grown = grown & np.roll(grown, 1, axis) & np.roll(grown, -1, axis)
        masks.append(full | grown)
    return seen, masks


def border(mask):
    inner = mask & np.roll(mask, 1, 0) & np.roll(mask, -1, 0) & np.roll(mask, 1, 1) & np.roll(mask, -1, 1)
    return np.argwhere(mask & ~inner).astype(np.float32)


def outline(a, b):
    """The largest distance, in pixels, from the border of one of two silhouettes to the border of the other (the worst view)."""
    worst = 0.0
    for p, q in zip(a, b):
        p, q = border(p), border(q)
        if not len(p) or not len(q):
            worst = max(worst, float(2 * GRID if len(p) or len(q) else 0))
            continue
        codes = [np.ascontiguousarray(x[:, 0] * 4096 + x[:, 1]) for x in (p, q)]
        for x, y, mine, other in ((p, q, *codes), (q, p, *codes[::-1])):
            x = x[~np.isin(mine, other)]  # a pixel both have is at distance 0
            yy = (y * y).sum(1)
            for i in range(0, len(x), 500):
                c = x[i:i + 500]
                d = (c * c).sum(1)[:, None] + yy[None] - 2 * c @ y.T
                worst = max(worst, float(np.sqrt(max(d.min(1).max(), 0))))
    return worst


# ---------------------------------------------------------------- joints

def motions(pieces, sheet, man):
    """(parent of every node, how far each joint's motion moves a point of what hangs from it, belt -> (parent, pad pitch)); m."""
    parent, joints = {}, {}
    for line in sheet.lines:
        f = line.rstrip("\r").split("\t")
        if f[0] == "giunto":
            parent[f[1]] = "" if f[2] == "-" else f[2]
            joints[f[1]] = (f[3], np.array(f[4].split(), float) / 1000, np.array(f[5].split(), float), float(f[6]), float(f[7]), float(f[8]))
    for v in (man.doc or {}).get("virtualJoints", []):
        parent[v["name"]] = v["parent"]
        joints[v["name"]] = (v["kind"], np.array(man.point(v["pivot"])[0][0]) / 1000, np.array(v["axis"].split(), float), v["rest"], v["min"], v["max"])
    belts = {f[1]: "" if f[2] == "-" else f[2] for f in (l.split("\t") for l in sheet.lines) if f[0] == "cingolo"}
    under = {n: [] for n in joints}
    for p in pieces:
        n = belts[sheet.pads[p.pad][1]] if p.pad is not None else p.node
        while n:
            under[n].append(p.V)
            n = parent[n]
    far = {}
    for name, (kind, pivot, axis, rest, lo, hi) in joints.items():
        most = max(hi - rest, rest - lo)
        if not under[name]:
            far[name] = 0.0
        elif kind == "traslazione":
            far[name] = most / 1000
        else:
            r = np.concatenate(under[name]) - pivot
            a = axis / np.linalg.norm(axis)
            radius = float(np.linalg.norm(r - np.outer(r @ a, a), axis=1).max())
            far[name] = 2 * radius * float(np.sin(np.radians(min(most, 180)) / 2))
    pitch = {}
    for belt, up in belts.items():
        s = np.sort([float(sheet.lines[n].split("\t")[3]) for n, b, _ in sheet.pads if b == belt]) / 1000
        pitch[belt] = (up, float(np.median(np.diff(s))) if len(s) > 1 else np.inf)
    return parent, far, pitch


# ---------------------------------------------------------------- one part

class Mesh:
    __slots__ = ("V", "F", "kind")

    def __init__(self, V, F, kind):
        self.V, self.F, self.kind = V, F, kind  # kind: one per triangle


def solids_of(pieces):
    """The connected solids of a part, whatever their materials."""
    V, F, kind, n = [], [], [], 0
    for p in pieces:
        V.append(p.V), F.append(p.F + n), kind.append(np.full(len(p.F), p.kind))
        n += len(p.V)
    V, F, kind = np.concatenate(V), np.concatenate(F), np.concatenate(kind)
    _, first, inv = np.unique(np.round(V / 1e-6).astype(np.int64), axis=0, return_index=True, return_inverse=True)
    W, G = V[first], inv.ravel()[F]
    ok = (G[:, 0] != G[:, 1]) & (G[:, 1] != G[:, 2]) & (G[:, 0] != G[:, 2])
    G, kind = G[ok], kind[ok]
    lab = cs.components(len(W), G)[G[:, 0]]
    o = np.argsort(lab, kind="stable")
    out = []
    for g in np.split(o, np.flatnonzero(np.diff(lab[o])) + 1):
        u, f = np.unique(G[g], return_inverse=True)
        out.append(Mesh(W[u], f.reshape(-1, 3), kind[g]))
    return out


class Part:
    """The solids of one rigid part of level 1, with the points of each that can be seen."""

    def __init__(self, pieces, origin, pix, rng):
        self.solids = solids_of(pieces)
        V = np.concatenate([s.V for s in self.solids])
        n = np.cumsum([0] + [len(s.V) for s in self.solids])
        F = np.concatenate([s.F + k for s, k in zip(self.solids, n)])
        self.kind = np.concatenate([s.kind for s in self.solids])
        self.tree = cs.Tree(V, F)
        self.rng = rng
        self.seen = None


def fewer(solid, tol):
    """The solid's own mesh collapsed within `tol` of it, both ways; the solid itself when nothing else is."""
    for aim in (tol, tol / 3):
        V, F, kind = cs.reduce((solid.V, solid.F, solid.kind), aim)
        if len(F) >= min(4, len(solid.F)):
            return Mesh(V, F, kind)
    return solid


def hull(part, items, tol):
    """The convex hull of the solids, collapsed, when it is within `tol` of what is seen of them and of the part; else None."""
    P = np.concatenate([part.solids[i].V for i in items])
    m = m3.Manifold.hull_points(P)
    if m.is_empty() or m.status() != m3.Error.NoError:
        return None
    V, F, _ = cs.arrays(m)
    if len(F) < 4:
        return None
    small = cs.reduce((V, F, np.zeros(len(F), np.int64)), tol / 2)
    if len(small[1]) >= 4:
        V, F = small[0], small[1]
    seen = np.concatenate([part.seen[i] for i in items])
    tree = cs.Tree(V, F)
    if len(seen) and (tree.distance(seen[::8]).max() > tol or tree.distance(seen).max() > tol):
        return None
    on = spread(V[F], max(tol, np.sqrt(cs.area(V, F) / 600)), part.rng)[0]
    if part.tree.distance(on).max() > tol:
        return None
    centres = V[F].mean(1)
    kind = part.kind[part.tree.order[part.tree.nearest(centres)[1]]]
    return Mesh(V, F, kind)


def cover(part, items, tol):
    """Meshes that stand for the solids `items` within `tol`, as few triangles as this finds."""
    whole = hull(part, items, tol)
    if len(items) == 1:
        own = fewer(part.solids[items[0]], tol)
        if whole is None:
            return [own]
        if len(own.F) < len(whole.F):
            seen = part.seen[items[0]]
            if not len(seen) or cs.Tree(own.V, own.F).distance(seen).max() <= tol:
                return [own]
        return [whole]
    if whole is not None and len(whole.F) <= max(16, 4 * len(items)):
        return [whole]
    mid = np.array([(part.solids[i].V.min(0) + part.solids[i].V.max(0)) / 2 for i in items])
    order = np.argsort(mid[:, int(np.argmax(mid.max(0) - mid.min(0)))], kind="stable")
    half = len(items) // 2
    split = cover(part, [items[i] for i in order[:half]], tol) + cover(part, [items[i] for i in order[half:]], tol)
    return split if whole is None or sum(len(m.F) for m in split) < len(whole.F) else [whole]


def rebuild(part, tol):
    """The meshes of a part at tolerance `tol`."""
    size = [float(np.linalg.norm(s.V.max(0) - s.V.min(0))) for s in part.solids]
    largest = int(np.argmax(size))
    big = [i for i in range(len(size)) if size[i] > 3 * tol or i == largest]
    n = np.cumsum([0] + [len(part.solids[i].V) for i in big])
    near = cs.Tree(np.concatenate([part.solids[i].V for i in big]), np.concatenate([part.solids[i].F + k for i, k in zip(big, n)]))
    keep = [i for i in range(len(size)) if i in big or len(part.seen[i]) and near.distance(part.seen[i]).max() > tol]
    return cover(part, keep, tol)


# ---------------------------------------------------------------- a level

class Level:
    def __init__(self):
        self.pieces = []  # (label of the part, kind, V, F)
        self.frozen, self.bones, self.triangles, self.error, self.outline, self.tol = [], 0, 0, 0.0, 0.0, 0.0


class Model:
    """Level 1, what is seen of it, and the levels made from it."""

    def __init__(self, pieces, sheet, man, L):
        self.pieces, self.sheet, self.L = pieces, sheet, L
        self.rng = np.random.default_rng(3)
        self.pix = L / GRID
        V = np.concatenate([p.V for p in pieces])
        self.origin = (V.min(0) + V.max(0)) / 2
        n = np.cumsum([0] + [len(p.V) for p in pieces])
        F = np.concatenate([p.F + k for p, k in zip(pieces, n)])
        self.tree = cs.Tree(V, F)
        T = V[F]
        P, who = spread(T, self.pix / 2.5, self.rng)
        seen, self.masks = look(P, self.origin, self.pix)
        P, who = P[seen], who[seen]
        near = np.array([(x, y, z) for x in (-1, 0, 1) for y in (-1, 0, 1) for z in (-1, 0, 1)])
        cells = np.unique(self.cell(P), axis=0)
        self.shown = np.unique(np.concatenate([self.code(cells + d) for d in near]))  # the cells at or beside a seen point
        cell = np.floor(P / (2 * self.pix)).astype(np.int64)
        first = np.sort(np.unique(np.column_stack([cell, who]), axis=0, return_index=True)[1])
        if len(first) > SEEN:
            first = np.sort(self.rng.choice(first, SEEN, replace=False))
        self.seen = P[first]
        kind = np.concatenate([np.full(len(p.F), p.kind) for p in pieces])
        area = np.linalg.norm(np.cross(T[:, 1] - T[:, 0], T[:, 2] - T[:, 0]), axis=1) / 2
        self.share = {int(k): float(area[kind == k].sum() / area.sum()) for k in np.unique(kind)}
        self.parent, self.far, self.pitch = motions(pieces, sheet, man)
        self.parts = {}  # the pieces in it -> Part, kept: levels share most of them

    def cell(self, P):
        return np.floor((P - self.origin) / self.pix).astype(np.int64)

    @staticmethod
    def code(cells):
        return ((cells[:, 0] + 4096) << 26) + ((cells[:, 1] + 4096) << 13) + cells[:, 2] + 4096

    def frozen(self, tol):
        return [n for n in self.far if self.far[n] <= tol] + [b for b, (_, pitch) in self.pitch.items() if pitch <= tol]

    def groups(self, frozen):
        """label of a part -> (its node, its pieces), with `frozen` held at rest."""
        groups = {}
        for i, p in enumerate(self.pieces):
            belt = None if p.pad is None else self.sheet.pads[p.pad][1]
            node = self.pitch[belt][0] if belt else p.node
            while node in frozen:
                node = self.parent[node]
            if belt and belt not in frozen:
                label = f"{belt}/pattino_{p.pad}"
            else:
                label = node
            groups.setdefault(label, (node, []))[1].append(i)
        return groups

    def part(self, members):
        key = tuple(members)
        if key not in self.parts:
            part = Part([self.pieces[i] for i in members], self.origin, self.pix, self.rng)
            V = [s.V[s.F] for s in part.solids]
            n = np.cumsum([0] + [len(t) for t in V])
            P, who = spread(np.concatenate(V), self.pix / 2.5, self.rng)
            near = np.isin(self.code(self.cell(P)), self.shown)
            solid = np.searchsorted(n, who, "right") - 1
            part.seen = []
            for k in range(len(part.solids)):
                p = P[near & (solid == k)]
                part.seen.append(p[::max(1, len(p) // 200)])
            self.parts[key] = part
        return self.parts[key]

    def make(self, tol):
        level = Level()
        level.tol, level.frozen = tol, self.frozen(tol)
        nodes = set()
        for label, (node, members) in sorted(self.groups(set(level.frozen)).items()):
            meshes = rebuild(self.part(members), tol)
            nodes.add(node)
            for m in meshes:
                level.pieces.append((label, m))
        level.bones = len(nodes)
        level.triangles = sum(len(m.F) for _, m in level.pieces)
        return level

    def paint(self, level):
        """Every material that shows on level 1, and the team's share of it, stays on the level."""
        kinds = np.concatenate([m.kind for _, m in level.pieces])
        T = np.concatenate([m.V[m.F] for _, m in level.pieces])
        area = np.linalg.norm(np.cross(T[:, 1] - T[:, 0], T[:, 2] - T[:, 0]), axis=1) / 2
        wanted = [k for k, s in sorted(self.share.items()) if s >= SHARE or k % 2]
        centres = T.mean(1)
        for k in wanted:
            want = self.share[k] * area.sum() if k % 2 else 0.0
            have = area[kinds == k].sum()
            if have >= 0.6 * want and have > 0:
                continue
            tree = cs.Tree(*self.mesh_of(k))
            d = tree.distance(centres)
            for i in np.lexsort((-area, d)):
                if kinds[i] == k:
                    continue
                if have > 0 and (have >= want or have + area[i] > 1.4 * want):
                    continue
                if (kinds == kinds[i]).sum() == 1 and kinds[i] in wanted:
                    continue  # the last of another material
                kinds[i] = k
                have += area[i]
                if have >= want:
                    break
        n = 0
        for _, m in level.pieces:
            m.kind = kinds[n:n + len(m.F)]
            n += len(m.F)

    def mesh_of(self, kind):
        ps = [p for p in self.pieces if p.kind == kind]
        n = np.cumsum([0] + [len(p.V) for p in ps])
        return np.concatenate([p.V for p in ps]), np.concatenate([p.F + k for p, k in zip(ps, n)])

    def measure(self, level):
        """The level's error and outline difference against level 1 (without level 1's own)."""
        V = np.concatenate([m.V for _, m in level.pieces])
        n = np.cumsum([0] + [len(m.V) for _, m in level.pieces])
        F = np.concatenate([m.F + k for (_, m), k in zip(level.pieces, n)])
        tree = cs.Tree(V, F)
        P, _ = spread(V[F], self.pix / 2.5, self.rng)
        seen, masks = look(P, self.origin, self.pix)
        P = P[seen]
        P = P[::max(1, len(P) // SEEN)]
        frozen = max([self.far[f] if f in self.far else self.pitch[f][1] for f in level.frozen], default=0.0)
        level.error = max(float(tree.distance(self.seen).max()), float(self.tree.distance(P).max()), float(frozen))
        level.outline = outline(self.masks, masks) * self.pix

    def chain(self):
        """The levels after the first."""
        out, before, tol = [], sum(len(p.F) for p in self.pieces), 0.0
        steps = [("tol", t / 100 * self.L) for t in TOLERANCES] + [("triangles", b) for b in BUDGETS]
        for n, (way, value) in enumerate(steps):
            if len(out) == MOST - 1:
                break
            last = n == len(steps) - 1
            if way == "tol":
                level = self.make(value)
            else:
                if value > FEWER * before and not last:
                    continue
                goal = value if not last else min(value, max(int(FEWER * before), 60))
                lo, hi, level = max(tol, self.L / 1000), COARSEST * self.L, None
                for _ in range(8):
                    mid = float(np.sqrt(lo * hi))
                    got = self.make(mid)
                    if got.triangles <= goal:
                        hi, level = mid, got
                        if got.triangles >= 0.7 * goal:
                            break
                    else:
                        lo = mid
                    if hi / lo < 1.08:
                        break
                level = level or self.make(COARSEST * self.L)
            tol = max(tol, level.tol)
            if level.triangles > FEWER * before:
                continue
            self.paint(level)
            self.measure(level)
            out.append(level)
            before = level.triangles
        return out


# ---------------------------------------------------------------- files

def table(name, rows):
    """rows = (file, triangles, bones, error m, outline m, frozen names), level 1 first."""
    lines = [f"# levels of detail of '{name}' (simplify_cad.py --levels): mm; livello N FILE TRIANGLES BONES ERROR OUTLINE; fermo N JOINT_OR_BELT"]
    for n, (file, triangles, bones, error, edge, frozen) in enumerate(rows, 1):
        lines.append(f"livello\t{n}\t{file}\t{triangles}\t{bones}\t{1000 * error:.2f}\t{1000 * edge:.2f}")
        lines += [f"fermo\t{n}\t{j}" for j in sorted(frozen)]
    return "\n".join(lines) + "\n"


def write_level(path, name, level, kinds):
    """One glb of a level: a piece per (part, material), named as level 1's are."""
    by = {}
    for label, m in level.pieces:
        for k in np.unique(m.kind):
            by.setdefault((label, int(k)), []).append((m.V, m.F[m.kind == k]))
    written = []
    for (label, k), meshes in sorted(by.items()):
        V, F, N, n = [], [], [], 0
        for v, f in meshes:
            used, g = np.unique(f, return_inverse=True)
            v, f = v[used], g.reshape(-1, 3)
            a, b, c = cs.split_corners(v, f, cs.corner_normals((v, f), v, f))
            V.append(a), N.append(b), F.append(c + n)
            n += len(a)
        material, team = kinds[k]
        written.append((material, (label + "/" if label else "") + "guscio" + ("_squadra" if team else ""),
                        np.concatenate(V), np.concatenate(N), np.concatenate(F), None))
    cad_files.write_glb(path, name, written)
    return sum(len(w[4]) for w in written)


def write(folder, name, parts, sheet, man, kinds, L, own):
    """Writes the levels and their table into `folder`, beside level 1; returns the report's lines.
    parts = simplify_cad's, after the work; own = level 1's largest deviation from the original, m."""
    pieces = [Piece(V, F, kind, p.node if p.pad is None else "", None) for p in parts for kind, V, _, F in p.out]
    pad_of = {}
    for k, (_, _, ids) in enumerate(sheet.pads):
        for i in ids:
            pad_of[i] = k
    at = 0
    for p in parts:
        for _ in p.out:
            if p.pad is not None:
                pieces[at].pad = pad_of[p.pieces[0].index]
            at += 1
    model = Model(pieces, sheet, man, L)
    levels = model.chain()
    first = len({p.node if p.pad is None else model.pitch[sheet.pads[p.pad][1]][0] for p in pieces})
    rows = [(f"{name}.glb", sum(len(p.F) for p in pieces), first, own, own, [])]
    error, edge = own, own
    for n, level in enumerate(levels, 2):
        file = f"{name}.lod{n}.glb"
        triangles = write_level(folder / file, name, level, kinds)
        error, edge = max(error, level.error + own), max(edge, level.outline + own)
        rows.append((file, triangles, level.bones, error, edge, level.frozen))
    (folder / f"{name}.livelli.txt").write_text(table(name, rows), encoding="utf-8")
    return [f"  level {n}: {t:,} triangles, {b} bones, {len(fr)} frozen, error {1000 * e:.1f} mm ({100 * e / L:.2f} % of L), outline {1000 * o:.1f} mm"
            for n, (_, t, b, e, o, fr) in enumerate(rows, 1)]
