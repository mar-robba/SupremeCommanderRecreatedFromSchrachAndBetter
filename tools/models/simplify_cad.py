#!/usr/bin/env python3
"""Makes a CAD model light: per rigid part (joint, static hull, virtual joint, belt pad) one outer shell per material instead of its
hundreds of crossing solids, simplified within a tolerance. In and out = a model folder as the game reads it (glb + sheet +
optional model.json); joints, pivots, limits and clips are not touched. Never writes into the source or into data/models/cad.

  tools/models/.venv/bin/python -I tools/models/simplify_cad.py cadlab/zampa [more folders] [--dest cadlight] [--tolerance 0.1]
Set-up (once):  python3 -m venv tools/models/.venv && tools/models/.venv/bin/pip install -r tools/models/requirements.txt
Steps and rules: docs/roadmap2/track-C-simplify.md, docs/architecture/rendering.md "CAD models" (S1)."""
import argparse
import math
import resource
import subprocess
import sys
import time
from pathlib import Path

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
sys.path.insert(0, str(HERE))  # python -I leaves the script's folder out
try:
    import numpy as np
    import manifold3d as m3
    import meshoptimizer  # noqa: F401 (used by cad_shell)
except ImportError as e:
    sys.exit(f"simplify_cad.py needs {e.name}: python3 -m venv tools/models/.venv && tools/models/.venv/bin/pip install -r "
             "tools/models/requirements.txt, then run it with tools/models/.venv/bin/python")
import cad_files
import cad_shell as cs
import import_cad

ROUND = 12  # no solid is moved by more than its thickness (4V/A, a rod's diameter) / ROUND on 99 % of its surface, twice that at most: a rod
#             keeps 4-6 sides, its ends and its length. Where that is finer than the model's tolerance the solid is thin: a shell of its own.
#             Tank, 0.1 %: 8 = 27,206 triangles, 12 = 32,648. manifold3d's own simplifier gave 79,774 (rings and springs hardly shrank)
CHAIN = 3.0    # small solids that touch and together measure CHAIN times the detail size are one long thing (hose, chain): kept


class Part:
    """What moves as one: its pieces, and after the work its shells."""

    def __init__(self, kind, node, label):
        self.kind, self.node, self.label, self.pieces, self.pad, self.out = kind, node, label, [], None, []


def parts_of(pieces, sheet, man):
    parts, pad_of = {}, {i: k for k, (_, _, ps) in enumerate(sheet.pads) for i in ps}
    for node in man.sheet_joint:
        parts[("joint", node)] = Part("joint", node, (node + "/" if node else "") + "guscio")
    for p in pieces:
        if p.index in pad_of:
            k = pad_of[p.index]
            part = parts.setdefault(("pad", k), Part("pad", "", f"{sheet.pads[k][1]}/pattino_{k}/guscio"))
            part.pad = sheet.pads[k][0]
        elif p.index in man.effect:
            node = man.node_of[p.index]
            part = Part("effect", node, (node + "/" if node else "") + f"effetto_{man.effect[p.index]}_{p.index:04d}")
            parts[("effect", p.index)] = part
        else:
            part = parts[("joint", man.node_of[p.index])]
        part.pieces.append(p)
    return [p for p in parts.values() if p.pieces]


def same_part(a, b, man):
    """The rigid motion that lays part a on part b when both are made of the same meshes in the same places, else None."""
    if len(a.pieces) != len(b.pieces) or any((p.key, p.material, p.index in man.team) != (q.key, q.material, q.index in man.team) for p, q in zip(a.pieces, b.pieces)):
        return None
    R = b.pieces[0].local @ np.linalg.inv(a.pieces[0].local)
    size = 1 + max(np.abs(p.local).max() for p in a.pieces + b.pieces)
    return R if all(np.abs(R @ p.local - q.local).max() < 1e-6 * size for p, q in zip(a.pieces, b.pieces)) else None


def touching(lo, hi):
    """Boxes -> the smallest index of their touching group."""
    i, j = np.nonzero(np.triu((lo[:, None] <= hi[None]).all(2) & (hi[:, None] >= lo[None]).all(2), 1)) if len(lo) < 4000 else (np.zeros(0, int),) * 2
    return cs.components(len(lo), np.stack([i, j, j], 1)) if len(i) else np.arange(len(lo))


def simplify(folder, dest, share, detail):
    t0, name, rng = time.time(), folder.name, np.random.default_rng(1)
    glb, sheet_path = folder / f"{name}.glb", folder / f"{name}.cinematica.txt"
    pieces = cad_files.read_glb(glb)
    sheet = cad_files.Sheet(sheet_path)
    man = cad_files.Manifest(folder / "model.json", pieces, sheet)
    corners = np.array([[(p.V.astype(float) @ p.local[:3, :3].T + p.local[:3, 3]).min(0), (p.V.astype(float) @ p.local[:3, :3].T + p.local[:3, 3]).max(0)] for p in pieces])
    L = float((corners[:, 1].max(0) - corners[:, 0].min(0)).max())
    tol, small = share / 100 * L, detail / 100 * L
    parts = parts_of(pieces, sheet, man)
    materials = sorted({p.material for p in pieces})
    base = m3.Manifold.reserve_ids(2 * len(materials))
    kinds = [(m, t) for m in materials for t in (False, True)]  # original id - base -> (material, team)

    # the first of each kind of part does the work, its copies take the result
    first, copies = [], {}
    for p in parts:
        for q in first:
            R = same_part(q, p, man)
            if R is not None:
                copies[id(q)].append((p, R))
                break
        else:
            first.append(p)
            copies[id(p)] = []

    meshes, rows, voids = {}, {}, 0
    for p in pieces:
        if p.key not in meshes:
            meshes[p.key] = cs.solids(p.V, p.F)
    for part in first:  # which solids stay
        items = []
        for p in part.pieces:
            for s in meshes[p.key][0]:
                V = s.V @ p.local[:3, :3].T + p.local[:3, 3]
                items.append([p, s, V, not s.closed or s.diag >= small or p.material in man.glow or part.kind == "effect"])
        tiny = [i for i in items if not i[3]]
        if tiny:
            lo, hi = np.array([i[2].min(0) for i in tiny]), np.array([i[2].max(0) for i in tiny])
            group = touching(lo, hi)
            for g in np.unique(group):
                m = group == g
                if np.linalg.norm(hi[m].max(0) - lo[m].min(0)) >= CHAIN * small:
                    for k in np.flatnonzero(m):
                        tiny[k][3] = True
        if not any(i[3] for i in items):
            big = max(i[1].diag for i in items)
            for i in items:
                i[3] = i[1].diag >= 0.5 * big
        rows[id(part)] = items
    kept = {i[0].material for r in rows.values() for i in r if i[3]}
    for r in rows.values():  # a material never leaves the model
        for i in r:
            i[3] = i[3] or i[0].material not in kept
    t1 = time.time()

    stats = dict(details=0, detail_tris=0, voids=sum(v for _, v in meshes.values()), open=[], thin=0, hidden=0, retries=0, thin_tris=0)
    gained, lost, dropped, worst, out_most = [], [], [], (0.0, np.zeros(3), ""), (0.0, "")
    for part in first:
        times = 1 + len(copies[id(part)])
        items = rows[id(part)]
        fat, thin, loose = [], {}, []
        for p, s, V, keep in items:
            if not keep:
                stats["details"] += times
                stats["detail_tris"] += times * len(s.F)
                continue
            kind = 2 * materials.index(p.material) + (p.index in man.team)
            if not s.closed:
                stats["open"].append(f"{p.path} ({len(s.F)} triangles)" + (f" x{times}" if times > 1 else ""))
                loose.append((V, s.F, np.full(len(s.F), kind)))
                continue
            m = cs.manifold(V, s.F, np.full(len(s.F), base + kind))
            if s.thickness < ROUND * tol:
                stats["thin"] += times
                thin.setdefault(math.ceil(math.log2(ROUND * tol / s.thickness)), []).append(m)
            else:
                fat.append(m)
        jobs, body = [], None
        if fat:
            body = cs.union(fat)
            comps, v = cs.outer(cs.one_id_per_material(body))
            stats["voids"] += v * times
            jobs += [(c, tol) for c in comps]
        for k in sorted(thin):
            for c in cs.outer(cs.one_id_per_material(cs.union(thin[k])))[0]:
                if body is not None and (c - body).volume() < 1e-6 * c.volume():
                    stats["hidden"] += times
                else:
                    jobs.append((c, min(tol, 4 * c.volume() / c.surface_area() / ROUND)))
        shells, trees = [], []
        for c, t in jobs:
            V, F, ids, g, l, (far, at), retry = cs.shell(c, t, rng)
            gained.append((g, times))
            lost.append((l, times))
            stats["retries"] += retry > 0
            stats["thin_tris"] += len(F) * times * (t < tol)
            if far > worst[0]:
                worst = (far, at, part.label)
            fv, ff, _ = cs.arrays(c)
            shells.append((V, F, ids - base, cs.corner_normals((fv, ff), V, F)))
        for V, F, kind in loose:
            shells.append((V, F, kind, cs.corner_normals((V, F), V, F)))
        gone = [i for i in items if not i[3]]
        if gone:
            n = np.cumsum([0] + [len(s[0]) for s in shells])
            tree = cs.Tree(np.concatenate([s[0] for s in shells]), np.concatenate([s[1] + k for s, k in zip(shells, n)]))
            for p, s, V, _ in gone:
                dropped.append((tree.distance(cs.sample(V, s.F, s.diag / 6, rng)), times))
                out_most = max(out_most, (float(dropped[-1][0].max()), p.path))
        for kind in range(len(kinds)):  # one piece per material
            V, F, N, n = [], [], [], 0
            for v, f, ids, normal in shells:
                m = ids == kind
                if m.any():
                    a, b, c = cs.split_corners(v, f[m], normal[np.repeat(m, 3)])
                    V.append(a), N.append(b), F.append(c + n)
                    n += len(a)
            if V:
                part.out.append((kind, np.concatenate(V), np.concatenate(N), np.concatenate(F)))
        for other, R in copies[id(part)]:
            other.out = [(k, V @ R[:3, :3].T + R[:3, 3], N @ R[:3, :3].T, F) for k, V, N, F in part.out]
    t2 = time.time()

    written, joint_of, pads, of_node = [], {}, {}, {}
    for part in parts:
        for kind, V, N, F in part.out:
            material, team = kinds[kind]
            path, index, M = part.label + ("_squadra" if team else ""), len(written), None
            if part.kind == "effect":  # the thruster code reads the piece's own axes
                M = part.pieces[0].local
                V, N = (V - M[:3, 3]) @ np.linalg.inv(M[:3, :3]).T, N @ np.linalg.inv(M[:3, :3]).T
            written.append((material, path, V, N, F, M))
            if part.pad is not None:
                pads.setdefault(part.pad, []).append(index)
            elif man.sheet_joint[part.node]:
                joint_of[index] = man.sheet_joint[part.node]
            of_node.setdefault(part.node, []).append(path)
    out = dest / name
    out.mkdir(parents=True, exist_ok=True)
    for old in ("model.json", "semplificazione.txt"):
        (out / old).unlink(missing_ok=True)
    cad_files.write_glb(out / f"{name}.glb", name, written)
    (out / f"{name}.cinematica.txt").write_text(sheet.rewrite(joint_of, pads), encoding="utf-8")
    if man.doc is not None:
        (out / "model.json").write_text(man.light(of_node), encoding="utf-8")
    import_cad.read_sheet(out / f"{name}.cinematica.txt", len(written))  # the game's refusals, on what was written
    import_cad.read_glb(out / f"{name}.glb")

    before, after = sum(len(p.F) for p in pieces), sum(len(w[4]) for w in written)
    d = lambda x: "none" if not x else "p50 %.2f / p99 %.2f / max %.2f mm" % quantiles(x)
    free = [n for n in man.sheet_joint if n and n not in of_node]
    lines = [f"{name}: {before:,} -> {after:,} triangles ({100 * after / before:.1f} %), {len(pieces)} -> {len(written)} pieces, {len(sheet.joints)} joints before and after"
             + (f" ({len(free)} without a piece of their own)" if free else ""),
             f"  L {L:.3f} m, tolerance {tol * 1000:.2f} mm ({share:g} %), detail under {small * 1000:.1f} mm; rigid parts {len(parts)}, different {len(first)}",
             f"  dropped: {stats['details']} details ({stats['detail_tris']:,} triangles), {stats['voids']} enclosed voids, {stats['hidden']} thin parts inside others; thin solids kept apart: {stats['thin']}",
             f"  not closed, kept as they are: {len(stats['open'])}" + "".join("\n    " + o for o in stats["open"]),
             f"  deviation, shell to original: {d(gained)}", f"  deviation, original to shell: {d(lost)}",
             f"  largest {worst[0] * 1000:.2f} mm at ({worst[1][0]:.3f} {worst[1][1]:.3f} {worst[1][2]:.3f}) m in {worst[2]}; {stats['retries']} shells made again with a finer tolerance",
             f"  dropped details stick out of the shell: {d(dropped)}" + (f", most: {out_most[1]}" if dropped else "")]
    heavy = sorted(first, key=lambda p: -sum(len(o[3]) for o in p.out) * (1 + len(copies[id(p)])))[:3]
    lines.append(f"  triangles: {stats['thin_tris']:,} in thin solids; most in " + ", ".join(f"{p.label} {sum(len(o[3]) for o in p.out):,}" + (f" x{1 + len(copies[id(p)])}" if copies[id(p)] else "") for p in heavy))
    clock = f"  time {time.time() - t0:.1f} s (read {t1 - t0:.1f}, shells {t2 - t1:.1f}), peak memory {resource.getrusage(resource.RUSAGE_SELF).ru_maxrss / 1048576:.2f} GB"
    print("\n".join(lines + [clock, f"  -> {out}"]), flush=True)
    (out / "semplificazione.txt").write_text(f"# simplify_cad.py, source {folder}\nsource_sha256\t{import_cad.sha256(glb)}\n" + "\n".join(lines + [clock]) + "\n", encoding="utf-8")


def quantiles(parts):
    """p50, p99, max in mm of samples of several parts, a part counted once per copy."""
    x = np.concatenate([p for p, _ in parts])
    w = np.concatenate([np.full(len(p), n) for p, n in parts])
    o = np.argsort(x, kind="stable")
    c = np.cumsum(w[o])
    return tuple(1000 * float(x[o][min(np.searchsorted(c, q * c[-1]), len(x) - 1)]) for q in (0.5, 0.99, 1.0))


def main(argv):
    a = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    a.add_argument("folders", nargs="+", type=Path)
    a.add_argument("--dest", type=Path, default=ROOT / "cadlight", help="one folder per model is made here (default: cadlight/, not in git)")
    a.add_argument("--tolerance", type=float, default=0.1, help="%% of the model's longest side (default 0.1)")
    a.add_argument("--detail", type=float, default=1.0, help="solids smaller than this %% of the longest side go (default 1)")
    a = a.parse_args(argv)
    if not 0 < a.tolerance <= 5 or not 0 <= a.detail <= 20:
        sys.exit("simplify_cad.py: --tolerance 0..5, --detail 0..20 (% of the longest side)")
    folders = [f.resolve() for f in a.folders]
    for f in folders:
        out = (a.dest / f.name).resolve()
        if not (f / f"{f.name}.glb").is_file() or not (f / f"{f.name}.cinematica.txt").is_file():
            sys.exit(f"simplify_cad.py: {f} has no {f.name}.glb and {f.name}.cinematica.txt")
        if out == f or f in out.parents or out in f.parents or (ROOT / "data") in out.parents or (out / "source.txt").exists():
            sys.exit(f"simplify_cad.py: {out} is a source folder or game data: choose another --dest")
    if len(folders) == 1:
        simplify(folders[0], a.dest.resolve(), a.tolerance, a.detail)
        return 0
    failed = 0  # one process per model: its memory goes back before the next
    for f in folders:
        failed += subprocess.run([sys.executable, "-I", __file__, str(f), "--dest", str(a.dest), "--tolerance", str(a.tolerance), "--detail", str(a.detail)]).returncode != 0
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
