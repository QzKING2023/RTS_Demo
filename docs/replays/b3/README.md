# B3 全图点选与分级显示

[#61](https://github.com/QzKING2023/RTS_Demo/issues/61) · [整局验收 #69](https://github.com/QzKING2023/RTS_Demo/issues/69) · Windows · Unity 6000.7.0f1 · URP

在 [Spectator](../../../Assets/Scenes/Spectator.unity) 按 3 进入全图。先看单列符号及其指向真实位置的白线，再点数量展开尚未单列的成员。点空地一次收起，再点空地进入战术视角。单击实例可查看作战域、高度层和已提交的 Sim Y，0.4 秒内再点同一实例开始跟随。飞机默认 CHASE，其余目标默认 FREE。滚轮往返，F 切换跟随，Esc 放开。V 切换高度辅助，H 隐藏界面和符号，G 切换统一识别色。

以下是功能与一致性验证。未做真人盲评、正式独立包、帧率、实际倍率或性能矩阵测试。路径相对集成工作区的 `Logs/B3/`。同名 `-hud.png` 是 UI Toolkit 上层，相机 PNG 为底图。CSV 坐标原点在画幅左下。全知投影表可能包含画幅外的对象，投影行数不能当作画幅内的可点击个数。

## 受控复查

各小节提供输入、相机与重跑步骤。Twin Straits 种子 42、4v4 静态开场，允许手设部署和侦测。测试由 Input System 虚拟键鼠发送事件。相机预设和观察队伍也可由控制器直接指定。

| 场景 | 操作与证据 |
| --- | --- |
| [高低空](air.md)和[深浅潜](depth.md) | 1280×720、1280×800。点击 105、121、104、120 的侧标，核对选中对象与模拟高度。战术视角看引导线，全图看折角。V 与 H 分开检查。 |
| 海面与陆地叠放 | 在 DepthBands 夹具首次采样前把 103 放到 111 的同一姿态。观察 Alpha 统一识别色全图 `69/controlled/*-ShoreStack`。点击 103、111、214、311 显示中心右侧 12、10、13、12 px，随后点击各自中心下方 12 px 的科技标记。两种画幅都按实体核对。叠放仅用于测试命中，不代表合法部署。 |
| [同型交错](layout.md)和[密集边缘](dense.md) | 两架 105 交错后核对原实例。18 个对象集中在左侧或角落，点击实际数量标签，核对收起、双击、连续 12 帧拉远再 12 帧拉近、HUD 优先、重开。 |
| 可见性 | 只改变隐藏敌人的位置与深度，核对可识别成员排布。WaterFollow 的未知浅深对照见 `65/sonar/`，26 对完整画面 SHA256 逐对相同，镜头矩阵、匿名信号与双击结果一致。另见高低空的跨绘制间隔失联及 Dart 的旧效果撤销。恢复识别不恢复旧选择。 |
| 三维档与符号 | [Linebacker](linebacker.md)、[Dart](dart.md)、[Lobe Guard](lobe-guard.md) 各自保留远近同框、投影尺寸、切档迟滞、动作与独立效果序列。全图看符号，近景和战术画面与旧外观混编核对。 |

首次在暂停画面已经采样后改动 103，画面仍沿用原姿态，见 `69/red.xml`。把叠放移到首次采样前。随后按统一 12 px 点击三方外缘，在 720 高画幅的 (580.41,191.17) 点到 111 的方切角以外，见 `69/stale.xml`。核图后按各自实际外形设置点位，切换对象前等一帧完成重排。两种画幅均通过，见 `69/shore.xml`。

## 自然 4v4

[MixedSpectatorPlayModeTests](../../../Assets/RtsDemo/Tests/PlayMode/MixedSpectatorPlayModeTests.cs) 通过 HUD 配置入口提交默认 Twin Straits 种子 42。席位 0–3 为 Alpha、4–7 为 Bravo，每队依次 Atlas、Lattice、Amalgam、Atlas。八席 AI，不改部署、单位指令或侦测。由 FixedEngagement 逐步推进真实固定步组，每 30 Tick 至少让 HUD 渲染一次。按钮使用 NavigationSubmitEvent，事件定位调用 TryFocusDoctrineEvent，虚拟键鼠按下和释放各一帧。

- Tick 0 提交 1× 和全图。Tick 600 暂停，打开事件页定位 Bravo 事件，再切 Alpha 验证不可定位。全知近景看 111，切 Alpha 按 H，再按 G、O、2 进入 Bravo 战术视角。恢复 HUD 与全知后看统一识别色。恢复席位色，Alpha 双击 111，拖动 (45,−18)，按 F，滚轮依次 −3、+3、−3，按 3 返回全图。Tick 630 按 1 回到原目标，再按 Esc、3。对应 near、tactical、chase、return。
- 1280×800 开场另走一次路径。重开后全知、H 和 G 开启，近景焦点 (144,50)，每 15 Tick 平移，Tick 300 切战术 (144,104)。逐 Tick 对照第一次开场的 630 条摘要。
- 1280×720 主路径在 Tick 1,200 切全知和 4×。Tick 4,200 暂停，全图点击人数最多的数量标签，优先选择新显示的高空、低空成员，再按 SimId 排序。双击后滚轮连续往返并按 3 返回全图，核对单列数加标签总人数、选中与跟随。Esc 后定位到在途射击的近距离交战，Tick 4,230 回到 Alpha 全图。见 battle、expanded、follow、returned、combat。
- 每一步与同版、同配置 BatchMatchRunner 的 [TickDigest](../../../Assets/RtsDemo/Tests/Support/TickDigest.cs) 对照，失败时 XML 给出首差与最近镜头操作。终局从 Alpha 恢复全局复盘，逐席核对批跑记录，按顺序比对实时事件缓冲与面板，检查图表采样时刻与八席可用性、事件定位和重开清空。

## 第 4,200 Tick 的实测

与 [B2 的 #60](../b2/README.md#自然-4v4) 同一配置。B2 的 battle 是 1600×900，B3 为 1280×720，不能把屏幕坐标直接相减。B3 的 `69/4v4-720-4200-*.csv` 可按 SimId 对齐查看锚点、显示位置、折叠、选中、跟随、档位及投影长边。Legacy 仍可能显示统一符号。

| 画面 | 单列 | 计入数量标签 | 操作与结果 |
| --- | ---: | ---: | --- |
| battle | 322 | 3,537 | 以锚点 x 分区，左侧基地带 x < 360 为 107 + 1,664，右侧基地带 x > 920 为 102 + 1,776。中间带为 113 + 97。 |
| expanded | 332 | 3,527 | 点击 (70,224) 的 523。席位 0 的低空 105，SimId 211，从锚点 (255.99,54.33) 展开至 (359.99,134.33)。重排也会改变其他对象单列与折叠的分布。 |
| follow | — | — | 点击侧标 (381.85,134.83)，单击选中，再击进入跟随。目标在近景 (640,360)，原模型边界长边从 4.56 增至 402.63 px。 |
| returned | 320 | 3,539 | 滚轮往返再返回全图，211 保留选择及跟随，在原锚点单列。 |
| combat | — | — | 与 #60 同为 ShotId 1575，发射者高度 5.50，当前目标 9.00。 |

全图共 3,859 个可识别投影，含建筑。Ground 2,483、SeaSurface 39、LowAir 971、HighAir 366。以锚点落在 (360,210)–(920,510) 开区间粗查海峡，低空 14 单列、16 折叠，高空 17 单列、28 折叠。该矩形只用于复查截图。自然局这次展开后双击的是低空飞机，高空双击见受控的 [105 与 121](air.md)。Tick 600 的 tactical 画幅内有两名 LOD0 和三名 LOD1 的 111 与旧外观，三方同框另见 ShoreStack。

首次整局运行在此处中断。未限制展开规模时点开 523，单击选中 947，第二击后仍未跟随，见 `69/large/`。保留原 0.4 秒窗口，将每次展开限制为最多 18 个。再点剩余数量时，从上一批末尾的 SimId 之后继续，到尾部再绕回。再次运行时两击间隔 0.134 秒。实际海量队形只走了一次展开，未逐一点击所有 3,859 个对象。审查后改用合并计数处理饱和画幅，见下文。

## 一致性结果与复现入口

在 47fe6df 上，带图形设备运行 PlayMode 的 `MixedSpectatorPlayModeTests`，2/2 通过。设置 `RTS_B1_MATCH=1` 以启用整局，`RTS_B1_MATCH_CAPTURE` 指向空目录。复现命令示例使用本机 Unity 目录和仓库根目录，先关闭占用该项目的编辑器。

```powershell
$env:RTS_B1_MATCH = '1'
$env:RTS_B1_MATCH_CAPTURE = Join-Path $PWD 'Logs/B3/replay'
$editor = 'D:/Unity/Engine/6000.7.0f1/Editor/Unity.exe'
$arguments = "-batchmode -job-worker-count 3 -projectPath `"$PWD`" -runTests -testPlatform PlayMode -testFilter MixedSpectatorPlayModeTests -testResults Logs/b3.xml -logFile Logs/b3.log"
Start-Process -FilePath $editor -ArgumentList $arguments -Wait -WindowStyle Hidden
```

本轮实测 **Bravo 获胜，Tick 1–8,964 逐一一致**，另一路 Tick 1–630 一致，均无首差。终局核对 72,470 条事件和 300 个图表采样，事件 3 可定位，重开后 Tick 0、选择、跟随与事件高亮复位。全局共出现 38 种对象，包括 105 与 121，未出现潜航单位。完整编号与未舍入统计见 `69/natural.log`，报告见 `69/natural.xml`。

| 席位 | 阵营 | 剩余核心 | 淘汰 Tick | 损失 / 击杀 | 伤害 | 获取质量 |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| 0 | Atlas | 0 | 6,377 | 579 / 48 | 22,890.00 | 69,171.20 |
| 1 | Lattice | 0 | 6,622 | 559 / 350 | 131,088.33 | 70,761.60 |
| 2 | Amalgam | 0 | 7,993 | 772 / 159 | 118,322.91 | 140,875.01 |
| 3 | Atlas | 0 | 8,964 | 631 / 264 | 169,514.55 | 96,488.01 |
| 4 | Atlas | 1 | — | 292 / 135 | 183,934.00 | 98,467.01 |
| 5 | Lattice | 0 | 6,577 | 571 / 394 | 133,015.00 | 71,523.20 |
| 6 | Amalgam | 5 | — | 267 / 216 | 169,842.90 | 159,970.31 |
| 7 | Atlas | 1 | — | 140 / 161 | 50,072.62 | 97,371.31 |

7f95c59 仅追加多页测试。设置 `RTS_DEPTH_CAPTURE`、`RTS_DENSE_CAPTURE` 到两个新目录，PlayMode 筛选 `DepthBands;DenseSymbols;OverlappingAir;AirBands;WaterFollowPlayModeTests;SpectatorFollowPlayModeTests;SpectatorSelectionPlayModeTests`，20/20 通过。见 `69/controlled.xml`、`69/controlled/` 和 `69/pages/`。在 64 单位静态配置下，共 66 个实例移到 (144,2,102)，全知全图 9 个单列，57 个折叠。两种画幅都连续点击数量标签四次，page-1 至 page-4 每帧 27 个单列、39 个折叠，累计可见实例依次为 27、45、63、66。循环没有困在前两页。

## 集成审查与复验

从 B2 的 306eda3 至 77dac40 分别审查项目规范与 #61。修复提交 825c287，合入本地 codex/b3-integration 后，以 a39003d 复验。离线打开主工作区 Logs/B3/index.html，可逐帧查看 verified/a39003d 下的底图和 HUD。开发时的原始记录保留在各票目录。

### 项目规范

- ADR-0007 与美术手册 §4.1 的混合过渡在错开时可能让同一目标同时出现在两个位置。按 #66 单一显示要求，为 111、214、311 在美术手册记录例外，40/48 px 迟滞切换。其余单位和建筑保留混合。
- 动态数量标签沿用 §2.4 的等宽数字字体。拾取侧标和网格共用同一候选比较及赋值逻辑，避免优先级分歧。

### 规格

- 计数标记无空位时合并计数并回收普通位置，优先保留选择及当前页。如果 HUD 和选中项之外连一个标签也放不下，会隐藏标签。受控测试覆盖饱和时的合并与翻页。
- 修正连续单选 A、B 后收起时旧成员仍占远处位置的问题。两种画幅先复现再复验。
- 首次整套 PlayMode 的两个 OverlappingAir 用例得到 0 px 而非 40 px。夹具按查询顺序选中席位 1 的首个实体，可能取到基地。改为指定 SimId 12，保留 40 px 断言，补查三个偏移。关闭采集的复验 91 项通过，整局按开关跳过。

### 最终结果

- 02462ca 全套 EditMode 659 项，658 项首次通过。读取既有 1600 高截图的校验超时，单独重跑两种尺寸 2/2 通过。见 runs/02462ca 的 integration-EditMode.xml 和 retry-EditMode.xml。审查后复跑表现、情报、观战和截图校验 90/90 通过。
- a39003d 全套 PlayMode 92/92 通过，无跳过。见 runs/a39003d/final-PlayMode.xml、final-PlayMode.log 及 final-EditMode.xml。设置 RTS_B1_MATCH=1，采集变量见本机 Logs/B3/final.ps1。verified/a39003d/sonar 的 26 对 echo-deep 与 echo-shallow PNG 逐对 SHA256 相同。
- 第 4,200 Tick 在 (70,224) 展开 523 人组，在 (381.85,134.83) 选择 211，两击相隔 0.144 秒。第二条路径 630 Tick 一致，主路径全部 8,964 Tick 一致，Bravo 获胜，72,470 条事件、300 个图表采样及事件 3 定位通过。没有发现模拟首差。
