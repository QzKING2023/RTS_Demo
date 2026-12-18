# Atlas M1c · 防御与探测

**2026-12-16 · 设计者已验收 145～159 五系 15 款建模及同屏比例，按送审版本定稿。** Atlas 建筑累计制作并验收 **24 / 32**。沿用 [Q435 编号](../../../gameplay/atlas/handoff.md#编号与价格复核)和 [Q428 设计](../../../gameplay/atlas/defense.md)。五系各有三个独立 ID，地面和水面形态共用同一 ID。

[离线三维页](../../../../Builds/AtlasM1c/Gallery/Atlas-M1c-3D.html) · [图集与视频](../../../../Builds/AtlasM1c/Gallery/index.html) · [十五款同步环绕](../../../../Builds/AtlasM1c/Gallery/fifteen.mp4) · [逐款两分钟](../../../../Builds/AtlasM1c/Atlas-M1c.mp4) · [制作与复检](../../../../ArtSource/Atlas/M1c/README.md) · [定稿校验清单](approved.sha256)

## 先看比例，再看三阶

[五系总装](../../../../ArtSource/Atlas/AtlasM1c.blend)按每格 4/3 世界单位摆放。左起依次为地面点防御、防空塔、雷达站、声呐站、鱼雷塔。T1 在近处，T3 在远处。角标围出 61 个占用格。[俯视](site-plan.jpg)可检查正方形边界和水陆分界。

![五系三阶同屏，左陆右水](site.jpg)

[沿岸总装](../../../../ArtSource/Atlas/AtlasM1cCoast.blend)把 9 座新设施与 175 核心雷达、108 母厂、107 矿机、109 和 170 电厂、172 物质仓放在一起。106 和 111 保留原有车辆比例。15 座建筑占 74 格，母厂前方两排没有建筑。车辆仅作尺度参照。[俯视](coast-plan.jpg)可检查间距。这是人工摆放的比例样板，尚未验证施工与寻路。

![沿岸的旧基地、车辆与新设施](coast.jpg)

### 五系同屏

| 系列 | 造型与审阅重点 | 同比例设计图 | Windows 原生预设 |
| --- | --- | --- | --- |
| 地面点防御 | 低肩切角底盘。145 与 146 均占 2 × 2，比较单中轴与双列。147 以两肩和宽桥撑开上体 | [三阶](ground.jpg) | [55°](urp-ground-near.jpg) · [65°](urp-ground-tactical.jpg) |
| 防空塔 | 高叉与侧舱之间保留负形。148 是单格小塔，149 横向加宽，150 侧舱错层 | [三阶](air.jpg) | [55°](urp-air-near.jpg) · [65°](urp-air-tactical.jpg) |
| 鱼雷塔 | 低伏双体浮座，正面一、二、三枚圆口。比较水线和三级的错层轮廓 | [三阶](marine.jpg) | [55°](urp-marine-near.jpg) · [65°](urp-marine-tactical.jpg) |
| 雷达站 | 短横屏、椭圆盘、开孔环。比较 156 的留白与 175 的宽大桥楼 | [三阶](radar.jpg) · [核心对照](pair.jpg) | [55°](urp-radar-near.jpg) · [65°](urp-radar-tactical.jpg) · [停机](urp-radar-tactical-off.jpg) |
| 声呐站 | 低圆顶，浮耳从两侧、三向到四角。停机仍能看到席位条纹 | [三阶](sonar.jpg) | [55°](urp-sonar-near.jpg) · [65°](urp-sonar-tactical.jpg) · [停机](urp-sonar-tactical-off.jpg) |

**状态对照**　下图后排运行、前排停机，左为 156，右为 159。运行时亮灯并用表现时钟驱动盘面或环带。停机时关灯并回到静止姿态。另有六座同机位的 [Windows 运行图](urp-on.jpg)和[停机图](urp-off.jpg)。三系塔在预览中保留原有外观。

![运行和停机时的席位标识与灯光](power.jpg)

**水面与编队**　[九座通用浮台](water.jpg)使用 M1b 的同一分件。151～153、157～159 自带浮座。Windows 以场景水面为基准，按水线挂点摆放。看 [陆上九座](urp-land55.jpg)、[水上六座](urp-sea55.jpg)、[加装浮台](urp-float55.jpg)和[核心对照](urp-core.jpg)可比较实际尺度。另存了 [陆地](urp-land-tactical.jpg)、[水面](urp-sea-tactical.jpg)、[浮台](urp-float-tactical.jpg)的原生战术距离。整组在原生近景可能超出屏幕，逐排检查用上表。

## 单体与导出

每款保留独立 Blender 源文件、三档 FBX、2048 × 2048 AO、Rig JSON、材质与 Prefab。表中三角面只算建筑本身，另装的通用浮台单独计。共 63 个活动或固定分件、63 个挂点。[回读原表](clearance.txt)列出高度与转动外界。三档共享分件层级、枢轴和挂点。

| 单体斜视图 | 占地 | 近 / 中 / 远三角面 | 分件 / 挂点 | 可编辑源与本机预览 |
| --- | --- | --- | --- | --- |
| [145 地面点防御 T1](145.jpg) | 2 × 2 | 3238 / 1327 / 410 | 4 / 3 | [源工程](../../../../ArtSource/Atlas/PointDefenseT1/PointDefenseT1.blend) · [六视图](../../../../Builds/AtlasM1c/Gallery/index.html#145/hero) · [环绕](../../../../Builds/AtlasM1c/Gallery/145.mp4) |
| [146 地面点防御 T2](146.jpg) | 2 × 2 | 3824 / 1597 / 564 | 4 / 4 | [源工程](../../../../ArtSource/Atlas/PointDefenseT2/PointDefenseT2.blend) · [六视图](../../../../Builds/AtlasM1c/Gallery/index.html#146/hero) · [环绕](../../../../Builds/AtlasM1c/Gallery/146.mp4) |
| [147 地面点防御 T3](147.jpg) | 3 × 3 | 4196 / 1859 / 838 | 4 / 3 | [源工程](../../../../ArtSource/Atlas/PointDefenseT3/PointDefenseT3.blend) · [六视图](../../../../Builds/AtlasM1c/Gallery/index.html#147/hero) · [环绕](../../../../Builds/AtlasM1c/Gallery/147.mp4) |
| [148 防空塔 T1](148.jpg) | 1 × 1 | 3907 / 1584 / 470 | 4 / 4 | [源工程](../../../../ArtSource/Atlas/AirDefenseT1/AirDefenseT1.blend) · [六视图](../../../../Builds/AtlasM1c/Gallery/index.html#148/hero) · [环绕](../../../../Builds/AtlasM1c/Gallery/148.mp4) |
| [149 防空塔 T2](149.jpg) | 2 × 2 | 4235 / 1946 / 680 | 4 / 4 | [源工程](../../../../ArtSource/Atlas/AirDefenseT2/AirDefenseT2.blend) · [六视图](../../../../Builds/AtlasM1c/Gallery/index.html#149/hero) · [环绕](../../../../Builds/AtlasM1c/Gallery/149.mp4) |
| [150 防空塔 T3](150.jpg) | 2 × 2 | 5047 / 2584 / 902 | 4 / 6 | [源工程](../../../../ArtSource/Atlas/AirDefenseT3/AirDefenseT3.blend) · [六视图](../../../../Builds/AtlasM1c/Gallery/index.html#150/hero) · [环绕](../../../../Builds/AtlasM1c/Gallery/150.mp4) |
| [151 鱼雷塔 T1](151.jpg) | 2 × 2 | 3198 / 1424 / 494 | 4 / 4 | [源工程](../../../../ArtSource/Atlas/TorpedoTowerT1/TorpedoTowerT1.blend) · [六视图](../../../../Builds/AtlasM1c/Gallery/index.html#151/hero) · [环绕](../../../../Builds/AtlasM1c/Gallery/151.mp4) |
| [152 鱼雷塔 T2](152.jpg) | 2 × 2 | 4007 / 1894 / 570 | 4 / 5 | [源工程](../../../../ArtSource/Atlas/TorpedoTowerT2/TorpedoTowerT2.blend) · [六视图](../../../../Builds/AtlasM1c/Gallery/index.html#152/hero) · [环绕](../../../../Builds/AtlasM1c/Gallery/152.mp4) |
| [153 鱼雷塔 T3](153.jpg) | 3 × 3 | 4683 / 2192 / 806 | 4 / 6 | [源工程](../../../../ArtSource/Atlas/TorpedoTowerT3/TorpedoTowerT3.blend) · [六视图](../../../../Builds/AtlasM1c/Gallery/index.html#153/hero) · [环绕](../../../../Builds/AtlasM1c/Gallery/153.mp4) |
| [154 雷达站 T1](154.jpg) | 1 × 1 | 2867 / 1038 / 432 | 4 / 3 | [源工程](../../../../ArtSource/Atlas/RadarStationT1/RadarStationT1.blend) · [六视图](../../../../Builds/AtlasM1c/Gallery/index.html#154/hero) · [环绕](../../../../Builds/AtlasM1c/Gallery/154.mp4) |
| [155 雷达站 T2](155.jpg) | 2 × 2 | 3405 / 1288 / 542 | 4 / 3 | [源工程](../../../../ArtSource/Atlas/RadarStationT2/RadarStationT2.blend) · [六视图](../../../../Builds/AtlasM1c/Gallery/index.html#155/hero) · [环绕](../../../../Builds/AtlasM1c/Gallery/155.mp4) |
| [156 雷达站 T3](156.jpg) | 2 × 2 | 4979 / 1746 / 868 | 4 / 3 | [源工程](../../../../ArtSource/Atlas/RadarStationT3/RadarStationT3.blend) · [六视图](../../../../Builds/AtlasM1c/Gallery/index.html#156/hero) · [环绕](../../../../Builds/AtlasM1c/Gallery/156.mp4) |
| [157 声呐站 T1](157.jpg) | 1 × 1 | 4413 / 1864 / 656 | 5 / 5 | [源工程](../../../../ArtSource/Atlas/SonarStationT1/SonarStationT1.blend) · [六视图](../../../../Builds/AtlasM1c/Gallery/index.html#157/hero) · [环绕](../../../../Builds/AtlasM1c/Gallery/157.mp4) |
| [158 声呐站 T2](158.jpg) | 2 × 2 | 5175 / 2244 / 762 | 5 / 5 | [源工程](../../../../ArtSource/Atlas/SonarStationT2/SonarStationT2.blend) · [六视图](../../../../Builds/AtlasM1c/Gallery/index.html#158/hero) · [环绕](../../../../Builds/AtlasM1c/Gallery/158.mp4) |
| [159 声呐站 T3](159.jpg) | 2 × 2 | 6007 / 2680 / 868 | 5 / 5 | [源工程](../../../../ArtSource/Atlas/SonarStationT3/SonarStationT3.blend) · [六视图](../../../../Builds/AtlasM1c/Gallery/index.html#159/hero) · [环绕](../../../../Builds/AtlasM1c/Gallery/159.mp4) |

[九色表](seats.jpg)按 ID 递增，每行八席和公共色。图集的单体页保留正面、侧面、俯视、斜视、后侧、B1 换姿，以及同机位三档、近景、水线和九色。左右方向键切换同类项目，上下键切换画面。三维页用交付 FBX 重建几何，以 WebGL 2 着色，可点选、转动、切换细节或纯剪影。单体和转台采用逐款取景，比例以同屏图为准。

## 各项接入状态

| 项目 | 145～159 的现状 | 核查范围 |
| --- | --- | --- |
| 模型预览 | 15 / 15，可在 Unity 的 `RTS Demo/Unit Art/Preview` 选择五组 Atlas M1c | 三档、八席和公共色、24 种合法陆水组合、姿态与停机恢复 |
| 玩法实装 | 0 / 15 | 现行 C0 目录没有这些 ID。未改建造、战斗、供电、情报和 AI 规则 |
| 实战外观接入 | 0 / 15 | 预览 Prefab 仅放在 `Resources/UnitArtStudies`，保留 101 开局身份 |
| AI 使用 | 无 | 普通局四个抽查点没有 M1c 实体或已实例化的研究外观 |
| 观战与验收 | 建模与同屏比例已验收。已留存 Windows 三阶及状态对照 | 观战预设相机实拍，细节档由取景脚本指定。真实对局中的专属图标、拾取、动作和真人盲评留待后续 |

**普通对局**　Windows URP，Twin Straits 种子 42，Atlas 镜像 1v1 使用默认部署。开局仅两名 101。Tick 540 双方合计两座母厂、两辆 111。Tick 1560 共四座矿机和八座电厂。对局自然结束于 Tick 17,586。四个抽查点都核对了默认集合、场景实例和单位 ID。没有向对局注入 M1c。见 [Tick 540](urp-ai-540-hud.jpg)、[1560 近景](urp-ai-1560-near.jpg)、[战术距离](urp-ai-1560-tactical.jpg)、[全图](urp-ai-1560-map.jpg)、[终局](urp-ai-final.jpg)。

## 验证记录

- [独立预览与普通局](match.txt)共 272 张原图，[补拍三阶](lines.txt)14 张。图集保存全部 286 张 2560 × 1440 PNG。两次取景构建的标识不同，补拍只增加逐排机位。普通 Windows 构建没有临时取景入口。三次构建的 `RtsDemo.Presentation.dll` SHA-256 均为 `4a154793c12bcebcf738c9f9b5071a45acbd1bdcf61c6669d462c8933a89062b`。
- [环绕记录](orbits.txt)每款 1920 × 1080、30 帧每秒、8 秒。原始取景 3,600 帧，逐帧投影检查最小留边 7.96%。无损母版解码后按原行序与取景帧逐段核对 SHA-256。
- [网格回读](clearance.txt)覆盖两份总装及 15 个单体，三档共 45 组网格。检查相对引用、底面、占地、法线、双 UV、分件和姿态采样。采样间隔、接合面例外及复检命令见[制作说明](../../../../ArtSource/Atlas/M1c/README.md)。这些检查不替代连续碰撞检测或玩法验收。
- [专项测试](../../../../Builds/AtlasM1c/Checks/art-final.xml) 35 项通过，其中 M1c 新增 17 项。[EditMode](../../../../Builds/AtlasM1c/Checks/all-edit.xml) 1,009 通过。[PlayMode](../../../../Builds/AtlasM1c/Checks/all-play.xml) 115 通过，5 项长局与诊断按配置跳过，零失败。未做性能基准测试。
- [M1a 19 份](../m1a/approved.sha256)与 [M1b 42 份](../m1b/approved.sha256)定稿文件均与清单一致。[本批定稿清单](approved.sha256)与[原送审清单](review.sha256)逐字节一致。15 份单体、2 份总装和 45 份 Unity 导出均与送审源包一致。

### 迁移复检

三个 ZIP 解压到独立临时目录后逐文件比对。用解压出的 Blender 工程重新导出全部 15 款，AO 原图和挂点清单与送审版逐字节一致。FBX 重导会改变时间、源文件路径和内部对象编号。按对象重新对应后，三档共 189 个网格的几何、层级连接与变换一致。定稿清单用于核对本次验收的原文件。

源包独立重建的离线三维页与原页 SHA-256 一致。解压后的图集在 Chrome 中通过 [浏览器复检](../../../../ArtSource/Atlas/M1c/check-review.cjs)，覆盖 56 个条目、102 张 Blender 设计图、286 张 Windows 图和 17 段视频的文件引用。三维页检查了 15 个单体的点选与返回、33 个可选视图，以及含陆水变化和参照件在内的 126 种布局与细节组合。

## 本机文件

[评审包](../../../../Builds/AtlasM1c/Atlas-M1c-Review.zip)解压后打开 `Gallery/index.html`。也可单独取用[三维 HTML](../../../../Builds/AtlasM1c/Gallery/Atlas-M1c-3D.html)。[Blender 源包](../../../../Builds/AtlasM1c/Atlas-M1c-Blender.zip)带相对引用和前序参照件。[Unity 增量](../../../../Builds/AtlasM1c/Atlas-M1c-Unity.zip)适用于同一个工程基线。[本机包校验](../../../../Builds/AtlasM1c/review.sha256)一并保存。以上 `Builds` 链接指向本机生成物，仓库内保留本文、代表图和文本记录。

**后续**　保留 M1a～M1c 三批定稿。建筑线余 8 个 ID，[M1d 战略设施](../../../gameplay/atlas/strategic.md)从 160 开始。移动单位第 1 批首件仍为 102。A1 负责连续动作和玩法联动，A2 负责独立残骸，真人辨识另记。
