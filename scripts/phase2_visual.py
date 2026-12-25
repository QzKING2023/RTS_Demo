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
WATER = ["Depth-High", "Depth-Low", "Above", "Above-Selected", "Waterline", "Below", "Below-Flat",
         "Below-Selected", "Below-Fog", "Destroyer-A", "Destroyer-B", "Battleship-A",
         "Battleship-B", "Destroyer-Accelerate", "Destroyer-Turn", "Destroyer-Recoil"]
COMBAT = ["Fire-Clear", "Fire-Near", "Fire-Mid", "Fire-Far", "Fire-Fog",
          "Tracks-Clear", "Tracks-One", "Tracks-Two", "Tracks-Dry", "Tracks-Scar", "Tracks-Dense", "Tracks-Fog",
          "Colossus-Live", "Colossus-Shock", "Colossus-Parts", "Colossus-Fall", "Colossus-Mid",
          "Colossus-Far", "Colossus-Wreck", "Colossus-Fog",
          "Battleship-Live", "Battleship-Shock", "Battleship-Parts", "Battleship-Fall", "Battleship-Wreck", "Battleship-Bed"]
PRODUCTION = ["Site-Early", "Site-EnemyEarly", "Site-Late", "Site-Stalled", "Site-EnemyLate", "Site-Fog",
              "Factory-Land", "Factory-Enemy", "Factory-Fog", "Factory-Paused", "Factory-Canceled",
              "Factory-Blocked", "Factory-Delivered", "Factory-Refit", "Factory-RefitLate",
              "Factory-Naval", "Factory-Air", "Core-Engineer", "Mobile-Start", "Mobile-Moving",
              "Mobile-Enemy", "Mobile-Fog", "Mobile-Wading"]
CANAL = [f"{bank}-{frame}" for bank in ("SW", "NE")
         for frame in [*(f"{step:02}-{view}" for step in range(1, 8)
                         for view in ("Water", "Bed", "Side")), "08-Roll", "09-Faces", "10-Cliff"]]


def main():
    spec_budget.require("phase2-visual")
    spec = os.getenv("RTS_SPEC_ID")
    if spec not in spec_budget.VISUAL_SPECS:
        raise ValueError("取景规格不符")
    check, _ = spec_budget.VISUAL_SPECS[spec]
    shots = {"V-1": SAMPLES, "V-2": DAYLIGHT, "V-3": SHADOWS, "V-4": CANAL, "V-5": WATER,
             "V-6": COMBAT, "V-7": PRODUCTION, "art-canal": ["Fire-Clear", "Fire-Mid", "Fire-Far", "Tracks-Clear",
                "Tracks-Scar", "Colossus-Mid", "Colossus-Far", "Colossus-Wreck", "Battleship-Bed"]}[check]
    spec_budget.phase2_ready(spec)
    revision = subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=ROOT, text=True).strip()
    suffix = "-" + spec_budget.FOLLOWUP if os.getenv("RTS_PHASE2_FOLLOWUP") == spec_budget.FOLLOWUP else ""
    if check == "V-4" and suffix:
        shots = [name for name in shots if name[3:5] in ("05", "06", "07")]
    if check == "V-5" and suffix:
        shots = ["Above", "Above-Selected", "Below", "Below-Selected", "Below-Fog"]
    if check == "V-6" and suffix:
        shots = ["Colossus-Mid", "Colossus-Wreck", "Colossus-Fog", "Battleship-Bed"]
    out = ROOT / "Builds/VisualChecks" / (spec + suffix)
    out.mkdir(parents=True, exist_ok=False)
    editor = os.getenv("UNITY_EDITOR_PATH", r"D:\Unity\Engine\6000.7.0f1\Editor\Unity.exe")
    receipt = dict(revision=revision, spec=spec, shots=shots)
    if check == "V-7":
        receipt["fixture"] = [
            "交火运河西南岸，午后，1280×800。各组固定正交机位。默认第一队，Enemy 和 Refit 为第二队目视，Fog 为第二队仅有雷达接触。切队和失去目视时不推进模拟。",
            "Site 对照通用母厂（108）四分之一、四分之三进度和停止出力。检查光束与实体边界、影子是否同步，两张敌方图应只有相同外壳，失视后连影子也应消失。",
            "Factory 先看陆军挂件生产 T1 轻型坦克（111），同刻切队与失视。另看暂停与取消、付清后出口堵塞与交付。两张 Refit 改变改装进度，敌方只能看到原陆军挂件与中性动作。",
            "Naval 和 Air 分别看 T1 轻型驱逐舰（114）和 T1 轻型战斗机（105）。Core 看普通核心基地（175）生产 T1 两栖工程兵（106）。",
            "Mobile 对照实验级巨像（122）向东行进前后的尾舱、目视与失视。Wading 把当刻位置移到深水，画面仍插值在岸上，预览应立即收起。",
        ]
        receipt["unverified"] = [
            "隔离世界输入订单、施工出力、挂件、位姿、交付标记和情报快照，固定近景细节与动态投影。使用正式观战相机、地表、观察、经济显示与模型系统。未运行经济结算、实际离厂、通行、传感器、涉水后续扣费或连续动画。",
            "不提交独立 ECS 图层，数字、徽章和底影只检查组件权限。日志检查相机回调与暂停、取消两图的预览区域像素差，仍须目视逐图核对模型、进度环、光束和阴影。泄露或残留即停。",
        ]
    if check == "V-6":
        receipt["fixture"] = [
            "交火运河西南岸，午后，1280×800。按 shots 顺序对照，组内沿用同一世界和相机。战列舰采用全知视角，其余从第一队观察，Fog 暂停切至无情报的第二队。",
            "Fire 对照空地和发射半刻后的同一发炮弹，沿 X 正向每秒 120 米。正交半高 5、10、24 米，近景另看炮口下的受光贴片。",
            "Tracks 从左到右为 T1 轻型坦克（111）履带、T1 地面侦察车（113）轮迹、T3 攻城机甲（118）足印和 T1 轻型驱逐舰（114）尾流。只输入位置，不画车船。",
            "Clear、One、Two 对照空地、一次和两次通过。Two 从左到右叠加装甲火花、泥土尘幕、护盾波纹和水柱。Dry 和 Scar 分别等效经过 2 秒和 45 秒，核对尾流、陆地痕迹先后消失，焦痕和受损草簇保留。",
            "Dense 再走一次并在四类命中上追加同点 200 次泥土命中。对照 Two 和 unity.log 中的粒子数及按包围矩形累计的面积，检查局部限流。",
            "实验级巨像（122）和 T3 战列舰（119）依次看阵亡前、冲击、模块脱落、倾倒或下沉。第 73 刻阵亡，第 94 刻看模块脱落，第 110 刻看巨像倾倒、第 99 刻看战列舰下沉。第 127 刻用 Colossus-Wreck 对照 Colossus-Live，核对分件冻结。",
            "巨像 Mid、Far、Wreck 为同刻中景简模、远景中立底盘和原机位近景。Battleship-Wreck 只看舰体是否重返水面，沉底位置看同刻水下机位 Battleship-Bed。三张 Fog 分别对照 Fire-Near、Tracks-Dense 和 Colossus-Wreck。",
        ]
        receipt["unverified"] = [
            "在隔离世界输入受控战斗事件、位姿和阵亡后的组件变化。发射点和巨像附近各有同队侦察车提供视野，主炮朝向预设为偏转约 37 度。未运行战斗结算、完整情报更新、回收、连续动画或确定性对照。炮口和命中点由坐标给定，未核对实际武器挂点或跨崖遮挡。",
            "使用正式观战场景、地形水面、单位和战斗表现。远景由编辑器读出 ECS 残骸网格、材质、姿态和显隐并提交，不验证 Entities Graphics 合批或性能。面积计费不代表 GPU 实测填充率。",
            "静帧齐全不代表目视通过。切队残影、泄密粒子或穿帮即停。",
        ]
    if check == "V-5":
        receipt["fixture"] = [
            "交火运河，午后，1280×800。按 shots 顺序看。Depth 两图从不同俯角看西南岸浅坡到深水。",
            "其余单位分组在同一点（184，114）取景。Above、Waterline、Below 是透视相机沿竖直方向穿过静水面，俯角不变。",
            "对比 T2 常规潜艇（104）在水上和水下机位的选中轮廓。Selected 仅选中，Flat 仅关浪，Fog 保留选中请求并切到无情报的另一队。",
            "T1 轻型驱逐舰（114）和 T3 战列舰（119）共用正交机位，A、B 对应第 72、114 刻，对照升沉、横摇和纵摇。",
            "末三张对照 Destroyer-A。受控输入分别为一刻内从静止到满速、转向 22.5 度、第二武器通道向前开炮。终点、朝向、浪相相同。",
        ]
        receipt["unverified"] = [
            "使用受控姿态、武器记录、空敌情和选中请求，经正式观察与显示系统绘制。未运行对局、传感器、自由相机操作、HUD、连续动画或摘要比对。",
            "静帧齐全不代表目视通过。发现迷雾透视、水下跟浪或穿帮立即停止验收。",
        ]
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
    if check == "V-5" and suffix:
        receipt["fixture"] = ["仅复核首轮同机位 T2 常规潜艇（104），午后，1280×800。", receipt["fixture"][2]]
    if check == "V-6" and suffix:
        receipt["fixture"] = ["仅复核首轮同机位巨像中近景残骸、切队无情报对照和战列舰海床残骸。"]
    if check == "art-canal":
        receipt["fixture"] = ["沿用 V-6 机位，按同名文件对照。近中远草地、受损前后、巨像中远近景和战列舰海床残骸。"]
        receipt["unverified"] = ["受控午后静帧，不验证连续动画、夜景和性能。远景使用原中立底盘提交方式。"]
    record = out / "run.json"
    record.write_text(json.dumps(receipt, indent=2, ensure_ascii=False), encoding="utf8")
    # 跨帧取景逐帧提交，由编辑器在最后一帧读回后退出。
    quit_args = [] if check in ("V-6", "V-7", "art-canal") else ["-quit"]
    code = subprocess.run([editor, "-batchmode", *quit_args, "-projectPath", str(ROOT), "-executeMethod",
                           "RtsDemo.Editor.Phase2VisualCapture.Capture", "-logFile", str(out / "unity.log")],
                          cwd=ROOT).returncode
    missing = [name for name in shots if not (out / (name + ".png")).is_file()]
    record.write_text(json.dumps(dict(receipt, exit=code, missing=missing), indent=2, ensure_ascii=False), encoding="utf8")
    if code or missing:
        raise RuntimeError(f"取景未完成，退出码 {code}，缺少 {missing}")
    print(f"静帧已保存至 {out}，须另行目视核对。")


if __name__ == "__main__":
    main()
