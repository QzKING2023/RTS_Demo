"""阿特拉斯仿真性能对照。路径和阶段由父规格决定。"""
import hashlib
import json
import math
import os
from pathlib import Path
import re
import time
import atlas_standard_series as standard


BASELINE = "atlas-perf-baseline"
OPTIMIZED = "atlas-perf-optimized"
PARENTS = {BASELINE: "local-phase3-sim-perf-baseline", OPTIMIZED: "local-phase3-sim-perf-optimized"}
TEST = "AtlasSimPerfTests.Compare"
DECISION = "atlas-decision-baseline"
RECHECK = "atlas-decision-optimized"
FINISH = "atlas-decision-finish"
DECISIONS = (DECISION, RECHECK, FINISH)
DECISION_TEST = "AtlasDecisionTests.Compare"
ORIGINAL = "3dc8265d4b777f385baf106bb493ee58f88f625f"
PARENTS.update({kind: kind.replace("atlas-", "local-phase3-") for kind in DECISIONS})
PREVIOUS = {OPTIMIZED: BASELINE, DECISION: OPTIMIZED, RECHECK: DECISION, FINISH: RECHECK}
MINUTES = 45
MODES = ("full", "light", "minimal", "probe")
CATEGORIES = "Tick,Match,Space,Seats,Units,Movement,Intel,Economy,Orders,Faction,Combat,Events"
COUNTS = ("firstHit", "firstLoss", "units", "orders", "projectiles", "doctrineEvents",
          "launches", "hits", "beamHits", "losses")


def plan(folder, kind, revision, reference):
    if PARENTS[kind] != folder.name:
        raise ValueError("性能阶段与父规格不符。")
    records = folder / "evidence/attempt/records"
    original = folder.parent / PARENTS[PREVIOUS[kind]] / "evidence/attempt/records" if kind in PREVIOUS else ""
    game = dict(phase=kind.split("-")[-1], revision=revision,
                records=str(records), reference=str(original), referenceRevision=reference,
                map="IsisCaldera2v2", scale=2, seed=17, position="original", faction="Atlas",
                profile="Standard", opening="Encounters", startTick=0, ticks=18000,
                segmentTicks=1800, modes=list(MODES))
    if kind in DECISIONS:
        game.update(kind=kind, modes=["full", "probe"])
    if kind == FINISH:
        game.update(ticks=90000, seconds=3600, modes=["full"], compareThrough=18000)
    return game


def check_revision(reference, head, git):
    if not re.fullmatch("[0-9a-f]{40}", reference) or reference == head:
        raise ValueError("优化版本必须是归因提交的后续版本。")
    git("merge-base", "--is-ancestor", reference, head)


def reference_revision(folder, kind, head, git):
    if kind == BASELINE:
        return ""
    import spec_budget as budget

    original = budget.load(folder.parent / PARENTS[PREVIOUS[kind]])
    if original["frozen"] is None:
        raise ValueError("参考阶段尚未定稿。")
    reference = original["revision"]
    if kind == DECISION and reference != ORIGINAL:
        raise ValueError("决策归因须以指定的仿真优化提交为参考。")
    if kind == FINISH:
        if head != reference:
            raise ValueError("终局核验必须使用刚通过对照的同一优化提交。")
    else:
        check_revision(reference, head, git)
    return reference


def approved_plan(folder, scope, job, git):
    kind = job["kind"]
    if kind == FINISH and job["minutes"] != 60:
        raise ValueError("自然终局工单须固定为 60 分钟，含启动和退出。")
    allowed = {"ticket", "kind", "example", "minutes", "attempts", "args", "until"}
    reference = ""
    if kind == OPTIMIZED:
        allowed.add("reference")
        reference = job.get("reference", "")
        check_revision(reference, scope["base"], git)
    if kind in DECISIONS:
        allowed.add("reference")
        reference = reference_revision(folder, kind, scope["base"], git)
        if job["ticket"] != "compare" or job.get("reference", reference) != reference:
            raise ValueError("决策专项仅接受 compare 工单和指定的参考版本。")
    if len(scope["jobs"]) != 1 or job.keys() - allowed:
        raise ValueError("性能对照须独立登记一张固定工单。")
    return plan(folder, kind, scope["base"], reference)


def output(game):
    folder = Path(game["records"]).parent
    if not folder.is_absolute() or folder.resolve() != folder:
        raise ValueError("性能输出目录不能重定向。")
    return folder


def require_file(path):
    if path.resolve() != path or not path.is_file() or path.stat().st_nlink != 1:
        raise ValueError(f"性能记录缺失或路径不符。{path}")


def check_fields(row, expected, label):
    if not isinstance(row, dict) or any(type(row.get(key)) is not type(value) or row[key] != value
                                        for key, value in expected.items()):
        raise ValueError(f"{label} 与性能对照配置不符。")


def comparison(row, game, mode):
    expected = {key: game[key] for key in ("phase", "revision", "ticks", "map", "position", "seed", "opening")}
    expected.update(mode=mode, firstInProcess=mode == "full", tickRate=30, categories=CATEGORIES,
                    ruleset="atlas-phase2-rules-v1.0", mapVersion=standard.MAPS[game["map"]],
                    teacher="atlas-phase2-baseline-teacher-v1.0")
    check_fields(row, expected, mode)
    references = (game["referenceRevision"],) if game["referenceRevision"] else (None, "")
    if "referenceRevision" not in row or row["referenceRevision"] not in references:
        raise ValueError(f"{mode} 的归因版本不符。")
    ticks = range(game["segmentTicks"], game["ticks"] + 1, game["segmentTicks"])
    segments = row.get("segments")
    if not isinstance(segments, list) or len(segments) != len(ticks):
        raise ValueError(f"{mode} 的分段数量不符。")
    digest = r"(?:,[0-9A-F]{16}){11}"
    if not re.fullmatch("0" + digest, row["initialDigest"]):
        raise ValueError(f"{mode} 的初始摘要不完整。")
    result = [row["initialDigest"]]
    for segment, tick in zip(segments, ticks):
        check_fields(segment, dict(tick=tick), f"{mode} 第 {tick} 刻")
        if (not re.fullmatch(str(tick) + digest, segment["digest"])
                or not re.fullmatch("[0-9A-F]{16}", segment["combatHash"])
                or any(type(segment.get(key)) is not int for key in COUNTS)):
            raise ValueError(f"{mode} 第 {tick} 刻的摘要或关键事件不完整。")
        result.append((segment["digest"], segment["combatHash"], *(segment[key] for key in COUNTS)))
    return result


def milliseconds(value):
    if type(value) not in (int, float) or not math.isfinite(value) or value < 0:
        raise ValueError("耗时必须是非负有限数。")
    return value


def apply_total(probe):
    total = 0
    for segment in probe["segments"]:
        reading, = [m for m in segment["inclusiveModules"] if m["module"] == "Apply"]
        total += milliseconds(reading["ms"])
        rows = segment["breakdown"]
        if not any(row["seat"] == 5 and row["module"] == "Apply" for row in rows):
            raise ValueError("缺少乙队第二席的 Apply 统计。")
        for row in rows:
            if (type(row["seat"]) is not int or row["scope"] not in ("rule", "shared")
                    or any(type(row[key]) is not int or row[key] < 0 for key in ("calls", "candidates", "rejected"))
                    or any(not isinstance(row[key], str) or not row[key].isascii() or not row[key].strip()
                           for key in ("module", "reason"))):
                raise ValueError("决策分项统计字段不符。")
            milliseconds(row["ms"])
    return milliseconds(total)


def evidence(game):
    records = Path(game["records"])
    hashes = {}
    def read(name):
        path = records / (name + ".json")
        require_file(path)
        raw = path.read_bytes()
        hashes[name] = hashlib.sha256(raw).hexdigest()
        return json.loads(raw)

    expected_result = None
    timings = {}
    if game["reference"]:
        import spec_budget as budget
        reference = Path(game["reference"])
        job, = budget.load(reference.parents[2])["jobs"].values()
        expected_result = comparison(json.loads((reference / "full.json").read_bytes()), job["game"], "full")
    for mode in game["modes"]:
        row = read(mode)
        result = comparison(row, game, mode)
        if game.get("kind") in DECISIONS:
            if mode == "full":
                timings["stepLoopMs"] = milliseconds(row["stepLoopMs"])
            else:
                timings["applyMs"] = apply_total(row)
        if expected_result is None:
            expected_result = result
        elif result != expected_result:
            raise ValueError(f"{mode} 的分段摘要或关键事件与对照不符。")
    expected = {key: game[key] for key in ("phase", "revision", "ticks", "modes")}
    check_fields(read("verified"), expected, "verified.json")
    return dict(expected, sha256=hashes, **timings)


def check_reference(game):
    if not game["reference"]:
        return
    import spec_budget as budget

    records = Path(game["reference"])
    if not records.is_absolute():
        raise ValueError("优化阶段须指定归因原件的绝对路径。")
    folder = records.parents[2]
    kind = PREVIOUS[game.get("kind", OPTIMIZED)]
    if folder.name != PARENTS[kind] or os.path.lexists(folder / "busy"):
        raise ValueError("归因记录路径不符或仍被占用。")
    require_file(folder / "state.json")
    state = budget.load(folder)
    budget.verify_scope(folder, state)
    job, = state["jobs"].values()
    original = job["game"]
    if original["revision"] != game["referenceRevision"] or original["records"] != str(records):
        raise ValueError("参考版本或原件路径与授权不符。")
    prior = check_reference(original)
    path = records.parent / "run.json"
    require_file(path)
    report = json.loads(path.read_bytes())
    run, = state["runs"]
    expected = budget.policy.request(dict(state, runs=[]), run["ticket"], kind, [], original["revision"],
                                     run["start"], budget.SHORT, budget.AI)
    if (any(run[key] != value for key, value in expected.items())
            or state["frozen"] > run["start"] or run["records"] != original["records"]
            or type(run["exit"]) is not int or run["exit"] != 0 or run["interrupted"] is not False
            or not run["start"] <= run["end"] < run["deadline"]
            or report["profile"] != kind or report["commit"] != original["revision"]
            or report["changes"] != "" or report["passed"] is not True or report["game"] != original
            or report["final"] != run["final"] or run["final"] != evidence(original)):
        raise ValueError("归因阶段没有通过验收，或原件与记录不符。")
    if game.get("kind") == FINISH:
        if game["revision"] != original["revision"] or not all(
                0 < run["final"][key] < prior[key] for key in ("stepLoopMs", "applyMs")):
            raise ValueError("终局须同版，且完整循环和 Apply 总耗时均须下降。")
    return run["final"]


def preflight(game):
    if os.path.lexists(output(game)):
        raise ValueError("性能输出目录已存在，不能覆盖或续跑。")
    check_reference(game)


def configure(env, game, records, until):
    if str(records) != game["records"] or records.resolve() != records or until <= time.time():
        raise ValueError("性能输出路径不符或已到保护截止。")
    if game.get("kind") in DECISIONS:
        env.update(RTS_ATLAS_DECISION_CHECK="1", RTS_ATLAS_DECISION_OUT=str(records),
                   RTS_ATLAS_DECISION_PHASE=game["phase"], RTS_ATLAS_DECISION_UNTIL=str(until),
                   RTS_ATLAS_DECISION_REVISION=game["revision"], RTS_ATLAS_DECISION_REFERENCE=game["reference"],
                   RTS_ATLAS_DECISION_REFERENCE_REVISION=game["referenceRevision"])
        return
    env.update(RTS_ATLAS_PERF_CHECK="1", RTS_ATLAS_PERF_OUT=str(records),
               RTS_ATLAS_PERF_PHASE=game["phase"], RTS_ATLAS_PERF_UNTIL=str(until),
               RTS_ATLAS_PERF_REVISION=game["revision"], RTS_ATLAS_PERF_REFERENCE=game["reference"])
