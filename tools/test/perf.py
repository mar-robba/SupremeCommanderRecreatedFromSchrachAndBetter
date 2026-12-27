"""Performance history (Roadmap 2 A5): tick cost per stage and allocations of three standard loads, flags by name.

  python3 -I tools/test/perf.py [--base REF] [--runs 3] [--loads units2000,armies8,ai8] [--client] [--record] [--plot]
                                [--no-build] [--tree DIR] [--work DIR] [--max-busy CORES] [--wait SECONDS] [--force]

Loads (Rts.Bench, Release, BENCH_WARMUP=1): units2000 = `2000 300 4`, armies8 = `700 400 4 1024 8`,
ai8 = `ai 40 1024 42 hard 4 8 plains` (4 sim threads: with all 16 the p50 of one binary swung
1.86-2.48 ms over six runs, with 4 within 1 %); one more BENCH_ALLOC=1 run per load and side gives KB/tick (total, per stage).
--client adds the client's CPU / GPU stage ms at 1920x1080 without vsync (CLIENT_LOADS): vk-demo = the fixed demo scene,
vk-crowd5k = 5,000 marching units from 110 u, both on Vulkan. A side whose mean GPU clock differs by more than 10 % from the reference is not compared
(tools/test/client_log.py). Rows named `client` (with vsync), `client-novsync`
and `crowd5k` (OpenGL) in the history are older loads: kept, never compared with these.
--base REF: a copy of REF (git archive) and the branch's build both run from one folder (--work, default
<tmp>/rts-perf: the repo volume is FUSE, DEV_GUIDE "Perf check"), interleaved (ABBA), --runs times each; the median
per metric is compared. --base last = the commit of the newest row of docs/perf/history.csv, run interleaved the same way
(the nightly form: drift-proof, and on main "what changed since the last recorded merge"). Without --base the reference
is the median of the last 3 rows of docs/perf/history.csv, recorded at another time: the machine drifts between sessions
(big stages 6-20 % faster, small ones swinging), so that comparison scales the reference by head tick p50 / reference tick
p50 first (only the shares of the tick are compared; the tick itself never flags) and is the fallback, not the check.
Flag: a stage's median (p50) ms per tick (mean when the reference has no p50 line: a bench before A5) more than 10 % AND
more than 0.05 ms above the reference AND with a reference of at least STAGE_SHARE % of the reference tick p50 (small
stages are noise: a 0.05 ms stage swung +60-110 % with no change), or the tick p50, KB/tick, AI ms per army, client ms
more than 10 % AND more than a floor above the reference (FLOORS). Load check: the CPU used by OTHER processes (/proc/stat minus our children) before
the start (waits --wait s, then refuses) and during each run (a noisy run is repeated twice, then kept and marked).
--record appends one row per load to docs/perf/history.csv (refused when a run was noisy, unless --force);
The state of the machine (mains or battery, power profile) is read before and after and written in the column `power`: on
battery nothing is measured (exit 2, --force measures anyway), a change on the way is exit 2 too, and history rows of
another or of unknown state are printed as NOT COMPARED.
--plot writes docs/perf/history.png (the last 20 rows per load). Exit 0 = no flag, 1 = flags, 2 = cannot measure.
The last line `PERF: ...` is the summary (the nightly line of check.py shows it). Docs: docs/perf/README.md,
DEV_GUIDE "Perf check"; tests: tools/test/test_perf.py.
"""
import csv
import os
import re
import resource
import shutil
import statistics
import struct
import subprocess
import sys
import tempfile
import time

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))  # python3 -I leaves the script's folder out
import client_log
import zlib

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
HISTORY = os.path.join(ROOT, "docs", "perf", "history.csv")
PLOT = os.path.join(ROOT, "docs", "perf", "history.png")
BENCH_BIN = os.path.join("tools", "Rts.Bench", "bin", "Release", "net10.0")
CLIENT_BIN = os.path.join("src", "Rts.Client", "bin", "Release", "net10.0")
LOADS = {"units2000": ["2000", "300", "4"], "armies8": ["700", "400", "4", "1024", "8"],
         "ai8": ["ai", "40", "1024", "42", "hard", "4", "8", "plains"]}
CLIENT_ARGS = ["--perf-log", "--novsync", "--nosound", "--frames", "600", "--size", "1920x1080"]
# (R1) client loads. A new scene or a new condition is a new NAME: rows of one name in the history are always comparable.
CLIENT_LOADS = {"vk-demo": ["--gfx", "vk", "--demo"], "vk-crowd5k": ["--gfx", "vk", "--scene", "crowd:march", "--camera", "256,256,110"]}
OLD_CLIENTS = ("client", "client-novsync", "crowd5k")  # with vsync before R1, on OpenGL before VK8: only drawn in the chart
NOT_RECORDED = ("loop:",)  # client metrics left out of the history (25 more columns)
THRESHOLD = 10.0  # percent
STAGE_SHARE = 5.0  # percent: a sim stage flags only when its reference is at least this share of the reference tick p50
# floor (absolute rise that must also be passed) per metric kind; None = stored, never flagged
FLOORS = (("tick_p50", 0.02), ("alloc_kb", 1.0), ("ai_ms", 0.005), ("cpu_ms", 0.05), ("gpu_ms", 0.05), ("frame_kb", 1.0),
          ("alloc_", 0.5), ("cpu:", 0.05), ("gpu:", 0.05), ("_p50", 0.05))
UNKNOWN = "n/a"
FIRST_COLS = ["commit", "date", "load", "runs", "noisy", "busy", "power", "hash", "tick_avg", "tick_p50", "tick_p95",
              "alloc_kb", "ai_ms", "ai_max_ms", "frame_ms", "cpu_ms", "gpu_ms"]


# ---------------------------------------------------------------- pure parts (tests: tools/test/test_perf.py)

def parse_bench(out):
    """Metrics of one Rts.Bench run (default mode or `ai`): tick_avg/p50/p95, <Stage>_avg/_p50/_p95, alloc_kb,
    alloc_<Stage>, ai_ms (mean over armies of 'AI cost avg'), ai_max_ms, and 'hash' (a string)."""
    m = {}
    t = re.search(r"^tick ms: avg=([\d.]+) p50=([\d.]+) p95=([\d.]+)", out, re.M) or \
        re.search(r"^sim tick ms: avg ([\d.]+) p50 ([\d.]+) p95 ([\d.]+)", out, re.M)
    if t:
        m["tick_avg"], m["tick_p50"], m["tick_p95"] = (float(x) for x in t.groups())
    full = re.search(r"stages avg/p50/p95 ms: (.*)$", out, re.M)
    if full:
        for k, v in client_log.pairs(full.group(1)).items():
            m[k + "_avg"], m[k + "_p50"], m[k + "_p95"] = (v + [0.0, 0.0])[:3]
    else:  # a bench built before (A5): the 2-decimal means only
        s = re.search(r"stages avg/max ms: ([^|\n]*)", out)
        for k, v in (client_log.pairs(s.group(1)).items() if s else ()):
            m[k + "_avg"] = v[0]
    a = re.search(r"\| alloc ([\d.]+) KB/tick", out)
    if a:
        m["alloc_kb"] = float(a.group(1))
    by = re.search(r"alloc KB/tick by stage: (.*)$", out, re.M)
    for k, v in (client_log.pairs(by.group(1)).items() if by else ()):
        m["alloc_" + k] = v[0]
    ai = [float(x) for x in re.findall(r"AI cost avg ([\d.]+) ms/tick", out)]
    if ai:
        m["ai_ms"], m["ai_max_ms"] = sum(ai) / len(ai), max(ai)
    h = re.search(r"hash[= ]([0-9A-F]{16})\b", out)
    if h:
        m["hash"] = h.group(1)
    return m


def is_client(load):
    return load in CLIENT_LOADS or load in OLD_CLIENTS


def median_metrics(runs):
    """Per-key median over runs; a stage missing from a run (under the print threshold) counts as 0."""
    keys = sorted({k for r in runs for k, v in r.items() if isinstance(v, float)})
    return {k: statistics.median(r.get(k, 0.0) for r in runs) for k in keys}


def floor_of(key):
    for kind, fl in FLOORS:
        if key == kind or (kind.endswith(("_", ":")) and key.startswith(kind)) or (kind.startswith("_") and key.endswith(kind)):
            return fl
    return None


def stage_stat(ref):
    """'_p50' when the reference has per-stage p50 values, else '_avg' (a base built before A5 prints only means).
    The p50 is the flag's statistic: the mean of a 300-400-tick load swings 10-20 % with a few preempted ticks."""
    return "_p50" if any(k.endswith("_p50") and k != "tick_p50" for k in ref) else "_avg"


def is_stage(key):
    """A per-stage sim time (<Stage>_p50 / <Stage>_avg), not the tick."""
    return key.endswith(("_p50", "_avg")) and not key.startswith("tick_")


def drift_scaled(ref, head):
    """The reference of a history comparison scaled to the head's machine speed: every time in it multiplied by head tick
    p50 / reference tick p50 (allocations are not times). What is left to compare is the shares of the tick: the machine
    drifting between two sessions (6-20 % on the big stages) moves the whole tick, a regressed stage moves its share."""
    rt, ht = ref.get("tick_p50", 0.0), head.get("tick_p50", 0.0)
    if rt <= 0 or ht <= 0:
        return dict(ref)
    f = ht / rt
    return {k: (v if k.startswith("alloc_") else v * f) for k, v in ref.items()}


def flags(ref, head, threshold=THRESHOLD, share=STAGE_SHARE, normalise=False):
    """[(key, ref, head, pct)] of the flagged metrics, the worst first: head > ref by more than threshold % and more
    than the key's floor. A sim stage also needs a reference of at least `share` % of the reference tick (a key only in
    head counts its share of the head tick: a new stage that costs that much). Stages compare their p50, or their mean
    on both sides when the reference has no p50 (stage_stat). normalise = a reference recorded at another time: see
    drift_scaled (the tick then equals the reference by construction and never flags)."""
    if normalise:
        ref = drift_scaled(ref, head)
    out = []
    avg = stage_stat(ref) == "_avg"
    tk_ref = ref.get("tick_avg" if avg else "tick_p50", 0.0)
    tk_head = head.get("tick_avg" if avg else "tick_p50", 0.0)
    for k, h in head.items():
        fl = floor_of(k)
        if avg and k != "tick_avg" and k.endswith("_avg"):
            fl = floor_of(k[:-4] + "_p50")
        elif avg and k != "tick_p50" and k.endswith("_p50"):
            fl = None
        if fl is None:
            continue
        r = ref.get(k, 0.0)
        if is_stage(k):
            base_v, base_t = (r, tk_ref) if k in ref else (h, tk_head)
            if base_t <= 0 or base_v < base_t * share / 100.0:
                continue
        if h - r > fl and h > r * (1 + threshold / 100.0):
            out.append((k, r, h, (h / r - 1) * 100 if r > 0 else float("inf")))
    return sorted(out, key=lambda f: -f[3])


def history_ref(rows, load, last=3):
    """Median per key of the last `last` rows of a load in the history (floats only)."""
    mine = [r for r in rows if r.get("load") == load][-last:]
    vals = {}
    for r in mine:
        for k, v in r.items():
            if k in ("commit", "date", "load", "hash", "power") or v in ("", None):
                continue
            try:
                vals.setdefault(k, []).append(float(v))
            except ValueError:
                pass
    return {k: statistics.median(v) for k, v in vals.items()}


def last_history_commit(rows, exists=None):
    """The commit of the newest history row, '+dirty' removed, when `exists(sha)` (default: git knows it) else None."""
    def known(sha):
        return subprocess.run(["git", "rev-parse", "--verify", "-q", sha + "^{commit}"], cwd=ROOT,
                              stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL).returncode == 0
    for r in reversed(rows):
        sha = (r.get("commit") or "").replace("+dirty", "")
        if sha and sha != "nogit":
            return sha if (exists or known)(sha) else None
    return None


def supply(supplies):
    """'mains', 'battery N %' or 'n/a' from (type, scope, online, capacity) of every power supply (the client's
    Rendering/MachineState.cs has the same rule). The battery of a mouse has scope Device and says nothing."""
    mine = [s for s in supplies if s[1] != "Device"]
    if any(s[0] != "Battery" and s[2] == "1" for s in mine):
        return "mains"
    battery = [s[3] for s in mine if s[0] == "Battery"]
    if battery or any(s[0] == "Mains" for s in mine):
        return f"battery {(battery or ['0'])[-1] or '0'} %"
    return UNKNOWN


def state_key(state):
    """What two states are compared by: a battery that lost one percent is the same state."""
    return re.sub(r"^battery \d+ %", "battery", state or "")


def history_state(rows, load, state):
    """(rows to compare with, reason): the rows of this load recorded in this state; when there is none, all of them and
    why they are not compared. A state that is not known (rows before R3) equals no other, not even itself."""
    mine = [r for r in rows if r.get("load") == load]
    same = [r for r in mine if UNKNOWN not in state and state_key(r.get("power")) == state_key(state)]
    if same or not mine:
        return same, ""
    seen = sorted({r.get("power") or "unknown" for r in mine[-3:]})
    return mine, f"power state differs: now {state}, the rows {', '.join(seen)}"


def busy_check(others, max_busy):
    """(ok, text) for the cores used by other processes."""
    ok = others <= max_busy
    return ok, f"other processes use {others:.1f} cores (limit {max_busy:g})" + ("" if ok else ": timings would be noise")


def merge_header(old, rows):
    cols = list(FIRST_COLS)
    for c in list(old) + [k for r in rows for k in r]:
        if c not in cols:
            cols.append(c)
    return cols


# ---------------------------------------------------------------- machine load

HZ = os.sysconf("SC_CLK_TCK")


def machine_state():
    """'mains, profile performance': beside every number (owner, 2026-12-23). What the system does not say is n/a."""
    def text(*p):
        try:
            with open(os.path.join("/sys/class/power_supply", *p)) as f:
                return f.read().strip()
        except OSError:
            return ""
    try:
        names = sorted(os.listdir("/sys/class/power_supply"))
    except OSError:
        names = []
    try:
        p = subprocess.run(["powerprofilesctl", "get"], stdout=subprocess.PIPE, stderr=subprocess.DEVNULL, text=True, timeout=5)
        profile = p.stdout.strip() if p.returncode == 0 else ""
    except (OSError, subprocess.TimeoutExpired):
        profile = ""
    return f"{supply([tuple(text(n, k) for k in ('type', 'scope', 'online', 'capacity')) for n in names])}, profile {profile or UNKNOWN}"


def _busy_jiffies():
    v = [int(x) for x in open("/proc/stat").readline().split()[1:9]]
    return sum(v) - v[3] - v[4]  # minus idle and iowait


def _children_cpu():
    r = resource.getrusage(resource.RUSAGE_CHILDREN)
    return r.ru_utime + r.ru_stime


class Meter:
    """Average cores used by processes other than our children between start() and stop()."""

    def start(self):
        self.j, self.c, self.t = _busy_jiffies(), _children_cpu(), time.time()
        return self

    def stop(self):
        wall = max(1e-3, time.time() - self.t)
        return max(0.0, ((_busy_jiffies() - self.j) / HZ - (_children_cpu() - self.c)) / wall)


def sample_others(secs=3.0):
    m = Meter().start()
    time.sleep(secs)
    return m.stop()


def wait_quiet(max_busy, wait_s):
    """Samples the other processes' load until it is at most max_busy or wait_s passed: (others, seconds waited)."""
    waited, others = 0.0, sample_others()
    while others > max_busy and waited < wait_s:
        time.sleep(10)
        waited += 13
        others = sample_others()
    return others, waited


# ---------------------------------------------------------------- copies, builds, runs

def sh(cmd, cwd, env=None, timeout=3600):
    p = subprocess.run(cmd, cwd=cwd, env=dict(os.environ, **(env or {})), stdout=subprocess.PIPE,
                       stderr=subprocess.STDOUT, text=True, timeout=timeout)
    return p.returncode, p.stdout


def build(tree, client):
    locked = os.path.exists(os.path.join(tree, ".git")) and os.path.exists(os.path.join(tree, "tools", "agents", "dn.sh"))
    pre = ["bash", os.path.join("tools", "agents", "dn.sh")] if locked else ["dotnet"]
    env = {"MSBUILDDISABLENODEREUSE": "1", "DOTNET_CLI_USE_MSBUILD_SERVER": "0"}
    for proj in [os.path.join("tools", "Rts.Bench")] + ([os.path.join("src", "Rts.Client")] if client else []):
        for attempt in range(2):  # "Internal CLR error (0x80131506)" now and then: build again
            code, out = sh(pre + ["build", "-c", "Release", proj], tree, env)
            if code == 0:
                break
        if code != 0:
            err = re.search(r"^.*: error \w+:.*$", out, re.M)
            raise RuntimeError(f"build of {proj} in {tree} failed: {err.group(0)[-120:] if err else out[-200:]}")


def base_copy(work, ref, client, no_build):
    sha = subprocess.run(["git", "rev-parse", ref], cwd=ROOT, stdout=subprocess.PIPE, text=True, check=True).stdout.strip()
    d = os.path.join(work, "base-" + sha[:12])
    if not os.path.exists(os.path.join(d, "Rts.slnx")):
        os.makedirs(d, exist_ok=True)
        arc = subprocess.Popen(["git", "archive", sha], cwd=ROOT, stdout=subprocess.PIPE)
        subprocess.run(["tar", "-x", "-C", d], stdin=arc.stdout, check=True)
        arc.wait()
    if not no_build or not os.path.exists(os.path.join(d, BENCH_BIN, "Rts.Bench.dll")):
        build(d, client)
    return d, sha[:10]


def head_copy(work, tree, client, no_build):
    if not no_build:
        build(tree, client)
    d = os.path.join(work, "head")
    shutil.rmtree(d, ignore_errors=True)
    for rel in ["data", BENCH_BIN] + ([CLIENT_BIN] if client else []):
        shutil.copytree(os.path.join(tree, rel), os.path.join(d, rel))
    return d


def commit_of(tree):
    try:
        sha = subprocess.run(["git", "rev-parse", "--short=10", "HEAD"], cwd=tree, stdout=subprocess.PIPE,
                             stderr=subprocess.DEVNULL, text=True, check=True).stdout.strip()
        dirty = subprocess.run(["git", "status", "--porcelain", "--untracked-files=no"], cwd=tree,
                               stdout=subprocess.PIPE, text=True).stdout.strip()
        return sha + ("+dirty" if dirty else "")
    except (subprocess.CalledProcessError, FileNotFoundError):
        return "nogit"


class NoSuchLoad(RuntimeError):
    """This client cannot run the load (older than its scene): the load is n/a, the others are measured."""


def run_once(where, load, work, alloc=False):
    if load in CLIENT_LOADS:
        cmd = ["dotnet", os.path.join(CLIENT_BIN, "Rts.Client.dll")] + CLIENT_LOADS[load] + CLIENT_ARGS + ["--screenshot", os.path.join(work, "client.png")]
        env = {}
    else:
        cmd = ["dotnet", os.path.join(BENCH_BIN, "Rts.Bench.dll")] + LOADS[load]
        env = {"BENCH_WARMUP": "1", "BENCH_ALLOC": "1" if alloc else "0"}
    m = Meter().start()
    code, out = sh(cmd, where, env, timeout=900)
    others = m.stop()
    if code != 0:
        raise RuntimeError(f"{load} in {where} exited {code}: {out.strip().splitlines()[-1:] or ['no output']}")
    if load not in CLIENT_LOADS:
        return parse_bench(out), others
    m = client_log.parse(out)
    if "run" not in m and load != "vk-demo":  # it does not know the scene: it would measure another one
        raise NoSuchLoad(f"{load}: the client in {where} is older than R1 and has no such scene")
    return m, others


def measure(sides, order, loads, runs, work, max_busy, wait, force):
    """Every load, the sides interleaved: (metrics per side and load, allocations, noisy runs, most cores used by others,
    {load: why it is n/a}). Any other failure of a run ends the measure."""
    res, allocs = {s: {l: [] for l in loads} for s in order}, {s: {} for s in order}
    noisy, worst, missing = [], 0.0, {}
    for load in loads:
        try:
            for r in range(runs):
                for s in (order if r % 2 == 0 else order[::-1]):
                    for attempt in range(3):
                        if attempt:  # the run was noisy: wait for a quiet machine before the next try
                            wait_quiet(max_busy, wait)
                        m, o = run_once(sides[s], load, work)
                        if o <= max_busy or force:
                            break
                    worst = max(worst, o)
                    if o > max_busy:
                        noisy.append(f"{load}/{s}")
                    res[s][load].append(m)
            if load not in CLIENT_LOADS:
                for s in order:
                    allocs[s][load] = run_once(sides[s], load, work, alloc=True)[0]
        except NoSuchLoad as e:
            missing[load] = str(e)
            noisy = [n for n in noisy if not n.startswith(load + "/")]
    return res, allocs, noisy, worst, missing


# ---------------------------------------------------------------- history and chart

def read_history(path):
    if not os.path.exists(path):
        return [], []
    with open(path, newline="") as f:
        r = csv.DictReader(f)
        return list(r.fieldnames or []), list(r)


def append_history(path, new_rows):
    header, rows = read_history(path)
    cols = merge_header(header, new_rows)
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w", newline="") as f:
        w = csv.DictWriter(f, fieldnames=cols, restval="", lineterminator="\n")
        w.writeheader()
        for r in rows + new_rows:
            w.writerow({k: (f"{v:.4g}" if isinstance(v, float) else v) for k, v in r.items()})


# 3x5 pixel font: 5 rows of 3 bits (4 = left column) per glyph
_FONT = dict(zip("0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ.-:%/+_()= ", (
    "75557", "26227", "71747", "71317", "55711", "74717", "74757", "71122", "75757", "75717",
    "25755", "65656", "34443", "65556", "74647", "74644", "34553", "55755", "72227", "11152", "55655", "44447",
    "57755", "65555", "25552", "65644", "25563", "65655", "34216", "72222", "55557", "55552", "55775", "55255",
    "55222", "71247", "00002", "00700", "02020", "51245", "11244", "02720", "00007", "12221", "42224", "07070", "00000")))
_COLORS = ((30, 30, 30), (31, 119, 180), (230, 120, 20), (44, 160, 44), (214, 39, 40), (148, 103, 189))


class Canvas:
    def __init__(self, w, h):
        self.w, self.h, self.px = w, h, bytearray([255]) * (w * h * 3)

    def dot(self, x, y, c, r=1):
        for yy in range(int(y) - r + 1, int(y) + r):
            for xx in range(int(x) - r + 1, int(x) + r):
                if 0 <= xx < self.w and 0 <= yy < self.h:
                    i = (yy * self.w + xx) * 3
                    self.px[i:i + 3] = bytes(c)

    def line(self, x0, y0, x1, y1, c, r=1):
        n = int(max(abs(x1 - x0), abs(y1 - y0))) + 1
        for i in range(n + 1):
            self.dot(x0 + (x1 - x0) * i / n, y0 + (y1 - y0) * i / n, c, r)

    def text(self, x, y, s, c=(0, 0, 0), k=2):
        for ch in s.upper():
            g = _FONT.get(ch, _FONT[" "])
            for row in range(5):
                for col in range(3):
                    if int(g[row]) & (4 >> col):
                        for dy in range(k):
                            for dx in range(k):
                                self.dot(x + col * k + dx, y + row * k + dy, c)
            x += 4 * k

    def save(self, path):
        raw = b"".join(b"\x00" + bytes(self.px[y * self.w * 3:(y + 1) * self.w * 3]) for y in range(self.h))

        def chunk(t, d):
            return struct.pack(">I", len(d)) + t + d + struct.pack(">I", zlib.crc32(t + d) & 0xFFFFFFFF)
        with open(path, "wb") as f:
            f.write(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", self.w, self.h, 8, 2, 0, 0, 0))
                    + chunk(b"IDAT", zlib.compress(raw, 9)) + chunk(b"IEND", b""))


def plot(rows, path, last=20):
    loads = [l for l in list(LOADS) + list(OLD_CLIENTS) + list(CLIENT_LOADS) if any(r.get("load") == l for r in rows)]
    W, PH = 760, 190
    cv = Canvas(W, max(1, len(loads)) * PH)
    for p, load in enumerate(loads):
        mine = [r for r in rows if r.get("load") == load][-last:]
        top = p * PH
        f = lambda r, k: float(r[k]) if r.get(k) not in (None, "") else None
        main = "gpu_ms" if is_client(load) else "tick_avg"
        stage_keys = [k for k in mine[-1] if (k.startswith(("gpu:", "cpu:")) if is_client(load) else k.endswith("_avg") and k != "tick_avg")]
        stages = sorted((k for k in stage_keys if f(mine[-1], k) is not None), key=lambda k: -f(mine[-1], k))[:4]
        if is_client(load):
            stages = ["cpu_ms"] + stages[:3]
        series = [main] + stages
        ymax = max([f(r, k) or 0 for r in mine for k in series] + [0.01]) * 1.1
        x0, x1, y0, y1 = 60, W - 200, top + 26, top + PH - 30
        cv.line(x0, y1, x1, y1, (170, 170, 170))
        cv.line(x0, y0, x0, y1, (170, 170, 170))
        last_row = mine[-1]
        title = f"{load} ms per " + ("frame" if is_client(load) else "tick")
        if f(last_row, "alloc_kb") is not None:
            title += f"  alloc {f(last_row, 'alloc_kb'):.1f} kb/tick"
        cv.text(x0, top + 6, title + f"  last {len(mine)}")
        cv.text(4, y0, f"{ymax:.2f}", (90, 90, 90))
        cv.text(4, y1 - 10, "0", (90, 90, 90))
        cv.text(x0, y1 + 8, last_row["commit"][:7] if len(mine) == 1 else mine[0]["commit"][:7], (90, 90, 90))
        if len(mine) > 1:
            cv.text(x1 - 56, y1 + 8, last_row["commit"][:7], (90, 90, 90))
        for si, k in enumerate(series):
            c = _COLORS[si % len(_COLORS)]
            pts = [(x0 + (x1 - x0) * (i / max(1, len(mine) - 1) if len(mine) > 1 else 0.5), y1 - (y1 - y0) * f(r, k) / ymax)
                   for i, r in enumerate(mine) if f(r, k) is not None]
            for a, b in zip(pts, pts[1:]):
                cv.line(a[0], a[1], b[0], b[1], c, 1 if si else 2)
            for q in pts:
                cv.dot(q[0], q[1], c, 3)
            name = k.replace("_avg", "").replace("_ms", "")
            cv.dot(x1 + 18, y0 + 6 + si * 22, c, 5)
            v = f(last_row, k)
            cv.text(x1 + 28, y0 + 1 + si * 22, f"{name[:12]} {v:.2f}" if v is not None else name[:12])
    cv.save(path)


# ---------------------------------------------------------------- main

def _rel(p):
    r = os.path.relpath(p, ROOT)
    return p if r.startswith('..') else r


def fmt_row(name, r, h, kb=False):
    d = f"{(h / r - 1) * 100:+6.1f}" if r else "   new"
    return f"  {name:<22}{r:9.{1 if kb else 3}f}{h:9.{1 if kb else 3}f} {d} %"


def main(argv):
    sys.stdout.reconfigure(line_buffering=True)  # progress lines reach a log file at once
    opts = {"--base": None, "--runs": "3", "--loads": ",".join(LOADS), "--tree": ROOT, "--max-busy": "1.5",
            "--wait": "60", "--work": os.path.join(tempfile.gettempdir(), "rts-perf"), "--history": HISTORY,
            "--threshold": str(THRESHOLD), "--plot-file": PLOT}
    flagset = {"--client", "--record", "--plot", "--no-build", "--force"}
    on = set()
    i = 0
    while i < len(argv):
        a = argv[i]
        if a in flagset:
            on.add(a)
        elif a in opts and i + 1 < len(argv):
            opts[a] = argv[i + 1]
            i += 1
        else:
            print(__doc__)
            print(f"PERF: n/a, unknown option {a}")
            return 2
        i += 1
    loads = [l for l in opts["--loads"].split(",") if l]
    if "--client" in on:
        loads += [l for l in CLIENT_LOADS if l not in loads]
    bad = [l for l in loads if l not in LOADS and l not in CLIENT_LOADS]
    if bad:
        print(f"PERF: n/a, unknown load {bad[0]} (loads: {', '.join([*LOADS, *CLIENT_LOADS])})")
        return 2
    runs, max_busy, base = int(opts["--runs"]), float(opts["--max-busy"]), opts["--base"]
    header, hist = read_history(opts["--history"])
    if base == "last":  # the commit of the newest history row, run interleaved; none usable = the history numbers
        base = last_history_commit(hist)
        if not base:
            print("perf: --base last: no commit of the history is known to git, comparing with the history numbers")
    tree, work = os.path.abspath(opts["--tree"]), os.path.abspath(opts["--work"])
    client = any(l in CLIENT_LOADS for l in loads)

    # load check before anything (a build would disturb the other agent's timings as theirs disturb ours)
    others, waited = wait_quiet(max_busy, 0 if "--force" in on else float(opts["--wait"]))
    ok, text = busy_check(others, max_busy)
    with open("/proc/loadavg") as f:
        la = f.read().split()[0]
    state = machine_state()
    print(f"perf: {text}, load average {la}" + (f", waited {waited:.0f} s" if waited else "") + f"; power: {state}")
    if state.startswith("battery") and "--force" not in on:
        print(f"PERF: n/a, on battery ({state}): the clocks are not those of the other numbers; retry on mains or --force")
        return 2
    if not ok and "--force" not in on:
        print(f"PERF: n/a, machine busy: other processes use {others:.1f} cores (limit {max_busy:g}); retry later or --force")
        return 2

    os.makedirs(work, exist_ok=True)
    try:
        sides = {"head": head_copy(work, tree, client, "--no-build" in on)}
        if base:
            sides["base"], base_sha = base_copy(work, base, client, "--no-build" in on)
    except (RuntimeError, subprocess.CalledProcessError, OSError) as e:
        print(f"PERF: n/a, {str(e)[:160]}")
        return 2
    head_commit = commit_of(tree)
    order = ["base", "head"] if base else ["head"]
    t0 = time.time()
    try:
        res, allocs, noisy, worst, missing = measure(sides, order, loads, runs, work, max_busy, float(opts["--wait"]), "--force" in on)
    except (RuntimeError, subprocess.TimeoutExpired) as e:
        print(f"PERF: n/a, {str(e)[:160]}")
        return 2

    state_end = machine_state()
    changed = state_key(state_end) != state_key(state)
    if changed:
        print(f"perf: power CHANGED during the runs: {state} -> {state_end}")
        state = f"changed: {state} -> {state_end}"

    for why in missing.values():
        print(f"PERF: n/a, {why}")
    loads = [l for l in loads if l not in missing]
    if not loads:
        return 2

    # medians, references, flags
    med = {s: {l: median_metrics(res[s][l]) for l in loads} for s in order}
    for s in order:
        for l, a in allocs[s].items():
            med[s][l].update({k: v for k, v in a.items() if k.startswith("alloc") and isinstance(v, float)})
    if base:
        refs, against = {l: med["base"][l] for l in loads}, f"base {base} {base_sha}"
        other_state = {}
    else:
        same = {l: history_state(hist, l, state) for l in loads}
        other_state = {l: why for l, (_, why) in same.items() if why}
        refs, against = {l: history_ref(same[l][0], l) for l in loads}, "the median of the last 3 history rows (shares of the tick)"
    clocks = {l: client_log.clock_verdict(refs[l], med["head"][l]) for l in loads if l in CLIENT_LOADS and refs[l]}
    clocks.update({l: (False, why) for l, why in other_state.items()})
    apart = [l for l, (same, _) in clocks.items() if not same]  # other GPU clocks or power state: printed, never flagged
    allflags = [(l, *f) for l in loads if refs[l] and l not in apart for f in flags(refs[l], med["head"][l], float(opts["--threshold"]), normalise=not base)]

    print(f"perf: head {head_commit} vs {against}; {runs} runs per side, {time.time() - t0:.0f} s; "
          f"others used up to {worst:.1f} cores" + (f"; NOISY runs kept: {', '.join(noisy)}" if noisy else ""))
    if allflags:
        print(f"FLAGGED (> +{float(opts['--threshold']):g} % and > the floor; stages: reference >= {STAGE_SHARE:g} % of the tick):")
        for l, k, r, h, pct in allflags:
            print(f"  {l} {k}: {r:.3f} -> {h:.3f} ({pct:+.1f} %)")
    for l in loads:
        ref, h = refs[l], med["head"][l]
        hashes = {res[s][l][0].get("hash", "-") for s in order} if l not in CLIENT_LOADS else set()
        print(f"  {l + (f' (hash {chr(47).join(sorted(hashes))})' if hashes else ''):<22}{'ref':>9}{'head':>9}   delta")
        if not ref:
            print("  (no reference: empty history)")
        if clocks.get(l, (True, ""))[1]:
            print(f"  ({'NOT COMPARED: ' if l in apart else 'marked: '}{clocks[l][1]})")
        st = stage_stat(ref) if ref else "_p50"
        keys = ["gpu_ms", "cpu_ms"] if l in CLIENT_LOADS else ["tick_p50", "tick_avg"]
        stage = sorted((k for k in h if (k.startswith(("cpu:", "gpu:")) if l in CLIENT_LOADS else k.endswith(st) and not k.startswith("tick_"))),
                       key=lambda k: -max(h.get(k, 0), ref.get(k, 0)))
        for k in keys + [k for k in stage if max(h.get(k, 0), ref.get(k, 0)) >= 0.02][:8]:
            print(fmt_row(k if k.startswith("tick_") else k.replace(st, ""), ref.get(k, 0.0), h.get(k, 0.0)))
        for k in ("alloc_kb", "ai_ms"):
            if k in h:
                print(fmt_row(k, ref.get(k, 0.0), h[k], kb=k == "alloc_kb"))

    rc = 1 if allflags else 0
    if "--record" in on:
        if (noisy or changed) and "--force" not in on:
            print(f"perf: not recorded: {'noisy runs' if noisy else 'the power state changed'} (--force records anyway)")
        else:
            date = time.strftime("%Y-%m-%d %H:%M")
            rows = []
            for l in loads:
                row = {"commit": head_commit, "date": date, "load": l, "runs": runs, "noisy": len([n for n in noisy if n.startswith(l + "/head")]),
                       "busy": round(worst, 2), "power": state, "hash": res["head"][l][0].get("hash", "")}
                row.update({k: round(v, 4) for k, v in med["head"][l].items() if not k.startswith(NOT_RECORDED)})
                rows.append(row)
            append_history(opts["--history"], rows)
            print(f"perf: recorded {len(rows)} rows in {_rel(opts['--history'])}")
    if "--plot" in on:
        plot(read_history(opts["--history"])[1], opts["--plot-file"])
        print(f"perf: chart {_rel(opts['--plot-file'])}")
    if noisy and "--force" not in on:
        print(f"PERF: n/a, machine busy during {len(noisy)} runs (others up to {worst:.1f} cores): "
              + (f"{len(allflags)} flags not trusted" if allflags else "numbers not trusted") + "; retry later or --force")
        return 2
    if changed and "--force" not in on:
        print(f"PERF: n/a, the power state {state}: take the numbers again")
        return 2
    if apart and not allflags:
        print(f"PERF: n/a, {', '.join(apart)} not compared: {clocks[apart[0]][1]}; retry later, no flag in the other loads")
        return 2
    if allflags:
        print("PERF: " + f"{len(allflags)} flagged: " + ", ".join(f"{l} {k.replace('_p50', '').replace('_avg', '')} {p:+.0f}%" for l, k, _, _, p in allflags[:4]))
    elif not any(refs.values()) and "--record" not in on:
        print(f"PERF: n/a, nothing to compare with: no rows of these loads in {_rel(opts['--history'])} (use --base main)")
        return 2
    else:
        print(f"PERF: ok, {len(loads)} loads x {runs} runs, no stage > +{float(opts['--threshold']):g} % vs "
              + (f"base {base}" if base else "history") + (" (NOISY)" if noisy else ""))
    return rc


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
