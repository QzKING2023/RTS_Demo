"""只用队列和临时目录中的虚构记录核对归档例外。"""
import json
from pathlib import Path
import tempfile
import unittest

import phase2_queue as queue
import spec_budget


class ArchiveTests(unittest.TestCase):
    def setUp(self):
        data = queue.read(queue.DOCS / "phase2-queue.json")
        self.tasks = {t["id"]: t for t in data["tasks"]}
        self.tank = self.tasks["1-7b"]
        self.passed = set(self.tasks["1-9"]["needs"]) - {"1-7b"}
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.path = Path(tmp.name) / self.tank["followup"]
        self.path.mkdir()
        (self.path / "closed").touch()
        self.state = {
            "start": 100, "frozen": 101, "limits": {"build": 900, "benchmark": 360},
            "revision": "fd037dd24769d8bac33b4b1d3af597f21f7bb9de",
            "fix": self.path.name.removeprefix("retest-"),
            "runs": [
                dict(kind="build", args=spec_budget.TANK_BUILD, start=102, deadline=1002,
                     end=110, exit=0, interrupted=False),
                dict(kind="benchmark", args=spec_budget.tank_args(self.path.name), start=111,
                     deadline=471, end=120, exit=1, interrupted=False),
            ],
        }

    def allowed(self):
        (self.path / "state.json").write_text(json.dumps(self.state), encoding="utf8")
        return queue.archive_exception(self.tank, self.path)

    def test_only_archive(self):
        allowed = self.allowed()
        self.assertTrue(allowed)
        self.assertTrue(queue.dependencies_met("1-9", self.tasks["1-9"], self.passed, set(), allowed))
        for i in ("2-1a", "5-6d"):
            task = self.tasks[i]
            passed = (set(task["needs"]) | {"prepare"}) - {"1-9"}
            self.assertFalse(queue.dependencies_met(i, task, passed, set(task.get("evidenceFrom", [])), allowed))
        self.assertNotIn("1-7b", self.passed)
        self.assertFalse(queue.dependencies_met("other", {"needs": ["1-7b"]}, self.passed, set(), allowed))
        self.assertFalse(queue.dependencies_met("5-6d", self.tasks["5-6d"],
                                                self.passed | {"1-9"}, set(), allowed))

    def test_missing_decision(self):
        del self.tank["conditionalClosure"]
        self.assertFalse(queue.dependencies_met("1-9", self.tasks["1-9"], self.passed, set(), self.allowed()))

    def test_all_original_dependencies(self):
        archive = self.tasks["1-9"]
        queue.check_archive_needs(archive["needs"])
        for item in archive["needs"]:
            with self.subTest(item=item):
                with self.assertRaises(SystemExit):
                    queue.check_archive_needs(set(archive["needs"]) - {item})
                if item != "1-7b":
                    self.assertFalse(queue.dependencies_met("1-9", archive, self.passed - {item}, set(), True))

    def test_wrong_scope_or_record(self):
        for record, key, value in (
            (self.tank["conditionalClosure"], "onlyFor", "5-6d"),
            (self.tank["conditionalClosure"], "review", ""),
            (self.tank, "candidate", "13fe82e"),
            (self.tank, "followup", "recheck-20261224"),
            (self.tank, "status", "通过"),
            (self.state, "revision", "fd037dd" + "0" * 33),
            (self.state, "frozen", None),
            (self.state["runs"][1], "exit", 0),
            (self.state["runs"][1], "interrupted", True),
        ):
            with self.subTest(key=key):
                original = record[key]
                record[key] = value
                with self.assertRaises((SystemExit, ValueError)):
                    self.allowed()
                record[key] = original
        (self.path / "closed").unlink()
        with self.assertRaises(ValueError):
            self.allowed()


if __name__ == "__main__":
    unittest.main()
