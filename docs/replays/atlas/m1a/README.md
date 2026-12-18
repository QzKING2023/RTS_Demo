# Atlas M1a · 开局基地建筑组

**2026-12-15 · 四款建模及六件同屏已通过设计者验收，首版定稿。** [单文件三维预览](../../../../Builds/AtlasM1a/Gallery/Atlas-M1a-3D.html) · [本机评审页](../../../../Builds/AtlasM1a/Gallery/index.html) · [Windows 四款同步环绕](../../../../Builds/AtlasM1a/Gallery/four.mp4) · [Blender 总装](../../../../ArtSource/Atlas/AtlasM1a.blend) · [制作与复检](../../../../ArtSource/Atlas/M1a/README.md) · [批次交接](../../../atlas-modeling.md#逐款交接)

![左上为核心基地，右上为通用母厂。前排从左至右为 106 工程兵、107 矿机、109 电厂和 111 轻坦。](site.jpg)

## 看比例与轮廓

**定稿范围**　175 核心基地、108 通用母厂、107 矿机、109 电厂沿用本轮送审造型。与 106、111 的同屏比例作为后续建筑的参照。建筑建模累计验收 4 / 32。175 的玩法接入及建筑动作另行跟踪。 [定稿校验清单](approved.sha256)记录六件总装、四栋建筑和两辆参照车的 Blender 文件，以及六份 FBX 和对应的 AO 贴图。清单路径相对于仓库根目录或源工程包解压根目录。

[三维看模](../../../../Builds/AtlasM1a/Gallery/Atlas-M1a-3D.html)约 6 MB，单个 HTML 文件可离线转动、缩放和切换细节档。选择 [175](../../../../Builds/AtlasM1a/Gallery/Atlas-M1a-3D.html#175) 后可放入 106。选择 [108](../../../../Builds/AtlasM1a/Gallery/Atlas-M1a-3D.html#108) 后可拆下滚轮组、放入参照车，再拖动吊具。页面直接使用六份 FBX 的网格与原总装比例。浏览器使用独立光照，仅供检查造型和装配。实机画面见下文。

上图使用 Blender Cycles，按 02B 的设计占地布置。106 和 111 沿用[第 0 批验收版](../batch0/README.md)。四角升力舱与高位桥楼标出核心，贯通装配道标出母厂。两个一格建筑以矿机的低位四脚和电厂的高位双塔区分。

[俯视占地](plan.jpg) · [同尺度横排](line.jpg) · [侧看高度](profile.jpg) · [Windows 总装](urp-site.jpg) · [55° 近景](urp-site55.jpg) · [65° 战术](urp-site65.jpg) · [分席配色](urp-seats.jpg) · [公共色](urp-neutral.jpg)

| 175 核心基地 · 5 × 5 格 | 108 通用母厂 · 3 × 3 格 |
| --- | --- |
| [![核心基地](175.jpg)](175.jpg) | [![通用母厂](108.jpg)](108.jpg) |
| 四角升力舱围住高位桥楼。屋顶保留一整块标识面，双门向两侧收起。 | 两侧长导轨夹着贯通装配道，横梁、行车和吊具独立。滚轮组表示陆军模块。 |
| [六视图与环绕](../../../../Builds/AtlasM1a/Gallery/index.html#model/175/hero) · [近远对照](../../../../Builds/AtlasM1a/Gallery/index.html#urp/175/split) · [单体源文件](../../../../ArtSource/Atlas/CoreBase/CoreBase.blend) | [六视图与环绕](../../../../Builds/AtlasM1a/Gallery/index.html#model/108/hero) · [近远对照](../../../../Builds/AtlasM1a/Gallery/index.html#urp/108/split) · [单体源文件](../../../../ArtSource/Atlas/UniversalFactory/UniversalFactory.blend) |

| 107 矿机 · 1 × 1 格 | 109 电厂 · 1 × 1 格 |
| --- | --- |
| [![矿机](107.jpg)](107.jpg) | [![电厂](109.jpg)](109.jpg) |
| 四条低矮斜撑围住圆井，俯视呈 X 形。席位色从井边沿支脚向下延伸。 | 后置双塔抬高轮廓，风扇反向转动。前斜面的闪电表示用途，双侧条带与塔颈色环表示归属。 |
| [六视图与环绕](../../../../Builds/AtlasM1a/Gallery/index.html#model/107/hero) · [近远对照](../../../../Builds/AtlasM1a/Gallery/index.html#urp/107/split) · [单体源文件](../../../../ArtSource/Atlas/MassExtractor/MassExtractor.blend) | [六视图与环绕](../../../../Builds/AtlasM1a/Gallery/index.html#model/109/hero) · [近远对照](../../../../Builds/AtlasM1a/Gallery/index.html#urp/109/split) · [单体源文件](../../../../ArtSource/Atlas/Generator/Generator.blend) |

[![Windows 原生四款同步环绕静帧](orbit.jpg)](../../../../Builds/AtlasM1a/Gallery/four.mp4)

四款独立环绕各 8 秒，1920 × 1080、30 fps。上图链接到 3840 × 2160 的同步版。也可看 [32 秒顺序版](../../../../Builds/AtlasM1a/Atlas-M1a.mp4)和[帧数及画面边距](orbits.txt)。单体环绕的镜头按各自外形取景，同尺度比较用总装图。

![Windows 实机八席与公共色。各行依次为核心、母厂、矿机和电厂。](seats.jpg)

[配色总览](seats.jpg)的列顺序为 A1～A4、B1～B4 和公共色。横向看同一栋建筑的色带，纵向对照同一席位在四种顶部结构上的分布。颜色由[项目色板](../../../../Assets/RtsDemo/Core/Palette.cs)提供。

## 设计占地与净空

总装一格边长 4/3 个世界单位。核心、母厂、两种一格建筑的半宽分别为 10/3、2、2/3，参照车半径沿用 0.6。Windows 摆拍固定近档观察轮廓和装配关系。实战由镜头投影选择细节档。

| [106 与核心双门](urp-dispatch.jpg) | [111 与母厂吊具](urp-delivery.jpg) |
| --- | --- |
| ![106 收臂，核心双门打开](urp-dispatch.jpg) | ![111 位于母厂吊具下方](urp-delivery.jpg) |

[车道俯视](../../../../Builds/AtlasM1a/Gallery/index.html#site/lane/delivery-top) · [106 施工姿态与矿机](urp-work.jpg) · [两座一格建筑](../../../../Builds/AtlasM1a/Gallery/index.html#site/lane/utilities)

[净空脚本](../../../../ArtSource/Atlas/M1a/clearance.py)将车辆近档的最大宽高作为保守包围盒，沿直行通道与三档建筑 FBX 三角面逐一裁切。下表采用三档中的最小余量，单位均为世界单位。

| 建筑与车辆 | 状态 | 单侧余量 | 顶部余量 |
| --- | --- | ---: | ---: |
| 175 与 106 | 双门全开，工程兵收臂 | 0.2066 | 0.1355 |
| 108 与 106 | 吊具静止 / 降至最低 | 0.2219 | 0.1981 / 0.0521 |
| 108 与 111 | 吊具静止 / 降至最低 | 0.1415 | 0.2581 / 0.1121 |

闭门对照在三档都能检出阻挡。母厂吊具最低时，106 的顶部余量最小。后续修改工程兵臂架、吊具行程或车道坡度时优先复测这一项。这里只验证平地直行的几何关系。转向、坡面、寻路和交付点预留要在对应玩法接入后另验。

## 普通对局

Windows URP，Twin Straits，种子 42，Atlas 对 Atlas，默认 1v1 开局。标准 AI 决定建造与生产，取景脚本控制镜头和暂停。本次记录至 Tick 1560。详见[逐镜记录、实体位置与订单](match.txt)中的 `STATE` 段。

**当前 C0 的开局单位仍是 101 指挥官。** 175 仅在独立预览中出现。107、108、109 已使用新外观，模拟半径和半高仍为 0.6。实战里母厂的模型会比设计总装中小，评审占地比例请看本页首图。

| 事件 | 55° 近景 | 65° 战术 | 74° 全图 | 当时发生的事 |
| --- | --- | --- | --- | --- |
| 开局 · 0 | [近景](urp-opening-near.jpg) | [战术](urp-opening-tactical.jpg) | [全图](urp-opening-map.jpg) | 两方各有一名 101。Tick 90、180、270 依次记录 [107](urp-ai-107-detail.jpg)、[109](urp-ai-109-detail.jpg)、[106](../../../../Builds/AtlasM1a/Gallery/index.html#match/ai-106/detail) |
| 施工 · 302 | [近景](urp-construction-near.jpg) | [战术](urp-construction-tactical.jpg) | [全图](urp-construction-map.jpg) | 订单 7 的母厂进度为 35.56%，106 同时在建另一座 109。完工时才显示建筑。[Tick 360 的母厂](urp-ai-108-detail.jpg)尚未装生产模块 |
| 生产 · 482 | [近景](urp-production-near.jpg) | [战术](urp-production-tactical.jpg) | [全图](urp-production-map.jpg) | 108 已装陆军滚轮组，订单 13 的 111 进度为 35.56%。[面板](urp-production-hud.jpg) · [母厂特写](urp-production-detail.jpg) |
| 交付 · 540 | [近景](urp-ai-111-near.jpg) | [战术](urp-ai-111-tactical.jpg) | [全图](urp-ai-111-map.jpg) | 双方各有一辆 111。A1 母厂中心在 (18, 50)，111 在 (18, 54) 生成，距厂中心 4 个世界单位。[交付位置](urp-ai-exit.jpg) · [对方母厂](urp-ai-bravo.jpg) |
| 扩张 · 1560 | [近景](urp-expansion-near.jpg) | [战术](urp-expansion-tactical.jpg) | [全图](urp-expansion-map.jpg) | A1 侧可见两座矿机、四座电厂和母厂。可对照[平地与高台](urp-ai-network.jpg)和[高台接地](urp-ai-plateau.jpg) |

![Tick 540 的实际开局基地，保留 101 指挥官和已建成的三种建筑](urp-ai-base.jpg)

108 的陆军滚轮组跟随当前生产信息权限。己方和全知视角可见已安装的陆军模块，切到敌方即隐藏。海、空模块继续使用现有图层。107、109 循环动作仅表示机械运转。当前没有施工中建筑、车辆连续穿门或吊具跟随生产进度的实战动作。

## 交付与验证

| ID | Unity 近 / 中 / 远三角面 | 刚性分组 | 挂点 | 注册 |
| --- | ---: | ---: | ---: | --- |
| 175 | 12,042 / 4,446 / 823 | 10 | 6 | `UnitArtStudies` |
| 108 | 7,237 / 1,921 / 298 | 6 | 4 | `UnitAppearances` |
| 107 | 4,794 / 1,598 / 300 | 4 | 2 | `UnitAppearances` |
| 109 | 4,863 / 1,851 / 339 | 4 | 3 | `UnitAppearances` |

- 四款共 24 个分组、72 份网格、15 个挂点。各有一张 2048² AO，沿用项目色板。已核对八席与公共色、三档接地、枢轴、开合姿态和可读网格。Blender 5.3.1 重新打开解压后的总装，六个相对引用和四份建筑源文件均可读。
- 本轮定向回归 [EditMode 131 / 131](../../../../Builds/AtlasM1a/Checks/edit3.xml)、[PlayMode 51 / 51](../../../../Builds/AtlasM1a/Checks/play.xml) 通过。见[编辑器检查](../../../../Assets/RtsDemo/Tests/EditMode/AtlasStructureArtTests.cs)和[运行时检查](../../../../Assets/RtsDemo/Tests/PlayMode/AtlasStructurePlayModeTests.cs)。核对选取、跟随、暂停、三档切换、全图恢复及模块显隐。保留其他外观，仅切换三款建筑，普通开局前 640 Tick 的模拟摘要逐步一致。
- Unity 6000.7.0f1，Windows Direct3D 12，RTX 5070 Laptop。取景包与[正常包](../../../../Builds/AtlasM1a/Windows/RTS_Demo.exe)的 `RtsDemo.Presentation.dll` SHA-256 同为 `8C21513EC632AF55FDB7838B1CCDF1543043AE94906F1D63593F7818B1E4A56E`。正常包不含取景脚本，启动后关闭退出码为 0。两包启动日志都有 D3D12 查询信息队列接口失败的提示 `0x80004002`，本轮未观察到画面缺失或进程异常。
- [本机离线评审包](../../../../Builds/AtlasM1a/Atlas-M1a-Gallery.zip)解压后打开 `index.html`。按方向键切换，`F` 放大，`Esc` 返回。复验了 148 个不同的主画面和视频、近远滑杆、链接与窄屏布局。[Blender 源工程包](../../../../Builds/AtlasM1a/Atlas-M1a-Blender.zip)解压后打开 `ArtSource/Atlas/AtlasM1a.blend`。`Builds` 为本机目录，本页保留 JPG 与原始取景记录。

**离线复验**　评审包与源工程包分别解压至空目录。用源工程包内的 [webmodel.py](../../../../ArtSource/Atlas/M1a/webmodel.py) 独立重建三维预览，文件与评审包内的版本逐字节一致。Chrome 下检查总装、四款单体、三档面数、九种配色、六个机位、三组车辆对位、旋转缩放和停用 WebGL 之后的静帧。窗口宽度覆盖 320～1920 像素。移动端使用浏览器窄窗口模拟。

**后续**　M1b 建议先以已定稿的 109 为参照做 170 T2 电厂，再做 171～174，另核对专精、各类挂件与水上基础。A1 补施工、制造、交付与转移联动，A2 补独立残骸。M0 真人盲评、整局一致性、性能与多地图完赛另行验证。
