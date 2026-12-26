"""阶段三的两个专项共用工时记录与 Windows 作业对象。"""
import json
import os
from pathlib import Path
import runpy
import subprocess
import sys
import time


SCRIPTS = Path(__file__).resolve().parent
PROGRAMS = {"ml-train": "phase3_train.py", "ml-interact": "phase3_interact.py"}


def interpreter(config):
    python = Path(config.read_text(encoding="utf-8-sig").strip())
    if os.name != "nt" or not python.is_absolute() or not python.is_file():
        raise ValueError(f"请在 {config} 指定阶段三专用 Python 的绝对路径。")
    root = python.parent.parent
    if python != root / "Scripts" / "python.exe" or python.resolve() != python:
        raise ValueError("本机配置必须直接指向虚拟环境的 Scripts/python.exe。")
    settings = {}
    for line in (root / "pyvenv.cfg").read_text(encoding="utf-8").splitlines():
        key, _, value = line.partition("=")
        settings[key.strip().lower()] = value.strip()
    if settings.get("include-system-site-packages", "").lower() != "false":
        raise ValueError("虚拟环境必须隔离系统包。")
    home = Path(settings.get("home", ""))
    if not home.is_absolute():
        raise ValueError("pyvenv.cfg 缺少基础环境的绝对路径。")
    return python, home


def check_runtime(python, home):
    if (Path(sys.executable).resolve() != python or Path(sys.prefix).resolve() != python.parents[1]
            or sys.prefix == sys.base_prefix or Path(sys.base_prefix).resolve() != home):
        raise ValueError("子进程解释器、虚拟环境或基础环境与批准配置不符。")


def config_file():
    from spec_budget import git

    return Path(git("rev-parse", "--path-format=absolute", "--git-common-dir")) / "phase3-ml-python.txt"


def command(kind, args):
    if args:
        raise ValueError("训练和交互专项均不接受附加参数。")
    program = SCRIPTS / PROGRAMS[kind]
    if not program.is_file():
        raise ValueError(f"缺少正式程序 {program.name}，不能启动 {kind}。")
    python, _ = interpreter(config_file())
    return [str(python), "-I", "-B", "-u", "-X", "utf8", str(SCRIPTS / "phase3_ml.py"), kind]


def execute(folder, cmd, run, closed, env):
    from process_tree import run_until

    archive = folder / run["archive"]
    archive.mkdir()
    with (archive / "process.log").open("xb") as log:
        code = run_until(cmd, run["deadline"], closed, cwd=SCRIPTS.parent, env=env,
                         stdout=log, stderr=subprocess.STDOUT, confirm_exit=True)
    # 等整个作业退出后才允许交付。超时、手动关闭和异常只留下未完成目录。
    if code != 0:
        return code
    marker = archive / "returned"
    if not marker.is_file() or marker.read_text(encoding="ascii") != run["token"]:
        raise ValueError("未确认正式程序正常返回整数 0，保留未完成的输出。")
    if closed() or time.time() >= run["deadline"]:
        raise TimeoutError("专项已停止，保留未完成的输出。")
    (archive / "pending").rename(archive / "completed")
    return code


def worker(kind):
    # -I 排除了工作目录和用户包，只补回项目脚本目录。
    sys.path.insert(0, str(SCRIPTS))
    import spec_budget

    from process_tree import EXIT_RESERVE

    deadline = spec_budget.require(kind)
    config = config_file()
    check_runtime(*interpreter(config))
    folder = spec_budget.directory(os.environ["RTS_SPEC_ID"])
    archive = folder / kind
    output = archive / "pending"
    output.mkdir()

    info = dict(python=sys.version.split()[0], executable=sys.executable, config=str(config),
                prefix=sys.prefix, base_prefix=sys.base_prefix, program=PROGRAMS[kind],
                weights="随机初始化" if kind == "ml-train" else "未加载权重")
    evidence = archive / "environment.json"
    evidence.write_text(json.dumps(info, ensure_ascii=False, indent=2), encoding="utf-8")
    import torch

    available = torch.cuda.is_available()
    info.update(torch=torch.__version__, cuda=torch.version.cuda,
                gpu=torch.cuda.get_device_name(0) if available else None,
                device="cuda:0" if available else None)
    evidence.write_text(json.dumps(info, ensure_ascii=False, indent=2), encoding="utf-8")
    if not available:
        raise RuntimeError("CUDA 不可用，已停止，禁止切换到 CPU。")
    torch.set_default_device("cuda:0")
    spec_budget.require(kind)
    program = runpy.run_path(str(SCRIPTS / PROGRAMS[kind]))
    result = program["main"](device="cuda:0", weights=None, output=output, deadline=deadline - EXIT_RESERVE)
    if type(result) is not int:
        raise TypeError("正式程序必须显式返回整数退出码。")
    if result == 0:
        (archive / "returned").write_text(os.environ["RTS_SPEC_RUN"], encoding="ascii")
    return result


if __name__ == "__main__":
    if len(sys.argv) != 2 or sys.argv[1] not in PROGRAMS:
        sys.exit("请从工时工具的专项入口启动。")
    sys.exit(worker(sys.argv[1]))
