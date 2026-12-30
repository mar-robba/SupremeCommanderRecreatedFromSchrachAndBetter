"""Levels of detail of a light CAD model (track C, S3; `simplify_cad.py --levels`): lighter and lighter copies of level 1
(S1's shells), each with the largest distance it can be from the original, for the game to choose by size on screen.

A level has a tolerance T. Joints (and belts) are frozen, those that move least first, as long as the motions of the
frozen ones above any point add up to no more than T: a frozen joint's pieces join its parent's part at rest. Each part left is rebuilt from its solids: what is out of sight or within T of the large solids goes,
and clusters of solids become their convex hull, or one solid its own collapsed mesh, whichever needs fewer triangles
within T.

Paint: every material seen on level 1 that is the team's, glows, or has at least SHARE of the visible surface keeps on each
level about the same share of the visible surface (large triangles are cut to paint a patch of them); the other materials
may vanish. A glow is painted only where level 1 shows it, the whole patch within the level's tolerance, at most the last of
TOLERANCES plus two pixels of the GRID (`Model.close`): glowing pieces inside the body after the rebuild, or effects merged into it, would otherwise come back as dots and
faces on the guns or the turret. A lamp whose share finds no such place returns as its own solid (`Model.relight`); what
is still missing is lost.

The error written is measured again on the level, part by part, from samples of what can be seen (VIEWS directions), both
ways against level 1: at each sample, the distance at rest plus the sum of the motions of the frozen joints (and belts) above
it, then level 1's own deviation. So it holds in every pose, as far as the samples go: it is sampled, not searched exactly
as level 1's is (S1). Lengths are metres in the CAD frame."""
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
SHARE = 0.005                   # a material with this share of level 1's visible surface keeps it; team and glow always
OVER, UNDER = 1.25, 0.8         # of its share of level 1: a material outside this is repainted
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


def visible(V, F, origin, pix, rng):
    """(samples, triangle of each, which samples are seen, silhouettes, visible area of every triangle) of a surface."""
    T = V[F]
    P, who = spread(T, pix / 2.5, rng)
    seen, masks = look(P, origin, pix)
    area = np.linalg.norm(np.cross(T[:, 1] - T[:, 0], T[:, 2] - T[:, 0]), axis=1) / 2
    part = area / np.bincount(who, minlength=len(F))
    return P, who, seen, masks, np.bincount(who[seen], part[who[seen]], len(F))


def border(mask):
    inner = mask & np.roll(mask, 1, 0) & np.roll(mask, -1, 0) & np.roll(mask, 1, 1) & np.roll(mask, -1, 1)
    return np.argwhere(mask & ~inner).astype(np.float32)


def outline(a, b):
    """The largest distance, in pixels, from a pixel of one silhouette to the other silhouette, both ways (the worst view).
    Not from border to border: a pinhole in the middle of a face is one pixel of difference, not its way to the edge."""
    worst = 0.0
    for p, q in zip(a, b):
        for mine, other in ((p, q), (q, p)):
            x, y = np.argwhere(mine & ~other).astype(np.float32), border(other)
            if not len(x):
                continue
            if not len(y):
                return float(2 * GRID)
            yy = (y * y).sum(1)
            for i in range(0, len(x), 500):
                c = x[i:i + 500]
                d = (c * c).sum(1)[:, None] + yy[None] - 2 * c @ y.T
                worst = max(worst, float(np.sqrt(max(d.min(1).max(), 0))))
    return worst


def nearest_point(X, P):
    """The distance from every point of `X` to the nearest of `P` (both not empty)."""
    out, pp = np.empty(len(X)), (P * P).sum(1)
    step = max(1, 4_000_000 // len(P))
    for i in range(0, len(X), step):
        x = X[i:i + step]
        out[i:i + step] = np.sqrt(np.maximum(((x * x).sum(1)[:, None] + pp[None] - 2 * x @ P.T).min(1), 0))
    return out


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
    def above(n):
        while n:
            yield n
            n = parent[n]

    pitch = {}
    for belt, up in belts.items():
        t = np.sort([float(sheet.lines[n].split("\t")[3]) for n, b, _ in sheet.pads if b == belt]) / 1000
        pitch[belt] = (up, float(np.median(np.diff(t))) if len(t) > 1 else np.inf)
    under = {n: [] for n in joints}  # joint -> (piece, its node, how far a belt moves it below its node)
    for p in pieces:
        belt = None if p.pad is None else sheet.pads[p.pad][1]
        node = pitch[belt][0] if belt else p.node
        for n in above(node):
            under[n].append((p.V, node, pitch[belt][1] if belt and np.isfinite(pitch[belt][1]) else 0.0))
    far = {}
    for name in sorted(joints, key=lambda n: -len(list(above(n)))):  # the deepest first
        kind, pivot, axis, rest, lo, hi = joints[name]
        most = max(hi - rest, rest - lo)
        if not under[name]:
            far[name] = 0.0
        elif kind == "traslazione":
            far[name] = most / 1000
        else:
            a = axis / np.linalg.norm(axis)
            radius = 0.0
            for V, node, moved in under[name]:  # the joints below may have carried the point further from this axis
                for n in above(node):
                    if n == name:
                        break
                    moved += far[n]
                r = V - pivot
                radius = max(radius, float(np.linalg.norm(r - np.outer(r @ a, a), axis=1).max()) + moved)
            far[name] = 2 * radius * float(np.sin(np.radians(min(most, 180)) / 2))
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
        self.pieces = []  # (label of the part, Mesh)
        self.groups = {}  # label of a part -> the pieces of level 1 in it
        self.frozen, self.bones, self.triangles, self.error, self.outline, self.tol = [], 0, 0, 0.0, 0.0, 0.0


class Model:
    """Level 1, what is seen of it, and the levels made from it."""

    def __init__(self, pieces, sheet, man, L, kinds=(), glow=()):
        """kinds = (material, team) of every kind a piece may have; glow = the names of the glowing materials."""
        self.pieces, self.sheet, self.L = pieces, sheet, L
        self.marked = {k for k, (material, team) in enumerate(kinds) if team or material in glow}
        self.glowing = {k for k, (material, _) in enumerate(kinds) if material in glow}
        self.rng = np.random.default_rng(3)
        self.pix = L / GRID
        V = np.concatenate([p.V for p in pieces])
        self.origin = (V.min(0) + V.max(0)) / 2
        n = np.cumsum([0] + [len(p.V) for p in pieces])
        F = np.concatenate([p.F + k for p, k in zip(pieces, n)])
        self.tree = cs.Tree(V, F)
        P, who, seen, self.masks, vis = visible(V, F, self.origin, self.pix, self.rng)
        P, who = P[seen], who[seen]
        near = np.array([(x, y, z) for x in (-1, 0, 1) for y in (-1, 0, 1) for z in (-1, 0, 1)])
        cells = np.unique(self.cell(P), axis=0)
        self.shown = np.unique(np.concatenate([self.code(cells + d) for d in near]))  # the cells at or beside a seen point
        cell = np.floor(P / (2 * self.pix)).astype(np.int64)
        first = np.sort(np.unique(np.column_stack([cell, who]), axis=0, return_index=True)[1])
        if len(first) > SEEN:
            first = np.sort(self.rng.choice(first, SEEN, replace=False))
        self.seen = P[first]
        piece = np.repeat(np.arange(len(pieces)), [len(p.F) for p in pieces])
        self.seen_piece = piece[who[first]]
        self.seen_kind = np.array([p.kind for p in pieces])[self.seen_piece]
        kind = np.concatenate([np.full(len(p.F), p.kind) for p in pieces])
        self.share = {int(k): float(vis[kind == k].sum() / vis.sum()) for k in np.unique(kind)}
        self.parent, self.far, self.pitch = motions(pieces, sheet, man)
        self.parts = {}  # the pieces in it -> Part, kept: levels share most of them

    def cell(self, P):
        return np.floor((P - self.origin) / self.pix).astype(np.int64)

    @staticmethod
    def code(cells):
        return ((cells[:, 0] + 4096) << 26) + ((cells[:, 1] + 4096) << 13) + cells[:, 2] + 4096

    def chain_of(self, piece):
        """(joint or belt, how far it moves) of everything above a piece."""
        belt = None if piece.pad is None else self.sheet.pads[piece.pad][1]
        if belt:
            yield belt, self.pitch[belt][1]
        node = self.pitch[belt][0] if belt else piece.node
        while node:
            yield node, self.far[node]
            node = self.parent[node]

    def frozen(self, tol):
        """What is held still at `tol`: those that move least first, while no piece's frozen chain adds up to more."""
        chains = [dict(self.chain_of(p)) for p in self.pieces]
        total, out = np.zeros(len(self.pieces)), []
        moves = [*self.far.items(), *((b, pitch) for b, (_, pitch) in self.pitch.items())]
        for name, far in sorted(moves, key=lambda m: (m[1], m[0])):
            under = [i for i, c in enumerate(chains) if name in c]
            if far + (total[under].max() if under else 0.0) <= tol:
                total[under] += far
                out.append(name)
        return out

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
            level.groups[label] = members
            for m in meshes:  # a copy: paint changes it, and a mesh may be a part's own solid
                level.pieces.append((label, Mesh(m.V, m.F, m.kind.copy())))
        level.bones = len(nodes)
        level.triangles = sum(len(m.F) for _, m in level.pieces)
        return level

    def close(self, level):
        """How far from where level 1 shows it a glow may be on `level`."""
        return min(level.tol, TOLERANCES[-1] / 100 * self.L) + 2 * self.pix

    def relight(self, level, room):
        """A lamp the rebuild left under the surface (too small for the tolerance) and the paint could not put back, the
        level's faces round it being too large: its own solid returns, collapsed (finer if still short), the largest first, until its material has
        UNDER of its share. A lamp already on the level (the level's glow within `close` of it
        has half the area it shows) is not returned again. Only a lamp level 1 shows, at least 4 pixels of the GRID across, that sits on the level (never
        one that would hang in the air), and only up to `room` triangles."""
        close = self.close(level)

        def whole_level():
            n = np.cumsum([0] + [len(m.V) for _, m in level.pieces])
            V = np.concatenate([m.V for _, m in level.pieces])
            return V, np.concatenate([m.F + k for (_, m), k in zip(level.pieces, n)])

        for k in sorted(self.glowing & set(self.share)):
            shows = self.seen[self.seen_kind == k]
            if not len(shows):
                continue
            V, F = whole_level()
            under = cs.Tree(V, F)
            T = V[F[np.concatenate([m.kind for _, m in level.pieces]) == k]]  # the glow the level has already
            centres = T.mean(1)
            lit = np.linalg.norm(np.cross(T[:, 1] - T[:, 0], T[:, 2] - T[:, 0]), axis=1) / 2
            lamps = []
            for label, members in sorted(level.groups.items()):
                mine = [self.pieces[i] for i in members if self.pieces[i].kind == k]
                for solid in solids_of(mine) if mine else []:
                    all_of = spread(solid.V[solid.F], self.pix, np.random.default_rng(0))[0]
                    on = all_of[nearest_point(all_of, shows) <= 2 * self.pix]
                    if len(on) and np.linalg.norm(np.ptp(solid.V, axis=0)) >= 4 * self.pix and under.distance(on).min() <= close:
                        there = lit[nearest_point(centres, on) <= close].sum() if len(lit) else 0.0
                        if there >= 0.5 * cs.area(solid.V, solid.F) * len(on) / len(all_of):
                            continue  # half of what it shows, or more, glows there already
                        lamps.append((-cs.area(solid.V, solid.F), len(lamps), label, solid))
            def short():
                V, F = whole_level()
                kind = np.concatenate([m.kind for _, m in level.pieces])
                vis = visible(V, F, self.origin, self.pix, np.random.default_rng(1))[4]
                return vis[kind == k].sum() < UNDER * self.share[k] * vis.sum()

            for *_, label, solid in sorted(lamps, key=lambda l: l[:2]):
                if not short():
                    break
                put = 0  # triangles of this lamp in the level
                for aim in (close, close / 4):  # finer when the face round it still hides too much of the coarse one
                    lamp = fewer(solid, aim)
                    if len(lamp.F) - put > room or put and not short():
                        break
                    if put:
                        level.pieces.pop()
                    room -= len(lamp.F) - put
                    put = len(lamp.F)
                    level.pieces.append((label, Mesh(lamp.V.copy(), lamp.F.copy(), np.full(len(lamp.F), k))))

    def paint(self, level, room=np.inf):
        """Every material that matters keeps about its share of the visible surface (module header); the one with the
        largest share takes what is left. A triangle too large for what is wanted is cut: an inner copy of it of the
        area asked and a ring of six round it, so no edge of a neighbour is split. A glow the paint cannot place
        gets its lamp back (`relight`), up to `room` triangles for the whole level."""
        meshes = [m for _, m in level.pieces]
        V = [list(m.V) for m in meshes]
        F = [(n, list(f)) for n, m in enumerate(meshes) for f in m.F]
        kinds = list(np.concatenate([m.kind for m in meshes]))
        size = np.cumsum([0] + [len(m.V) for m in meshes])
        P = np.concatenate([m.V for m in meshes])
        G = np.concatenate([m.F + k for m, k in zip(meshes, size)])
        S, _, lit, _, vis = visible(P, G, self.origin, self.pix, self.rng)
        vis, S = list(vis), S[lit]
        T = P[G]
        area = list(np.linalg.norm(np.cross(T[:, 1] - T[:, 0], T[:, 2] - T[:, 0]), axis=1) / 2)
        centres, total, cut = T.mean(1), sum(vis), set()
        base = max(self.share, key=self.share.get)
        wanted = {k for k, s in self.share.items() if s > 0 and (s >= SHARE or k in self.marked)}
        want = {k: self.share[k] * total for k in self.share}
        far = {}  # kind -> how far every triangle is from that material on level 1

        tot = dict.fromkeys({*self.share, *(int(q) for q in kinds)}, 0.0)  # visible area of every material, kept up to date
        for v, q in zip(vis, kinds):
            tot[int(q)] += v

        # a glow goes no farther than this from where level 1 shows it, on the coarse levels too: all of a material's share
        # would else pile up on the few glows left there, several times their size
        close = self.close(level)
        shows = {k: self.seen[self.seen_kind == k] for k in self.glowing}
        # what of the level is seen there: a patch is centred on it, not on a face under the lamp's own
        open_ = {k: S[nearest_point(S, shows[k]) <= close] if len(shows[k]) else shows[k] for k in self.glowing}

        spots = {}  # (triangle, glow) -> (its distance from where level 1 shows the glow, its nearest point to there)

        def spot(i, k):
            if (i, k) not in spots:
                n, f = F[i]
                at = np.array([V[n][x] for x in f])
                mid, far_off = at.mean(0), (np.inf, None)
                reach = np.linalg.norm(at - mid, axis=1).max()
                if len(shows[k]) and nearest_point(mid[None], shows[k])[0] <= close + reach:
                    points = np.concatenate([mid[None], spread(at[None], self.pix, np.random.default_rng(i))[0]])
                    d = nearest_point(points, shows[k])
                    on = points[d <= close]
                    on = on[::max(1, len(on) // 64)]
                    if len(on) and len(open_[k]):
                        on = on[nearest_point(on, open_[k]) <= self.pix]
                    else:
                        on = on[:0]
                    if len(on):  # of the seen ones, the one with the most of the glow round it
                        round_it = [int((np.linalg.norm(shows[k] - q, axis=1) <= close).sum()) for q in on]
                        far_off = (float(d.min()), 0.98 * on[int(np.argmax(round_it))] + 0.02 * mid)
                spots[i, k] = far_off
            return spots[i, k]

        def placed(i, k, share=1.0):
            """How much of `share` of triangle i may be painted k, and round which point the patch `split` cuts: any of it
            round the centre, but a glow only where level 1 shows it, all of the patch (a long face with its middle near a
            lamp would carry it far off); the patch shrinks until it fits, and (0, None) is no place at all."""
            n, f = F[i]
            at = np.array([V[n][x] for x in f])
            if k not in self.glowing:
                return share, at.mean(0)
            far_off, centre = spot(i, k)
            if centre is None:
                return 0.0, None
            while share > 0.001:
                patch = centre + np.sqrt(share) * (at - centre)
                points = np.concatenate([patch, spread(patch[None], 2 * self.pix, np.random.default_rng(i))[0]])
                if nearest_point(points, shows[k]).max() <= close:
                    return share, centre
                share /= 2
            return 0.0, None

        def whole(i, k):
            return placed(i, k)[0] == 1.0

        def have(k):
            return tot.get(k, 0.0)

        def give(i, k):
            tot[int(kinds[i])] -= vis[i]
            tot[k] += vis[i]
            kinds[i] = k

        def distance(k):
            if k in self.glowing:
                return lambda i: spot(i, k)[0]
            if k not in far:
                far[k] = cs.Tree(*self.mesh_of(k)).distance(centres)
            d = far[k]
            return lambda i: d[i] if i < len(d) else d[parent[i]]

        parent = {}

        def split(i, inner, ring, share, centre=None):
            """Triangle i becomes `share` of its area painted `inner`, round `centre` (its own when None), and a ring painted
            `ring`."""
            n, (a, b, c) = F[i]
            at = [V[n][x] for x in (a, b, c)]
            mid, r, m = sum(at) / 3 if centre is None else centre, np.sqrt(share), len(V[n])
            V[n] += [mid + r * (p - mid) for p in at]
            A, B, C = m, m + 1, m + 2
            F[i] = (n, [A, B, C])
            around = [[a, b, B], [a, B, A], [b, c, C], [b, C, B], [c, a, A], [c, A, C]]
            v, s = vis[i], area[i]
            tot[int(kinds[i])] -= v
            tot[inner] += share * v
            tot[ring] += (1 - share) * v
            kinds[i], vis[i], area[i] = inner, share * v, share * s
            cut.add(i)
            for key in [key for key in spots if key[0] == i]:
                del spots[key]
            for f in around:
                parent[len(F)] = parent.get(i, i)
                F.append((n, f)), kinds.append(ring), vis.append((1 - share) * v / 6), area.append((1 - share) * s / 6)

        for i, k in enumerate([int(q) for q in kinds]):  # a face rebuilt from the nearest triangle may glow anywhere
            if k != base and not whole(i, k):
                give(i, base)
        for k in sorted(set(int(q) for q in kinds) - {base}):  # first, what has too much gives it to the largest
            most = OVER * want.get(k, 0.0) if k in wanted else max(OVER * want.get(k, 0.0), SHARE * total)
            now, d = have(k), distance(k)
            if now <= most:
                continue
            for i in sorted((i for i in range(len(F)) if kinds[i] == k), key=lambda i: (-d(i), -vis[i], i)):
                if now <= most:
                    break
                if now - vis[i] >= (want[k] if k in wanted else 0.0):
                    give(i, base)
                    now -= vis[i]
                elif vis[i] > 0:  # keep a patch of it
                    keep = (want[k] if k in wanted else 0.0) - (now - vis[i])
                    share = float(np.clip(keep / vis[i], 0.02, 0.98))
                    now -= (1 - share) * vis[i]
                    split(i, k, base, share)
        for k in sorted(wanted - {base}, key=lambda k: (-want[k], k)):  # then what has too little takes it
            now, d = have(k), distance(k)

            def spare(i, taken):
                """Whether `taken` of triangle i's visible area may go to k: its material keeps enough."""
                q = int(kinds[i])
                return q != k and vis[i] > 0 and (q == base or q not in wanted or have(q) - taken >= UNDER * want[q])

            order = sorted(range(len(F)), key=lambda i: (d(i), -vis[i], i))
            for i in order:
                if now >= UNDER * want[k]:
                    break
                if now + vis[i] <= OVER * want[k] and spare(i, vis[i]) and whole(i, k):
                    give(i, k)
                    now += vis[i]
            while now < UNDER * want[k]:
                need = want[k] - now
                fits = {}
                for i in range(len(F)):
                    if i not in cut and spare(i, min(need, 0.9 * vis[i])):
                        fit = placed(i, k, float(min(need / vis[i], 0.9)))
                        if fit[0]:
                            fits[i] = fit
                free = list(fits)
                if not free:
                    break
                large = [i for i in free if 0.9 * vis[i] >= need]
                if large:  # one that is seen whole, if there is one: the patch is then seen as it was asked
                    i = min(large, key=lambda i: (vis[i] < 0.8 * area[i], d(i), i))
                else:
                    i = max(free, key=lambda i: (vis[i], -i))
                share, centre = fits[i]
                now += share * vis[i]
                split(i, k, int(kinds[i]), share, centre if k in self.glowing else None)
        of = np.array([n for n, _ in F])
        for n, m in enumerate(meshes):
            at = np.flatnonzero(of == n)
            m.V, m.F, m.kind = np.array(V[n]), np.array([F[i][1] for i in at], np.int64), np.array([kinds[i] for i in at], np.int64)
        self.relight(level, room - sum(len(m.F) for m in meshes))

    def mesh_of(self, kind):
        ps = [p for p in self.pieces if p.kind == kind]
        n = np.cumsum([0] + [len(p.V) for p in ps])
        return np.concatenate([p.V for p in ps]), np.concatenate([p.F + k for p, k in zip(ps, n)])

    def held(self, level):
        """For every piece of level 1: how far the joints and belts `level` holds still move it, all of them added up."""
        return np.array([sum(far for n, far in self.chain_of(p) if n in level.frozen) for p in self.pieces])

    def measure(self, level):
        """The level's error and outline difference against level 1 (without level 1's own)."""
        V = np.concatenate([m.V for _, m in level.pieces])
        n = np.cumsum([0] + [len(m.V) for _, m in level.pieces])
        F = np.concatenate([m.F + k for (_, m), k in zip(level.pieces, n)])
        P, who, seen, masks, _ = visible(V, F, self.origin, self.pix, self.rng)
        level.outline = outline(self.masks, masks) * self.pix
        P, who = P[seen], who[seen]
        step = max(1, len(P) // SEEN)
        P, who = P[::step], who[::step]
        label = np.repeat(np.array([l for l, _ in level.pieces], object), [len(m.F) for _, m in level.pieces])[who]
        held, level.error = self.held(level), 0.0
        for name, members in level.groups.items():  # part by part: only its own part moves with a point
            mine = [m for l, m in level.pieces if l == name]
            n = np.cumsum([0] + [len(m.V) for m in mine])
            tree = cs.Tree(np.concatenate([m.V for m in mine]), np.concatenate([m.F + k for m, k in zip(mine, n)]))
            ps = [self.pieces[i] for i in members]
            n = np.cumsum([0] + [len(p.V) for p in ps])
            first = cs.Tree(np.concatenate([p.V for p in ps]), np.concatenate([p.F + k for p, k in zip(ps, n)]))
            piece = np.repeat(members, [len(p.F) for p in ps])
            at = np.isin(self.seen_piece, members)
            if at.any():
                level.error = max(level.error, float((tree.distance(self.seen[at]) + held[self.seen_piece[at]]).max()))
            Q = P[label == name]
            if len(Q):
                d, t = first.nearest(Q)
                level.error = max(level.error, float((d + held[piece[first.order[t]]]).max()))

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
            self.paint(level, FEWER * before)
            level.triangles = sum(len(m.F) for _, m in level.pieces)
            if level.triangles > FEWER * before:
                continue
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
    model = Model(pieces, sheet, man, L, kinds, man.glow)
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
