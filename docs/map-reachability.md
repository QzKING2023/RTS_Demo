# 正式地图可达性复验（#37）

Unity 6000.7.0f1 的 EditMode 运行 [MapReachabilityTests](../Assets/RtsDemo/Tests/EditMode/MapReachabilityTests.cs) 全部 19 例。#42 可复用筛选器 `MapReachabilityTests|MapGenerationTests|MapQueryTests|CombatDomainMovementTests|LayeredOccupancyTests|DiveRouteTests`。本次 96/96 通过，均为功能检查。测试 XML 保存各配置数量、负例位置与抵达 Tick。

## 种子 42 的正式地图

使用 `MatchLaunchConfig.CreateDefault` 和预设自带的种子盐，格宽 4，标高 0/2/3/4/6，默认目录与飞行参数。每次运行先验证地图对称、坡道、陆水连通与成对矿点，再用真实开局检查核心。1v1 为 0 对 4，双方均 Atlas。4v4 为 0–3 对 4–7，两队依次 Atlas、Lattice、Amalgam、Atlas。固定的 201 只查落位。

| 地图 | 对称 | 1v1 尺寸 | 4v4 尺寸 |
| --- | --- | --- | --- |
| Twin Straits | 旋转 180° | 34×26 | 72×52 |
| Split Basin | 镜像 X | 40×30 | 72×52 |
| High Cliffs | 镜像 Z | 46×34 | 72×52 |

| 每张地图 | 矿点 | 默认可移动 / 固定核心 | 受控编制出生 | 受控生产出口 |
| --- | ---: | ---: | ---: | ---: |
| 1v1 | 12 | 2 / 0 | 74 | 72 |
| 4v4 | 76 | 6 / 2 | 296 | 288 |
| 六配置合计 | 264 | 24 / 6 | 1,110 | 1,080 |

三阵营分别占用双方全部有效席位。每席在默认锚点由 MatchSpawner 先放核心，再按半径降序、同半径按 Unit ID 升序各放一名机动单位。Atlas 18 种（101–106、111–122），Lattice 10 种（202–206、212、214–217），Amalgam 9 种（301–305、309–312）。固定建筑无移动目标。

生产试验另开受控对局。在双方岸边平原各席放 108、208 或 301，逐种发出转产、折跃生产或分裂命令，核对每个新 SimId 的席位、兵种、出口和中心 Y，再移走产品。除 101 外均覆盖，301 子体按质量 280 取实时半径。生产者在浅滩外一格，陆空出口向岸内一格、海面与潜航向水内两格，沿岸偏一格并避开坡道。生产试验关闭攻击与移动以读出首个落位，建造时间 0.01、库存上限及初值 50,000、开放实验级、母体每轮质量 600。试验只证明这些实际完成的受控订单，不穷举 AI 选址或建筑布局。

## 活动区域与受阻解释

[MapReachability.Check](../Assets/RtsDemo/Simulation/MapReachability.cs) 从实际世界 XZ 走到所在格中心，再用 TraversalCell 和 UnitPlacement.Sweep 检查每条候选四邻边。输入生效的烘焙定义、必达目标格和可选的其他占位体。StartOccupied 只表示当下的起点冲突，静态可达性另算。Describe 给出配置、席位、Unit ID、起点类型、位置和目标。若目标合法却不可达，报告朝向目标的一个受阻边界样本，未必是唯一瓶颈。

以己方到对方为横轴，另一轴为纵轴。陆空需抵达对侧平原（横轴长度减 4，纵轴 2），水面与潜航需抵达对侧半区的深水（横轴中点加 2，纵轴中点），悬浮与两栖需抵达两者。另一队目标按地图对称变换。允许深潜绕开浅滩、普通陆地底盘避开深水、宽底盘避开窄坡。检查代表性目标的静态路径，不保证所有地块可用或拥堵时按时抵达。

## 可复现的失败与修正

- `BasinAccessAgreesWithActualArrival` 使用 [DiveChannel](../Assets/RtsDemo/SpaceLab/DiveChannel.cs) 的 9×5 夹具。两岸陆地刻意分离，整体水域仍连通。席 0 的 101 加 104 或 120 对席 4 的 101。关闭攻击，潜航速度 30，从 XZ (6,6) 前往 (30,6)。关闭绕路时 104 在 Tick 24 抵达，120 在坡面 XZ (12.4,6) 受限于 DiveBed，Tick 72 仍在起点。只开放 z=4 深水绕路后，同一个 120 在 Tick 45 抵达。无需放宽浅滩限制。
- `TemporaryExitOccupancyDoesNotHideStaticConnectivity` 用另一名 120 占住可通行出口。母厂进度 100% 时仍等待，移开占位单位后下一步在原出口完成。
- `CatalogOrderCanStrandAWideChassisOnAPlateau` 将额外兵种改为纯 Unit ID 升序，半径 2 的单位可能被挤上高地。扫掠时底盘碰到单格坡道旁的断边（Edge）。清空附近其他单位、关闭攻击，发出同一条去附近平原的移动命令。480 Tick 后原编制仍在高地，改回宽底盘优先后均抵达本地目标格，且静态检查可达对侧。仅修正额外编制的部署顺序，正式开局、地图、矿点和通行规则均未改动。

| 配置 / 席位 / ID | 原出生 XZ | 对侧路径受阻样本 XZ | 修正出生 XZ | 实际抵达的本地格 |
| --- | --- | --- | --- | --- |
| Split Basin 1v1 / 4 / 217 | 150,38 | 148,38 | 146,30 | 34,9 |
| High Cliffs 1v1 / 4 / 217 | 86,126 | 86,124 | 82,118 | 21,29 |
| High Cliffs 4v4 / 2 / 122 | 150,6 | 138,12 | 154,14 | 37,6 |
