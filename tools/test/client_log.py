"""Reads the summary a client prints with --perf-log at the end of a run, and compares two of them.

  python3 -I tools/test/client_log.py LOG              the numbers of one run
  python3 -I tools/test/client_log.py REF HEAD [--force]   REF against HEAD, metric by metric

A log is the output of `Rts.Client ... --perf-log` (COMMANDS.md). Runs at different GPU clocks are not compared: the laptop lowers the
clock when it is hot or idle, and the same frame then costs more ms. A gap of the mean clocks over CLOCK_LIMIT % refuses the comparison
(exit 2; --force prints it, marked); a log without a clock (another card, a client before R1) is compared and marked. Other conditions
that differ (window, vsync, driver, switches: the `perf-run:` line; since R3 the `power:` line, also refused) are listed. perf.py uses the same rules for its client loads.
Tests: tools/test/test_perf.py.
"""
import re
import sys

CLOCK_LIMIT = 10.0  # percent between the mean GPU clocks of two runs


def pairs(text):
    """'A=1/2 B=3' -> {'A': [1.0, 2.0], 'B': [3.0]}"""
    out = {}
    for tok in text.split():
        if "=" in tok:
            k, v = tok.split("=", 1)
            try:
                out[k] = [float(x) for x in v.rstrip("KB").split("/")]
            except ValueError:
                pass
    return out


def last(pattern, out):
    """The groups of the last match: the summary comes after the lines of every second, which have the same form."""
    found = None
    for found in re.finditer(pattern, out, re.M):
        pass
    return found.groups() if found else None


def parse(out):
    """The final summary of a client run: frame_ms, cpu_ms, gpu_ms, cpu:<stage>, gpu:<stage> (mean ms); since R1 also cpu_p50 / _p95 /
    _p99 (ms of a frame), driver_ms, loop:<unit loop>, frame_kb, gpu_mhz (mean clock) and the texts `run` (conditions); since R3 cpu_mhz (median of the main
    thread's core), cpu_c (highest temperature) and the text `power`, all when printed."""
    m = {}
    p = last(r"^perf: avg frame ([\d.]+) ms .*avg cpu ([\d.]+) ms", out)
    if p:
        m["frame_ms"], m["cpu_ms"] = float(p[0]), float(p[1])
    st = last(r"^stages ms: ([^|\n]*)(?:\| alloc ([\d.]+) KB/frame)?", out)
    if st:
        for k, v in pairs(st[0]).items():
            if v[0] >= 0.01:
                m["cpu:" + k] = v[0]
        if st[1]:
            m["frame_kb"] = float(st[1])
    for name, line, prefix in (("gpu_ms", "gpu ms", "gpu:"), ("driver_ms", "driver ms", None), ("loops_ms", "unit loops ms", "loop:")):
        g = last(r"^" + line + r": total=([\d.]+)(.*)$", out)
        if g:
            m[name] = float(g[0])
            if prefix:
                m.update({prefix + k: v[0] for k, v in pairs(g[1]).items()})
    f = last(r"^cpu frame ms: ([^|\n]*)", out)
    if f:
        m.update({"cpu_" + k: v[0] for k, v in pairs(f[0]).items() if k != "max"})
    c = last(r"^gpu clock MHz: .*\bmean=([\d.]+)", out)
    if c:
        m["gpu_mhz"] = float(c[0])
    for key, line in (("cpu_mhz", r"^main thread's core MHz: p50=([\d.]+)"), ("cpu_c", r"^main thread's core MHz: .*\| cpu temperature C: max=([\d.]+)")):
        v = last(line, out)
        if v:
            m[key] = float(v[0])
    w = last(r"^power: (.*)$", out)
    if w:
        m["power"] = w[0].strip()
    r = last(r"^perf-run: (.*)$", out)
    if r:
        m["run"] = r[0].strip()
    return m


def clock_gap(ref, head):
    """Percent between the mean GPU clocks (0 = equal), None when one of the two has none."""
    a, b = ref.get("gpu_mhz", 0.0), head.get("gpu_mhz", 0.0)
    return None if a <= 0 or b <= 0 else (max(a, b) / min(a, b) - 1) * 100


def clock_verdict(ref, head, limit=CLOCK_LIMIT):
    """(comparable, text): False = the clocks differ by more than `limit` percent, or the power states differ, or one of them changed
    during its run; the text is empty when there is nothing to say."""
    pa, pb = (re.sub(r"battery \d+ %", "battery", m.get("power", "")) for m in (ref, head))
    if "CHANGED" in pa + pb or (pa and pb and pa != pb):
        return False, f"power states differ: {ref.get('power')} and {head.get('power')}"
    gap = clock_gap(ref, head)
    if gap is None:
        return True, "GPU clock unknown on one side: the ms may come from different clocks"
    if gap > limit:
        return False, f"GPU clocks differ by {gap:.0f} % ({ref['gpu_mhz']:.0f} and {head['gpu_mhz']:.0f} MHz, limit {limit:g} %)"
    return True, ""


def condition_changes(ref, head):
    """The conditions (`perf-run:` fields) that only one side has: ['window 960x540', ...] of each."""
    a, b = ([f.strip() for f in m.get("run", "").split("|") if f.strip()] for m in (ref, head))
    return [f for f in a if f not in b], [f for f in b if f not in a]


def rows(ref, head, least=0.02):
    """[(key, ref, head)]: totals first, then what costs at least `least` on one side, the dearest first."""
    first = [k for k in ("gpu_mhz", "gpu_ms", "cpu_ms", "cpu_p50", "cpu_p95", "cpu_p99", "driver_ms", "loops_ms", "frame_ms", "frame_kb") if k in ref or k in head]
    first[1:1] = [k for k in ("cpu_mhz", "cpu_c") if k in ref or k in head]
    rest = sorted((k for k in set(ref) | set(head) if ":" in k and max(ref.get(k, 0.0), head.get(k, 0.0)) >= least),
                  key=lambda k: (k.split(":")[0], -max(ref.get(k, 0.0), head.get(k, 0.0))))
    return [(k, ref.get(k), head.get(k)) for k in first + rest]


def main(argv):
    files = [a for a in argv if a != "--force"]
    if len(files) not in (1, 2) or any(f.startswith("--") for f in files):
        print(__doc__)
        return 2
    runs = []
    for f in files:
        with open(f, encoding="utf-8", errors="replace") as fh:
            runs.append(parse(fh.read()))
        if "cpu_ms" not in runs[-1]:
            print(f"client_log: {f} has no summary (a run with --perf-log prints it when it ends)")
            return 2
    if len(runs) == 1:
        print(runs[0].get("run", "no perf-run line (a client before R1)"))
        for k, v, _ in rows(runs[0], {}):
            print(f"  {k:<26}{v:>10.3f}")
        return 0
    ok, text = clock_verdict(*runs)
    if not ok and "--force" not in argv:
        print(f"client_log: not compared, {text}; --force prints the numbers anyway")
        return 2
    if text:
        print(("NOT COMPARABLE: " if not ok else "marked: ") + text)
    for side, fields in zip(("ref", "head"), condition_changes(*runs)):
        if fields:
            print(f"only in {side}: " + " | ".join(fields))
    print(f"  {'':<26}{'ref':>10}{'head':>10}   delta")
    for k, a, b in rows(*runs):
        delta = f"{(b / a - 1) * 100:+.1f} %" if a and b is not None else "-"
        print(f"  {k:<26}{'-' if a is None else f'{a:.3f}':>10}{'-' if b is None else f'{b:.3f}':>10}   {delta}")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
