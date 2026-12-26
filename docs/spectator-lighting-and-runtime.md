# 观战画面怎样用好一盏太阳，以及实机为什么会卡

2026 年 12 月 23 日 · 阶段 2（渲染底座重构与画面质变）研究建议。代码基于本地 `main` 的 `e59d930`。对照 Orca 工作树 `phase2-0` 中 `docs/rendering-upgrade-tech.md` 的交火、工业、光照和残骸章节。本文不改变玩法、验收标准或已经确定的地形模拟方案。

**第一段值得做的画面是 T1 轻型坦克（111）驶出崖影，在水边开火。** 先看见炮塔被太阳照亮，再看见履带离开阴影。主炮后坐时，火光扫过前装甲和旁边的堤岸。近处能分清打在护盾、泥土还是水面，拉远后仍能辨认来袭方向和受击方。整段只需要一盏平行光，普通炮弹不带实时点光源。

原稿的屏幕尺寸分级、发射与命中分开记录、席位色保护和共享粒子池都值得保留。我建议再做三件事。**让静态景物提前算好日照，把近景的实时阴影留给能动的东西。让一次射击同时影响材质、地面和空气。把烟尘的成本按屏幕上重复绘制的面积来管。** 至于游戏时间落后，已有记录最该优先追查的是战略 AI 做决策的那几帧。

## 一、先看当前画面已经做到了哪一步

| 查到的事实 | 对升级的影响 |
| --- | --- |
| [观战场景](../Assets/Scenes/Spectator.unity)设置了天空盒，`m_Sun` 为空，场景无灯光组件。[搭建工具](../Assets/RtsDemo/Editor/SpectatorSceneSetup.cs)明确关闭相机 HDR。[天空着色器](../Assets/RtsDemo/Presentation/CoastSky.shader)已画出山脊和天际色。 | 常用俯角下天空很少入镜。太阳最有价值的表现是装甲、地表和水面一起回应它。手改场景还要同步搭建工具，防止重建后丢失。 |
| [车体材质](../Assets/RtsDemo/Presentation/Linebacker/Linebacker.shader)和[地表材质](../Assets/RtsDemo/Presentation/BattlefieldUnlitOpaque.shader)都用固定向量 `(-60, 73, 32)`。前者已有涂装分区、环境遮蔽、高光和磨损。后者已有云影。[战场绘制](../Assets/RtsDemo/Presentation/BattlefieldRenderer.cs)沿同一方向手工投射崖影、树影，[单位绘制](../Assets/RtsDemo/Presentation/UnitVisualSystem.cs)另有脚下暗影。 | 在场景放一盏灯，现有材质仍沿旧方向明暗分面。换方向时还会出现两套投影。用原向量作第一套正午参数，逐项替换才能看清增益。 |
| [PC 管线](../Assets/Settings/PC_RPAsset.asset)允许 HDR 和主光阴影，阴影图为 2048，距离 50，四级级联。深度纹理、不透明颜色纹理均开启。[PC 渲染器](../Assets/Settings/PC_Renderer.asset)中屏幕空间环境遮蔽功能处于启用状态，主体着色器没有直接采样它。[模型生成器](../Assets/RtsDemo/Editor/AtlasModelBuilder.cs)还关闭了投影和接收阴影。 | 资源配置、实际执行的渲染通道、画面是否使用了结果是三个问题。需要分别核对。当前不能认定每帧已付出完整的阴影或环境遮蔽成本。 |
| [弹体绘制](../Assets/RtsDemo/Presentation/ProjectileVisualSystem.cs)已有实例化弹体和短促炮口闪光，主体上限 256、闪光上限 32，主体满额后提前退出遍历。没有通用战斗粒子系统。 | 晚遍历到的炮口也可能丢失。继续加大数组容量，依旧没法稳定呈现同刻命中，或者保证玩家关注的目标有反馈。 |

## 二、整张地图共用同一片阳光

### 先把太阳、环境光和材质统一起来

沿用[美术规范](art-bible.md)的暖日光、偏冷的天空补光、冷调岩海和固定三档天光。每档只维护一份太阳方向与颜色、上下半球环境色、天空反射、薄雾和固定曝光。用一个 Directional Light 作为 `RenderSettings.sun`。以指向光源的向量为准，灯的 forward 取反，天空亮区、云影投影、水面高光和地面影子都从它推导。旋转相机时只允许观察方向相关的高光移动。小范围炮击不能引起全屏曝光抽动。

1. **近看装甲。** 保留 76 份 `Atlas.mat` 共用的 `_Paints` 分区。先给漆面、裸金属、灯、席位色各做一组粗糙度、金属度和自发光参数，用一盏主光、预过滤天空反射和现有 `_Occlusion` 塑形。微法线只留给能看清纹理的近景。背光面的席位色设亮度下限，强反光设上限。云影调制环境和普通材质的直射光，避开席位标记、告警和 HUD。
2. **按光的来源处理阴影。** 太阳可见度只影响直射光和太阳高光。模型缝隙的烘焙遮蔽主要作用在环境光。近景若加屏幕空间遮蔽，先取两种遮蔽中较强的一种并限制最暗值，防止重复相乘。炮口、炉火和指示灯保留独立发光。让履带底下暗、背光装甲仍有颜色、灯在阴影里仍可辨认。
3. **后处理最后接。** 做独立的观战 Volume 和固定曝光，先保住线性光照，再比较项目计划的 ACES 与现有 Neutral 配置下八种席位色的可辨性。只让高亮光源产生小范围泛光，必要时由特效自己画一圈柔光。深墨外轮廓放在色调映射后、HUD 前，避开内部每条铆缝。全图用直接着色的图标，停掉专为近景服务的后处理。

URP 17.7 的 `ShaderLibrary/RealtimeLights.hlsl` 中，无参 `GetMainLight()` 把阴影衰减设为 1。对不透明物体，用 `TransformWorldToShadowCoord(positionWS, false)` 和带世界坐标、阴影遮罩的 `GetMainLight(shadowCoord, positionWS, shadowMask, true, false)`，并接好主光阴影变体。另行开启投影者的 Renderer 和 `ShadowCaster` 通道。颜色、深度、法线和投影都要遵守同一套建造裁切、厂房通道和可见性条件，防止门已打开，影子还挡着出口。[Unity 自定义阴影说明](https://docs.unity.com/en-us/engine/6000.7/manual/materials-and-shaders/shaders/writing-custom-shaders-urp/use-built-in-shader-methods/shadows)

### 崖影能遮住多高，提前算一次

三个固定太阳方向给了我们一个很实用的条件。对不变的山体，从上往下给每个位置存一个数，表示**该处升到多高才能看见太阳**。同一点上，地面仍在阴影中，车顶可以先见光。它只供画面读取，不参与寻路、视野、射线命中或模拟存档。

设水平位置为 `p`，朝太阳的水平单位向量为 `u`，太阳仰角为 `α`，静态地表高度为 `H`。在编辑器或地图生成完成时，计算当前预设的遮光上界。

```text
B(p) = max over s > ε [ H(p + s·u) − s·tan(α) ]
Vstatic = smoothstep(B(p) − w, B(p) + w, y + bias)
Vsun = min(Vstatic, Vdynamic)
```

`s` 用世界距离，采样到地图边界为止。`ε` 跳过自身，无遮挡处用低于地图下界的值。`y` 为当前表面点的世界高度。`bias` 补偿离散采样，`w` 控制过渡宽度。沿阳光传播方向扫描时，上游遮光高度每走一步降低 `Δs·tan(α)`，再与新经过的地形取较高值。可在旋转到光照方向的规则网格上扫描，预处理成本随纹素数增长。把单位逐帧沿光线采样的成本换成查表和一次比较。这里的公式是本项目提案，思路参考了 [SIGGRAPH 的地形天光可见性预计算](https://advances.realtimerendering.com/s2006/Course_26_SIGGRAPH_2006.pdf#page=150) 和 [AMD 对投影者与接收者的区分](https://gpuopen.com/learn/optimizing-terrain-shadows/)。

- 当前预设用一张 `1024×1024 R16` 存相对地图基准的高度，配一张 `R8` 存天空开阔度，共 **3 MiB**。三档日照同时常驻并共用开阔度为 **7 MiB**。均按无 mip、无对齐和中间缓存估算。实际分辨率要按最窄崖口和近景每纹素占多少屏幕像素选取。高度比较后再滤波，避免线性插值把悬崖边缘拉成一条虚假斜坡。
- 仅烘下方连续为实体的静态地形。树冠、悬空结构、可摧毁建筑及单位不满足这个条件。多层遮挡用近景阴影图或专用简模。地图或天光参数改变时按版本换图，暂时缺图就走原日光。关闭被替代的旧崖影，保留独立的树影直到树木有新方案。用近景真实阴影作参考，若斜向细脊明显漏光，优先改采样或改用固定光源的静态深度图。
- `Vdynamic` 来自可见性规则允许的动态投影者。远处分量渐变至 1，山体阴影仍在。近平行光影与脚下暗斑交接时只保留很薄的接触暗部。贴地暗斑不横跨断崖，不贴到水下单位上。视锥外能投影进画面的已识别大物体仍需考虑。

### 用已算出的屏幕尺寸决定哪里值得花钱

[当前投影代码](../Assets/RtsDemo/Presentation/SpectatorProjection.cs)已算出包围盒投影的长边，并针对有细节网格的单位设置了往返阈值。直接复用其结果。下面两列像素值分别是放大进入和缩小退出，右侧是建议新增的表现。

| 档位 | 进入 / 退出 | 光照、材质与特效 |
| --- | --- | --- |
| 近景 | 210 / 180 px | 关节与炮管完整运动，近景阴影优先给关节轮廓、车体和大建筑。保留反射、近景磨损、烟、火星。 |
| 中景 | 106 / 90 px | 共用简化材质与实例数据。大物体用简化投影轮廓，小物体淡到脚下暗斑。留下炮口、短曳光、命中和少量尘烟。 |
| 战术剪影 | 48 / 40 px | 强化轮廓、席位色与受击部位，停掉小单位实时投影、微法线和持续烟羽。 |
| 战术符号及全图 | 低于 40 px 或强制全图 | 已切换为符号的单位不再绘制三维模型和投影。只在允许的世界位置表达短暂交火，不把避让挪位后的图标坐标当炮口。 |

阴影距离按相机与可见交火区的实际距离分档，首次可比较近景 2048 两级、中景 1024 单级、全图关闭动态阴影。投影者同时受数量与三角形预算约束。频繁缩放用迟滞，避免每帧改全局质量或新建渲染目标。高空跟踪时以当前机体和地面受影区能否同时覆盖来选，宁可回退到简化投影也不要把四级阴影铺满整张地图。[Unity 的级联开销说明](https://docs.unity.com/en-us/engine/6000.7/manual/lighting-overview/shadows/shadow-realtime/shadow-cascades/performance)

[现有染色](../Assets/RtsDemo/Presentation/UnitAppearance.cs)用 `MaterialPropertyBlock`。Unity 明确说明 [它与 SRP Batcher 不兼容](https://docs.unity.com/en-us/engine/6000.7/script-reference/unityengine/materialpropertyblock)。近景少量可动模型可以先保留这条路径。中景将姿态、席位、损伤作为实例数据，同网格、同材质、同细节档成批绘制。静态材质走 SRP Batcher。验收时看实际提交和中断合批的原因，不能把两条路径的预期收益相加。

战术图标当前使用的 [UnitDotsUnlit](../Assets/RtsDemo/Presentation/UnitDotsUnlit.shader) 是透明混合、关闭深度写入的路径。保留它来画符号、辅助层和真正需要透明的特效。中景车体要有能写深度的独立不透明路径，按网格、材质和空间分区组批，否则既难提早剔除被挡住的像素，也难给轮廓和受影提供可靠深度。低画质优先留住统一太阳、冷暖分面、短接地暗影和清晰命中。高画质才逐项增加近景关节投影、钢板反射和软烟。

## 三、让炮火照到周围，把烟留给看得见的地方

[《风暴之门》的画面调整](https://playstormgate.com/news/stormgate-patch-0-3-0)同时做了两件事，提亮单位背光面，并让命中更快、遮挡更小。这对俯视 RTS 很重要。一次命中的亮点只要准时出现，烟可以很少。以下时长均为按正常游戏速度设计的起调值。

| 事件 | 近景该看到什么 | 密集交火时优先保留什么 |
| --- | --- | --- |
| 发射 | 前 40～70 毫秒内炮口亮起、炮管后坐，车首和邻近地面出现短促暖光。随后一小股尘烟沿炮口方向散开。 | 炮口位置和方向。删掉后续烟片，保留后坐。 |
| 飞行 | 弹头加短带，导弹尾迹按已走过的距离采样。弹速快于一帧时画本帧扫过的可见段。 | 保留方向和最小可读宽度。不得凭缺失信息补齐整条射线。 |
| 命中 | 金属向外迸火星，泥土形成扇形尘幕，水面先出白冠再散开环纹，护盾只在接触点扩散一圈。 | 第一帧保留介质与位置。一次主爆炸只触发一次，溅射目标各自响应，不重复炸一整圈。 |
| 持续状态 | 工程焊枪亮度随实际出力，受损部件冒定量短烟。残骸火点先灭、余烬再暗。 | 先撤飘烟和零散火星，保留正在施工、护盾破裂和关键单位被摧毁的区别。 |

### 一次可见事件，分给三种便宜的画法

1. **车体和弹道。** 在[武器发射](../Assets/RtsDemo/Simulation/LandCombatSystem.Mounts.cs)和[命中裁定](../Assets/RtsDemo/Simulation/MatchResolution.cs)旁输出可选的只读记录。按模拟刻、弹号、事件种类和必要的子序号去重。一次呈现跨多刻时一起消费，发射与命中同刻也各有一次反馈。车首或受击部件通过实例参数短促提亮。火焰片、细曳光与冲击环用同材质实例批次。时间取插值后的游戏时钟，暂停冻结，切换观战队伍或跳转时清空旧状态，恢复时不补播积压烟雾。无画面运行时不分配这条队列，不占用玩法随机数。
2. **地面受光。** 普通开火不建点光源。稀疏时，把暖色衰减斑投到近处实际接收面，按地面高度、法线、介质和同一侧的地形裁掉穿崖部分。车体只对自己的事件响应。密集时再比较另一种画法，把允许显示的闪光累加到覆盖交火区的 `256×256 R8` 强度图，地表统一采样一次。单图 **64 KiB**，没有 GPU 回读。世界坐标对齐、覆盖范围外归零、每帧清空。跨崖、多层和水陆相交处改用局部几何或跳过。此图只代表近地闪光，不代表有高度和遮挡关系的完整照明。若只有几发，额外通道和全地表采样可能更贵。
3. **空中的烟尘。** 优先尝试按战场分区、材质和生命周期共用世界空间发射器。零散火星用短寿命弹道，烟尘用少数翻页序列和统一风向。按权限分开管理，能逐条撤销，或在失去权限时清空相关分组并仅从仍合法的事件重建。避免给每个单位挂一套每帧更新的粒子脚本。这个组织方式可参考 [Tuatara Games 共用一套特效系统的复盘](https://www.unrealengine.com/en-US/tech-blog/optimizing-blood-and-vfx-systems-in-ue5-for-let-them-come-onslaught) 和 [Unity 定点发射接口](https://docs.unity.com/en-us/engine/6000.7/script-reference/unityengine/particlesystem/emit)。[Riot 的 Swarm 复盘](https://www.riotgames.com/en/news/the-tech-behind-swarm)也提示应避免让地面闪光等待全部烟尘模拟完成。

### 把最拥挤的交火区也管起来

保留有界缓冲和每帧最大提交量以控制 CPU 与内存。另给可选烟尘两道面积限制，建议起点为全屏像素数的 **15%**，以及每个 `128×128` 屏幕分区的 **50%**。在 `2560×1600` 下，前者为 614,400 像素。若每片烟都是 `64×64` 的朝向相机四边形，分散时约容纳 150 片，完全挤在同一分区时只容纳两片。密集区可以用一片序列烟替代多片重叠烟，炮口和命中另留受限名额。

- 以屏幕相交面积累计仍存活的烟片，叠在同一像素上要重复计数。按分区先给关键反馈留名额，再按焦点、投影大小和稳定事件序号挑选。对连续烟束估计整束包围盒与存活数，避免 CPU 逐粒回读。若使用分组粒子系统，可先用保守上界。
- 超出限额先合并同类烟、缩短寿命、缩小覆盖，再减次要碎片。调低透明度能改善可读性，绘制工作仍在。仅当大面积柔烟的重复绘制确实昂贵时，考虑宽高各减半的独立烟层与深度感知上采样。锐利曳光、火花和轮廓保留全分辨率。[NVIDIA 对低分辨率烟雾的适用范围和合成成本有详细说明](https://developer.nvidia.com/gpugems/gpugems3/part-iv-image-effects/chapter-23-high-speed-screen-particles)。
- 面积是调度估计，不能换算成 GPU 毫秒数。先按固定画质和镜头档限制成本。以后如有可靠 GPU 计时，再用持续超时与缓慢恢复控制烟量。单次战略 AI 卡顿不应触发画面反复降级。

**战争迷雾先于所有名额分配。** 沿用[队伍视角](adr/0011-team-view-information-boundary.md)、[匿名接触目标](adr/0022-contact-targeting-and-hidden-height.md)与[本队推算弹道](../Assets/RtsDemo/Presentation/UnitAppearanceSystem.cs)。发射点、途中每段、命中点分别核对事件当刻和当前观看权限。只见落点时不反推出炮口。只见己方发射时，不让隐藏的命中提前截短推算弹道。换队或失去识别当帧清理投影、反射、烟雾、受光图、泛光历史与残留轨迹。全知事件不能先占满一个共享队列，否则看不见的战斗也会挤掉眼前的反馈。一个有效的反例是在迷雾外增加大量完全不可见的炮击，合法画面和名额应保持一致。

## 四、CPU 总占用低，为什么游戏时间仍会落后

**本项目已有多线程。** Burst 负责把兼容的 C# 编译为优化过的本机指令。Job System 负责分发工作。异步只说明调用方可以稍后取结果，和使用几条线程是两个问题。一个 Job 可以用 Burst 编译后在当前线程同步运行，也可以交给工作线程并行执行。[Unity 的 Burst 说明](https://docs.unity.com/en-us/engine/6000.7/manual/programming-environment/script-compilation/burst/introduction-to-burst)与[作业调度说明](https://docs.unity.com/en-us/engine/6000.7/manual/scripting/programming-distribute-work-threads/job-system/creating-jobs)

| 当前入口 | 实际执行方式 |
| --- | --- |
| [视野](../Assets/RtsDemo/Simulation/IntelQuery.cs)与[移动、索敌、弹体](../Assets/RtsDemo/Simulation/LandCombatSystem.cs) | 视野和索敌各按参与计算的实体数决定，移动提案按移动指令数决定，达到 64 才并行，每批 32。弹体飞行达到 32 才并行，每批 16。小规模时走当前线程。场上 100 辆车不代表同时有 100 条移动指令。 |
| [模拟调度与计时](../Assets/RtsDemo/Simulation/StageDiagnostics.cs) | `RunParallel` 在 `Schedule` 后立即调用 `Complete`。工作线程可以同时算，调用方要等完成才能继续，也可能自己执行部分工作。因此 `JobComplete` 含等待和执行，不能全部当成空转。[Unity 对 Complete 的说明](https://docs.unity.com/en-us/engine/6000.7/script-reference/unity/jobs/jobhandle/complete) |
| [单位绘制数据](../Assets/RtsDemo/Presentation/UnitVisualSystem.cs)与[模型同步](../Assets/RtsDemo/Presentation/UnitAppearanceSystem.cs) | 前者有两次带依赖的 `ScheduleParallel`，每个作业内部能并行。后者仍由主线程逐项查组件、驱动关节、开关模型和处理厂房出口。项目也启用了多线程渲染配置，不能单凭开关判断实际负载。 |
| [战略 AI](../Assets/RtsDemo/AI/StrategicAiSystem.cs) | 逐席观察、评估并执行决策。常规路径通常每 15 刻集中一次，缺电时会加快，刚断电会立即响应。另有专用大规模配置按席位错开。不能由 4v4 这个标签推断使用了后者。 |

### 工作线程确实执行过，卡顿也确实很集中

下表取自本机 2026 年 12 月 22 日的[双入口实机报告](../Builds/Benchmarks/20261222-221059-dual/dual-ledger-report.md)及同目录的 [3v3 原始数据](../Builds/Benchmarks/20261222-221059-dual/CrossfireCanal/report.json)和 [4v4 原始数据](../Builds/Benchmarks/20261222-221059-dual/SetonsIsthmus/report.json)。这些文件只在保存了该批报告的本机可用。旧版本 `f5b7b9e1`，Core Ultra 9 275HX、RTX 5070 Laptop，2560×1600，阿特拉斯开局，近景，种子 17，各约 30 秒。两段都没达到持续双向交火要求，平均活动机动单位仅 74 和 87。当前分支已更新 AI、运输、战略武器和表现代码。

| 观测量 | 交火运河 3v3 | 西顿地峡 4v4 |
| --- | ---: | ---: |
| 约 30 秒现实时间内推进的游戏时间 | 24.47 秒，0.816 倍速 | 17.47 秒，0.582 倍速 |
| 已计时模拟作业在工作线程累计执行 | 3,246.96 ms | 3,104.76 ms |
| 同类作业在主线程累计执行 | 282.72 ms | 255.41 ms |
| `Complete` 累计耗时 | 674.62 ms | 534.52 ms |
| 战略 AI 占实际经过时间 | 69.43% | 79.70% |
| 其中执行决策 `Apply` 占实际经过时间 | 64.17% | 74.28% |
| 已计时的表现层 CPU 工作占实际经过时间 | 9.19% | 6.07% |
| 帧间隔 P95 / P99 | 7.80 / 466.03 ms | 23.89 / 716.52 ms |
| 超过 100 ms 的帧数 / 总帧数 | 48 / 2,166 | 35 / 1,246 |
| 这些长帧占整个窗口时长 | 71.7% | 80.7% |
| `Apply` 非零的模拟刻数 / 总刻数 | 48 / 734 | 35 / 524 |
| 每个发生决策的模拟刻，所有席位 `Apply` 合计均值 | 401.08 ms | 637.04 ms |

复核方法是按 `Frame` 将 `FrameSamples.DurationMs > 100` 与 `Stages[Name=Apply].Samples.Ms > 0` 对齐。两边的帧号集合在两局中均完全相同。长帧时间占比为这些帧的帧间隔之和除以全部帧间隔之和。约 2%～3% 的帧占去了大部分观看时间，这就是只看 P95 会漏掉的体验。`Apply` 本身计时也很长，足以优先排查。具体哪个函数最慢，仍需细分。

`JobOnWorkers` 来自非零线程索引的计时之和，能证明工作线程运行过。它和主线程、父子阶段有重叠，不能加总或换算为整机 CPU 百分比。举例说，在 16 个逻辑处理器上，一条线程满载在简单均分的总表里仅占约 6.25%。这两份报告没有进程 CPU 占用曲线，主线程计时含等待，GPU 帧计时也不可用。仅凭低总占用无法判断显卡是否空闲。

**如何区分等待和计算。** 当前[项目设置](../ProjectSettings/ProjectSettings.asset)为 `enableFrameTimingStats: 0`。以后获准采集正式包数据时，先确认 [FrameTimingManager 在运行时可用](https://docs.unity.com/en-us/engine/6000.7/script-reference/unityengine/frametimingmanager/isfeatureenabled)，并检查实际返回的 GPU 样本。把下列信号对到同一帧或相同的决策窗口。标记含义见 [Unity Profiler 手册](https://docs.unity.com/en-us/engine/6000.7/manual/analysis/profiler/markers)。

| 看见的现象 | 优先核对 |
| --- | --- |
| 主线程正执行 `Apply`，渲染线程长时间处于 `Gfx.WaitForCommands` | 主线程是否迟迟没有交出画面，继续细分战略 AI 和模型同步。 |
| `WaitForJobGroupID` 很长 | 展开其子项，看调用线程自己做了多少工作，再查最后完成的依赖。 |
| `Gfx.PresentFrame` 很长 | 同看 GPU 时间、垂直同步和限帧设置。确认是 GPU 忙后，再分别查阴影、全屏处理和重复绘制。 |
| 同样单位数量下，工作集、Unity 已分配量和专用显存走势不同 | 分开追查 CPU 对象、驱动及纹理和渲染目标的驻留。线程数量不能解释具体对象归属。 |

### 先让最慢的决策少做重复工作

以 4v4 的旧窗口作数量级估算。若要在 17.47 秒内做完原来 30.02 秒的工作，且其他耗时完全不变，`Apply` 就要从 22.30 秒降到约 9.75 秒，即约 **2.29 倍**的处理速度。即使达到这个平均值，35 次决策平均还要约 279 毫秒一次，仍会有显著停顿。这个假设只用于区分追上时间和消除卡顿两个目标，不能预测改造收益。

1. 先在 `Apply` 内分开统计选址、出厂通路检查、生产、调兵等耗时与调用次数。[选址逻辑](../Assets/RtsDemo/AI/FactionDoctrine.cs)会反复枚举候选、复制已知建筑，再检查增建前后是否还能出厂。[出厂检查](../Assets/RtsDemo/Simulation/AtlasFactoryExit.cs)会重算连通关系。这是代码中值得验证的候选，尚无函数级归因。
2. 同一份合法观察内，预建建筑空间索引，复用增建前的出口判断和临时数组。保留[现有不可变地形缓存](../Assets/RtsDemo/AI/AtlasFactoryPolicy.cs)。增建后的连通关系可能跨越多个局部区域，必须重算受影响的整组建筑。任何占位、订单、观察权限或假设方案变化都要使相应结果失效。
3. 再把无副作用的候选几何计算交给 Burst 作业。允许独立阶段重叠，在第一次读取结果前完成。保留原席位顺序、相同得分时的选择顺序、资源预留、随机数顺序和下令刻。把各席决策挪到别的模拟刻会改变对局，另作玩法评审。呈现层只读已提交的观察结果，继续独立做分区裁剪与模型复用。

## 五、内存要先分清预留、已用和对象归属

来自同一批报告的 `Resources`。用 1,048,576 字节折算 1 MiB，峰值仅指记录窗口内各计数器独立采样的最高值。

| 指标，单位 MiB | 交火运河 3v3 | 西顿地峡 4v4 |
| --- | ---: | ---: |
| 对局启动前 Unity 已分配 / 已预留 | 636.6 / 793.0 | 638.5 / 793.0 |
| 对局初始化后 Unity 已分配 / 已预留 | 734.5 / 1,049.0 | 740.9 / 1,049.0 |
| 采样窗口开始时 Unity 已分配 | 706.9 | 739.2 |
| 窗口内 Unity 已分配峰值 / 已预留峰值 | 709.1 / 1,071.0 | 741.3 / 1,071.0 |
| 最后一帧 Unity 已分配 | 707.8 | 741.1 |
| 窗口内托管内存估计峰值 | 41.4 | 43.3 |

[采样器](../Assets/RtsDemo/Presentation/Spectator/ResourceTelemetry.cs)分别读取 `GetTotalAllocatedMemoryLong`、`GetTotalReservedMemoryLong` 和 `GC.GetTotalMemory(false)`。[窗口开始时会重置峰值](../Assets/RtsDemo/Presentation/Spectator/BenchmarkResources.cs)，所以启动瞬间能高于表中窗口峰值。预留包含已分配以及可复用空间。三行数不能相加，也不能用 Unity 已分配减托管估计值来断言剩下的全是模型或显存。[Unity 内存计数说明](https://docs.unity.com/en-us/engine/6000.7/manual/analysis/profiler/visualizing-data/memory/memory)和[预留量定义](https://docs.unity.com/en-us/engine/6000.7/script-reference/unityengine/profiling/profiler/gettotalreservedmemorylong)

对局启动前已有约 637～639 MiB 已分配，初始化增加约 98～102 MiB。短窗口内预留量稳定。这个现象更值得先查启动基线和常驻资源。数据没有覆盖长局、退回菜单后的释放、进程私有工作集、提交量和显存，也缺少可靠的每帧分配计数，无法判断用户所见的峰值来自哪里，不能据此认定泄漏或零分配。

**具体从三条路径入手。**

1. [观战启动](../Assets/RtsDemo/Presentation/SpectatorBootstrap.cs)未传专门列表时，调用[默认外观加载](../Assets/RtsDemo/Presentation/UnitAppearance.cs)，对两个资源目录先 `Resources.LoadAll` 再筛选。当前目录分别含 8 和 65 个预制体。先核对实际驻留的网格、纹理和依赖，再把通用索引、低模与高清模型拆开。按本局允许的阵营和镜头需求预热，禁止根据未侦察到的敌方兵种触发可感知的加载。
2. 仓库 `Assets` 下 **76 份 FBX 导入配置全部启用 CPU 可读**。[导入器](../Assets/RtsDemo/Editor/AtlasModelBuilder.cs)明确为射线点选保留它。[点选](../Assets/RtsDemo/Presentation/SpectatorPicking.cs)在包围盒相交后读取顶点和三角形，[实验级巨像（122）的部件动画](../Assets/RtsDemo/Presentation/AtlasColossusStudyAppearance.cs)也会读取和修改网格。先为静态分件离线提取只含位置、索引和加速结构的共享点选数据，逐级保留精确命中、关节变换和遮挡顺序。再逐类关闭确实无人读取的网格副本。先比较新旧两套数据的总字节数。配置数量不能代表同时驻留数量或节省量。[Unity 关于可读网格额外副本的说明](https://docs.unity.com/en-us/engine/6000.7/script-reference/unityeditor/modelimporter/isreadable)
3. [外观同步](../Assets/RtsDemo/Presentation/UnitAppearanceSystem.cs)在需要模型时创建，部分隐藏路径会销毁。近景对象池应有总量、分型号上限和闲置淘汰机制，回收时清空席位色、姿态、受击、动画和尾迹。中景避免保留整套关节物体。对象池能减少反复创建，也可能把高峰占用变成常驻占用。

## 六、建议的落地顺序与取舍

遵循[路线图](../ROADMAP.md)先做可见性和模型分级，再做主光与材质、环境、特效。用同一段岸边交火逐步增加内容。第一份可独立评审的样板只需 T1 轻型坦克（111）、通用母厂（108）、一段崖壁与水岸。保留原材质和旧投影的切换开关，按同一机位、同一游戏时刻比较。以下是建议的判断顺序，尚未执行实机验证。

| 顺序 | 最先回答的问题 | 若收益不够或成本过高 |
| --- | --- | --- |
| 可见性与分级 | 旋转、拉远、贴近时模型和符号是否只有一个，换队是否当帧清掉未授权结果。 | 先解决切换、重复提交和物体生命周期，暂停加粒子。 |
| 统一太阳与接地 | 背光席位可辨，炮塔先于履带见光，门洞投影随开合，水面亮带与太阳一致。 | 优先保直射和近景接触感，减少级联、简化投影网格、撤掉重复暗影。 |
| 交火反馈 | 无法追踪弹头时仍能判断来向和介质，同刻命中不会消失，烟不盖住阵型。 | 依次收缩持续烟、碎片、受光范围和泛光。保留合法的发射、命中和护盾变化。 |
| 附加画质 | 环境遮蔽、折射、泛光逐项打开后，在典型俯角仍有可辨提升。 | 关掉没有消费者的颜色复制和后处理。保留轮廓、水面和软粒子确实需要的深度。 |

以原实机分辨率为例，一张 `2560×1600` 的 32 位全屏纹理约 **15.63 MiB**，64 位约 **31.25 MiB**。这是单张纹理未压缩的理论容量，真实峰值还取决于格式、生命周期、复用与驱动。先审查全屏附件比纠结一张 64 KiB 的闪光图更有价值。[Unity 的 URP 性能建议](https://docs.unity.com/en-us/engine/6000.7/manual/render-pipelines/universal-render-pipeline/introduction/configure-for-better-performance)也要求根据实际消费者决定是否保留深度与颜色副本。GTAO、全图实时阴影、逐发点光源、屏幕空间反射均不进入第一份样板。启用时间累积的 GTAO 还依赖运动矢量并存在快速运镜拖影风险。[URP 环境遮蔽模式](https://docs.unity.com/en-us/engine/6000.7/manual/lighting-overview/lighting/shadows-in-urp/post-processing-ssao/ambient-occlusion-modes)

**如何判断是否值得推广。** 正式目标沿用[美术规范](art-bible.md)中至少 3,000 个活跃机动单位的普通 4v4 和近景、跟随机位 P95 不高于 16.67 ms，全图目标 8.33 ms。另报 P99、超过 100 ms 的帧数及其时间占比、游戏时间推进比例、战略 AI 决策耗时和 GPU 各通道耗时。目标机没有可靠 GPU 计时前，不能把 CPU 计时剩余量当作画质预算。内存另看同一进程在启动、入局、近景高峰、退回菜单和再次入局时的工作集、提交量、显存及对象归属。若同状态反复增长，再追查保留引用。

本轮只核对代码、配置、公开资料与已有记录。没有启动 Unity、构建、运行性能专项或制作效果图。实施和性能验证分别按[项目时限](agents/spec-budget.md)和[性能专项规则](benchmark.md#benchmark-budget-check)另行安排。上述阈值与资源估算属于设计起点，未取得新版画质、GPU 耗时、长局内存或正式 4v4 的通过结论。
