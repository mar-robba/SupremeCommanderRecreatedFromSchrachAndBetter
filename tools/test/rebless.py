#!/usr/bin/env python3
"""(A6) Rebless the golden replay corpus (docs/architecture/tools.md "Replay corpus", DEV_GUIDE "Tests").

  python3 -I tools/test/rebless.py [--check] [--only NAME[,NAME]] [--no-build]

The corpus (tests/Rts.Sim.Tests/Fixtures/replays: corpus.txt lists the entries, NAME.corpus = the command log,
NAME.facts.txt = the blessed facts) is re-simulated with this build: one row per entry (moved yes / no / REBLESS,
game seconds, KB, re-sim ms), then for each moved entry the systems whose sub-hash moved and the named facts
old -> new. Without --check every entry is then recorded again from its scenario and its files rewritten (only the
bytes that change), and `git status` lists the rewritten files: commit them with the change that moved them and name
the moved entries in the module report (ROADMAP2 section 8 rule 2).
--check: report only, exit 1 if any entry moved or needs a rebless.
"""
import argparse
import os
import subprocess
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
CORPUS = os.path.join("tests", "Rts.Sim.Tests", "Fixtures", "replays")
BENCH = ["dotnet", os.path.join("tools", "Rts.Bench", "bin", "Release", "net10.0", "Rts.Bench.dll")]


def main(argv=None):
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--check", action="store_true", help="report only; exit 1 if anything moved")
    ap.add_argument("--only", default="all", help="comma list of entry names (default all)")
    ap.add_argument("--no-build", action="store_true", help="use the Release bench as built")
    a = ap.parse_args(argv)
    os.chdir(ROOT)
    if not a.no_build:
        b = subprocess.run(["bash", os.path.join("tools", "agents", "dn.sh"), "build", "-c", "Release",
                            os.path.join("tools", "Rts.Bench")], capture_output=True, text=True)
        if b.returncode != 0:
            print("\n".join(l for l in (b.stdout + b.stderr).splitlines() if " error " in l)[-4000:] or b.stdout[-4000:])
            print("REBLESS: the Release bench does not build")
            return 2
    mode = "check" if a.check else "record"
    r = subprocess.run(BENCH + ["corpus", mode, a.only, "--dir", CORPUS], text=True)
    if not a.check and r.returncode == 0:
        st = subprocess.run(["git", "status", "--short", "--", CORPUS], capture_output=True, text=True).stdout.strip()
        print("rewritten files:" if st else "no file changed")
        if st:
            print(st)
    return r.returncode


if __name__ == "__main__":
    sys.exit(main())
