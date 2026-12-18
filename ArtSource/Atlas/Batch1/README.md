# Atlas 移动单位第 1 批工作间

**2026-12-16 · 九款建模验收通过。** 102、125、169 为 v2，115、126、127、168 为 v3，116 为双联装 40 mm 的 v4，118 为低舱右臂单炮的 v5。[定稿清单](../../../docs/replays/atlas/batch1/approved.sha256)保留了当轮送审的 57 个文件摘要。九款仍在独立预览中。

[本次验收记录](../../../docs/replays/atlas/batch1/README.md) · [九款总装](../AtlasBatch1.blend) · [十四款总装](../AtlasBatch1Parade.blend) · [基地同屏](../AtlasBatch1Base.blend) · [三维页](../../../Builds/AtlasBatch1/Gallery/Atlas-Batch1-3D.html) · [图集](../../../Builds/AtlasBatch1/Gallery/index.html)

## 现有文件和边界

- [两款定稿对照](../../../Builds/AtlasBatch1/Gallery/Atlas-Batch1-3D.html#changes)按 **V** 切换。116 v4 双联装对照 v3 单管，118 v5 宽肩低舱对照 v4 高舱。[Prior](Prior) 存上轮 .blend 和 [pair.web.gz](Prior/pair.web.gz)。后者由 [comparison.py](comparison.py) 从上轮三维页提取网格、AO 和动作信息。早期五款初稿和对应数据留在 [Before](Before) 和 [before.web.gz](before.web.gz)。当前图集的同机位对照只读 Prior。
- 入口在 [roster.py](roster.py)。102、125 用 [tanks.py](tanks.py)，115、126 用 [carriages.py](carriages.py)，116、127 用 [canopies.py](canopies.py)，118 用 [walker.py](walker.py)，168、169 用 [works.py](works.py)。[motor.py](motor.py) 复用 T1 的调色板、履带和基础几何。总装由 [plans.py](plans.py) 排列，五款 T1 和五座建筑引用已验收的原工程。
- 单体保存在 `ArtSource/Atlas/<名称>/<名称>.blend`，保留三档集合与独立刚性枢轴。编辑时选中需要的细节集合。三份总装只链接单体的近景集合，移动文件时保留原有目录关系。重建源工程会覆盖手工编辑，已有工程通常从 `load` 开始。
- Blender 中 +Z 向上，−Y 向前，最低点在 Z = 0。Frame 和 Hull 的原点在 Z = 1。导出的 Unity 预览为 +Y 向上、+Z 向前，根节点单位缩放，脚底或履带最低点在 Y = −1。挂点是相对所属枢轴的 Unity 局部坐标。三档命名为 `分件名_0`、`分件名_1`、`分件名_2`。
- [gestures.py](gestures.py) 在 Rig JSON 里写入展示半径、阶级和绝对姿态曲线。网页与 Unity 读取相同分件和曲线。动作轴在文件中用 Blender 局部轴描述，导入端转换到 Unity。118 的双脚与 168、169 的水线均由实际挂点放置。
- [outriggers.py](outriggers.py) 与 [roster.py](roster.py) 定义 115 的两只后支脚和 126 的四角支脚。0、0.135、0.25、0.44、0.5 分别为行军、外伸、落地、抬升、后坐，后半程反向收起。Unity 预览的接地阴影跟随 Shoe 挂点。116 的 TubeL、TubeR 共用 Flak 俯仰轴，分别带一个 Pulse，姿态进度 0.25 和 0.75 时分别沿自身炮管轴后坐。127 的四个炮口、四个导弹舱口分别归属机炮和导弹架。118 的右前臂炮在 Blender 局部 −X 一侧，对应 Unity 局部 +X。
- Unity 交付件位于 `Assets/RtsDemo/Presentation/<名称>/`。FBX 只含网格和枢轴位置，层级按 JSON 还原。UV0 采样各自的 2048² AO，UV1 使用已有 16 槽调色板。材质通过 111 的共享着色器创建，九款只写入 `Resources/UnitArtStudies`。本工作间不修改默认目录或生产规则。

## 只读复检

在仓库根目录用 PowerShell 7 运行。已用 Blender 5.3.1、Python 3.14、Unity 6000.7.0f1 和 Unity CLI 1.3.0 验证。Blender 复用 T1、M1a、M1b、M1c 的本地模块，不依赖打开的 GUI。日志写入被忽略的 `Logs/AtlasBatch1`。

```powershell
$ErrorActionPreference = 'Stop'
$blender = 'C:/Program Files/Blender Foundation/Blender 5.3/blender.exe'
$workshop = 'ArtSource/Atlas/Batch1'
New-Item -ItemType Directory -Force -Path Logs/AtlasBatch1 | Out-Null
function Invoke-AtlasBatchOne {
    param([string] $Script, [Parameter(ValueFromRemainingArguments)] [string[]] $Options)
    $log = "Logs/AtlasBatch1/$Script-$($Options -join '-').log"
    & $blender --background --factory-startup --python-exit-code 2 --python "$workshop/$Script.py" -- @Options *> $log
    if ($LASTEXITCODE) { Get-Content -LiteralPath $log -Tail 24; throw "Check $log" }
    Select-String -Path $log -Pattern '^(PASS|VIEW|SAVED|Detail|WEB delivered)' | ForEach-Object Line
}
python -B "$workshop/checksums.py"
# 以下一条只在完整仓库内检查此前四批建筑。
python -B ArtSource/Atlas/M1d/checksums.py
Invoke-AtlasBatchOne verify site
```

[checksums.py](checksums.py) 核对[七款已通过的 42 份文件](../../../docs/replays/atlas/batch1/approved-seven.sha256)、全批 57 份定稿文件及其送审清单、73 个 Unity GUID 和资源引用。[verify.py](verify.py) 依次重开三份相对链接总装、九份单体和三档 FBX。检查接地、面面积、法线、UV、材质槽、AO、枢轴、挂点及 21 点的动作采样。常规车体另按 5° 间隔检查回转，排除有意嵌套的轴承。单件可用 `Invoke-AtlasBatchOne verify 118`。两栖检查覆盖静态吃水和工具展开。本轮未制作航行、步态或实战动作。

## 修订与导入

原件与定稿清单已封存。以下是制作和复查方法。需要修改时先保留定稿，使用独立副本。可见效果发生变化时再送审涉及的模型。

沿用上方函数。以 118 为例，`make 118 source` 仅创建尚不存在的源工程。确需从脚本重新生成时，先保留手工修改，再显式加 `replace`。默认不重建已保存工程。调整姿态参数时只更新返修模型的 Rig JSON。

```powershell
Invoke-AtlasBatchOne make 118 load full render
Invoke-AtlasBatchOne make 118 load export
Invoke-AtlasBatchOne verify 118
Invoke-AtlasBatchOne assemble walker full render
Invoke-AtlasBatchOne web walker
```

[生成器](../../../Assets/RtsDemo/Editor/AtlasMobileGenerator.cs) 在 Unity 的 `RTS Demo/Unit Art/Rebuild Atlas mobile batch 1 studies` 重建绑定。预览窗口的五组 `Atlas 01` 使用独立镜头，`Both` 保持两列同一尺度。工程关闭时可批处理，先生成资产再运行相关测试。命令参照 Unity CLI 技能的 `build-run-test.md` 和 `common-workflows.md`。

```powershell
unity run . --log-file Logs/AtlasBatch1/bind.log --no-tail --timeout 1500 -- -executeMethod RtsDemo.Editor.AtlasMobileGenerator.Generate
if ($LASTEXITCODE) { throw 'Check bind.log' }
New-Item -ItemType Directory -Force -Path Builds/AtlasBatch1/Checks | Out-Null
$filter = 'AtlasMobileArtTests;AtlasStrategicArtTests;AtlasDefenseArtTests;AtlasExpansionArtTests;AtlasStructureArtTests;AtlasVehicleArtTests;UnitArtPreviewTests'
unity test . --mode EditMode --filter $filter --timeout 1800 --output Builds/AtlasBatch1/Checks/art.xml -- -logFile Logs/AtlasBatch1/edit.log
if ($LASTEXITCODE) { throw 'Check art.xml and edit.log' }
```

最后一轮仅重建 116 和 118，其他七款沿用上轮清单。按照[方案 B](../../../docs/agents/blender.md#快速送审)，已有通过记录且没有关联改动时无需重跑。以下替代上方整批命令，先确保 `Builds/AtlasBatch1/Checks` 已存在。

```powershell
unity run . --log-file Logs/AtlasBatch1/bind-pair.log --no-tail --timeout 1500 -- -executeMethod RtsDemo.Editor.AtlasMobileGenerator.GeneratePair
if ($LASTEXITCODE) { throw 'Check bind-pair.log' }
unity test . --mode EditMode --filter 'AtlasMobileArtTests;UnitArtPreviewTests' --timeout 1800 --output Builds/AtlasBatch1/Checks/second.xml -- -logFile Logs/AtlasBatch1/edit-pair.log
if ($LASTEXITCODE) { throw 'Check second.xml and edit-pair.log' }
```

## 取景与图集

[proof.ps1](proof.ps1) 仅给专用 Windows 构建暂放取景脚本，构建后校验并清理暂存副本与元数据。`-PairOnly` 复拍防空与机甲两组和 116、118 单体，共 15 张。使用新目录名，取景和发布命令保持一致。近景、战术距离保留观战预设，另拍 B1、公共色和 5 张局部特写。其余图与已验收的火炮部署片段沿用首轮版本。

```powershell
& "$workshop/proof.ps1" -Step Evidence
& "$workshop/proof.ps1" -Step Capture -Folder FieldPair -PairOnly
```

部署片段为 246 帧无声 H.264。需要复拍全套时在独立副本中使用 `-Step Capture -Folder FieldFull -Deployment`。以下命令从现有源文件复现预览。定稿后 `publish.py` 只允许使用 `template` 刷新图集文字，不会重写送审清单或替换原图。单独更新三维模板可用 `Invoke-AtlasBatchOne web template`。它复用最近一次生成的模型数据，发布总页前确保最后一次为 `web full`。

```powershell
foreach ($id in 102,115,116,118,125,126,127,168,169) { Invoke-AtlasBatchOne make $id load full render }
foreach ($layout in 'site','parade','base') { Invoke-AtlasBatchOne assemble $layout load full render views }
foreach ($layout in 'tanks','support','air','engineers','walker','t2','t3') { Invoke-AtlasBatchOne assemble $layout full render }
foreach ($view in 'mech-update','mech-side','flak-update','flak-front','changes') { Invoke-AtlasBatchOne assemble $view full render }
foreach ($family in 'tanks','support','air','engineers','walker') { Invoke-AtlasBatchOne web $family }
Invoke-AtlasBatchOne web full
Invoke-AtlasBatchOne check_groups
Invoke-AtlasBatchOne verify site
python -B "$workshop/publish.py" template
if ($LASTEXITCODE) { throw 'Check review images, video, rig checks and viewer data' }
python -B "$workshop/checksums.py"
```

[check_groups.py](check_groups.py) 从 `web full` 生成的顶点缓冲检查 11 个布局、8 组横排的正向与侧向布局，以及其中 18 个上轮稿版本。每个布局按 14 个姿态、三档网格检查不同模型间的相交。横排还校验各件横向投影的间距。改动分件或姿态时复核 [plans.py](plans.py) 中的 REACH 展示范围。发布时核对 [groups.txt](../../../docs/replays/atlas/batch1/groups.txt) 对应的两份数据摘要。

图集在 `Builds/AtlasBatch1/Gallery/index.html`，单文件三维页为同目录的 `Atlas-Batch1-3D.html`。浏览器复检使用本机 Chrome 和 Node.js 可解析的 `playwright-core`，运行 `node ArtSource/Atlas/Batch1/check-review.cjs`。离线图集包含首轮五款修订的历史页面，当前总页只切换 116 和 118 的上轮版与定稿版。

## 定稿包

完整工作区中运行 `python -B ArtSource/Atlas/Batch1/bundle.py`。脚本核对送审与定稿清单，按实际采用的材料分包，再将包内各项与源文件逐一比对。已存在的包只读检查。[本机交付校验](../../../Builds/AtlasBatch1/review.sha256)含三个包和两个入口。

- [离线评审包](../../../Builds/AtlasBatch1/Atlas-Batch1-Review.zip)完整解压后打开 `Gallery/index.html`。含 29 张 Blender 图、40 张 Windows 取景图、部署演示、独立三维页和记录。
- [Blender 源包](../../../Builds/AtlasBatch1/Atlas-Batch1-Blender.zip)保留三份总装、九份单体、十款同屏参照、前两轮旧稿、脚本、调色板和验证所需的导出文件。保留目录结构即可检查 `checksums.py` 和 `verify site`。文中指向其他章节、Unity 与本机结果的链接按完整仓库编写。
- [Unity 增量包](../../../Builds/AtlasBatch1/Atlas-Batch1-Unity.zip)面向已有第 0 批与 M1a～M1d 的 RTS_Demo 基线。保留 FBX、AO、Rig、材质、Prefab 和 .meta。五份 C# 文件包含两个既有预览工具，迁移时先核对差异。本工作区已经具备这些文件。
