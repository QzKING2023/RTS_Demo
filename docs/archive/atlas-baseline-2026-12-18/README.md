# Atlas 本地基线与对战诊断

2026 年 12 月 18 日 · [实现计划书](../../atlas-implementation-plan.md) · [路线图](../../../ROADMAP.md#从这里继续) · [建模交接](../../atlas-modeling.md#新会话入口)

这次整理保留了制作源文件、已审版本和仍需设计者确认的材料。四张对战地图及其选图入口来自已有的地图工作树。原图位置和普通对局的 AI 行为未改。下述临时坐标仅用于定位问题。

## 工作树与可追溯版本

| 位置 | 分支或提交 | 作用 |
| --- | --- | --- |
| 项目根目录 | `codex/atlas-baseline` | 唯一的开发基线。后续审阅与实现从这里继续 |
| `.worktrees/main` | `main`，`0d2dd48c366cf605f9a91be71fbaffc50b0df45e` | 保留原提交，供对照。未向主分支合并或推送 |
| 基线中的原始材料 | `6cf7978`、`fa45867` | 分别收录整理前的 Unity 内容、Atlas 工程与实验材料，以及原目录中的设计稿、研究与交接记录 |
| 地图与玩法文稿 | `e2e8a21`、`31e506e` | 纳入原有地图、阵营设计及中文整理分支，保留较新的巨像与实测交接 |
| 本轮功能验证 | `30e2d77` | 修改滚轮缩放测试的等待条件。后续变动仅涉及文档、诊断记录与本地文件管理 |

原地图、阵营设计、中文整理三个工作树均在合入基线并核实干净后移除。旧分支名仍保留，未挂载工作树。清理前的 54 个本地分支另有一份完整 Git 归档。`git worktree list` 可查工作树，`git branch` 显示的分支名数量与工作树数量不同。工作树和本地归档不会随普通克隆自动建立。

## 清理结果与取舍

项目目录内文件的逻辑大小约从 **83.3 GiB 降至 26.2 GiB**，减少约 **57.1 GiB（68.5%）**。按文件长度逐项相加，含 `.git`、工作树和被忽略的本机构建，不计磁盘压缩、文件系统分配单元或仓库外的临时验证副本。重新打开 Unity 将重建 `Library`，大小会随之增加。

| 处理范围 | 本次做法 |
| --- | --- |
| 构建与录像 | 移除未压缩的重复帧流、旧构建副本、解包验证副本和已替换的中间导出。保留四段压缩对照录像、分析记录、当时的最终播放器、六段盲评视频及现有测试证据 |
| Atlas 审阅材料 | 清掉重复拆包、已替换的临时工程及 `Logs` 下 3,175 张中间渲染图。保留建模工程、审批快照、母版、当前画廊、最新交付包与待审巨像。没有替设计者改变任何模型的验收状态 |
| 工具与缓存 | 清掉可重建的 Unity 导入缓存、临时编译文件与 Python 缓存。第 3 批舰艇的 Arachne 工作数据改为压缩归档。保留历史分支、已有性能记录与本地工具的恢复记录 |
| 文稿 | 根目录提供[导航](../../../README.md)，路线图记录状态，玩法分册维护定稿，计划书集中列出待审建议。修复已有引用与不一致的例题，冻结的历史实验材料保持原样 |

逐一核过 8 份 `approved.sha256` 清单中的 573 项，也核过本地第 3 批交付清单的 6 项和第 4 批的 7 项。清理前盘点的 154 个本机材料链接仍可解析。扫描现有 HTML 的静态引用时，有些旧版排版页原先就依赖相邻目录，另有脚本动态拼接的路径。当前审阅请从 `Builds/AtlasBatch1/Gallery/index.html` 至 `Builds/AtlasBatch4/Gallery/index.html` 等各批主画廊进入，或参阅[各批验收记录](../../atlas-modeling.md)。原先的临时排版页不作为独立交付包。

<a id="experiment"></a>

## 普通对局的开矿与完赛对照

使用 Unity `6000.7.0f1` 的隔离副本，复用[观战开局](../../../Assets/RtsDemo/Presentation/Spectator/MatchLaunchConfig.cs)与[入口一致性测试](../../../Assets/RtsDemo/Tests/EditMode/MatchEntryParityTests.cs)中的仿真流程。每秒 30 个模拟刻，选择普通对局（`Ordinary`），所有启用席位均为 Atlas，不采用压力测试加成。观察程序逐刻读取单位、命令事件和席位账本，不发指令。临时改矿仅发生在内存中的地图副本，经过地图校验并确认矿点位于陆地。固定地图换种子时地形不变。

[逐席记录 matches.csv](matches.csv) 共 2,432 行数据。四组运行各含 4 张地图、2 个种子，共 32 次运行、160 次席位观察。**近矿短局和长局复用了相同的开局**，逐项核对前 3 分钟的采样记录一致，不把它们当作两个独立样本。

| 标记 | 唯一改动 | 停止条件 | 观察结果 |
| --- | --- | --- | --- |
| `original` | 使用[现行地图](../../../Assets/RtsDemo/Map/CompetitiveMaps.cs) | 胜负或各图观察上限 | 40 个席位到第 30 秒物质均为零。无人下达采矿机建造命令，无采集和回收收入。各席仅造一辆 T1 地面侦察车（113）和一辆 T1 轻型坦克（111）。全部曾造成伤害，8 场都未决 |
| `inward` | 每席三处出生矿按[调研坐标方案 B](../../gameplay/supcom-research.md#coordinates)内移到距核心约 14.42 | 3 分钟 | 40 个席位仍未开矿。这个结果只能说明靠这项坐标调整无法恢复原型开局 |
| `near` | 每席仅把第三处出生矿移到与核心同排、向内两格的位置，距离为 8 | 3 分钟 | 全部席位在第 90 刻完成第一座采矿机，至第 30 秒均有采集收入。3 分钟内各席累计生成 19 至 43 个作战或侦察单位，同时在用的采矿机峰值为 2 至 6 座 |
| `extended` | 继续使用与 `near` 相同的坐标 | 胜负或各图观察上限 | 7 场自然决胜，1 场未决。6 场多人对局均由乙方获胜，须交叉核查出生位置、行动顺序和路径，不能凭这组样本判断平衡性 |

### 长局结果

下表仅列临时近矿布局。甲方为游戏队伍索引 0，乙方为 1。时间按模拟刻换算并四舍五入到 0.1 秒。每场自然决胜都核对了胜方仍有核心，败方每席存活核心为零且已有淘汰时间。观察上限只限定本轮诊断，没有修改游戏胜负规则。

| 地图 | 上限 | 种子 `42` | 种子 `20261218` |
| --- | --- | --- | --- |
| 天狼星峡湾 1v1 | 30 分钟 | 未决，54,000 刻 | 甲方，13 分 35.5 秒，24,464 刻 |
| 伊西斯火山口湾 2v2 | 35 分钟 | 乙方，8 分 26.8 秒，15,205 刻 | 乙方，8 分 41.6 秒，15,647 刻 |
| 交火运河 3v3 | 40 分钟 | 乙方，11 分 59.8 秒，21,594 刻 | 乙方，11 分 55.6 秒，21,468 刻 |
| 西顿地峡 4v4 | 45 分钟 | 乙方，7 分 30.1 秒，13,503 刻 | 乙方，7 分 19.1 秒，13,172 刻 |

天狼星峡湾的未决局中，甲乙双方分别生成 497 和 491 个作战或侦察单位。双方账本各记录 487 次击杀、487 次损失，核心均存活。高产量和高击杀量都不能证明具备结束比赛的能力。原图的开矿故障和此处的拉锯应分开处理。

### 第一次看见矿点的账目

[开局追踪 opening.csv](opening.csv) 另列三种布局、两种种子、四张地图的 120 条席位记录。它复查相同开局，不增加独立比赛样本数。判定依据是[战略观察](../../../Assets/RtsDemo/AI/StrategicAiSystem.cs)在当刻实际标记为可见的地块。记录器在决策结束后核对矿点坐标，不向 AI 补发目标、站位或指令。

- `firstVisibleAny` 为发现任意矿点的第一刻，`firstVisibleLocal` 限本席三处出生矿。这组样本两列均相同。`massBeforeAny` 与 `massBeforeLocal` 是发现前一步结算后的物质库存。未见时，时刻记 0，对应金额记 −1。
- `ordersBeforeLocal` 和 `ordersAfterLocal` 取首次看见出生矿前后两个结算边界的在制或暂停订单，格式为 `单位编号@已完成比例/状态`。`+` 连接同一席位的多项订单。`firstMineOrder` 是第一次记录采矿机建造命令的时刻。
- `firstBelowPrice` 表示结算后库存首次低于 35 物质的时刻，`firstEmpty` 为首次耗尽。以 0.001 容差处理浮点余数。30 秒内未发生记 0。`massAt30` 与主记录第 900 刻逐席吻合。

原图 22 个席位在第 361 刻首次看见矿。库存 37.92，第二座发电厂还要约 2.92 物质，余下 35 同刻用于一辆轻型坦克。其余 18 个席位到第 391 刻才看见矿，库存只有 23.33。三处矿内移组 40 个席位全部在第 361 刻看见矿，订单走向与原图较早发现的一组一致。两组均在第 366 刻跌破造价、第 450 刻清零。近矿组全部在第 1 刻开建采矿机。

一个值得复查的差异是，原图三张多人地图的甲方共 18 个席位都在第 391 刻才看见矿，乙方均在第 361 刻看见。近矿组两队都在第 1 刻看见矿，多人长局仍全部由乙方获胜。两种现象应分别检查。

### 如何复查

[诊断代码](AtlasBaselineProbe.cs.txt)以文本保存在文档目录，不进入 Unity 编译。建议将 `30e2d77` 或包含同版玩法的本基线检出到独立副本，在其中复制该文件。下面的 PowerShell 命令从**独立副本的项目根目录**运行。Unity CLI 使用对应版本的编辑器。每个种子运行 20 个用例。`AtlasBaselineProbe.Observe` 覆盖 12 次原图和三分钟对照，`AtlasBaselineProbe.Extended` 覆盖 4 次近矿长局，`AtlasBaselineProbe.Opening` 的 4 个用例各追踪三种布局的前 30 秒。

```powershell
$probe = 'Assets/RtsDemo/Tests/EditMode/AtlasBaselineProbe.cs'
if (Test-Path -LiteralPath $probe) { throw '已有同名测试，请使用未加过诊断的副本。' }
Copy-Item -LiteralPath 'docs/archive/atlas-baseline-2026-12-18/AtlasBaselineProbe.cs.txt' -Destination $probe
$oldSeed = $env:RTS_PROBE_SEED
try {
    foreach ($seed in '42', '20261218') {
        $env:RTS_PROBE_SEED = $seed
        unity test . --mode EditMode --filter 'AtlasBaselineProbe' --timeout 10800 --output "probe-$seed.xml"
        if ($LASTEXITCODE -ne 0) { throw "请检查 probe-$seed.xml" }
    }
} finally {
    $env:RTS_PROBE_SEED = $oldSeed
}
```

从历史提交开始时，请从本基线另外取出上面的诊断文本。各次结果写在独立副本的 `scan-布局-种子-每队人数.csv`。合并时按种子、人数和上表布局顺序，保留一次表头。主记录中，每个席位先在第 900 刻采样，然后每 1,800 刻及终止时采样。开局追踪另写在 `funding-布局-种子-每队人数.csv` 中，合并顺序相同。按 `layout,map,seed,seat` 分组，对照最大 `tick` 所在行可核实最终结果。

- `first107`、`first108`、`first111`、`first113` 分别是首次观察到采矿机、通用母厂、轻型坦克与地面侦察车的模拟刻。`firstDamage` 是本席首次造成伤害的时刻。首次观察时间为 0 表示还没有记录到该事件。
- `mineOrders` 统计采矿机建造命令事件。`peak107` 是同时存在的采矿机峰值。`massStored`、`massGenerated`、`massReclaimed` 分别为物质库存、累计产出与累计回收。`distinctNonEngineerMobiles` 按曾出现过的独立仿真实体计数，含侦察单位，排除建筑、核心和工程兵。
- `winner=-1` 配合 `finished=False` 表明截至该行尚未结束。`killed` 与 `lost` 来自全席账本，包含其他损失，不能当作某一兵种的击杀数。`cores` 和 `eliminatedTick` 用于核对核心存亡与淘汰。

种子 `42` 首次长局测试中，交火运河在写出结果后超过测试框架默认用时。只对隔离测试增加等待时间，保持比赛观察上限不变，再跑四张地图。四份逐席记录与初次结果逐字节相同。两组种子的原图及三分钟对照各 12 项、近矿长局各 4 项、开局追踪各 4 项均完成。第一次只追踪视野和余额，第二次补充订单。两次前 30 秒的共有记录一致。这里的测试通过表示诊断按预定条件运行完毕，**原图仍未通过自然完赛验收**。


## 基线功能复核

从版本库导出独立工程并让 Unity 重建导入缓存。移除临时诊断后按常规设置跑完整套件。确认测试结果时分开看通过、失败和跳过数。

| Unity 测试 | 通过 | 失败 | 跳过 | 跳过原因 |
| --- | ---: | ---: | ---: | --- |
| EditMode | 1,108 | 0 | 5 | 4 项需要已有的性能测试产物，1 项需要指定的 Windows 播放器构建 |
| PlayMode | 119 | 0 | 5 | 3 项需要启用完整多人对局，另有大规模压力对局和指定外部配置的诊断 |

初次 PlayMode 中，[滚轮缩放测试](../../../Assets/RtsDemo/Tests/PlayMode/CoastPlayModeTests.cs)在高帧率下先等完了规定帧数，实际只经过约 118 毫秒，早于 120 毫秒的缓动结束。改用不受游戏倍速影响的实际时间等待，保留原断言。单项和整套复测均通过。没有修改相机运行逻辑。

本机 `Builds/Archive/2026-12-18-tests` 保存常规复验、两组诊断以及首次失败的 XML。未启动正式性能测试和 Windows 完赛验收。测试期间的 Unity 工程副本、解压副本和图文排版缓存不作为项目交付。

## 本机归档与恢复

以下路径均相对项目根目录。本机 `Builds/Archive` 被 Git 忽略，迁移电脑或整理硬盘时请和 `Builds/AtlasBatch3/Atlas-Batch3-Source.zip` 一起备份。仓库中的计划书、代码文本和逐席记录可以随 Git 检出。

| 文件 | 内容与校验 |
| --- | --- |
| `2026-12-18-branches.bundle` | 清理前的分支与历史。`git bundle verify Builds/Archive/2026-12-18-branches.bundle` 核实完整性，`git bundle list-heads Builds/Archive/2026-12-18-branches.bundle` 查分支 |
| `2026-12-18-map-worktree-settings.zip` | 原地图工作树的本机编辑器设置，不会覆盖主项目设置 |
| `2026-12-18-Arachne.7z` | 原 `Builds/AtlasBatch3/Bench/data`，共 6,986 个文件。由 2,573,989,974 字节压缩至 68,386,670 字节。已运行压缩包测试并另行解压，逐文件比对 SHA-256 全部相同 |
| `AtlasBatch3-Prior/*.patch` | 两份历史舰艇源包与现有源包的二进制差异。已分别在独立文件夹恢复并逐字节核对，原始大副本不再重复保存 |

恢复 Arachne 数据时，在项目根目录执行以下命令。压缩包已包含原相对路径。`-aos` 会跳过同名文件。

```powershell
& 'C:/Program Files/7-Zip/7z.exe' t 'Builds/Archive/2026-12-18-Arachne.7z'
if ($LASTEXITCODE -eq 0) {
    & 'C:/Program Files/7-Zip/7z.exe' x 'Builds/Archive/2026-12-18-Arachne.7z' -aos
}
```

恢复一份旧舰艇源包时，在项目根目录使用 PowerShell 7。按下表选择 `$version`，脚本只改新建临时目录中的副本。

```powershell
$version = '412634fa28b6eedc'
$source = 'Builds/AtlasBatch3/Atlas-Batch3-Source.zip'
$baseHash = '22cbf4c9af22a6e283c2303992cc782c125cc3c1ed2f78deca40e32779db2e64'
if ((Get-FileHash -LiteralPath $source).Hash -ne $baseHash) { throw '基准包已变化。' }
$restore = Join-Path ([IO.Path]::GetTempPath()) ('Atlas-' + [Guid]::NewGuid())
New-Item -ItemType Directory -Path $restore | Out-Null
Copy-Item -LiteralPath $source -Destination $restore
Copy-Item -LiteralPath "Builds/Archive/AtlasBatch3-Prior/$version.patch" -Destination $restore
git -C $restore apply --no-index --binary "$version.patch"
if ($LASTEXITCODE -ne 0) { throw '恢复失败，请检查 Git 输出。' }
Get-FileHash -LiteralPath (Join-Path $restore 'Atlas-Batch3-Source.zip') | Format-List Path, Hash
```

| 版本 | 恢复后的 SHA-256 |
| --- | --- |
| `412634fa28b6eedc` | `412634fa28b6eedc4e9e9cb3645fe9992cf31801d3149cfb84b311986527a8ef` |
| `966105b2ebe0bee5` | `966105b2ebe0bee58dc2c0fb729ae65887c0941aced13c598dd68fb19d8e3858` |

Arachne 压缩包的 SHA-256 为 `9545aaf412146fa41d53a2012177e468e2012291462b514f935b591b5e8edf37`。分支归档的 SHA-256 为 `884ad87b66bd2e217e537c3540c98731e688244423c55c7b259ea46fd2f9c32a`。
