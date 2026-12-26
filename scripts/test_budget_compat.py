"""受管计时自测。所有新表、凭据、工作树和时钟均隔离，绝不启动外部验证。"""
from contextlib import redirect_stdout
from datetime import datetime, timezone
import hashlib
import io
import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest
from unittest.mock import patch

import ai_checks
import phase3_production_bridge as bridge
import production_demo as demo
from process_tree import EXIT_RESERVE
import spec_budget as budget
from test_budget_preflight import PreflightCases
from test_atlas_checks import AtlasCases
from test_atlas_standard_series import SeriesCases
from test_atlas_perf import PerfCases


START = 100000
FIRST = ["--test", "Orders.Reject", "--test", "Orders.Keep"]
SECOND = ["--test", "Orders.Switch"]
BASELINE = "atlas-baseline-check"
FINISH = "AtlasTrainingBaselineTests.MissingNaturalFinishes"
BASELINE_JOB = dict(ticket="finish", kind=BASELINE, example="同版自然完赛", args=[], attempts=1, minutes=35)
DEMO = "atlas-production-demo"
COLLECT = "AtlasProductionDemoTests.CollectApprovedOpenings"
DEMO_JOB = dict(ticket="demo", kind=DEMO, example="读取首批生产示范", args=[], attempts=1, minutes=15)


def iso(minutes):
    return datetime.fromtimestamp(START + minutes * 60, timezone.utc).isoformat()


def focus(ticket, example, args):
    return dict(ticket=ticket, example=example, kind="focus", args=args, minutes=5, attempts=2)


class Compatibility(AtlasCases, SeriesCases, PerfCases, PreflightCases, unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name).resolve()
        self.folder = self.root / "rts-specs/local-parent"
        self.authority = self.root / "rts-approvals/local-parent"
        self.authority.mkdir(parents=True)
        self.path = self.authority / "scope.json"
        self.head = "a" * 40
        self.now = START
        self.dirty = ""
        self.scope = dict(parent=self.folder.name, since=iso(0), base=self.head,
                          source=dict(commit="b" * 40, path="docs/approval.md",
                                      quote="允许两项订单检查", dispatch="模拟派发"),
                          jobs=[focus("first", "拒绝订单", FIRST), focus("second", "切换订单", SECOND)])
        self.replace(budget, "directory", lambda spec: self.folder.parent / spec)
        self.replace(budget.time, "time", lambda: self.now)
        self.replace(budget, "git", self.git)
        self.replace(budget, "ROOT", self.root / "tree-a")
        self.launch = self.replace(budget, "run_until")
        self.launch.side_effect = self.check
        self.result = 0
        self.duration = 250

    def replace(self, obj, name, *args):
        context = patch.object(obj, name, *args)
        self.addCleanup(context.stop)
        return context.start()

    def git(self, *args):
        if args[0] == "show":
            return "允许两项订单检查"
        if args[0] == "status":
            return self.dirty
        if args[0] == "merge-base":
            return ""
        if args[0] == "rev-parse":
            return args[1].replace("HEAD", self.head)
        self.fail(args)

    def call(self, *args):
        with patch.object(sys, "argv", ["spec_budget.py", self.folder.name, *args]), redirect_stdout(io.StringIO()):
            return budget.main()

    def start(self):
        self.path.write_text(json.dumps(self.scope), encoding="utf8")
        return self.call("start", "--since", iso(0))

    def candidate(self, ticket="first", attempt=1, args=FIRST):
        record = dict(approval=budget.load(self.folder)["approval"], revision=self.head,
                      ticket=ticket, attempt=attempt, args=args)
        (self.authority / f"{ticket}-{attempt}.json").write_text(json.dumps(record), encoding="utf8")

    def check(self, cmd, deadline, closed, cwd, env, *, confirm_exit=False):
        self.assertEqual(confirm_exit, cmd[5] == DEMO)
        with patch.dict(os.environ, env), patch.object(sys, "argv", [str(cwd / cmd[4]), *cmd[5:]]):
            self.assertEqual(budget.require(cmd[5]), deadline)
        self.now += self.duration
        return self.result

    def run_job(self, ticket="first", args=FIRST, kind="focus"):
        return self.call("run", "--ticket", ticket, kind, *args)

    def extend(self, minutes=15, reason="修复最后一处断言"):
        return self.call("extend", "--minutes", str(minutes), "--reason", reason, "--remaining", "复核修正并交接")

    def test_original_clock_and_independent_work(self):
        self.start()
        self.now += 175 * 60
        self.candidate()
        self.assertEqual(self.run_job(), 0)
        self.head = "c" * 40
        self.candidate(attempt=2)
        with self.assertRaises(ValueError):
            self.run_job()
        self.candidate("second", 1, SECOND)
        self.result = 1
        self.assertEqual(self.run_job("second", SECOND), 1)
        self.now = START + 185 * 60
        self.assertEqual(self.call("status"), 0)
        self.head = "d" * 40
        self.candidate("second", 2, SECOND)
        self.result = 0
        self.assertEqual(self.run_job("second", SECOND), 0)
        data = budget.load(self.folder)
        self.assertGreater(sum(r["end"] - r["start"] for r in data["runs"]), 600)
        self.assertEqual([r["exit"] for r in data["runs"]], [0, 1, 0])
        self.call("freeze")
        self.assertEqual(budget.deadlines(budget.load(self.folder))[2], START + 240 * 60)
        self.now = START + 240 * 60
        self.assertEqual(self.call("status"), 1)
        with self.assertRaises(ValueError):
            self.extend()

    def test_single_extension_and_exact_stop(self):
        self.start()
        self.now += 235 * 60
        for minutes, reason in [(0, "收尾"), (31, "收尾"), (15, " ")]:
            with self.assertRaises(ValueError):
                self.extend(minutes, reason)
        self.assertEqual(self.extend(), 0)
        with self.assertRaises(ValueError):
            self.extend()
        self.assertEqual(budget.deadlines(budget.load(self.folder))[-1], START + 255 * 60)
        self.now = START + 255 * 60
        self.assertEqual(self.call("status"), 1)
        with self.assertRaises(ValueError):
            self.call("freeze")
        self.candidate()
        with self.assertRaises(ValueError):
            self.run_job()

    def test_without_extension_no_late_work(self):
        self.start()
        self.candidate()
        self.now += 240 * 60
        with self.assertRaises(ValueError):
            self.call("freeze")
        with self.assertRaises(ValueError):
            self.run_job()
        with self.assertRaises(ValueError):
            self.extend()
        self.launch.assert_not_called()

    def test_freeze_blocks_repair_and_early_close_blocks_extension(self):
        self.start()
        self.candidate()
        self.result = 1
        self.run_job()
        self.head = "c" * 40
        self.candidate(attempt=2)
        self.call("freeze")
        with self.assertRaises(ValueError):
            self.run_job()
        self.call("close")
        with self.assertRaises(ValueError):
            self.extend()
        self.launch.assert_called_once()

    def test_absolute_limit_and_no_reopening(self):
        self.start()
        self.now += 235 * 60
        self.extend(30)
        self.now = START + 270 * 60
        self.candidate()
        for action in (self.run_job, self.extend, lambda: self.call("freeze")):
            with self.assertRaises(ValueError):
                action()
        self.call("close")
        with self.assertRaises(FileExistsError):
            self.start()
        self.launch.assert_not_called()

    def test_earlier_scope_and_job_deadlines_include_cleanup(self):
        self.scope["until"] = iso(180)
        self.scope["jobs"][0]["until"] = iso(150)
        self.start()
        self.candidate()
        self.now += 145 * 60
        with self.assertRaises(ValueError):
            self.run_job()
        self.now = START + 165 * 60
        self.candidate("second", 1, SECOND)
        with self.assertRaises(ValueError):
            self.run_job("second", SECOND)
        with self.assertRaises(ValueError):
            self.extend()
        self.launch.assert_not_called()

    def test_alias_reorder_subset_and_renamed_ticket(self):
        for job in [focus("another", "拒 绝订单", SECOND), focus("first", "改名", SECOND),
                    focus("new", "冒名", FIRST[2:] + FIRST[:2]), focus("new", "子集", FIRST[:2]),
                    focus("new", "别名", ["--test", "orders.REJECT"]),
                    focus("new", "换模式", ["--play", *FIRST[:2]])]:
            self.scope["jobs"][1] = job
            with self.subTest(job=job), self.assertRaises(ValueError):
                self.start()
        self.assertFalse(self.folder.exists())

    def test_failed_case_follows_worktree_and_subset(self):
        self.start()
        self.candidate()
        self.result = 1
        self.run_job()
        budget.ROOT = self.root / "tree-b"
        self.candidate(attempt=2, args=FIRST[:2])
        with self.assertRaises(ValueError):
            self.run_job(args=FIRST[:2])
        self.head = "d" * 40
        for ticket, args in [("renamed", FIRST), ("second", FIRST[:2]), ("first", SECOND),
                             ("first", ["--play", *FIRST])]:
            self.candidate(ticket, 2 if ticket == "first" else 1, args)
            with self.assertRaises(ValueError):
                self.run_job(ticket, args)
        self.candidate(attempt=2, args=FIRST[:2])
        self.assertEqual(self.run_job(args=FIRST[:2]), 1)
        self.head = "e" * 40
        for args in [FIRST, FIRST[2:], FIRST[2:] + FIRST[:2]]:
            self.candidate(attempt=3, args=args)
            with self.assertRaises(ValueError):
                self.run_job(args=args)
        self.assertEqual(self.launch.call_count, 2)
        self.assertEqual([r["attempt"] for r in budget.load(self.folder)["runs"]], [1, 2])

    def test_scope_source_version_and_arguments(self):
        self.scope["source"]["quote"] = "错误原文"
        with self.assertRaises(ValueError):
            self.start()
        self.scope["source"]["quote"] = "允许两项订单检查"
        self.start()
        with self.assertRaises(FileNotFoundError):
            self.run_job()
        self.candidate()
        with self.assertRaises(ValueError):
            self.run_job(args=FIRST[2:] + FIRST[:2])
        with self.assertRaises(ValueError):
            self.run_job(kind="full")
        self.dirty = " M scripts/spec_budget.py"
        with self.assertRaises(ValueError):
            self.run_job()
        self.dirty = ""
        self.head = "d" * 40
        with self.assertRaises(ValueError):
            self.run_job()
        self.candidate()
        self.scope["jobs"][0]["attempts"] = 1
        self.path.write_text(json.dumps(self.scope), encoding="utf8")
        with self.assertRaises(ValueError):
            self.run_job()
        self.launch.assert_not_called()

    def test_approved_short_limits_and_missing_permissions(self):
        with self.assertRaises(FileNotFoundError):
            self.call("start", "--since", iso(0))
        for changes in [dict(kind="unknown"), dict(attempts=3), dict(minutes=6),
                        dict(args=FIRST + ["--dry-run"]), dict(args=FIRST + FIRST)]:
            self.scope["jobs"][0] = {**focus("first", "拒绝订单", FIRST), **changes}
            with self.subTest(changes=changes), self.assertRaises(ValueError):
                self.start()
        self.assertFalse(self.folder.exists())

    def test_cross_parent_lock_and_process_binding(self):
        self.start()
        self.candidate()
        other = self.folder.with_name("local-other")
        budget.start(other, iso(0), {}, "")
        def inside(cmd, deadline, closed, cwd, env):
            argv = [str(cwd / cmd[4]), *cmd[5:]]
            with patch.dict(os.environ, env), patch.object(sys, "argv", argv):
                with self.assertRaises(FileExistsError):
                    budget.execute(other, "quick", [])
                with self.assertRaises(FileExistsError):
                    self.run_job()
                self.assertEqual(budget.require("focus"), deadline)
                for fake in [argv[:-2], [*argv, "--play"], [str(cwd / "fake.py"), *argv[1:]]]:
                    with patch.object(sys, "argv", fake), self.assertRaises(ValueError):
                        budget.require("focus")
                with patch.dict(os.environ, RTS_SPEC_RUN="stale"), self.assertRaises(ValueError):
                    budget.require("focus")
                self.head = "c" * 40
                with self.assertRaises(ValueError):
                    budget.require("focus")
                self.head = "a" * 40
                self.now = deadline
                with self.assertRaises(ValueError):
                    budget.require("focus")
            return 0
        self.launch.side_effect = inside
        with self.assertRaises(TimeoutError):
            self.run_job()
        self.assertTrue(budget.load(self.folder)["runs"][0]["interrupted"])
        self.assertFalse((self.folder.parent / "validation.busy").exists())
        self.assertFalse(budget.load(other)["runs"])
        self.assertEqual(self.call("status"), 1)

    def test_baseline_scope_and_legacy_rejection(self):
        for changes in (dict(minutes=36), dict(attempts=2), dict(args=["--out", "elsewhere"]),
                        dict(kind="atlas-baseline"), dict(kind="focus", args=["--test", FINISH], minutes=5)):
            self.scope["jobs"] = [dict(BASELINE_JOB, **changes)]
            with self.subTest(changes=changes), self.assertRaises(ValueError):
                self.start()
        self.scope["jobs"] = [BASELINE_JOB, dict(BASELINE_JOB, ticket="again", example="重复登记")]
        with self.assertRaises(ValueError):
            self.start()
        with self.assertRaises(ValueError):
            budget.plan([BASELINE + "=35"], "旧表")
        old = dict(start=START, frozen=START, limits={BASELINE: 2100}, runs=[])
        with self.assertRaises(ValueError):
            budget.reserve(old, BASELINE, START)
        old["runs"].append(dict(kind=BASELINE, token="old", start=START, deadline=START + 2100))
        with patch.object(budget, "load", return_value=old), patch.dict(
                os.environ, RTS_SPEC_ID=self.folder.name, RTS_SPEC_RUN="old"), self.assertRaises(ValueError):
            budget.require(BASELINE)
        for kind, args in ((BASELINE, ["--dry-run"]), (BASELINE, ["--seed", "17"]),
                           ("focus", ["--test", "RtsDemo.Tests." + FINISH.lower()])):
            with self.assertRaises(ValueError):
                budget.command(kind, args)

    def test_baseline_frozen_command_and_one_attempt_even_on_failure(self):
        self.scope["jobs"] = [BASELINE_JOB]
        self.start()
        self.candidate("finish", 1, [])
        with self.assertRaises(ValueError):
            self.run_job("finish", [], BASELINE)
        self.call("freeze")
        with self.assertRaises(ValueError):
            self.call("run", "--tick", "finish", BASELINE)
        with self.assertRaises(ValueError):
            self.run_job("finish", [], "full")
        self.candidate("finish", 1, ["--editor", "other"])
        with self.assertRaises(ValueError):
            self.run_job("finish", [], BASELINE)
        self.candidate("finish", 1, [])
        self.launch.assert_not_called()

        def inside(cmd, deadline, closed, cwd, env):
            self.assertEqual(cmd, [sys.executable, "-B", "-X", "utf8", "scripts/ai_checks.py", BASELINE])
            self.assertEqual(deadline, START + 2100)
            argv = [str(cwd / cmd[4]), BASELINE]
            with patch.dict(os.environ, env), patch.object(sys, "argv", argv):
                self.assertEqual(budget.require(BASELINE), deadline)
                with patch.object(sys, "argv", argv + ["--play"]), self.assertRaises(ValueError):
                    budget.require(BASELINE)
                self.candidate("finish", 1, ["--ticks", "1"])
                with self.assertRaises(ValueError):
                    budget.require(BASELINE)
            return 1

        self.launch.side_effect = inside
        self.assertEqual(self.run_job("finish", [], BASELINE), 1)
        self.candidate("finish", 2, [])
        with self.assertRaises(ValueError):
            self.run_job("finish", [], BASELINE)
        self.launch.assert_called_once()

    def test_baseline_timeout_stops_run(self):
        self.scope["jobs"] = [BASELINE_JOB]
        self.start()
        self.call("freeze")
        self.candidate("finish", 1, [])
        self.duration = 2100
        with self.assertRaises(TimeoutError):
            self.run_job("finish", [], BASELINE)
        self.assertTrue(budget.halted(budget.load(self.folder)))

    def test_baseline_filter_environment_and_report(self):
        names = (FINISH,)
        self.assertEqual(ai_checks.stages(BASELINE), [(BASELINE, "EditMode", names)])
        cmd = ai_checks.command("EditMode", names, self.root / BASELINE, None)
        self.assertEqual(cmd[cmd.index("--filter") + 1],
                         r"^(?:RtsDemo\.Tests\.AtlasTrainingBaselineTests\.MissingNaturalFinishes)$")
        with patch.dict(os.environ, RTS_ATLAS_BASELINE_CHECK="1", RTS_ATLAS_BASELINE_OUT="other"):
            for profile in budget.AI:
                env = ai_checks.environment(profile, "EditMode", self.root)
                if profile == BASELINE:
                    self.assertEqual(env["RTS_ATLAS_BASELINE_CHECK"], "1")
                    self.assertEqual(env["RTS_ATLAS_BASELINE_OUT"], str(self.root / "records"))
                else:
                    self.assertNotIn("RTS_ATLAS_BASELINE_CHECK", env)
                    self.assertNotIn("RTS_ATLAS_BASELINE_OUT", env)
        report = self.root / "result.xml"
        for name in ("", FINISH + "Extra", FINISH):
            case = f'<test-case fullname="RtsDemo.Tests.{name}" result="Passed"/>' if name else ""
            count = int(bool(name))
            report.write_text(f'<test-run total="{count}" passed="{count}" result="Passed" duration="1">'
                              '<test-suite><properties><property name="platform" value="EditMode"/>'
                              f'</properties>{case}</test-suite></test-run>', encoding="utf8")
            if name == FINISH:
                self.assertEqual(ai_checks.read_report(report, names)["tests"], 1)
            else:
                with self.assertRaises(ValueError):
                    ai_checks.read_report(report, names)

    def test_demo_only_one_fixed_modern_job(self):
        for change in (dict(minutes=16), dict(attempts=2), dict(args=["--seed", "17"]),
                       dict(kind="focus", minutes=5, args=["--test", COLLECT])):
            self.scope["jobs"] = [dict(DEMO_JOB, **change)]
            with self.subTest(change=change), self.assertRaises(ValueError):
                self.start()
        self.scope["jobs"] = [DEMO_JOB, dict(DEMO_JOB, ticket="other", example="再次采集")]
        with self.assertRaises(ValueError):
            self.start()
        with self.assertRaises(ValueError):
            budget.plan([DEMO + "=15"], "旧表")
        with self.assertRaises(ValueError):
            budget.reserve(dict(start=START, frozen=START, limits={DEMO: 900}, runs=[]), DEMO, START)
        with self.assertRaises(ValueError):
            budget.command("focus", ["--test", "RtsDemo.Tests." + COLLECT.lower()])
        with self.assertRaises(ValueError):
            budget.command(DEMO, ["--dry-run"])

    def setup_demo_urp(self):
        self.urp = budget.ROOT / demo.URP_SETTINGS
        self.urp.parent.mkdir(parents=True)
        self.urp.write_bytes(b"original")
        pair = tuple(hashlib.sha256(data).hexdigest() for data in (b"original", b"unity-generated"))
        self.replace(bridge, "URP_PAIR", pair)

    def test_demo_preflight_and_failed_attempt(self):
        self.setup_demo_urp()
        self.scope["jobs"] = [DEMO_JOB]
        self.start()
        self.candidate("demo", 1, [])
        check = self.replace(demo, "preflight")
        with self.assertRaises(ValueError):
            self.run_job("demo", [], DEMO)
        check.side_effect = ValueError("清单缺证")
        with self.assertRaises(ValueError):
            self.call("freeze")
        self.assertIsNone(budget.load(self.folder)["frozen"])
        check.side_effect = None
        self.call("freeze")
        with self.assertRaises(ValueError):
            self.call("run", "--tick", "demo", DEMO)
        check.side_effect = ValueError("版本不符")
        with self.assertRaises(ValueError):
            self.run_job("demo", [], DEMO)
        self.assertEqual(budget.load(self.folder)["runs"], [])
        check.side_effect = None
        self.result = 1
        with patch.dict(os.environ, RTS_ATLAS_DEMO_CHECK="1", RTS_ATLAS_DEMO_OUT="elsewhere"):
            self.assertEqual(self.run_job("demo", [], DEMO), 1)
        cmd, deadline, _ = self.launch.call_args.args
        self.assertEqual(cmd[4:], ["scripts/ai_checks.py", DEMO])
        self.assertEqual(deadline, START + 900)
        for key in ("RTS_ATLAS_DEMO_CHECK", "RTS_ATLAS_DEMO_OUT"):
            self.assertNotIn(key, self.launch.call_args.kwargs["env"])
        self.candidate("demo", 2, [])
        with self.assertRaises(ValueError):
            self.run_job("demo", [], DEMO)
        self.launch.assert_called_once()

    def test_demo_timeout(self):
        self.setup_demo_urp()
        self.scope["jobs"] = [DEMO_JOB]
        self.start()
        self.replace(demo, "preflight")
        self.call("freeze")
        self.candidate("demo", 1, [])
        self.duration = 900
        with self.assertRaises(TimeoutError):
            self.run_job("demo", [], DEMO)
        self.assertTrue(budget.halted(budget.load(self.folder)))

    def test_demo_versions_and_evidence(self):
        manifest = self.root / demo.MANIFEST
        manifest.parent.mkdir(parents=True)
        git = self.replace(budget, "git")
        git.return_value = ""
        validate = self.replace(demo.runpy, "run_path")
        validate.return_value = {"validate_manifest": lambda data: data["errors"]}
        manifest.write_text(json.dumps(dict(versions=demo.VERSIONS, errors=["缺少完赛证据"])))
        with self.assertRaisesRegex(ValueError, "缺少完赛证据"):
            demo.preflight(self.root, git)
        for key in demo.VERSIONS:
            wrong = {**demo.VERSIONS, key: "a" * 40}
            manifest.write_text(json.dumps(dict(versions=wrong, errors=[])))
            with self.subTest(key=key), self.assertRaisesRegex(ValueError, "清单与锁定版本"):
                demo.preflight(self.root, git)
        manifest.write_text(json.dumps(dict(versions=demo.VERSIONS, errors=[])))
        git.return_value = "Assets/RtsDemo/AI/StrategicAiSystem.cs"
        with self.assertRaisesRegex(ValueError, "生产代码"):
            demo.preflight(self.root, git)

    def test_demo_required_files_tracking_and_interpreter(self):
        manifest = self.root / demo.MANIFEST
        manifest.parent.mkdir(parents=True)
        manifest.write_text(json.dumps(dict(versions=demo.VERSIONS)))
        self.replace(demo.runpy, "run_path").return_value = {"validate_manifest": lambda data: []}
        git = self.replace(budget, "git")
        tracked = {demo.FIXTURE, demo.MANIFEST, demo.READER}
        git.side_effect = lambda *args: args[-1] if args[0] == "ls-files" and args[-1] in tracked else ""
        for path in (demo.FIXTURE, demo.READER):
            with self.subTest(missing=path), self.assertRaisesRegex(ValueError, "未提交"):
                demo.preflight(self.root, git)
            (self.root / path).parent.mkdir(parents=True, exist_ok=True)
            (self.root / path).touch()
        for path in tuple(tracked):
            tracked.remove(path)
            with self.subTest(untracked=path), self.assertRaisesRegex(ValueError, "未提交"):
                demo.preflight(self.root, git)
            tracked.add(path)
        config = self.root / "phase3-ml-python.txt"
        self.replace(demo.phase3_ml, "config_file").return_value = config
        with self.assertRaises(FileNotFoundError):
            demo.preflight(self.root, git)
        config.write_text("relative/python.exe")
        with self.assertRaises(ValueError):
            demo.preflight(self.root, git)
        approved = self.root / "Scripts/python.exe"
        interpreter = self.replace(demo.phase3_ml, "interpreter")
        interpreter.return_value = approved, self.root
        self.assertEqual(demo.preflight(self.root, git), approved)
        interpreter.assert_called_once_with(config)

    def test_demo_filter_and_environment(self):
        self.assertEqual(ai_checks.stages(DEMO), [(DEMO, "EditMode", (COLLECT,))])
        with patch.dict(os.environ, RTS_ATLAS_DEMO_CHECK="1", RTS_ATLAS_DEMO_OUT="elsewhere"):
            for profile in budget.AI:
                env = ai_checks.environment(profile, "EditMode", self.root)
                if profile == DEMO:
                    self.assertEqual(env["RTS_ATLAS_DEMO_CHECK"], "1")
                    self.assertEqual(env["RTS_ATLAS_DEMO_OUT"], str(self.root / "records"))
                else:
                    self.assertNotIn("RTS_ATLAS_DEMO_CHECK", env)
                    self.assertNotIn("RTS_ATLAS_DEMO_OUT", env)

    def test_demo_reader_failure_counts_and_archive(self):
        run = self.replace(subprocess, "run")
        (self.root / "records").mkdir()
        output = self.root / "readback.json"
        args = (budget.ROOT, self.root, "approved.exe", START + 30)
        with self.assertRaises(TimeoutError):
            demo.readback(*args[:-1], START)
        run.assert_not_called()
        run.side_effect = subprocess.CalledProcessError(1, "reader")
        with self.assertRaises(subprocess.CalledProcessError):
            demo.readback(*args)
        run.side_effect = None
        good = dict(status="verified", train=1, validation=1, samples=[{"id": 1}, {"id": 2}])
        for invalid in ("{}{}", "[]", "log\n" + json.dumps(good), json.dumps(dict(good, status="failed")),
                        json.dumps(dict(good, train=True)), json.dumps(dict(good, validation=0, train=2)),
                        json.dumps(dict(good, samples=[{}])), json.dumps(dict(good, train=2))):
            run.return_value.stdout = invalid
            with self.subTest(output=invalid), self.assertRaises(ValueError):
                demo.readback(*args)
            self.assertFalse(output.exists())
        run.return_value.stdout = json.dumps(good)
        demo.readback(*args)
        run.assert_called_with(["approved.exe", "-I", "-B", "-X", "utf8", "ml/phase3/read_production_demo.py",
                                "--manifest", str(budget.ROOT / demo.MANIFEST), "--records", str(self.root / "records")],
                               cwd=budget.ROOT, check=True, stdout=subprocess.PIPE, encoding="utf8", timeout=30)
        self.assertFalse(output.exists())
        self.assertEqual(json.loads((self.root / "readback.pending").read_bytes()), good)

    def demo_pipeline(self, *, cases=(COLLECT,), unity_exit=0, reader="ok", cleanup=None, generated=None):
        self.setup_demo_urp()
        self.scope["jobs"] = [DEMO_JOB]
        self.replace(ai_checks, "ROOT", budget.ROOT)
        self.replace(ai_checks, "git", self.git)
        self.replace(demo, "preflight").return_value = "approved.exe"
        self.start()
        self.call("freeze")
        self.candidate("demo", 1, [])
        folder = demo.output_folder(budget.ROOT, {"start": START})
        process = self.replace(subprocess, "run")

        def simulate(cmd, **options):
            if cmd[0] == "unity":
                self.assertEqual(cmd[cmd.index("--filter") + 1], ai_checks.select((COLLECT,)))
                self.assertEqual(options["timeout"], 900 - EXIT_RESERVE)
                self.assertEqual(cmd[cmd.index("--timeout") + 1], str(options["timeout"]))
                self.assertEqual(options["env"]["RTS_ATLAS_DEMO_OUT"], str(folder / "records"))
                self.assertTrue((folder / "records").is_dir())
                if generated is not None:
                    self.urp.write_bytes(generated)
                self.now += 160
                rows = "".join(f'<test-case fullname="RtsDemo.Tests.{name}" result="Passed"/>' for name in cases)
                Path(cmd[cmd.index("--output") + 1]).write_text(
                    f'<test-run total="{len(cases)}" passed="{len(cases)}" result="Passed" duration="1">'
                    '<test-suite><properties><property name="platform" value="EditMode"/>'
                    f'</properties>{rows}</test-suite></test-run>', encoding="utf8")
                return subprocess.CompletedProcess(cmd, unity_exit)
            self.assertEqual(cmd[0], "approved.exe")
            self.assertEqual(options["timeout"], 740 - EXIT_RESERVE)
            if reader == "timeout":
                raise subprocess.TimeoutExpired(cmd, options["timeout"])
            output = dict(status="verified", train=1, validation=1, samples=[{"id": 1}, {"id": 2}])
            return subprocess.CompletedProcess(cmd, 0, stdout=json.dumps(output) if reader == "ok" else "{}")

        def child(cmd, deadline, closed, cwd, env, *, confirm_exit):
            self.assertTrue(confirm_exit)
            with patch.dict(os.environ, env), patch.object(sys, "argv", [str(cwd / cmd[4]), *cmd[5:]]):
                try:
                    ai_checks.main()
                except SystemExit as exc:
                    self.assertIn("验证未完成", str(exc))
                    return 1
            self.assertTrue((folder / "readback.pending").is_file())
            self.assert_demo_unpublished(folder)
            if cleanup:
                cleanup()
            return 0

        process.side_effect = simulate
        self.launch.side_effect = child
        return folder, process

    def assert_demo_unpublished(self, folder):
        self.assertFalse((folder / "readback.json").exists())
        self.assertIs(json.loads((folder / "run.json").read_bytes())["passed"], False)

    def test_demo_publish_only_after_cleanup(self):
        folder, process = self.demo_pipeline()
        self.assertEqual(self.run_job("demo", [], DEMO), 0)
        self.assertEqual(process.call_count, 2)
        self.assertIs(json.loads((folder / "run.json").read_bytes())["passed"], True)
        self.assertEqual(json.loads((folder / "readback.json").read_bytes()),
                         dict(status="verified", train=1, validation=1, samples=[{"id": 1}, {"id": 2}]))

    def test_demo_restores_known_urp_before_git_check(self):
        folder, _ = self.demo_pipeline(generated=b"unity-generated")

        def git(*args):
            if args[0] == "status" and self.urp.read_bytes() != b"original":
                return " M " + demo.URP_SETTINGS
            return self.git(*args)

        self.replace(budget, "git", git)
        self.replace(ai_checks, "git", git)
        self.assertEqual(self.run_job("demo", [], DEMO), 0)
        self.assertEqual(self.urp.read_bytes(), b"original")
        self.assertEqual((folder / "urp-generated.asset").read_bytes(), b"unity-generated")
        self.assertTrue((folder / "readback.json").is_file())

    def test_demo_keeps_unknown_urp(self):
        folder, _ = self.demo_pipeline(generated=b"unknown")
        with self.assertRaisesRegex(ValueError, "URP 设置变化"):
            self.run_job("demo", [], DEMO)
        self.assertEqual(self.urp.read_bytes(), b"unknown")
        self.assertFalse((folder / "urp-generated.asset").exists())
        self.assert_demo_unpublished(folder)

    def test_demo_rejects_unknown_urp_source(self):
        folder, _ = self.demo_pipeline(generated=b"unity-generated")
        self.urp.write_bytes(b"other-source")
        with self.assertRaisesRegex(ValueError, "URP 设置变化"):
            self.run_job("demo", [], DEMO)
        self.assertEqual(self.urp.read_bytes(), b"unity-generated")
        self.assertFalse((folder / "urp-generated.asset").exists())
        self.assert_demo_unpublished(folder)

    def test_demo_rejects_redirected_urp_after_cleanup(self):
        resolve = Path.resolve

        def redirect(path, *args, **kwargs):
            if path == self.urp:
                return self.root / "elsewhere.asset"
            return resolve(path, *args, **kwargs)

        folder, _ = self.demo_pipeline(generated=b"unity-generated",
                                       cleanup=lambda: self.replace(Path, "resolve", redirect))
        with self.assertRaisesRegex(ValueError, "URP 设置路径"):
            self.run_job("demo", [], DEMO)
        self.assertEqual(self.urp.read_bytes(), b"unity-generated")
        self.assertFalse((folder / "urp-generated.asset").exists())
        self.assert_demo_unpublished(folder)

    def test_demo_preserves_other_changes_after_urp_restore(self):
        other = budget.ROOT / "Assets/other.asset"

        def change():
            other.write_bytes(b"other-change")
            self.dirty = " M Assets/other.asset"

        folder, _ = self.demo_pipeline(generated=b"unity-generated", cleanup=change)
        with self.assertRaisesRegex(ValueError, "工作树不符"):
            self.run_job("demo", [], DEMO)
        self.assertEqual(self.urp.read_bytes(), b"original")
        self.assertEqual(other.read_bytes(), b"other-change")
        self.assert_demo_unpublished(folder)

    def test_demo_wrong_report_skips_reader(self):
        folder, process = self.demo_pipeline(cases=(COLLECT, COLLECT))
        self.assertEqual(self.run_job("demo", [], DEMO), 1)
        process.assert_called_once()
        self.assert_demo_unpublished(folder)

    def test_demo_unity_failure_skips_reader(self):
        folder, process = self.demo_pipeline(unity_exit=1)
        self.assertEqual(self.run_job("demo", [], DEMO), 1)
        process.assert_called_once()
        self.assert_demo_unpublished(folder)

    def test_demo_invalid_readback_not_published(self):
        folder, process = self.demo_pipeline(reader="invalid")
        self.assertEqual(self.run_job("demo", [], DEMO), 1)
        self.assertEqual(process.call_count, 2)
        self.assert_demo_unpublished(folder)

    def test_demo_reader_timeout_not_published(self):
        folder, process = self.demo_pipeline(reader="timeout")
        self.assertEqual(self.run_job("demo", [], DEMO), 1)
        self.assertEqual(process.call_count, 2)
        self.assert_demo_unpublished(folder)

    def test_demo_cleanup_failure_not_published(self):
        def fail():
            raise TimeoutError("后代进程未退出")
        folder, _ = self.demo_pipeline(cleanup=fail, generated=b"unity-generated")
        with self.assertRaisesRegex(TimeoutError, "后代进程"):
            self.run_job("demo", [], DEMO)
        self.assertEqual(self.urp.read_bytes(), b"unity-generated")
        self.assertFalse((folder / "urp-generated.asset").exists())
        self.assert_demo_unpublished(folder)
        self.assertTrue(budget.halted(budget.load(self.folder)))

    def test_demo_expired_after_cleanup_not_published(self):
        folder, _ = self.demo_pipeline(cleanup=lambda: setattr(self, "now", START + 900))
        with self.assertRaises(TimeoutError):
            self.run_job("demo", [], DEMO)
        self.assert_demo_unpublished(folder)

    def test_demo_closed_after_cleanup_not_published(self):
        folder, _ = self.demo_pipeline(cleanup=lambda: (self.folder / "closed").touch())
        with self.assertRaises(TimeoutError):
            self.run_job("demo", [], DEMO)
        self.assert_demo_unpublished(folder)

    def test_demo_changed_credential_not_published(self):
        folder, _ = self.demo_pipeline(cleanup=lambda: self.candidate("demo", 1, ["--out", "other"]))
        with self.assertRaises(ValueError):
            self.run_job("demo", [], DEMO)
        self.assert_demo_unpublished(folder)
        self.assertIsNone(budget.load(self.folder)["runs"][-1]["exit"])

    def test_specials_keep_individual_limits(self):
        self.scope["jobs"] = [
            dict(ticket="long", kind="full", example="全套验证", args=[], attempts=1, minutes=55),
            dict(ticket="other", kind="probe", example="单项核对", args=[], attempts=1, minutes=12)]
        self.start()
        self.candidate("long", 1, [])
        with self.assertRaises(ValueError):
            self.run_job("long", [], "full")
        self.call("freeze")
        self.duration = 3200
        self.run_job("long", [], "full")
        self.candidate("long", 2, [])
        with self.assertRaises(ValueError):
            self.run_job("long", [], "full")
        self.duration = 600
        self.candidate("other", 1, [])
        self.run_job("other", [], "probe")
        data = budget.load(self.folder)
        self.assertEqual([r["deadline"] - r["start"] for r in data["runs"]], [3300, 720])
        self.assertEqual(budget.deadlines(data)[2], START + 240 * 60)

    def permit(self, **changes):
        data = budget.load(self.folder)
        record = dict(parent=self.folder.name, ticket="first", approval=data["approval"],
                      since=iso(0), until=iso(240), minutes=5, revision=self.head,
                      kind="focus", args=FIRST, reason="夹具遗漏", finding="未模拟订单拒绝",
                      coordinator="甲", reviewer="乙", implementer="丙",
                      evidence="模拟审阅记录", dispatch="模拟批准记录")
        record.update(changes)
        path = self.authority / "first-supplement.json"
        path.write_text(json.dumps(record), encoding="utf8")
        return path

    def supplement(self):
        return self.call("supplement", "--ticket", "first")

    def passed_original(self):
        self.start()
        self.head = "f" * 40
        self.candidate()
        self.assertEqual(self.run_job(), 0)
        self.launch.reset_mock()
        self.head = "d" * 40

    def test_supplement_closed_parent_once_without_rewriting_history(self):
        self.passed_original()
        self.call("freeze")
        self.call("close")
        self.permit()
        history = {p: (p.read_bytes(), p.stat().st_mtime_ns)
                   for folder in (self.folder, self.authority) for p in folder.iterdir()}
        self.assertEqual(self.supplement(), 0)
        record = self.folder.parent / "local-supplement-local-parent-first"
        self.assertTrue((record / "closed").exists())
        data = budget.load(record)
        self.assertEqual((data["start"], data["until"]), (START, START + 240 * 60))
        run, = data["runs"]
        self.assertEqual((run["args"], run["deadline"] - run["start"], run["exit"]), (FIRST, 300, 0))
        with self.assertRaises(ValueError):
            self.supplement()
        self.launch.assert_called_once()
        for path, before in history.items():
            self.assertEqual((path.read_bytes(), path.stat().st_mtime_ns), before)

    def test_supplement_rejects_changed_scope_or_missing_review(self):
        self.passed_original()
        for change in (dict(ticket="second"), dict(parent="local-other"), dict(args=SECOND),
                       dict(kind="quick"), dict(minutes=6), dict(revision="c" * 40),
                       dict(approval="other"), dict(since=iso(1)), dict(until=iso(241)),
                       dict(reason="新增功能"), dict(reviewer="丙"), dict(evidence=" ")):
            self.permit(**change)
            with self.subTest(change=change), self.assertRaises(ValueError):
                self.supplement()
        self.launch.assert_not_called()

    def test_supplement_excludes_special_even_with_matching_permit(self):
        self.scope["jobs"][0].update(kind="probe", args=[], attempts=1)
        self.start()
        self.call("freeze")
        self.permit(kind="probe", args=[])
        with self.assertRaises(ValueError):
            self.supplement()
        self.launch.assert_not_called()

    def test_supplement_respects_original_expiry_and_global_lock(self):
        self.scope["jobs"][0]["until"] = iso(20)
        self.passed_original()
        self.permit()
        with budget.exclusive(self.folder.parent, "validation.busy"), self.assertRaises(FileExistsError):
            self.supplement()
        for minute in (16, 240):
            self.now = START + minute * 60
            with self.assertRaises(ValueError):
                self.supplement()
        self.launch.assert_not_called()

    def test_supplement_cannot_borrow_handoff_or_restart_parent_clock(self):
        self.passed_original()
        self.permit()
        for minute in (225, 240):
            self.now = START + minute * 60
            with self.assertRaises(ValueError):
                self.supplement()
        self.launch.assert_not_called()

    def test_supplement_rechecks_permit_in_child_and_consumes_interruption(self):
        self.passed_original()
        self.permit()

        def changed(cmd, deadline, closed, cwd, env):
            self.permit(evidence="换了一份审阅记录")
            return self.check(cmd, deadline, closed, cwd, env)

        self.launch.side_effect = changed
        with self.assertRaisesRegex(ValueError, "补验记录与原表"):
            self.supplement()
        self.permit()
        with self.assertRaises(ValueError):
            self.supplement()
        self.launch.assert_called_once()

    def test_existing_supplement_even_in_old_format_blocks_claim(self):
        self.passed_original()
        self.permit()
        record = self.folder.parent / "local-supplement-local-parent-first"
        record.mkdir()
        path = record / "state.json"
        path.write_bytes(b'{"historical":true}')
        with self.assertRaises(ValueError):
            self.supplement()
        self.assertEqual(path.read_bytes(), b'{"historical":true}')
        self.launch.assert_not_called()

    def test_failed_original_cannot_be_supplemented(self):
        self.start()
        self.candidate()
        self.result = 1
        self.run_job()
        self.permit()
        with self.assertRaises(ValueError):
            self.supplement()
        self.launch.assert_called_once()

    def test_supplement_requires_completed_original(self):
        self.start()
        self.permit()
        with self.assertRaises(ValueError):
            self.supplement()
        self.launch.assert_not_called()
        self.candidate()
        self.launch.side_effect = TimeoutError
        with self.assertRaises(TimeoutError):
            self.run_job()
        self.head = "d" * 40
        self.permit()
        with self.assertRaises(ValueError):
            self.supplement()
        self.launch.assert_called_once()

    def test_supplement_holds_both_locks_but_can_be_stopped(self):
        self.passed_original()
        self.permit()
        with budget.exclusive(self.folder), self.assertRaises(FileExistsError):
            self.supplement()
        self.assertFalse((self.folder.parent / "validation.busy").exists())
        original = (self.folder / "state.json").read_bytes()

        def stop(cmd, deadline, closed, cwd, env):
            self.assertTrue((self.folder.parent / "validation.busy").exists())
            with self.assertRaises(FileExistsError):
                self.extend()
            with self.assertRaises(FileExistsError):
                self.call("freeze")
            with patch.object(sys, "argv", ["spec_budget.py", env["RTS_SPEC_ID"], "close"]):
                self.assertEqual(budget.main(), 0)
            self.assertTrue(closed())
            return 0

        self.launch.side_effect = stop
        with self.assertRaises(TimeoutError):
            self.supplement()
        self.assertEqual((self.folder / "state.json").read_bytes(), original)
        self.assertFalse((self.folder / "closed").exists())
        self.assertFalse((self.folder / "busy").exists())
        with self.assertRaises(ValueError):
            self.supplement()
        self.launch.assert_called_once()

    def test_supplement_inherits_only_registered_extension(self):
        self.passed_original()
        self.now = START + 230 * 60
        self.extend()
        self.permit()
        with self.assertRaises(ValueError):
            self.supplement()
        self.permit(until=iso(255))
        self.assertEqual(self.supplement(), 0)
        record = budget.load(budget.supplement_folder(self.folder, "first"))
        self.assertEqual(record["extension"], budget.load(self.folder)["extension"])
        self.assertEqual(budget.policy.finish(record), START + 255 * 60)

    def test_supplement_rejects_unrelated_commit_and_unchanged_tree(self):
        self.passed_original()
        self.permit()
        original = budget.load(self.folder)["runs"][0]["revision"]

        def unrelated(*args):
            if args == ("merge-base", "--is-ancestor", original, self.head):
                raise subprocess.CalledProcessError(1, args)
            return self.git(*args)

        def unchanged(*args):
            if args[0] == "rev-parse" and args[1].endswith("^{tree}"):
                return "same-tree"
            return self.git(*args)

        with patch.object(budget, "git", unrelated), self.assertRaises(subprocess.CalledProcessError):
            self.supplement()
        with patch.object(budget, "git", unchanged), self.assertRaisesRegex(ValueError, "提交内容未变"):
            self.supplement()
        self.launch.assert_not_called()

    def test_supplement_only_missing_focus_cases_after_successful_subset(self):
        self.scope["jobs"][0]["args"] = ["--play", *FIRST]
        self.start()
        self.candidate(args=["--play", *FIRST])
        self.result = 1
        self.assertEqual(self.run_job(args=["--play", *FIRST]), 1)
        self.head = "c" * 40
        self.result = 0
        retry = ["--play", *FIRST[:2]]
        self.candidate(attempt=2, args=retry)
        self.assertEqual(self.run_job(args=retry), 0)
        for args in (retry, ["--play", *FIRST], FIRST[2:], ["--play", *SECOND]):
            self.permit(args=args)
            with self.subTest(args=args), self.assertRaises(ValueError):
                self.supplement()
        missing = ["--play", *FIRST[2:]]
        self.permit(args=missing, reason="漏测", finding="复验遗漏保留订单")
        self.assertEqual(self.supplement(), 0)
        self.assertEqual(self.launch.call_args.args[0][6:], missing)
        record = budget.load(budget.supplement_folder(self.folder, "first"))
        self.assertEqual(record["runs"][0]["cases"], ["orders.keep"])
        self.assertEqual(record["jobs"]["first"]["args"], missing)

    def test_fixed_short_supplement_keeps_entire_entry(self):
        self.scope["jobs"][0].update(kind="quick", args=[])
        self.start()
        self.candidate(args=[])
        self.assertEqual(self.run_job(kind="quick", args=[]), 0)
        self.head = "d" * 40
        self.permit(kind="quick", args=FIRST)
        with self.assertRaises(ValueError):
            self.supplement()
        self.permit(kind="quick", args=[])
        self.assertEqual(self.supplement(), 0)
        self.assertEqual(self.launch.call_args.args[0][5:], ["quick"])

    def test_failed_supplement_cannot_retry_via_either_entry(self):
        self.passed_original()
        self.permit()
        self.result = 1
        self.assertEqual(self.supplement(), 1)
        self.head = "e" * 40
        self.permit()
        self.candidate()
        with self.assertRaises(ValueError):
            self.supplement()
        with self.assertRaises(ValueError):
            self.run_job()
        self.launch.assert_called_once()

    def test_fixed_legacy_entry_and_no_extension(self):
        budget.start(self.folder, iso(0), {}, "")
        with self.assertRaises(ValueError):
            self.supplement()
        with self.assertRaises(ValueError):
            self.extend()
        with self.assertRaises(ValueError):
            self.call("run", "budget-selftest", "--extra")
        self.launch.assert_not_called()
        self.launch.side_effect = [1, 0]
        self.call("run", "budget-selftest")
        self.assertEqual(self.launch.call_args.args[0][4:], ["scripts/test_budget_compat.py"])
        with self.assertRaises(ValueError):
            self.call("run", "quick")
        self.call("run", "budget-selftest")
        with self.assertRaises(ValueError):
            self.call("run", "budget-selftest")
        self.assertEqual(budget.deadlines(budget.load(self.folder))[0], START + 180 * 60)


if __name__ == "__main__":
    budget.require("budget-selftest")
    from test_spec_budget import BudgetTest

    suite = unittest.defaultTestLoader.loadTestsFromTestCase(Compatibility)
    # 只选用临时记录和模拟时钟的旧判例，不启动真实子进程。
    for name in ("one_clock_across_invocations_and_no_fresh_start_after_close",
                 "too_late_to_launch_or_freeze", "special_is_opt_in_named_once_and_only_after_freeze",
                 "two_short_attempts_share_a_limit_and_count_before_freeze",
                 "early_validation_cannot_be_spent_again", "cancellation_and_stale_permission_block_restart",
                 "timeout_blocks_any_next_run"):
        suite.addTest(BudgetTest("test_" + name))
    sys.exit(0 if unittest.TextTestRunner(verbosity=2).run(suite).wasSuccessful() else 1)
