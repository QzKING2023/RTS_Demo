# 观战单位外观接入

## 实战动作检查范围

- 从 Spectator 的可见模型、部件、姿态与实战效果核对运动和事件，逐 Tick 对照真实位置、转向、射击、掉血与残骸。资产轮廓、接地与动作风格还需查看画面。
- 在效果仍存在时切换观察方和识别状态，检查画面上残留的身份线索及重新识别时的姿态。雷达、声呐用获准的信号位置核对，不能据此推断水下深度。
- 同样开场分别启用与停用新外观，对照模拟摘要。此处只覆盖固定交战，整局观战与批跑另行验证。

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

[UnitAppearanceSystem](../Assets/RtsDemo/Presentation/UnitAppearanceSystem.cs) 只把获准的身体姿态、颜色、透明度和动作交给 Prefab。阴影、信号和战术图标沿用原有图层。失去识别、切换观察方、关闭身体图层或重开对局时，先停用整个层级，再回收对象。把附属光效、投影和拖尾留在 Prefab 层级内。

## 动作与表现挂点

继承 `UnitAppearance`，重写 `protected override void OnMotion(UnitMotion motion)`。实战和预览通过 `model.Pose(motion)` 应用姿态，`model.Motion` 可读回。按绝对值设置子节点或着色器，不累加位移。暂停中可多次收到同一姿态。根节点直接使用已提交中心和方向，转向余量只作用于局部动作。

| 输入 | 约定 |
| --- | --- |
| `Tick`、`Time` | 30 Hz 的提交序号和比赛秒数。暂停保持，变速随提交推进。 |
| `Speed`、`Turn` | 实际水平速度占目录速度的比例，范围 0 到 1。带符号的转向余量在 −1 到 1 之间，向右为正，每 Tick 衰减。 |
| `AimDegrees`、`GroundNormal` | 相对主体的瞄准角（度）及局部地面法线。平地法线为 `Vector3.up`。 |
| `ShotTick`、`HitTick` | 本次连续识别中最近一次真实发射及掉血的 Tick，0 表示尚未发生。用冷却推进判定发射，耗能失败不会触发。 |
| `Fire`、`Hit` | 独立强度，从 1 分别用 5 和 6 个 Tick 衰减到 0，可与移动、转向及彼此重叠。 |
| `ShotNumber` | 连续观察期间的发射序号，从 1 开始。多挂点模型可在 `OnMotion` 中切换 `EffectOrigin`。 |
| `Death` | 存活为 0。全知或己方可见残骸时，转换后依次为 1/6 至 1，随后回收。基础样模直接隐去，子类可演出这六个 Tick。终局停止推进，未结束的摧毁动作立即回收。 |

姿态生效后读取挂点世界位置。发射闪光和首帧弹体从该点出现，闪光留在原地，弹体之后沿既有模拟轨迹。短光束起点跟随挂点，终点仍为实际事件位置。全图隐藏模型期间，持续识别的单位仍保留动作与发射记录。观察方切换或来源失去识别都会取消旧效果。

## 固定交战与截图

每个代表单位只需在自己的 PlayMode 测试中写 `[UnityTest] public IEnumerator Engagement() => FixedEngagement.Check(111);`，将参数换成 214 或 311 即可。测试脚本使用 `RtsDemo.Tests.PlayMode` 命名空间和 `#if UNITY_EDITOR`。在启动 Unity 前把 `B1_CAPTURE_DIR` 设为绝对输出目录可保存实战 PNG，文件名包含 ID、动作和 Tick。

[FixedEngagement](../Assets/RtsDemo/Tests/PlayMode/FixedEngagement.cs) 复用 Twin Straits 种子 42 的 4v4 静止开场，16 个机动单位，额外部署全为陆地。席位 0、4 选择指定阵营，各抽一个代表单位置于格 (34,12)、(37,12)，目标格互换。全知视角下沿岸相向移动，起点 XZ 分别为 (138,50)、(150,50)，首轮攻击在 Tick 15。检查攻击、受击、摧毁和重开后的坡道接地与双方视野。与同一开场的旧外观逐 Tick 对照模拟摘要。

两两对照可用 `using var duel = new FixedEngagement(); duel.Launch(111, 214);`。等一个渲染帧后调用 `duel.Step()` 推进一个 Tick，`yield return null` 等待表现更新。用 `duel.View` 调整机位，`duel.CaptureFrame(target, pixels)` 捕获当帧效果。测试夹具会恢复自动推进。

运行 [UnitMotionPlayModeTests](../Assets/RtsDemo/Tests/PlayMode/UnitMotionPlayModeTests.cs) 可单独检查样模。EditMode 的 `HeightEligibilityTests.IdentificationLossAndChangingTheViewDoNotChangeCommittedEvents` 用已有的水下单位 104、120 验证声呐仅显示水面上方 0.15 的匿名信号。

## 复现固定开场

Unity 6000.7.0f1 的 Test Runner 中运行 PlayMode [UnitAppearancePlayModeTests](../Assets/RtsDemo/Tests/PlayMode/UnitAppearancePlayModeTests.cs)。样模保存在 `Assets/RtsDemo/Editor/Samples`，可用菜单 `RTS Demo/Unit Art/Rebuild opt-in sample` 重建。普通比赛不会加载测试样模。调试时调用 `spectator.LaunchMatch(config, new[] { sample })` 只启用指定定义，传入 `Array.Empty<UnitAppearance>()` 可关闭新定义。

- Twin Straits，种子 42，默认 4v4 席位和阵营，固定静止开场 16 个机动单位，额外部署全为陆地，无外部命令。
- 席位 0、4 的 111 显示相同样模与各自席位色，101 和 201 保留原表现。暂停时在全知与队伍 0 间切换，检查敌方消失与恢复。另将 111 生命值归零，提交一个 Tick 后检查残骸转换。
- 样模与回退分别重开，用 [TickDigest](../Assets/RtsDemo/Tests/Support/TickDigest.cs) 对照 Tick 0 至 30 的模拟状态，包含地图、尺寸、高度、通行输入和移动结果。此项只检查受控开场，整局观战与批跑对照另行记录。
