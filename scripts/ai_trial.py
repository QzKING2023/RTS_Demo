"""一份规格一份记录。按实际经过时间检查进度，并记录同一故障的修复尝试。"""
import argparse
from datetime import datetime, timezone
import json
from pathlib import Path
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[1]
STEPS = ("start", "integrated", "tested", "finish")
CHECKS = (
    "核对共用接口和首个可观察行为。",
    "检查集成程度和重复故障。",
    "重估剩余工时，说明偏差和下一次验证。",
    "检查重复试验、尚未缩小的故障和额外材料制作。",
)


def summarize(rows, now):
    times = {r["event"]: r["time"] for r in rows if r["event"] in STEPS}
    elapsed = times.get("finish", now) - times["start"]
    windows = [round((times[b] - times[a]) / 60, 1) for a, b in zip(STEPS, STEPS[1:]) if b in times]
    streak, alerts = {}, []
    for r in rows:
        key = r["fault"]
        if r["event"] == "miss":
            streak[key] = streak.get(key, 0) + 1
            if streak[key] == 3:
                alerts.append(key)
        elif r["event"] in ("recheck", "fixed"):
            streak[key] = 0
    return dict(minutes=round(elapsed / 60, 1), stages=windows, alerts=alerts,
                pending=[k for k, v in streak.items() if v >= 3],
                checkpoint=min(int(elapsed // 3600), len(CHECKS)))


def record(path, event, note, fault, now):
    if event == "start":
        path.parent.mkdir(parents=True, exist_ok=True)
        rows = []
    else:
        rows = [json.loads(line) for line in path.read_text(encoding="utf-8").splitlines()]
        if not rows or rows[0]["event"] != "start" or now < rows[-1]["time"]:
            raise ValueError("缺少开始记录或系统时间倒退")
    if event != "status":
        if not note.strip():
            raise ValueError("请写明工作范围、证据或本次试验结果")
        if event in ("miss", "fixed", "recheck") and not fault.strip():
            raise ValueError("请用 --fault 标明同一故障")
        done = [r["event"] for r in rows if r["event"] in STEPS]
        if "finish" in done or (event in STEPS and event != STEPS[len(done)]):
            raise ValueError("里程碑应依次记录 start、integrated、tested、finish，不可重复")
        commit = subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=ROOT, text=True).strip()
        row = dict(event=event, time=now, commit=commit, note=note, fault=fault)
        with path.open("x" if event == "start" else "a", encoding="utf-8") as f:
            f.write(json.dumps(row, ensure_ascii=False) + "\n")
        rows.append(row)
    return summarize(rows, now)


def show(log, event="status", note="", fault=""):
    result = record(log, event, note, fault, datetime.now(timezone.utc).timestamp())
    print(f"累计 {result['minutes']} 分钟。已完成的各段用时（分钟）{result['stages']}。"
          f"连续三次未解决的情况累计 {len(result['alerts'])} 次。")
    if result["checkpoint"] and event != "finish":
        print(CHECKS[result["checkpoint"] - 1])
    for key in result["pending"]:
        print(f"「{key}」已连续三次未解决。重新核对旧版、首次异常和最小复现场景，写入 recheck。")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("log", type=Path, help="集成负责人维护的本地记录文件")
    parser.add_argument("event", choices=(*STEPS, "status", "note", "miss", "recheck", "fixed"))
    parser.add_argument("note", nargs="?", default="")
    parser.add_argument("--fault", default="")
    args = parser.parse_args()
    try:
        show(args.log, args.event, args.note, args.fault)
    except (ValueError, KeyError, OSError) as exc:
        sys.exit(str(exc))
