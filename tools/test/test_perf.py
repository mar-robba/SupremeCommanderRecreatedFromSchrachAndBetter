"""Unit tests of the pure parts of tools/test/perf.py (A5): no dotnet, no machine load.
python3 -I -m unittest discover -s tools/test (CheckPyTests runs the folder in the sim suite)."""
import contextlib
import io
import os
import sys
import tempfile
import unittest
from unittest import mock

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import client_log  # noqa: E402
import perf  # noqa: E402

BENCH = """setup 135 ms (first tick incl. nav build 24.1 ms: Commands=2.7 Path=16.1)
tick ms: avg=2.03 p50=1.56 p95=3.38 max=6.76 (budget 100ms @10Hz)
  stages avg/max ms: Movement=0.81/4.3 Projectiles=0.27/1.7 Orders=0.02/0.2 | alloc 9.3 KB/tick, gc0 10 gc2 4
  alloc KB/tick by stage: Path=2.0 Weapons=0.4
  stages avg/p50/p95 ms: Movement=0.812/0.690/1.400 Projectiles=0.271/0.250/0.500 Orders=0.020/0.000/0.090
  worst tick #221 6.8 ms: Movement=4.3 Special=0.5
total 0.8s, hash=C10EAB4A3178289A
"""
AI = """  Player: AI cost avg 0.030 ms/tick, max 8.12 ms, (scan 203 ms total), commands 768
  AI 1: AI cost avg 0.020 ms/tick, max 6.33 ms, (scan 221 ms total), commands 1036
sim tick ms: avg 0.94 p50 0.62 p95 2.26 max 58.68; wall 22.6s (1060 ticks/s), hash 98139527C988BAB8
  stages avg/max ms: Path=0.34/9.7 Ai=0.13/11.4 | alloc 15.8 KB/tick, gc0 60 gc2 6
"""
CLIENT = """perf-log: 60 fps, units 28 | stages ms: hud:topbar=0.34 terrain=0.13
gpu ms: total=4.82 terrain:chunks=3.33
perf: avg frame 16.91 ms (59.2 fps), max 59.4 ms, avg cpu 0.87 ms over 569 frames, units drawn 57
stages ms: hud:topbar=0.33/6.2 terrain=0.13/0.5 icons=0.00/0.0 | alloc 1.2 KB/frame (main thread)
gpu ms: total=4.84 terrain:chunks=3.35 postfx:resolve=0.45
"""


CLIENT_R1 = """perf-run: AMD Radeon 780M Graphics | GL 4.6 | window 1920x1080 | vsync off | fixed clock off
perf-log: 64 fps, units 5002, sim 9.86 ms | stages ms: orders=2.88 units:gather=1.94
gpu ms: total=7.79 units=3.00
driver ms: total=1.33 upload=1.29 draw=0.04 other=0.00 calls=618
unit loops ms: total=3.686 Gather=1.893 Picking=0.028
perf: avg frame 12.27 ms (81.5 fps), max 61.3 ms, avg cpu 11.49 ms over 269 frames, units drawn 3050, unit draw calls 69
stages ms: orders=2.25/11.6 units:gather=1.28/6.8 | alloc 30.5 KB/frame (main thread)
gpu ms: total=6.74 units=2.79 terrain:chunks=1.52
run frames: 270
cpu frame ms: p50=8.82 p95=26.08 p99=51.47 max=60.42 | worst frame 42: brackets 16.26 (mean 3.03), gc 0
interval ms: p50=9.15 p95=27.67 p99=52.26 max=61.27 | worst frame 42: brackets 16.26 (mean 3.03), gc 0
driver ms: total=1.38 upload=1.31 draw=0.04 other=0.03 calls=587
unit loops ms: total=2.506 Gather=1.238 HealthBars=0.550 Picking=0.028
gpu clock MHz: min=800 mean=947 max=1742 samples=14
"""


class ClientLogTests(unittest.TestCase):
    """(R1) Two client runs are compared only at the same GPU clock."""

    def test_clock_rule(self):
        def verdict(a, b):
            return client_log.clock_verdict(*({"gpu_mhz": float(x)} if x else {} for x in (a, b)))
        self.assertEqual(verdict(1000, 1000), (True, ""))
        self.assertEqual(verdict(1000, 1090), (True, ""))
        for a, b in ((1000, 1110), (1110, 1000)):  # the same rule both ways
            ok, text = verdict(a, b)
            self.assertFalse(ok)
            self.assertIn("11 %", text)
        for a, b in ((0, 1000), (1000, 0), (0, 0)):  # unknown: compared, and marked
            ok, text = verdict(a, b)
            self.assertTrue(ok)
            self.assertIn("unknown", text)

    def test_other_conditions_are_listed(self):
        other = client_log.parse(CLIENT_R1.replace("vsync off", "vsync on"))
        self.assertEqual(client_log.condition_changes(client_log.parse(CLIENT_R1), other), (["vsync off"], ["vsync on"]))

    def test_command_refuses_and_forces(self):
        with tempfile.TemporaryDirectory() as d:
            def log(name, text):
                with open(os.path.join(d, name), "w") as f:
                    f.write(text)
                return f.name
            ref, same = log("ref", CLIENT_R1), log("same", CLIENT_R1.replace("mean=947", "mean=980"))
            fast, cut = log("fast", CLIENT_R1.replace("mean=947", "mean=1500")), log("cut", "perf-log: 64 fps\n")

            def run(*argv):
                out = io.StringIO()
                with contextlib.redirect_stdout(out):
                    rc = client_log.main(list(argv))
                return rc, out.getvalue()
            self.assertEqual(run(ref)[0], 0)
            self.assertEqual(run(ref, same)[0], 0)
            rc, text = run(ref, fast)
            self.assertEqual(rc, 2)
            self.assertNotIn("gpu:units", text)  # refused = no numbers to misread
            rc, text = run(ref, fast, "--force")
            self.assertEqual(rc, 0)
            self.assertIn("NOT COMPARABLE", text)
            self.assertEqual(run(ref, cut)[0], 2)

    def test_power_and_processor_are_read(self):
        text = "power: battery 67 %, profile balanced\nmain thread's core MHz: p50=3290 min=1400 samples=41 | cpu temperature C: max=84\n"
        a = client_log.parse(CLIENT_R1 + text)
        self.assertEqual((a["power"], a["cpu_mhz"], a["cpu_c"]), ("battery 67 %, profile balanced", 3290.0, 84.0))
        self.assertTrue(client_log.clock_verdict(a, client_log.parse(CLIENT_R1 + text.replace("67", "66")))[0])
        for other in (text.replace("battery 67 %", "mains"), text.replace("balanced", "balanced | CHANGED during the run to mains")):
            ok, why = client_log.clock_verdict(a, client_log.parse(CLIENT_R1 + other))
            self.assertFalse(ok)
            self.assertIn("power", why)

    def test_perf_flags_the_client_totals_and_stages(self):
        ref, head = client_log.parse(CLIENT_R1), client_log.parse(CLIENT_R1.replace("units=2.79", "units=3.79").replace("30.5 KB", "60.5 KB"))
        self.assertEqual({f[0] for f in perf.flags(ref, head)}, {"gpu:units", "frame_kb"})

    def test_new_loads_have_new_names(self):
        self.assertFalse(set(perf.OLD_CLIENTS) & set(perf.CLIENT_LOADS))  # their rows: with vsync, on OpenGL
        self.assertTrue(all(args[:2] == ["--gfx", "vk"] for args in perf.CLIENT_LOADS.values()))
        self.assertIn("--novsync", perf.CLIENT_ARGS)
        self.assertEqual(perf.history_ref([{"load": "client-novsync", "gpu_ms": "4.8"}], "vk-demo"), {})


class ParseTests(unittest.TestCase):
    def test_bench_default_mode(self):
        m = perf.parse_bench(BENCH)
        self.assertEqual((m["tick_avg"], m["tick_p50"], m["tick_p95"]), (2.03, 1.56, 3.38))
        self.assertEqual((m["Movement_avg"], m["Movement_p50"], m["Movement_p95"]), (0.812, 0.69, 1.4))
        self.assertEqual(m["alloc_kb"], 9.3)
        self.assertEqual(m["alloc_Path"], 2.0)
        self.assertEqual(m["hash"], "C10EAB4A3178289A")
        self.assertNotIn("Special_avg", m)  # the worst-tick breakdown is not a stage mean

    def test_bench_ai_mode_and_old_format(self):
        m = perf.parse_bench(AI)
        self.assertEqual(m["tick_p95"], 2.26)
        self.assertAlmostEqual(m["ai_ms"], 0.025)
        self.assertEqual(m["ai_max_ms"], 0.03)
        self.assertEqual(m["Ai_avg"], 0.13)  # no avg/p50/p95 line (a bench built before A5): the 2-decimal mean
        self.assertNotIn("Ai_p95", m)
        self.assertEqual(m["hash"], "98139527C988BAB8")

    def test_client_summary_not_the_per_second_lines(self):
        m = client_log.parse(CLIENT)
        self.assertEqual((m["frame_ms"], m["cpu_ms"], m["gpu_ms"]), (16.91, 0.87, 4.84))
        self.assertEqual(m["cpu:hud:topbar"], 0.33)
        self.assertEqual(m["gpu:terrain:chunks"], 3.35)
        self.assertNotIn("cpu:icons", m)
        self.assertEqual(m["frame_kb"], 1.2)
        self.assertNotIn("gpu_mhz", m)  # a client before R1
        self.assertNotIn("run", m)

    def test_client_summary_of_r1(self):
        m = client_log.parse(CLIENT_R1)
        self.assertEqual((m["frame_ms"], m["cpu_ms"], m["gpu_ms"]), (12.27, 11.49, 6.74))
        self.assertEqual((m["cpu_p50"], m["cpu_p95"], m["cpu_p99"]), (8.82, 26.08, 51.47))
        self.assertEqual((m["driver_ms"], m["loops_ms"], m["loop:Gather"], m["loop:Picking"]), (1.38, 2.506, 1.238, 0.028))
        self.assertEqual(m["gpu_mhz"], 947.0)  # the mean, not the least nor the highest
        self.assertIn("window 1920x1080", m["run"])


class RuleTests(unittest.TestCase):
    def test_median_counts_a_missing_stage_as_zero(self):
        med = perf.median_metrics([{"a": 1.0, "hash": "X"}, {"a": 3.0, "b": 1.0}, {"a": 2.0}])
        self.assertEqual(med, {"a": 2.0, "b": 0.0})

    def test_floors(self):
        self.assertEqual(perf.floor_of("tick_p50"), 0.02)
        self.assertEqual(perf.floor_of("Movement_p50"), 0.05)
        self.assertIsNone(perf.floor_of("Movement_avg"))
        self.assertEqual(perf.floor_of("alloc_kb"), 1.0)
        self.assertEqual(perf.floor_of("alloc_Path"), 0.5)
        self.assertEqual(perf.floor_of("gpu:terrain:chunks"), 0.05)
        self.assertIsNone(perf.floor_of("Movement_p95"))
        self.assertIsNone(perf.floor_of("ai_max_ms"))

    def test_flag_rule(self):
        ref = {"Movement_p50": 1.0, "Orders_p50": 0.01, "Path_p50": 0.5, "Weapons_p50": 0.3, "tick_p50": 2.0,
               "Movement_p95": 1.0, "Path_avg": 0.5}
        head = {"Movement_p50": 1.2, "Orders_p50": 0.02, "Path_p50": 0.54, "Weapons_p50": 0.3, "tick_p50": 2.1,
                "Movement_p95": 9.0, "New_p50": 0.3, "Path_avg": 0.9}
        got = {k: round(p, 1) for k, _, _, p in perf.flags(ref, head)}
        # Movement +20 %: flagged; Orders +100 % but tiny; Path +8 %; tick +5 %; p95 and the mean (Path_avg +80 %)
        # never when both sides have the p50; New: absent in the reference, 14 % of the head tick = flagged
        self.assertEqual(got, {"Movement_p50": 20.0, "New_p50": float("inf")})
        self.assertEqual(perf.flags(ref, ref), [])

    def test_small_stage_doubling_does_not_flag(self):
        # a stage under 5 % of the reference tick (0.05 ms of 2.0 = 2.5 %) swung +60-110 % on a quiet machine
        ref = {"Transport_p50": 0.059, "Projectiles_p50": 0.054, "Movement_p50": 1.0, "tick_p50": 2.5}
        head = {"Transport_p50": 0.125, "Projectiles_p50": 0.098, "Movement_p50": 1.0, "tick_p50": 2.5}
        self.assertEqual(perf.flags(ref, head), [])
        # a 0.05 ms stage that is a big share of a tiny tick still needs more than the 0.05 ms floor to flag
        self.assertEqual(perf.flags({"A_p50": 0.05, "tick_p50": 0.5}, {"A_p50": 0.10, "tick_p50": 0.55}), [])
        # and a stage over the share flags once it is over the floor too
        got = perf.flags({"Intel_p50": 0.3, "tick_p50": 2.5}, {"Intel_p50": 0.36, "tick_p50": 2.56})
        self.assertEqual([k for k, *_ in got], ["Intel_p50"])

    def test_big_stage_plus_20_percent_flags_by_name(self):
        ref = {"Movement_p50": 1.1, "Intel_p50": 0.3, "Targeting_p50": 0.2, "Rest_p50": 0.9, "tick_p50": 2.5}
        head = dict(ref, Movement_p50=1.32, tick_p50=2.72)
        for normalise in (False, True):
            got = perf.flags(ref, head, normalise=normalise)
            self.assertEqual([k for k, *_ in got], ["Movement_p50"], normalise)

    def test_uniform_machine_drift_does_not_flag(self):
        ref = {"Movement_p50": 1.1, "Intel_p50": 0.3, "Targeting_p50": 0.2, "Small_p50": 0.06, "tick_p50": 2.5,
               "alloc_kb": 9.0}
        for f in (0.85, 1.3):  # a machine 15 % faster / 30 % slower than at the recording: tick included
            head = {k: (v if k == "alloc_kb" else v * f) for k, v in ref.items()}
            self.assertEqual(perf.flags(ref, head, normalise=True), [], f)
        # without the normalisation (a base measured interleaved has no drift) the same numbers do flag
        self.assertTrue(perf.flags(ref, {k: v * 1.3 for k, v in ref.items()}))
        # a real regression is still named when the machine also drifted (-10 %)
        head = {k: v * 0.9 for k, v in ref.items()}
        head["Movement_p50"] = 1.1 * 1.2
        self.assertEqual([k for k, *_ in perf.flags(ref, head, normalise=True)], ["Movement_p50"])

    def test_last_history_commit(self):
        rows = [{"commit": "aaa"}, {"commit": "bbb+dirty"}]
        self.assertEqual(perf.last_history_commit(rows, exists=lambda s: s == "bbb"), "bbb")
        self.assertIsNone(perf.last_history_commit(rows, exists=lambda s: False))
        self.assertIsNone(perf.last_history_commit([]))

    def test_flag_falls_back_to_the_mean(self):
        # a base built before A5 has no per-stage p50: the stages compare their mean, the tick its p50
        ref = {"Movement_avg": 1.0, "Path_avg": 0.5, "tick_p50": 2.0, "tick_avg": 2.0}
        head = {"Movement_avg": 1.2, "Movement_p50": 0.5, "Path_avg": 0.5, "tick_p50": 2.5, "tick_avg": 9.0}
        got = {k: round(p, 1) for k, _, _, p in perf.flags(ref, head)}
        self.assertEqual(got, {"Movement_avg": 20.0, "tick_p50": 25.0})

    def test_history_reference_is_the_median_of_the_last_rows(self):
        rows = [{"load": "x", "commit": "a", "tick_avg": "9.0"}, {"load": "x", "tick_avg": "1.0"},
                {"load": "y", "tick_avg": "5.0"}, {"load": "x", "tick_avg": "3.0", "Path_avg": ""},
                {"load": "x", "tick_avg": "2.0"}]
        self.assertEqual(perf.history_ref(rows, "x"), {"tick_avg": 2.0})
        self.assertEqual(perf.history_ref(rows, "z"), {})

    def test_supply(self):
        mains, battery = ("Mains", "", "1", ""), ("Battery", "", "", "67")
        for given, want in (([mains, battery], "mains"), ([("Mains", "", "0", ""), battery], "battery 67 %"),
                            ([("Mains", "", "0", ""), battery, ("USB", "System", "1", "")], "mains"),
                            ([("Battery", "Device", "", "80")], "n/a"), ([], "n/a")):
            self.assertEqual(perf.supply(given), want)

    def test_history_of_another_state_is_not_compared(self):
        rows = [{"load": "x", "tick_avg": "9"}, {"load": "x", "tick_avg": "2", "power": "mains, profile performance"},
                {"load": "x", "tick_avg": "4", "power": "battery 80 %, profile balanced"}]
        self.assertEqual(perf.history_state(rows, "x", "mains, profile performance"), ([rows[1]], ""))
        self.assertEqual(perf.history_state(rows, "x", "battery 12 %, profile balanced"), ([rows[2]], ""))
        same, why = perf.history_state(rows, "x", "mains, profile balanced")
        self.assertEqual((same, "unknown" in why), (rows, True))
        self.assertTrue(perf.history_state(rows[:1], "x", "n/a, profile n/a")[1])  # unknown is not a state
        self.assertEqual(perf.history_state(rows, "z", "mains, profile performance"), ([], ""))

    def test_on_battery_nothing_is_measured(self):
        out = io.StringIO()
        with mock.patch.object(perf, "machine_state", return_value="battery 67 %, profile balanced"), \
             mock.patch.object(perf, "sample_others", return_value=0.0), mock.patch.object(perf, "head_copy") as copied, contextlib.redirect_stdout(out):
            with mock.patch.object(sys, "stdout", out):
                out.reconfigure = lambda **_: None
                self.assertEqual(perf.main([]), 2)
        copied.assert_not_called()
        self.assertIn("PERF: n/a, on battery", out.getvalue())

    def test_busy_check(self):
        self.assertTrue(perf.busy_check(0.4, 1.5)[0])
        ok, text = perf.busy_check(6.2, 1.5)
        self.assertFalse(ok)
        self.assertIn("6.2 cores", text)


class MeasureTests(unittest.TestCase):
    """The loop over loads and sides, with a run_once that starts nothing."""
    LOADS = ["units2000", "vk-demo", "vk-crowd5k"]

    def measure(self, run_once):
        with mock.patch.object(perf, "run_once", run_once):
            return perf.measure({"base": "B", "head": "H"}, ["base", "head"], self.LOADS, 2, "w", 1.5, 0, False)

    def test_a_load_the_base_does_not_know_is_the_only_one_missing(self):
        def run_once(where, load, work, alloc=False):
            if load == "vk-crowd5k" and where == "B":
                raise perf.NoSuchLoad("vk-crowd5k: older than R1")
            return {"v": 1.0}, 0.1
        res, allocs, noisy, _, missing = self.measure(run_once)
        self.assertEqual(missing, {"vk-crowd5k": "vk-crowd5k: older than R1"})
        for side in ("base", "head"):
            self.assertEqual([len(res[side][l]) for l in self.LOADS[:2]], [2, 2])
            self.assertEqual(list(allocs[side]), ["units2000"])
        self.assertEqual(noisy, [])

    def test_a_client_that_crashes_still_ends_the_measure(self):
        def run_once(where, load, work, alloc=False):
            raise RuntimeError("exited 134")
        with self.assertRaises(RuntimeError):
            self.measure(run_once)

    def test_an_old_client_that_drew_another_scene_is_told_from_one_that_failed(self):
        for code, error in ((0, perf.NoSuchLoad), (1, RuntimeError)):
            with mock.patch.object(perf, "sh", return_value=(code, "perf: avg frame 16.91 ms\n")), self.assertRaises(RuntimeError) as c:
                perf.run_once("old", "vk-crowd5k", "w")
            self.assertIs(type(c.exception), error)


class FileTests(unittest.TestCase):
    def test_history_round_trip_adds_new_columns(self):
        with tempfile.TemporaryDirectory() as d:
            p = os.path.join(d, "perf", "history.csv")
            perf.append_history(p, [{"commit": "a", "load": "x", "tick_avg": 2.0312345, "Movement_avg": 0.8}])
            perf.append_history(p, [{"commit": "b", "load": "x", "tick_avg": 2.1, "Intel_avg": 0.2}])
            header, rows = perf.read_history(p)
            self.assertEqual(header[:3], ["commit", "date", "load"])
            self.assertIn("Intel_avg", header)
            self.assertEqual([r["commit"] for r in rows], ["a", "b"])
            self.assertEqual((rows[0]["tick_avg"], rows[0]["Intel_avg"]), ("2.031", ""))

    def test_plot_writes_a_png(self):
        rows = [{"commit": f"c{i}", "load": "units2000", "tick_avg": str(2 + i / 10), "Movement_avg": "0.8",
                 "alloc_kb": "9.3"} for i in range(3)] + [{"commit": "c9", "load": "client", "gpu_ms": "4.8", "cpu_ms": "0.9",
                                                         "gpu:terrain:chunks": "3.3"}]
        rows.append({"commit": "c9", "load": "crowd5k", "gpu_ms": "6.7", "cpu_ms": "8.8", "gpu:units": "2.8"})
        with tempfile.TemporaryDirectory() as d:
            p = os.path.join(d, "h.png")
            perf.plot(rows, p)
            with open(p, "rb") as f:
                data = f.read()
            self.assertEqual(data[:8], b"\x89PNG\r\n\x1a\n")
            self.assertEqual(int.from_bytes(data[16:20], "big"), 760)
            self.assertEqual(int.from_bytes(data[20:24], "big"), 3 * 190)


if __name__ == "__main__":
    unittest.main()
