"""Collect #27 regression and measurement evidence without launching Unity."""
import argparse
from collections import Counter
import json
import xml.etree.ElementTree as ET
from pathlib import Path

import benchmark

REPLAY = (
    "ControlledOrderDivergenceReportsFirstTickAndCategory",
    "SpectatorAndBatchReplayThroughAssassinationAcrossSpeedsAndWorkerCounts",
    "MixedArmiesReplayTickForTickAcrossAllocationOrders",
    "CaptureOnlyWithinWindowPreservesEveryTick",
)


# Named rule checks prevent a green, internally consistent filtered export from
# certifying unrelated regressions. Keep these aligned with the #17 boundaries.
REQUIRED = {
    "EditMode": {
        "StreamingEconomyTests": ("DepositsCreditOnlyStableClaimantAndClampStorage",
                                  "ReclaimDepletesWreckOnceAndFundsWorkInSameTick",
                                  "PaidProductionWaitsForClearExitWithoutChargingAgain"),
        "EnergyStallTests": ("MassThrottleIsSharedAndReducesOnlyProgressLinkedEnergy",
                             "StorageRefillsWithoutPartialRestartAndRecoveryResumesTogether"),
        "AssassinationMatchTests": ("CoincidentFinalHitsUseShotIdWithExplicitTeamAssignments",
                                    "LastMotherMassEliminatesOnlyItsSeatAndDestroysVisualLayers"),
        "AmalgamSimulationTests": ("CystRoutingAndAssassinationReleasesDepositInTheDeathTick",),
        "AtlasRosterAndUniversalFactoryTests": ("RetoolBottleneckRemainingCostMatchesExactPrdNumbersToCompletion",),
        "LatticeNetworkEconomyTests": ("OnlyPrimeLossEliminatesItsSeatInTwoVersusTwo",
                                       "SharedPoolAndAssignedEngineerAreAttenuatedOnceAndBothOutputsPayFullCost"),
        "MatchEntryParityTests": ("BothEntriesHarvestExpandAndResolveTheSameAssassination",),
    },
    "PlayMode": {
        "PlayMode.BenchmarkLayoutTests": ("LayoutAt2560By1440", "LayoutAt2560By1600"),
        "PlayMode.SpectatorHudPlayModeTests": ("BatchMatchesLiveSpectatorAssassination",
                                               "DiagnosticsAreOptInAndHiddenFromTeamObservers"),
    },
}


def regression(edit, play, revision):
    checks = dict(revision=revision, functional=True, determinism=False, missing=[])
    for mode, path in (("EditMode", edit), ("PlayMode", play)):
        root = ET.parse(path).getroot()
        cases = root.findall(".//test-case")
        passed = [c for c in cases if c.get("result") == "Passed"]
        suite = root.find("test-suite")
        platform = suite.find("properties/property[@name='platform']").get("value")
        complete = (platform == mode and root.get("result") == "Passed"
                    and int(suite.get("testcasecount")) == int(root.get("total"))
                    == len(cases) == len(passed) > 0)
        checks[mode] = f"{len(passed)}/{suite.get('testcasecount')} {path}"
        present = {(c.get("classname"), c.get("methodname")) for c in passed}
        missing = [f"{suite_name}.{method}" for suite_name, methods in REQUIRED[mode].items()
                   for method in methods if ("RtsDemo.Tests." + suite_name, method) not in present]
        checks["missing"].extend(missing)
        checks["functional"] &= complete and not missing
        if mode == "EditMode":
            checks["determinism"] = complete and set(REPLAY) <= {c.get("methodname") for c in passed}
    return checks


def attribution(report):
    for stage in report["Stages"]:
        unit = stage["Unit"]
        samples = report[unit + "Samples"]
        slow = max(samples, key=lambda s: s["DurationMs"])
        by_id = {s[unit]: s["Ms"] for s in stage["Samples"]}
        if (len(stage['Samples']) != len(by_id) or len(by_id) != len(samples)
                or by_id.keys() != {s[unit] for s in samples}):
            raise ValueError("Incomplete stage series: " + stage["Name"])
        peak = max(by_id, key=by_id.get)
        yield dict(stage=stage["Name"], unit=unit, count=len(samples),
                   meanMs=sum(by_id.values()) / len(samples),
                   slowest=slow[unit], durationMs=slow["DurationMs"], atSlowestMs=by_id[slow[unit]],
                   peak=peak, peakMs=by_id[peak])


def coverage(results, revision):
    counts = Counter()
    for case in benchmark.plan("full"):
        result = results.get(case.key, {})
        status = result.get("status", "Missing")
        if result.get("revision", revision) != revision:
            status = "OtherRevision"
        counts[status] += 1
    return counts


def long_frames(report):
    slow = {s["Frame"]: s["DurationMs"] for s in report["FrameSamples"] if s["DurationMs"] > 33.33}
    ticks = [s for s in report["TickSamples"] if s["Frame"] in slow]
    counts = Counter(s["Frame"] for s in ticks)
    return dict(count=len(slow), ticks=Counter(counts[f] for f in slow),
                tickMs=sum(t["DurationMs"] for t in ticks), frameMs=sum(slow.values()))


def describe(path):
    r = json.loads(path.read_text(encoding="utf-8-sig"))
    data = {k: r.get(k) for k in (
        "Revision BuildGuid RunId Scenario Level Seed TargetHeight TargetSpeed DiagnosticsEnabled "
        "PanelEnabled WindowMode Valid Status PerformanceStatus FailureReasons UnavailableMetrics").split()}
    if not r["Valid"] or r["ExitCode"] not in (0, 1):
        return data
    data.update({k: r[k] for k in (
        "ActualWidth ActualHeight WindowStartTick WindowEndTick MinLiveMobileUnits AvgLiveMobileUnits "
        "MaxLiveMobileUnits PeakInFlightProjectiles MaxStructures MaxWreckage TwoSidedCombatSustained "
        "WallElapsedSeconds TargetAttainmentPercent Frames Ticks").split()})
    data["over33_33ms"] = long_frames(r)
    if r["DiagnosticsEnabled"]:
        data["stages"] = list(attribution(r))
        data["accounting"] = r["StageAccounting"]
        data["resources"] = {k: v for k, v in (r.get("Resources") or {}).items() if not isinstance(v, list)}
    return data


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("--out", type=Path, required=True)
    p.add_argument("--edit", type=Path)
    p.add_argument("--play", type=Path)
    p.add_argument("--revision")
    p.add_argument("--matrix", type=Path)
    p.add_argument("--diagnostic", nargs="+", type=Path, default=[], help="Additional raw player reports")
    args = p.parse_args()
    args.out.mkdir(parents=True, exist_ok=True)
    if args.edit or args.play:
        if not all((args.edit, args.play, args.revision)):
            p.error("Supply both NUnit reports and the full tested revision")
        checks = regression(args.edit, args.play, args.revision)
        (args.out / "checks.json").write_text(json.dumps(checks, indent=2), encoding="utf-8")
        print(checks)
    evidence = {}
    paths = args.diagnostic
    if args.matrix:
        if not args.revision:
            p.error("Supply the full tested revision")
        results = json.loads((args.matrix / "results.json").read_text(encoding="utf-8"))
        evidence["coverage"] = coverage(results, args.revision)
        evidence["revision"] = args.revision
        print(evidence["coverage"])
        for case in benchmark.plan("full"):
            if case.mode != "Timing" or case.scenario == "Normal4v4":
                paths.extend(sorted((args.matrix / case.key).glob("*/report.json")))
    evidence["runs"] = {str(path): describe(path) for path in paths}
    (args.out / "evidence.json").write_text(json.dumps(evidence, indent=2), encoding="utf-8")


if __name__ == "__main__":
    main()
