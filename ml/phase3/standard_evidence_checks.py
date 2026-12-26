"""为无对局守卫构造临时受管记录。只替换共用目录位置，Git 对象取自当前仓库。"""
from contextlib import contextmanager
from copy import deepcopy
from datetime import datetime, timezone
from functools import cache
import json
from pathlib import Path
from tempfile import TemporaryDirectory
from unittest.mock import patch

import ai_checks
import atlas_checks as atlas
import budget_policy as policy
import spec_budget as budget
import standard_evidence as evidence
from test_atlas_standard_series import sample
from read_production_demo import VERSIONS, approved, require

SERIES = "local-synthetic-series"
START = 1798286400
TESTED = VERSIONS["rules"]


def write(path, obj):
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(obj), encoding="utf8")


def stamp(seconds):
    return datetime.fromtimestamp(seconds, timezone.utc).isoformat()


def archive(common, parent, job, entries):
    scope = common / "rts-approvals" / parent
    folder = common / "rts-specs" / parent
    kind = job["kind"]
    series = kind == atlas.SERIES
    source = dict(commit=TESTED, path="docs/phase3-rounds.md", quote="第四轮追加授权", dispatch="synthetic")
    write(scope / "scope.json", dict(parent=parent, base=TESTED, since=stamp(START), source=source, jobs=[job]))
    state = policy.approval(folder, budget.git, budget.SHORT, budget.AI, ())
    state.update(runs=[], frozen=START if series else None)
    if series:
        state["revision"] = TESTED
    write(scope / (job["ticket"] + "-1.json"), dict(ticket=job["ticket"], revision=TESTED, attempt=1,
                                                   args=job["args"], approval=state["approval"]))
    for i, refs in enumerate(entries):
        now = START + i * 60 + 1
        run = policy.request(state, job["ticket"], kind, job["args"], TESTED, now, budget.SHORT, budget.AI)
        token = f"{i+1:032x}" if series else "f"*32
        run.update(token=token, root=str(common), command=budget.command(kind, job["args"]),
                   end=now+20, exit=0, interrupted=False)
        state["runs"].append(run)
        name = token if series else datetime.fromtimestamp(now).strftime("%Y%m%d-%H%M%S-%f-focus")
        output = common / "Builds/AI-checks" / name
        output.mkdir(parents=True)
        names = [atlas.TESTS[kind]] if series else evidence.NAMES
        xml = output / (kind + ".xml")
        cases = "".join(f'<test-case fullname="RtsDemo.Tests.{n}" result="Passed"/>' for n in names)
        xml.write_text(f'<test-run total="{len(names)}" passed="{len(names)}" result="Passed" duration="1">'
                       '<test-suite><properties><property name="platform" value="EditMode"/></properties>'
                       + cases + '</test-suite></test-run>', encoding="utf8")
        command = ai_checks.command("EditMode", names, output / kind, None)
        command[2] = str(common)
        stage = dict(name=kind, command=command, exit=0, tests=len(names), nunit_seconds=1)
        report = dict(profile=kind, stages=[stage], passed=True, commit=TESTED, changes="",
                      started=stamp(now), ended=stamp(now+19))
        if series:
            records = output / "records"
            records.mkdir()
            atlas.standard.configure({}, run, records, int((run["deadline"] - atlas.RESERVE) * 1000))
            claim = output / "claimed.json"
            (output / "series.json").rename(claim)
            (records / "progress.log").write_bytes(claim.read_bytes())
            frame = dict(sample(run), **evidence.read(claim))
            write(records / "final.json", frame)
            run.update(records=str(records), final=atlas.evidence(run, records))
            report.update(game=run["game"], final=run["final"])
        write(output / "run.json", report)
        for entry in refs:
            entry.update(ref=parent + "/" + name, token=token, tested=TESTED,
                         sha256=evidence.digest(output / "run.json"), xml_sha256=evidence.digest(xml))
    write(folder / "state.json", state)


@contextmanager
def originals(manifest):
    git = cache(budget.git)
    with TemporaryDirectory() as temp:
        common = Path(temp).resolve()

        def isolated(*args):
            if args == ("rev-parse", "--path-format=absolute", "--git-common-dir"):
                return str(common)
            return git(*args)

        with patch.object(budget, "git", isolated):
            entries = manifest["evidence"]
            controls = dict(ticket="standard-controls", kind="focus", example="合成受控对照", minutes=5,
                            attempts=1, args=[a for name in evidence.NAMES for a in ("--test", name)])
            archive(common, evidence.CONTROLS, controls, [[entries[k] for k in evidence.CHECKS]])
            versions = {k: VERSIONS[k] for k in ("rules", "maps", "baseline")}
            job = dict(ticket="capture", kind=atlas.SERIES, example="合成逐席记录", minutes=75, attempts=1,
                       args=[], versions=dict(versions, tested=TESTED))
            refs = [[entries["natural_finishes"][f"{g['map']}/{g['seed']}/{g['position']}"]]
                    for g in atlas.standard.GAMES]
            archive(common, SERIES, job, refs)
            yield common


def reject(manifest, reason):
    try:
        approved(json.dumps(manifest).encode())
    except ValueError as error:
        require(reason in str(error), f"预期因 {reason} 被拒绝，实际为 {error}")
        return
    raise AssertionError(f"错收 {reason}")


def missing(manifest, common):
    entry = manifest["evidence"]["formal_rules"]
    folder = common / "Builds/AI-checks" / entry["ref"].split("/")[1]
    for path in (folder / "run.json", folder / "focus.xml",
                 common / "rts-specs" / SERIES / "state.json",
                 common / "rts-approvals" / SERIES / "capture-1.json",
                 common / "Builds/AI-checks" / f"{8:032x}" / "records/final.json"):
        original = path.read_bytes()
        path.unlink()
        reject(manifest, path.name)
        path.write_bytes(original)
    stale = deepcopy(manifest)
    old = "210eaf8af1bfe588b8920cb89dc3cc2808c2d78d"
    stale["versions"]["rules"] = old
    for k in evidence.CHECKS:
        stale["evidence"][k]["versions"]["rules"] = old
    for item in stale["evidence"]["natural_finishes"].values():
        item["versions"]["rules"] = old
    reject(stale, "锁定版本")
    xml = folder / "focus.xml"
    xml.write_bytes(xml.read_bytes().replace(b"StandardExpandsAndPowers", b"Other"))
    reject(manifest, "摘要")
    for k in evidence.CHECKS:
        manifest["evidence"][k]["xml_sha256"] = evidence.digest(xml)
    reject(manifest, "测试清单不符")


def trees(manifest):
    # 在查询真实对象后模拟目录树不符，清单和受管记录保持一致。
    git = budget.git
    for directory in ("Map", "AI"):
        def wrong(*args):
            actual = git(*args)
            if args == ("rev-parse", TESTED + ":Assets/RtsDemo/" + directory):
                return VERSIONS["baseline" if directory == "Map" else "maps"]
            return actual

        with patch.object(budget, "git", wrong):
            reject(manifest, "地图、基准 AI")


def mixed(manifest, common):
    state_path = common / "rts-specs" / SERIES / "state.json"
    state = evidence.read(state_path)
    write(state_path, dict(state, runs=state["runs"][:-1]))
    reject(manifest, "不完整")
    bad = deepcopy(state)
    bad["runs"][4]["versions"]["tested"] = VERSIONS["terrain"]
    write(state_path, bad)
    reject(manifest, "受管运行")
    write(state_path, state)
    run = state["runs"][-1]
    path = Path(run["records"]) / "final.json"
    original = evidence.read(path)
    for change, reason in ((dict(finished=False, winner=-1, stop="time_limit"), "自然结束"),
                           (dict(tested=VERSIONS["terrain"]), "末帧"),
                           (dict(seats=original["seats"][:-1]), "启用席")):
        write(path, dict(original, **change))
        reject(manifest, reason)
