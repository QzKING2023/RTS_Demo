# Blender 建模与 Unity 交接

[Atlas 批次与启动提示词](../atlas-modeling.md#新会话入口) · [美术规范](../art-bible.md) · [ADR-0013](../adr/0013-unit-presentation-assets.md) · [外观接入](../unit-appearances.md)

## 快速送审

**2026-12-16 起，所有阵营的新建模型、精修和返工统一采用方案 B。** 保持原有建模精度和资产交付标准。首件或一组模型的轮廓、比例已能判断时，立即在当前会话发出可打开的预览，标明 ID、版本、改动和待补项。设计者可以边看边反馈，无需等整批做完、测试结束或压缩包生成。

**Atlas** 按[分批建模工作流](atlas-blender.md)执行。[移动单位第 3 批舰艇](atlas-blender.md#第-3-批试行)试用 Arachne CLI 做造型与局部修改。其他批次沿用常驻 Blender MCP。设计者确认具体 ID 和造型版本后，从对应快照交给 `bpy` 精修，各款独立推进。保留同比例对照、下方交付检查与 Unity 实机验收。

### 送审材料

- **先给设计者看**　优先发可点选、旋转的三维评审页和同比例总装图。若单体预览先就绪，先发单体，随后补齐三维页和同屏对照。确认所发链接能打开、模型可见即可。
- **本批补齐**　用 Windows URP 取景包保留 55° 近景和 65° 战术距离原生画面，可按系列同屏取景。抽查有代表性的席位色和关键姿态。实机图就绪后直接补发，注明独立预览或实战来源。
- **按需制作**　设计者需要或某处细节难以判断时，再补单体高清六视图、完整九色图、单体或同步环绕视频。完整评审压缩包在设计者确认定稿后制作，收录本次实际采用的材料。

### 按改动范围验证

| 阶段 | 做什么 | 何时做 |
| --- | --- | --- |
| 造型迭代 | 快速看轮廓、材质、比例、接地和明显穿插。修改后优先给出同角度对照 | 每轮只看改动处，收到反馈优先修订 |
| 建模送审 | 按[正式资产交接](#正式资产交接)逐款检查三档 LOD、FBX 回读、法线、UV、AO、分件、枢轴、挂点及必要净空。核对 Unity 导入、Prefab、稳定 ID、席位色和预览目录隔离 | 首次预览发出后可继续检查。每批合并跑一次相关美术 EditMode，修订后只复查受影响项 |
| 实战接入 | 按[外观接入](../unit-appearances.md#实战动作检查范围)跑相关 PlayMode，检查动作、选取、缩放和观察权限。纯外观变更按同配置、同种子比对模拟摘要 | 接入或修改实战外观、共享运行时代码时，覆盖受影响的现役模型 |
| 集成交付 | 全量 EditMode / PlayMode、普通 Windows 构建和完整 AI 对局 | 集成或交付里程碑按原验收范围执行，纯预览批次跳过 |

保留历次定稿文件与清单。复用旧工作间时，单独生成预览，避开依赖全套截图、视频和对局记录的打包步骤。下方本机记录和旧批次命令仅供复现。

- 换机、升级或遇到异常时才复检 Blender、GPU 和基础导出。制作管线变更或正式迁移时才从解压包批量重导比对。
- 三维页日常抽查点选和旋转，交互或布局逻辑变化时再扩大覆盖。制作视频时检查编码、时长和代表帧，省去逐帧无损哈希比对。
- 每批合并一份简短交接，分开记录设计者意见、已做检查和待验证项。只对设计者明确确认的版本标记建模验收通过。后续修复若改变可见效果，重新送审受影响部分。

## 检查 MCP 场景

以下步骤用于采用 Blender MCP 的工作。第 3 批舰艇的首轮造型从 [Arachne 工作台](atlas-blender.md#第-3-批试行)开始。

新会话先查可用工具和本批工作文件。2026-12-17 本机验证使用 Blender 5.3.1 与 Blender Lab MCP 的独立后台实例，实验进程已关闭。新任务需要实际连通，不能沿用旧端口或假定插件已全局启用。

1. 用 `execute_blender_code` 运行下方只读查询，核对 PID、文件路径和场景，确认是预期工作副本。新建未保存文件的路径为空，须与本次启动的 PID 核对。小场景可再用 `get_objects_summary` 看层级，大场景只取目标分件。
2. 连接到别人的场景、存在来源不明的未保存改动或无法确认归属时，另开独立实例。不要在该场景清空、切文件或保存。只关闭本任务启动的进程。
3. 编辑和预览复用同一实例。掉线后先检查磁盘快照与现场版本，避免重复应用上一次修改。MCP 暂不可用时，注明原因，用常驻 `bpy` 或后台读取上次快照做增量修改，沿用同一送审、确认和交接规则。

```python
import bpy, os
result = dict(pid=os.getpid(), file=bpy.data.filepath, dirty=bpy.data.is_dirty,
              scene=bpy.context.scene.name, objects=len(bpy.context.scene.objects))
```

<details>
<summary>没有预配置连接时，复用本机验证过的 Blender Lab 方式</summary>

以下仅供搭建专用实例。已连通时直接复用。使用 [Blender Lab 的 blender_mcp](https://projects.blender.org/lab/blender_mcp) 配套扩展与 Python 服务。本机验证组合为扩展 1.0.0、Python 包 `blender-mcp` 1.0.2。只在可信本机环境执行经过检查的代码。

1. 在独立进程环境将 `BLENDER_USER_RESOURCES` 指向专用目录，把 `BLENDER_USER_CONFIG`、`BLENDER_USER_EXTENSIONS`、`BLENDER_USER_SCRIPTS`、`BLENDER_USER_DATAFILES` 分别指向其中的 `config`、`extensions`、`scripts`、`datafiles`。不改日常 Blender 配置。下列命令均在此环境运行。
2. 若扩展未启用，用 `blender --background --command extension build --source-dir <源码>/addon/blender_mcp_addon --output-filepath <工作目录>/mcp.zip` 构建，再用 `blender --background --command extension install-file -r user_default -e <工作目录>/mcp.zip` 启用。在独立 Python 环境用 `python -m pip install <源码>/mcp` 安装配套服务。命令中的 `blender` 和 `python` 分别替换为下方 Blender 及虚拟环境解释器的完整路径。
3. 选一个空闲本机端口，后台启动 `blender --background --online-mode --disable-autoexec --command blender_mcp --host 127.0.0.1 --port <端口>`。记录 PID。让 MCP 客户端通过 stdio 启动 `python -m blmcp`，给这个子进程传入 `BLENDER_MCP_HOST=127.0.0.1` 与相同的 `BLENDER_MCP_PORT`。不要向局域网开放端口。
4. 若当前会话没有注册该工具，可用 Python MCP SDK 的 `stdio_client` 和 `ClientSession` 接入。将上方只读查询存成字符串 `probe`，依次调用 `initialize()`、`list_tools()` 和 `call_tool("execute_blender_code", {"code": probe})`。本机 SDK 1.30.0 的响应中，先查 `isError` 和 `structuredContent["status"]`，成功时从 `structuredContent["result"]` 取 PID、路径等。核对后再改模型。每批按需启动，换会话从文件恢复。

</details>

## 本机记录

2026-12-15 在 Windows 上实测 Blender 5.3.1，路径为 `C:\Program Files\Blender Foundation\Blender 5.3\blender.exe`。单独使用后台 `bpy` 时，直接使用完整路径，无需预先打开界面、修改 PATH 或安装额外插件。Blender MCP 的连接另见[场景检查](#检查-mcp-场景)。

已验证多部件建模、倒角、Principled BSDF 材质、保存及重新打开 .blend、Cycles 使用 RTX 5070 Laptop GPU 的 OptiX 渲染彩色 PNG。测试件导出 FBX、GLB 后分别在 Blender 回读，各有 14 个网格。探测 HIP 时的警告未影响这次 OptiX 输出。仅设置材质的 diffuse_color 时首图呈灰白，改用节点 Base Color 后复验正常。

以上为本机测试件记录。**正式资产首例**见 [111 Linebacker](../replays/atlas/111/README.md)和[可复现脚本](../../ArtSource/Atlas/Linebacker/README.md)。已验证独立后台生成、Cycles AO 烘焙、十二个局部网格回读、Unity 三档导入、Windows 原生预览和普通对局出兵。观战按可见网格拾取，FBX 导入需开启 Read/Write。动作由 Unity 驱动，未验证 Blender 动画导入或当前打开的 GUI 会话控制。换机或升级后先查路径和版本，按需复检。无需依赖上次的临时目录。

[Atlas 第 0 批](../replays/atlas/batch0/README.md)补齐 113、123、124、106。参照[工作间说明](../../ArtSource/Atlas/T1/README.md)从已有 `.blend` 读取、预览或导出。生成源文件、读入后导出、渲染分开执行，避免覆盖手工修订。[五车总装](../../ArtSource/Atlas/AtlasT1.blend)用相对路径引用五个单体，迁移时保留文件夹结构。大幅合照已验证 Cycles CPU 分块渲染。Windows 后台取证可向独立 RenderTexture 提交 URP 相机请求，UI Toolkit 的目标需要深度和模板缓冲，逐帧清除。验收前打开图像检查内容。

[Atlas M1a](../replays/atlas/m1a/README.md) 的[六件总装](../../ArtSource/Atlas/AtlasM1a.blend)链接四栋建筑和 106、111。参照[工作间说明](../../ArtSource/Atlas/M1a/README.md)运行 `check_site.py` 检查相对引用、枢轴与占地，运行 `clearance.py` 检查三档导出净空。单体按半占地宽归一，设计总装按 4/3 世界单位一格缩放。C0 现役建筑沿用模拟尺寸。独立摆拍用普通 MeshRenderer 时，接地阴影使用兼容普通渲染器的场景透明材质，直接套用 Entities Graphics 专用材质会显示品红。实战按原有实体管线显示阴影。

[Atlas M1b](../replays/atlas/m1b/README.md) 的[扩张总装](../../ArtSource/Atlas/AtlasM1b.blend)和[升阶总装](../../ArtSource/Atlas/AtlasM1bUpgrades.blend)沿用 M1a 比例。按[工作间步骤](../../ArtSource/Atlas/M1b/README.md)运行 `verify.py`，可在仓库或解压后的源包内复检链接库、占地、挂点、FBX 净空和机构行程。分件板导出时还原安装位，单独烘焙各件遮蔽，防止互斥挂件相互污染。三维审阅页与静帧共用矿区布局坐标。

[Atlas M1c](../replays/atlas/m1c/README.md) 的[五系总装](../../ArtSource/Atlas/AtlasM1c.blend)与[沿岸总装](../../ArtSource/Atlas/AtlasM1cCoast.blend)分别使用 15 和 18 个相对链接库。按[工作间说明](../../ArtSource/Atlas/M1c/README.md)运行 `geometry.py`，复检占地格、分件层级、三档 FBX 及姿态采样。六座水上专用设施自带浮座，按水线挂点入水。其余九座在水上复用 M1b 浮台。比例、剪影和灯件可在三维页检查，实际场景光照和水线以 Windows 画面为准。

[Atlas M1d](../replays/atlas/m1d/README.md) 的[四系总装](../../ArtSource/Atlas/AtlasM1d.blend)与[基地总装](../../ArtSource/Atlas/AtlasM1dBase.blend)分别使用 8 和 11 个相对链接库。按[工作间说明](../../ArtSource/Atlas/M1d/README.md)运行 `checksums.py` 核对四批定稿，运行 `verify site` 检查八款三档网格与总装。大型建筑超出原生近景时保留原图，另标明拉远或其他宽高比的完整取景。M1d 的 `bundle.py` 直接收录本轮实际采用的材料。

## 后台复检

以下整段可在 PowerShell 运行。它只在新临时目录创建文件。使用出厂启动配置，脚本异常返回非零退出码。示例验证基础渲染和 FBX 回读，使用 CPU 以便跨机器运行。

```powershell
$blender = 'C:\Program Files\Blender Foundation\Blender 5.3\blender.exe'
if (!(Test-Path -LiteralPath $blender)) {
    Get-ChildItem 'C:\Program Files\Blender Foundation' -Filter blender.exe -Recurse
    throw 'Update $blender to match the installed version.'
}
& $blender --version
$outDir = (New-Item -ItemType Directory -Path (Join-Path $env:TEMP ("AtlasCheck-" + [guid]::NewGuid()))).FullName
$scriptPath = Join-Path $outDir 'check.py'
@'
import bpy
from pathlib import Path
root = Path(__file__).parent
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.mesh.primitive_cube_add()
obj = bpy.context.object
mat = bpy.data.materials.new("Blue")
if not mat.node_tree:
    mat.use_nodes = True
mat.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.04, 0.25, 0.6, 1)
obj.data.materials.append(mat)
fbx = str(root / "sample.fbx")
bpy.ops.export_scene.fbx(filepath=fbx)
bpy.ops.object.camera_add(location=(0, 0, 6))
s = bpy.context.scene
s.camera = bpy.context.object
bpy.ops.object.light_add(type="AREA", location=(0, 0, 4))
bpy.context.object.data.energy = 150
s.render.engine = "CYCLES"
s.cycles.device = "CPU"
s.cycles.samples = 4
s.render.resolution_x = s.render.resolution_y = 256
s.render.resolution_percentage = 100
s.render.image_settings.file_format = "PNG"
s.render.filepath = str(root / "sample.png")
bpy.ops.wm.save_as_mainfile(filepath=str(root / "sample.blend"))
bpy.ops.render.render(write_still=True)
assert (root / "sample.png").stat().st_size > 0
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=fbx)
assert sum(o.type == "MESH" for o in bpy.context.scene.objects) == 1
print("PASS", root)
'@ | Set-Content -LiteralPath $scriptPath -Encoding ascii
& $blender --background --factory-startup --python-exit-code 2 --python $scriptPath
if ($LASTEXITCODE -ne 0) { throw "Blender failed in $outDir" }
Get-ChildItem -LiteralPath $outDir
```

检查 PASS、退出码和 sample.png 中的蓝色方块。正式制作时将脚本路径换成实际生成脚本，使用独立输出目录。打开已有文件时在 `--factory-startup` 后、`--python-exit-code` 前传入 .blend 绝对路径，使用专门的检查脚本。上面的复检脚本会重置当前后台场景。

如需在本机复检 OptiX，用以下 Python 片段替换上面的 CPU 设备设置。只修改当前进程，不保存用户偏好。设备缺失时检查日志，必要时明确改用 CPU 并记录。

```python
prefs = bpy.context.preferences.addons["cycles"].preferences
prefs.compute_device_type = "OPTIX"
prefs.refresh_devices()
for device in prefs.devices:
    device.use = device.type == "OPTIX"
    if device.use:
        print("OPTIX", device.name)
assert any(device.use for device in prefs.devices), "No OptiX device"
s.cycles.device = "GPU"
```

## 正式资产交接

1. 先查稳定 ID、设计清单与现有 Unity 样模。初版占位样模沿用 Unity 生成流程。Atlas 正式造型按[分批建模工作流](atlas-blender.md)制作，保留可编辑 .blend、关联贴图和实际使用的脚本，存放在 Assets 外，交接时写明路径。源工程与临时预览分开保存。
2. 在三维预览中多角度查看轮廓、材质、比例、分件与枢轴。保留近中远三档 LOD、材质与 AO。只导出目标模型层级，排除展示灯光、相机和地台。回读检查网格数、尺寸、法线及层级。
3. 将 Unity 可直接导入的 FBX、贴图、材质、Prefab 与 .meta 一起交付。项目导入、构建、运行和批跑均应独立于 Blender。按外观接入约定检查根节点单位缩放、+Z 前向、+Y 向上、接地、席位色、动作挂点和可见范围，避免改变模拟尺寸。
4. 保存 Windows 原生近景及战术距离画面，记录版本、资产路径、检查结果、限制与下一款 ID。独立预览阶段保留取景包画面，接入实战后再与对局对照。Blender 渲染只用于造型评审，不能替代实机证据。
