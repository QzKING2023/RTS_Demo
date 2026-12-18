# Atlas M1d · 战略设施

**2026-12-16 · 设计者已验收 160～167 四系八款建模及同屏比例，按送审版本定稿。Atlas 建筑累计建模验收 32 / 32。** 本批保留独立陆地美术预览。

[离线三维页](../../../../Builds/AtlasM1d/Gallery/Atlas-M1d-3D.html) · [本机图集](../../../../Builds/AtlasM1d/Gallery/index.html) · [基地同屏](base.jpg) · [俯视格位](site-plan.jpg) · [战术距离](tactical.jpg) · [运行与停机](states.jpg) · [工作间](../../../../ArtSource/Atlas/M1d/README.md) · [定稿清单](approved.sha256)

![同一比例下的八座建筑，前排 T2，后排 T3](site.jpg)

## 看形状和比例

- [长程火炮](arc.jpg)的低斜肩与双层高肩共用中轴线。160 和 147 都占 3 × 3 格，可在[同尺度侧斜图](scale.jpg)中比较轮廓。161 占 5 × 5 格，与 175 核心在[基地总装](base.jpg)同排。
- [双井](vault.jpg)保持低矮。162 用八角盖和双箭纹，163 用圆盖和三瓣纹。[展开](urp-vault-active.jpg)与[合拢](urp-vault-off.jpg)共用镜头。井内不表现库存。
- [导弹防御](sentinel.jpg)用两块外张侧板与三面高架区分两阶。停机时中央灯柱收下，外侧席位色不变。
- [护盾发生器](halo.jpg)采用倾斜的空心环和前盾徽。将 167 与 [156 雷达、171 电厂](power.jpg)同屏，可比较中空环、横盘和实体圆顶。

[四系总装](../../../../ArtSource/Atlas/AtlasM1d.blend)链接八款单体，占地合计 94 格。[基地总装](../../../../ArtSource/Atlas/AtlasM1dBase.blend)用 160、161、162、164、167 与 175、108、171、147、106、111 作对照。九座建筑共占 108 格，[母厂前方两排](base-plan.jpg)没有建筑。两图都按每格 4/3 世界单位摆放，单体照分别取景。

## 单体与导出

| 单体图 | 定稿版 | 占地 | 三角面 LOD 0 / 1 / 2 | 分件 / 挂点 | 资产 |
| --- | --- | --- | ---: | ---: | --- |
| [160 长程火炮 T2](160.jpg) | v02 | 3 × 3 | 4470 / 2181 / 924 | 5 / 3 | [源文件](../../../../ArtSource/Atlas/LongRangeT2/LongRangeT2.blend) · [FBX](../../../../Assets/RtsDemo/Presentation/LongRangeT2/LongRangeT2.fbx) · [Prefab](../../../../Assets/RtsDemo/Presentation/LongRangeT2/Resources/UnitArtStudies/160.prefab) |
| [161 长程火炮 T3](161.jpg) | v02 | 5 × 5 | 6515 / 3065 / 1322 | 5 / 3 | [源文件](../../../../ArtSource/Atlas/LongRangeT3/LongRangeT3.blend) · [FBX](../../../../Assets/RtsDemo/Presentation/LongRangeT3/LongRangeT3.fbx) · [Prefab](../../../../Assets/RtsDemo/Presentation/LongRangeT3/Resources/UnitArtStudies/161.prefab) |
| [162 导弹井 T2](162.jpg) | v01 | 3 × 3 | 2437 / 1150 / 730 | 5 / 5 | [源文件](../../../../ArtSource/Atlas/MissileSilo/MissileSilo.blend) · [FBX](../../../../Assets/RtsDemo/Presentation/MissileSilo/MissileSilo.fbx) · [Prefab](../../../../Assets/RtsDemo/Presentation/MissileSilo/Resources/UnitArtStudies/162.prefab) |
| [163 核弹井 T3](163.jpg) | v01 | 5 × 5 | 3554 / 1699 / 1047 | 5 / 5 | [源文件](../../../../ArtSource/Atlas/StrategicSilo/StrategicSilo.blend) · [FBX](../../../../Assets/RtsDemo/Presentation/StrategicSilo/StrategicSilo.fbx) · [Prefab](../../../../Assets/RtsDemo/Presentation/StrategicSilo/Resources/UnitArtStudies/163.prefab) |
| [164 导弹防御 T2](164.jpg) | v02 | 2 × 2 | 2843 / 1540 / 868 | 4 / 3 | [源文件](../../../../ArtSource/Atlas/MissileDefenseT2/MissileDefenseT2.blend) · [FBX](../../../../Assets/RtsDemo/Presentation/MissileDefenseT2/MissileDefenseT2.fbx) · [Prefab](../../../../Assets/RtsDemo/Presentation/MissileDefenseT2/Resources/UnitArtStudies/164.prefab) |
| [165 导弹防御 T3](165.jpg) | v02 | 3 × 3 | 4307 / 2072 / 1078 | 4 / 3 | [源文件](../../../../ArtSource/Atlas/MissileDefenseT3/MissileDefenseT3.blend) · [FBX](../../../../Assets/RtsDemo/Presentation/MissileDefenseT3/MissileDefenseT3.fbx) · [Prefab](../../../../Assets/RtsDemo/Presentation/MissileDefenseT3/Resources/UnitArtStudies/165.prefab) |
| [166 护盾发生器 T2](166.jpg) | v01 | 2 × 2 | 3733 / 2155 / 1230 | 4 / 3 | [源文件](../../../../ArtSource/Atlas/ShieldGeneratorT2/ShieldGeneratorT2.blend) · [FBX](../../../../Assets/RtsDemo/Presentation/ShieldGeneratorT2/ShieldGeneratorT2.fbx) · [Prefab](../../../../Assets/RtsDemo/Presentation/ShieldGeneratorT2/Resources/UnitArtStudies/166.prefab) |
| [167 护盾发生器 T3](167.jpg) | v02 | 3 × 3 | 5353 / 2645 / 1570 | 4 / 3 | [源文件](../../../../ArtSource/Atlas/ShieldGeneratorT3/ShieldGeneratorT3.blend) · [FBX](../../../../Assets/RtsDemo/Presentation/ShieldGeneratorT3/ShieldGeneratorT3.fbx) · [Prefab](../../../../Assets/RtsDemo/Presentation/ShieldGeneratorT3/Resources/UnitArtStudies/167.prefab) |

本轮修订调整了 160 的转台间隙、161 的后侧板、164 与 165 的中柱座和 167 的环带净空。162、163、166 保留首版。共 36 个分件、28 个挂点，每款独立烘焙 2048² AO。同目录包含材质、AO 和 Rig 数据。[定稿清单](approved.sha256)与[送审清单](review.sha256)逐字节一致，覆盖 8 份单体、2 份总装及 24 份导出。

## Windows URP 实机预览

[宽屏取景记录](native.txt) · [4∶3 补图记录](native-43.txt) · [原始 PNG](../../../../Builds/AtlasM1d/Gallery/urp/)

| 系列 | 55° 近景 | 65° 战术 | B1 同机位 | 公共色 |
| --- | --- | --- | --- | --- |
| 160、161 | [16∶9 原始](urp-arc-near-raw.jpg) · [4∶3 全貌](urp-arc-near-43.jpg) · [侧转](urp-arc-profile-43.jpg) | [远档](urp-arc-tactical.jpg) | [运行](urp-arc-active.jpg) · [停机](urp-arc-off.jpg) | [中档](urp-arc-mid.jpg) |
| 162、163 | [16∶9](urp-vault-near.jpg) | [远档](urp-vault-tactical.jpg) | [运行](urp-vault-active.jpg) · [停机](urp-vault-off.jpg) | [中档](urp-vault-mid.jpg) |
| 164、165 | [16∶9](urp-sentinel-near.jpg) | [远档](urp-sentinel-tactical.jpg) | [运行](urp-sentinel-active.jpg) · [停机](urp-sentinel-off.jpg) | [中档](urp-sentinel-mid.jpg) |
| 166、167 | [16∶9](urp-halo-near.jpg) | [远档](urp-halo-tactical.jpg) | [运行](urp-halo-active.jpg) · [停机](urp-halo-off.jpg) | [中档](urp-halo-mid.jpg) |

**161 的近景限制**　16∶9 默认 55° 居中时，[单体](urp-161-near-raw.jpg)和[双体](urp-arc-near-raw.jpg)的最小投影留边均为 −7.5%，上下两端被裁。上部侧转 90° 时为 −22.08%。保留[同角度拉远](urp-161-near-fit.jpg)和[原生 4∶3 正面](urp-161-near-43.jpg)、[侧转](urp-161-profile-43.jpg)。没有缩小资产或改动观战相机。

同一版 Windows 取景程序使用 D3D12，场景暂停在 Tick 0。图集保留 34 张 2560 × 1440 原图及 4 张 1920 × 1440 补图。A1 近景和战术距离使用原生镜头预设，分别由脚本指定 LOD 0 和 LOD 2。带 `fit` 的图和 B1、公共色细节图由取景程序单独构图。WebGL 与 Blender 用于比较结构，场内颜色以 Windows 原图为准。

## 验收与检查范围

- [回读与净空](clearance.txt)通过。两份总装的相对链接和八款三档 FBX、UV、法线、底面、枢轴、挂点、AO 都已检查。旋转每 5°、直线或俯仰行程取 21 个位置。固定接头按设计贴合。结果限于采样姿态。
- [实机绑定](../../../../Assets/RtsDemo/Editor/AtlasStrategicGenerator.cs)逐档核对三角面和底面。[美术 EditMode](../../../../Builds/AtlasM1d/Checks/art.xml) 53 / 53 通过，其中 [M1d 专项](../../../../Assets/RtsDemo/Tests/EditMode/AtlasStrategicArtTests.cs) 10 项。Chrome 离线检查 8 个点选、23 个视图 × 3 档、旋转、停机、姿态与剪影。图集 20 个条目、56 张图逐张载入，三维跳转目标均存在。M1a～M1c 的 123 份定稿文件校验一致。
- **设计者意见**　2026-12-16 确认“我认为这些建模很不错，通过审核。”八款和同屏比例按上表版本定稿。保留 161 的原始取景限制与补图，不改模型尺寸。
- **接入范围**　按 [Q429](../../../gameplay/atlas/strategic.md) 和 [Q435](../../../gameplay/atlas/handoff.md#编号与价格复核)保留八个独立 ID。玩法未实装，实战外观未接入，AI 未使用，正式观战与真人辨识待验证。C0 仍由 101 开局。按[快速送审约定](../../../agents/blender.md#快速送审)，本批未跑普通对局、全量集成或性能测试。

## 定稿交付

[完整评审包](../../../../Builds/AtlasM1d/Atlas-M1d-Review.zip) · [Blender 源包](../../../../Builds/AtlasM1d/Atlas-M1d-Blender.zip) · [Unity 增量包](../../../../Builds/AtlasM1d/Atlas-M1d-Unity.zip) · [本机包与页面校验](../../../../Builds/AtlasM1d/review.sha256)

评审包解压后打开 `Gallery/index.html`，三维页可单独打开。Blender 源包保留相对链接及前序定稿参照件。Unity 增量需使用同一项目基线和原有 T1、M1a～M1c 资产。上述 `Builds` 链接指向本机生成物。

三个包已解压到项目外逐文件比对。源包内四批定稿 157 份核对通过。两份总装和八款三档回读结果与送审时一致，重建的三维 HTML 与原页逐字节相同。解压后的图集与三维交互均通过离线复查。Unity 增量中的 70 个 GUID 与同基线工程吻合。Prefab 和材质引用的 27 个 GUID 均可解析，其中共享着色器和调色板由原工程提供。

**后续**　保留四批建筑定稿。[移动单位第 1 批](../../../atlas-modeling.md#批次与目标日期)从 102 开始。A1 跟踪动作与玩法联动，A2 跟踪受击、摧毁和残骸。
