# B1 混编观战与复盘

[#52](https://github.com/QzKING2023/RTS_Demo/issues/52) · [验收约定](https://github.com/QzKING2023/RTS_Demo/issues/43) · [PlayMode 脚本](../../../Assets/RtsDemo/Tests/PlayMode/MixedSpectatorPlayModeTests.cs)

## 同版结果

Windows，Unity 6000.7.0f1，URP。[审查后验收](../b1/README.md)使用 `b667954` 的代码与资源。每场都另起相同配置的模拟批跑，用本次记录核对观战。没有复用 B0 的通过结果。

| 入口 | 一致 Tick 数 | 终局 |
| --- | ---: | --- |
| PlayMode 自然 4v4 | 8,964 | 队伍 1 胜 |
| PlayMode 4v4 开场，另一路镜头 | 630 | 另一路以 H+G 移动取景，对照主路径的前 630 步 |
| EditMode 默认 1v1，1×、2×、4× | 每次 12,066 | 队伍 0 胜 |

PlayMode 两项与 EditMode 一项通过。4v4 全部 8 个席位的淘汰时刻、伤害和累计物质收入与批跑相符。复盘恢复 72,470 条教条事件和 300 个统计样本，能重新定位事件 3。

- 自然 4v4 逐步统计有 SimId 且生命值为正的单位和建筑，实际 Unit ID 为 101、102、105–113、115、118、121、122、201–203、205–217、301、302、305、307、309、311、312。队列、残骸不计。Tick 600 全知时核对 111、214、311 的可见模型与已提交位置，同时核对 101 指挥官与 201 中央母核的原有表现。“在场”并不保证同一张截图里能看清每个对象。
- [固定交战](../comparison/README.md)另取 111–214、111–311、214–311 三组，每组 Near 与 Tactical 各一段，H 和 G 同开。六段采集条件、按键和评分表见 [#51](https://github.com/QzKING2023/RTS_Demo/issues/51)。**真人识别待评**，5/6 是目标。密集队形中的多个单位符号会互相遮挡，检查仅覆盖同一单位的模型与符号互斥。
- 编辑器功能验证未测量倍率达成、帧时间或独立包性能。

## 输入与操作

在 `Assets/Scenes/Spectator.unity` 里用比赛配置框选 Twin Straits、4v4、种子 42，默认标高，72 × 52 格，格宽 4，旋转对称。采用默认单位目录。队伍 0 席位 0–3 和队伍 1 席位 4–7 均依次为 Atlas、Lattice、Amalgam、Atlas，每席只放本阵营指挥核心。启用全部席位 AI，不使用场景部署或外部指令。1v1 使用同一地图预设与种子，34 × 26 格，0、4 席均为 Atlas。

[固定步工具](../../../Assets/RtsDemo/Tests/PlayMode/FixedEngagement.cs)只负责创建相机、战场和控制步进。4v4 通过 HUD 启动自然比赛，不调用固定交战部署。每次显式推进真实 Spectator 固定步长组一 Tick，通常每 30 步让 Unity 更新画面与 HUD，切换操作额外保留渲染帧。播放速度经 HUD 改写游戏时钟，测试控制步进次数。1v1 的 [EditMode 回归](../../determinism.md)单独用 60 Hz 合成帧验证倍率调度，工作线程数依次为 3、0、3，不启动渲染器。

| 提交后 | 镜头与操作 |
| --- | --- |
| 0 | 全知、全图、1×，H 和 G 关闭 |
| 600 | 暂停，定位一条 Bravo 事件。切 Alpha 后验证定位失效，再回全知，聚焦 SimId 最小的 111。近景全知 → H、Alpha 近景 → H+G、Bravo 战术 → G、全知战术 → 恢复默认显示、Alpha 全图，以 2× 继续 |
| 1,200 | 全知、全图、4× |
| 4,200 | 全图切战术。选取仍有在途弹体的单位，按其与当前目标的三维距离从小到大排序，同距按 ShotId。聚焦首对中点，检查双方均在画幅中。4,230 切回全图，观察 Alpha 直至胜负 |
| 终局 | 从 Alpha 恢复完整记录，检查胜利标题、自动展开的 Ledger、双方统计、Charts 末样本、Event Feed 全部事件和此前禁用的定位 |
| 另一镜头 | 前 630 步重开同一配置，保持全知、1×、H+G，从近景 XZ (144,50) 开始，300 步后转到战术 XZ (144,104)，每 15 步向右平移 1 并更新画面 |

两条输入路径都不改模拟。主路径每步比较 [TickDigest](../../../Assets/RtsDemo/Tests/Support/TickDigest.cs) 与同一步 `BatchMatchRunner.TickCompleted`，另一镜头重放对照主路径。每类独立计算 64 位摘要，依 SimId 和有序缓冲区读模拟字段，排除画面、墙钟、ECS 句柄和私有缓存。遇到首差，保留报错的 Tick、类别、两侧摘要及日志中最近的操作，按同一脚本复跑。

## 复跑

关闭此工作树的编辑器，在仓库根目录执行 PowerShell。默认只跑开场对照，`RTS_B1_MATCH=1` 启用完整对局。可省略 `RTS_B1_MATCH_CAPTURE`，设置后另存 1600 × 900 的相机画面，不含 HUD 合成。结果与进度分别见 XML 和日志。

```powershell
$editor = 'D:/Unity/Engine/6000.7.0f1/Editor/Unity.exe'
$out = "$PWD/Builds/B1/52"
New-Item -ItemType Directory -Path $out -Force | Out-Null
$filters = @{
    EditMode = 'SimulationOptimizationParityTests.SpectatorAndBatchReplayThroughAssassinationAcrossSpeedsAndWorkerCounts'
    PlayMode = 'MixedSpectatorPlayModeTests'
}
$prior = $env:RTS_B1_MATCH
$priorCapture = $env:RTS_B1_MATCH_CAPTURE
try {
    $env:RTS_B1_MATCH = '1'
    $env:RTS_B1_MATCH_CAPTURE = $out
    git rev-parse HEAD
    foreach ($mode in $filters.Keys) {
        $argsForUnity = "-batchmode -projectPath `"$PWD`" -job-worker-count 3 -runTests -testPlatform $mode -testFilter $($filters[$mode]) -testResults `"$out/$mode.xml`" -logFile `"$out/$mode.log`""
        $run = Start-Process -WindowStyle Hidden -Wait -PassThru -FilePath $editor -ArgumentList $argsForUnity
        if ($run.ExitCode) { throw "检查 $out/$mode.log" }
        Select-String "$out/$mode.xml" -Pattern 'test-run id|Speed |4v4 live|4v4 result'
    }
} finally {
    $env:RTS_B1_MATCH = $prior
    $env:RTS_B1_MATCH_CAPTURE = $priorCapture
}
```
