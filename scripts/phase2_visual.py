"""通过父规格的受管进程取景，不接受自定义命令或输出目录。"""
import json
import os
from pathlib import Path
import subprocess

import spec_budget

ROOT = spec_budget.ROOT
SAMPLES = [f"{unit}-{view}" for unit in ("111", "108", "114", "122")
           for view in ("Light", "Seats", "Silhouette")]
DAYLIGHT = ["Dawn", "Noon", "Afternoon", "Dusk", "Night", "Noon-ACES", "Noon-Neutral",
            "Noon-Legacy", "Night-Idle"]

SHADOWS = ["Cliff-Low", "Cliff-High", "Gate-Closed", "Gate-Open",
           "Near-240", "Mid-120", "Far-60", "Out-48", "Out-44", "Out-40", "Out-39",
           "In-40", "In-44", "In-47", "In-48"]


def main():
    spec_budget.require("phase2-visual")
    spec = os.getenv("RTS_SPEC_ID")
    if spec not in spec_budget.VISUAL_SPECS:
        raise ValueError("取景规格不符")
    check, _ = spec_budget.VISUAL_SPECS[spec]
    shots = {"V-1": SAMPLES, "V-2": DAYLIGHT, "V-3": SHADOWS}[check]
    spec_budget.phase2_ready(spec)
    revision = subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=ROOT, text=True).strip()
    suffix = "-" + spec_budget.FOLLOWUP if os.getenv("RTS_PHASE2_FOLLOWUP") == spec_budget.FOLLOWUP else ""
    out = ROOT / "Builds/VisualChecks" / (spec + suffix)
    out.mkdir(parents=True, exist_ok=False)
    editor = os.getenv("UNITY_EDITOR_PATH", r"D:\Unity\Engine\6000.7.0f1\Editor\Unity.exe")
    receipt = dict(revision=revision, spec=spec, shots=shots)
    if check == "V-1":
        receipt["fixture"] = [
            "按文件名前缀区分单位。每格 320×320，正交俯角 65°，最高细节，AgX。格序从左到右、从上到下。",
            "Light 上排为当前受光，下排为同机位旧受光。各列依次为清晨、正午、午后、黄昏、月夜，均为第一席静止。",
            "Seats 前两行是正午第一至第八席，第三、四行是月夜第一至第八席，均静止。末行是月夜第一席，和第三行首格对比。",
            "T1 轻型坦克（111）末行依次为静止、开炮、受击、开炮同时受击。",
            "通用母厂（108）固定一级陆军挂件，正向、两倍缩放、关门。末行依次为静止、三分之一、三分之二、全强度受击。",
            "T1 轻型驱逐舰（114）按水线摆放。末行依次为反潜、舰炮、防空炮开火、受击。",
            "实验级巨像（122）末行依次为前排主炮、后排主炮、防空炮开火、受击。",
            "Silhouette 为独立白底剪影，关闭地面、水面、阴影与后处理，保留完整舰体。",
        ]
        receipt["unverified"] = [
            "旧受光仅切换当前着色器的旧受光开关。静帧使用固定动作，未测实战时序、灯效衰减及跨单位比例。",
            "图像齐全不代表目视通过。剪影文件名含单位编号，未开展盲评。",
        ]
    if check == "V-3":
        receipt["unverified"] = ["没有对局视野和迷雾边界，未测隐藏单位投影外露。"]
        receipt["fixture"] = [
            "午后，960×600。平原标高 4，同一辆 T1 轻型坦克（111）旁的高地标高从 5 改为 6。",
            "通用母厂（108）出口使用固定裁剪盒，未运行离厂仿真。",
            "按坦克包围盒的投影像素切换模型和图标，未测连续缩放和完整观战显示流程。",
            "使用观战场景的管线阴影配置，未测运行时阴影分辨率和级联切换。",
        ]
    record = out / "run.json"
    record.write_text(json.dumps(receipt, indent=2, ensure_ascii=False), encoding="utf8")
    code = subprocess.run([editor, "-batchmode", "-quit", "-projectPath", str(ROOT), "-executeMethod",
                           "RtsDemo.Editor.Phase2VisualCapture.Capture", "-logFile", str(out / "unity.log")],
                          cwd=ROOT).returncode
    missing = [name for name in shots if not (out / (name + ".png")).is_file()]
    record.write_text(json.dumps(dict(receipt, exit=code, missing=missing), indent=2, ensure_ascii=False), encoding="utf8")
    if code or missing:
        raise RuntimeError(f"取景未完成，退出码 {code}，缺少 {missing}")
    print(f"静帧已保存至 {out}，须另行目视核对。")


if __name__ == "__main__":
    main()
