"""The sheet of merge and gate times, docs/test-runs/merges.txt (owner, 2026-12-29; rule: docs/WORKFLOW.md step 6).

Written by the tools only. check.py notes every whole gate run in <git common dir>/rts-times/ (tier, time, limit, load,
slowest lines and tests; never committed). On main, the hooks post-merge and post-commit and the end of a medium / mega
run add the rows that are missing and commit the sheet alone: one row per merge (with the runs that covered its tree) and
one per medium or mega run on main. The commit is made with git plumbing (post-merge still has MERGE_HEAD, where `git
commit` refuses a single file), touches that one file and is documentation, so no gate receipt is lost by it.

  python3 -I tools/test/sheet.py latest                      the last recorded time of each tier
  python3 -I tools/test/sheet.py hook                        add and commit the missing rows (called by tools/git-hooks)
  python3 -I tools/test/sheet.py backfill <test-runs dir>... rows from old summaries, then as hook but without a commit
"""
import glob
import importlib.util
import json
import os
import re
import shutil
import sys
import tempfile
import time

HERE = os.path.dirname(os.path.abspath(__file__))
SHEET = "docs/test-runs/merges.txt"
SINCE = "2026-12-28"  # the three tiers: merges before it are not listed
SUBJECT = "Registro tempi:"  # the start of the message of the sheet's own commits
COLUMNS = ("data", "ora", "tipo", "ramo", "commit", "livello", "durata", "limite", "entro", "carico", "esito",
           "righe_lente", "test_lenti", "giro", "note")
TIERS = ("merge", "medium", "mega")
JOIN = " + "
INTRO = ("# Registro dei tempi dei merge e dei giri di prova. Scritto solo dagli strumenti (tools/test/sheet.py): non modificarlo a mano.",
         "# Regola: docs/WORKFLOW.md \"Lifecycle of a wave\" 6. Il riallineamento dei livelli si fa su questi tempi, senza nuovi giri.",
         "# Carico = carico medio di 1 minuto (inizio>fine/core). Un valore vuoto = non noto. Colonne separate da tabulazioni.")


def _load(name):
    spec = importlib.util.spec_from_file_location(name, os.path.join(HERE, name + ".py"))
    mod = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(mod)
    return mod


R = _load("receipt")


def budget(tier):
    return R._check().T.BUDGET.get(tier)


def fmt_wall(s):
    return "" if s is None else f"{int(s) // 60}:{int(s) % 60:02d}"


def parse_wall(text):
    m, s = text.split(":")
    return int(m) * 60 + int(s)


# ---------------------------------------------------------------- the run records

def runs_dir(root):
    common = R.git(root, "rev-parse", "--git-common-dir")
    return None if common is None else os.path.join(os.path.abspath(os.path.join(root, common)), "rts-times")


def read_text(path):
    with open(path, encoding="utf-8") as f:
        return f.read()


def run_record(run_id, tier, wall, ok, tree="", branch="", load=(None, None), cores=None, lines=(), tests=(), started=0):
    """One gate run. lines / tests = [(name, seconds)], the slowest first; only the slowest three are kept."""
    top = lambda rows: [[n, round(s)] for n, s in sorted(rows, key=lambda r: -r[1])[:3]]
    return {"id": run_id, "tier": tier, "wall": None if wall is None else round(wall), "limit": budget(tier), "ok": ok,
            "tree": tree or "", "branch": branch or "", "load": list(load), "cores": cores, "lines": top(lines),
            "tests": top(tests), "started": started}


def note_run(root, record):
    folder = runs_dir(root)
    os.makedirs(folder, exist_ok=True)
    with open(os.path.join(folder, record["id"] + ".json"), "w", encoding="utf-8") as f:
        json.dump(record, f)


def read_runs(root):
    out = []
    for path in sorted(glob.glob(os.path.join(runs_dir(root) or "", "*.json"))):
        try:
            out.append(json.loads(read_text(path)))
        except (OSError, ValueError):
            pass
    return sorted(out, key=lambda r: (r["started"], r["id"]))


# ---------------------------------------------------------------- the rows

def load_cell(r):
    a, b = r["load"]
    if a is None and b is None:
        return ""
    ab = ">".join("?" if x is None else f"{x:.1f}" for x in (a, b))
    return ab + (f"/{r['cores']}" if r["cores"] else "")


def within(r):
    if r["wall"] is None or not r["limit"]:
        return ""
    return "dentro" if r["wall"] <= r["limit"] else "OLTRE"


def run_cells(runs):
    """The gate columns of a row for these runs (several are joined with " + " in the same order)."""
    if not runs:
        return {}
    def cell(f):
        parts = [f(r) for r in runs]
        return JOIN.join(parts) if any(parts) else ""
    slow = lambda key: cell(lambda r: ", ".join(f"{n} {s}s" for n, s in r[key]))
    return {"livello": cell(lambda r: r["tier"]), "durata": cell(lambda r: fmt_wall(r["wall"])),
            "limite": cell(lambda r: fmt_wall(r["limit"]) if r["limit"] else "nessuno"), "entro": cell(within),
            "carico": cell(load_cell), "esito": cell(lambda r: {True: "verde", False: "ROSSO", None: ""}[r["ok"]]),
            "righe_lente": slow("lines"), "test_lenti": slow("tests"), "giro": cell(lambda r: r["id"])}


def make_row(**cells):
    return {c: re.sub(r"[\t\r\n]+", " ", str(cells.get(c, ""))) for c in COLUMNS}


def when_cells(stamp):
    """('2026-12-29', '23:08') of a git %ci date or a run start (epoch)."""
    if isinstance(stamp, str):
        return stamp[:10], stamp[11:16]
    t = time.localtime(stamp)
    return time.strftime("%Y-%m-%d", t), time.strftime("%H:%M", t)


def branch_of(root, subject, parent):
    m = re.match(r"Merge (?:branch '([^']+)'|([\w.-]+/[\w./-]+))", subject)
    if m:
        return m.group(1) or m.group(2).rstrip(".:")
    refs = R.git(root, "for-each-ref", "--points-at", parent, "--format=%(refname:short)", "refs/heads") or ""
    named = [b for b in refs.split() if b != R.MAIN and not b.startswith("worktree-")]  # an agent's name says nothing
    return named[0] if named else re.sub(r"^Merge ", "", subject)[:60]


def covering(root, runs, tree, until, exact=False):
    """Per tier the last run (green before red) that tested the code of this tree and started before the merge.
    exact: only this very tree (a docs-only merge has the code of the merge before it, whose runs are not its own)."""
    best = {}
    for r in runs:
        if r["started"] > until or not r["tree"]:
            continue
        old = best.get(r["tier"])
        if old and old["ok"] and not r["ok"]:
            continue
        if r["tree"] == tree if exact else R.same_code(root, r["tree"], tree, r.get("untracked", ())):
            best[r["tier"]] = r
    return [best[t] for t in TIERS if t in best]


def owner_words(root, tree, exact=False):
    for r_tree, info in R.receipt_info(root).items():
        if info.startswith("OWNER ORDER:") and (r_tree == tree if exact else R.same_code(root, r_tree, tree, ())):
            return info[len("OWNER ORDER:"):].strip()
    return ""


def merges(root, tip):
    """(short hash, full hash, tree, first parent, second parent, commit date, commit epoch, subject), oldest first."""
    log = R.git(root, "log", "--first-parent", "--merges", f"--since={SINCE}T00:00:00", "--reverse",
                "--format=%h%x09%H%x09%T%x09%P%x09%ci%x09%ct%x09%s", tip) or ""
    out = []
    for line in log.splitlines():
        h, full, tree, parents, date, epoch, subject = line.split("\t", 6)
        p = parents.split()
        out.append((h, full, tree, p[0], p[1], date, int(epoch), subject))
    return out


def missing_rows(root, rows, runs, tip=R.MAIN, note=""):
    """The rows the sheet lacks: merges on tip, and medium / mega runs on main."""
    have_merges = {r["commit"] for r in rows if r["tipo"] == "merge"}
    have_runs = {r["giro"] for r in rows if r["tipo"] == "giro"}
    out = []
    for h, full, tree, p1, p2, date, epoch, subject in merges(root, tip):
        if any(c and full.startswith(c) for c in have_merges):  # the length of %h changes (core.abbrev, repo size)
            continue
        docs = R.docs_only(root, p1, full)
        cover = covering(root, runs, tree, epoch, exact=docs)
        notes = [note] if note else []
        words = owner_words(root, tree, exact=docs)
        if words:
            notes.append("ORDINE DEL PROPRIETARIO: " + words)
        if not cover:
            notes.append("solo documenti" if docs else "nessun giro registrato per questo albero")
        day, hour = when_cells(date)
        out.append(make_row(data=day, ora=hour, tipo="merge", ramo=branch_of(root, subject, p2), commit=h,
                            note="; ".join(notes), **run_cells(cover)))
    for r in runs:
        if r["branch"] == R.MAIN and r["tier"] != "merge" and r["id"] not in have_runs:
            day, hour = when_cells(r["started"])
            out.append(make_row(data=day, ora=hour, tipo="giro", ramo=R.MAIN, commit=r.get("head", ""), note=note,
                                **run_cells([r])))
    return sorted(out, key=lambda r: (r["data"], r["ora"]))


# ---------------------------------------------------------------- the file

def parse(text):
    return [dict(zip(COLUMNS, (line.split("\t") + [""] * len(COLUMNS))[:len(COLUMNS)]))
            for line in text.splitlines() if line.strip() and not line.startswith("#") and not line.startswith("data\t")]


def latest(rows):
    """{tier: cells of the newest recorded green time}, from any row; the run id's stamp says which is newest."""
    out = {}
    for row in rows:
        split = {c: row[c].split(JOIN) for c in ("livello", "durata", "limite", "entro", "carico", "esito", "righe_lente",
                                                 "test_lenti", "giro")}
        for i, tier in enumerate(split["livello"]):
            get = lambda c: split[c][i] if i < len(split[c]) else ""
            if tier not in TIERS or not get("durata") or get("esito") == "ROSSO":
                continue
            stamp = re.search(r"\d{8}-\d{6}", get("giro"))
            key = stamp.group(0) if stamp else (row["data"] + row["ora"]).replace("-", "").replace(":", "")
            if tier not in out or key >= out[tier]["key"]:
                out[tier] = dict({c: get(c) for c in split}, key=key)
    return out


def busy(carico):
    """True when the load says other work was running (more than 3/4 of the cores): the start load, or the end load when
    the start is not known (old summaries). The end load alone includes the run itself."""
    m = re.match(r"(?:\?>)?([\d.]+)(?:>[^/]*)?/(\d+)", carico)
    return bool(m) and float(m.group(1)) > 0.75 * int(m.group(2))


def latest_lines(rows):
    found, out = latest(rows), []
    for tier in TIERS:
        c = found.get(tier)
        if not c:
            out.append(f"{tier}: nessun tempo registrato")
            continue
        k = c["key"]
        out.append(f"{tier}: {c['durata']} (limite {c['limite'] or '?'}" + (f", {c['entro']}" if c["entro"] else "") + ")"
                   + f"  del {k[:4]}-{k[4:6]}-{k[6:8]} {k[9:11] if '-' in k else k[8:10]}:{k[11:13] if '-' in k else k[10:12]}"
                   + f"  carico {c['carico'] or 'non noto'}" + (" MACCHINA CARICA" if busy(c["carico"]) else "")
                   + (f"  piu lente: {c['righe_lente']}" if c["righe_lente"] else ""))
    return out


def render(rows):
    head = list(INTRO) + ["#", "# ULTIMI TEMPI PER LIVELLO (l'ultimo giro verde registrato):"]
    head += ["#   " + line for line in latest_lines(rows)] + ["#"]
    return "\n".join(head + ["\t".join(COLUMNS)] + ["\t".join(r[c] for c in COLUMNS) for r in rows]) + "\n"


def read_sheet(root):
    try:
        return parse(read_text(os.path.join(root, SHEET)))
    except OSError:
        return []


def write_sheet(root, rows):
    path = os.path.join(root, SHEET)
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write(render(rows))


# ---------------------------------------------------------------- the commit on main

def can_commit(root):
    """Only on main, with no merge, rebase or cherry-pick still to be committed."""
    if R.git(root, "symbolic-ref", "-q", "--short", "HEAD") != R.MAIN:
        return False
    merging = R.git(root, "rev-parse", "-q", "--verify", "MERGE_HEAD")
    if merging and not R.in_main(root, merging, "HEAD"):  # in post-merge it is still there, already committed
        return False
    return not any(R.git(root, "rev-parse", "-q", "--verify", ref) for ref in ("CHERRY_PICK_HEAD", "REBASE_HEAD"))


def lock_index(path):
    """Creates git's own lock of the index, waiting a little for another git; False when it stays taken."""
    for _ in range(20):
        try:
            os.close(os.open(path, os.O_CREAT | os.O_EXCL | os.O_WRONLY, 0o666))
            return True
        except FileExistsError:
            time.sleep(0.2)
    return False


def commit_sheet(root, message):
    """Commits the sheet alone on HEAD, whatever else is staged; False when nothing moved. The index is locked before
    HEAD moves: a commit with the old sheet left in the index would revert the new rows in the next commit."""
    index = R.git(root, "rev-parse", "--git-path", "index")
    if not index:
        return False
    index = os.path.join(root, index)
    lock = index + ".lock"
    if not lock_index(lock):
        print("sheet: the git index is locked", file=sys.stderr)
        return False
    moved = False  # once renamed, a lock of that name is somebody else's
    try:
        head = R.git(root, "rev-parse", "HEAD")
        with tempfile.TemporaryDirectory() as tmp:
            env = dict(os.environ, GIT_INDEX_FILE=os.path.join(tmp, "index"))
            blob = R.git(root, "hash-object", "-w", SHEET)
            entry = f"100644,{blob},{SHEET}"
            if not (head and blob) or R.git(root, "read-tree", head, env=env) is None \
                    or R.git(root, "update-index", "--add", "--cacheinfo", entry, env=env) is None:
                return False
            tree = R.git(root, "write-tree", env=env)
            commit = tree and R.git(root, "commit-tree", tree, "-p", head, "-m", message)
            staged = os.path.join(tmp, "staged")  # the real index with the new sheet, everything else as it is
            if os.path.exists(index):
                shutil.copy2(index, staged)
            env = dict(os.environ, GIT_INDEX_FILE=staged)
            if not commit or R.git(root, "update-index", "--add", "--cacheinfo", entry, env=env) is None:
                return False
            shutil.copyfile(staged, lock)
            shutil.copystat(staged, lock)  # git compares file times with the index's own
        if R.git(root, "update-ref", "-m", message, f"refs/heads/{R.MAIN}", commit, head) is None:
            return False
        os.replace(lock, index)
        moved = True
        return True
    finally:
        if not moved and os.path.exists(lock):
            os.remove(lock)


def flush(root):
    """Adds the missing rows and commits them. Returns the number of rows added."""
    for name in ("GIT_DIR", "GIT_WORK_TREE", "GIT_INDEX_FILE"):  # set by a hook: root says where we are
        os.environ.pop(name, None)
    if not can_commit(root):
        return 0
    lock_dir = runs_dir(root)
    os.makedirs(lock_dir, exist_ok=True)
    with open(os.path.join(lock_dir, "lock"), "w") as lock:
        try:
            import fcntl
            fcntl.flock(lock, fcntl.LOCK_EX)
        except ImportError:
            pass
        rows = read_sheet(root)
        new = missing_rows(root, rows, read_runs(root), "HEAD")
        if not new:
            return 0
        path = os.path.join(root, SHEET)
        before = read_text(path) if os.path.exists(path) else None
        write_sheet(root, rows + new)
        what = ", ".join(r["commit"] if r["tipo"] == "merge" else r["livello"] for r in new[-3:])
        if not commit_sheet(root, f"{SUBJECT} {len(new)} righe ({what})"):
            if before is None:  # leave main clean: the rows come again at the next flush
                os.remove(path)
            else:
                with open(path, "w", encoding="utf-8", newline="\n") as f:
                    f.write(before)
            print("sheet: not committed, the rows come with the next flush", file=sys.stderr)
            return 0
    print(f"sheet: {len(new)} rows added to {SHEET}")
    return len(new)


# ---------------------------------------------------------------- backfill from old summaries

def parse_summary(run_id, text, on_main):
    """A run record from a summary.txt of check.py; unknown values stay empty. None when it is not a whole tier run."""
    head = re.match(r"check\.py (merge|medium|mega)\s+(\d{4}-\d\d-\d\d \d\d:\d\d)\s+HEAD (\w+)", text)
    total = re.search(r"^(merge|medium|mega): \d+ pass, (\d+) fail", text, re.M)
    if not head or not total:
        return None
    wall = re.search(r"^wall (\d+:\d\d)", text, re.M)
    load = re.search(r"\(load (\d+) on (\d+) cores\)", text)
    lines = [(m.group(1).strip(), parse_wall(m.group(2)))
             for m in re.finditer(r"^(\S[^\n]{15})\s(?:PASS|FAIL)\s+(\d+:\d\d)", text, re.M)]
    tests = re.search(r"^slowest sim tests[^\n]*\n((?:\s+[\d.]+ s [^\n]*\n?)+)", text, re.M)
    tests = [(n, float(s)) for s, n in re.findall(r"^\s+([\d.]+) s\s+([^\s(]+)", tests.group(1) if tests else "", re.M)]
    stamp = re.search(r"\d{8}-\d{6}", run_id)
    started = time.mktime(time.strptime(stamp.group(0), "%Y%m%d-%H%M%S") if stamp else
                          time.strptime(head.group(2), "%Y-%m-%d %H:%M"))
    r = run_record(run_id, head.group(1), parse_wall(wall.group(1)) if wall else None, total.group(2) == "0",
                   branch=R.MAIN if on_main else "",
                   load=(None, float(load.group(1))) if load else (None, None),
                   cores=int(load.group(2)) if load else None, lines=lines, tests=tests, started=int(started))
    r["head"] = head.group(3)
    green = re.search(r"^receipt: tree (\w+) is green", text, re.M)
    r["short_tree"] = green.group(1) if green else ""
    return r


def backfill(root, folders, tip=R.MAIN):
    """Rows for the past: run records from the summaries since SINCE (kept like live ones), then the missing rows."""
    main_runs = set()
    for folder in folders:
        folder = os.path.abspath(folder)
        on_main = os.sep + "worktrees" + os.sep not in folder
        for path in sorted(glob.glob(os.path.join(folder, "*", "summary.txt"))):
            run_id = os.path.basename(os.path.dirname(path))
            stamp = re.search(r"-(\d{8})-\d{6}", run_id)
            if not stamp or stamp.group(1) < SINCE.replace("-", ""):
                continue
            r = parse_summary(run_id, read_text(path), on_main)
            if r:
                if r["short_tree"]:
                    r["tree"] = R.git(root, "rev-parse", "--verify", "-q", r["short_tree"] + "^{tree}") or ""
                note_run(root, r)
                main_runs.add(run_id)
    rows = read_sheet(root)
    new = missing_rows(root, rows, read_runs(root), tip, note="ricostruito")
    write_sheet(root, sorted(rows + new, key=lambda r: (r["data"], r["ora"])))
    print(f"sheet: {len(main_runs)} summaries read, {len(new)} rows added")


if __name__ == "__main__":
    top = R.git(os.getcwd(), "rev-parse", "--show-toplevel")
    if sys.argv[1:] == ["latest"]:
        print("\n".join(latest_lines(read_sheet(top))))
    elif sys.argv[1:] == ["hook"]:
        flush(top)
    elif len(sys.argv) > 2 and sys.argv[1] == "backfill":
        backfill(top, sys.argv[2:])
    else:
        raise SystemExit(__doc__)
