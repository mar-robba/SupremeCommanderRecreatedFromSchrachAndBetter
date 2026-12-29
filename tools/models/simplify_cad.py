#!/usr/bin/env python3
"""Makes a CAD model light: per rigid part (joint, static hull, virtual joint, belt pad) one outer shell per material instead of its
hundreds of crossing solids, simplified within a tolerance. In and out = a model folder as the game reads it (glb + sheet +
optional model.json); joints, pivots, limits and clips are not touched. Never writes into the source or into data/models/cad, and
replaces a folder only when it is an earlier result of its own, once the new one is whole and the game would take it.

  tools/models/.venv/bin/python -I tools/models/simplify_cad.py cadlab/zampa [more folders] [--dest cadlight] [--tolerance 0.1] [--jobs N]
Set-up (once):  python3 -m venv tools/models/.venv && tools/models/.venv/bin/pip install -r tools/models/requirements.txt
Steps and rules: docs/roadmap2/track-C-simplify.md, docs/architecture/rendering.md "CAD models" (S1)."""
import argparse
import json
import math
import os
import re
import resource
import shutil
import subprocess
import sys
import tempfile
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
import cad_levels
import cad_shell as cs
import import_cad

ROUND = 12  # no solid is moved by more than its thickness (4V/A, a rod's diameter) / ROUND on 99 % of its surface, twice that at most: a rod
#             keeps 4-6 sides, its ends and its length. Where that is finer than the model's tolerance the solid is thin: a shell of its own.
#             Tank, 0.1 %: 32,798 triangles; manifold3d's own simplifier gave 79,774 (rings and springs hardly shrank)
REPORT = "semplificazione.txt"
CHAIN = 3.0    # small solids that touch and together measure CHAIN times the detail size are one long thing (hose, chain): kept
MARGIN = 0.5   # GB left free beside the models that run at once
KILLED = (-9, -15, 137, 143)  # ended from outside, in practice for memory: the model is run again, alone


class Part:
    """What moves as one: its pieces, and after the work its shells."""

    def __init__(self, kind, node, label):
        self.kind, self.node, self.label, self.pieces, self.pad, self.out = kind, node, label, [], None, []


def parts_of(pieces, sheet, man):
    parts, pad_of = {}, {i: k for k, (_, _, ps) in enumerate(sheet.pads) for i in ps}
    for node in man.sheet_joint:
        parts[("joint", node)] = Part("joint", node, (node + "/" if node else "") + "guscio")
    for p in pieces:
        k = pad_of.get(p.index)
        if p.index in man.effect:  # a part of its own, on its belt pad too
            node = man.node_of[p.index]
            effect = "".join(f"effetto_{e}_" for e in man.effect[p.index])
            part = Part("effect", node, (f"{sheet.pads[k][1]}/pattino_{k}/" if k is not None else node + "/" if node else "") + f"{effect}{p.index:04d}")
            part.pad = None if k is None else sheet.pads[k][0]
            parts[("effect", p.index)] = part
        elif k is not None:
            part = parts.setdefault(("pad", k), Part("pad", "", f"{sheet.pads[k][1]}/pattino_{k}/guscio"))
            part.pad = sheet.pads[k][0]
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


def simplify(folder, dest, share, detail, levels=False):
    """One model; raises import_cad.Refused, and then nothing at the destination has changed."""
    t0, name, rng = time.time(), folder.name, np.random.default_rng(1)
    glb, sheet_path = folder / f"{name}.glb", folder / f"{name}.cinematica.txt"
    pieces = cad_files.read_glb(glb)
    sheet = cad_files.Sheet(sheet_path)
    if (folder / "model.json").exists():  # what the game would refuse is not worth a shell
        cad_files.check(json.loads((folder / "model.json").read_text(encoding="utf-8")), [(p.index, p.material, p.path) for p in pieces],
                        import_cad.read_sheet(sheet_path, len(pieces)), f"{folder}/model.json")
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
                items.append([p, s, V, not s.closed or s.diag >= small or p.material in man.glow or p.index in man.named])
        tiny = [i for i in items if not i[3]]
        if tiny:
            lo, hi = np.array([i[2].min(0) for i in tiny]), np.array([i[2].max(0) for i in tiny])
            group = cs.touching(lo, hi)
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

    stats = dict(details=0, detail_tris=0, voids=sum(v for _, v in meshes.values()), open=[], failed=[], thin=0, hidden=0, retries=0, thin_tris=0)
    gained, lost, dropped, most = [], [], [], {"gained": (0.0, np.zeros(3), ""), "lost": (0.0, np.zeros(3), "")}
    by_name = {}  # a dropped detail's piece name, numbers apart -> solids, triangles, largest, furthest out of the shell, that piece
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
            solid = (V, s.F, np.full(len(s.F), kind))
            m = cs.manifold(V, s.F, solid[2] + base)
            if m is None:  # closed in its own frame, not in this one
                stats["open"].append(f"{p.path} ({len(s.F)} triangles)" + (f" x{times}" if times > 1 else ""))
                loose.append(solid)
            elif s.thickness < ROUND * tol:
                stats["thin"] += times
                thin.setdefault(math.ceil(math.log2(ROUND * tol / s.thickness)), []).append((m, solid))
            else:
                fat.append((m, solid))

        def joined(ms):
            whole = cs.union([m for m, _ in ms])
            if whole is None:
                stats["failed"].append(f"{part.label} ({len(ms)} solids)" + (f" x{times}" if times > 1 else ""))
                loose.extend(solid for _, solid in ms)
            return whole

        jobs, body = [], joined(fat) if fat else None
        if body is not None:
            comps, v = cs.outer(cs.one_id_per_material(body))
            stats["voids"] += v * times
            jobs += [(c, tol) for c in comps]
        for k in sorted(thin):
            whole = joined(thin[k])
            for c in cs.outer(cs.one_id_per_material(whole))[0] if whole is not None else ():
                if body is not None and cs.inside(c, body):
                    stats["hidden"] += times
                else:
                    jobs.append((c, min(tol, 4 * c.volume() / c.surface_area() / ROUND)))
        shells, trees = [], []
        for c, t in jobs:
            V, F, ids, g, l, far_gained, far_lost, retry = cs.shell(c, t, rng)
            gained.append((g, times))
            lost.append((l, times))
            stats["retries"] += retry > 0
            stats["thin_tris"] += len(F) * times * (t < tol)
            for way, (far, at) in (("gained", far_gained), ("lost", far_lost)):
                if far > most[way][0]:
                    most[way] = (far, at, part.label)
            fv, ff, _ = cs.arrays(c)
            shells.append((V, F, ids - base, cs.corner_normals((fv, ff), V, F)))
        for V, F, kind in loose:
            shells.append((V, F, kind, cs.corner_normals((V, F), V, F)))
        gone = [i for i in items if not i[3]]
        if gone:
            n = np.cumsum([0] + [len(s[0]) for s in shells])
            tree = cs.Tree(np.concatenate([s[0] for s in shells]), np.concatenate([s[1] + k for s, k in zip(shells, n)]))
            for p, s, V, _ in gone:
                dropped.append((tree.distance(np.concatenate([V, cs.sample(V, s.F, s.diag / 6, rng, 64)])), times))
                far = float(dropped[-1][0].max())
                key = re.sub(r"\d+", "#", p.path.rsplit("/", 1)[-1])
                n, t, big, furthest, who = by_name.get(key, (0, 0, 0.0, -1.0, ""))
                by_name[key] = (n + times, t + times * len(s.F), max(big, s.diag), max(furthest, far), p.path if far > furthest else who)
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
    text, unseen = man.light(of_node, [w[:2] for w in written]) if man.doc is not None else (None, [])
    before, after = sum(len(p.F) for p in pieces), sum(len(w[4]) for w in written)
    d = lambda x, far=None: "none" if not x else "p50 %.2f / p99 %.2f / max %.2f mm" % (*quantiles(x)[:2], quantiles(x)[2] if far is None else 1000 * far)
    free = [n for n in man.sheet_joint if n and n not in of_node]
    worst = max(most.values(), key=lambda w: w[0])
    lines = [f"{name}: {before:,} -> {after:,} triangles ({100 * after / before:.1f} %), {len(pieces)} -> {len(written)} pieces, {len(sheet.joints)} joints before and after"
             + (f" ({len(free)} without a piece of their own)" if free else ""),
             f"  L {L:.3f} m, tolerance {tol * 1000:.2f} mm ({share:g} %), detail under {small * 1000:.1f} mm; rigid parts {len(parts)}, different {len(first)}",
             f"  dropped: {stats['details']} details ({stats['detail_tris']:,} triangles), {stats['voids']} enclosed voids, {stats['hidden']} thin parts inside others; thin solids kept apart: {stats['thin']}",
             f"  not closed, kept as they are: {len(stats['open'])}" + "".join("\n    " + o for o in stats["open"]),
             *([f"  union failed, solids kept as they are: {len(stats['failed'])}" + "".join("\n    " + o for o in stats["failed"])] if stats["failed"] else []),
             *([f"  wholly inside other solids, so no longer named in model.json: {', '.join(unseen)}"] if unseen else []),
             f"  deviation, shell to original: {d(gained, most['gained'][0])}", f"  deviation, original to shell: {d(lost, most['lost'][0])}",
             f"  largest {worst[0] * 1000:.2f} mm at ({worst[1][0]:.3f} {worst[1][1]:.3f} {worst[1][2]:.3f}) m in {worst[2]}; {stats['retries']} shells made again with a finer tolerance"]
    heavy = sorted(first, key=lambda p: -sum(len(o[3]) for o in p.out) * (1 + len(copies[id(p)])))[:3]
    lines.append(f"  triangles: {stats['thin_tris']:,} in thin solids; most in " + ", ".join(f"{p.label} {sum(len(o[3]) for o in p.out):,}" + (f" x{1 + len(copies[id(p)])}" if copies[id(p)] else "") for p in heavy))
    rank = sorted(by_name.items(), key=lambda i: (-i[1][3], i[0]))
    listed = [f"  dropped details stick out of the shell: {d(dropped)}"]
    listed += [f"    {key}: {n} solids, {t:,} triangles, up to {1000 * big:.1f} mm, {1000 * far:.1f} mm out ({who})" for key, (n, t, big, far, who) in rank]
    brief = listed[:4] + ([f"    and {len(rank) - 3} more names in {REPORT}"] if len(rank) > 3 else [])

    dest.mkdir(parents=True, exist_ok=True)
    room = Path(tempfile.mkdtemp(prefix=f".{name}-", dir=dest))
    try:
        new = room / "new"
        new.mkdir()
        cad_files.write_glb(new / f"{name}.glb", name, written)
        (new / f"{name}.cinematica.txt").write_text(sheet.rewrite(joint_of, pads), encoding="utf-8")
        in_glb = import_cad.read_glb(new / f"{name}.glb")  # the game's refusals, on what was written
        in_sheet = import_cad.read_sheet(new / f"{name}.cinematica.txt", len(in_glb))
        if text is not None:
            (new / "model.json").write_text(text, encoding="utf-8")
            cad_files.check(json.loads(text), [p[:3] for p in in_glb], in_sheet, "the light model.json")
        clock = f"  time {time.time() - t0:.1f} s (read {t1 - t0:.1f}, shells {t2 - t1:.1f}), peak memory {resource.getrusage(resource.RUSAGE_SELF).ru_maxrss / 1048576:.2f} GB"
        if levels:
            lines += cad_levels.write(new, name, parts, sheet, man, kinds, L, worst[0])
            for f in sorted(new.glob(f"{name}.lod*.glb")):
                import_cad.read_glb(f)  # the game's refusals, on every level
            clock = f"  time {time.time() - t0:.1f} s (read {t1 - t0:.1f}, shells {t2 - t1:.1f}), peak memory {resource.getrusage(resource.RUSAGE_SELF).ru_maxrss / 1048576:.2f} GB"
        head = [f"# simplify_cad.py, source {folder}", f"source_sha256\t{import_cad.sha256(glb)}"]
        head += [f"wrote\t{f.name}\t{import_cad.sha256(f)}" for f in sorted(new.iterdir())]
        (new / REPORT).write_text("\n".join([*head, *lines, *listed, clock]) + "\n", encoding="utf-8")
        replace(new, dest / name, room / "old")
    finally:
        shutil.rmtree(room)
    print("\n".join([*lines, *brief, clock, f"  -> {dest / name}"]), flush=True)


def not_ours(out):
    """Why `out` cannot be replaced: None when it is empty, or when every file in it is what this tool's report there says it wrote."""
    if not out.exists():
        return None
    if not out.is_dir():
        return "it is a file"
    here = {f.name for f in out.iterdir()}
    if not here:
        return None
    if REPORT not in here:
        return f"it has no {REPORT}, so this tool did not write it"
    wrote = dict(line.split("\t")[1:] for line in (out / REPORT).read_text(encoding="utf-8").split("\n") if line.startswith("wrote\t"))
    for f in sorted(here - {REPORT}):
        if f not in wrote or not (out / f).is_file() or import_cad.sha256(out / f) != wrote[f]:
            return f"{f} in it is not as this tool wrote it"
    return None


def replace(new, out, old):
    """`new` takes the place of `out`; asked again here, because the work took a while."""
    if why := not_ours(out):
        raise import_cad.Refused(f"{out} is left as it is: {why}")
    if out.exists():
        out.rename(old)
    try:
        new.rename(out)
    except OSError:
        if old.exists():
            old.rename(out)
        raise


def quantiles(parts):
    """p50, p99, max in mm of samples of several parts, a part counted once per copy."""
    x = np.concatenate([p for p, _ in parts])
    w = np.concatenate([np.full(len(p), n) for p, n in parts])
    o = np.argsort(x, kind="stable")
    c = np.cumsum(w[o])
    return tuple(1000 * float(x[o][min(np.searchsorted(c, q * c[-1]), len(x) - 1)]) for q in (0.5, 0.99, 1.0))


def estimate(folder, levels):
    """GB a model is expected to need at most, from its glb: a rough upper line over the measured peaks (size alone predicts badly)."""
    mb = (folder / f"{folder.name}.glb").stat().st_size / 1e6
    return min(0.8 + 0.11 * mb, 8.0) if levels else min(0.3 + 0.1 * mb, 2.5)


def gb_of(path, field):
    """A `field:  N kB` line of /proc in GB; None where there is no /proc."""
    try:
        with open(path) as f:
            return next(int(line.split()[1]) / 1048576 for line in f if line.startswith(field + ":"))
    except (OSError, StopIteration):
        return None


def run_many(folders, jobs, needs, command, available=lambda: gb_of("/proc/meminfo", "MemAvailable"), pause=0.2):
    """One process per model, at most `jobs` at once and only while the memory there is holds them (one always runs), the largest first.
    Each one's output is printed whole when it ends. A killed one is run again alone. Returns how many failed."""
    env = dict(os.environ)
    if jobs > 1:  # the models share the cores: no thread pool of its own in each
        env.update(OMP_NUM_THREADS="1", OPENBLAS_NUM_THREADS="1", MKL_NUM_THREADS="1")
    waiting = sorted(folders, key=lambda f: (-needs[f], f.name))
    alone, running, failed = [], {}, 0  # running: process -> (folder, its output, is it the second try)

    def start(folder, again):
        log = tempfile.TemporaryFile()
        running[subprocess.Popen(command(folder), stdout=log, stderr=subprocess.STDOUT, env=env)] = (folder, log, again)

    try:
        while waiting or alone or running:
            if not any(r[2] for r in running.values()):  # nothing starts beside a second try
                while waiting and len(running) < jobs:
                    free = available()
                    if running and free is not None:  # less what the running ones have yet to take
                        free -= MARGIN + sum(max(0.0, needs[f] - (gb_of(f"/proc/{p.pid}/status", "VmRSS") or 0.0)) for p, (f, _, _) in running.items())
                    fits = next((f for f in waiting if not running or free is None or needs[f] <= free), None)
                    if fits is None:
                        break
                    waiting.remove(fits)
                    start(fits, False)
                if alone and not waiting and not running:
                    start(alone.pop(0), True)
            ended = [p for p in running if p.poll() is not None]
            if not ended:
                time.sleep(pause)
            for p in ended:
                folder, log, again = running.pop(p)
                with log:
                    log.seek(0)
                    text = log.read().decode("utf-8", "replace")
                print(f"== {folder.name}\n{text}", end="" if text.endswith("\n") or not text else "\n")
                if p.returncode in KILLED and not again:
                    print(f"simplify_cad.py: {folder.name} was killed (exit {p.returncode}): run again alone, after the others")
                    alone.append(folder)
                elif p.returncode != 0:
                    print(f"simplify_cad.py: {folder.name} failed (exit {p.returncode})")
                    failed += 1
                sys.stdout.flush()
    finally:
        for p in running:
            p.kill()
            p.wait()
    return failed


def main(argv):
    a = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    a.add_argument("folders", nargs="+", type=Path)
    a.add_argument("--dest", type=Path, default=ROOT / "cadlight", help="one folder per model is made here (default: cadlight/, not in git)")
    a.add_argument("--tolerance", type=float, default=0.1, help="%% of the model's longest side (default 0.1)")
    a.add_argument("--detail", type=float, default=1.0, help="solids smaller than this %% of the longest side go (default 1)")
    a.add_argument("--levels", action="store_true", help="also the lighter levels of detail and their table (S3)")
    a.add_argument("--jobs", type=int, help="models worked on at once (default: as many as cores and free memory allow; 1 = one after another)")
    a = a.parse_args(argv)
    if a.jobs is not None and a.jobs < 1:
        sys.exit("simplify_cad.py: --jobs 1 or more")
    if not 0 < a.tolerance <= 5 or not 0 <= a.detail <= 20:
        sys.exit("simplify_cad.py: --tolerance 0..5, --detail 0..20 (% of the longest side)")
    folders = [f.resolve() for f in a.folders]
    if len({f.name for f in folders}) < len(folders):
        sys.exit("simplify_cad.py: two of the models have the same name, so the same place at the destination: one run each, with another --dest")
    for f in folders:
        out = (a.dest / f.name).resolve()
        if not (f / f"{f.name}.glb").is_file() or not (f / f"{f.name}.cinematica.txt").is_file():
            sys.exit(f"simplify_cad.py: {f} has no {f.name}.glb and {f.name}.cinematica.txt")
        if any(out == g or g in out.parents or out in g.parents for g in folders) or (ROOT / "data") in out.parents:
            sys.exit(f"simplify_cad.py: {out} is a source folder or game data: choose another --dest")
        if why := not_ours(out):
            sys.exit(f"simplify_cad.py: {out} is not replaced: {why}; choose another --dest or move it away")
    if len(folders) == 1:
        try:
            simplify(folders[0], a.dest.resolve(), a.tolerance, a.detail, a.levels)
        except import_cad.Refused as e:
            sys.exit(f"simplify_cad.py: {folders[0].name} not written: {e}")
        return 0
    def command(f):  # one process per model: its memory goes back when it ends
        return [sys.executable, "-I", __file__, str(f), "--dest", str(a.dest), "--tolerance", str(a.tolerance), "--detail", str(a.detail), *(["--levels"] if a.levels else [])]

    jobs = min(a.jobs or os.cpu_count() or 1, len(folders))
    if jobs == 1:
        failed = 0
        for f in folders:
            failed += subprocess.run(command(f)).returncode != 0
    else:
        print(f"{len(folders)} models, up to {jobs} at once as memory allows; each is reported when it ends", flush=True)
        failed = run_many(folders, jobs, {f: estimate(f, a.levels) for f in folders}, command)
        if failed:
            print(f"simplify_cad.py: {failed} of {len(folders)} models failed")
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
