"""用临时记录、模拟时间和短命的 Python 子进程验证时限，绝不调用 Unity。"""
from contextlib import redirect_stdout
from datetime import datetime, timezone
import io
import os
from pathlib import Path
import sys
import tempfile
import time
import unittest
from unittest.mock import patch

import spec_budget as budget


class BudgetTest(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.folder = Path(temp.name) / "local-test"
        self.t = 100000

    def call(self, *args):
        with (patch.object(sys, "argv", ["spec_budget.py", self.folder.name, *args]),
              patch.object(budget, "directory", return_value=self.folder),
              patch.object(budget.time, "time", return_value=self.t),
              redirect_stdout(io.StringIO())):
            return budget.main()

    def start(self, *args):
        return self.call("start", "--since", datetime.fromtimestamp(100000, timezone.utc).isoformat(), *args)

    def test_one_clock_across_invocations_and_no_fresh_start_after_close(self):
        self.start()
        with self.assertRaises(FileExistsError):
            self.start()
        with budget.exclusive(self.folder), self.assertRaises(FileExistsError):
            self.call("run", "quick")
        self.call("close")
        with self.assertRaises(ValueError):
            self.call("run", "quick")
        with self.assertRaises(FileExistsError):
            self.start()
        self.assertEqual(self.call("status"), 1)

    def test_too_late_to_launch_or_freeze(self):
        self.start()
        self.t += 180 * 60 - 299
        with patch.object(budget, "run_until") as run, self.assertRaises(ValueError):
            self.call("run", "quick")
        run.assert_not_called()
        self.t += 299
        self.assertEqual(self.call("status"), 1)
        with self.assertRaises(ValueError):
            self.call("freeze")

    def test_special_is_opt_in_named_once_and_only_after_freeze(self):
        for plan in (["build=10", "duel=41"], ["allies=10", "key=5"], ["build=0"], ["quick=2"]):
            with self.subTest(plan=plan), self.assertRaises(ValueError):
                budget.plan(plan, "理由")
        with self.assertRaises(ValueError):
            self.start("--allow", "duel=10")
        self.start("--allow", "duel=10", "--reason", "模拟明确要求")
        with self.assertRaises(ValueError):
            self.call("run", "duel")
        self.t += 180 * 60 - 1
        self.call("freeze")
        with self.assertRaises(ValueError):
            self.call("freeze")
        with patch.object(budget, "run_until", return_value=0) as run:
            for kind in ("allies", "full", "build", "benchmark", "art"):
                with self.subTest(kind=kind), self.assertRaises(ValueError):
                    self.call("run", kind)
            self.assertEqual(self.call("run", "duel"), 0)
            self.assertEqual(run.call_args.args[1], self.t + 600)
            with self.assertRaises(ValueError):
                self.call("run", "duel")
            run.assert_called_once()
        self.t += 50 * 60
        self.assertEqual(self.call("status"), 1)
        with self.assertRaises(ValueError):
            self.call("run", "quick")
        self.t += 601
        self.assertEqual(self.call("status"), 1)

    def test_two_short_attempts_share_a_limit_and_count_before_freeze(self):
        self.start()
        with patch.object(budget, "run_until", side_effect=[1, 0]) as run:
            self.assertEqual(self.call("run", "quick"), 1)
            self.assertEqual(run.call_args.args[1], self.t + 300)
            self.t += 15
            self.assertEqual(self.call("run", "focus"), 0)
            with self.assertRaises(ValueError):
                self.call("run", "quick")
            self.call("freeze")
            with self.assertRaises(ValueError):
                self.call("run", "full")
            self.assertEqual(run.call_count, 2)
        self.assertEqual(budget.deadlines(budget.load(self.folder))[-1], self.t + 1200)

    def test_early_validation_cannot_be_spent_again(self):
        self.start("--allow", "full=48", "--reason", "测试预留时间")
        def short_check(*args, **kwargs):
            self.t += 160
            budget.time.time.return_value = self.t
            return 0
        with patch.object(budget, "run_until", side_effect=short_check) as check:
            self.call("run", "quick")
            with self.assertRaises(ValueError):
                self.call("run", "quick")
            check.assert_called_once()
        self.t += 140
        self.call("freeze")
        with self.assertRaises(ValueError):
            self.call("run", "full")
        self.assertEqual(budget.deadlines(budget.load(self.folder))[-1], self.t + 3600 - 160)

    def test_cancellation_and_stale_permission_block_restart(self):
        self.start()

        def interrupt(cmd, deadline, cancelled, cwd, env):
            with patch.dict(os.environ, env):
                self.assertEqual(budget.require("quick"), deadline)
                with self.assertRaises(ValueError):
                    budget.require("full")
                self.call("close")
                self.assertTrue(cancelled())
                with self.assertRaises(ValueError):
                    budget.require("quick")
                raise TimeoutError()

        with patch.object(budget, "run_until", side_effect=interrupt), self.assertRaises(TimeoutError):
            self.call("run", "quick")
        self.assertTrue(budget.load(self.folder)["runs"][0]["interrupted"])
        self.assertFalse((self.folder / "busy").exists())

    def test_timeout_blocks_any_next_run(self):
        self.start()
        with patch.object(budget, "run_until", side_effect=TimeoutError) as run:
            with self.assertRaises(TimeoutError):
                self.call("run", "quick")
            self.assertEqual(self.call("status"), 1)
            with self.assertRaises(ValueError):
                self.call("run", "quick")
            run.assert_called_once()

    def test_cancellation_stops_descendants(self):
        # 孙进程如果没有被停止，就会在稍后写下文件。
        ready, late = self.folder.with_suffix(".ready"), self.folder.with_suffix(".late")
        child = ("import time; from pathlib import Path; "
                 f"Path({str(ready)!r}).touch(); time.sleep(.8); Path({str(late)!r}).touch()")
        parent = ("import subprocess, sys; "
                  f"subprocess.call([sys.executable, '-B', '-c', {child!r}])")
        with self.assertRaises(TimeoutError):
            budget.run_until([sys.executable, "-B", "-c", parent], time.time() + 3, ready.exists)
        self.assertTrue(ready.exists())
        time.sleep(.85)
        self.assertFalse(late.exists())
