# C0 · 普通对局经营与战略 AI

[规格 #70](https://github.com/QzKING2023/RTS_Demo/issues/70) · [整局记录与复现](79.md) · [审查和修复](review.md)

基线 `c07917d`。本地集成分支 `codex/c0-integration`。以下复验使用 `830196f`，Windows，Unity 6000.7.0f1，URP。测试之后只补充文档。

## 普通对局

Twin Straits，种子 42，默认混编，每席从本阵营一个指挥核心开始。图形 PlayMode 启动观战场景、相机和 HUD，独立批跑同步推进。每个模拟步比较 11 类摘要，开局和终局均检查。画面每 30 Tick 及终局更新。步数上限 36,000，未依法结算会使测试失败。

| 普通对局 | 终局 Tick | 胜方 | 席位淘汰顺序（Tick） | 存活席位 |
| --- | ---: | --- | --- | --- |
| 1v1 | 17,586 | Bravo | 0（17,586） | 4 |
| 2v2 | 11,639 | Bravo | 1（11,077）、0（11,639） | 4、5 |
| 3v3 | 5,409 | Alpha | 6（2,306）、2（2,974）、4（4,831）、5（5,409） | 0、1 |
| 4v4 | 18,439 | Bravo | 2（3,394）、3（4,593）、7（6,177）、1（17,801）、0（18,439） | 4、5、6 |

四局观战与批跑从 Tick 0 至终局逐 Tick 一致。4v4 对照覆盖 18,440 个时刻，观战终局记录 188,057 条教条事件和 616 个图表样本。6 号 Amalgam 存活 252 个母体，峰值收入每秒 260 物质，保留为后续平衡观察。

对照 `bdd0fff`、行为修复后的 `d9a9431` 和最终 `830196f`，从三份日志提取的 [20 席逐项记录](79.md#逐席记录) 全部相同。成兵、移动、伤害取自实际实体和账本。淘汰时间由存活核心数与席位记录逐步互证，胜方按最后一名对手出局结算。每局胜负、时间和兵力都是该输入下的观察，复验没有约束这些数值。

## 复验结果

| 检查 | 结果 | 判定依据 |
| --- | --- | --- |
| Unity EditMode | 825/825，零跳过 | 含各开局、阵营经济、可见性、合法出口、受控逆境、跨入口回放、显式规模负载、历史文件检查 |
| Unity PlayMode | 96/96，零跳过 | 同时启用 `RTS_C0_MATCH=1`、`RTS_B1_MATCH=1`。普通四场和独立规模场景均走到终局 |
| Python 离线回归 | 23/23 | 包括版本 2 报告、开局来源和旧样本可比性 |
| Git | 差异检查通过 | `git diff --check c07917d...830196f` |

- 修复前的 `3cfe187` 全量 EditMode 为 799/804。四项强制晶格每局扩张，一项在海岸附近无法确认匿名回波而超时。[问题定位与对照](79.md) 保留原失败与修复。修复后的 `bdd0fff` 为 808/808。之后两组独立审查提出的 11 项问题和建议均有对应提交与复验，见[审查报告](review.md)。
- 临时工作树缺少本机既有报告、截图和 Windows Player，报告相关测试有 5 项跳过。在含历史文件的主工作树重新执行全套 EditMode 后全部通过，包括两项旧报告、两项截图和一次已有可执行文件的非法参数检查。
- **规模验证单列。** `LargeMatchProductionTests` 从显式 `Scale4v4` 开局验证八席、三阵营、至少 3,000 个存活机动单位、连续 1,800 Tick 双向交火及随后斩首。显式规模 PlayMode 在 Tick 10,335 由 Alpha 获胜，复盘和重开检查沿用原镜头与密度场景。
- **适用范围。** 本轮检查功能、一致性和规则。未启动正式性能测试、Windows 打包或发布验收。规模与合成数据不计入普通局成绩。上表只覆盖同图同种子的四组默认输入，无法推断胜率或平衡。Atlas 高阶升级、损失恢复、缺能与断网使用独立受控对照。

## 跨版首差

- **4v4 从 Tick 0 就不同。** [B3](../replays/b3/README.md) 的普通入口按人数选择了加速开局。Atlas 为 840 物质、2,880 能量。C0 普通 4v4 和普通小局一样从 210 物质、720 能量开始。[模式对照](../determinism.md) 记录相同输入下的六步结算和旧版镜头检查的迁移。
- **1v1 的第一条不同指令在 Tick 1。** 用 `SpaceReplayTests.TwinStraitsRecordsCommittedEventsThroughAssassination` 另行复跑 `c07917d`。同一份默认输入下，0 号 Atlas 的首个建造目标从发电设施 109 变为采集器 107。两版都在 Tick 90 完工。首条不同的经济记录在 Tick 91，旧版先得到发电收益，C0 先得到采集收益。旧版 Alpha 在 Tick 12,066 获胜，C0 的默认 1v1 则由 Bravo 在 Tick 17,586 获胜。这里仅解释可定位的首次变化。
- 历史空间复核 `RTS_CHECK_B0_41=1` 在 `c07917d` 同步通过。还原位置前后生命值首次变化分别是 Tick 1,551 和 1,552。这项检查依赖旧开局中的特定实例和相遇时刻，用旧修订复跑。C0 用同版观战、批跑逐步比较并保留独立的受控空间判例。
- [ADR-0005](../adr/0005-simulation-determinism-and-rule-equivalence.md) 记录了 Atlas 母厂逐阶付费这一项经济规则例外。T2、T3、Experimental 的物质 / 能量 / 基础工作量依次为 140 / 480 / 12、315 / 1,080 / 18、560 / 1,920 / 24。已付升阶进度在停摆时保留，只有完成后才解锁。原换单折算和斩首规则仍受回归约束。

## 子票入口

| 子票 | 本地集成提交 | 可复查内容 |
| --- | --- | --- |
| [#71](../determinism.md) | `709f4b1` | 普通、规模和合成场景，历史回归迁移 |
| [#72](72.md) | `da39dfb` | 单核开局、整席共用三秒收入预算、当前与本轮承诺 |
| [#73](73.md) | `201d399` | 陆矿落位、作业可达性、失矿、断锚与恢复 |
| [#74](74.md) | `11c8b9d` | 缺料、供电、复工需求、晶格连通性和母体余量 |
| [#75](75.md) | `e2fee5d` | Atlas 独占升阶与换单结算 |
| [#76](76.md) | `cbd2619` | 已识别威胁、七种生态位、战损和有效在产抵扣 |
| [#77](77.md) | `3cfe187` | 继续生产、扩产和升阶的收支对照 |
| [#78](78.md) | `90b5a48` | 侦察、矿点争夺、回防、隐蔽对照和队友淘汰 |
| [#79](79.md) | `bdd0fff`、`9dd9c9e` | 四种人数的自然对局、逐 Tick 一致性与单席数据 |

## 复验方式

在仓库根目录运行 PowerShell。使用项目锁定的 Unity 6000.7.0f1，保留图形设备。关闭占用当前工作树的编辑器。两个 PlayMode 开关分别启用普通团队整局和显式规模整局。只验普通局时可使用 [#79 的过滤命令](79.md#复现)。完整套件还会读取本机保留的历史截图、报告，并检查已有 Windows Player 的错误参数处理。缺少这些文件时请单列跳过项。

```powershell
$editor = 'D:/Unity/Engine/6000.7.0f1/Editor/Unity.exe'
$dir = Join-Path $PWD ('Logs/C0/' + (Get-Date -Format 'yyyyMMdd-HHmmss'))
New-Item -ItemType Directory -Force -Path $dir | Out-Null
git rev-parse HEAD
$ordinary = $env:RTS_C0_MATCH
$scale = $env:RTS_B1_MATCH
try {
    $env:RTS_C0_MATCH = '1'
    $env:RTS_B1_MATCH = '1'
    foreach ($mode in 'EditMode', 'PlayMode') {
        $out = Join-Path $dir $mode
        $options = "-batchmode -job-worker-count 3 -projectPath `"$PWD`" -runTests -testPlatform $mode -testResults `"$out.xml`" -logFile `"$out.log`""
        $p = Start-Process -FilePath $editor -ArgumentList $options -PassThru -Wait -WindowStyle Hidden
        if ($p.ExitCode) { throw "Unity exited $($p.ExitCode)" }
        [xml]$xml = [IO.File]::ReadAllText("$out.xml")
        $run = $xml.'test-run'
        $run | Select-Object result,total,passed,failed,skipped,inconclusive
        if ([int]$run.total -le 0 -or $run.passed -ne $run.total) { throw "$mode incomplete" }
    }
    Select-String -Path "$dir/PlayMode.log" -Pattern '^Ordinary .*Tick 0\.\.'
    python -B -m unittest discover -s scripts -p 'test_*.py'
    if ($LASTEXITCODE) { throw 'Python tests failed' }
} finally {
    $env:RTS_C0_MATCH = $ordinary
    $env:RTS_B1_MATCH = $scale
}
```
