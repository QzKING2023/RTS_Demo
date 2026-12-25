"""阶段 2 内存采样。只通过 benchmark.py 的受管入口调用。"""
import hashlib
import json
import os
from pathlib import Path
import re
import time

import spec_budget
from process_tree import run_until

ROOT = Path(__file__).resolve().parents[1]
NODES = ["Loaded", "Initialized", "CloseCombat", "Settlement", "Rematch"]


def candidate(player):
    bundle = player.parent.parent
    if (bundle.parent != (ROOT / "Builds/Candidates").resolve() or
            player != bundle / "Windows/RTS_Demo.exe"):
        raise ValueError("须指定正式候选目录中的 Windows 独立包")
    info = json.loads((bundle / "build.json").read_text(encoding="utf-8-sig"))
    if (info["development"] is not False or info["exit"] != 0 or info["target"] != "StandaloneWindows64"
            or info["scene"] != "Assets/Scenes/Spectator.unity"
            or not re.fullmatch("[0-9a-f]{40}", info["commit"])
            or not re.fullmatch("[0-9a-f]{32}", info["build"]) or info["build"] == "0" * 32):
        raise ValueError("候选包清单异常")
    files = {f.relative_to(player.parent).as_posix(): f for f in player.parent.rglob("*") if f.is_file()}
    if files.keys() != info["sha256"].keys() or not player.is_file():
        raise ValueError("候选文件清单不符")
    for name, path in files.items():
        digest = hashlib.sha256()
        with path.open("rb") as stream:
            for block in iter(lambda: stream.read(1024 * 1024), b""):
                digest.update(block)
        if digest.hexdigest().upper() != info["sha256"][name].upper():
            raise ValueError(f"候选文件不符 {name}")
    return info


def summarize(raw, info):
    points = raw["MemoryCheckpoints"]
    if (raw["Revision"] != info["commit"] or raw["BuildGuid"] != info["build"]
            or raw["Mode"] != "MemoryCheck" or raw["Scenario"] != "Atlas4v4" or raw["View"] != "Close"
            or raw["Seed"] != 42 or raw["Status"] != "Observed" or raw["ExitCode"] != 0
            or [p["Name"] for p in points] != NODES or points[2]["MobileUnits"] <= 0
            or not points[1]["Tick"] < points[2]["Tick"] < points[3]["Tick"]
            or points[4]["Tick"] != points[1]["Tick"]):
        raise ValueError("候选版本、负载或五节点记录不符")
    lines = ["# 正式候选包内存观察", "", f"提交 {info['commit']}，构建 {info['build']}。",
             f"近景双向交火时观测到的最高机动单位数为 {points[2]['MobileUnits']}。须另核负载是否充分。",
             "各列可能重叠，单位为 MiB。驱动分配估计不能代表独占显存，显存驻留量未测。",
             "", "| 节点 | 刻 | Unity 已分配 | Unity 预留 | 托管堆 | 工作集 | 图形驱动估计 |",
             "| --- | --- | --- | --- | --- | --- | --- |"]
    labels = ["载入", "首局初始化", "近景交火", "结算", "原配置重开"]
    metrics = ["UnityAllocatedBytes", "UnityReservedBytes", "ManagedHeapBytes",
               "WorkingSetBytes", "GraphicsDriverEstimateBytes"]
    samples = [[(p["Memory"] if k in metrics[:3] else p)[k] for k in metrics] for p in points]
    for label, point, values in zip(labels, points, samples):
        cells = [f"{v / 1048576:.2f}" if v > 0 else "不可用" for v in values]
        lines.append(f"| {label} | {point['Tick']} | " + " | ".join(cells) + " |")
    lines.extend(["", "重开与首局初始化的同项差值如下。单次重开无法证明持续泄漏或排除泄漏。"])
    for key, first, last in zip(metrics, samples[1], samples[-1]):
        lines.append(f"- {key} " + (f"{(last-first)/1048576:+.2f} MiB" if min(first,last) > 0 else "不可用"))
    return "\n".join(lines) + "\n"


def run(args):
    if (not args.player or not args.out or args.level or args.repeat or args.archive or args.baseline
            or args.checks or args.report_only or args.reuse or args.filter != "." or args.limit is not None
            or args.seed not in (None, 42)):
        raise ValueError("内存采样只接受独立 --player、--out 和时间预算，固定种子 42，不重复运行")
    minutes = args.budget_minutes if args.budget_minutes is not None else 24
    if not 1 <= minutes <= 25:
        raise ValueError("采样预算应为 1 至 25 分钟")
    player, out = args.player.resolve(), args.out.resolve()
    if out.exists():
        raise ValueError("输出目录必须尚未创建")
    print(f"仅一场阿特拉斯 4v4，种子 42，近景交火至自然结算，原配置仅重开至初始化。上限 {minutes} 分钟。")
    print(f"候选包 {player}，输出 {out}。缺候选或超时不能作为完整样本。")
    if args.dry_run or args.list:
        print("仅预览，实际执行前另核候选清单和已登记预算。")
        return 0
    deadline = min(spec_budget.require("benchmark"), time.time() + minutes * 60)
    info = candidate(player)
    if info["commit"] != spec_budget.git("rev-parse", "HEAD"):
        raise ValueError("正式候选与采样定稿提交不同")
    remaining = int(deadline - time.time()) - 30
    if remaining < 30:
        raise ValueError("校验后剩余时间不足")
    out.mkdir(parents=True, exist_ok=False)
    report = out / "report.json"
    cmd = [str(player), "-benchmark4v4", "-memoryCheck", "-atlasScale", "4", "-seed", "42",
           "-view", "Close", "-timeoutSeconds", str(remaining), "-report", str(report),
           "-logFile", str(out / "player.log")]
    receipt = dict(command=cmd, revision=info["commit"], build=info["build"])
    audit = out / "run.json"
    audit.write_text(json.dumps(receipt, indent=2), encoding="utf8")
    code = run_until(cmd, deadline - 15, lambda: False, cwd=ROOT, env=os.environ.copy())
    audit.write_text(json.dumps(dict(receipt, exit=code), indent=2), encoding="utf8")
    if code:
        raise ValueError(f"内存采样退出码 {code}，保留现场")
    text = summarize(json.loads(report.read_text(encoding="utf-8-sig")), info)
    (out / "memory.md").write_text(text, encoding="utf8")
    return 0
