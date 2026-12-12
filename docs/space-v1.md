# B0 v1 · 正式空间参数与集成验收

[规格 #28](https://github.com/QzKING2023/RTS_Demo/issues/28) 的[定稿 #42](https://github.com/QzKING2023/RTS_Demo/issues/42)采用审查修复后的集成提交 `247ce9d`。地图生成器、目录生成器和默认目录的 Git 对象分别为 `5a729ef`、`f84e43d`、`40a0e29`。保留原有地图、水平尺寸和职责。下文引用的分项记录保留各自的试验配置与历史结果，正式选择及复跑结果以本文为准。

## Spec B 读取约定

[49 个 Unit ID 的参数表](unit-space-v1.csv)按稳定 ID 升序列出世界单位数值，来自[默认资产](../Assets/RtsDemo/Units/DefaultUnitCatalog.asset)的实际烘焙。运行时按 `UnitCatalogBlob.TryGetById` 读取。表只供核对。比赛不加载 CSV、SpaceLab 或建模工具。

- 以 30 Hz 提交的 `UnitPose.Center` 为基准，`Elevation` 即中心 Y。用 `ChassisRadius` 作水平半径，`BottomY` 和 `TopY` 为中心减、加半个 `BodyHeight`。要求的上下边界分别为 TopY + ClearanceAbove、BottomY − ClearanceBelow。用 [UnitPlacement.At / Sweep](../Assets/RtsDemo/Simulation/UnitPlacement.cs) 检查落位与路段，`AvailableAbove/Below` 减相应要求才是剩余量。拒绝时读 `Reason` 和 `BlockedAt`。母体 301 用当时质量对应的实际半径，体高保持 2.6。
- 地表和水面共享水平占位，身体下界分别随地面及水面。悬浮、两栖、通用母厂取二者较高者。空中和水下各自同层水平避让，异层重叠时下方单位的要求上界 ≤ 上方单位的要求下界方可交错。出生、生产出口、移动都按此判定。兵种固定层级，不临时换层。
- 模型锚点与装饰可相对中心偏移。SpaceLab 在提交步直接画几何体，当前可识别单位的观战底盘另有 +0.06 的显示偏移。不要把偏移或网格包围盒计入模拟。

## 取值依据

下表中的地图改动各自从种子 42 的 Twin Straits 1v1 默认配置开始。其余局部试验为固定蓝图、无随机输入。每次仅改变一项，链接内给出编制与指令。T 表示提交 Tick，直达探针按假设步长采样，实际路线可能更早停步。

| 选择 | 通过、边界及淘汰依据 |
| --- | --- |
| [地图](replays/map-elevations/README.md) 每格 4，海底、浅滩、水面、平原、高地 Y 为 0、2、3、4、6。原 `MapElevations.Legacy` 现名 `Default` | 两类坡道一格升 2。只把海底降至 −3，深水从 3 增至 6，不能消除浅滩瓶颈。只将浅滩降至 1，水深 2 仍不够深潜，浅滩与深海水深之差从 2 缩至 1。只将高地升至 10 将超过高空中心。维持原高差即可区分两种水路并容纳两层飞行。后三项通行影响按几何推算。 |
| [陆海尺寸](unit-space.md) 初始体高为直径，外部要求 0 | 维持原支撑面到中心的距离，半径 0.6–2 对应直径 0.30–1 格。最大底盘占满一格，狭口旁的断边确实影响通过。保留这个约束，额外编制先放置较宽的单位。体高独立保存，改显示比例不改结果。 |
| [飞行](replays/flight/README.md) 105、309 低空，121、205、305 高空。体高 0.6，上下 0.1 / 0.2 | 半径 0.6 的两种小机走低空，较大机体保持高空。低空跟随面取地形高度减 0.5 倍切比雪夫距离的最大值，以水面为下限，中心再加 1.5。高空中心固定 Y=9。海岸至高地每步水平 0.25，低空每步变化 ≤0.125，高空变化 0。T72 低空首次剩 0.70，高空最少剩 2.50（净空容差 0.00001）。高地上两层还剩 0.60。 |
| 飞行反例，同线 105 与 121 | 直接贴地会在岸线跳升 1。只改坡度至 0.25 或偏移至 2，在 X=46 均从 6.5 升至 7，分别使爬升更早或压缩层间余量。高空 10 可行但增加垂直跨度，6.25 在 T82 后过不了坡面。只提高 105 下方要求到 1.1，[T22 停步](replays/space-lab/clearance/coast-hold-side.png)。 |
| [潜航](dive-placement.md) 104、304 浅潜，120、204、310 深潜。体高 0.5 / 0.8，均需上 0.1、下 0.2 | 中心深度 0.5 / 1.75，层级最低水深 0.875 / 2.25。深度须容纳半体高和上余量，扫过的最浅处还须容纳中心深度、半体高和下余量，含等号。实际最低水深 0.95 / 2.35。在浅滩与深海分别余 0.05 / 0.65，两层相遇余 0.30。两种浅潜可抄近路，另三种需要绕行。分配用于形成两种路线选择，未比较战力。 |
| 潜航反例，[SpaceLab 的 104 副本](replays/space-lab/clearance/README.md) | Channel 取半径和体高 0.5、上下 0.125 / 0.25。浅潜 T10 下余量恰为 0，T24 抵达。封闭绕路后仍可走，单独加下方要求至 0.26 则直达在 (15.48,6) 受阻，最低 −0.01。小体型另验两层门槛 ±0.01，防止缩小体型就能越层走捷径。 |
| [高度资格](replays/height-eligibility/README.md) 全部 ExcludedTargetBands = None | 保留原作战域和情报筛选。水平中心距含边界，16 即四格。只排除 HighAir 或 Deep 会让原有组合在 16 处失去资格。维持 20 种对空、25 种对潜组合。三维遮挡仍可阻止后续事件。 |

## #28 的 13 项复验

Unity 6000.7.0f1，Windows，功能筛选 EditMode 568/568，启用图形设备的 PlayMode 19/19，均无跳过。编号与规格顺序相同。以下入口均在同一提交运行。

| 项 | 结果 | 复现入口、观测与边界 |
| --- | --- | --- |
| 1 独立标高 | 通过 | [MapElevationTests](../Assets/RtsDemo/Tests/EditMode/MapElevationTests.cs) 21 例及 FlightPlacementTests 11 例。分别改海底、浅滩、高地、飞行配置，检查烘焙格、四向坡端、悬崖断边及非法输入的定位。 |
| 2 目录与外观 | 通过 | [UnitSpaceTests](../Assets/RtsDemo/Tests/EditMode/UnitSpaceTests.cs) 19 例及 UnitCatalogAndVisualTests。同步、反序、重载、烘焙，逐行核对 v1 表。显示放大两倍，开局及随后 90 步摘要一致。DivePlacementTests 中下限恰合时，单改体高 0.5→0.502 或下方要求 0.25→0.251 均报 DiveBed。 |
| 3 分层与跟随 | 通过 | [LayeredOccupancyTests](layered-occupancy.md) 26 例。105/121、104/120 在出生、出口、移动中验证同层避让和异层通过。只改 121 下方至 4 或 104 至 0.7，两组均差 0.20，受阻。两份 209 行飞行读数（T0–208）与 [#33](replays/flight/README.md) 逐行相符。 |
| 4 水道 | 通过 | [DivePlacementTests](dive-placement.md) 17 例与 [DiveRouteTests](dive-routing.md) 20 例。平底均过，浅滩分流，端点合格仍可在途中受阻。默认尺寸 104 封路 T24 到，120 封路在 (12.4,6) 报 DiveBed，T72 仍在起点，开放绕路 T45 到。 |
| 5 正式地图 | 通过，有编制限制 | [MapReachabilityTests](map-reachability.md) 19 例。种子 42，Twin Straits、Split Basin、High Cliffs 各 1v1、4v4。默认双方 24 个移动核心可达，6 个固定核心可落位。宽底盘优先的附加编制 1,110 个出生点、受控订单 1,080 个出口均可达指定区域。见下方反例。 |
| 6 水平边界 | 通过 | [HeightEligibilityTests](replays/height-eligibility/README.md) 固定侦测。45 对 × 指定或搜索 × 15.99、16、16.01。前两者 T1 选中且 T45 已受损，超界均否。距 16 时排层或失去情报会失去资格，117 或 104→120 只加浅滩仍有资格但被遮挡。 |
| 7 观察权限 | 通过 | 同组 46 步切换全知和双方，配合 TeamIntelTests、IntelPresentationTests、SpectatorChartsPlayModeTests。识别、隐藏、仅信号分别在距 8、36、16 检查。信号仅保留中性标记，未显示模型、实际高度、层级或调试边界。覆盖现有视图。 |
| 8 逐步一致 | 通过 | [SimulationOptimizationParityTests](../Assets/RtsDemo/Tests/EditMode/SimulationOptimizationParityTests.cs) 和 MatchEntryParityTests。Twin Straits 1v1 种子 42，席 0/4 各 Atlas 101，按席位启动 AI，无外部指令。批跑与 1×、2×、4× 观战（工作线程 4、0、4）各 12,066 步一致，席 4 淘汰，队伍 0 胜。保留逆序实体分配对照。 |
| 9 受控交错 | 通过 | [#41 混编与有序输入](replays/space-parity/README.md)。T1 空中同位 (26,14)，Y=4.5/9，水下同位 (26,22)，Y=2.5/1.25。只扰动 T2 中心即报告 Movement，另改单个开局空间参数报 T0 Space。 |
| 10 跨版规则 | 通过 | [SpaceReplayTests](../Assets/RtsDemo/Tests/EditMode/SpaceReplayTests.cs) 及下方首差。复跑 #41 六组受控规则共 63/63，与旧版记录同样通过，涵盖经济、消耗、三阵营机制及斩首。旧版只比较已归档的事件。 |
| 11 暂停与双视角 | 通过 | [SpaceLabTests](../Assets/RtsDemo/Tests/EditMode/SpaceLabTests.cs) 与 [SpaceLabSceneTests](../Assets/RtsDemo/Tests/PlayMode/SpaceLabSceneTests.cs)。暂停不变，单步 T0→1。Shoal 选 Deep，在 T4 对照[俯视](replays/space-lab/clearance/shoal-plan.png)和[剖面](replays/space-lab/clearance/shoal-side.png)。红叉 X=9，金标 X=12，实际 T1 即停在 X=6。 |
| 12 隔离与复位 | 通过 | Flight 在 T80 提高下方要求会重现 T22 停步。复位重放还原中心。Ramp 调高、复位、重入后检查初值。并行试验期间正式批跑前 12 Tick 摘要与 104 源数据不变。 |
| 13 简化场景与证据 | 通过 | [SpaceLab](replays/space-lab/README.md) 输出 34 张 1600×900 图。已归档的 19 张同名 PNG 均与本次 SHA-256 一致。T80 [侧视](replays/space-lab/clearance/coast-side.png)可分别读出 105 身体 6.20–6.80、中心 6.50 与 121 中心 9。[俯视](replays/space-lab/clearance/coast-plan.png)只看重合的占位圈无法可靠辨层。无需正式模型。 |

**可达性限制。** 三项刻意按 ID 顺序追加兵种的反例仍会困住宽底盘。Split Basin 1v1 席 4 的 217、High Cliffs 1v1 席 4 的 217 及 4v4 席 2 的 122 在 T480 仍出不了高地。只让宽底盘先部署，三者均抵达本地目标，且静态路径可达对侧。此顺序只用在受控追加编制。未覆盖任意开局顺序、全部种子、出口布局或持续拥堵。飞行长步扫掠对贴边坡面可能保守拒绝。没有运行性能压测、平衡试验或 Spec B 正式镜头验收。

**跨版首差。** 按[旧输入](replays/50a3830/README.md)将旧记录换算为身体中心再比对。受控浅滩上的 104 从 T1 开始前进，T26 越过 X=20。默认对局 T830 的首个 XZ 差异来自陆地避让扫掠的单精度舍入。另一侧 19 在 T917–920 改变绕行位置，18/19 首次进入 16 从 T1534 提前至 T1533，首次生命值变化从 T1552 提前至 T1551。只将 T920 的 19 恢复旧 XZ，实测恢复 T1552。首个中心 Y 差异更晚，在 T2355。经济首差 T4681，旧版 T17016 和新版 T12066 均为队伍 0 胜。首差复核不解释此后每个事件。

## 集成审查与复测

以 `50a3830` 为对照，审查 `dd5eba5` 的项目规范与规格覆盖。定稿前一轮 `3dbcf76` 通过 560 项 EditMode 与 19 项图形 PlayMode 检查。以下问题在 `5f2035f` 修复，合入 `247ce9d` 后重跑上表全部项目。两轮的整局与受控轨迹、飞行采样和 49 项烘焙表逐字节相同。

- **项目规范**。按 ADR-0011，[敌方工厂和经济提示](replays/height-eligibility/README.md)即使光学可见也不显示生产进度和停滞信息。按 ADR-0006、0012，[母体占位](layered-occupancy.md)按实时质量更新索引和出口半径。落位查询统一从已验证的空间信息生成占位体。
- **规格覆盖**。[潜航路线](dive-routing.md)验证异层友军留有净空时可穿越狭口，且位于 (12.1,6) 的合法出口能经相邻格驶出。[飞行路线](replays/flight/README.md)验证高空 Y=6.25 时封路改选可达位置，开放绕行后实际抵达。水面 117 的水中交互保留水线参照。两项路线修复同时回应了规范审查。

## 复跑方式

在含 `50a3830` 历史的仓库根目录用 PowerShell 7 运行。关闭此工作树的编辑器，保留图形设备。本次保留 #41 的单变量复核，因为 v1 采用相同数值。后续改参数时移除该时刻断言即可重新定位首差。

```powershell
$editor = 'D:/Unity/Engine/6000.7.0f1/Editor/Unity.exe'
$filter = ((Get-ChildItem Assets/RtsDemo/Tests/EditMode -Recurse -Filter '*Tests.cs').BaseName |
    Where-Object { $_ -notmatch 'Benchmark|SyntheticScenario|LargeMatchProduction|BatchMatchRunner|StageDiagnostics' }) -join ';'
New-Item -ItemType Directory -Force Logs | Out-Null
$prior = $env:RTS_CHECK_B0_41
try {
    $env:RTS_CHECK_B0_41 = '1'
    foreach ($mode in 'EditMode','PlayMode') {
        $out = "$PWD/Logs/v1-$mode"
        $options = "-batchmode -projectPath `"$PWD`" -runTests -testPlatform $mode -testResults `"$out.xml`" -logFile `"$out.log`" -job-worker-count 4"
        if ($mode -eq 'EditMode') { $options += " -testFilter $filter" }
        $p = Start-Process -WindowStyle Hidden -Wait -PassThru $editor -ArgumentList $options
        if ($p.ExitCode) { throw "Unity exited $($p.ExitCode)" }
        Select-String "$out.xml" -Pattern 'test-run id|Speed |Restore #29|mobile spawns|committed production exits'
    }
    python scripts/compare_space_replays.py
    Get-ChildItem docs/replays/space-lab -Recurse -Filter '*.png' | ForEach-Object {
        if ((Get-FileHash $_.FullName).Hash -ne (Get-FileHash "Logs/SpaceLab/$($_.Name)").Hash) { $_.Name }
    }
} finally {
    $env:RTS_CHECK_B0_41 = $prior
}
```

测试将烘焙表、轨迹与场景画面写入 Logs。不同图形环境若输出不同 PNG，按同 Tick 坐标、标签和投影人工复核。逐步摘要在测试进程内比对，XML 保留结果，跨版脚本使用 CSV 记录的可比事件。
