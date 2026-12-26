"""从共用工时记录定位原件，复核首训的受控对照和新版八局。"""
from datetime import datetime
import hashlib
import json
from pathlib import Path
import re

import atlas_checks as atlas
import budget_policy as policy

VERSIONS = dict(
    rules="5c5418d2cc3d528fa9267581396da50d8d8d8d8c",
    terrain="de8587c99dd92711379100aa8d8e8b10b2acae9e",
    maps="6cd5423c16ec02695a641d2506b612ccf0b0bae9",
    baseline="82c418959bcb9b3a6e216369ccbd0ee1513a2329",
    teacher="7b654fc7cc2086283fd29baa811dc6467a134086",
    protocol="37979a8cef1ea7f24f0d26c9f99d948542eda3e2",
)
CONTROLS = "local-phase3-standard-controls"
CHECKS = ("formal_rules", "legal_observation", "baseline_play")
NAMES = ["AtlasTrainingReadinessTests." + method for method in (
    "FormalRosterAndStreamingCosts", "RetoolAndCoreLossReplayExactly", "PublicTerrainAndDepositsMatch",
    "HiddenEnemiesCannotChangeDecisions", "HiddenMineOwnerCannotChangeDecisions",
    "StandardExpandsAndPowers", "StandardProducesAndAdvancesTech", "StandardUsesFactionAndAttacksCore")]
FORMAL = ("Assets", ":!Assets/RtsDemo/Tests", "Packages", "ProjectSettings", "ml/phase3/production_record.py")


def unique(pairs):
    data = dict(pairs)
    if len(data) != len(pairs):
        raise ValueError("证据含重复字段。")
    return data


def read(path):
    if path.resolve() != path:
        raise ValueError(f"证据路径重定向 {path}")
    return json.loads(path.read_bytes(), object_pairs_hook=unique)


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def check_sources(git):
    rules = VERSIONS["rules"]
    git("merge-base", "--is-ancestor", rules, "HEAD")
    if git("diff", "--name-only", rules, "HEAD", "--", *FORMAL):
        raise ValueError("当前正式文件与冻结规则不符。")
    sources = dict(terrain=["Assets/RtsDemo/Map"], teacher=["Assets/RtsDemo/AI/AtlasProductionTeacher.cs"],
                   protocol=["Assets/RtsDemo/AI/AtlasProductionRecord.cs", "ml/phase3/production_record.py"])
    for key, paths in sources.items():
        revision = VERSIONS[key]
        git("merge-base", "--is-ancestor", revision, rules)
        if git("diff", "--name-only", revision, rules, "--", *paths):
            raise ValueError(f"{key} 与沿用的文件版本不符。")


def managed(common, parent, kind, git):
    import spec_budget as budget

    folder = common / "rts-specs" / parent
    state = read(folder / "state.json")
    scope = policy.approval(folder, git, budget.SHORT, budget.AI, ())
    if any(state[k] != v for k, v in scope.items()):
        raise ValueError("受管记录与授权不符。")
    (ticket,) = state["jobs"]
    job = state["jobs"][ticket]
    series = kind == atlas.SERIES
    runs = state["runs"]
    if job["kind"] != kind or len(runs) != (8 if series else 1):
        raise ValueError("受控对照或八局受管记录不完整。")
    tested = runs[0]["revision"]
    git("merge-base", "--is-ancestor", state["base"], tested)
    if series:
        if (job["versions"] != dict(tested=tested, **{k: VERSIONS[k] for k in ("rules", "maps", "baseline")})
                or git("diff", "--name-only", VERSIONS["rules"], tested, "--", "ml/phase3/production_record.py")
                or not state["start"] <= state["frozen"] <= runs[0]["start"]):
            raise ValueError("八局未使用同一冻结版本。")
    else:
        if ticket != "standard-controls" or job["args"] != [v for name in NAMES for v in ("--test", name)]:
            raise ValueError("受控对照必须覆盖指定八项。")
        git("merge-base", "--is-ancestor", VERSIONS["rules"], tested)
        if (git("rev-parse", tested + "^{commit}") != tested
                or git("diff", "--name-only", VERSIONS["rules"], tested, "--", *FORMAL)
                or git("diff", "--name-only", VERSIONS["rules"], tested, "--",
                       "Assets/RtsDemo/Tests/EditMode/AtlasTrainingReadinessTests.cs")):
            raise ValueError("受控对照与冻结规则或夹具不符。")
    permit = read(common / "rts-approvals" / parent / f"{ticket}-1.json")
    expected = dict(ticket=ticket, attempt=1, revision=tested, approval=state["approval"], args=job["args"])
    if any(permit[k] != v for k, v in expected.items()):
        raise ValueError("受测提交或执行凭据不符。")
    previous = state["start"]
    for index, run in enumerate(runs):
        # 短测在定稿前执行。归档时父表可能已经定稿。
        prior = dict(state, runs=runs[:index], frozen=state["frozen"] if series else None)
        request = policy.request(prior, ticket, kind, job["args"], tested, run["start"], budget.SHORT, budget.AI)
        if (any(run[k] != v for k, v in request.items()) or run["root"] != runs[0]["root"]
                or not previous <= run["start"] <= run["end"] < run["deadline"]
                or run["exit"] != 0 or run["interrupted"] is not False
                or run["command"][1:] != budget.command(kind, job["args"])[1:]
                or not re.fullmatch("[0-9a-f]{32}", run["token"])):
            raise ValueError("受管运行的版本、命令、顺序、时限或结果不符。")
        previous = run["end"]
    return runs


def report(entry, run, folder, names):
    import ai_checks

    kind = run["kind"]
    meta = read(folder / "run.json")
    xml = folder / (kind + ".xml")
    if (folder.resolve() != folder or xml.resolve() != xml or entry["tested"] != run["revision"]
            or entry["token"] != run["token"] or entry["sha256"] != digest(folder / "run.json")
            or entry["xml_sha256"] != digest(xml)):
        raise ValueError("报告原件、摘要或受测提交不符。")
    (stage,) = meta["stages"]
    summary = ai_checks.read_report(xml, names)
    command = stage["command"]
    if (meta["profile"] != kind or meta["commit"] != run["revision"] or meta["changes"]
            or meta["passed"] is not True or stage["name"] != kind or stage["exit"] != 0
            or any(stage[k] != v for k, v in summary.items())
            or not int(run["start"]) <= policy.timestamp(meta["started"]) <= policy.timestamp(meta["ended"]) <= run["end"]
            or command[:5] != ["unity", "test", run["root"], "--mode", "EditMode"]
            or command[command.index("--filter") + 1] != ai_checks.select(names)
            or command[command.index("--output") + 1] != str(xml)):
        raise ValueError("运行报告与受管记录或 NUnit 原件不符。")
    return meta


def verify(evidence, git):
    check_sources(git)
    common = Path(git("rev-parse", "--path-format=absolute", "--git-common-dir"))
    (control,) = managed(common, CONTROLS, "focus", git)
    entry = evidence[CHECKS[0]]
    parent, name = entry["ref"].split("/")
    if (parent != CONTROLS or not re.fullmatch(r"[0-9]{8}-[0-9]{6}-[0-9]{6}-focus", name)
            or any(evidence[k][field] != entry[field] for k in CHECKS[1:]
                   for field in ("ref", "tested", "token", "sha256", "xml_sha256"))):
        raise ValueError("三项依据必须引用同一次受控对照。")
    stamp = datetime.strptime(name, "%Y%m%d-%H%M%S-%f-focus").timestamp()
    if not control["start"] <= stamp <= control["end"]:
        raise ValueError("受控报告不在登记时段内。")
    report(entry, control, Path(control["root"]) / "Builds/AI-checks" / name, NAMES)

    games = atlas.standard.GAMES
    finishes = evidence["natural_finishes"]
    cases = [f"{g['map']}/{g['seed']}/{g['position']}" for g in games]
    parent = finishes[cases[0]]["ref"].split("/")[0]
    if set(finishes) != set(cases) or not re.fullmatch(r"local-[a-z0-9-]+|[1-9][0-9]*", parent):
        raise ValueError("八局引用不完整或父规格无效。")
    runs = managed(common, parent, atlas.SERIES, git)
    for case, run in zip(cases, runs):
        entry = finishes[case]
        folder = atlas.output_folder(Path(run["root"]), run)
        records = folder / "records"
        if entry["ref"] != parent + "/" + run["token"] or Path(run["records"]) != records:
            raise ValueError(f"{case} 与受管目录不符。")
        meta = report(entry, run, folder, [atlas.TESTS[atlas.SERIES]])
        claim = dict(token=run["token"], segment=run["segment"], **run["game"], **run["versions"],
                     until=int((run["deadline"] - atlas.RESERVE) * 1000))
        with (records / "progress.log").open(encoding="utf-8-sig") as stream:
            opening = json.loads(stream.readline(), object_pairs_hook=unique)
        frame = read(records / "final.json")
        if (read(folder / "claimed.json") != claim or (folder / "series.json").exists()
                or any(opening[k] != v or frame[k] != v for k, v in claim.items())
                or meta["game"] != run["game"] or meta["final"] != run["final"]
                or atlas.evidence(run, records) != run["final"]):
            raise ValueError(f"{case} 领取记录、开局、末帧或摘要不符。")
