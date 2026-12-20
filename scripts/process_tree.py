"""只管理本次验证启动的进程及其后代。"""
from contextlib import contextmanager
import os
import signal
import subprocess
import sys
import time


def windows_job(process):
    """在放行子进程前加入独立 Job。父进程退出时系统也会关闭最后一个句柄。"""
    import ctypes as c
    from ctypes import wintypes as w

    class BasicLimits(c.Structure):
        _fields_ = [("process_time", c.c_int64), ("job_time", c.c_int64),
                    ("flags", w.DWORD), ("min_working_set", c.c_size_t),
                    ("max_working_set", c.c_size_t), ("active", w.DWORD),
                    ("affinity", c.c_size_t), ("priority", w.DWORD), ("scheduling", w.DWORD)]

    class ExtendedLimits(c.Structure):
        _fields_ = [("basic", BasicLimits), ("io", c.c_uint64 * 6), ("memory", c.c_size_t * 4)]

    kernel = c.WinDLL("kernel32", use_last_error=True)
    kernel.CreateJobObjectW.argtypes = [w.LPVOID, w.LPCWSTR]
    kernel.CreateJobObjectW.restype = w.HANDLE
    kernel.SetInformationJobObject.argtypes = [w.HANDLE, c.c_int, w.LPVOID, w.DWORD]
    kernel.AssignProcessToJobObject.argtypes = [w.HANDLE, w.HANDLE]
    kernel.CloseHandle.argtypes = [w.HANDLE]
    job = kernel.CreateJobObjectW(None, None)
    if not job:
        raise c.WinError(c.get_last_error())
    limits = ExtendedLimits()
    limits.basic.flags = 0x2000  # JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
    if not (kernel.SetInformationJobObject(job, 9, c.byref(limits), c.sizeof(limits))
            and kernel.AssignProcessToJobObject(job, int(process._handle))):
        error = c.WinError(c.get_last_error())
        kernel.CloseHandle(job)
        raise error
    return lambda: kernel.CloseHandle(job)


@contextmanager
def process_tree(command, **options):
    # 先等父进程确认隔离成功。此时即使隔离失败，也没有 Unity 或玩家进程需要查找。
    gate = ("import subprocess, sys\n"
            "if sys.stdin.buffer.read(1) != b'1': sys.exit(1)\n"
            "sys.exit(subprocess.call(sys.argv[1:], stdin=subprocess.DEVNULL))")
    process = subprocess.Popen([sys.executable, "-B", "-c", gate, *command],
                               stdin=subprocess.PIPE, start_new_session=os.name != "nt", **options)
    close_job = None
    try:
        if os.name == "nt":
            close_job = windows_job(process)
        process.stdin.write(b"1")
        process.stdin.close()
        yield process
    finally:
        if close_job:
            close_job()
        elif os.name != "nt":
            try:
                os.killpg(process.pid, signal.SIGKILL)
            except ProcessLookupError:
                pass
        else:
            process.kill()
        process.stdin.close()
        process.wait(timeout=5)


def run_until(command, deadline, cancelled, **options):
    """同时检查系统时间和单调时钟。机器休眠、校时都不能延长运行。"""
    end = time.monotonic() + deadline - time.time()
    if cancelled() or time.monotonic() >= end:
        raise TimeoutError("验证已停止，未启动命令。")
    with process_tree(command, **options) as process:
        while True:
            remaining = min(deadline - time.time(), end - time.monotonic())
            if cancelled() or remaining <= 0:
                raise TimeoutError("到达时限或已要求停止。本次验证中止，结果未确认。")
            try:
                return process.wait(timeout=min(remaining, 0.5))
            except subprocess.TimeoutExpired:
                pass
