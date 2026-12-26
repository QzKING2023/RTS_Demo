"""受管单局的版本、清单和证据约定。锁、进程和计时仍由 spec_budget 管理。"""
import json
import re
import time
import atlas_perf as perf
import atlas_standard_series as standard

DIAGNOSTIC = "atlas-isis-diagnostic"
SEGMENTS = "atlas-segments"
SERIES = "atlas-standard-series"
SEQUENCES = (SEGMENTS, SERIES)
TESTS = {DIAGNOSTIC: "AtlasIsisDiagnosticTests.CaptureOriginal",
         **dict.fromkeys(perf.PARENTS, perf.TEST),
         **dict.fromkeys(perf.DECISIONS, perf.DECISION_TEST),
         SERIES: "AtlasStandardSeriesTests.CaptureOne",
         SEGMENTS: "AtlasSegmentTests.CaptureOne"}
RULES = "210eaf8af1bfe588b8920cb89dc3cc2808c2d78d"
ORIGINAL = "9cff361f0d69b25906fcc60ff3b7a253977e43e8"
RESERVE = 45
CHECKPOINTS = (28000, 30000, 44000, 46000, 50000, 60000)
LISTS = "cores factories engineers forces orders decisions receipts contacts targets movement paths".split()
OBJECTS = ("population", "resources")


def output_folder(root, run):
    if run["kind"] in perf.PARENTS:
        return perf.output(run["game"])
    folder = root / "Builds/AI-checks" / run["token"]
    if folder.resolve() != folder:
        raise ValueError("对局输出目录不能重定向。")
    return folder


def verify_original(git):
    paths = ("Assets", ":!Assets/RtsDemo/Tests", "Packages", "ProjectSettings")
    fixture = "Assets/RtsDemo/Tests/EditMode/AtlasTrainingBaselineTests.cs"
    diagnostic_path = "Assets/RtsDemo/Tests/EditMode/AtlasIsisDiagnosticTests.cs"
    for path in (diagnostic_path, diagnostic_path + ".meta"):
        if not git("ls-files", "--", path):
            raise ValueError(f"尚未纳入原位诊断夹具文件 {path}。")
    if (git("diff", "--name-only", RULES, ORIGINAL, "--", *paths)
            or git("diff", "--name-only", RULES, "HEAD", "--", *paths)
            or git("diff", "--name-only", ORIGINAL, "HEAD", "--", fixture)):
        raise ValueError("正式资源与规则或原基准夹具不符，不能作同版诊断。")


def validate_plan(job):
    if job.get("kind") == SERIES:
        standard.validate(job)
        return
    games = job.get("games")
    if not isinstance(games, list) or not games:
        raise ValueError("分局专项须明确列出每一局。")
    seen = set()
    for game in games:
        if (not isinstance(game, dict) or set(game) != {"scale", "seed", "ticks", "seconds"}
                or not all(type(v) is int for v in game.values())
                or game["scale"] not in (2, 3, 4) or not 1 <= game["seed"] <= 4294967295
                or not 1 <= game["ticks"] <= 216000
                or not RESERVE < game["seconds"] <= job["minutes"] * 60):
            raise ValueError("分局清单只接受固定人数、种子、刻数和单局时限。")
        key = game["scale"], game["seed"]
        if key in seen:
            raise ValueError("同一对局不得重复领取。")
        seen.add(key)


def next_game(job, prior):
    series = job.get("kind") == SERIES
    games = standard.GAMES if series else job["games"]
    if len(prior) >= len(games):
        raise ValueError("分局清单已经用尽。")
    remaining = job["minutes"] * 60
    for index, run in enumerate(prior):
        if (run["segment"] != index + 1 or run["game"] != games[index]
                or run["exit"] != 0 or run["interrupted"] or "final" not in run):
            raise ValueError("前一局不完整或顺序不符，不能继续。")
        elapsed = run["end"] - run["start"]
        if not 0 <= elapsed < min(remaining, games[index]["seconds"]):
            raise ValueError("前一局耗时无效或已经超时。")
        remaining -= elapsed
        if series:
            standard.recheck(job, run)
    game = games[len(prior)]
    seconds = min(game["seconds"], remaining)
    if seconds <= RESERVE:
        raise ValueError("原专项剩余时间不足以写出末帧并退出。")
    details = dict(segment=len(prior) + 1, game=game)
    if series:
        details["versions"] = job["versions"]
    return details, seconds


def clear(env):
    for key in list(env):
        if (key.startswith(("RTS_ATLAS_DIAGNOSTIC_", "RTS_ATLAS_SEGMENT_"))
                or key.upper().startswith(("RTS_ATLAS_SERIES_", "RTS_ATLAS_PERF_", "RTS_ATLAS_DECISION_"))):
            del env[key]


def configure(env, run, records):
    until = int((run["deadline"] - RESERVE) * 1000)
    if until <= time.time() * 1000:
        raise TimeoutError("已进入末帧与清理预留时间。")
    if run["kind"] == DIAGNOSTIC:
        env.update(RTS_ATLAS_DIAGNOSTIC_CHECK="1", RTS_ATLAS_DIAGNOSTIC_OUT=str(records),
                   RTS_ATLAS_DIAGNOSTIC_UNTIL=str(until))
    else:
        if not records.is_absolute() or not records.is_dir() or any(records.iterdir()):
            raise ValueError("分局输出须为已建空目录的绝对路径。")
        if run["kind"] in perf.PARENTS:
            perf.configure(env, run["game"], records, until // 1000)
            return
        if run["kind"] == SERIES:
            standard.configure(env, run, records, until)
            return
        env.update(RTS_ATLAS_SEGMENT_CHECK="1", RTS_ATLAS_SEGMENT_OUT=str(records),
                   RTS_ATLAS_SEGMENT_UNTIL=str(until))
        for name, value in run["game"].items():
            env["RTS_ATLAS_SEGMENT_" + name.upper()] = str(value)


def read_frame(path, limit, checkpoint=None):
    frame = json.loads(path.read_bytes())
    if not isinstance(frame, dict):
        raise ValueError(f"帧记录须为 JSON 对象 {path}")
    tick, finished, winner = frame["tick"], frame["finished"], frame["winner"]
    if (type(tick) is not int or not 0 <= tick <= limit or type(finished) is not bool
            or type(winner) is not int or winner not in ((0, 1) if finished else (-1,))):
        raise ValueError(f"末帧刻数或胜负不符 {path}")
    stop = "finished" if finished else "tick_limit" if tick == limit else "time_limit"
    if checkpoint is not None:
        stop = "checkpoint"
        if tick != checkpoint:
            raise ValueError(f"检查点刻数不符 {path}")
    if frame["stop"] != stop:
        raise ValueError(f"停止原因不符 {path}")
    return frame


def valid_seat(row):
    if (not isinstance(row, dict) or type(row.get("seat")) is not int
            or type(row.get("team")) is not int or row["team"] != row["seat"] // 4):
        return False
    for key in LISTS:
        entries = row.get(key)
        if not isinstance(entries, list) or not all(isinstance(item, dict) for item in entries):
            return False
    return all(isinstance(row.get(key), dict) for key in OBJECTS)


def diagnostic(path, checkpoint=None):
    frame = read_frame(path, 60000, checkpoint)
    seats = frame["seats"]
    if (type(frame["version"]) is not int or frame["version"] != 1
            or frame["map"] != "IsisCaldera2v2" or frame["seed"] != 17
            or frame["position"] != "original" or frame["profile"] != "Standard"
            or not isinstance(seats, list) or len(seats) != 4
            or not all(valid_seat(s) for s in seats)
            or {s["seat"] for s in seats} != {0, 1, 4, 5}):
        raise ValueError(f"诊断版本、对局或逐席字段不符 {path}")
    return frame


def decision_finish(run, records):
    for name in ("final.json", "progress.log", "timings.json"):
        perf.require_file(records / name)
    game = run["game"]
    frame = read_frame(records / "final.json", game["ticks"])
    revision = run["revision"]
    claim = {key: game[key] for key in ("map", "seed", "position", "ticks", "seconds")}
    claim["until"] = int(run["deadline"] - RESERVE) * 1000
    versions = dict.fromkeys(("tested", "rules", "maps", "baseline"), revision)
    match = dict(game=claim, versions=versions, revision=revision, token=revision, segment=1)
    final = standard.evidence(match, records, frame)
    timings = json.loads((records / "timings.json").read_bytes())
    perf.check_fields(timings, dict(revision=revision), "timings.json")
    if timings.keys() != {"revision", "segments"} or not isinstance(timings["segments"], list):
        raise ValueError("终局耗时文件只接受受测版本和分段数组。")
    ticks = [*range(game["segmentTicks"], frame["tick"], game["segmentTicks"]), frame["tick"]]
    segments = []
    for row, tick in zip(timings["segments"], ticks, strict=True):
        if not isinstance(row, dict) or row.keys() != {"tick", "wallMs", "units"}:
            raise ValueError("终局分段只接受刻数、耗时和单位数量。")
        perf.check_fields(row, dict(tick=tick), "终局分段")
        if type(row["units"]) is not int or row["units"] < 0:
            raise ValueError("终局分段的单位数量无效。")
        segments.append(dict(tick=tick, wallMs=perf.milliseconds(row["wallMs"]), units=row["units"]))
    return dict(final, timings=segments)


def evidence(run, records):
    if run["kind"] == perf.FINISH:
        return decision_finish(run, records)
    if run["kind"] in perf.PARENTS:
        return perf.evidence(run["game"])
    path = records / "final.json"
    if run["kind"] == SERIES:
        return standard.evidence(run, records, read_frame(path, run["game"]["ticks"]))
    if run["kind"] == DIAGNOSTIC:
        frame = diagnostic(path)
        if not (records / "events.log").is_file():
            raise ValueError("缺少事件记录。")
        for tick in CHECKPOINTS:
            if tick <= frame["tick"]:
                point = diagnostic(records / f"tick-{tick}.json", tick)
                if tick == frame["tick"] and point != dict(frame, stop="checkpoint"):
                    raise ValueError(f"第 {tick} 刻的检查点与末帧不一致。")
    else:
        game = run["game"]
        frame = read_frame(path, game["ticks"])
        if (any(frame[key] != value for key, value in game.items())
                or not re.fullmatch(str(frame["tick"]) + r"(,[0-9A-F]{16}){11}", frame["digest"])):
            raise ValueError("末帧与登记对局或逐类状态摘要不符。")
    if frame["stop"] == "time_limit" and time.time() * 1000 < int((run["deadline"] - RESERVE) * 1000):
        raise ValueError("尚未到达预留末帧的时间。")
    return {key: frame[key] for key in ("tick", "finished", "winner", "stop")}


def write_report(folder, meta, run=None, closed=None):
    payload = json.dumps(meta, ensure_ascii=False, indent=2, allow_nan=False)
    pending = folder / "run.pending"
    with pending.open("x", encoding="utf8") as stream:
        stream.write(payload)
    if run is not None and (closed() or not run["start"] <= time.time() < run["deadline"]):
        pending.unlink()
        raise TimeoutError("对局归档前已停止或时间无效。")
    pending.replace(folder / "run.json")


def publish(root, run, closed):
    """只有父进程确认清理、工作树和凭据后，才验收本局。"""
    folder = output_folder(root, run)
    records = folder / "records"
    final = evidence(run, records)
    report = folder / "run.json"
    meta = json.loads(report.read_bytes())
    if run["kind"] in (SERIES, *perf.PARENTS) and (meta["game"] != run["game"] or meta["changes"]):
        raise ValueError("专项报告与对局配置或干净工作树不符。")
    if meta["profile"] != run["kind"] or meta["commit"] != run["revision"] or meta["passed"] is not False:
        raise ValueError("对局报告与本次运行不符。")
    write_report(folder, dict(meta, passed=True, final=final), run, closed)
    run.update(final=final, records=str(records))
    return meta
