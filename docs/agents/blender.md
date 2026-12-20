# Blender 建模与 Unity 交接

[Atlas 批次与启动提示词](../atlas-modeling.md#新会话入口) · [美术规范](../art-bible.md) · [ADR-0013](../adr/0013-unit-presentation-assets.md) · [外观接入](../unit-appearances.md) · [自然中文表达规范](communication-style.md)

## 快速送审

**执行[全项目工时与验证规则](spec-budget.md)。** 普通造型迭代优先给出可判断轮廓和比例的预览，不自动启动 Unity、Windows 取景或后台长任务。下列实机、构建与整体验收项目仅在设计者本次明确指定且时限允许时进行，未核验项留在交接中。

**自 2026-12-16 起，所有阵营的新建模型、细节精修和返工统一采用方案 B（快速预览送审）。** 保持原有建模精度和资产交付标准不变：只要单件或一组模型的整体轮廓与比例已经足以判断，就立即在当前会话发出可直接打开的预览，用自然中文写清单位名称、编号（`Unit ID`）、版本号、本轮改动与待补项。设计者可以边看边给反馈，无需苦等整批做完、全套测试跑完或最终压缩包打好。

**Atlas 阵营**按[分批建模工作流](atlas-blender.md)执行：其中[移动单位第 3 批舰艇](atlas-blender.md#第-3-批试行)试行用 Arachne CLI 做首轮造型与局部修改，其余批次沿用常驻 Blender MCP。设计者确认具体单位的造型版本后，再从对应快照交给 `bpy` 完成细节精修，每款独立推进。保留同比例同屏对照、下方交付检查与 Unity 实机画面验收。

### 送审材料

- **先给设计者看**：优先发送可点选、旋转的三维网页评审页以及同比例总装对照图；如果单件预览先做好，就先发单件，随后补齐三维评审页与同屏对照。发出前确认链接可正常打开、模型清晰可见。
- **本批陆续补齐**：用 Windows URP 独立取景包拍摄 `55°` 近景和 `65°` 战术俯角原生画面，可按兵种系列同屏取景，并抽查代表性的队伍席位色与关键动作姿态。实机截图就绪后直接补发，标明是独立预览场景还是真实对局画面。
- **按需补充制作**：当设计者提出要求或某处结构细节难以看清时，再补充单件高清六视图、完整九色对照图或环绕展示短片。完整评审压缩包留到设计者确认整批定稿后再统一打包，收录本轮实际采用的材料。

### 按改动范围验证

| 阶段 | 检查内容 | 执行时机 |
| --- | --- | --- |
| 造型迭代 | 快速核对大轮廓、材质分区、长宽比例、接地贴合度与明显穿插；修改后优先给出同机位前后对比图 | 每轮只聚焦有改动的部分，收到反馈后优先修订 |
| 建模送审 | 按[正式资产交接](#正式资产交接)逐款检查近/中/远三档细节网格（LOD）、FBX 回读、法线、UV、环境光遮蔽（AO）、可动分件、旋转枢轴、挂点与动作净空；核对 Unity 导入设置、Prefab、稳定 `Unit ID`、席位色与预览目录隔离 | 首个预览发出后即可在后台继续检查；每批合并运行一次相关美术 EditMode 测试，返修后只复查受影响项 |
| 实战接入 | 按[外观接入](../unit-appearances.md#实战动作检查范围)运行相关 PlayMode 测试，核查实战动作、点选、战略缩放与情报视野边界；纯外观替换须在相同配置与随机种子下比对模拟状态摘要一致 | 将新模型接入正式对局或修改共享运行时表现代码时执行，覆盖受影响的现役单位 |
| 集成交付 | 全量 EditMode / PlayMode 测试、常规 Windows 独立包构建与完整 AI 自主对局验证 | 仅在阶段集成或里程碑交付时按完整验收标准执行；纯独立美术预览批次无需运行 |

保留历次定稿源文件与校验清单。复用旧工作目录时单独生成本轮预览，避开依赖全套截图、视频和对局日志的重型打包脚本。下方本机环境记录与过往批次脚本仅供复现参考：

- 仅在更换电脑、升级软件版本或遇到导出异常时，才重新运行 Blender、GPU 与基础导出自检；仅在制作管线变更或正式迁移时，才从解压源包批量重导比对。
- 三维网页评审页日常抽查点选与旋转即可，改动页面交互或布局逻辑时再做全面测试；生成展示短片时核对编码、时长与代表帧，省去逐帧无损哈希比对。
- 每批合并撰写一份简明自然中文交接记录，分列设计者反馈、已完成检查项与待验证项（写明单位中文名称与编号）。仅对设计者明确拍板的版本标记“建模验收通过”；后续修复若改变了可见外观，须将受影响部分重新送审。

## 检查 MCP 场景

以下步骤适用于使用 Blender MCP 交互改型的批次；Atlas 第 3 批舰艇的首轮造型从 [Arachne 工作台](atlas-blender.md#第-3-批试行)开始。

新开会话时先核查可用工具与当前批次的工作文件。2026-12-17 本机已用 Blender 5.3.1 搭配 Blender Lab MCP 独立后台实例完成联通验证（当时测试进程已关闭）；每次新任务仍须核实实际连接状态，不能直接沿用旧端口或假定插件已在全局配置中启用。

1. 调用 `execute_blender_code` 执行下方只读探测代码，核对进程 PID、当前 `.blend` 文件路径与场景名，确认连接的是预期工作副本（新建未保存场景的文件路径为空，须与本轮启动的 PID 核对）。小型场景可再调 `get_objects_summary` 查看对象树，大型场景只按名称读取目标部件。
2. 如果连上了其他会话的场景、发现来历不明的未保存修改或无法确认归属，立即另起独立 Blender 实例，切勿在原场景中清空、切换文件或覆盖保存；结束时只关闭本任务自行启动的进程。
3. 同一批次的局部改型与快速渲染尽量复用同一常驻实例；若连接中断，先比对磁盘已存快照与现场状态，避免把上一轮增量修改重复执行两遍。若 MCP 服务暂时不可用，写明原因后改用常驻或后台 `bpy` 脚本基于最新快照做增量修改，送审与版本确认规则保持不变。

```python
import bpy, os
result = dict(pid=os.getpid(), file=bpy.data.filepath, dirty=bpy.data.is_dirty,
              scene=bpy.context.scene.name, objects=len(bpy.context.scene.objects))
```

<details>
<summary>未预配置连接时，复用本机已验证的 Blender Lab 独立实例启动方式</summary>

以下流程仅供按需拉起专用实例；若当前会话已正常连通则直接复用。采用 [Blender Lab 的 blender_mcp](https://projects.blender.org/lab/blender_mcp) 扩展与配套 Python 服务（本机已验证版本：扩展 `1.0.0`、Python 包 `blender-mcp 1.0.2`），仅在可信本机环境执行经核查的脚本：

1. 在独立进程环境变量中将 `BLENDER_USER_RESOURCES` 指向专用隔离目录，并将 `BLENDER_USER_CONFIG`、`BLENDER_USER_EXTENSIONS`、`BLENDER_USER_SCRIPTS`、`BLENDER_USER_DATAFILES` 分别指向该目录下的 `config`、`extensions`、`scripts`、`datafiles`，避免污染日常 Blender 用户配置。
2. 若隔离环境中尚未安装扩展，执行 `blender --background --command extension build --source-dir <源码>/addon/blender_mcp_addon --output-filepath <工作目录>/mcp.zip` 构建扩展包，再执行 `blender --background --command extension install-file -r user_default -e <工作目录>/mcp.zip` 安装启用；随后在独立 Python 虚拟环境中执行 `python -m pip install <源码>/mcp` 安装服务端（命令中的 `blender` 与 `python` 均使用完整绝对路径）。
3. 选取一个本机空闲端口，后台启动 `blender --background --online-mode --disable-autoexec --command blender_mcp --host 127.0.0.1 --port <端口>` 并记录 PID；由 MCP 客户端通过标准输入输出（stdio）启动 `python -m blmcp`，传入 `BLENDER_MCP_HOST=127.0.0.1` 与对应 `BLENDER_MCP_PORT`（严禁向局域网暴露端口）。
4. 若当前会话未直接挂载 MCP 工具，可在 Python 脚本中通过 MCP SDK（本机 `1.30.0`）的 `stdio_client` 与 `ClientSession` 调用：依次执行 `initialize()`、`list_tools()` 与 `call_tool("execute_blender_code", {"code": probe})`，先检查返回结果中的 `isError` 与 `structuredContent["status"]`，确认成功后再读取 PID 与路径并开展建模操作。

</details>

## 本机记录

2026-12-15 已在 Windows 环境实测 Blender 5.3.1，安装路径为 `C:\Program Files\Blender Foundation\Blender 5.3\blender.exe`。单独运行后台 `bpy` 脚本时直接调用该绝对路径即可，无需预先打开图形界面、修改系统 `PATH` 或安装额外插件；交互式 MCP 连接方式见上方[检查 MCP 场景](#检查-mcp-场景)。

本机已验证多部件硬表面建模、倒角、`Principled BSDF` 节点材质、`.blend` 保存与重开，以及 Cycles 调用 RTX 5070 Laptop GPU（OptiX 后端）渲染彩色 PNG，导出 FBX 与 GLB 后回读网格数量一致（启动时探测 AMD HIP 设备的提示不影响 OptiX 渲染；材质须通过节点 `Base Color` 赋色，仅设 `diffuse_color` 在 Cycles 下会呈灰白色）。

- **首款正式实装样模**：见 [T1 轻型坦克 Linebacker（111）验收记录](../replays/atlas/111/README.md) 与[生成脚本说明](../../ArtSource/Atlas/Linebacker/README.md)，已跑通后台生成、Cycles AO 烘焙、12 个局部子网格回读、Unity 三档 LOD 导入、Windows 原生预览及普通对局实机出兵（观战点选依赖可见网格碰撞拾取，因此 Unity 的 FBX 导入设置须开启 `Read/Write`；实战动作由 Unity 代码驱动）。
- **Atlas 移动单位第 0 批**：见[第 0 批五款地面车辆记录](../replays/atlas/batch0/README.md)，补齐侦察车 Surveyor（113）、自行火炮 Lobber（123）、防空车 Skipper（124）与 T1 工程兵 Engineer（106）。参照[工作目录说明](../../ArtSource/Atlas/T1/README.md)将“生成源工程”“读取并导出 FBX”“渲染预览图”拆成独立步骤，防止脚本覆盖人工微调；[五款车辆总装工程](../../ArtSource/Atlas/AtlasT1.blend)采用相对路径链接单体文件。
- **Atlas 建筑 M1a～M1d 四批**：
  - [M1a 开局基地建筑](../replays/atlas/m1a/README.md) 的[六件同屏总装](../../ArtSource/Atlas/AtlasM1a.blend)链接核心基地（175）、通用母厂（108）、矿机（107）、电厂（109）四座建筑与 T1 工程兵（106）、轻型坦克（111）两款地面比例参照，使用 `check_site.py` 与 `clearance.py` 复核占地与门洞通行净空（独立预览使用兼容常规 `MeshRenderer` 的接地透明阴影材质，避免直接套用 Entities Graphics 材质出现品红报错）。
  - [M1b 扩张与升级建筑](../replays/atlas/m1b/README.md) 沿用同一比例尺，使用 `verify.py` 检查相对链接、占地、挂件插槽与机构行程，分件导出时单独烘焙 AO 以免互斥生产挂件产生阴影串扰。
  - [M1c 防御与探测建筑](../replays/atlas/m1c/README.md) 涵盖 5 个系列共 15 座设施，使用 `geometry.py` 核对占地格、分件层级与三档 FBX（其中 6 座水上专用设施自带浮座，其余 9 座入水时复用通用浮台底座）。
  - [M1d 战略设施](../replays/atlas/m1d/README.md) 涵盖 4 个系列共 8 座大型建筑，使用 `checksums.py` 与 `verify site` 核对三档网格与基地同屏比例，由 `bundle.py` 打包定稿材料。

## 后台复检

以下 PowerShell 脚本可在更换机器或升级 Blender 后独立运行自检。它仅在系统临时目录创建测试文件，使用 `--factory-startup` 出厂设置验证 CPU Cycles 渲染与 FBX 回读，遇错返回非零退出码：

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

核对终端输出 `PASS`、退出码 `0` 以及 `sample.png` 中的蓝色方块即可。打开已有 `.blend` 文件执行检查脚本时，将 `.blend` 绝对路径放在 `--factory-startup` 之后、`--python-exit-code` 之前传入（注意上方自检脚本本身会清空后台场景，勿直接套在正式工程上）。

如需额外验证本机 GPU OptiX 加速，可将上方脚本中的 CPU 设备配置替换为以下片段（仅作用于当前后台进程，不改写用户全局偏好设置）：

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

1. **核对编号与源工程隔离**：开工前核对单位中文名称、稳定 `Unit ID`、玩法设计规格与现有 Unity 样模。可编辑 `.blend` 源工程、烘焙贴图与生成脚本统一存放在 `Assets/` 目录之外（如 `ArtSource/`），交接时写明相对路径，并将正式源工程与临时渲染预览分目录存放。
2. **检查三档网格与干净层级**：在三维预览页中多角度核查大轮廓、材质分区、比例、可动分件与旋转枢轴。保留近、中、远三档 LOD 网格与 AO 烘焙，导出 FBX 时仅勾选目标模型层级，剔除展示台、相机和布光辅助物，并回读核对子网格数、包围盒尺寸与法线朝向。
3. **独立于 Blender 的 Unity 交付**：将 Unity 可直接使用的 FBX、贴图、材质、Prefab 与 `.meta` 一并纳入版本管理，确保 Unity 工程导入、打包构建、普通对局与批量对局测试均无需依赖本机安装 Blender。按[外观接入约定](../unit-appearances.md)检查根节点单位缩放、`+Z` 朝前、`+Y` 朝上、底部接地、席位色槽位、动作挂点与可见范围，不得改动底层模拟碰撞尺寸。
4. **留存 Windows 原生实机画面**：保存 Windows URP 构建下的 `55°` 近景与 `65°` 战术俯角画面，用自然中文记录单位名称与编号、版本号、资产路径、测试结果、已知限制与下一款待制作目标。Blender 离线渲染图仅作早期造型评审参考，不能替代 Unity 实机画面证据。
