# Atlas M1d · 战略设施工作间

[验收记录与八份单体](../../../docs/replays/atlas/m1d/README.md#单体与导出) · [四系总装](../AtlasM1d.blend) · [基地总装](../AtlasM1dBase.blend) · [三维页](../../../Builds/AtlasM1d/Gallery/Atlas-M1d-3D.html) · [Windows 图集](../../../Builds/AtlasM1d/Gallery/index.html)

2026-12-16，Blender 5.3.1，Unity 6000.7.0f1 URP。设计者已确认八款建筑和同屏比例，按送审版定稿。160～167 仅作独立陆地预览。查看已有模型不需要执行下面的生成步骤。保留 [M1a](../M1a/README.md)、[M1b](../M1b/README.md)、[M1c](../M1c/README.md)、[T1](../T1/README.md) 的目录结构，沿用其中的材质、AO、导出、构图、回读和 WebGL 代码。

## 选取要改的模型

| ID | T2 / T3 目录 | 造型脚本 | 边长（格） | 独立活动件 |
| --- | --- | --- | --- | --- |
| 160、161 | LongRangeT2 / LongRangeT3 | [arc.py](arc.py) | 3 / 5 | Crown、Spine |
| 162、163 | MissileSilo / StrategicSilo | [vault.py](vault.py) | 3 / 5 | West、East |
| 164、165 | MissileDefenseT2 / MissileDefenseT3 | [sentinel.py](sentinel.py) | 2 / 3 | Lantern |
| 166、167 | ShieldGeneratorT2 / ShieldGeneratorT3 | [halo.py](halo.py) | 2 / 3 | Halo |

打开 `ArtSource/Atlas/<名称>/<名称>.blend`。默认显示 LOD 0，另两档在各自的集合中。保留三档同名的 `role` 空对象、局部原点、父子关系、子挂点 `socket`、14 种材质编号及底面。单体以半占地宽为单位，Blender 为 Z 向上、−Y 向前，地面 Z 为 0。两份总装通过相对路径链接单体，按 4/3 世界单位一格缩放。导出后 Unity 底面为 −1，UV0 用于 AO，UV1 携带材质与标志。灯件 Beacon 可单独隐藏。

## 只读复查

在项目根目录使用 PowerShell 7，Python 3.11 或更高版本。后台 Blender 使用独立出厂配置。

```powershell
$ErrorActionPreference='Stop'
$blender='C:\Program Files\Blender Foundation\Blender 5.3\blender.exe'
New-Item -ItemType Directory -Path 'Logs/AtlasM1d' -Force | Out-Null
function Invoke-AtlasM1dBlender {
    param([string] $ScriptName, [Parameter(ValueFromRemainingArguments)] [string[]] $Arguments)
    $parts = @($Arguments) + @('', '')
    $log = "Logs/AtlasM1d/$ScriptName-$($parts[0])-$($parts[1])-$($parts[2]).log"
    & $blender --background --factory-startup --python-exit-code 2 --python "ArtSource/Atlas/M1d/$ScriptName.py" -- @Arguments *> $log
    if ($LASTEXITCODE) { Get-Content -LiteralPath $log -Tail 26; throw "Blender failed. Check $log" }
    Select-String -Path $log -Pattern '^PASS|^ENVELOPE|^CLEAR|^SAVED|^VIEW|^WEB|^FBX pass|^Detail|^DONE|^CHECKED' | ForEach-Object Line
}
python ArtSource/Atlas/M1d/checksums.py
Invoke-AtlasM1dBlender verify site
```

[checksums.py](checksums.py) 核对三批既有定稿和 M1d 的 [34 份定稿文件](../../../docs/replays/atlas/m1d/approved.sha256)，并检查[送审清单](../../../docs/replays/atlas/m1d/review.sha256)与定稿清单逐字节一致。[verify.py](verify.py) 加 `site` 重开两份总装、检查 [layouts.py](layouts.py) 格位并逐款回读。[检查输出](../../../docs/replays/atlas/m1d/clearance.txt)中高度和行程按半占地宽记录。三档都检查三角形、法线、两套 UV、分件、枢轴、挂点与姿态。旋转间隔 5°，俯仰和滑动各 21 个位置，贴合面留有 0.00005 个模型单位的误差，刻意嵌入的转轴接头不参与相交判断。单独复查例如 `Invoke-AtlasM1dBlender verify 166 167`。

## 返修与渲染

本批原件已封存。下列返修与重导步骤用于独立副本。保留原件和定稿清单，外观改动单独送审。

[make.py](make.py) 的 `load` 读取现有单体。省略 `load` 时按脚本在内存中搭建模型。`source` 仅新建源文件，写回已有文件还要显式加 `replace`，会覆盖手工修改。手改后用 `load`。同样的保护适用于 [assemble.py](assemble.py) 的 `site`、`base` 两份总装。其余布局直接链接现有单体。

```powershell
# 快速查看。去掉 load 可先试新脚本的造型，不写入源工程。
Invoke-AtlasM1dBlender make 167 load render only hero
# 只在需要更新 Unity 导出时运行。写入对应的 FBX、2048 AO 和 Rig JSON。
Invoke-AtlasM1dBlender make 167 load export
Invoke-AtlasM1dBlender verify 167
```

以下重出所有送审静帧。日常只执行受改动影响的款式和同屏布局。默认尝试 OptiX，可在参数末尾加 `cpu`。单体 `only` 支持 `hero side plan rear`。

```powershell
foreach ($id in 160..167) { Invoke-AtlasM1dBlender make $id load full render only hero }
foreach ($key in 'site','base') { Invoke-AtlasM1dBlender assemble $key load full render views }
foreach ($key in 'scale','arc','vault','sentinel','halo','power') { Invoke-AtlasM1dBlender assemble $key full render }
Invoke-AtlasM1dBlender verify site
(Select-String '^PASS' -Path Logs/AtlasM1d/verify-site--.log).Line | Set-Content docs/replays/atlas/m1d/clearance.txt -Encoding utf8NoBOM
```

## Unity 独立预览

[生成器](../../../Assets/RtsDemo/Editor/AtlasStrategicGenerator.cs) 生成 `Resources/UnitArtStudies/160` 至 `167`。在菜单 `RTS Demo → Unit Art → Preview` 打开四组 Atlas M1d。分栏独立取景，统一比例看总装。重建可用 `Rebuild Atlas strategic studies`，或在没有打开同一项目的编辑器时运行以下命令。Unity CLI 1.3.0 本轮参考 `unity-cli.md`、`references/build-run-test.md`、`references/integration-advanced.md`、`references/diagnostics-maintenance.md` 和 `references/common-workflows.md`。

```powershell
unity status --project-path . --format json
unity run . --log-file Logs/AtlasM1d/bind.log --no-tail --timeout 1500 -- -executeMethod RtsDemo.Editor.AtlasStrategicGenerator.Generate
if ($LASTEXITCODE) { throw 'Check bind.log' }
New-Item -ItemType Directory -Path 'Builds/AtlasM1d/Checks' -Force | Out-Null
unity test . --mode EditMode --output Builds/AtlasM1d/Checks/art.xml --filter 'AtlasStrategicArtTests;AtlasDefenseArtTests;AtlasExpansionArtTests;AtlasStructureArtTests;AtlasVehicleArtTests' --timeout 1800 -- -logFile Logs/AtlasM1d/edit.log
if ($LASTEXITCODE) { throw 'Check edit.log and art.xml' }
```

[proof.ps1](proof.ps1) 在专用取景构建时临时复制 [AtlasM1dReview.cs](AtlasM1dReview.cs)，退出时清理该副本和元数据。脚本不修改场景、项目宏或普通构建。使用同一份专用程序取两种宽高比。每次指定新的输出目录，保留以前的原图和日志。

```powershell
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$wide = "Field-$stamp"
$standard = "Square-$stamp"
& ArtSource/Atlas/M1d/proof.ps1 -Step Evidence
& ArtSource/Atlas/M1d/proof.ps1 -Step Capture -Folder $wide
& ArtSource/Atlas/M1d/proof.ps1 -Step Capture -Folder $standard -FourThree
```

## 生成本机预览

[web.py](web.py) 从 FBX 打包三档网格和预览 AO，嵌入 [viewer.html](viewer.html)。替换模型后重新运行 `web`。只改网页样式可用 `web template` 复用现有数据。[publish.py](publish.py) 使用 FFmpeg 从原始取景和 Blender 渲染生成 [gallery.html](gallery.html) 对应的图集、缩略图与项目内 JPG。已有总装 JPG 时可单独运行 `web`，无需先制作图集。

```powershell
python ArtSource/Atlas/M1d/publish.py --wide "Logs/AtlasM1d/$wide" --standard "Logs/AtlasM1d/$standard"
if ($LASTEXITCODE) { throw 'Check gallery inputs' }
Invoke-AtlasM1dBlender web
# 可选复查。要求 Chrome 及 Node 可解析 playwright-core。
node ArtSource/Atlas/M1d/check-review.cjs
```

本轮取景源目录为 `Logs/AtlasM1d/Field2`、`Logs/AtlasM1d/Field43`。生成物在 `Builds/AtlasM1d/Gallery`。三维 HTML 可单独打开，图集需保留同目录下的图片与记录。

## 定稿包

在完整工作区运行 `python ArtSource/Atlas/M1d/bundle.py`。脚本只读核对 M1a～M1d 定稿，使用本轮实际采用的图集与三维页，复核压缩内容后输出[本机包校验](../../../Builds/AtlasM1d/review.sha256)。打包不重建模型或渲染，也不改写仓库内的定稿清单。

- [离线评审包](../../../Builds/AtlasM1d/Atlas-M1d-Review.zip)解压后打开 `Gallery/index.html`，可独立使用。
- [Blender 源包](../../../Builds/AtlasM1d/Atlas-M1d-Blender.zip)包含 M1d 建模脚本、依赖、调色板及四批定稿参照件。保持相对路径可运行 `checksums.py`、`verify site` 和 `web`。文中指向项目文档、Unity 和本机评审结果的链接按完整工作区编写。
- [Unity 增量包](../../../Builds/AtlasM1d/Atlas-M1d-Unity.zip)适用于已接入 T1 和 M1a～M1c 的同一工程基线。八个独立预览各自包含 FBX、AO、Rig、材质和 Prefab。增量中六份 C# 文件有三份是既有代码，迁移前先对照改动。
