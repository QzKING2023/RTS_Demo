"""Serial Windows benchmarks and the isolated Crossfire Canal Editor comparison."""
import argparse
import csv
import json
import math
import os
import subprocess
import time
import xml.etree.ElementTree as ET
from collections import defaultdict
from dataclasses import dataclass, replace
from pathlib import Path
from statistics import median

import spec_budget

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
CAMERA = "phase2-camera"
CAMERA_VIEWS = ("Ground", "Fighter")
CAMERA_P95_MS = 16.67
CAMERA_NOTE = "贴地近景与战机追踪分别核对 P95 ≤ 16.67 ms，保留普通 4v4 的推进和负载要求，不代表阶段 2 整体验收。"
BATTLE = "phase2-battle"
BATTLE_NOTE = ("普通 4v4 实战 OrdinaryOpening，至少 3000 机动单位，一倍速 1×，60 秒，P95 ≤ 16.67 ms。"
               "保留帧预算和时钟偏差检查，记录实际推进比例、超过 100 ms 的长帧次数和耗时占比。")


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
    battle: bool = False

    def __post_init__(self):
        if self.view in CAMERA_VIEWS and (self.scenario != "Normal4v4" or self.speed):
            raise ValueError("标准机位仅支持普通 4v4 一倍速墙钟窗口。")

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


COMBAT_6000 = "phase2-combat-6000"
MINUTES = {"smoke": 3, "regression": 12, "milestone": 30, "targeted": 15, "closeout": 10,
           COMBAT_6000: 15, CAMERA: 15, BATTLE: 30}


def profile_cases(profile):
    def direct(scene, n=3600, **options):
        return Case(scene, target=n, duration=30, **options)

    if profile == BATTLE:
        return [Case("Normal4v4", battle=True)]
    if profile == CAMERA:
        return [Case("Normal4v4", view=view) for view in CAMERA_VIEWS]
    if profile == COMBAT_6000:
        # Standard 1x wall-clock window. -speed would select equal work instead.
        return [Case("Combat", target=6000, duration=60)]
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
        if case.view in CAMERA_VIEWS:
            if not values["FrameP95"] <= CAMERA_P95_MS:
                failed.append(f"P95 >{CAMERA_P95_MS}")
        else:
            limit = 16.67 if case.battle else 33.3
            if not values.get("FrameP95", 0) <= limit:
                failed.append(f"P95 >{limit}")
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


def camera_context(report):
    view = report["View"]
    if view not in CAMERA_VIEWS:
        return ""
    verified = report.get("CameraVerifiedFrames")
    pitch = report.get("CameraMaxPitch")
    if (type(verified) is not int or verified != len(report["FrameSamples"]) or verified <= 0
            or type(pitch) not in (int, float) or not 0 < pitch <= (17 if view == "Ground" else 90)):
        raise ValueError("缺少完整机位检查记录或俯角异常")
    label = "贴地近景"
    if view == "Fighter":
        unit = report.get("FighterUnitId")
        distance = report.get("FighterMaxDisplacement")
        if (type(unit) is not int or unit <= 0 or report.get("FighterMoved") is not True or
                type(distance) not in (int, float) or not math.isfinite(distance) or distance < 1):
            raise ValueError("缺少战机追踪目标或移动记录")
        label = f"战机追踪（兵种编号 {unit}，最大水平位移 {distance:.2f} 米）"
    return f"，{label}核验 {verified} 帧，最大俯角 {pitch:.2f}°"


def frame_context(report):
    """逐次列示观测值，不把缺失字段或旧版报告当作零次降级。"""
    frames = report.get("Frames") or {}
    share = frames.get("LongFrameTimePercent", -1)
    long_frames = (f"{frames['LongFrameCount']} 次，占时 {share:.2f}%"
                   if share >= 0 and "LongFrameCount" in frames else "不可用")
    changes = report.get("RenderQualityChanges") or []
    quality = "不可用"
    if changes:
        first = changes[0]
        scales = [c["RenderScale"] for c in changes]
        scale = (f"{min(scales):.3f}～{max(scales):.3f}" if min(scales) > 0 else "不可用")
        quality = (f"初始档位 {first['QualityLevel']}，内部比例 {scale}，"
                   f"降低 {sum(bool(c['Reduced']) for c in changes)} 次")
    gpu = report.get("GpuFrame") or {}
    timing = (f"P95 {gpu['P95Ms']:.3f} ms（{gpu['Count']} 帧）"
              if gpu.get("Count", 0) > 0 and gpu.get("P95Ms", 0) > 0 else "不可用")
    return f"超过 100 ms 的帧 {long_frames}，画质 {quality}，整帧 GPU {timing}"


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
        if r.get("SchemaVersion") == 1 and case.view not in CAMERA_VIEWS and not case.battle:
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
        if case.battle:
            count = r["Frames"]["LongFrameCount"]
            share = r["Frames"]["LongFrameTimePercent"]
            if (type(count) is not int or not 0 <= count <= len(r["FrameSamples"])
                    or type(share) not in (int, float) or not 0 <= share <= 100):
                raise ValueError("长帧统计不完整")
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
        return dict(status="Valid", exitCode=code, values=values, revision=r["Revision"], build=r["BuildGuid"], loadSource=source,
                    host=host, frameContext=frame_context(r) + camera_context(r), reason=", ".join(r["FailureReasons"]))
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


def summary(out, level, data, baseline, checks, *, cases=None, notes=(), read_only=False):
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
            if sample.get("frameContext"):
                details.append(f"{i} {sample['frameContext']}")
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
    if read_only:
        print("\n".join(md))
        return bool(gates)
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


def launch(case, directory, revision, timeout=2700, *, player=PLAYER):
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
        command = [player, *case.args(), "-report", report, "-screenshotDir", directory]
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
    if case.view in CAMERA_VIEWS:
        return False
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


def formal_candidate(player, *, report_only=False, preview=False):
    from phase2_memory import candidate
    info = candidate(player)
    data = player.parent / "RTS_Demo_Data"
    if (info.get("purpose")
            or (data / "revision.txt").read_text(encoding="ascii").strip() != info["commit"]
            or (data / "build-guid.txt").read_text(encoding="ascii").strip() != info["build"]):
        raise ValueError("正式候选清单、独立包版本或构建标识与本次要求不符")
    if not report_only:
        if info["commit"] != spec_budget.git("rev-parse", "HEAD"):
            raise ValueError("正式候选包与当前提交不同")
        if not preview and spec_budget.git("status", "--porcelain", "--untracked-files=all"):
            raise ValueError("正式候选包执行前须清理工作区，含未跟踪文件")
    return info


def run_profile(args, parser):
    import hashlib
    import re
    level = args.profile or "regression"
    preview = args.dry_run or args.list
    phase2 = level.startswith("phase2-") or os.getenv("RTS_SPEC_ID", "").startswith("local-phase2-")
    if phase2 and not args.player and not preview and not (level == CAMERA and args.report_only):
        parser.error("阶段 2 须指定正式候选包 --player。")
    if level == BATTLE:
        if not args.out or args.repeat or args.archive or args.reuse or args.limit is not None or args.filter != ".":
            parser.error("普通实战须指定独立 --out，不支持重复、复用、导入或截取样本。")
        print(BATTLE_NOTE)
    if level == CAMERA and (not args.out or args.repeat or args.archive or args.reuse):
        parser.error("标准机位须指定独立 --out，不支持重复运行、复用或导入旧样本。")
    if level == COMBAT_6000 and (args.repeat or args.archive or not args.out):
        parser.error("阶段 2 的 6,000 单位一倍速交火须指定独立 --out，不支持重复运行或导入旧样本。")
    if level in (COMBAT_6000, CAMERA, BATTLE) and args.out.exists() and not args.report_only:
        parser.error("输出目录已存在，只能用 --report-only 读取已有证据。")
    if level in (CAMERA, BATTLE) and args.report_only and not args.out.is_dir():
        parser.error("只读报告需要已有的采样目录。")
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
    player = args.player.resolve() if args.player else PLAYER
    info = None
    if args.player:
        if (player.parent.parent.parent != (ROOT / "Builds/Candidates").resolve()
                or player != player.parent.parent / "Windows/RTS_Demo.exe"):
            parser.error("--player 须指向 Builds/Candidates 下的正式 Windows 候选包。")
        print(f"候选包 {player}")
        if not preview or args.report_only or player.parent.parent.exists():
            try:
                info = formal_candidate(player, report_only=args.report_only, preview=preview)
            except (OSError, ValueError, TypeError, KeyError, subprocess.SubprocessError) as exc:
                parser.error(str(exc))
            print(f"提交 {info['commit']}，构建 {info['build']}")
    player_data = player.parent / "RTS_Demo_Data"
    stamp = player_data / "revision.txt"
    def check_candidate(case, sample):
        if phase2 and not info and sample["status"] == "Valid":
            parser.error("阶段 2 报告须核对正式候选包。")
        if info and case.scenario != "Batch" and sample["status"] == "Valid":
            if (sample["revision"], sample["build"]) != (info["commit"], info["build"]):
                parser.error("报告与所选正式候选包的提交或构建标识不符。")

    if level in (CAMERA, BATTLE) and args.report_only and not preview:
        data = defaultdict(list)
        for case in cases:
            directory = args.out / "runs" / case.key / "1"
            sample = resume(case, directory)
            if sample is not None:
                check_candidate(case, sample)
                sample["path"] = (directory / "report.json").relative_to(args.out).as_posix()
                data[case].append(sample)
        return int(summary(args.out, level, data, baseline, checks, cases=cases,
                           notes=[BATTLE_NOTE if level == BATTLE else CAMERA_NOTE], read_only=True))
    if (phase2 and not args.player) or not stamp.is_file() or not player.is_file():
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
    identity = info["build"] if info else "preview"
    if not info and revision != "unbuilt":
        identity = hashlib.sha256((player_data / "globalgamemanagers").read_bytes()).hexdigest()[:12]
    cache = ROOT / "Builds/matrix/v2" / (revision[:12] + "-" + identity)
    folder = "accepted" if args.archive and level == "closeout" else level
    out = (args.out or cache / folder).resolve()
    runs = out / "runs" if args.out else cache / "runs"
    data = defaultdict(list)
    notes = [f"Player {revision}. Budget {minutes:g} min. Short windows are not 60 s acceptance."]
    if level == CAMERA:
        notes.append(CAMERA_NOTE)
    if level == BATTLE:
        notes.append(BATTLE_NOTE)
        print(f"输出目录 {out}")
    selected = [c for c in cases if re.search(args.filter, c.key)]
    if not selected:
        parser.error("No matching cases")
    def record(case, directory, sample):
        if sample.get("revision", revision) != revision:
            parser.error(f"Stale evidence in {directory}")
        check_candidate(case, sample)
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
    if args.repeat and level not in ("smoke", "closeout") and args.limit is None:
        repeat_slots = sum(3 - len(data[c]) if data[c] else 2 for c in selected)
        print(f"Up to {repeat_slots} additional repeats subject to triggers and the same budget")
    for case in selected:
        print(case.key, f"reuse {len(data[case])}" if data[case] else
              f"~{estimate(case)} s" if case in pending else "deferred")
    if preview:
        return 0
    def failed_candidate(case, sample):
        return bool(info and (sample["status"] != "Valid" or sample.get("exitCode")
                              or sample.get("reason") or misses(case, sample["values"])))

    failed_existing = any(failed_candidate(case, sample) for case in cases for sample in data[case])
    if not args.report_only:
        out.mkdir(parents=True, exist_ok=level not in (CAMERA, BATTLE))
    start = time.monotonic()
    deadline = start + minutes * 60
    def save():
        elapsed = "Report only" if args.report_only else f"Elapsed {time.monotonic() - start:.1f} s"
        return summary(out, level, data, baseline, checks, cases=historical + cases,
                       notes=[*notes, elapsed], read_only=args.report_only)
    def execute(case):
        remaining = deadline - time.monotonic()
        if not can_start(case, remaining):
            notes.append(f"Budget deferred {case.key}")
            return False
        directory = runs / case.key / str(len(data[case]) + 1)
        print("Launching", case.key, flush=True)
        sample = launch(case, directory, revision, timeout=remaining - 1, player=player)
        record(case, directory, sample)
        print(sample["status"], sample.get("reason", ""), flush=True)
        save()
        return sample["status"] == "Valid" and not failed_candidate(case, sample)

    if args.report_only:
        blocked = save() or failed_existing
    else:
        try:
            completed = not failed_existing and all(execute(case) for case in pending)
            for case in selected if completed and args.repeat else ():
                samples = data[case]
                if not samples or len(samples) == 3 or any(s["status"] != "Valid" for s in samples):
                    continue
                if level in ("closeout", "smoke") or args.limit is not None or deadline - time.monotonic() < 2 * estimate(case) + 4:
                    notes.append(f"Pending review, no extra runs: {case.key}")
                    continue
                if not all(execute(case) for _ in range(3 - len(samples))):
                    completed = False
                    break
        finally:
            blocked = save()
        if info and not completed:
            blocked = True
    if not args.report_only:
        print(out / "summary.md")
    return int(blocked)



DUAL = "phase0-dual-ledger"
# 每项上限包含启动和退出。预留一分钟给进程回收、读取与汇总。
DUAL_CASES = [(3, "CrossfireCanal", "交火运河", 300), (4, "SetonsIsthmus", "西顿地峡", 300),
              (1, "CanisFjord", "天狼星峡湾", 240), (2, "IsisCaldera", "伊西斯火山口湾", 240)]
PROFILE_TEST = "RtsDemo.Tests.Phase0HeadlessProfilingTests.RunPhase0HeadlessProfile"
SIM_STAGES = {"LandCombat", "Projectile", "Economy", "StrategicAI", "Doctrine", "Apply",
              "PathAndFlow", "Intelligence", "JobComplete", "JobOnWorkers"}
APPEARANCE = {"AppearanceSync", "AppearanceSpawnDestroy", "AppearanceOpenPassages"}
AI_MODULES = {"StrategicObservation", "AtlasResponse", "AtlasMobility", "AtlasColossusRoute"}


def distribution(samples):
    ordered = sorted(samples)
    n = len(ordered)
    if not n or any(not math.isfinite(v) or v < 0 for v in ordered):
        raise ValueError("缺少有效样本")
    return dict(Count=n, MeanMs=sum(ordered) / n, P95Ms=ordered[math.ceil(.95*n)-1],
                P99Ms=ordered[math.ceil(.99*n)-1], MaxMs=ordered[-1])


def ranked(metrics, seconds):
    if not math.isfinite(seconds) or seconds <= 0:
        raise ValueError("计时窗口异常")
    for row in metrics:
        row["WallPercent"] = row["TotalMs"] / (10 * seconds)
    return sorted(metrics, key=lambda row: -row["TotalMs"])


def player_ledger(raw, size, preset):
    ticks, frames = raw["TickSamples"], raw["FrameSamples"]
    wall = raw["WallElapsedSeconds"]
    if not (raw["Valid"] and raw["ExitCode"] == 0 and raw["LoadSource"] == "AtlasOpening"
            and raw["Scenario"] == f"Atlas{size}v{size}" and raw["Map"] == preset and raw["Seed"] == 17
            and raw["SeatFactions"].split(",") == ["Atlas"] * (2 * size)
            and raw["TargetSpeed"] == 1 and wall >= 30 and frames and ticks
            and len(ticks) == raw["TickCount"] == raw["WindowEndTick"] - raw["WindowStartTick"]
            and all(t["Tick"] == i for i, t in enumerate(ticks, raw["WindowStartTick"] + 1))):
        raise ValueError("实机配置或采样窗口不完整")
    series = {s["Name"]: s for s in raw["Stages"]}
    if not SIM_STAGES.union(APPEARANCE, {"Presentation"}) <= series.keys():
        raise ValueError("缺少实机阶段")
    metrics = []

    def add(name, unit, values):
        timing = distribution(values)
        if timing["Count"] != len(frames if unit == "Frame" else ticks):
            raise ValueError(f"{name} 样本数不一致")
        metrics.append(dict(Name=name, Unit=unit, Timing=timing, TotalMs=sum(values)))

    add("FixedStep", "Tick", [t["DurationMs"] for t in ticks])
    add("FrameWall", "Frame", [f["DurationMs"] for f in frames])
    values = {name: [sample["Ms"] for sample in s["Samples"]] for name, s in series.items()}
    for name, samples in values.items():
        if name in ("AppearanceSync", "Presentation"):
            continue
        add(name, series[name]["Unit"], samples)
    add("PresentationTotal", "Frame", values["Presentation"])
    # 在同一帧内先扣除内层耗时，再计算尾部百分位。
    add("AppearanceSync", "Frame", [max(0, a-b-c) for a, b, c in zip(
        values["AppearanceSync"], values["AppearanceSpawnDestroy"], values["AppearanceOpenPassages"], strict=True)])
    add("HudAndBattlefield", "Frame", [max(0, p-a) for p, a in zip(
        values["Presentation"], values["AppearanceSync"], strict=True)])
    load = {}
    for key in ("LiveMobileUnits", "LiveStructures", "InFlightProjectiles", "WreckageCount"):
        samples = [t[key] for t in ticks]
        load[key] = dict(Min=min(samples), Mean=sum(samples)/len(samples), Max=max(samples))
    result = {k: raw[k] for k in ("Map", "Seed", "WindowStartTick", "WindowEndTick", "WallElapsedSeconds",
              "SimulationSpeed", "TargetAttainmentPercent", "UnavailableMetrics", "ProcessorType",
              "GraphicsDeviceName", "Revision", "BuildGuid", "View", "ActualWidth", "ActualHeight",
              "TwoSidedCombatSustained", "PeakInFlightProjectiles", "LiveSeatsAtEntry", "UnityVersion")}
    for name in ("CpuFrame", "GpuFrame"):
        timing = raw.get(name)
        result[name] = None
        if timing and timing["Count"] > 0:
            result[name] = dict(timing, MeanFramePercent=100 * timing["MeanMs"] / (1000 * wall / len(frames)))
    result["CpuFrameSource"] = raw.get("CpuFrameSource")
    result["FrameContext"] = frame_context(raw)
    result.update(Load=load, ByTime=ranked(metrics, wall))
    return result


def headless_ledger(raw, preset):
    n = raw["TickCount"]
    if not (raw["Map"] == preset and raw["LaunchSeed"] == 17 and n == 9000 and raw["ZeroDrift"]
            and raw["DigestsCompared"] == n + 1 and not raw.get("FirstDifference")):
        raise ValueError(f"无头窗口不完整或逐刻不一致 {raw.get('FirstDifference')}")
    counter = raw.get("AllocationCounter") or "Bytes"
    result = {k: raw[k] for k in ("Map", "LaunchSeed", "TickCount", "ZeroDrift", "DigestsCompared",
                                  "UnityVersion", "Processor")}
    result["AllocationCounter"] = counter
    alloc_key = "AllocEvents" if counter == "Events" else "Bytes"
    for mode in ("Enabled", "Disabled"):
        run = raw[mode]
        stages = {s["Name"]: s for s in run["Stages"]}
        enabled = mode == "Enabled"
        if not (run["Observer"] == enabled and run["Ticks"]["Count"] == n
                and SIM_STAGES.union(AI_MODULES, {"Observer", "AiUpdate"}) <= stages.keys()
                and stages["Observer"]["Calls"] == (n if enabled else 0) and stages["AiUpdate"]["Calls"] == n
                and all(s["Timing"]["Count"] == n for s in stages.values())
                and math.isclose(run["TicksPerSecond"] * run["WallSeconds"], n, rel_tol=1e-5)):
            raise ValueError(f"{mode} 无头统计不完整")
        decisions = [s for s in run["Decisions"] if (s["Tick"]-1) % 15 == 0]
        if [s["Tick"] for s in decisions] != list(range(1, n+1, 15)):
            raise ValueError("AI 决策步缺失")
        metrics = ranked(run["Stages"], run["WallSeconds"])
        allocations = [s for s in metrics if s["Name"] in AI_MODULES | {"Observer", "AiUpdate"}]
        result[mode] = dict(TicksPerSecond=run["TicksPerSecond"], Ticks=run["Ticks"],
                            WallSeconds=run["WallSeconds"], ByTime=metrics,
                            ByBytes=sorted(allocations, key=lambda s: -s.get(alloc_key, 0)),
                            DecisionTiming=distribution([s["Ms"] for s in decisions]),
                            DecisionBytes=sum(s.get("Bytes", 0) for s in decisions),
                            DecisionAllocEvents=sum(s.get("AllocEvents", 0) for s in decisions),
                            ExtraDecisionTicks=len(run["Decisions"])-len(decisions),
                            ObserverTickPercent=100*stages["Observer"]["TotalMs"]/(n*run["Ticks"]["MeanMs"]))
    result["ThroughputGainPercent"] = 100 * (result["Disabled"]["TicksPerSecond"] /
                                             result["Enabled"]["TicksPerSecond"] - 1)
    return result


def dual_report(out):
    ledger = {"Player": [], "Headless": [], "Errors": []}
    lines = ["# 阿特拉斯性能归因", "", "各阶段按累计耗时降序排列，占比以整个窗口墙钟时间为分母。"
             "父子阶段和并行作业互有重叠，不能相加。计时包含诊断成本。"]

    def table(rows):
        lines.extend(["", "| 阶段 | 单位 | 均值 ms | P95 | P99 | 峰值 | 累计 ms | 墙钟占比 |",
                      "|---|---|---:|---:|---:|---:|---:|---:|"])
        for row in rows:
            t = row["Timing"]
            unit = "帧" if row.get("Unit") == "Frame" else "刻"
            lines.append(f"| {row['Name']} | {unit} | {t['MeanMs']:.4f} | {t['P95Ms']:.4f} | "
                         f"{t['P99Ms']:.4f} | {t['MaxMs']:.4f} | {row['TotalMs']:.2f} | {row['WallPercent']:.2f}% |")
        lines.append("")

    for size, preset, name, _ in DUAL_CASES:
        if size == 3:
            lines.extend(["", "## 实机账本与阶段 2（渲染底座重构）", "",
                          "FrameWall 为帧间墙钟时间。引擎帧计时取去重后的延迟样本。CPU 备用计数器包含主线程等待时间。"
                          "模型同步已逐帧扣除创建、销毁及通道扫描。HudAndBattlefield 为其余已计时的表现层工作。"])
        if size == 1:
            lines.extend(["", "## 无头账本与阶段 3（仿真与 AI 吞吐提速）", "",
                          "吞吐覆盖整次 Advance，含创建、统计和结算写盘。逐刻计时从设置时间前到观察器采样后。"
                          "单独两局比较第 0 至 9000 刻的状态，普通入口开启观察器，对照入口关闭观察器并开启诊断。"
                          "分配仅计主线程。调用次数为零表示窗口内未执行。StrategicObservation 含上下文和观察构建，AtlasColossusRoute 计出口查询。"])
        lines.extend(["", f"### {name} {size}v{size}，种子 17", ""])
        path = out / preset / "report.json"
        try:
            raw = json.loads(path.read_text(encoding="utf-8-sig"))
            data = player_ledger(raw, size, preset) if size > 2 else headless_ledger(raw, preset)
            receipt = json.loads((path.parent / "run.json").read_text(encoding="utf-8"))
            if receipt["exit"] != 0:
                raise ValueError(f"进程退出码 {receipt['exit']}")
            if size <= 2:
                tests = ET.parse(path.parent / "tests.xml").getroot()
                cases = list(tests.iter("test-case"))
                if (tests.get("result") != "Passed" or len(cases) != 1 or cases[0].get("fullname") != PROFILE_TEST
                        or cases[0].get("result") != "Passed"):
                    raise ValueError("无头测试结果未通过或不完整")
            elif data["Revision"] != receipt["revision"]:
                raise ValueError("独立包报告与启动版本不一致")
            data["Source"] = str(path.relative_to(out))
            data["Commit"] = receipt["revision"]
            ledger["Player" if size > 2 else "Headless"].append(data)
            if size > 2:
                lines.append(data["FrameContext"])
                lines.append(f"第 {data['WindowStartTick']} 至 {data['WindowEndTick']} 刻，"
                             f"实测 {data['SimulationSpeed']:.3f} 倍速，达成率 {data['TargetAttainmentPercent']:.2f}%。"
                             f"持续双向交火{'成立' if data['TwoSidedCombatSustained'] else '未达标'}。")
                for key, label in zip(data["Load"], ("活动单位", "建筑", "在途弹体", "残骸")):
                    load = data["Load"][key]
                    lines.append(f"- {label}平均 {load['Mean']:.1f}，范围 {load['Min']}～{load['Max']}")
                for key in ("CpuFrame", "GpuFrame"):
                    t = data[key]
                    lines.append(f"- {key} " + (f"均值 {t['MeanMs']:.3f} ms，P95 {t['P95Ms']:.3f} ms，"
                                 f"P99 {t['P99Ms']:.3f} ms，峰值 {t['MaxMs']:.3f} ms，共 {t['Count']} 帧，"
                                 f"均值为平均帧间隔的 {t['MeanFramePercent']:.2f}%"
                                 if t else "不可用"))
                if data["CpuFrameSource"]:
                    lines.append(f"- CPU 计时来源 {data['CpuFrameSource']}")
                lines.extend(f"- {reason}" for reason in data["UnavailableMetrics"])
                top = next(m for m in data["ByTime"] if m["Name"] in APPEARANCE | {"HudAndBattlefield"})
                lines.append(f"\n表现层优先检查 {top['Name']}，平均每帧 {top['Timing']['MeanMs']:.3f} ms，"
                             f"占墙钟 {top['WallPercent']:.2f}%。")
                table(data["ByTime"])
            else:
                lines.append(f"逐刻一致，共 {data['DigestsCompared']} 份摘要。关闭观察器后吞吐变化 "
                             f"{data['ThroughputGainPercent']:+.2f}%。")
                counter = data.get("AllocationCounter", "Bytes")
                for mode, label in (("Enabled", "开启"), ("Disabled", "关闭")):
                    run = data[mode]
                    tick = run["Ticks"]
                    decision = run["DecisionTiming"]
                    if counter == "Events":
                        dec_alloc = f"累计 GC.Alloc 事件 {run['DecisionAllocEvents']} 次（Mono 编辑器不支持按线程字节计数，改用 ProfilerRecorder GC.Alloc 次数）"
                        rank_alloc = "主线程 GC.Alloc 事件由高到低为 " + "、".join(
                            f"{s['Name']} {s.get('AllocEvents', 0)} 次（{s['Calls']} 次调用）" for s in run["ByBytes"]) + "。"
                    elif counter == "Bytes":
                        dec_alloc = f"累计分配 {run['DecisionBytes']} 字节"
                        rank_alloc = "主线程累计分配由高到低为 " + "、".join(
                            f"{s['Name']} {s['Bytes']} 字节（{s['Calls']} 次）" for s in run["ByBytes"]) + "。"
                    else:
                        dec_alloc = "托管分配计数器不可用（仅记录耗时）"
                        rank_alloc = "主线程托管分配计数器不可用。"
                    lines.extend(["", f"#### 观察器{label}", "",
                                  f"吞吐 {run['TicksPerSecond']:.2f} ticks/s，每刻平均 {tick['MeanMs']:.3f} ms，"
                                  f"P95 {tick['P95Ms']:.3f} ms，P99 {tick['P99Ms']:.3f} ms。"
                                  f"观察器占逐刻耗时 {run['ObserverTickPercent']:.2f}%。",
                                  f"每 15 刻 AI 更新平均 {decision['MeanMs']:.3f} ms，P95 {decision['P95Ms']:.3f} ms，"
                                  f"{dec_alloc}。另有 {run['ExtraDecisionTicks']} 刻额外决策。",
                                  "", rank_alloc])
                    top = next(m for m in run["ByTime"] if m["Name"] in {"LandCombat", "Economy", "AiUpdate", "Observer"})
                    lines.append(f"优先检查 {top['Name']}，占墙钟 {top['WallPercent']:.2f}%。")
                    table(run["ByTime"])
        except (OSError, ValueError, KeyError, TypeError, ArithmeticError, ET.ParseError) as exc:
            ledger["Errors"].append(f"{preset} 未确认，{exc}")
            lines.append(ledger["Errors"][-1])
    (out / "dual-ledger.json").write_text(json.dumps(ledger, indent=2, ensure_ascii=False, allow_nan=False), encoding="utf-8")
    (out / "dual-ledger-report.md").write_text("\n".join(lines) + "\n", encoding="utf-8")
    return int(bool(ledger["Errors"]))


def run_dual(args, parser):
    from process_tree import run_until
    if (args.level or args.archive or args.repeat or args.reuse or args.limit is not None or args.filter != "."
            or args.seed not in (None, 17) or args.baseline or args.checks):
        parser.error("双账本固定四张地图及种子 17，不支持旧矩阵的筛选或复用。")
    if args.report_only and not args.out:
        parser.error("请用 --out 指定已有双账本目录。")
    out = (args.out or ROOT / "Builds" / "Benchmarks" / time.strftime("%Y%m%d-%H%M%S-dual")).resolve()
    if args.report_only and not (args.dry_run or args.list):
        return dual_report(out)
    candidates = sorted((ROOT / "Builds/Candidates").glob("*/Windows/RTS_Demo.exe"))
    player = (args.player or (candidates[-1] if candidates else PLAYER)).resolve()
    minutes = 35 if args.budget_minutes is None else args.budget_minutes
    needed = sum(case[3] for case in DUAL_CASES) + 60
    print(f"输出目录 {out}\n独立包 {player}")
    for size, preset, name, cap in DUAL_CASES:
        window = "实机 快进至 18000 刻或 180 秒，预热 3 秒后按 1 倍速采集 30 秒" if size > 2 else (
            "无头 第 0～9000 刻，观察器开启与关闭各做一次逐刻核对和一次独立计时")
        print(f"{name} {size}v{size} {window}，种子 17，上限 {cap} 秒，输出 {preset}/report.json")
    print(f"串行保守估计 {needed//60} 分钟，含启动、退出和 1 分钟汇总，预算 {minutes:g} 分钟。")
    if not needed <= minutes * 60 <= 2100:
        parser.error("预算不足或超过 35 分钟专项上限。")
    if args.dry_run or args.list:
        print("预演预算检查通过。实跑还会核对已登记的截止时间。")
        return 0
    deadline = min(spec_budget.require("benchmark"), time.time() + minutes*60)
    if deadline - time.time() < needed - 2:
        parser.error("剩余专项时间不足。")
    revision = subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=ROOT, text=True, timeout=5).strip()
    if (player.parent / "RTS_Demo_Data/revision.txt").read_text(encoding="ascii").strip() != revision:
        parser.error("独立包与当前提交不同，请指定同一版本的 --player。")
    if not player.is_file() or not Path(EDITOR).is_file():
        parser.error("找不到独立包或 Unity 编辑器。")
    out.mkdir(parents=True, exist_ok=False)
    for size, preset, name, cap in DUAL_CASES:
        if deadline - time.time() < cap + 30:
            print(f"{name} 剩余时间不足，停止后续采集。")
            break
        directory = out / preset
        directory.mkdir()
        report = directory / "report.json"
        env = os.environ.copy()
        if size > 2:
            command = [player, "-benchmark4v4", "-atlasScale", str(size), "-seed", "17", "-view", "Close",
                       "-duration", "30", "-timeoutSeconds", "210", "-screen-fullscreen", "0",
                       "-screen-width", "2560", "-screen-height", "1600", "-report", report]
        else:
            command = [EDITOR, "-batchmode", "-nographics", "-projectPath", ROOT, "-runTests",
                       "-testPlatform", "EditMode", "-testFilter", PROFILE_TEST, "-testResults", directory / "tests.xml"]
            env.update(RTS_PHASE0_HEADLESS_PROFILE_OUT=str(report), RTS_PHASE0_HEADLESS_SEATS=str(size))
        command.extend(["-logFile", directory / "runtime.log"])
        started = time.time()
        try:
            code = run_until(command, min(deadline - 30, started + cap), lambda: False, cwd=ROOT, env=env)
        except TimeoutError:
            code = -1
        receipt = dict(command=list(map(str, command)), revision=revision, exit=code, seconds=time.time()-started,
                       seatsPerTeam=size, report=str(report))
        (directory / "run.json").write_text(json.dumps(receipt, indent=2), encoding="utf-8")
        if code == -1:
            print(f"{name} 超时，停止后续采集。")
            break
    return dual_report(out)


SIMULATION_TEST = "RtsDemo.Tests.Phase0HeadlessProfilingTests.RunPhase2SimulationProfile"
SIMULATION_FACTIONS = ",".join(["Lattice", "Amalgam"] * 4)
SIMULATION_STAGES = {"LandCombat": "陆战总计", "SpatialIndex": "空间索引", "PathAndFlow": "寻路与流场",
                     "Intelligence": "情报", "Targeting": "批量索敌", "MovementAndConflicts": "移动与冲突",
                     "CombatResolution": "战斗结算", "Projectile": "弹体"}


def check_simulation_xml(path):
    import ai_checks
    ai_checks.read_report(path, [SIMULATION_TEST.removeprefix("RtsDemo.Tests.")])


def simulation_summary(raw):
    def numbers(record, excluded=()):
        for key, value in record.items():
            if key in excluded:
                continue
            if key.endswith("Ms") or key in ("Damage", "ShieldDamage"):
                if type(value) in (int, float) and math.isfinite(value) and value >= 0:
                    continue
            elif type(value) is int and value >= 0:
                continue
            raise ValueError(f"基础模拟报告数值异常 {key}")

    numbers(raw, ("Map", "StrategicAI", "SeatFactions", "StageAccounting", "Alpha", "Bravo", "Stages"))
    if (raw["StrategicAI"] is not False or raw["Map"] != "TwinStraits" or raw["Seed"] != 42
            or raw["SeatFactions"] != SIMULATION_FACTIONS
            or raw["SpawnUnits"] != 3600 or raw["Samples"] != 600
            or (raw["FirstTick"], raw["LastTick"]) != (301, 900)
            or not 3000 <= raw["MinMobile"] <= raw["MaxMobile"] <= 3600 or not raw["PeakProjectiles"] > 0):
        raise ValueError("基础模拟配置、采样窗口或机动单位负载不符。")
    for side in ("Alpha", "Bravo"):
        team = raw[side]
        numbers(team, ("Sustained",))
        if (team["Sustained"] is not True or not team["Shots"] > 0 or not team["Damage"] > 0
                or not 0 <= team["MaxSilentTicks"] < 150 or not 0 <= team["MaxNoDamageTicks"] < 150):
            raise ValueError(f"{side} 未持续开火并造成实际伤害。")
    stages = {}
    for row in raw["Stages"]:
        numbers(row, ("Name", "Timing"))
        numbers(row["Timing"])
        stages[row["Name"]] = row["Timing"]
    if len(raw["Stages"]) != len(SIMULATION_STAGES) or stages.keys() != SIMULATION_STAGES.keys():
        raise ValueError("基础模拟阶段不完整。")
    lines = [f"第 301 至 900 刻，存活机动单位 {raw['MinMobile']} 至 {raw['MaxMobile']}，双向持续交火。",
             "陆战总计包含其余阶段，战斗结算包含开火前索敌与弹体处理，不能相加。",
             "批量索敌包括移动前和开火前的批量调用，不含单个射手重新选取目标。"]
    for name, label in SIMULATION_STAGES.items():
        timing = stages[name]
        mean, p95 = timing["MeanMs"], timing["P95Ms"]
        if timing["Count"] != 600 or mean <= 0:
            raise ValueError(f"{label}缺少有效计时。")
        lines.append(f"{label}每刻平均 {mean:.4f} 毫秒，P95 为 {p95:.4f} 毫秒。")
    return lines


def run_simulation(args):
    from process_tree import run_until
    minutes = 20 if args.budget_minutes is None else args.budget_minutes
    if (args.level or args.player or args.archive or args.repeat or args.reuse or args.limit is not None
            or args.filter != "." or args.seed not in (None, 42) or args.baseline or args.checks or args.report_only
            or not 7 <= minutes <= 20 or not args.out):
        raise ValueError("基础模拟只接受种子 42、7 至 20 分钟预算和新目录 --out。")
    root = (ROOT / "Builds/Benchmarks").resolve()
    out = args.out.resolve()
    if root not in out.parents or out.exists():
        raise ValueError("请在 Builds/Benchmarks 下指定未占用的规格目录。")
    report = out / "report.json"
    xml = out / "tests.xml"
    cmd = [EDITOR, "-batchmode", "-nographics", "-projectPath", str(ROOT), "-runTests",
           "-testPlatform", "EditMode", "-testFilter", SIMULATION_TEST, "-testResults", str(xml),
           "-logFile", str(out / "runtime.log")]
    print(f"无头 Combat，TwinStraits，种子 42，关闭战略 AI。部署 3600，每刻至少存活 3000 名机动单位。\n"
          f"双方各两席晶格网络和两席融聚母群，席位顺序 {SIMULATION_FACTIONS}。\n"
          f"预热 300 刻，采样 600 刻，每连续 150 刻双方均须开火并造成实际伤害。\n"
          f"{'、'.join(SIMULATION_STAGES.values())}。预计至少 7 分钟，预算 {minutes:g} 分钟。\n"
          f"{subprocess.list2cmdline(cmd)}\n输出 {report}")
    if args.dry_run or args.list:
        return 0
    deadline = min(spec_budget.require("benchmark"), time.time() + minutes * 60)
    if deadline - time.time() < 418 or (ROOT / "Temp/UnityLockfile").exists() or spec_budget.git("status", "--porcelain"):
        raise ValueError("剩余时间不足、编辑器占用工程或受测工作树有改动。")
    meta = dict(profile=args.profile, revision=spec_budget.git("rev-parse", "HEAD"), command=cmd,
                report=str(report), status="incomplete", deadline=deadline)
    out.mkdir(parents=True, exist_ok=False)
    receipt = out / "run.json"
    receipt.write_text(json.dumps(meta, indent=2), encoding="utf-8")
    try:
        meta["exit"] = run_until(cmd, deadline - 10, lambda: False, cwd=ROOT,
                                 env=dict(os.environ, RTS_PHASE2_SIMULATION_OUT=str(report)))
        if meta["exit"] != 0:
            raise ValueError("无头测试失败，请查看原始报告与日志。")
        check_simulation_xml(xml)
        meta["summary"] = simulation_summary(json.loads(report.read_text(encoding="utf-8-sig")))
        print(*meta["summary"], sep="\n")
        meta["status"] = "measured"
        return 0
    except Exception as exc:
        meta.update(status="timeout" if isinstance(exc, TimeoutError) else "failed", error=str(exc))
        raise
    finally:
        receipt.write_text(json.dumps(meta, ensure_ascii=False, indent=2), encoding="utf-8")


def main():
    import re
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("level", nargs="?", choices=["smoke", "full"])
    parser.add_argument("--profile", choices=(*MINUTES, "canal-validation", "phase2-memory", "phase2-tank", "phase2-simulation", DUAL))
    parser.add_argument("--player", "-player", type=Path)
    parser.add_argument("--seed", type=int, choices=(17, 42, 73, 123, 2026))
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
    if args.profile == "phase2-simulation":
        try:
            return run_simulation(args)
        except (OSError, ValueError, KeyError, TypeError, ET.ParseError, subprocess.SubprocessError) as exc:
            parser.error(str(exc))
    if args.profile in ("phase2-memory", "phase2-tank"):
        if args.profile == "phase2-tank":
            import phase2_tank as profile
        else:
            import phase2_memory as profile
        try:
            return profile.run(args)
        except (ValueError, OSError, KeyError, TypeError) as exc:
            parser.error(str(exc))
    if args.profile == DUAL:
        try:
            return run_dual(args, parser)
        except (OSError, ValueError, KeyError, subprocess.SubprocessError) as exc:
            parser.error(str(exc))
    if (args.player and (args.level or args.profile == "canal-validation")) or args.seed == 17:
        parser.error("此配置不接受 --player 或种子 17。")
    if args.profile == "canal-validation":
        import canal_validation
        try:
            return canal_validation.run(args)
        except (OSError, ValueError, KeyError, subprocess.SubprocessError) as exc:
            parser.error(str(exc))
    if args.seed == 73:
        parser.error("种子 73 只用于交火运河受控验证配置。")
    if args.seed is None:
        args.seed = 42
    if not (args.dry_run or args.list or args.report_only):
        try:
            deadline = spec_budget.require("benchmark")
        except (OSError, ValueError, KeyError) as exc:
            parser.error(str(exc))
        if args.level:
            parser.error("旧版矩阵仅供预览和读报告。实际运行请明确选择限时的 --profile。")
        minutes = args.budget_minutes or MINUTES[args.profile or "regression"]
        if minutes * 60 > deadline - time.time() + 2:
            parser.error("计划超过已登记的专项时限。")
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
    blocked = summary(out, args.level, data, baseline, checks)
    print(out / "summary.md")
    return int(blocked)


if __name__ == "__main__":
    raise SystemExit(main())
