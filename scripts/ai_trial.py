"""只读旧试行记录。新规格统一从 scripts/spec_budget.py 开始。"""
import argparse
from datetime import datetime, timezone
import json
from pathlib import Path
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[1]
STEPS = ("start", "integrated", "tested", "finish")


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
                checkpoint=min(int(elapsed // 3600), 4))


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


def show(log):
    result = record(log, "status", "", "", datetime.now(timezone.utc).timestamp())
    print(f"旧试行记录累计 {result['minutes']} 分钟。已完成的各段用时（分钟）{result['stages']}。"
          f"连续三次未解决的情况累计 {len(result['alerts'])} 次。")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("log", type=Path, help="旧试行记录文件")
    parser.add_argument("event", choices=["status"])
    args = parser.parse_args()
    try:
        show(args.log)
    except (ValueError, KeyError, OSError) as exc:
        sys.exit(str(exc))
