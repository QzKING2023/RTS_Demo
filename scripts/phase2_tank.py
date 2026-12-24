"""单场千辆 T1 轻型坦克中景观察，仅由受管 benchmark 启动。"""
import hashlib
import json
import math
import os
from pathlib import Path
import re
from statistics import median
import subprocess
import time

from process_tree import run_until
import spec_budget

ROOT = Path(__file__).resolve().parents[1]


def diagnostic(player):
    bundle = player.parent.parent
    info = json.loads((bundle / "build.json").read_text(encoding="utf-8-sig"))
    if (info["development"] is not True or info["purpose"] != "phase2-tank" or info["exit"] != 0
            or info["target"] != "StandaloneWindows64" or info["scene"] != "Assets/Scenes/Spectator.unity"
            or not re.fullmatch("[0-9a-f]{40}", info["commit"])
            or not re.fullmatch("[0-9a-f]{32}", info["build"]) or info["build"] == "0" * 32):
        raise ValueError("千辆坦克诊断包清单异常")
    files = {f.relative_to(player.parent).as_posix(): f for f in player.parent.rglob("*") if f.is_file()}
    expected = info["sha256"]
    if not isinstance(expected, dict) or files.keys() != expected.keys() or not player.is_file():
        raise ValueError("诊断包文件清单不符")
    for name, path in files.items():
        digest = hashlib.sha256()
        with path.open("rb") as stream:
            for block in iter(lambda: stream.read(1024 * 1024), b""):
                digest.update(block)
        if not isinstance(expected[name], str) or digest.hexdigest().upper() != expected[name].upper():
            raise ValueError(f"诊断包文件不符 {name}")
    data = player.parent / "RTS_Demo_Data"
    if ((data / "revision.txt").read_text(encoding="ascii").strip() != info["commit"]
            or (data / "build-guid.txt").read_text(encoding="utf-8-sig").strip() != info["build"]):
        raise ValueError("诊断包版本或构建标识不符")
    return info


def unavailable_detail(evidence, frames):
    if not isinstance(evidence, dict):
        return "报告未记录具体原因。"
    reason = evidence.get("Reason")
    if reason == "NoTotalBatchCounter":
        return "未测。渲染类别中未找到单位为计数的整帧批次计数器。"
    if reason == "DiscoveryFailed":
        return f"未测。枚举计数器失败（{evidence.get('OpenException') or '异常类型未知'}）。"
    if reason == "UnexpectedUnit":
        return "未测。录制器返回的单位与指标不符。"
    if reason == "OpenFailed":
        return f"打开计数器失败（{evidence.get('OpenException') or '异常类型未知'}），无法读取样本数。"
    if reason == "InvalidRecorder":
        return "读取时计数器无效，无法读取样本数。"
    total = evidence.get("TotalSamples")
    if type(total) is int and total >= 0:
        committed = evidence.get("BeforeStop")
        if type(committed) is int and committed >= 0:
            if reason == "SampleCountMismatch":
                return f"停止前应有 {frames} 或 {frames + 1} 个样本，停止时最多新增一个。样本数不符，未检查窗口内的数值。"
            count = evidence.get("NonPositiveSamples")
            if reason == "NonPositiveSamples" and type(count) is int and count > 0:
                return f"未测。正式窗口 {frames} 帧中有 {count} 个样本小于或等于零。"
        if reason == "SampleCountMismatch":
            return f"共收到 {total} 个样本，预期为 {frames} 或 {frames + 1} 个，未检查窗口内的数值。"
        count = evidence.get("NonPositiveSamples")
        if reason == "NonPositiveSamples" and type(count) is int and count > 0:
            return f"共收到 {total} 个样本，末尾 {frames} 帧中有 {count} 个样本小于或等于零。"
    return "报告未记录完整的失败原因。"


def counter_diagnostics(evidence):
    if not isinstance(evidence, dict) or "BeforeStop" not in evidence:
        return []
    lines = []
    if evidence.get("BatchDescriptors") or evidence.get("Reason") == "NoTotalBatchCounter":
        names = "、".join(evidence.get("BatchDescriptors") or []) or "无"
        lines.append(f"  - 枚举到的批次相关项为 {names}。")
    before, total = evidence["BeforeStop"], evidence["TotalSamples"]
    if before >= 0:
        detail = f"停止前 {before} 个样本，停止后 {total} 个样本"
        if total > 0:
            detail += f"，原始首尾值为 {evidence['FirstValue']}、{evidence['LastValue']}"
        if evidence["WindowStart"] >= 0:
            detail += (f"，正式窗口从下标 {evidence['WindowStart']} 开始，"
                       f"首尾值为 {evidence['WindowFirst']}、{evidence['WindowLast']}")
        lines.append(f"  - {evidence['Marker']}（{evidence['Unit']}）{detail}。")
    return lines


def summarize(raw, info):
    frames = raw["TankFrames"]
    if (raw["Revision"] != info["commit"] or raw["BuildGuid"] != info["build"]
            or raw["Status"] not in ("Observed", "Unavailable") or raw["ExitCode"] != 0
            or raw["Scenario"] != "Tank1000" or raw["View"] != "Mid" or raw["Seed"] != 42
            or raw["MidTankUnitId"] != 111 or raw["Map"] != "TwinStraits" or raw["Mode"] != "TankDiagnostic"
            or raw["ActualWidth"] != 2560 or raw["ActualHeight"] != 1600 or raw["TankViewSize"] != 22.5
            or raw["RequestedSeconds"] != 30 or not 30 <= raw["WallElapsedSeconds"] < 90
            or not 90 <= raw["MinTankPixels"] <= raw["MaxTankPixels"] < 210
            or frames <= 0 or frames != len(raw["FrameSamples"]) or not raw["TickSamples"]
            or any(raw[k] != 1000 for k in ("TargetUnits", "SpawnUnits", "FirstTickPopulation",
                                             "MinLiveMobileUnits", "MaxLiveMobileUnits", "MinMidTanks"))
            or any(t["LiveMobileUnits"] != 1000 or t["Land"] != 1000 or t["ShotsFired"] or t["MovedUnits"]
                   for t in raw["TickSamples"])):
        raise ValueError("诊断包、实际负载、中景机位或采样窗口不符")
    lines = ["# 千辆 T1 轻型坦克（111）中景诊断", "",
             "本次使用开发构建，仅供合批可行性诊断，不能用作正式性能成绩。",
             f"提交 {info['commit']}，构建 {info['build']}。共 {frames} 帧，每帧均有 1,000 辆中景坦克完整入镜。",
             "两个指标均覆盖整帧内的场景提交，包含环境和界面。单次观察无法判定合批收益。"]
    missing = False
    for key, marker, label, unit in (
            ("MainThreadSubmitMs", "Inl_ScriptableRenderContext.Submit", "主线程提交耗时", "毫秒"),
            ("BatchesPerFrame", "Batches Count", "整帧批次数", "批")):
        values = raw[key]
        evidence = raw.get(key + "Evidence")
        if marker in raw["UnavailableMetrics"] and values == []:
            detail = unavailable_detail(evidence, frames)
            actual = (evidence.get("Marker") if isinstance(evidence, dict) else None) or marker
            lines.append(f"- {label}不可用（{actual}）。{detail}")
            missing = True
        elif (marker in raw["UnavailableMetrics"] or len(values) != frames
              or any(type(v) not in (int, float) or not math.isfinite(v) or v <= 0
                     or (key == "BatchesPerFrame" and type(v) is not int) for v in values)):
            raise ValueError(f"{label}样本不完整或数值异常")
        else:
            if isinstance(evidence, dict) and "BeforeStop" in evidence:
                before = evidence["BeforeStop"]
                if key == "BatchesPerFrame":
                    valid_counter = (evidence.get("Marker") in ("Batches Count", "Total Batches Count")
                                     and evidence.get("Unit") == "Count")
                else:
                    valid_counter = evidence.get("Marker") == marker and evidence.get("Unit") == "TimeNanoseconds"
                if (before not in (frames, frames + 1) or evidence.get("TotalSamples") not in (before, before + 1)
                        or evidence.get("WindowStart") != before - frames or evidence.get("NonPositiveSamples") != 0
                        or evidence.get("Reason") or not valid_counter):
                    raise ValueError(f"{label}计数器或窗口证据不符")
            p95 = sorted(values)[math.ceil(.95 * frames) - 1]
            lines.append(f"- {label}中位数 {median(values):.3f} {unit}，第 95 百分位 {p95:.3f} {unit}。")
        lines.extend(counter_diagnostics(evidence))
    if missing != (raw["Status"] == "Unavailable"):
        raise ValueError("指标可用性与报告状态不符")
    return "\n".join(lines) + "\n", missing


def run(args):
    if (not args.player or not args.out or args.level or args.repeat or args.archive or args.baseline
            or args.checks or args.report_only or args.reuse or args.filter != "." or args.limit is not None
            or args.seed not in (None, 42)):
        raise ValueError("千辆中景采样只接受 --player、--out 和时间预算，固定种子 42，不重复运行")
    minutes = args.budget_minutes if args.budget_minutes is not None else 5
    if not 3 <= minutes <= 20:
        raise ValueError("千辆中景采样预算应为 3 至 20 分钟")
    player, out = args.player.resolve(), args.out.resolve()
    if out.parent != (ROOT / "Builds/Benchmarks").resolve() or out.exists():
        raise ValueError("请使用 Builds/Benchmarks 下尚未创建的规格目录")
    if (player.parent.parent.parent != (ROOT / "Builds/Diagnostics").resolve()
            or not player.parent.parent.name.startswith("tank-")
            or player.parts[-2:] != ("Windows", "RTS_Demo.exe")):
        raise ValueError("须指定 Builds/Diagnostics/tank-<规格>/Windows 下的开发诊断包")
    report = out / "report.json"
    cmd = [str(player), "-benchmark4v4", "-scenario", "Tank1000", "-targetUnits", "1000",
           "-spawnUnits", "1000", "-view", "Mid", "-map", "TwinStraits", "-seed", "42",
           "-width", "2560", "-height", "1600", "-duration", "30", "-timeoutSeconds", "90",
           "-report", str(report), "-logFile", str(out / "player.log")]
    print(f"单场 1,000 辆 T1 轻型坦克（111），固定中景，预热 10 秒，采样 30 秒，总预算 {minutes} 分钟。")
    print("仅供合批可行性诊断，不能用作正式性能成绩。")
    print(subprocess.list2cmdline(cmd))
    if args.dry_run or args.list:
        print("仅预览，执行前另核专项授权和诊断包清单。")
        return 0
    start = time.time()
    deadline = spec_budget.require("benchmark")
    if start + minutes * 60 > deadline + 2:
        raise ValueError("计划超过已登记的专项时限")
    deadline = min(deadline, start + minutes * 60)
    info = diagnostic(player)
    if deadline - time.time() < 120:
        raise ValueError("核验诊断包后已不足以完成一次采样和交接")
    out.mkdir(parents=True, exist_ok=False)
    receipt = dict(purpose="phase2-tank", development=True, command=cmd,
                   revision=info["commit"], build=info["build"], deadline=deadline)
    audit = out / "run.json"
    audit.write_text(json.dumps(receipt, indent=2), encoding="utf8")
    code = run_until(cmd, deadline - 15, lambda: False, cwd=ROOT, env=os.environ.copy())
    audit.write_text(json.dumps(dict(receipt, exit=code), indent=2), encoding="utf8")
    if code:
        raise ValueError(f"千辆中景采样退出码 {code}，保留现场")
    text, missing = summarize(json.loads(report.read_text(encoding="utf-8-sig")), info)
    (out / "tank.md").write_text(text, encoding="utf8")
    print(text)
    return int(missing)
