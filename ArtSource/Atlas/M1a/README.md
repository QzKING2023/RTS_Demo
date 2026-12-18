# Atlas M1a · 开局基地工作间

[打开六件总装](../AtlasM1a.blend) · [图文记录](../../../docs/replays/atlas/m1a/README.md) · [单文件三维预览](../../../Builds/AtlasM1a/Gallery/Atlas-M1a-3D.html) · [评审页](../../../Builds/AtlasM1a/Gallery/index.html) · [下一款与未决项](../../../docs/atlas-modeling.md#新会话入口)

## 打开和修改

用 Blender 5.3.1 打开 `ArtSource/Atlas/AtlasM1a.blend`。单体使用相对路径链接，移动时保留六个同级文件夹。总装里的实例可调位置和朝向。在单体源文件里编辑造型，保存后重载总装即可更新。独立的 Blender 压缩包保留仓库目录结构，含单体、参考车、建模脚本、色板和回读所需的 FBX。Unity 构建和评审页发布命令需要本仓库及相应的本机证据。

| 单体 | 造型脚本 | 独立分件 | 近 / 中 / 远三角面 | 近档动作挂点 |
| --- | --- | ---: | ---: | --- |
| [175 核心基地](../CoreBase/CoreBase.blend) | [corebase.py](corebase.py) | 10 | 12,042 / 4,446 / 823 | Dispatch、Beacon、LiftFL、LiftFR、LiftAL、LiftAR |
| [108 通用母厂](../UniversalFactory/UniversalFactory.blend) | [universalfactory.py](universalfactory.py) | 6 | 7,237 / 1,921 / 298 | Delivery、Exit、HoistTip、Module |
| [107 矿机](../MassExtractor/MassExtractor.blend) | [massextractor.py](massextractor.py) | 4 | 4,794 / 1,598 / 300 | Deposit、Stroke |
| [109 电厂](../Generator/Generator.blend) | [generator.py](generator.py) | 4 | 4,863 / 1,851 / 339 | Bus、ExhaustL、ExhaustR |

- 集合 `01 • Workbench`、`02 • Distance`、`03 • Tactical` 对应三档。每次单独显示一档。`04 • Studio` 只供拍摄。近档保留独立板件与倒角，每个刚性分组的空物体持有 `role` 和 `detail`，挂点持有 `socket`。修改时保留三档的分组名、父子关系和原点。
- 源文件正前方为 −Y，地面 Z = 0。各单体按半占地宽归一。总装以 4/3 世界单位为一格，175、108、107、109 的半宽为 10/3、2、2/3、2/3，106 与 111 沿用 0.6。源文件原生坐标与总装缩放不要叠加两次。
- `Foundation` 负责接地，`Upper` 独立承担受击与下沉姿态。核心四个角舱、桥楼、桅杆和左右门独立，母厂的可拆陆军挂件与行车分开。矿机的转环和活塞分别驱动，电厂的两只风扇相向旋转。保留这些分件供后续动作与残骸制作。
- [建筑零件](architecture.py)复用 [T1 造型与色板](../T1/foundry.py) 和[导出工具](../T1/packing.py)。每款近档独立烘焙一张 2048² AO。FBX 只含刚性网格，UV0 用于 AO，UV1 用于表面材质索引等数据。导出时减去身体中心，导入 Unity 后 +Z 向前、+Y 向上，接地为局部 Y = −1。三档共用 24 个分组原点。挂点由 [AtlasStructureGenerator](../../../Assets/RtsDemo/Editor/AtlasStructureGenerator.cs) 按父件局部坐标建立，修改轴心、笔直通道或行程时同步复核。

## Blender 复检和出图

从仓库根目录或 Blender 包解压根目录运行 PowerShell 7。以下命令单独打开文件检查或渲染，只写 `Logs/AtlasM1a`。`check_site.py` 会检查总装相对引用、单体挂点、三档共用原点、接地和占地边界。

```powershell
$blender = 'C:\Program Files\Blender Foundation\Blender 5.3\blender.exe'
$work = 'ArtSource/Atlas/M1a'
$logs = 'Logs/AtlasM1a'
New-Item -ItemType Directory -Force -Path $logs | Out-Null
& $blender -b --factory-startup --python-exit-code 2 --python "$work/check_site.py"
if ($LASTEXITCODE) { throw 'Check sources' }
& $blender -b --factory-startup --python-exit-code 2 --python "$work/clearance.py" -- *> "$logs/clearance.log"
if ($LASTEXITCODE) { throw 'Check exit clearance' }
foreach ($id in 175,108,107,109) {
    & $blender -b --factory-startup --python-exit-code 2 --python "$work/workshop.py" -- $id load render full views
    if ($LASTEXITCODE) { throw "Render failed for $id" }
}
& $blender -b --factory-startup --python-exit-code 2 --python "$work/site.py" -- full render views
if ($LASTEXITCODE) { throw 'Site render failed' }
```

[workshop.py](workshop.py) 读取已有 .blend。`load render full views` 输出 2560 × 1920 的 hero、front、side、plan、rear、turn。`only front plan` 可追加在 `views` 后。去掉 `full` 可快速预览，追加 `cpu` 可指定 CPU。[site.py](site.py) 读取六个单体的近景集合并按脚本布置总装。手工移动过总装时，从已存的 `AtlasM1a.blend` 直接渲染可保留新布置。

[clearance.py](clearance.py) 从六份导出中的 175、108、106、111 回读三角面。用收拢车辆的近档最大宽度和高度生成直线棱柱，裁切各档建筑的门洞、轨道及吊具。175 对 106 做开门和闭门对照，108 对两辆车分别检查静止和最低姿态。基面高于车道上最高的装饰面 0.001 个建模单位。该检查只覆盖平地直行净空。车身转向、斜坡、寻路、落点预留和实际生产规则另验。

## 单文件三维预览

[webmodel.py](webmodel.py) 在 Blender 后台读取总装实例、六款 FBX 的三档网格、枢轴、法线、UV 和贴图。按 [T1 色板](../T1/foundry.py)与 [viewer.html](viewer.html) 生成独立的 `Builds/AtlasM1a/Gallery/Atlas-M1a-3D.html`。从源工程包解压根目录也可生成。预览页使用 WebGL 2，自带全部数据，离线打开即可。浏览器使用独立光照与 1024² 单通道 AO，呈现以 Unity 取景记录为准。原始 AO 保持 2048²。

```powershell
& $blender -b --factory-startup --python-exit-code 2 --python "$work/webmodel.py"
if ($LASTEXITCODE) { throw 'Web model failed' }
```

仅改三维页面布局时，可在此命令末尾加 `-- template` 复用 `Logs/AtlasM1a/Web` 缓存。改变模型后先保存 .blend，再导出 FBX 并烘焙 AO，运行不带缓存参数的命令。若调整行程或通道，同步检查 `viewer.html` 的部件变换与净空图注、`clearance.py` 以及 Unity 的表现组件。总装和单体均可拖动旋转、滚轮缩放、右键平移、双击复位。观察门洞和吊具时，模型面板的「放入 106」与「放入 111」保持参照车使用近档。

## 从编辑结果导出

**下面的导出会替换四款 Unity 资源。** 若仅精修已有造型，保存对应单体后运行该项的 `load export`。如果要从造型脚本重建源工程，先备份手工修订，再单独执行如 `-- 175 full source` 的参数。`site.py -- full source` 会重建总装。重建、回读导出、渲染分别启动后台进程。

```powershell
foreach ($id in 175,108,107,109) {
    & $blender -b --factory-startup --python-exit-code 2 --python "$work/workshop.py" -- $id load export *> "$logs/$id-final-export.log"
    if ($LASTEXITCODE) { throw "Export failed for $id" }
}
& $blender -b --factory-startup --python-exit-code 2 --python "$work/clearance.py" -- *> "$logs/clearance.log"
if ($LASTEXITCODE) { throw 'Check exported lanes' }
unity run . --log-file Logs/AtlasM1a/bind-final.log --no-tail --timeout 1200 -- -executeMethod RtsDemo.Editor.AtlasStructureGenerator.Generate
if ($LASTEXITCODE) { throw 'Unity rebind failed' }
```

[AtlasModelBuilder](../../../Assets/RtsDemo/Editor/AtlasModelBuilder.cs) 共用 T1 的材质规则，验证可读网格、分组名、原点和接地。`RTS Demo/Unit Art/Rebuild Atlas opening structures` 只生成这四款。游戏构建无需安装 Blender。`Resources/UnitAppearances` 仅接 107、108、109，`Resources/UnitArtStudies` 接 175。101 继续使用原身份。改动玩法 ID 前按 [Q435](../../../docs/gameplay/atlas/handoff.md#编号与价格复核) 重新核对迁移。

## Unity 检查

Unity 6000.7.0f1，Unity CLI 1.3.0。使用 Unity 插件的 `unity-cli.md`、`diagnostics-maintenance.md`、`common-workflows.md`、`integration-advanced.md` 和 `build-run-test.md` 核对命令与批处理。独立调用时由 CLI 独占打开项目。`RTS Demo/Unit Art/Preview` 的 `M1a · Opening site` 展示六件总装，`Atlas M1a` 分栏展示四款。`Simulation fit` 在分栏或单体中对现役建筑切换为目录尺寸，175 始终使用设计尺寸。

```powershell
$env:ATLAS_M1A_CAPTURE = (New-Item -ItemType Directory -Force -Path Builds/AtlasM1a/Checks).FullName
unity test . --mode EditMode --filter 'AtlasStructureArtTests;AtlasVehicleArtTests;UnitArtPreviewTests;FactionSilhouetteDecouplingTests;IntelPresentationTests;UnitCatalogAndVisualTests;StrategicZoomAndTacticalIconTests;HeightEligibilityTests;UnitPlacementTests;AmalgamPresentationTests;AtlasRosterAndUniversalFactoryTests;EconomyVisualTests;AtlasFactoryUpgradeTests;LatticeRosterAndPresentationTests' --output Builds/AtlasM1a/Checks/edit3.xml --timeout 1200 -- -logFile Logs/AtlasM1a/edit3.log
if ($LASTEXITCODE) { throw 'EditMode failed' }
unity test . --mode PlayMode --filter 'AtlasStructurePlayModeTests;AtlasVehiclePlayModeTests;LinebackerPlayModeTests;UnitMotionPlayModeTests;EngagementViewPlayModeTests;SpectatorSelectionPlayModeTests;SpectatorFollowPlayModeTests;UnitAppearancePlayModeTests;SpectatorHudPlayModeTests.CleanView' --output Builds/AtlasM1a/Checks/play.xml --timeout 1200 -- -logFile Logs/AtlasM1a/play.log
if ($LASTEXITCODE) { throw 'PlayMode failed' }
```

缩放测试会调用场景设置工具。复验后检查 `Spectator.unity` 和 `CoastSky.mat` 的自动序列化差异，保留已有手工改动。预览测试可导出 `editor.png` 和 `editor-site.png`。

## Windows 取景与正常构建

[AtlasM1aReview.cs](AtlasM1aReview.cs) 只参与取景包。使用单独的场景相机请求与 UI Toolkit 面板目标读取画面。摆拍使用普通 MeshRenderer 和场景透明材质显示接地阴影，真实对局沿用 Entities Graphics。对局阶段重新启动标准 1v1，只切换镜头与暂停状态。正常包构建前移除临时副本。

```powershell
$src = 'ArtSource/Atlas/M1a/AtlasM1aReview.cs'
$temp = 'Assets/AtlasM1aReview.cs'
if ((Test-Path -LiteralPath $temp) -or (Test-Path -LiteralPath "$temp.meta")) { throw 'Temporary path is occupied' }
Copy-Item -LiteralPath $src -Destination $temp
try {
    unity run . --log-file Logs/AtlasM1a/review-final.log --no-tail --timeout 1500 -- -executeMethod RtsDemo.Editor.WindowsStandaloneBuilder.Build -buildOutput Builds/AtlasM1a/Evidence/RTS_Demo.exe
    if ($LASTEXITCODE) { throw 'Review build failed' }
} finally {
    if ((Get-FileHash -LiteralPath $temp).Hash -eq (Get-FileHash -LiteralPath $src).Hash) {
        Remove-Item -LiteralPath $temp
        if (Test-Path -LiteralPath "$temp.meta") { Remove-Item -LiteralPath "$temp.meta" }
    }
}
if (Test-Path -LiteralPath $temp) { throw 'Inspect temporary copy' }
unity run . --log-file Logs/AtlasM1a/normal.log --no-tail --timeout 1500 -- -executeMethod RtsDemo.Editor.WindowsStandaloneBuilder.Build -buildOutput Builds/AtlasM1a/Windows/RTS_Demo.exe
if ($LASTEXITCODE) { throw 'Normal build failed' }
Get-FileHash 'Builds/AtlasM1a/*/*_Data/Managed/RtsDemo.Presentation.dll'
```

## 评审包

同一取景包分别运行 `all` 和 `movie`。使用空的 `Field`、`Orbit` 输出目录，避免混入旧画面和重复追加日志。录制四段无压缩视频共需约 6 GB。`publish.py` 使用 FFmpeg 编码，读取 Unity 导入日志的三角面数、项目色板与本次对局 Tick。若调整 AI、镜头或订单，应同步更新 [gallery.html](gallery.html) 的图注并人工复看。交付用的画面与记录放在 `Builds/AtlasM1a/Gallery`，可离线打开 `index.html`。

```powershell
$exe = [IO.Path]::GetFullPath('Builds/AtlasM1a/Evidence/RTS_Demo.exe')
foreach ($pass in 'all','movie') {
    $env:M1A_PASS = $pass
    $folder, $w, $h = if ($pass -eq 'all') { 'Field',2560,1440 } else { 'Orbit',1920,1080 }
    $env:M1A_STAGE = [IO.Path]::GetFullPath("Logs/AtlasM1a/$folder")
    if (Test-Path "$env:M1A_STAGE/record.txt") { throw "Use an empty directory for $folder" }
    New-Item -Type Directory -Force -Path $env:M1A_STAGE | Out-Null
    $playerArgs = @('-popupwindow','-screen-fullscreen','0','-screen-width',$w,'-screen-height',$h,'-logFile',"$env:M1A_STAGE/Player.log")
    $player = Start-Process -FilePath $exe -WindowStyle Hidden -ArgumentList $playerArgs -PassThru -Wait
    if ($player.ExitCode) { throw "Windows capture failed for $folder" }
}
python ArtSource/Atlas/M1a/publish.py assets film page evidence
if ($LASTEXITCODE) { throw 'Publish captures failed' }
& $blender -b --factory-startup --python-exit-code 2 --python "$work/webmodel.py"
if ($LASTEXITCODE) { throw 'Web model failed' }
python ArtSource/Atlas/M1a/publish.py bundle
if ($LASTEXITCODE) { throw 'Bundle failed' }
```

`assets` 还会将 36 张席位截图排列为[配色总览](../../../docs/replays/atlas/m1a/seats.jpg)。仅改网页可单独执行 `python ArtSource/Atlas/M1a/publish.py page bundle`。命令读取本机取景记录和已编码视频。`Builds` 与 `Logs` 属于本机输出。JPG、取景时间线与交接说明见 [docs/replays/atlas/m1a](../../../docs/replays/atlas/m1a/README.md)。
