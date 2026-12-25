"""阶段 2 只读核对。不会领取、合入、关闭或分派任务。"""
import argparse
import json
import re
import subprocess
import xml.etree.ElementTree as ET
from graphlib import TopologicalSorter
from pathlib import Path

import spec_budget

ROOT = Path(__file__).resolve().parents[1]
DOCS = ROOT / "docs"
ARCHIVE_NEEDS = {"prepare", "1-1", "1-4a", "1-4b", "1-4c", "1-5", "1-6", "1-7a",
                 "1-7b", "1-8a", "1-8b", "1-8c", "1-8d", "digest"}
TANK_NOTE = "retest-1ce38dce9943037c57c34889d0848130f4cc710a"
TANK_REVISION = "fd037dd24769d8bac33b4b1d3af597f21f7bb9de"


def git(*args):
    return subprocess.check_output(["git", *args], cwd=ROOT, encoding="utf8").strip()


def read(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def require(ok, message):
    if not ok:
        raise SystemExit(message)


def archive_exception(task, path):
    decision = task.get("conditionalClosure")
    if not decision:
        return False
    require(task["id"] == "1-7b" and task["status"] == "失败"
            and task["candidate"] == TANK_REVISION[:7]
            and task["followup"] == path.name == TANK_NOTE
            and task["evidence"] == f"Builds/Benchmarks/{spec_budget.TANK}-{TANK_NOTE}/tank.md",
            "千辆合批诊断的失败记录与归档例外不符")
    require(decision.get("decision") == "有条件结案" and decision.get("onlyFor") == "1-9"
            and decision.get("owner") == "Astra" and decision.get("authorization") == "设计者 C + E"
            and decision.get("reviewer") == "Neon High" and decision.get("review") == "ctx_daba1f94ab85"
            and decision.get("revision") == TANK_REVISION
            and all(decision.get(k) for k in ("conclusion", "beforeRollout", "untested")),
            "千辆合批诊断的结案依据或适用范围不符")
    # active_folder 已核对历次附记。末次还须是构建成功后采样失败，不能接受仅构建失败。
    state = spec_budget.load(path)
    require(len(state["runs"]) == 2 and state["fix"] == TANK_NOTE.removeprefix("retest-")
            and all(type(decision.get(key)) is int and decision[key] == run.get("exit")
                    for key, run in zip(("buildExit", "benchmarkExit"), state["runs"]))
            and spec_budget.failed_tank_run(path, {"build": 900, "benchmark": 360}) == TANK_REVISION,
            "千辆合批诊断的实际版本或运行结果不符")
    return True


def check_archive_needs(needs):
    require(set(needs) == ARCHIVE_NEEDS and len(needs) == len(ARCHIVE_NEEDS), "归档依赖异常")


def camera_coverage():
    """只认可原提交的五例，保留原命令失败。父树可读取未移存的里程碑五证据。"""
    import ai_checks
    relative = Path("Builds/AI-checks/20261224-223032-013544-focus")
    folder = ROOT / relative
    if not folder.exists():
        folder = ROOT.parent / "phase2-m5" / relative
    names = [
        'BenchmarkTimingTests.CameraViewsRequireOrdinaryWallClock("Ground")',
        'BenchmarkTimingTests.CameraViewsRequireOrdinaryWallClock("Fighter")',
        'BenchmarkTimingTests.CameraBudgetIsInclusiveAndLeavesSweepUnchanged("Ground",16.67d,"Passed")',
        'BenchmarkTimingTests.CameraBudgetIsInclusiveAndLeavesSweepUnchanged("Fighter",16.68d,"MissedTarget")',
        'BenchmarkTimingTests.CameraBudgetIsInclusiveAndLeavesSweepUnchanged("Sweep",16.68d,"Passed")',
    ]
    try:
        run = read(folder / "run.json")
        return (run["commit"] == "f372cc69d76c8383651a908c554c09df1e60e927"
                and git("merge-base", "HEAD", run["commit"]) == run["commit"]
                and run["changes"] == "" and run["passed"] is False and run["profile"] == "focus"
                and [(s["name"], s["exit"]) for s in run["stages"]] == [("focus", 0)]
                and ai_checks.read_report(folder / "focus.xml", names)["tests"] == 5)
    except (OSError, ValueError, KeyError, TypeError, subprocess.CalledProcessError, ET.ParseError):
        return False


def dependencies_met(i, task, passed, settled, allow_archive, camera_ok=False):
    missing = set(task["needs"]) - passed
    if i == "1-9" and allow_archive:
        missing.discard("1-7b")
    if camera_ok and (i in ("5-2", "5-3") or i.startswith(("5-6a-", "5-6b-", "5-6c-"))):
        missing.discard("5-1a")
    if i == "5-6d" and not settled.issuperset(task["evidenceFrom"]):
        return False
    return "prepare" in passed and not missing


def inspect(milestone_base=None):
    queue = read(DOCS / "phase2-queue.json")
    ledger = (DOCS / "phase2-progress.md").read_text(encoding="utf8")
    branch = git("branch", "--show-current")
    if milestone_base is None:
        require(branch == queue["branch"], "请在阶段 2 父分支核对")
    else:
        require(re.fullmatch(re.escape(queue["branch"]) + r"-m[2-5]", branch)
                and re.fullmatch("[0-9a-f]{40}", milestone_base)
                and git("merge-base", "HEAD", "refs/heads/" + queue["branch"]) == milestone_base,
                "里程碑分支或与阶段父分支的分叉点不符")
    git("merge-base", "--is-ancestor", queue["base"], "HEAD")
    tasks = {t["id"]: t for t in queue["tasks"]}
    require(len(tasks) == len(queue["tasks"]), "任务重复")
    graph = {i: t["needs"] for i, t in tasks.items()}
    require(set(TopologicalSorter(graph).static_order()) == tasks.keys(), "存在未知前置")
    auth = (DOCS / "phase2-authorizations.md").read_text(encoding="utf8")
    ids = re.findall(r"^\| `([V1-5]-[a-z0-9-]+)` ", auth, re.M)
    require(len(ids) == 28 and all(tasks[i]["authorization"] == i for i in ids)
            and tasks["art-canal"]["authorization"] == "art-canal"
            and sum(t["authorization"] != "普通" for t in tasks.values()) == 29, "授权标识异常")
    check_archive_needs(graph["1-9"])
    folder = Path(git("rev-parse", "--path-format=absolute", "--git-common-dir")) / "rts-specs"
    fourth = {i for i in tasks if i.startswith("4-") and i != "4-4a"}
    require(fourth == set(queue["milestone4"]) and len(fourth) == 12, "里程碑四范围异常")
    for i, needs in graph.items():
        if i[0] in "2345" and i != "5-1b":
            require("1-9" in needs, f"{i} 缺少对照版归档前置")
        if i in ("5-2", "5-3", "5-5") or i.startswith(("5-6a", "5-6b", "5-6c")):
            required = fourth if i == "5-3" else fourth - {"4-4b"}
            require(required.issubset(needs), f"{i} 缺少里程碑四前置")
            if i != "5-5":
                require("5-1a" in needs and "5-1b" in needs, f"{i} 缺少采样前置")
    require("2-10b" in graph["5-4"] and "visual" in graph["5-6c-3"]
            and "5-6a-1" in graph["5-6b-6"], "专项前置缺失")
    names = {"local-phase2-" + i.lower() for i in tasks}
    rows = re.findall(r"^\| (local-phase2-[^ ]+) \| ([^ ]+) \|", ledger, re.M)
    logged = dict(rows)
    history = {"local-phase2-" + s for s in
               ("launch-handoff", "roadmap-recording", "design-ratification")}
    unknown = {p.name for p in folder.glob("local-phase2-*")
               if not (p.name in history and (p / "closed").is_file())}
    unknown = (unknown | logged.keys()) - names
    require(not unknown and len(rows) == len(logged), f"未知计时或重复台账，先核对 {unknown}")
    passed, pending, existing, settled = set(), [], [], set()
    allow_archive = False
    for i, task in tasks.items():
        require(i == "1-7b" or "conditionalClosure" not in task, f"{i} 无权使用归档例外")
        require(re.fullmatch("[a-z0-9-]+", i.lower()), "标识异常")
        spec = "local-phase2-" + i.lower()
        path = folder / spec
        status = task["status"]
        require(logged.get(spec, "待领取") == status, f"{spec} 台账与队列状态不符")
        if path.exists():
            path = spec_budget.active_folder(path)
            state = read(path / "state.json")
            closed = (path / "closed").is_file()
            label = spec if path.name == spec else f"{spec}/{path.name}"
            existing.append((label, state["start"], closed, len(state["runs"])))
            require(status in ("实施中", "通过", "失败", "未测", "阻塞")
                    and closed == (status != "实施中"), f"{spec} 计时与队列不符，先恢复")
            if closed:
                settled.add(i)
            if i == "1-7b":
                require(path.name != TANK_NOTE or status == "失败", "不得改写千辆合批诊断失败结果")
                allow_archive = archive_exception(task, path)
            if status == "通过":
                require(state["frozen"], f"{spec} 未定稿")
                passed.add(i)
        elif status == "待领取" and spec not in logged:
            pending.append(i)
        else:
            require(status in ("阻塞", "未测") and spec in logged, f"{spec} 缺少计时或状态冲突")
            settled.add(i)
    require(any(s[0] == "local-phase2-prepare" for s in existing), "准备计时缺失")
    print("已有记录（标识、起点、是否关闭、运行次数）", existing)
    camera_ok = "5-1a" in settled and tasks["5-1a"]["status"] == "失败" and camera_coverage()
    print("原机位五例前置", "有效，原命令仍失败" if camera_ok else "未使用例外")
    for i in pending:
        if not dependencies_met(i, tasks[i], passed, settled, allow_archive, camera_ok):
            continue
        if i != "1-1" and len(existing) == 1:
            continue
        print("待人工核对", i, tasks[i]["title"], tasks[i]["condition"])
    print("只读核对结束，未分派。")


def review(report):
    require(report.get("acceptance") == "通过" and report.get("review") == "通过",
            "拒绝合入，验收或独立审阅未通过")
    require(all(isinstance(report.get(k), str) and report[k].strip()
                for k in ("base", "commit", "evidence", "elapsed", "risks"))
            and isinstance(report.get("paths"), list), "拒绝合入，报告不完整")
    base, commit = report["base"], report["commit"]
    require(all(re.fullmatch("[0-9a-f]{40}", s) for s in (base, commit))
            and base != commit and git("merge-base", "HEAD", commit) == base,
            "拒绝合入，分叉版本不符")
    paths = git("diff", "--name-only", base, commit).splitlines()
    require(paths and sorted(paths) == sorted(report["paths"]) and report["evidence"],
            "拒绝合入，路径不符或缺少证据")
    print("报告初核通过，仍须父协调核对证据、冲突和集成版本", commit)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--report", type=Path)
    parser.add_argument("--milestone-base", help="仅供里程碑负责人核对已验收的完整分叉提交")
    args = parser.parse_args()
    inspect(args.milestone_base)
    if args.report:
        review(read(args.report))
