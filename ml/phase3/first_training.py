"""只读核对首训清单与受管原件。"""

from pathlib import Path
import re
import subprocess
import sys
from xml.etree.ElementTree import ParseError

sys.path.insert(0, str(Path(__file__).resolve().parents[2] / "scripts"))
from standard_evidence import VERSIONS, verify


_PLAN = {
    "train": ("CanisFjord1v1", "Standard", 17),
    "validation": ("CanisFjord1v1", "Defense", 73),
    "test": ("reserved-new-1v1", "Aggro", 101),
}
_ENVIRONMENT = ("rules", "terrain", "maps", "baseline")


def _check_splits(splits: dict) -> list[str]:
    errors = []
    owners = {}
    maps = {name: set() for name in _PLAN}
    if set(splits) != set(_PLAN):
        errors.append("划分必须且只能包含训练、验证和独立测试。")
    for name, (map_id, opponent, seed) in _PLAN.items():
        rows = splits.get(name)
        if not isinstance(rows, list):
            errors.append(f"{name} 缺少开局列表。")
            continue
        expected = [
            dict(map=map_id, opening=seat, opponent=opponent, seed=seed, ancestors=[])
            for seat in ("S1", "S5")
        ]
        if rows != expected and rows != expected[::-1]:
            errors.append(f"{name} 与固定的地图、原位和换位开局、种子或对手不符。")
        for row in rows:
            if not isinstance(row, dict):
                continue
            ancestors = row.get("ancestors")
            if not isinstance(ancestors, list):
                errors.append(f"{name} 缺少种子来源。")
                continue
            for source in [*ancestors, row.get("seed")]:
                if type(source) is not int:
                    errors.append(f"{name} 的种子来源必须为整数。")
                elif source == 42:
                    errors.append(f"{name} 含诊断种子 42 或其派生开局。")
                elif owners.setdefault(source, name) != name:
                    errors.append(f"种子 {source} 同时出现在 {owners[source]} 和 {name}。")
            if isinstance(row.get("map"), str):
                maps[name].add(row["map"])
    if not maps["test"] - maps["train"] - maps["validation"]:
        errors.append("独立测试未留出新地图。")
    return errors


def _record(value) -> dict:
    return value if isinstance(value, dict) else {}


def validate_manifest(manifest: dict) -> list[str]:
    """先列出清单缺项，齐备后再打开原件。"""
    errors = _check_splits(_record(manifest.get("splits")))
    if manifest.get("split_version") != "atlas-production-v1":
        errors.append("首次生产示范的数据划分版本未定或不匹配。")

    versions = _record(manifest.get("versions"))
    environment = {key: versions.get(key) for key in _ENVIRONMENT}
    for key in (*_ENVIRONMENT, "teacher", "protocol"):
        revision = versions.get(key)
        if not isinstance(revision, str) or not re.fullmatch("[0-9a-f]{40}", revision) or revision == "0" * 40:
            errors.append(f"{key} 缺少确定的 Git 版本。")

    evidence = _record(manifest.get("evidence"))

    def require(entry, case, result):
        record = _record(entry)
        ref = record.get("ref")
        if not isinstance(ref, str) or not ref.strip():
            errors.append(f"{case} 缺少证据出处。")
        elif record.get("versions") != environment or record.get("case") != case:
            errors.append(f"{case} 的证据版本或适用范围不符。")
        elif record.get("result") != result:
            errors.append(f"{case} 未证实 {result}。")

    for case in ("formal_rules", "legal_observation", "baseline_play"):
        require(evidence.get(case), case, "verified")
    finishes = _record(evidence.get("natural_finishes"))
    for map_id in ("CanisFjord1v1", "IsisCaldera2v2"):
        for seed in (17, 73):
            for position in ("original", "swapped"):
                case = f"{map_id}/{seed}/{position}"
                require(finishes.get(case), case, "natural")
    if versions != VERSIONS:
        errors.append("生产示范清单与锁定版本不符。")
    if not errors:
        import spec_budget
        try:
            verify(evidence, spec_budget.git)
        except (OSError, ValueError, KeyError, TypeError, IndexError, ParseError, subprocess.CalledProcessError) as exc:
            errors.append(f"首训原件未通过核对。{exc}")
    return errors
