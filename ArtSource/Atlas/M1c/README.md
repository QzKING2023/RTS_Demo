# Atlas M1c · 防御与探测工作间

[验收记录](../../../docs/replays/atlas/m1c/README.md) · [五系总装](../AtlasM1c.blend) · [沿岸总装](../AtlasM1cCoast.blend) · [模型与占地清单](catalog.py) · [Unity 生成器](../../../Assets/RtsDemo/Editor/AtlasDefenseGenerator.cs)

2026-12-16，Windows、Blender 5.3.1、Unity 6000.7.0f1 URP。单体和总装放在 `ArtSource/Atlas`。Unity 只接收 FBX、AO、Rig JSON、材质与绑定。设计者已验收五系 15 款及同屏比例。[定稿清单](../../../docs/replays/atlas/m1c/approved.sha256)与[送审清单](../../../docs/replays/atlas/m1c/review.sha256)逐字节一致，覆盖 17 份源工程及 45 份导出。

## 先打开源工程

完整解压源包，在包含 `ArtSource` 和 `Assets` 的根目录运行下列命令。总装依赖相对路径。单体可独立编辑。源包带前两批已定稿的参照件和脚本依赖，Unity 增量包只包含 M1c 及相关代码变更。本文中的项目文档和 C# 链接按完整仓库路径编写，使用 Unity 时需要原工程。

| ID | 文件夹前缀 | 造型脚本 | 三阶边长 | 水面 |
| --- | --- | --- | --- | --- |
| 145～147 | PointDefense | [ground.py](ground.py) | 2、2、3 | 可装浮台 |
| 148～150 | AirDefense | [air.py](air.py) | 1、2、2 | 可装浮台 |
| 151～153 | TorpedoTower | [marine.py](marine.py) | 2、2、3 | 仅水面，自带浮座 |
| 154～156 | RadarStation | [radar.py](radar.py) | 1、2、2 | 可装浮台 |
| 157～159 | SonarStation | [sonar.py](sonar.py) | 1、2、2 | 仅水面，自带浮座 |

以 145 为例，打开 [PointDefenseT1.blend](../PointDefenseT1/PointDefenseT1.blend)。按三档集合组织，同档可编辑的板件和倒角保留。每档分件的空对象记有 `role`，其子对象中的 `socket` 标记动作与特效挂点。常规视图只打开最高细节档。手改后保留三档相同的分件名称、父子关系、原点、挂点与材质编号。

## 后台复检

PowerShell 7 从根目录运行。后台进程从出厂配置启动，避免占用已打开的 Blender 会话。

```powershell
$blender = 'C:\Program Files\Blender Foundation\Blender 5.3\blender.exe'
$work = 'ArtSource/Atlas/M1c'
New-Item -ItemType Directory -Path 'Logs/AtlasM1c' -Force | Out-Null
function Invoke-AtlasM1cBlender {
    param([string] $ScriptName, [Parameter(ValueFromRemainingArguments)] [string[]] $Arguments)
    $parts = @($Arguments) + @('', '')
    $log = "Logs/AtlasM1c/$ScriptName-$($parts[0])-$($parts[1]).log"
    & $blender --background --factory-startup --python-exit-code 2 --python "$work/$ScriptName.py" -- @Arguments *> $log
    if ($LASTEXITCODE) { Get-Content -LiteralPath $log -Tail 30; throw "Blender failed. Check $log" }
    Select-String -Path $log -Pattern '^PASS|^CLEAR|^SAVED|^VIEW|^WEB|^FBX pass' | ForEach-Object Line
}
python -B "$work/publish.py" manifest
Invoke-AtlasM1cBlender geometry site
Invoke-AtlasM1cBlender studio 145 load
```

- [geometry.py](geometry.py) 的 `site` 参数先重开两个总装，再检查全部单体。可用 `Invoke-AtlasM1cBlender geometry 145 146 147` 只查指定单体。检查相对库、位置、格位、挂件安装偏移、三档网格、底面、枢轴、挂点、非退化三角形、法线和两套 UV。表中 `height` 与 `sweep` 分别是三档静态最高点和转动组件最大采样半径，单位为半占地宽。`collar gap` 按世界单位记录。
- 旋转每 5° 取样一次，摆动和升降沿行程取 21 个位置。用 BVH 检查相关表面，垂直区间完全分离时直接通过。接触面允许 0.00005 模型单位的共面误差，排除刻意穿入轮毂与套筒的固定接头。环带开口另按内接多边形边中点估计净距。这是姿态采样，未对所有连续姿态作数学证明。
- [layouts.py](layouts.py) 为 Blender 和离线三维页共用的格位表。`site` 共 15 个相对库，`coast` 共 18 个库，含 106、111 和 M1b 分件库。两图均保留原格距，沿岸图保留母厂前方两排。水域边界按整格放置。
- 单体以底面为 Z 零点，正面朝 −Y。导出时原点抬到一个模型单位，Unity 局部坐标在标准占地上缩放到边长的一半。每格宽 4/3 世界单位。自浮座的水线在底面上方 0.18 模型单位。通用浮台沿用 M1b 安装偏移。水面图请比对水线标记和 Windows 画面。

## 修改、导出与渲染

`load` 读取保存的源工程。`source` 按配方新建，遇到已有文件会停止。仅在明确需要从配方覆盖旧稿时使用 `source replace`，手改后始终用 `load`。例如空目录中生成首件用 `Invoke-AtlasM1cBlender studio 145 source`，重建一份新总装用 `Invoke-AtlasM1cBlender site site source`。

```powershell
# 手改一款后的导出与复检。export 写入当前项目的对应 Presentation 文件夹。
Invoke-AtlasM1cBlender studio 145 load export
Invoke-AtlasM1cBlender geometry 145

# 只渲染这一款的斜视图
Invoke-AtlasM1cBlender studio 145 load full render only hero

# 整批六视图、两份总装的斜视与俯视，以及八张对照
foreach ($id in 145..159) { Invoke-AtlasM1cBlender studio $id load full render views }
foreach ($key in 'site','coast') { Invoke-AtlasM1cBlender site $key load full render views }
foreach ($key in 'ground','air','marine','radar','sonar','power','water','pair') {
    Invoke-AtlasM1cBlender site $key full render
}
```

[studio.py](studio.py) 复用 T1 的材质、AO 烘焙与 FBX 回读，M1a 的工作间和 M1b 的分件基础函数。[castings.py](castings.py) 定义本批共用造型，[studio_support.py](studio_support.py) 输出挂点。UV0 用于 AO，UV1 携带材质编号与标志。FBX 每个分件按 `名称_0/1/2` 输出。Cycles 默认优先 OptiX，可追加 `cpu`。六视图保存在 `Logs/AtlasM1c/<模型名>`，最后一个角度改用 B1 姿态并隐藏站灯。该视角只作分件检查。运行与停机的同构图对照以 Windows 图集为准。

## Unity 与取景

以下步骤在完整项目执行。先确认工作区没有正在占用项目的 Editor。可在菜单 `RTS Demo → Unit Art → Rebuild Atlas defense studies` 执行绑定，或使用下方批处理。单纯查看模型无需重建。

```powershell
$checks = 'Builds/AtlasM1c/Checks'
New-Item -ItemType Directory -Path $checks -Force | Out-Null
unity run . --log-file Logs/AtlasM1c/rebind.log --no-tail --timeout 1800 -- -executeMethod RtsDemo.Editor.AtlasDefenseGenerator.Generate
unity test . --mode EditMode --output "$checks/art-final.xml" --filter 'AtlasDefenseArtTests;AtlasExpansionArtTests;AtlasStructureArtTests' --timeout 3600
unity test . --mode EditMode --output "$checks/all-edit.xml" --timeout 3600
unity test . --mode PlayMode --output "$checks/all-play.xml" --timeout 3600
```

`RTS Demo → Unit Art → Preview` 中选择 Atlas M1c 的五组之一。可并排或单独看三阶，切换 LOD、席位色和合法地表。雷达站、声呐站另有 Power。详情见[外观接入](../../../docs/unit-appearances.md)。三系塔与两系站的动作仅由预览驱动，普通对局不加载这些绑定。测试结束核对场景和材质，已有项目的场景重建测试会保存文件。

```powershell
& "$work/proof.ps1" -Step Evidence
& "$work/proof.ps1" -Step Capture -Pass all -Folder Field
& "$work/proof.ps1" -Step Capture -Pass lines -Folder Lines
& "$work/proof.ps1" -Step Capture -Pass movie -Folder Orbit
& "$work/proof.ps1" -Step Windows
```

[proof.ps1](proof.ps1) 只在构建 Evidence 时临时复制 [AtlasM1cReview.cs](AtlasM1cReview.cs)，构建结束清理本次创建的副本。Windows 为普通包。比较两包的表现层 DLL 摘要。采集目录须为新目录，避免覆盖先前取景。换名重拍后，先核对文件与记录再按 [publish.py](publish.py) 的路径归档。本次先录制 Field 和 Orbit，随后增加 Lines 补拍入口，保留不同构建标识。

- Field 在真实场景中摆放独立预览件，近景和战术预设使用观战相机，特写按网格范围取景。普通局另行启动默认 Twin Straits，种子 42，Atlas 对局。HUD 通过带深度的独立透明目标合成。Lines 单排比较同一系的三个独立 ID，避免整组超出近景。每个取景目录末行应为 `COMPLETE`。
- Orbit 取 15 段 1920 × 1080 RGB24，各 240 帧。每段固定距离，按运动采样确定画面边界，再逐帧复核留边。原始序列共约 22.4 GB，另需预留渲染、无损母版、原生包与评审包空间。

## 本地审阅与打包

先完成渲染、`geometry site`、Unity 构建与三组取景。使用 Python 3.11 以上、FFmpeg 与 ffprobe。视频字标使用 Windows 微软雅黑粗体。离线三维页使用 Blender 的 Python 打包，源包可独立重建此页。

```powershell
python -B "$work/publish.py" plates native
Invoke-AtlasM1cBlender web
python -B "$work/publish.py" masters film page
node "$work/check-review.cjs"
python -B "$work/publish.py" bundle
```

- `plates` 生成 90 张单体图和 12 张布局图，`native` 复制 286 张原生 PNG 并生成九色表。仓库内只保留有代表性的 JPEG 和记录。
- [web.py](web.py) 读三档 FBX 和 AO 数据，输出自包含的 `Builds/AtlasM1c/Gallery/Atlas-M1c-3D.html`。加载本地模型无需服务端。改模板后可用 `Invoke-AtlasM1cBlender web template` 复用本机缓存。三维页使用独立光照与 1024 预览 AO，交付纹理保留 2048。
- `masters` 将 RGB 序列无损归档，解码比对原始摘要。`film` 可从原始序列或已核对的 MKV 重出 MP4。修改过取景时，先将旧版视频和母版另存，避免误用。完整图集入口为 `Builds/AtlasM1c/Gallery/index.html`。
- 可选的 [check-review.cjs](check-review.cjs) 使用已安装的 Chrome 和可由 Node 解析的 `playwright-core`。验证离线链接、逐项载入、15 个点选、126 组布局与档位、停机和窄屏。可把解压后的 Gallery 路径作为首个参数。
- `manifest` 只读核对 M1a、M1b 和 M1c 三批定稿文件以及本批送审清单。`bundle` 先完成同一核对，再写出 Blender、Unity 增量、Review 三个 ZIP。每个包先校验再替换同名输出。`checksums` 更新本机包和主要入口的 `Builds/AtlasM1c/review.sha256`。该文件与仓库内的模型定稿清单分开保管。源包复检可用 `geometry site` 和 `web`，Unity 和 Windows 复现需要完整项目。

Unity CLI 本轮参考 `build-run-test.md`、`diagnostics-maintenance.md` 与 `integration-advanced.md`。控制台日志、测试 XML 和母版均放在本机工作目录下。
