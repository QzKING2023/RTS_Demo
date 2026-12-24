"""受管的两版普通对局采集。每个版本只启动一次 EditMode。"""
import hashlib
import json
import os
from pathlib import Path
import re
import subprocess
import time
from zipfile import ZipFile

from .compare import BASE, DIGEST, MAPS, compare_rows, read, require

SPEC = "local-phase2-film-digest-capture"
ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / "Builds/Films" / SPEC
EXPORTER = Path(__file__).with_name("FilmDigestTests.cs")
EDIT = Path("Assets/RtsDemo/Tests/EditMode")
ASSEMBLY = "RtsDemo.Tests.EditMode"
TEST = "FilmDigestTests.CaptureBoth"
LAST = {1: 16317, 2: 26566}
ROW = re.compile(r"\d+(?:,[0-9A-F]{16}){11}\n")
BASE_CSV = {
    1: "5d0ec74fe39659df8d61003ca99aa013cca7c1dfb8e10679e02ce63770134dd3",
    2: "e7acb6c19840d881715600afe46b4b3977d6a6ac9d4e5020e3a0ec9b95cf7243",
}
UNITY_ERROR = re.compile(rb"error CS\d+|Aborting batchmode|^(\w*Exception:|Error:|Fatal error|Shader error )",
                         re.I | re.M)


def log_guard(log, closed):
    offset = 0

    def cancelled():
        nonlocal offset
        if closed.exists():
            return True
        if log.is_file():
            with log.open("rb") as stream:
                stream.seek(offset)
                chunk = stream.read()
                # 保留未换行的尾段，避免分两次写入的报错被漏掉。
                offset += chunk.rfind(b"\n") + 1
                require(not UNITY_ERROR.search(chunk), f"Unity 报错，详见 {log}")
        return False
    return cancelled


def parent(git):
    require(git("branch", "--show-current") == "QzKING2023/phase2", "仅限阶段 2 父分支")
    require(not git("status", "--porcelain", "--untracked-files=all"), "父工作树有未提交的变更")
    require(not (ROOT / "Temp/UnityLockfile").exists(), "父工程正被 Unity 占用")
    head = git("rev-parse", "HEAD")
    require(re.fullmatch("[0-9a-f]{40}", head) and head != BASE, "需要独立的候选提交")
    return head


def save(path, value):
    with path.open("x", encoding="utf8") as stream:
        json.dump(value, stream, ensure_ascii=False, indent=2)


def restore(archive, project, revision, exporter):
    project.mkdir()
    with ZipFile(archive) as source:
        require(source.comment == revision.encode(), "Git 归档提交不符")
        for name in source.namelist():
            path = project / name
            require(path.resolve().is_relative_to(project) and len(str(path)) < 260,
                    f"归档路径越界或过长 {name}")
        source.extractall(project)
    assembly = read(project / EDIT / (ASSEMBLY + ".asmdef"))
    require(assembly["name"] == ASSEMBLY and assembly["includePlatforms"] == ["Editor"]
            and "RtsDemo.Tests.Support" in assembly["references"], "测试程序集不符")
    target = project / EDIT / EXPORTER.name
    with target.open("xb") as stream:
        stream.write(exporter)
    require(target.read_bytes() == exporter, "导出器内容不符")


def records(folder, revision, sha):
    results = {}
    for size, last in LAST.items():
        path = folder / f"{size}v{size}"
        info = read(path / "source.json")
        opening = read(path / "opening.json")
        require(info["revision"] == revision and info["exporterSha256"] == sha
                and info["kind"] == "CaptureBattle" and info["finished"] is True
                and info["tick"] == last and info["winner"] in (0, 1)
                and info["map"] == opening["Map"] == MAPS[size]
                and info["seed"] == opening["Seed"] == 73
                and info["seats"] == opening["SeatsPerTeam"] == size
                and info["scenario"] == opening["Scenario"] == "Ordinary"
                and info["opening"] == opening["Opening"] == "Encounters"
                and info["tickRate"] == opening["TickRate"] == 30 and opening["Tick"] == 0,
                f"{path} 开局或结算凭据不符")
        csv = path / "ordinary.csv"
        with csv.open(encoding="utf-8-sig") as rows:
            require(rows.readline() == ",".join(DIGEST) + "\n", "摘要表头不符")
            for tick in range(last + 1):
                row = rows.readline()
                require(row.startswith(f"{tick},") and ROW.fullmatch(row), f"{path} 第 {tick} 刻缺失或格式异常")
            require(not rows.readline(), "终局后仍有记录")
        results[size] = (info["winner"], info["shots"])
    return results


def reuse_reference(out, sha, first, dry_run):
    source = OUT / BASE
    last = {str(size): tick for size, tick in LAST.items()}
    request = read(source / "request.json")
    checked = read(source / "checked.json")
    require(source.resolve() == source and request["spec"] == SPEC and request["revision"] == BASE
            and request["exporterSha256"] == sha == "d2b8c5124a824e93ea928e0ca5d2ef0448385316450102ebabe3798d7da09481"
            and read(OUT / "comparison.json") == dict(reference=BASE, revision=first, last=last, exporterSha256=sha)
            and read(source / "exit.json")["exit"] == 0 and checked["report"]["tests"] == 1
            and checked["last"] == last, "首轮原版采集来源或导出器不符")
    result = records(source, BASE, sha)
    require(checked["results"] == {str(k): list(v) for k, v in result.items()}, "首轮结算记录不符")
    hashes = {}
    for size in LAST:
        for name in ("ordinary.csv", "opening.json", "source.json"):
            relative = f"{size}v{size}/{name}"
            path = source / relative
            require(path.resolve() == path, "原版证据路径被重定向")
            content = path.read_bytes()
            hashes[relative] = hashlib.sha256(content).hexdigest()
            if name == "ordinary.csv":
                require(hashes[relative] == BASE_CSV[size], "原版逐刻摘要与首轮不符")
            if not dry_run:
                target = out / BASE / relative
                target.parent.mkdir(parents=True, exist_ok=True)
                with target.open("xb") as stream:
                    stream.write(content)
    if not dry_run:
        save(out / BASE / "origin.json", dict(source=str(source), sha256=hashes, exporterSha256=sha))
    return result


def capture(args, environment, read_report):
    import process_tree
    import spec_budget

    require(args.profile == "allies" and not args.play and all(getattr(args, key) is None for key in
            ("test", "out", "case", "seed", "ticks", "scale", "baseline", "candidate")),
            "影片摘要仅允许 allies --film-digests，不能更换对局、用例或输出位置")
    active = spec_budget.active_folder(spec_budget.directory(SPEC))
    recheck = active.name == spec_budget.FILM_NOTE
    out = OUT.with_name(f"{SPEC}-{active.name}") if recheck else OUT
    if not args.dry_run:
        require(os.getenv("RTS_SPEC_ID") == SPEC, "影片采集规格不符")
        deadline = spec_budget.require("allies") - 15
        closed = active / "closed"
    head = parent(spec_budget.git)
    require(not out.exists() and out.resolve() == out, "输出目录已存在或被重定向")
    editor = Path(args.editor or r"D:\Unity\Engine\6000.7.0f1\Editor\Unity.exe")
    require(editor.is_file() and editor.is_absolute(), "未找到 Unity 编辑器，请核对 UNITY_EDITOR_PATH")
    exporter = EXPORTER.read_bytes()
    sha = hashlib.sha256(exporter).hexdigest()
    print(f"{SPEC}，导出器 SHA-256 {sha}，输出 {out}。")
    print("种子 73，天狼星峡湾 1v1 第 0 至 16317 刻，伊西斯火山口湾 2v2 第 0 至 26566 刻。")
    if not args.dry_run:
        out.mkdir(parents=True)
    if recheck:
        print(f"沿用首轮原版 {OUT / BASE}，仅采集候选版。")
        baseline = reuse_reference(out, sha, spec_budget.FILM_FIRST, args.dry_run)
    for index, revision in enumerate((head,) if recheck else (BASE, head), start=int(recheck)):
        # 短目录名给 Windows 下的 Library 和包缓存留出空间。
        project = out / ("a" if index == 0 else "b")
        folder = out / revision
        archive = folder / "source.zip"
        log = folder / "unity.log"
        xml = folder / "result.xml"
        pack = ["git", "archive", "--format=zip", "-0", revision, "Assets", "Packages", "ProjectSettings"]
        unity = [str(editor), "-batchmode", "-nographics", "-projectPath", str(project),
                 "-runTests", "-testPlatform", "EditMode", "-assemblyNames", ASSEMBLY,
                 "-testFilter", "RtsDemo.Tests." + TEST, "-testResults", str(xml), "-logFile", str(log)]
        print(*pack, ">", archive, flush=True)
        print(*unity, flush=True)
        if args.dry_run:
            continue
        start = time.time()
        cutoff = deadline if index else (start + deadline) / 2
        folder.mkdir()
        save(folder / "request.json", dict(revision=revision, exporterSha256=sha, spec=SPEC,
                                           archive=pack, command=unity, start=start, cutoff=cutoff))
        with archive.open("xb") as stream, (folder / "archive.log").open("xb") as errors:
            code = process_tree.run_until(pack, cutoff, closed.exists, cwd=ROOT, stdout=stream, stderr=errors)
        require(code == 0, f"Git 归档失败，退出码 {code}")
        restore(archive, project, revision, exporter)
        require(parent(spec_budget.git) == head and not (project / "Temp/UnityLockfile").exists(),
                "父提交变动或临时工程被占用")
        require(spec_budget.require("allies") > cutoff, "采集时限异常")
        env = environment("allies", "EditMode", folder)
        env.update(RTS_FILM_OUT=str(folder), RTS_FILM_REVISION=revision, RTS_FILM_EXPORTER=sha,
                   RTS_FILM_REFERENCE=str(out / BASE) if index else "")
        cancelled = log_guard(log, closed)
        with (folder / "runner.log").open("xb") as stream:
            code = process_tree.run_until(unity, cutoff, cancelled, cwd=project, env=env,
                                          stdout=stream, stderr=subprocess.STDOUT)
        save(folder / "exit.json", dict(exit=code, seconds=time.time() - start))
        require(code == 0 and not (project / "Temp/UnityLockfile").exists(), f"Unity 退出异常或仍占用工程，退出码 {code}")
        report = read_report(xml, (TEST,))
        require(log.stat().st_size > 0 and not cancelled(), "Unity 日志为空或规格已停止")
        result = records(folder, revision, sha)
        if not index:
            baseline = result
        else:
            require(result == baseline, "两版胜方或射击总数不同")
            for size, last in LAST.items():
                file = Path(f"{size}v{size}/ordinary.csv")
                compare_rows(out / BASE / file, folder / file, DIGEST, last + 1, last)
        save(folder / "checked.json", dict(report=report, results=result, last=LAST))
    if not args.dry_run:
        require(parent(spec_budget.git) == head, "采集期间父提交变动")
        save(out / "comparison.json", dict(reference=BASE, revision=head, last=LAST, exporterSha256=sha))
