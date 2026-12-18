# Atlas 第 0 批 · T1 陆军五车对照

**2026-12-15 · 第 0 批五款建模及五车同屏已通过设计者验收。** 本批包括 [111 Linebacker](../111/README.md)、113 Surveyor、123 Lobber、124 Skipper 和 106 Engineer。123、124 以[比例修订](#比例修订)右列为验收版。111 沿用单款验收时的模型。[批次交接](../../../atlas-modeling.md) · [制作与复现](../../../../ArtSource/Atlas/T1/README.md) · [陆军设计](../../../gameplay/atlas/land.md)

[打开离线图鉴](../../../../Builds/AtlasT1/Gallery/index.html) · [四款同步环绕，4K / 8 秒](../../../../Builds/AtlasT1/Gallery/four.mp4) · [逐款环绕，1080p / 32 秒](../../../../Builds/AtlasT1/Atlas-T1.mp4) · [便携图鉴 ZIP](../../../../Builds/AtlasT1/Atlas-T1-Gallery.zip) · [Blender 源工程 ZIP](../../../../Builds/AtlasT1/Atlas-T1-Blender.zip)

图鉴默认显示编队。选「本次修订」可在新旧静帧与同步环绕间切换。选「单车细看 → 四车同看」可同时切换正面、侧面、俯视、斜视、换姿、Unity 三档网格与环绕。点一格回到单车，换车时保留角度。选「对局现场」分别查看普通出兵与受控布阵。下方 JPG 缩略图随仓库保留，高清 PNG、视频、可执行包和测试日志在本机 `Builds/` 与 `Logs/`，这两个目录由 Git 忽略。

## 比例修订

[图鉴直达](../../../../Builds/AtlasT1/Gallery/index.html#group/0/11) · [3300 × 2784 同尺度原图](../../../../Builds/AtlasT1/Gallery/plates/proportions.png) · [Windows URP 同步环绕，4K / 8 秒](../../../../Builds/AtlasT1/Gallery/proportions.mp4)

**左列为修订前，右列为验收版。** 123 的原版在侧面显得短而粗，大块浅色圆筒也把视觉重心带到前端。新版用深色细长斜线把重心拉回支架，略降展示仰角，保留一圈窄的席位色。124 收细并延长双管，保持间距，让车顶中央和两条平行线分开。两款保留底盘、外侧支架与配色，111、113、106 沿用原模型。

![123 和 124 的 Blender 同尺度侧前方新旧对照](plates-proportions.jpg)

上图由 [Blender 对照场景](../../../../ArtSource/Atlas/T1/compare.py) 同时链接新旧源工程渲染。下图截自独立包环绕的第 6.6 秒。两版按同一车型共用取景轨迹与姿态，方便比较正面、车尾和俯角下的比例。

![Windows URP 环绕同一帧，左列原版，右列新版](urp-proportions.jpg)

## 原比例编队

[总装工程](../../../../ArtSource/Atlas/AtlasT1.blend) 在同一光照和正交机位下引用五个原始集合。前排从左到右为 113、111、106，后排为 123、124。车肩的两道席位色、冷灰切角、深色下层与斜切厂标来自同一套 Atlas 造型。单车棚拍会为取景调整镜头，比例以总装为准。

![五款同屏的 Cycles 合照](plates-squad.jpg)

横排、俯视和侧视从左到右均为 113、123、111、124、106。

![原比例横排](plates-row.jpg)
![俯视轮廓](plates-plan.jpg)
![侧面高度](plates-profile.jpg)

## 四款新车

| 113 Surveyor · 侦察车 | 123 Lobber · 轻型机动火炮 |
| --- | --- |
| ![113 前侧斜视](113.jpg) | ![123 前侧斜视](123.jpg) |
| 窄车身和四个外露车轮把升高的光学头托出车肩。调整了轮胎间隙、前标与侧面编号，露出侧舱下的亮色细条。 | 短履带和后置支架形成高轮廓。修订后正面能看清车体中线，侧面可见连续的深色长斜线。 |
| **124 Skipper · 轻型防空车** | **106 Engineer · 一阶工程兵** |
| ![124 前侧斜视](124.jpg) | ![106 前侧斜视](106.jpg) |
| 六轮和左右成对的上装拉开与 111 的差别。收细双管后，俯视仍能看到顶部留白与成对的席位色细环。 | 驾驶舱偏置，机械臂沿另一侧折叠。调整收拢姿态下的饰边、条纹与编号，保留与前肩错开的双爪。 |

| 可编辑源工程 | LOD 0 三角面 | LOD 1 | LOD 2 | 每档刚性分件 | 近景源件的倒角修改器 | Unity 目录 |
| --- | ---: | ---: | ---: | ---: | ---: | --- |
| [113 Surveyor](../../../../ArtSource/Atlas/Surveyor/Surveyor.blend) | 5,063 | 1,449 | 296 | 6 | 47 | [默认外观](../../../../Assets/RtsDemo/Presentation/Surveyor/Resources/UnitAppearances/113.prefab) |
| [123 Lobber](../../../../ArtSource/Atlas/Lobber/Lobber.blend) | 5,803 | 1,663 | 304 | 4 | 56 | [美术预览](../../../../Assets/RtsDemo/Presentation/Lobber/Resources/UnitArtStudies/123.prefab) |
| [124 Skipper](../../../../ArtSource/Atlas/Skipper/Skipper.blend) | 5,565 | 1,772 | 398 | 8 | 57 | [美术预览](../../../../Assets/RtsDemo/Presentation/Skipper/Resources/UnitArtStudies/124.prefab) |
| [106 Engineer](../../../../ArtSource/Atlas/Engineer/Engineer.blend) | 5,614 | 1,574 | 366 | 7 | 68 | [默认外观](../../../../Assets/RtsDemo/Presentation/Engineer/Resources/UnitAppearances/106.prefab) |
| [111 Linebacker](../../../../ArtSource/Atlas/Linebacker/Linebacker.blend) | 5,760 | 1,632 | 304 | 4 | 见首件 | [已验收参照](../../../../Assets/RtsDemo/Presentation/Linebacker/Resources/UnitAppearances/111.prefab) |

四款分别保留 2400 × 1800 的六张 Cycles 棚拍，另有四幅总装图和一幅新旧比例对照图。分件每档共 25 个，三档合计 75 个网格。FBX 在 Blender 回读检查两套 UV、法线、非零面积、原点、尺寸和三角面数，Unity 复核单子网格、可读性、分件原点和局部 Y = −1 接地。每款独立烘焙 2048² AO，复用 111 的色板与着色器。

## Windows URP · 三种取景

### 五车美术预览

相机与地形使用独立包，五款由[取景脚本](../../../../ArtSource/Atlas/T1/AtlasT1Review.cs)实例化真实 Prefab，按统一比例 0.6 摆放。近景和战术预设比较缩小后的辨识度，单车 LOD 0、1、2 是同机位强制换网格。123 和 124 在 C0 中没有单位定义，继续用独立预览目录，保留旧编号与生产表。106 的展开动作仅用于展示，正式对局沿用陆上单位。

| 同色编队 | 五种席位色 |
| --- | --- |
| ![同色五车](urp-squad.jpg) | ![不同席位五车](urp-seats.jpg) |

### 游戏实体 · 受控部署

在静态场景中给 A1 与 B1 各增加一组 113、111、106，以真实目录创建实体后布置到平地。图中每排从左到右依次为 113、111、106。2560 × 1440 下两种预设的这六个实体均自动选择 LOD 0，进一步拉远的网格切换另由 PlayMode 测试检查。

![当前目录中的侦察车、轻坦和工程兵，两种席位](urp-route-close.jpg)

| 55° 近景 | 65° 战术 |
| --- | --- |
| ![真实近景预设](urp-route55.jpg) | ![真实战术预设](urp-route65.jpg) |

### 游戏实体 · 普通 AI 对局

Twin Straits，种子 42，Atlas 镜像 1v1，默认初始阵容，无额外开局单位与移位。采集程序间隔检查存活单位，以下为观察到的时刻。暂停后切换游戏近景、战术与特写相机，保留实体的实际位置。111 的普通出兵见[首件证据](../111/README.md)。

| 106 · Tick 276，存活 2 辆，镜头跟踪 S1 / SimId 7 | 113 · Tick 452，存活 2 辆，镜头跟踪 S1 / SimId 11 |
| --- | --- |
| ![106 普通出场](urp-ai-106-hud.jpg) | ![113 普通出场](urp-ai-113-hud.jpg) |

## 复核记录与边界

- 本机基线为 `codex/87-integration` 的 `14d765b` 加现有工作区改动。Blender 5.3.1 单车用 Cycles OptiX，五车大图用 CPU 分块渲染。Unity 6000.7.0f1 URP，Windows x64，Direct3D 12，RTX 5070 Laptop GPU。111 的原始场景、FBX、Prefab 及 `DefaultUnitCatalog.asset` 的 SHA-256 与本轮开始前一致。
- [EditMode 86 / 86](../../../../Builds/AtlasT1/Checks/proportionEdit.xml) 与 [PlayMode 45 / 45](../../../../Builds/AtlasT1/Checks/proportionPlay.xml) 均无跳过。本轮为相关套件，新增两项验证 123 和 124 的特效标记在各档网格中均与轮廓末端吻合。其余覆盖资源隔离、接地与姿态、预览换色、运动、拾取、跟随、暂停、识别、全图恢复和原有回归。1280 × 720 的真实相机拉远再拉近，逐分件验证 113、106 三档网格和图标互斥。双车受控路线启用与关闭新外观各执行 48 步，`TickDigest` 无差异。
- [取景记录](../../../../Logs/AtlasT1/Native9/record.txt)与[环绕记录](../../../../Logs/AtlasT1/Motion9/record.txt)来自同一取景包 `8a4ea9c9b56842729717e5d6fe280c19`。新外形在初版镜头转到车尾时出现裁边。修订后重拍两版，逐帧计算画面留白。新版 123 的 240 帧最小余量为 10.09%，124 为 10.21%。[原版重拍](../../../../Logs/AtlasT1/Proportion/PreviousMotion/record.txt)在独立工程副本中使用初版 FBX、AO、Prefab 和修订后的同一份取景脚本。图鉴中标有 Windows 的画面均来自独立包，普通对局 HUD 在离屏纹理上合成。
- [普通 Windows 包](../../../../Builds/AtlasT1/Windows/RTS_Demo.exe)已移除取景脚本。普通包和取景包的 `RtsDemo.Presentation.dll` 哈希一致。普通包经后台启动与正常关闭复检，退出码 0，见[日志](../../../../Logs/AtlasT1/Smoke/ProportionFinal.log)。
- [环绕帧校验](../../../../Logs/AtlasT1/Proportion/sha256.csv)确认 106、111、113 的原始帧与修订前一致。123 和 124 的新旧环绕各取画面左右 160 像素宽的背景，240 帧的[校验值](../../../../Logs/AtlasT1/Proportion/backgrounds.csv)分别一致。已保留取景记录和编码后的 MP4，清理了临时 RGB 帧。
- 两个 ZIP 均已验证 CRC、文件内容并独立解压。[Blender 复核](../../../../Logs/AtlasT1/Proportion/portable-blender.log)通过五个相对路径引用和四款分件检查。[浏览器复核](../../../../Logs/AtlasT1/Proportion/portable-page.log)逐项访问 75 张原图、5 段单车环绕与新旧同步环绕，并单独检查四车同步播放。图鉴七段视频与 32 秒串联均通过[完整解码检查](../../../../Logs/AtlasT1/Proportion/video.log)。
- 设计者已确认本批五款建模与同屏风格通过。M0 [真人盲评](../../comparison/README.md)、独立残骸、履带滚动、正式施工与两栖表现、123 / 124 玩法与 AI、整局一致性、性能和多地图完赛仍单列。建议下一组为 M1a，从 175 开始，接续 108、107、109。
