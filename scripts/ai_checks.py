"""Atlas 开发期间的分层验证。每次运行独立留档，失败或缺项均返回非零。"""
import argparse
from collections import Counter
from datetime import datetime, timezone
import json
import os
from pathlib import Path
import re
import subprocess
import sys
import time
import xml.etree.ElementTree as ET


ROOT = Path(__file__).resolve().parents[1]
QUICK = (
    "AtlasMainForceTests.APatrolFromAWorkingBaseSupportsTheFirstPairBeyondTheExit",
    "AtlasMainForceTests.AStationaryCoreUnderObservationCanBeEngagedOutsideItsCell",
    "AtlasMainForceTests.ANewlyBlockedRallyPostIsReplacedBeforeThePairAdvances",
    "AtlasMainForceTests.ReservesTakeTheScoutsForwardPostsWhenDistantSightIsLostBeforeEngagement",
    "AtlasMineDefenseTests.ReserveCoversOnlyWorkingMineWhenThePatrolIsLost(True)",
    "AtlasMineDefenseTests.ReserveCoversOnlyWorkingMineWhenThePatrolIsLost(False)",
    "AtlasManeuverTests.AColumnBlockedAtDepartureRegroupsAfterSustainedOrdersWithoutCoveringOneCell",
    "AtlasManeuverTests.AConfirmedRouteCannotPassThroughANewlySeenBuildingEvenAtItsDestination(True)",
    "AtlasManeuverTests.AConfirmedRouteCannotPassThroughANewlySeenBuildingEvenAtItsDestination(False)",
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
    "AtlasManeuverTests.SecondLossAtTheSamePassLeadsToAReconnoitredCrossingAndDamageFromTheOtherBank",
)


def select(names):
    return "^(?:" + "|".join(re.escape("RtsDemo.Tests." + name) for name in names) + ")$"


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
    if profile == "quick":
        return [("quick", "EditMode", QUICK)]
    if profile == "key":
        return [("early", "EditMode", EARLY), ("maps", "EditMode", MAPS)]
    if profile == "probe":
        return [("probe", "EditMode", ("AtlasMatchProbe.CompareOrdinaryMatch",))]
    return [(mode, mode, ()) for mode in ("EditMode", "PlayMode") if profile in ("full", mode)]


def command(mode, names, prefix, editor):
    cmd = ["unity", "test", str(ROOT), "--mode", mode, "--non-interactive",
           "--report-format", "nunit", "--output", str(prefix.with_suffix(".xml")),
           "--timeout", "5400" if not names else "1800", "--format", "json"]
    if editor:
        cmd.extend(["--editor-path", editor])
    if names:
        cmd.extend(["--filter", select(names)])
    cmd.extend(["--", "-logFile", str(prefix.with_suffix(".log"))])
    if mode == "PlayMode":
        cmd.extend(["-rts03aConfig", str(ROOT / "docs/ai/03a/diagnostic.json"),
                    "-rts03aOutput", str(prefix.parent / "orders")])
    return cmd


def environment(profile, mode, folder):
    env = os.environ.copy()
    for key in ("RTS_C0_MATCH", "RTS_B1_MATCH", "RTS_ATLAS_REPLAY_DIR", "RTS_ATLAS_106_CAPTURE",
                "RTS_ATLAS_PROBE"):
        env.pop(key, None)
    if mode == "PlayMode":
        env.update(RTS_C0_MATCH="1", RTS_B1_MATCH="1", RTS_ATLAS_106_CAPTURE=str(folder / "screens"))
    elif profile in ("full", "EditMode"):
        env["RTS_ATLAS_REPLAY_DIR"] = str(folder / "records")
    elif profile == "probe":
        env["RTS_ATLAS_PROBE"] = str(folder)
    return env


def git(*args):
    return subprocess.check_output(["git", *args], cwd=ROOT, encoding="utf-8").strip()


def stamp():
    return datetime.now(timezone.utc).isoformat(timespec="seconds")


def checkpoint():
    if log := os.getenv("RTS_AI_TRIAL_LOG"):
        from ai_trial import show
        try:
            show(Path(log))
        except (ValueError, KeyError, OSError) as exc:
            print(f"无法读取计时记录，测试照常进行。{exc}", file=sys.stderr)


def run(args):
    folder = (args.out or ROOT / "Builds" / "AI-checks" /
              (datetime.now().strftime("%Y%m%d-%H%M%S-%f") + "-" + args.profile)).resolve()
    jobs = stages(args.profile)
    if args.profile != "probe" and any(getattr(args, key) is not None for key in
                                       ("case", "seed", "ticks", "baseline", "candidate")):
        raise ValueError("地图、种子、时限和策略仅用于 probe，不能改写固定回归配置")
    if args.profile == "probe":
        args.case = args.case or "basin"
        args.seed = 42 if args.seed is None else args.seed
        args.ticks = 36000 if args.ticks is None else args.ticks
        args.baseline = args.baseline or "Reinforcements"
        args.candidate = args.candidate or "Default"
        if not (0 < args.ticks <= 36000 and 0 <= args.seed <= 4294967295):
            raise ValueError("请使用 1～36000 刻和有效的无符号 32 位种子。")
    if args.dry_run:
        for name, mode, names in jobs:
            print(*command(mode, names, folder / name, args.editor))
        return
    if (ROOT / "Temp/UnityLockfile").exists():
        raise ValueError("工程已被 Unity 占用，请在空闲的工作树运行。")
    meta = dict(started=stamp(), profile=args.profile, commit=git("rev-parse", "HEAD"),
                changes=git("status", "--porcelain"), stages=[], passed=False)
    folder.mkdir(parents=True, exist_ok=False)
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
            checkpoint()
            prefix = folder / name
            cmd = command(mode, names, prefix, args.editor)
            stage = dict(name=name, started=stamp(), command=cmd)
            meta["stages"].append(stage)
            save()
            print("开始", name, flush=True)
            then = time.monotonic()
            with prefix.with_suffix(".runner.log").open("wb") as log:
                rc = subprocess.run(cmd, cwd=ROOT, env=environment(args.profile, mode, folder),
                                    stdout=log, stderr=subprocess.STDOUT).returncode
            stage.update(exit=rc, seconds=round(time.monotonic() - then, 2))
            stage.update(read_report(prefix.with_suffix(".xml"), names, mode))
            if rc:
                raise ValueError(f"Unity 退出码 {rc}，详见 {prefix}.runner.log")
            print(f"{name} 通过 {stage['tests']} 项，用时 {stage['seconds']} 秒。", flush=True)
        if args.profile == "probe":
            from ai_probe import compare
            result = compare(folder)
            meta["match_finished"] = {name: result[name]["finished"] for name in ("baseline", "candidate")}
        meta["passed"] = True
    finally:
        meta["ended"] = stamp()
        save()
        checkpoint()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("profile", choices=["quick", "key", "full", "EditMode", "PlayMode", "probe"])
    parser.add_argument("--out", type=Path, help="新建报告目录，拒绝覆盖")
    parser.add_argument("--editor", default=os.getenv("UNITY_EDITOR_PATH"))
    parser.add_argument("--dry-run", action="store_true")
    parser.add_argument("--case", choices=["basin", "straits", "cliffs", "setons", "fjord"])
    parser.add_argument("--seed", type=int)
    parser.add_argument("--ticks", type=int)
    parser.add_argument("--baseline", help="默认 Reinforcements，供历史对照")
    parser.add_argument("--candidate", help="默认使用当前普通入口")
    try:
        run(parser.parse_args())
    except (OSError, ValueError, KeyError, ET.ParseError, subprocess.CalledProcessError) as exc:
        sys.exit(f"验证未完成。{exc}")


if __name__ == "__main__":
    main()
