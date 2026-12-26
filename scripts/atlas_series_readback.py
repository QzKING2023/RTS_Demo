"""只读 EditMode 临时目录内的合成末帧，不申请或启动对局。"""
import json
from pathlib import Path
import sys

sys.path.insert(0, str(Path(__file__).resolve().parent))
import atlas_checks
import atlas_standard_series as series
from phase3_ml import check_runtime, interpreter


def read_case(records, accept):
    versions = dict(rules="c"*40, maps="d"*40, baseline="e"*40, tested="a"*40)
    run = dict(kind=atlas_checks.SERIES, token="serialization", segment=2, game=series.GAMES[1],
               versions=versions, revision=versions["tested"])
    frame = json.loads((records / "final.json").read_bytes())
    if accept:
        rows = {s["seat"]: s for s in frame["seats"]}
        if (rows[5]["completed"], rows[5]["advance"], rows[5]["tasks"], rows[5]["hits"]) != ([], [], [], []):
            raise AssertionError("未参与生产、推进或命中的席位应保留空列表。")
        if (rows[0]["tasks"][0]["goal"] != [14, 57] or rows[1]["economy"][-1]["mined"] != 60.5
                or any("entity" in s or "start" in s or "observedForm" in s for s in rows.values())):
            raise AssertionError("任务坐标、经济字段或临时字段的序列化不符。")
    expected = dict(tick=3600, finished=True, winner=0, stop="finished", sha256=series.digest(records))
    for check, args in ((atlas_checks.evidence, (run, records)), (series.evidence, (run, records, frame))):
        try:
            result = check(*args)
        except ValueError:
            if accept:
                raise
        else:
            if not accept or result != expected:
                raise AssertionError(f"{check.__module__} 对 {records} 的验收结果异常：{result}")


if __name__ == "__main__":
    config, folder, count = sys.argv[1:]
    check_runtime(*interpreter(Path(config)))
    root = Path(folder)
    read_case(root / "accept" / "records", True)
    for index in range(int(count)):
        read_case(root / f"reject-{index}" / "records", False)
