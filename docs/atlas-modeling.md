# Atlas 全兵种建模

**2026 年 12 月 21 日 · Atlas 全系 71 款模型均通过设计者建模验收，含 32 款建筑和 39 款机动单位。** 第 3 批八艘舰艇与同屏展示已通过，第 4 批实验级巨像（122）v03-p02 建模通过。[项目交接](../ROADMAP.md#从这里继续) · [实战接入与水线验证](atlas-implementation-plan.md#foundation)

## 新会话入口

[全系受控审查图册](../Builds/AtlasControlled/Review02/index.html) · [实验级巨像与基地同屏](../Builds/AtlasControlled/Review02/0-1-near.png) · [实战终审表](atlas-specs/windows-models.md)。2026 年 12 月 21 日，设计者确认 71 款模型的 85 组静态展示全部通过。自然对局抽查单独记录。下方旧记录中的独立预览和正式接入情况按当时版本保留。

**2026 年 12 月 21 日 · [阿特拉斯正式部队交战与全系模型接入](atlas-specs/atlas-battlefield.md)**　已将模型库接入默认观战。实验级巨像（122）沿用 `v03-p02`。接入记录与造型验收分开，未新增实机图，巨像的实战表现仍待设计者终审。

[第 4 批巨像资料](gameplay/atlas/experimental.md) · [建模工作流](agents/atlas-blender.md) · [批次记录模板](agents/atlas-blender.md#批次记录模板) · [第 3 批交接](replays/atlas/batch3/README.md) · [试行结论](replays/atlas/batch3/README.md#试行结论)

**第 4 批实验级巨像（122）v03-p02 已由设计者明确确认建模通过。** [总览](../Builds/AtlasBatch4/Gallery/index.html) · [三维与同屏](../Builds/AtlasBatch4/Gallery/Atlas-Batch4-3D.html) · [动作片](../Builds/AtlasBatch4/Gallery/Atlas-122-v03-p02.mp4) · [实机原帧](../Builds/AtlasBatch4/Gallery/Atlas-URP.html) · [试制记录](replays/atlas/batch4/README.md) · [源件与复跑方法](../ArtSource/Atlas/Batch4/README.md)。v02 获得正面评价并收到比例及防空修订要求。v03 保持宽度，加长履带、降低厂房，参照 T1 轻型防空车（124）的双联机炮位于两侧前后主炮之间。设计者明确允许潜水时完全没入。

> 保留实验级巨像（122）v03-p02 的已审快照。后续按[全系模型实战清单](atlas-specs/windows-models.md)逐款确认，保留 55° 和 65° 原生取景。巨像与基地同屏比例、出舱和完全没入时的封舱姿态分别核对。

**舰艇验收版本。** [水面六舰](replays/atlas/batch3/Surface02/approval.json)和[两艘潜艇](replays/atlas/batch3/Submerged01/approval.json)的精修及同屏已确认。T1 轻型驱逐舰（114）为 v03-p02。T2 驱逐舰（117）、T3 重型驱逐舰（142）、常规潜艇（104）和核潜艇（120）为 v03-p01。两艘航空母舰（143、144）和战列舰（119）为 v02-p01。两艘航母分别展示 T2 战斗机（131）和 T3 战略轰炸机（138），沿用 55% 显示比例。两艇保留四管和六管隐藏艏盖及紧凑单轴，中心深度分别为 2.5 和 9。独立预览不改变现役外观绑定。

**第 4 批入口**　先读[路线图](../ROADMAP.md#从这里继续)、[Blender 送审与交付](agents/blender.md#快速送审)、[Atlas 流程](agents/atlas-blender.md)、[美术规范](art-bible.md)、[编号与迁移](gameplay/atlas/handoff.md#编号与价格复核)与[巨像](gameplay/atlas/experimental.md)。关注移动产线、[巨像跨海](gameplay/atlas/experimental.md#巨像跨海)与[水下通行](gameplay/atlas/submerged.md)，以已定稿陆军、建筑和舰艇作尺度参照。巨像实验样稿不计为造型确认。第 4 批验收后再做第 5 批全军检阅。

[第 3 批定稿交付](replays/atlas/batch3/README.md#定稿交付) · [总览图](replays/atlas/batch3/naval-register.png) · [精修三维页](../Builds/AtlasBatch3/Gallery/Atlas-Fleet-3D.html) · [全部 Arachne 版本](../Builds/AtlasBatch3/Gallery/Atlas-Batch3-3D.html) · [Windows URP 画面](../Builds/AtlasBatch3/Gallery/Atlas-URP.html) · [总览工程](../ArtSource/Atlas/AtlasBatch3.blend) · [工作间](../ArtSource/Atlas/Batch3/README.md)

**保留已验收版本**　第 0 批五款、第 1 批九款、第 2 批 16 款和 M1a～M1d 四批建筑已通过设计者建模验收，保留既有定稿和同屏尺度。第 1 批采用 102、125、169 v2，115、126、127、168 v3，116 v4 双联装 40 mm 与 118 v5 低舱右臂长炮。168、169 的预览半径暂为 0.78、0.96。第 2 批保留 128、132、138 的首轮造型，其余 13 款采用第二轮改型。140 两座六联装火箭巢造型已定稿，射击规则待定。第 1、2 批均为独立预览，C0 定义和实战绑定保持原状。

[第 2 批验收记录](replays/atlas/batch2/README.md) · [定稿交付包](replays/atlas/batch2/README.md#定稿交付) · [三维页按 V 比较两轮](../Builds/AtlasBatch2/Gallery/Atlas-Batch2-3D.html) · [五系前后对照](../Builds/AtlasBatch2/Gallery/index.html#changes) · [编队图](replays/atlas/batch2/site.jpg) · [机坪](replays/atlas/batch2/apron.jpg) · [Windows 与动作图集](../Builds/AtlasBatch2/Gallery/index.html#motion) · [动作短片](../Builds/AtlasBatch2/Gallery/Atlas-02-motion.mp4) · [编队工程](../ArtSource/Atlas/AtlasBatch2.blend) · [机坪工程](../ArtSource/Atlas/AtlasBatch2Apron.blend) · [工作间](../ArtSource/Atlas/Batch2/README.md)

[第 1 批验收记录](replays/atlas/batch1/README.md) · [定稿交付包](replays/atlas/batch1/README.md#定稿交付) · [两款三维对照，按 V 切换](../Builds/AtlasBatch1/Gallery/Atlas-Batch1-3D.html#changes) · [火炮部署](../Builds/AtlasBatch1/Gallery/deployment.mp4) · [点选三维单体](../Builds/AtlasBatch1/Gallery/Atlas-Batch1-3D.html) · [本机评审页](../Builds/AtlasBatch1/Gallery/index.html) · [九款总装](../ArtSource/Atlas/AtlasBatch1.blend) · [十四款总装](../ArtSource/Atlas/AtlasBatch1Parade.blend) · [基地同屏](../ArtSource/Atlas/AtlasBatch1Base.blend) · [工作间与复检](../ArtSource/Atlas/Batch1/README.md)

[M1d 建模验收记录](replays/atlas/m1d/README.md) · [点选三维单体](../Builds/AtlasM1d/Gallery/Atlas-M1d-3D.html) · [本机评审页](../Builds/AtlasM1d/Gallery/index.html) · [评审包](../Builds/AtlasM1d/Atlas-M1d-Review.zip) · [四系总装](../ArtSource/Atlas/AtlasM1d.blend) · [基地总装](../ArtSource/Atlas/AtlasM1dBase.blend) · [工作间与复检](../ArtSource/Atlas/M1d/README.md)

[M1c 图文记录](replays/atlas/m1c/README.md) · [点选三维单体](../Builds/AtlasM1c/Gallery/Atlas-M1c-3D.html) · [本机评审页](../Builds/AtlasM1c/Gallery/index.html) · [十五款同步环绕](../Builds/AtlasM1c/Gallery/fifteen.mp4) · [五系总装](../ArtSource/Atlas/AtlasM1c.blend) · [沿岸总装](../ArtSource/Atlas/AtlasM1cCoast.blend) · [工作间与复检](../ArtSource/Atlas/M1c/README.md)

[M1b 图文记录](replays/atlas/m1b/README.md) · [点选三维单体](../Builds/AtlasM1b/Gallery/Atlas-M1b-3D.html) · [本机评审页](../Builds/AtlasM1b/Gallery/index.html) · [九款同步环绕](../Builds/AtlasM1b/Gallery/nine.mp4) · [扩张总装](../ArtSource/Atlas/AtlasM1b.blend) · [升阶总装](../ArtSource/Atlas/AtlasM1bUpgrades.blend) · [工作间与复检](../ArtSource/Atlas/M1b/README.md)

[M1a 图文记录](replays/atlas/m1a/README.md) · [单文件三维预览](../Builds/AtlasM1a/Gallery/Atlas-M1a-3D.html) · [本机评审页](../Builds/AtlasM1a/Gallery/index.html) · [四款同步环绕](../Builds/AtlasM1a/Gallery/four.mp4) · [六件总装](../ArtSource/Atlas/AtlasM1a.blend) · [工作间与复检](../ArtSource/Atlas/M1a/README.md)

[比例修订对照](replays/atlas/batch0/plates-proportions.jpg) · [新旧同步环绕](../Builds/AtlasT1/Gallery/proportions.mp4) · [五车图文记录](replays/atlas/batch0/README.md) · [本机评审页](../Builds/AtlasT1/Gallery/index.html#group/0/11) · [四车同步环绕](../Builds/AtlasT1/Gallery/four.mp4) · [总装工程](../ArtSource/Atlas/AtlasT1.blend) · [四款复现流程](../ArtSource/Atlas/T1/README.md)

[Blender 使用指南](agents/blender.md)包含本机路径、后台命令、复检脚本和 Unity 交接要求。工具验证与正式模型验收分开记录。

先看[陆军设计](gameplay/atlas/land.md)、[111 首件记录](replays/atlas/111/README.md)、[源工程与复现](../ArtSource/Atlas/Linebacker/README.md)和[Unity 生成器](../Assets/RtsDemo/Editor/LinebackerGenerator.cs)。Codex 负责造型、建模、材质、动作准备、实战接入和验证。设计者负责创意方向与验收。Gemini 并行制作四张地图。

## 批次与目标日期

按[军团总表](gameplay/atlas/roster.md)的 15 个系列制作 35 款常规产品，另含 3 阶工程兵和 122 巨像。批次号仅用于本轮，保留[全项目 M0～M10 编号](../ROADMAP.md#美术会话表)。[M1 建筑](#建筑阶段计划)单列，以下日期为插入建筑工作前的基线。

| 批次 | 2026 年目标日期 | 范围与 Unit ID | 新增 / 累计 | 状态 |
| --- | --- | --- | --- | --- |
| 0 | 12 月 15～16 日 | 定型与工具。111、113、123、124、106，五款同屏 | 5 / 5 | 12 月 15 日建模验收 5 / 5，五车同屏通过。123、124 采用修订版 |
| 1 | 12 月 17～18 日 | [陆军](gameplay/atlas/land.md) 102、115、116、118、125、126、127，工程兵 168、169 | 9 / 14 | 12 月 16 日[九款全部定稿](replays/atlas/batch1/README.md#定稿交付)，116 采用 v4、118 采用 v5 |
| 2 | 12 月 19～20 日 | [空军](gameplay/atlas/air.md) 105、121、128～141，核对[运输](gameplay/atlas/transport.md)状态 | 16 / 30 | 12 月 17 日[16 款全部定稿](replays/atlas/batch2/README.md#定稿交付)，13 款重构，三款轰炸机保留 v1 |
| 3 | 12 月 21 日 | [水面](gameplay/atlas/surface.md) 114、117、119、142、143、144，[水下](gameplay/atlas/submerged.md) 104、120 | 8 / 38 | [8 / 8 及同屏已通过，保留 22 份原稿](replays/atlas/batch3/README.md) |
| 4 | 12 月 22 日 | [实验级巨像](gameplay/atlas/experimental.md) 122，独立检查机械结构和状态变化 | 1 / 39 | [v03-p02 建模通过，同屏、动画与实机另行审查](replays/atlas/batch4/README.md) |
| 5 | 12 月 22 日 | 全军检阅场景，按作战域和阶梯排列，复查比例、系列继承、混编识别和质量差异 | 0 / 39 | 待检阅 |

第 0～4 批共 39 款机动单位均已通过建模验收。排期需为 Unity 实战接入和建筑表现分别留出时间。12 月 23～24 日安排实战接入、必要建筑表现和地图联调，25～26 日验证规则 AI、画面与完整对局，27 日目标交付[首个可视观战版](../ROADMAP.md#首个可视观战版)。39 款是建模目标，届时可生产、可参战和 AI 实际使用的数量分别按证据报告。

## 逐款交接

**2026-12-17 · [第 2 批空军](replays/atlas/batch2/README.md)16 款建模均已通过设计者验收。** 128、132、138 保留 v1。105、121、130、134、135、136、140、141 为 v2，131、137 为 v3，129、133、139 为 v4。[首轮](replays/atlas/batch2/first.sha256)与[第二轮](replays/atlas/batch2/review.sha256)清单各覆盖 98 份文件，三款轰炸机的 18 份文件两轮一致。[定稿清单](replays/atlas/batch2/approved.sha256)与第二轮逐字节一致。[评审包、源工程和 Unity 增量](replays/atlas/batch2/README.md#定稿交付)。

[战斗机剪影](replays/atlas/batch2/compare-fighters-top.jpg)与[侦察机剪影](replays/atlas/batch2/compare-scouts-top.jpg)可比较机首、主翼和尾翼的变化。运输机与炮艇使用封闭式可转向喷口，140 带两座六联装火箭巢。136 用半埋式挂架，141 用内置重雷舱。对照[全编队俯视](replays/atlas/batch2/site-plan.jpg)、[运输机机坪比例](replays/atlas/batch2/apron.jpg)、[141 机腹](../Builds/AtlasBatch2/Gallery/Atlas-Batch2-3D.html#141/belly)与[139 吊架](../Builds/AtlasBatch2/Gallery/Atlas-Batch2-3D.html#139/side)。

| 模型预览 | 玩法实装 | 实战外观接入 | AI 使用 | 观战可读性 |
| --- | --- | --- | --- | --- |
| [战斗机](replays/atlas/batch2/fighters.jpg)、[轰炸机](replays/atlas/batch2/bombers.jpg)、[侦察机](replays/atlas/batch2/scouts.jpg)、[运输机](replays/atlas/batch2/lifters.jpg)、[对地炮艇](replays/atlas/batch2/gunships.jpg)、[鱼雷轰炸机](replays/atlas/batch2/maritime.jpg) | 保留 C0 的 105、121，另 14 款未进目录。121 预览按 02B 无武装制作 | 全批只进 `UnitArtStudies` | 未改 | [Windows 独立取景](replays/atlas/batch2/native.txt)已查近景、战术距离、席位色、[高低空](replays/atlas/batch2/urp-bands.jpg)和关键动作。真实对局待查 |

**2026-12-16 · [第 1 批陆军与工程兵](replays/atlas/batch1/README.md)九款建模已通过设计者验收。** [116 v4](replays/atlas/batch1/flak-update.jpg)采用低炮架、双联装 40 mm 机炮和独立后坐。[118 v5](replays/atlas/batch1/mech-update.jpg)把驾驶舱压入前倾胸甲，宽肩和背部承托上装，两侧分设长管单炮和机械手，屈膝分趾。[定稿清单](replays/atlas/batch1/approved.sha256)与送审清单逐字节一致。[部署与防空玩法提案](gameplay/atlas/land.md#第-1-批五款造型与玩法提案)待审阅。 [单体表](replays/atlas/batch1/README.md#单体与导出)列出源文件、版本、展示半径、分件、挂点和三档面数。[第 1 批同屏](replays/atlas/batch1/site.jpg) · [含 T1 的十四款](replays/atlas/batch1/parade.jpg) · [基地同屏](replays/atlas/batch1/base.jpg) · [Windows 五组对照](replays/atlas/batch1/README.md#windows-urp-独立预览) · [评审、源工程和 Unity 增量](replays/atlas/batch1/README.md#定稿交付)。

| 模型预览 | 玩法实装 | 实战外观接入 | AI 使用 | 观战与验收 |
| --- | --- | --- | --- | --- |
| [102、125](replays/atlas/batch1/tanks.jpg)、[115、126](replays/atlas/batch1/support.jpg)、[116、127](replays/atlas/batch1/air.jpg)、[118](replays/atlas/batch1/walker.jpg) | C0 保留 102、115、116、118 的原定义，125～127 尚无定义 | 七款仅进入 `UnitArtStudies` | 未改 AI 或生产 | 55°、65°、B1 姿态和公共色中景已核对。七款陆军建模已通过。另查[支腿落地](replays/atlas/batch1/urp-support-plant.jpg)、[116 双管](replays/atlas/batch1/urp-air-twin.jpg)、[118 驾驶舱](replays/atlas/batch1/urp-walker-cab.jpg) |
| [168、169](replays/atlas/batch1/engineers.jpg)，单臂与双臂 | C0 无这两个 ID，106 维持原状 | 独立预览，支持陆地与水面 | 未接入 | [水线与张爪](replays/atlas/batch1/urp-engineers-water.jpg)已取景，建模已通过。展示半径仅供预览 |

**2026-12-16 · [M1d 战略设施](replays/atlas/m1d/README.md)四组八款及同屏比例已通过设计者建模验收。** 参照 [Q429](gameplay/atlas/strategic.md) 与 [Q435](gameplay/atlas/handoff.md#编号与价格复核)。[四系总装](replays/atlas/m1d/site.jpg)前排 T2、后排 T3。[基地同屏](replays/atlas/m1d/base.jpg)沿用此前建筑和两辆车的尺度。[单体表](replays/atlas/m1d/README.md#单体与导出)列出各款版本和源文件。[定稿清单](replays/atlas/m1d/approved.sha256)与原送审清单一致。

| 建筑 | 模型预览 · T2 / T3 边长（格） | 玩法实装 | 实战外观接入 | AI 使用 | 观战与验收 |
| --- | --- | --- | --- | --- | --- |
| [160～161 长程火炮](replays/atlas/m1d/arc.jpg) | 3 / 5，斜肩、高肩 | C0 无此组 | 独立预览 | 无 | [55° 侧转 4∶3](replays/atlas/m1d/urp-arc-profile-43.jpg) · [65°](replays/atlas/m1d/urp-arc-tactical.jpg)，建模已验收 |
| [162～163 导弹井与核弹井](replays/atlas/m1d/vault.jpg) | 3 / 5，八角盖、圆盖 | C0 无此组 | 独立预览 | 无 | [55°](replays/atlas/m1d/urp-vault-near.jpg) · [65°](replays/atlas/m1d/urp-vault-tactical.jpg)，建模已验收 |
| [164～165 导弹防御](replays/atlas/m1d/sentinel.jpg) | 2 / 3，双侧板、三面支架 | C0 无此组 | 独立预览 | 无 | [55°](replays/atlas/m1d/urp-sentinel-near.jpg) · [65°](replays/atlas/m1d/urp-sentinel-tactical.jpg)，建模已验收 |
| [166～167 护盾发生器](replays/atlas/m1d/halo.jpg) | 2 / 3，倾斜环架、盾徽 | C0 无此组 | 独立预览 | 无 | [55°](replays/atlas/m1d/urp-halo-near.jpg) · [65°](replays/atlas/m1d/urp-halo-tactical.jpg)，建模已验收 |

161 在 16∶9 的[原生近景](replays/atlas/m1d/urp-161-near-raw.jpg)上下裁切。保留同比例模型，另存[同角度拉远](replays/atlas/m1d/urp-161-near-fit.jpg)和 [4∶3 原生近景](replays/atlas/m1d/urp-161-near-43.jpg)。正式观战识别和真人盲评待跟进。

**2026-12-16 · [M1c 防御与探测](replays/atlas/m1c/README.md)的 15 款及同屏比例已通过设计者建模验收，按送审版本定稿。** 见[单体源工程和三档网格](replays/atlas/m1c/README.md#单体与导出)、[定稿清单](replays/atlas/m1c/approved.sha256)、[五系总装](replays/atlas/m1c/site.jpg)、[沿岸同屏](replays/atlas/m1c/coast.jpg)和[九色表](replays/atlas/m1c/seats.jpg)。同一系的 T1、T2、T3 各有独立 ID。六座站可在预览中切换[运行与停机](replays/atlas/m1c/power.jpg)。

| 建筑 | 模型预览 · T1 / T2 / T3 边长（格） | 玩法实装 | 实战外观接入 | AI 使用 | 观战与验收 |
| --- | --- | --- | --- | --- | --- |
| [145～147 地面点防御](replays/atlas/m1c/ground.jpg) | 2 / 2 / 3，低肩、双列、宽桥 | C0 无此组 | 独立预览 | 无 | [55°](replays/atlas/m1c/urp-ground-near.jpg) · [65°](replays/atlas/m1c/urp-ground-tactical.jpg)，建模已验收 |
| [148～150 防空塔](replays/atlas/m1c/air.jpg) | 1 / 2 / 2，高叉与错层侧舱 | C0 无此组 | 独立预览 | 无 | [55°](replays/atlas/m1c/urp-air-near.jpg) · [65°](replays/atlas/m1c/urp-air-tactical.jpg)，建模已验收 |
| [151～153 鱼雷塔](replays/atlas/m1c/marine.jpg) | 2 / 2 / 3，双体自浮，水上专用 | C0 无此组 | 独立预览 | 无 | [55°](replays/atlas/m1c/urp-marine-near.jpg) · [65°](replays/atlas/m1c/urp-marine-tactical.jpg)，建模已验收 |
| [154～156 雷达站](replays/atlas/m1c/radar.jpg) | 1 / 2 / 2，横屏、椭圆盘、开孔环 | C0 无此组 | 独立预览 | 无 | [55°](replays/atlas/m1c/urp-radar-near.jpg) · [65°](replays/atlas/m1c/urp-radar-tactical.jpg)，建模已验收 |
| [157～159 声呐站](replays/atlas/m1c/sonar.jpg) | 1 / 2 / 2，圆顶自浮，水上专用 | C0 无此组 | 独立预览 | 无 | [55°](replays/atlas/m1c/urp-sonar-near.jpg) · [65°](replays/atlas/m1c/urp-sonar-tactical.jpg)，建模已验收 |

[普通对局](replays/atlas/m1c/urp-ai-final.jpg)检查了 C0 既有阵容。M1c 没有进默认目录。新款的真实观战识别、施工、实战动作与真人盲评待跟进。

**2026-12-16 · [M1b 扩张与升级](replays/atlas/m1b/README.md)新增 5 个建筑 ID、9 套外观和 17 个升级与部署分件，均已通过设计者建模验收。** [定稿清单](replays/atlas/m1b/approved.sha256)记录 42 份文件。 先对照[扩张总装](replays/atlas/m1b/site.jpg)、[升阶总装](replays/atlas/m1b/district.jpg)和[九款九色表](replays/atlas/m1b/seats.jpg)。单体各有三档网格、动作挂点、六个 Blender 机位和 Windows 近景转台。四套仓库变体不增加 ID。

| 建筑 | 模型预览 | 玩法实装 | 实战外观接入 | AI 使用 | 观战与验收 |
| --- | --- | --- | --- | --- | --- |
| [170 T2 电厂](../ArtSource/Atlas/GeneratorT2/GeneratorT2.blend) | 2 × 2，三座风塔 | C0 无此 ID | 独立预览 | 待实装 | [三代同屏](replays/atlas/m1b/power.jpg)，建模已验收 |
| [171 T3 电厂](../ArtSource/Atlas/GeneratorT3/GeneratorT3.blend) | 3 × 3，中央转子、感应环、四角副塔 | C0 无此 ID | 独立预览 | 待实装 | [65° 对照](replays/atlas/m1b/urp-power65.jpg)，建模已验收 |
| [172 物质仓](../ArtSource/Atlas/MassStorage/MassStorage.blend) | 1 × 1，三阶抽屉 | C0 无此 ID | 预览及两套变体 | 待实装 | [围矿](replays/atlas/m1b/quad.jpg)、[沿岸](replays/atlas/m1b/coast.jpg)，建模已验收 |
| [173 能量仓](../ArtSource/Atlas/EnergyStorage/EnergyStorage.blend) | 1 × 1，单、双、三筒 | C0 无此 ID | 预览及两套变体 | 待实装 | [六仓同屏](replays/atlas/m1b/storage.jpg)、[65°](replays/atlas/m1b/urp-storage65.jpg)，建模已验收 |
| [174 T3 物质制造器](../ArtSource/Atlas/MassFabricator/MassFabricator.blend) | 2 × 2，升台、双夹模、转环 | C0 无此 ID | 独立预览 | 待实装 | [近景](replays/atlas/m1b/174.jpg)、[浮台水线](replays/atlas/m1b/urp-float.jpg)，建模已验收 |

**M1a 增补**　本轮新增形态的建模已验收。107 双导轨及跨梁、175 三阶与两种专精、浮式基础和转移形态只在独立预览检查。[108 三挂件](replays/atlas/m1b/urp-factory3.jpg)与阶级按生产信息权限接入实战。Twin Straits 种子 42 普通 1v1 记录至 Tick 17,586，实见 [T1 空槽](replays/atlas/m1b/urp-ai-360-detail.jpg)、[陆军挂件](replays/atlas/m1b/urp-ai-482-detail.jpg)和[首车交付](replays/atlas/m1b/urp-ai-exit.jpg)。其余组合通过受控检查。详见[接入状态与遗留项](replays/atlas/m1b/README.md#各项接入状态)。M1a 定稿清单仍一致。

**2026-12-15 · [M1a 开局基地](replays/atlas/m1a/README.md)四款建模及六件同屏验收通过，首版定稿。** [总装](replays/atlas/m1a/site.jpg)按 02B 占地摆放，106、111 保持原比例。[实际开局](replays/atlas/m1a/urp-ai-base.jpg)使用 C0 的目录尺寸和 101 指挥官。普通对局取自 Windows URP 的 Twin Straits，种子 42，Atlas 1v1，记录至 Tick 1560。

| 建筑与源工程 | 模型预览 | 玩法实装 | 实战外观接入 | AI 使用 | 观战与验收 |
| --- | --- | --- | --- | --- | --- |
| [175 核心基地](../ArtSource/Atlas/CoreBase/CoreBase.blend) | 四角升力舱、桥楼、双开门，10 分件 | C0 无此 ID，保留 101 | 仅 `UnitArtStudies/175` | 待玩法实装 | [106 出口](replays/atlas/m1a/urp-dispatch.jpg)、三档、配色及换姿已预览。建模已验收 |
| [108 通用母厂](../ArtSource/Atlas/UniversalFactory/UniversalFactory.blend) | 贯通装配道、行车与可拆陆军滚轮组，6 分件 | 沿用 C0 母厂 | 默认 108，陆军挂件沿用生产信息权限 | Tick 360 建成，482 已安装陆军模块并生产 111，540 交付 | [生产特写](replays/atlas/m1a/urp-production-detail.jpg)及模块显隐已查。吊具联动仅预览。建模已验收 |
| [107 矿机](../ArtSource/Atlas/MassExtractor/MassExtractor.blend) | 四向斜撑、转环与压头，4 分件 | 沿用 C0 矿机 | 默认 107，循环运转 | Tick 90 首座，1560 可见第二座 | [扩张同屏](replays/atlas/m1a/urp-ai-network.jpg)及选取、跟随、缩放已查。建模已验收 |
| [109 电厂](../ArtSource/Atlas/Generator/Generator.blend) | 双塔、斜面闪电与反向风扇，4 分件 | 沿用 C0 电厂 | 默认 109，循环运转 | Tick 180 首座，1560 时 A1 有四座 | [高台接地](replays/atlas/m1a/urp-ai-plateau.jpg)及选取、跟随、缩放已查。建模已验收 |

**本轮边界**　按三档 FBX 实测平地直行余量。现行 C0 在完工时显示建筑，在交付点生成车辆。施工、穿行、转移等动态表现归 A1，独立残骸归 A2。175 正式入目录时再核对挂点与通行。相关 EditMode 131 / 131、PlayMode 51 / 51 通过，切换三款默认建筑外观后前 640 Tick 的模拟摘要一致。

**2026-12-15 · [第 0 批五款建模与同屏验收通过](replays/atlas/batch0/README.md)**　移动单位已制作 **5 / 39**，设计者建模验收 **5 / 39**。批次表的新增与累计是计划数量。五款均有三档网格、可编辑源工程、Unity Prefab 和原生独立包预览。后续以[五车总装](../ArtSource/Atlas/AtlasT1.blend)核对阵营风格、席位色和相对尺度。

**验收版本**　设计者希望 123 和 124 更显修长，尤其是 123。已缩小前端的浅色面积，收细并延长单管与双管，123 的展示仰角略降。保留底盘、支架、配色和另外三车的原模型。两车各完成六视图、三档网格、换姿和编队复核。Windows URP 旧版在左、验收版在右，见[本轮记录](replays/atlas/batch0/README.md#比例修订)。相关 EditMode 86 / 86、PlayMode 45 / 45 通过。

| 车型与源工程 | 模型预览 | 玩法实装 | 实战外观接入 | AI 使用 | 观战与验收 |
| --- | --- | --- | --- | --- | --- |
| [113 Surveyor](../ArtSource/Atlas/Surveyor/Surveyor.blend) | 四轮、独立光学头，6 分件 | C0 侦察车 | 默认 113，轮组按可见行程滚动 | 普通 1v1 在 Tick 452 观察到两辆 | 移动、选取、跟随、缩放与恢复通过。建模已验收 |
| [123 Lobber](../ArtSource/Atlas/Lobber/Lobber.blend) | 短履带、后置支架与修长的单管，4 分件 | C0 无此 ID | 仅 `UnitArtStudies/123` | 待玩法实装 | 三档、配色、换姿及编队已预览。建模已验收 |
| [124 Skipper](../ArtSource/Atlas/Skipper/Skipper.blend) | 六轮、纤细双管，8 分件 | C0 无此 ID | 仅 `UnitArtStudies/124` | 待玩法实装 | 三档、配色、换姿及编队已预览。建模已验收 |
| [106 Engineer](../ArtSource/Atlas/Engineer/Engineer.blend) | 偏置驾驶舱、折叠臂与双爪，7 分件 | 沿用 C0 陆上工程兵 | 默认 106，张爪仅作姿态演示 | 普通 1v1 在 Tick 276 观察到两辆 | 移动、选取、跟随、缩放与恢复通过。建模已验收 |

**接续**　第 0 批中的 106 和 111 已用于 M1a 同屏检查。五款定稿已作为第 1 批比例参照。真人盲评、完整施工和两栖动作、履带滚动、独立残骸、性能及地图完赛分别跟踪。

**2026-12-15 · [111 Linebacker](replays/atlas/111/README.md)**　[本机评审页](../Builds/Atlas111/Gallery/index.html) · [单车环绕](../Builds/Atlas111/Gallery/Linebacker.mp4) · [可编辑源工程](../ArtSource/Atlas/Linebacker/Linebacker.blend)。本条保留首件单独验收时的证据。

| 模型预览 | 玩法实装 | 实战外观接入 | AI 使用 | 观战验收 |
| --- | --- | --- | --- | --- |
| 三档 5,760 / 1,632 / 304 面。三阵营预览、八席配色和公共色已检查 | 沿用 C0，02B 数值与规则待实装 | 111 默认 Prefab 已替换，单中心挂点。固定交战、接地、缩放、拾取、跟随和观察权限已复验 | Windows 普通 Twin Straits 1v1 种子 42，第 540 Tick 双方各有一辆 111 | 单款建模已验收。55°、65° 和全图有实机记录。五款同屏见本批记录。真人盲评、独立残骸与履带动画待跟进 |

**接入约定**　保持模拟尺寸独立，三档网格保留 Read/Write 供观战选取。123、124 实装后按稳定 ID 迁移到默认外观，移除对应预览定义并重验生产、动作、识别和真实缩放。保留旧编号原有身份。

## 建筑阶段计划

**2026-12-16 · M1a 四款、M1b 五款、M1c 十五款、M1d 八款均已定稿。建筑建模验收 32 / 32。** 按 [Q435](gameplay/atlas/handoff.md#编号与价格复核)共 32 个建筑 ID。原位升级、核心专精、母厂挂件和运行状态分别检查，同一 ID 可以有多套外观。建筑与移动单位共用比例参照、材质与席位色。

| 阶段 | 建筑 ID 与范围 | 交付与检查 |
| --- | --- | --- |
| [M1a 开局基地](replays/atlas/m1a/README.md) | 175 核心基地、108 通用母厂、107 矿机、109 电厂，共 4 项 | 四款建模及与 106、111 的同屏比例已通过设计者验收。已留存三档净空、八席与公共色、普通对局施工订单和交付位置 |
| [M1b 扩张与升级](replays/atlas/m1b/README.md) | 170、171 高阶电厂，172 物质仓、173 能量仓、174 物质制造器，共 5 项 | 九套外观和 17 个升级与部署分件已通过设计者建模验收。已留存矿机、母厂挂件、核心专精、三类矿区布局、水上基础和转移前后形态的对照图 |
| [M1c 防御与探测](replays/atlas/m1c/README.md) | 145～159，地面塔、防空塔、鱼雷塔、雷达站、声呐站，共 15 项 | 已按[设施设计](gameplay/atlas/defense.md)制作并检查三阶轮廓、沿岸比例及运行状态。15 款及同屏比例已通过建模验收，真人辨识与实战待跟进 |
| [M1d 战略设施](replays/atlas/m1d/README.md) | 160～167，共 8 项 | 已按[战略设施清单](gameplay/atlas/strategic.md)检查陆地占地、三档轮廓、同屏比例和工作状态。八款及同屏比例已通过建模验收，实战待接入 |

**12 月 27 日建议范围**　沿用 M1a～M1d 四批定稿，优先接入首版实际可建的建筑。175 未实装时单独预览，保留 101 的原身份。其余形态按实际可用性分批接入。结合第 0 批及 M1a～M1d 实际工作量复核后续排期，12 月 23～24 日优先安排已可建造的设施。

**基地同屏验收**　建模时用同比例总装检查能否区分核心、母厂、采集和供电，确认建筑没有遮住出口、穿地或掩盖席位色。实战接入后，分别用近景、战术距离和全图记录开局、生产与扩张。M1 负责网格、状态分件与动作挂点，A1 跟踪动态表现。预览和实战证据分开记录。

## 造型与制作标准

Atlas 强调沉重、精密和模块化。用宽厚主轮廓、45° 切角、分层装甲和可动工业部件建立家族特征。沿用统一调色板的深枪灰基底、席位色双条纹与战术描边。冷灰装甲、深色机械、少量警示纹和状态灯按实机画面调校。T1 简洁量产，T2 强化分层，T3 高度集成，巨像突出大型独立结构。保留同系列轮廓特征，用结构变化表达升级。

**质量参照**　以已验收的 [111 Linebacker](replays/atlas/111/README.md) 和[第 0 批五车同屏](replays/atlas/batch0/README.md#原比例编队)为移动单位参照。建筑以 [M1a 六件总装](replays/atlas/m1a/site.jpg)、[同尺度横排](replays/atlas/m1a/line.jpg)、[M1b 扩张总装](replays/atlas/m1b/site.jpg)、[升阶总装](replays/atlas/m1b/district.jpg)、[M1c 五系总装](replays/atlas/m1c/site.jpg)、[沿岸同屏](replays/atlas/m1c/coast.jpg)、[M1d 四系总装](replays/atlas/m1d/site.jpg)和[基地同屏](replays/atlas/m1d/base.jpg)为准。近景检查板件接缝、机械分层和接地，55° 看明暗分区能否交代朝向，65° 看席位色和各型剪影是否清楚。按各型职责设计轮廓，111 的面数和分件数仅作轻坦实例。

新建或返修的正式模型按[工作流](agents/atlas-blender.md#确认造型并保存版本)保留可编辑源文件、实际使用的脚本和依赖。每款保留网格、材质、独立可动部件、枢轴、动作挂点、残骸准备、近中远三档细节、Prefab 和对应元数据。按 [ADR-0013](adr/0013-unit-presentation-assets.md)与稳定 ID 接入。保持仿真尺寸独立。未实装产品先独立预览，禁止重映射旧编号。

下表是每款模型的初始三角面参考值，尚未经性能验证。性能测试前执行[预算检查](benchmark.md#benchmark-budget-check)。

| 规模 | 近景 | 中景 | 远景 |
| --- | ---: | ---: | ---: |
| 小型侦察及轻型 | 3,000～6,000 | 800～1,800 | 150～400 |
| 常规地面 | 6,000～12,000 | 1,500～3,500 | 300～700 |
| 大型地面及空中 | 10,000～20,000 | 2,500～5,000 | 500～1,000 |
| 大型舰艇 | 15,000～35,000 | 4,000～8,000 | 800～1,500 |
| 实验级巨像 | 40,000～80,000 | 10,000～20,000 | 2,000～4,000 |

## 评审与交接

建筑、移动单位和后续修订均按[方案 B 快速送审](agents/blender.md#快速送审)。M1d 八款与同屏比例均已定稿。移动单位第 1 批九款已封存，保留三份同屏总装和两轮修改记录。第 2 批 16 款空军按第二轮定稿，保留首轮快照和定稿的编队、机坪两份链接总装。第 3 批八款保留 Arachne 各版、接收稿和生产单体。其他批次继续常驻 Blender MCP 与 bpy 流程。后续返修保留原版，单独送审有可见变化的模型。

第 0 批与 M1a～M1c 的图集、环绕视频和全套复检记录供参考。独立预览只做相关美术检查和 Windows 取景，席位色抽查，高清六视图和视频按需制作。改动现役外观或共用运行时代码时再补对应实战验证。M0 的[六段真人盲评](replays/comparison/README.md)单独记录。

每次会话结束更新批次表和 [Roadmap 当前入口](../ROADMAP.md#从这里继续)，写清下一款 ID。按[批次记录模板](agents/atlas-blender.md#批次记录模板)维护每款的送审版本、反馈、确认稿路径、精修版、证据和遗留问题。分别标明模型预览、玩法实装、实战外观接入、AI 使用、观战验收状态。造型确认后进入精修，设计者确认最终送审版本后才计入建模验收数。
