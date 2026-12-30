"""Tests of the sheet of merge and gate times (sheet.py), with the real hooks in a throwaway repository."""
import contextlib
import importlib.util
import io
import os
import shutil
import subprocess
import tempfile
import time
import unittest

HERE = os.path.dirname(os.path.abspath(__file__))


def load(name):
    spec = importlib.util.spec_from_file_location(name, os.path.join(HERE, name + ".py"))
    mod = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(mod)
    return mod


S = load("sheet")
C = load("check")


class SheetHookTests(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.root = self.tmp.name
        self.saved = {k: os.environ.pop(k) for k in ("GIT_DIR", "GIT_WORK_TREE", "GIT_INDEX_FILE") if k in os.environ}
        self.git("init", "-q", "-b", "main")
        self.git("config", "user.email", "t@example.invalid")
        self.git("config", "user.name", "t")
        for name in ("sheet.py", "receipt.py", "check.py", "tiers.py"):
            self.copy(os.path.join(HERE, name), "tools/test/" + name)
        for name in ("post-merge", "post-commit"):
            self.copy(os.path.join(HERE, "..", "git-hooks", name), ".git/hooks/" + name)
        self.write(".gitignore", "__pycache__/\n")
        self.commit("start")

    def tearDown(self):
        os.environ.update(self.saved)
        self.tmp.cleanup()

    def copy(self, source, to):
        os.makedirs(os.path.dirname(os.path.join(self.root, to)), exist_ok=True)
        shutil.copy(source, os.path.join(self.root, to))
        os.chmod(os.path.join(self.root, to), 0o755)

    def write(self, path, text):
        os.makedirs(os.path.dirname(os.path.join(self.root, path)) or ".", exist_ok=True)
        with open(os.path.join(self.root, path), "w") as f:
            f.write(text)

    def git(self, *args):
        r = subprocess.run(["git"] + list(args), cwd=self.root, capture_output=True, text=True)
        self.assertEqual(r.returncode, 0, r.stderr)
        return r.stdout.strip()

    def commit(self, message):
        self.git("add", "-A")
        self.git("commit", "-q", "-m", message)

    def branch(self, name, path="src/a.cs"):
        self.git("checkout", "-q", "-b", name)
        self.write(path, name)
        self.commit(name)
        self.git("checkout", "-q", "main")

    def gate(self, run_id, tier, wall, tree, branch="side", load=(1.0, 5.0), started=None):
        S.note_run(self.root, S.run_record(run_id, tier, wall, True, tree, branch, load, 16,
                                           [("a", 3), ("b", 90), ("c", 7), ("d", 1)], [("X.Y", 12)],
                                           int(started or time.time() - 60)))

    def rows(self):
        return S.read_sheet(self.root)

    def assert_clean(self):
        self.assertEqual(self.git("status", "--porcelain"), "")

    def test_a_merge_adds_one_row_with_the_run_that_covered_it(self):
        self.branch("owner/x")
        self.gate("merge-20261229-100000", "merge", 300, self.git("rev-parse", "owner/x^{tree}"))
        self.git("merge", "-q", "--no-ff", "-m", "Merge owner/x: x", "owner/x")
        row = self.rows()[0]
        self.assertEqual((row["tipo"], row["ramo"], row["livello"], row["durata"], row["limite"], row["entro"], row["carico"]),
                         ("merge", "owner/x", "merge", "5:00", "4:00", "OLTRE", "1.0>5.0/16"))
        self.assertEqual(row["righe_lente"], "b 90s, c 7s, a 3s")
        self.assertEqual(row["commit"], self.git("rev-parse", "--short", "HEAD~1"))
        self.assert_clean()
        self.assertEqual(self.git("show", "--name-only", "--format=", "HEAD"), S.SHEET)
        self.assertEqual(S.flush(self.root), 0)

    def test_the_next_branch_merges_beside_the_sheet_without_a_conflict(self):
        self.branch("owner/x")
        self.branch("owner/y", "src/b.cs")
        self.git("merge", "-q", "--no-ff", "-m", "Merge owner/x: x", "owner/x")
        self.git("merge", "-q", "--no-ff", "-m", "Merge owner/y: y", "owner/y")
        self.assertEqual([r["ramo"] for r in self.rows()], ["owner/x", "owner/y"])
        self.assertIn("nessun giro registrato", self.rows()[0]["note"])
        self.assert_clean()

    def test_a_merge_committed_by_hand_with_an_owner_order(self):
        self.branch("owner/x")
        self.git("merge", "-q", "--no-ff", "--no-commit", "owner/x")
        self.assertEqual(S.flush(self.root), 0)  # nothing to add, and nothing committed under a merge
        S.R.owner_order(self.root, "merge it; net is red")
        self.git("commit", "-q", "-m", "Merge owner/x: x")
        self.assertIn("ORDINE DEL PROPRIETARIO: merge it; net is red", self.rows()[0]["note"])
        self.assert_clean()

    def test_a_medium_on_main_has_its_own_row_and_is_the_latest_of_its_tier(self):
        self.gate("medium-20261229-110000", "medium", 700, self.git("rev-parse", "HEAD^{tree}"), "main", (30.0, 40.0))
        self.gate("merge-20261229-120000", "merge", 80, "", "side")  # not on main: no row of its own
        self.assertEqual(S.flush(self.root), 1)
        self.assertEqual(self.rows()[0]["tipo"], "giro")
        text = "\n".join(S.latest_lines(self.rows()))
        self.assertIn("medium: 11:40 (limite 15:00, dentro)  del 2026-12-29 11:00  carico 30.0>40.0/16 MACCHINA CARICA", text)
        self.assertIn("mega: nessun tempo registrato", text)
        self.assert_clean()

    def test_staged_work_of_somebody_else_stays_staged(self):
        self.write("src/other.cs", "x")
        self.git("add", "src/other.cs")
        self.gate("medium-20261229-110000", "medium", 700, "", "main")
        S.flush(self.root)
        self.assertEqual(self.git("status", "--porcelain"), "A  src/other.cs")

    def test_head_parent_means_the_merge_under_all_the_sheet_commits(self):
        self.branch("owner/x")
        self.git("merge", "-q", "--no-ff", "-m", "Merge owner/x: x", "owner/x")  # the merge's own sheet commit
        self.gate("medium-20261229-110000", "medium", 700, "", "main")
        self.assertEqual(S.flush(self.root), 1)  # and a second one on top
        self.assertEqual(self.git("log", "-2", "--format=%s").count(S.SUBJECT), 2)
        files, why = C.changed_files("HEAD^1", self.root)
        self.assertIn("src/a.cs", files or [], why)

    def test_a_longer_short_hash_gives_no_second_row(self):
        self.branch("owner/x")
        self.git("merge", "-q", "--no-ff", "-m", "Merge owner/x: x", "owner/x")
        self.git("config", "core.abbrev", "12")
        self.assertEqual(S.flush(self.root), 0)
        self.assertEqual(len(self.rows()), 1)

    def test_a_docs_merge_takes_nothing_from_the_merge_before_it(self):
        self.branch("owner/x")
        self.branch("owner/d", "docs/n.md")
        self.git("merge", "-q", "--no-ff", "--no-commit", "owner/x")
        S.R.owner_order(self.root, "merge it; net is red")
        self.gate("merge-20261229-100000", "merge", 300, self.git("write-tree"))
        self.git("commit", "-q", "-m", "Merge owner/x: x")
        self.git("merge", "-q", "--no-ff", "-m", "Merge owner/d: d", "owner/d")
        first, docs = self.rows()
        self.assertIn("ORDINE DEL PROPRIETARIO", first["note"])
        self.assertEqual(first["durata"], "5:00")
        self.assertEqual((docs["note"], docs["livello"], docs["durata"], docs["giro"]), ("solo documenti", "", "", ""))

    def test_a_locked_index_moves_nothing_and_leaves_nothing_staged(self):
        self.gate("medium-20261229-110000", "medium", 700, "", "main")
        head = self.git("rev-parse", "HEAD")
        lock = os.path.join(self.root, ".git", "index.lock")
        self.write(".git/index.lock", "")
        self.assertEqual(S.flush(self.root), 0)
        self.assertEqual(self.git("rev-parse", "HEAD"), head)
        self.assertTrue(os.path.exists(lock))  # somebody else's lock is not ours to remove
        os.remove(lock)
        self.assert_clean()
        self.assertEqual(S.flush(self.root), 1)
        self.assert_clean()


class SheetGuardTests(unittest.TestCase):
    def test_a_failing_sheet_does_not_change_the_result_of_a_green_run(self):
        class Receipt:
            work_tree = staticmethod(lambda root: "t")
            after_run = staticmethod(lambda *a: "receipt: test")
            medium_note = staticmethod(lambda root: "")

        def broken(name):
            raise RuntimeError("broken sheet")

        fakes = {"load_receipt": lambda: Receipt, "_load": broken, "make_lines": lambda *a: [],
                 "run_tasks": lambda *a: None}
        saved = {k: getattr(C, k) for k in fakes}
        err = io.StringIO()
        try:
            for k, v in fakes.items():
                setattr(C, k, v)
            with tempfile.TemporaryDirectory() as tmp, contextlib.redirect_stdout(io.StringIO()), \
                    contextlib.redirect_stderr(err):
                self.assertEqual(C.main(["merge", "--all", "--log", tmp]), 0)
        finally:
            for k, v in saved.items():
                setattr(C, k, v)
        self.assertIn("broken sheet", err.getvalue())


class SummaryBackfillTests(unittest.TestCase):
    def test_an_old_summary_gives_what_it_holds_and_leaves_the_rest_empty(self):
        text = ("check.py merge  2026-12-29 23:02  HEAD abc123  jobs 6  logs x\n"
                "net tests        PASS     3:49  51 passed                  =\n"
                "merge: 9 pass, 0 fail, 0 n/a -- OK\nwall 5:12\n"
                "OVER BUDGET: merge took 5:12. The machine is busy (load 53 on 16 cores)\n")
        r = S.parse_summary("merge-20261229-230256", text, False)
        self.assertEqual((r["wall"], r["ok"], r["lines"], r["load"], r["tree"]), (312, True, [["net tests", 229]], [None, 53.0], ""))
        self.assertEqual(S.run_cells([r])["carico"], "?>53.0/16")
        self.assertIsNone(S.parse_summary("merge-20261229-230256", "half a summary", False))


class TimesNoteTests(unittest.TestCase):
    def test_the_summary_says_time_limit_and_load(self):
        self.assertEqual(C.times_note("merge", 312, 2.0, 53.0, 16), "wall 5:12  (limit 4:00: OVER)  load 2.0 -> 53.0 on 16 cores")
        self.assertEqual(C.times_note("mega", 60, None, None, 16), "wall 1:00  (no limit)")


if __name__ == "__main__":
    unittest.main()
