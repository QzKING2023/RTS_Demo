"""只读核对旧规则影片和另行采集的逐刻摘要。不会启动对局或摄制。"""
import argparse
import csv
from itertools import zip_longest
import json
import math
from pathlib import Path
import re
import subprocess

BASE = "e59d93051f55792b866bc444f40e487a20739b53"
MAPS = {1: "CanisFjord", 2: "IsisCaldera"}
CAMERA = "frame,tick,x,z,zoom,shot,totalShots,fire,coreDamage".split(",")
DIGEST = "Tick,Match,Space,Seats,Units,Movement,Intel,Economy,Orders,Faction,Combat,Events".split(",")


def require(ok, message):
    if not ok:
        raise ValueError(message)


def read(path):
    value = json.loads(path.read_text(encoding="utf-8-sig"))
    require(isinstance(value, dict), f"{path.name} 格式异常")
    return value


def match(folder, revision, size):
    require(read(folder / "film.json")["revision"] == revision, "影片清单提交不符")
    path = folder / f"{size}v{size}"
    request = read(path / "request.json")
    require(request["Commit"] == revision and request["Exit"] == 0, "运行版本或退出状态不符")
    start, end = read(path / "opening.json"), read(path / "finish.json")
    require(start["Map"] == end["map"] == MAPS[size] and start["Seed"] == end["seed"] == 73
            and start["SeatsPerTeam"] == end["seats"] == end["speed"] == size
            and start["Tick"] == 0 and start["TickRate"] == 30 and start["Scenario"] == "Ordinary"
            and start["Opening"] == "Encounters", "地图、种子、席位、开局或倍速不符")
    require(end["tick"] > 0 and end["frames"] > 0 and end["winner"] in (0, 1), "缺少有效结算")
    start.pop("Match", None)  # ECS 实例句柄不跨世界比较。
    end.pop("build")
    return start, end


def compare_rows(left, right, columns, count, final_tick):
    require(not left.samefile(right), "不能用同一文件对照自身")
    with left.open(encoding="utf-8-sig", newline="") as a, right.open(encoding="utf-8-sig", newline="") as b:
        rows, other = csv.reader(a), csv.reader(b)
        require(next(rows, None) == next(other, None) == columns, "CSV 表头不符")
        total, last = 0, -1
        for i, (old, new) in enumerate(zip_longest(rows, other)):
            require(old and new and len(old) == len(new) == len(columns), f"序号 {i} 缺行或列数异常")
            require(old[0] == str(i), f"序号 {i} 不连续")
            if columns == DIGEST:
                require(all(re.fullmatch("[0-9A-F]{16}", x) for x in old[1:]), f"第 {i} 刻摘要格式异常")
            else:
                tick = int(old[1])
                require(0 <= tick <= final_tick and tick >= last and old[5]
                        and all(math.isfinite(float(x)) for x in old[2:5]), f"第 {i} 帧镜头数据异常")
                last = tick
            if old != new:
                keys = [k for k, x, y in zip(columns, old, new) if x != y]
                raise ValueError(f"序号 {i} 不一致，字段 {', '.join(keys)}")
            total += 1
        require(total == count and (columns == DIGEST or last == final_tick), "未覆盖完整记录")
    return total


def check(action):
    try:
        return "一致", action()
    except FileNotFoundError as error:
        return "未测", f"缺少 {error.filename}"
    except (ValueError, KeyError, TypeError, OSError, csv.Error) as error:
        return "未通过", str(error)


def compare(reference, capture, revision, evidence, size):
    name = f"{size}v{size}"
    def metadata():
        initial, end = match(reference, BASE, size)
        current, finish = match(capture, revision, size)
        require(initial == current, "开局信息不一致")
        require(end == finish, "结算或录像长度不一致")
        return end
    status, end = check(metadata)
    if status != "一致":
        return {"开局与结算": (status, end), "镜头": ("未测", "前置不符"), "模拟": ("未测", "前置不符")}
    def digest():
        paths = []
        for commit in (BASE, revision):
            root = evidence / commit / name
            info = read(root / "source.json")
            require(info["revision"] == commit and info["map"] == MAPS[size] and info["seed"] == 73
                    and info["seats"] == size and info["kind"] == "CaptureBattle"
                    and info["tick"] == end["tick"], "无头摘要来源不符")
            paths.append(root / "ordinary.csv")
        return compare_rows(*paths, DIGEST, end["tick"] + 1, end["tick"])
    camera = check(lambda: compare_rows(reference / name / "camera.csv", capture / name / "camera.csv",
                                        CAMERA, end["frames"], end["tick"]))
    return {"开局与结算": (status, end["tick"]), "镜头": camera, "模拟": check(digest)}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("capture", type=Path)
    parser.add_argument("--commit", required=True)
    parser.add_argument("--evidence", required=True, type=Path)
    args = parser.parse_args()
    if not re.fullmatch("[0-9a-f]{40}", args.commit) or args.commit == BASE:
        parser.error("须指定独立的候选提交全号")
    common = subprocess.check_output(["git", "rev-parse", "--path-format=absolute", "--git-common-dir"],
                                     cwd=Path(__file__).resolve().parent, text=True).strip()
    reference = Path(common).parent / "Builds/Films/Atlas-e59d930-20261223"
    result = {f"{s}v{s}": compare(reference, args.capture, args.commit, args.evidence, s) for s in MAPS}
    print(json.dumps(result, ensure_ascii=False, indent=2))
    return int(any(status != "一致" for row in result.values() for status, _ in row.values()))


if __name__ == "__main__":
    raise SystemExit(main())
