# 03A 首批 · Atlas 母厂首单集成复核

2026-12-15 · [#87](https://github.com/QzKING2023/RTS_Demo/issues/87) 对照 [C0 `93ffd10`](../../c0/79.md)。[入口与复现](README.md)列出诊断配置、逐条命令与导出格式。本批核对每场只替换一次选择时，观战与批跑能否独立复现相同的命令和后果。种子 42 及其派生局面全部排除在训练、验证与独立测试之外。未接入权重，G1 仍待验证。

## 范围

| 工作单元 | 本地集成提交 | 独立核查 |
| --- | --- | --- |
| [#88 选择与受理](https://github.com/QzKING2023/RTS_Demo/issues/88#issuecomment-7728411512) | `550449a` | 受控场景分别建单，检查提交、拒绝和回执，268 项相关测试通过 |
| [#89 机会与同权限规则](https://github.com/QzKING2023/RTS_Demo/issues/89#issuecomment-7729164129) | `08d92ce` | 真实访问顺序、抢救、预留与隐藏信息，298 项相关测试通过 |
| [#90 交付与战果](https://github.com/QzKING2023/RTS_Demo/issues/90#issuecomment-7729535336) | `a0b9bb4` | 累计 410 项相关测试通过，其中 65 项验证订单后果与配对 |
| [#91 观战与批跑](https://github.com/QzKING2023/RTS_Demo/issues/91) | `98da192` | 同配置四路各运行两遍，分别留存逐 Tick 摘要、策略记录与结算 |
| 复核修复 | `04a06ae` | 两个审查方向及独立复验发现的问题集中修复，再从同一提交导出干净项目复跑 |

各轮回归包含先前用例，不能相加。两位审查者分别按项目规范和父规格检查，依据 `git diff 93ffd10...98da192`。下列审查发现保留修复前的位置和判断。修复状态与复验结果另列。

## 验收入口

编号对应父规格的用户故事。下表各项都可以用[复现说明](README.md)中的 Unity 命令验证。

| 编号 | 核查点 | 用例及导出位置 |
| --- | --- | --- |
| 1–3 | 首个合格轮次、空闲段与重复访问，分开统计未装挂件、抢救和占线 | [整局机会](../../../Assets/RtsDemo/Tests/EditMode/AtlasOrdinaryOpportunityTests.cs) · `resolved.json`、`Opportunities` |
| 4–5、8 | 本队当前视野、承诺与出口预留。已失去目视的敌人不能否决升级，隐藏堵口仍可能妨碍交付 | [机会、预算与情报](../../../Assets/RtsDemo/Tests/EditMode/AtlasOpportunityTests.cs) · `Trace.Decisions[].Input` |
| 6–7、9 | 同一座厂只替换一次决策。区分原版未发令、仿真拒绝和真正建单 | [命令与回执](../../../Assets/RtsDemo/Tests/EditMode/AtlasFirstOrderTests.cs) · `Trace.Commands`、`Status`、`Order` |
| 10–12 | 由订单关联实付、生成的单位、到达、失厂与未完工。分开核查首单抵达和首批增援 | [订单后果](../../../Assets/RtsDemo/Tests/EditMode/FirstOrderOutcomeTests.cs) · `Report.Orders`、`FirstArrivalOrderId` |
| 13–14 | 胜负与交战的排序、净战损差 35 的边界、同胜同负、提前结束与 36,000 步上限。受控情形仅验证机制 | [判定](../../../Assets/RtsDemo/AI/FirstOrderPair.cs) · `At60`、`End`、`Preference`、`ExcludedFrom` |
| 15–16 | 两端独立比较、首差、实验关闭及重开 | [首差与缺失](../../../Assets/RtsDemo/Tests/EditMode/FirstOrderEvidenceTests.cs) · [普通入口](../../../Assets/RtsDemo/Tests/PlayMode/FirstOrderExperimentTests.cs) · `Errors`、`NegativeControl` |

## Standards

**规范问题**

1. `AI/AtlasFirstOrders.cs:38–49` 的 `Attach` 只排除了规模模式，普通 2v2 仍可直接接入。`AI/FirstOrderReport.cs:188–189,236–243` 用 `else ... EnemyLoss = ...` 反复覆盖其他席位，前线损失还会把队友算成敌人。`docs/ai/02-first-experiment.md:27,34` 限定普通 1v1 并按敌我净战损评分。应在接入时限制双方各一席。
2. `AI/AtlasFirstOrderOptions.cs:14,145` 以 `input.Available >= option.Cost` 判预算，偏离 `docs/ai/02-first-experiment.md:60` 要求的 C0 口径。`SeatBudget.cs:201–206` 有 `0.00003f` 容差。无承诺、能量充足、物质 `139.999985f` 时，C0 可付升级，新统计却记不足并改选 111。建议共用预算比较逻辑，仅用于提示与同权限规则。
3. `Tests/Support/FirstOrderEvidence.cs:202–222` 漏查受理时的 `TransferredMass`、`TransferredEnergy`。若仅折算额不一致，首差会被标为终局 Tick，若还有后续差异则前者可能被掩盖。`docs/ai/README.md:49` 要求注明首个差异。两字段应按 `AcceptedTick` 比较。

**判断性异味**

4. 可能的 **Duplicated Code**。`AI/FirstOrderPair.cs:78–80` 和 `Tests/Support/FirstOrderEvidence.cs:147–149` 分别实现 `PriorRecovery` 的 `Tick == trace.TargetTick && ...CommandCountBefore <= ...`，可在 `FirstOrderTrace` 共用。
5. 可能的 **Data Clumps**。`AI/AtlasFirstOrders.cs:20,39` 与 `Presentation/Spectator/FirstOrderExperiment.cs:14,61` 反复传递 `tick, seat, factoryId`，可合为决策定位值，集中校验。

规范轴共 5 项，3 项有明确规范依据，2 项为判断性异味。最严重的是公开入口接受多人局后会算错战损。

## Spec

1. **高 · 失败订单校验不完整。** #87 要求“模拟不一致、候选泄密或丢失失败订单时阻止相应数据进入后续采样”。`AI/FirstOrderPair.cs:135–141,174–176` 对未完成订单只校验交付、升级和单位编号均为零。若取消事件丢失且 `LastEvent` 同步回退，状态仍为 `Canceled` 的订单也能通过。`Tests/EditMode/FirstOrderOutcomeTests.cs:454–462` 只删事件，保留原 `LastEvent`，漏测了该情形。
2. **中 · 同 Tick 抵达后阵亡会漏记。** #90 要求“分别报告首单单位和同厂首批增援到达”。`Simulation/LandCombatSystem.cs:264–321,407,464–472` 先移动，再结算伤亡并保留最终位置。`Simulation/MatchResolution.cs:168–170` 将阵亡单位转为残骸并移除 `Health`。`AI/FirstOrderReport.cs:319–331` 在战斗后跳过无 `Health` 的单位，因此可能把已抵达的首单记为未到达，或把后续单位误记为首批增援。
3. **中 · 部分首差被推迟到终局。** #91 要求“分歧报告首个 Tick、项目及两端值”。`AI/AtlasFirstOrders.cs:53–57` 在 Tick 0 确定守备区，`Tests/Support/FirstOrderEvidence.cs:170–222` 未单独比对 `Area`。若两端区域不同且未影响战损或到达，兜底比较会把差异记在最后一 Tick。若后来影响到达，报告会先指向到达差异，遗漏更早的区域差异。

规格审查共 3 项，最严重的是失败记录不完整时仍能生成偏好标签。未发现超出规格的行为。

## 补充反例与修复

- 在普通诊断配对的内存副本上，将升级路 60 秒内本方损失改成 −1，原校验误给升级偏好。把战损改成非数值，原校验仍给无偏好。现在两种记录均无效。若席位账本丢失或无法匹配，会记录 `MissingLedger`。
- 先产一路的同厂订单 48 付清后因堵口换单而取消。单独从报告删除这张单，或删除最早抵达的 28 号订单，原比较仍认为配对有效。另一路把取消事件挪到终局之后，原校验也会漏过。现在从该厂受理回执反查后续订单，校验每张单的付款、事件时序和到达关系。保留受控局直接下达的后续订单。第 48 号单在第 2,625 Tick 付清，其 35 / 120 投资折入第 50 号单，后者在第 2,626 Tick 交付，未重复收款。
- 用普通 2v2 误调仅适用于 1v1 的入口，进入第 4,096 Tick 的同厂选择，原报告只保留最后一个其他席位的战损。现在安装记录缓冲区前先检查双方各一席。关闭实验的多人局照常运行。
- Unity 读取再写出命令序列的第 9 条记录（Tick 271）时，`MatchTimeSeconds` 曾由 `9.033333333333333` 变为 `9.033333333333331`。逐 Tick 比对使用两次运行的原始观察。归档以整数 Tick 定位，用文件原始字节的 SHA-256 校验，不把浮点数反序列化后的字符串变化计为仿真分歧。

**修复对应关系**

- Standards 1–3 的入口限制、预算舍入和折算额定位已修复。同权限规则沿用 C0 计算顺序和 `0.00003f` 容差，仍可在资金不足时执行授权首单。折算额按受理 Tick 定位，守备区按第 0 Tick 定位。
- Standards 4–5 的两处建议已采纳。共用 `PriorRecovery` 比较干预前的抢救变化，用 `FirstOrderTarget` 传递定位信息。定位字段仅供关联。原来的 `Attach` 参数形式和已导出的记录格式保留。
- Spec 1–3 已修复。取消、失厂遗留和终局未完工都需要对应事件。单位在抵达当步阵亡时，以该步伤亡记录里的单位编号和最终位置判定，排除旧残骸及终局清场。区域首差与折算额定位一起复验。

## 复验

Windows，Unity `6000.7.0f1`，Unity CLI `1.3.0`，真实 `DefaultUnitCatalog.asset`。从提交单独导出项目，未拷入主工作区的未提交设置和设计稿。Unity CLI 参考 `unity-cli.md`、`build-run-test.md`、`worktrees.md`、`diagnostics-maintenance.md`。

- 从 C0 原始提交重跑并覆盖原有 EditMode 825 项、PlayMode 106 项。以用例全名核对修复版保留的每项结果。
- 审查修复分 10 轮先验证反例，再运行对应回归。合入前 441/441 项相关 EditMode 通过，其中首单相关 141 项。修复后完整 EditMode 966/966，未跳过。既有构建契约测试使用本机已有的 Windows 验证版、1440 与 1600 档报告及近景图。未重新构建或测性能。
- C0 和本次 EditMode 结束后，临时副本的 `CoastSky.mat`、`Spectator.unity`、`TimeManager.asset` 均出现相同的编辑器写回。最终 PlayMode 开始前从提交归档恢复这三处输入，核对 827 个项目文件均与提交一致。主工作区不用于跑测试。
- 默认 D3D12 完整 PlayMode 108/109，单独运行。D3D11 完整重跑 109/109，未跳过。使用 `RTS_C0_MATCH=1` 和 `RTS_B1_MATCH=1` 打开可选回放，同时提供 `-rts03aConfig` 和 `-rts03aOutput`。从另一个无既有构建的干净项目，单独运行 [PlayMode 复现入口](README.md#从干净项目复跑)，默认配置的独立复跑与两种图形后端全套复跑各生成 18 份确定性文件，逐份完全一致。四份批跑账本除本机资源统计外也逐项一致。生成摘要与 Git 保存的 [summary.json](summary.json) 逐字节相同。Windows 工作区自动转换换行时按 JSON 内容核对。
- 另在项目副本的测试目录中用 6 项独立用例核查首单，覆盖原版批跑、策略切换、观战重开、临近终局、证据缺失和多人误用。基于实际首单的 13 种破坏记录全部判无效，原始记录仍为无偏好。以上核查不计入项目测试数。

**图形后端。** 审查前 `a0b9bb4` 的 D3D12 全套为 105/106，`CoastPlayModeTests.WheelFramesShoreRampAndAllFourCorners` 在限定帧数内未进入全图。原始 C0 也能单独复现，同一用例另有通过记录。四张子票合入后的 `98da192` 在 D3D11 下为 109/109。本次修复后默认后端完整复跑仍只有这个用例失败，D3D11 全部通过。[原用例](../../../Assets/RtsDemo/Tests/PlayMode/CoastPlayModeTests.cs#L78-L108)限定 100 帧，前 34 帧发送滚轮输入。[相机](../../../Assets/RtsDemo/Presentation/StrategicZoomController.cs#L201-L215)按 0.12 秒推进过渡。单独重跑原用例仍在第 108 行得到空值。

另在临时副本中观察原用例的首个滚轮动作。第 100 帧距离最后一次输入仅 0.098667 秒，镜头仍处于过渡中。停止追加输入后，第 116 帧进入全图，已过 0.119696 秒。C0 的另一次独立观察在第 98 帧进入全图。固定帧数不能保证经过相同的时间。此项观察解释了本次的超帧情况，未改动相机、断言或测试时限。

普通对局和规模场景沿用现成 PlayMode 功能回放。对照组 `93ffd10` 及修复版本均从各自普通观战与批跑入口重跑。核对每轮内部的逐 Tick 仿真摘要，跨版本再比终局、逐席统计与中途记录。

| 关闭实验后的场景 | 终局 Tick | 胜方 | 事件数 | 图表采样 |
| --- | ---: | --- | ---: | ---: |
| 普通 1v1 | 17,586 | Bravo | 2,621 | 588 |
| 普通 2v2 | 11,639 | Bravo | 8,382 | 389 |
| 普通 3v3 | 5,409 | Alpha | 2,290 | 182 |
| 普通 4v4 | 18,439 | Bravo | 188,057 | 616 |
| Scale4v4 | 10,335 | Alpha | 73,012 | 346 |

C0 与修复版的五场回放各输出 193 条逐席统计、检查点及终局记录，逐条相同。普通 1v1 的原版对照从第 0 Tick 到第 17,586 Tick。逐行核对 #79 的 11 类摘要，关闭和开启观察均与 C0 相同。首张指定订单的付款另按仿真订单累计实付逐步取差，30、60、120 秒和终局的战损及停摆另从席位账本和经济计数复算。较长窗口会给出不同印象。第 120 秒生产路净值 +105，升级路 +175，约定的 60 秒标签仍为无偏好。

**同开局的额外复跑**

以下各项均将 `Target` 设为 `Exact`，保留同一种子和初始配置。各自运行原版、同权限规则和两种指定选择，每条分支在观战与批跑各运行一场。无效目标应令长测试失败，并留下两端八份完整记录。

| Tick / 席位 / 母厂 | 观察和回执 | 结论 |
| --- | --- | --- |
| 541 / 0 / 9 | 原版未下单。两路指定首单均建为 16 号。同权限规则先产 111。生产路第 1,217 Tick 交付，升级路第 2,803 Tick 失厂取消 | 60 秒净值 +35 对 −35，偏好先产。两局最终均为 Bravo 胜，分别于 19,493 和 4,440 结束 |
| 17,581 / 4 / 10 | 170 号单都获受理，双方记录均为未完工。6 步后干预方获胜 | 同胜，无偏好 |
| 452 / 0 / 9 | 该步没有目标决策，记录 `MissingTarget` | 无效，未改用下一轮 |
| 466 / 0 / 9 | 13 号单占线，未下新单 | 无效，未换厂 |

## 给下一批的交接

先按原始开局 `Ordinary/TwinStraits/42/Atlas-vs-Atlas` 整组排除以上记录。1,448 次双候选来自 112 段空闲期，包含 1,336 次重复访问。两个诊断时刻的分歧只说明决策时机值得记录。它们无法证明升级或生产对胜率的普遍影响。

后续采样需单独立项，按原始开局分组，在采样前排除观察越权、入口分歧、候选不一致、命令未受理和凭据缺失。已受理后停摆、取消或失厂的真实结果应保留。正式 Atlas 40 秒升阶与本批 C0 的 6 秒升阶分开验证。尚未启动批量采样、训练、Unity 权重推理、性能基准或发布构建。设计验收由设计者决定。

**审查汇总**　Standards 共 5 项，最严重的是多人局误接入导致战损错算。Spec 共 3 项，最严重的是失败证据不完整仍可能产生标签。以上均已修复并复验。
