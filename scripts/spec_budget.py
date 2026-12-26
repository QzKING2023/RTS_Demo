"""从收到任务到交接共用一份时限。所有工作树按父规格编号读取同一份本地记录。"""
import argparse
import hashlib
from contextlib import ExitStack, contextmanager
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

import atlas_checks as atlas
import atlas_perf as perf
import budget_policy as policy
import phase3_ml
import production_demo
from process_tree import run_until


ROOT = Path(__file__).resolve().parents[1]
IMPLEMENT = 180 * 60
TOTAL = 240 * 60
HANDOFF = 10 * 60
CHECKS = TOTAL - IMPLEMENT - HANDOFF
AI_SHORT = ("focus", "quick")
SHORT = (*AI_SHORT, "production-bridge", "budget-selftest", "process-integration")
SHORT_LIMIT = 5 * 60
SUPPLEMENT = "local-supplement-"
LEGACY_AI = (*AI_SHORT, "key", "probe", "allies", "diversity", "full", "EditMode", "PlayMode")
AI = (*LEGACY_AI, *policy.FIXED_AI)
POWERSHELL = {"build": "build-windows", "duel": "run-windows-duel",
              "suite": "run-tests", "bench4v4": "benchmark-4v4"}
SPECIAL = (*LEGACY_AI[2:], *POWERSHELL, "benchmark", "art", "prototype", "clearance", "phase2-visual",
           *phase3_ml.PROGRAMS)


CANAL = "local-phase2-v-4"
WATER = "local-phase2-v-5"
COMBAT = "local-phase2-v-6"
PRODUCTION = "local-phase2-v-7"
CANAL_ART = "local-phase2-art-canal"
COMBAT_REASON = "总协调 msg_679b471a40d5 仅授权残骸着色器修正后同机位四张复核"
WATER_REASON = "总协调 msg_99b380cc7382 仅授权修正后五张同机位选中与切队复核"
WATER_BASE = "8e3047c44afaab01fc044f57f3c13a7351a2b477"
CANAL_BASE = "57bb735453d0bd9ec87a8dae8c39c9c7ff6802ff"
CANAL_HISTORY = "33553d464e582193e65d071716836bc1246b2738c4b4450154aa349823ca5ee1"
CANAL_REASON = "总协调 msg_576bb1019651 授权坡顶表现修正后同机位复核一次，沿用原截止与剩余额度"
VISUAL_SPECS = {
    CANAL_ART: ("art-canal", ("grass-clusters", "matte-wrecks", "visual-art-list")),
    "local-phase2-v-1": ("V-1", ("visual", "1-8a", "1-8b", "1-8c", "1-8d", "visual-samples")),
    "local-phase2-v-2": ("V-2", ("visual", "1-4a", "1-4b", "1-4c")),
    "local-phase2-v-3": ("V-3", ("visual", "1-5", "1-6", "visual-shadows")),
    CANAL: ("V-4", ("visual", "2-1b", "2-3", "2-6b", "visual-canal")),
    WATER: ("V-5", ("visual", "3-2a", "3-2b", "visual-water")),
    PRODUCTION: ("V-7", ("visual", "3-7", "3-8a", "3-8b", "visual-production")),
    COMBAT: ("V-6", ("visual", "3-3b", "3-4", "3-5a", "3-5b", "3-6a", "3-6b", "visual-combat")),
}

FOLLOWUP = "followup-20261224"
MEMORY_NOTE = "memory-recheck"
RECHECK = "recheck-20261224"
FILM_NOTE = "film-recheck"
FILM = "local-phase2-1-9"
DIGEST_SPEC = "local-phase2-film-digest-capture"
FILM_ROOT = f"Builds/Films/{FILM}-{FILM_NOTE}"
FILM_FIRST = "3992a7a8248ad0a7026f48d6c7adda7023a5c6d9"
FILM_BEFORE_FIX = "35a3f2fe3e789d2a1132ac11cee49ea556fc7779"
# 首轮原始 state.json 的完整指纹，绑定起点、定稿、参数、顺序、凭据和实际退出记录。
FILM_HISTORY = {
    FILM: "65b210aee4ded6391b8fccc519644f3349483f4f0e391465bade48aa0a6432e9",
    DIGEST_SPEC: "a77c194b4841440df8446cb7b8f901a662697d6d1186853eca104fc19b471296",
}
TANK_RECHECK_START = 1798112504.0
TANK_RECHECK_REVISION = "143c8e2dd2d6435cd9a07c0d37b627499e1aef87"
RETEST = re.compile(r"retest-([0-9a-f]{40})")
TANK_FOLLOWUP_START = 1798106371.751703
TANK = "local-phase2-1-7b"
# 绑定设计者本次点名的四份原始记录，不能套用到同名的新记录。
ORIGINAL_START = {
    TANK: 1798100590.580506,
    "local-phase2-v-1": 1798104116.615165,
    "local-phase2-v-2": 1798092835.647689,
    "local-phase2-v-3": 1798095690.0,
}
TANK_BUILD = ["-Development", "-TankDiagnostic"]
TANK_PROFILE = ["--profile", "phase2-tank"]


def tank_args(note):
    output = f"{TANK}-{note}"
    return [*TANK_PROFILE, "--player", f"Builds/Diagnostics/tank-{output}/Windows/RTS_Demo.exe",
            "--out", f"Builds/Benchmarks/{output}", "--budget-minutes", "5"]


TANK_ARGS = tank_args(FOLLOWUP)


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


def previous_close(folder):
    previous = folder.parent / FOLLOWUP if folder.name == RECHECK else folder.parent
    return (previous / "closed").stat().st_mtime


ROUND2 = "phase3-round2-check"
ROUND3 = "phase3-round3-check"
ROUND3_FIX = "phase3-round3-assertion"
ROUND3_BASE = "011af5dc6024947ba8cfb172f170e668b2a22d92"
ROUND3_CASES = {
    "local-phase3-a24": (1798259120, "AtlasLineDecisionTests", (
        "RejectKeepsInvestment", "KeepPreservesOrder", "SwitchChangesProduct", "UpgradeChangesEligibility")),
    "local-phase3-a18": (1798259212, "AtlasEconomyDecisionTests", (
        "NoExtraStallDecision", "HoldBlocksFallback", "SelectedWorkReachesSimulation", "UnboundKeepsBaseline")),
}
ROUND2_CASES = {
    "local-phase3-a06": (1798255967, "AtlasLocalEnvironmentTests"),
    "local-phase3-a08": (1798255967, "AtlasTeamObservationTests"),
    "local-phase3-a17": (1798256266, "AtlasProductionScheduleTests"),
}


def is_note(folder):
    return folder.name in (FOLLOWUP, RECHECK, FILM_NOTE, MEMORY_NOTE, ROUND2, ROUND3, ROUND3_FIX) or bool(RETEST.fullmatch(folder.name))


def start(folder, since, limits, reason, *, previous=None, fix=None):
    note = is_note(folder)
    spec = folder.parent.name if note else folder.name
    if "phase2-visual" in limits and (spec not in VISUAL_SPECS or len(limits) != 1
                                     or limits["phase2-visual"] > 15 * 60):
        raise ValueError("仅开放 V-1 至 V-7 和追加美术对照，各自独立一次，最多 15 分钟。")
    received = datetime.fromisoformat(since.replace("Z", "+00:00"))
    if received.tzinfo is None or not 0 <= time.time() - received.timestamp() < IMPLEMENT:
        raise ValueError("填写带时区的实际接单时间。时间不能在未来或已超过实现期限。")
    if previous is not None:
        closed = (previous / "closed").stat().st_mtime
    elif note:
        closed = previous_close(folder)
    if note and received.timestamp() < closed:
        raise ValueError("追加领取时间早于上一份记录关闭。")
    data = dict(start=received.timestamp(), frozen=None, limits=limits, reason=reason, runs=[])
    if previous is not None:
        data.update(previous=previous.name, fix=fix)
    folder.mkdir(parents=True, exist_ok=False)
    save(folder, data)


@contextmanager
def exclusive(folder, name="busy"):
    lock = folder / name
    lock.touch(exist_ok=False)
    try:
        yield lock
    finally:
        lock.unlink()


def approved(folder):
    return policy.approval(folder, git, SHORT, AI, phase3_ml.PROGRAMS)


def register(folder, since):
    if folder.exists():
        raise FileExistsError("父规格已有记录，只能查询原表。")
    data = approved(folder)
    if folder.name in perf.PARENTS.values():
        perf.check_reference(next(iter(data["jobs"].values()))["game"])
    if policy.timestamp(since) != data["start"] or not data["start"] <= time.time() < policy.finish(data):
        raise ValueError("派发时间不符或规格已过期。")
    folder.mkdir(parents=True, exist_ok=False)
    save(folder, dict(data, frozen=None, limits={}, runs=[]))


def load(folder):
    data = json.loads((folder / "state.json").read_text(encoding="utf-8"))
    times = [data["start"]]
    frozen = data["frozen"]
    if "version" in data or "approval" in data:
        if data["version"] != 2 or data["parent"] != folder.name:
            raise ValueError("计时版本或父规格不符。")
    limit = policy.finish(data) if data.get("version") == 2 else data["start"] + IMPLEMENT
    if frozen is not None and not data["start"] <= frozen < limit:
        raise ValueError("定稿时间无效。")
    for run in data["runs"]:
        times.extend([run["start"], run.get("end", run["start"])])
    now = time.time()
    if "extension" in data and data["extension"]["at"] > now:
        raise ValueError("宽限登记时间晚于当前时间。")
    if (times != sorted(times) or not all(math.isfinite(t) and 0 < t <= now for t in times)
            or (frozen is not None and frozen > now)):
        raise ValueError("时间记录无效或系统时间倒退。")
    return data


def followup_limits(original):
    spec = original.name
    if spec == COMBAT:
        if (not (original / "closed").is_file() or (original / "busy").exists()
                or hashlib.sha256((original / "state.json").read_bytes()).hexdigest()
                != "9d59dc1aa0bde6d5fc0d9a6264a11550b2c787152693a229b6b4a0470f188baa"):
            raise ValueError("战斗取景首轮证据不符。")
        return {"phase2-visual": 90}
    if spec == WATER:
        if (not (original / "closed").is_file() or (original / "busy").exists()
                or hashlib.sha256((original / "state.json").read_bytes()).hexdigest()
                != "3f7c6e6b2bbe0707506f871ea53cfa58c0d977e2d505bb47d7a82993b00b7ee5"):
            raise ValueError("水体取景首轮证据不符。")
        return {"phase2-visual": 90}
    if spec == CANAL:
        if (not (original / "closed").is_file() or (original / "busy").exists()
                or hashlib.sha256((original / "state.json").read_bytes()).hexdigest() != CANAL_HISTORY):
            raise ValueError("坡顶取景首轮证据不符。")
        first = load(original)["runs"][0]
        return {"phase2-visual": int(900 - (first["end"] - first["start"]))}
    if spec not in ORIGINAL_START or not (original / "closed").is_file():
        raise ValueError("追加授权仅限指定的四份已关闭记录。")
    data = load(original)
    limits = {"build": 900, "benchmark": 360} if spec == TANK else {"phase2-visual": 900}
    if (data["start"] != ORIGINAL_START[spec] or data["frozen"] is None
            or data["limits"] != limits or len(data["runs"]) != 1):
        raise ValueError("原始起点、定稿、额度或运行次数不符。")
    first = data["runs"][0]
    kind, args, code = ("build", TANK_BUILD, 1) if spec == TANK else ("phase2-visual", [], 0)
    if (first["kind"] != kind or first["args"] != args or first["exit"] != code
            or first["interrupted"] or not data["frozen"] <= first["start"] <= first["end"] < first["deadline"]):
        raise ValueError("原构建失败或原目视取景记录不符。")
    return limits


def recheck_limits(original):
    previous = original / FOLLOWUP
    if original.name != TANK or not (previous / "closed").is_file():
        raise ValueError("千辆诊断复测须有已关闭的首次追加记录。")
    limits = followup_limits(original)
    data = load(previous)
    if (data["start"] != TANK_FOLLOWUP_START or data["start"] < previous_close(previous)
            or data["frozen"] is None or data["limits"] != limits or len(data["runs"]) != 2):
        raise ValueError("首次追加的起点、定稿、额度或运行次数不符。")
    expected = (("build", TANK_BUILD, 0), ("benchmark", TANK_ARGS, 1))
    closed = (previous / "closed").stat().st_mtime
    for run, (kind, args, code) in zip(data["runs"], expected):
        if (run["kind"] != kind or run["args"] != args
                or type(run.get("exit")) is not int or run["exit"] != code
                or run.get("interrupted") is not False or "end" not in run
                or run["deadline"] != run["start"] + limits[kind]
                or not data["frozen"] <= run["start"] <= run["end"] < run["deadline"]
                or run["end"] > closed):
            raise ValueError("首次追加须按指定参数先构建成功，再采样退出 1，两次均未中断。")
    return limits


def failed_tank_run(previous, limits):
    data = load(previous)
    runs = data["runs"]
    if (not (previous / "closed").is_file() or (previous / "busy").exists()
            or data["frozen"] is None or data["limits"] != limits or len(runs) not in (1, 2)
            or (previous.name == RECHECK and (data["start"] != TANK_RECHECK_START or len(runs) != 2))):
        raise ValueError("上一份千辆诊断须已定稿、执行失败并关闭。")
    closed = (previous / "closed").stat().st_mtime
    expected = [("build", TANK_BUILD, 1)] if len(runs) == 1 else [
        ("build", TANK_BUILD, 0), ("benchmark", tank_args(previous.name), 1)]
    for run, (kind, args, code) in zip(runs, expected):
        if (run["kind"] != kind or run["args"] != args or run.get("interrupted") is not False
                or type(run.get("exit")) is not int or run["exit"] != code
                or run["deadline"] != run["start"] + limits[kind] or run["deadline"] > deadlines(data)[1]
                or "end" not in run or not data["frozen"] <= run["start"] <= run["end"] < run["deadline"]
                or run["end"] > closed):
            raise ValueError("上一份须按固定参数构建失败或构建成功后采样失败，且未超时或中断。")
    return TANK_RECHECK_REVISION if previous.name == RECHECK else data["revision"]


def latest_retest(previous, limits):
    # 只读共用的计时目录。代码分支、队列、诊断包和当前工作树都不参与历史定位。
    successors = {}
    for folder in previous.parent.glob("retest-*"):
        match = RETEST.fullmatch(folder.name)
        data = load(folder)
        if (not match or data["fix"] != match[1] or data["previous"] in successors
                or not data["reason"].strip() or data["limits"] != limits
                or (data["frozen"] is not None and not re.fullmatch("[0-9a-f]{40}", data["revision"]))):
            raise ValueError("千辆诊断复验记录不符或出现分叉。")
        successors[data["previous"]] = (folder, data)
    while successors:
        if previous.name not in successors:
            raise ValueError("千辆诊断复验缺少前一份记录。")
        failed_tank_run(previous, limits)
        folder, data = successors.pop(previous.name)
        if data["start"] < (previous / "closed").stat().st_mtime:
            raise ValueError("千辆诊断复验领取时间过早。")
        previous = folder
    return previous


def git(*args):
    return subprocess.check_output(["git", *args], cwd=ROOT, encoding="utf8", timeout=5).strip()


def tank_changes(before, after):
    spectator = "Assets/RtsDemo/Presentation/Spectator/"
    paths = [spectator + name + ".cs" for name in
             ("BenchmarkTank", "Benchmark4v4Controller", "BenchmarkArguments", "BenchmarkScenario")]
    paths.append("scripts/phase2_tank.py")
    changes = git("diff", "--no-ext-diff", "--no-renames", "-U0", "-w", before, after, "--", *paths)
    # 共用控制器等只认直接涉及千辆诊断的改动。测试、说明和合并提交不能领取。
    result = set()
    path = None
    for line in changes.splitlines():
        if line.startswith("diff --git "):
            path = None
        if line.startswith("+++ b/"):
            path = line[6:]
        elif path in paths and line.startswith(("+", "-")):
            code = line[1:].strip()
            if not code.strip("{}; ") or code.startswith(("//", "#", "/*", "*")):
                continue
            if path in (paths[0], paths[-1]) or "Tank" in code:
                result.add((path, line[0], code))
    return result


def tank_fix(fix, base, closed):
    if not re.fullmatch("[0-9a-fA-F]{7,40}", fix) or git("branch", "--show-current") != "QzKING2023/phase2":
        raise ValueError("请在阶段 2 父分支提供千辆诊断修正提交的哈希。")
    revision, timestamp, *parents = git("show", "-s", "--format=%H %ct %P", fix.lower(), "--").split()
    if (not revision.startswith(fix.lower()) or len(parents) != 1
            or not closed < int(timestamp) <= time.time()):
        raise ValueError("须提供上次关闭后实际修改代码的单一提交。")
    git("merge-base", "--is-ancestor", base, parents[0])
    git("merge-base", "--is-ancestor", revision, "HEAD")
    if not tank_changes(parents[0], revision) & tank_changes(base, "HEAD"):
        raise ValueError("未找到仍影响父分支的千辆诊断代码修正。")
    return revision


def retest(original, fix, since, reason):
    if original.name != TANK or not reason.strip():
        raise ValueError("仅限千辆诊断，须说明本次修正和复验原因。")
    with exclusive(original):
        previous = active_folder(original)
        if previous.name != RECHECK and not RETEST.fullmatch(previous.name):
            raise ValueError("缺少已关闭的第二次千辆诊断记录。")
        limits = recheck_limits(original)
        base = failed_tank_run(previous, limits)
        revision = tank_fix(fix, base, (previous / "closed").stat().st_mtime)
        start(original / f"retest-{revision}", since, limits, reason, previous=previous, fix=revision)


def film_limits(original):
    if original.name not in FILM_HISTORY:
        raise ValueError("仅允许指定的原版摘要和影片记录追加一次。")
    for spec, expected in FILM_HISTORY.items():
        folder = original.with_name(spec)
        if (not (folder / "closed").is_file() or (folder / "busy").exists()
                or hashlib.sha256((folder / "state.json").read_bytes()).hexdigest() != expected
                or load(folder)["runs"][-1]["end"] > (folder / "closed").stat().st_mtime):
            raise ValueError("首轮影片或摘要记录不符。")
    return {"allies": 1500} if original.name == DIGEST_SPEC else {"build": 600, "duel": 2400}


def film_revision(original):
    from film.capture import parent
    head = parent(git)
    git("merge-base", "--is-ancestor", FILM_BEFORE_FIX, head)
    if not git("diff", "--name-only", FILM_BEFORE_FIX, head, "--", "Assets/RtsDemo/Presentation"):
        raise ValueError("父分支缺少首轮之后的表现修正。")
    if original.name == FILM:
        digest = active_folder(original.with_name(DIGEST_SPEC))
        data = load(digest)
        runs = data["runs"]
        if (digest.name != FILM_NOTE or not (digest / "closed").is_file()
                or (digest / "busy").exists() or data.get("revision") != head
                or data["frozen"] is None or len(runs) != 1 or halted(data)
                or runs[0].get("exit") != 0 or runs[0]["kind"] != "allies"
                or runs[0]["args"] != ["--film-digests"] or "end" not in runs[0]):
            raise ValueError("同一父提交的候选摘要须先通过并关闭。")
    return head


def film_args(spec, data, kind, args):
    runs = data["runs"]
    if spec == DIGEST_SPEC and not runs and kind == "allies" and args == ["--film-digests"]:
        return
    if spec == FILM:
        if not runs and kind == "build" and args == ["-Film"]:
            return
        if (kind == "duel" and len(runs) == 1 and runs[0]["kind"] == "build"
                and runs[0]["args"] == ["-Film"] and runs[0].get("exit") == 0
                and args == ["-Film", "-IncludeTeamMatch", "-Player", FILM_ROOT + "/Windows/RTS_Demo.exe",
                             "-Commit", data["revision"], "-Output", FILM_ROOT + "/Capture"]):
            return
    raise ValueError("只允许采集一次候选摘要，或按顺序构建并录制指定两场。")


def memory_limits(original):
    if original.name != "local-phase2-4-4a" or not (original / "closed").is_file():
        raise ValueError("只允许已关闭的早期内存专项追加一次。")
    old = load(original)
    limits = {"build": 1500, "benchmark": 1500}
    if old["limits"] != limits or len(old["runs"]) != 1 or old["frozen"] is None:
        raise ValueError("内存专项原始记录不符。")
    run = old["runs"][0]
    if (run["kind"], run["args"], run.get("exit"), run["interrupted"]) != ("build", ["-Candidate"], 1, False):
        raise ValueError("原表须仅有一次正式构建失败。")
    return limits


def memory_revision():
    if git("status", "--porcelain") or (ROOT / "Temp/UnityLockfile").exists():
        raise ValueError("内存专项要求干净且空闲的工作树。")
    return git("rev-parse", "HEAD")


def round2_parent(original):
    if original.name not in ROUND2_CASES or not (original / "closed").is_file() or (original / "busy").exists():
        raise ValueError("仅限指定三份已关闭的阶段三原表。")
    parent = load(original)
    if parent["start"] != ROUND2_CASES[original.name][0] or any("end" not in r for r in parent["runs"]):
        raise ValueError("原始接单时间或运行记录不符。")
    return parent


def round2_open(original):
    parent = round2_parent(original)
    now = time.time()
    if not previous_close(original / ROUND2) <= now < parent["start"] + IMPLEMENT:
        raise ValueError("已过原实现期限或关闭时间不符。")
    note = original / ROUND2
    note.mkdir()
    save(note, dict(start=parent["start"], authorized=now, frozen=None, limits={}, runs=[],
                    reason="设计者批准阶段三第二轮一次追加修复和受管短测，原表保留，验证另限十分钟。"))


def round3_revision():
    revision = git("rev-parse", "HEAD")
    git("merge-base", "--is-ancestor", ROUND3_BASE, revision)
    changes = git("diff", "--name-only", ROUND3_BASE, revision).splitlines()
    test = "Assets/RtsDemo/Tests/EditMode/AtlasLineDecisionTests.cs"
    if (set(changes) - {"scripts/spec_budget.py", "ROADMAP.md", "docs/phase3-progress.md", test}
            or git("rev-parse", f"{revision}:{test}") != "ad4fa39f8832795681f0602c5ddb7de88eafac94"
            or git("status", "--porcelain") or (ROOT / "Temp/UnityLockfile").exists()):
        raise ValueError("第三轮只允许检查原集成代码，须无编辑器锁且工作区干净。")
    return revision


def round3_open(original, action):
    parent = load(original)
    now = time.time()
    note = original / action
    if (original.name not in ROUND3_CASES or parent["start"] != ROUND3_CASES[original.name][0]
            or parent["runs"] or parent["limits"] or not parent["frozen"] or (original / "busy").exists()
            or not parent["frozen"] <= previous_close(note) <= now < parent["start"] + IMPLEMENT):
        raise ValueError("仅限第三轮指定的两份已定稿、关闭且未运行的原表。")
    revision = round3_revision()
    if original.name == "local-phase3-a24":
        previous = original / ROUND3
        failed = load(previous)
        if (action != ROUND3_FIX or not (previous / "closed").is_file() or (previous / "busy").exists()
                or failed["revision"] != "faa64e40e033b6ae5846a20dd821fda9753782f2"
                or len(failed["runs"]) != 1 or failed["runs"][0].get("exit") != 1
                or failed["runs"][0]["interrupted"]):
            raise ValueError("母厂仅允许在指定编译失败记录关闭后复验一次。")
    elif action != ROUND3:
        raise ValueError("经济与工程只使用原有的一次追加机会。")
    note.mkdir()
    save(note, dict(start=parent["start"], frozen=now, authorized=now, revision=revision,
                    limits={}, runs=[], reason="设计者授权自主完成第三轮，修正集合断言后仅运行指定四例一次。"))


def active_folder(original):
    note = original / ROUND3_FIX if (original / ROUND3_FIX).exists() else original / ROUND3
    if original.name in ROUND3_CASES and note.exists():
        data = load(note)
        if (data["start"] != ROUND3_CASES[original.name][0] or data["limits"]
                or data["frozen"] != data["authorized"] or data["authorized"] < previous_close(note)):
            raise ValueError("第三轮追加记录与原表不符。")
        return note
    if original.name in ROUND2_CASES and (original / ROUND2).exists():
        note = original / ROUND2
        data = load(note)
        if (data["start"] != round2_parent(original)["start"] or data["limits"]
                or not previous_close(note) <= data["authorized"] <= time.time()):
            raise ValueError("阶段三追加记录与原表不符。")
        return note
    if (original / MEMORY_NOTE).exists():
        note = original / MEMORY_NOTE
        data = load(note)
        if data["limits"] != memory_limits(original) or data["start"] < previous_close(note):
            raise ValueError("内存补测额度或起点不符。")
        return note
    if original.name == TANK and not (original / RECHECK).exists() and any(original.glob("retest-*")):
        raise ValueError("千辆诊断复验缺少第二次追加记录。")
    if (original / FILM_NOTE).exists():
        note = original / FILM_NOTE
        limits = film_limits(original)
    elif (original / RECHECK).exists():
        note = original / RECHECK
        limits = recheck_limits(original)
    elif (original / FOLLOWUP).exists():
        note = original / FOLLOWUP
        limits = followup_limits(original)
    else:
        return original
    data = load(note)
    if original.name == WATER and data["reason"] != WATER_REASON:
        raise ValueError("缺少选中轮廓复核授权。")
    if original.name == COMBAT and data["reason"] != COMBAT_REASON:
        raise ValueError("缺少残骸着色器复核授权。")
    if original.name == CANAL and data["reason"] != CANAL_REASON:
        raise ValueError("缺少坡顶表现修正复核授权。")
    if data["limits"] != limits or data["start"] < previous_close(note):
        raise ValueError("追加授权时间或额度不符。")
    return latest_retest(note, limits) if note.name == RECHECK else note


def followup_args(spec, runs, kind, args, note):
    if spec in VISUAL_SPECS and kind == "phase2-visual" and not args and not runs:
        return []
    if spec == TANK:
        if kind == "build" and args == TANK_BUILD and not runs:
            return args
        fixed = tank_args(note)
        if (kind == "benchmark" and args in (TANK_PROFILE, fixed) and len(runs) == 1
                and runs[0]["kind"] == "build" and runs[0]["args"] == TANK_BUILD
                and runs[0].get("exit") == 0):
            return fixed
    raise ValueError("追加授权只允许一次指定取景，或一次开发构建成功后采样一次。")


def phase2_ready(spec):
    check, needs = (("1-7b", ("prepare", "1-7a", "tank")) if spec == TANK else VISUAL_SPECS[spec])
    queue = json.loads((ROOT / "docs/phase2-queue.json").read_text(encoding="utf8"))
    tasks = {t["id"]: t for t in queue["tasks"]}
    branch = subprocess.check_output(["git", "branch", "--show-current"], cwd=ROOT, text=True).strip()
    task = tasks[check]
    parent = "QzKING2023/phase2"
    expected = {CANAL: parent + "-m2", WATER: parent + "-m3", COMBAT: parent + "-m3", PRODUCTION: parent + "-m3", CANAL_ART: parent + "-m3"}.get(spec, parent)
    if (branch != expected or queue["branch"] != parent or task["status"] != "实施中"
            or task["authorization"] != check or sorted(task["needs"]) != sorted(needs)):
        raise ValueError(f"请在 {expected} 核对 {check} 状态和前置")
    if spec == CANAL and git("merge-base", "--all", "HEAD", "refs/heads/" + parent) != CANAL_BASE:
        raise ValueError("里程碑二与父分支的分叉点不符。")
    if spec in (WATER, COMBAT, CANAL_ART, PRODUCTION) and git("merge-base", "--all", "HEAD", "refs/heads/" + parent) != WATER_BASE:
        raise ValueError("里程碑三与父分支的分叉点不符。")
    if spec == COMBAT and (directory(COMBAT) / FOLLOWUP).exists():
        fix = tasks["wreck-shader"]
        if fix["status"] != "通过" or task.get("followup") != FOLLOWUP:
            raise ValueError("须先集成残骸着色器修正。")
        git("merge-base", "--is-ancestor", fix["candidate"], "HEAD")
        shader = "Assets/RtsDemo/Presentation/Resources/CanalWreck.shader"
        if git("diff", "--name-only", load(directory(COMBAT))["revision"], "HEAD", "--", "Assets/RtsDemo/Presentation") != shader:
            raise ValueError("仅允许复核残骸着色器修正。")
        needs = (*needs, "wreck-shader")
    if spec == WATER and (directory(WATER) / FOLLOWUP).exists():
        fix = tasks["water-selection"]
        if fix["status"] != "通过" or task.get("followup") != FOLLOWUP:
            raise ValueError("须先集成己方水下选中轮廓修正。")
        git("merge-base", "--is-ancestor", fix["candidate"], "HEAD")
        shader = "Assets/RtsDemo/Presentation/Linebacker/Linebacker.shader"
        if not git("diff", "--name-only", load(directory(WATER))["revision"], "HEAD", "--", shader):
            raise ValueError("禁止重拍原版。")
        needs = (*needs, "water-selection")
    if spec == CANAL and (directory(CANAL) / FOLLOWUP).exists():
        fix = tasks["canal-fit"]
        if fix["status"] != "通过" or task.get("followup") != FOLLOWUP:
            raise ValueError("须先集成坡顶表现修正。")
        old = load(directory(CANAL))["revision"]
        git("merge-base", "--is-ancestor", old, fix["candidate"])
        git("merge-base", "--is-ancestor", fix["candidate"], "HEAD")
        appearance = "Assets/RtsDemo/Presentation/AtlasColossusStudyAppearance.cs"
        if (not git("diff", "--name-only", old, "HEAD", "--", appearance)
                or git("diff", "--name-only", fix["candidate"], "HEAD", "--", "Assets/RtsDemo/Presentation")):
            raise ValueError("不能重拍未修正的坡顶。")
        needs = (*needs, "canal-fit")
    for item in needs:
        folder = directory("local-phase2-" + item)
        if (tasks[item]["status"] != "通过" or not (folder / "closed").is_file()
                or not load(folder)["frozen"]):
            raise ValueError(f"前置未通过 {item}")
    if (ROOT / "Temp/UnityLockfile").exists() or subprocess.check_output(
            ["git", "status", "--porcelain"], cwd=ROOT):
        raise ValueError("已有编辑器锁或工作区不干净")


def deadlines(data):
    if data.get("version") == 2:
        finish = policy.finish(data)
        return finish, finish - HANDOFF, finish
    implement = data["start"] + IMPLEMENT
    finish = data["start"] + TOTAL
    allowance = CHECKS if data["limits"] else 2 * SHORT_LIMIT
    early = sum(r["end"] - r["start"] for r in data["runs"] if "end" in r
                and (data["frozen"] is None or r["end"] <= data["frozen"]))
    # 早期检查也扣时，提前定稿不能把剩余实现时间转给验证。
    frozen = data["frozen"] if data["frozen"] is not None else implement
    finish = min(finish, frozen + allowance - early + HANDOFF)
    if data.get("reason") in (WATER_REASON, COMBAT_REASON):
        stop = load(directory(WATER if data["reason"] == WATER_REASON else COMBAT))["start"] + 900
        implement = min(implement, stop)
        finish = min(finish, stop + HANDOFF)
    if data.get("reason") == CANAL_REASON:
        old = load(directory(CANAL))
        implement = min(implement, old["start"] + IMPLEMENT, old["frozen"] + CHECKS)
        finish = min(finish, old["frozen"] + CHECKS + HANDOFF)
    return implement, finish - HANDOFF, finish


def halted(data):
    runs = data["runs"]
    if data.get("version") == 2:
        return any(r.get("interrupted") or r.get("end", 0) >= r["deadline"] for r in runs)
    return (any(r.get("interrupted") or r.get("end", 0) >= r["deadline"] for r in runs)
            or (bool(runs) and bool(runs[-1].get("exit"))
                and (data["frozen"] is not None or len(runs) >= 2)))


def reserve(data, kind, now, *, ticket=None, args=None, revision=None):
    implement, cutoff, _ = deadlines(data)
    runs = data["runs"]
    if halted(data) or any("end" not in r for r in runs):
        raise ValueError("已有验证失败、超时或中断，保留现有结果并交接。")
    if data.get("version") == 2:
        run = policy.request(data, ticket, kind, args, revision, now, SHORT, AI)
        run["token"] = uuid.uuid4().hex
        runs.append(run)
        return run
    if kind in ("process-integration", *policy.FIXED_AI):
        raise ValueError("该入口只允许使用新版工单。")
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


def verify_scope(folder, data):
    if any(data[key] != value for key, value in approved(folder).items()):
        raise ValueError("登记内容与协调方原始清单不符。")


def verify_candidate(folder, data, ticket, attempt, args):
    revision, expected = policy.candidate(folder, data, ticket, attempt, git)
    if args != expected:
        raise ValueError("实际参数与本次批准的参数不符。")
    return revision


def supplement_folder(original, ticket):
    return original.parent / f"{SUPPLEMENT}{original.name}-{ticket}"


def supplement_record(original, ticket, now):
    data = load(original)
    if (original.name.startswith(SUPPLEMENT) or data.get("version") != 2
            or halted(data) or any("end" not in r for r in data["runs"])):
        raise ValueError("补验只接受没有中断或未决运行的新版原表。")
    verify_scope(original, data)
    permit, run = policy.supplement(original, data, ticket, now, git)
    job = dict(data["jobs"][ticket], attempts=1, minutes=permit["minutes"],
               args=run["args"], cases=run["cases"])
    record = dict(version=2, parent=supplement_folder(original, ticket).name,
                  start=data["start"], until=policy.finish(data), frozen=now,
                  jobs={ticket: job}, limits={}, runs=[run], supplement=permit,
                  approval=run["approval"], revision=run["revision"])
    if "extension" in data:
        record["extension"] = data["extension"]
    return record


def verify_run(folder, data, run):
    if "supplement" in data:
        original = directory(data["supplement"]["parent"])
        expected = supplement_record(original, run["ticket"], run["start"])
        expected["runs"][0].update(token=run["token"], command=run["command"], root=run["root"])
        if data != expected:
            raise ValueError("补验记录与原表或独立凭据不符。")
        return
    verify_scope(folder, data)
    kind, args = run["kind"], run["args"]
    revision = verify_candidate(folder, data, run["ticket"], run["attempt"], args)
    prior = dict(data, runs=data["runs"][:-1])
    expected = policy.request(prior, run["ticket"], kind, args, revision, run["start"], SHORT, AI)
    if any(run[key] != value for key, value in expected.items()):
        raise ValueError("运行记录与授权不符。")
    if kind in perf.PARENTS:
        perf.check_reference(run["game"])


def verify_process(folder, data, run):
    verify_run(folder, data, run)
    kind, args = run["kind"], run["args"]
    cmd = command(kind, args)
    index = 6 if kind in phase3_ml.PROGRAMS else 4
    if (cmd != run["command"] or Path(sys.argv[0]).resolve() != (ROOT / cmd[index]).resolve()
            or sys.argv[1:] != cmd[index + 1:] or Path(sys.executable) != Path(cmd[0])
            or str(ROOT) != run["root"]):
        raise ValueError("实际进程、工作树或命令行不符。")


def require(kind):
    return require_run(kind)["deadline"]


def require_run(kind):
    """实际启动前再核对一次。旧命令、缺失记录和过期环境变量均不得启动。"""
    spec = os.getenv("RTS_SPEC_ID")
    if not spec:
        raise ValueError("请从 scripts/spec_budget.py 的 run 入口启动。")
    folder = active_folder(directory(spec))
    if is_note(folder) and folder.name != os.getenv("RTS_PHASE2_FOLLOWUP"):
        raise ValueError("执行凭据与当前追加记录不符。")
    data = load(folder)
    runs = data["runs"]
    if not runs or (folder / "closed").exists():
        raise ValueError("没有进行中的验证。")
    run = runs[-1]
    modern = data.get("version") == 2
    if ("end" in run or run["kind"] != kind or run["token"] != os.getenv("RTS_SPEC_RUN")
            or not 0 < run["deadline"] - time.time() <= (run["deadline"] - run["start"] if modern else CHECKS)):
        raise ValueError("验证入口、执行记录或截止时间不符。")
    check_project_lock()
    if modern:
        verify_process(folder, data, run)
        if ((folder.parent / "validation.busy").read_text(encoding="ascii") != run["token"]
                or (folder / "closed").exists() or time.time() >= run["deadline"]):
            raise ValueError("全局验证已经结束或到期。")
        return run
    if kind in ("process-integration", *policy.FIXED_AI):
        raise ValueError("旧表不能启动该入口。")
    if kind == "budget-selftest" and (run["args"] or len(sys.argv) != 1
            or Path(sys.argv[0]).resolve() != ROOT / "scripts/test_budget_compat.py"):
        raise ValueError("计时自测仅允许固定脚本且不得附加参数。")
    if folder.name == FILM_NOTE and film_revision(folder.parent) != data["revision"]:
        raise ValueError("复验期间父分支版本发生变化。")
    if folder.name == MEMORY_NOTE and git("rev-parse", "HEAD") != data["revision"]:
        raise ValueError("内存补测版本发生变化。")
    if spec in (CANAL, WATER, COMBAT, CANAL_ART, PRODUCTION) and git("rev-parse", "HEAD") != data.get("revision"):
        raise ValueError("交火运河取景须使用定稿版本。")
    return run


def command(kind, args):
    if kind in phase3_ml.PROGRAMS:
        return phase3_ml.command(kind, args)
    python = [sys.executable, "-B", "-X", "utf8"]
    if kind == "process-integration":
        if args:
            raise ValueError("受管进程集成不接受附加参数。")
        return [*python, "scripts/test_process_integration.py"]
    if kind == "budget-selftest":
        if args:
            raise ValueError("计时工具自测不接受附加参数。")
        return [*python, "scripts/test_budget_compat.py"]
    if kind == "production-bridge":
        if args:
            raise ValueError("生产记录短测不接受附加参数。")
        return [*python, "scripts/phase3_production_bridge.py"]
    if kind == "phase2-visual":
        if args:
            raise ValueError("取景方式和输出路径由目视检查标识确定，不接受额外参数。")
        return [*python, "scripts/phase2_visual.py"]
    if kind in AI:
        if kind in policy.FIXED_AI and args:
            raise ValueError(f"{kind} 不接受参数。")
        if kind == "focus":
            policy.reject_special_focus(args)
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


def check_project_lock():
    path = ROOT / "Temp/UnityLockfile"
    try:
        path.lstat()
    except FileNotFoundError:
        return
    raise ValueError(f"发现 Unity 项目锁，请核实占用情况。{path}")


@contextmanager
def preflight(locks, folder, kind, args, ticket):
    common = folder.parent.parent if is_note(folder) else folder.parent
    try:
        # 两把锁交给调用方，直到运行结果落盘才释放。
        lock = locks.enter_context(exclusive(common, "validation.busy"))
        locks.enter_context(exclusive(folder))
        yield lock
    except (ValueError, KeyError, TypeError, OSError, subprocess.SubprocessError) as exc:
        evidence = common / "preflight-rejections"
        evidence.mkdir(exist_ok=True)
        record = dict(time=time.time(), folder=str(folder), root=str(ROOT), ticket=ticket,
                      kind=kind, args=args, started=False, error=type(exc).__name__, reason=str(exc))
        with (evidence / f"{uuid.uuid4().hex}.json").open("x", encoding="utf-8") as stream:
            json.dump(record, stream, ensure_ascii=False)
        raise


def prepare_command(run, args):
    cmd = command(run["kind"], args)
    if run["kind"] in perf.PARENTS:
        perf.preflight(run["game"])
    if run["kind"] == atlas.DIAGNOSTIC:
        atlas.verify_original(git)
    if run["kind"] == policy.DEMO:
        production_demo.preflight(ROOT, git)
    check_project_lock()
    if time.time() >= run["deadline"]:
        raise ValueError("登记前验证时间已过。")
    run["args"] = args
    return cmd


def supplement(original, ticket):
    with ExitStack() as locks:
        with preflight(locks, original, "supplement", [], ticket) as lock:
            folder = supplement_folder(original, ticket)
            if not re.fullmatch("[a-z0-9][a-z0-9-]*", ticket) or folder.exists():
                raise ValueError("工单名称无效或已有补验记录，不可重复领取。")
            data = supplement_record(original, ticket, time.time())
            run = data["runs"][0]
            run.update(token=uuid.uuid4().hex, root=str(ROOT))
            cmd = prepare_command(run, run["args"])
            folder.mkdir(exist_ok=False)
        marker = folder / "closed"
        try:
            return launch(folder, data, run, cmd, lock, False)
        finally:
            if not marker.exists():
                marker.touch()


def prepare(locks, folder, kind, args, atlas_retry, ticket):
    followup = is_note(folder)
    spec = folder.parent.name if followup else folder.name
    with preflight(locks, folder, kind, args, ticket) as lock:
        data = load(folder)
        closed = (folder / "closed").exists
        modern = data.get("version") == 2
        if modern:
            if closed() or atlas_retry or ticket not in data["jobs"]:
                raise ValueError("已关闭或没有该工单的授权。")
            if supplement_folder(folder, ticket).exists():
                raise ValueError("已领取补验，不得再用原工单重跑。")
            verify_scope(folder, data)
            prior = [r for r in data["runs"] if r["ticket"] == ticket]
            attempt = 1 if kind in atlas.SEQUENCES else len(prior) + 1
            revision = verify_candidate(folder, data, ticket, attempt, args)
            if prior and kind in SHORT:
                git("merge-base", "--is-ancestor", prior[0]["revision"], revision)
                if git("rev-parse", prior[0]["revision"] + "^{tree}") == git("rev-parse", "HEAD^{tree}"):
                    raise ValueError("复验前须提交实际修正。")
            run = reserve(data, kind, time.time(), ticket=ticket, args=args, revision=revision)
            run["root"] = str(ROOT)
        elif ticket is not None:
            raise ValueError("旧表不能切换为新工单。")
        elif atlas_retry:
            run = reserve_atlas_retry(folder, data, time.time())
        elif closed():
            raise ValueError("规格已停止，不可续跑。")
        else:
            if kind == "budget-selftest" and (followup or data["frozen"] is not None):
                raise ValueError("计时自测只能在普通规格定稿前运行。")
            if (kind in SHORT and data["runs"]
                    and (kind == "budget-selftest") != (data["runs"][0]["kind"] == "budget-selftest")):
                raise ValueError("计时自测不可与其他检查互换。")
            if spec in (CANAL, WATER, COMBAT, CANAL_ART, PRODUCTION):
                phase2_ready(spec)
                if kind != "phase2-visual" or args or data["runs"] or git("rev-parse", "HEAD") != data.get("revision"):
                    raise ValueError("交火运河仅允许定稿版本无参数取景一次。")
            elif folder.name == FILM_NOTE:
                if film_revision(folder.parent) != data.get("revision"):
                    raise ValueError("仅可运行定稿时的父提交。")
                film_args(spec, data, kind, args)
            elif folder.name == MEMORY_NOTE:
                if memory_revision() != data.get("revision"):
                    raise ValueError("必须使用内存补测定稿版本。")
                runs = data["runs"]
                name = f"{spec}-{MEMORY_NOTE}"
                profile = ["--profile", "phase2-memory", "--player",
                           f"Builds/Candidates/{name}/Windows/RTS_Demo.exe",
                           "--out", f"Builds/Benchmarks/{name}", "--budget-minutes", "24"]
                if not ((not runs and kind == "build" and args == ["-Candidate"]) or
                        (len(runs) == 1 and runs[0]["kind"] == "build" and runs[0].get("exit") == 0
                         and kind == "benchmark" and args == profile)):
                    raise ValueError("仅允许正式构建成功后按预览参数采样一次。")
            elif folder.name in (ROUND3, ROUND3_FIX):
                _, suite, cases = ROUND3_CASES[spec]
                expected = [arg for case in cases for arg in ("--test", f"{suite}.{case}")]
                if kind != "focus" or data["runs"] or args != expected:
                    raise ValueError("仅允许按批准顺序运行四例一次，不得重试。")
                revision = round3_revision()
                if revision != data["revision"]:
                    raise ValueError("追加验证版本已改变。")
            elif folder.name == ROUND2:
                suite = ROUND2_CASES[spec][1]
                if (kind != "focus" or not 2 <= len(args) <= 20 or len(args) % 2
                        or any(flag != "--test" for flag in args[::2])
                        or any(not re.fullmatch(re.escape(suite) + r"\.[A-Za-z0-9_]+(?:\([A-Za-z0-9,]+\))?", case)
                               for case in args[1::2])):
                    raise ValueError("只允许本项指定的 EditMode 测试类中的准确实例。")
                revision = git("rev-parse", "HEAD")
                if data["runs"] and revision == data["runs"][-1]["revision"]:
                    raise ValueError("首次失败后须先提交修正。")
            elif followup:
                args = followup_args(spec, data["runs"], kind, args, folder.name)
                phase2_ready(spec)
                if RETEST.fullmatch(folder.name) and git("rev-parse", "HEAD") != data.get("revision"):
                    raise ValueError("请先定稿，并使用定稿时的父分支版本。")
            run = reserve(data, kind, time.time())
            if folder.name in (ROUND2, ROUND3, ROUND3_FIX):
                run["revision"] = revision
        cmd = prepare_command(run, args)
        if not atlas_retry and closed():
            raise ValueError("登记前规格已停止。")
        return lock, data, run, cmd


def execute(folder, kind, args, *, atlas_retry=False, ticket=None):
    if atlas_retry:
        kind, args = "art", ["Controlled", "-Folder", "Review02"]
    with ExitStack() as locks:
        lock, data, run, cmd = prepare(locks, folder, kind, args, atlas_retry, ticket)
        return launch(folder, data, run, cmd, lock, atlas_retry)


def launch(folder, data, run, cmd, lock, atlas_retry):
    kind = run["kind"]
    followup = is_note(folder)
    spec = folder.parent.name if followup else folder.name
    modern = data.get("version") == 2
    closed = (folder / "closed").exists
    if modern:
        run["command"] = cmd
    if kind in phase3_ml.PROGRAMS:
        run["archive"] = kind
    lock.write_text(run["token"], encoding="ascii")
    save(folder, data)
    print(f"{kind} 最迟于 {display(run['deadline'])} 停止。", flush=True)
    env = dict(os.environ, RTS_SPEC_ID=spec, RTS_SPEC_RUN=run["token"],
               RTS_PHASE2_FOLLOWUP=folder.name if followup else "")
    env.pop("RTS_ATLAS_BASELINE_CHECK", None)
    env.pop("RTS_ATLAS_BASELINE_OUT", None)
    env.pop("RTS_ATLAS_DEMO_CHECK", None)
    env.pop("RTS_ATLAS_DEMO_OUT", None)
    atlas.clear(env)
    code = None
    try:
        if atlas_retry:
            (folder / "closed").rename(folder / "closed-review01")
        if kind in phase3_ml.PROGRAMS:
            code = phase3_ml.execute(folder, cmd, run, closed, env)
            return code
        options = {}
        if kind == policy.DEMO or kind in atlas.TESTS:
            original_urp = production_demo.urp_path(ROOT).read_bytes()
            options["confirm_exit"] = True
        result = run_until(cmd, run["deadline"], closed, cwd=ROOT, env=env, **options)
        if modern and (closed() or time.time() >= run["deadline"]):
            raise TimeoutError("验证返回时已停止或过期。")
        if (kind == policy.DEMO or kind in atlas.TESTS) and result == 0:
            production_demo.restore_urp(ROOT, run, original_urp)
            verify_run(folder, data, run)
            if (load(folder) != data or lock.read_text(encoding="ascii") != run["token"]
                    or cmd != command(kind, run["args"])):
                raise ValueError("运行凭据或命令已改变。")
            if kind == policy.DEMO:
                production_demo.publish(ROOT, run, closed)
            else:
                original_report = atlas.publish(ROOT, run, closed)
        code = result
        return code
    finally:
        if atlas_retry and not closed():
            (folder / "closed").touch()
        end = time.time()
        late = kind in (atlas.SERIES, *perf.PARENTS) and code == 0 and (
            closed() or not run["start"] <= end < run["deadline"])
        run.update(end=end, exit=None if late else code, interrupted=late or code is None)
        if late:
            run.pop("final")
            run.pop("records")
        save(folder, data)
        if late:
            atlas.write_report(atlas.output_folder(ROOT, run), original_report)
            raise TimeoutError("交还验证位前已关闭或超时，本次结果不通过。")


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
    label = f"{folder.parent.name}/{folder.name}" if is_note(folder) else folder.name
    print(f"{label} {phase}。接单 {display(data['start'])}，实现截止 {display(implement)}，"
          f"验证最迟停止 {display(cutoff)}，交接最迟结束 {display(finish)}。")
    if data.get("version") == 2:
        print("宽限登记", data.get("extension", "未使用"), "授权摘要", data["approval"])
        for ticket, job in data["jobs"].items():
            runs = [r for r in data["runs"] if r["ticket"] == ticket]
            used = len(runs)
            if job["kind"] in atlas.SEQUENCES:
                count = len(atlas.standard.GAMES) if job["kind"] == atlas.SERIES else len(job["games"])
                print("已登记对局", used, "/", count, "末帧", [r.get("final") for r in runs])
                used = int(bool(runs))
            print(ticket, job["example"], job["kind"], f"已用 {used}/{job['attempts']} 次",
                  "退出码", [r.get("exit") for r in runs], "单次分钟", job["minutes"],
                  "授权截止", display(job["stop"]))
    else:
        print("已启动", [r["kind"] for r in data["runs"]], "专项上限（秒）", data["limits"])
    end = (folder / "closed").stat().st_mtime if closed else now
    print(f"已用 {(end - data['start']) / 60:.1f} 分钟。")
    return int(phase in ("已停止", "只交接"))


def preview_perf(folder):
    from ai_checks import select

    kinds = {parent: kind for kind, parent in perf.PARENTS.items()}
    if folder.name not in kinds:
        raise ValueError("仅支持性能对照和决策专项的固定父规格。")
    kind = kinds[folder.name]
    head = git("rev-parse", "HEAD")
    scope = folder.parent.parent / "rts-approvals" / folder.name / "scope.json"
    minutes, cutoff, approval = policy.FIXED_AI[kind], None, None
    ticket = "compare" if kind in perf.DECISIONS else None
    if scope.exists():
        data = approved(folder)
        job, = data["jobs"].values()
        if folder.exists():
            data = load(folder)
            verify_scope(folder, data)
            if data["runs"] or (folder / "closed").exists():
                raise ValueError("性能阶段已登记运行或关闭。")
        game, minutes, approval = job["game"], job["minutes"], data["approval"]
        ticket = job["ticket"]
        if head != game["revision"]:
            raise ValueError("当前版本与性能清单不符。")
        cutoff = min(policy.finish(data) - HANDOFF, job["stop"]) - policy.CLEANUP
    else:
        if folder.exists():
            raise ValueError("性能父规格已有记录，但缺少授权清单。")
        reference = perf.reference_revision(folder, kind, head, git)
        game = perf.plan(folder, kind, head, reference)
    perf.preflight(game)
    if cutoff is not None and not data["start"] <= time.time() <= cutoff - minutes * 60:
        raise ValueError("尚未到授权时间或不足以完成性能对照、清理和交接。")
    stop = "含启动退出。分段摘要或关键事件不符、超时、关闭、失败即停，不重试。"
    if kind == perf.FINISH:
        stop += "仅核验同一优化提交的自然终局，截断保留末帧并记未决。"
    print(json.dumps(dict(parent=folder.name, kind=kind, ticket=ticket, args=[], attempts=1, approval=approval,
                          mode="EditMode", testFilter=select([atlas.TESTS[kind]]), game=game,
                          minutes=minutes, latestEndUnix=cutoff, reserveSeconds=atlas.RESERVE, stop=stop),
                     ensure_ascii=False, indent=2))
    return 0


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("spec", help="父规格编号或固定的 local-英文名称")
    actions = parser.add_subparsers(dest="action", required=True)
    actions.add_parser(MEMORY_NOTE, help="追加一次已授权正式构建与五节点内存观察").add_argument("--since", required=True)
    followup = actions.add_parser(FOLLOWUP, help="登记已授权的千辆诊断重建或目视修复复验一次")
    followup.add_argument("--since", required=True, help="本次追加任务实际领取时间，含时区")
    recheck = actions.add_parser(RECHECK, help="登记设计者再次批准的千辆诊断重建和采样")
    recheck.add_argument("--since", required=True, help="本次复测实际领取时间，含时区")
    actions.add_parser(FILM_NOTE, help="追加修正后的候选摘要或影片一次").add_argument("--since", required=True)
    retry = actions.add_parser("retest", help="按新的千辆诊断修正提交领取一次复验")
    retry.add_argument("--fix", required=True)
    retry.add_argument("--since", required=True)
    retry.add_argument("--reason", required=True)
    actions.add_parser("atlas-review02", help="仅恢复已获设计者授权的 Atlas 取景一次")
    actions.add_parser(ROUND2, help="仅为阶段三第二轮指定三份已关闭原表登记一次追加验证")
    actions.add_parser(ROUND3, help="仅为第三轮母厂或经济决定登记一次指定四例验证")
    actions.add_parser(ROUND3_FIX, help="仅为第三轮母厂集合断言修正后登记一次复验")
    begin = actions.add_parser("start")
    preview = actions.add_parser("perf", allow_abbrev=False, help="只读预览性能对照")
    preview.add_argument("--dry-run", required=True, action="store_true")
    begin.add_argument("--since", required=True, help="接到实施任务的时间，含时区")
    extend = actions.add_parser("extend", help="到期前为剩余收尾工作登记一次宽限")
    extend.add_argument("--minutes", type=int, required=True)
    extend.add_argument("--reason", required=True)
    extend.add_argument("--remaining", required=True)
    for name in ("status", "freeze", "close"):
        actions.add_parser(name)
    check = actions.add_parser("check", help="供 PowerShell 入口核对正在执行的任务")
    check.add_argument("kind", choices=SPECIAL)
    extra = actions.add_parser("supplement", allow_abbrev=False, help="按独立审阅凭据补验原短测一次")
    extra.add_argument("--ticket", required=True)
    run = actions.add_parser("run")
    run.add_argument("--ticket", help="新版原表中已登记的稳定工单标识")
    run.add_argument("kind", choices=(*SHORT, *SPECIAL, *policy.FIXED_AI))
    run.add_argument("args", nargs=argparse.REMAINDER)
    args = parser.parse_args()
    if args.action == "check":
        if os.getenv("RTS_SPEC_ID") != args.spec:
            raise ValueError("规格编号不符。")
        require(args.kind)
        return 0
    folder = directory(args.spec)
    if args.action == "perf":
        return preview_perf(folder)
    if folder.name.startswith(SUPPLEMENT) and args.action not in ("status", "close"):
        raise ValueError("补验记录只能查询或停止。")
    if args.action == "supplement":
        return supplement(folder, args.ticket)
    if args.action in (ROUND3, ROUND3_FIX):
        round3_open(folder, args.action)
    if args.action == ROUND2:
        round2_open(folder)
    if args.action == MEMORY_NOTE:
        start(folder / MEMORY_NOTE, args.since, memory_limits(folder), "设计者授权早期内存专项重建和采样各一次")
    if args.action == FILM_NOTE:
        limits = film_limits(folder)
        film_revision(folder)
        start(folder / FILM_NOTE, args.since, limits, "设计者授权修正坦克渲染异常后补测一次，方向审阅 ctx_d13f6dadabc1")
    if args.action == "retest":
        retest(folder, args.fix, args.since, args.reason)
    if args.action == RECHECK:
        start(folder / RECHECK, args.since, recheck_limits(folder),
              "设计者于 2026 年 12 月 24 日再次授权千辆诊断重建及采样各一次")
    if args.action == FOLLOWUP:
        limits = followup_limits(folder)
        start(folder / FOLLOWUP, args.since, limits, COMBAT_REASON if args.spec == COMBAT else
              WATER_REASON if args.spec == WATER else CANAL_REASON if args.spec == CANAL else
              "设计者于 2026 年 12 月 24 日授权千辆诊断重建及三项目视修复复验")
    if args.action == "start":
        register(folder, args.since)
    folder = active_folder(folder)
    if args.action == "extend":
        with exclusive(folder):
            data = load(folder)
            if data.get("version") != 2 or (folder / "closed").exists() or halted(data):
                raise ValueError("旧表或已停止的规格不可延长。")
            verify_scope(folder, data)
            policy.extend(data, time.time(), args.minutes, args.reason, args.remaining)
            save(folder, data)
    elif args.action == "freeze":
        with exclusive(folder):
            data = load(folder)
            now = time.time()
            if (data["frozen"] is not None or (folder / "closed").exists() or halted(data)
                    or now >= deadlines(data)[0]):
                raise ValueError("已定稿、已停止或已到实现期限。不能重新定稿。")
            if data.get("version") == 2:
                verify_scope(folder, data)
                if any(job["kind"] == policy.DEMO for job in data["jobs"].values()):
                    production_demo.preflight(ROOT, git)
                if any(job["kind"] == atlas.DIAGNOSTIC for job in data["jobs"].values()):
                    atlas.verify_original(git)
                data["revision"] = git("rev-parse", "HEAD")
                if folder.name in perf.PARENTS.values() and data["revision"] != data["base"]:
                    raise ValueError("性能对照只能定稿清单指定的受测提交。")
                if folder.name in perf.PARENTS.values():
                    perf.check_reference(next(iter(data["jobs"].values()))["game"])
                if any(j["kind"] == atlas.SERIES and j["versions"]["tested"] != data["revision"]
                       for j in data["jobs"].values()):
                    raise ValueError("只能定稿首训八局清单指定的受测提交。")
                git("merge-base", "--is-ancestor", data["base"], data["revision"])
                if git("status", "--porcelain") or (folder / "closed").exists() or time.time() >= deadlines(data)[0]:
                    raise ValueError("定稿必须在截止前使用干净的工作树。")
                now = time.time()
            elif args.spec in (CANAL, WATER, COMBAT, CANAL_ART, PRODUCTION):
                phase2_ready(args.spec)
                if time.time() >= deadlines(data)[0]:
                    raise ValueError("交火运河复核已过原截止。")
                data["revision"] = git("rev-parse", "HEAD")
            elif folder.name == FILM_NOTE:
                data["revision"] = film_revision(folder.parent)
            if args.spec in (CANAL, WATER, COMBAT, CANAL_ART, PRODUCTION) or folder.name == FILM_NOTE:
                now = time.time()
                if now >= deadlines(data)[0] or (folder / "closed").exists():
                    raise ValueError("已停止或超过实现期限。")
            if folder.name == MEMORY_NOTE:
                data["revision"] = memory_revision()
            if RETEST.fullmatch(folder.name):
                phase2_ready(args.spec)
                previous = folder.parent / data["previous"]
                base = failed_tank_run(previous, data["limits"])
                tank_fix(data["fix"], base, (previous / "closed").stat().st_mtime)
                data["revision"] = git("rev-parse", "HEAD")
                now = time.time()
                if now >= data["start"] + IMPLEMENT or (folder / "closed").exists():
                    raise ValueError("已停止或超过实现期限。")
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
        if args.kind in policy.FIXED_AI and sys.argv[2:] != ["run", "--ticket", args.ticket, args.kind]:
            raise ValueError(f"只接受 run --ticket 工单标识 {args.kind}。")
        return execute(folder, args.kind, args.args, ticket=args.ticket)
    return status(folder)


if __name__ == "__main__":
    try:
        sys.exit(main())
    except (ValueError, KeyError, TypeError, OSError, subprocess.SubprocessError) as exc:
        sys.exit(f"未能完成操作。{exc}")
