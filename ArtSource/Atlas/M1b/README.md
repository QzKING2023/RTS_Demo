# Atlas M1b · 扩张与升级工作间

**2026-12-16 · 本批建模已通过设计者验收，按送审版本定稿。** [定稿清单](../../../docs/replays/atlas/m1b/approved.sha256)记录两座总装、九套独立外观和一份分件板的源文件及相应导出。

先打开 [AtlasM1b.blend](../AtlasM1b.blend) 看扩张区，或打开 [AtlasM1bUpgrades.blend](../AtlasM1bUpgrades.blend) 看矿机、母厂和三类核心。单体从对应的 `../名称/名称.blend` 编辑。两座总装使用相对路径引用源文件，移动时保留文件夹结构。[第一张总装图](../../../docs/replays/atlas/m1b/site.jpg)可在源包内直接查看。

本机使用 Windows、Blender 5.3.1、Unity 6000.7.0f1 URP、Unity CLI 1.3.0、PowerShell 7、Python 3.14 和带 libx264、drawtext 的 FFmpeg。Blender 脚本使用内置 Python。单体与分件板沿用 T1 的 `foundry.py`、`packing.py` 和 M1a 工作间，调色从 `Assets/RtsDemo/Core/Palette.cs` 读取。

## 先复检现有文件

在仓库根目录或源包解压后的根目录执行。解压包包含相对引用、对应 FBX、AO、枢轴和运行几何检查所需的脚本。构建游戏和重新拍摄需使用完整 Unity 工程。下列检查不写入资产。

```powershell
$blender = 'C:\Program Files\Blender Foundation\Blender 5.3\blender.exe'
$work = 'ArtSource/Atlas/M1b'
function Invoke-AtlasExpansionBlender {
    param([string] $ScriptName, [Parameter(ValueFromRemainingArguments)] [string[]] $Arguments)
    & $blender --background --factory-startup --python-exit-code 2 --python "$work/$ScriptName.py" -- @Arguments
    if ($LASTEXITCODE) { throw "$ScriptName failed" }
}
Invoke-AtlasExpansionBlender verify
foreach ($manifest in 'docs/replays/atlas/m1a/approved.sha256','docs/replays/atlas/m1b/approved.sha256') {
    foreach ($line in Get-Content -LiteralPath $manifest) {
        $expected,$file = $line -split '  ',2
        if ((Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -ne $expected) { throw $file }
    }
}
```

- `verify source` 重开两个总装和十份新源工程，核查相对路径、整格占地、初始显隐、层级、枢轴和挂点。总装中的 106 沿用自身比例。
- `verify fbx` 在空场景回读 FBX。除三角形、双层 UV、法线和三档外包范围外，还检查四仓围矿、制造器夹模、矿机与行车的行程、感应环和两个转台。旋转检查排除轴承内的安装面，沿圆周每 5° 采样一次。行程检查取 21 个位置。
- 引入 M1a 的 `clearance.py` 后先复检已定稿模型，再检查 175 普通核心的 T3 开门与关门对照，以及 108 三种 T3 挂件的通道。净空基于 02B 平地设计比例，不代替游戏寻路、碰撞或交付测试。
- 复检可将 Blender 的输出重定向到日志。通过标记为 `PASS FBX checks finished`。可用 `python -B "$work/publish.py" manifest` 单独核对 M1b 的 42 份定稿文件。该命令只读校验，不会重写验收清单。

## 九套外观与分件板

| 脚本参数 | 文件夹 | 格数 | 结构 |
| --- | --- | ---: | --- |
| `170` | [GeneratorT2](../GeneratorT2/GeneratorT2.blend) | 2 × 2 | 三角形布置的高低塔 |
| `171` | [GeneratorT3](../GeneratorT3/GeneratorT3.blend) | 3 × 3 | 中央大转子、感应环和四角副塔 |
| `172`、`172-2`、`172-3` | [MassStorage](../MassStorage/MassStorage.blend)、[T2](../MassStorageT2/MassStorageT2.blend)、[T3](../MassStorageT3/MassStorageT3.blend) | 1 × 1 | 一至三层物质仓，同一 ID |
| `173`、`173-2`、`173-3` | [EnergyStorage](../EnergyStorage/EnergyStorage.blend)、[T2](../EnergyStorageT2/EnergyStorageT2.blend)、[T3](../EnergyStorageT3/EnergyStorageT3.blend) | 1 × 1 | 单、双、三筒能量仓，同一 ID |
| `174` | [MassFabricator](../MassFabricator/MassFabricator.blend) | 2 × 2 | T3，升台、转环和对向夹模 |
| `kit` | [AtlasRefit](../AtlasRefit/AtlasRefit.blend) | 按母体 | 17 个升级、专精和部署分件 |

`studio.py` 与 `kit.py` 都将制作、读取和导出分开。`load` 读取现有文件，保留手工调整。`source` 会按脚本配方重新写入源文件，只在明确要重建时使用，例如 `Invoke-AtlasExpansionBlender studio 170 source`。生成总装也只有附带 `source` 才会保存。不要用这组写入命令替换已手改的源文件。

```powershell
# 从现有文件生成六个机位和分件板图。移除 full 可快速检查，附加 cpu 强制使用 CPU。
$models = '170','171','172','172-2','172-3','173','173-2','173-3','174'
foreach ($model in $models) {
    Invoke-AtlasExpansionBlender studio $model load render views full
}
Invoke-AtlasExpansionBlender kit load render full
foreach ($group in 'site','power','storage') {
    Invoke-AtlasExpansionBlender site $group render views full
}
foreach ($group in 'district','pair','quad','mine','factory','modules','core','bridges','keeps','arrays','offshore','cruise','airborne','cluster','spread','coast') {
    Invoke-AtlasExpansionBlender site $group render full
}
```

[layouts.py](layouts.py) 共用三种矿区坐标，检查 3 座陆矿、12 座物质仓与 1 座前线核心的 40 格占地。核心前留两排空格。沿岸组另查 3 座浮仓和其余陆上建筑各自所在的一侧。图中的浅蓝岸线、地面格和相对摆放仅供模型检查。

源文件的前方为 -Y，Z 向上，地面为 0。以半占地宽为单位归一化。02B 总装每格为 4/3 世界单位，单体缩放为格数 × 2/3。传到 Unity 的局部挂点按 `(-x, z, -y)` 转换。初始只显示近景集合，检查其他细节时同时切换集合的视口与渲染可见性。分件板通过 `rack` 属性分散摆放，导出前移回各自的真实安装位。分件烘焙使用独立遮蔽，避免互斥挂件彼此投影。

```powershell
# 仅在需要替换 Unity 导出时运行，先保留手工改动，关闭同一工程的编辑器。
foreach ($model in $models) {
    Invoke-AtlasExpansionBlender studio $model load export
}
Invoke-AtlasExpansionBlender kit load export
Invoke-AtlasExpansionBlender verify
```

## Unity 绑定与实机取景

新模型的 FBX、2048 像素 AO 和 Rig JSON 位于 `Assets/RtsDemo/Presentation/<名称>/`。导入器读取三个细节档的局部网格。UV0 给近景 AO 采样，UV1 存表面索引。网格开启 Read/Write 供拾取。生成器会重建 108 挂件、分件库、五个独立预览和四个同 ID 仓库变体。三维单体、编辑器预览和 Windows 取景均使用对应的稳定 ID。

```powershell
New-Item -ItemType Directory -Path Logs/AtlasM1b,Builds/AtlasM1b/Checks -Force | Out-Null
unity run . --log-file Logs/AtlasM1b/rebind.log --no-tail --timeout 1500 -- -executeMethod RtsDemo.Editor.AtlasExpansionGenerator.Generate
unity test . --mode EditMode --filter 'AtlasExpansionArtTests;AtlasStructureArtTests' --output Builds/AtlasM1b/Checks/art.xml --timeout 2700
unity test . --mode PlayMode --filter 'AtlasStructurePlayModeTests;MixedSpectatorPlayModeTests' --output Builds/AtlasM1b/Checks/play.xml --timeout 2700
```

按顺序执行，每步确认退出码与 XML。移除 `--filter` 及其参数可复跑整套测试。菜单 `RTS Demo → Unit Art → Preview` 提供 `Atlas M1b` 五款分栏和逐件检查。选择单款后，关闭 `Simulation fit` 可查看 107、108、109 的设计比例与可选装配。175 与 170～174 始终按独立预览处理。108 的空槽、陆军、空军、海军及阶级由获准显示的母厂状态选择。175 核心专精、矿机升阶、浮台和飞行在独立预览中切换。

```powershell
& "$work/proof.ps1" -Step Evidence
& "$work/proof.ps1" -Step Windows
& "$work/proof.ps1" -Step Capture -Pass all -Folder Field
& "$work/proof.ps1" -Step Capture -Pass movie -Folder Orbit
```

`Evidence` 只在构建取景包时复制临时入口，完成后清除该副本。`Windows` 是无取景入口的普通包。两步均打印表现层 DLL 哈希。两次 Capture 运行取景包，输出目录需为空缺，避免覆盖先前的证据。重拍可另选新目录，再将确认过的内容用于 `publish.py` 的 `FIELD`、`ORBIT`。原始 1080p RGB 序列约 13.44 GB，另留 PNG、编码、构建和压缩包空间。确认两个 `record.txt` 末行均为 `COMPLETE`，逐图检查 HUD、遮挡和色彩后再发布。

## 本地审阅

```powershell
python -B "$work/publish.py" plates native masters film
Invoke-AtlasExpansionBlender webmodel
python -B "$work/publish.py" page bundle
```

- `plates` 生成 Blender 单体多视图和同屏图。`native` 复制 193 张原生图、两份取景日志并生成九色表。
- `masters` 可选。把原始 RGB24 取景帧竖直翻正，以无损 H.264 RGB 编码保存到 `Builds/AtlasM1b/Masters/`。逐段还原原始行序并比对 SHA-256，记录 `bottom-up-rgb.sha256` 和 `masters.sha256`。本步骤不删除源帧。若同名母版已存在，会校验其内容，重拍后保留旧母版时请先另存。
- `film` 在 Windows 上使用微软雅黑粗体，为 4K 同屏和 72 秒逐件合集加编号。单体片每件 8 秒。已有原始帧时优先使用，归档后可从校验通过的 MKV 母版重新出片。母版单放在本机，评审 ZIP 中使用兼容播放器的 MP4。
- `webmodel` 从实际网格、AO 和两个 Blender 总装生成离线三维页，无需服务端。只修改网页布局时可用 `webmodel template` 复用本机 `Logs/AtlasM1b/Web` 缓存。光照用于检查分件，Unity 画面以原生截图和视频为准。
- `page` 比对 Rig、三档面数和现有 Unity 重绑日志，写入图集。`bundle` 核对 M1a 和 M1b 两份定稿清单，生成 Blender 源包、评审包和本机 `SHA256SUMS.txt`。在完整仓库中还会生成 `Atlas-M1b-Unity.zip`，按现有项目路径保存新增模型、材质、Prefab、挂件库、改动脚本、测试和对应的元数据。这个增量备份依赖当前工程的 T1、M1a 和项目程序集。本轮包位于 `Builds/AtlasM1b/`，评审包完整解压后打开 `Gallery/index.html`。若只传三维审阅，可单独使用 `Gallery/Atlas-M1b-3D.html`。
- 工作间与几何检查可独立复现。Unity 侧取景、原生发布及完整测试需要完整仓库。本机 `Builds` 和 `Logs` 目录不纳入 Git。
