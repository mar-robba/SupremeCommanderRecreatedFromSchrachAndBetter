"""Test tiers (Roadmap 2 A4): one command per tier, a 20-30 line summary, exit 1 when a line fails.

  python3 -I tools/test/check.py <fast|merge|nightly> [--base main] [--all] [--jobs N] [--only LINE[,LINE]] [--record]
                                 [--list] [--no-build] [--keep] [--log DIR] [--summary-file FILE]

merge selects by what changed against --base (committed, uncommitted, untracked): a line is skipped only when the changed
files cannot affect it (PATH_PARTS, LINE_PARTS below); skipped lines are printed as SKIP. --all runs everything;
so does nightly. In main after `git merge --no-ff`: --base HEAD^1.

fast (~1 min): build, the sim tests not marked slow, the client suite, the GPU tests, the reference match.
merge (~3-4 min): full suites, the soak (16 AI matches x 1 and 4 threads, invariants, coverage), two replays, mp save,
  scenario all (A2), coverage gate, architecture check (+ review against --base), bench hash, reference match.
nightly (~12 min, the merge lines + ~8 min): the 96-game NvN matrix, fuzz 50 seeds, mp rejoin / late / obs, net suite x5 (flaky
  detector), duelmatrix, map pack regenerated and compared, the AI checks over seeds (A7, AiSeedMatrixTests), A5 perf,
  shot thumbs (A6: the V13 shot list with --compare against tests/Rts.Client.Tests/Fixtures/shots; needs a display).
Receipt: a green merge / nightly run (not with --only or --no-build) notes the tree it tested; the git hooks ask for it
before a merge into main and a push (tools/test/receipt.py).
Deltas: against the tier's rows of docs/test-runs/last.txt, which --record rewrites. Reference values (hashes, the
reference winner): tools/test/reference.txt. Logs of every task: <log dir> (default .claude/test-runs/<tier>-<time>/).
Docs: DEV_GUIDE "Tests" and "Tools", docs/architecture/tools.md "Test tiers".
"""
import fnmatch
import importlib.util
import json
import glob
import os
import re
import shutil
import subprocess
import sys
import tempfile
import time

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
BENCH = ["dotnet", os.path.join("tools", "Rts.Bench", "bin", "Release", "net10.0", "Rts.Bench.dll")]
LAST = os.path.join(ROOT, "docs", "test-runs", "last.txt")
DURATIONS = os.path.join(ROOT, ".claude", "test-runs", "sim-durations.json")  # (A7) local (not in git): shard weights
REFERENCE = os.path.join(HERE, "reference.txt")
# Invariant kinds filed as known bugs (docs/architecture/testing.md "Known issues"): counted, never a failure.
KNOWN_INVARIANTS = ("overlap.ships", "unit.layer.cell")
TIERS = ("fast", "merge", "nightly")


# ---------------------------------------------------------------- pure parts (tests: tools/test/test_check.py)

class Task:
    """One process. deps = task names that must pass first; group = tasks of one group never run together;
    weight = cores it keeps busy; est = expected seconds (the longest start first); prio = starts before any task of a
    lower prio (the Release build that every bench line waits for)."""

    def __init__(self, name, cmd, deps=(), group=None, weight=1, est=10, timeout=1800, env=None, outfile=None, prio=0):
        self.name, self.cmd, self.deps, self.group, self.prio = name, cmd, tuple(deps), group, prio
        self.weight, self.est, self.timeout, self.env, self.outfile = weight, est, timeout, env, outfile
        self.code, self.out, self.wall, self.state = None, "", 0.0, "wait"


class Line:
    """One summary row: its tasks and evaluate(outputs) -> (status, detail, value). status: pass / fail / n/a.
    value = the number compared with the last run (a count or a hash)."""

    def __init__(self, name, tiers, tasks, evaluate):
        self.name, self.tiers, self.tasks, self.evaluate = name, tiers, tasks, evaluate


def select_lines(lines, tier, only=None):
    """The lines of a tier; only = comma-separated names or fnmatch patterns (unknown names raise)."""
    sel = [ln for ln in lines if tier in ln.tiers]
    if not only:
        return sel
    pats = [p.strip() for p in only.split(",") if p.strip()]
    for p in pats:
        if not any(fnmatch.fnmatch(ln.name, p) for ln in sel):
            raise SystemExit(f"--only: no line '{p}' in tier {tier}; lines: {', '.join(ln.name for ln in sel)}")
    return [ln for ln in sel if ln.name == "build" or any(fnmatch.fnmatch(ln.name, p) for p in pats)]


def parse_dotnet_test(out):
    """(passed, failed, total, failed test names) from the Italian vstest summary; None when there is none."""
    m = re.search(r"Non superati:\s+(\d+)\. Superati:\s+(\d+)\..*?Totale:\s+(\d+)", out)
    if not m:
        return None
    names = re.findall(r"^\s+Non superato ([\w.]+)", out, re.M)
    return int(m.group(2)), int(m.group(1)), int(m.group(3)), sorted(set(names))


def parse_invariants(out):
    """(checks, failed checks, failed names) of the bench 'invariants:' summary line; None when absent."""
    m = re.search(r"^invariants: (\d+) checks, (\d+) failed(?: \(([^)]*)\))?", out, re.M)
    if not m:
        return None
    names = [n.strip() for n in (m.group(3) or "").split(",") if n.strip()]
    return int(m.group(1)), int(m.group(2)), names


def known_kind(name, known=KNOWN_INVARIANTS):
    return any(name == k or name.startswith(k + ".") for k in known)


def classify_fuzz(code, out, known=KNOWN_INVARIANTS):
    """One fuzz run: 'ok', 'known:<kind>' (an invariant of the known list), or 'fail:<reason>'."""
    if code == 0 and "OK: no crash" in out:
        return "ok"
    m = re.search(r"^FAILED at tick (\d+): (.*)$", out, re.M)
    if not m:
        return "fail:exit %s, no FAILED line" % code
    reason = m.group(2)
    inv = re.match(r"invariant (.*)", reason)
    if inv:
        kinds = [p.strip().split(" ")[0] for p in inv.group(1).split(";")]
        bad = [k for k in kinds if not known_kind(k, known)]
        return "fail:invariant " + ",".join(bad) if bad else "known:" + ",".join(sorted(set(kinds)))
    return "fail:" + reason.split(":")[0][:60]


def bench_hash(out):
    m = re.findall(r"hash[ =]([0-9A-F]{16})", out)
    return m[-1] if m else None


def winner_line(out):
    m = re.search(r"^(WINNER: .*? after \d+:\d+|NO WINNER after \d+:\d+)", out, re.M)
    return m.group(1) if m else None


def shard_classes(classes, n):
    """Greedy (longest first) split of {class: weight} into n lists of class names, deterministic."""
    bins = [[0, i, []] for i in range(n)]
    for c, w in sorted(classes.items(), key=lambda kv: (-kv[1], kv[0])):
        b = min(bins, key=lambda x: (x[0], x[1]))
        b[0] += w
        b[2].append(c)
    return [sorted(b[2]) for b in bins]


def shard_filters(classes, n, base=None):
    """n vstest filters that split the suite by class; the last one is the complement of the others, so a class
    the source scan missed still runs. base = a filter every shard also needs (e.g. Category!=slow)."""
    parts = shard_classes(classes, n)
    pre = f"{base}&" if base else ""
    out = [pre + "(" + "|".join(f"FullyQualifiedName~.{c}." for c in p) + ")" for p in parts[:-1] if p]
    others = [c for p in parts[:-1] for c in p]
    rest = "&".join(f"FullyQualifiedName!~.{c}." for c in others)
    out.append(pre + rest if rest else (base or ""))
    return out


def parse_last(text):
    """{(tier, line): (status, wall, value)} from docs/test-runs/last.txt (tab-separated, # comments)."""
    rows = {}
    for raw in text.splitlines():
        if not raw.strip() or raw.startswith("#"):
            continue
        f = raw.split("\t")
        if len(f) >= 5:
            rows[(f[0], f[1])] = (f[2], float(f[3]), f[4])
    return rows


def format_last(rows, header):
    lines = [header]
    for (tier, line), (st, wall, val) in sorted(rows.items(), key=lambda kv: (TIERS.index(kv[0][0]) if kv[0][0] in TIERS else 9, kv[0][1])):
        lines.append(f"{tier}\t{line}\t{st}\t{wall:.0f}\t{val}")
    return "\n".join(lines) + "\n"


def delta(now, last):
    """The 'vs last' cell: status change first, then the value change, then the wall time change."""
    st, wall, val = now
    if last is None:
        return "new"
    lst, lwall, lval = last
    if st != lst:
        return f"{lst} -> {st}"
    if val != lval:
        return f"{lval} -> {val}"[:40]
    d = wall - lwall
    return f"{d:+.0f}s" if abs(d) >= max(5, 0.2 * lwall) else "="


def fmt_wall(s):
    return f"{int(s) // 60}:{int(s) % 60:02d}"


def summarize(tier, results, last, head):
    """results = [(name, status, wall, detail, value)]; last = parse_last rows. Returns the summary text."""
    out = [head, f"{'LINE':16s} {'RESULT':6s} {'WALL':>6s}  {'DETAIL':58s} VS LAST"]
    for name, st, wall, detail, val in results:
        d = "-" if st == "skip" else delta((st, wall, val), last.get((tier, name)))
        out.append(f"{name:16s} {st.upper():6s} {fmt_wall(wall):>6s}  {detail[:58]:58s} {d}")
    fails = [r[0] for r in results if r[1] == "fail"]
    skips = sum(r[1] == "skip" for r in results)
    out.append(f"{tier}: {sum(r[1] == 'pass' for r in results)} pass, {len(fails)} fail, "
               f"{sum(r[1] not in ('pass', 'fail', 'skip') for r in results)} n/a" + (f", {skips} skipped" if skips else "")
               + (f" -- FAILED: {', '.join(fails)}" if fails else " -- OK"))
    return "\n".join(out)


def read_reference(path=REFERENCE):
    ref = {}
    for raw in open(path).read().splitlines():
        if raw.strip() and not raw.startswith("#") and "=" in raw:
            k, v = raw.split("=", 1)
            ref[k.strip()] = v.strip()
    return ref


# ---------------------------------------------------------------- selection by what changed (merge tier)

# What a changed path belongs to, first match. A path that matches nothing means "everything runs": data/, tools/,
# Directory.Build.props, Rts.slnx, tests/Shared, .gitignore and whatever is new. Kept complete by test_check.py
# (SelectionTableTests reads the projects and the tests that open repository files).
PATH_PARTS = (
    ("src/Rts.Sim/", "sim"),
    ("src/Rts.Net/", "net"),
    # client files that are also compiled into the GPU laboratory and the GPU tests (GpuLab.csproj, Shaders.targets)
    ("src/Rts.Client/Shaders/", "client-gpu"),
    ("src/Rts.Client/Backend/Vulkan/WindowSurface.cs", "client-gpu"),
    ("src/Rts.Client/Rendering/LightGrid.cs", "client-gpu"),
    ("src/Rts.Client/Rendering/WaterSkyMath.cs", "client-gpu"),
    ("src/Rts.Client/", "client"),
    ("src/Rts.Platform/", "platform"),
    ("src/Rts.Gpu/", "gpu"),
    ("tests/Rts.Sim.Tests/", "sim-tests"),
    ("tests/Rts.Net.Tests/", "net-tests"),
    ("tests/Rts.Client.Tests/", "client-tests"),
    ("tests/Rts.Gpu.Tests/", "gpu-tests"),  # SpirvStructs.cs and CpuDevice.cs are linked into the client tests
    ("docs/balance/", "balance"),  # BalanceSheetTests reads it
    ("docs/", "docs"),
    ("CLAUDE.md", "docs"),
    ("README.md", "docs"),
)
SIM_GAME = {"sim", "net"}  # what Rts.Bench is built from (its own sources are under tools/: everything)
CODE = {"sim", "net", "client", "client-gpu", "platform", "gpu", "sim-tests", "net-tests", "client-tests", "gpu-tests"}
# Line name -> the parts that can change its result. A line not named here depends on SIM_GAME (the bench lines).
LINE_PARTS = {
    "build": CODE,
    "sim tests": {"sim", "sim-tests"},
    "client tests": {"sim", "net", "client", "client-gpu", "platform", "gpu", "client-tests", "gpu-tests"},
    # Category=picture: the game as a process of its own draws; everything that can change the drawing, which the net code cannot
    "picture tests": {"sim", "client", "client-gpu", "platform", "gpu", "client-tests", "gpu-tests"},
    "gpu tests": {"sim", "gpu", "platform", "client-gpu", "gpu-tests"},
    "net tests": {"sim", "net", "net-tests"},
}
ALWAYS = ("arch check", "arch review")
# Tests that read files outside what their own project is built from: when their suite is skipped, they run alone in the
# line "source checks". (suite line, project, class, the parts that can change their result).
SOURCE_CHECKS = (
    ("sim tests", "Rts.Sim.Tests", "BlueprintFieldUseTests", CODE),  # every *.cs under src/ and tools/Rts.Bench
    ("sim tests", "Rts.Sim.Tests", "BalanceSheetTests", {"balance"}),
    ("sim tests", "Rts.Sim.Tests", "CheckPyTests", CODE),  # tools/test/test_*.py: the tables of this script against the projects
    ("client tests", "Rts.Client.Tests", "RaylibFilesTests", CODE),  # src/, tests/, tools/
    ("gpu tests", "Rts.Gpu.Tests", "ContractTests", CODE),  # src/, tools/, tests/
)


def part_of(path):
    """The part of one repository path (forward slashes), or None: not classified, so everything runs."""
    for prefix, part in PATH_PARTS:
        if path == prefix or (prefix.endswith("/") and path.startswith(prefix)):
            return part
    return None


def changed_files(base, root=ROOT):
    """(files changed against base: committed, uncommitted and untracked, or None; why None). None = cannot tell."""
    def run(*args):
        r = subprocess.run(["git"] + list(args), cwd=root, capture_output=True, text=True)
        return r.stdout if r.returncode == 0 else None
    if not base:
        return None, "no base"
    fork, head = run("merge-base", base, "HEAD"), run("rev-parse", "HEAD")
    if fork is None or head is None:
        return None, f"no common commit with base '{base}'"
    if fork.strip() == head.strip() and run("rev-parse", "-q", "--verify", "MERGE_HEAD") is None:
        # (with a merge not yet committed the change is the working tree against HEAD: below)
        return None, f"no commits over '{base}' (after a merge use --base HEAD^1)"
    diff = run("diff", "--name-only", "--no-renames", "-z", fork.strip())
    new = run("ls-files", "--others", "--exclude-standard", "-z")
    if diff is None or new is None:
        return None, "git failed"
    files = sorted({f for f in (diff + new).split("\0") if f})
    return (files, "") if files else (None, f"nothing differs from '{base}'")


def select_by_change(lines, files, why=""):
    """(lines to run, {skipped line: reason}, one-line note). files None = run everything (why says it)."""
    if files is None:
        return list(lines), {}, f"everything runs: {why}"
    unknown = [f for f in files if part_of(f) is None]
    if unknown:
        return list(lines), {}, f"everything runs: {unknown[0]}" + (f" (+{len(unknown) - 1})" if len(unknown) > 1 else "")
    parts = {part_of(f) for f in files}
    said = ", ".join(sorted(parts))
    keep, skipped = [], {}
    for ln in lines:
        need = LINE_PARTS.get(ln.name, SIM_GAME)
        if ln.name in ALWAYS or parts & need:
            keep.append(ln)
        else:
            skipped[ln.name] = f"not affected by: {said}"
    checks = [test_task(f"src-{cls}", proj, f"FullyQualifiedName~.{cls}.", est=20)
              for suite, proj, cls, need in SOURCE_CHECKS if suite in skipped and parts & need]
    if checks:
        for t in checks:  # one project after the other: two `dotnet test` of one project share its folders
            t.group = "src-" + t.cmd[2]
        keep.append(Line("source checks", ("merge",), checks, eval_tests))
        if "build" in skipped:  # every test task needs it
            del skipped["build"]
            keep.insert(0, next(ln for ln in lines if ln.name == "build"))
    return keep, skipped, f"changed: {said} ({len(files)} files)"


# ---------------------------------------------------------------- the lines of the tiers

def sim_test_classes(measured=None):
    """{class: weight} of tests/Rts.Sim.Tests from the source: 1 per test, 30 per slow test (measured ~3 s vs 0.1 s);
    (A7) a class in measured ({class: seconds} of the last full run) weighs 10 per second instead."""
    classes = {}
    for d, _, files in os.walk(os.path.join(ROOT, "tests", "Rts.Sim.Tests")):
        if os.sep + "bin" in d or os.sep + "obj" in d:
            continue
        for f in files:
            if not f.endswith(".cs"):
                continue
            src = open(os.path.join(d, f), encoding="utf-8").read()
            for m in re.finditer(r"\bclass (\w+)", src):
                body = src[m.end():]
                nxt = re.search(r"\bclass \w+", body)
                body = body[:nxt.start()] if nxt else body
                n = len(re.findall(r"\[(?:Fact|Theory)", body))
                if n:
                    slow = body.count('Trait("Category", "slow")')
                    classes[m.group(1)] = classes.get(m.group(1), 0) + n + 29 * slow
    measured = measured or {}
    return {c: max(1, round(measured[c] * 10)) if c in measured else w for c, w in classes.items()}


def class_seconds(paths):
    """(A7) {test class: seconds} summed over the trx files' results (the next run's shard weights)."""
    out = {}
    for p in paths:
        if os.path.exists(p):
            for name, sec in parse_trx(open(p, encoding="utf-8").read()):
                parts = name.split("(")[0].split(".")
                if len(parts) >= 2:
                    out[parts[-2]] = round(out.get(parts[-2], 0.0) + sec, 2)
    return out


def load_durations(path=DURATIONS):
    try:
        return json.load(open(path, encoding="utf-8"))
    except (OSError, ValueError):
        return {}


def test_task(name, proj, flt=None, deps=("build",), group=None, est=60, trx=None):
    cmd = ["dotnet", "test", os.path.join("tests", proj), "--no-build"] + (["--filter", flt] if flt else [])
    if trx:  # (A7) per-test durations for the duration report
        cmd += ["--logger", f"trx;LogFileName={trx}"]
    return Task(name, cmd, deps=deps, group=group, weight=2, est=est)


TRX_NS = "{http://microsoft.com/schemas/VisualStudio/TeamTest/2010}"


def parse_trx(text):
    """(A7) [(test name, seconds)] of a trx file's results (a theory's cases are separate rows)."""
    import xml.etree.ElementTree as ET
    rows = []
    for r in ET.fromstring(text).iter(TRX_NS + "UnitTestResult"):
        h, m, sec = (r.get("duration") or "0:0:0").split(":")
        rows.append((r.get("testName", "?"), int(h) * 3600 + int(m) * 60 + float(sec)))
    return rows


def duration_report(paths, top=20):
    """(A7) The slowest tests of the sim suite from its shards' trx files: a short text, '' when none was written."""
    rows = []
    for p in paths:
        if os.path.exists(p):
            rows += parse_trx(open(p, encoding="utf-8").read())
    if not rows:
        return ""
    rows.sort(key=lambda r: -r[1])
    out = [f"slowest sim tests ({len(rows)} tests, {sum(r[1] for r in rows):.0f} s in all):"]
    out += [f"  {sec:6.1f} s  {name.replace('Rts.Sim.Tests.', '')[:100]}" for name, sec in rows[:top]]
    return "\n".join(out)


def eval_tests(tasks):
    passed = failed = total = 0
    names = []
    for t in tasks:
        r = parse_dotnet_test(t.out)
        if r is None:
            return "fail", f"{t.name}: no test summary (exit {t.code})", "?"
        passed, failed, total = passed + r[0], failed + r[1], total + r[2]
        names += r[3]
    if failed or any(t.code != 0 for t in tasks):
        return "fail", f"{failed} failed: {' '.join(n.split('.')[-1] for n in names[:3])}", f"{passed}/{total}"
    return "pass", f"{passed} passed" + (f" in {len(tasks)} shards" if len(tasks) > 1 else ""), f"{passed}"


def eval_gpu(tasks):
    """The GPU tests need a driver and a validation layer of the system: a red line names the package that is missing."""
    status, detail, value = eval_tests(tasks)
    missing = sorted({m for t in tasks for m in re.findall(r"is missing: install ([a-z0-9-]+)", t.out)})
    return status, "".join(f"install the package {m}; " for m in missing) + detail, value


def bench(*args):
    return BENCH + list(args)


# The soak matrix: name, minutes, map size, seed, difficulties, players, preset, factions, options, extra named args.
SOAK = [
    ("plains-uc", 30, 256, 7, "normal,hard", 2, "plains", "uef,cybran", "", ""),
    ("plains-cc", 30, 256, 11, "hard,hard", 2, "plains", "cybran,cybran", "", ""),
    ("plains-fog", 30, 256, 19, "hard,normal", 2, "plains", "cybran,uef", "fog=none", ""),
    ("lakes-cu", 30, 256, 5, "normal,normal", 2, "lakes", "cybran,uef", "", ""),
    ("lakes-sup", 30, 256, 13, "hard,normal", 2, "lakes", "uef,uef", "victory=supremacy", ""),
    ("highl-uc", 30, 256, 3, "hard,normal", 2, "highlands", "uef,cybran", "", ""),
    ("highl-ann", 30, 256, 8, "normal,normal", 2, "highlands", "cybran,uef", "victory=annihilation", ""),
    ("archi-cu", 30, 256, 9, "hard,hard", 2, "archipelago", "cybran,uef", "", ""),
    ("archi-pre", 30, 256, 4, "hard,normal", 2, "archipelago", "uef,cybran", "prebuilt=on", ""),
    ("canyon-pc", 30, 256, 23, "normal,hard", 2, "canyon", "uef,cybran", "prebuilt=on,cap=250", ""),
    ("ffa4-plains", 30, 256, 21, "normal", 4, "plains", "uef,cybran,uef,cybran", "", ""),
    ("ffa4-sup", 30, 256, 17, "hard,normal,normal,hard", 4, "highlands", "cybran,uef,cybran,uef", "victory=supremacy", ""),
    ("2v2-lakes", 30, 256, 6, "normal", 4, "lakes", "uef,cybran,cybran,uef", "", "teams=1,2,1,2"),
    ("2v2-cap", 30, 256, 15, "hard,hard,normal,normal", 4, "plains", "cybran,cybran,uef,uef", "cap=250", "teams=1,1,2,2"),
    ("map-twin", 30, 256, 1, "hard,normal", 2, "plains", "uef,cybran", "", "map=twin_meadows"),
    ("map-ponds", 30, 256, 2, "normal", 4, "lakes", "cybran,uef,uef,cybran", "fog=none", "map=four_ponds teams=1,2,2,1"),
]
SOAK_REPLAYS = ("2v2-lakes", "map-twin")  # recorded at 4 threads, then re-simulated by the replay line


def soak_tasks(tmp):
    tasks = []
    for name, mins, size, seed, diffs, players, preset, fac, opts, extra in SOAK:
        for th in (1, 4):
            a = ["ai", str(mins), str(size), str(seed), diffs, str(th), str(players), preset, fac] + ([opts] if opts else [])
            a += extra.split() + ["--invariants", "--coverage", os.path.join(tmp, f"cov_{name}_{th}.json")]
            if th == 4 and name in SOAK_REPLAYS:
                a += ["--replay", os.path.join(tmp, f"{name}.rtsreplay")]
            tasks.append(Task(f"soak:{name}:{th}", bench(*a), deps=("build-rel",), weight=th, est=8 if players == 2 else 14))
    return tasks


def eval_soak(tasks, tmp):
    bad, known, fin, inv_checks = [], set(), 0, 0
    by = {}
    for t in tasks:
        by.setdefault(t.name.split(":")[1], {})[t.name.split(":")[2]] = t
    for name, pair in by.items():
        h = {th: bench_hash(t.out) for th, t in pair.items()}
        for th, t in pair.items():
            if t.code != 0 or h[th] is None:
                bad.append(f"{name}@{th} exit {t.code}")
            inv = parse_invariants(t.out)
            if inv is None:
                bad.append(f"{name}@{th} no invariants line")
                continue
            inv_checks += inv[0]
            for n in inv[2]:
                (known.add(n) if known_kind(n) else bad.append(f"{name} {n}"))
        if len(set(h.values())) != 1:
            bad.append(f"{name} hash 1 != 4 threads")
        if (winner_line(pair["4"].out) or "").startswith("WINNER"):
            fin += 1
    fired = set()
    for f in (os.listdir(tmp) if os.path.isdir(tmp) else []):
        if f.startswith("cov_") and f.endswith(".json"):
            fired |= {k for k, v in json.load(open(os.path.join(tmp, f))).get("counts", {}).items() if v}
    detail = f"{len(by)}x2 games, {fin} won, {inv_checks} inv, {len(fired)} cov keys"
    if known:
        detail += f", known {','.join(sorted(known))}"
    return ("fail", "; ".join(bad[:3]), f"{len(bad)} bad") if bad else ("pass", detail, f"{fin} won")


def eval_exit(tasks, must=None, detail_re=None):
    t = tasks[-1]
    if any(x.code != 0 for x in tasks) or (must and not re.search(must, t.out, re.M)):
        tail = [l for l in t.out.strip().splitlines() if l.strip()][-1:] or ["no output"]
        return "fail", f"exit {t.code}: {tail[0].strip()}", "fail"
    m = re.search(detail_re, t.out, re.M) if detail_re else None
    return "pass", (m.group(0) if m else "exit 0"), "ok"


def make_lines(tmp, base, ref):
    L = []
    build = [Task("build", ["bash", os.path.join("tools", "agents", "dn.sh"), "build", "Rts.slnx"], est=60, weight=8),
             Task("build-rel", ["bash", os.path.join("tools", "agents", "dn.sh"), "build", "-c", "Release",
                                os.path.join("tools", "Rts.Bench")], deps=("build",), est=20, weight=8, prio=1)]  # one build at a time

    def eval_build(ts):
        errs = sum(int(x) for t in ts for x in re.findall(r"Errori:\s+(\d+)", t.out))
        st = "pass" if all(t.code == 0 for t in ts) and errs == 0 else "fail"
        first = re.search(r"^.*: error \w+:.*$", "".join(t.out for t in ts), re.M)
        return st, (first.group(0)[-54:] if first else f"{errs} errors"), str(errs)
    L.append(Line("build", TIERS, build, eval_build))
    classes = sim_test_classes()
    # (A7) Category=soak = the AI checks over seeds: only the nightly line "ai seeds" runs them.
    fast_sh = [test_task(f"sim-fast{i}", "Rts.Sim.Tests", f, est=30)
               for i, f in enumerate(shard_filters(classes, 3, "Category!=slow&Category!=soak"))]
    L.append(Line("sim tests fast", ("fast",), fast_sh, eval_tests))
    full_sh = [test_task(f"sim{i}", "Rts.Sim.Tests", f, est=60, trx=os.path.join(tmp, f"sim{i}.trx"))
               for i, f in enumerate(shard_filters(sim_test_classes(load_durations()), 4, "Category!=soak"))]
    L.append(Line("sim tests", ("merge", "nightly"), full_sh, eval_tests))
    # One suite in two processes that run beside each other; the two filters are each other's complement (test_check.py).
    L.append(Line("client tests", TIERS, [test_task("client", "Rts.Client.Tests", "Category!=picture", est=200)], eval_tests))
    L.append(Line("picture tests", TIERS, [test_task("picture", "Rts.Client.Tests", "Category=picture", est=120)], eval_tests))
    L.append(Line("gpu tests", TIERS, [test_task("gpu", "Rts.Gpu.Tests", est=15)], eval_gpu))  # no window, no graphics card
    L.append(Line("net tests", ("merge",), [test_task("net", "Rts.Net.Tests", group="net", est=60)], eval_tests))

    def eval_ref(ts):
        w, h = winner_line(ts[0].out), bench_hash(ts[0].out)
        ok = ts[0].code == 0 and w == ref["ai_winner"] and h == ref["ai_hash"]
        if w is None or h is None:
            return "fail", f"exit {ts[0].code}, no " + ("WINNER line" if w is None else "hash"), str(h)
        return ("pass" if ok else "fail"), f"{w} {h}" + ("" if ok else f" (ref {ref['ai_hash']})"), str(h)
    L.append(Line("reference match", TIERS, [Task("ref", bench("ai", "30", "256", "42", "hard,normal"), deps=("build-rel",), weight=4, est=5)], eval_ref))

    def eval_bench(ts):
        h = bench_hash(ts[0].out)
        ok = ts[0].code == 0 and h == ref["bench_hash"]
        return ("pass" if ok else "fail"), f"hash {h}" + ("" if ok else f" != ref {ref['bench_hash']}"), str(h)
    L.append(Line("bench hash", ("merge", "nightly"), [Task("bench", bench("2000", "300"), deps=("build-rel",), weight=8, est=3)], eval_bench))
    soak = soak_tasks(tmp)
    L.append(Line("soak", ("merge", "nightly"), soak, lambda ts: eval_soak(ts, tmp)))
    for name in SOAK_REPLAYS:
        L.append(Line(f"replay {name}", ("merge", "nightly"),
                      [Task(f"replay:{name}", bench("replay", os.path.join(tmp, f"{name}.rtsreplay"), "4"), deps=(f"soak:{name}:4",), weight=4, est=4)],
                      lambda ts: eval_exit(ts, r"^OK: replay in sync", r"\d+ hashes verified|re-simulated \d+ ticks")))
    L.append(Line("mp save", ("merge", "nightly"), [Task("mp-save", bench("mp", "3", "600", "256", "1", "0", "save=300"), deps=("build-rel",), group="net", weight=4, est=5)],
                  lambda ts: eval_exit(ts, r"^mp: OK")))
    if os.path.exists(os.path.join(ROOT, "tools", "Rts.Bench", "Scenario.cs")):
        L.append(Line("scenario all", ("merge", "nightly"), [Task("scenario", bench("scenario", "all"), deps=("build-rel",), weight=4, est=30)], eval_exit))
    else:
        L.append(Line("scenario all", ("merge", "nightly"), [], lambda ts: ("n/a", "not available until (A2) is on main", "n/a")))
    L.append(Line("coverage gate", ("merge", "nightly"), [Task("coverage", bench("coverage", "standard", "--require"), deps=("build-rel",), weight=8, est=70)],
                  lambda ts: eval_exit(ts, r"^GATE OK", r"all \d+ required keys")))
    arch = [Task("arch", ["python3", "-I", os.path.join("tools", "arch", "arch.py"), "check"], est=5)]
    L.append(Line("arch check", ("merge", "nightly"), arch, lambda ts: eval_exit(ts, None, r"^.*\bOK\b.*$")))
    if base:
        L.append(Line("arch review", ("merge",), [Task("arch-review", ["python3", "-I", os.path.join("tools", "arch", "arch.py"), "review", base], est=5)], eval_review))
    nightly_lines(L, tmp)
    return L


def eval_review(ts):
    t = ts[0]
    nothing = re.findall(r"^\s*(\S+).*\bNOTHING\b", t.out, re.M)
    if t.code != 0:
        return "fail", f"exit {t.code}" + (f": area(s) without docs or Arch: line: {' '.join(nothing)}" if nothing else ""), "fail"
    return "pass", (f"NOTHING: {' '.join(nothing)}" if nothing else "every changed area has docs or Arch: lines"), str(len(nothing))


def eval_nvn(ts):
    fin = errors = 0
    lop = {"stalled": 0, "ended": 0}
    wins, times = {}, []
    for t in ts:
        m = re.search(r"^WINNER: (.*?) \(\w+\) after (\d+):(\d+)", t.out, re.M)
        if m:
            fin += 1
            wins[m.group(1)] = wins.get(m.group(1), 0) + 1
            times.append(int(m.group(2)) + int(m.group(3)) / 60)
        elif t.code != 0 or not re.search(r"^NO WINNER", t.out, re.M):
            errors += 1
        ls = re.search(r"^AIMATRIX .*\blop=(\w+)", t.out, re.M)  # (A8) the aimatrix worker's result line
        if ls and ls.group(1) in lop:
            lop[ls.group(1)] += 1
    share = " ".join(f"{k} {100 * v // max(fin, 1)}%" for k, v in sorted(wins.items()))
    detail = f"fin {fin}/{len(ts)}" + (f" mean {sum(times) / len(times):.0f}m" if times else "")
    detail += f", stalled {lop['stalled']}/{lop['stalled'] + lop['ended']}, win {share}"
    return ("fail" if errors else "pass"), (f"{errors} errors; " if errors else "") + detail, f"{fin}/{len(ts)} lop {lop['stalled']}"


def eval_fuzz(ts):
    kinds, fails = {}, []
    for t in ts:
        c = classify_fuzz(t.code, t.out)
        if c.startswith("fail:"):
            fails.append(f"{t.name.split(':')[1]} {c[5:]}")
        elif c.startswith("known:"):
            for k in c[6:].split(","):
                kinds[k] = kinds.get(k, 0) + 1
    known = ", ".join(f"{k} {v}" for k, v in sorted(kinds.items()))
    if fails:
        return "fail", "; ".join(fails[:2]), f"{len(fails)} fail"
    return "pass", f"{len(ts) - sum(kinds.values())}/{len(ts)} clean" + (f"; known {known}" if known else ""), f"{sum(kinds.values())} known"


def eval_flaky(ts):
    fails = {}
    for t in ts:
        r = parse_dotnet_test(t.out)
        if r is None:
            fails["(no summary, exit %s)" % t.code] = fails.get("(no summary, exit %s)" % t.code, 0) + 1
            continue
        for n in r[3]:
            fails[n] = fails.get(n, 0) + 1
    if fails:
        return "fail", "flaky: " + ", ".join(f"{n.split('.')[-1]} {c}/{len(ts)}" for n, c in sorted(fails.items())), f"{len(fails)} flaky"
    return "pass", f"{len(ts)} runs, no test failed", "0 flaky"


def eval_seeds(ts, trx=None):
    """(A7) The AI checks over seeds: the test result, and the "SEEDS <check>: k/n" lines the tests print (in the
    trx file's StdOut: a detailed console logger would hide the summary line eval_tests reads)."""
    st, detail, value = eval_tests(ts)
    text = "".join(t.out for t in ts) + (open(trx, encoding="utf-8").read() if trx and os.path.exists(trx) else "")
    seeds = list(dict.fromkeys(re.findall(r"SEEDS ([^:\n]+): (\d+/\d+)", text)))
    if seeds:
        detail += ": " + ", ".join(f"{n.split(' ')[0]} {k}" for n, k in seeds)
    return st, detail, value


def eval_pack(ts, outdir):
    if ts[0].code != 0:
        return eval_exit(ts)
    shipped = sorted(f for f in os.listdir(os.path.join(ROOT, "data", "maps")) if f.endswith(".rtsmap"))
    first = []  # the first differing byte of each map that differs (-1 = not written)
    for f in shipped:
        new = os.path.join(outdir, f)
        a = open(new, "rb").read() if os.path.exists(new) else None
        b = open(os.path.join(ROOT, "data", "maps", f), "rb").read()
        if a != b:
            first.append(-1 if a is None else next((i for i, (x, y) in enumerate(zip(a, b)) if x != y), min(len(a), len(b))))
    where = f", from byte {min(first)}" if first else ""
    return "pass", f"{len(shipped) - len(first)}/{len(shipped)} equal to data/maps{where} (open item, report)", f"{len(first)} differ"


def eval_thumbs(ts):
    """(A6) The shot list's thumbnail check: pass = every view close to its stored thumbnail; fail = the failing views."""
    if ts[0].code != 0 or len(ts) < 2:
        return eval_exit(ts)
    out = ts[-1].out
    m = re.search(r"^shotlist compare: (\d+) views, (\d+) failed", out, re.M)
    if ts[-1].code == 0 and m and m.group(2) == "0":
        return "pass", f"{m.group(1)} views like the stored thumbnails", "0 failed"
    bad = [l.split(" ", 1)[1] for l in out.splitlines() if l.startswith("THUMB ") and re.search(r" (MISSING|BLANK|CHANGED)", l)]
    # a loaded machine renders animations / particles at other phases: say so (two runs at load ~30 moved up to 19 blocks)
    load, cores = os.getloadavg()[0] if hasattr(os, "getloadavg") else 0.0, os.cpu_count() or 16
    busy = f" (machine busy, load {load:.0f}: rerun alone on a quiet machine)" if load > cores / 2 else ""
    return "fail", (busy + f" {len(bad)} failed: " + "; ".join(bad))[:110].strip() if bad else f"exit {ts[-1].code}, no compare line", f"{len(bad)} failed"


def nightly_lines(L, tmp):
    N = ("nightly",)
    # (A8) the games of `Rts.Bench aimatrix nvn` (AiMatrix.cs), one aimatrix worker (= one `ai` match + its AIMATRIX line) per task
    nvn = [Task(f"nvn:{preset}{seed}", bench("aimatrix", "--worker", "45", f"{preset}:{seed}:normal,normal:2:256"), deps=("build-rel",), est=12)
           for preset in ("plains", "lakes", "highlands", "canyon") for seed in list(range(1, 24)) + [42]]
    L.append(Line("nvn matrix", N, nvn, eval_nvn))
    fuzz = [Task(f"fuzz:{s}", bench("fuzz", str(s), "3000"), deps=("build-rel",), weight=2, est=8) for s in range(1, 51)]
    L.append(Line("fuzz 50", N, fuzz, eval_fuzz))
    for name, extra in (("mp rejoin", ["900", "256", "1", "0", "rejoin=300"]), ("mp late", ["600", "256", "0", "0", "late=1"]),
                        ("mp obs", ["600", "256", "0", "0", "obs=1"])):
        L.append(Line(name, N, [Task(name.replace(" ", "-"), bench("mp", "3", *extra), deps=("build-rel",), group="net", weight=4, est=15)],
                      lambda ts: eval_exit(ts, r"^mp: OK")))
    L.append(Line("net tests x5", N, [test_task(f"net{i}", "Rts.Net.Tests", group="net", est=60) for i in range(5)], eval_flaky))
    L.append(Line("duelmatrix", N, [Task("duelmatrix", bench("duelmatrix", "uef", "cybran"), deps=("build-rel",), weight=8, est=10)],
                  lambda ts: eval_exit(ts, r"B avg")))
    pack = os.path.join(tmp, "pack")
    # (A7) the AI checks over seeds (Category=soak, run only with RTS_SOAK=1): thresholds in AiSeedMatrixTests.
    seeds_trx = os.path.join(tmp, "aiseeds.trx")  # not sim*.trx: outside the duration report
    seeds = test_task("ai-seeds", "Rts.Sim.Tests", "Category=soak", est=240, trx=seeds_trx)
    seeds.env = {"RTS_SOAK": "1"}
    L.append(Line("ai seeds", N, [seeds], lambda ts: eval_seeds(ts, seeds_trx)))
    L.append(Line("map pack", N, [Task("pack", bench("mapexport", "--pack", os.path.join("tools", "maps", "pack.txt"), pack), deps=("build-rel",), est=5)],
                  lambda ts: eval_pack(ts, pack)))
    shots = os.path.join(tmp, "shots")  # (A6) the sheet with the failing tiles marked: <log dir>/../shots/sheet.png
    L.append(Line("shot thumbs", N, [Task("build-client-rel", ["bash", os.path.join("tools", "agents", "dn.sh"), "build", "-c", "Release", os.path.join("src", "Rts.Client")], deps=("build-rel",), weight=8, est=20),
                                     Task("shots", ["dotnet", "run", "-c", "Release", "--no-build", "--project", os.path.join("src", "Rts.Client"), "--", "--gfx", "gl", "--shotlist", "--out", shots, "--compare"], deps=("build-client-rel",), weight=os.cpu_count() or 16, est=100)],  # runs alone: load moves the pictures
                  eval_thumbs))
    L.append(Line("perf (A5)", N, [Task("perf", ["python3", "-I", os.path.join("tools", "test", "perf.py"), "--no-build", "--base", "last", "--wait", "300"], deps=("build-rel",), weight=os.cpu_count() or 16, est=420, timeout=2400)], lambda ts: ({0: "pass", 2: "n/a"}.get(ts[0].code, "fail"), (re.findall(r"^PERF: (.*)$", ts[0].out, re.M) or [f"exit {ts[0].code}, no PERF line"])[-1], str(ts[0].code))))  # (A5) base = the last recorded commit, interleaved; runs alone (weight = all cores); exit 1 = a flagged stage, 2 = machine busy / no history


# ---------------------------------------------------------------- runner

def run_tasks(tasks, jobs, cores, logdir, quiet=False):
    """Runs the tasks in parallel processes (at most jobs, at most cores of weight, the longest estimate first)."""
    byname = {t.name: t for t in tasks}
    for t in tasks:
        t.deps = tuple(d for d in t.deps if d in byname)
    running = {}
    while True:
        for t in tasks:
            if t.state == "wait" and any(byname[d].state in ("fail", "skip") for d in t.deps):
                t.state, t.out = "skip", "skipped: a dependency failed"
        ready = sorted((t for t in tasks if t.state == "wait" and all(byname[d].state == "pass" for d in t.deps)),
                       key=lambda t: (-t.prio, -t.est))
        busy = {t.group for t in running.values() if t.group}
        load = sum(t.weight for t in running.values())
        held = 0  # the prio of a ready task that could not start: no lower-prio task overtakes it
        for t in ready:
            if t.prio < held:
                break
            if len(running) >= jobs or (running and load + t.weight > cores) or (t.group and t.group in busy):
                held = max(held, t.prio)
                continue
            path = os.path.join(logdir, re.sub(r"[^\w.-]", "_", t.name) + ".log")
            t.outfile = open(path, "w+")
            env = dict(os.environ, **(t.env or {}))
            t.start = time.time()
            t.proc = subprocess.Popen(t.cmd, cwd=ROOT, stdout=t.outfile, stderr=subprocess.STDOUT, env=env)
            t.state = "run"
            running[t.name] = t
            load += t.weight
            if t.group:
                busy.add(t.group)
        if not running:
            if any(t.state == "wait" for t in tasks):
                for t in tasks:
                    if t.state == "wait":
                        t.state, t.out = "skip", "skipped: unmet dependency"
            return
        time.sleep(0.2)
        for name, t in list(running.items()):
            code = t.proc.poll()
            if code is None and time.time() - t.start > t.timeout:
                t.proc.kill()
                code = t.proc.wait()
                t.outfile.write(f"\nTIMEOUT after {t.timeout} s\n")
            if code is None:
                continue
            t.wall, t.code = time.time() - t.start, code
            t.outfile.flush()
            t.outfile.seek(0)
            t.out = t.outfile.read()
            t.outfile.close()
            t.state = "pass" if code == 0 else "fail"
            del running[name]
            if not quiet:
                print(f"  [{time.strftime('%H:%M:%S')}] {t.name}: exit {code}, {t.wall:.0f} s", flush=True)


def git(*args):
    try:
        return subprocess.run(["git"] + list(args), cwd=ROOT, capture_output=True, text=True).stdout.strip()
    except OSError:
        return "?"


def load_receipt():
    spec = importlib.util.spec_from_file_location("receipt", os.path.join(HERE, "receipt.py"))
    mod = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(mod)
    return mod


def main(argv):
    opts = {"--base": None, "--jobs": "6", "--only": None, "--log": None, "--summary-file": None, "--cores": str(os.cpu_count() or 8)}
    flags = set()
    pos = []
    i = 0
    while i < len(argv):
        a = argv[i]
        if a in opts:
            opts[a] = argv[i + 1]
            i += 2
            continue
        if a in ("--record", "--list", "--no-build", "--quiet", "--keep", "--all"):
            flags.add(a)
        elif a.startswith("-"):
            raise SystemExit(__doc__)
        else:
            pos.append(a)
        i += 1
    if len(pos) != 1 or pos[0] not in TIERS:
        raise SystemExit(__doc__)
    tier = pos[0]
    stamp = time.strftime("%Y%m%d-%H%M%S")
    logdir = opts["--log"] or os.path.join(ROOT, ".claude", "test-runs", f"{tier}-{stamp}")
    os.makedirs(logdir, exist_ok=True)
    tmp = tempfile.mkdtemp(prefix=f"rts-check-{tier}-")
    base = opts["--base"] or ("main" if tier == "merge" else None)
    lines = select_lines(make_lines(tmp, base, read_reference()), tier, opts["--only"])
    order = [ln.name for ln in lines]
    skipped, note = {}, ""
    # merge only: nightly and fast run their whole tier, and so does a run that names its lines (--only)
    if tier == "merge" and not opts["--only"]:
        if "--all" in flags:
            note = "everything runs: --all"
        else:
            lines, skipped, note = select_by_change(lines, *changed_files(base))
    if "--no-build" in flags:
        lines = [ln for ln in lines if ln.name != "build"]
    if "--list" in flags:
        shutil.rmtree(tmp, ignore_errors=True)
        if note:
            print(note)
        for name, reason in skipped.items():
            print(f"{name:16s} skip ({reason})")
        for ln in lines:
            print(f"{ln.name:16s} {len(ln.tasks):3d} tasks  e.g. {' '.join(ln.tasks[0].cmd)[:90] if ln.tasks else '-'}")
        return 0
    receipt = None
    if tier != "fast" and not opts["--only"] and "--no-build" not in flags:
        receipt = load_receipt()
        tree_before = receipt.work_tree(ROOT)
    tasks = [t for ln in lines for t in ln.tasks]
    if "--no-build" in flags:
        for t in tasks:
            t.deps = tuple(d for d in t.deps if d not in ("build", "build-rel"))
    t0 = time.time()
    head = (f"check.py {tier}  {time.strftime('%Y-%m-%d %H:%M')}  HEAD {git('rev-parse', '--short', 'HEAD')}"
            + (f" ({git('rev-list', '--count', base + '..HEAD')} commits over {base})" if base else "")
            + f"  jobs {opts['--jobs']}  logs {os.path.relpath(logdir, ROOT)}")
    if note:
        head += f"\n{note}"
    if "--quiet" not in flags:
        print(head, flush=True)
    run_tasks(tasks, int(opts["--jobs"]), int(opts["--cores"]), logdir, "--quiet" in flags)
    results = []
    for ln in lines:
        if ln.tasks and any(t.state == "skip" for t in ln.tasks):
            results.append((ln.name, "fail", 0.0, "skipped: " + next(t.name for t in ln.tasks if t.state == "skip") + " (dependency failed)", "skip"))
            continue
        try:
            st, detail, val = ln.evaluate(ln.tasks)
        except Exception as e:  # a broken evaluator is a failed line, never a crash of the summary
            st, detail, val = "fail", f"evaluate: {type(e).__name__}: {e}", "error"
        wall = (max(t.start + t.wall for t in ln.tasks) - min(t.start for t in ln.tasks)) if ln.tasks else 0.0
        results.append((ln.name, st, wall, detail, val))
    results += [(name, "skip", 0.0, reason, "skip") for name, reason in skipped.items()]
    results.sort(key=lambda r: order.index(r[0]) if r[0] in order else len(order))
    last = parse_last(open(LAST).read()) if os.path.exists(LAST) else {}
    text = summarize(tier, results, last, head) + f"\nwall {fmt_wall(time.time() - t0)}"
    trx = sorted(glob.glob(os.path.join(tmp, "sim*.trx")))
    report = duration_report(trx)
    if report:
        text += "\n" + report
        os.makedirs(os.path.dirname(DURATIONS), exist_ok=True)
        json.dump(class_seconds(trx), open(DURATIONS, "w", encoding="utf-8"), indent=0, sort_keys=True)
    print(text)
    open(os.path.join(logdir, "summary.txt"), "w").write(text + "\n")
    if opts["--summary-file"]:
        open(opts["--summary-file"], "w").write(text + "\n")
    if "--record" in flags:
        for name, st, wall, _, val in results:
            if st != "skip":
                last[(tier, name)] = (st, wall, val)
        os.makedirs(os.path.dirname(LAST), exist_ok=True)
        open(LAST, "w").write(format_last(last, "# check.py: the last recorded run of each tier (tier, line, result, wall s, value); "
                                                "rewritten by --record. Docs: DEV_GUIDE \"Tests\"."))
    failed = any(r[1] == "fail" for r in results)
    if receipt:
        fork = git("merge-base", base, "HEAD") if base else ""
        said = receipt.after_run(ROOT, tree_before, failed, not skipped, fork, head.split("\n")[0])
        print(said)
        with open(os.path.join(logdir, "summary.txt"), "a") as f:
            f.write(said + "\n")
    if failed or "--keep" in flags:
        print(f"temp files (replays, coverage json, map pack) kept in {tmp}")
    else:
        shutil.rmtree(tmp, ignore_errors=True)
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
