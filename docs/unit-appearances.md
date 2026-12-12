# 观战单位外观接入

## 新增或替换一个兵种

参照 [样模生成器](../Assets/RtsDemo/Editor/UnitAppearanceSample.cs)，在 Unity 编辑器中生成并保存网格、材质和 Prefab。每个兵种可独立使用自己的目录。例如，把 111 的 Prefab 保存到 `Assets/RtsDemo/Presentation/Linebacker/Resources/UnitAppearances/111.prefab`，214 和 311 在各自目录中使用相同的 `Resources/UnitAppearances` 相对路径和各自的文件名。网格与材质由 Prefab 引用，可置于 Resources 外。提交生成的资产与 `.meta`。

Prefab 根节点挂 [UnitAppearance](../Assets/RtsDemo/Presentation/UnitAppearance.cs) 或其子类。在组件的 `UnitId` 填写稳定 Unit ID，每个 ID 只能有一个定义。Spectator 每次开局收集资源目录中的定义，按 ID 查找。删除某个 Prefab 再开局时，该 ID 使用原有的底盘和炮塔绘制。批跑通过 `SpectatorMatchRuntime` 安装规则目录，不读取这些资源。

| 约定 | 用法 |
| --- | --- |
| 坐标 | 根节点原点是已提交的模拟身体中心，+Z 为前，+Y 为上。根节点采用单位缩放，运行时统一乘以目录中的底盘半径和表现缩放。 |
| 接地 | 地面单位的脚底局部 Y 为 `-Space.HalfHeight / ChassisRadius`，111、214、311 均为 −1。悬浮与形变放在子节点或着色器中。 |
| 席位 | 在 `SeatRegions` 登记需要染色的 Renderer。使用材质属性块中的 `_SeatColor` 向量，约定与原有 `UnitSeatColor` 相同。样模使用 `UnitDotsUnlit`，UV0.x 从 0 到 1 表示席位色权重。`_VisualParams.x` 为图层不透明度。更新其他着色器参数时保留现有属性块。 |
| 动作 | `MovingParts` 引用可动枢轴，`MotionAmplitude` 为表现参数。`EffectOrigin` 置于对应部件下，随父级变换。各兵种可在子类中增加类型明确的引用与参数。 |
| 范围 | `VisualBounds` 使用根节点局部空间，覆盖动作范围。占位、体高、净空、命中和事件时间仍由模拟决定。 |

[UnitAppearanceSystem](../Assets/RtsDemo/Presentation/UnitAppearanceSystem.cs) 使用观战层已经按视角过滤的身体姿态、颜色与透明度。定义匹配时保留现有阴影、信号和战术图标，身体由 Prefab 绘制。失去识别、身体图层关闭、转为残骸或重开对局时，先停用整个层级，再回收对象。

## 复现固定开场

Unity 6000.7.0f1 的 Test Runner 中运行 PlayMode [UnitAppearancePlayModeTests](../Assets/RtsDemo/Tests/PlayMode/UnitAppearancePlayModeTests.cs)。样模保存在 `Assets/RtsDemo/Editor/Samples`，可用菜单 `RTS Demo/Unit Art/Rebuild opt-in sample` 重建。普通比赛不会加载测试样模。调试时调用 `spectator.LaunchMatch(config, new[] { sample })` 只启用指定定义，传入 `Array.Empty<UnitAppearance>()` 可关闭新定义。

- Twin Straits，种子 42，默认 4v4 席位和阵营，固定静止开场 16 个机动单位，额外部署全为陆地，无外部命令。
- 席位 0、4 的 111 显示相同样模与各自席位色，101 和 201 保留原表现。暂停时在全知与队伍 0 间切换，检查敌方消失与恢复。另将 111 生命值归零，提交一个 Tick 后检查残骸转换。
- 样模与回退分别重开，用 [TickDigest](../Assets/RtsDemo/Tests/Support/TickDigest.cs) 对照 Tick 0 至 30 的模拟状态，包含地图、尺寸、高度、通行输入和移动结果。此项只检查受控开场，整局观战与批跑对照另行记录。
