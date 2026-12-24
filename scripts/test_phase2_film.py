"""只用临时小样核对采集凭据和离线比较器，不生成或重演对局。"""
import json
import os
from pathlib import Path
import subprocess
import sys
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch

from scripts.film import compare as c
from scripts.film import capture as capture


class CaptureTest(unittest.TestCase):
    def test_duel_budget_from_film_script_path(self):
        # 独立解释器重现 film.py 的搜索顺序，避免本进程已导入的包掩盖同名冲突。
        code = """
import importlib.util
import os
from pathlib import Path
import sys
import time

scripts = Path(sys.argv[1])
sys.path[:0] = [str(scripts), str(scripts / "film")]
import spec_budget as budget

# 若包入口丢失，直接失败，绝不导入或执行封装脚本。
assert Path(importlib.util.find_spec("film").origin) == scripts / "film/__init__.py"
head = "a" * 40
note = Path.cwd() / budget.FILM / budget.FILM_NOTE
digest = Path.cwd() / budget.DIGEST_SPEC / budget.FILM_NOTE
digest.mkdir(parents=True)
(digest / "closed").touch()
deadline = time.time() + 60
states = {
    note: dict(revision=head, runs=[dict(kind="duel", token="offline", deadline=deadline)]),
    digest: dict(revision=head, frozen=1, runs=[dict(kind="allies", args=["--film-digests"],
                                                    end=2, deadline=3, exit=0)]),
}
budget.directory = lambda spec: Path.cwd() / spec
budget.active_folder = lambda folder: folder / budget.FILM_NOTE
budget.load = states.__getitem__
budget.git = lambda key, *args: {"branch": "QzKING2023/phase2", "status": "", "rev-parse": head,
                                "merge-base": "", "diff": "changed"}[key]
os.environ.update(RTS_SPEC_ID=budget.FILM, RTS_SPEC_RUN="offline", RTS_PHASE2_FOLLOWUP=budget.FILM_NOTE)
exists = Path.exists
Path.exists = lambda path: False if path.name == "UnityLockfile" else exists(path)
assert "film.capture" not in sys.modules
assert budget.require("duel") == deadline
assert Path(sys.modules["film.capture"].__file__) == scripts / "film/capture.py"
"""
        with TemporaryDirectory() as tmp:
            env = {k: v for k, v in os.environ.items() if not k.startswith("RTS_")}
            subprocess.run([sys.executable, "-I", "-B", "-X", "utf8", "-c", code,
                            str(Path(__file__).resolve().parent)], cwd=tmp, env=env, check=True, timeout=10)

    def test_parent_must_be_clean_unlocked_and_distinct(self):
        with TemporaryDirectory() as tmp, patch.object(capture, "ROOT", Path(tmp)):
            answers = {"branch": "QzKING2023/phase2", "status": "", "rev-parse": "a" * 40}
            def git(key, *args):
                return answers[key]
            self.assertEqual(capture.parent(git), "a" * 40)
            for key, value in (("branch", "main"), ("status", " M file"), ("rev-parse", c.BASE)):
                with patch.dict(answers, {key: value}), self.assertRaises(ValueError):
                    capture.parent(git)
            (Path(tmp) / "Temp").mkdir()
            (Path(tmp) / "Temp/UnityLockfile").touch()
            with self.assertRaises(ValueError):
                capture.parent(git)

    def test_partial_log_and_stop(self):
        with TemporaryDirectory() as tmp:
            log, closed = Path(tmp) / "unity.log", Path(tmp) / "closed"
            guard = capture.log_guard(log, closed)
            log.write_bytes(b"import\nexample.cs(1,2): error C")
            self.assertFalse(guard())
            with log.open("ab") as stream:
                stream.write(b"S1234: failure\n")
            with self.assertRaises(ValueError):
                guard()
            closed.touch()
            self.assertTrue(guard())

    def test_reference_reuse_pins_source_exporter_and_csv(self):
        with TemporaryDirectory() as tmp, patch.object(capture, "OUT", Path(tmp).resolve() / "old"):
            source = capture.OUT / c.BASE
            out = source.parent.parent / "new"
            sha = "d2b8c5124a824e93ea928e0ca5d2ef0448385316450102ebabe3798d7da09481"
            source.mkdir(parents=True)
            capture.save(source / "request.json", dict(spec=capture.SPEC, revision=c.BASE, exporterSha256=sha))
            capture.save(source / "exit.json", dict(exit=0))
            capture.save(source / "checked.json", dict(last=capture.LAST, report=dict(tests=1),
                                                       results={1: [0, 1], 2: [1, 2]}))
            capture.save(capture.OUT / "comparison.json", dict(reference=c.BASE, revision="first",
                         last=capture.LAST, exporterSha256=sha))
            hashes = {}
            for size in capture.LAST:
                folder = source / f"{size}v{size}"
                folder.mkdir()
                for name in ("ordinary.csv", "opening.json", "source.json"):
                    (folder / name).write_bytes(name.encode())
                hashes[size] = capture.hashlib.sha256(b"ordinary.csv").hexdigest()
            with (patch.object(capture, "records", return_value={1: (0, 1), 2: (1, 2)}),
                  patch.dict(capture.BASE_CSV, hashes)):
                for exporter, revision in (("wrong", "first"), (sha, "wrong")):
                    with self.assertRaises(ValueError):
                        capture.reuse_reference(out, exporter, revision, True)
                capture.reuse_reference(out, sha, "first", True)
                self.assertFalse(out.exists())
                capture.reuse_reference(out, sha, "first", False)
                self.assertEqual(c.read(out / c.BASE / "origin.json")["source"], str(source))
                (folder / "ordinary.csv").write_bytes(b"changed")
                with self.assertRaises(ValueError):
                    capture.reuse_reference(out, sha, "first", True)
                self.assertEqual((out / c.BASE / "2v2/ordinary.csv").read_bytes(), b"ordinary.csv")

    def test_fresh_evidence_requires_both_complete_matches(self):
        with TemporaryDirectory() as tmp, patch.object(capture, "LAST", {1: 1, 2: 1}):
            root = Path(tmp)
            def records():
                return capture.records(root, c.BASE, "sha")
            for size, name in c.MAPS.items():
                path = root / f"{size}v{size}"
                path.mkdir()
                capture.save(path / "opening.json", dict(Map=name, Seed=73, SeatsPerTeam=size, Tick=0,
                             Scenario="Ordinary", Opening="Encounters", TickRate=30))
                info = dict(revision=c.BASE, map=name, seed=73, seats=size, tick=1, winner=0, shots=2,
                            scenario="Ordinary", opening="Encounters", tickRate=30, finished=True,
                            kind="CaptureBattle", exporterSha256="sha")
                source = path / "source.json"
                capture.save(source, info)
                csv = path / "ordinary.csv"
                rows = ",".join(c.DIGEST) + "\n" + "".join(f"{i}" + ",0123456789ABCDEF" * 11 + "\n" for i in range(2))
                csv.write_text(rows)
                if size == 1:
                    with self.assertRaises(FileNotFoundError):
                        records()
            self.assertEqual(records(), {1: (0, 2), 2: (0, 2)})
            with self.assertRaises(FileExistsError):
                capture.save(source, info)
            for key, value in (("revision", "a" * 40), ("exporterSha256", "other"), ("finished", False),
                               ("winner", -1), ("tick", 0), ("map", "CanisFjord")):
                source.write_text(json.dumps({**info, key: value}))
                with self.assertRaises(ValueError):
                    records()
            source.write_text(json.dumps(info))
            for bad in (rows.splitlines()[0] + "\n", rows + "\n", rows.replace("\n0,", "\n1,")):
                csv.write_text(bad)
                with self.assertRaises(ValueError):
                    records()


class EvidenceTest(unittest.TestCase):
    def test_tracks_do_not_substitute_for_simulation(self):
        with TemporaryDirectory() as tmp:
            root = Path(tmp)
            candidate = "a" * 40
            old, new = root / "old", root / "new"
            def save(path, value):
                path.write_text(json.dumps(value), encoding="utf8")
            def compare(size=1):
                return c.compare(old, new, candidate, root, size)
            for folder, commit in ((old, c.BASE), (new, candidate)):
                path = folder / "1v1"
                path.mkdir(parents=True)
                save(folder / "film.json", dict(revision=commit))
                save(path / "request.json", dict(Commit=commit, Exit=0))
                save(path / "opening.json", dict(Map="CanisFjord", Seed=73, SeatsPerTeam=1, Tick=0,
                                                 TickRate=30, Scenario="Ordinary", Opening="Encounters"))
                save(path / "finish.json", dict(map="CanisFjord", seed=73, seats=1, speed=1, winner=0,
                                                tick=1, frames=1, build=commit[:32]))
                (path / "camera.csv").write_text(",".join(c.CAMERA) + "\n0,1,2,3,0.4,overview,0,0,0\n")
            self.assertEqual(compare()["镜头"], ("一致", 1))
            self.assertEqual(compare()["模拟"][0], "未测")
            self.assertEqual(compare(2)["开局与结算"][0], "未测")
            data = ",".join(c.DIGEST) + "\n" + "".join(str(i) + (",0123456789ABCDEF" * 11) + "\n" for i in range(2))
            for commit in (c.BASE, candidate):
                path = root / commit / "1v1"
                path.mkdir(parents=True)
                save(path / "source.json", dict(revision=commit, map="CanisFjord", seed=73,
                                               seats=1, kind="CaptureBattle", tick=1))
                (path / "ordinary.csv").write_text(data)
            self.assertEqual(compare()["模拟"], ("一致", 2))
            (path / "ordinary.csv").write_text(data[:-2] + "0\n")
            self.assertIn("Events", compare()["模拟"][1])
            (path / "ordinary.csv").write_text(data.splitlines()[0] + "\n")
            self.assertEqual(compare()["模拟"][0], "未通过")
            (new / "1v1/camera.csv").write_text(",".join(c.CAMERA) + "\n0,1,2,3,0.5,overview,0,0,0\n")
            self.assertIn("zoom", compare()["镜头"][1])
