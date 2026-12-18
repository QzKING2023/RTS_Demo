# Atlas T1 · 四款新车与五车总装

[本批评审与证据](../../../docs/replays/atlas/batch0/README.md) · [Atlas 交接](../../../docs/atlas-modeling.md) · [111 原制作流程](../Linebacker/README.md) · [Unity 接入](../../../docs/unit-appearances.md)

## 打开工程

在 Blender 5.3.1 中打开 [AtlasT1.blend](../AtlasT1.blend)，即可查看五款原比例编队。场景中五个集合实例用相对路径引用单体，均为 1 倍缩放。编辑单体后重载关联库即可更新总装。单独迁移可解压 [Blender 源工程包](../../../Builds/AtlasT1/Atlas-T1-Blender.zip)，保留根文件和五个子目录的相对位置。源工程不依赖 Unity，重新执行生成脚本需要仓库中的 Palette。

| 车型 | 可编辑场景 | 造型脚本 | 导出分组 |
| --- | --- | --- | --- |
| 113 Surveyor | [Surveyor.blend](../Surveyor/Surveyor.blend) | [surveyor.py](surveyor.py) | Frame、Hull、Fore、Aft、Mast、Eye |
| 123 Lobber | [Lobber.blend](../Lobber/Lobber.blend) | [lobber.py](lobber.py) | Frame、Hull、Yoke、Pod |
| 124 Skipper | [Skipper.blend](../Skipper/Skipper.blend) | [skipper.py](skipper.py) | Frame、Hull、Fore、Middle、Aft、Crown、Port、Starboard |
| 106 Engineer | [Engineer.blend](../Engineer/Engineer.blend) | [engineer.py](engineer.py) | Frame、Hull、Lift、Reach、Grab、Left、Right |
| 111 Linebacker | [Linebacker.blend](../Linebacker/Linebacker.blend) | [首件说明](../Linebacker/README.md) | 沿用已验收源工程 |

[foundry.py](foundry.py) 负责共用切角、板件、倒角、材质、识别标记和枢轴。每个单体场景都有三个细节集合，默认可见近景源件，灯光、相机与地台单列。建模时前向 −Y、地面 Z = 0，长度单位是底盘半径。手改时保留集合 `detail`、枢轴 `role`、涂层 `paint` 属性与父子关系。需导出的网格直接挂在相应枢轴下。

## 从现有场景复检

在仓库根目录用 PowerShell 运行。`load` 读取磁盘上的工程。`pack` 检查分件和三角面，不会写入 Unity。`render full views` 输出 2400 × 1800 的正面、侧面、俯视、两张斜视与换姿图，目录为 `Logs/AtlasT1/<车型>`。单车使用 Cycles 64 采样，实测 RTX 5070 Laptop 的 OptiX。加 `cpu` 可走 CPU。

```powershell
$blender = 'C:\Program Files\Blender Foundation\Blender 5.3\blender.exe'
$workshop = 'ArtSource/Atlas/T1/workshop.py'
foreach ($id in 113, 123, 124, 106) {
    & $blender -b --factory-startup --python-exit-code 2 --python $workshop -- $id load pack
    if ($LASTEXITCODE) { throw "Pack check failed for $id" }
    & $blender -b --factory-startup --python-exit-code 2 --python $workshop -- $id load render full views
    if ($LASTEXITCODE) { throw "Render failed for $id" }
}
& $blender -b --factory-startup --python-exit-code 2 --python ArtSource/Atlas/T1/parade.py -- render cpu full views
```

[parade.py](parade.py) 读取五个近景集合，用正交相机输出 `Logs/AtlasT1/Parade` 的合照、横排、俯视和侧视。大图采用 48 采样、1024 分块与 8 个 CPU 线程。单独补侧视可在最后加 `profile-only`。

### 123、124 新旧对照

[compare.py](compare.py) 用同一正交机位、相同缩放与成对布光链接两版近景集合。第一个参数指向修订前的 Atlas 源工程目录，包含 `Lobber/Lobber.blend` 和 `Skipper/Skipper.blend`。本机已保留[旧源工程包](../../../Logs/AtlasT1/Proportion/before/Atlas-T1-Blender.zip)。脚本只读关联库，去掉 `full` 可先看草图。

```powershell
& $blender -b --factory-startup --python-exit-code 2 --python ArtSource/Atlas/T1/compare.py -- Logs/AtlasT1/Proportion/before/ArtSource/Atlas full
```

视频中的旧版也要用当前 [AtlasT1Review.cs](AtlasT1Review.cs) 重拍。两版的轨道参数按同一车型固定。相机绕到车尾时逐渐抬高取景中心并拉远，脚本逐帧计算可见分件投影到画面四边的最小余量，记入 `record.txt`。本机另用一份独立工程副本保留修订前的两组 FBX、AO 和 Prefab，运行同样的 `movie` 取景流程。[旧版重拍目录](../../../Logs/AtlasT1/Proportion/PreviousMotion)保留 123、124 的单车视频。初版图鉴中 123 的镜头距离不同。

**重建和导出会覆盖对应资产。** 如需从脚本完全重建某一单体，单独执行 `-- 113 full source` 等参数，生成同名 `.blend`，手工修订请先另存。重建总装时给 `parade.py` 加 `source`。下面的 `load export` 则从保存过的源工程导出，保留手工造型。它在独立后台进程里合批和回读，不能与生成源文件混用。

```powershell
foreach ($id in 113, 123, 124, 106) {
    & $blender -b --factory-startup --python-exit-code 2 --python $workshop -- $id load export
    if ($LASTEXITCODE) { throw "Export failed for $id" }
}
unity run . --log-file Logs/AtlasT1/reimport.log --no-tail -- -executeMethod RtsDemo.Editor.AtlasT1Generator.Generate
```

[packing.py](packing.py) 在各刚性分组内合并网格，剔除被埋的面，保留关键轮廓与材质分区。近景 UV0 用于每车一张 2048² AO，第二套 UV 对应色板和边缘标记。导出中心移至身体原点，Unity 内 +Z 向前、+Y 向上，三档接地位置均为局部 Y = −1。FBX 只包含网格，命名为 `分组_0`、`分组_1`、`分组_2`。回读核对三角面数、局部原点、尺寸和几何数据。

[AtlasT1Generator](../../../Assets/RtsDemo/Editor/AtlasT1Generator.cs) 读取 `Assets/RtsDemo/Presentation/<车型>` 中的 FBX 和 AO，复用现有 111 着色器与 Paints 色板，保存各自材质、三档网格引用、动作分件与 Prefab。编辑器菜单 `RTS Demo/Unit Art/Rebuild Atlas T1 vehicles` 可重新绑定。正常打开、运行和构建项目只需要 Unity 侧资源与 `.meta`。

## Unity 检查

在 `RTS Demo/Unit Art/Preview` 中选择 `Atlas T1` 或单款。113、106 在 `Resources/UnitAppearances`，123、124 在 `Resources/UnitArtStudies`。预览中的两款新 ID 按 111 显示半径对照，不写入玩法目录。106 的展开姿态是展示用动作。已运行 Unity 6000.7.0f1 配合 unity CLI 1.3.0，命令依照 `unity-cli.md` 和 `build-run-test.md`。

```powershell
$env:ATLAS_T1_CAPTURE = [IO.Path]::GetFullPath('Builds/AtlasT1/Checks')
New-Item -ItemType Directory -Force $env:ATLAS_T1_CAPTURE | Out-Null
unity test . --mode EditMode --filter 'AtlasVehicleArtTests;UnitArtPreviewTests;FactionSilhouetteDecouplingTests;IntelPresentationTests;UnitCatalogAndVisualTests;StrategicZoomAndTacticalIconTests;HeightEligibilityTests;UnitPlacementTests;AmalgamPresentationTests' --output Builds/AtlasT1/Checks/recheckEdit.xml
unity test . --mode PlayMode --filter 'AtlasVehiclePlayModeTests;LinebackerPlayModeTests;UnitMotionPlayModeTests;EngagementViewPlayModeTests;SpectatorSelectionPlayModeTests;SpectatorFollowPlayModeTests;UnitAppearancePlayModeTests;SpectatorHudPlayModeTests.CleanView' --output Builds/AtlasT1/Checks/recheckPlay.xml
```

## Windows 取景与打包

[AtlasT1Review.cs](AtlasT1Review.cs) 为本机取景脚本。取景包临时编译此脚本，正常包构建前移除临时副本。执行时项目应可由 Unity CLI 独占打开。下例使用 PowerShell 7，从仓库根目录执行，先完成上面的预览测试。构建与正常启动检查彼此独立。

```powershell
$src = 'ArtSource/Atlas/T1/AtlasT1Review.cs'
$temp = 'Assets/AtlasT1Review.cs'
if ((Test-Path -LiteralPath $temp) -or (Test-Path -LiteralPath "$temp.meta")) { throw 'Temporary path already occupied' }
Copy-Item -LiteralPath $src -Destination $temp
try {
    unity run . --log-file Logs/AtlasT1/review.log --no-tail -- -executeMethod RtsDemo.Editor.WindowsStandaloneBuilder.Build -buildOutput Builds/AtlasT1/Evidence/RTS_Demo.exe
    if ($LASTEXITCODE) { throw 'Review build failed' }
} finally {
    if ((Get-FileHash -LiteralPath $temp).Hash -eq (Get-FileHash -LiteralPath $src).Hash) {
        Remove-Item -LiteralPath $temp
        if (Test-Path -LiteralPath "$temp.meta") { Remove-Item -LiteralPath "$temp.meta" }
    }
}
if (Test-Path -LiteralPath $temp) { throw 'Check temporary copy before building the normal player' }
unity run . --log-file Logs/AtlasT1/normal.log --no-tail -- -executeMethod RtsDemo.Editor.WindowsStandaloneBuilder.Build -buildOutput Builds/AtlasT1/Windows/RTS_Demo.exe
```

`ATLAS_PASS=all` 会按顺序采集五车静态预览、额外开局单位组成的受控编队和普通 1v1 出兵。`movie` 另存五段 1920 × 1080、RGB24、每段 240 帧的原始数据，合计约 7.46 GB。使用空输出目录以免混入以前的记录。以下示例假定 111 原六视图位于 `Builds/Atlas111/Gallery`，也可以向 [publish.py](publish.py) 传入 `--reference` 指定其他目录。

```powershell
$exe = [IO.Path]::GetFullPath('Builds/AtlasT1/Evidence/RTS_Demo.exe')
foreach ($pass in 'all', 'movie') {
    $env:ATLAS_PASS = $pass
    $folder, $w, $h = if ($pass -eq 'all') { 'NewStills', 2560, 1440 } else { 'NewMotion', 1920, 1080 }
    $env:ATLAS_STAGE = [IO.Path]::GetFullPath("Logs/AtlasT1/$folder")
    New-Item -ItemType Directory -Force $env:ATLAS_STAGE | Out-Null
    $playerArgs = @('-popupwindow', '-screen-fullscreen', '0', '-screen-width', $w, '-screen-height', $h, '-logFile', "$env:ATLAS_STAGE/Player.log")
    $player = Start-Process -FilePath $exe -WindowStyle Hidden -ArgumentList $playerArgs -PassThru -Wait
    if ($player.ExitCode -ne 0) { throw "Capture failed for $pass" }
}
Remove-Item Env:ATLAS_PASS, Env:ATLAS_STAGE
python ArtSource/Atlas/T1/publish.py --native Logs/AtlasT1/NewStills --motion Logs/AtlasT1/NewMotion --previous Logs/AtlasT1/Proportion/PreviousMotion --encode --docs --zip
```

打包工具使用本机 Python 3 和 FFmpeg。`--encode` 编码单车 MP4、四车同步、修订前后同步与 32 秒串联。`--previous` 指向同机位旧版的 `123.rgb`、`124.rgb` 或对应 MP4 所在目录。`--mosaic` 单独重做两段 4K 同步影片。`--docs` 刷新仓库缩略图，`--zip` 打包图鉴和独立 Blender 工程并校验 CRC。若已有新旧对照 PNG 和七段编码好的影片，省略 `--encode` 即可重建网页。取景日志需出现 `COMPLETE`，普通对局应另核对 `DELIVERED`、两种距离与席位卡片。版本或出兵时间有变化时同步更新 [gallery.html](gallery.html) 中的说明和评审记录。
