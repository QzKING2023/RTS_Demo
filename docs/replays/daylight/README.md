# Twin Straits 晴日海岸

[#44](https://github.com/QzKING2023/RTS_Demo/issues/44) · Unity 6000.7.0f1，URP。对照[工业试样战场](../../../prototype/strategic-zoom/art-study/README.md#daylight)中 A 的日光、天空、雾和植被，明度 100%、彩度 110%、岩石冷调 50%、海水冷调 100%。这些百分比描述浏览器方案。Unity 的 [Palette](../../art-bible.md#211-daylight-materials-in-spectator) 只给环境提供新色值，席位、警示和 HUD 颜色保持原样。

## 机位验证

全图为向外的雷达方向标预留 29 像素边距。沿相机视轴调整符号的绘制深度，保持投影位置，避免地形切掉标记。云影和水面按提交的比赛时间更新，暂停时保持当前画面。对应的两种分辨率与暂停复验见 [B1 验收](../b1/README.md#修复与复验)。

[#46](https://github.com/QzKING2023/RTS_Demo/issues/46) 的检查沿用 #43 的三处公开接口。

- 在 Spectator 切换机位，核对实际相机投影、模型与符号显示权重、岸线和坡道取景。读数不能代替实景检查。
- 通过 HUD 切换暂停、倍速、观察方与事件定位，确认全图返回不会恢复越权事件位置。镜头不跟随实体。
- 同一开场逐 Tick 对照 `TickDigest`，检查切换机位是否影响比赛。此项不计时。

打开 `Assets/Scenes/Spectator.unity` 进入 Play。在全图上左键单击交战位置进入战术视角。按数字键或点 HUD 底栏的 **1 NEAR**、**2 TACTICAL**、**3 FULL MAP** 切换。滚轮、E/Q 或加减键每次切换一档。近景与战术下可用 WASD、方向键或按住鼠标中键、右键拖动。全图始终居中，再拉近会回到上次的位置。事件定位只保留当前观察方有权查看的位置，手动平移后独立取景。

机位只记 XZ。高度取坡道插值地表与水面的较高者，再抬高 0.6。近景和战术均为透视，垂直视野 40°，偏航 −8°，俯角分别为 17° 和 46°。在 16:9 或 16:10 的屏幕上，焦平面水平跨度分别为 15 和 26。相机在高地以上留出近裁面和取景余量。全图复用原来的 74° 正交构图。调用 `zoom.SetView(SpectatorView.Near, new Vector2(144, 50))` 设置固定点，之后只传机位即可复现。此阶段没有连续过渡或实体跟随。

在仓库根目录执行下列 PowerShell 命令。需使用图形设备。

```powershell
$env:RTS_COAST_CAPTURE = "$PWD/Builds/B1/46"
New-Item -ItemType Directory -Force -Path $env:RTS_COAST_CAPTURE
$editor = 'D:/Unity/Engine/6000.7.0f1/Editor/Unity.exe'
$filter = 'CoastPlayModeTests;EngagementViewPlayModeTests;SpectatorChartsPlayModeTests'
Start-Process -WindowStyle Hidden -Wait -FilePath $editor -ArgumentList "-batchmode -projectPath `"$PWD`" -runTests -testPlatform PlayMode -testFilter $filter -testResults `"$env:RTS_COAST_CAPTURE/results.xml`" -logFile `"$env:RTS_COAST_CAPTURE/run.log`""
```

- `CoastPlayModeTests` 在下文的 1v1 开局留存 `overview` 和 `view-*-Near/Tactical`。岸线、坡道、断崖、基地依次取 XZ (29,46)、(14,62)、(11,54)、(14,50)。用虚拟鼠标和键盘检查暂停时选点、切档、保留两倍速度与 Alpha 视角、弹窗输入。图表用例在全图中切换队伍，检查撤销的定位不会在近景恢复。
- `EngagementViewPlayModeTests` 使用 `FixedEngagement` 的 Twin Straits 4v4、种子 42、全知、静态开场 16。席位 0 的 Atlas 111 与席位 4 的 Lattice 214 使用旧模型，从 (138,50) 与 (150,50) 相向行进。焦点 (144,50)，Tick 15 输出 `engagement-15-Near/Tactical/FullMap`。三张图检查同一次交火的侧面接地、双方轮廓和全图符号。固定全图与逐 Tick 切档两次开场在 Tick 0–30 的 31 份摘要一致。

## 取景

在有图形设备的编辑器运行 PlayMode 用例 `CoastPlayModeTests`。启动前将环境变量 `RTS_COAST_CAPTURE` 指向本地输出目录，例如仓库下的 `Builds/B1/44/final`。生成以下八张 PNG。测试在现有 Spectator 场景启动 Twin Straits 默认 1v1、种子 42、席位 0 和 4、Atlas 对 Atlas、全知。地图 34 × 26 格，每格 4，海底、浅滩、水面、平原和高地分别为 0、2、3、4、6。

先暂停开局，保留原全图构图，再用同一相机固定取景。透视画面垂直视野 40°，分辨率 1600 × 900。俯角、偏航按 Unity 欧拉角记录。观战相机的图像不含独立的 HUD 面板。

| 图 | 焦点 (X,Y,Z) | 俯角 / 偏航 | 距离 | 检查 |
| --- | --- | --- | --- | --- |
| overview | 默认正交全图 | 默认 | 自动 | 平原、高地、深浅水、矿点和战术符号 |
| waterline | (28,3,46) | 22° / −90° | 10，正交半高 3 | 西岸水线、岩层和遮挡 |
| shore | (23,4,45) | 7° / −54° | 12 | 山脊、天空、树冠和雾 |
| coast | (20,4,61) | 33° / −56° | 29 | 同屏检查两级陆地、断崖和水面 |
| ramp | (14,5,62) | 23° / −60° | 11 | 坡道上下端及侧壁 |
| base-960、base-1080、base-1800 | (18,4,53) | 32° / −29° | 24 | 真实对局推进到对应 Tick，查看行进部队、建筑和影子 |

对比浏览器的战术图和近景，Unity 延续了黄绿草斑、冷色石壁、浅蓝近岸和深蓝航道。B0 的岸线仍按格划分，坡道端点保持原标高。水面在浅滩和深水格共用一个水位，岩柱遮挡泡沫，阴影避开坡道。旧陆地单位保持俯视轮廓，侧面延伸到单位中心下方的实际地表。斜坡上未逐个拟合外壳边角。以上固定取景用于检查环境，交互机位与盲评另验。
