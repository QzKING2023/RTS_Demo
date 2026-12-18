# 观战单位外观接入

## 实战动作检查范围

- 从 Spectator 的可见模型、部件、姿态与实战效果核对运动和事件，逐 Tick 对照真实位置、转向、射击、掉血与残骸。资产轮廓、接地与动作风格还需查看画面。
- 在效果仍存在时切换观察方和识别状态，检查画面上残留的身份线索及重新识别时的姿态。雷达、声呐用获准的信号位置核对，不能据此推断水下深度。
- 同样开场分别启用与停用新外观，对照模拟摘要。此处覆盖固定交战、受控双车路线与 Atlas 普通开局前 640 Tick，整局观战与批跑另行验证。

## 新增或替换一个兵种

**Atlas 移动单位第 2 批空军，16 款建模已验收**　[验收记录](replays/atlas/batch2/README.md) · [定稿清单](replays/atlas/batch2/approved.sha256) · [交付包](replays/atlas/batch2/README.md#定稿交付) · [工作间](../ArtSource/Atlas/Batch2/README.md) · [生成器](../Assets/RtsDemo/Editor/AtlasAircraftGenerator.cs) · [专项测试](../Assets/RtsDemo/Tests/EditMode/AtlasAircraftArtTests.cs)。在 `RTS Demo/Unit Art/Preview` 选择 `Atlas 02` 的 Fighters、Bombers、Transports、Scouts、Gunships 或 Torpedo Bombers。用 `All` 或 `Both` 同尺度对照，选阶级看单体。默认统一机体中心高度，`Flight bands` 在平地上区分低空和高空。侦察机和运输机页的 `Power` 切换雷达与状态灯，光学头和喷口转向仍可演示。[离线三维页](../Builds/AtlasBatch2/Gallery/Atlas-Batch2-3D.html)支持按 V 切换首轮与定稿，128、132、138 保持首轮文件。

- [UnitArtPreview.RenderAircraft](../Assets/RtsDemo/Editor/UnitArtPreview.cs) 通过 [AtlasAircraftStudyAppearance](../Assets/RtsDemo/Presentation/AtlasAircraftStudyAppearance.cs) 的 `Preview` 设置绝对姿态，再用 `Place` 按 `Center` 定高、按 `Keel` 落地。运输机 0% 为平飞，10.6% 喷口垂直向下，11% 开门到位，26.5% 吊钩到位，42.5% 收回，50% 落地。炮艇的封闭式发动机独立于下颌炮。140 的 `PodL`、`PodR` 各有六个 `Rocket` 挂点，预览下俯 18°，不计入两门炮的 `Muzzles`。136 的夹臂打开 51°，141 的双舱门打开 90° 后放雷。地面轮廓取中立姿态 LOD2，仅供预览。
- `RTS Demo/Unit Art/Rebuild Atlas mobile batch 2 studies` 重建 16 份 `Resources/UnitArtStudies/{id}`。C0 的 105、121 保持原状。121 预览采用无武装侦察机方案，与当前 C0 有武器的定义分开。其余 14 款尚无 C0 定义。实战接入前需核对正式目录、飞行层、载员与卸载事件、武器射界、雷达、护盾、残骸、选取与观察权限。

**Atlas 移动单位第 1 批九款建模已通过**　[验收记录](replays/atlas/batch1/README.md) · [工作间](../ArtSource/Atlas/Batch1/README.md) · [生成器](../Assets/RtsDemo/Editor/AtlasMobileGenerator.cs)。在 `RTS Demo/Unit Art/Preview` 选择五组 `Atlas 01` 之一。用 `Both` 同尺度对照，用 `Left` 或 `Right` 单独取景。可暂停、拖动姿态、切换席位与三档网格，`Engineers` 另有 `Ground` 和 `Water`。重建入口为 `RTS Demo/Unit Art/Rebuild Atlas mobile batch 1 studies`。

[本批修订](replays/atlas/batch1/README.md#两款复审)中，115、126 的姿态进度 0%、13.5%、25%、44%、50% 对应行军、支架外伸、支脚落地、抬升和后坐。116 v4 两根 40 mm 炮管随同一炮架俯仰，在 25% 和 75% 交替后坐，127 有四个炮口与四个导弹舱口。118 v5 的长管单炮随右前臂运动，左手可独立转动。三维页可[按 V 切换 116 与 118 的上轮稿](../Builds/AtlasBatch1/Gallery/Atlas-Batch1-3D.html#changes)。Unity 预览仅载入定稿。最后一次修订用 `AtlasMobileGenerator.GeneratePair` 单独重建 116 和 118，[全批 57 份文件摘要](replays/atlas/batch1/approved.sha256)已封存。

九款由 [AtlasMobileStudyAppearance](../Assets/RtsDemo/Presentation/AtlasMobileStudyAppearance.cs) 读取模型挂点和预览姿态，只保存在各自的 `Resources/UnitArtStudies`。102、115、116、118 与 C0 既有产品同号，保留原目录和默认绑定。125、126、127、168、169 暂无 C0 定义。预览半径与水线不参与模拟，正式接入时需按实际产品核对动作和拾取范围。

**Atlas M1d 战略设施**　[建模验收记录](replays/atlas/m1d/README.md) · [定稿清单](replays/atlas/m1d/approved.sha256) · [工作间](../ArtSource/Atlas/M1d/README.md) · [生成器](../Assets/RtsDemo/Editor/AtlasStrategicGenerator.cs)。在 `RTS Demo/Unit Art/Preview` 的四组 `Atlas M1d` 中选择一系。`Both` 分栏取景，`T2`、`T3` 查看单体，`Power` 比较展示状态。比例看[四系总装](replays/atlas/m1d/site.jpg)和[基地同屏](replays/atlas/m1d/base.jpg)。`Rebuild Atlas strategic studies` 重建八份绑定。

- 160～167 各用独立的 `Resources/UnitArtStudies/{id}`。偶数 T2、奇数 T3，仅接受陆地。C0 默认外观和模拟目录保持原样。
- [AtlasStrategicAppearance](../Assets/RtsDemo/Presentation/AtlasStrategicAppearance.cs) 只驱动展示姿态。停机时收回活动件、隐藏独立灯件，保留席位色。[专项检查](../Assets/RtsDemo/Tests/EditMode/AtlasStrategicArtTests.cs)覆盖隔离、分件、三档、供电切换和编辑器预览。
- 161 在 16∶9 的原生 55° 近景会裁切。复查时保留[原始宽屏](replays/atlas/m1d/urp-161-near-raw.jpg)，用 [4∶3](replays/atlas/m1d/urp-161-near-43.jpg) 或[同角度拉远](replays/atlas/m1d/urp-161-near-fit.jpg)看全貌。正式接入后再查实战状态、可见性、战略图标、选取与缩放。

**Atlas M1c 防御与探测**　[建模验收记录](replays/atlas/m1c/README.md) · [定稿清单](replays/atlas/m1c/approved.sha256) · [工作间](../ArtSource/Atlas/M1c/README.md) · [生成器](../Assets/RtsDemo/Editor/AtlasDefenseGenerator.cs)。在 `RTS Demo/Unit Art/Preview` 的五组 `Atlas M1c` 中选择一系，`All` 并排显示三个独立预览，也可按 T1、T2、T3 逐款查看。每个预览单独取景，比较占地请看[同比例总装](replays/atlas/m1c/site.jpg)。`Rebuild Atlas defense studies` 重建 15 份独立绑定。

- 145～159 各有一份 `Resources/UnitArtStudies/{id}`。不同等级采用独立 ID，不接受跨阶替换或飞行形态。C0 目录与默认外观保持原样。
- [AtlasBuildingStudy](../Assets/RtsDemo/Presentation/AtlasBuildingStudy.cs) 对 151～153、157～159 使用模型自身的 `Waterline` 挂点，限定在水面。145～150、154～156 可放在地面，水上形态装配 M1b 的 `Float`。三档共享枢轴和安装位置。
- [AtlasDefenseAppearance](../Assets/RtsDemo/Presentation/AtlasDefenseAppearance.cs) 仅由预览驱动。154～159 可用 `Power` 比较静止与运行，停机关闭灯件、保留席位条纹。三系塔没有供电开关。接入玩法前仍需核对正式目录、获准可见状态、拾取、战略图标与实际动作。

**Atlas M1b 扩张与升级**　[评审记录](replays/atlas/m1b/README.md) · [工作间](../ArtSource/Atlas/M1b/README.md) · [生成器](../Assets/RtsDemo/Editor/AtlasExpansionGenerator.cs)。`RTS Demo/Unit Art/Preview` 的 `Atlas M1b` 分栏显示 170～174。选择单体可切换阶级、挂件、形态、地面或水面和三个细节档，107、108、109 需关闭 `Simulation fit` 查看设计装配。`Rebuild Atlas expansion` 依次重建分件库、108 和九套独立外观。

- [AtlasBuildingStudy](../Assets/RtsDemo/Presentation/AtlasBuildingStudy.cs) 负责独立实例和显示高度。170～174 各注册一份 `Resources/UnitArtStudies`。同 ID 仓库的 T2、T3 按 `Resources/AtlasVariants/{id}-{tier}` 单独加载。175 仍无 C0 定义。三个电厂 ID 固定阶级，只有 108、175 有飞行预览，107 只落地。
- [AtlasRefitLibrary](../Assets/RtsDemo/Presentation/AtlasRefit/AtlasRefitLibrary.cs) 从分件板绑定 17 个安装件。每件保留独立枢轴与三档网格，挂点从 Rig JSON 还原，随主体切色、换档。浮台跟随根节点，其他装到上体。飞行时只关闭基础的渲染器，避免连带停用其子节点。
- [AtlasIndustryAppearance](../Assets/RtsDemo/Presentation/AtlasIndustryAppearance.cs) 驱动供电转子、仓库托盘和制造器夹模。升降、收纳及转移前后姿态仅用于造型检查。真实施工、订单同步和连续起降归 A1。

**Atlas M1a 开局基地**　[评审记录](replays/atlas/m1a/README.md) · [工作间](../ArtSource/Atlas/M1a/README.md) · [生成器](../Assets/RtsDemo/Editor/AtlasStructureGenerator.cs)。`RTS Demo/Unit Art/Preview` 的 `M1a · Opening site` 按 02B 设计占地同屏展示四栋建筑与 106、111。`Atlas M1a` 可分栏比较四款。单体和分栏模式下，`Simulation fit` 让现役建筑按当前模拟尺寸预览。用 `RTS Demo/Unit Art/Rebuild Atlas opening structures` 重建这四份绑定。

- 107、108、109 进入 `Resources/UnitAppearances`，保留 C0 目录半径和半高 0.6。175 单列 `Resources/UnitArtStudies`，不替换 101。转入正式目录前先核对 [Q435](gameplay/atlas/handoff.md#编号与价格复核)、设计占地、归一化、交付位置和移动通道。
- [AtlasStructureAppearance](../Assets/RtsDemo/Presentation/AtlasStructureAppearance.cs) 将基础和上体分开。三档网格共用枢轴。107 压头与转环、109 风扇随表现时间循环，不读取产能或私有进度。175 双门、108 行车完整行程由 `PreviewCycle` 演示。实战建筑在完工后显示。
- 108 的 M1b 绑定包含陆军滚轮、空军风扇、海军浮筒和两级增高件。有三维模型时，三张原挂件图层保留显示状态但不挂 `MaterialMeshInfo`。缺省外观仍走原图层。[EconomyVisualSystem](../Assets/RtsDemo/Presentation/EconomyVisualSystem.cs) 仅在允许查看生产信息时，将实际模块和阶级写入 `FactoryAppearanceState`，其他视角清空。[UnitAppearanceSystem](../Assets/RtsDemo/Presentation/UnitAppearanceSystem.cs) 随后按该状态切换模型上的互斥挂件和增高件。己方及全知可见，敌方即使光学识别到建筑，也看不到挂件或阶级。

**Atlas 第 0 批**　[评审记录](replays/atlas/batch0/README.md) · [制作流程](../ArtSource/Atlas/T1/README.md) · [生成器](../Assets/RtsDemo/Editor/AtlasT1Generator.cs)。`RTS Demo/Unit Art/Preview` 的 `Atlas T1` 按 113、123、111、124、106 排列。`RTS Demo/Unit Art/Rebuild Atlas T1 vehicles` 只重建四款新车的 Unity 绑定，使用现有 111 的材质与色板，分别引用自己的 AO。FBX 的 UV0 供近景 AO 采样，UV1 保留表面材质索引。所有细节档均开启 Read/Write。

- 113 和 106 走 `Resources/UnitAppearances` 默认目录。沿用 C0 目录尺寸、动作时间与观察资格。侦察车光学头缓慢扫视，工程兵的机械臂在实战中保持收拢，编辑器可以单独演示张合。
- 123 和 124 走 `Resources/UnitArtStudies`。`UnitAppearance.LoadStudies()` 只供预览与取景脚本调用。当前 C0 无对应定义，展示时借用 111 的显示比例，编辑器里的 `Simulation fit` 对这两款不显示模拟数据。后续正式接入需同步更新生成器、目录测试与绑定，避免同一 ID 在两处重复注册。

**外部精修示例**　[111 Linebacker](replays/atlas/111/README.md) 的正式网格来自 [Blender 源工程](../ArtSource/Atlas/Linebacker/README.md)。[LinebackerGenerator](../Assets/RtsDemo/Editor/LinebackerGenerator.cs) 用 FBX、AO 与 Palette 生成材质和默认 Prefab。菜单 Rebuild Atlas Linebacker 可重新绑定。FBX 开启 Read/Write，供 SpectatorPicking 在各档读取当前三角面。新版 111 只有一个中心动作挂点，历史双挂点样模的交替检查仅适用于双挂点产品。

参照 [样模生成器](../Assets/RtsDemo/Editor/UnitAppearanceSample.cs)，在 Unity 编辑器中生成并保存网格、材质和 Prefab。每个兵种可独立使用自己的目录。例如，把 111 的 Prefab 保存到 `Assets/RtsDemo/Presentation/Linebacker/Resources/UnitAppearances/111.prefab`，214 和 311 在各自目录中使用相同的 `Resources/UnitAppearances` 相对路径和各自的文件名。网格与材质由 Prefab 引用，可置于 Resources 外。提交生成的资产与 `.meta`。

Prefab 根节点挂 [UnitAppearance](../Assets/RtsDemo/Presentation/UnitAppearance.cs) 或其子类。在组件的 `UnitId` 填写稳定 Unit ID，每个 ID 只能有一个定义。Spectator 每次开局收集资源目录中的定义，按 ID 查找。删除某个 Prefab 再开局时，该 ID 使用原有的底盘和炮塔绘制。批跑通过 `SpectatorMatchRuntime` 安装规则目录，不读取这些资源。

| 约定 | 用法 |
| --- | --- |
| 坐标 | 根节点原点是已提交的模拟身体中心，+Z 为前，+Y 为上。根节点采用单位缩放，运行时统一乘以目录中的底盘半径和表现缩放。 |
| 接地 | 地面单位的脚底局部 Y 为 `-Space.HalfHeight / ChassisRadius`，106、111、113、214、311 均为 −1。悬浮与形变放在子节点或着色器中。 |
| 席位 | 在 `SeatRegions` 登记需要染色的 Renderer。使用材质属性块中的 `_SeatColor` 向量，约定与原有 `UnitSeatColor` 相同。样模使用 `UnitDotsUnlit`，UV0.x 从 0 到 1 表示席位色权重。`_VisualParams.x` 为图层不透明度。更新其他着色器参数时保留现有属性块。 |
| 动作 | `MovingParts` 引用可动枢轴，`MotionAmplitude` 为表现参数。`EffectOrigin` 置于对应部件下，随父级变换。各兵种可在子类中增加类型明确的引用与参数。 |
| 范围 | `VisualBounds` 使用根节点局部空间，覆盖动作范围。占位、体高、净空、命中和事件时间仍由模拟决定。 |

[UnitAppearanceSystem](../Assets/RtsDemo/Presentation/UnitAppearanceSystem.cs) 只把获准的身体姿态、颜色、透明度和动作交给 Prefab。阴影、信号和战术图标沿用原有图层。失去识别、切换观察方、关闭身体图层或重开对局时，先停用整个层级，再回收对象。把附属光效、投影和拖尾留在 Prefab 层级内。

## 动作与表现挂点

继承 `UnitAppearance`，重写 `protected override void OnMotion(UnitMotion motion)`。实战和预览通过 `model.Pose(motion)` 应用姿态，`model.Motion` 可读回。按绝对值设置子节点或着色器，不累加位移。暂停中可多次收到同一姿态。根节点在相邻的两个获准 Tick 之间插值，转向余量只作用于局部动作。

镜头在当帧固定步结束后调用 [`SpectatorMotion.TryGetPose(manager, unit, out var pose, out var continuity)`](../Assets/RtsDemo/Presentation/SpectatorMotion.cs)。`pose.Center` 和 `pose.HeadingRadians` 与模型、旧外观和战术标记共享同一基准，不含装饰性振动、倾斜、抬高或形变。插值相位取 ECS 显示时间与最近一次固定步时间之差除以 1/30 秒，限制在 0 至 1。暂停冻结相位。

选择和跟随需要同时保存本局的 `Entity` 和 `continuity`。每帧重验，包括全图。查询失败或该实体的 `continuity` 改变就解除目标。即使只在两帧之间失去一个 Tick 的光学识别，旧记录也会失效。暂停切队调用 `ApplyObserverIntel` 立即重验，双方都能识别的对象保持同一身份，新观察方的插值从当前样本重新开始。重开时清除本局引用。

| 输入 | 约定 |
| --- | --- |
| `Tick`、`Time` | 30 Hz 的最新提交序号和插值后的表现秒数。暂停保持，变速随比赛推进。 |
| `Speed`、`Turn` | 实际水平速度占目录速度的比例，范围 0 到 1。带符号的转向余量在 −1 到 1 之间，向右为正，每 Tick 衰减。 |
| `Travel` | 连续获准的相邻样本间累计水平行程，单位为世界长度，随渲染相位插值。轮组按行程和显示半径取绝对转角，隐藏模型后保留连续观察历史。失去识别时与其余动作一起清空。 |
| `AimDegrees`、`GroundNormal` | 相对主体的瞄准角（度）及局部地面法线。平地法线为 `Vector3.up`。 |
| `ShotTick`、`HitTick` | 本次连续识别中最近一次真实发射及掉血的 Tick，0 表示尚未发生。用冷却推进判定发射，耗能失败不会触发。 |
| `Fire`、`Hit` | 独立强度，从 1 分别用 5 和 6 个 Tick 衰减到 0，可与移动、转向及彼此重叠。 |
| `ShotNumber` | 连续观察期间的发射序号，从 1 开始。多挂点模型可在 `OnMotion` 中切换 `EffectOrigin`。 |
| `Death` | 存活为 0。全知或己方可见残骸时，转换后依次为 1/6 至 1，随后回收。基础样模直接隐去，子类可演出这六个 Tick。终局停止推进，未结束的摧毁动作立即回收。 |

姿态生效后读取挂点世界位置。旧外观使用插值后的中心。模型的首个可见 Tick 内，闪光和弹体随当前挂点移动。之后闪光留在最后的发射位置，弹体沿既有模拟轨迹。短光束起点跟随挂点，终点仍为实际事件位置。全图隐藏模型期间，持续识别的单位仍保留动作与发射记录。观察方切换或来源失去识别都会取消旧效果。

## 固定交战与截图

[AtlasStructureArtTests](../Assets/RtsDemo/Tests/EditMode/AtlasStructureArtTests.cs) 检查四款的注册、三档资源、接地、挂点与可重复姿态。设置 `ATLAS_M1A_CAPTURE` 为绝对路径可保存分栏与同屏预览。[AtlasStructurePlayModeTests](../Assets/RtsDemo/Tests/PlayMode/AtlasStructurePlayModeTests.cs) 检查三款现役建筑的选取、跟随、暂停、全图恢复和母厂模块的观察权限，在 1920 × 1080 目标上检查三档网格与图标互斥。普通 Twin Straits 1v1，双方 Atlas、种子 42，保留车辆等其他外观，单独开关三款建筑模型，逐步比对前 640 Tick 的 `TickDigest`。

[AtlasVehicleArtTests](../Assets/RtsDemo/Tests/EditMode/AtlasVehicleArtTests.cs) 检查目录隔离、三档资源、接地、枢轴、席位色和可重复姿态。设置 `ATLAS_T1_CAPTURE` 为绝对目录可导出五车双排预览图 `editor.png`。[AtlasVehiclePlayModeTests](../Assets/RtsDemo/Tests/PlayMode/AtlasVehiclePlayModeTests.cs) 检查 113 与 106 在移动中的选取、跟随、停表、全图恢复，另以 1280 × 720 相机检查三档网格与图标互斥。双车路线保持相同配置，切换默认和空外观集合，在 48 个提交步逐一比对 `TickDigest`。

每个代表单位只需在自己的 PlayMode 测试中写 `[UnityTest] public IEnumerator Engagement() => FixedEngagement.Check(111);`，将参数换成 214 或 311 即可。测试脚本使用 `RtsDemo.Tests.PlayMode` 命名空间和 `#if UNITY_EDITOR`。在启动 Unity 前把 `B1_CAPTURE_DIR` 设为绝对输出目录可保存实战 PNG，文件名包含 ID、动作和 Tick。

[FixedEngagement](../Assets/RtsDemo/Tests/PlayMode/FixedEngagement.cs) 复用 Twin Straits 种子 42 的 4v4 静止开场，16 个机动单位，额外部署全为陆地。席位 0、4 选择指定阵营，各抽一个代表单位置于格 (34,12)、(37,12)，目标格互换。全知视角下沿岸相向移动，起点 XZ 分别为 (138,50)、(150,50)，首轮攻击在 Tick 15。检查攻击、受击、摧毁和重开后的坡道接地与双方视野。与同一开场的旧外观逐 Tick 对照模拟摘要。

两两对照可用 `using var duel = new FixedEngagement(); duel.Launch(111, 214);`。等一个渲染帧后调用 `duel.Step()` 推进一个 Tick，`yield return null` 等待表现更新。用 `duel.View` 调整机位，`duel.CaptureFrame(target, pixels)` 捕获当帧效果。测试夹具会恢复自动推进。

`duel.Step(.5f)` 在相邻提交正中取景，默认相位 1 保留 B1 的提交帧检查。把 `B2_MOTION_CAPTURE_DIR` 设为绝对输出目录，运行 `UnitMotionPlayModeTests.MixedAppearancesShareEachFrameAndKeepCommittedActionTimes`，可保存 1280×720 全知视角下的连续帧。111 对旧 311、311 对旧 111 使用近景，214 对旧 111 使用战术机位。文件名中的 `half` 与 `end` 分别对应同一 Tick 的中间和终点。测试覆盖第 1 至 19 Tick，在第 1、2 和 14 至 17 Tick 取图。

运行 [UnitMotionPlayModeTests](../Assets/RtsDemo/Tests/PlayMode/UnitMotionPlayModeTests.cs) 可单独检查样模。EditMode 的 `HeightEligibilityTests.IdentificationLossAndChangingTheViewDoNotChangeCommittedEvents` 用已有的水下单位 104、120 验证声呐仅显示水面上方 0.15 的匿名信号。

## 复现固定开场

Unity 6000.7.0f1 的 Test Runner 中运行 PlayMode [UnitAppearancePlayModeTests](../Assets/RtsDemo/Tests/PlayMode/UnitAppearancePlayModeTests.cs)。样模保存在 `Assets/RtsDemo/Editor/Samples`，可用菜单 `RTS Demo/Unit Art/Rebuild opt-in sample` 重建。普通比赛不会加载测试样模。调试时调用 `spectator.LaunchMatch(config, new[] { sample })` 只启用指定定义，传入 `Array.Empty<UnitAppearance>()` 可关闭新定义。

- Twin Straits，种子 42，默认 4v4 席位和阵营，固定静止开场 16 个机动单位，额外部署全为陆地，无外部命令。
- 席位 0、4 的 111 显示相同样模与各自席位色，101 和 201 保留原表现。暂停时在全知与队伍 0 间切换，检查敌方消失与恢复。另将 111 生命值归零，提交一个 Tick 后检查残骸转换。
- 样模与回退分别重开，用 [TickDigest](../Assets/RtsDemo/Tests/Support/TickDigest.cs) 对照 Tick 0 至 30 的模拟状态，包含地图、尺寸、高度、通行输入和移动结果。此项只检查受控开场，整局观战与批跑对照另行记录。
