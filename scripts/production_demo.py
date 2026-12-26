"""首次生产示范的版本核对、同次只读加载与清理后归档。"""
from datetime import datetime
import hashlib
import json
import runpy
import subprocess
import time

import atlas_checks as atlas
import phase3_ml
from budget_policy import DEMO
from standard_evidence import FORMAL, VERSIONS, unique


MANIFEST = "ml/phase3/first_training.json"
READER = "ml/phase3/read_production_demo.py"
FIXTURE = "Assets/RtsDemo/Tests/EditMode/AtlasProductionDemoTests.cs"
URP_SETTINGS = "Assets/Settings/UniversalRenderPipelineGlobalSettings.asset"


def output_folder(root, run):
    # 父子进程按同一份受管记录定位本次目录，不接受命令行或子进程回传的路径。
    if run.get("kind") in atlas.TESTS:
        return atlas.output_folder(root, run)
    stamp = datetime.fromtimestamp(run["start"]).strftime("%Y%m%d-%H%M%S-%f")
    folder = root / "Builds/AI-checks" / f"{stamp}-{DEMO}"
    if folder.resolve() != folder:
        raise ValueError("生产示范输出目录不能重定向。")
    return folder


def urp_path(root):
    path = root / URP_SETTINGS
    if path.resolve() != path or path.stat().st_nlink != 1:
        raise ValueError("URP 设置路径不能重定向或共享文件。")
    return path


def restore_urp(root, run, original):
    """仅恢复生产记录桥已核实的 Unity 写入，保留其他变化供工作树复核。"""
    from phase3_production_bridge import URP_PAIR

    path = urp_path(root)
    generated = path.read_bytes()
    if generated == original:
        return
    if tuple(hashlib.sha256(data).hexdigest() for data in (original, generated)) != URP_PAIR:
        raise ValueError("URP 设置变化与已归档的 Unity 自动写入不符，已保留现场。")
    archive = output_folder(root, run) / "urp-generated.asset"
    with archive.open("xb") as stream:
        stream.write(generated)
    with urp_path(root).open("r+b") as stream:
        if stream.read() != generated:
            raise ValueError("归档期间 URP 设置再次变化，已保留现场。")
        stream.seek(0)
        stream.write(original)
        stream.truncate()


def preflight(root, git):
    if (git("diff", "--name-only", VERSIONS["rules"], "--", *FORMAL)
            or git("diff", "--name-only", "HEAD", "--", MANIFEST, READER, FIXTURE,
                   "ml/phase3/first_training.py", "scripts/standard_evidence.py", "scripts/production_demo.py")):
        raise ValueError("生产代码、协议或签收文件与已提交版本不符。")
    manifest = json.loads((root / MANIFEST).read_bytes(), object_pairs_hook=unique)
    if not isinstance(manifest, dict):
        raise ValueError("生产示范清单必须是 JSON 对象。")
    validate = runpy.run_path(str(root / "ml/phase3/first_training.py"))["validate_manifest"]
    errors = validate(manifest)
    if errors:
        raise ValueError("生产示范清单未通过核对。" + " ".join(errors))
    if manifest["versions"] != VERSIONS:
        raise ValueError("生产示范清单与锁定版本不符。")
    for path in (MANIFEST, FIXTURE, READER):
        source = root / path
        if not source.is_file() or source.resolve() != source or not git("ls-files", "--", path):
            raise ValueError(f"未提交生产示范所需文件 {path}。")
    python, _ = phase3_ml.interpreter(phase3_ml.config_file())
    return python


def readback(root, folder, python, deadline):
    records = folder / "records"
    if records.resolve() != records or not records.is_dir():
        raise ValueError("生产示范记录目录缺失或已重定向。")
    cmd = [str(python), "-I", "-B", "-X", "utf8", READER,
           "--manifest", str(root / MANIFEST), "--records", str(records)]
    remaining = deadline - time.time()
    if remaining <= 0:
        raise TimeoutError("生产示范已到截止时间。")
    output = subprocess.run(cmd, cwd=root, check=True, stdout=subprocess.PIPE,
                            encoding="utf8", timeout=remaining).stdout
    validate_output(output)
    if time.time() >= deadline:
        raise TimeoutError("读回已进入清理时间。")
    with (folder / "readback.pending").open("x", encoding="utf8") as stream:
        stream.write(output)


def validate_output(output):
    result = json.loads(output)
    if not isinstance(result, dict) or result.get("status") != "verified":
        raise ValueError("生产示范未能通过只读加载。")
    counts = [result.get(key) for key in ("train", "validation")]
    samples = result.get("samples")
    if (any(type(count) is not int or count <= 0 for count in counts)
            or not isinstance(samples, list) or len(samples) != sum(counts)
            or any(not isinstance(sample, dict) or not sample for sample in samples)):
        raise ValueError("训练或验证样本数无效，或逐样本清单不完整。")


def publish(root, run, closed):
    """仅由持锁的父进程在确认整个作业退出后调用。"""
    folder = output_folder(root, run)
    pending = folder / "readback.pending"
    report = folder / "run.json"
    archive = folder / "readback.json"
    if pending.resolve() != pending or report.resolve() != report or archive.exists():
        raise ValueError("生产示范暂存文件路径异常或已有归档。")
    validate_output(pending.read_bytes())
    meta = json.loads(report.read_bytes())
    if meta["profile"] != DEMO or meta["commit"] != run["revision"] or meta["passed"] is not False:
        raise ValueError("生产示范报告与本次执行版本不符。")
    meta["passed"] = True
    ready = folder / "run.pending"
    with ready.open("x", encoding="utf8") as stream:
        json.dump(meta, stream, ensure_ascii=False, indent=2)
    if closed() or time.time() >= run["deadline"]:
        raise TimeoutError("生产示范归档前已停止或过期。")
    pending.rename(archive)
    try:
        ready.replace(report)
    except OSError:
        archive.rename(pending)
        raise
