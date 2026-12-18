# 111 Linebacker · 第 0 批首件

**2026-12-15 · 111 Linebacker 单款建模已通过设计者验收。** 基于本地 `codex/87-integration` 的 `14d765b` 与工作区改动。Blender 5.3.1、Cycles OptiX、Unity 6000.7.0f1 URP、Windows x64、D3D12。下方 JPG 为缩略图。本机[评审页](../../../../Builds/Atlas111/Gallery/index.html)可逐张查看原图、对比细节档位和播放[独立包环绕](../../../../Builds/Atlas111/Gallery/Linebacker.mp4)。所有本机路径均相对仓库根目录，`Builds/` 与 `Logs/` 由 Git 忽略。

## 造型和实机

[陆军设计](../../../gameplay/atlas/land.md)将 111 定为短车身、单管的 T1 轻型坦克。旧 B3 双管试样保留在 Git 历史。重做后前肩是高亮冷灰板，后肩是深色格栅，车首用斜切厂标指示朝向。大面积枪灰和冷白负责分层，肩甲上宽窄两条席位色延伸到侧裙。后续 113 用窄轮式底盘和升高的光学头，与这辆低矮宽履带车拉开差异。

| Blender 源模 · 棚拍 | Unity Windows · 26° 单车 |
| --- | --- |
| ![Cycles 斜视](hero.jpg) | ![Windows 环绕首帧](solo.jpg) |

| 受控编队 · 八席同屏 | 普通 1v1 · AI 首批出兵 |
| --- | --- |
| ![55° 编队](near55.jpg) | ![第 540 Tick 观战](ordinary-hud.jpg) |

**设计者确认**　“我认为当前的建模完全达到我的标准。”

**后续制作参照**　保留当前版本作为 Atlas 建模质量参照。对比时看 55° 下前肩与后舱的明暗分区、65° 下双肩的席位色。T1 保留紧凑的机械轮廓，给 T2 更宽的车体和更厚的层次留出空间。

## 美术迭代

1. 查看旧版生成器、运行时 Prefab 与历史侧面帧。首轮 Blender 正面、侧面、俯视和前后斜视发现亮面压低青色对比，车首徽记被盖住，灯座与外壳穿插。首轮图在 `Logs/Atlas111/rev1/`。
2. 加深双条纹的边和间隔，修正前板、灯座、侧面标记和后舱细节。复查另一侧和橙色上装转动 66° 的姿态。[正面](../../../../Builds/Atlas111/Gallery/front.png) · [侧面](../../../../Builds/Atlas111/Gallery/side.png) · [俯视](../../../../Builds/Atlas111/Gallery/plan.png) · [后侧](../../../../Builds/Atlas111/Gallery/rear.png) · [转向](../../../../Builds/Atlas111/Gallery/turn.png)。源工程保留 67 个可编辑倒角，重开无缺失外部路径。
3. 近景导出保留主要切面，细小紧固件的外露面与涂装合批，略去被遮挡的表面。Cycles 烘焙 2048² 接缝阴影。首次 Unity 取证时原有 Atlas 窄阴影被底盘遮住，改为带渐隐边缘的履带轮廓。使用现有地面法线、观察权限和阴影实体，预览同步采用同一轮廓。只对 LinebackerAppearance 生效。
4. Blender 回读 FBX 的 12 个网格，核对三角面、法线、两套 UV 与轴向。Unity 复核接地、前向和挂点。初次导入关闭了 Read/Write，导致点击时 SpectatorPicking 无法访问顶点。修正后重新生成，加入三档可读性、单材质与挂点测试，重跑受影响用例。

## 交付与验证

| 项目 | 结果与范围 |
| --- | --- |
| 资产 | [源工程](../../../../ArtSource/Atlas/Linebacker/Linebacker.blend)、[制作与复现](../../../../ArtSource/Atlas/Linebacker/README.md)、[FBX、AO、材质与 Shader](../../../../Assets/RtsDemo/Presentation/Linebacker/)、[唯一默认 Prefab](../../../../Assets/RtsDemo/Presentation/Linebacker/Resources/UnitAppearances/111.prefab)。原 Prefab GUID 保持不变。 |
| 模型预览 | [Unit Art Preview](../../../../Builds/Atlas111/Gallery/UnitArtPreview.png) 与观战读同一资产。三档分别为 **5,760 / 1,632 / 304** 三角面，不计共享投影。四个刚性分件各一个子网格。根节点单位缩放，Unity +Z 前向、+Y 向上、履带最低点 −1，沿用 5×4×5 表现边界和原符号阈值。 |
| 玩法实装 | 继续使用 C0 目录、尺寸、生产与事件。Q435 的外形已采用，02B 数值、转向和生产规则仍待独立实装。 |
| 实战动作 | 跟随坡面、车体惯性、上装转动、中心滑动件、命中和六 Tick 分离收尾沿用 UnitMotion。连续两次动作检查同一中心挂点和实际轨迹起点，覆盖缩放与全图往返。固定交战逐 Tick 摘要与关闭外观对照一致。履带循环、独立破损残骸模型及完整 A1/A2 演出待做。 |
| 观战与 AI | Windows 原生 2560×1440。受控静态八席检查[55°](../../../../Builds/Atlas111/Gallery/near55.png)、[65°](../../../../Builds/Atlas111/Gallery/tactical65.png)及[公共色](../../../../Builds/Atlas111/Gallery/neutral.png)。另开普通 Twin Straits、种子 42、Atlas 1v1，规则 AI 第 540 Tick 双方各有一辆 111。[HUD](../../../../Builds/Atlas111/Gallery/ordinary-hud.png) · [近景](../../../../Builds/Atlas111/Gallery/ordinary-near.png) · [战术](../../../../Builds/Atlas111/Gallery/ordinary-tactical.png) · [全图](../../../../Builds/Atlas111/Gallery/ordinary-map.png)。仅验证普通开局、交付和外观，未跑整局。 |
| 测试 | 最终相关 [EditMode 78/78](../../../../Builds/Atlas111/Host/finalEdit.xml) 和 [PlayMode 41/41](../../../../Builds/Atlas111/Host/finalPlay.xml) 通过，无跳过。包含姿态、拾取、跟随、视野、预览和混编。受控缩放 46 帧，Tick 15 侧视目标长边 360.66、133.50、63.29 px 分别选 LOD0/1/2，见[逐帧表](../../../../Builds/Atlas111/Host/frames.csv)。55°、65° 编队均选 LOD0。 |
| 其他验收 | 新版[六段匿名片段](../../../../Builds/Atlas111/Gallery/Blind/)各 32 帧，主持人单独保管 `Builds/Atlas111/Host/answer-key.csv`。按[盲评表](../../comparison/README.md)另行记录真人判断。未做性能验收、全程录像或跨批混编，尚未实测描边的屏幕像素宽度。 |

**版本区分**　编队和普通局取证包 GUID `d6c293bb23a747cb97ad9168473a0589`，环绕取证包 `1f9dad8d31cf4827bc45320dd8fa3ec4`。均由辅助脚本定机位，环绕是静态开场下 240 帧相机运动。正常 [Windows 包](../../../../Builds/Atlas111/Windows/RTS_Demo.exe)已移除脚本，构建成功后启动 9 秒检查。正常包与环绕包的 `RtsDemo.Presentation.dll` SHA-256 同为 `63997F9BBA1556F69A1D0EE530A3B2EB80DC58F9BD30514E86472D35A2399566`。原始日志在 `Logs/Atlas111/` 的 `clean.log`、`CleanSmoke.log`、`Native/`、`Orbit/`、`final/`。素材与手工检查分开计。

**后续交接**　[第 0 批五车对照](../batch0/README.md)已补齐 113、123、124、106，保留已验收的 111 为原比例参照。2026-12-15，四款新车与五车同屏已通过统一建模验收，123、124 采用修订版。M0 真人盲评另行记录。
