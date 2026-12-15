# 03A 首批 · 从普通观战和批跑复现母厂首单

[规格 #87](https://github.com/QzKING2023/RTS_Demo/issues/87) · [验收项 #91](https://github.com/QzKING2023/RTS_Demo/issues/91) · [普通开局配置](diagnostic.json) · [本次配对记录](summary.json) · [终局未完工配置](unfinished.json)

**先生产 111 和先升 T2 的一分钟净战损都是 −35，按约定无偏好。** 生产分支在这段时间内交付 8 个单位。升级单在第 506 Tick 停摆，随后暂停，到第 2616 Tick 失厂时取消。两路最终都是 Bravo 胜。这一场解释了高风险投资怎样失败，无法判断升阶对胜率的影响。

## 从干净项目复跑

在项目根目录使用 PowerShell、Unity CLI（本次为 1.3.0）和已授权的 Unity 6000.7.0f1。关闭本工作树对应的编辑器。PlayMode 需要图形设备。把 `$editor` 设为本机安装位置。下列命令会新建独立目录，普通配对约占 57 MB，另计日志和首次导入的 Library。

```powershell
$editor = 'D:\Unity\Engine\6000.7.0f1\Editor\Unity.exe'
$case = Join-Path $PWD 'docs/ai/03a/diagnostic.json'
$run = Join-Path $PWD ('Logs/03a/' + [guid]::NewGuid().ToString('N'))
$evidence = Join-Path $run 'evidence'
New-Item -ItemType Directory -Path $run | Out-Null
$filter = 'RtsDemo.Tests.PlayMode.FirstOrderExperimentTests.ReproduceDiagnostic'
unity test "$PWD" --mode PlayMode --non-interactive --filter "$filter" --output "$run/play.xml" --report-format nunit --timeout 1200 --editor-path "$editor" -- -job-worker-count 3 -logFile "$run/play.log" -rts03aConfig "$case" -rts03aOutput "$evidence"
if ($LASTEXITCODE -ne 0) { throw "查看 $run/play.xml、$run/play.log 和 $evidence/summary.json" }
[xml]$xml = Get-Content -Raw -Encoding utf8 "$run/play.xml"
if ($xml.'test-run'.passed -ne '1') { throw '检查测试过滤器和跳过项' }
$s = Get-Content -Raw -Encoding utf8 "$evidence/summary.json" | ConvertFrom-Json
$s.Resolved
$s.Branches | Format-Table Policy, Snapshots, Choice, OrderId, LastEvent, Result60, Net60, LastTick, WinningTeam
$s | Select-Object Preference, Issue, Errors, NegativeControl
```

`FirstPair` 先用原规则从 Tick 0 观察到第一个同时可列两项的母厂轮次，按教条实际遍历顺序取第一处。程序写出 `resolved.json`，再从 Tick 0 分别启动四条分支。每条分支在真实 [SpectatorBootstrap](../../../Assets/RtsDemo/Presentation/SpectatorBootstrap.cs) 和独立 [BatchMatchRunner](../../../Assets/RtsDemo/Presentation/Spectator/BatchMatchRunner.cs) 中各跑一场。两端各自计算决策和结算，使用同一 [默认目录](../../../Assets/RtsDemo/Units/DefaultUnitCatalog.asset)。观战端在 PlayMode 暂停自动播放，推进真实固定步系统组，核对仿真与策略，不评估画质或帧率。无需改源码、临时回调、历史回放、已构建的程序或训练权重。

[实验入口](../../../Assets/RtsDemo/Presentation/Spectator/FirstOrderExperiment.cs)只绑定本场。实验要求普通 1v1，双方各一席。直接调用 `AtlasFirstOrders.Attach` 也会在接入前检查席位。常规启动和用原配置重开都保留原规则。默认测试若未指定两个参数会跳过这项长复跑。指定输出目录须为空，以免将两次结果混在一起。

## 逐项核对

1. `summary.json` 包含 C0 版本、策略与输入版本、评价规则、原始开局分组、配置、双方出生格、目录校验值和每条分支的首单及战果。`Configuration` 记录寻找目标的方式，`Resolved` 是选中的确切轮次。`Observation` 是该厂做选择前的本队信息。`Line`、订单号、仿真编号、种子和后续结果供复盘关联。
2. `spectator/<策略>.json` 与 `batch/<策略>.json` 保存两端独立记录。`Trace.Decisions[Trace.TargetIndex]` 对应首单。`CommandCountBefore` 给出此前已发命令数，`CommandIndex` 指向 `Trace.Commands` 中的有序命令。两项索引从 0 起，−1 表示无对应记录。按 `Event.Tick` 可查看同轮其他命令。`Input.Excluded`、`Line`、`RecoveryChanges` 和 `Opportunities` 分别记录排除理由、占线、抢救变化与机会统计。枚举表见 [FirstOrderTrace](../../../Assets/RtsDemo/AI/FirstOrderTrace.cs)。
3. `Status` 区分未发令、提交、受理、拒绝和回执缺失。仅 `Accepted` 建单。用席位、母厂和 `Order.Id` 关联 `Report.Orders`，逐项复核 `Payments`、`Events`、实际生成的 `UnitSimId` 和到达时刻。`PaidTick`、`DeliveryTick`、`UpgradeTick` 等为 0 表示未观察到该事件。先查 [Report](../../../Assets/RtsDemo/AI/FirstOrderReport.cs) 的 `Issue`、`IssueTick` 和 `IssueOrderId`，区分未发生与记录缺失。`ledger/<策略>.json` 是批跑正式终局账本，资源统计含本机运行信息，不参与逐 Tick 对照。
4. 同名 CSV 是逐 Tick 的 [#79 分类摘要](../../../Assets/RtsDemo/Tests/Support/TickDigest.cs)，包括 Tick 0 和终局。另核对每次观察、承诺、候选、命令、抢救变化、受理与结果。同分支要求全程相同。跨分支只要求决策前的历史、同轮先行动作和本厂选择前的信息一致。`Errors` 会指出首个分歧的 Tick、项目和两端值。`NegativeControl` 故意把两张不同首单的仿真对照多查一步，示范预期首差。

**预算与候选。** `Funded` 与同权限规则沿用 [C0 的三秒预算](../../../Assets/RtsDemo/AI/SeatBudget.cs)。按物质、能量分别比较已承诺余额加本单成本与库存加三秒净收入，保留 C0 的 `0.00003f` 浮点舍入容差。能量足够时，物质可用 139.999985 且无其他承诺可覆盖升级，差 1 物质则不足。预算不足仍保留合法候选，指定升级仍可提交。

**时刻与证据。** 守备区在 Tick 0 确定，换单折算的 `TransferredMass`、`TransferredEnergy` 在受理时确定。首差按各自时刻报告。抵达用单位实际位置，越线当步阵亡时按该步战损里的单位编号和最终位置核对。旧残骸和出局清场不算新增抵达。

配对时核对目标母厂从指定轮次起的每一张受理单，包括后续撤销的订单。订单事件按发生顺序落在受理至最后观察的范围内，首单和首批增援的到达时刻须能关联到实际交付。账本缺行记 `MissingLedger`，一分钟战损增量为负或非有限数记 `MissingWindow`，缺失订单或必要结局记 `MissingOutcome`。这些情况都不能生成偏好标签。

复核归档时按原始字节检查 SHA-256。Unity 重新读取 `MatchTimeSeconds` 后再序列化，可能在第 271 Tick 将末位从 333 变为 331。以整数 Tick 和顺序号定位，不用重新序列化后的字符串来判定两次运行是否相同。

```powershell
if ($s.Issue -ne 'None' -or $s.Preference -eq 'Invalid' -or $s.Branches.Count -ne 4) { throw '配对无效' }
foreach ($b in $s.Branches) {
    if ($b.SpectatorSha256 -ne $b.BatchSha256) { throw $b.Policy }
    foreach ($entry in 'spectator', 'batch') {
        $base = Join-Path $evidence "$entry/$($b.Policy)"
        if ((Get-FileHash "$base.json").Hash -ne $b.SpectatorSha256) { throw "$base.json" }
        $record = Get-Content -Raw -Encoding utf8 "$base.json" | ConvertFrom-Json
        if ((Get-FileHash "$base.csv").Hash -ne $record.DigestSha256) { throw "$base.csv" }
        if ($record.Purpose -ne 'DiagnosticOnly' -or $record.Snapshots -ne $b.LastTick + 1) { throw $base }
    }
}
$trace = $record.Trace
$trace.Commands | Where-Object { $_.Event.Tick -eq $trace.TargetTick } | Select-Object -ExpandProperty Event
$record.Report.Orders | Where-Object { $_.Order.Id -eq $record.Report.FirstOrderId } | Select-Object -ExpandProperty Events
```

## 本次普通局证据

2026-12-15，Windows，Twin Straits，种子 42，默认 Atlas 对 Atlas，30 Tick / 秒。0 号席出生格 (3,12)，4 号席 (30,13)。双方各有一个 101 核心，库存 210 物质、720 能量。双候选首次出现在 **第 451 Tick、0 号席、9 号通用母厂**，此前共发出 16 条命令。已有陆军挂件，旧指派已完成，当前无敌情接触。库存约 50.92 / 118，收入每秒 4 / 12，已承诺约 2.92 / 10。三秒可用约 60 / 144，足够造 111，低于升阶的 140 / 480。预算不会拦下获授权的升级。

| 策略 | 实际受理 | 60 秒交付 | 本席缺物质 / 缺能 Tick | 敌损 − 我损 | 正式终局 | 每端核对时刻数 |
| --- | --- | ---: | ---: | ---: | --- | ---: |
| `C0` 原版观察 | 13 号单，111 | 8 | 0 / 0 | −35 | 17586，Bravo 胜 | 17587 |
| `EqualAuthority` 同权限规则 | 13 号单，111 | 8 | 0 / 0 | −35 | 17586，Bravo 胜 | 17587 |
| `Produce111` 指定一次生产 | 13 号单，111 | 8 | 0 / 0 | −35 | 17586，Bravo 胜 | 17587 |
| `UpgradeT2` 指定一次升阶 | 13 号单，本厂升 T2 | 0 | 0 / 811 | −35 | 4724，Bravo 胜 | 4725 |

四条分支每端共 57,486 个时刻，同分支两端的 JSON 与 CSV 逐份一致。两张指定首单到 Tick 450 为止摘要一致。跨过选择后的首个差异为 Tick 451 的 `Simulation.Economy`，生产为 `526003CEB172F459`，升阶为 `2E1DE7A9D5EA7BC1`。

- **生产。** 13 号单在 Tick 540 付清并交付，实际生成 15 号单位，Tick 2234 到达中线前两格。后续 28 号单在 Tick 2196 更早到达。母厂在 3558 损毁。
- **后续换单。** 48 号单在 Tick 2625 付清后等待交付，2626 取消。同一步受理的 50 号单折算了 35 物质和 120 能量，无需再支付便交付。两张订单都保留在生产分支的 `Report.Orders` 中。
- **升阶。** 13 号单于 Tick 451 受理，506 停摆，1316 暂停，2616 失厂取消，已付约 42.50 / 145.72。811 Tick 是席位缺能时长。两路均未交付 T2 产品。
- **判定。** 从决策当步到 Tick 2250 共 1,800 步。两路都在交战，敌方损失 35、本方损失 70，中线两侧各两格内的战损均为 0。绝对净值差低于 35，`Preference=None`。30 秒、120 秒和整局另列，不能用更早交付或更长存活改判。运行到 36,000 Tick 仍无正式胜负时记 `TickLimit`，异常另记。缺完整窗口且没有提前终局时不得评分。
- **与 AI-02 的差异。** [父规格记录的诊断局](https://github.com/QzKING2023/RTS_Demo/issues/87)已复现。首次目标、交付、两路失厂和终局时刻均与原验证一致。现在由仿真回执直接关联新单位，补齐全图战损、停摆和暂停时刻。C0 共 2,128 次轮到母厂，1,563 次空闲，其中 109 次无挂件，6 次抢救分流。其余 1,448 次双候选来自 112 段空闲期，原升级预算通过 0 次。这些观察共享同一开局。

## 换一个目标或核对反例

将 `$case` 换成 [unfinished.json](unfinished.json)，重新创建 `$run` 与 `$evidence` 后执行同一条命令。该配置指定 4 号席 Tick 17581 的 10 号母厂。两张指定首单都建为 170 号单，6 步后 Bravo 获胜。订单仍在执行，`LastEvent=Unfinished`。窗口按提前终局记录实际步数，两边都胜，无偏好。

也可复制 `resolved.json`，保持 `Target=Exact`，修改 `Tick`、`Seat` 和 `FactoryId`。例如 0 号席 9 号厂改为 Tick 452，未命中决策，结果为 `MissingTarget`。改为 466 时，13 号单占线，两项都被排除。丢失目标、候选不合、未受理、历史分歧、记录缺失或异常均保留无效证据，长复跑测试以失败退出，不换厂或改约下一轮。已受理后失败仍参加有效配对。

下列 EditMode 复核用例另查受控场景、首差、导出回读和 C0 关闭与开启观察的全程一致性。沿用上面的 `$run`。

```powershell
$checks = 'AtlasFirstOrderTests;AtlasOpportunityTests;AtlasOrdinaryOpportunityTests;FirstOrderOutcomeTests;FirstOrderEvidenceTests'
unity test "$PWD" --mode EditMode --non-interactive --filter "$checks" --output "$run/edit.xml" --report-format nunit --timeout 1200 --editor-path "$editor" -- -nographics -job-worker-count 3 -logFile "$run/edit.log"
if ($LASTEXITCODE -ne 0) { throw "查看 $run/edit.xml 和 $run/edit.log" }
```

| 受控条件 | 可复核的结果 |
| --- | --- |
| 陆军挂件、已目视重型目标、收入 12 / 48，无加速无协助 | 重置后 111 在第 90 Tick 交付，升阶在第 180 Tick 完成。初始 210 / 720 下按相同续单规则，115 在第 450 / 360 Tick 交付 |
| 初始改为 90 / 360 | 原提交端不发升级令。获授权升级完成后约余 22 / 168，115 在第 563 / 475 Tick 交付 |
| 深海或临时堵口 | 深海无 111 出口，只有升阶候选。已知临时占位单列，未知阻挡保留候选，实际交付可能受阻 |
| 正在升级、暂停或付清等待交付 | 仍占线，没有新候选。已完成的旧指派不占线 |

受控续单只验证机制。诊断种子 42 和所有派生局面排除在训练、验证及独立测试之外。该版本沿用 C0 升阶基础 6 秒，未切换正式 Atlas 40 秒设计。后续采样须先排除不一致、信息泄露与记录缺失，再按原始开局分组。本次未训练模型、未验证胜率，也未通过 G1。
