"""从收到任务到交接共用一份时限。所有工作树按父规格编号读取同一份本地记录。"""
import argparse
import hashlib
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

import phase3_ml
from process_tree import run_until


ROOT = Path(__file__).resolve().parents[1]
IMPLEMENT = 180 * 60
TOTAL = 240 * 60
HANDOFF = 10 * 60
CHECKS = TOTAL - IMPLEMENT - HANDOFF
AI_SHORT = ("focus", "quick")
SHORT = (*AI_SHORT, "production-bridge")
SHORT_LIMIT = 5 * 60
AI = (*AI_SHORT, "key", "probe", "allies", "diversity", "full", "EditMode", "PlayMode")
POWERSHELL = {"build": "build-windows", "duel": "run-windows-duel",
              "suite": "run-tests", "bench4v4": "benchmark-4v4"}
SPECIAL = (*AI[2:], *POWERSHELL, "benchmark", "art", "prototype", "clearance", "phase2-visual",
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
    folder = active_folder(directory(spec))
    if is_note(folder) and folder.name != os.getenv("RTS_PHASE2_FOLLOWUP"):
        raise ValueError("执行凭据与当前追加记录不符。")
    data = load(folder)
    runs = data["runs"]
    if not runs or (folder / "closed").exists():
        raise ValueError("没有进行中的验证。")
    run = runs[-1]
    if ("end" in run or run["kind"] != kind or run["token"] != os.getenv("RTS_SPEC_RUN")
            or not 0 < run["deadline"] - time.time() <= CHECKS):
        raise ValueError("验证入口、执行记录或截止时间不符。")
    if folder.name == FILM_NOTE and film_revision(folder.parent) != data["revision"]:
        raise ValueError("复验期间父分支版本发生变化。")
    if folder.name == MEMORY_NOTE and git("rev-parse", "HEAD") != data["revision"]:
        raise ValueError("内存补测版本发生变化。")
    if spec in (CANAL, WATER, COMBAT, CANAL_ART, PRODUCTION) and git("rev-parse", "HEAD") != data.get("revision"):
        raise ValueError("交火运河取景须使用定稿版本。")
    return run["deadline"]


def command(kind, args):
    if kind in phase3_ml.PROGRAMS:
        return phase3_ml.command(kind, args)
    python = [sys.executable, "-B", "-X", "utf8"]
    if kind == "production-bridge":
        if args:
            raise ValueError("生产记录短测不接受附加参数。")
        return [*python, "scripts/phase3_production_bridge.py"]
    if kind == "phase2-visual":
        if args:
            raise ValueError("取景方式和输出路径由目视检查标识确定，不接受额外参数。")
        return [*python, "scripts/phase2_visual.py"]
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
    followup = is_note(folder)
    spec = folder.parent.name if followup else folder.name
    with exclusive(folder):
        data = load(folder)
        closed = (folder / "closed").exists
        if atlas_retry:
            run = reserve_atlas_retry(folder, data, time.time())
        elif closed():
            raise ValueError("规格已停止，不可续跑。")
        else:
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
        cmd = command(kind, args)
        run["args"] = args
        if kind in phase3_ml.PROGRAMS:
            run["archive"] = kind
        save(folder, data)
        print(f"{kind} 最迟于 {display(run['deadline'])} 停止。", flush=True)
        env = dict(os.environ, RTS_SPEC_ID=spec, RTS_SPEC_RUN=run["token"],
                   RTS_PHASE2_FOLLOWUP=folder.name if followup else "")
        code = None
        try:
            if atlas_retry:
                (folder / "closed").rename(folder / "closed-review01")
            if kind in phase3_ml.PROGRAMS:
                code = phase3_ml.execute(folder, cmd, run, closed, env)
                return code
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
    label = f"{folder.parent.name}/{folder.name}" if is_note(folder) else folder.name
    print(f"{label} {phase}。接单 {display(data['start'])}，实现截止 {display(implement)}，"
          f"验证最迟停止 {display(cutoff)}，交接最迟结束 {display(finish)}。")
    print("已启动", [r["kind"] for r in data["runs"]], "专项上限（秒）", data["limits"])
    end = (folder / "closed").stat().st_mtime if closed else now
    print(f"已用 {(end - data['start']) / 60:.1f} 分钟。")
    return int(phase in ("已停止", "只交接"))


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
        start(folder, args.since, plan(args.allow, args.reason), args.reason)
    folder = active_folder(folder)
    if args.action == "freeze":
        with exclusive(folder):
            data = load(folder)
            now = time.time()
            if (data["frozen"] is not None or (folder / "closed").exists() or halted(data)
                    or now >= data["start"] + IMPLEMENT):
                raise ValueError("已定稿、已停止或已到实现期限。不能重新定稿。")
            if args.spec in (CANAL, WATER, COMBAT, CANAL_ART, PRODUCTION):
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
        return execute(folder, args.kind, args.args)
    return status(folder)


if __name__ == "__main__":
    try:
        sys.exit(main())
    except (ValueError, KeyError, TypeError, OSError, subprocess.SubprocessError) as exc:
        sys.exit(f"未能完成操作。{exc}")
