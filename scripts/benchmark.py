"""Serial Windows benchmark runner and evidence comparison for #17."""
import argparse
import csv
import json
import math
import os
import subprocess
import time
from collections import defaultdict
from dataclasses import dataclass, replace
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
    def fixed_opening(self):
        return self.scenario in ("Normal4v4", "Scale4v4")

    @property
    def load_source(self):
        return {"Normal4v4": "OrdinaryOpening", "Scale4v4": "ScaleOpening",
                "Growth": "ParameterizedOpening", "Batch": None}.get(self.scenario, "Direct")

    @property
    def spawn(self):
        if self.fixed_opening:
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


MINUTES = {"smoke": 3, "regression": 12, "milestone": 30, "targeted": 15, "closeout": 10}


def profile_cases(profile):
    def direct(scene, n=3600, **options):
        return Case(scene, target=n, duration=30, **options)

    if profile == "smoke":
        return [Case("Normal4v4", duration=5), Case("Combat", target=3600, duration=10),
                Case("Static", target=3600, duration=5, mode="Panel")]
    closeout = [direct("Combat", 6000, speed=2), direct("Combat", 10000),
                direct("Ramp", 6000), direct("Dense", 6000), direct("Lattice", mode="Diagnostics")]
    if profile == "closeout":
        return closeout
    core = [Case("Normal4v4"), direct("Combat"), direct("March", 6000),
            direct("Combat", speed=4), direct("Lattice"), direct("Static", 10000)]
    if profile == "regression":
        return core
    if profile not in ("milestone", "targeted"):
        raise ValueError(profile)
    return core + [Case("Normal4v4", height=1440), *closeout[2:4], direct("Mixed", 6000),
                   direct("Wreckage", 6000), *closeout[:2], closeout[4], Case("Batch", height=0, target=0)]


def estimate(case):
    if case.scenario == "Batch":
        return 35
    # Player startup, warmup, evidence and (for normal matches) seek and assassination.
    return (60 // case.speed if case.speed else case.duration) + (90 if case.fixed_opening else 20)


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
    if case.fixed_opening and not case.speed:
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
    if any(s["status"] != "Valid" or s.get("loadSource") != first.get("loadSource") or
           any(s[k] != first[k] for k in ("revision", "build", "host")) or
           s["values"].keys() != first["values"].keys() for s in samples):
        return dict(status="Incomparable")
    values = {k: median(s["values"][k] for s in samples) for k in first["values"]}
    reasons = misses(case, values)
    target = ((case.fixed_opening and not case.speed) or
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
    source = first.get("loadSource")
    if source == "Opening":
        status = "Historical"
        reasons.append("Legacy accelerated opening, outside ordinary acceptance")
    return dict(status=status, performance=performance, allocation=allocation, values=values, loadSource=source,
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


def read(case, directory, code, meta=None, *, historical=False):
    path = directory / "report.json"
    if not path.is_file():
        return dict(status="Missing", reason=f"no output, exit {code}")
    try:
        r = json.loads(path.read_text(encoding="utf-8-sig"))
        if case.scenario == "Batch":
            return batch_metrics(case, r, code, meta)
        if code != r["ExitCode"] or not r["Valid"] or code not in (0, 1):
            raise ValueError(f'exit {code}: {r.get("Status")} {r.get("FailureReasons")}')
        schema, source = 2, case.load_source
        if r.get("SchemaVersion") == 1:
            if not case.fixed_opening:
                schema = 1  # Direct and Growth kept their meanings.
            elif historical and case.scenario == "Normal4v4":
                schema, source = 1, "Opening"
        expected = dict(SchemaVersion=schema, LoadSource=source, Seed=case.seed, Scenario=case.scenario, Map="TwinStraits",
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
        if case.fixed_opening:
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
        return dict(status="Valid", values=values, revision=r["Revision"], build=r["BuildGuid"], loadSource=source,
                    host=host, reason=", ".join(r["FailureReasons"]))
    except (ValueError, OSError, TypeError, KeyError, ArithmeticError) as error:
        return dict(status="Invalid", reason=str(error))


HIGHER = {"FPS", "Budget", "Attainment", "TicksPerSecond", "Speed", "GamesPerMinute"}
CONTEXT = {"Min", "Avg", "Max", "Projectiles", "Drift", "WallSeconds"}


def overhead(result, timing, metric):
    before = timing.get("values", {}).get(metric)
    if not before or result.get("loadSource") != timing.get("loadSource") or result["host"][:-2] != timing["host"][:-2]:
        return ""
    if any(result[k] != timing[k] for k in ("revision", "build")):
        return ""
    return change(result["values"][metric], before, False)[1]


def comparable_load(case, before, now):
    # Historical medians omitted the source. Only unchanged scenarios can infer it.
    fallback = None if case.fixed_opening else case.load_source
    return before.get("loadSource", fallback) == now.get("loadSource", fallback) == case.load_source


def comparable_host(before, now, metric):
    if metric != "MaxTickAllocation" and isinstance(before, list) and isinstance(now, list) and len(before) == 10:
        # Counter units affect allocation comparability alone.
        return before[:-2] + before[-1:] == now[:-2] + now[-1:]
    return before == now


def summary(out, level, data, baseline, checks, *, cases=None, notes=()):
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
    if checks is not None or level in ("full", "milestone", "closeout"):
        for name in ("functional", "determinism"):
            value = (checks or {}).get(name)
            if value is not True:
                gates.append(f"{name}={value}")
    rows, lines = [], []
    ladders = defaultdict(dict)
    results = {}
    for case in plan(level) if cases is None else cases:
        samples = data.get(case, [])
        required = 3 if cases is not None and len(samples) > 1 else count
        result = aggregate(case, samples, required)
        results[case.key] = result
        status = result["status"]
        values = result.get("values", {})
        details = [result.get("reason", "")]
        links = []
        for i, sample in enumerate(samples, 1):
            path = sample.get("path", f"{case.key}/{i}/report.json")
            links.append(f"[{i}]({path})")
            if sample["status"] != "Valid" or sample.get("reason"):
                details.append(f'{i} {sample["status"]} {sample.get("reason", "")}')
        if case.mode != "Timing" and values:
            details.append(f'performance={result["performance"]} allocation={result["allocation"]}')
        if not values or (case.fixed_opening and
                          (status != "Passed" or any(s.get("reason") for s in samples))):
            gates.append(case.key)
        if result.get("loadSource"):
            details.append(result["loadSource"])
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
            elif (before is None or not comparable_load(case, old, result) or
                  not comparable_host(old.get("host"), result["host"], metric)):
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
    title = "Smoke only – cannot establish acceptance" if level == "smoke" else (
        "Full matrix" if level == "full" else "V2 " + level)
    md = [f"# {title}", "", "Blocked: " + str(len(set(gates))) + " gates or cases" if gates else
          "Complete. Review missed targets separately.", " ".join(f"{k}={v}" for k, v in (checks or {}).items()) or "Checks not supplied",
          *notes, *provenance, "Comparison supplied" if baseline else "NoBaseline – first run",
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



def resume(case, directory, *, historical=False):
    done = directory / "run.json"
    if done.exists():
        run = json.loads(done.read_text(encoding="utf-8"))
        return read(case, directory, run["exit"], run["meta"], historical=historical)


def archived_samples(root, case, revision, *, historical=False):
    """Only import complete triplets from the original matrix, never a subset."""
    folders = [root / case.key / str(i) for i in range(1, 4)]
    if not all((folder / "run.json").is_file() for folder in folders):
        return []
    samples = [(folder, resume(case, folder, historical=historical)) for folder in folders]
    if any(s.get("revision") != revision or s["status"] != "Valid" for _, s in samples):
        return []
    return samples


def launch(case, directory, revision, timeout=2700):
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
        code = subprocess.run(command, cwd=ROOT, timeout=timeout).returncode
    except subprocess.TimeoutExpired:
        code = -1
    run = dict(command=list(map(str, command)), exit=code, meta=meta, revision=revision)
    (directory / "run.json").write_text(json.dumps(run, indent=2), encoding="utf-8")
    return read(case, directory, code, meta)


def can_start(case, remaining):
    return remaining >= estimate(case) + 2


def closeout_archive():
    # Lock the actual pre-V2 evidence set. A different collection of 32 groups
    # must not substitute for the two real matches or the measured load ladder.
    for c in plan("full"):
        if c.scenario == "Batch":
            yield c
        elif c.seed == 42 and (c.scenario == "Normal4v4" or
                (c.height == 1600 and (c.scenario == "Static" or
                 (c.target == 3600 and c.mode == "Timing") or
                 (c.scenario == "March" and c.target == 6000)))):
            yield c


def needs_repeat(case, sample, old):
    if sample["status"] != "Valid":
        return False
    values = sample["values"]
    limits = {}
    if case.fixed_opening:
        limits = {"FrameP95": 33.3, "Drift": 1.5, "Budget": 95}
    elif case.speed:
        limits = {"FrameP95": 33.33, "Attainment": 97.5}
    elif case.target in SCALES:
        limits["FrameP95"] = {3600: 8.33, 6000: 16.67, 10000: 33.33}[case.target]
        if case.target == 3600:
            limits["FrameP99"] = 16.67
    # Attainment near 100% is nominal, not evidence of a marginal 97.5% pass.
    if any(abs(values[k] - v) <= .05 * (100 - v if k in ("Budget", "Attainment") else v)
           for k, v in limits.items()):
        return True
    if old.get("host") != sample["host"] or not comparable_load(case, old, sample):
        return False
    return any(change(v, old.get("values", {}).get(k), k in HIGHER)[0] in ("Warning", "Blocked")
               for k, v in values.items() if k not in CONTEXT)


def run_profile(args, parser):
    import hashlib
    import re
    level = args.profile or "regression"
    minutes = args.budget_minutes if args.budget_minutes is not None else MINUTES[level]
    cap = 15 if level == "closeout" else MINUTES[level]
    if not 0 < minutes <= cap:
        parser.error(f"Budget must be positive and at most {cap} minutes")
    cases = profile_cases(level)
    if args.seed != 42 and level != "targeted":
        parser.error("Use targeted analysis for a supplemental seed")
    if level == "targeted":
        cases = [replace(c, seed=args.seed) for c in cases]
        cases = [c for c in cases if re.search(args.filter, c.key)]
        if not 1 <= len(cases) <= 4:
            parser.error("Targeted analysis requires --filter selecting 1 to 4 cases")
    if args.limit is not None and args.limit < 0:
        parser.error("Negative run limit")
    baseline = json.loads(args.baseline.read_text(encoding="utf-8-sig")) if args.baseline else {}
    if args.baseline and not baseline:
        parser.error("Empty baseline")
    checks = json.loads(args.checks.read_text(encoding="utf-8-sig")) if args.checks else None
    player_data = PLAYER.parent / "RTS_Demo_Data"
    stamp = player_data / "revision.txt"
    preview = args.dry_run or args.list
    if not stamp.is_file() or not PLAYER.is_file():
        if preview:
            print("No stamped player. Build separately before execution.")
            revision = "unbuilt"
        else:
            parser.error("Build the player first with scripts/build-windows.ps1")
    else:
        revision = stamp.read_text().strip()
        if not re.fullmatch("[0-9a-f]{40}", revision):
            parser.error("Invalid player revision")
    if checks and checks.get("revision") != revision:
        parser.error("Checks and player revisions differ")
    if not preview and not args.report_only:
        if subprocess.run(["git", "diff", "--quiet", revision, "--", "Assets", "Packages", "ProjectSettings"],
                          cwd=ROOT).returncode:
            parser.error("Player inputs changed. Rebuild before running.")
    # Separate builds of one commit may have different player GUIDs.
    identity = hashlib.sha256((player_data / "globalgamemanagers").read_bytes()).hexdigest()[:12] if revision != "unbuilt" else "preview"
    cache = ROOT / "Builds/matrix/v2" / (revision[:12] + "-" + identity)
    folder = "accepted" if args.archive and level == "closeout" else level
    out = (args.out or cache / folder).resolve()
    runs = out / "runs" if args.out else cache / "runs"
    data = defaultdict(list)
    notes = [f"Player {revision}. Budget {minutes:g} min. Short windows are not 60 s acceptance."]
    selected = [c for c in cases if re.search(args.filter, c.key)]
    if not selected:
        parser.error("No matching cases")
    def record(case, directory, sample):
        if sample.get("revision", revision) != revision:
            parser.error(f"Stale evidence in {directory}")
        sample["path"] = Path(os.path.relpath(directory / "report.json", out)).as_posix()
        data[case].append(sample)

    pending = []
    archive = args.archive.resolve() if args.archive else None
    if archive and level == "closeout":
        if not args.report_only:
            parser.error("Combine closeout with historic evidence using --report-only")
        # Keep 60 s archive groups distinct from V2's 30 s observations.
        historical = list(closeout_archive())
        for case in historical:
            group = archived_samples(archive, case, revision, historical=True)
            if not group:
                parser.error(f"Missing or invalid archived triplet: {case.key}")
            for directory, sample in group:
                record(case, directory, sample)
        notes.append("Includes 96 previous runs. Mixed and Wreckage only cover 3,600 units.")
    else:
        historical = []
    for case in cases:
        for i in range(1, 4):
            directory = runs / case.key / str(i)
            sample = resume(case, directory, historical=args.report_only)
            if sample is not None:
                if len(data[case]) != i - 1:
                    parser.error(f"Missing earlier sample in {directory}")
                record(case, directory, sample)
        if archive and not historical and not data[case]:
            for folder, sample in archived_samples(archive, case, revision):
                record(case, folder, sample)
        if case in selected and not data[case]:
            pending.append(case)
    if args.limit is not None:
        pending = pending[:args.limit]
    planned = sum(map(estimate, pending))
    print(f"V2 {level}: {len(pending)} pending, ~{planned} s, cap {minutes * 60:g} s")
    if level not in ("smoke", "closeout") and args.limit is None:
        repeat_slots = sum(3 - len(data[c]) if data[c] else 2 for c in selected)
        print(f"Up to {repeat_slots} additional repeats subject to triggers and the same budget")
    for case in selected:
        print(case.key, f"reuse {len(data[case])}" if data[case] else
              f"~{estimate(case)} s" if case in pending else "deferred")
    if preview:
        return 0
    out.mkdir(parents=True, exist_ok=True)
    start = time.monotonic()
    deadline = start + minutes * 60
    def save():
        elapsed = "Report only" if args.report_only else f"Elapsed {time.monotonic() - start:.1f} s"
        return summary(out, level, data, baseline, checks, cases=historical + cases,
                       notes=[*notes, elapsed])
    def execute(case):
        remaining = deadline - time.monotonic()
        if not can_start(case, remaining):
            notes.append(f"Budget deferred {case.key}")
            return False
        directory = runs / case.key / str(len(data[case]) + 1)
        print("Launching", case.key, flush=True)
        sample = launch(case, directory, revision, timeout=remaining - 1)
        record(case, directory, sample)
        print(sample["status"], sample.get("reason", ""), flush=True)
        save()
        return True

    if args.report_only:
        blocked = save()
    else:
        try:
            for case in pending:
                if not execute(case):
                    break
            for case in selected:
                samples = data[case]
                if not samples or len(samples) == 3 or samples[0]["status"] != "Valid":
                    continue
                if len(samples) == 2 or args.repeat or needs_repeat(case, samples[0], baseline.get(case.key, {})):
                    if level in ("closeout", "smoke") or args.limit is not None or deadline - time.monotonic() < 2 * estimate(case) + 4:
                        notes.append(f"Pending review, no extra runs: {case.key}")
                        continue
                    while len(samples) < 3 and execute(case) and samples[-1]["status"] == "Valid":
                        pass
        finally:
            blocked = save()
    print(out / "summary.md")
    return int(blocked)



def main():
    import re
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("level", nargs="?", choices=["smoke", "full"])
    parser.add_argument("--profile", choices=MINUTES)
    parser.add_argument("--seed", type=int, choices=(42, 123, 2026), default=42)
    parser.add_argument("--budget-minutes", type=float)
    parser.add_argument("--dry-run", action="store_true")
    parser.add_argument("--archive", type=Path, help="Read complete exact-window triplets from a previous full matrix")
    parser.add_argument("--repeat", action="store_true", help="Confirm a spike or improvement with a triplet")
    parser.add_argument("--out", type=Path)
    parser.add_argument("--baseline", type=Path)
    parser.add_argument("--checks", type=Path)
    parser.add_argument("--limit", type=int)
    parser.add_argument("--filter", default=".")
    parser.add_argument("--reuse", action="store_true")
    parser.add_argument("--report-only", action="store_true")
    parser.add_argument("--list", action="store_true")
    args = parser.parse_args()
    if not args.level:
        return run_profile(args, parser)
    if args.profile or args.budget_minutes is not None or args.repeat or args.archive or args.seed != 42:
        parser.error("Use --profile without a legacy positional level")
    cases = list(plan(args.level))
    count = 3 if args.level == "full" else 1
    selected = [c for c in cases if re.search(args.filter, c.key)]
    if args.list or args.dry_run:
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
            sample = resume(case, out / case.key / str(i), historical=args.report_only)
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
