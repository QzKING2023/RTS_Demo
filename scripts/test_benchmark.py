import unittest
import benchmark as b


class ReportTests(unittest.TestCase):
    def test_change(self):
        for current, expected in [(90, "Significant"), (95, "Improved"), (96, "Noise"),
                                  (105, "Warning"), (110, "Warning"), (111, "Blocked")]:
            self.assertEqual(b.change(current, 100, False)[0], expected)
        self.assertEqual(b.change(110, 100, True)[0], "Significant")
        self.assertEqual(b.change(7, 0, True), ("Absolute", 7))
        self.assertEqual(b.change(7, None, True)[0], "NoBaseline")

    def test_plan(self):
        full = list(b.plan("full"))
        self.assertEqual(len(full), len(set(c.key for c in full)))
        self.assertEqual({c.seed for c in full}, {42, 123, 2026})
        self.assertEqual({c.height for c in full[:2]}, {1440, 1600})
        self.assertEqual({c.speed for c in full if c.target == 6000}, {0, 1, 2, 4})
        smoke = list(b.plan("smoke"))
        self.assertEqual({c.mode for c in smoke}, {"Timing", "Diagnostics", "Panel"})
        self.assertIn("-panel", smoke[-1].args())
        self.assertIn("-diagnostics", smoke[-1].args())
        self.assertIn("5", smoke[0].args())

    def test_result(self):
        case = b.Case("Static", target=3600)
        def sample(p95, p99):
            return dict(status="Valid", host="a", revision="1", build="x",
                        values=dict(FrameP95=p95, FrameP99=p99))
        samples = [sample(12, 14), sample(8.33, 16.67), sample(6, 24)]
        self.assertEqual(b.aggregate(case, samples, 3)["status"], "Passed")
        self.assertEqual(b.aggregate(case, samples[:2], 3)["status"], "Missing")
        samples[2]["host"] = "b"
        self.assertEqual(b.aggregate(case, samples, 3)["status"], "Incomparable")
        samples[2]["status"] = "Invalid"
        self.assertEqual(b.aggregate(case, samples, 3)["status"], "Invalid")

    def test_goals(self):
        self.assertFalse(b.misses(b.Case("Normal4v4", speed=2), dict(Budget=0, Drift=20)))
        self.assertTrue(b.misses(b.Case("Normal4v4", target=3600, speed=4),
                                 dict(Budget=100, Drift=0, FrameP95=9, Attainment=95)))
        self.assertTrue(b.misses(b.Case("Normal4v4"), dict(Budget=95, Drift=1.51)))
        self.assertFalse(b.misses(b.Case("Static", target=6000, speed=2),
                                  dict(FrameP95=33.33, Attainment=97.5)))
        self.assertTrue(b.misses(b.Case("Static", target=3600, speed=4),
                                 dict(FrameP95=33.33, Attainment=97.49)))
        self.assertTrue(b.misses(b.Case("March", target=10000), dict(FrameP95=33.34)))
        self.assertTrue(b.misses(b.Case("Static", target=6000, mode="Diagnostics"),
                                 dict(FrameP95=16.67, MaxTickAllocation=1)))

    def test_exit_and_evidence(self):
        from tempfile import TemporaryDirectory
        from pathlib import Path
        with TemporaryDirectory() as folder:
            path = Path(folder)
            case = b.Case("Normal4v4")
            self.assertEqual(b.read(case, path, 0)["status"], "Missing")
            (path / "report.json").write_text('{"Valid":true,"ExitCode":0}')
            self.assertEqual(b.read(case, path, 7)["status"], "Invalid")
            self.assertEqual(b.read(case, path, 0)["status"], "Invalid")

    def test_partial_matrix_and_block(self):
        from tempfile import TemporaryDirectory
        from pathlib import Path
        with TemporaryDirectory() as folder:
            path = Path(folder)
            case = b.Case("Static", target=3600, duration=5)
            data = {case: [dict(status="Valid", host="a", revision="1", build="x",
                                values=dict(FrameP95=8, FrameP99=14))]}
            self.assertTrue(b.summary(path, "smoke", data, {}, None))
            self.assertIn("Missing", (path / "summary.md").read_text(encoding="utf-8"))
            self.assertIn("NoBaseline", (path / "comparison.csv").read_text(encoding="utf-8"))
            self.assertTrue(b.summary(path, "smoke", data, {}, dict(functional=False, determinism=True)))
            self.assertIn("functional=False", (path / "summary.md").read_text(encoding="utf-8"))

    def test_resume(self):
        from tempfile import TemporaryDirectory
        from pathlib import Path
        with TemporaryDirectory() as folder:
            directory = Path(folder)
            case = b.Case("Normal4v4")
            self.assertIsNone(b.resume(case, directory))
            (directory / "run.json").write_text('{"exit": 2, "meta": {}}')
            self.assertEqual(b.resume(case, directory)["status"], "Missing")

    def test_diagnostics_overhead(self):
        timing = dict(host=["cpu", "off", None], revision="a", build="b",
                      values=dict(FrameP95=8))
        diag = dict(host=["cpu", "Bytes", None], revision="a", build="b",
                    values=dict(FrameP95=10))
        self.assertEqual(b.overhead(diag, timing, "FrameP95"), 25)
        self.assertEqual(b.overhead(diag, {}, "FrameP95"), "")

    def test_matrix_integrity(self):
        from tempfile import TemporaryDirectory
        from pathlib import Path
        with TemporaryDirectory() as folder:
            path = Path(folder)
            data = {c: [dict(status="Valid", revision="a", build="x", host="cpu",
                             values=dict(Budget=99, Drift=0, FrameP95=8, FrameP99=14, MaxTickAllocation=0))]
                    for c in b.plan("smoke")}
            checks = dict(functional=True, determinism=True, revision="a")
            self.assertFalse(b.summary(path, "smoke", data, {}, checks))
            import json
            old = json.loads((path / "results.json").read_text())
            first = next(iter(data))
            old[first.key]["values"]["LostCounter"] = 2
            self.assertTrue(b.summary(path, "smoke", data, old, checks))
            self.assertIn("LostCounter Missing", (path / "summary.md").read_text(encoding="utf8"))
            for field in ("revision", "build"):
                data[first][0][field] = "different"
                self.assertTrue(b.summary(path, "smoke", data, {}, checks))
                data[first][0][field] = "a" if field == "revision" else "x"
            self.assertTrue(b.summary(path, "smoke", data, {}, dict(checks, revision="other")))
            diagnostic = list(data)[2]
            del data[diagnostic][0]["values"]["MaxTickAllocation"]
            self.assertFalse(b.summary(path, "smoke", data, {}, checks))
            result = json.loads((path / "results.json").read_text())[diagnostic.key]
            self.assertEqual(result["values"]["FrameP95"], 8)
            self.assertIn("unavailable", result["reason"])
            self.assertEqual(result["status"], "Unavailable")
            self.assertEqual(result["performance"], "Passed")
            self.assertEqual(result["allocation"], "Unavailable")
            del old[first.key]["values"]["LostCounter"]
            self.assertFalse(b.summary(path, "smoke", data, old, checks))
