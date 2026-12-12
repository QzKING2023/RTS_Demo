"""Serial Windows benchmark runner and evidence comparison for #17."""
import argparse
import csv
import json
import math
import os
import subprocess
from collections import defaultdict
from dataclasses import dataclass
from pathlib import Path
from statistics import median

ROOT = Path(__file__).resolve().parents[1]
PLAYER = ROOT / "Builds/Windows/RTS_Demo.exe"
EDITOR = os.getenv("UNITY_EDITOR_PATH", r"D:\Unity\Engine\6000.7.0f1\Editor\Unity.exe")


def change(value, baseline, higher):
    if baseline is None:
        return "NoBaseline", ""
    if baseline == 0:
        return "Absolute", value
    percent = round((value - baseline) * 100 / abs(baseline), 9)
    gain = percent if higher else -percent
    return ("Significant" if gain >= 10 else "Improved" if gain >= 5 else
            "Blocked" if gain < -10 else "Warning" if gain <= -5 else "Noise"), percent


SCALES = (3600, 6000, 10000)


@dataclass(frozen=True)
class Case:
    scenario: str
    seed: int = 42
    height: int = 1600
    target: int = 3000
    speed: int = 0  # zero selects the original 1x wall clock
    view: str = "Sweep"
    mode: str = "Timing"
    duration: int = 60

    @property
    def key(self):
        if self.scenario == "Batch":
            return f"Batch-{self.seed}"
        window = f"{self.speed}x" if self.speed else f"{self.duration}s"
        return f"{self.scenario}-{self.seed}-{self.height}-{self.target}-{window}-{self.view}-{self.mode}"

    @property
    def spawn(self):
        if self.scenario == "Normal4v4":
            return 0
        if self.scenario == "Combat":
            return {3600: 4800, 6000: 7200, 10000: 11500}[self.target]
        return self.target

    def args(self):
        h = str(self.height)
        args = (["-screen-fullscreen", "1"] if h == "1600" else
                ["-popupwindow", "-screen-fullscreen", "0"])
        args += ["-screen-width", "2560", "-screen-height", h, "-benchmark4v4",
                 "-width", "2560", "-height", h, "-scenario", self.scenario,
                 "-seed", str(self.seed), "-targetUnits", str(self.target), "-view", self.view]
        if self.spawn:
            args += ["-spawnUnits", str(self.spawn)]
        args += ["-speed", str(self.speed)] if self.speed else ["-duration", str(self.duration)]
        if self.mode != "Timing":
            args.append("-diagnostics")
        if self.mode == "Panel":
            args.append("-panel")
        return args


def plan(level):
    if level == "smoke":
        yield Case("Normal4v4", duration=5)
        for mode in ("Timing", "Diagnostics", "Panel"):
            yield Case("Static", target=3600, mode=mode, duration=5)
        return
    for seed in (42, 123, 2026):
        for h in (1600, 1440):
            yield Case("Normal4v4", seed, h)
        for h in (1600, 1440):
            for size in SCALES:
                yield Case("Static", seed, h, size)
            for size in SCALES:
                for speed in (1, 2, 4):
                    yield Case("Static", seed, h, size, speed)
            for mode in ("Diagnostics", "Panel"):
                yield Case("Static", seed, h, 3600, mode=mode)
            for size in SCALES:
                for scene in ("March", "Ramp", "Dense", "Mixed", "Combat", "Wreckage", "Lattice"):
                    yield Case(scene, seed, h, size)
                for view in ("Full", "Close"):
                    yield Case("Mixed", seed, h, size, view=view)
                for speed in (1, 2, 4):
                    yield Case("Combat", seed, h, size, speed)
            yield Case("Combat", seed, h, 3600, mode="Diagnostics")
        yield Case("Batch", seed, 0, 0)


def performance_misses(case, values):
    failed = []
    if case.scenario == "Normal4v4" and not case.speed:
        if values.get("FrameP95", 0) > 33.3:
            failed.append("P95 >33.3")
        if values["Budget"] < 95:
            failed.append("budget <95%")
        if values["Drift"] > 1.5:
            failed.append("absolute drift >1.5s")
    elif case.scenario != "Batch":
        if case.speed <= 1 and case.target in SCALES:
            limit = {3600: 8.33, 6000: 16.67, 10000: 33.33}[case.target]
            if values["FrameP95"] > limit:
                failed.append(f"P95 >{limit}")
            if case.target == 3600 and values["FrameP99"] > 16.67:
                failed.append("P99 >16.67")
        elif (case.target, case.speed) in ((3600, 4), (6000, 2)):
            if values["FrameP95"] > 33.33:
                failed.append("P95 >33.33")
            if values["Attainment"] < 97.5:
                failed.append("attainment <97.5%")
    return failed


def misses(case, values):
    failed = performance_misses(case, values)
    if case.mode != "Timing" and values.get("MaxTickAllocation", 0) > 0:
        failed.append("nonzero Tick allocations")
    return failed


def aggregate(case, samples, count):
    if any(s["status"] == "Invalid" for s in samples):
        return dict(status="Invalid")
    if len(samples) != count or any(s["status"] == "Missing" for s in samples):
        return dict(status="Missing")
    first = samples[0]
    if any(s["status"] != "Valid" or
           any(s[k] != first[k] for k in ("revision", "build", "host")) or
           s["values"].keys() != first["values"].keys() for s in samples):
        return dict(status="Incomparable")
    values = {k: median(s["values"][k] for s in samples) for k in first["values"]}
    reasons = misses(case, values)
    target = ((case.scenario == "Normal4v4" and not case.speed) or
              (case.speed <= 1 and case.target in SCALES) or
              (case.target, case.speed) in ((3600, 4), (6000, 2)))
    performance = "Observed" if not target else "MissedTarget" if performance_misses(case, values) else "Passed"
    status = "MissedTarget" if reasons else performance
    allocation = "Off"
    if case.mode != "Timing":
        if "MaxTickAllocation" not in values:
            allocation = "Unavailable"
            if not reasons:
                status = "Unavailable"
            reasons.append("Tick allocation counter unavailable")
        else:
            allocation = "MissedTarget" if values["MaxTickAllocation"] > 0 else "Passed"
    return dict(status=status, performance=performance, allocation=allocation, values=values,
                reason=", ".join(reasons), host=first["host"], revision=first["revision"],
                build=first["build"])


def batch_metrics(case, report, code, meta):
    games = report["Records"]
    if code or len(games) != 3 or [g["LaunchSeed"] for g in games] != list(range(case.seed, case.seed + 3)):
        raise ValueError("Incomplete batch")
    resources = [g["Resources"] for g in games]
    seconds = sum(r["WallSeconds"] for r in resources)
    values = dict(GamesPerMinute=180 / seconds,
                  TicksPerSecond=sum(g["DurationTicks"] for g in games) / seconds,
                  HeapGrowth=resources[-1]["AfterRelease"]["ManagedHeapBytes"] -
                             resources[0]["BeforeLaunch"]["ManagedHeapBytes"])
    return dict(status="Valid", values=values, **meta)


def read(case, directory, code, meta=None):
    path = directory / "report.json"
    if not path.is_file():
        return dict(status="Missing", reason=f"no output, exit {code}")
    try:
        r = json.loads(path.read_text(encoding="utf-8-sig"))
        if case.scenario == "Batch":
            return batch_metrics(case, r, code, meta)
        if code != r["ExitCode"] or not r["Valid"] or code not in (0, 1):
            raise ValueError(f'exit {code}: {r.get("Status")} {r.get("FailureReasons")}')
        expected = dict(SchemaVersion=1, Seed=case.seed, Scenario=case.scenario, Map="TwinStraits",
                        ActualWidth=2560, ActualHeight=case.height, SpawnUnits=case.spawn,
                        TargetUnits=case.target, TargetSpeed=case.speed or 1, View=case.view,
                        WindowMode="EqualWork" if case.speed else "WallClock",
                        RequestedSeconds=60 / case.speed if case.speed else case.duration,
                        DiagnosticsEnabled=case.mode != "Timing", WarmupSeconds=10, PanelEnabled=case.mode == "Panel",
                        VSync=0, TargetFrameRate=-1)
        for key, wanted in expected.items():
            if r.get(key, False if key == "PanelEnabled" else None) != wanted:
                return dict(status="Incomparable", reason=f"{key} was {r[key]}, expected {wanted}")
        n = r["TickCount"]
        if (not n or n != len(r["TickSamples"]) or r["MinLiveMobileUnits"] < case.target
                or r["Frames"]["Count"] != len(r["FrameSamples"]) or not r["FrameSamples"]
                or (n != 1800 if case.speed else r["WallElapsedSeconds"] < case.duration)):
            raise ValueError("Insufficient load or samples")
        shots = ["Closeup", "Fullmap"]
        if case.scenario == "Normal4v4":
            shots.append("Victory")
            if r["MobileFactionMaskAtEntry"] != 7 or r["LiveSeatsAtEntry"] != 8:
                raise ValueError("Incomplete 4v4 roster")
            if not r["TwoSidedCombatSustained"] or r["PeakInFlightProjectiles"] <= 0:
                raise ValueError("Missing combat")
        for shot in shots:
            if not (directory / Path(r[shot + "Screenshot"]).name).is_file():
                raise ValueError("Missing screenshot " + shot)
        values = dict(Min=r["MinLiveMobileUnits"], Avg=r["AvgLiveMobileUnits"], Max=r["MaxLiveMobileUnits"],
                      Projectiles=r["PeakInFlightProjectiles"], FPS=r["Fps"], Budget=r["Frames"]["PercentWithinBudget"],
                      Drift=abs(r["ClockDriftSeconds"]), Attainment=r["TargetAttainmentPercent"],
                      WallSeconds=r["WallElapsedSeconds"], TicksPerSecond=r["TicksPerSecond"],
                      Speed=r["SimulationSpeed"], MsPer1000=r["MsPerThousandMobileUnits"])
        for name in ("Frame", "Tick"):
            for stat in ("Mean", "P50", "P95", "P99", "Max"):
                values[name + stat] = r[name + "s"][stat + "Ms"]
        if case.mode != "Timing":
            res = r["Resources"]
            if res["ZeroAllocationStatus"] not in ("Passed", "MissedTarget"):
                unit = "unavailable"
            else:
                unit = "Bytes" if res["MaxTickMainThreadBytes"] >= 0 else "Events"
                values["MaxTickAllocation"] = max(res["Tick" + ("Bytes" if unit == "Bytes" else "AllocationEvents")])
            for key, value in res["Peak"].items():
                if value >= 0:
                    values[key] = value
            for stage in r["Stages"]:
                if stage["Timing"] and stage["Timing"]["Count"]:
                    values[stage["Name"] + "MeanMs"] = stage["Timing"]["MeanMs"]
        else:
            unit = "off"
        if not all(map(math.isfinite, values.values())):
            raise ValueError("Non-finite value")
        host = [r[k] for k in ("ProcessorType", "GraphicsDeviceName", "GraphicsDeviceVersion",
                               "SystemMemorySize", "OperatingSystem", "UnityVersion",
                               "SeatFactions", "DomainWeights")]
        host += [unit, r["WindowStartTick"] if case.speed else None]
        return dict(status="Valid", values=values, revision=r["Revision"], build=r["BuildGuid"],
                    host=host, reason=", ".join(r["FailureReasons"]))
    except (ValueError, OSError, TypeError, KeyError, ArithmeticError) as error:
        return dict(status="Invalid", reason=str(error))


HIGHER = {"FPS", "Budget", "Attainment", "TicksPerSecond", "Speed", "GamesPerMinute"}
CONTEXT = {"Min", "Avg", "Max", "Projectiles", "Drift", "WallSeconds"}


def overhead(result, timing, metric):
    before = timing.get("values", {}).get(metric)
    if not before or result["host"][:-2] != timing["host"][:-2]:
        return ""
    if any(result[k] != timing[k] for k in ("revision", "build")):
        return ""
    return change(result["values"][metric], before, False)[1]


def comparable_host(before, now, metric):
    if metric != "MaxTickAllocation" and isinstance(before, list) and isinstance(now, list) and len(before) == 10:
        # Counter units affect allocation comparability alone.
        return before[:-2] + before[-1:] == now[:-2] + now[-1:]
    return before == now


def summary(out, level, data, baseline, checks):
    count = 3 if level == "full" else 1
    gates = []
    valid = [(c, s) for c, group in data.items() for s in group if s["status"] == "Valid"]
    revisions = {s["revision"] for _, s in valid}
    if len(revisions) != 1 or revisions.intersection({"", None, "Unknown"}):
        gates.append("Missing or mixed revisions")
    for batch in (False, True):
        builds = {s["build"] for c, s in valid if (c.scenario == "Batch") == batch}
        if len(builds) > 1 or builds.intersection({"", None, "Unknown"}):
            gates.append("Mixed or missing " + ("editor" if batch else "player") + " builds")
    if checks is not None and revisions != {checks.get("revision")}:
        gates.append("Checks revision mismatch")
    provenance = list(gates)
    if checks is not None or level == "full":
        for name in ("functional", "determinism"):
            value = (checks or {}).get(name)
            if value is not True:
                gates.append(f"{name}={value}")
    rows, lines = [], []
    ladders = defaultdict(dict)
    results = {}
    for case in plan(level):
        samples = data.get(case, [])
        result = aggregate(case, samples, count)
        results[case.key] = result
        status = result["status"]
        values = result.get("values", {})
        details = [result.get("reason", "")]
        links = []
        for i, sample in enumerate(samples, 1):
            links.append(f"[{i}]({case.key}/{i}/report.json)")
            if sample["status"] != "Valid" or sample.get("reason"):
                details.append(f'{i} {sample["status"]} {sample.get("reason", "")}')
        if case.mode != "Timing" and values:
            details.append(f'performance={result["performance"]} allocation={result["allocation"]}')
        if not values or (case.scenario == "Normal4v4" and
                          (status != "Passed" or any(s.get("reason") for s in samples))):
            gates.append(case.key)
        if values:
            details.append(f'{result["revision"][:12]} {result["build"]}')
        if case.target in SCALES and case.speed <= 1 and case.mode == "Timing":
            ladders[case.key.replace(f"-{case.target}-", "-N-")][case.target] = status
        old = baseline.get(case.key, {})
        for metric in dict.fromkeys([*values, *old.get("values", {})]) or [""]:
            value = values.get(metric, "")
            before = old.get("values", {}).get(metric)
            delta = ""
            if not values:
                label = status
            elif metric == "MaxTickAllocation" and "Unavailable" in (old.get("allocation"), result["allocation"]):
                label = "Unavailable"
            elif metric not in values:
                label = "Missing"
            elif not baseline:
                label = "NoBaseline"
            elif not old or old["status"] == "Missing":
                label = "Missing"
            elif old["status"] in ("Invalid", "Incomparable"):
                label = old["status"]
            elif before is None or not comparable_host(old.get("host"), result["host"], metric):
                label = "Incomparable"
            elif metric in CONTEXT and not (metric == "WallSeconds" and case.speed):
                label = "Context"
            else:
                label, delta = change(value, before, metric in HIGHER)
            if values and label in ("Blocked", "Warning", "Incomparable", "Missing", "Invalid", "Unavailable"):
                details.append(f"{metric} {label}")
                if label not in ("Warning", "Unavailable"):
                    gates.append(case.key)
            timing = results.get(case.key.rsplit("-", 1)[0] + "-Timing", {}) if case.mode != "Timing" else {}
            rows.append([case.key, status, metric, value, before, delta, label,
                         result.get("revision"), result.get("build"), result.get("host"),
                         old.get("revision"), " ".join(links), result.get("reason"),
                         overhead(result, timing, metric) if metric in values else ""])
        def fmt(key):
            return f"{values[key]:.3f}" if key in values else "-"
        lines.append(f"|{case.key}|{status}|{' '.join(links)}|{fmt('Min')} / {fmt('Avg')} / {fmt('Max')}|"
                     f"{fmt('FrameP95')} / {fmt('FrameP99')}|{fmt('Attainment')}|{' '.join(details)}|")
    title = "Smoke only – cannot establish acceptance" if level == "smoke" else "Full matrix"
    md = [f"# {title}", "", "Blocked: " + str(len(set(gates))) + " gates or cases" if gates else
          "Complete. Review missed targets separately.", " ".join(f"{k}={v}" for k, v in (checks or {}).items()) or "Checks not supplied",
          *provenance, "Comparison supplied" if baseline else "NoBaseline – first run",
          "[Metric comparison](comparison.csv) · [Machine-readable medians](results.json)", "",
          "## Largest passed / first missed (measured 1× only)", ""]
    for name, states in ladders.items():
        passed = max((n for n, s in states.items() if s == "Passed"), default="-")
        missed = min((n for n, s in states.items() if s == "MissedTarget"), default="-")
        md.append(f"- {name} {passed} / {missed}")
    md += ["", "10,000 is a challenge. Batch has no rendering. Missing groups establish no limit.", "",
           "|Case|Result|Raw|Live min / avg / max|Frame P95 / P99 ms|Speed %|Notes|",
           "|---|---|---|---|---|---|---|", *lines]
    with (out / "comparison.csv").open("w", newline="", encoding="utf-8") as stream:
        writer = csv.writer(stream)
        writer.writerow("case status metric median baseline deltaPctOrAbsolute change revision build environment previousRevision evidence reason vsTimingPct".split())
        writer.writerows(rows)
    (out / "summary.md").write_text("\n".join(md), encoding="utf-8")
    (out / "results.json").write_text(json.dumps(results, indent=2), encoding="utf-8")
    return bool(gates)



def resume(case, directory):
    done = directory / "run.json"
    if done.exists():
        run = json.loads(done.read_text(encoding="utf-8"))
        return read(case, directory, run["exit"], run["meta"])


def launch(case, directory, revision):
    directory.mkdir(parents=True, exist_ok=True)
    report = directory / "report.json"
    if report.exists():
        raise RuntimeError(f"Unconfirmed run, preserve and move before repeating: {directory}")
    meta = {}
    if case.scenario == "Batch":
        spec = directory / "spec.json"
        spec.write_text(json.dumps(dict(SeatsPerTeam=1, BaseSeed=case.seed, MatchCount=3,
                                  Seats=[dict(SeatIndex=4 * i, TeamIndex=i, Faction=i) for i in range(2)])))
        command = [EDITOR, "-batchmode", "-projectPath", ROOT, "-executeMethod",
                   "RtsDemo.Editor.BatchMatchCli.Run", "-batchSpec", spec, "-batchOutput", report]
        meta = dict(revision=revision, build=EDITOR, host=[os.getenv("PROCESSOR_IDENTIFIER"), EDITOR])
    else:
        command = [PLAYER, *case.args(), "-report", report, "-screenshotDir", directory]
    command += ["-logFile", directory / "player.log"]
    try:
        code = subprocess.run(command, cwd=ROOT, timeout=2700).returncode
    except subprocess.TimeoutExpired:
        code = -1
    run = dict(command=list(map(str, command)), exit=code, meta=meta)
    (directory / "run.json").write_text(json.dumps(run, indent=2), encoding="utf-8")
    return read(case, directory, code, meta)


def main():
    import re
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("level", choices=["smoke", "full"])
    parser.add_argument("--out", type=Path)
    parser.add_argument("--baseline", type=Path)
    parser.add_argument("--checks", type=Path)
    parser.add_argument("--limit", type=int)
    parser.add_argument("--filter", default=".")
    parser.add_argument("--reuse", action="store_true")
    parser.add_argument("--report-only", action="store_true")
    parser.add_argument("--list", action="store_true")
    args = parser.parse_args()
    cases = list(plan(args.level))
    count = 3 if args.level == "full" else 1
    selected = [c for c in cases if re.search(args.filter, c.key)]
    if args.list:
        print(*(c.key for c in selected), sep="\n")
        print(len(selected), "groups,", count * len(selected), "launches")
        return 0
    out = (args.out or ROOT / "Builds/matrix" / args.level).resolve()
    out.mkdir(parents=True, exist_ok=True)
    baseline = json.loads(args.baseline.read_text(encoding="utf-8-sig")) if args.baseline else {}
    if args.baseline and not baseline:
        parser.error("Empty baseline")
    checks = json.loads(args.checks.read_text(encoding="utf-8-sig")) if args.checks else None
    data = defaultdict(list)
    for case in cases:
        for i in range(1, count + 1):
            sample = resume(case, out / case.key / str(i))
            if sample is not None:
                if i != len(data[case]) + 1:
                    parser.error(f"Gap in {case.key} before sample {i}")
                data[case].append(sample)
    if not args.report_only:
        if not args.reuse and not data:
            subprocess.run(["powershell", "-NoProfile", "-ExecutionPolicy", "Bypass", "-File",
                            ROOT / "scripts/build-windows.ps1"], cwd=ROOT, check=True)
        revision = (PLAYER.parent / "RTS_Demo_Data/revision.txt").read_text().strip()
        if any(s.get("revision", revision) != revision for group in data.values() for s in group):
            parser.error("Use a fresh output folder for this player revision")
        done = 0
        for case in selected:
            if case.scenario == "Batch" and len(data[case]) < count and (args.limit is None or done < args.limit):
                head = subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=ROOT, text=True).strip()
                if head != revision:
                    parser.error("Editor HEAD does not match the player revision")
            while len(data[case]) < count and (args.limit is None or done < args.limit):
                i = len(data[case]) + 1
                print(case.key, i, flush=True)
                sample = launch(case, out / case.key / str(i), revision)
                data[case].append(sample)
                print(sample["status"], sample.get("reason", ""), flush=True)
                done += 1
                summary(out, args.level, data, baseline, checks)
    blocked = summary(out, args.level, data, baseline, checks)
    print(out / "summary.md")
    return int(blocked)


if __name__ == "__main__":
    raise SystemExit(main())
