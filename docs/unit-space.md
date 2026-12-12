# B0 兵种模拟尺寸与高度层（#31）

正式配置见 [B0 v1 参数与验收](space-v1.md)及[按 Unit ID 排序的烘焙表](unit-space-v1.csv)。下文保留 #31、#32 的历史试验。

## 试验配置

按稳定 Unit ID 编辑 [默认目录](../Assets/RtsDemo/Units/DefaultUnitCatalog.asset) 中的兵种。水平占位沿用 `Chassis.ChassisRadius`。模拟高度以身体中心为参照，身体上下边界分别在中心上、下半个 `Space.BodyHeight` 处。`ClearanceAbove` 从上边界向上量，`ClearanceBelow` 从下边界向下量。半径与体高必须为正，净空允许显式填 0，四者均使用世界单位且必须有限。

下表为 [生成器](../Assets/RtsDemo/Units/UnitRosterFactory.cs) 给 49 个定义提供的试验起点。地表和水面保留旧版中心到支撑面的距离，飞行与潜航用简化体积试验。调整半径不会连带修改已保存的体高。后续通行与高度判例负责选定正式参数。

| 作战域 | Space.Band | Unit ID | 体高 | 上 / 下净空 |
| --- | --- | --- | ---: | ---: |
| 陆地 | Ground | 全部陆地定义，含建筑、悬浮与两栖底盘 | 初始半径 × 2 | 0 / 0 |
| 海面 | SeaSurface | 全部海面定义，含 203 | 初始半径 × 2 | 0 / 0 |
| 空中 | LowAir | 105、309 | 0.6 | 0.1 / 0.2 |
| 空中 | HighAir | 121、205、305 | 0.6 | 0.1 / 0.2 |
| 水下 | Shallow | 104、304 | 0.5 | 0.1 / 0.2 |
| 水下 | Deep | 120、204、310 | 0.8 | 0.1 / 0.2 |

## 迁移与复验

在 Unity 选择 **RTS Demo → Sync Default Unit Catalog** 迁移旧默认目录。首次同步为完全没有 Space 的旧条目补齐上表参数，按 ID 保留已有的半径与空间配置。其余兵种属性仍按生成器刷新。自建目录请在 Inspector 手动填写 Space 并保存。烘焙会按 Unit ID 和字段报告非法配置，部分缺失的 Space 需手工补齐。

在 Unity 6.7 EditMode 运行 `UnitSpaceTests`、`SerializedDefinitionsMatchFactory`、`RepeatedCatalogSyncPreservesSerializedBytesAndSubassetIds`。试验将 104 改为深潜，半径 0.81、体高 0.72、上下净空 0.17 和 0.24，反转目录顺序并同步两次。重载后比对全部定义，核对 Twin Straits 1v1、种子 42 的观战与批跑前 60 Tick。独立对照将显示比例加倍，比对开局和随后 90 Tick 的状态摘要。

#31 在 Unity 6000.7.0f1 上的定向 EditMode 结果为 105/105 通过。目录仅新增 49 组 Space，原有字段和子资源 ID 保持不变。两种入口的 60 Tick 摘要一致，显示比例对照的 90 Tick 摘要一致。

## 单位落位与模拟高度（#32）

按 ADR-0006 和 ADR-0012，`UnitPose.Elevation` 是最近提交的身体中心 Y，`pose.Center` 给出三维坐标。用 `pose.BottomY(def.Space)` 和 `pose.TopY(def.Space)` 取身体下、上边界。地面和水面支撑下边界，悬浮、两栖和通用工厂取地形与水面的较高值。陆海继续共享水平占位。母体的实时水平半径随质量更新，体高仍来自定义。

- 预览或放置调用 [UnitPlacement.At(ref map, def, position)](../Assets/RtsDemo/Simulation/UnitPlacement.cs)，实际移动调用 `UnitPlacement.Sweep(ref map, def, from, to)`。位置是世界 XZ。传入生效的定义，含动态半径。`TryPlace` 只取允许结果和中心 Y。
- `UnitSite` 提供目标点的 `TerrainY`、`Center`、`BottomY`、`TopY`、`Radius` 和 `Space`。`AvailableBelow`、`AvailableAbove` 表示身体外的可用距离，尚未减去要求的净空。接触支撑面时下方为 0，上方无界时为正无穷。
- 拒绝时检查 `Reason` 和 `BlockedAt`。陆海沿用原矩形扫掠范围，按格行列顺序报告遇到的首个受阻格内点或断边上的点。目标中心越界时忽略高度。此查询只检查静态地形。动态单位占位另行检查，`DomainMovement` 的域级检查只供粗略地形分析。

### 复验

Unity 6000.7.0f1 EditMode 运行 `UnitPlacementTests`、`CombatDomainMovementTests` 和 `SpaceReplayTests`。保留 [#29 原始输入](replays/50a3830/README.md)，比较本次生成的 `Logs/controlled.csv`。表中为 #32 实测，数值四舍五入至 0.01。

| Tick | 101 的 x | 旧版 Elevation / 地形 | 中心 Y | 下界 / 上界 | 105 中心 Y | 104 中心 Y |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| 0 | 10 | 4 | 5.3 | 4 / 6.6 | 8 | 1.5 |
| 20 | 18 | 5 | 6.3 | 5 / 7.6 | 8 | 1.5 |
| 26 | 20.4 | 6 | 7.3 | 6 / 8.6 | 8 | 1.5 |

101 和 105 仍在 Tick 26 越过 x = 20，104 到 Tick 90 仍在 (10,18)。#32 暂用高地加 2 和水深中点，后续分层参数由 #33、#34 验证。另用体高 1.5、半径 0.4 的 101 每 Tick 核对坡道。平原上接触 Y = 5.5，Y = 5.51 已越过上界。岸线 x = 16，(15.75,10) 的普通 101 因占位探入海床被拒，202、301、108 可在两侧落位。海面 103 到 (18,10) 时下界为 3。

Twin Straits 1v1、种子 42 的观战入口在 Tick 1 切换俯视和侧视，同时将显示比例设为 1 和 2。底盘相对中心升 0.06，地面阴影相对支撑面升 0.025，图标变化而 TickDigest 不变。默认对局与存档的首个记录差异为 Tick 0 的 101 中心 Y 从 4 改记为 5.3。此阶段重放在 Tick 16,783 由队伍 0 获胜，旧版为 Tick 17,016。整局事件差异留给后续版本对照。

#32 定向 EditMode 功能测试 368/368 通过。禁用图形设备后，复跑上述三组及 LandMovementTests、DomainWeaponTests，共 62/62 通过。
