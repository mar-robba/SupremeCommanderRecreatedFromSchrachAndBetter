"""Unit tests of the pure parts of tools/test/perf.py (A5): no dotnet, no machine load.
python3 -I -m unittest discover -s tools/test (CheckPyTests runs the folder in the sim suite)."""
import os
import sys
import tempfile
import unittest

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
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
        m = perf.parse_client(CLIENT)
        self.assertEqual((m["frame_ms"], m["cpu_ms"], m["gpu_ms"]), (16.91, 0.87, 4.84))
        self.assertEqual(m["cpu:hud:topbar"], 0.33)
        self.assertEqual(m["gpu:terrain:chunks"], 3.35)
        self.assertNotIn("cpu:icons", m)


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

    def test_busy_check(self):
        self.assertTrue(perf.busy_check(0.4, 1.5)[0])
        ok, text = perf.busy_check(6.2, 1.5)
        self.assertFalse(ok)
        self.assertIn("6.2 cores", text)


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
        with tempfile.TemporaryDirectory() as d:
            p = os.path.join(d, "h.png")
            perf.plot(rows, p)
            with open(p, "rb") as f:
                data = f.read()
            self.assertEqual(data[:8], b"\x89PNG\r\n\x1a\n")
            self.assertEqual(int.from_bytes(data[16:20], "big"), 760)
            self.assertEqual(int.from_bytes(data[20:24], "big"), 2 * 190)


if __name__ == "__main__":
    unittest.main()
