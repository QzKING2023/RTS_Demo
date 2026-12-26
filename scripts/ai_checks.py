"""按已登记的规格时限运行选定测试。可直接使用 --dry-run 预览。"""
import argparse
from collections import Counter
import csv
from datetime import datetime, timezone
import json
import os
from pathlib import Path
import re
import subprocess
import sys
import time
import xml.etree.ElementTree as ET

import atlas_checks as atlas
from budget_policy import BASELINE, BASELINE_TEST, DEMO, DEMO_TEST, FIXED_AI, reject_special_focus
import production_demo
from process_tree import EXIT_RESERVE
import spec_budget


ROOT = Path(__file__).resolve().parents[1]
ALLIES = ("AtlasAlliedReplayTests.CompareBothEntries",)
ALLIED_MAPS = {2: "IsisCaldera", 3: "CrossfireCanal", 4: "SetonsIsthmus"}
ALLIED_SEEDS = (17, 73, 42, 20261218)
ALLIED_LIMIT = 216000
QUICK = (
    "AtlasFormalPolicyTests.LoneTankAdvancesOnVisibleCoreImmediately",
    "AtlasFormalPolicyTests.OnlyNearbyOwnerReturnsWhileAllyAndDistantTankAdvance(True)",
    "AtlasFormalPolicyTests.TwoFactoriesKeepTheirOwnOrdersWhileEngineersExpandWithoutEscorts",
    "AtlasGreedyMineTests.SiteRefusalRedirectsWorkerWithoutPayingOrRetryingThatMine",
    "AtlasGreedyMineTests.WorkersChooseDistinctNearbyMinesRegardlessOfHiddenOccupant",
    "AtlasMobilityTests.BlockedFactoryWaitsSixSecondsThenFliesAndDeliversPaidTankOnce",
    "AtlasFrontSearchTests.TracingShowsOnlyKnownTargetsAndLeavesOrdersUnchanged",
    "AtlasFrontSearchTests.SeeingVacantCoreSiteRetiresItEvenAfterLeaving",
    "AtlasFrontSearchTests.SearchMovesFromPublicStartToEnemyMineThenUnexploredGround",
    "AtlasBlindImpactTests.EqualRangeSignalsUseOnlyLegalTiesAndKeepOpticalAndLegacyRules(Encounters,0)",
    "AtlasBlindImpactTests.EqualRangeSignalsUseOnlyLegalTiesAndKeepOpticalAndLegacyRules(Encounters,1)",
)
EARLY = (
    "BatchMatchRunnerTests.ResourceTelemetryFollowsEachDisposedWorld",
    "MatchEntryParityTests.BothEntriesHarvestExpandAndResolveTheSameAssassination(2,0)",
)
MAPS = (
    "BatchMatchRunnerTests.BatchPersistsEachAssassinationResult(3,HighCliffs,Incrementing,Fixed,Encounters)",
    "AtlasReinforcementParityTests.OrdinaryBattleMatchesFixedBatchUntilLimitOrVictory(4,42,Encounters)",
    "AtlasEncounterBattleTests.BothArmiesFightAndResupplyOnTheOriginalFjord(42)",
    "AtlasFormalPolicyTests.TankSkipsIsolatedCoreForReachableEnemy",
)


def select(names):
    return "^(?:" + "|".join(re.escape("RtsDemo.Tests." + name) for name in names) + ")$"


def allied_result(folder, plan):
    """状态和正式胜负分开核对，未决也留下完整记录。"""
    with (folder / "result.csv").open(encoding="utf-8-sig", newline="") as stream:
        rows = list(csv.DictReader(stream))
    if len(rows) != 1 or None in rows[0] or None in rows[0].values():
        raise ValueError("多人对局结果缺行、重复或不完整。")
    row = rows[0]
    if any(row[key] != str(value) for key, value in plan.items()) or row["opening"] != "Encounters":
        raise ValueError("多人对局的地图、队伍、种子、策略或时限与指定场次不符。")
    tick, winner, limit = int(row["tick"]), int(row["winner"]), plan["limit"]
    finished = row["finished"] == "True"
    expected = "diagnostic" if limit < ALLIED_LIMIT else "official" if finished else "unresolved"
    if (row["finished"] not in ("True", "False") or not 1 <= tick <= limit or
            int(row["compared"]) != tick + 1 or row["status"] != expected or
            (finished and winner not in (0, 1)) or (not finished and (tick != limit or winner != -1))):
        raise ValueError("正式胜负、未决时限或逐刻核对数量不符。")
    return dict(status=expected, tick=tick, compared=tick + 1, version=int(row["version"]),
                finished=finished, winner=winner if finished else None)


def allied_digests(folder, last):
    check_digests(folder / "ordinary.csv", folder / "batch.csv", last)


def check_digests(ordinary_path, batch_path, last):
    header = "Tick,Match,Space,Seats,Units,Movement,Intel,Economy,Orders,Faction,Combat,Events"
    pattern = re.compile(r"\d+(?:,[A-F0-9]{16}){11}\n")
    with ordinary_path.open(encoding="utf-8-sig") as live, batch_path.open(encoding="utf-8-sig") as batch:
        if any(stream.readline().strip() != header for stream in (live, batch)):
            raise ValueError("两条入口的逐刻摘要缺少规定的列。")
        for tick in range(last + 1):
            left, right = live.readline(), batch.readline()
            if left != right or not left.startswith(f"{tick},") or not pattern.fullmatch(left):
                raise ValueError(f"第 {tick} 刻的两条入口记录缺失、次序错误或不一致。")
        if live.readline() or batch.readline():
            raise ValueError("结算或诊断截止后仍有逐刻记录。")


def allied_seats(folder, plan, result):
    """核对普通对局的逐席记录和固定批量入口写入磁盘的正式结算。"""
    seats = {4 * team + n: team for team in (0, 1) for n in range(plan["scale"])}
    last, finished, winner = result["tick"], result["finished"], result["winner"]

    def index(rows, key):
        by_seat = {int(row[key]): row for row in rows}
        if len(rows) != len(seats) or by_seat.keys() != seats.keys():
            raise ValueError("对局记录缺少指定的席位或含重复席位。")
        return by_seat

    with (folder / "summary.csv").open(encoding="utf-8-sig", newline="") as stream:
        summary = index(list(csv.DictReader(stream)), "seat")
    with (folder / "watch.csv").open(encoding="utf-8-sig", newline="") as stream:
        terminal = index([row for row in csv.DictReader(stream) if int(row["tick"]) == last], "seat")
    eliminated = {}
    for seat, team in seats.items():
        row = summary[seat]
        expected = dict(map=plan["map"], seed=plan["seed"], limit=plan["limit"], team=team,
                        tick=last, finished=finished, winner=winner if finished else -1)
        at = eliminated[seat] = int(row["eliminated"])
        if (any(row[key] != str(value) for key, value in expected.items()) or not 0 <= at <= last or
                (float(terminal[seat]["aliveCoreHp"]) > 0) != (at == 0)):
            raise ValueError(f"普通对局席位 {seat} 的场次、结算或核心状态不符。")
    alive = {team for seat, team in seats.items() if not eliminated[seat]}
    ledger = folder / "batch.json"
    if not finished:
        if ledger.exists() or alive != {0, 1}:
            raise ValueError("对局仍在进行时出现正式结算或已有一队失去所有核心。")
        return
    if alive != {winner} or max(at for seat, at in eliminated.items() if seats[seat] != winner) != last:
        raise ValueError("正式胜方或败方最后一座核心的摧毁时间与结算不符。")
    records = json.loads(ledger.read_text(encoding="utf-8-sig"))["Records"]
    match = dict(LaunchSeed=plan["seed"], SeatsPerTeam=plan["scale"], WinningTeam=winner, DurationTicks=last)
    if len(records) != 1 or any(records[0][key] != value for key, value in match.items()):
        raise ValueError("固定批量入口的正式结算与普通对局不符。")
    batch = index(records[0]["Seats"], "SeatIndex")
    for seat, team in seats.items():
        at, end = eliminated[seat], terminal[seat]
        expected = dict(TeamIndex=team, Faction=0, Won=team == winner, Eliminated=bool(at), EliminationTick=at,
                        LiveCoresRemaining=int(not at), UnitsBuilt=int(end["built"]), UnitsLost=int(end["lost"]))
        if any(batch[seat][key] != value for key, value in expected.items()):
            raise ValueError(f"席位 {seat} 的固定批量结算和普通入口的战损、生产或出局记录不符。")


def read_report(path, names=(), mode="EditMode"):
    root = ET.parse(path).getroot()
    cases = list(root.iter("test-case"))
    if root.tag != "test-run" or not cases or len(cases) != int(root.get("total", "-1")):
        raise ValueError(f"没有测试或报告不完整 {path}")
    suite = root.find("test-suite")
    platform = root.find("test-suite/properties/property[@name='platform']")
    if platform is None or platform.get("value") != mode:
        raise ValueError(f"需要 {mode} 报告 {path}")
    if not names and int(suite.get("testcasecount", "-1")) != len(cases):
        raise ValueError(f"筛选过的报告不能证明全量通过 {path}")
    found = Counter(case.attrib["fullname"] for case in cases)
    if names:
        expected = Counter("RtsDemo.Tests." + name for name in names)
        if found != expected:
            raise ValueError(f"测试清单不符，缺少 {expected-found}，额外 {found-expected}")
    for case in cases:
        if case.get("result") != "Passed":
            print(case.get("result"), case.get("fullname"), case.findtext("failure/message", "")[:300])
    if (root.get("result") != "Passed" or int(root.get("passed", "-1")) != len(cases)
            or any(int(root.get(k, "0")) for k in ("skipped", "failed", "inconclusive"))
            or any(case.get("result") != "Passed" for case in cases)):
        raise ValueError(f"存在失败、跳过或未确定的用例 {path}")
    return {"tests": len(cases), "nunit_seconds": round(float(root.attrib["duration"]), 2)}


def stages(profile):
    if profile in atlas.TESTS:
        return [(profile, "EditMode", (atlas.TESTS[profile],))]
    if profile == DEMO:
        return [(DEMO, "EditMode", (DEMO_TEST,))]
    if profile == BASELINE:
        return [(BASELINE, "EditMode", (BASELINE_TEST,))]
    if profile == "allies":
        return [("allies", "EditMode", ALLIES)]
    if profile == "quick":
        return [("quick", "EditMode", QUICK)]
    if profile == "key":
        return [("early", "EditMode", EARLY), ("maps", "EditMode", MAPS)]
    if profile == "probe":
        return [("probe", "EditMode", ("AtlasMatchProbe.CompareOrdinaryMatch",))]
    if profile == "diversity":
        return [("diversity", "EditMode", ("AtlasDiversitySweepTests.RunDiversitySweep",))]
    return [(mode, mode, ()) for mode in ("EditMode", "PlayMode") if profile in ("full", mode)]


def command(mode, names, prefix, editor, timeout=spec_budget.SHORT_LIMIT):
    cmd = ["unity", "test", str(ROOT), "--mode", mode, "--non-interactive",
           "--report-format", "nunit", "--output", str(prefix.with_suffix(".xml")),
           "--timeout", str(timeout), "--format", "json"]
    if editor:
        cmd.extend(["--editor-path", editor])
    if names:
        cmd.extend(["--filter", select(names)])
    cmd.extend(["--", "-logFile", str(prefix.with_suffix(".log"))])
    if mode == "PlayMode" and not names:
        cmd.extend(["-rts03aConfig", str(ROOT / "docs/ai/03a/diagnostic.json"),
                    "-rts03aOutput", str(prefix.parent / "orders")])
    return cmd


def environment(profile, mode, folder):
    env = os.environ.copy()
    atlas.clear(env)
    for key in ("RTS_C0_MATCH", "RTS_B1_MATCH", "RTS_ATLAS_REPLAY_DIR", "RTS_ATLAS_106_CAPTURE",
                "RTS_ATLAS_PROBE", "RTS_ALLIES_OUT", "RTS_ALLIES_SCALE", "RTS_ALLIES_SEED", "RTS_ALLIES_LIMIT",
                "RTS_CANAL_VALIDATION", "RTS_DIVERSITY_OUT", "RTS_DIVERSITY_SEEDS", "RTS_DIVERSITY_BASELINE_SEEDS",
                "RTS_DIVERSITY_LIMIT", "RTS_DIVERSITY_SWAP_SEEDS",
                "RTS_ATLAS_BASELINE_CHECK", "RTS_ATLAS_BASELINE_OUT",
                "RTS_ATLAS_DEMO_CHECK", "RTS_ATLAS_DEMO_OUT"):
        env.pop(key, None)
    if profile == DEMO and mode == "EditMode":
        env.update(RTS_ATLAS_DEMO_CHECK="1", RTS_ATLAS_DEMO_OUT=str(folder / "records"))
    elif profile == BASELINE and mode == "EditMode":
        env.update(RTS_ATLAS_BASELINE_CHECK="1", RTS_ATLAS_BASELINE_OUT=str(folder / "records"))
    elif mode == "PlayMode" and profile != "focus":
        env.update(RTS_C0_MATCH="1", RTS_B1_MATCH="1", RTS_ATLAS_106_CAPTURE=str(folder / "screens"))
    elif profile in ("full", "EditMode"):
        env["RTS_ATLAS_REPLAY_DIR"] = str(folder / "records")
    elif profile == "probe":
        env["RTS_ATLAS_PROBE"] = str(folder)
    elif profile == "diversity":
        env["RTS_DIVERSITY_OUT"] = str(folder)
        for key in ("RTS_DIVERSITY_SEEDS", "RTS_DIVERSITY_BASELINE_SEEDS", "RTS_DIVERSITY_SWAP_SEEDS"):
            if key in os.environ:
                env[key] = os.environ[key]
    return env


def git(*args):
    return subprocess.check_output(["git", *args], cwd=ROOT, encoding="utf-8").strip()


def stamp():
    return datetime.now(timezone.utc).isoformat(timespec="seconds")


def run(args):
    if args.profile in FIXED_AI and sys.argv[1:] != [args.profile]:
        raise ValueError(f"{args.profile} 只允许固定命令，不接受附加选项。")
    if getattr(args, "film_digests", False):
        from film.capture import capture
        return capture(args, environment, read_report)
    if args.profile in atlas.TESTS:
        run_record = spec_budget.require_run(args.profile)
        folder = atlas.output_folder(ROOT, run_record)
        deadline = run_record["deadline"] - EXIT_RESERVE
    elif args.profile == DEMO:
        run_record = spec_budget.require_run(DEMO)
        folder = production_demo.output_folder(ROOT, run_record)
        deadline = run_record["deadline"] - EXIT_RESERVE
    else:
        folder = (args.out or ROOT / "Builds" / "AI-checks" /
                  (datetime.now().strftime("%Y%m%d-%H%M%S-%f") + "-" + args.profile)).resolve()
    jobs = stages(args.profile)
    tests = getattr(args, "test", None) or []
    play = getattr(args, "play", False)
    if args.profile == "focus":
        reject_special_focus(tests)
        if not 1 <= len(tests) <= 10 or any(not test.strip() for test in tests):
            raise ValueError("用 --test 指定 1 至 10 项确切的测试名称。")
        jobs = [("focus", "PlayMode" if play else "EditMode", tuple(tests))]
    elif tests or play:
        raise ValueError("--test 和 --play 仅供 focus 使用。")
    if args.profile != "allies" and getattr(args, "scale", None) is not None:
        raise ValueError("只有多人对局复盘能指定每队席位数。")
    if args.profile == "allies":
        if (args.scale not in ALLIED_MAPS or args.seed not in ALLIED_SEEDS or
                any(getattr(args, key, None) is not None for key in ("case", "candidate", "baseline"))):
            raise ValueError("多人对局需固定原图、普通策略、每队 2 至 4 席，以及种子 17、73、42 或 20261218。")
        limit = ALLIED_LIMIT if args.ticks is None else args.ticks
        if not 1 <= limit <= ALLIED_LIMIT:
            raise ValueError("多人对局的观察范围为 1～216000 刻。")
        plan = dict(map=ALLIED_MAPS[args.scale], scale=args.scale, seed=args.seed, limit=limit)
        purpose = "正式验证" if limit == ALLIED_LIMIT else "诊断"
        print(f"{purpose} {plan['map']} {args.scale}v{args.scale}，种子 {args.seed}，上限 {limit} 刻。", flush=True)
    elif args.profile not in ("probe", "diversity") and any(getattr(args, key) is not None for key in
                                         ("case", "seed", "ticks", "baseline", "candidate")):
        raise ValueError("请使用 probe、allies 或 diversity 指定单局参数，不能改写固定回归配置。")
    if args.profile == "probe":
        args.case = args.case or "basin"
        args.seed = 42 if args.seed is None else args.seed
        args.ticks = 36000 if args.ticks is None else args.ticks
        args.baseline = args.baseline or "Reinforcements"
        args.candidate = args.candidate or "Default"
        if not (0 < args.ticks <= 36000 and 0 <= args.seed <= 4294967295):
            raise ValueError("请使用 1～36000 刻和有效的无符号 32 位种子。")
    if args.dry_run:
        print("只预览筛选条件。实际超时取自规格的剩余时限。")
        for name, mode, names in jobs:
            print(*command(mode, names, folder / name, args.editor))
        return
    if args.profile != DEMO and args.profile not in atlas.TESTS:
        deadline = spec_budget.require(args.profile)
    if (ROOT / "Temp/UnityLockfile").exists():
        raise ValueError("工程已被 Unity 占用，请在空闲的工作树运行。")
    meta = dict(started=stamp(), profile=args.profile, commit=git("rev-parse", "HEAD"),
                changes=git("status", "--porcelain"), stages=[], passed=False)
    folder.mkdir(parents=True, exist_ok=False)
    if args.profile == DEMO:
        python = production_demo.preflight(ROOT, spec_budget.git)
    if args.profile in FIXED_AI:
        (folder / "records").mkdir()
    print("记录目录", folder, flush=True)
    start = time.monotonic()
    report = folder / "run.json"
    def save():
        meta["seconds"] = round(time.monotonic() - start, 2)
        report.write_text(json.dumps(meta, ensure_ascii=False, indent=2), encoding="utf-8")
    try:
        if args.profile == "probe":
            plan = [args.case, str(args.seed), str(args.ticks), args.baseline, args.candidate]
            (folder / "plan.txt").write_text("\n".join(plan), encoding="utf-8")
        for name, mode, names in jobs:
            prefix = folder / name
            seconds = int(deadline - time.time())
            if seconds <= 0:
                raise TimeoutError("已到本次验证截止时间。")
            cmd = command(mode, names, prefix, args.editor, seconds)
            stage = dict(name=name, started=stamp(), command=cmd)
            meta["stages"].append(stage)
            save()
            print("开始", name, flush=True)
            then = time.monotonic()
            env = environment(args.profile, mode, folder)
            if args.profile in atlas.TESTS:
                atlas.configure(env, run_record, folder / "records")
                meta["game"] = run_record.get("game", dict(rules=atlas.RULES, original=atlas.ORIGINAL))
                save()
            if args.profile == "allies":
                meta["allies"] = dict(plan, status="running")
                env.update(RTS_ALLIES_OUT=str(folder / "records"), RTS_ALLIES_SCALE=str(args.scale),
                           RTS_ALLIES_SEED=str(args.seed), RTS_ALLIES_LIMIT=str(limit))
                save()
            elif args.profile == "diversity":
                if args.ticks is not None:
                    env["RTS_DIVERSITY_LIMIT"] = str(args.ticks)
                if args.seed is not None:
                    env["RTS_DIVERSITY_SEEDS"] = str(args.seed)
            with prefix.with_suffix(".runner.log").open("wb") as log:
                options = {"timeout": seconds} if args.profile == DEMO or args.profile in atlas.TESTS else {}
                rc = subprocess.run(cmd, cwd=ROOT, env=env,
                                    stdout=log, stderr=subprocess.STDOUT, **options).returncode
            stage.update(exit=rc, seconds=round(time.monotonic() - then, 2))
            if args.profile == "allies":
                records = folder / "records"
                meta["allies"]["status"] = "error"
                if (records / "error.txt").exists() or not (records / "result.csv").exists():
                    raise ValueError(f"多人对局未能生成有效结果。请检查 {records} 与 {prefix}.xml。")
                result = allied_result(records, plan)
                allied_digests(records, result["tick"])
                allied_seats(records, plan, result)
                if result["status"] == "unresolved":
                    meta["allies"].update(result)
                    raise ValueError(f"第 {limit} 刻仍未决，两条入口均已核对。")
            stage.update(read_report(prefix.with_suffix(".xml"), names, mode))
            if rc:
                raise ValueError(f"Unity 退出码 {rc}，详见 {prefix}.runner.log")
            if args.profile == DEMO:
                production_demo.readback(ROOT, folder, python, deadline)
            if args.profile == "allies":
                meta["allies"].update(result)
            print(f"{name} 通过 {stage['tests']} 项，用时 {stage['seconds']} 秒。", flush=True)
        if args.profile == "probe":
            from ai_probe import compare
            result = compare(folder)
            meta["match_finished"] = {name: result[name]["finished"] for name in ("baseline", "candidate")}
        elif args.profile == "diversity":
            from ai_diversity_report import generate_report
            result = generate_report(folder)
            meta["diversity"] = {
                g["name"]: {
                    "matches": g["matches"],
                    "finished": g["finished"],
                    "unique_trajectories": g["unique_trajectories"],
                    "alpha_wins": g["alpha_wins"],
                    "bravo_wins": g["bravo_wins"],
                }
                for g in result["groups"]
            }
        if args.profile != DEMO and args.profile not in atlas.TESTS:
            meta["passed"] = True
    finally:
        meta["ended"] = stamp()
        save()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("profile", choices=spec_budget.AI)
    parser.add_argument("--test", action="append", help="精确用例名，省略 RtsDemo.Tests. 前缀，可重复")
    parser.add_argument("--play", action="store_true", help="只运行指定的 PlayMode 用例")
    parser.add_argument("--scale", type=int, choices=tuple(ALLIED_MAPS), help="多人复盘必填，每队的 Atlas 席位数")
    parser.add_argument("--out", type=Path, help="新建报告目录，拒绝覆盖")
    parser.add_argument("--editor", default=os.getenv("UNITY_EDITOR_PATH"))
    parser.add_argument("--dry-run", action="store_true")
    parser.add_argument("--film-digests", action="store_true", help="仅限 allies 采集两版影片的普通对局逐刻摘要")
    parser.add_argument("--case", choices=["basin", "straits", "cliffs", "setons", "fjord"])
    parser.add_argument("--seed", type=int)
    parser.add_argument("--ticks", type=int)
    parser.add_argument("--baseline", help="默认 Reinforcements，供历史对照")
    parser.add_argument("--candidate", help="默认使用当前普通入口")
    try:
        run(parser.parse_args())
    except (OSError, ValueError, KeyError, ET.ParseError, subprocess.SubprocessError) as exc:
        sys.exit(f"验证未完成。{exc}")


if __name__ == "__main__":
    main()
