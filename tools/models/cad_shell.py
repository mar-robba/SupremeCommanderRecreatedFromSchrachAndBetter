"""Geometry of simplify_cad.py: solids of a mesh, their union, the simplified shell, exact distances, normals.

numpy + manifold3d (solids, union) + meshoptimizer (fewer triangles). Every random choice has a fixed seed: same input = same bytes.
Lengths are metres in the CAD frame (the glb's own unit)."""
import os
from concurrent.futures import ThreadPoolExecutor
import numpy as np
import manifold3d as m3
import meshoptimizer as mo

LEAF = 4  # triangles per leaf of the distance tree
BEAM = 6  # boxes followed on the way down for its first bound
NEAR = 1e-7  # m: distances are exact to this
CHUNK = 2000  # points per thread and step of a distance query
POOL = ThreadPoolExecutor(min(8, os.cpu_count() or 1))  # numpy lets the others run while it counts; the order of the results is fixed
SLACK = 0.02  # tolerances: the largest distance is exact to this
TRIES = 15  # aims tried by `shell`, each 1.2 times finer (the last tol / 13), before it keeps the union as it is


def cross_areas(V, F):
    return np.cross(V[F[:, 1]] - V[F[:, 0]], V[F[:, 2]] - V[F[:, 0]])


def area(V, F):
    return float(np.linalg.norm(cross_areas(V, F), axis=1).sum() / 2)


def volume(V, F):
    V = V - V.mean(0)
    return float(np.einsum("ij,ij->i", V[F[:, 0]], np.cross(V[F[:, 1]], V[F[:, 2]])).sum() / 6)


def diagonal(V):
    return float(np.linalg.norm(V.max(0) - V.min(0)))


# ---------------------------------------------------------------- mesh -> solids

def weld(V, F, grid=0.0):
    """Equal positions become one vertex (grid 0 = equal bits, else rounded to the grid); triangles with two equal corners go."""
    K = np.round(V / grid).astype(np.int64) if grid else (np.asarray(V, np.float32) + 0.0).view(np.int32).astype(np.int64)
    _, first, inv = np.unique(K, axis=0, return_index=True, return_inverse=True)
    G = inv.ravel()[F]
    ok = (G[:, 0] != G[:, 1]) & (G[:, 1] != G[:, 2]) & (G[:, 0] != G[:, 2])
    return np.asarray(V, np.float64)[first], G[ok]


def components(n, F):
    """Vertex -> the smallest vertex of its connected component."""
    lab = np.arange(n)
    a, b = np.concatenate([F[:, 0], F[:, 1]]), np.concatenate([F[:, 1], F[:, 2]])
    while True:
        la, lb = lab[a], lab[b]
        if (la == lb).all():
            return lab
        low = np.minimum(la, lb)
        np.minimum.at(lab, la, low)
        np.minimum.at(lab, lb, low)
        while True:
            up = lab[lab]
            if (up == lab).all():
                break
            lab = up


def manifold(V, F, ids=None):
    """A Manifold of a triangle mesh, None when it is not closed; `ids` = one original id per triangle (default: none)."""
    if ids is None:
        ids = np.zeros(len(F), np.int64)
    o = np.argsort(ids, kind="stable")
    F, ids = F[o], ids[o]
    cut = np.concatenate([[0], np.flatnonzero(np.diff(ids)) + 1])
    mesh = m3.Mesh64(vert_properties=np.ascontiguousarray(V, np.float64), tri_verts=np.ascontiguousarray(F, np.uint64),
                     run_index=np.append(cut * 3, len(F) * 3).astype(np.uint64), run_original_id=ids[cut].astype(np.uint32))
    try:
        m = m3.Manifold(mesh)
    except m3.ManifoldError:
        return None
    return m if m.status() == m3.Error.NoError and not m.is_empty() else None


def arrays(m):
    """(V, F, original id per triangle) of a Manifold."""
    q = m.to_mesh64()
    F = np.asarray(q.tri_verts).astype(np.int64)
    run = np.asarray(q.run_index).astype(np.int64) // 3
    ids = np.repeat(np.asarray(q.run_original_id).astype(np.int64), np.diff(run)) if len(F) else np.zeros(0, np.int64)
    return np.asarray(q.vert_properties)[:, :3].astype(np.float64), F, ids


class Solid:
    __slots__ = ("V", "F", "closed", "vol", "area", "diag")

    def __init__(self, V, F, closed):
        self.V, self.F, self.closed = V, F, closed
        self.vol, self.area, self.diag = volume(V, F), area(V, F), diagonal(V)

    @property
    def thickness(self):
        """Diameter of a rod, twice the thickness of a plate: 4 V / A."""
        return 4 * abs(self.vol) / max(self.area, 1e-30)


def solids(V, F):
    """The connected solids of a mesh and how many enclosed voids it had (a void of a solid is filled: nobody can see into it)."""
    best = None
    for grid in (0.0, 1e-5, 1e-4):  # equal bits first: a rounding grid can part two equal corners or close a thin gap
        W, G = weld(V, F, grid)
        lab = components(len(W), G)[G[:, 0]]
        o = np.argsort(lab, kind="stable")
        out = []
        for g in np.split(G[o], np.flatnonzero(np.diff(lab[o])) + 1):
            u, inv = np.unique(g, return_inverse=True)
            v, f = W[u], inv.reshape(-1, 3)
            out.append(Solid(v, f, manifold(v, f) is not None))
        bad = sum(not s.closed for s in out)
        if best is None or bad < best[0]:
            best = (bad, out)
        if bad == 0:
            break
    keep, voids = [], 0
    for s in best[1]:
        if s.closed and s.vol < 0:
            s = Solid(s.V, s.F[:, ::-1], True)
            lo, hi = s.V.min(0), s.V.max(0)
            if any(o.closed and o.vol > s.vol and (o.V.min(0) <= lo).all() and (o.V.max(0) >= hi).all() and inside(manifold(s.V, s.F), manifold(o.V, o.F))
                   for o in best[1]):
                voids += 1
                continue  # else it was modelled inside out: it stays, turned
        keep.append(s)
    return keep, voids


# ---------------------------------------------------------------- union and shell

def union(ms):
    """The union of closed solids, None when the library failed (its result then looks like an empty solid)."""
    m = ms[0] if len(ms) == 1 else m3.Manifold.batch_boolean(ms, m3.OpType.Add)
    return m if m.status() == m3.Error.NoError and not m.is_empty() else None


def inside(a, b):
    """Is solid a wholly inside solid b (crossing solids are not)? Never on a failed difference."""
    d = a - b
    return d.status() == m3.Error.NoError and d.volume() < 1e-6 * a.volume()


def touching(lo, hi):
    """Boxes -> the smallest index of their touching group. Sorted along the axis that leaves the fewest pairs to look at."""
    best = None
    for k in range(3):
        o = np.argsort(lo[:, k], kind="stable")
        n = np.searchsorted(lo[o, k], hi[o, k], "right") - np.arange(len(o)) - 1  # the boxes after i that begin before i ends
        if best is None or n.sum() < best[1].sum():
            best = (o, n)
    o, n = best
    pairs, ends = [np.zeros((0, 3), np.int64)], np.cumsum(n)
    a = 0
    while a < len(o):  # some millions of pairs at a time
        b = max(a + 1, int(np.searchsorted(ends, (ends[a - 1] if a else 0) + 4_000_000, "right")))
        i = np.repeat(np.arange(a, b), n[a:b])
        j = i + 1 + np.arange(len(i)) - np.repeat(ends[a:b] - n[a:b] - (ends[a - 1] if a else 0), n[a:b])
        i, j = o[i], o[j]
        hit = ((lo[i] <= hi[j]) & (hi[i] >= lo[j])).all(1)
        pairs.append(np.stack([i[hit], j[hit], j[hit]], 1))
        a = b
    return components(len(lo), np.concatenate(pairs))


def outer(m):
    """Drops the enclosed voids of a union, with whatever floats inside them. Returns (outer components, voids)."""
    parts = m.decompose()
    pos = [p for p in parts if p.volume() > 0]
    voids = len(parts) - len(pos)
    if voids and len(pos) > 1:
        whole = union(pos)
        pos = [p for p in whole.decompose() if p.volume() > 0] if whole else pos
    return pos, voids


def one_id_per_material(m):
    """Forgets which solid a triangle came from, keeps its material: only borders between materials hold the simplifier."""
    return manifold(*arrays(m)) or m


def reduce(mesh, tol):
    """(V, F, ids) with fewer triangles, about `tol` away: edges collapse where the planes round them allow it (quadric error, meshoptimizer).
    The vertices left are vertices of `mesh`. A vertex on a border between materials is given once per material: the library
    then moves it along the border only."""
    V, F, ids = mesh
    span = int(ids.max()) + 1
    key, index = np.unique(F.ravel() * span + np.repeat(ids, 3), return_inverse=True)
    vert = key // span
    out = np.empty(len(index), np.uint32)
    n = mo.simplify(out, index.ravel().astype(np.uint32), np.ascontiguousarray(V[vert] - V.mean(0), np.float32), target_index_count=0,
                    target_error=tol, options=mo.SIMPLIFY_ERROR_ABSOLUTE)
    out = out[:n].astype(np.int64)
    used, f = np.unique(vert[out], return_inverse=True)
    return V[used], f.reshape(-1, 3), key[out[::3]] % span


def shell(fine, tol, rng):
    """`fine` simplified and checked by distance both ways: 99 % of the surface within `tol` (evenly spread samples), all of it within 2 `tol`
    (`farthest`, no samples); else again with a finer aim. Returns (V, F, ids, distances gained, distances lost, (largest, its place) gained,
    the same lost, retries). A largest distance under 1.5 `tol` may be up to that."""
    A = arrays(fine)
    TA = Tree(A[0], A[1])
    pa = sample(A[0], A[1], 4 * tol, rng)
    for retry in range(TRIES + 1):
        B = reduce(A, tol / 1.2 ** retry) if retry < TRIES else A
        if len(B[1]) < 4:
            continue
        TB = Tree(B[0], B[1])
        most = (2 - SLACK) * tol
        if retry < TRIES and TB.distance(pa[::16]).max() > most:
            continue  # a sixteenth of the points is enough to refuse
        lost, gained = TB.distance(pa), TA.distance(sample(B[0], B[1], 4 * tol, rng))
        if retry < TRIES and max(lost.max(), gained.max()) > most or max(np.quantile(lost, 0.99), np.quantile(gained, 0.99)) > tol:
            continue
        far_lost = farthest(A[0], A[1], TB, 1.5 * tol, SLACK * tol, most)
        far_gained = farthest(B[0], B[1], TA, 1.5 * tol, SLACK * tol, most) if far_lost[0] <= most else far_lost
        if max(far_lost[0], far_gained[0]) <= most:
            return B[0], B[1], B[2], gained, lost, far_gained, far_lost, retry
    raise ArithmeticError("the union is not at distance 0 from itself")


# ---------------------------------------------------------------- exact distances

def sample(V, F, spacing, rng, least=1000):
    """Points spread evenly over the surface, one per spacing^2 (`least` to 6,000: enough for the 99 % limit, `farthest` finds the largest)."""
    a = np.linalg.norm(cross_areas(V, F), axis=1) / 2
    c = np.cumsum(a)
    n = int(np.clip(c[-1] / spacing ** 2, least, 6000))
    i = np.minimum(np.searchsorted(c, (np.arange(n) + rng.random(n)) / n * c[-1]), len(F) - 1)
    r, s = np.sqrt(rng.random(n))[:, None], rng.random(n)[:, None]
    return (1 - r) * V[F[i, 0]] + r * (1 - s) * V[F[i, 1]] + r * s * V[F[i, 2]]


def cross(a, b):
    """np.cross of rows, in half its time."""
    x, y, z = a.T
    u, v, w = b.T
    return np.stack([y * w - z * v, z * u - x * w, x * v - y * u], 1)


def point_triangle(P, T):
    """Exact distance of point i from triangle i."""
    a, b, c = T[:, 0], T[:, 1], T[:, 2]
    dot = lambda x, y: np.einsum("ij,ij->i", x, y)
    e, f, w = b - a, c - a, P - a
    n = cross(e, f)
    nn, ee, ff = dot(n, n), dot(e, e), dot(f, f)
    flat = nn <= 1e-16 * ee * ff  # no area, no inside: only its edges count
    nn[flat] = 1.0
    v, u = dot(cross(e, w), n) / nn, dot(cross(w, f), n) / nn
    d = np.where(~flat & (u >= 0) & (v >= 0) & (u + v <= 1), dot(w, n) ** 2 / nn, np.inf)
    g = c - b
    for r, s, long in ((w, e, ee), (w, f, ff), (P - b, g, dot(g, g))):
        r = r - np.clip(dot(r, s) / np.maximum(long, 1e-30), 0, 1)[:, None] * s
        d = np.minimum(d, dot(r, r))
    return np.sqrt(d)


class Tree:
    """Boxes over triangles in Morton order, for exact nearest distances of many points at once."""

    def __init__(self, V, F):
        T = V[F]
        lo, hi = V.min(0), V.max(0)
        q = ((T.mean(1) - lo) / np.maximum(hi - lo, 1e-12) * 1023).astype(np.int64)
        code = np.zeros(len(T), np.int64)
        for bit in range(10):
            for k in range(3):
                code |= ((q[:, k] >> bit) & 1) << (3 * bit + k)
        self.order = np.argsort(code, kind="stable")  # self.T[i] is the caller's triangle order[i]
        self.T = T[self.order]
        at = np.arange(0, len(T), LEAF)
        self.levels = [(np.minimum.reduceat(self.T.min(1), at), np.maximum.reduceat(self.T.max(1), at))]
        while len(self.levels[-1][0]) > 1:
            l, h = self.levels[-1]
            at = np.arange(0, len(l), 2)
            self.levels.append((np.minimum.reduceat(l, at), np.maximum.reduceat(h, at)))

    def _leaf(self, P, q, node, best, who):
        t = (node[:, None] * LEAF + np.arange(LEAF)).ravel()
        q = np.repeat(q, LEAF)
        ok = t < len(self.T)
        q, t = q[ok], t[ok]
        d = point_triangle(P[q], self.T[t])
        np.minimum.at(best, q, d)
        hit = d <= best[q]
        who[q[hit]] = t[hit]

    def _box(self, P, q, node, level):
        l, h = self.levels[level]
        p = P[q]
        d = np.maximum(np.maximum(l[node] - p, p - h[node]), 0)
        return np.sqrt(np.einsum("ij,ij->i", d, d))

    def distance(self, points):
        return self.nearest(points)[0]

    def nearest(self, points):
        """(distance, a triangle of `self.T` that near) of every point."""
        parts = list(POOL.map(lambda i: self._nearest(points[i:i + CHUNK]), range(0, len(points), CHUNK)))
        return np.concatenate([d for d, _ in parts]), np.concatenate([t for _, t in parts])

    def _nearest(self, P):
        n, every = len(P), np.arange(len(P))
        best, who = np.full(n, np.inf), np.zeros(n, np.int64)
        node = np.zeros((n, 1), np.int64)
        for level in range(len(self.levels) - 2, -1, -1):  # down the BEAM nearest boxes: a tight first bound
            m = len(self.levels[level][0])
            node = np.concatenate([node * 2, np.minimum(node * 2 + 1, m - 1)], 1)
            if node.shape[1] > BEAM:
                d = self._box(P, np.repeat(every, node.shape[1]), node.ravel(), level).reshape(node.shape)
                node = np.take_along_axis(node, np.argpartition(d, BEAM, axis=1)[:, :BEAM], 1)
        self._leaf(P, np.repeat(every, node.shape[1]), node.ravel(), best, who)
        q, node = every, np.zeros(n, np.int64)
        for level in range(len(self.levels) - 2, -1, -1):  # then every box that could hold something nearer
            q, node = np.repeat(q, 2), (node[:, None] * 2 + np.arange(2)).ravel()
            ok = node < len(self.levels[level][0])
            q, node = q[ok], node[ok]
            ok = self._box(P, q, node, level) < best[q] - NEAR
            q, node = q[ok], node[ok]
        self._leaf(P, q, node, best, who)
        return best, who


def farthest(V, F, tree, least, slack, stop=np.inf):
    """(largest distance of the surface (V, F) from the tree's surface, its place), not from samples: what is returned is reached, and
    nothing is further than max(it, `least`) + `slack`. The distance from ONE triangle is convex, so over a face it is largest at a corner: a
    face whose three corners are near one same triangle is settled, the others are cut in two. Ends early once above `stop`."""
    d, who = tree.nearest(V)
    C, D, W = V[F], d[F], who[F]
    k = np.argmax(D)
    top, place = float(D.flat[k]), C.reshape(-1, 3)[k]
    while top <= stop:
        goal = max(top, least) + slack
        edge = np.linalg.norm(C[:, [1, 2, 0]] - C, axis=2)
        open_ = np.flatnonzero(D.max(1) + edge.max(1) / 3 ** 0.5 > goal)  # no point of a triangle is further than that from a corner
        for i in range(3):
            T = tree.T[W[open_, i]]
            high = np.max([point_triangle(C[open_, j], T) for j in range(3)], axis=0)
            open_ = open_[high > goal]
        if not len(open_):
            break
        C, D, W, k = C[open_], D[open_], W[open_], edge[open_].argmax(1)
        row, k2 = np.arange(len(C)), (k + 1) % 3
        mid = (C[row, k] + C[row, k2]) / 2
        d, who = tree.nearest(mid)
        if d.max() > top:
            top, place = float(d.max()), mid[d.argmax()]
        C, D, W = np.repeat(C, 2, 0), np.repeat(D, 2, 0), np.repeat(W, 2, 0)
        for at, corner in ((2 * row, k2), (2 * row + 1, k)):  # one half loses the end of the longest edge, the other its start
            C[at, corner], D[at, corner], W[at, corner] = mid, d, who
    return top, place


# ---------------------------------------------------------------- normals

def corner_normals(fine, V, F, crease=30.0, most=40.0, flat=10.0):
    """A normal per triangle corner of the shell (V, F), read on the fine mesh it came from (the simplifier keeps a subset of its
    vertices): there a sharp edge and a round one cannot be mistaken, on the shell they can. The faces round the vertex within
    `crease` degrees of the one that looks most like the corner's own face are averaged; a result further than `most` from the
    face (a rounded edge that became one line) gives the face's normal. A triangle that lies on a face of the fine mesh (2 degrees, at
    one of its corners) takes only `flat` degrees: without this a corner in the middle of a rounded edge shades the whole flat beside it."""
    fv, ff = fine
    n = cross_areas(V, F)
    n /= np.maximum(np.linalg.norm(n, axis=1), 1e-30)[:, None]
    g = cross_areas(fv, ff)
    size = np.linalg.norm(g, axis=1)
    g /= np.maximum(size, 1e-30)[:, None]
    vert = ff.ravel()
    order = np.argsort(vert, kind="stable")
    start = np.searchsorted(vert[order], np.arange(len(fv) + 1))
    face = order // 3
    row = np.dtype((np.void, 24))  # vertex of the shell -> vertex of the fine mesh, by equal bits
    kf, kv = (np.ascontiguousarray(x + 0.0).view(row).ravel() for x in (fv, V))
    _, code = np.unique(np.concatenate([kf, kv]), return_inverse=True)
    where = np.full(code.max() + 1, -1)
    where[code[:len(kf)]] = np.arange(len(kf))
    of = where[code[len(kf):]]
    corner = F.ravel()
    out = np.repeat(n, 3, axis=0)
    c = np.flatnonzero(of[corner] >= 0)
    v = of[corner[c]]
    count = start[v + 1] - start[v]
    who = np.repeat(np.arange(len(c)), count)
    f = face[np.repeat(start[v] - np.concatenate([[0], np.cumsum(count)[:-1]]), count) + np.arange(len(who))]
    like = np.einsum("ij,ij->i", g[f], out[c][who]) - (size[f] <= 0) * 9
    top = np.full(len(c), -np.inf)
    np.maximum.at(top, who, like)
    first = np.full(len(c), len(f))
    hit = np.flatnonzero(like >= top[who])
    np.minimum.at(first, who[hit], hit)
    near = np.einsum("ij,ij->i", g[f], g[f[first]][who]) > np.cos(np.radians(crease))
    total = np.zeros((len(c), 3))
    np.add.at(total, who[near], g[f[near]] * size[f[near]][:, None])
    total /= np.maximum(np.linalg.norm(total, axis=1), 1e-30)[:, None]
    lies = np.full(len(corner), -1.0)
    lies[c] = top
    lies = np.repeat(lies.reshape(-1, 3).max(1) > np.cos(np.radians(2)), 3)[c]
    good = np.einsum("ij,ij->i", total, out[c]) > np.cos(np.radians(np.where(lies, flat, most)))
    out[c[good]] = total[good]
    return out


def split_corners(V, F, N):
    """One vertex per (position, normal): (positions, normals, indices)."""
    key = np.concatenate([F.reshape(-1, 1), np.round(N * 500).astype(np.int64)], axis=1)
    _, first, inv = np.unique(key, axis=0, return_index=True, return_inverse=True)
    order = np.argsort(first, kind="stable")
    place = np.empty(len(order), np.int64)
    place[order] = np.arange(len(order))
    first = first[order]
    return V[F.ravel()[first]], N[first], place[inv.ravel()].reshape(-1, 3)
