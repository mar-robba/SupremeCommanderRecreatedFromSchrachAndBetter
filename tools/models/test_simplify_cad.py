#!/usr/bin/env python3
"""Tests of simplify_cad.py on small models made here (boxes, a rod), written and read as real glb + sheet folders.

  tools/models/.venv/bin/python -I tools/models/test_simplify_cad.py             (--fixture: writes the small pair the C# tests read again)
Without the tool's libraries it says so and ends well: the .NET suites and the game never need them."""
import contextlib
import io
import json
import re
import shutil
import subprocess
import sys
import tempfile
import types
import unittest
from pathlib import Path
from unittest import mock

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
sys.path.insert(0, str(HERE))
try:
    import numpy as np
    import manifold3d as m3
    import meshoptimizer  # noqa: F401
except ImportError as e:
    print(f"SKIPPED: {e.name} is not installed (tools/models/requirements.txt; set-up: tools/models/simplify_cad.py)")
    sys.exit(0)
import cad_files
import cad_levels
import cad_shell as cs
import simplify_cad

JOINT = "giunto\t{}\t{}\trotazione\t0 0 0\t0 0 1\t0\t-90\t90"
BELT = "cingolo\tnastro\t-\t0 0 0\t1 0 0\t0 0 1\t0,0;10,0;10.5,5;0,5\t0\t-50\t50"


def box(lo, hi):
    lo, hi = np.array(lo, float), np.array(hi, float)
    return cs.arrays(m3.Manifold.cube(tuple(hi - lo)).translate(tuple(lo)))[:2]


def rod(at, length, diameter):
    return cs.arrays(m3.Manifold.cylinder(length, diameter / 2, diameter / 2, 48).translate(at))[:2]


def merged(*meshes):
    n = np.cumsum([0] + [len(v) for v, _ in meshes])
    return np.concatenate([v for v, _ in meshes]), np.concatenate([f + k for (_, f), k in zip(meshes, n)])


def plate(h, side, n=20):
    """A plate of about n x n x 1 m whose top is a grid of 1 m squares, the middle one `side` wide; two opposite corners of that one stand h
    higher, so its other diagonal lies h higher too: two surfaces with the same corners, furthest apart between them."""
    line = np.arange(n + 1.0) + (np.arange(n + 1) > n // 2) * (side - 1)
    x, y = (a.ravel() for a in np.meshgrid(line, line, indexing="ij"))
    m, at = n // 2, lambda i, j: i * (n + 1) + j
    z = np.ones(len(x))
    z[[at(m, m), at(m + 1, m + 1)]] += h
    top = np.array([t for i in range(n) for j in range(n) for t in ((at(i, j), at(i + 1, j), at(i + 1, j + 1)), (at(i, j), at(i + 1, j + 1), at(i, j + 1)))])
    rim = [at(i, 0) for i in range(n)] + [at(n, j) for j in range(n)] + [at(i, n) for i in range(n, 0, -1)] + [at(0, j) for j in range(n, 0, -1)]
    k, walls = len(x), []
    for a, b in zip(rim, rim[1:] + rim[:1]):
        walls += [(a, a + k, b), (b, a + k, b + k)]
    V = np.concatenate([np.stack([x, y, z], 1), np.stack([x, y, 0 * z], 1)])
    return V, np.concatenate([top, top[:, ::-1] + k, np.array(walls)])


def other_diagonal(V, F, side, n=20):
    """The same surface with the middle square of `plate` cut along its other diagonal."""
    m, F = n // 2, F.copy()
    corner = lambda i, j: int(np.flatnonzero((np.abs(V[:, :2] - (m + i * side, m + j * side)) < 1e-6).all(1) & (V[:, 2] > .5))[0])
    a, b, c, d = corner(0, 0), corner(1, 0), corner(1, 1), corner(0, 1)
    rows = np.flatnonzero(np.isin(F, (a, b, c, d)).all(1))
    assert len(rows) == 2
    F[rows] = (a, b, d), (b, c, d)
    return V, F


FIXTURES = ROOT / "tests/Rts.Client.Tests/Fixtures/cad"
FIXTURE = "banco_prova"


def fixture(folder):
    """The small source model the C# tests read beside its light one: a hull with a team badge and a bolt, a turret, an arm whose barrel recoils
    (pivot on a spring too small to stay), a belt of three pads, a muzzle, a clip."""
    tyre = lambda k: ("gomma", f"nastro/pattino_{k}", box((k, 0, 0), (k + .9, .4, .1)))
    shoe = lambda k: ("metallo_scuro", f"nastro/pattino_{k}", box((k + .1, .1, .05), (k + .8, .3, .2)))
    pieces = [("corazza", "telaio", box((0, 0, .3), (4, 2, 1))), ("corazza", "telaio", box((3, .5, .5), (5, 1.5, .9))), ("corazza", "targa", box((1, -.02, .5), (1.4, .1, .8))),
              ("metallo_scuro", "bullone", box((.5, .5, 1), (.53, .53, 1.02))), tyre(0), shoe(0), tyre(1), shoe(1), tyre(2), shoe(2),
              ("corazza", "torre/corpo", box((1.5, .5, 1), (2.5, 1.5, 1.5))), ("metallo_scuro", "torre/braccio/culla", box((2.2, .8, 1.1), (3, 1.2, 1.4))),
              ("metallo_scuro", "torre/braccio/molla", box((2.9, .98, 1.4), (2.93, 1.01, 1.42))), ("canna", "torre/braccio/canna", box((2.8, .9, 1.2), (4.5, 1.1, 1.3)))]
    written = []
    for material, path, (V, F) in pieces:
        a, b, c = cs.split_corners(V, F, cs.corner_normals((V, F), V, F))
        written.append((material, path, a, b, c, None))
    sheet = ["# scheda cinematica di 'banco_prova': mm, gradi, secondi; +X avanti, +Z su", "giunto\ttorre\t-\trotazione\t2000 1000 1000\t0 0 1\t0\t-170\t170",
             "giunto\ttorre/braccio\ttorre\trotazione\t2300 1000 1250\t0 -1 0\t0\t-10\t45", "cingolo\tnastro\t-\t0 200 0\t1 0 0\t0 0 1\t0,0;3000,0;3000,300;0,300\t0\t-1000\t1000",
             *(f"pattino\tnastro\t{4 + 2 * k},{5 + 2 * k}\t{1000 * k}.0\t{1000 * k}.0\t0.0\t3.141592653589793" for k in range(3)),
             "pezzo\t10\ttorre", *(f"pezzo\t{i}\ttorre/braccio" for i in (11, 12, 13)), "clip\tdimostrazione\t2.0\t0",
             "chiave\tdimostrazione\ttorre\t0.0\t0\tmorbida", "chiave\tdimostrazione\ttorre\t2.0\t90\tmorbida", ""]
    man = {"format": 1, "name": FIXTURE, "fallbackShape": "nitrous", "materials": {"corazza": "hull", "metallo_scuro": "dark", "canna": "barrel", "gomma": "black"}, "team": ["targa"],
           "virtualJoints": [{"name": "torre/braccio/rinculo", "parent": "torre/braccio", "kind": "traslazione", "pivot": "top:torre/braccio/molla", "axis": "-1 0 0",
                              "rest": 0, "min": 0, "max": 300, "pieces": ["torre/braccio/canna"]}],
           "markers": {"w0": ["tip:+x:torre/braccio/canna"]}, "drivers": {"torre": "weapon:0:yaw", "torre/braccio": "weapon:0:pitch", "torre/braccio/rinculo": "weapon:0:recoil:0"}}
    folder.mkdir(parents=True)
    cad_files.write_glb(folder / f"{FIXTURE}.glb", FIXTURE, written)
    (folder / f"{FIXTURE}.cinematica.txt").write_text("\n".join(sheet), encoding="utf-8")
    (folder / "model.json").write_text(json.dumps(man, indent=2) + "\n", encoding="utf-8")


def fixture_pair(room):
    """Source and light model of the fixture, new, in room/sources and room/light."""
    fixture(room / "sources" / FIXTURE)
    with contextlib.redirect_stdout(io.StringIO()):
        simplify_cad.main([str(room / "sources" / FIXTURE), "--dest", str(room / "light"), "--levels"])
    (room / "light" / FIXTURE / simplify_cad.REPORT).unlink()  # a time and a path of this machine


class ShellTool(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory(prefix="rts-shell-")
        self.dir = Path(self.tmp.name)
        self.addCleanup(self.tmp.cleanup)

    def light(self, pieces, sheet=(), manifest=None, dest="out"):
        """pieces = (material, path, (V, F)[, matrix]); returns (new pieces, new sheet's fields, report)."""
        src = self.dir / "prova"
        src.mkdir(exist_ok=True)
        cad_files.write_glb(src / "prova.glb", "prova", [(m, p, v[f].reshape(-1, 3), np.zeros((3 * len(f), 3)), np.arange(3 * len(f)).reshape(-1, 3), *(M or [None])) for m, p, (v, f), *M in pieces])
        (src / "prova.cinematica.txt").write_text("\n".join(["# prova", *sheet, ""]), encoding="utf-8")
        if manifest is not None:
            (src / "model.json").write_text(json.dumps(manifest), encoding="utf-8")
        said = io.StringIO()
        with contextlib.redirect_stdout(said):
            simplify_cad.main([str(src), "--dest", str(self.dir / dest)])
        out = self.dir / dest / "prova"
        return (cad_files.read_glb(out / "prova.glb"), [line.split("\t") for line in (out / "prova.cinematica.txt").read_text(encoding="utf-8").split("\n")],
                (out / "semplificazione.txt").read_text(encoding="utf-8"))

    def closed(self, *pieces):
        """The pieces together as one Manifold: fails when they are not one closed surface."""
        V, F = merged(*((p.V.astype(float), p.F) for p in pieces))
        m = cs.manifold(*cs.weld(V, F))
        self.assertIsNotNone(m, "the shell is open")
        return m

    def test_two_crossing_boxes_become_one_shell(self):
        new, _, _ = self.light([("ferro", "a", box((0, 0, 0), (2, 1, 1))), ("ferro", "b", box((1, .5, .5), (3, 1.5, 1.5)))])
        self.assertEqual([("ferro", "guscio")], [(p.material, p.path) for p in new])
        m = self.closed(new[0])
        self.assertEqual(1, len(m.decompose()))
        self.assertAlmostEqual(3.75, m.volume(), 3)

    def test_a_box_inside_a_box_goes(self):
        new, _, _ = self.light([("ferro", "fuori", box((0, 0, 0), (2, 2, 2))), ("rame", "resta", box((3, 0, 0), (4, 1, 1))), ("rame", "dentro", box((.5, .5, .5), (1.5, 1.5, 1.5)))])
        self.assertEqual({"ferro": 12, "rame": 12}, {p.material: len(p.F) for p in new})
        self.assertGreaterEqual(next(p for p in new if p.material == "rame").V[:, 0].min(), 3)

    def test_two_joints_are_two_shells(self):
        new, sheet, _ = self.light([("ferro", "a", box((0, 0, 0), (2, 1, 1))), ("ferro", "b", box((1, 0, 0), (3, 1, 1))), ("ferro", "c", box((1, 0, 0), (2, 2, 1)))],
                                   [JOINT.format("base", "-"), JOINT.format("base/braccio", "base"), "pezzo\t1\tbase", "pezzo\t2\tbase/braccio"])
        paths = {p.index: p.path for p in new}
        self.assertEqual({"guscio", "base/guscio", "base/braccio/guscio"}, set(paths.values()))
        self.assertEqual({"base/guscio": "base", "base/braccio/guscio": "base/braccio"}, {paths[int(f[1])]: f[2] for f in sheet if f[0] == "pezzo"})
        self.assertEqual([JOINT.format("base", "-").split("\t"), JOINT.format("base/braccio", "base").split("\t")], [f for f in sheet if f[0] == "giunto"])
        for p in new:
            self.assertAlmostEqual(2, self.closed(p).volume(), 5)

    def test_two_pads_are_two_shells_and_keep_their_records(self):
        pads = ["pattino\tnastro\t2,3\t0.0\t0\t0\t3.14", "pattino\tnastro\t4\t12.5\t10\t2\t1.6"]
        new, sheet, _ = self.light([("ferro", "telaio", box((0, 0, 1), (5, 1, 2))), ("ferro", "traversa", box((4, 0, 1), (6, 1, 2))), ("gomma", "p0", box((0, 0, 0), (1, 1, .5))), ("ferro", "p0", box((0, 0, .4), (1, 1, .7))),
                                    ("gomma", "p1", box((1, 0, 0), (2, 1, .5)))], [BELT, *pads])
        got = [f for f in sheet if f[0] == "pattino"]
        self.assertEqual([f.split("\t")[3:] for f in pads], [f[3:] for f in got])
        by = {p.index: p for p in new}
        first, second = ([by[int(i)] for i in f[2].split(",")] for f in got)
        self.assertEqual((["ferro", "gomma"], ["gomma"]), (sorted(p.material for p in first), [p.material for p in second]))
        self.assertTrue(all(p.V[:, 0].max() <= 1 for p in first) and all(p.V[:, 0].min() >= 1 for p in second))
        self.assertEqual([BELT.split("\t")], [f for f in sheet if f[0] == "cingolo"])

    def test_two_materials_keep_both_in_one_closed_surface(self):
        new, _, _ = self.light([("ferro", "a", box((0, 0, 0), (2, 1, 1))), ("gomma", "b", box((1, .2, .2), (3, .8, .8)))])
        self.assertEqual(["ferro", "gomma"], sorted(p.material for p in new))
        self.assertAlmostEqual(2.36, self.closed(*new).volume(), 4)
        self.assertGreaterEqual(next(p for p in new if p.material == "gomma").V[:, 0].min(), 2 - 1e-5)  # what was inside is gone

    def test_a_thin_rod_stays_whole(self):
        d, tall = 0.008, 2.0  # under one tolerance (10 mm)
        new, _, report = self.light([("ferro", "scafo", box((0, 0, 0), (10, 2, 1))), ("rame", "stilo", rod((5, 1, 1), tall, d))])
        stilo = next(p for p in new if p.material == "rame")
        self.assertAlmostEqual(1 + tall, stilo.V[:, 2].max(), delta=d / 6)
        self.assertAlmostEqual(1, stilo.V[:, 2].min(), delta=d / 6)
        self.assertGreater(self.closed(stilo).volume(), 0.6 * np.pi / 4 * d * d * tall)
        self.assertLess(len(stilo.F), 48)
        self.assertRegex(report, r"thin solids kept apart: 1\b")

    def test_an_open_solid_is_kept_and_reported(self):
        V, F = box((3, 0, 0), (4, 1, 1))
        new, _, report = self.light([("ferro", "a", box((0, 0, 0), (2, 1, 1))), ("rame", "rotto", (V, F[:-1]))])
        self.assertEqual(11, len(next(p for p in new if p.material == "rame").F))
        self.assertIn("not closed, kept as they are: 1\n    rotto (11 triangles)", report)

    def test_flat_faces_keep_flat_normals(self):
        self.light([("ferro", "a", box((0, 0, 0), (2, 1, 1))), ("ferro", "b", box((1, .5, .5), (3, 1.5, 1.5)))])
        glb = simplify_cad.import_cad.read_glb(self.dir / "out/prova/prova.glb")  # the game's refusals
        self.assertIsNotNone(glb)
        data = (self.dir / "out/prova/prova.glb").read_bytes()
        size = int.from_bytes(data[12:16], "little")
        doc = json.loads(data[20:20 + size])
        a = doc["meshes"][0]["primitives"][0]["attributes"]
        view = doc["bufferViews"][doc["accessors"][a["NORMAL"]]["bufferView"]]
        N = np.frombuffer(data, np.float32, view["byteLength"] // 4, 28 + size + view["byteOffset"]).reshape(-1, 3)
        np.testing.assert_allclose(np.abs(N).max(1), 1, atol=1e-5)
        p = cad_files.read_glb(self.dir / "out/prova/prova.glb")[0]
        face = np.cross(p.V[p.F[:, 1]] - p.V[p.F[:, 0]], p.V[p.F[:, 2]] - p.V[p.F[:, 0]])
        self.assertGreater(np.einsum("ij,ikj->ik", face / np.linalg.norm(face, axis=1)[:, None], N[p.F]).min(), 0.99)  # outwards, like the faces
        self.closed(p)

    def test_virtual_joint_team_and_markers_are_resolved(self):
        man = {"format": 1, "name": "prova", "materials": {"ferro": "hull"}, "team": ["fascia"], "markers": {"w0": ["tip:+x:base/canna"], "w1": ["top:fascia"]},
               "virtualJoints": [{"name": "base/rinculo", "parent": "base", "kind": "traslazione", "pivot": "tip:+x:base/canna", "axis": "-1 0 0", "pieces": ["base/canna"]}]}
        new, sheet, _ = self.light([("ferro", "base/culla", box((0, 0, 0), (1, 1, 1))), ("ferro", "base/canna", box((.5, .4, .4), (4, .6, .6))), ("ferro", "fascia", box((0, 0, 2), (1, 1, 3)))],
                                   [JOINT.format("base", "-"), "pezzo\t0\tbase", "pezzo\t1\tbase"], man)
        out = json.loads((self.dir / "out/prova/model.json").read_text(encoding="utf-8"))
        self.assertEqual({"base/guscio", "base/rinculo/guscio", "guscio_squadra"}, {p.path for p in new})
        self.assertEqual((["**/*_squadra"], ["base/rinculo/guscio"]), (out["team"], out["virtualJoints"][0]["pieces"]))
        number = lambda s: [float(x) for x in re.findall(r"-?\d+\.?\d*(?:e-?\d+)?", s.removeprefix("at:").split(":")[0])]
        np.testing.assert_allclose(number(out["virtualJoints"][0]["pivot"]), [4000, 500, 500], atol=1e-3)
        np.testing.assert_allclose(number(out["markers"]["w0"][0]), [4000, 500, 500], atol=1e-3)
        self.assertEqual(("base/rinculo", "-"), (out["markers"]["w0"][0].rsplit(":")[-1], out["markers"]["w1"][0].rsplit(":")[-1]))
        self.assertEqual({"base"}, {f[2] for f in sheet if f[0] == "pezzo"})  # the sheet knows no virtual joint

    def test_same_input_same_bytes(self):
        pieces = [("ferro", "a", box((0, 0, 0), (2, 1, 1))), ("gomma", "b", rod((1, .5, .5), 2, .7)), ("rame", "stilo", rod((.2, .2, 1), 1, .01))]
        for dest in ("uno", "due"):
            self.light(pieces, dest=dest)
        self.assertEqual((self.dir / "uno/prova/prova.glb").read_bytes(), (self.dir / "due/prova/prova.glb").read_bytes())

    def test_same_bytes_on_a_real_model(self):
        src = ROOT / "cadlab/zampa"
        if not (src / "zampa.glb").is_file():
            self.skipTest("cadlab/zampa is not here (docs/COMMANDS.md, import_cad.py --all)")
        for dest in ("uno", "due"):
            with contextlib.redirect_stdout(io.StringIO()):
                simplify_cad.main([str(src), "--dest", str(self.dir / dest), "--levels"])
        for f in sorted(f.name for f in (self.dir / "uno/zampa").iterdir() if f.name != simplify_cad.REPORT):
            self.assertEqual((self.dir / "uno/zampa" / f).read_bytes(), (self.dir / "due/zampa" / f).read_bytes())

    def test_it_never_writes_into_a_source_or_the_game_data(self):
        src = ROOT / "data/models/cad/carro_hover"
        for dest in (src.parent, src, ROOT / "data/altro"):
            with self.assertRaises(SystemExit) as e:
                simplify_cad.main([str(src), "--dest", str(dest)])
            self.assertIn("choose another --dest", str(e.exception))

    # ------------------------------------------------ what stays and what goes

    HULL = ("ferro", "scafo", box((0, 0, 0), (10, 2, 1)))  # tolerance 10 mm, details under 100 mm

    def manifest(self, **more):
        return {"format": 1, "name": "prova", **more}

    def test_a_small_solid_goes_and_is_listed(self):
        _, _, report = self.light([self.HULL, *(("ferro", f"bullone_{i}", box((i, 0, 1), (i + .04, .04, 1.03))) for i in range(3))])
        self.assertIn("dropped: 3 details (36 triangles)", report)
        self.assertRegex(report, r"bullone_#: 3 solids, 36 triangles, up to 64\.0 mm, 30\.0 mm out \(bullone_\d\)")

    def test_small_solids_in_a_long_row_stay(self):
        def row(n, dx):
            return merged(*(box((.05 * i * dx, 0, 1), (.05 * i * dx + .06, .05, 1.05)) for i in range(n)))
        for n, dx, stays in ((7, 1, True), (3, 1, False), (7, 2, False)):  # touching 0.36 m; touching but short; apart
            new, _, _ = self.light([self.HULL, ("ferro", "catena", row(n, dx))])
            self.assertEqual(stays, new[0].V[:, 2].max() > 1.01, (n, dx))

    def test_a_row_of_thousands_is_one_group(self):
        x = np.random.default_rng(1).permutation(5000)[:, None] * np.array([[1.0, 0, 0]])
        self.assertEqual(1, len(np.unique(cs.touching(x, x + 1.01))))
        self.assertEqual(5000, len(np.unique(cs.touching(x, x + 0.99))))

    def test_small_glowing_team_effect_and_marked_pieces_stay(self):
        def bit(x):
            return box((x, 0, 1), (x + .04, .04, 1.03))
        man = self.manifest(materials={"ferro": "hull", "spia": "glow_warm"}, team=["stemma"], effects={"thrusters": "getto"}, markers={"w0": ["top:bocca"]})
        new, _, report = self.light([self.HULL, ("spia", "luce", bit(1)), ("spia", "faro", box((8, 0, 1), (9, 1, 2))), ("ferro", "stemma", bit(2)), ("ferro", "getto", bit(3)), ("ferro", "bocca", bit(4)), ("ferro", "vite", bit(5))], (), man)
        self.assertIn("dropped: 1 details", report)
        top = {round(float(x)) for p in new for x in p.V[p.V[:, 2] > 1.02][:, 0]}
        self.assertEqual({1, 2, 3, 4, 8, 9}, top)
        self.assertEqual({"guscio", "guscio_squadra", "effetto_thrusters_0004"}, {p.path for p in new})

    def test_an_effect_piece_keeps_its_small_solids_and_its_axes(self):
        ring = merged(box((0, 0, 0), (1, 1, 1)), box((.4, .4, 1.1), (.42, .42, 1.12)))  # the second one alone would be a detail
        M = np.array([[0, 0, 1, 7], [1, 0, 0, 0], [0, 1, 0, 1], [0, 0, 0, 1.0]])
        new, _, report = self.light([self.HULL, ("ferro", "getto", ring, M)], (), self.manifest(materials={"ferro": "hull"}, effects={"thrusters": "getto"}))
        jet = next(p for p in new if p.path.startswith("effetto"))
        np.testing.assert_allclose(jet.local, M, atol=1e-6)
        np.testing.assert_allclose((jet.V.min(0), jet.V.max(0)), ((0, 0, 0), (1, 1, 1.12)), atol=1e-5)
        self.assertIn("dropped: 0 details", report)

    def test_the_last_small_solid_of_a_material_stays(self):
        new, _, _ = self.light([self.HULL, ("rame", "vite", box((1, 0, 1), (1.04, .04, 1.03)))], (), self.manifest(materials={"ferro": "hull", "rame": "hull"}))
        self.assertEqual({"ferro", "rame"}, {p.material for p in new})

    def test_a_piece_named_only_by_a_pivot_may_go_and_its_joint_keeps_its_place(self):
        joint = {"name": "oscilla", "parent": "base", "kind": "rotazione", "pivot": "top:base/molla", "axis": "0 1 0", "rest": 1, "min": -12, "max": 12, "pieces": ["base/stilo"]}
        new, sheet, report = self.light([self.HULL, ("ferro", "base/zoccolo", box((4, 0, 1), (5, 1, 2))), ("ferro", "base/molla", box((4.5, .5, 2), (4.54, .54, 2.03))), ("ferro", "base/stilo", box((4.4, .4, 2.1), (4.6, .6, 4)))],
                                        [JOINT.format("base", "-"), *(f"pezzo\t{i}\tbase" for i in (1, 2, 3))], self.manifest(materials={"ferro": "hull"}, virtualJoints=[joint]))
        self.assertRegex(report, r"molla: 1 solids")
        doc = json.loads((self.dir / "out/prova/model.json").read_text(encoding="utf-8"))
        light = doc["virtualJoints"][0]
        np.testing.assert_allclose([float(x) for x in light["pivot"].split()], [4520, 520, 2030], atol=.01)
        self.assertEqual({k: v for k, v in joint.items() if k != "pivot"} | {"pieces": ["oscilla/guscio"]}, {k: v for k, v in light.items() if k != "pivot"})
        cad_files.check(doc, [(p.index, p.material, p.path) for p in new], simplify_cad.import_cad.read_sheet(self.dir / "out/prova/prova.cinematica.txt", len(new)), "m")

    def test_the_fixture_of_the_game_s_tests_is_what_the_tool_writes(self):
        """`CadLightModelTests` reads the committed pair on every checkout. Red after a wanted change: --fixture writes it again."""
        fixture_pair(self.dir)
        for f in (f"sources/{FIXTURE}/{FIXTURE}.glb", *(f"{k}/{FIXTURE}/{n}" for k in ("sources", "light") for n in (f"{FIXTURE}.cinematica.txt", "model.json"))):
            self.assertEqual((FIXTURES / f).read_bytes(), (self.dir / f).read_bytes(), f)
        rows = lambda d: [l.split("\t")[:3] for l in (d / f"light/{FIXTURE}/{FIXTURE}.livelli.txt").read_text(encoding="utf-8").split("\n") if l and not l.startswith("#")]
        self.assertEqual(rows(FIXTURES), rows(self.dir))  # levels, files and what each holds still; the numbers follow the libraries
        for f in (f"{FIXTURE}.glb", *(r[2] for r in rows(self.dir)[1:] if r[2].endswith(".glb"))):
            old, new = ([(p.material, p.path) for p in cad_files.read_glb(d / f"light/{FIXTURE}/{f}")] for d in (FIXTURES, self.dir))
            self.assertEqual(old, new, f)  # not its bytes: they follow the versions of the libraries

    def test_an_effect_on_a_belt_pad_keeps_its_effect_and_its_pad(self):
        new, sheet, _ = self.light([self.HULL, ("ferro", "p0", box((0, 0, -1), (1, 1, -.5))), ("ferro", "getto", box((0, 0, -1.5), (1, 1, -1)))],
                                   [BELT, "pattino\tnastro\t1,2\t0.0\t0\t0\t3.14"], self.manifest(effects={"thrusters": "getto", "lights": "get*"}, materials={"ferro": "hull"}))
        pad = next(f for f in sheet if f[0] == "pattino")
        self.assertEqual({"nastro/pattino_0/guscio", "nastro/pattino_0/effetto_thrusters_effetto_lights_0002"}, {new[int(i)].path for i in pad[2].split(",")})

    def test_what_a_union_hides_leaves_the_manifest(self):
        man = self.manifest(team=["dentro"], materials={"ferro": "hull", "rame": "hull"})
        self.light([self.HULL, ("rame", "dentro", box((1, .5, .2), (3, 1.5, .8)))], (), man)
        out = json.loads((self.dir / "out/prova/model.json").read_text(encoding="utf-8"))
        self.assertEqual(({"ferro": "hull"}, []), (out["materials"], out["team"]))

    def test_a_block_in_an_open_mouth_is_no_void(self):
        bracket = cs.arrays(m3.Manifold.cube((3, 3, 1)) - m3.Manifold.cube((3, 1, 3)).translate((1, 1, -1)))[:2]
        V, F = box((1.5, 1.2, .2), (2.5, 1.8, .8))
        hollow = merged(box((5, 0, 0), (7, 2, 2)), (box((5.5, .5, .5), (6.5, 1.5, 1.5))[0], box((5.5, .5, .5), (6.5, 1.5, 1.5))[1][:, ::-1]))
        new, _, report = self.light([("ferro", "staffa", merged(bracket, (V, F[:, ::-1]))), ("ferro", "cavo", hollow)])
        self.assertIn("1 enclosed voids", report)
        self.assertAlmostEqual(9 - 2 + .36 + 8, self.closed(new[0]).volume(), 3)

    def test_a_mirrored_node_is_not_inside_out(self):
        src = self.dir / "prova"
        src.mkdir()
        V, F = box((1, 0, 0), (2, 1, 1))
        cad_files.write_glb(src / "prova.glb", "prova", [("ferro", "a", V, np.zeros(V.shape), F, np.diag([-1.0, 1, 1, 1]))])
        (src / "prova.cinematica.txt").write_text("# prova\n", encoding="utf-8")
        p = cad_files.read_glb(src / "prova.glb")[0]
        self.assertGreater(np.linalg.det(p.local), 0)
        self.assertAlmostEqual(1, cs.volume(p.V.astype(float) @ p.local[:3, :3].T, p.F), 5)
        self.assertLess((p.V @ p.local[:3, :3].T)[:, 0].max(), 0)

    def test_a_failed_union_keeps_its_solids_and_says_so(self):
        bad = m3.Manifold.cube((1, 1, 1)).translate((float("nan"), 0, 0))
        self.assertIsNone(cs.union([bad]))
        self.assertFalse(cs.inside(m3.Manifold.cube((1, 1, 1)), bad))
        with mock.patch.object(cs, "union", lambda ms: None):
            new, _, report = self.light([("ferro", "a", box((0, 0, 0), (2, 1, 1))), ("ferro", "b", box((1, 0, 0), (3, 1, 1)))])
        self.assertEqual(24, len(new[0].F))
        self.assertIn("union failed, solids kept as they are: 1\n    guscio (2 solids)", report)

    # ------------------------------------------------ distances

    def test_the_outline_of_a_pinhole_is_its_size(self):
        full = np.zeros((40, 40), bool)
        full[5:35, 5:35] = True
        holed = full.copy()
        holed[20, 20] = False  # its border is 15 pixels from the square's
        self.assertEqual(1, cad_levels.outline([full], [holed]))
        self.assertEqual(1, cad_levels.outline([holed], [full]))
        longer = full.copy()
        longer[20, 35:38] = True
        self.assertEqual(3, cad_levels.outline([full], [longer]))

    def test_distance_from_a_triangle(self):
        T = np.array([[[0, 0, 0], [4, 0, 0], [0, 4, 0]]], float)
        for p, d in (((1, 1, 7), 7), ((1, 1, -2), 2), ((-3, 0, 4), 5), ((4, 4, 0), 8 ** .5), ((7, 0, 4), 5)):
            self.assertAlmostEqual(d, cs.point_triangle(np.array([p], float), T)[0], 9)
        for flat in ([[0, 0, 0], [4, 0, 0], [2, 0, 0]], [[0, 0, 0]] * 3, [[0, 0, 0], [0, 0, 0], [4, 0, 0]]):
            self.assertAlmostEqual(7, cs.point_triangle(np.array([[0, 0, 7.0]]), np.array([flat], float))[0], 9)

    def test_the_largest_distance_is_found_between_the_corners(self):
        tent = np.array([[0, 0, 0], [10, 0, 0], [10, 1, 0], [0, 1, 0], [3.3, 0, .5], [3.3, 1, .5]], float)  # a ridge over a flat sheet
        flat = np.array([[0, 1, 2], [0, 2, 3]])
        ridge = np.array([[0, 4, 5], [0, 5, 3], [4, 1, 2], [4, 2, 5]])
        top, at = cs.farthest(tent, flat, cs.Tree(tent, ridge), .01, .001)
        self.assertAlmostEqual(5 / (np.hypot(3.3, .5) + np.hypot(6.7, .5)), top, delta=.001)  # where both slopes are equally far
        self.assertAlmostEqual(3.3, at[0], delta=.2)

    def test_a_shell_is_within_its_limits_by_another_measure(self):
        """A smooth round body: the deviation is known by formula, so a check that passes blindly shows."""
        r, tol = 1.0, .004
        ball = m3.Manifold.sphere(r, 96) + m3.Manifold.sphere(r, 96).translate((3, 0, 0)) + m3.Manifold.cylinder(4, .3, .3, 96)
        V, F, _, gained, lost, far_gained, far_lost, retry = cs.shell(ball, tol, np.random.default_rng(1))
        self.assertGreater(retry, 0)  # else this shape tests nothing
        P = cs.sample(V, F, .001, np.random.default_rng(2), 6000)
        P = P[P[:, 0] > 2]  # the ball that stands alone
        off = np.abs(np.linalg.norm(P - (3, 0, 0), axis=1) - r)
        self.assertLess(off.max(), 2 * tol + 6e-4)  # 6e-4: the 96 sides of the ball itself
        self.assertGreater(far_gained[0], .9 * off.max() - 6e-4)
        self.assertGreater(far_gained[0], tol)
        self.assertGreater(np.quantile(gained, .5), 0)

    def aimed(self, h, side):
        """The report on `plate(h, side)` when the first aim gives its middle square the other diagonal; tolerance 20 mm."""
        aims = []

        def reduce(mesh, tol):
            aims.append(tol)
            return (*(other_diagonal(*mesh[:2], side) if len(aims) == 1 else mesh[:2]), mesh[2])
        with mock.patch.object(cs, "reduce", reduce):
            report = self.light([("ferro", "piastra", plate(h, side))])[2]
        return float(re.search(r"largest (\S+) mm", report)[1]), int(re.search(r"(\d+) shells made again", report)[1]), report

    def test_more_than_two_tolerances_anywhere_is_refused(self):
        self.assertEqual((0, 1), self.aimed(.050, 1)[:2])  # 2.5 tolerances on a thousandth of the surface: 99 % is fine, the largest is not

    def test_the_report_names_the_true_largest_deviation(self):
        h, side = .045, .070  # so small that every corner is within 4 tolerances of one same triangle: a loose bound would stop there and say 0
        far, again, report = self.aimed(h, side)
        self.assertEqual(0, again)
        self.assertAlmostEqual(1000 * h / np.hypot(1, h / (side / 2 ** .5)), far, delta=.5)  # 1.7 tolerances, exact to 0.02 of them; the samples find less
        self.assertRegex(report, rf"original: .* max {far:.2f} mm")

    # ------------------------------------------------ the destination

    def test_only_its_own_result_is_replaced(self):
        piece = [("ferro", "a", box((0, 0, 0), (2, 1, 1)))]
        other = self.dir / "out/prova"
        other.mkdir(parents=True)
        for f in ("prova.glb", "prova.cinematica.txt", "model.json"):
            (other / f).write_text("mine", encoding="utf-8")
        with self.assertRaises(SystemExit) as e:
            self.light(piece)
        self.assertIn("this tool did not write it", str(e.exception))
        self.assertEqual({"mine"}, {f.read_text(encoding="utf-8") for f in other.iterdir()})
        self.light(piece, dest="due")
        self.light(piece, dest="due")  # its own: again
        glb = self.dir / "due/prova/prova.glb"
        whole = glb.read_bytes()
        glb.write_bytes(whole + b"    ")
        with self.assertRaises(SystemExit) as e:
            self.light(piece, dest="due")
        self.assertIn("prova.glb in it is not as this tool wrote it", str(e.exception))
        glb.write_bytes(whole)
        (self.dir / "due/prova/model.json").write_text("mine", encoding="utf-8")
        with self.assertRaises(SystemExit) as e:
            self.light(piece, dest="due")
        self.assertIn("model.json in it is not as this tool wrote it", str(e.exception))
        self.assertEqual(["prova"], [f.name for f in (self.dir / "due").iterdir()])

    def test_what_the_game_would_refuse_leaves_the_old_result(self):
        piece = [("ferro", "a", box((0, 0, 0), (2, 1, 1)))]
        man = self.manifest(materials={"ferro": "hull"})
        self.light(piece, (), man)
        old = {f.name: f.read_bytes() for f in (self.dir / "out/prova").iterdir()}
        with mock.patch.object(cad_files.Manifest, "light", lambda self, *_: (json.dumps(self.doc | {"team": ["**/niente"]}), [])):
            with self.assertRaises(SystemExit) as e:
                self.light(piece, (), man)
        self.assertIn("team: '**/niente' matches no piece", str(e.exception))
        self.assertEqual(old, {f.name: f.read_bytes() for f in (self.dir / "out/prova").iterdir()})
        self.assertEqual(["prova"], [f.name for f in (self.dir / "out").iterdir()])

    def test_the_refusals_of_the_game(self):
        """The rules of CadManifest.Check, one by one, and its list of materials."""
        text = (ROOT / "src/Rts.Client/Rendering/Cad/CadManifest.cs").read_text(encoding="utf-8")
        self.assertEqual(cad_files.SLOTS, tuple(re.findall(r'"(\w+)"', text.split("LibrarySlots =")[1].split("]")[0])))
        pieces, sheet = [(0, "ferro", "a"), (1, "ferro", "j/b")], {"joints": [("j", None), ("k", None)], "pieces": {1: "j"}, "clips": {"apri": 1}}
        v = {"name": "v", "parent": "j", "pivot": "0 0 0", "pieces": ["j/b"]}
        ok = {"materials": {"ferro": "hull", "gomma": "black"}, "team": ["*"], "virtualJoints": [v], "markers": {"w0": ["at:1 2 3:v", "at:1 2 3:-", "tip:+x:a"]}, "drivers": {"v": "weapon:0:yaw | clip:apri"}, "clips": {"onBuilt": "apri"}}
        cad_files.check(ok, pieces, sheet, "m")
        for bad, said in (({"materials": {}}, "no palette entry"), ({"materials": {"ferro": "hull", "x": "hull"}}, "neither a material"), ({"team": ["z"]}, "matches no piece"),
                          ({"effects": {"lights": "z"}}, "matches no piece"), ({"virtualJoints": [v | {"name": "k"}]}, "already exists"), ({"virtualJoints": [v | {"parent": "z"}]}, "unknown parent"),
                          ({"virtualJoints": [v | {"parent": "k"}]}, "does not descend"), ({"virtualJoints": [v | {"pivot": "top:z"}]}, "no piece 'z'"), ({"markers": {"w0": ["at:1 2 3:z"]}}, "unknown joint"),
                          ({"markers": {"w0": ["tips:+x:z"]}}, "no piece 'z'"), ({"drivers": {"z": "rest"}}, "unknown joint"), ({"drivers": {"j": "clip:z"}}, "unknown clip"), ({"clips": {"onBuilt": "z"}}, "unknown clip")):
            with self.assertRaises(simplify_cad.import_cad.Refused) as e:
                cad_files.check(ok | bad, pieces, sheet, "m")
            self.assertIn(said, str(e.exception))


class Paint(unittest.TestCase):
    def painted(self, lamp_in_level, above=0.01, room=None, second=False, post=False):
        """A 2 m hull with a small lamp `above` a corner of its top (`post`: a thin one standing on it; `second`: a smaller
        one at the far corner too), painted on a level of large faces; the glow's triangles."""
        def quad(x, y, z, a):
            V = np.array([(x, y, z), (x + a, y, z), (x + a, y + a, z), (x, y + a, z)], float)
            return V, np.array([(0, 1, 2), (0, 2, 3)])
        n = 2.0
        V = np.array([(x, y, z) for x in (0, n) for y in (0, n) for z in (0, n)], float)
        F = np.array([(0, 1, 3), (0, 3, 2), (4, 6, 7), (4, 7, 5), (0, 4, 5), (0, 5, 1), (2, 3, 7), (2, 7, 6), (0, 2, 6), (0, 6, 4), (1, 5, 7), (1, 7, 3)])
        lamp = quad(0.1, 0.1, n + above, 0.3)
        if post:
            lamp = box((0.1, 0.1, n), (0.16, 0.16, n + 0.4))
        pieces = [cad_levels.Piece(V, F, 0, "", None), cad_levels.Piece(*lamp, 1, "", None)]
        if second:
            pieces.append(cad_levels.Piece(*quad(1.5, 1.5, n + above, 0.2), 1, "", None))
        nothing = types.SimpleNamespace(lines=[], pads=[], doc={})
        model = cad_levels.Model(pieces, nothing, nothing, n, [("ferro", False), ("spia", False)], {"spia"})
        level = cad_levels.Level()
        level.tol = 0.03
        level.pieces = [("", cad_levels.Mesh(V, F, np.zeros(len(F), np.int64)))]
        if lamp_in_level:  # the level kept the lamp's faces, their material lost on the way
            level.pieces.append(("", cad_levels.Mesh(*lamp, np.full(2, 0 if room is None else 1))))
        level.groups = {"": list(range(len(pieces)))}
        if room is None:
            model.paint(level)
        else:  # the lamp's own return alone, the paint left out
            model.relight(level, room)
        return [m.V[f] for _, m in level.pieces for f, k in zip(m.F, m.kind) if k == 1]

    def test_a_glow_is_not_painted_where_level_1_does_not_show_it(self):
        self.assertEqual([], self.painted(False, above=0.5))  # the lamp is gone and the hull is far under it

    def test_a_glow_painted_on_a_large_face_stays_round_the_lamp(self):
        with mock.patch.object(cad_levels.Model, "relight"):  # the patch painter alone
            glow = self.painted(False)  # the hull's top is 10 mm under the lamp: a patch there, never the whole face
        self.assertTrue(glow)
        for t in glow:
            self.assertTrue((t[:, :2] > 0.0).all() and (t[:, :2] < 0.5).all(), t)

    def test_a_lamp_returns_as_itself_only_where_it_sits_and_fits(self):
        back = self.painted(False, room=100)
        self.assertTrue(back)
        for t in back:
            np.testing.assert_allclose(t[:, 2], 2.01)
        self.assertEqual([], self.painted(False, above=0.5, room=100))  # it would hang in the air
        self.assertEqual([], self.painted(False, room=1))  # two triangles do not fit

    def test_paint_gives_back_a_lamp_it_cannot_place(self):
        glow = self.painted(False, post=True)  # thin and tall: the face under it has room for its foot only
        self.assertTrue(any(t[:, 2].max() > 2.3 for t in glow), glow)

    def test_a_lamp_already_on_the_level_does_not_return_twice(self):
        glow = self.painted(True, room=100, second=True)  # the larger is there, the share is short by the smaller
        self.assertEqual([0.1, 0.1, 1.5, 1.5], sorted(round(float(t[:, 0].min()), 2) for t in glow))

    def test_a_glow_keeps_the_faces_where_level_1_shows_it(self):
        glow = self.painted(True)
        self.assertTrue(glow)
        for t in glow:
            self.assertTrue((t[:, :2] > 0.0).all() and (t[:, :2] < 0.5).all(), t)


class Levels(unittest.TestCase):
    """--levels on a round hull with a team cap, a long turning arm, a flap that hardly moves, and the fixture's belt."""

    HINGE = "giunto\t{}\t{}\trotazione\t{}\t{}\t0\t{}\t{}"

    @classmethod
    def setUpClass(cls):
        cls.tmp = tempfile.TemporaryDirectory(prefix="rts-levels-")
        cls.addClassCleanup(cls.tmp.cleanup)
        cls.dir = Path(cls.tmp.name)
        ball = lambda at, r: cs.arrays(m3.Manifold.sphere(r, 64).translate(at))[:2]
        pieces = [("spia", "luce", ball((0, 2, 3), .25)), ("vetro", "vetro", ball((0, -2, 3), .35)), ("ferro", "scafo", ball((0, 0, 3), 2)), ("ferro", "fianco", ball((2.5, 0, 3), 1.2)), ("ferro", "stemma", ball((0, 0, 5), .6)),
                  ("rame", "braccio", rod((0, 0, 0), 4, .5)), ("rame", "braccio/punta", ball((0, 0, 4.2), .45)), ("ferro", "aletta", box((-2.3, -.2, 2.9), (-1.9, .2, 3.1))),
                  *(("gomma", f"nastro/pattino_{k}", box((k - 1.5, -.4, 0), (k - .6, .4, .3))) for k in range(3))]
        sheet = [cls.HINGE.format("braccio", "-", "0 0 0", "0 1 0", -90, 90), cls.HINGE.format("aletta", "-", "-1900 0 3000", "0 1 0", -2, 2), BELT,
                 *(f"pattino\tnastro\t{8 + k}\t{1000 * k}.0\t0\t0\t3.14" for k in range(3)), "pezzo\t5\tbraccio", "pezzo\t6\tbraccio", "pezzo\t7\taletta"]
        man = {"format": 1, "name": "prova", "materials": {"ferro": "hull", "rame": "hull", "gomma": "black", "vetro": "dark", "spia": "glow_warm"}, "team": ["stemma"]}
        src = cls.dir / "prova"
        src.mkdir()
        written = []
        for material, path, (V, F) in pieces:
            a, b, c = cs.split_corners(V, F, cs.corner_normals((V, F), V, F))
            written.append((material, path, a, b, c, None))
        cad_files.write_glb(src / "prova.glb", "prova", written)
        (src / "prova.cinematica.txt").write_text("\n".join(["# prova", *sheet, ""]), encoding="utf-8")
        (src / "model.json").write_text(json.dumps(man), encoding="utf-8")
        for dest in ("uno", "due"):
            with contextlib.redirect_stdout(io.StringIO()):
                simplify_cad.main([str(src), "--dest", str(cls.dir / dest), "--levels"])
        cls.out = cls.dir / "uno/prova"
        lines = [l.split("\t") for l in (cls.out / "prova.livelli.txt").read_text(encoding="utf-8").split("\n") if l and not l.startswith("#")]
        cls.rows = [l[1:] for l in lines if l[0] == "livello"]
        cls.frozen = {int(r[0]): {l[2] for l in lines if l[0] == "fermo" and l[1] == r[0]} for r in cls.rows}
        cls.pieces = [cad_files.read_glb(cls.out / r[1]) for r in cls.rows]

    def test_the_table_is_of_the_files_written(self):
        self.assertGreaterEqual(len(self.rows), 3)
        self.assertEqual([str(n) for n in range(1, len(self.rows) + 1)], [r[0] for r in self.rows])
        self.assertEqual(["prova.glb", *(f"prova.lod{n}.glb" for n in range(2, len(self.rows) + 1))], [r[1] for r in self.rows])
        self.assertEqual([int(r[2]) for r in self.rows], [sum(len(p.F) for p in ps) for ps in self.pieces])

    def test_triangles_fall_and_errors_grow(self):
        triangles, errors, edges = ([float(r[i]) for r in self.rows] for i in (2, 4, 5))
        for a, b in zip(triangles, triangles[1:]):
            self.assertLessEqual(b, cad_levels.FEWER * a)
        self.assertEqual((sorted(errors), sorted(edges)), (errors, edges))
        self.assertGreater(errors[1], errors[0])

    def test_materials_glow_and_the_team_keep_their_share_on_every_level(self):
        def shares(ps):
            V = np.concatenate([p.V for p in ps])
            n = np.cumsum([0] + [len(p.V) for p in ps])
            F = np.concatenate([p.F + k for p, k in zip(ps, n)])
            vis = cad_levels.visible(V, F, (V.min(0) + V.max(0)) / 2, np.ptp(V, axis=0).max() / cad_levels.GRID, np.random.default_rng(1))[4]
            kind = [(p.material, p.path.endswith("_squadra")) for p in ps for _ in p.F]
            return {k: sum(v for v, q in zip(vis, kind) if q == k) / vis.sum() for k in set(kind)}

        first = shares(self.pieces[0])
        matters = {k: s for k, s in first.items() if s >= cad_levels.SHARE or k[1] or k[0] == "spia"}
        self.assertLessEqual({("ferro", True), ("spia", False), ("vetro", False), ("rame", False), ("gomma", False)}, set(matters))
        for n, ps in enumerate(self.pieces[1:], 2):
            got = shares(ps)
            for kind, share in matters.items():
                self.assertGreater(got.get(kind, 0), .65 * share, (n, kind, share, got))
                self.assertLess(got.get(kind, 0), 1.5 * share, (n, kind, share, got))

    def test_the_error_adds_up_the_frozen_joints_of_a_chain(self):
        bar = lambda x: box((x, -.05, -.05), (x + 1, .05, .05))
        pieces = [cad_levels.Piece(*box((-1, -1, -1), (0, 1, 1)), 0, "", None), cad_levels.Piece(*bar(0), 0, "a", None), cad_levels.Piece(*bar(1), 0, "a/b", None)]

        class Sheet:
            lines = [self.HINGE.format("a", "-", "0 0 0", "0 0 1", -1, 1), self.HINGE.format("a/b", "a", "1000 0 0", "0 0 1", -1, 1)]
            pads = []

        class Man:
            doc = None

        model = cad_levels.Model(pieces, Sheet(), Man(), 3.0)
        chord = 2 * float(np.sin(np.radians(.5)))
        self.assertAlmostEqual(chord * 1.0, model.far["a/b"], delta=.003)
        self.assertGreater(model.far["a"], chord * (2.0 + model.far["a/b"]) - 1e-9)  # the child carries its tip further out
        both = model.far["a"] + model.far["a/b"]
        self.assertEqual(["a/b"], model.frozen(model.far["a"] * 1.01))  # each is under it, the two together are not
        level = model.make(both * 1.01)
        self.assertEqual({"a", "a/b"}, set(level.frozen))
        model.measure(level)
        self.assertGreaterEqual(level.error, both)  # the two motions added up, not the larger one

    def test_only_what_hardly_moves_is_held_still(self):
        L = 7.4  # about: the longest side
        self.assertEqual(set(), self.frozen[1])
        for n, row in enumerate(self.rows[1:], 2):
            paths = {p.path for p in self.pieces[n - 1]}
            self.assertNotIn("braccio", self.frozen[n])  # its tip goes 6 m
            self.assertTrue(any(p.startswith("braccio/") for p in paths), paths)
            if "aletta" in self.frozen[n]:  # it moves 14 mm
                self.assertGreaterEqual(float(row[4]), 14)
                self.assertFalse(any(p.startswith("aletta/") for p in paths), paths)
            if "nastro" not in self.frozen[n]:
                self.assertEqual({f"nastro/pattino_{k}" for k in range(3)}, {p.rsplit("/", 1)[0] for p in paths if p.startswith("nastro/")})
            else:  # a pad is 1 m from the next: held only when the error says as much
                self.assertGreaterEqual(float(row[4]), 1000)
                self.assertFalse(any(p.startswith("nastro/") for p in paths), paths)
        self.assertIn("aletta", self.frozen[len(self.rows)])
        self.assertLess(float(self.rows[1][4]), .25 * 1000 * L)

    def test_every_level_stands_where_level_1_does(self):
        def span(ps):
            V = np.concatenate([p.V for p in ps])
            return V.min(0), V.max(0)
        first = span(self.pieces[0])
        for row, ps in zip(self.rows[1:], self.pieces[1:]):
            np.testing.assert_allclose(span(ps), first, atol=float(row[4]) / 1000 + 1e-4)

    def test_same_input_same_bytes(self):
        names = sorted(f.name for f in self.out.iterdir() if f.name != simplify_cad.REPORT)
        self.assertIn("prova.livelli.txt", names)
        for f in names:
            self.assertEqual((self.out / f).read_bytes(), (self.dir / "due/prova" / f).read_bytes(), f)


class Jobs(unittest.TestCase):
    """--jobs: the scheduler on stand-in processes, then the tool itself in parallel and serial."""

    def setUp(self):
        room = tempfile.TemporaryDirectory()
        self.addCleanup(room.cleanup)
        self.room = Path(room.name)

    def run_many(self, scripts, needs, jobs=4, available=64.0):
        folders = [self.room / n for n in scripts]
        out = io.StringIO()
        with contextlib.redirect_stdout(out):
            failed = simplify_cad.run_many(folders, jobs, {f: needs[f.name] for f in folders},
                                           lambda f: [sys.executable, "-I", "-c", scripts[f.name], str(self.room)], lambda: available, 0.01)
        return failed, out.getvalue()

    # each stand-in notes when it starts and ends
    MARK = "import sys,time;from pathlib import Path\ndef mark(x): open(Path(sys.argv[1]) / 'marks', 'a').write(x + '\\n')\n"

    def stand_in(self, name, rest=""):
        return self.MARK + f"mark('start {name}'); print('{name} one', flush=True); time.sleep(0.3); print('{name} two'); mark('end {name}')\n{rest}"

    def marks(self):
        return (self.room / "marks").read_text().split("\n")[:-1]

    def test_models_run_together_and_their_output_is_whole(self):
        failed, out = self.run_many({n: self.stand_in(n) for n in "ab"}, {"a": 1, "b": 1})
        self.assertEqual(0, failed)
        self.assertEqual(["start", "start"], [m.split()[0] for m in self.marks()[:2]])
        for n in "ab":
            self.assertIn(f"== {n}\n{n} one\n{n} two\n", out)

    def test_what_does_not_fit_waits_and_the_largest_goes_first(self):
        self.run_many({n: self.stand_in(n) for n in ("small", "big")}, {"small": 3, "big": 5}, available=6.0)
        self.assertEqual(["start big", "end big", "start small", "end small"], self.marks())

    def test_one_failure_does_not_stop_the_others(self):
        failed, out = self.run_many({"bad": "raise SystemExit('broken')", "good": self.stand_in("good")}, {"bad": 2, "good": 1})
        self.assertEqual(1, failed)
        self.assertIn("broken", out)
        self.assertIn("good two", out)

    def test_a_killed_one_is_run_again_alone(self):
        once = ("import os,signal\nflag = Path(sys.argv[1]) / 'flag'\n"
                "if not flag.exists():\n    flag.touch(); os.kill(os.getpid(), signal.SIGKILL)\nmark('second')\n")
        failed, out = self.run_many({"victim": self.MARK + once, "other": self.stand_in("other")}, {"victim": 2, "other": 1})
        self.assertEqual(0, failed)
        self.assertIn("run again alone", out)
        self.assertEqual("second", self.marks()[-1])
        self.assertIn("end other", self.marks()[:-1])

    def test_a_second_kill_is_a_failure(self):
        failed, _ = self.run_many({"victim": "import os,signal; os.kill(os.getpid(), signal.SIGKILL)"}, {"victim": 1})
        self.assertEqual(1, failed)

    def test_parallel_writes_the_bytes_of_serial(self):
        sources = []
        for name in ("uno", "due", "tre"):
            src = self.room / name
            src.mkdir()
            solids = [("scafo", box((0, 0, 0), (4, 2, 1))), ("torre", box((1, .5, 1), (2, 1.5, 1.5)))]
            cad_files.write_glb(src / f"{name}.glb", name, [("corazza", p, v[f].reshape(-1, 3), np.zeros((3 * len(f), 3)), np.arange(3 * len(f)).reshape(-1, 3), None) for p, (v, f) in solids])
            (src / f"{name}.cinematica.txt").write_text("\n".join(["# banco", JOINT.format("torre", "-"), "pezzo\t1\ttorre", ""]), encoding="utf-8")
            sources.append(src)
        results = []
        for jobs in ("1", "3"):
            dest = self.room / f"out{jobs}"
            r = subprocess.run([sys.executable, "-I", str(HERE / "simplify_cad.py"), *map(str, sources), "--dest", str(dest), "--jobs", jobs], capture_output=True, text=True)
            self.assertEqual(0, r.returncode, r.stdout + r.stderr)
            results.append({str(f.relative_to(dest)): re.sub(rb"\n  time [^\n]*", b"", f.read_bytes()) for f in sorted(dest.rglob("*")) if f.is_file()})
        self.assertEqual(results[0], results[1])
        self.assertEqual(9, len(results[0]))


if __name__ == "__main__":
    if sys.argv[1:] == ["--fixture"]:
        with tempfile.TemporaryDirectory(prefix="rts-shell-") as room:
            fixture_pair(Path(room))
            for kind in ("sources", "light"):
                shutil.rmtree(FIXTURES / kind / FIXTURE, ignore_errors=True)
                shutil.copytree(Path(room) / kind / FIXTURE, FIXTURES / kind / FIXTURE)
        print(f"written: {FIXTURES}/sources/{FIXTURE} and light/{FIXTURE}")
        sys.exit(0)
    unittest.main()
