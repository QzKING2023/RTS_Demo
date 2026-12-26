"""在同一次受管短测中生成生产记录，并用批准的 Python 读回。"""

from datetime import datetime
import hashlib
import json
import os
from pathlib import Path
import subprocess
import sys
import time
import uuid
import xml.etree.ElementTree as ET

import ai_checks
from ai_checks import ROOT, git
import phase3_ml
from process_tree import run_until
import spec_budget


CANDIDATE = "3d942fd7fac11b82bfbdf6efb0443b0a44111544"
TREES = ("Assets", "Packages", "ProjectSettings", "ml")
URP = ROOT / "Assets/Settings/UniversalRenderPipelineGlobalSettings.asset"
# Unity 退出时清空运行时列表。只处理首轮归档和本轮首次运行完全相同的字节变化。
URP_PAIR = ("60e3030c1bbdb0421a13e60f426f264343fcd11822b8d38d475dac82542b34ef",
            "90d87dc3551bc41cc2d67bc7a1b884bd25fd98d94bb2a1a037847c6837445ae8")
# NUnit 对 int 使用十进制，对枚举使用成员名。括号和限定名由 ai_checks.select 转义。
CASES = {
    f"AtlasProductionRecordTests.ReadBackProduction({product},{status})": (product, status, orders)
    for product, status, orders in ((111, "Submitted", 1), (113, "Submitted", 1),
                                    (0, "Waiting", 0), (65535, "Rejected", 0))
}

# 隔离模式下只补入受测工程，防止同名的已安装包替代工程中的命名空间包。
READ_BACK = """
import importlib.util, runpy, sys
from pathlib import Path
root = Path.cwd()
sys.path[:0] = [str(root), str(root / "scripts")]
import phase3_ml
phase3_ml.check_runtime(*phase3_ml.interpreter(phase3_ml.config_file()))
print(sys.executable, sys.version)
for name in ("ml.phase3.production_record", "ml.phase3.test_production_record"):
    source = Path(importlib.util.find_spec(name).origin).resolve()
    if source != root.joinpath(*name.split(".")).with_suffix(".py"):
        raise ValueError(f"模块来源不符 {source}")
    print(source)
runpy.run_module("ml.phase3.test_production_record", run_name="__main__", alter_sys=True)
"""


def sources():
    head = git("rev-parse", "HEAD")
    return dict(candidate=CANDIDATE, commit=head,
                trees={rev: git("ls-tree", rev, "--", *TREES) for rev in (CANDIDATE, head)},
                script_diff=git("diff", "--name-status", CANDIDATE, head, "--", "scripts"),
                changes=git("status", "--porcelain", "--", *TREES, "scripts"))


def rows(xml, started):
    root = ET.parse(xml).getroot()
    # NUnit 的 UTC 时间精确到秒。复制旧报告也会刷新文件时间。
    stamp = datetime.fromisoformat(root.attrib["start-time"].replace("Z", "+00:00"))
    if stamp.tzinfo is None or not started <= stamp.timestamp() <= time.time():
        raise ValueError("NUnit 开测时间不在本次运行内。")
    cases = {case.attrib["fullname"]: case for case in root.iter("test-case")}
    for name, (product, status, count) in CASES.items():
        full = "RtsDemo.Tests." + name
        data = {}
        for line in cases[full].findtext("output", "").splitlines():
            key, _, value = line.strip().partition(" ")
            if key in ("choice", "decision", "command", "economy", "settled", "busyTick", "busy", "input"):
                if key in data:
                    raise ValueError(f"{full} 重复输出 {key}")
                data[key] = value
        if data["choice"].split()[:2] != [str(product), status]:
            raise ValueError(f"{full} 产品或状态不符")
        decision = json.loads(data["decision"])
        if decision["receipt"]:
            raise ValueError(f"{full} 决策时不应已有经济回执")
        created = []
        if count:
            _, _, order, unit, reason = data["economy"].split()
            receipt, = json.loads(data["settled"])["receipt"]
            created = receipt["created"]
            if int(unit) != product or reason != "None" or created != [int(order)]:
                raise ValueError(f"{full} 经济回执不符")
        elif data.keys() & {"command", "economy", "settled", "busyTick", "busy"}:
            raise ValueError(f"{full} 未提交却有后续生产输出")
        yield dict(case=full, product=product, status=status, submitted_order=decision["order"],
                   economy=data.get("economy"), created=created, added=len(created))


def main() -> int:
    deadline = spec_budget.require("production-bridge")
    if sys.argv[1:] or Path.cwd() != ROOT:
        raise ValueError("必须从工程根目录无参数启动。")
    if (ROOT / "Temp/UnityLockfile").exists():
        raise ValueError("工程已被 Unity 占用。")
    python, _ = phase3_ml.interpreter(phase3_ml.config_file())
    folder = ROOT / "Builds" / "Phase3" / "production-bridge" / uuid.uuid4().hex
    folder.mkdir(parents=True)
    print(folder, flush=True)
    prefix = folder / "production"
    xml = prefix.with_suffix(".xml")
    closed = (spec_budget.directory(os.environ["RTS_SPEC_ID"]) / "closed").exists
    meta = dict(started=ai_checks.stamp(), deadline=deadline, xml=str(xml), passed=False)

    def save():
        meta["remaining_seconds"] = round(deadline - time.time(), 3)
        (folder / "run.json").write_text(json.dumps(meta, ensure_ascii=False, indent=2), encoding="utf-8")

    def launch(label, cmd):
        stage = meta[label] = dict(command=cmd, exit=None, output=label + ".txt")
        save()
        with (folder / stage["output"]).open("xb") as log:
            stage["exit"] = run_until(cmd, deadline, closed, confirm_exit=True, cwd=ROOT,
                                      env=ai_checks.environment("focus", "EditMode", folder),
                                      stdout=log, stderr=subprocess.STDOUT)
        save()
        return stage["exit"]

    try:
        source = meta["source"] = sources()
        if source["changes"] or source["trees"][CANDIDATE] != source["trees"][source["commit"]]:
            raise ValueError("受测源码未提交或与原候选版本不一致。")
        cmd = ai_checks.command("EditMode", tuple(CASES), prefix, None, int(deadline - time.time()))
        original = URP.read_bytes()
        start = int(time.time())
        if xml.exists():
            raise ValueError("报告路径已被占用。")
        code = launch("unity", cmd)
        if code:
            return code
        generated = URP.read_bytes()
        if generated != original:
            pair = tuple(hashlib.sha256(data).hexdigest() for data in (original, generated))
            if pair != URP_PAIR or URP.is_symlink():
                raise ValueError("URP 设置变化与已归档的 Unity 自动写入不符。")
            (folder / "urp-generated.asset").write_bytes(generated)
            meta["urp_sha256"] = pair
            URP.write_bytes(original)
        if xml.resolve() != xml:
            raise ValueError("报告路径指向外部。")
        meta["sha256_before"] = hashlib.sha256(xml.read_bytes()).hexdigest()
        meta["report"] = ai_checks.read_report(xml, CASES)
        meta["rows"] = list(rows(xml, start))
        code = launch("python", [str(python), "-I", "-B", "-u", "-X", "utf8", "-c", READ_BACK,
                                 str(xml), "-v"])
        meta["sha256_after"] = hashlib.sha256(xml.read_bytes()).hexdigest()
        if meta["sha256_after"] != meta["sha256_before"]:
            raise ValueError("读回过程中 XML 已变化。")
        if code:
            return code
        output = (folder / meta["python"]["output"]).read_text(encoding="utf-8")
        if not output.rstrip().endswith("OK") or any(
                name not in output for name in ("test_duplicate_key", "test_unknown_version")):
            raise ValueError("未取得重复键与未知版本检查的通过记录。")
        if sources() != source:
            raise ValueError("受测源码在验证期间发生变化。")
        spec_budget.require("production-bridge")
        meta["passed"] = True
        return 0
    finally:
        save()


if __name__ == "__main__":
    sys.exit(main())
