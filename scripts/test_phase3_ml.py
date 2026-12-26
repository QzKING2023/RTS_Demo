"""用临时工时记录和模拟的进程返回值核对专项边界。"""
import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import time
import unittest
from unittest.mock import Mock, patch

import phase3_ml as ml
import spec_budget as budget


class ManagedMLTest(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.folder = Path(temp.name) / "local-test"
        self.folder.mkdir()
        now = time.time()
        self.data = dict(start=now - 2, frozen=now - 1, runs=[],
                         limits=budget.plan(["ml-train=1"], "核对训练入口"))
        budget.save(self.folder, self.data)

    def test_no_permission_or_before_freeze(self):
        with patch.object(budget, "command") as command:
            with self.assertRaisesRegex(ValueError, "专项必须"):
                budget.execute(self.folder, "ml-interact", [])
            self.data["frozen"] = None
            budget.save(self.folder, self.data)
            with self.assertRaisesRegex(ValueError, "专项必须"):
                budget.execute(self.folder, "ml-train", [])
            command.assert_not_called()

    def test_no_command_override_or_missing_program(self):
        with patch.object(ml, "SCRIPTS", self.folder):
            for kind in ml.PROGRAMS:
                with self.assertRaisesRegex(ValueError, "附加参数"):
                    budget.command(kind, ["-c", "print(1)"])
            with self.assertRaisesRegex(ValueError, "缺少正式程序"):
                budget.execute(self.folder, "ml-train", [])
        self.assertEqual(budget.load(self.folder)["runs"], [])

    def test_interpreter_requires_local_approval(self):
        config = self.folder / "python.txt"
        with self.assertRaises(FileNotFoundError):
            ml.interpreter(config)
        for candidate in ("", "python", str(Path(__file__).resolve())):
            config.write_text(candidate, encoding="utf-8")
            with self.assertRaises(ValueError):
                ml.interpreter(config)

    @unittest.skipUnless(os.name == "nt", "本机配置限 Windows")
    def test_virtual_environment_must_be_isolated_and_active(self):
        config = self.folder / "python.txt"
        root = self.folder / "venv"
        python = root / "Scripts" / "python.exe"
        python.parent.mkdir(parents=True)
        python.touch()
        config.write_text(str(python), encoding="utf-8")
        cfg = root / "pyvenv.cfg"
        cfg.write_text("include-system-site-packages = true", encoding="utf-8")
        with self.assertRaisesRegex(ValueError, "隔离"):
            ml.interpreter(config)
        cfg.write_text(f"home = {self.folder}\ninclude-system-site-packages = false", encoding="utf-8")
        approved = ml.interpreter(config)
        with patch.multiple(sys, executable=str(python), prefix=str(root), base_prefix=str(self.folder)):
            ml.check_runtime(*approved)
            for attr, value in (("prefix", self.folder), ("base_prefix", root),
                                ("base_prefix", root.parent.parent), ("executable", cfg)):
                with patch.object(sys, attr, str(value)), self.assertRaises(ValueError):
                    ml.check_runtime(*approved)

    def test_timeout_keeps_partial_output_and_blocks_retry(self):
        pending = self.folder / "ml-train" / "pending"

        def timeout(cmd, deadline, closed, **opts):
            run = budget.load(self.folder)["runs"][-1]
            self.assertEqual(run["deadline"], deadline)
            self.assertEqual(opts["env"]["RTS_SPEC_RUN"], run["token"])
            pending.mkdir()
            (pending / "partial").write_bytes(b"partial")
            raise TimeoutError

        with (patch.object(budget, "command", return_value=["ml-train"]),
              patch("process_tree.run_until", side_effect=timeout) as runner):
            with self.assertRaises(TimeoutError):
                budget.execute(self.folder, "ml-train", [])
            with self.assertRaises(ValueError):
                budget.execute(self.folder, "ml-train", [])
            runner.assert_called_once()
        self.assertTrue(budget.load(self.folder)["runs"][0]["interrupted"])
        self.assertTrue((pending / "partial").is_file())
        self.assertFalse((pending.parent / "completed").exists())

    def invoke(self, torch, main):
        with (patch.dict(sys.modules, torch=torch), patch.object(sys, "path", sys.path.copy()),
              patch.dict(os.environ, RTS_SPEC_ID=self.folder.name, RTS_SPEC_RUN="current"),
              patch.object(budget, "require", return_value=time.time() + 30),
              patch.object(budget, "directory", return_value=self.folder),
              patch.object(ml, "config_file", return_value=self.folder / "python.txt"),
              patch.object(ml, "interpreter", return_value=(None, None)),
              patch.object(ml, "check_runtime"),
              patch.object(ml.runpy, "run_path", return_value={"main": main})):
            return ml.worker("ml-train")

    def test_import_failure_keeps_environment(self):
        archive = self.folder / "ml-train"
        archive.mkdir()
        with self.assertRaises(ModuleNotFoundError):
            self.invoke(None, Mock())
        info = json.loads((archive / "environment.json").read_text(encoding="utf-8"))
        self.assertEqual(info["base_prefix"], sys.base_prefix)
        self.assertEqual(info["weights"], "随机初始化")

    def test_only_integer_zero_creates_receipt(self):
        archive = self.folder / "ml-train"
        archive.mkdir()
        torch = Mock(__version__="test")
        torch.version.cuda = "12.8"
        torch.cuda.get_device_name.return_value = "test"
        for value in (None, False, 0.0):
            with self.assertRaises(TypeError):
                self.invoke(torch, Mock(return_value=value))
            self.assertFalse((archive / "returned").exists())
            (archive / "pending").rmdir()
        with self.assertRaises(SystemExit):
            self.invoke(torch, Mock(side_effect=SystemExit(0)))
        self.assertFalse((archive / "returned").exists())
        (archive / "pending").rmdir()
        self.assertEqual(self.invoke(torch, Mock(return_value=0)), 0)
        self.assertEqual((archive / "returned").read_text(), "current")

    def test_zero_exit_without_receipt_cannot_publish(self):
        with (patch.object(budget, "command", return_value=["ml-train"]),
              patch("process_tree.run_until", return_value=0),
              self.assertRaisesRegex(ValueError, "正常返回")):
            budget.execute(self.folder, "ml-train", [])
        self.assertFalse((self.folder / "ml-train" / "completed").exists())

    def test_no_cpu_fallback(self):
        torch = Mock(__version__="test")
        torch.version.cuda = None
        torch.cuda.is_available.return_value = False
        archive = self.folder / "ml-train"
        archive.mkdir()
        main = Mock()
        with self.assertRaisesRegex(RuntimeError, "CUDA"):
            self.invoke(torch, main)
        main.assert_not_called()
        self.assertTrue((archive / "environment.json").is_file())

    @unittest.skipUnless(os.name == "nt", "仅核对 Windows 作业对象")
    def test_timeout_stops_real_descendant_before_late_write(self):
        from process_tree import EXIT_RESERVE, run_until

        ready, late = self.folder / "ready", self.folder / "late"
        writer = ("from pathlib import Path; import time; "
                  f"Path({str(ready)!r}).touch(); time.sleep(2); Path({str(late)!r}).touch()")
        parent = ("import subprocess, sys; "
                  f"subprocess.call([sys.executable, '-B', '-c', {writer!r}])")
        with self.assertRaisesRegex(TimeoutError, "到达时限|清理时间"):
            run_until([sys.executable, "-B", "-c", parent], time.time() + 1.5 + EXIT_RESERVE,
                      lambda: False, confirm_exit=True)
        self.assertTrue(ready.exists())
        time.sleep(2.1)
        self.assertFalse(late.exists())

    @unittest.skipUnless(os.name == "nt", "仅核对 Windows 作业对象")
    def test_abrupt_parent_exit_stops_writer(self):
        ready = self.folder / "ready"
        late = self.folder / "late"
        writer = ("from pathlib import Path; import time; "
                  f"Path({str(ready)!r}).touch(); time.sleep(1); Path({str(late)!r}).touch()")
        # 模拟工时工具被强制结束，跳过 Python 的 finally，必须由系统停止写入。
        supervisor = (
            "import os, sys, time\n"
            "from process_tree import process_tree\n"
            f"with process_tree([sys.executable, '-B', '-c', {writer!r}]):\n"
            "    end = time.monotonic() + 4\n"
            f"    while not os.path.exists({str(ready)!r}) and time.monotonic() < end:\n"
            "        time.sleep(.01)\n"
            "    os._exit(0)")
        subprocess.run([sys.executable, "-B", "-c", supervisor], cwd=ml.SCRIPTS,
                       check=True, timeout=6)
        self.assertTrue(ready.exists())
        time.sleep(1.1)
        self.assertFalse(late.exists())
