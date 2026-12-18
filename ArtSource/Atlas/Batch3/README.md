# Atlas 03 · 舰艇制作与同屏审阅

[八舰定稿入口](../../../Builds/AtlasBatch3/Gallery/index.html) · [终版三维](../../../Builds/AtlasBatch3/Gallery/Atlas-Fleet-3D.html) · [Unity 原帧](../../../Builds/AtlasBatch3/Gallery/Atlas-URP.html) · [Blender 总装](../AtlasBatch3.blend)

[设计反馈与逐轮实测](../../../docs/replays/atlas/batch3/README.md) · [同屏试排页](../../../Builds/AtlasBatch3/Gallery/Atlas-Surface-Review.html) · [版本与动作](../../../Builds/AtlasBatch3/Gallery/Atlas-Batch3-3D.html) · [确认清单](decisions.json)

## 当前确认范围

八舰造型、同屏、精修及 Unity URP 近景和战术展示均由设计者确认。114 为 v03-p02，117、142、104、120 为 v03-p01，143、144、119 为 v02-p01。造型与精修分别保存在 decisions.json 的 design 和 modeling，acceptance 对应两轮原帧。142 v04 为试改，114 的第一次精修保存在 Cutter/Prior/v03-p01。六艘水面舰保持原比例，143 搭载 131，144 搭载 138，沿引导线显示 55%。第二批飞机原稿和独立展示尺寸不变。两艘潜艇的四管、六管及 120 的舱盖均属于外观表达。资源位于 UnitArtStudies，未接入战斗、模拟、AI 或现役目录。

完整解压 [Review](../../../Builds/AtlasBatch3/Atlas-Batch3-Review.zip) 后打开 index.html。终版三维使用交付 FBX 的三档网格，单舰按 V 与确认的 Arachne 稿对照。用空格切换姿态。材质和战术识别请看 83 张 2560 × 1440 的 Windows URP 原帧。水下审阅在真实潜深剖视，通用编辑器为了便览将潜艇抬高。用 [Source](../../../Builds/AtlasBatch3/Atlas-Batch3-Source.zip) 内的完整目录打开总装，两场景分别比较统一基准的舰长和实际深度。[Unity 增量](../../../Builds/AtlasBatch3/Atlas-Batch3-Unity.zip) 对应同一项目基线。迁移前核对 Shared-Assets.json 与共享编辑器文件。

## 查看和复现

若需重看选定 55% 前的历史试排，用 Edge 或 Chrome 打开 Builds/AtlasBatch3/Gallery/Atlas-Surface-Review.html。文件自带模型、渲染器和授权文本。页面不依赖本地服务，首次需要支持 WebGL 2 和 DecompressionStream 的浏览器。用顶部按钮切换三舰、双航母和六舰。点击编号单看，Esc 返回，按住 O 暂看原比例。水面、舷侧、船底、席位和动作可独立切换。选择方案只改变试排参数，滑杆可以联调或分开调整。百分比以送审原始模型为 100%。白线表示甲板最宽处，翼展比不含舰岛和舷外设备。试排模式不证明净空安全或能容纳全部维修容量。

在仓库根目录用 PowerShell 7 执行下列命令可以复建网页。需要 Python 3、项目内 Three.js、Builds/AtlasBatch2/Gallery/Atlas-Batch2-3D.html 和下列脚本。浏览器自检用本机 Chrome 及已安装的 playwright-core。本次核对了 1280×720、1024×768、768×1024、390×844、360×740 以及大屏截图。

~~~powershell
$A = 'ArtSource/Atlas/Batch3'
$env:PYTHONDONTWRITEBYTECODE = '1'
$env:NODE_PATH = (Resolve-Path 'Logs/AtlasT1/web-check/node_modules').Path
python "$A/comparison.py"
node "$A/check-comparison.cjs"
python "$A/review.py"
node "$A/check.cjs" carriers
~~~

同屏页的版本与 SHA-256 在 Builds/AtlasBatch3/Gallery/Atlas-Surface-Review.json。常规三维页优先选择已确认版本，其余默认最新原稿。工作材料和一次性预览在 Builds/AtlasBatch3/Work。原始图板由 plates.cjs 读取 Work/plate.html 生成。图名不可复用于不同内容。

## 来源与冻结

- Arachne CLI 0.3.2，独立工作台 Builds/AtlasBatch3/Bench，工程库在其 data 子目录。工作台由 D:/Arachne/resources/app/native-service.mjs 启动，工作台进程单独设置 ARACHNE_USER_DATA_DIR、LOCALAPPDATA 和 ARACHNE_DATA_DIR。yard.py 把 CLI 定位在该工作台。工作台内试验副本的修订号不能替代源稿版本。
- 每份 Design/ID/vNN 保留自己的 .arcd、source.json、rig.json、snapshot.json。原稿内 registration/model.glb 是送审页面的几何来源。source.json 记录生成时间、工作台 UUID、修订、机位、原生文件哈希和节点。snapshot.json 固定该次原稿、首图与脚本。以文件摘要前 12 位命名的 Design/Scripts 子目录保留每份实际依赖。修改版另有 diff.json，列出保持不动、几何变化及局部 UV 变化的节点。用 python ArtSource/Atlas/Batch3/pin.py 核对冻结文件。
- cutter.py、depthguard.py、bulwark.py 是驱逐舰首轮。open_deck.py 处理第二轮，runoff.py 处理第三轮。flattop.py 与 refit.py 对应航母，ironclad.py 与 gunnery.py 对应战列舰。submarine.py、fins.py、fairing.py 分别对应潜艇的三次造型。revision.py 打开原稿副本，用原节点 ID、原名与修订号逐项提交 Arachne mesh，再检查不变节点、UV、材质和机位。勿用新造型直接覆盖现有版本。
- passage.py 验证驱逐舰通道，flight.py 读取已验收飞机的 LOD0 和原始展示半径，clearance.py 用三角形相交检查采样姿态。依赖 NumPy 与本机 Builds/AtlasBatch3/lib 中的 Shapely 2.2.0。相交报告包括设计内嵌的轴套和连接件，不能把命中数等同于错误数。144 偏置通行必须收臂。已测姿态和试排的假设分开记录。

## 交给 Blender

本次实际命令如下。只接受 decisions.json 中明确选定版本的 ID。若要复核，请保留原确认目录及 Work 中相应的独立导出副本。重开接收稿不依赖 Arachne 服务。

~~~powershell
$A = 'ArtSource/Atlas/Batch3'
python "$A/transfer.py" 114 117 142
$blender = 'C:\Program Files\Blender Foundation\Blender 5.3\blender.exe'
& $blender --background --factory-startup --disable-autoexec --python-exit-code 1 --python "$A/receive.py" -- 114 117 142
python "$A/review.py"
~~~

每个确认目录里有 .glb、assembly.json、materials.json、export-check.json 与 handoff.json。保留原样导入的 import.blend，恢复父子关系、活动轴和挂点的 receiver.blend，以及 receive-check.json。接收坐标从 Arachne 的 (x,y,z) 转为 Blender 的 (x,−z,y)，保持原始展示尺度，水线为 Z=0。位置、三角面、UV、材质与静止及关键姿态都从保存后再打开的文件核查。传递时只对纯色材质使用 GLB 参数，不补造外部贴图。精修从 receiver.blend 另存生产单体，分别检查原点、显示半径、活动轴、材质和三档网格。

## 重开定稿与独立复核

源工程包在解压根目录执行前四行即可用 Python 3.11+ 独立核对原稿、接收、定稿、导出、两轮确认清单及测试结果。若有 Blender 5.3.1，可继续运行总装核对。它会重开两个场景，检查十个相对路径、实例变换和停机位置。只看成品无需启动 Arachne。

~~~powershell
$A = 'ArtSource/Atlas/Batch3'
$B = 'Builds/AtlasBatch3'
$env:PYTHONDONTWRITEBYTECODE = '1'
python -B "$A/audit.py"
$blender = 'C:\Program Files\Blender Foundation\Blender 5.3\blender.exe'
$flags = @('--background','--factory-startup','--disable-autoexec','--python-exit-code','1')
& $blender @flags --python "$A/assemble.py" -- verify
~~~

以下命令供原工作区复查。保留 Logs 的两次原始拍摄、工作间依赖和 Unity 项目基线。seal.py 检查已有封存，bundle.py 为改变过的交付包保留上一版。verify_packages.py 从全新临时目录重开源包，在解压后的评审包离线测试，并核对 Unity 增量与源包同名文件及外部 GUID。只需校验归档时可省略 --blender 和 --browser。

~~~powershell
$env:NODE_PATH = (Resolve-Path 'Logs/AtlasT1/web-check/node_modules').Path
python "$A/seal.py" Surface02 Submerged01
python "$A/bundle.py"
python "$A/verify_packages.py" --blender "$blender" --browser
~~~

## 制作和回放记录

- 生产单体由 finish.py 读取已选 receiver.blend 并另存。trial 用 Work/Production 下的独立试件，create 仅写未占用的单体路径。witness.py 检查各档几何，export 或 pack 将生产单体送往暂存区。identification.py 是 114 从 p01 到 p02 保留旧稿并调整舷号明度的一次操作。deliver.py 在校验版本、文件时间和摘要后更新指定单体的 FBX、AO 和 Rig。定稿已封存，日常查阅可直接重开单体。
- sweep.py 从精修网格和动作轴采样。复核记录在 [Checks](../../../docs/replays/atlas/batch3/Checks/verified.json)，包括驱逐舰通道、舰桥前视、航母停机、潜艇艏盖和背舱盖。连接处有意内嵌，采样不代替连续运动检查。
- 在完整工程用 Unity 6000.7.0f1 URP 和对应的 unity CLI。检查入口为 RTS Demo → Unit Art → Preview → Atlas 03 · Vessels。编辑器测试范围与两次原始 NUnit 报告见[验证与接入](../../../docs/replays/atlas/batch3/README.md#验证与接入)。PowerShell 7 在编辑器未占用工作区时运行 & "$A/proof.ps1" -Step Evidence 构建临时取证版本。运行 & "$A/proof.ps1" -Step Capture -Folder 新目录名 时，名称以 Submerged 开头取两艇，其余取六舰。每次使用新的英数字目录名。脚本保留原帧，新取证需独立记录，已验收的 Surface02 和 Submerged01 不变。
- 在原工作区重建定稿页用以下顺序。只有 evidence.py 需要 Logs/AtlasBatch3 的两组原始帧。若只查看评审包，直接打开 index.html。

~~~powershell
& $blender @flags --python "$A/fleetmesh.py"
python "$A/fleet.py"
python "$A/review.py"
python "$A/comparison.py"
python "$A/evidence.py" Surface02 Submerged01
python "$A/bundle.py" --index
node "$A/check-fleet.cjs"
~~~
