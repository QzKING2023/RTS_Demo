# 111 Linebacker 源工程

[评审与实机证据](../../../docs/replays/atlas/111/README.md) · [Atlas 批次](../../../docs/atlas-modeling.md) · [Unity 资产](../../../Assets/RtsDemo/Presentation/Linebacker/)

打开 `Linebacker.blend` 可直接修改板件、倒角、枢轴和材质。Workbench、Distance、Tactical 三个集合共用尺寸，分开显示。Studio 只用于灯光和镜头。Blender 取 −Y 为车头，Z=0 为地面，车体中心 Z=1。四层父子关系为 Tracks、Hull、Turret、Slide，EffectOrigin 随 Slide 移动。导出文件按四个枢轴分别合批，平铺十二个局部空间网格，Unity 生成器恢复父子关系和中心挂点。

## 从制作程序复现

在仓库根目录运行。生成器从空场景重建，`source` 会覆盖同名 .blend，手工修改请另存副本。下列命令分开执行，避免橙色转向检查改变展示场景。OptiX 可用时自动启用，否则使用 CPU。

```powershell
$blender = 'C:\Program Files\Blender Foundation\Blender 5.3\blender.exe'
$script = 'ArtSource/Atlas/Linebacker/linebacker.py'
& $blender -b --factory-startup --python-exit-code 2 --python $script -- render views full source
& $blender -b --factory-startup --python-exit-code 2 --python $script -- export
unity run . --log-file Logs/Atlas111/reimport.log --no-tail -- -executeMethod RtsDemo.Editor.LinebackerGenerator.Generate
```

- 预览图去掉 `full` 可快速检查。输出到 `Logs/Atlas111`。`measure` 统计源几何，`pack` 只做导出减面与计数，`export` 再执行 UV、AO、FBX 导出和 Blender 回读。导出用 `export.py`，精简规则依据零件名称，只在临时场景中运行。新增板件后检查背面和关节间隙。
- [Palette.cs](../../../Assets/RtsDemo/Core/Palette.cs) 提供色值。UV0 存近景接缝阴影坐标，UV1.x 在 16 格色板中选择材质，UV1.y 区分简化、近景和倒角面。材质顺序须与 [LinebackerFinish.cs](../../../Assets/RtsDemo/Editor/LinebackerFinish.cs) 对齐。运行时通过属性块替换席位色。导入需保留法线、UV 和 Read/Write，观战拾取会读取三角面。
- 无需 Blender 即可导入、运行和构建项目。Editor 菜单 **RTS Demo → Unit Art → Rebuild Atlas Linebacker** 只使用 FBX 和 AO 重新绑定资源。预览入口是 **RTS Demo → Unit Art → Preview**。
- `AtlasReview.cs` 是 Windows 取证脚本，仅用于专门的评审包。取证时临时复制到 `Assets/AtlasReview.cs`，用项目 WindowsStandaloneBuilder 构建到独立目录，随后移除临时副本及其 .meta。启动评审包时设置 `ATLAS_REVIEW` 为已有绝对输出目录，使用 `-popupwindow -screen-fullscreen 0 -screen-width 2560 -screen-height 1440`。窗口要正常绘制。默认输出编队和普通 AI 局的 PNG、帧日志。额外设置 `ATLAS_ORBIT=1` 输出单车 PNG 和 240 帧自下而上的 RGB24 视频流，按 30 fps 用 FFmpeg 的 vflip 转为视频。普通包不含该脚本。

## 本轮检查

用 Unity CLI 的 EditMode、PlayMode 过滤器复跑。设置 `RTS_PREVIEW_CAPTURE`、`B1_CAPTURE_DIR`、`B3_LOD_DIR`、`RTS_DUEL_CAPTURE` 的绝对输出目录可保留截图，详见[外观说明](../../../docs/unit-appearances.md)和[盲评采集](../../../docs/replays/comparison/README.md)。

```powershell
unity test . --mode EditMode --filter 'UnitArtPreviewTests;FactionSilhouetteDecouplingTests;IntelPresentationTests;UnitCatalogAndVisualTests;StrategicZoomAndTacticalIconTests;HeightEligibilityTests;UnitPlacementTests;AmalgamPresentationTests' --output Logs/Atlas111/recheckEdit.xml
unity test . --mode PlayMode --filter 'LinebackerPlayModeTests;UnitMotionPlayModeTests;EngagementViewPlayModeTests;SpectatorSelectionPlayModeTests;SpectatorFollowPlayModeTests;UnitAppearancePlayModeTests;SpectatorHudPlayModeTests.CleanView' --output Logs/Atlas111/recheckPlay.xml
```

