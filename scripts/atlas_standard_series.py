"""首训八局固定顺序和逐席原始记录的验收。"""
import hashlib
import json
import math
from pathlib import Path
import re


START = "ec36892601710b44dc94c84268b8f6d73b492795"
ISIS, FJORD = "IsisCaldera2v2", "CanisFjord1v1"
ANCHORS = {ISIS: {0: [14, 57], 1: [14, 19], 4: [89, 57], 5: [89, 19]},
           FJORD: {0: [13, 27], 4: [70, 32]}}
MAPS = {ISIS: "isis-caldera-phase2-v1.0", FJORD: "canis-fjord-phase2-v1.0"}
GAMES = [dict(map=name, seed=seed, position=side, ticks=90000, seconds=900)
         for name in (ISIS, FJORD) for seed in (17, 73) for side in ("original", "swapped")]


def validate(job):
    versions = job.get("versions")
    if (job.keys() - {"ticket", "kind", "example", "args", "minutes", "attempts", "versions", "until"}
            or job["args"] != [] or job["minutes"] != 75 or job["attempts"] != 1
            or not isinstance(versions, dict) or set(versions) != {"rules", "maps", "baseline", "tested"}
            or not all(re.fullmatch("[0-9a-f]{40}", v) for v in versions.values())):
        raise ValueError("首训八局只接受一次固定清单和完整版本号。")


def verify_versions(versions, base, git):
    rules, tested = versions["rules"], versions["tested"]
    if (base != tested or rules == START or git("rev-parse", rules + "^{commit}") != rules
            or git("rev-parse", tested + "^{commit}") != tested):
        raise ValueError("须指定本轮新冻结的规则与受测提交。")
    git("merge-base", "--is-ancestor", START, rules)
    git("merge-base", "--is-ancestor", rules, tested)
    fixture = "Assets/RtsDemo/Tests/EditMode/AtlasStandardSeriesTests.cs"
    for path in (fixture, fixture + ".meta"):
        git("cat-file", "-e", tested + ":" + path)
    if (git("rev-parse", tested + ":Assets/RtsDemo/Map") != versions["maps"]
            or git("rev-parse", tested + ":Assets/RtsDemo/AI") != versions["baseline"]
            or git("diff", "--name-only", rules, tested, "--", "Assets", ":!Assets/RtsDemo/Tests",
                   "Packages", "ProjectSettings")):
        raise ValueError("地图、基准 AI 或正式规则与受测版本不符。")


def configure(env, run, records, until):
    claim = dict(token=run["token"], segment=run["segment"], until=until,
                 **run["game"], **run["versions"])
    with (records.parent / "series.json").open("x", encoding="utf8") as stream:
        json.dump(claim, stream)
    env["RTS_ATLAS_SERIES_OUT"] = str(records)


def recheck(job, run):
    path = Path(run["records"])
    report = json.loads((path.parent / "run.json").read_bytes())
    if (run["versions"] != job["versions"] or run["revision"] != job["versions"]["tested"]
            or run["end"] >= run["deadline"] or run["final"].get("finished") is not True
            or run["final"]["stop"] != "finished" or run["final"]["sha256"] != digest(path)
            or report["passed"] is not True or report["final"] != run["final"]
            or report["commit"] != run["revision"] or report["game"] != run["game"]
            or path != Path(run["root"]) / "Builds/AI-checks" / run["token"] / "records"):
        raise ValueError("前局版本、期限或逐席证据有变。")


def digest(records):
    return hashlib.sha256((records / "final.json").read_bytes()).hexdigest()


def point(value):
    return isinstance(value, list) and len(value) == 2 and all(math.isfinite(x) for x in value)


def crossing(seat, other, end, products):
    start = seat["spawn"]
    axis = [b - a for a, b in zip(start, other["spawn"])]
    half = sum(d*d for d in axis) / 2

    def progress(p):
        return sum((v - a)*d for v, a, d in zip(p, start, axis))

    for move in seat["advance"]:
        product = products.get(move["sim"])
        if not (product and move["unit"] == product["unit"] and product["delivered"] <= move["depart"]
                and move["role"] == "DirectFrontline"
                and 0 < move["depart"] < move["tick"] <= end and point(move["home"])
                and point(move["away"]) and progress(move["home"]) < half < progress(move["away"])):
            raise ValueError("正面单位跨越半场的轨迹不成立。")
    return bool(seat["advance"])


def settlement(row, winner, tick):
    if row["live"] == 1:
        if (row["team"] != winner or not row["hp"] > 0 or row["lost"] or row["eliminated"]
                or row["lastCore"] or row["lostCore"]):
            raise ValueError("核心存活与结算冲突。")
    elif not (row["live"] == 0 and row["hp"] == 0 and row["core"] == row["lastCore"] == row["lostCore"]
              and 0 < row["lost"] == row["eliminated"] <= tick):
        raise ValueError("核心损失与席位出局不一致。")


def activity(row, end):
    if not any(0 <= d["tick"] <= end and d["actor"] > 0 and d["order"] > 0
               and d["action"] in ("ConstructionOrdered", "ProductionOrdered", "TierRequested")
               for d in row["decisions"]):
        raise ValueError("该席缺少真实下单记录。")
    if (not row["economy"] or row["economy"][-1]["tick"] != end
            or not any(0 < e["tick"] <= end and (e["mined"] > 0 or e["spent"] > 0)
                       for e in row["economy"])):
        raise ValueError("该席缺少实际经济活动或末次记录。")
    previous = 0
    for sample in row["economy"]:
        if not (previous < sample["tick"] <= end and sample["active"] >= 0
                and sample["rate"] >= sample["coreRate"] >= 0):
            raise ValueError("经济样本重复、超出有效窗口或供电不符。")
        previous = sample["tick"]
    for task in row["tasks"]:
        if not (0 <= task["tick"] <= end and task["actor"] > 0 and task["task"]
                and task["action"] == "ObjectiveAssigned" and point(task["goal"])):
            raise ValueError("战术任务缺少执行者或时刻。")


def behavior(rows, winner, tick):
    teams = [dict(mines={}, power=False, minutes=set(), types=set(), crossed=False,
                  engaged=False, coreHit=False) for _ in range(2)]
    upgraded = specialized = False
    owners = {row["core"]: n for n, row in rows.items()}
    weapons = {}
    for n, row in rows.items():
        team = teams[row["team"]]
        end = row["eliminated"] or tick
        activity(row, end)
        team["engaged"] |= row["damageDealt"] > 0
        for e in row["economy"]:
            mines = team["mines"]
            mines[e["tick"]] = mines.get(e["tick"], 0) + e["active"]
            team["power"] |= e["rate"] > e["coreRate"]
        products = {}
        for order in row["completed"]:
            if not (0 < order["tick"] <= end and order["order"] > 0 and order["producer"] > 0):
                raise ValueError("完工记录的时间、订单或生产者无效。")
            kind = order["kind"]
            if kind == "Production" and order["weapon"] in ("Direct", "Indirect", "Beam"):
                if not (0 < order["delivered"] <= order["tick"] and order["sim"] > 0
                        and order["unit"] > 0 and order["sim"] not in owners):
                    raise ValueError("武装交付无效或重复。")
                owners[order["sim"]] = n
                products[order["sim"]] = order
                team["minutes"].add((order["delivered"] - 1) // 1800)
                team["types"].add(order["unit"])
            if kind in ("FactoryUpgrade", "BuildingUpgrade") and order["tier"] in ("T2", "T3"):
                upgraded = True
            if (kind == "CoreSpecialization" and order["producer"] == row["core"]
                    and order["form"] in ("Fortress", "Radar") and order["form"] == row["coreForm"]):
                specialized = True
        team["crossed"] |= crossing(row, rows[n ^ 4], end, products)
        weapons.update(products)

    # 弹道也可能来自固定炮台。已登记的核心和交付单位须与发射席一致。
    for n, row in rows.items():
        team = teams[row["team"]]
        for hit in row["hits"]:
            target = rows[hit["enemy"]]
            source = weapons.get(hit["source"])
            if not (target["team"] != row["team"] and hit["target"] == target["core"]
                    and 0 < hit["tick"] <= (target["lost"] or tick)
                    and hit["source"] > 0 and hit["shot"] > 0
                    and hit["source"] != hit["target"] and hit["damage"] > 0
                    and owners.get(hit["source"], n) == n
                    and (source is None or source["delivered"] <= hit["tick"])
                    and (hit["kind"] == "Projectile" or hit["kind"] == "BeamBody"
                         and source and source["weapon"] == "Beam")):
                raise ValueError("命中缺少有效的敌方目标或伤害来源。")
            team["engaged"] = True
            team["coreHit"] = True
    for i, team in enumerate(teams):
        if not (max(team["mines"].values()) >= 2 and team["power"] and len(team["minutes"]) >= 2
                and len(team["types"]) >= 2 and (team["crossed"] or team["engaged"])):
            raise ValueError(f"队伍 {i} 的采矿、供电、持续武装交付或推进交战证据不足。")
    if not (upgraded and specialized and teams[winner]["crossed"] and teams[winner]["coreHit"]):
        raise ValueError("缺少升阶、专精、胜方越过半场或胜方命中敌方核心的证据。")


def evidence(run, records, frame):
    game = run["game"]
    expected = dict(game, **run["versions"], token=run["token"], segment=run["segment"],
                    mapVersion=MAPS[game["map"]], ruleset="atlas-phase2-rules-v1.0",
                    teacher="atlas-phase2-baseline-teacher-v1.0", tickRate=30, opening="Encounters")
    tick, winner = frame["tick"], frame["winner"]
    if (frame["finished"] is not True or type(tick) is not int or not 0 < tick <= game["ticks"]
            or type(winner) is not int or winner not in (0, 1) or frame["stop"] != "finished"
            or any(frame[k] != v for k, v in expected.items()) or run["revision"] != frame["tested"]):
        raise ValueError("本局未自然结束，或版本、配置与授权不符。")
    anchors = ANCHORS[game["map"]]
    rows = {r["seat"]: r for r in frame["seats"]}
    if (rows.keys() != anchors.keys() or len(rows) != len(frame["seats"])
            or len({r["core"] for r in rows.values()}) != len(rows)
            or len({tuple(r["spawn"]) for r in rows.values()}) != len(rows)):
        raise ValueError("启用席、核心或出生点重复或缺失。")
    for n, row in rows.items():
        slot = n ^ 4 if game["position"] == "swapped" else n
        if not (row["team"] == n // 4 and row["profile"] == "Standard" and row["faction"] == "Atlas"
                and row["startingMass"] == 210 and row["startingEnergy"] == 720
                and row["original"] == anchors[n] and row["anchor"] == anchors[slot]
                and row["core"] > 0 and point(row["spawn"]) and row["spawn"] == rows[slot]["reference"]):
            raise ValueError("原始席位、基准、锚点或核心实坐标不符。")
        settlement(row, winner, tick)
    if (not any(r["live"] for r in rows.values())
            or max(r["lost"] for r in rows.values() if r["team"] != winner) != tick):
        raise ValueError("胜方没有核心存活，或败方最后一座核心未在终局刻损失。")
    behavior(rows, winner, tick)
    return dict(tick=tick, finished=True, winner=winner, stop="finished", sha256=digest(records))
