# 122 试制前的机械分件检查

[设计提案与验收范围](../../../../docs/replays/atlas/batch4/README.md) · [本次证据](../../../../docs/replays/atlas/batch4/evidence.json) · [离线试算页](../../../../Builds/Atlas122Probe/Clearance.html)

只做工作流验证。运行器从仓库读取当前工作文件，在 `Builds/Atlas122Probe/<UTC 时间戳>/` 中新建输出和一次性 Unity 工程副本，使用预览测试 ID 65001～65005。不会给 122 注册模型或改动玩法目录。不要把 `DccProbe.cs` 拷进正在制作的主工程。重跑前让正在写入这些输入文件的工作完成。

## 复跑

本机已验证 Python 3.14、Blender 5.3.1、3ds Max 2027.1、Maya 2027.1、Unity 6000.7.0f1 和 Unity CLI 1.4.0。Max 与 Maya 需要可用的本机授权和 FBX 插件。运行器默认查找本机工具路径，可用 `--help` 查看覆盖选项。命令从仓库根目录运行。

```powershell
python -B ArtSource/Atlas/Batch4/Probe/run.py --lab
```

`--lab` 会追加一次[常驻 Blender Lab 测试](../../../../docs/agents/blender.md#检查-mcp-场景)。省略该选项可以单独验证三套软件的原生脚本和 Unity 导入。本次使用 [Blender Lab 源码 dbbf836](https://projects.blender.org/lab/blender_mcp/commit/dbbf836ad4b1025f14a2b3b504c43903f39e0b04)、扩展 1.0.0、服务包 1.0.2 与 Python MCP SDK 1.30.0。测试环境保存在 `Builds/Atlas122Probe/BlenderLab`，包含 `venv/Scripts/python.exe` 和在独立 `instance/` 配置中启用的扩展。也可给 `--lab` 传入按同样目录结构准备的路径。只在可信本机环境使用。连接绑定到 127.0.0.1 的临时端口，先查 PID、路径、场景和对象。测试后只终止这次创建的 Blender 进程。无需在日常 Blender、Maya、Max 或 Codex 配置里注册服务。

Unity 通过 `unity run <副本路径> --editor-path <编辑器路径> -- -nographics -executeMethod RtsDemo.Editor.DccProbe.Run` 启动独立批处理，完整参数见 [run.py](run.py)。参照 Unity 技能中的 `unity-cli.md`、`references/build-run-test.md`。本机全局 CLI 为 1.3.0，本轮复用本地已存在的 1.4.0 副本，放在 `Builds/Atlas122Probe/Tools/bin`，不升级全局工具。没有该文件时可用 `--cli` 指定路径。Unity 的新工程导入会生成独立 Library，耗时与建模脚本分列。

## 看结果

- [fixture.py](fixture.py) 生成两组零件、三档不同三角面数和两个 UV 通道。UV0 仅用于证明通道存在，UV1 保存色板槽与近景标记。底座一角有不对称的灯，便于检查前后、左右轴。顶点签名按十万分之一局部单位量化排序，只用于比较几何点集。
- [blender_probe.py](blender_probe.py) 和 [max_probe.py](max_probe.py) 分别保存原生 v01、重开、只把舱门从 1.12 加宽到 1.24、另存并重开 v02。两边两版每个零件的顶点签名须对应相同。[blender_mcp_probe.py](blender_mcp_probe.py) 在专用进程读 v01，按对象名做同一修改，另存 `Mcp-v02.blend`。运行器另开后台 Blender 回读这份副本。
- Max 以厘米工作。常规 Y-up 导出供 Maya 接收，同时作为网格局部坐标的失败对照。MaxZ 测 Z-up 加 Unity `bakeAxisConversion`。MaxBaked 从 v02 重开，在导出用的内存副本中把局部顶点从 `(x, y, z)` 转到 `(x, z, -y)`，反向补偿节点基底，保持世界造型和原点，按 Y-up 导出。该变换只验证了独立、无父级、无初始旋转缩放的刚性网格。正式模型要对导出副本先求各级变换，不能把试件代码直接应用到带骨架或已有局部旋转的层级上。
- [maya_probe.py](maya_probe.py) 用常规 Max FBX 接收六个网格，检查双 UV，冻结旋转与缩放。三个门件在 0、15、30 帧设 0°、−75°、0°，每秒 30 帧，线性插值。保存 `.ma`、重开、核对曲线并另导出 FBX。输入 Max 版本保持原样。
- [DccProbe.cs](DccProbe.cs) 验证导入、枢轴、双 UV、色板、法线长度、接地、朝向和同档绑定。Maya 文件先单独读取动画，提取门轴曲线后再交给现有生成器。生成器禁用动画，最终 Prefab 按绝对姿态和测试曲线分别验证。三档各 8 次姿态包含重复、反向和归零。曲线回放每档 61 个采样点。试件容差为 0.0002 局部单位。没有打开实际对局或 URP 摄像机。
- `evidence.json` 只在全部检查满足预期后生成。正常路径看 `bound` 和非零样本数。Max 与 MaxZ 是失败对照，预期 `bound=false`，错误类型必须匹配。工具升级后若对照发生变化应重新检查轴向。计时含进程、初始化、文件读写和退出，不能把这些数值推算成一件 S 级资产的工期。没有跑游戏性能基准。
- 七份 `.mesh` 是只供 [clearance.html](clearance.html) 读取的私有测量数据，含各档顶点、近景三角形和色板索引，来自既有 Prefab。报告的 `products` 沿用展示半径，`designScale` 改用设计半径。可用 `python -B ArtSource/Atlas/Batch4/Probe/run.py --page <已有输出目录>` 单独重建 `Clearance.html`，无须重新运行 DCC 或 Unity。网页独立计算姿态尺寸，图形以近景几何示意，不替代 URP。

本轮 [20261218-085518-506402](../../../../Builds/Atlas122Probe/20261218-085518-506402/) 的原生试件、FBX 和测量数据位于忽略的 Builds 目录。临时 Unity 工程副本已清理。克隆仓库后可以重新生成。每次运行分开保存，原画面、审批和正式资产另行管理。

## 离线页面复核

[check-clearance.cjs](check-clearance.cjs) 可在本机用 Node.js、Chrome 和 `playwright-core` 复核生成页。查看页面本身只需浏览器。下面示例使用本机已有的模块目录，换机器时按实际位置调整。复跑新一轮测试时，把最后的路径改为该轮生成的 HTML 路径。

```powershell
$env:NODE_PATH = (Resolve-Path -LiteralPath 'Logs/AtlasT1/web-check/node_modules').Path
node ArtSource/Atlas/Batch4/Probe/check-clearance.cjs Builds/Atlas122Probe/Clearance.html
```

本轮两种比例各 1,309 个姿态。页面从顶点重新计算七车的平置尺寸、旋转后最大宽高长、原点到前端及后端的最大距离，与 Unity 各项极值差均小于 0.000001 世界单位。另验证切车、调窄舱口、回正、恢复尺寸、两幅投影及 1430 / 860 / 390 像素宽的布局。该检查覆盖试算页的显示和计算，不涉及真实出舱运动。
