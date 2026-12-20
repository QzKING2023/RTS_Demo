import unittest
import benchmark as b


class ReportTests(unittest.TestCase):
    def test_openings_require_explicit_matching_sources_even_when_the_case_key_is_unchanged(self):
        import json
        from pathlib import Path
        from tempfile import TemporaryDirectory
        case = b.Case("Normal4v4")
        stats = dict(Count=1, PercentWithinBudget=100, MeanMs=8, P50Ms=8, P95Ms=8, P99Ms=8, MaxMs=8)
        report = dict(SchemaVersion=1, LoadSource="Opening", ExitCode=0, Valid=True, Seed=42, Scenario="Normal4v4",
                      Map="TwinStraits", ActualWidth=2560, ActualHeight=1600, SpawnUnits=0, TargetUnits=3000,
                      TargetSpeed=1, View="Sweep", WindowMode="WallClock", RequestedSeconds=60, WarmupSeconds=10,
                      DiagnosticsEnabled=False, VSync=0, TargetFrameRate=-1, TickCount=1, TickSamples=[{}],
                      Frames=stats, Ticks=stats, FrameSamples=[{}], WallElapsedSeconds=60, MobileFactionMaskAtEntry=7,
                      LiveSeatsAtEntry=8, TwoSidedCombatSustained=True, PeakInFlightProjectiles=1,
                      MinLiveMobileUnits=3000, AvgLiveMobileUnits=3000, MaxLiveMobileUnits=3000, Fps=125,
                      ClockDriftSeconds=0, TargetAttainmentPercent=100, TicksPerSecond=30, SimulationSpeed=1,
                      MsPerThousandMobileUnits=2, ProcessorType="cpu", GraphicsDeviceName="gpu",
                      GraphicsDeviceVersion="a", SystemMemorySize=8192, OperatingSystem="win", UnityVersion="6",
                      SeatFactions="mixed", DomainWeights=None, Revision="a", BuildGuid="b", FailureReasons=[])
        with TemporaryDirectory() as folder:
            path = Path(folder)
            for name in ("Closeup", "Fullmap", "Victory"):
                (path / name).touch()
                report[name + "Screenshot"] = name
            def sample(**changes):
                (path / "report.json").write_text(json.dumps(dict(report, **changes)))
                return b.read(case, path, 0)
            self.assertEqual(sample()["status"], "Incomparable")
            legacy = b.read(case, path, 0, historical=True)
            self.assertEqual(legacy["status"], "Valid")
            self.assertEqual(legacy["loadSource"], "Opening")
            self.assertTrue(b.summary(path, "smoke", {case: [legacy]}, {}, None, cases=[case]))
            self.assertEqual(json.loads((path / "results.json").read_text())[case.key]["status"], "Historical")
            (path / "run.json").write_text(json.dumps(dict(exit=0, meta={})))
            self.assertEqual(b.resume(case, path)["status"], "Incomparable")
            self.assertEqual(b.resume(case, path, historical=True), legacy)
            self.assertEqual(sample(SchemaVersion=2)["status"], "Incomparable")
            self.assertEqual(sample(SchemaVersion=2, LoadSource="ScaleOpening")["status"], "Incomparable")
            self.assertEqual(sample(SchemaVersion=3, LoadSource="OrdinaryOpening")["status"], "Incomparable")
            current = sample(SchemaVersion=2, LoadSource="OrdinaryOpening")
            self.assertEqual(current["status"], "Valid")
            self.assertEqual(b.aggregate(case, [current, legacy, current], 3)["status"], "Incomparable")
            self.assertEqual(b.overhead(current, legacy, "FrameP95"), "")
            self.assertFalse(b.summary(path, "smoke", {case: [current]}, {}, None, cases=[case]))
            baseline = json.loads((path / "results.json").read_text())
            self.assertEqual(baseline[case.key]["loadSource"], "OrdinaryOpening")
            self.assertFalse(b.summary(path, "smoke", {case: [current]}, baseline, None, cases=[case]))
            baseline[case.key]["values"]["FrameP95"] = 6
            for incompatible in ("Opening", "ScaleOpening", None):
                old = baseline[case.key]
                if incompatible:
                    old["loadSource"] = incompatible
                else:
                    del old["loadSource"]
                self.assertTrue(b.summary(path, "smoke", {case: [current]}, baseline, None, cases=[case]))
                self.assertIn("FrameP95 Incomparable", (path / "summary.md").read_text(encoding="utf8"))
                self.assertFalse(b.needs_repeat(case, current, old))
            case = b.Case("Scale4v4")
            self.assertEqual(sample(SchemaVersion=2, Scenario=case.scenario, LoadSource="ScaleOpening")["status"], "Valid")
            case = b.Case("Static")
            direct = sample(Scenario=case.scenario, LoadSource="Direct", SpawnUnits=3000)
            self.assertEqual(direct["status"], "Valid")
            old_direct = dict(direct)
            del old_direct["loadSource"]
            self.assertTrue(b.comparable_load(case, old_direct, direct))
            self.assertEqual(len(direct["host"]), 10)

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
            data = {c: [dict(status="Valid", revision="a", build="x", host="cpu", loadSource=c.load_source,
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

class BudgetTests(unittest.TestCase):
    def test_profiles(self):
        for name, count in (("smoke", 3), ("regression", 6), ("milestone", 15), ("closeout", 5)):
            cases = b.profile_cases(name)
            self.assertEqual(len(set(c.key for c in cases)), count)
            self.assertTrue(all(c.seed == 42 for c in cases))
        self.assertEqual([(c.scenario, c.target, c.speed, c.mode) for c in b.profile_cases("closeout")], [
            ("Combat", 6000, 2, "Timing"), ("Combat", 10000, 0, "Timing"),
            ("Ramp", 6000, 0, "Timing"), ("Dense", 6000, 0, "Timing"),
            ("Lattice", 3600, 0, "Diagnostics")])
        self.assertEqual(b.profile_cases("milestone")[:6], b.profile_cases("regression"))
        self.assertNotEqual(b.profile_cases("regression")[1].key, b.Case("Combat", target=3600).key)

    def test_budget_allows_only_whole_runs(self):
        case = b.profile_cases("closeout")[0]
        self.assertFalse(b.can_start(case, 12))
        self.assertTrue(b.can_start(case, 120))
        self.assertLessEqual(sum(map(b.estimate, b.profile_cases("closeout"))), 600)

    def test_repeat_boundary_and_noise(self):
        case = b.Case("March", target=6000)
        sample = dict(status="Valid", host="machine", values=dict(FrameP95=16.5))
        self.assertTrue(b.needs_repeat(case, sample, {}))
        sample["values"]["FrameP95"] = 10.5
        self.assertFalse(b.needs_repeat(case, sample, {}))
        self.assertTrue(b.needs_repeat(case, sample, dict(host="machine", values=dict(FrameP95=10))))

    def test_archive_keeps_exact_windows_and_all_repeats(self):
        from pathlib import Path
        from tempfile import TemporaryDirectory
        from unittest.mock import patch
        case = b.Case("Combat", target=3600)
        with TemporaryDirectory() as folder:
            root = Path(folder)
            for n in range(1, 4):
                directory = root / case.key / str(n)
                directory.mkdir(parents=True)
                (directory / "run.json").write_text("{}")
            with patch.object(b, "resume", return_value=dict(revision="a", build="b", status="Valid")):
                result = b.archived_samples(root, case, "a")
                self.assertEqual(len(result), 3)
                self.assertFalse(b.archived_samples(root, b.Case("Combat", target=3600, duration=30), "a"))
                self.assertFalse(b.archived_samples(root, case, "changed"))
                (root / case.key / "2" / "run.json").unlink()
                self.assertFalse(b.archived_samples(root, case, "a"))

    def test_archive_requires_the_original_cases(self):
        cases = list(b.closeout_archive())
        self.assertEqual(len(cases), 32)
        self.assertEqual({c.height for c in cases if c.scenario == "Normal4v4"}, {1440, 1600})
        self.assertFalse({c.key for c in cases}.intersection(c.key for c in b.profile_cases("closeout")))

    def test_timeout_records_missing_evidence(self):
        import subprocess
        from pathlib import Path
        from tempfile import TemporaryDirectory
        from unittest.mock import patch
        with TemporaryDirectory() as folder:
            path = Path(folder)
            case = b.profile_cases("closeout")[0]
            with patch.object(b.subprocess, "run", side_effect=subprocess.TimeoutExpired("test", 17)) as launch:
                result = b.launch(case, path, "test", timeout=17)
            self.assertEqual(launch.call_args.kwargs["timeout"], 17)
            self.assertEqual(result["status"], "Missing")
            self.assertEqual(b.resume(case, path), result)

    def test_dry_run_and_tiny_budget_cannot_launch(self):
        import contextlib
        import io
        from pathlib import Path
        from tempfile import TemporaryDirectory
        from unittest.mock import patch
        with TemporaryDirectory() as folder, contextlib.redirect_stdout(io.StringIO()):
            root = Path(folder)
            player = root / "RTS_Demo.exe"
            player.touch()
            data = root / "RTS_Demo_Data"
            data.mkdir()
            (data / "revision.txt").write_text("a" * 40)
            (data / "globalgamemanagers").touch()
            out = root / "output"
            args = ["benchmark.py", "--out", str(out), "--budget-minutes", "0.01"]
            with patch.object(b, "PLAYER", player), patch.object(b, "launch") as launch:
                with patch("sys.argv", args + ["--dry-run"]):
                    self.assertEqual(b.main(), 0)
                    self.assertFalse(out.exists())
                with (patch("sys.argv", args), patch.object(b.subprocess, "run") as git,
                      patch.object(b.spec_budget, "require", return_value=b.time.time() + 60)):
                    git.return_value.returncode = 0
                    self.assertEqual(b.main(), 1)
                    self.assertIn("Budget deferred", (out / "summary.md").read_text(encoding="utf8"))
                launch.assert_not_called()
                # 接近阈值只供判断，不再自动启动另外两次测量。
                case = b.Case("March", target=6000)
                launch.return_value = dict(status="Valid", revision="a" * 40, host="machine",
                                           values=dict(FrameP95=16.5))
                with (patch("sys.argv", args[:-2] + ["--budget-minutes", "10"]),
                      patch.object(b.subprocess, "run") as git,
                      patch.object(b.spec_budget, "require", return_value=b.time.time() + 601),
                      patch.object(b, "profile_cases", return_value=[case]),
                      patch.object(b, "summary", return_value=False)):
                    git.return_value.returncode = 0
                    self.assertEqual(b.main(), 0)
                launch.assert_called_once()
