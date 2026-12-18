# Atlas M1b · 扩张与升级

**2026-12-16 · 本批建模已通过设计者验收，按送审版本定稿。** 新增 170～174 共 5 个建筑 ID、9 套独立外观。另有 17 个分件供开局建筑升阶、专精、切换挂件和水陆部署使用。M1a 已定稿的 4 个 ID 保持原验收结论。建筑累计制作并验收 **9 / 32**。详见[定稿校验清单](approved.sha256)。

[单文件三维审阅](../../../../Builds/AtlasM1b/Gallery/Atlas-M1b-3D.html) · [本机图集](../../../../Builds/AtlasM1b/Gallery/index.html) · [72 秒逐件转台](../../../../Builds/AtlasM1b/Atlas-M1b.mp4) · [4K 同步转台](../../../../Builds/AtlasM1b/Gallery/nine.mp4) · [源工程与复现](../../../../ArtSource/Atlas/M1b/README.md)

![扩张总装，后排为两代电厂与物质制造器，前排为四仓围矿、储能区、109 和 106](site.jpg)

先看[俯视占地](site-plan.jpg)，再比[同尺度的 Windows 画面](urp-site.jpg)。本页的 Blender 与 Windows 独立摆放使用 02B 设计比例，建筑每格为 4/3 世界单位。106 工程兵仍用自身比例。普通对局见[后文](#普通对局)，使用当前 C0 目录和原有出生逻辑。

## 后续建模参照

1. 从[三代供电](power.jpg)确认 109 的双塔、170 的三塔、171 的中心大转子与四角副塔能否在[俯角 65°](urp-power65.jpg)下分辨。三种电厂分别建造，不能在一格原址升成九格。
2. 比较[两排仓库](storage.jpg)与[游戏内俯视](urp-storage65.jpg)。同一阶的物质仓读横向抽屉，能量仓读正极和并联筒数。两条线都保持一格。
3. 对照[母厂三挂件](modules.jpg)和[三种核心形态](core.jpg)。单看顶部能否区分阶级，侧看能否认出挂件，正门是否能区分仍能生产工程兵的普通核心和两个永久专精。
4. 比较[陆地](urp-transfer-Ground.jpg)、[空中](urp-transfer-Flight.jpg)、[底部](urp-transfer-keel.jpg)和[水面落位](urp-transfer-Water.jpg)。检查行车收起、雷达盘锁止、升力舱和浮台的轮廓。

三维页可点选总装中的建筑，保留当前阶级、挂件和部署形态，按 Esc 回到原视角。单件可切换近、中、远三档与九种配色，拖动进度核对行程。网页使用本地网格和独立照明。实际 URP 光照、地形与机位见图集内的 Windows 原图。

## 九套外观

| 编号与斜视 | 阶级 | 占地 | 近 / 中 / 远三角面 | 分件 / 挂点 | Blender 源工程 |
| --- | --- | ---: | ---: | ---: | --- |
| [170 电厂](170.jpg) | T2 | 2 × 2 | 8,747 / 2,332 / 479 | 5 / 4 | [GeneratorT2](../../../../ArtSource/Atlas/GeneratorT2/GeneratorT2.blend) |
| [171 电厂](171.jpg) | T3 | 3 × 3 | 13,503 / 4,346 / 991 | 8 / 7 | [GeneratorT3](../../../../ArtSource/Atlas/GeneratorT3/GeneratorT3.blend) |
| [172 物质仓](172.jpg) | T1 | 1 × 1 | 1,750 / 820 / 212 | 3 / 2 | [MassStorage](../../../../ArtSource/Atlas/MassStorage/MassStorage.blend) |
| [172 物质仓](172-2.jpg) | T2 | 1 × 1 | 1,958 / 928 / 236 | 3 / 2 | [MassStorageT2](../../../../ArtSource/Atlas/MassStorageT2/MassStorageT2.blend) |
| [172 物质仓](172-3.jpg) | T3 | 1 × 1 | 2,194 / 1,064 / 260 | 3 / 2 | [MassStorageT3](../../../../ArtSource/Atlas/MassStorageT3/MassStorageT3.blend) |
| [173 能量仓](173.jpg) | T1 | 1 × 1 | 2,774 / 1,038 / 390 | 3 / 2 | [EnergyStorage](../../../../ArtSource/Atlas/EnergyStorage/EnergyStorage.blend) |
| [173 能量仓](173-2.jpg) | T2 | 1 × 1 | 4,044 / 1,676 / 524 | 3 / 2 | [EnergyStorageT2](../../../../ArtSource/Atlas/EnergyStorageT2/EnergyStorageT2.blend) |
| [173 能量仓](173-3.jpg) | T3 | 1 × 1 | 5,546 / 2,618 / 754 | 3 / 2 | [EnergyStorageT3](../../../../ArtSource/Atlas/EnergyStorageT3/EnergyStorageT3.blend) |
| [174 物质制造器](174.jpg) | T3 | 2 × 2 | 6,295 / 2,623 / 360 | 6 / 5 | [MassFabricator](../../../../ArtSource/Atlas/MassFabricator/MassFabricator.blend) |

图集可逐件查看斜视、正面、侧面、俯视、背面、B1 动作图，以及 URP 固定机位三档、55°、换姿和席位色。表中是单体自身的三角面数，未加浮台。近景 AO 为 2048 × 2048。基础和上体分开，保留受击、倾斜与下沉的表现接口。残骸网格另列 A2。

![物质仓与能量仓的三阶同屏，前排从一层抽屉叠到三层，后排从一只储能筒增至三只](storage.jpg)

### 矿区布局

[矿机升阶](mine.jpg)保留 107 四向支撑和原压头，T2 增加导轨，T3 增加中空跨梁。[四仓围矿](quad.jpg)按每条边一座 T3 物质仓摆放，[Windows 俯角 65°](urp-quad65.jpg)检查中央轮廓。

| [02B 三处目标矿点](../../../gameplay/atlas.md#矿区对照) | 相同镜头、相同阶级、相同数量 |
| --- | --- |
| [集中](cluster.jpg) | 横向收紧三组矿机和物质仓，相邻仓库共边 |
| [分散](spread.jpg) | 让三处矿点分布在普通核心的三个方向，保留前方通道 |
| [沿岸](coast.jpg) | 三矿都在陆上，每台矿机朝水的一侧放一座浮仓，另外三侧落在陆地 |

![沿岸组，三座矿机下方各有一座浮式物质仓，前线核心门前保留两排空格](coast.jpg)

[三维矿区](../../../../Builds/AtlasM1b/Gallery/Atlas-M1b-3D.html#fields-coast)可切换三种布局、三阶和四种前线核心选项。三张静帧均取 T2，只有前线入镜。保留普通核心时合计 40 格，正门前留两排空格。浅蓝岸线是几何示意。后方核心、建造顺序、跨岸邻接增产、开工与复产时间仍需在实际关卡中验证。

## 升阶与专精

![按 T1、T2、T3 分列的十五座建筑，近处为矿机和母厂，远处为普通核心、行星要塞和核心雷达](district.jpg)

[升阶总装](../../../../ArtSource/Atlas/AtlasM1bUpgrades.blend)用四份链接库摆出 15 个实例。[分件板](rack.jpg)与[分件源工程](../../../../ArtSource/Atlas/AtlasRefit/AtlasRefit.blend)含 17 个独立分件和 16 个挂点。三档合计 17,713 / 7,687 / 1,364 面，含互斥选项，单座只装所需部分。

| 母体 | 变化 | 画面 |
| --- | --- | --- |
| 107 矿机 | T2 两侧导轨、T3 贯通跨梁。三阶均固定在陆地矿心 | [近景](mine.jpg) · [四仓围矿](quad.jpg) |
| 108 通用母厂 | T2 后部抬高门架，T3 纵梁前伸。一个槽可留空或装陆军滚轮、空军风扇、海军浮筒 | [升阶](factory.jpg) · [T1 三挂件](urp-factory1.jpg) · [T3 三挂件](urp-factory3.jpg) |
| 175 核心基地 | 三形态共用 5 × 5 占地和四角升力舱。T2 加肩翼，T3 加鳍片。两个专精用封舱替换普通核心门，分别安装转台或雷达盘 | [普通](bridges.jpg) · [行星要塞](keeps.jpg) · [核心雷达](arrays.jpg) · [T3 实机](urp-core3.jpg) · [65°](urp-core3-65.jpg) |
| 水上经济设施 | 109、170、171、172、173、174 共用浮台，护舷保留席位色。矿机无水上形态 | [浮式基础](offshore.jpg) · [水上摆放](urp-water.jpg) · [制造器水线](urp-float.jpg) |
| 108 与 175 转移 | 取 T3 空军母厂与 T3 雷达核心作对照。飞行时收纳行车、雷达盘，换用升力舱底部，落水后使用浮台 | [上方](cruise.jpg) · [仰视](airborne.jpg) · [落水后](urp-transfer-Water.jpg) |

### 实机视距与配色

[55° 同屏取景](urp-site55.jpg) · [55° 近景机位](urp-near.jpg) · [65° 战术机位](urp-site65.jpg) · [公共色](urp-common.jpg) · [九款 × 九色表](seats.jpg)

Windows 取景采用 Direct3D 12 和 RTX 5070 Laptop GPU。193 张原生 PNG 为 2560 × 1440，其中 169 张为独立摆放，24 张为普通对局。九段单体转台各 240 帧，1920 × 1080、30 帧/秒。全周检查投影顶点，最小画边余量 5.96%。[转台记录](orbits.txt)保留逐件余量。独立转台按整圈编排动作，未经经济模拟驱动。

另存[九段无损母版](../../../../Builds/AtlasM1b/Masters/)供剪辑。每段使用 H.264 RGB 和 MKV 封装，按单体编号与阶级命名。用 [RGB 帧校验](../../../../Builds/AtlasM1b/Masters/bottom-up-rgb.sha256)和[母版校验](../../../../Builds/AtlasM1b/Masters/masters.sha256)分别核对取景帧与文件。日常浏览使用图集里的 MP4。

## 普通对局

在 Windows 取景包中重新启动 Twin Straits，种子 42，Atlas 镜像 1v1。保持 C0 默认部署与单位尺寸，未把 170～175 注入对局。帧中有 HUD 的部分来自 UI Toolkit，相机局部特写仅改变观察视角。[原始记录](match.txt)含坐标、SimId、订单、可见分件和终局。

| Tick | 实际观察与画面 |
| ---: | --- |
| 0 | 沿用 101 指挥官，场内没有 170～175 |
| 360 | A1 的 108 已建成，SimId 9，T1 空槽。模型显示基础、上体和行车。[空槽](urp-ai-360-detail.jpg) |
| 482 | 同一座 108 已安装 Land。111 订单进度 0.3556，陆军滚轮可见。[侧面特写](urp-ai-482-detail.jpg) · [带界面](urp-ai-482-hud.jpg) |
| 540 | 双方各有一辆 111。A1 的母厂与首车平面坐标分别为 (18, 50)、(18, 54)。[交付点](urp-ai-exit.jpg) |
| 1,560 | A1 有两座 107、四座 109 和一座 T1 陆军母厂。[基地](urp-ai-network.jpg) · [65° 战术](urp-ai-1560-tactical.jpg) · [74° 全图](urp-ai-1560-map.jpg) |
| 17,586 | 对局结束，胜方索引 1，B 队。[终局](urp-ai-final.jpg) |

Tick 1,560 后在观察到编号能被 12 整除的 Tick 时采样母厂状态。此局没有采到新的阶级或空军、海军挂件。它们的模型证据来自可控装配与权限测试。**本轮没有证明 AI 已在普通对局中使用高阶建筑或新 ID。**

![普通局中已安装陆军挂件的母厂，Tick 482](urp-ai-482-detail.jpg)

## 各项接入状态

| 编号 | 模型预览 | 玩法实装 | 实战外观接入 | AI 使用 | 观战与验收 |
| --- | --- | --- | --- | --- | --- |
| 170 | 三塔电厂 T2 | C0 无此 ID | 独立预览 | 无 | 建模已验收，已留存三档、九色、转台和陆水对照 |
| 171 | 环形电厂 T3 | C0 无此 ID | 独立预览 | 无 | 建模已验收，已查感应环净空 |
| 172 | 物质仓 T1～T3 | C0 无此 ID | 独立预览及两套同 ID 变体 | 无 | 三阶建模已验收，已查陆矿四邻与沿岸浮仓 |
| 173 | 能量仓 T1～T3 | C0 无此 ID | 独立预览及两套同 ID 变体 | 无 | 三阶建模已验收，已留存六仓同屏对照 |
| 174 | 物质制造器 T3 | C0 无此 ID | 独立预览 | 无 | 建模已验收，已查升台、夹模与水线 |
| 107 | 加装 T2、T3 | 沿用 C0 矿机 | 默认基础款，升阶仅预览 | 普通局见基础款 | 基础款与本轮升级建模均已验收 |
| 108 | 三阶、三挂件及空槽 | 沿用 C0 母厂状态 | 默认外观读取可见的阶级和模块，转移只预览 | 此局见 T1 空槽和陆军 | 基础款与本轮新增装配建模均已验收 |
| 109 | 开局双塔及浮台 | 沿用 C0 T1 电厂 | 默认基础款，水上只预览 | 普通局见基础款 | 基础款与本轮浮台建模均已验收 |
| 175 | 三阶普通核心和两种永久专精 | C0 无此 ID，101 保留 | 独立预览 | 无 | 普通 T1 与本轮新增形态建模均已验收 |

## 检查记录

- [定稿校验清单](approved.sha256)与送审包内的清单逐字节一致，42 项均已核对。内容包括两座总装、十份可编辑源工程及各自的 FBX、AO、Rig JSON。M1a 的 [19 份定稿文件](../m1a/approved.sha256)逐字节一致。108 的 Unity Prefab 更新了挂件绑定。
- [Blender 净空记录](clearance.txt)来自回读 FBX。三档中矿机与相邻 T3 物质仓最小间距 0.029096，夹模合拢时与坯料的最小间隙 0.008333，均为世界单位。T3 普通核心开门对 106 的最小侧余量 0.2066、顶部余量 0.1355，关门为阻挡对照。三种 T3 母厂挂件对 106、111 取行车静止、半程和全程，最小侧余量 0.1415、顶部余量 0.0521。
- 107 压头和 108 的轨道、行车、吊具各取 21 个位置。171 感应环、要塞转台和雷达盘排除轴承安装区后每圈取 72 个角度。检查的运动件和指定障碍三角面间未发现相交。该检查覆盖离散采样。
- [编辑器测试](../../../../Assets/RtsDemo/Tests/EditMode/AtlasExpansionArtTests.cs)覆盖 86 种合法装配的三档切换、分件显隐、几何边界、水线与配色。[运行测试](../../../../Assets/RtsDemo/Tests/PlayMode/AtlasStructurePlayModeTests.cs)覆盖默认建筑拾取、跟随、缩放、敌我与全知视角、安装位切换、图层去重。启用和停用默认建筑外观的普通局前 640 Tick 模拟摘要一致。
- 全套 [EditMode](../../../../Builds/AtlasM1b/Checks/all-edit.xml) 992 通过。[PlayMode 复跑](../../../../Builds/AtlasM1b/Checks/all-play-final.xml) 115 通过，5 项按配置跳过，零失败。跳过的是八轮诊断、Scale4v4 全局对照与普通 2v2、3v3、4v4 整局回放。混合观战测试的旧清单只列了三款默认外观，已改为读取实际资源并核对八款。海岸滚轮用例一度超时，独立复跑与最后的整套复跑均通过。
- [普通 Windows 包](../../../../Builds/AtlasM1b/Windows/RTS_Demo.exe)与取景包的 `RtsDemo.Presentation.dll` SHA-256 均为 `fcb3da15d2d0da370cbae5dde63d658aadc933f45cc491cc462a495019c29f14`。普通包没有临时取景入口。
- 图集按本地文件打开，检查 320～1920 像素的 10 种视口、图片解码、原图、缩放和视频链接。单文件三维页检查 11 个同屏布局、9 个单体的三档切换，以及三矿区 36 种同尺度组合。11 个 MP4 均完整解码。

## 交接

当前仓库的 `Assets` 已有全部 Unity 绑定。[Unity 增量备份](../../../../Builds/AtlasM1b/Atlas-M1b-Unity.zip)按相对路径保留本轮 FBX、贴图、材质、Prefab、脚本、测试和元数据，适用于同一项目基线。迁移时先核对已有的 T1 与 M1a 依赖。

[评审包](../../../../Builds/AtlasM1b/Atlas-M1b-Review.zip)完整解压后打开 `Gallery/index.html`。[Blender 源包](../../../../Builds/AtlasM1b/Atlas-M1b-Blender.zip)保持相对路径，包含链接到的 M1a、106 和 111 参照及复检脚本。[本机包哈希](../../../../Builds/AtlasM1b/SHA256SUMS.txt)供迁移时核对。仓库内本页及同目录图文可独立阅读，`Builds` 和 `Logs` 为本机产物。

本轮验收覆盖 170～174 九套模型、107～109 与 175 的新增分件及其装配造型。后续建筑以开局基地、扩张和升阶总装为参照。正式目录接入、AI 使用、连续起降和施工动画、独立残骸、真人盲评与性能验收各自跟踪。建筑线下一批为 [M1c 防御与探测](../../../atlas-modeling.md#建筑阶段计划)，从 145 开始。
