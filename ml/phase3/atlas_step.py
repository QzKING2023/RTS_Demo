"""单母厂同步步进。只通过继承的标准输入和输出交换 APS1 帧。"""
import ctypes
from ctypes import wintypes
import os
from pathlib import Path
import runpy
import struct
import sys
import time


MAGIC = b"APS1"
REQUEST = struct.Struct("<4sqBiI6fBBH")
REPLY = struct.Struct("<4sqBiIH")


def join_job(name):
    """加入 Unity 为这一局创建的作业，避免超时只杀掉虚拟环境启动器。"""
    kernel = ctypes.WinDLL("kernel32", use_last_error=True)
    kernel.OpenJobObjectW.argtypes = [wintypes.DWORD, wintypes.BOOL, wintypes.LPCWSTR]
    kernel.OpenJobObjectW.restype = wintypes.HANDLE
    kernel.AssignProcessToJobObject.argtypes = [wintypes.HANDLE, wintypes.HANDLE]
    kernel.CloseHandle.argtypes = [wintypes.HANDLE]
    job = kernel.OpenJobObjectW(1, False, name)  # JOB_OBJECT_ASSIGN_PROCESS
    if not job:
        raise ctypes.WinError(ctypes.get_last_error())
    try:
        if not kernel.AssignProcessToJobObject(job, -1):  # 当前进程伪句柄
            raise ctypes.WinError(ctypes.get_last_error())
    finally:
        kernel.CloseHandle(job)


def receive(size):
    frame = bytearray()
    while len(frame) < size:
        chunk = sys.stdin.buffer.read(size - len(frame))
        if not chunk:
            raise EOFError("步进请求中途断开")
        frame.extend(chunk)
    return frame


def respond(probe, episode, seat, step, factory, candidates):
    # 优先生产 T1 轻型坦克（111），其余按编号选择，候选重排不改变选择。
    product = 111 if 111 in candidates else min(candidates)
    version = MAGIC
    if probe == "Wait":
        product = 0
    elif probe == "Episode":
        episode += 1
    elif probe == "Seat":
        seat ^= 1
    elif probe == "Step":
        step += 1
    elif probe == "Factory":
        factory ^= 1
    elif probe == "Version":
        version = b"APS2"
    elif probe == "Illegal":
        product = 65535
    elif probe == "Disconnect":
        return None
    elif probe == "Timeout":
        time.sleep(10)
    elif probe == "Replay":
        return receive(REPLY.size)
    elif probe != "Normal":
        raise ValueError("未知步进方式")
    return REPLY.pack(version, episode, seat, step, factory, product)


def main(config, job, probe):
    if not sys.flags.isolated:
        raise RuntimeError("本机步进须使用隔离解释器")
    join_job(job)
    checks = runpy.run_path(str(Path(__file__).resolve().parents[2] / "scripts" / "phase3_ml.py"))
    checks["check_runtime"](*checks["interpreter"](Path(config)))
    sys.stdout.buffer.write(struct.pack("<4sI", MAGIC, os.getpid()))

    binding = None
    expected = 1
    while first := sys.stdin.buffer.read(1):
        frame = first + receive(REQUEST.size - 1)
        magic, episode, seat, step, factory, *_, count = REQUEST.unpack(frame)
        if magic != MAGIC or not count:
            raise ValueError("步进版本错误或缺少候选")
        if binding is None:
            binding = (episode, seat, factory)
        if binding != (episode, seat, factory) or step != expected:
            raise ValueError("请求与当前对局、席位、母厂或步号不符")
        candidates = struct.unpack(f"<{count}H", receive(count * 2))
        reply = respond(probe, episode, seat, step, factory, candidates)
        if reply is None:
            return
        sys.stdout.buffer.write(reply)
        expected += 1


if __name__ == "__main__":
    main(*sys.argv[1:])
