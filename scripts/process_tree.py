"""只管理本次验证启动的进程及其后代。"""
from contextlib import contextmanager
import os
import signal
import subprocess
import sys
import time


def windows_job(process, remaining):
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
    def close():
        try:
            if remaining is not None:
                terminate_and_confirm(kernel, job, remaining)
        finally:
            kernel.CloseHandle(job)

    return close


def terminate_and_confirm(kernel, job, remaining):
    """保留作业句柄，直到系统确认该作业没有活动进程。"""
    import ctypes as c
    from ctypes import wintypes as w

    class Accounting(c.Structure):
        _fields_ = [("times", c.c_int64 * 4), ("faults", w.DWORD), ("total", w.DWORD),
                    ("active", w.DWORD), ("terminated", w.DWORD)]

    kernel.TerminateJobObject.argtypes = [w.HANDLE, w.UINT]
    kernel.QueryInformationJobObject.argtypes = [w.HANDLE, c.c_int, w.LPVOID, w.DWORD, w.LPVOID]
    if not kernel.TerminateJobObject(job, 1):
        raise c.WinError(c.get_last_error())
    accounting = Accounting()
    while remaining() > 0:
        # JobObjectBasicAccountingInformation
        if not kernel.QueryInformationJobObject(job, 1, c.byref(accounting), c.sizeof(accounting), None):
            raise c.WinError(c.get_last_error())
        if not accounting.active:
            return
        time.sleep(max(0, min(.01, remaining())))
    raise TimeoutError("截止前未能确认作业中的全部进程退出。")


@contextmanager
def process_tree(command, *, remaining=None, **options):
    # Windows 虚拟环境启动器可能在加入作业前就派生解释器。直接启动基础解释器，
    # 再由等待放行的进程核对自己就是加入作业的 PID。实际命令仍使用原定解释器。
    python = sys._base_executable if os.name == "nt" else sys.executable
    gate = ("import os, subprocess, sys\n"
            "if sys.stdin.buffer.read() != str(os.getpid()).encode(): sys.exit('进程隔离未确认')\n"
            "sys.exit(subprocess.call(sys.argv[1:], stdin=subprocess.DEVNULL))")
    process = subprocess.Popen([python, "-I", "-S", "-B", "-c", gate, *command],
                               stdin=subprocess.PIPE, start_new_session=os.name != "nt", **options)
    close_job = None
    try:
        if os.name == "nt":
            close_job = windows_job(process, remaining)
        if remaining is not None and remaining() <= EXIT_RESERVE:
            raise TimeoutError("放行前已没有足够的运行时间。")
        process.stdin.write(str(process.pid).encode())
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
        process.wait(timeout=5 if remaining is None else max(0, remaining()))


EXIT_RESERVE = 2


def run_until(command, deadline, cancelled, *, confirm_exit=False, **options):
    """同时检查系统时间和单调时钟。机器休眠、校时都不能延长运行。"""
    end = time.monotonic() + deadline - time.time()
    def left():
        return min(deadline - time.time(), end - time.monotonic())

    if confirm_exit and os.name != "nt":
        raise ValueError("确认作业全部退出需要 Windows。")
    reserve = EXIT_RESERVE if confirm_exit else 0
    if cancelled() or left() <= reserve:
        raise TimeoutError("验证已停止，未启动命令。")
    with process_tree(command, remaining=left if confirm_exit else None, **options) as process:
        while True:
            remaining = left() - reserve
            if cancelled() or remaining <= 0:
                raise TimeoutError("到达时限或已要求停止。本次验证中止，结果未确认。")
            try:
                code = process.wait(timeout=min(remaining, 0.5))
                if confirm_exit and left() <= reserve:
                    raise TimeoutError("已进入作业清理时间。")
                break
            except subprocess.TimeoutExpired:
                pass
    if confirm_exit and left() <= 0:
        raise TimeoutError("作业清理超过了原时限。")
    return code
