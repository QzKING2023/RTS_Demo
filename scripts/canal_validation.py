"""交火运河编辑器专项。只比较本次生成的固定区间，不复用或续跑旧局。"""
from collections import Counter
from contextlib import nullcontext
import csv
from dataclasses import dataclass
from itertools import pairwise, zip_longest
import json
import math
import os
from pathlib import Path
from struct import Struct
import subprocess
import time

import ai_checks as checks
import spec_budget

TESTS = ("CanalValidationBenchmark.CheckConfigurationOrRunSelectedBattle",)
PLAN = dict(map="CrossfireCanal", seed=73, scale=3, limit=1200)
SUPPORT_VERSION = 8
WARMUP = 600
IMPLEMENTATIONS = ("reference", "optimized")
ENTRIES = ("ordinary", "batch")
MAP_BLOB = "e224d78504122d6a9779c849b820e6463eae1623"
# 旧局约 89 毫秒一刻，另留五分钟给启动、布置与收尾。
ESTIMATE = 6_000 * .089 + 300
COMMANDS = {"ConstructionOrdered", "ProductionOrdered", "RepairOrdered", "ReclaimAssigned",
            "TierRequested", "FactoryRetooled", "DemandPaused", "DemandResumed",
            "ObjectiveAssigned", "ExitRelocated"}
ACTION_HEADER = "tick,seat,team,event,actor,unit,order,x,y,task,reason,wave,route,gx,gy"
# payments 在开局就创建表头，但这些表的数据都由 AlliedReplay.Finish 写出。
FINISH_TABLES = {"payments.csv", "orderEvents.csv", "work.csv", "income.csv", "egress.csv", "summary.csv"}


def write_json(path, data):
    path.write_text(json.dumps(data, ensure_ascii=False, indent=2, allow_nan=False), encoding="utf-8")


@dataclass
class Difference:
    tick: int
    table: str
    left: Path
    right: Path
    expected: str
    actual: str


def row_tick(name, header, line):
    if not line:
        return PLAN["limit"]
    fields = line.split(",")
    if name == "candidate.csv":
        return int(fields[1]) if fields[0] not in ("config", "seat") else 0
    for column in ("tick", "accepted", "delivered"):
        if column in header:
            value = fields[header.index(column)]
            return int(value) if value.isdecimal() else 0
    return PLAN["limit"]


def different_rows(left, right, through=None):
    """只有观战表末尾的实耗时间不属于战局。结算表按席位分组，不能假定行按刻排序。"""
    name = left.name
    both = left.is_file() and right.is_file()
    if both and name != "watch.csv":
        with left.open("rb") as a, right.open("rb") as b:
            if all(x == y for x, y in zip_longest(iter(lambda: a.read(1 << 20), b""),
                                                 iter(lambda: b.read(1 << 20), b""))):
                return None

    def stream(path):
        return path.open(encoding="utf-8-sig") if path.is_file() else nullcontext(iter(()))

    def tick_of(line):
        try:
            return row_tick(name, header, line.rstrip("\n"))
        except (ValueError, IndexError):
            return 0

    earliest = None
    with stream(left) as a, stream(right) as b:
        h1, h2 = next(a, "").rstrip("\n"), next(b, "").rstrip("\n")
        if both and h1 != h2:
            return Difference(0, name, left.parent, right.parent, h1, h2)
        header = (h1 or h2).lower().split(",")
        if name in FINISH_TABLES:
            # 某一席少一行不应错报下一席的早期订单。同刻保持原顺序，纯跨刻重排也要报告。
            a, b = list(a), list(b)
            ordered_a, ordered_b = sorted(a, key=tick_of), sorted(b, key=tick_of)
            if ordered_a != ordered_b:
                a, b = ordered_a, ordered_b
        for x, y in zip_longest(a, b, fillvalue=""):
            x, y = x.rstrip("\n"), y.rstrip("\n")
            if x == y:
                continue
            if through is not None:
                # 逐刻写出的表按时间排列。越过共同区间的记录不属于这次分歧。
                if tick_of(x) > through or (name == "candidate.csv" and x.startswith("end,")):
                    x = ""
                if tick_of(y) > through or (name == "candidate.csv" and y.startswith("end,")):
                    y = ""
                if not x and not y:
                    break
            if (name == "watch.csv" and header[-1] == "elapsed"
                    and x.count(",") == y.count(",") == len(header) - 1):
                x, y = x.rsplit(",", 1)[0], y.rsplit(",", 1)[0]
            if x == y:
                continue
            tick = min(tick_of(x), tick_of(y))
            if earliest is None or tick < earliest.tick:
                earliest = Difference(tick, name, left.parent, right.parent, x, y)
    if not both and not earliest and through is None:
        return Difference(0, name, left.parent, right.parent, h1, h2)
    return earliest


def check_plain_actions(path):
    if not path.is_file():
        raise ValueError(f"缺少命令表 {path}。")
    with path.open(encoding="utf-8-sig") as stream:
        if stream.readline().rstrip("\n") != ACTION_HEADER:
            raise ValueError(f"{path} 的命令表头不完整。")
        width = len(ACTION_HEADER.split(","))
        for row in csv.reader(stream):
            if len(row) != width or not all(row) or not row[0].isdecimal() or int(row[0]) > WARMUP:
                raise ValueError(f"{path} 的命令记录不完整或超出预热区间。")


def common_tick(left, right):
    """状态行在本刻的战报写完后才生成。中止时不比较另一侧后续的记录。"""
    last = []
    for path in (left, right):
        if not path.is_file():
            return -1
        with path.open(encoding="utf-8-sig") as stream:
            ticks = (line.partition(",")[0] for line in stream)
            last.append(max((int(t) for t in ticks if t.isdecimal()), default=-1))
    return min(last)


def compare_tables(left, right, partial=False):
    if not partial and left.name == right.name == "plain":
        for folder in (left, right):
            check_plain_actions(folder / "actions.csv")
    # observed.csv 是普通入口启用战报时另存的基础状态，单独与未安装观察器的世界核对。
    names = {p.name for folder in (left, right) for p in folder.glob("*.csv")} - {"observed.csv"}
    through = None
    if partial and not all((p / "summary.csv").is_file() for p in (left, right)):
        through = common_tick(left / "states.csv", right / "states.csv")
        if through < 0:
            return None
        names -= FINISH_TABLES
    return min((diff for name in sorted(names) if (diff := different_rows(left / name, right / name, through))),
               key=lambda diff: diff.tick, default=None)


def save_difference(out, diff):
    write_json(out / "firstDifference.json", dict(tick=diff.tick, table=diff.table,
               left=str(diff.left.relative_to(out)), right=str(diff.right.relative_to(out)),
               expected=diff.expected, actual=diff.actual))
    for side, folder in (("left", diff.left), ("right", diff.right)):
        actions = folder / "actions.csv"
        if not actions.is_file():
            continue
        with actions.open(encoding="utf-8-sig") as source, (
                out / f"{side}Commands.csv").open("w", encoding="utf-8", newline="") as target:
            reader = csv.DictReader(source)
            if not {"tick", "event"}.issubset(reader.fieldnames or []):
                continue
            writer = csv.DictWriter(target, fieldnames=reader.fieldnames)
            writer.writeheader()
            for row in reader:
                if None in row or None in row.values() or not row["tick"].isdecimal():
                    continue
                if abs(int(row["tick"]) - diff.tick) <= 90 and row["event"] in COMMANDS:
                    writer.writerow(row)


def first_difference(root, partial=False):
    differences = []
    for implementation in IMPLEMENTATIONS:
        path = root / implementation
        off, on = path / "plain/states.csv", path / "ordinary/observed.csv"
        through = common_tick(off, on) if partial else None
        if through is None or through >= 0:
            differences.append(different_rows(off, on, through))
            differences.append(different_rows(off.with_name("actions.csv"), on.with_name("actions.csv"),
                                              through if partial else WARMUP))
        differences.append(compare_tables(path / "ordinary", path / "batch", partial))
    for entry in ("plain", *ENTRIES):
        differences.append(compare_tables(root / "reference" / entry, root / "optimized" / entry, partial))
    if partial:
        # 异常发生在刷新状态流之前时，保留编辑器首次看到的分歧和已写出的命令。
        for marker in root.glob("*/*/difference.txt"):
            tick = marker.read_text(encoding="utf-8-sig").strip()
            if tick.isdecimal():
                right = marker.parent
                left = right.parent / ("ordinary" if right.name == "batch" else "plain")
                differences.append(Difference(int(tick), "states.csv", left, right, "", tick))
    return min(filter(None, differences), key=lambda diff: diff.tick, default=None)


def audit_tables(path):
    # 事件表可以为空。逐席收支从第一刻起，阶段账目含第零刻。
    mandatory = set("states actions candidate account ledger watch summary assets cores facilities shots "
                    "factory waits activeOptions payments idle delivered egress support supportPositions "
                    "intel options routes".split())
    missing = mandatory - {p.stem for p in path.glob("*.csv") if p.stat().st_size}
    if missing:
        raise ValueError(f"{path} 战报缺少 {sorted(missing)}")
    checks.allied_seats(path, PLAN, dict(tick=PLAN["limit"], finished=False, winner=None))
    seats = {0, 1, 2, 4, 5, 6}
    for name, start, stride in (("account", 1, 1), ("ledger", 0, 300), ("watch", 0, 300)):
        expected = {(t, s) for t in range(start, PLAN["limit"] + 1, stride) for s in seats}
        with (path / f"{name}.csv").open(encoding="utf-8-sig") as stream:
            for row in csv.DictReader(stream):
                key = int(row["tick"]), int(row["seat"])
                if key not in expected or None in row or None in row.values():
                    raise ValueError(f"{path} 的 {name} 记录不完整、重复或超出范围，时刻和席位为 {key}。")
                expected.remove(key)
        if expected:
            raise ValueError(f"{path} 的 {name} 缺少时刻和席位 {min(expected)}。")


def longest_gap(ticks):
    # 边界外各放一个标记，首尾与两次事件之间都只数没有事件的刻。
    timeline = [WARMUP, *sorted(ticks), PLAN["limit"] + 1]
    return max(end - start - 1 for start, end in pairwise(timeline))


def audit_fire(path, load):
    # 保留已阵亡射手的身份。预热时发射的炮弹可能在计量段才命中。
    actors = {}
    with (path / "candidate.csv").open(encoding="utf-8-sig") as stream:
        for line in stream:
            if line.startswith("born,"):
                _, born, seat, source, kind, _ = line.split(",")
                actors[source] = int(born), int(seat), kind

    shooters = [set() for _ in range(8)]
    totals = [Counter(), Counter()]
    launches = [set(), set()]
    impacts = [set(), set()]
    single = Struct("f")
    with (path / "shots.csv").open(encoding="utf-8-sig", newline="") as stream:
        for row in csv.DictReader(stream):
            tick, kind = int(row["tick"]), row["kind"]
            if not WARMUP < tick <= PLAN["limit"] or kind not in ("Launch", "Hit", "Intercepted"):
                continue
            source, seat, team = row["id"], int(row["seat"]), int(row["team"])
            if (seat not in (0, 1, 2, 4, 5, 6) or team != seat // 4 or source not in actors
                    or actors[source][1] != seat or actors[source][0] > tick):
                raise ValueError(f"第 {tick} 刻弹体来源 {source} 与出生记录或席位不符。")
            if actors[source][2] != "mobile":
                continue
            if kind == "Launch":
                shooters[seat].add(source)
                totals[team]["Shots"] += 1
                launches[team].add(tick)
                continue
            # 战报用 R 格式写单精度伤害。先还原每次伤害，再按 C# 的双精度顺序累计。
            damage, = single.unpack(single.pack(float(row["damage"])))
            if not math.isfinite(damage):
                raise ValueError(f"第 {tick} 刻的弹体伤害无效。")
            if kind == "Intercepted":
                totals[team]["ShieldDamage"] += damage
            elif damage > 0:
                totals[team]["Hits"] += 1
                totals[team]["Damage"] += damage
                impacts[team].add(tick)

    if load["ShootersBySeat"] != [len(ids) for ids in shooters]:
        raise ValueError("逐席机动射手数与战报中的实际发射记录不符。")
    for team, name in enumerate(("Alpha", "Bravo")):
        actual = totals[team]
        actual["MaxSilentTicks"] = longest_gap(launches[team])
        actual["MaxNoDamageTicks"] = longest_gap(impacts[team])
        for key in ("Shots", "Hits", "MaxSilentTicks", "MaxNoDamageTicks", "Damage", "ShieldDamage"):
            value = load[name][key]
            if key in ("Damage", "ShieldDamage"):
                matches = math.isclose(value, actual[key], rel_tol=1e-9, abs_tol=1e-7)
            else:
                matches = value == actual[key]
            if not matches:
                raise ValueError(f"{name} 的 {key} 为 {value}，战报计算结果为 {actual[key]}。")


def audit_load(load, path):
    if (load["InitialMobile"] != 2250 or load["InitialCombatMobile"] != 2244
            or load["Samples"] != PLAN["limit"] - WARMUP
            or not 0 <= load["MinMobile"] <= load["MeanMobile"] <= load["MaxMobile"]):
        raise ValueError("机动部队存活统计或计量长度不符。")
    audit_fire(path, load)
    eligible = load["MeanMobile"] >= 2000
    for first, team in ((0, load["Alpha"]), (4, load["Bravo"])):
        sustained = team["MaxSilentTicks"] < 150 and team["MaxNoDamageTicks"] < 150
        if (team["Sustained"] != sustained or team["Shots"] < team["DistinctShooters"]
                or team["DistinctShooters"] != sum(load["ShootersBySeat"][first:first + 3])
                or sustained and (team["Shots"] <= 0 or team["Hits"] <= 0 or team["Damage"] <= 0)):
            raise ValueError("开火、伤害或逐席射手数量与报告不符。")
        eligible &= team["DistinctShooters"] >= 50 and sustained
    if eligible != load["Qualified"]:
        raise ValueError("负载判定与明细不符。")
    return eligible


def summarize_pair(pair):
    entries = [pair["Ordinary"], pair["Batch"]]
    def total(field):
        return sum(entry[field] for entry in entries)
    for entry in entries:
        parts = ["SimulationMs", "ReplayMs", "DigestMs", "LoadMs", "FlushMs"]
        if (entry["LastTick"] != PLAN["limit"] or not 0 < entry["WindowMs"] < entry["TotalMs"]
                or not all(math.isfinite(entry[k]) and entry[k] >= 0 for k in parts)
                or min(entry["DigestMs"], entry["SimulationMs"], entry["ReplayMs"], entry["WarmupMs"]) <= 0
                or not math.isclose(sum(entry[k] for k in parts), entry["WindowMs"], abs_tol=.01)
                or not 0 <= entry["FileMs"] <= entry["WindowMs"]):
            raise ValueError("计量长度、分项时间或实际用时不符。")
        stages = {s["Name"]: s["Ms"] for s in entry["Stages"]}
        if not all(stages.get(k, 0) > 0 for k in ("StrategicAI", "Economy", "LandCombat")):
            raise ValueError("模拟分项计时缺失。")
    if pair["PlainMs"] <= 0 or not math.isclose(pair["TotalMs"], pair["PlainMs"] + total("TotalMs"), abs_tol=.01):
        raise ValueError("两条入口与关闭记录的总耗时不符。")
    fields = ("SetupMs", "WarmupMs", "WindowMs", "FinishMs", "CloseMs", "SimulationMs",
              "ReplayMs", "DigestMs", "LoadMs", "FlushMs", "FileMs")
    summary = {key: total(key) for key in fields}
    stages = {item["Name"]: item["Ms"] for item in entries[0]["Stages"]}
    for item in entries[1]["Stages"]:
        stages[item["Name"]] += item["Ms"]
    summary.update(PlainMs=pair["PlainMs"], TotalMs=pair["TotalMs"], stages=stages,
                   ticksPerSecond=2 * (PLAN["limit"] - WARMUP) * 1000 / total("WindowMs"))
    return summary


def audit(root, version):
    report = json.loads((root / "report.json").read_text(encoding="utf-8-sig"))
    identity = dict(Unity=version, Map=PLAN["map"], Seed=73, Version=SUPPORT_VERSION, Opening="Encounters",
                    WarmupTicks=WARMUP, LastTick=PLAN["limit"])
    if any(report[k] != v for k, v in identity.items()):
        raise ValueError("编辑器、地图、种子、AI 或计量区间与预览不符。")
    load = report["Reference"]["Ordinary"]["Load"]
    # 四份战报已逐表比对，交火明细只需从参考实现的普通观战记录重新统计一次。
    result = dict(load=load, qualified=audit_load(load, root / "reference/ordinary"))
    for implementation in IMPLEMENTATIONS:
        path = root / implementation
        pair = report[implementation.title()]
        if json.loads((path / "timing.json").read_text(encoding="utf-8-sig")) != pair:
            raise ValueError(f"{implementation} 的计时明细和合计报告不符。")
        checks.check_digests(path / "plain/states.csv", path / "ordinary/observed.csv", WARMUP)
        checks.check_digests(path / "ordinary/states.csv", path / "batch/states.csv", PLAN["limit"])
        for entry in ENTRIES:
            audit_tables(path / entry)
            if pair[entry.title()]["Load"] != load:
                raise ValueError(f"{implementation}/{entry} 的实际战斗负载与参考实现不同。")
        result[implementation] = summarize_pair(pair)
    result["savedPercent"] = 100 * (1 - result["optimized"]["WindowMs"] / result["reference"]["WindowMs"])
    result["totalSavedPercent"] = 100 * (1 - result["optimized"]["TotalMs"] / result["reference"]["TotalMs"])
    return result, report


def selection(args):
    if (args.level or args.seed not in (None, 73) or args.filter != "." or args.limit is not None or
            args.repeat or args.archive or args.baseline or args.checks or args.reuse):
        raise ValueError("受控专项固定种子 73 和一个窗口，不接受矩阵筛选、重试、复用或外部基线。")
    minutes = 15 if args.budget_minutes is None else args.budget_minutes
    if not 0 < minutes <= 15:
        raise ValueError("交火运河受控专项最多 15 分钟。")
    revision = checks.git("rev-parse", "HEAD")
    map_blob = checks.git("rev-parse", "HEAD:Assets/RtsDemo/Map/CompetitiveMaps.cs")
    version = (checks.ROOT / "ProjectSettings/ProjectVersion.txt").read_text().splitlines()[0].split()[-1]
    out = (args.out or checks.ROOT / "Builds/matrix/canal-validation" / revision[:12]).resolve()
    plan = dict(profile=args.profile, revision=revision, editor=version, mapBlob=map_blob, **PLAN,
                opening="Encounters", supportVersion=SUPPORT_VERSION, seats=[0, 1, 2, 4, 5, 6],
                initialMobile=2250, warmup=WARMUP, steps=6000, estimateSeconds=ESTIMATE, budgetSeconds=minutes * 60,
                changes=checks.git("status", "--porcelain", "--", "Assets", "Packages", "ProjectSettings", "scripts"))
    return out, plan


def describe(result):
    before, after = result["reference"], result["optimized"]
    load = result["load"]
    print(f"平均存活 {load['MeanMobile']:.1f}，双方机动射手 {load['Alpha']['DistinctShooters']} 和 "
          f"{load['Bravo']['DistinctShooters']}。负载{'达标' if result['qualified'] else '不足'}。")
    print(f"两条入口各 600 刻合计 {before['WindowMs']/1000:.3f} → {after['WindowMs']/1000:.3f} 秒，"
          f"节省 {result['savedPercent']:.2f}%。包含预热和记录开关对照节省 {result['totalSavedPercent']:.2f}%。")


def inspect(out, meta, save):
    root = out / "records"
    error = root / "error.txt"
    failed = (meta.get("exit") != 0 or error.exists() or not (root / "report.json").exists()
              or any(root.glob("*/*/difference.txt")))
    detail = error.read_text(encoding="utf-8-sig") if error.exists() else ""
    diff = first_difference(root, partial=failed)
    if diff:
        if save:
            save_difference(out, diff)
        raise ValueError(f"第 {diff.tick} 刻的 {diff.table} 出现差异，不能作性能结论。{detail}")
    if failed:
        raise ValueError(f"编辑器未完成指定对照。请查阅 {root} 和编辑器日志。{detail}")
    checks.read_report(out / "canal.xml", TESTS)
    return audit(root, meta["editor"])


def run(args):
    start = time.monotonic()
    out, plan = selection(args)
    if args.dry_run or args.list:
        print("仅预览，交火运河 3v3 原图，六席普通 Atlas，种子 73，受控部署。")
        print(json.dumps(plan, ensure_ascii=False, indent=2))
        print("目录", out, "已存在" if out.exists() else "未占用")
        print("只读已有结果" if args.report_only else
              "一个编辑器进程，参考与优化各关闭记录 600 刻、普通观战和固定批量各 1200 刻，计量第 601 至 1200 刻。")
        print("用例", TESTS[0], "预算包含启动、布置、预热、收尾和离线核对。")
        return 0
    if args.report_only:
        meta = json.loads((out / "run.json").read_text(encoding="utf-8-sig"))
        if meta["profile"] != args.profile or meta["status"] not in ("measured", "insufficient-load"):
            raise ValueError("这里没有已完成的交火运河受控专项。")
        result, _ = inspect(out, meta, False)
        describe(result)
        return int(not result["qualified"])

    deadline = spec_budget.require("benchmark")
    if plan["changes"] or plan["mapBlob"] != MAP_BLOB:
        raise ValueError("受测代码、配置未提交或交火运河地图文件已改变。")
    if (checks.ROOT / "Temp/UnityLockfile").exists():
        raise ValueError("工程正由编辑器占用，未启动专项。")
    deadline = min(deadline, time.time() + plan["budgetSeconds"] - (time.monotonic() - start))
    remaining = deadline - time.time()
    if remaining < ESTIMATE:
        raise ValueError(f"含启动和收尾预计需 {ESTIMATE:g} 秒，剩余时间不足，专项未测。")
    out.mkdir(parents=True, exist_ok=False)
    cmd = checks.command("EditMode", TESTS, out / "canal", os.getenv("UNITY_EDITOR_PATH"), int(remaining) - 5)
    env = checks.environment("benchmark", "EditMode", out)
    env["RTS_CANAL_VALIDATION"] = str(out / "records")
    meta = dict(plan, command=cmd, started=checks.stamp(), status="incomplete")
    write_json(out / "run.json", meta)
    print("启动一次交火运河对照，记录目录", out, flush=True)
    try:
        then = time.time()
        with (out / "canal.runner.log").open("wb") as log:
            meta["exit"] = subprocess.run(cmd, cwd=checks.ROOT, env=env, stdout=log, stderr=subprocess.STDOUT).returncode
        finished = time.time()
        meta["editorSeconds"] = finished - then
        result, report = inspect(out, meta, True)
        meta.update(startupSeconds=report["StartUtcMs"] / 1000 - then,
                    shutdownSeconds=finished - report["EndUtcMs"] / 1000,
                    offlineSeconds=time.time() - finished, result=result,
                    status="measured" if result["qualified"] else "insufficient-load")
        describe(result)
        return int(not result["qualified"])
    except Exception as error:
        meta.update(status="failed", error=str(error))
        raise
    finally:
        meta.update(ended=checks.stamp(), seconds=time.monotonic() - start, remainingSeconds=deadline - time.time())
        write_json(out / "run.json", meta)
