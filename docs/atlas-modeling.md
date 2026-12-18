# Atlas 全兵种建模

**截至 2026-12-17 · 阿特拉斯重工（Atlas）机动单位已制作并验收 30 / 39 款（第 2 批 16 款空军按第二轮送审版定稿），全部建筑已制作并验收 32 / 32 款。**
[开发路线图交接](../ROADMAP.md#从这里继续) · [Atlas 建模工作流](agents/atlas-blender.md) · [美术圣经规范](art-bible.md) · [单位外观接入](unit-appearances.md) · [编号与价格复核表](gameplay/atlas/handoff.md#编号与价格复核)

## 新会话入口

> 继续 `RTS_Demo` 的阿特拉斯重工（Atlas）三维建模任务。先阅读 `ROADMAP.md`、`docs/atlas-modeling.md`、`docs/agents/atlas-blender.md`、`docs/agents/blender.md`、`docs/agents/communication-style.md` 与 `docs/art-bible.md`（若当前批次已有记录，同步阅读 `docs/replays/atlas/<小写批次>/README.md`）。全程采用[方案 B 快速送审流程](agents/blender.md#快速送审)：首件模型只要能看清大轮廓与同屏比例就立即发出预览，不等待整批做完或跑完测试；设计者审阅期间继续推进同比例总装、可旋转三维评审网页以及 Windows URP 近景（`55°`）与战术俯角（`65°`）实机画面，待整批确认定稿后再打包完整评审材料。
>
> **已验收基线（保持原版快照与同屏尺度稳定）**：机动单位第 0 批基础地面车辆 5 款、第 1 批中高阶陆军与工程兵 9 款、第 2 批空军 16 款，以及 `M1a～M1d` 四批共 32 款建筑均已通过设计者建模验收。其中第 1 批最终采用 T2 主战坦克（102）、T3 重型主战坦克（125）、T3 工程兵（169）的 `v2` 版，T2 机动火炮（115）、T3 重型机动火炮（126）、T3 高级移动防空车（127）、T2 工程兵（168）的 `v3` 版，T2 自行防空车（116）双联装 40 mm 机炮 `v4` 版，以及 T3 攻城机甲（118）低位驾驶舱加右臂长炮 `v5` 版（两阶高阶工程兵独立预览半径暂取 `0.78` 与 `0.96`）。第 2 批空军保留 T1 轻型轰炸机（128）、T2 战术轰炸机（132）、T3 战略轰炸机（138）的首轮造型，其余 13 款采用第二轮改型；T3 重型对地攻击炮艇（140）的双座六联装火箭巢造型已定稿（武器射击规则另行审阅）。第 1、第 2 批新款单位均存放在独立预览目录，未改动现行 C0 对局定义、实战默认绑定或对战 AI。
>
> **当前下一步目标**：启动[第 3 批水面与水下舰艇试行流程](agents/atlas-blender.md#第-3-批试行)，首款制作 **T1 轻型驱逐舰（114）**。动工前先核对 `docs/gameplay/atlas/surface.md`、`docs/gameplay/atlas/submerged.md` 与 `docs/gameplay/atlas/handoff.md`，确认各型舰艇的稳定编号（`Unit ID`）、水线高度与吃水深度；延续第 2 批空军的审阅经验，优先用船体长宽比例、舰桥上层建筑与主副武器布局拉开同系列各阶的单色剪影差异。使用 `Arachne CLI` 起稿与局部改型，经设计者确认具体版本后再单向转入 `bpy` 精修并在 Unity URP 中核验材质与席位色。会话收尾时用自然平实的中文更新本页批次进度、遗留问题以及下一款目标单位的名称与编号。

### 历批验收档案与三维评审入口

- **第 2 批空军（16 款）**：[验收记录](replays/atlas/batch2/README.md) · [定稿交付包](replays/atlas/batch2/README.md#定稿交付) · [三维评审页（按 V 对比两轮）](../Builds/AtlasBatch2/Gallery/Atlas-Batch2-3D.html) · [五系前后对照](../Builds/AtlasBatch2/Gallery/index.html#changes) · [编队总装图](replays/atlas/batch2/site.jpg) · [机坪对照图](replays/atlas/batch2/apron.jpg) · [Windows 与动作图集](../Builds/AtlasBatch2/Gallery/index.html#motion) · [动作短片](../Builds/AtlasBatch2/Gallery/Atlas-02-motion.mp4) · [编队工程](../ArtSource/Atlas/AtlasBatch2.blend) · [机坪工程](../ArtSource/Atlas/AtlasBatch2Apron.blend) · [制作工作间](../ArtSource/Atlas/Batch2/README.md)
- **第 1 批陆军与工程兵（9 款）**：[验收记录](replays/atlas/batch1/README.md) · [定稿交付包](replays/atlas/batch1/README.md#定稿交付) · [两款三维前后对照（按 V 切换）](../Builds/AtlasBatch1/Gallery/Atlas-Batch1-3D.html#changes) · [火炮部署演示](../Builds/AtlasBatch1/Gallery/deployment.mp4) · [点选三维单体](../Builds/AtlasBatch1/Gallery/Atlas-Batch1-3D.html) · [本机评审页](../Builds/AtlasBatch1/Gallery/index.html) · [九款总装工程](../ArtSource/Atlas/AtlasBatch1.blend) · [十四款总装工程](../ArtSource/Atlas/AtlasBatch1Parade.blend) · [基地同屏工程](../ArtSource/Atlas/AtlasBatch1Base.blend) · [工作间与复检](../ArtSource/Atlas/Batch1/README.md)
- **M1d 战略设施（8 款）**：[验收记录](replays/atlas/m1d/README.md) · [点选三维单体](../Builds/AtlasM1d/Gallery/Atlas-M1d-3D.html) · [本机评审页](../Builds/AtlasM1d/Gallery/index.html) · [离线评审包](../Builds/AtlasM1d/Atlas-M1d-Review.zip) · [四系总装工程](../ArtSource/Atlas/AtlasM1d.blend) · [基地总装工程](../ArtSource/Atlas/AtlasM1dBase.blend) · [工作间与复检](../ArtSource/Atlas/M1d/README.md)
- **M1c 防御与探测设施（15 款）**：[验收记录](replays/atlas/m1c/README.md) · [点选三维单体](../Builds/AtlasM1c/Gallery/Atlas-M1c-3D.html) · [本机评审页](../Builds/AtlasM1c/Gallery/index.html) · [15 款同步环绕短片](../Builds/AtlasM1c/Gallery/fifteen.mp4) · [五系总装工程](../ArtSource/Atlas/AtlasM1c.blend) · [沿岸总装工程](../ArtSource/Atlas/AtlasM1cCoast.blend) · [工作间与复检](../ArtSource/Atlas/M1c/README.md)
- **M1b 扩张与升级建筑（5 款）**：[验收记录](replays/atlas/m1b/README.md) · [点选三维单体](../Builds/AtlasM1b/Gallery/Atlas-M1b-3D.html) · [本机评审页](../Builds/AtlasM1b/Gallery/index.html) · [九款同步环绕短片](../Builds/AtlasM1b/Gallery/nine.mp4) · [扩张总装工程](../ArtSource/Atlas/AtlasM1b.blend) · [升阶总装工程](../ArtSource/Atlas/AtlasM1bUpgrades.blend) · [工作间与复检](../ArtSource/Atlas/M1b/README.md)
- **M1a 开局基地建筑（4 款）**：[验收记录](replays/atlas/m1a/README.md) · [单文件三维预览](../Builds/AtlasM1a/Gallery/Atlas-M1a-3D.html) · [本机评审页](../Builds/AtlasM1a/Gallery/index.html) · [四款同步环绕短片](../Builds/AtlasM1a/Gallery/four.mp4) · [六件总装工程](../ArtSource/Atlas/AtlasM1a.blend) · [工作间与复检](../ArtSource/Atlas/M1a/README.md)
- **第 0 批基础地面车辆（5 款）**：[五款图文记录](replays/atlas/batch0/README.md) · [比例修订对照图](replays/atlas/batch0/plates-proportions.jpg) · [新旧同步环绕短片](../Builds/AtlasT1/Gallery/proportions.mp4) · [本机评审页](../Builds/AtlasT1/Gallery/index.html#group/0/11) · [四款车辆同步环绕短片](../Builds/AtlasT1/Gallery/four.mp4) · [总装工程](../ArtSource/Atlas/AtlasT1.blend) · [四款复现流程](../ArtSource/Atlas/T1/README.md)

[通用 Blender 指南](agents/blender.md)与[Atlas 建模工作流](agents/atlas-blender.md)收录了本机工具路径、后台渲染命令、复检脚本与 Unity 资产交接标准（工具链路验证与正式模型验收分开记录）。新单位开工前可参考[陆军设计分册](gameplay/atlas/land.md)、[T1 轻型坦克（111）首件样模记录](replays/atlas/111/README.md)、[源工程复现说明](../ArtSource/Atlas/Linebacker/README.md)与 [Unity 外观生成脚本](../Assets/RtsDemo/Editor/LinebackerGenerator.cs)。分工上，设计者把控创意方向与最终验收；Codex 承担三维造型、材质烘焙、动作挂点准备、Unity 接入与自动化校验；Gemini 并行制作四张对战地图。

## 批次与目标日期

按照[常规军团总表](gameplay/atlas/roster.md)的 15 个兵种系列制作 35 款常规单位，另加 3 阶两栖工程兵与 **实验级巨兽“巨像”（122）**，合计 **39 款机动单位**。下表批次号仅用于 Atlas 机动单位排期，同时保留[开发路线图中的全项目 M0～M10 编号](../ROADMAP.md#美术会话表)；[M1 建筑四小批](#建筑阶段计划)独立单列（表中目标日期为穿插建筑批次前的初始基线）。

| 批次 | 2026 年目标日期 | 涵盖兵种范围与稳定编号（`Unit ID`） | 本批 / 累计 | 当前状态 |
| --- | --- | --- | --- | --- |
| **第 0 批** | 12 月 15～16 日 | 比例定型与管线验证：T1 轻型坦克（111）、T1 地面侦察车（113）、T1 轻型机动火炮（123）、T1 轻型防空车（124）、T1 工程兵（106），五款地面车辆同屏 | 5 / 5 | 12 月 15 日 5 款全部通过建模验收（轻型机动火炮与轻型防空车采用修长比例修订版） |
| **第 1 批** | 12 月 17～18 日 | [中高阶陆军](gameplay/atlas/land.md)：T2 / T3 主战坦克（102 / 125）、T2 / T3 机动火炮（115 / 126）、T2 / T3 移动防空车（116 / 127）、T3 攻城机甲（118）；T2 / T3 工程兵（168 / 169） | 9 / 14 | 12 月 16 日[九款全部定稿](replays/atlas/batch1/README.md#定稿交付)（T2 自行防空车采用 `v4`，T3 攻城机甲采用 `v5`） |
| **第 2 批** | 12 月 19～20 日 | [全系空军](gameplay/atlas/air.md)并核对[空中运输状态](gameplay/atlas/transport.md)：战斗机（105 / 131 / 137）、轰炸机（128 / 132 / 138）、运输机（129 / 133 / 139）、侦察机（130 / 134 / 121）、对地炮艇（135 / 140）、鱼雷轰炸机（136 / 141） | 16 / 30 | 12 月 17 日[16 款全部定稿](replays/atlas/batch2/README.md#定稿交付)（13 款按第二轮重构，三阶轰炸机保留首轮 `v1`） |
| **第 3 批** | 12 月 21 日 | [水面舰艇](gameplay/atlas/surface.md)：驱逐舰（114 / 117 / 142）、航空母舰（143 / 144）、T3 战列舰（119）；[水下潜艇](gameplay/atlas/submerged.md)：T2 常规潜艇（104）、T3 核潜艇（120） | 8 / 38 | 待制作（首款从 **T1 轻型驱逐舰 `114`** 启动试行管线） |
| **第 4 批** | 12 月 22 日 | [实验级巨兽“巨像”（122）](gameplay/atlas/experimental.md)，专项核查四座三联装重炮、行进产线尾舱与涉水密封状态 | 1 / 39 | 待制作 |
| **第 5 批** | 12 月 22 日 | Atlas 全军同屏检阅场景：按海陆空潜四层作战域与三阶科技排布，通盘复查同屏比例、系列家族继承、混编辨识度与材质统一性 | 0 / 39 | 待检阅 |

目前第 0～2 批共 30 款机动单位与全部 32 款建筑已通过建模验收，余下 8 款海军舰艇与实验级巨兽“巨像”（122）待制作。后续排期为实战外观接入、必要建筑状态表现与新地图联调留出独立窗口（计划 12 月 23～24 日推进实战绑定与四张地图联调，25～26 日检验规则 AI 自然完赛与观战画面，27 日交付[首个可视观战版](../ROADMAP.md#首个可视观战版)）。39 款机动单位为三维建模交付总数；届时在正式对局中实际可生产、可交战与被规则 AI 调用的单位数量，将按实机证据分项如实报告。

## 逐款交接

### 机动单位第 2 批 · 空军 16 款（2026-12-17 验收通过）

[第 2 批空军 16 款模型](replays/atlas/batch2/README.md)已全部通过设计者验收：三款轰炸机——T1 轻型轰炸机（128）、T2 战术轰炸机（132）、T3 战略轰炸机（138）保留首轮 `v1` 造型；T1 轻型战斗机（105）、T3 战略侦察机（121）、T1 侦察机（130）、T2 高级侦察机（134）、T2 对地攻击炮艇（135）、T2 鱼雷轰炸机（136）、T3 重型对地攻击炮艇（140）、T3 重型鱼雷轰炸机（141）采用 `v2` 版；T2 战斗机（131）、T3 制空战斗机（137）采用 `v3` 版；三阶运输机（129 / 133 / 139）采用 `v4` 版。[首轮清单](replays/atlas/batch2/first.sha256)与[第二轮送审清单](replays/atlas/batch2/review.sha256)各覆盖 98 份文件（三款轰炸机的 18 份文件两轮完全一致），[最终定稿清单](replays/atlas/batch2/approved.sha256)与第二轮送审清单逐字节吻合，详见[定稿交付包、源工程与 Unity 预览增量](replays/atlas/batch2/README.md#定稿交付)。

通过[战斗机系列俯视剪影](replays/atlas/batch2/compare-fighters-top.jpg)与[侦察机系列俯视剪影](replays/atlas/batch2/compare-scouts-top.jpg)可直接核对机首、主翼与尾翼的跨阶递进变化：运输机与对地炮艇统一采用封闭式可偏转矢量喷口，其中 T3 重型对地攻击炮艇（140）两侧挂载六联装火箭巢；T2 鱼雷轰炸机（136）采用半埋式单雷挂架，T3 重型鱼雷轰炸机（141）采用机腹内置重雷弹舱（可对照[全编队俯视图](replays/atlas/batch2/site-plan.jpg)、[运输机机坪比例图](replays/atlas/batch2/apron.jpg)、[重型鱼雷机机腹三维视角](../Builds/AtlasBatch2/Gallery/Atlas-Batch2-3D.html#141/belly)与[重型运输机吊架三维视角](../Builds/AtlasBatch2/Gallery/Atlas-Batch2-3D.html#139/side)）。

| 模型系列预览 | 玩法规则实装 | 实战默认外观接入 | 对战 AI 调用 | 实机观战可读性 |
| --- | --- | --- | --- | --- |
| [战斗机系](replays/atlas/batch2/fighters.jpg)、[轰炸机系](replays/atlas/batch2/bombers.jpg)、[侦察机系](replays/atlas/batch2/scouts.jpg)、[运输机系](replays/atlas/batch2/lifters.jpg)、[对地炮艇系](replays/atlas/batch2/gunships.jpg)、[鱼雷轰炸机系](replays/atlas/batch2/maritime.jpg) | 现行 C0 目录仅含 T1 轻型战斗机（105）与旧版 T3 侦察机（121，本批预览已按阶段 02B 无武装方案制作），其余 14 款待入正式目录 | 全批 16 款仅接入独立预览目录 `UnitArtStudies` | 未改动现行 AI | [Windows 独立取景](replays/atlas/batch2/native.txt)已核验 `55°` 近景、`65°` 战术俯角、席位色、[高低空分层](replays/atlas/batch2/urp-bands.jpg)与舱门动作；实战对局待接入后复查 |

### 机动单位第 1 批 · 中高阶陆军与工程兵 9 款（2026-12-16 验收通过）

[第 1 批陆军与高阶工程兵共 9 款模型](replays/atlas/batch1/README.md)已全部通过设计者验收：其中 [T2 自行防空车（116）`v4` 版](replays/atlas/batch1/flak-update.jpg)采用低矮炮架、双联装 40 mm 机炮与双管独立后坐机构；[T3 攻城机甲（118）`v5` 版](replays/atlas/batch1/mech-update.jpg)将驾驶舱压入前倾胸甲，以宽肩与背部结构承托上装，左右分设机械抓手与长管直射单炮，配分趾屈膝双足底盘。[定稿清单](replays/atlas/batch1/approved.sha256)与送审稿逐字节一致；关联的[火炮驻锄部署与防空分工玩法提案](gameplay/atlas/land.md#第-1-批五款造型与玩法提案)待玩法线审阅。各款源工程路径、定稿版本号、预览半径、分件挂点与三档面数详见[单体与导出明细表](replays/atlas/batch1/README.md#单体与导出)（配套[九款同屏图](replays/atlas/batch1/site.jpg)、[含第 0 批的十四款陆军检阅图](replays/atlas/batch1/parade.jpg)、[基地同屏图](replays/atlas/batch1/base.jpg)、[Windows URP 五组实机对照](replays/atlas/batch1/README.md#windows-urp-独立预览)及[定稿交付包](replays/atlas/batch1/README.md#定稿交付)）。

| 单位组合与模型预览 | 玩法规则实装 | 实战默认外观接入 | 对战 AI 调用 | 实机观战与验收 |
| --- | --- | --- | --- | --- |
| [主战坦克（102 / 125）](replays/atlas/batch1/tanks.jpg)、[机动火炮（115 / 126）](replays/atlas/batch1/support.jpg)、[移动防空（116 / 127）](replays/atlas/batch1/air.jpg)、[T3 攻城机甲（118）](replays/atlas/batch1/walker.jpg) | C0 目录保留 T2 主战坦克（102）、T2 机动火炮（115）、T2 自行防空车（116）、T3 攻城机甲（118）的早期参数定义，T3 新增三款地面车辆（125～127）尚未写入正式目录 | 7 款陆军仅进入 `UnitArtStudies` 独立预览 | 未改动生产与 AI | `55°`、`65°`、关键姿态与公共色中景均已核对，含[火炮支腿落地](replays/atlas/batch1/urp-support-plant.jpg)、[防空车双管仰射](replays/atlas/batch1/urp-air-twin.jpg)与[机甲低舱特写](replays/atlas/batch1/urp-walker-cab.jpg)，建模已验收 |
| [T2 / T3 两栖工程兵（168 / 169）](replays/atlas/batch1/engineers.jpg)（单工程臂与双工程臂递进） | C0 目录尚无这两个编号，T1 工程兵（106）维持原状 | 独立预览（已支持陆地与水面双环境摆放，预览半径暂取 `0.78`、`0.96`） | 未接入 | [水面吃水线与张爪姿态](replays/atlas/batch1/urp-engineers-water.jpg)已实机取景，建模已验收 |

### M1d · 战略设施 8 款（2026-12-16 验收通过）

[M1d 四系八款战略设施](replays/atlas/m1d/README.md)及其与基地的同屏比例已通过设计者验收（设计基准见[战略设施专题](gameplay/atlas/strategic.md)与[编号复核表](gameplay/atlas/handoff.md#编号与价格复核)）。[四系总装图](replays/atlas/m1d/site.jpg)按前排 T2、后排 T3 排列，[基地同屏图](replays/atlas/m1d/base.jpg)沿用既有建筑与地面车辆比例尺；各款版本号与源文件见[单体与导出表](replays/atlas/m1d/README.md#单体与导出)，[定稿清单](replays/atlas/m1d/approved.sha256)与送审版完全一致。

| 战略设施系列 | 占地边长（建筑格）与造型特征 | 玩法规则实装 | 实战默认外观接入 | 对战 AI 调用 | 实机观战与验收 |
| --- | --- | --- | --- | --- | --- |
| [T2 / T3 远程火炮阵地（160 / 161）](replays/atlas/m1d/arc.jpg) | `3 × 3` / `5 × 5`，斜肩炮座递进为高肩重炮塔 | C0 目录无此系列 | 独立预览 | 未接入 | [55° 侧转 4∶3 全景](replays/atlas/m1d/urp-arc-profile-43.jpg) · [65° 战术俯角](replays/atlas/m1d/urp-arc-tactical.jpg)，建模已验收 |
| [T2 战术导弹井 / T3 战略核弹井（162 / 163）](replays/atlas/m1d/vault.jpg) | `3 × 3` / `5 × 5`，八角井盖递进为重型圆形井盖 | C0 目录无此系列 | 独立预览 | 未接入 | [55° 近景](replays/atlas/m1d/urp-vault-near.jpg) · [65° 战术俯角](replays/atlas/m1d/urp-vault-tactical.jpg)，建模已验收 |
| [T2 / T3 导弹防御设施（164 / 165）](replays/atlas/m1d/sentinel.jpg) | `2 × 2` / `3 × 3`，双侧护板递进为三面拦截支架 | C0 目录无此系列 | 独立预览 | 未接入 | [55° 近景](replays/atlas/m1d/urp-sentinel-near.jpg) · [65° 战术俯角](replays/atlas/m1d/urp-sentinel-tactical.jpg)，建模已验收 |
| [T2 / T3 能量护盾发生器（166 / 167）](replays/atlas/m1d/halo.jpg) | `2 × 2` / `3 × 3`，倾斜环架递进为重型盾徽力场塔 | C0 目录无此系列 | 独立预览 | 未接入 | [55° 近景](replays/atlas/m1d/urp-halo-near.jpg) · [65° 战术俯角](replays/atlas/m1d/urp-halo-tactical.jpg)，建模已验收 |

由于 T3 远程火炮阵地（161）炮管较长，在 16∶9 画幅的[固定距离原生近景](replays/atlas/m1d/urp-161-near-raw.jpg)中上下边缘略有裁切，已保持原始同比例模型不变，额外留存[同角度拉远完整图](replays/atlas/m1d/urp-161-near-fit.jpg)与 [4∶3 原生近景图](replays/atlas/m1d/urp-161-near-43.jpg)备查。

### M1c · 防御与探测设施 15 款（2026-12-16 验收通过）

[M1c 五系三阶共 15 款防御与探测建筑](replays/atlas/m1c/README.md)及同屏比例已按送审版定稿（详见[单体源工程与三档网格表](replays/atlas/m1c/README.md#单体与导出)、[定稿清单](replays/atlas/m1c/approved.sha256)、[五系总装图](replays/atlas/m1c/site.jpg)、[沿岸陆水同屏图](replays/atlas/m1c/coast.jpg)与[九席位配色表](replays/atlas/m1c/seats.jpg)）。每条设施线的 T1、T2、T3 均拥有独立 `Unit ID`，其中雷达站与声呐站共 6 座探测设施支持在预览中切换[通电运转与断电停机姿态](replays/atlas/m1c/power.jpg)。[普通对局回归画面](replays/atlas/m1c/urp-ai-final.jpg)已确认现行 C0 对局未混入预览模型。

| 防御与探测系列 | T1 / T2 / T3 占地边长（建筑格）与轮廓特征 | 玩法规则实装 | 实战默认外观接入 | 对战 AI 调用 | 实机观战与验收 |
| --- | --- | --- | --- | --- | --- |
| [地面点防御塔（145～147）](replays/atlas/m1c/ground.jpg) | `2 / 2 / 3`，低肩单座、双列炮耳至宽桥重炮塔 | C0 目录无此系列 | 独立预览 | 未接入 | [55° 近景](replays/atlas/m1c/urp-ground-near.jpg) · [65° 战术俯角](replays/atlas/m1c/urp-ground-tactical.jpg)，建模已验收 |
| [防空塔（148～150）](replays/atlas/m1c/air.jpg) | `1 / 2 / 2`，高仰角叉架与错层导弹侧舱 | C0 目录无此系列 | 独立预览 | 未接入 | [55° 近景](replays/atlas/m1c/urp-air-near.jpg) · [65° 战术俯角](replays/atlas/m1c/urp-air-tactical.jpg)，建模已验收 |
| [水上鱼雷塔（151～153）](replays/atlas/m1c/marine.jpg) | `2 / 2 / 3`，双体浮筒自浮基座（水面专用） | C0 目录无此系列 | 独立预览 | 未接入 | [55° 近景](replays/atlas/m1c/urp-marine-near.jpg) · [65° 战术俯角](replays/atlas/m1c/urp-marine-tactical.jpg)，建模已验收 |
| [雷达站（154～156）](replays/atlas/m1c/radar.jpg) | `1 / 2 / 2`，横置网屏、椭圆旋转盘至大型开孔雷达环 | C0 目录无此系列 | 独立预览 | 未接入 | [55° 近景](replays/atlas/m1c/urp-radar-near.jpg) · [65° 战术俯角](replays/atlas/m1c/urp-radar-tactical.jpg)，建模已验收 |
| [水上声呐站（157～159）](replays/atlas/m1c/sonar.jpg) | `1 / 2 / 2`，圆顶自浮换能基座（水面专用） | C0 目录无此系列 | 独立预览 | 未接入 | [55° 近景](replays/atlas/m1c/urp-sonar-near.jpg) · [65° 战术俯角](replays/atlas/m1c/urp-sonar-tactical.jpg)，建模已验收 |

### M1b · 扩张与升级建筑 5 款及 M1a 状态分件增补（2026-12-16 验收通过）

[M1b 扩张与升级批次](replays/atlas/m1b/README.md)新增 5 个经济建筑编号、9 套主体外观（物质储仓与能量储仓各含三阶形态变体，不额外占用编号）以及 17 个建筑升阶、挂件与水上部署分件，全部通过设计者建模验收（[定稿清单](replays/atlas/m1b/approved.sha256)共记录 42 份文件；详见[扩张矿区总装图](replays/atlas/m1b/site.jpg)、[升阶建筑总装图](replays/atlas/m1b/district.jpg)与[九款九色对照表](replays/atlas/m1b/seats.jpg)）。

| 经济与仓储建筑 | 占地规模与结构识别特征 | 玩法规则实装 | 实战默认外观接入 | 对战 AI 调用 | 实机观战与验收 |
| --- | --- | --- | --- | --- | --- |
| [T2 发电厂（170）](../ArtSource/Atlas/GeneratorT2/GeneratorT2.blend) | `2 × 2`，三座斜置冷却风塔 | C0 目录无此编号 | 独立预览 | 待实装 | [三代电厂同屏图](replays/atlas/m1b/power.jpg)，建模已验收 |
| [T3 发电厂（171）](../ArtSource/Atlas/GeneratorT3/GeneratorT3.blend) | `3 × 3`，中央主转子、磁感应环与四角副塔 | C0 目录无此编号 | 独立预览 | 待实装 | [65° 战术俯角对照](replays/atlas/m1b/urp-power65.jpg)，建模已验收 |
| [物质储仓（172）](../ArtSource/Atlas/MassStorage/MassStorage.blend) | `1 × 1`，重型抽屉式货柜（含三阶外观变体） | C0 目录无此编号 | 独立预览及阶梯变体 | 待实装 | [四仓围矿布局](replays/atlas/m1b/quad.jpg)、[沿岸矿区](replays/atlas/m1b/coast.jpg)，建模已验收 |
| [能量储仓（173）](../ArtSource/Atlas/EnergyStorage/EnergyStorage.blend) | `1 × 1`，单筒、双筒、三筒蓄能罐递进 | C0 目录无此编号 | 独立预览及阶梯变体 | 待实装 | [六仓同屏图](replays/atlas/m1b/storage.jpg)、[65° 俯角](replays/atlas/m1b/urp-storage65.jpg)，建模已验收 |
| [T3 物质制造器（174）](../ArtSource/Atlas/MassFabricator/MassFabricator.blend) | `2 × 2`，升降基台、双向夹模与中心合成转环 | C0 目录无此编号 | 独立预览 | 待实装 | [近景特写](replays/atlas/m1b/174.jpg)、[水上浮台水线](replays/atlas/m1b/urp-float.jpg)，建模已验收 |

**M1a 建筑升级与挂件增补**：同步完成物质采集器（107）高阶双导轨跨梁、核心基地（175）三阶形态与两类不可逆专精（行星要塞、核心雷达设施）、水上浮式基础及收拢升空转移形态的建模验收（详见[各项接入状态记录](replays/atlas/m1b/README.md#各项接入状态)）。其中[通用母厂（108）的海陆空三类生产挂件](replays/atlas/m1b/urp-factory3.jpg)与阶梯标识已按队伍可见生产情报边界接入实战：在 Twin Straits 地图（种子 `42`）普通 1v1 对局中（完整运行至第 17,586 Tick），已实机观察到通用母厂从 [T1 初始空挂件槽](replays/atlas/m1b/urp-ai-360-detail.jpg)切换为[陆军生产挂件](replays/atlas/m1b/urp-ai-482-detail.jpg)并完成[首辆 T1 轻型坦克出厂交付](replays/atlas/m1b/urp-ai-exit.jpg)。

### M1a · 开局基地建筑 4 款（2026-12-15 验收通过）

[M1a 开局基地四款核心与基础经济建筑](replays/atlas/m1a/README.md)及其与 T1 工程兵（106）、T1 轻型坦克（111）的[六件同屏总装图](replays/atlas/m1a/site.jpg)已通过设计者首版验收。[普通对局开局实机画面](replays/atlas/m1a/urp-ai-base.jpg)在 Windows URP（Twin Straits 地图，种子 `42`，记录至第 1,560 Tick）下核验通过；切换通用母厂、物质采集器与 T1 发电厂三款默认外观前后，前 640 Tick 确定性模拟摘要完全一致（EditMode 测试 131 / 131、PlayMode 测试 51 / 51 通过）。施工生长、离厂穿行与升空转移等连续动作归入阶段 05（`A1` 动画），摧毁残骸归入 `A2`。

| 开局基地建筑与源工程 | 结构识别特征与分件数 | 玩法规则实装 | 实战默认外观接入 | 对战 AI 调用 | 实机观战与验收 |
| --- | --- | --- | --- | --- | --- |
| [核心基地（175）](../ArtSource/Atlas/CoreBase/CoreBase.blend) | 四角升力推进舱、指挥桥楼与工程兵双开出舱门（10 分件） | C0 目录尚无此编号（现行开局仍保留旧指挥官 `101`） | 仅独立预览 `UnitArtStudies/175` | 待新开局实装 | [T1 工程兵出舱口](replays/atlas/m1a/urp-dispatch.jpg)、三档网格与八席配色已预览，建模已验收 |
| [通用母厂（108）](../ArtSource/Atlas/UniversalFactory/UniversalFactory.blend) | 贯通式装配通道、顶部龙门行车与可更换陆军滚轮挂件（6 分件） | 沿用 C0 常规工厂规则 | 已替换默认 `108` 外观，按情报权限显示挂件 | 第 360 Tick 建成，第 482 Tick 装妥陆军挂件造坦克，第 540 Tick 交付 | [生产通道特写](replays/atlas/m1a/urp-production-detail.jpg)及挂件切换已核查（行车联动待 `A1`），建模已验收 |
| [物质采集器（107）](../ArtSource/Atlas/MassExtractor/MassExtractor.blend) | 四向斜撑支架、旋转齿环与冲击压头（4 分件） | 沿用 C0 矿点采集规则 | 已替换默认 `107` 外观并带循环运转动作 | 第 90 Tick 建成首座，第 1,560 Tick 可见第二座 | [外围矿区扩张同屏](replays/atlas/m1a/urp-ai-network.jpg)及点选、跟随、战略缩放已核查，建模已验收 |
| [T1 发电厂（109）](../ArtSource/Atlas/Generator/Generator.blend) | 双散热塔、斜面闪电标识与反向旋转风扇（4 分件） | 沿用 C0 基础供电规则 | 已替换默认 `109` 外观并带风扇循环旋转 | 第 180 Tick 建成首座，第 1,560 Tick 单席已建四座 | [高台地形接地](replays/atlas/m1a/urp-ai-plateau.jpg)及点选、跟随、战略缩放已核查，建模已验收 |

### 机动单位第 0 批 · 基础地面车辆 5 款与首件样模（2026-12-15 验收通过）

先完成全阵营首件比例与工艺基准样模 **[T1 轻型坦克（Linebacker，111）](replays/atlas/111/README.md)**（[本机评审页](../Builds/Atlas111/Gallery/index.html) · [单车环绕短片](../Builds/Atlas111/Gallery/Linebacker.mp4) · [可编辑源工程](../ArtSource/Atlas/Linebacker/Linebacker.blend)），随后完成[第 0 批全部五款基础地面车辆同屏验收](replays/atlas/batch0/README.md)（累计验收 **5 / 39**），并以[五款总装工程](../ArtSource/Atlas/AtlasT1.blend)锁定后续 Atlas 全军团的比例尺、枪灰基底材质与席位色分区参照。其中 T1 轻型机动火炮（123）与 T1 轻型防空车（124）按设计者[比例修订反馈](replays/atlas/batch0/README.md#比例修订)缩小了车头浅色块面、收细并拉长了火炮身管，EditMode 测试 86 / 86、PlayMode 测试 45 / 45 通过。

| 基础地面车辆与源工程 | 结构识别特征与三档网格 | 玩法规则实装 | 实战默认外观接入 | 对战 AI 调用 | 实机观战与验收 |
| --- | --- | --- | --- | --- | --- |
| [T1 轻型坦克（Linebacker，111）](../ArtSource/Atlas/Linebacker/Linebacker.blend) | 宽厚楔形首上装甲、居中单管主炮；三档 `5,760 / 1,632 / 304` 三角面 | 沿用 C0 主力坦克（阶段 02B 调整数值待统一实装） | 已替换默认 `111` Prefab，复验碰撞、接地、拾取与战略缩放 | 普通 1v1 第 540 Tick 双方各交付首辆轻型坦克 | `55°`、`65°` 与全图缩放实机验收通过（履带滚动与独立残骸归阶段 05） |
| [T1 地面侦察车（Surveyor，113）](../ArtSource/Atlas/Surveyor/Surveyor.blend) | 紧凑四轮底盘与顶部独立旋转光学探测头（6 分件） | 沿用 C0 地面侦察车 | 已替换默认 `113` 外观，车轮随移动行程滚动 | 普通 1v1 第 452 Tick 观察到两辆外派侦察 | 移动、框选、镜头跟随与缩放切换通过，建模已验收 |
| [T1 轻型机动火炮（Lobber，123）](../ArtSource/Atlas/Lobber/Lobber.blend) | 短履带底盘、后置驻退支架与修长斜向单管火炮（4 分件） | C0 目录尚无此编号 | 仅独立预览 `UnitArtStudies/123` | 待玩法实装后接入 | 三档网格、八席配色、仰角姿态与五款地面车辆编队已核验，建模已验收 |
| [T1 轻型防空车（Skipper，124）](../ArtSource/Atlas/Skipper/Skipper.blend) | 机动六轮底盘与高仰角纤细双联装防空机炮（8 分件） | C0 目录尚无此编号 | 仅独立预览 `UnitArtStudies/124` | 待玩法实装后接入 | 三档网格、八席配色、转塔仰射与五款地面车辆编队已核验，建模已验收 |
| [T1 工程兵（Engineer，106）](../ArtSource/Atlas/Engineer/Engineer.blend) | 偏置装甲驾驶舱、折叠工程臂与双作业机械爪（7 分件） | 沿用 C0 陆地工程兵（两栖施工待阶段 02B 实装） | 已替换默认 `106` 外观（张爪姿态当前仅在预览演示） | 普通 1v1 第 276 Tick 观察到两辆外出开矿 | 移动、施工站位、镜头跟随与缩放切换通过，建模已验收 |

**外观迁移约定**：所有单位严格保持底层确定性模拟尺寸与三维渲染网格解耦，三档网格均开启 `Read/Write` 以保障观战射线点选准确。待 T1 轻型机动火炮（123）、T1 轻型防空车（124）等新编号单位完成玩法实装后，按稳定 `Unit ID` 迁入正式默认外观目录并移除对应的 `UnitArtStudies` 预览条目，严禁借用或覆盖历史废弃编号。

## 建筑阶段计划

**截至 2026-12-16 · `M1a～M1d` 四小批共 32 款建筑已全部通过设计者建模验收（32 / 32）。** 依据[阶段 02B 编号复核表](gameplay/atlas/handoff.md#编号与价格复核)，原地升阶、核心专精改造、通用母厂更换挂件与通断电工作状态均通过可切换分件或同编号多套外观予以区分，并与机动单位严格共用同一套比例尺、色板槽位与席位色标准。

| 建筑子批次 | 涵盖建筑范围与稳定编号（`Unit ID`） | 验收状态与留存证据 |
| --- | --- | --- |
| **[M1a 开局基地](replays/atlas/m1a/README.md)** | 核心基地（175）、通用母厂（108）、物质采集器（107）、T1 发电厂（109），共 4 款 | 四款建筑及与 T1 工程兵（106）、T1 轻型坦克（111）的六件同屏比例已通过验收；已留存三档离厂门洞净空、八席与公共配色及普通 1v1 开局生产交付实机记录 |
| **[M1b 扩张与升级](replays/atlas/m1b/README.md)** | T2 / T3 发电厂（170 / 171）、物质储仓（172）、能量储仓（173）、T3 物质制造器（174），共 5 款（另增补 M1a 升阶、专精与挂件分件） | 9 套主体外观与 17 个升级、挂件及水上浮台分件均已通过验收；已留存四仓围矿、三类矿区布局、核心专精、母厂三挂件与升空转移前后形态对照 |
| **[M1c 防御与探测](replays/atlas/m1c/README.md)** | 地面点防御塔（145～147）、防空塔（148～150）、水上鱼雷塔（151～153）、雷达站（154～156）、水上声呐站（157～159），共 15 款 | 已按[防御与探测设计分册](gameplay/atlas/defense.md)核验三阶剪影递进、沿岸陆水同屏比例与通断电姿态，15 款全部通过建模验收 |
| **[M1d 战略设施](replays/atlas/m1d/README.md)** | 远程火炮阵地（160 / 161）、战术导弹井与战略核弹井（162 / 163）、导弹防御设施（164 / 165）、能量护盾发生器（166 / 167），共 8 款 | 已按[战略设施设计分册](gameplay/atlas/strategic.md)核验 `2×2` 至 `5×5` 陆地占地、三档远景轮廓与基地同屏尺度，8 款全部通过建模验收 |

**面向 12 月 27 日首个可视观战版的接入原则**：优先把现行对局规则已支持建造的建筑外观接入默认目录；尚未实装新开局规则的核心基地（175）等建筑继续保留在独立预览中，不篡改旧版机动指挥官（101）的现行开局逻辑。基地同屏检查重点确保核心建筑、通用母厂、采集器与发电厂一眼可辨，且模型结构绝不遮挡出厂通道、不穿入地形、不掩盖队伍席位色条纹。

## 造型与制作标准

阿特拉斯重工（Atlas）的视觉语言强调**厚重、精密与模块化重工业感**：通过宽厚稳固的主体块面、`45°` 工业倒角切面、清晰的装甲板缝分层与外露可动机械构件建立鲜明的阵营家族辨识度。材质配色遵循[美术圣经统一色板](art-bible.md)，以深枪灰冷色装甲为基底，辅以深色金属关节、克制的工业警示纹、席位色双条纹涂装与高对比度状态指示灯。跨科技阶梯外观遵循明确的递进规律：T1 突出简洁可靠的量产标准化，T2 强化附加复合装甲与功能模块分层，T3 呈现高度集成的重装轮廓，实验级巨兽“巨像”（122）则凸显移动陆上要塞般的大型独立机械结构。

- **比例与实机质量基准**：机动单位统一以已验收的 [T1 轻型坦克（Linebacker，111）](replays/atlas/111/README.md) 与[第 0 批五款地面车辆同屏总装](replays/atlas/batch0/README.md#原比例编队)为尺度参照；建筑统一以 [M1a 六件总装](replays/atlas/m1a/site.jpg)、[同尺度横排](replays/atlas/m1a/line.jpg)、[M1b 扩张总装](replays/atlas/m1b/site.jpg)、[升阶总装](replays/atlas/m1b/district.jpg)、[M1c 五系总装](replays/atlas/m1c/site.jpg)、[沿岸同屏](replays/atlas/m1c/coast.jpg)、[M1d 四系总装](replays/atlas/m1d/site.jpg)与[基地同屏](replays/atlas/m1d/base.jpg)为准。`55°` 近景重点检查板件接缝、机械层次、水线或接地贴合度以及明暗面能否交代车头/船首朝向；`65°` 战术俯角重点检查席位色占比与单色外轮廓能否一眼区分兵种职责。
- **交付工程完整性**：每款资产均须完整保留可编辑源工程（或可复现生成脚本）、近/中/远三档细节网格（LOD0～LOD2）、统一色板材质与 AO 贴图、独立命名的可动分件与旋转枢轴、开火及特效挂点、残骸拆分准备以及对应的 Unity Prefab，并严格按 [ADR-0013](adr/0013-unit-presentation-assets.md) 与稳定 `Unit ID` 绑定。

下表为各体型档位的初始三角面数参考预算（正式开展大规模同屏性能测试前，须先执行[性能基准测试预算检查](benchmark.md#benchmark-budget-check)）：

| 资产体型档位 | 近景网格（LOD0） | 中景网格（LOD1） | 远景网格（LOD2） |
| --- | ---: | ---: | ---: |
| 小型侦察机、侦察车及轻型单位 | 3,000～6,000 | 800～1,800 | 150～400 |
| 常规地面主战车辆与标准设施 | 6,000～12,000 | 1,500～3,500 | 300～700 |
| 大型重装车辆、攻城机甲、大型飞机与大型建筑 | 10,000～20,000 | 2,500～5,000 | 500～1,000 |
| 大型水面主力舰艇与潜艇 | 15,000～35,000 | 4,000～8,000 | 800～1,500 |
| 实验级巨兽“巨像”（122） | 40,000～80,000 | 10,000～20,000 | 2,000～4,000 |

## 评审与交接

所有新建批次与局部返修均严格执行[方案 B 快速送审流程](agents/blender.md#快速送审)与[Atlas 建模工作流](agents/atlas-blender.md)：已确认定稿的模型封存原版快照，局部返修仅针对有可见变化的单位另存递增版本号并输出同机位前后对比图。仅接入独立预览目录（`UnitArtStudies`）的批次执行专项美术自动化检查与 Windows URP 实机取景（抽查队伍席位色，按需制作多角度图集与短片）；一旦涉及替换现役实战默认外观或修改共用运行时代码，则必须补跑普通对局完赛回归与确定性模拟摘要比对。样模阶段的[六段真人盲评记录](replays/comparison/README.md)独立维护。

每次建模会话结束时，同步更新本页批次进度表、对应批次的 `docs/replays/atlas/<批次>/README.md` 以及 [开发路线图「从这里继续」交接区](../ROADMAP.md#从这里继续)，用自然中文写明本轮设计者确认的具体单位名称、编号与版本号、证据链接、遗留问题及下一款待制作单位，并逐项如实标注【模型预览 / 玩法规则实装 / 实战默认外观接入 / 对战 AI 调用 / 实机观战验收】五项状态。未经设计者明确确认，严禁提前标记“建模验收通过”。
