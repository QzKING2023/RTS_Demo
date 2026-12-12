# B0-13 逐 Tick 对照与跨版本首差

## 输入与复跑

在 Windows、Unity 6000.7.0f1、EditMode 验证。新版模拟为 `04ab424`，加本次测试与脚本。旧版为 `50a3830` 加 #29 记录工具（工作树 `31fd41c`）。沿用 [#29 的输入和存档](../50a3830/README.md)，不改历史文件。

- Twin Straits 34 × 26，旋转对称，格宽 4，标高 0 / 2 / 3 / 4 / 6。地图及 AI 种子 42。按 0、4 席各放 Atlas 101 一台，锚点 (3,12)、(30,13)，分别属队伍 0、1。每席物质 210、能量 720，依席位顺序启用 AI，无外部指令。每秒 30 步。
- 新版地图生成器、目录生成器和默认资产的 Git 对象依次为 `749983c`、`5e32b45`、`40a0e29`。按 Unit ID 烘焙 49 个定义，使用默认飞行、潜航与高度资格参数。新旧受控坡道与浅滩试验均按 #29 的 16 × 8 地图、101/104/105 对 201、三个有序移动指令运行 90 步。
- 在新工作树根目录运行下列命令。用 Git 读取旧目录，Python 3 仅用标准库。#42 重跑时将 `RTS_CHECK_B0_41` 改成 `0`，跳过绑定本次时刻的单变量复核，保留首差报告与同版验收。旧工作树只运行 `$controls` 六组受控判例，旧轨迹可独立按 #29 复现。

```powershell
$editor = 'D:/Unity/Engine/6000.7.0f1/Editor/Unity.exe'
$controls = 'StreamingEconomyTests;EnergyStallTests;AtlasRosterAndUniversalFactoryTests;LatticeNetworkEconomyTests;AmalgamSimulationTests;AssassinationMatchTests'
$filter = "$controls;MatchEntryParityTests;SimulationOptimizationParityTests;IdentificationLossAndChangingTheViewDoNotChangeCommittedEvents;UnitSpaceTests;SpaceReplayTests"
git rev-parse HEAD HEAD:Assets/RtsDemo/Map/SymmetricMapGenerator.cs HEAD:Assets/RtsDemo/Units/UnitRosterFactory.cs HEAD:Assets/RtsDemo/Units/DefaultUnitCatalog.asset
New-Item -ItemType Directory -Force Temp,Logs | Out-Null
$prior = $env:RTS_CHECK_B0_41
try {
    $env:RTS_CHECK_B0_41 = '1'
    $p = Start-Process -WindowStyle Hidden -Wait -PassThru $editor -ArgumentList "-projectPath `"$pwd`" -batchmode -nographics -job-worker-count 3 -runTests -testPlatform EditMode -testFilter $filter -testResults `"$pwd/Temp/verify.xml`" -logFile `"$pwd/Temp/verify.log`""
    if ($p.ExitCode) { throw "Unity exited $($p.ExitCode)" }
    Select-String Temp/verify.xml -Pattern 'test-run id|Speed |Tick |Restore #29'
    python scripts/compare_space_replays.py
} finally {
    $env:RTS_CHECK_B0_41 = $prior
}
```

## 同版结果

新版 103/103 项通过。批跑与观战固定步 **12,066 / 12,066 Tick** 一致，队伍 0 胜，席位 4 淘汰。观战以 60 Hz 合成帧推进，1×、2×、4× 分别使用 3、0、3 个工作线程。混编逆序实体分配、五个入口对照、切换观察方与改变显示尺寸均通过。每类 64 位摘要取自已提交模拟字段。按 SimId 记录中心与移动命令，按 Unit ID 记录域、半径、体高、上下余量、层级、排除条件及飞行参数，并记录地图标高、格宽和各格地形。不采集画面、调试读数、私有缓存、墙钟或性能样本。

[受控重放](../../../Assets/RtsDemo/Tests/EditMode/SimulationOptimizationParityTests.cs)不启用随机输入。以下试验各重复两次，逐步摘要一致。

| 判例与有序输入 | 观测 |
| --- | --- |
| [交错编制](../../layered-occupancy.md)，先发出各移动令，再推进 3 步，第二次反向分配实体 | Tick 1，SimId 2/3 在 (26,14) 同位，高度 4.5 / 9。4/5 在 (26,22) 同位，高度 2.5 / 1.25。额外一次只在 Tick 2 提交后将 3 抬高 0.125，首报 `Tick 2 Movement`。抽掉中间一步并交换两端，分别报 `Tick 2 missing` 和 `Tick 2 unexpected`。 |
| [开放水道](../../dive-routing.md)，101、104、120 对 101，先把 104 放到 (6,2)，再让深潜 120 从 (6,6) 去 (30,6) | Tick 20 经第 4 行绕过浅滩，中心约 (16.792,1.25,17.907)，Tick 45 到达。 |
| [高度资格](../height-eligibility/README.md)，101、105 对 101、121，水平距 16，固定侦测，无指定目标 | Tick 1 未排除高空时 105 选择 SimId 4，只改排除高空时为 0。每组 45 步。 |
| 同一初始编制，分别只改未入场的 105 上余量、地图一列地形或高空高度 | 均在 `Tick 0 Space` 报差。 |

## 跨版本首差

[比较脚本](../../../scripts/compare_space_replays.py)从 `Logs` 读取新轨迹。旧版陆地、海面按 Elevation 加底盘半径，空中按 max(Elevation, 6) 加三倍半径，潜航沿用 Elevation，还原旧版 Body.Center 的单精度运算。新版直接取模拟中心。水平和垂直位置分开比较，避免整局增量记录中仅 Y 变化的一行打乱 XZ 对照。XML 仍保留 #29 原始参照点的差异，例如指挥官 4 与 5.3，换算后同为 5.3。

**浅滩试验**中，SimId 2（104）中心从 1.5 改为 2.5，Tick 1 从 x=10 前进至 10.4，Tick 26 首次越过 x=20。浅潜体高 0.5，上下余量 0.1 / 0.2，中心在水下 0.5，水深 1 满足层级门槛 0.875 及身体净空。旧版只许深海，至 Tick 90 仍未通过。

**默认对局**中，以下时间均指各版本已提交的模拟步。

1. Tick 830 首个 XZ 差异发生在 SimId 18（111）绕过己方 7（106）时。Tick 829 两版在 (25.0965347,56.084507)。向 (26,58) 居中时，[移动](../../../Assets/RtsDemo/Simulation/LandMovement.cs)从旧版直接计算限步距离改为按 #36 的 [扫掠接触点](../../../Assets/RtsDemo/Simulation/UnitOccupancy.cs)回算距离。两者均预留 0.0001，单精度舍入后步长约 0.00009202 / 0.00009025，x 为 25.0965748 / 25.0965729。中心距均大于半径和 1.2。两者都在陆地，未发生换层。首次中心 Y 差异更晚，在 Tick 2355，SimId 46（105）从旧中心约 7.8 改为低空 5.5。
2. Tick 917，另一侧 SimId 19（113）绕过同队 8（106）也出现接触点舍入差异。Tick 918 再向 (110,42) 尝试时，新版剩余步长低于 0.00001，改走另一方向。旧版又走两小步。至 Tick 920，19 的 XZ 为旧 (113.654808,41.0907249)、新 (113.396057,41.1551056)。19 与 18 首次相距不超过 16 的时刻由 1534 提前至 1533。
3. **首个非移动事件差异**为 18 的生命值从 65 降到 40，旧 Tick 1552，新 Tick 1551。[单变量复核](../../../Assets/RtsDemo/Tests/EditMode/SpaceReplayTests.cs)在新版重跑，仅于 Tick 920 提交后把 19 的 XZ 恢复为上面的旧值。19 对 18 的发射时刻从 1540 移至 1541，生命值变化回到 1552。旧存档只记录生命值，1541 来自新版复核。仅回填 917 那一步的 XZ 未恢复时刻，故以绕行后的 920 复核。
4. 首条不同的 AI 记录在 4126，首个生成时差在 4680 / 4692，首条不同的库存及消耗在 4681。最后同为队伍 0 胜，17,016 步变为 12,066 步。上述复核解释首差，未将后续全部变化归因于单个接触点。

按 [ADR-0005](../../adr/0005-simulation-determinism-and-rule-equivalence.md)，新旧版各通过相同的 63 个受控判例，涵盖流式经济 10、能量停滞 5、Atlas 8、Lattice 21、Amalgam 10、斩首 9。空间相关断言随中心参照点适配，包括海面工厂中心、受控命中位置和目录字段。该组核对同条件下的规则，整局 CSV 仅比较 #29 采集的公开事件，不能追溯旧版每次选择或私有状态。
