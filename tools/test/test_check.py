"""Unit tests of the pure parts of check.py (summary, deltas, line selection, parsers, shards).
Run: python3 -I -m unittest discover -s tools/test -p 'test_*.py' (also the [Fact] CheckPyTests of the sim suite)."""
import fnmatch
import importlib.util
import os
import re
import subprocess
import tempfile
import unittest

_spec = importlib.util.spec_from_file_location("check", os.path.join(os.path.dirname(os.path.abspath(__file__)), "check.py"))
check = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(check)


class SelectTests(unittest.TestCase):
    def lines(self):
        return [check.Line("build", check.TIERS, [], None), check.Line("sim key", ("merge",), [], None),
                check.Line("soak", ("merge", "mega"), [], None), check.Line("fuzz 50", ("mega",), [], None)]

    def test_tier_filters_lines(self):
        self.assertEqual([l.name for l in check.select_lines(self.lines(), "merge")], ["build", "sim key", "soak"])

    def test_only_keeps_build_and_patterns(self):
        self.assertEqual([l.name for l in check.select_lines(self.lines(), "mega", "fu*")], ["build", "fuzz 50"])

    def test_only_unknown_name_stops(self):
        with self.assertRaises(SystemExit):
            check.select_lines(self.lines(), "merge", "fuzz 50")


class SelectByChangeTests(unittest.TestCase):
    @staticmethod
    def pick(files, why=""):
        lines = check.select_lines(check.make_lines(tempfile.gettempdir(), "main", check.read_reference()), "merge")
        keep, skipped, note = check.select_by_change(lines, files, why)
        return [ln.name for ln in lines], keep, set(skipped), note

    def checks(self, keep):
        return sorted(t.name[4:] for ln in keep if ln.name == "source checks" for t in ln.tasks)

    def test_client_only_skips_the_sim_and_bench_lines(self):
        all_, keep, skipped, _ = self.pick(["src/Rts.Client/GameApp.cs", "tests/Rts.Client.Tests/CameraZoomMathTests.cs"])
        names = [ln.name for ln in keep]
        for n in ("sim key", "net tests", "reference match", "bench hash", "soak lean", "mp save", "scenario all", "roster", "gpu tests"):
            self.assertIn(n, skipped)
        for n in ("build", "client key", "arch check", "arch review", "source checks"):
            self.assertIn(n, names)
        self.assertEqual(self.checks(keep), ["BlueprintFieldUseTests", "CheckPyTests", "ContractTests"])

    def test_client_files_of_the_gpu_projects_run_the_gpu_tests(self):
        for f in ("src/Rts.Client/Shaders/units-pass.glsl", "src/Rts.Client/Rendering/LightGrid.cs"):
            _, keep, skipped, _ = self.pick([f])
            self.assertNotIn("gpu tests", skipped)
            self.assertIn("soak lean", skipped)

    def test_the_merge_tier_holds_a_picture_check_for_whatever_can_change_the_drawing(self):
        self.assertIn("VulkanFrameTests.ThePictureComesWithoutAWindow", check.T.CLIENT_CORE)
        for f in ("src/Rts.Client/Audio/Mixer.cs", "src/Rts.Client/Shaders/units-pass.glsl", "src/Rts.Platform/Draw2D.cs",
                  "src/Rts.Gpu/GpuDevice.cs", "src/Rts.Sim/World/SimWorld.cs", "tests/Rts.Gpu.Tests/CpuDevice.cs", "data/x.json"):
            self.assertNotIn("client key", self.pick([f])[2], f)

    def test_medium_and_mega_run_every_test_project_whole(self):
        lines = check.make_lines(tempfile.gettempdir(), "main", check.read_reference())
        projects = [d for d in os.listdir(os.path.join(check.ROOT, "tests"))
                    if os.path.exists(os.path.join(check.ROOT, "tests", d, d + ".csproj"))]
        self.assertGreaterEqual(len(projects), 4)
        for tier in ("medium", "mega"):
            found = {}
            for ln in check.select_lines(lines, tier):
                for t in ln.tasks:
                    if t.cmd[:2] == ["dotnet", "test"] and ln.name != "ai seeds":
                        flt = t.cmd[t.cmd.index("--filter") + 1] if "--filter" in t.cmd else ""
                        found.setdefault(os.path.basename(t.cmd[2]), []).append(flt)
            self.assertEqual(sorted(found), sorted(projects), tier)
            for name, filters in found.items():
                if "" in filters:
                    continue
                if name == "Rts.Client.Tests":  # one suite in two halves
                    self.assertEqual(sorted(filters), ["Category!=picture", "Category=picture"], tier)
                    continue
                # shards: what the last one leaves out is exactly what the others take
                head = "Category!=soak&"
                self.assertTrue(all(f.startswith(head) for f in filters), filters)
                rest = [f for f in filters if "FullyQualifiedName!~" in f]
                self.assertEqual(len(rest), 1, filters)
                taken = {c for f in filters if f != rest[0] for c in re.findall(r"FullyQualifiedName~\.(\w+)\.", f)}
                self.assertEqual(set(re.findall(r"FullyQualifiedName!~\.(\w+)\.", rest[0])), taken, tier)

    def test_sim_change_runs_every_line(self):
        all_, keep, skipped, _ = self.pick(["src/Rts.Sim/World/SimWorld.cs"])
        self.assertEqual(([ln.name for ln in keep], skipped), (all_, set()))

    def test_data_tools_props_shared_and_unknown_paths_run_everything(self):
        for f in ("data/blueprints/units/x.json", "tools/test/check.py", "Directory.Build.props", "Rts.slnx",
                  "tests/Shared/ArchitectureDocsTests.cs", ".gitignore", "something_new/x"):
            all_, keep, skipped, note = self.pick(["docs/README.md", f])
            self.assertEqual(([ln.name for ln in keep], skipped), (all_, set()), f)
            self.assertIn(f, note)

    def test_docs_only_leaves_the_arch_lines(self):
        _, keep, skipped, _ = self.pick(["docs/WORKFLOW.md", "CLAUDE.md"])
        self.assertEqual([ln.name for ln in keep], ["arch check", "arch review"])
        self.assertIn("build", skipped)

    def test_balance_docs_run_the_test_that_reads_them(self):
        _, keep, skipped, _ = self.pick(["docs/balance/README.md"])
        self.assertEqual(self.checks(keep), ["BalanceSheetTests"])
        self.assertEqual([ln.name for ln in keep][0], "build")

    def test_mixed_change_is_the_union(self):
        _, keep, skipped, _ = self.pick(["docs/x.md", "src/Rts.Net/Lobby.cs", "src/Rts.Client/GameApp.cs"])
        for n in ("net tests", "client key", "soak lean", "reference match"):
            self.assertNotIn(n, skipped)
        self.assertEqual(skipped, {"sim key", "gpu tests"})

    def test_a_change_of_sim_tests_alone_runs_them_and_the_scans_of_tests(self):
        _, keep, skipped, _ = self.pick(["tests/Rts.Sim.Tests/AiTests.cs"])
        self.assertIn("client key", skipped)
        self.assertNotIn("sim key", skipped)
        self.assertEqual(self.checks(keep), ["ContractTests", "RaylibFilesTests"])

    def test_no_base_runs_everything(self):
        all_, keep, skipped, note = self.pick(None, "no base")
        self.assertEqual(([ln.name for ln in keep], skipped), (all_, set()))
        self.assertIn("no base", note)
        self.assertEqual(check.changed_files(None), (None, "no base"))
        self.assertIsNone(check.changed_files("no-such-branch")[0])

    def test_changed_files_sees_committed_uncommitted_and_untracked(self):
        with tempfile.TemporaryDirectory() as d:
            def git(*a):
                subprocess.run(["git", "-C", d, "-c", "user.name=t", "-c", "user.email=t@t", *a], check=True, capture_output=True)

            def write(name, text):
                open(os.path.join(d, name), "w").write(text)
            git("init", "-q", "-b", "main")
            write("a", "1")
            write("gone", "1")
            git("add", "-A")
            git("commit", "-qm", "base")
            self.assertIsNone(check.changed_files("main", d)[0])  # HEAD is the base: cannot tell
            git("switch", "-qc", "work")
            git("mv", "gone", "moved")
            git("commit", "-qm", "work")
            write("a", "2")
            write("new file", "1")
            self.assertEqual(check.changed_files("main", d)[0], ["a", "gone", "moved", "new file"])

    def test_a_skipped_line_is_shown_as_skip_and_counted(self):
        text = check.summarize("merge", [("soak", "skip", 0.0, "not affected by: client", "skip"), ("build", "pass", 1, "0", "0")],
                               {("merge", "soak"): ("pass", 100.0, "9 won")}, "head")
        lines = text.splitlines()
        self.assertIn("SKIP", lines[2])
        self.assertNotIn("PASS", lines[2])
        self.assertEqual(lines[-1], "merge: 1 pass, 0 fail, 0 n/a, 1 skipped -- OK")


class SelectionTableTests(unittest.TestCase):
    """The table of check.py against the projects and the tests of this checkout: a new reference or a new test that
    opens repository files turns this red until the table knows it."""

    PROJECTS = {"sim key": "tests/Rts.Sim.Tests", "client key": "tests/Rts.Client.Tests", "gpu tests": "tests/Rts.Gpu.Tests",
                "net tests": "tests/Rts.Net.Tests", "soak lean": "tools/Rts.Bench"}
    # test files that open sources or docs of the repository -> covered: by their own suite's parts, or a source check
    READERS = {"AbCompareTests", "FixedPumpTests", "HotkeyTableTests", "UnitLoopsTests", "UnitModelMeshTests", "UnitPassTests",
               "VectorMathTests", "DeterministicMathTests", "ArchitectureDocsTests", "AdapterTests", "PipelineTests"}

    def inputs(self, project, seen):
        """Repository paths one project is built from (ProjectReference, Compile, Import), followed."""
        folder = os.path.join(check.ROOT, project)
        csproj = [f for f in os.listdir(folder) if f.endswith(".csproj")][0]
        todo = [os.path.join(folder, csproj)]
        while todo:
            text = open(todo.pop(), encoding="utf-8-sig").read()
            for m in re.finditer(r'<(?:ProjectReference|Compile|Import|ShaderFolder|ShaderInclude)\b[^>]*?(?:Include|Project)="([^"]+)"', text):
                for one in m.group(1).split(";"):
                    rel = one.replace("\\", "/").replace("$(ShaderRoot)", "@/")
                    if rel.startswith("Shaders/"):
                        continue
                    path = os.path.join(check.ROOT, rel[2:]) if rel.startswith("@/") else os.path.normpath(os.path.join(folder, rel))
                    name = os.path.relpath(path, check.ROOT).replace(os.sep, "/")
                    if name in seen:
                        continue
                    seen.add(name)
                    if name.endswith(".csproj"):
                        self.inputs(os.path.dirname(name), seen)
                    elif name.endswith((".targets", ".props")):
                        todo.append(path)
        seen.add(project + "/x.cs")
        return seen

    def test_every_input_of_a_line_is_in_its_parts(self):
        for line, project in self.PROJECTS.items():
            need = check.LINE_PARTS.get(line, check.SIM_GAME)
            for name in self.inputs(project, set()):
                path = name.replace("*.glsl", "x.glsl").replace("*.cs", "x.cs")
                if name.endswith(".csproj"):
                    path = os.path.dirname(path) + "/x.cs"
                elif os.path.isdir(os.path.join(check.ROOT, path)):
                    path += "/x"
                part = check.part_of(path)
                self.assertTrue(part is None or part in need, f"{line}: built from {name} ({part}), not in its parts {sorted(need)}")

    def test_every_test_that_opens_repository_files_is_known(self):
        known = self.READERS | {cls for _, _, cls, _ in check.SOURCE_CHECKS}
        opens = re.compile(r'"(src|docs|tools)("|/[^"\n]*")')
        for folder, _, files in os.walk(os.path.join(check.ROOT, "tests")):
            if os.sep + "bin" in folder or os.sep + "obj" in folder:
                continue
            for f in files:
                if f.endswith(".cs") and opens.search(open(os.path.join(folder, f), encoding="utf-8").read()):
                    self.assertIn(f[:-3], known | {"CheckPyTests", "CoverageListsTests"},
                                  f"{f} opens repository files: put it in SOURCE_CHECKS or in READERS (test_check.py)")


class TierTableTests(unittest.TestCase):
    """tools/test/tiers.py against the tests and the files of this checkout: a rename turns this red, not a silent hole."""

    @staticmethod
    def names_of(project):
        """{"Class", "Class.Method"} of one test project (partial classes add up)."""
        names = set()
        tests = os.path.join(check.ROOT, "tests")
        for folder, _, files in [*os.walk(os.path.join(tests, project)), *os.walk(os.path.join(tests, "Shared"))]:
            if os.sep + "bin" in folder or os.sep + "obj" in folder:
                continue
            for f in files:
                if not f.endswith(".cs"):
                    continue
                cls = None
                attr = False
                for line in open(os.path.join(folder, f), encoding="utf-8-sig"):
                    m = re.match(r"(?:(?:public|internal|sealed|partial|static|abstract|unsafe) )*class (\w+)", line)  # not nested
                    if m:
                        cls = m.group(1)
                    attr = attr or re.search(r"\[\w*(?:Fact|Theory)\b", line) is not None
                    m = re.search(r"\b(?:void|Task)\s+(\w+)\s*\(", line)
                    if attr and m and cls:
                        names.update((cls, f"{cls}.{m.group(1)}"))
                        attr = False
        return names

    def test_every_name_of_the_tables_is_a_test(self):
        sim, client = self.names_of("Rts.Sim.Tests"), self.names_of("Rts.Client.Tests")
        for areas, core, have in ((check.T.SIM_AREAS, check.T.SIM_CORE, sim), (check.T.CLIENT_AREAS, check.T.CLIENT_CORE, client)):
            for name in list(core) + [n for _, tests in areas.values() for n in tests]:
                self.assertIn(name, have, f"tiers.py names a test that does not exist: {name}")
        for name in check.T.UP:
            self.assertIn(name, sim | client, f"tiers.py UP names a test that does not exist: {name}")

    def test_every_pattern_of_an_area_matches_a_file(self):
        files = subprocess.run(["git", "ls-files", "--cached", "--others", "--exclude-standard"], cwd=check.ROOT,
                               capture_output=True, text=True, check=True).stdout.splitlines()
        for areas in (check.T.SIM_AREAS, check.T.CLIENT_AREAS):
            for area, (patterns, _) in areas.items():
                for p in patterns:
                    self.assertTrue(fnmatch.filter(files, p), f"area {area}: no file matches {p}")

    def test_every_source_and_data_file_is_in_an_area_or_core_only(self):
        files = subprocess.run(["git", "ls-files", "--cached", "--others", "--exclude-standard", "src", "data"], cwd=check.ROOT,
                               capture_output=True, text=True, check=True).stdout.splitlines()
        T = check.T
        sim = [p for patterns, _ in T.SIM_AREAS.values() for p in patterns]
        client = [p for patterns, _ in T.CLIENT_AREAS.values() for p in patterns]
        bare = []
        for f in files:
            areas = sim if f.startswith("src/Rts.Sim/") else client if f.startswith("src/") else sim + client
            if not any(fnmatch.fnmatch(f, p) for p in areas + list(T.CORE_ONLY)):
                bare.append(f)
        self.assertEqual(bare, [], "give these an area in tiers.py, or list them in CORE_ONLY")

    def test_blueprints_and_cad_run_their_main_tests(self):
        T = check.T
        self.assertIn("BalanceSheetTests", check.key_names(T.SIM_AREAS, T.SIM_CORE, ["data/blueprints/units/x.json"], "Rts.Sim.Tests"))
        for f in ("src/Rts.Client/Rendering/Cad/CadGait.cs", "src/Rts.Sim/Combat/WeaponSystem.cs"):
            got = check.key_names(T.CLIENT_AREAS, T.CLIENT_CORE, [f], "Rts.Client.Tests")
            for name in ("CadWalkTests", "CadStageWalkTests", "CadLocomotionRigTests", "CadDriverTests", "CadLibraryTests",
                         "CadLightModelTests", "CadManifestTests", "CadAimTests"):
                self.assertIn(name, got, f)

    def test_the_merge_filters_follow_the_change_and_leave_out_what_moved_up(self):
        T = check.T
        quiet = check.key_names(T.SIM_AREAS, T.SIM_CORE, [], "Rts.Sim.Tests")
        self.assertEqual(quiet, sorted(T.SIM_CORE))
        moved = check.key_names(T.SIM_AREAS, T.SIM_CORE, ["src/Rts.Sim/Intel/Radar.cs"], "Rts.Sim.Tests")
        self.assertEqual(set(moved) - set(quiet), {"IntelTests", "StealthTests"})
        self.assertIn("AiTechTests", check.key_names(T.SIM_AREAS, T.SIM_CORE, ["tests/Rts.Sim.Tests/AiTechTests.cs"], "Rts.Sim.Tests"))
        flt = check.name_filter(["UpgradeTests"])
        self.assertIn("FullyQualifiedName!~.UpgradeTests.EveryTechBlueprintSpawnsCompleteThroughDebugSpawn", flt)
        self.assertNotIn("ReplayTests", flt)

    def test_over_budget_says_so_and_lists_the_slow_tests(self):
        limit = check.T.BUDGET["merge"]
        self.assertEqual(check.budget_note("merge", limit, [], load=0), "")
        self.assertEqual(check.budget_note("mega", 10 ** 6, [], load=0), "")
        with tempfile.TemporaryDirectory() as d:
            p = os.path.join(d, "a.trx")
            open(p, "w").write(TrxTests.TRX)
            text = check.budget_note("merge", limit + 1, [p], load=0, cores=8)
        self.assertIn("OVER BUDGET: merge", text)
        self.assertIn("B.Slow", text)
        self.assertNotIn("busy", text)
        self.assertIn("busy", check.budget_note("merge", limit + 1, [], load=20, cores=8))


class GpuTests(unittest.TestCase):
    def test_a_red_line_names_the_missing_package(self):
        task = check.Task("gpu", [])
        task.code = 1
        task.out = ("Rts.Gpu.GpuException : The Vulkan validation layer is missing: install vulkan-validationlayers.\n"
                    "Non superato! - Non superati:     2. Superati:     1. Ignorati:     0. Totale:     3. Durata: 1 s")
        status, detail, value = check.eval_gpu([task])
        self.assertEqual((status, value), ("fail", "1/3"))
        self.assertTrue(detail.startswith("install the package vulkan-validationlayers; 2 failed"), detail)


class ParseTests(unittest.TestCase):
    def test_dotnet_summary_and_failed_names(self):
        out = ("  Non superato Rts.Sim.Tests.AiTests.Foo [12 ms]\n"
               "Non superato! - Non superati:     1. Superati:   744. Ignorati:     0. Totale:   745. Durata: 3 m")
        self.assertEqual(check.parse_dotnet_test(out), (744, 1, 745, ["Rts.Sim.Tests.AiTests.Foo"]))
        self.assertIsNone(check.parse_dotnet_test("build failed"))

    def test_invariants_line(self):
        out = "invariants: 192 checks, 2 failed (overlap.ships, nan.pos); expected failures: x"
        self.assertEqual(check.parse_invariants(out), (192, 2, ["overlap.ships", "nan.pos"]))
        self.assertEqual(check.parse_invariants("invariants: 10 checks, 0 failed"), (10, 0, []))

    def test_fuzz_classes(self):
        self.assertEqual(check.classify_fuzz(0, "OK: no crash, invariant or hash failure"), "ok")
        known = "FAILED at tick 900: invariant overlap.ships x2: a; unit.layer.cell x1: b"
        self.assertEqual(check.classify_fuzz(1, known), "known:overlap.ships,unit.layer.cell")
        self.assertEqual(check.classify_fuzz(1, "FAILED at tick 9: invariant unit.nan x1: c"), "fail:invariant unit.nan")
        self.assertEqual(check.classify_fuzz(1, "FAILED at tick 9: crash NullReferenceException: x"), "fail:crash NullReferenceException")
        self.assertTrue(check.classify_fuzz(1, "FAILED at tick 9: save/load: the loaded state has another hash").startswith("fail:save/load"))
        self.assertTrue(check.classify_fuzz(134, "Unhandled exception").startswith("fail:"))

    def test_hash_and_winner(self):
        out = "WINNER: Player (Hard) after 16:01 game time\nsim tick ms: avg 1; wall 2s, hash 61AE673CA9D40932"
        self.assertEqual(check.bench_hash(out), "61AE673CA9D40932")
        self.assertEqual(check.bench_hash("total 0.9s, hash=8D1F3FF9B803937D"), "8D1F3FF9B803937D")
        self.assertEqual(check.winner_line(out), "WINNER: Player (Hard) after 16:01")


class ShardTests(unittest.TestCase):
    def test_shards_cover_every_class_once_and_balance(self):
        classes = {"A": 30, "B": 10, "C": 10, "D": 5, "E": 5, "F": 1}
        parts = check.shard_classes(classes, 3)
        self.assertEqual(sorted(c for p in parts for c in p), sorted(classes))
        self.assertEqual(parts[0], ["A"])

    def test_last_filter_is_the_complement(self):
        f = check.shard_filters({"A": 3, "B": 2, "C": 1}, 2, "Category!=slow")
        self.assertEqual(f[0], "Category!=slow&(FullyQualifiedName~.A.)")
        self.assertEqual(f[1], "Category!=slow&FullyQualifiedName!~.A.")
        self.assertEqual(check.shard_filters({"A": 1}, 1), [""])


class SummaryTests(unittest.TestCase):
    def test_last_round_trip(self):
        rows = {("merge", "soak"): ("pass", 120.0, "9 won"), ("mega", "build"): ("pass", 16.0, "0")}
        text = check.format_last(rows, "# head")
        self.assertTrue(text.splitlines()[1].startswith("merge\tsoak"))
        self.assertEqual(check.parse_last(text), rows)

    def test_deltas(self):
        self.assertEqual(check.delta(("pass", 10, "1"), None), "new")
        self.assertEqual(check.delta(("fail", 10, "1"), ("pass", 10, "1")), "pass -> fail")
        self.assertEqual(check.delta(("pass", 10, "746"), ("pass", 10, "745")), "745 -> 746")
        self.assertEqual(check.delta(("pass", 100, "1"), ("pass", 60, "1")), "+40s")
        self.assertEqual(check.delta(("pass", 62, "1"), ("pass", 60, "1")), "=")

    def test_summary_shape(self):
        res = [("build", "pass", 16, "0 errors", "0"), ("soak", "fail", 130, "x hash 1 != 4 threads", "1 bad"),
               ("scenario all", "n/a", 0, "not available", "n/a")]
        text = check.summarize("merge", res, {("merge", "build"): ("pass", 15.0, "0")}, "head")
        lines = text.splitlines()
        self.assertEqual(len(lines), 2 + len(res) + 1)
        self.assertIn("FAIL", lines[3])
        self.assertTrue(lines[-1].startswith("merge: 1 pass, 1 fail, 1 n/a -- FAILED: soak"))


class RunTests(unittest.TestCase):
    def test_prio_first_and_failed_dependency_skips(self):
        ts = [check.Task("big", ["true"], est=100), check.Task("rel", ["false"], prio=1, est=1),
              check.Task("after", ["true"], deps=("rel",))]
        with tempfile.TemporaryDirectory() as d:
            check.run_tasks(ts, 1, 8, d, quiet=True)
        big, rel, after = ts
        self.assertLess(rel.start, big.start)
        self.assertEqual((big.state, rel.state, after.state), ("pass", "fail", "skip"))


class DependencyTests(unittest.TestCase):
    def test_every_bench_task_waits_for_the_release_build(self):
        # The soak waited only for the Debug build: its first games ran the Release bench of the previous build, so
        # `soak` reported failures of code that was already fixed (E4, fog.mirror).
        lines = check.make_lines(tempfile.gettempdir(), None, check.read_reference())
        tasks = {t.name: t for line in lines for t in line.tasks}

        def waits(name):
            return name == "build-rel" or any(waits(d) for d in tasks[name].deps)
        bench = [n for n, t in tasks.items() if t.cmd[:2] == check.BENCH]
        self.assertGreater(len(bench), len(check.SOAK))
        self.assertEqual([n for n in bench if not waits(n)], [])


class EvalTests(unittest.TestCase):
    @staticmethod
    def task(name, code, out):
        t = check.Task(name, [])
        t.code, t.out = code, out
        return t

    def test_review_names_the_areas_without_docs(self):
        out = "arch review: code changed without its architecture docs.\n  tools          1 file(s)  NOTHING\n"
        st, detail, _ = check.eval_review([self.task("arch-review", 1, out)])
        self.assertEqual(st, "fail")
        self.assertIn("tools", detail)

    def test_soak_known_invariant_passes_unknown_and_hash_split_fail(self):
        ok = "WINNER: Player (Hard) after 12:00\ninvariants: 300 checks, 5 failed (overlap.ships)\nhash=0123456789ABCDEF\n"
        ts = [self.task("soak:a:1", 0, ok), self.task("soak:a:4", 0, ok)]
        st, detail, _ = check.eval_soak(ts, os.path.dirname(os.path.abspath(__file__)))
        self.assertEqual(st, "pass", detail)
        self.assertIn("known overlap.ships", detail)
        bad = ok.replace("overlap.ships", "unit.hp.range").replace("0123", "FFFF")
        st, detail, _ = check.eval_soak([self.task("soak:a:1", 0, ok), self.task("soak:a:4", 0, bad)], "/nonexistent-dir")
        self.assertEqual(st, "fail")
        self.assertIn("unit.hp.range", detail)

    def test_ai_seeds_lists_each_check_once_and_fails_with_the_tests(self):
        # (A7) the console logger can print a test's output twice: every "SEEDS" check is listed once
        line = "SEEDS combat by minute 8 (games): 7/8 (need >= 5)\n"
        ok = line + line + "SEEDS tech2 by minute 22 (armies): 12/16 (need >= 8)\n" + \
            "Superato! - Non superati:     0. Superati:     3. Ignorati:     0. Totale:     3. Durata: 3 m"
        st, detail, value = check.eval_seeds([self.task("ai-seeds", 0, ok)])
        self.assertEqual((st, value), ("pass", "3"))
        self.assertEqual(detail, "3 passed: combat 7/8, tech2 12/16")
        bad = "  Non superato Rts.Sim.Tests.AiSeedMatrixTests.AiReachesCombatOverSeeds [1 m]\n" + \
            ok.replace("Superato! - Non superati:     0. Superati:     3", "Non superato! - Non superati:     1. Superati:     2")
        st, detail, _ = check.eval_seeds([self.task("ai-seeds", 1, bad)])
        self.assertEqual(st, "fail")
        self.assertIn("AiReachesCombatOverSeeds", detail)



class TrxTests(unittest.TestCase):
    TRX = ('<?xml version="1.0" encoding="utf-8"?><TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">'
           '<Results><UnitTestResult testName="Rts.Sim.Tests.A.Fast" duration="00:00:00.1250000" outcome="Passed" />'
           '<UnitTestResult testName="Rts.Sim.Tests.B.Slow(threads: 4)" duration="00:01:02.5000000" outcome="Passed" />'
           '<UnitTestResult testName="Rts.Sim.Tests.C.Mid" duration="00:00:03.0000000" outcome="Failed" /></Results></TestRun>')

    def test_parse_trx_reads_names_and_seconds(self):
        rows = check.parse_trx(self.TRX)
        self.assertEqual([r[0] for r in rows], ["Rts.Sim.Tests.A.Fast", "Rts.Sim.Tests.B.Slow(threads: 4)", "Rts.Sim.Tests.C.Mid"])
        self.assertAlmostEqual(rows[1][1], 62.5)
        self.assertAlmostEqual(rows[0][1], 0.125)

    def test_duration_report_lists_the_slowest_first_and_skips_missing_files(self):
        with tempfile.TemporaryDirectory() as d:
            p = os.path.join(d, "sim0.trx")
            open(p, "w").write(self.TRX)
            text = check.duration_report([p, os.path.join(d, "missing.trx")], top=2)
            self.assertEqual(check.duration_report([os.path.join(d, "missing.trx")]), "")
        lines = text.split("\n")
        self.assertIn("3 tests, 66 s", lines[0])
        self.assertEqual(len(lines), 3)
        self.assertIn("B.Slow(threads: 4)", lines[1])
        self.assertIn("C.Mid", lines[2])

    def test_measured_class_seconds_become_shard_weights(self):
        with tempfile.TemporaryDirectory() as d:
            p = os.path.join(d, "sim0.trx")
            open(p, "w").write(self.TRX)
            self.assertEqual(check.class_seconds([p]), {"A": 0.12, "B": 62.5, "C": 3.0})
        src = check.sim_test_classes()
        w = check.sim_test_classes({"ReplayTests": 100.0})
        self.assertEqual(w["ReplayTests"], 1000)
        self.assertEqual(w["TestWorldTests"], src["TestWorldTests"])

class ReceiptHookTests(unittest.TestCase):
    """The real hooks of tools/git-hooks in a throwaway repository (arch.py replaced by a stub)."""

    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self.tmp.cleanup)
        self.root = os.path.join(self.tmp.name, "repo")
        here = os.path.dirname(os.path.abspath(__file__))
        tools = os.path.dirname(here)
        for src, dst in [(os.path.join(here, f), f"tools/test/{f}") for f in ("check.py", "receipt.py", "tiers.py")] + \
                [(os.path.join(tools, "git-hooks", f), f"tools/git-hooks/{f}") for f in ("commit-msg", "pre-push", "post-merge")]:
            self.put(dst, open(src, encoding="utf-8").read())
            os.chmod(os.path.join(self.root, dst), 0o755)
        self.put("tools/arch/arch.py", "")
        self.put(".gitignore", "__pycache__/\n")
        self.env = {k: v for k, v in os.environ.items() if not k.startswith("GIT_")}
        self.env.update(GIT_CONFIG_GLOBAL=os.devnull, GIT_CONFIG_NOSYSTEM="1", GIT_AUTHOR_NAME="t", GIT_AUTHOR_EMAIL="t@t",
                        GIT_COMMITTER_NAME="t", GIT_COMMITTER_EMAIL="t@t")
        self.git("init", "-q", "-b", "main")
        self.put("src/a.cs", "1")
        self.commit("start")
        self.git("config", "core.hooksPath", "tools/git-hooks")
        spec = importlib.util.spec_from_file_location("receipt", os.path.join(here, "receipt.py"))
        self.receipt = importlib.util.module_from_spec(spec)
        spec.loader.exec_module(self.receipt)

    def put(self, path, text):
        full = os.path.join(self.root, path)
        os.makedirs(os.path.dirname(full), exist_ok=True)
        open(full, "w", encoding="utf-8").write(text)

    def git(self, *args, ok=True):
        r = subprocess.run(["git"] + list(args), cwd=self.root, capture_output=True, text=True, env=self.env)
        if ok:
            self.assertEqual(r.returncode, 0, r.stderr)
        return r

    def commit(self, message):
        self.git("add", "-A")
        self.git("commit", "-q", "-m", message)

    def head(self):
        return self.git("rev-parse", "HEAD").stdout.strip()

    def branch(self, path, text, name="b"):
        self.git("checkout", "-q", "-b", name)
        self.put(path, text)
        self.commit("work")
        self.git("checkout", "-q", "main")

    def gate(self, full=False, failed=False, fork="main", tier="merge"):
        before = self.receipt.work_tree(self.root)
        base = self.git("merge-base", fork, "HEAD").stdout.strip()
        return self.receipt.after_run(self.root, before, failed, full or tier != "merge", base, tier=tier)

    def merged(self, n):
        """n gated branches merged into main."""
        for i in range(n):
            self.branch(f"src/m{i}.cs", "1", name=f"m{i}")
            self.git("checkout", "-q", f"m{i}")
            self.gate()
            self.git("checkout", "-q", "main")
            self.git("merge", "-q", "--no-ff", "-m", f"merge {i}", f"m{i}")

    def test_after_six_merges_without_a_medium_the_next_is_refused(self):
        every = check.T.MEDIUM_EVERY
        self.assertEqual(every, 6)
        self.merged(every - 1)
        self.assertEqual(self.receipt.merges_since_medium(self.root), every - 1)
        self.assertNotIn("run `check.py medium`", self.receipt.medium_note(self.root))
        self.branch("docs/z.md", "z", name="d")  # a docs merge is not counted
        self.git("merge", "-q", "--no-ff", "-m", "docs", "d")
        self.merged_one("m-six")
        self.assertEqual(self.receipt.merges_since_medium(self.root), every)
        self.assertIn("run `check.py medium`", self.receipt.medium_note(self.root))
        self.green_branch()
        before = self.head()
        r = self.merge()
        self.assertNotEqual(r.returncode, 0)
        self.assertIn("medium", r.stderr)
        self.assertEqual(self.head(), before)
        self.git("merge", "--abort")
        self.gate(tier="medium")  # on main
        self.assertEqual(self.receipt.merges_since_medium(self.root), 0)
        self.assertEqual(self.merge().returncode, 0)
        self.assertEqual(self.receipt.merges_since_medium(self.root), 1)

    def test_the_seventh_merge_passes_when_it_is_gated_with_medium_itself(self):
        self.merged(check.T.MEDIUM_EVERY)
        self.branch("src/a.cs", "2")
        self.git("merge", "--no-ff", "--no-commit", "b")
        self.gate(tier="medium")
        self.git("commit", "-q", "-m", "merge")

    def merged_one(self, name):
        self.branch(f"src/{name}.cs", "1", name=name)
        self.git("checkout", "-q", name)
        self.gate()
        self.git("checkout", "-q", "main")
        self.git("merge", "-q", "--no-ff", "-m", "merge", name)

    def merge(self, *more):
        return self.git("merge", "--no-ff", "-m", "WIP merge", "b", *more, ok=False)

    def green_branch(self, **kw):
        self.branch("src/a.cs", "2")
        self.git("checkout", "-q", "b")
        said = self.gate(**kw)
        self.git("checkout", "-q", "main")
        return said

    def test_a_medium_beside_an_untracked_file_still_counts(self):
        self.merged(3)
        self.put("src/other_session.cs", "1")
        self.gate(full=True, tier="medium")
        self.assertEqual(self.receipt.merges_since_medium(self.root), 0)
        self.put("src/other_session.cs", "2")  # committed with another content: not the tested tree
        self.commit("theirs")
        self.assertFalse(self.receipt.has_medium(self.root, self.git("rev-parse", "HEAD^{tree}").stdout.strip(),
                                                 self.receipt.read_all(self.root)))

    def test_merge_without_receipt_is_refused_and_a_wip_message_does_not_help(self):
        self.branch("src/a.cs", "2")
        before = self.head()
        r = self.merge()
        self.assertNotEqual(r.returncode, 0)
        self.assertIn("receipt gate", r.stderr)
        self.assertEqual(self.head(), before)

    def test_a_branch_gated_in_its_tree_merges(self):
        self.assertIn("is green", self.green_branch())
        self.assertEqual(self.merge().returncode, 0)

    def test_red_run_gives_no_receipt_and_takes_an_old_one_away(self):
        self.green_branch()
        self.git("checkout", "-q", "b")
        self.assertIn("red", self.gate(failed=True))
        self.git("checkout", "-q", "main")
        self.assertNotEqual(self.merge().returncode, 0)

    def test_receipt_of_the_branch_is_not_enough_when_main_moved_in_code(self):
        self.green_branch()
        self.put("src/other.cs", "x")
        self.commit("direct")
        self.assertNotEqual(self.merge().returncode, 0)

    def test_docs_added_after_the_gate_and_a_docs_only_merge_pass(self):
        self.green_branch()
        self.git("merge", "--no-ff", "--no-commit", "b")
        self.put("docs/x.md", "later")
        self.git("add", "-A")
        self.git("commit", "-q", "-m", "merge")
        self.branch("docs/y.md", "y", name="d")
        self.git("merge", "-q", "--no-ff", "-m", "docs", "d")

    def test_gate_in_main_before_the_merge_is_committed(self):
        self.branch("src/a.cs", "2")
        self.git("merge", "--no-ff", "--no-commit", "b")
        files, why = check.changed_files("main", self.root)
        self.assertEqual(files, ["src/a.cs"], why)
        self.assertIn("is green", self.gate())
        self.git("commit", "-q", "-m", "merge")

    def test_selection_from_a_commit_outside_main_does_not_count(self):
        self.branch("src/a.cs", "2")
        self.git("checkout", "-q", "b")
        self.put("src/a.cs", "3")
        self.commit("more")
        self.gate(fork="HEAD~1")
        self.git("checkout", "-q", "main")
        self.assertNotEqual(self.merge().returncode, 0)

    def test_a_tree_changed_during_the_run_gets_no_receipt(self):
        before = self.receipt.work_tree(self.root)
        self.put("src/a.cs", "changed meanwhile")
        self.assertIn("changed during the run", self.receipt.after_run(self.root, before, False, True, None))
        self.assertEqual(self.receipt.read_all(self.root), {})

    def test_push_to_main_needs_a_mega_receipt_other_branches_do_not(self):
        remote = os.path.join(self.tmp.name, "remote.git")
        self.git("init", "-q", "--bare", "-b", "main", remote)
        self.git("remote", "add", "origin", remote)
        self.assertNotEqual(self.git("push", "-q", "origin", "main", ok=False).returncode, 0)
        self.git("push", "-q", "origin", "main:side")
        self.gate(full=False)
        self.assertNotEqual(self.git("push", "-q", "origin", "main", ok=False).returncode, 0)
        self.gate(tier="medium")
        self.assertNotEqual(self.git("push", "-q", "origin", "main", ok=False).returncode, 0)
        self.gate(tier="mega")
        self.gate(tier="merge")  # a later smaller run takes nothing away
        self.git("push", "-q", "origin", "main")
        self.put("docs/x.md", "x")
        self.commit("docs only")
        self.git("push", "-q", "origin", "main")

    def test_fast_forward_of_main_warns(self):
        self.branch("src/a.cs", "2")
        r = self.git("merge", "b")
        self.assertIn("WARNING", r.stderr + r.stdout)

    def test_merging_main_into_a_branch_is_free(self):
        self.branch("src/a.cs", "2")
        self.put("src/other.cs", "x")
        self.commit("direct")
        self.git("checkout", "-q", "b")
        self.git("merge", "-q", "--no-ff", "-m", "sync", "main")


if __name__ == "__main__":
    unittest.main()
