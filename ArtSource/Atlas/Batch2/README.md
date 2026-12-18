# Atlas 02 · 空军工作间

[验收记录与图像](../../../docs/replays/atlas/batch2/README.md) · [编队](../AtlasBatch2.blend) · [机坪](../AtlasBatch2Apron.blend) · [三维评审](../../../Builds/AtlasBatch2/Gallery/Atlas-Batch2-3D.html) · [图集](../../../Builds/AtlasBatch2/Gallery/index.html)

2026-12-17 设计者确认 16 款按第二轮送审版定稿。[定稿清单](../../../docs/replays/atlas/batch2/approved.sha256)与送审清单逐字节相同。[评审包、源工程和 Unity 增量](../../../docs/replays/atlas/batch2/README.md#定稿交付)。源工程放在 `ArtSource/Atlas/<英文名>/<英文名>.blend`。两个总装按相对路径链接单体，改造型时在单体里操作。机坪另引用 106、108、111、118。移动工程时保留目录层次。128、132、138 为 v1，131、137 为 v3，129、133、139 为 v4，其余八款为 v2。首轮文件留在 [Prior/Round1](Prior/Round1/)，更早的运输机和战斗机迭代留在 [Prior](Prior/)。两份历史总装使用各自目录下的原版本和地面参照，已核对链接。

[两轮同机位](../../../Builds/AtlasBatch2/Gallery/index.html#changes)保留原色和俯视剪影。三维页按 **V** 切换首轮与定稿，13 架改型使用各自的三档网格、AO 和动作链。镜头统一按两版动作的外包范围取景。三款轰炸机和地面参照只加载一套。

## 资产约定

- [fleet.py](fleet.py) 维护 ID、文件名、版本、阶级、飞行层、半径与设计全高。[plans.py](plans.py) 定义编队。[airframe.py](airframe.py) 提供共用构件。[systems.py](systems.py) 定义封闭式转向发动机、尾喷口、光学窗和翼梢面。造型分见 [战斗机](fighters.py)、[轰炸机](bombers.py)、[侦察机](scouts.py)、[运输机](lifters.py)、[对地炮艇](gunships.py)、[鱼雷轰炸机](maritime.py)。依赖同库 T1、Batch1、M1a、M1b、M1c 的建模、烘焙、灯光和网页工具。
- 每档保留独立分件、枢轴与挂点。Blender +Z 朝上、−Y 朝前，龙骨在 Z=0。FBX 分件名按 `角色_0`、`角色_1`、`角色_2` 排列，枢轴导出前统一减一个 Z 单位。Unity 局部挂点坐标按 (−x, z, −y) 转换，+Y 朝上、+Z 朝前。中立姿态 `Keel` 相对根为 Y=−1。按半径整体缩放，用 `Center` 放置飞行中心，运输机按龙骨与四脚落地。
- 单体的 FBX、2048² AO、Rig JSON、Atlas.mat 和 `Resources/UnitArtStudies/{id}.prefab` 放在 `Assets/RtsDemo/Presentation/<英文名>/`。UV0 采 AO，UV1 采 [Linebacker 的 16 格调色板](../../../Assets/RtsDemo/Presentation/Linebacker/Paints.asset)。Unity 的 `AtlasAircraftGenerator` 恢复层级、局部挂点、三档网格和 [motions.py](motions.py) 写入的动作参数。实战默认目录不变。
- [预览组件](../../../Assets/RtsDemo/Presentation/AtlasAircraftStudyAppearance.cs) 先恢复基准姿态再应用当前相位，最后按地面放置。运输机喷口在 10.6% 时朝下，11% 开门到位，26.5% 吊钩横移 0.393、两级下放各 0.161，42.5% 回收，50% 落地，位移为归一化模型单位。138 舱门开至 92°。136 夹臂转 51°、投放行程 0.385，141 舱门转 90°、投放行程 0.605。三维页、Windows 和 [采样检查](clearance.py) 使用相同的动作阶段。
- `VectorL1` 等部件携带各自的 `Thrust` 挂点。运输机从巡航转到 90°，炮艇转到 86°。140 的 `PodL`、`PodR` 单独下俯 18°，子挂点 `RocketL1` 至 `RocketL6`、`RocketR1` 至 `RocketR6` 对齐弹头，不参与 `Muzzles` 查找。实战武器规则按[空军设计表](../../../docs/gameplay/atlas/air.md)另行处理。

## 复现与修订

在项目根目录使用 PowerShell 7。原环境为 Blender 5.3.1、Cycles、RTX 5070 Laptop GPU、Python 3.11 或更新版本、FFmpeg、Unity 6000.7.0f1 和 Unity CLI 1.3.0。中间结果写入 `Logs/AtlasBatch2`，本机评审页、取景包和 XML 写入 `Builds/AtlasBatch2`。只查看当前成果时直接打开本页顶部链接即可。

```powershell
$blender = 'C:/Program Files/Blender Foundation/Blender 5.3/blender.exe'
$workshop = 'ArtSource/Atlas/Batch2'
function Invoke-AtlasAircraftTool {
    param([string]$Tool, [Parameter(ValueFromRemainingArguments)][string[]]$Options)
    & $blender --background --factory-startup --python-exit-code 2 --python "$workshop/$Tool.py" -- @Options
    if ($LASTEXITCODE) { throw "Blender failed in $Tool" }
}
python -B "$workshop/checksums.py"
Invoke-AtlasAircraftTool make 105 load full render
Invoke-AtlasAircraftTool make 138 load render only belly
Invoke-AtlasAircraftTool verify site
```

`make 105 load full render` 从磁盘打开现有模型。把 105 换成对应 ID。首次从脚本建新文件用 `make 105 source full render`，磁盘已有同名文件时拒绝覆盖。修改前先保存上一版、保留原摘要并更新版本。仅在确认要以脚本重建时附加 `replace`。从已保存的源文件更新交付物用 `make 105 load export`，会重写该 ID 的 FBX、AO 和 Rig。单款复核用 `verify 105`。修改编队位置时按 [assemble.py](assemble.py) 的 `source` 分支另存新版总装。

### 画面与离线页

```powershell
Invoke-AtlasAircraftTool assemble site load full render views
Invoke-AtlasAircraftTool assemble apron load full render views
foreach ($group in 'fighters','bombers','scouts','lifters','gunships','maritime') {
    Invoke-AtlasAircraftTool assemble $group full render
}
Invoke-AtlasAircraftTool web full
Invoke-AtlasAircraftTool check_groups full
```

`web lifters` 等命令可生成单系列预览，共用同一个模型缓存。发布全编队前最后执行 `web full`，再运行 `check_groups`。仅改三维页模板时用 `web template`。[comparison.py](comparison.py) 从 [aircraft.web.gz](Prior/Round1/aircraft.web.gz) 加入首轮的 13 架，正常更新网页无需再次提取快照。离线页的检查用 `node ArtSource/Atlas/Batch2/check-review.cjs Batch2`，需要 Chrome 和可解析的 `playwright-core`。本次使用现有的 `Logs/AtlasT1/web-check/node_modules` 作为当前进程的 `NODE_PATH`。运行 `node ArtSource/Atlas/Batch2/compare.cjs` 从三维页直接输出五组斜视和俯视剪影对照到 `Logs/AtlasBatch2/Comparisons`。

[动作短片](../../../Builds/AtlasBatch2/Gallery/Atlas-02-motion.mp4)按 136、141、129、140 排列，每段 5 秒。运行 `node ArtSource/Atlas/Batch2/motion.cjs proof` 抽查每段首、中、末帧，确认取景后去掉 `proof` 录制。脚本在 `Logs/AtlasBatch2/Motion` 渲染 600 张 1920 × 1080 的原始帧，再用 FFmpeg 编码并更新图集目录下的 MP4。四段使用三维页的网格与动作，演示速度和镜头为观察分件而设。

### Unity 独立预览和取景

日常使用见[编辑器入口](../../../docs/unit-appearances.md#新增或替换一个兵种)。以下批处理适用于该工作目录未被编辑器占用时。`GenerateRedesign` 只重建本次 13 架的预览材质和 Prefab。`Generate` 和编辑器菜单重建 16 架。下面的筛选器覆盖本轮改动。已有 XML 保留原名，复跑另存。

```powershell
New-Item -ItemType Directory -Force -Path 'Logs/AtlasBatch2','Builds/AtlasBatch2/Checks' | Out-Null
unity run . --log-file Logs/AtlasBatch2/bind-repeat.log --no-tail --timeout 1500 -- -executeMethod RtsDemo.Editor.AtlasAircraftGenerator.GenerateRedesign
if ($LASTEXITCODE) { throw 'Check bind-repeat.log' }
$filter = 'AtlasAircraftArtTests;UnitArtPreviewTests;PaletteConsistencyTests'
unity test . --mode EditMode --filter $filter --timeout 1800 --output Builds/AtlasBatch2/Checks/repeat.xml -- -logFile Logs/AtlasBatch2/edit-repeat.log
if ($LASTEXITCODE) { throw 'Check repeat.xml and edit-repeat.log' }
& "$workshop/proof.ps1" -Step Evidence
& "$workshop/proof.ps1" -Step Capture -Folder FieldRepeat
```

[取景脚本](proof.ps1) 仅在构建专用 Windows Player 时临时复制 [AtlasBatch2Review.cs](AtlasBatch2Review.cs) 到 Assets，结束时比对摘要并移除临时副本。保持场景与项目宏定义原样。取景必须用新目录，本轮 64 帧位于 `Logs/AtlasBatch2/FieldFlight`。运输机原生机位按 129 左上、133 左下、139 右侧错开，另取的动作和中景保持横排。本轮 Unity CLI 工作流参考 `unity-cli.md`、`common-workflows.md`、`build-run-test.md` 和 `integration-advanced.md`。

### 核对与发布

1. [checksums.py](checksums.py) 默认只读。核对 98 份定稿文件、[第二轮送审清单](../../../docs/replays/atlas/batch2/review.sha256)、首轮源工程、三款轰炸机的 18 份文件及 Unity GUID 和引用。脚本拒绝覆盖现有清单或改写已定稿批次。后续修订另存新版和新清单，按[快速送审流程](../../../docs/agents/blender.md#快速送审)复审可见变化。
2. 确保已渲染 16 张单体主图、10 张比例对照和 10 张前后对照，已生成全编队网页并完成检查。使用 `python -B ArtSource/Atlas/Batch2/publish.py FieldFlight` 同步本轮原图、缩略图、取景参数、编队报告和图集。复跑时把 FieldFlight 换成新取景目录。只改图集模板可运行 `python -B ArtSource/Atlas/Batch2/publish.py template`。
3. 保留原始日志与 XML，复核并同步[交接记录](../../../docs/replays/atlas/batch2/README.md)中的版本、动作采样与测试统计。第二轮原始评审页另存于 `Builds/AtlasBatch2/Submitted`。
4. 定稿后运行 `python -B ArtSource/Atlas/Batch2/bundle.py`。脚本要求验收清单与第二轮送审清单完全一致，只收录定稿页、实际采用的图像、短片、相对链接源工程和 Unity 预览文件。已有交付包仅逐项校验，不覆盖。`Builds/AtlasBatch2/review.sha256` 用于校验两个离线入口、动作短片和三个 ZIP。源工程包可单独核对定稿和生成三维页，完整打包需要原项目中的图集和取景材料。
