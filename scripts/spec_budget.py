"""从收到任务到交接共用一份时限。所有工作树按父规格编号读取同一份本地记录。"""
import argparse
from contextlib import contextmanager
from datetime import datetime
import json
import math
import os
from pathlib import Path
import re
import subprocess
import sys
import time
import uuid

from process_tree import run_until


ROOT = Path(__file__).resolve().parents[1]
IMPLEMENT = 180 * 60
TOTAL = 240 * 60
HANDOFF = 10 * 60
CHECKS = TOTAL - IMPLEMENT - HANDOFF
SHORT = ("focus", "quick")
SHORT_LIMIT = 5 * 60
AI = (*SHORT, "key", "probe", "allies", "diversity", "full", "EditMode", "PlayMode")
POWERSHELL = {"build": "build-windows", "duel": "run-windows-duel",
              "suite": "run-tests", "bench4v4": "benchmark-4v4"}
SPECIAL = (*AI[2:], *POWERSHELL, "benchmark", "art", "prototype", "clearance")


def directory(spec):
    if not re.fullmatch(r"[1-9][0-9]*|local-[a-z0-9-]+", spec):
        raise ValueError("使用父规格编号，未建票的独立工作用固定的 local-英文名称。")
    common = subprocess.check_output(["git", "rev-parse", "--path-format=absolute", "--git-common-dir"],
                                     cwd=ROOT, encoding="utf-8", timeout=5).strip()
    return Path(common) / "rts-specs" / spec


def plan(items, reason):
    limits = {}
    for item in items:
        kind, _, minutes = item.partition("=")
        if kind not in SPECIAL or kind in limits or not minutes.isdecimal() or int(minutes) < 1:
            raise ValueError(f"专项须指定唯一入口和正整数分钟数，可选 {', '.join(SPECIAL)}。")
        limits[kind] = int(minutes) * 60
    if limits and not reason.strip():
        raise ValueError("须写明设计者明确要求的专项、用途和依据。")
    if len(limits.keys() - {"build"}) > 1 or sum(limits.values()) > CHECKS:
        raise ValueError("最多一项专项及必要的一次构建，合计不得超过 50 分钟。")
    return limits


def save(folder, data):
    tmp = folder / "state.tmp"
    tmp.write_text(json.dumps(data, ensure_ascii=False, indent=2, allow_nan=False), encoding="utf-8")
    tmp.replace(folder / "state.json")


def start(folder, since, limits, reason):
    received = datetime.fromisoformat(since.replace("Z", "+00:00"))
    if received.tzinfo is None or not 0 <= time.time() - received.timestamp() < IMPLEMENT:
        raise ValueError("填写带时区的实际接单时间。时间不能在未来或已超过实现期限。")
    folder.mkdir(parents=True, exist_ok=False)
    save(folder, dict(start=received.timestamp(), frozen=None, limits=limits, reason=reason, runs=[]))


@contextmanager
def exclusive(folder):
    lock = folder / "busy"
    lock.touch(exist_ok=False)
    try:
        yield
    finally:
        lock.unlink()


def load(folder):
    data = json.loads((folder / "state.json").read_text(encoding="utf-8"))
    times = [data["start"]]
    frozen = data["frozen"]
    if frozen is not None and not data["start"] <= frozen < data["start"] + IMPLEMENT:
        raise ValueError("定稿时间无效。")
    for run in data["runs"]:
        times.extend([run["start"], run.get("end", run["start"])])
    now = time.time()
    if (times != sorted(times) or not all(math.isfinite(t) and 0 < t <= now for t in times)
            or (frozen is not None and frozen > now)):
        raise ValueError("时间记录无效或系统时间倒退。")
    return data


def deadlines(data):
    implement = data["start"] + IMPLEMENT
    finish = data["start"] + TOTAL
    allowance = CHECKS if data["limits"] else 2 * SHORT_LIMIT
    early = sum(r["end"] - r["start"] for r in data["runs"] if "end" in r
                and (data["frozen"] is None or r["end"] <= data["frozen"]))
    # 早期检查也扣时，提前定稿不能把剩余实现时间转给验证。
    frozen = data["frozen"] if data["frozen"] is not None else implement
    finish = min(finish, frozen + allowance - early + HANDOFF)
    return implement, finish - HANDOFF, finish


def halted(data):
    runs = data["runs"]
    return (any(r.get("interrupted") or r.get("end", 0) >= r["deadline"] for r in runs)
            or (bool(runs) and bool(runs[-1].get("exit"))
                and (data["frozen"] is not None or len(runs) >= 2)))


def reserve(data, kind, now):
    implement, cutoff, _ = deadlines(data)
    runs = data["runs"]
    if halted(data) or any("end" not in r for r in runs):
        raise ValueError("已有验证失败、超时或中断，保留现有结果并交接。")
    if data["frozen"] is None:
        cutoff = implement
    if kind in SHORT:
        if runs and (len(runs) >= 2 or runs[0]["exit"] == 0 or data["frozen"] is not None):
            raise ValueError("短测只在定稿前首次失败并修正后允许再试一次。")
        seconds = SHORT_LIMIT
    else:
        if kind not in data["limits"] or data["frozen"] is None:
            raise ValueError("专项必须在接单时明确列出，且只能在定稿后执行。")
        if any(r["kind"] == kind for r in runs):
            raise ValueError("该专项只执行一次。")
        seconds = data["limits"][kind]
    spent = sum(r["end"] - r["start"] for r in runs)
    if now + seconds > cutoff or spent + seconds > CHECKS:
        raise ValueError("剩余时间不足以容纳本次检查。不得启动。")
    run = dict(kind=kind, start=now, deadline=now + seconds, token=uuid.uuid4().hex)
    runs.append(run)
    return run


def require(kind):
    """实际启动前再核对一次。旧命令、缺失记录和过期环境变量均不得启动。"""
    spec = os.getenv("RTS_SPEC_ID")
    if not spec:
        raise ValueError("请从 scripts/spec_budget.py 的 run 入口启动。")
    folder = directory(spec)
    runs = load(folder)["runs"]
    if not runs or (folder / "closed").exists():
        raise ValueError("没有进行中的验证。")
    run = runs[-1]
    if ("end" in run or run["kind"] != kind or run["token"] != os.getenv("RTS_SPEC_RUN")
            or not 0 < run["deadline"] - time.time() <= CHECKS):
        raise ValueError("验证入口、执行记录或截止时间不符。")
    return run["deadline"]


def command(kind, args):
    python = [sys.executable, "-B", "-X", "utf8"]
    if kind in AI:
        return [*python, "scripts/ai_checks.py", kind, *args]
    if kind == "benchmark":
        return [*python, "scripts/benchmark.py", *args]
    if kind == "clearance":
        return [*python, "ArtSource/Atlas/Batch4/Probe/run.py", *args]
    if kind == "art":
        if not args or args[0] not in ("Batch1", "Batch2", "Batch3", "Batch4", "M1b", "M1c", "M1d", "Controlled"):
            raise ValueError("请选择已有的 Atlas 取景目录。")
        script, args = f"ArtSource/Atlas/{args[0]}/proof.ps1", args[1:]
    elif kind == "prototype":
        script = "prototype/ai-02/Run-C0Probe.ps1"
    else:
        script = f"scripts/{POWERSHELL[kind]}.ps1"
    return ["pwsh", "-NoProfile", "-NonInteractive", "-File", script, *args]


def display(t):
    return datetime.fromtimestamp(t).astimezone().isoformat(timespec="seconds")


def reserve_atlas_retry(folder, data, now):
    # 仅限设计者确认的首次分组校验失败，原专项截止时间不顺延。
    runs = data["runs"]
    if (folder.name != "local-atlas-controlled-review" or data["start"] != 1797919140
            or data["frozen"] is None or len(runs) != 1 or not (folder / "closed").is_file()
            or (folder / "closed-review01").exists()):
        raise ValueError("不符合本次取景恢复授权。")
    first = runs[0]
    deadline = min(first["deadline"], first["start"] + data["limits"]["art"], deadlines(data)[1])
    if (first["kind"] != "art" or first["args"] != ["Controlled", "-Folder", "Review01"]
            or first["exit"] != 1 or first["interrupted"] or not first["end"] <= now < deadline):
        raise ValueError("原取景记录不符或已超过原专项截止时间。")
    run = dict(kind="art", start=now, deadline=deadline, token=uuid.uuid4().hex,
               reason="设计者明确批准修复清单比较后恢复一次全系取景")
    runs.append(run)
    return run


def execute(folder, kind, args, *, atlas_retry=False):
    if atlas_retry:
        kind, args = "art", ["Controlled", "-Folder", "Review02"]
    cmd = command(kind, args)
    with exclusive(folder):
        data = load(folder)
        closed = (folder / "closed").exists
        if atlas_retry:
            run = reserve_atlas_retry(folder, data, time.time())
        elif closed():
            raise ValueError("规格已停止，不可续跑。")
        else:
            run = reserve(data, kind, time.time())
        run["args"] = args
        save(folder, data)
        print(f"{kind} 最迟于 {display(run['deadline'])} 停止。", flush=True)
        env = dict(os.environ, RTS_SPEC_ID=folder.name, RTS_SPEC_RUN=run["token"])
        code = None
        try:
            if atlas_retry:
                (folder / "closed").rename(folder / "closed-review01")
            code = run_until(cmd, run["deadline"], closed, cwd=ROOT, env=env)
            return code
        finally:
            if atlas_retry and not closed():
                (folder / "closed").touch()
            run.update(end=time.time(), exit=code, interrupted=code is None)
            save(folder, data)


def status(folder):
    data = load(folder)
    implement, cutoff, finish = deadlines(data)
    closed = (folder / "closed").exists()
    now = time.time()
    if closed or now >= finish:
        phase = "已停止"
    elif halted(data) or now >= cutoff or (data["frozen"] is None and now >= implement):
        phase = "只交接"
    else:
        phase = "验证" if data["frozen"] is not None else "实现"
    print(f"{folder.name} {phase}。接单 {display(data['start'])}，实现截止 {display(implement)}，"
          f"验证最迟停止 {display(cutoff)}，交接最迟结束 {display(finish)}。")
    print("已启动", [r["kind"] for r in data["runs"]], "专项上限（秒）", data["limits"])
    end = (folder / "closed").stat().st_mtime if closed else now
    print(f"已用 {(end - data['start']) / 60:.1f} 分钟。")
    return int(phase in ("已停止", "只交接"))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("spec", help="父规格编号或固定的 local-英文名称")
    actions = parser.add_subparsers(dest="action", required=True)
    actions.add_parser("atlas-review02", help="仅恢复已获设计者授权的 Atlas 取景一次")
    begin = actions.add_parser("start")
    begin.add_argument("--since", required=True, help="接到实施任务的时间，含时区")
    begin.add_argument("--allow", action="append", default=[], help="经明确指定的专项入口=分钟数")
    begin.add_argument("--reason", default="")
    for name in ("status", "freeze", "close"):
        actions.add_parser(name)
    check = actions.add_parser("check", help="供 PowerShell 入口核对正在执行的任务")
    check.add_argument("kind", choices=SPECIAL)
    run = actions.add_parser("run")
    run.add_argument("kind", choices=(*SHORT, *SPECIAL))
    run.add_argument("args", nargs=argparse.REMAINDER)
    args = parser.parse_args()
    if args.action == "check":
        if os.getenv("RTS_SPEC_ID") != args.spec:
            raise ValueError("规格编号不符。")
        require(args.kind)
        return 0
    folder = directory(args.spec)
    if args.action == "start":
        start(folder, args.since, plan(args.allow, args.reason), args.reason)
    elif args.action == "freeze":
        with exclusive(folder):
            data = load(folder)
            now = time.time()
            if (data["frozen"] is not None or (folder / "closed").exists() or halted(data)
                    or now >= data["start"] + IMPLEMENT):
                raise ValueError("已定稿、已停止或已到实现期限。不能重新定稿。")
            data["frozen"] = now
            save(folder, data)
    elif args.action == "close":
        # 无需等运行锁释放。即使会话中另有检查正在进行，也可立即停止。
        marker = folder / "closed"
        if not marker.exists():
            marker.touch(exist_ok=False)
        return 0
    elif args.action == "atlas-review02":
        return execute(folder, "art", [], atlas_retry=True)
    elif args.action == "run":
        return execute(folder, args.kind, args.args)
    return status(folder)


if __name__ == "__main__":
    try:
        sys.exit(main())
    except (ValueError, KeyError, TypeError, OSError, subprocess.SubprocessError) as exc:
        sys.exit(f"未能完成操作。{exc}")
