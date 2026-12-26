"""复用计时自测的临时目录、模拟授权、时钟和进程入口。"""
import json
from unittest.mock import patch

import spec_budget as budget


class PreflightCases:
    def rejections(self):
        folder = self.folder.parent / "preflight-rejections"
        return {p.name: json.loads(p.read_text(encoding="utf-8")) for p in folder.glob("*.json")}

    def rejected(self, error):
        before = self.rejections()
        state = self.folder / "state.json"
        original = state.read_bytes()
        calls = self.launch.call_count
        with self.assertRaises(error) as caught:
            self.run_job()
        self.assertEqual(state.read_bytes(), original)
        self.assertEqual(self.launch.call_count, calls)
        after = self.rejections()
        self.assertEqual(len(after), len(before) + 1)
        name, = after.keys() - before.keys()
        record = after[name]
        self.assertIs(record["started"], False)
        self.assertEqual(record["ticket"], "first")
        self.assertEqual(record["kind"], "focus")
        self.assertEqual(record["reason"], str(caught.exception))
        return record

    def test_project_and_busy_locks_preserve_first_attempt(self):
        self.start()
        self.candidate()
        project = budget.ROOT / "Temp/UnityLockfile"
        project.parent.mkdir(parents=True)
        for path, error in [(project, ValueError), (self.folder.parent / "validation.busy", FileExistsError),
                            (self.folder / "busy", FileExistsError)]:
            with self.subTest(lock=path.name):
                path.write_bytes(b"owner")
                self.assertIn(path.name, self.rejected(error)["reason"])
                self.assertEqual(path.read_bytes(), b"owner")
                path.unlink()
        self.assertEqual(self.run_job(), 0)
        self.assertEqual([r["attempt"] for r in budget.load(self.folder)["runs"]], [1])
        self.assertEqual(len(self.rejections()), 3)

    def test_supplement_locks_leave_one_claim_after_release(self):
        self.passed_original()
        self.permit()
        state = self.folder / "state.json"
        original = state.read_bytes()
        record = budget.supplement_folder(self.folder, "first")
        project = budget.ROOT / "Temp/UnityLockfile"
        project.parent.mkdir(parents=True)
        for path, error in [(project, ValueError), (self.folder.parent / "validation.busy", FileExistsError),
                            (self.folder / "busy", FileExistsError)]:
            with self.subTest(lock=path.name):
                path.write_bytes(b"owner")
                before = self.rejections()
                with self.assertRaises(error):
                    self.supplement()
                self.launch.assert_not_called()
                self.assertFalse(record.exists())
                self.assertEqual(state.read_bytes(), original)
                self.assertEqual(path.read_bytes(), b"owner")
                after = self.rejections()
                name, = after.keys() - before.keys()
                refusal = after[name]
                self.assertEqual((refusal["kind"], refusal["ticket"]), ("supplement", "first"))
                self.assertIs(refusal["started"], False)
                self.assertIn(path.name, refusal["reason"])
                path.unlink()
        self.assertEqual(self.supplement(), 0)
        saved = (record / "state.json").read_bytes()
        with self.assertRaises(ValueError):
            self.supplement()
        self.launch.assert_called_once()
        self.assertTrue((record / "closed").exists())
        self.assertEqual((record / "state.json").read_bytes(), saved)
        self.assertEqual(state.read_bytes(), original)

    def test_authorization_and_remaining_time_rejections(self):
        self.start()
        self.rejected(FileNotFoundError)
        self.candidate()
        self.now += 225 * 60
        self.assertIn("剩余时间", self.rejected(ValueError)["reason"])

    def test_deadline_expires_before_save(self):
        self.start()
        self.candidate()
        command = budget.command

        def delayed(kind, args):
            self.now += 5 * 60
            return command(kind, args)

        with patch.object(budget, "command", side_effect=delayed):
            self.assertIn("登记前", self.rejected(ValueError)["reason"])

    def test_competing_request_during_preflight(self):
        self.start()
        self.candidate()
        reserve = budget.reserve

        def compete(*args, **kwargs):
            run = reserve(*args, **kwargs)
            self.assertEqual(budget.load(self.folder)["runs"], [])
            self.assertIn("validation.busy", self.rejected(FileExistsError)["reason"])
            return run

        with patch.object(budget, "reserve", side_effect=compete):
            self.assertEqual(self.run_job(), 0)
        self.launch.assert_called_once()
        self.assertEqual(len(self.rejections()), 1)
        self.assertEqual(len(budget.load(self.folder)["runs"]), 1)

    def test_lock_after_registration_stops_child_without_refund(self):
        self.start()
        self.candidate()
        project = budget.ROOT / "Temp/UnityLockfile"
        project.parent.mkdir(parents=True)

        def late_lock(*args, **kwargs):
            project.touch()
            return self.check(*args, **kwargs)

        self.launch.side_effect = late_lock
        with self.assertRaisesRegex(ValueError, "UnityLockfile"):
            self.run_job()
        run, = budget.load(self.folder)["runs"]
        self.assertTrue(run["interrupted"])
        self.assertTrue(project.exists())
        self.assertFalse(self.rejections())

    def test_compile_then_assertion_failure_exhaust_attempts(self):
        self.start()
        self.candidate()
        self.result = 1
        self.assertEqual(self.run_job(), 1)
        self.head = "d" * 40
        self.candidate(attempt=2)
        project = budget.ROOT / "Temp/UnityLockfile"
        project.parent.mkdir(parents=True)
        project.touch()
        self.assertIn("UnityLockfile", self.rejected(ValueError)["reason"])
        project.unlink()
        self.result = 2
        self.assertEqual(self.run_job(), 2)
        self.assertEqual(len(self.rejections()), 1)
        self.head = "e" * 40
        self.candidate(attempt=3)
        self.assertIn("次数", self.rejected(ValueError)["reason"])
        self.assertEqual([r["exit"] for r in budget.load(self.folder)["runs"]], [1, 2])

    def test_timeout_after_launch_blocks_further_validation(self):
        self.start()
        self.candidate()
        self.launch.side_effect = TimeoutError("模拟验证超时")
        with self.assertRaises(TimeoutError):
            self.run_job()
        run, = budget.load(self.folder)["runs"]
        self.assertTrue(run["interrupted"])
        self.assertIsNone(run["exit"])
        self.assertFalse(self.rejections())
        self.head = "d" * 40
        self.candidate(attempt=2)
        self.assertIn("超时", self.rejected(ValueError)["reason"])
