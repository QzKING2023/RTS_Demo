# Atlas 第 1 批 · 陆军与两栖工程兵

**2026-12-16 · 设计者已通过 116 v4 和 118 v5 的建模验收。第 1 批 9 / 9 全部定稿。** Atlas 移动单位已制作并验收 14 / 39，建筑已验收 32 / 32。

[九款三维总装](../../../../Builds/AtlasBatch1/Gallery/Atlas-Batch1-3D.html#site) · [两款三维对照](../../../../Builds/AtlasBatch1/Gallery/Atlas-Batch1-3D.html#changes) · [118 单体](../../../../Builds/AtlasBatch1/Gallery/Atlas-Batch1-3D.html#118) · [116 正面](../../../../Builds/AtlasBatch1/Gallery/Atlas-Batch1-3D.html#116/front) · [含 T1 的十四款](../../../../Builds/AtlasBatch1/Gallery/Atlas-Batch1-3D.html#parade) · [本机图集与 Windows 原图](../../../../Builds/AtlasBatch1/Gallery/index.html)

在本机三维页按 **V** 或点“上轮 / 定稿”。116、118 与上轮版本共用镜头、缩放、姿态进度与席位色。其余单位保持不变。点选模型看单体，按 Esc 返回同屏。可切换三档网格、九种配色和纯剪影。

[建模交接](../../../atlas-modeling.md) · [制作与复查](../../../../ArtSource/Atlas/Batch1/README.md) · [陆军设计](../../../gameplay/atlas/land.md) · [Q435 稳定编号](../../../gameplay/atlas/handoff.md#编号与价格复核) · [送审清单](review.sha256) · [定稿清单](approved.sha256)

## 定稿交付

| 交付件 | 内容和入口 |
| --- | --- |
| [离线评审包](../../../../Builds/AtlasBatch1/Atlas-Batch1-Review.zip) | 完整解压后打开 `Gallery/index.html`。含 29 张 Blender 图、40 张 Windows 原图、8.2 秒部署演示，以及三维总页、五个分组页和首轮历史页 |
| [Blender 可编辑源包](../../../../Builds/AtlasBatch1/Atlas-Batch1-Blender.zip) | 保持相对目录结构。先打开 `ArtSource/Atlas/AtlasBatch1.blend`。含九款单体、三份总装、十款参照、历史源稿及复查所需脚本和导出 |
| [Unity 预览增量](../../../../Builds/AtlasBatch1/Atlas-Batch1-Unity.zip) | 适用于已有第 0 批和 M1a～M1d 的同一项目。含模型、材质、挂点、三档网格、预览工具、测试和 Unity 元数据。当前工作区已具备这些文件 |
| [交付 SHA-256](../../../../Builds/AtlasBatch1/review.sha256) | 两个本机入口和三个 ZIP。项目内 [57 份定稿文件摘要](approved.sha256)与[送审清单](review.sha256)逐字节相同 |

三个包已逐文件核对并解压。解压后的 Blender 工程已重开三份相对链接总装，复查九份单体的三档导出、接地和动作。从源包单独重建的三维总页与交付文件逐字节一致。解压后的图集和总页均通过离线交互复查。

## 两款复审

**复审结果为通过。** 本批最后确认的是 118 v5 的宽肩低舱与右臂长炮，以及 116 v4 的双联装 40 mm 机炮。

以下均为左侧上轮、右侧本轮。同组使用同一正交相机、地面和展示半径。高度取静立姿态近景网格的最高点，乘展示半径后以世界单位计。

### 118 Taskmaster · T3 攻城机甲 v5

![118 上轮 v4 在左，本轮 v5 在右](mech-update.jpg)

按设计者指定的方向，参考 [GameSpot 的 UEF 介绍](https://www.gamespot.com/articles/supreme-commander-forged-alliance-profile-preview-united-earth-federation/1100-6178725/)与 [Percival 游戏画面](https://www.gamespot.com/wp-content/uploads/original/gamespot/images/2007/255/reviews/822981-941687_20070913_001.jpg)，另看了 [Revamp 重装机甲造型研究](https://www.moddb.com/mods/revamp-mod/images/uef-t3-percival)与 [Total Mayhem 重型双足单位](https://www.moddb.com/mods/total-mayhem1/images/some-finished-units)。取宽肩、向前集中装甲、屈膝承重这些造型特征。在 Atlas 工作间重新建模，保留 Atlas 肩部双纹、机身徽记与驾驶舱玻璃。没有引入外部网格或贴图。

![118 同比例侧面，比较上装、关节和炮管](mech-side.jpg)

- 展示半径保持 1.45。全高 4.06 → 4.09。前挡风玻璃收进两侧护甲，肩背连成向前下方延伸的轮廓。双腿错步，后跟与前趾分别接地。
- 右前臂仍有一门长管炮，沿导轨后坐。左臂为加宽护甲和可活动机械手。[三维侧面](../../../../Builds/AtlasBatch1/Gallery/Atlas-Batch1-3D.html#118/side) · [Windows 驾驶舱](urp-walker-cab.jpg) · [右臂](urp-walker-arm.jpg) · [侧面](urp-walker-side.jpg) · [重坦与机甲](walker.jpg)

### 116 Flakguard · T2 自行防空系统 v4

![116 上轮 v3 在左，本轮 v4 在右](flak-update.jpg)

- 展示半径保持 0.75。全高 1.41 → 1.42。原车体和低炮架上安装两门 40 mm 机炮。共用俯仰轴，各自供弹、独立后坐。单体三维页可点“首管后坐”“次管后坐”检查两次动作。
- [正面对照](flak-front.jpg) · [Windows 双联装特写](urp-air-twin.jpg) · [三阶同屏](air.jpg) · [三阶正面三维页](../../../../Builds/AtlasBatch1/Gallery/Atlas-Batch1-3D.html#air/front)。124 是轮式轻型双管，127 沿用已通过的两座双联装 30 mm 自动炮和四枚防空导弹。

## 上轮通过的七款

102、125、169 为 v2，115、126、127、168 为 v3。[42 份已通过文件的 SHA-256](approved-seven.sha256)与上轮送审稿一致。三份总装使用相对链接，随 116 和 118 的更新一同复检。比对本轮与上轮三维页，其余 17 款模型（含五辆 T1 和五座建筑）的网格、AO、枢轴和姿态数据均一致。对照用的 116 v3 与 118 v4 也与上轮导出一致。

[首轮三维存档](../../../../Builds/AtlasBatch1/Gallery/Atlas-FirstReview-3D.html#changes)、[首次五款修订图](revisions.jpg)和[当轮侧面图](profiles.jpg)保留为历史记录，其中 116 为单管 v3，118 为高置驾驶舱 v4。当前版本见上方两组对照。

## 同屏比例

[本轮两款同比例](changes.jpg) · [三维侧面](../../../../Builds/AtlasBatch1/Gallery/Atlas-Batch1-3D.html#changes/side) · [三阶防空正面](../../../../Builds/AtlasBatch1/Gallery/Atlas-Batch1-3D.html#air/front)。横排切到正面、侧面或俯视时，各款沿同一方向排开。侧面朝向 118 的臂炮一侧。

![九款同比例总装，机甲在右侧](site.jpg)

前排从左到右为 102、115、116、168，后排为 125、126、127、169。118 单列在右侧，避开 169 的双臂。[九款俯视](site-plan.jpg) · [T2 横排](t2.jpg) · [T3 横排](t3.jpg) · [Blender 总装](../../../../ArtSource/Atlas/AtlasBatch1.blend)

![十四款同比例总装，前排为第 0 批](parade.jpg)

由近到远为 T1、T2、T3。前排沿用[第 0 批](../batch0/README.md)定稿的 111、123、124、106、113，包含已修订的 123 和 124。五款参照车沿用前批展示半径 0.60。[十四款俯视](parade-plan.jpg) · [Blender 总装](../../../../ArtSource/Atlas/AtlasBatch1Parade.blend)

![基地同屏，左下为 T1 工程兵与轻坦，右侧是本批九款](base.jpg)

[基地同屏三维页](../../../../Builds/AtlasBatch1/Gallery/Atlas-Batch1-3D.html#base)把本批九款放在 106、111 和五座已验收建筑旁。175 按 5 × 5 格摆放，108、171、167、147 各占 3 × 3 格。每格为 4/3 世界单位。这组只检查静态比例和接地，未模拟进出厂与寻路。[基地俯视](base-plan.jpg) · [Blender 总装](../../../../ArtSource/Atlas/AtlasBatch1Base.blend)

## 单体与导出

点编号看近景渲染，点名称打开可编辑工程。三角面列按 LOD 0、1、2 排列，分件数为单档数量。各款在 `Assets/RtsDemo/Presentation/<名称>/` 下提供 FBX、独立 AO、Rig JSON、Atlas 材质、`Resources/UnitArtStudies/<ID>.prefab` 及 Unity 元数据。

| ID | 源工程 | 定稿版 | 展示半径 | 分件 / 挂点 | 三角面 | 55° 实机 |
| --- | --- | --- | ---: | ---: | ---: | --- |
| [102](102.jpg) | [Bastion](../../../../ArtSource/Atlas/Bastion/Bastion.blend) | T2 主战坦克 v2 | 0.85 | 4 / 5 | 6,738 / 1,959 / 376 | [近景](urp-102-near.jpg) |
| [125](125.jpg) | [Vanguard](../../../../ArtSource/Atlas/Vanguard/Vanguard.blend) | T3 重型主战坦克 v2 | 1.15 | 5 / 6 | 7,886 / 2,593 / 460 | [近景](urp-125-near.jpg) |
| [115](115.jpg) | [Hammer](../../../../ArtSource/Atlas/Hammer/Hammer.blend) | T2 机动火炮 v3 | 0.90 | 9 / 7 | 8,477 / 3,023 / 502 | [近景](urp-115-near.jpg) |
| [126](126.jpg) | [Anvil](../../../../ArtSource/Atlas/Anvil/Anvil.blend) | T3 重型机动火炮 v3 | 1.25 | 13 / 9 | 10,135 / 3,867 / 628 | [近景](urp-126-near.jpg) |
| [116](116.jpg) | [Flakguard](../../../../ArtSource/Atlas/Flakguard/Flakguard.blend) | T2 自行防空系统 v4 | 0.75 | 6 / 6 | 7,319 / 2,741 / 520 | [近景](urp-116-near.jpg) |
| [127](127.jpg) | [Canopy](../../../../ArtSource/Atlas/Canopy/Canopy.blend) | T3 高级移动防空系统 v3 | 1.00 | 7 / 12 | 8,047 / 2,873 / 574 | [近景](urp-127-near.jpg) |
| [168](168.jpg) | [EngineerT2](../../../../ArtSource/Atlas/EngineerT2/EngineerT2.blend) | T2 工程兵 v3 | 0.78 | 7 / 6 | 8,508 / 2,309 / 594 | [近景](urp-168-near.jpg) |
| [169](169.jpg) | [EngineerT3](../../../../ArtSource/Atlas/EngineerT3/EngineerT3.blend) | T3 工程兵 v2 | 0.96 | 12 / 7 | 8,841 / 2,357 / 642 | [近景](urp-169-near.jpg) |
| [118](118.jpg) | [Taskmaster](../../../../ArtSource/Atlas/Taskmaster/Taskmaster.blend) | T3 攻城机甲 v5 | 1.45 | 16 / 9 | 14,570 / 6,817 / 1,118 | [近景](urp-118-near.jpg) |

七款陆军的展示半径取自陆军设计表。**168 与 169 的名称为工程目录名，0.78 和 0.96 是本次看比例用的暂定值。** 各模型按脚底或履带最低点接地，长件伸出和抬升后的视觉包围范围单独计算。模型尺寸不写回模拟。

## Windows URP 独立预览

[本轮取景](native.txt)共 15 张，Windows Standalone、Direct3D 12、2560 × 1440，模拟保持在 Tick 0。6 张沿用 55° 近景或 65° 战术距离的原生预设，只平移镜头。其余 9 张用于动作、席位色与局部特写。未改动的系列沿用[上一轮取景](native-first.txt)。网页角度按钮只改变网页视角，实机光照与大小见下表。

[火炮部署演示](../../../../Builds/AtlasBatch1/Gallery/deployment.mp4)为 Windows 预览的 246 帧连续画面，30 帧 / 秒，共 8.2 秒。左侧 115，右侧 126。按动作可查[行军](urp-support-travel.jpg)、[外伸](urp-support-extend.jpg)、[落地](urp-support-plant.jpg)、[抬升](urp-support-raise.jpg)和[后坐](urp-support-kick.jpg)。另有[防空正面](urp-air-front.jpg)和[机甲右臂特写](urp-walker-arm.jpg)。演示只驱动模型，不模拟弹道和伤害。

| 系列与造型对照 | 实机左 / 右 | A1 原生近景 | A1 原生战术距离 | B1 姿态 | 公共色 |
| --- | --- | --- | --- | --- | --- |
| [坦克三阶](tanks.jpg) | 102 / 125 | [55°](urp-tanks-near.jpg) | [65°](urp-tanks-tactical.jpg) | [转向](urp-tanks-active.jpg) | [中景](urp-tanks-mid.jpg) |
| [机动火炮三阶](support.jpg) | 115 / 126 | [55°](urp-support-near.jpg) | [65°](urp-support-tactical.jpg) | [抬升](urp-support-active.jpg) | [中景](urp-support-mid.jpg) |
| [移动防空三阶](air.jpg) | 116 / 127 | [55°](urp-air-near.jpg) | [65°](urp-air-tactical.jpg) | [抬升](urp-air-active.jpg) | [中景](urp-air-mid.jpg) |
| [工程兵三阶](engineers.jpg) | 168 / 169 | [55°](urp-engineers-near.jpg) | [65°](urp-engineers-tactical.jpg) | [张爪](urp-engineers-active.jpg) | [中景](urp-engineers-mid.jpg) |
| [重坦与机甲](walker.jpg) | 125 / 118 | [55°](urp-walker-near.jpg) | [65°](urp-walker-tactical.jpg) | [前倾](urp-walker-active.jpg) | [中景](urp-walker-mid.jpg) |

[工程兵水面近景](urp-engineers-water.jpg)以水线挂点对齐水面。两台车分别保留一套和两套折臂，工具可展开。没有模拟入水、航行或施工过程。

## 修订与验收范围

设计者先通过 102、115、125、126、127、168、169 的建模，要求重做 118 外形并保留长管单炮，116 改为双联装 40 mm。本轮确认 116 v4、118 v5 通过。上轮两份源工程与三维对照数据保存在 [Prior](../../../../ArtSource/Atlas/Batch1/Prior)，更早的五份初稿保存在 [Before](../../../../ArtSource/Atlas/Batch1/Before)。九款及三份相对链接总装按送审版本归档。

| 项目 | 本轮结果 |
| --- | --- |
| 模型预览 | [Blender 复检](clearance.txt)覆盖三份总装、九款三档、分件与挂点、FBX 回读、法线、UV、2048² AO、接地和姿态采样。转动、前倾和张爪按预览范围检查。 |
| 玩法实装 | 102、115、116、118 保留 C0 旧定义。125、126、127、168、169 不在当前默认目录。[部署、对空爆点和弹炮分工](../../../gameplay/atlas/land.md#第-1-批五款造型与玩法提案)为待审阅提案，未实装。 |
| 实战外观 | 九款均在独立预览目录，未替换任何默认外观。118 保留腿、膝、脚分件和接地点，当前演示站定前倾。各款保留残骸挂点。 |
| AI 使用 | 没有更改 AI、产线或开局配置。独立取景不验证 AI 生产与部署。 |
| Unity 验证 | 本次修订 [21 项相关 EditMode 通过](../../../../Builds/AtlasBatch1/Checks/second.xml)，包括 18 项移动模型与 3 项预览测试。初稿保留[美术 68 项](../../../../Builds/AtlasBatch1/Checks/art.xml)和[远景复测 12 项](../../../../Builds/AtlasBatch1/Checks/art-detail.xml)的历史结果。 |
| 三维评审 | [同屏净空](groups.txt)检查 27 组现稿布局和 18 组上轮布局，各 14 个姿态、3 档网格，8,442 个模型样本未见单位间网格相交。Chrome 离线复查总页 30 项、90 种视图组合、41 次点选与返回，以及五个分组页、新旧切换、侧面直达、交替后坐、单炮动作、部署次序、工程兵水面和图集播放。 |
| 本机环境 | Unity 编辑器的 Pipeline Server 报告端口 7800～7849 不可用。此前批次同样出现这条日志。本次 CLI 生成、EditMode 和 Windows 取景构建均成功退出，15 张新取景已核验。 |
| 留待后续 | 玩法提案审阅、真人辨识、步态与履带连续动画、独立残骸、正式实战接入和 AI 对局按各阶段另验。未跑性能或全量回归。 |

[后续批次](../../../atlas-modeling.md#批次与目标日期)按当前交接从 **105 T1 轻型战斗机** 开始。保留第 0、1 批和 M1a～M1d 的定稿文件。
