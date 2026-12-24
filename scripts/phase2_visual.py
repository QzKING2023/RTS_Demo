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
CANAL = [f"{bank}-{frame}" for bank in ("SW", "NE")
         for frame in [*(f"{step:02}-{view}" for step in range(1, 8)
                         for view in ("Water", "Bed", "Side")), "08-Roll", "09-Faces", "10-Cliff"]]


def main():
    spec_budget.require("phase2-visual")
    spec = os.getenv("RTS_SPEC_ID")
    if spec not in spec_budget.VISUAL_SPECS:
        raise ValueError("取景规格不符")
    check, _ = spec_budget.VISUAL_SPECS[spec]
    shots = {"V-1": SAMPLES, "V-2": DAYLIGHT, "V-3": SHADOWS, "V-4": CANAL}[check]
    spec_budget.phase2_ready(spec)
    revision = subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=ROOT, text=True).strip()
    suffix = "-" + spec_budget.FOLLOWUP if os.getenv("RTS_PHASE2_FOLLOWUP") == spec_budget.FOLLOWUP else ""
    if check == "V-4" and suffix:
        shots = [name for name in shots if name[3:5] in ("05", "06", "07")]
    out = ROOT / "Builds/VisualChecks" / (spec + suffix)
    out.mkdir(parents=True, exist_ok=False)
    editor = os.getenv("UNITY_EDITOR_PATH", r"D:\Unity\Engine\6000.7.0f1\Editor\Unity.exe")
    receipt = dict(revision=revision, spec=spec, shots=shots)
    if check == "V-4":
        receipt["fixture"] = [
            "按 shots 顺序查看。先看西南岸 SW，再看东北岸 NE。午后正交取景，1280×800。",
            "01 至 07 为两辆实验级巨像（122）并排上陆。西南岸 Z 为 108、120 米，X 依次为 184、176、168、160、152、146、138 米。东北岸绕地图中心旋转半周。",
            "每处先看 Water 正式水面，再看同机位 Bed 水下地形，最后看 Side 低角度侧面。后两张仅隐藏含水面和标记的叠加层。侧面聚焦第一辆车，近裁剪面避开坡外地形。",
            "08-Roll 是坡中央单车斜向静置的侧倾核对图，09-Faces 是坡面 1 米三角网格近景，10-Cliff 从低侧看本岸断崖。这三张都隐藏叠加层。",
            "沿 ColossusLandingTests 已验路线逐段扫掠并检查支撑。两岸各 1,630 刻的移动证据见 8b03048 对应的 Builds/AI-checks/20261224-102708-776818-focus/。",
        ]
        receipt["unverified"] = [
            "分段静帧不重演逐刻避让、转向、交战或炮塔出水。侧倾图不属于直行路线。隐藏叠加层仅供核对贴地，不能代表实战水下可见性。",
            "文件齐全不代表目视通过。发现托底、穿壁或姿态错乱立即停止验收。",
        ]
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
    if check == "V-4" and suffix:
        receipt["fixture"] = [receipt["fixture"][0], "仅复核两岸坡顶及相邻两站 05 至 07，机位不变。",
                              *receipt["fixture"][1:3], receipt["fixture"][-1]]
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
