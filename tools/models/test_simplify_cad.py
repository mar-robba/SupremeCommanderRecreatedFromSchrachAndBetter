#!/usr/bin/env python3
"""Tests of simplify_cad.py on small models made here (boxes, a rod), written and read as real glb + sheet folders.

  tools/models/.venv/bin/python -I tools/models/test_simplify_cad.py
Without the tool's libraries it says so and ends well: the .NET suites and the game never need them."""
import contextlib
import io
import json
import re
import sys
import tempfile
import unittest
from pathlib import Path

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


class ShellTool(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory(prefix="rts-shell-")
        self.dir = Path(self.tmp.name)
        self.addCleanup(self.tmp.cleanup)

    def light(self, pieces, sheet=(), manifest=None, dest="out"):
        """pieces = (material, path, (V, F)); returns (new pieces, new sheet's fields, report)."""
        src = self.dir / "prova"
        src.mkdir(exist_ok=True)
        cad_files.write_glb(src / "prova.glb", "prova", [(m, p, v[f].reshape(-1, 3), np.zeros((3 * len(f), 3)), np.arange(3 * len(f)).reshape(-1, 3), None) for m, p, (v, f) in pieces])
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
        pads = ["pattino\tnastro\t1,2\t0.0\t0\t0\t3.14", "pattino\tnastro\t3\t12.5\t10\t2\t1.6"]
        new, sheet, _ = self.light([("ferro", "telaio", box((0, 0, 1), (5, 1, 2))), ("gomma", "p0", box((0, 0, 0), (1, 1, .5))), ("ferro", "p0", box((0, 0, .4), (1, 1, .7))),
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

    def test_virtual_joint_team_and_markers_are_resolved(self):
        man = {"format": 1, "name": "prova", "team": ["fascia"], "markers": {"w0": ["tip:+x:base/canna"], "w1": ["top:fascia"]},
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
            self.skipTest("cadlab/zampa is not here (docs/COMMANDS.md, import_cad.py --lab)")
        for dest in ("uno", "due"):
            with contextlib.redirect_stdout(io.StringIO()):
                simplify_cad.main([str(src), "--dest", str(self.dir / dest)])
        for f in ("zampa.glb", "zampa.cinematica.txt"):
            self.assertEqual((self.dir / "uno/zampa" / f).read_bytes(), (self.dir / "due/zampa" / f).read_bytes())

    def test_it_never_writes_into_a_source_or_the_game_data(self):
        src = ROOT / "data/models/cad/carro_hover"
        for dest in (src.parent, src, ROOT / "data/altro"):
            with self.assertRaises(SystemExit) as e:
                simplify_cad.main([str(src), "--dest", str(dest)])
            self.assertIn("choose another --dest", str(e.exception))


if __name__ == "__main__":
    unittest.main()
