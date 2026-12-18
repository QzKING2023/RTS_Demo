# Atlas 04 · 122 巨像 v03-p02

本轮是独立美术交付，设计者待审。先看[项目内总览](../../../Builds/AtlasBatch4/Gallery/index.html)，或打开[离线三维页](../../../Builds/AtlasBatch4/Gallery/Atlas-Batch4-3D.html)。源件包带离线三维页，视频和 Windows 原帧在原项目的 Gallery。详细过程见[试制记录](../../../docs/replays/atlas/batch4/README.md)。

## 打开文件

- [总装](../AtlasBatch4.blend) 使用相对路径链接巨像与 111、115、124、108。第一个场景看同屏，第二个场景对照 124 的机炮。解压时保留完整目录。每个世界单位对应总装中一个 Blender 单位。
- [巨像工作源件](../Colossus/Colossus.blend) 按半径归一，+Z 向上，−Y 向前，四条履带接地。默认展示近景集合。检查其他档时，一次只显示一个细节集合。总装中巨像按半径 4 还原，静态全长 14.116、宽 8.572、高 5.72。原稿 [v01](Design/122/v01.blend)、[v02](Design/122/v02.blend)、[v03](Design/122/v03.blend) 使用世界尺寸。
- [Unity 预览件](../../../Assets/RtsDemo/Presentation/Colossus/Resources/UnitArtStudies/122.prefab) 使用 +Y 向上、+Z 向前、底面 Y = −1。编辑器选择 `RTS Demo → Unit Art → Preview`，再选 `Atlas 04 · 122 Colossus`。仅用于展示。现行 C0 目录的半径 2、高 4 及设计表的高度 8 都未改写。
- [离线三维页](../../../Builds/AtlasBatch4/Gallery/Atlas-Batch4-3D.html) 用 Edge 或 Chrome 打开，需 WebGL 2。拖动旋转，滚轮缩放，空格播放或暂停，左右方向键逐帧，侧视按 V 对比 v02 和 v03。可切三档网格、九种配色、七种车辆和水深 6 / 8 / 14。三维页使用 Unity 导出网格与动作采样。材质、阴影与实际相机请看 Windows 画面。

## 制作边界

[studio.py](studio.py) 用独立 Blender Lab 进程操作草稿。[colossus.py](colossus.py) 建首稿，[revise.py](revise.py) 记录 v02，[refit.py](refit.py)、[layout.py](layout.py) 和 [detail03.py](detail03.py) 记录 v03 的底盘、厂房和机炮修订。保留送审快照，新的创作改动另存下一版。[finish.py](finish.py) 从 v03 生成三档并调用 [interior.py](interior.py) 修正舱内结构。[deliver.py](deliver.py) 生成 FBX、2048² AO 和关节表，回读 120 个网格。UV0 是 AO，UV1 是色板和明暗信息，近中景履带另外用 UV2 存履带板编号。

机械动作由 [AtlasColossusStudyAppearance](../../../Assets/RtsDemo/Presentation/AtlasColossusStudyAppearance.cs) 按绝对姿态计算。每档 40 个刚性分件、32 个挂点，含 16 个炮口。四座三联主炮俯仰 −3°～17°，两座双联机炮俯仰 0°～65°。机炮两管分别后坐。四条履带按行程和转向差动，每条近中景 44 节，战术档使用整条简化外形。五组演示输入覆盖运转、行进、装配、放行和封舱。FBX 仅承载网格，直接用通用查看器打开不会还原席位色或驱动动画。

## 在源件副本内复核

从解压目录根运行以下 PowerShell 命令。使用 Blender 5.3.1，外部 Python 安装 NumPy。运行检查时保留断言。下列步骤不需要启动 Unity。输出仅在该副本的 Builds 下。

```powershell
$batch = 'ArtSource/Atlas/Batch4'
$blender = 'C:\Program Files\Blender Foundation\Blender 5.3\blender.exe'
$start = @('-b','--factory-startup','--disable-autoexec','--threads','4','--python-exit-code','1')
& $blender @start --python "$batch/assemble.py" -- verify
python "$batch/sweep.py" v03
python "$batch/egress.py"
& $blender @start --python "$batch/check_motion.py"
& $blender @start --python "$batch/check_passage.py"
python "$batch/viewer.py"
```

`check_motion.py` 检查五组 Unity 采样、循环误差、分件、挂点和指定零件对。`check_passage.py` 用七种车辆的近景网格沿出舱路线复核三档母厂的开门姿态。若要重算坡道接触修正，先在副本内用 `check_passage.py -- solve` 生成 `Shape/support.json`，再运行 `egress.py` 及两项检查。历史 v02 仅用于比较。

## 从 v03 独立重建

在空的临时目录放入同层级的 `ArtSource/Atlas/Batch4`、`ArtSource/Atlas/T1` 和 `Assets/RtsDemo/Core/Palette.cs`，从该目录运行。生产脚本检查目标源件不存在，以保护已交付的主文件。保留上一节的变量。

```powershell
& $blender @start "$batch/Design/122/v03.blend" --python "$batch/finish.py"
& $blender @start "ArtSource/Atlas/Colossus/Colossus.blend" --python "$batch/deliver.py" -- bake
```

输出在 `Builds/AtlasBatch4/Production`。要复核重建结果，在 `--python "$batch/compare_fbx.py" --` 后依次传入交付版 FBX、重建版 FBX 和报告文件的完整路径。两份 FBX 各自与同次输出的 AO、关节表和 inspection.json 放在一起。已保存[本次回读对比](../../../docs/replays/atlas/batch4/Checks/rebuild.json)。

## 在原项目中接收与留证

1. Unity 包是同工程增量。对照 `Shared-Assets.json` 检查着色器、Paints.asset 和两份共享编辑器脚本的原始版本。保留本地并行改动，连同 .meta 使用。工程已有的预览无需重建。修改模型后用 `RTS Demo → Unit Art → Rebuild Atlas 04 Colossus study` 刷新。
2. 独立副本位于 `Builds/AtlasBatch4/Integration`，有 `.atlas-122` 标记。在该副本的 `Assets/RtsDemo/Editor` 放 [Atlas122Web.cs](Atlas122Web.cs)，执行 `RtsDemo.Editor.Atlas122Web.Export` 获取 Stage。仅在副本的 Assets 根放 [AtlasBatch4Review.cs](AtlasBatch4Review.cs)，在当前 PC 画质下构建到旁边的 `Evidence/RTS_Demo.exe`。两个助手均不进入主项目 Assets。
3. [proof.ps1](proof.ps1) 用 PowerShell 7.4 及以上运行。指定新目录名，如 `-Folder Field-check` 输出 24 张原帧。另用 `-Folder Motion-check -OnlyMovie -Width 1920 -Height 1080` 输出 960 帧。主画面保留默认相机及独立拉远对照。取景始终保持模拟 Tick 0。
4. 在原工作区收齐记录后，用 `viewer.py` 重建三维页、`review.py` 排版。用 Node、Playwright Core 和 Chrome 运行 `check.cjs` 及 `check-pages.cjs`。本轮 [audit.py](audit.py) 校验指定版本的原帧、片段、测试、归档及主工程文件，[package.py](package.py) 生成两个候选包、逐项比对解包内容。它们需原工作区的完整验证环境。源包不携带 Unity 编辑器、缓存、独立播放器或全部媒体。
