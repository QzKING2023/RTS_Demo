# 分层占位复现记录（#36）

`UnitPlacement.Sweep` 检查地形、身体与水深。`UnitOccupancy.Conflicts` 检查两个已落位对象，`UnitOccupancy.Sweep` 检查沿途相遇，拒绝时返回移动中心首次达到边界的水平坐标。陆地与海面共享占位。空中或水下异层交错的条件是下层身体顶部加上方余量，不高于上层身体底部减下方余量。恰好相等可通过。潜航中心随水面固定，海床坡面引起的中途阻塞看地形查询的 `BlockedAt`。

Unity 6000.7.0f1 在 EditMode 运行 `LayeredOccupancyTests`、`FlightPlacementTests`、`DivePlacementTests` 和 `DiveRouteTests`。受控世界手工给定地图、编制与命令，不用随机种子。

- 开局、工厂、相遇三组矩阵使用 105/121、104/120，各自替换为同兵种作对照。只将 121 下余量改为 4 或 104 下余量改为 0.7 即受阻。订单完成后等待 3 Tick，再移走阻挡者。只生成 SimId 6，最终库存 202 物质、708 能量。
- 低空坡道用 LowOffset 2、MaxSlope 0.5、HighY 9 和高空下余量 0.5。从 (26,14) 到 (34,14) 的地形可通行，低空中心首次到达 7.8 的位置为 x=27.6。Tick 1 停在边界前，Tick 3 未越过，位置容差 0.001。
- `LayeredOccupancyTests.Crossing(reverseAllocation)` 返回可直接逐 Tick 运行的 CombatTestWorld。Tick 1 时 SimId 2/3 到 (26,14)，4/5 到 (26,22)。同层 6/7 争夺 (26,30)，8/9 途中斜交。56 个独立移动令总数达到并行提案门槛。按原顺序和逆序分配，分别使用 3 和 0 个工作线程，对比全部中心。冲突按路径代价和 SimId 顺序提交，移动缩短后再检查相对轨迹。发生二次冲突时后提交者等待。
- `StreamingEconomyTests.ConstructionUsesTheLiveMotherFootprint` 在 (14,14) 建造 107。母体质量为 280、距离 1.7 时可完成，质量为 2240、距离 2.8 时必须等待。质量 12000、距离 6.1 的对照验证跨格索引也会纳入膨胀后的母体。
- 另有静态场景只有浅滩或单个深海格、Atlas 改选出口、Amalgam 母体拒绝并重试的判例。
