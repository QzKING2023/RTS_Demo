"""只读核对天狼星峡湾的开局记录。对局与订单信息用于追踪，不能作为模型输入。"""

import argparse
import hashlib
import json
from pathlib import Path
import sys

if not __package__:
    sys.path.insert(0, str(Path(__file__).resolve().parent))
    from first_training import VERSIONS, validate_manifest
    from production_record import decode_record
else:
    from .first_training import VERSIONS, validate_manifest
    from .production_record import decode_record


SOURCE = "RtsDemo.AI.AtlasProductionTeacher"


def require(ok, reason):
    if not ok:
        raise ValueError(reason)


def unique(pairs):
    obj = dict(pairs)
    require(len(obj) == len(pairs), "重复字段")
    return obj


def digest(data):
    return hashlib.sha256(data).hexdigest()


def approved(raw):
    manifest = json.loads(raw.decode("utf-8"), object_pairs_hook=unique)
    errors = validate_manifest(manifest)
    require(not errors, "；".join(errors))
    return manifest


def openings(manifest):
    for split in ("train", "validation"):
        for row in manifest["splits"][split]:
            match = f"{row['map']}-{row['seed']}-{row['opponent']}-{row['opening']}"
            yield match, split, row


def teacher(view, ids):
    # 按冻结的 AtlasProductionTeacher 重放，只接受合法观察和原候选。
    deficit = False
    for kind in ("mass", "energy"):
        net = view[kind + "Generation"] - view[kind + "Spent"]
        if view[kind + "Stored"] <= 0 and net <= 0:
            return 0
        deficit |= net < 0
    preferred = 113 if deficit else 111
    return preferred if preferred in ids else ids[0]


def read_opening(manifest, fingerprint, match, split, opening, data, proof):
    meta = json.loads(proof.decode("utf-8"), object_pairs_hook=unique)
    numeric = ("rows", "seat", "firstTick", "tick", "factory", "order", "product")
    require(set(meta) == {"manifest", "match", "split", "sha256", "kind", *numeric}, "订单凭据字段不符")
    seat = {"S1": 0, "S5": 4}[opening["opening"]]
    lines = data.decode("utf-8").splitlines()
    require(lines and len(lines) == meta["rows"], "记录缺行或多行")
    require(meta["manifest"] == fingerprint and meta["sha256"] == digest(data), "清单或原始记录已改变")
    require(meta["split"] == split and meta["match"] == match and meta["kind"] == "Production",
            "开局或订单类型不符")
    for key in numeric:
        require(type(meta[key]) is int and meta[key] >= 0, f"订单字段错误 {key}")
    require(meta["seat"] == seat and meta["factory"] and meta["firstTick"], "工厂归属错误")
    for number, line in enumerate(lines, 1):
        row = decode_record(line)
        require(row["rules"] == VERSIONS["rules"] and row["policy"] == VERSIONS["teacher"]
                and row["map"] == opening["map"] + "@" + VERSIONS["maps"]
                and row["split"] == manifest["split_version"], "生产记录版本不符")
        require(row["match"] == match and row["seat"] == seat and row["factory"] == meta["factory"]
                and row["ownerVersion"] == 1 and row["source"] == SOURCE, "生产决定归属错误")
        require(row["sequence"] == number and row["tick"] == meta["firstTick"] + number - 1,
                "生产记录重复或不连续")
        if row["observation"]:
            require((row["tick"] - 1) % 15 == 0, "教师在普通生产节拍之外接管")
            ids = row["candidates"]
            require(ids == sorted(ids) and set(ids) <= {111, 113, 123, 124}, "非正式陆军候选")
            require(row["selected"] == [teacher(row["observation"][0], ids)], "教师动作无法重放")
        accepted = False
        if row["status"] == "Submitted":
            require(row["receipt"], "缺少经济回执")
            receipt = row["receipt"][0]
            accepted = receipt["rejection"] == "None"
            require(not accepted or receipt["created"] == [row["order"]], "缺少受理订单")
        require(accepted == (number == len(lines)), "开局应止于第一笔受理订单")
    require(meta["tick"] == row["tick"] and meta["order"] == row["order"]
            and meta["product"] == row["selected"][0], "实际订单与决定不一致")
    return dict(split=split, opening=opening, record=row)


def readback(raw, names, load):
    manifest = approved(raw)
    plan = list(openings(manifest))
    require(set(names) == {name + ext for name, _, _ in plan for ext in (".jsonl", ".json")},
            "开局文件不全或含未批准的文件")
    fingerprint = digest(raw)
    samples = [read_opening(manifest, fingerprint, name, split, opening,
                            load(name + ".jsonl"), load(name + ".json"))
               for name, split, opening in plan]
    counts = {key: sum(s["split"] == key for s in samples) for key in ("train", "validation")}
    return dict(status="verified", samples=samples, **counts)


def main():
    parser = argparse.ArgumentParser(allow_abbrev=False)
    parser.add_argument("--manifest", required=True, type=Path)
    parser.add_argument("--records", required=True, type=Path)
    args = parser.parse_args()
    require(args.manifest.is_absolute() and args.records.is_absolute(), "必须使用绝对路径")
    result = readback(args.manifest.read_bytes(), (p.name for p in args.records.iterdir()),
                      lambda name: (args.records / name).read_bytes())
    print(json.dumps(result, allow_nan=False, separators=(",", ":")))


if __name__ == "__main__":
    main()
