# B0 兵种模拟尺寸与高度层（#31）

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
