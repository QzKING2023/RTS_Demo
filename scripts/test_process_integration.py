"""第四轮受管进程短测。只在临时目录中写入探针结果，不加载训练程序。"""
import ctypes
import json
import os
from pathlib import Path
import shutil
import site
import subprocess
import sys
import tempfile
import time
import uuid

import phase3_ml as ml
from process_tree import EXIT_RESERVE
import spec_budget


def uptime():
    # Windows 上 Python 3.11 和 3.14 的 monotonic() 原点不同。
    ticks = ctypes.windll.kernel32.GetTickCount64
    ticks.restype = ctypes.c_ulonglong
    return ticks() / 1000


def isolated(python, entry, *args):
    bootstrap = ("import sys; sys.path.insert(0, sys.argv[1]); "
                 f"from test_process_integration import {entry}; {entry}(*sys.argv[2:])")
    return [str(python), "-I", "-B", "-u", "-X", "utf8", "-c", bootstrap,
            str(ml.SCRIPTS), *map(str, args)]


def check_environment():
    python, home = ml.interpreter(ml.config_file())
    ml.check_runtime(python, home)
    if not sys.flags.isolated or site.ENABLE_USER_SITE or home / "Lib/site-packages" in map(Path, sys.path):
        raise AssertionError("实际解释器没有隔离用户包或系统包。")


def launch_writer(folder, case, deadline, reply):
    check_environment()
    command = isolated(sys.executable, "write_reply", folder, case, deadline, reply, os.getpid())
    sys.exit(subprocess.call(command))


def write_reply(folder, case, deadline, reply, parent):
    check_environment()
    archive = Path(folder) / case
    pending = archive / "pending"
    pending.mkdir()
    now = uptime()
    due = now
    if case == "timeout":
        due += float(deadline) - EXIT_RESERVE - time.time() + 1
    elif case in ("close", "crash"):
        due += 2
    evidence = dict(parent=int(parent), writer=os.getpid(), executable=sys.executable,
                    prefix=sys.prefix, base=sys.base_prefix, isolated=sys.flags.isolated,
                    user_site=site.ENABLE_USER_SITE, ready=now, due=due)
    (pending / "runtime.json").write_text(json.dumps(evidence), encoding="utf8")
    (archive / "ready").touch()
    time.sleep(max(0, due - uptime()))
    (pending / "result").write_text(reply, encoding="ascii")
    (archive / "returned").write_text(reply, encoding="ascii")


def supervise(folder, case, deadline, token, reply):
    if case == "crash":
        check_environment()
    folder = Path(folder)
    archive = folder / case
    closed = archive / "closed"

    def cancelled():
        if (archive / "ready").exists():
            if case == "crash":
                os._exit(37)  # 跳过 finally，只能依靠系统关闭作业句柄。
            if case == "close":
                closed.touch()
        return closed.exists()

    python, _ = ml.interpreter(ml.config_file())
    command = isolated(python, "launch_writer", folder, case, deadline, reply)
    run = dict(archive=case, deadline=float(deadline), token=token)
    # 正式发布路径内部调用 run_until(..., confirm_exit=True)。
    code = ml.execute(folder, command, run, cancelled, os.environ.copy())
    if code != 0:
        raise AssertionError(f"探针异常退出，退出码 {code}，见 {archive / 'process.log'}")


def confirm_dead(pid):
    import _winapi

    try:
        handle = _winapi.OpenProcess(0x00100000, False, pid)  # SYNCHRONIZE
    except OSError as error:
        if error.winerror == 87:  # PID 已释放。
            return
        raise
    try:
        if _winapi.WaitForSingleObject(handle, 500) != _winapi.WAIT_OBJECT_0:
            raise AssertionError(f"进程 {pid} 仍在运行。")
    finally:
        _winapi.CloseHandle(handle)


def interrupted(folder, case, limit):
    archive = folder / case
    token = uuid.uuid4().hex
    deadline = min(limit, time.time() + (5 if case == "timeout" else 10) + EXIT_RESERVE)
    args = (folder, case, deadline, token, token)
    if case == "crash":
        # 外层短测作业一直存活，避免额外的作业清理掩盖父进程异常后的泄漏。
        python, _ = ml.interpreter(ml.config_file())
        result = subprocess.run(isolated(python, "supervise", *args), timeout=deadline - time.time())
        if result.returncode != 37:
            raise AssertionError(f"父进程未按预期异常退出，退出码 {result.returncode}")
        reason = "父进程异常退出，退出码 37"
    else:
        try:
            supervise(*args)
        except TimeoutError as error:
            if not str(error).startswith(("到达时限", "已进入作业清理时间")):
                raise
            if case == "close":
                if not (archive / "closed").exists() or time.time() >= deadline - EXIT_RESERVE:
                    raise AssertionError("未在超时前主动关闭。") from error
                reason = "主动关闭"
            else:
                if time.time() < deadline - EXIT_RESERVE:
                    raise AssertionError("尚未到达运行时限。") from error
                reason = "超时"
        else:
            raise AssertionError("中断后仍正常返回。")

    pending = archive / "pending"
    evidence = json.loads((pending / "runtime.json").read_text(encoding="utf8"))
    print(reason, evidence, flush=True)
    if not (archive / "ready").exists() or evidence["ready"] >= evidence["due"]:
        raise AssertionError("写入进程未就绪或没有安排延迟写入。")
    confirm_dead(evidence["parent"])
    confirm_dead(evidence["writer"])
    confirmed = uptime()
    if confirmed >= evidence["due"]:
        raise AssertionError(f"未在预定写入前确认两个进程退出，确认时刻 {confirmed:.3f}。")
    time.sleep(evidence["due"] - confirmed + .25)
    observed = uptime()
    if observed <= evidence["due"]:
        raise AssertionError("观察窗口未跨过预定写入时刻。")
    if any(path.exists() for path in (pending / "result", archive / "returned", archive / "completed")):
        raise AssertionError("中断后仍有迟写、完成回执或已发布目录。")
    print(f"{reason}通过，{confirmed:.3f} 已确认两个进程退出，"
          f"{observed:.3f} 核对无迟写、无回执、未发布。", flush=True)


def receipts(folder, limit):
    print("开始核对批准解释器、隔离环境与正常回执。", flush=True)
    token = uuid.uuid4().hex
    supervise(folder, "current", limit, token, token)
    completed = folder / "current" / "completed"
    if (completed / "result").read_text(encoding="ascii") != token:
        raise AssertionError("正常回执未发布对应结果。")
    print("批准解释器、隔离与本次回执通过", (completed / "runtime.json").read_text(encoding="utf8"),
          flush=True)
    old = (folder / "current" / "returned").read_text(encoding="ascii")
    stale = folder / "stale"
    print("开始核对新进程返回上一次回执的处理。", flush=True)
    try:
        supervise(folder, "stale", limit, uuid.uuid4().hex, old)
    except ValueError as error:
        if not str(error).startswith("未确认正式程序正常返回"):
            raise
    else:
        raise AssertionError("错误接受了上一次的回执。")
    if ((stale / "returned").read_text(encoding="ascii") != old
            or (stale / "pending/result").read_text(encoding="ascii") != old
            or (stale / "completed").exists()):
        raise AssertionError("旧回执内容或拒绝后的输出状态不符。")
    print("旧回复失效通过，真实子进程返回零，旧回执被拒，结果仍在 pending。", flush=True)


def main():
    limit = spec_budget.require("process-integration")
    folder = Path(tempfile.mkdtemp(prefix="phase3-process-"))
    print(f"进程集成现场 {folder}，全部通过后清理。", flush=True)
    receipts(folder, limit)
    for case, name in (("close", "主动关闭"), ("timeout", "超时"), ("crash", "父进程异常退出")):
        print(f"开始检查{name}。", flush=True)
        interrupted(folder, case, limit)
    spec_budget.require("process-integration")
    shutil.rmtree(folder)
    print("受管进程集成五例全部通过。", flush=True)


if __name__ == "__main__":
    main()
