"""EditMode 共用的只读清单检查和合成反例。守卫不打开正式清单或记录目录。"""

from copy import deepcopy
import json
from pathlib import Path
import sys

HERE = Path(__file__).resolve().parent
sys.path[:0] = [str(HERE), str(HERE.parents[1] / "scripts")]
from phase3_ml import check_runtime, interpreter
from read_production_demo import SOURCE, VERSIONS, approved, digest, openings, readback, require


def encoded(obj):
    return json.dumps(obj).encode("utf-8")


def fixture():
    splits = {}
    for split, name, seed, opponent in (
        ("train", "CanisFjord1v1", 17, "Standard"),
        ("validation", "CanisFjord1v1", 73, "Defense"),
        ("test", "reserved-new-1v1", 101, "Aggro"),
    ):
        splits[split] = [dict(map=name, seed=seed, opponent=opponent, opening=s, ancestors=[])
                         for s in ("S1", "S5")]

    def evidence(case, result):
        environment = {k: VERSIONS[k] for k in ("rules", "terrain", "maps", "baseline")}
        return dict(case=case, result=result, versions=environment)

    cases = {k: evidence(k, "verified") for k in ("formal_rules", "legal_observation", "baseline_play")}
    cases["natural_finishes"] = {}
    for name in ("CanisFjord1v1", "IsisCaldera2v2"):
        for seed in (17, 73):
            for position in ("original", "swapped"):
                case = f"{name}/{seed}/{position}"
                cases["natural_finishes"][case] = evidence(case, "natural")
    return dict(versions=VERSIONS.copy(), split_version="atlas-production-v1", splits=splits, evidence=cases)


def records(manifest):
    files = {}
    for name, split, opening in openings(manifest):
        seat = 0 if opening["opening"] == "S1" else 4
        common = dict(version=1, rules=VERSIONS["rules"], map=opening["map"] + "@" + VERSIONS["maps"],
                      split=manifest["split_version"], policy=VERSIONS["teacher"], source=SOURCE,
                      match=name, ownerVersion=1, factory=6, seat=seat, task="production")
        idle = dict(common, sequence=1, tick=30, status="NotDue", opportunity=False,
                    observation=[], candidates=[], selected=[], reservedMass=0, reservedEnergy=0,
                    order=0, command=[], receipt=[])
        view = dict(massGeneration=5, energyGeneration=10, massSpent=3, energySpent=5,
                    massStored=100, energyStored=200, tier=1, module=1)
        cmd = dict(FactorySimId=6, TargetModule=1, TargetUnitId=111, NewOrderId=7,
                   ExitPosition=dict(x=2, y=4), UpgradeBaseTier=0)
        receipt = dict(tick=31, factory=6, order=7, product=111, rejection="None", created=[7])
        accepted = dict(common, sequence=2, tick=31, status="Submitted", opportunity=True,
                        observation=[view], candidates=[111, 113], selected=[111], reservedMass=6,
                        reservedEnergy=20, order=7, command=[cmd], receipt=[receipt])
        data = encoded(idle) + b"\n" + encoded(accepted) + b"\n"
        files[name + ".jsonl"] = data
        files[name + ".json"] = encoded(dict(
            manifest=digest(encoded(manifest)), match=name, split=split, sha256=digest(data),
            kind="Production", rows=2, firstTick=30, tick=31, factory=6, order=7, product=111, seat=seat))
    return files


def rejects(manifest, files, reason):
    try:
        readback(encoded(manifest), files.keys(), files.__getitem__)
    except ValueError as error:
        require(reason in str(error), f"拒绝原因与预期不符 {error}")
        return
    raise AssertionError(f"错收反例 {reason}")


def evidence_checks(manifest, files):
    for case in ("formal_rules", "legal_observation", "baseline_play"):
        bad = deepcopy(manifest)
        bad["evidence"][case] = None
        rejects(bad, files, case)
    for case in manifest["evidence"]["natural_finishes"]:
        bad = deepcopy(manifest)
        bad["evidence"]["natural_finishes"][case] = None
        rejects(bad, files, case)
    bad = deepcopy(manifest)
    bad["evidence"]["baseline_play"]["versions"]["rules"] = "a" * 40
    rejects(bad, files, "证据版本")
    for key in VERSIONS:
        bad = deepcopy(manifest)
        bad["versions"][key] = "a" * 40
        rejects(bad, files, "版本")


def split_checks(manifest, files):
    for change in (dict(seed=17), dict(ancestors=[17]), dict(ancestors=[42]),
                   dict(opening="S1"), dict(opponent="Standard"), dict(map="reserved-new-1v1")):
        bad = deepcopy(manifest)
        bad["splits"]["validation"][1].update(change)
        rejects(bad, files, "validation")
    bad = deepcopy(manifest)
    bad["splits"]["train"].pop()
    rejects(bad, files, "train")


def record_checks(manifest, files):
    name = next(openings(manifest))[0]
    key, side = name + ".jsonl", name + ".json"
    missing = files.copy()
    del missing[key]
    rejects(manifest, missing, "开局文件")
    idle, chosen = map(json.loads, files[key].splitlines())

    def altered(records, reason, **fields):
        data = b"".join(encoded(row) + b"\n" for row in records)
        proof = dict(json.loads(files[side]), sha256=digest(data), **fields)
        rejects(manifest, {**files, key: data, side: encoded(proof)}, reason)

    altered([chosen], "缺行")
    altered([idle, idle, chosen], "不连续", rows=3)
    altered([idle, chosen], "实际订单", order=8)
    altered([idle, chosen], "归属", seat=4)
    altered([idle, chosen], "凭据字段", controlled=True)
    altered([idle, chosen], "开局或订单", split="validation")
    late = dict(chosen, tick=32, receipt=[dict(chosen["receipt"][0], tick=32)])
    altered([dict(idle, tick=31), late], "普通生产节拍", firstTick=31, tick=32)
    altered([idle, dict(idle, sequence=2, tick=31)], "受理订单")
    altered([idle, dict(chosen, version=2)], "version")
    for key_name in ("rules", "map", "policy", "split"):
        altered([idle, dict(chosen, **{key_name: "old"})], "生产记录版本")
    for change in (dict(match="other"), dict(seat=4), dict(ownerVersion=2), dict(source="Controlled")):
        altered([idle, dict(chosen, **change)], "决定归属")
    altered([idle, dict(chosen, receipt=[])], "缺少经济回执")
    altered([idle, dict(chosen, receipt=[dict(chosen["receipt"][0], tick=30)])], "tick")
    altered([idle, dict(chosen, observation=[dict(chosen["observation"][0], massSpent=8)])], "重放")
    # 一并改写动作、命令、回执、订单凭据和摘要，只有按观察重放才会发现旧动作。
    old = dict(chosen, selected=[113], command=[dict(chosen["command"][0], TargetUnitId=113)],
               receipt=[dict(chosen["receipt"][0], product=113)])
    altered([idle, old], "重放", product=113)


def main(check, config):
    check_runtime(*interpreter(Path(config)))
    if check == "preflight":
        raw = (HERE / "first_training.json").read_bytes()
        manifest = approved(raw)
        print(json.dumps(dict(manifest=digest(raw), rules=VERSIONS["rules"], teacher=VERSIONS["teacher"],
                              map="CanisFjord1v1@" + VERSIONS["maps"], split=manifest["split_version"])))
        return
    import standard_evidence_checks as checks
    manifest = fixture()
    with checks.originals(manifest) as common:
        files = records(manifest)
        result = readback(encoded(manifest), files.keys(), files.__getitem__)
        require(result["train"] == result["validation"] == 2 and len(result["samples"]) == 4, "合成正例不完整")
        if check == "missing":
            evidence_checks(manifest, files)
            checks.missing(manifest, common)
        elif check == "trees":
            checks.trees(manifest)
        elif check == "mixed":
            checks.mixed(manifest, common)
        elif check == "replay":
            split_checks(manifest, files)
            record_checks(manifest, files)
        elif check != "verified":
            guard = {"evidence": evidence_checks, "splits": split_checks, "records": record_checks}[check]
            guard(manifest, files)
    print(check)


if __name__ == "__main__":
    main(*sys.argv[1:])
