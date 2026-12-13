# C0 集成审查

固定比较范围 `git diff c07917d...bdd0fff`，共 80 个文件。两个独立的只读审查并行进行。#79 的整局实测记录在审查时仍在生成。

## Standards

**明确违反规范（3 项）**

- `Simulation/EconomySystem.cs:275–316,378–384`。`FindPendingOrder` 把 `order.Status <= WorkStatus.Paused` 也用于普通生产换单。半付费的暂停订单现在会被取消，投入转到新单。`c07917d` 只折算 `Active` 订单。即使从未请求升阶，结算也会改变，违反 `docs/adr/0005-simulation-determinism-and-rule-equivalence.md:12,20` 的“原生产换单、其余经济……规则不变”。分开判断升阶占线和换单资格，并补暂停换单对照。
- `Presentation/Spectator/BenchmarkScenario.cs:26–33`、`BenchmarkReport.cs:61`。`Normal4v4` 从加速开局改为普通开局，仍写 `SchemaVersion = 1`。`scripts/benchmark.py:220–228,270–274,345–367` 比较相同场景时忽略 `LoadSource`，旧加速样本可能被当作普通局基线。`docs/benchmark.md:48,70` 要求证据分离、含义不兼容时升版。更新报告和读取端，并把开局来源纳入可比性判断。
- `AI/StrategicAiSystem.cs:125–130` 在教条运行前创建公共预算。`SeatBudget.cs:46–55,93–96,126–144,180–189`、`SeatRecovery.cs:48–78`、`RoleNeeds.cs:29–39` 直接处理母体保阶与分裂、母厂换单、坞口算力和挂件资格。`docs/adr/0003-two-tier-role-utility-ai-with-faction-doctrines.md:10` 要求这些阵营机制专属于各自教条。可保留共享账目，由教条提供报价、预留和交付资格。

**判断性建议（3 项）**

- 可能的重复代码。`SeatBudget.cs:182–189` 和 `EconomySystem.cs:325–342` 重复 `InvestedMass == 0 && …InvestedEnergy == 0 && …Progress > 0` 的历史投入推算，建议共用换单报价函数。
- 可能的数据泥团。`SeatBudget.cs:176,194,211` 中 `Quote`、`CanFund`、`Reserve` 反复传递 `actor, product, kind, target, upgrade`，可用同一订单提案表示。
- 可能的基本类型偏执。`Tests/EditMode/MatchEntryParityTests.cs:155` 用 `id is >=202 and <=205 or >=214 and <=217` 认定战斗单位。建议读取目录中的阵营、战术生态位和单位属性，避免改编号导致误判。

## Spec

未发现明确超出范围的行为。

1. **高 · 断锚后无法换矿。** #73 “目标失效时释放原任务，已有合法替代方案时继续经营。” `AI/DepositPlanning.cs:18–21,32` 只检查矿格上的建筑。Lattice 采集器施工中失去锚点后，`Simulation/EconomySystem.cs:556–561` 保留已有进度，`AI/SeatBudget.cs:79,120–124` 持续标记 `IncomePending`，连合法替代矿也无法选择。应尝试重连，无法重连时释放任务并换矿。
2. **高 · 移动目标会占住维修者。** #70 “避免重复预留、重复派工、无效订单长期占用预算。” `AI/AtlasFactionDoctrine.cs:38,113–116`、`AI/LatticeFactionDoctrine.cs:49,106–107` 可维修随后离开的部队。超出射程后 `Simulation/EconomySystem.cs:511–513,585–586` 不再推进，`AI/SeatBudget.cs:114–124` 仍预留全部余款。应在无有效执行者时改派或释放维修任务。
3. **中 · 越界出口可替换已付订单。** #72 “失败、取消、完成或执行者失效后能重新评估，无永久预留。” `Simulation/EconomySystem.cs:303–307,585–586` 接受地图内但超出母厂作业范围的出口，随后无法推进。应在撤旧单前校验距离，并给 `OpeningDecisionTests.cs:228` 补上这个对照。
4. **中 · 内陆高阶产线挡住沿海升阶。** #77 “当前科技限制所需部队、资源可承担且紧急需求已获保障时，能投入发展。” `AI/SeatDevelopment.cs:93–95` 用全席最高阶封锁低阶生产者。内陆 T2 母厂没有海军出口时，唯一沿海 T1 母厂也无法升阶反潜。应按职能和合法出口判断现有权限能否满足需求。
5. **中 · 回防时可能停在射程外。** #78 “有能力响应时留守或调回合适兵力。” `AI/FieldDispatch.cs:43–48,142–144` 按格心判定可以接战，却只保存目标格。地面单位抵达近侧格边便会停止。应沿用同文件 `159–167` 的精确目的地处理，并补岸边回防验证。

## 修复与验证

`830196f` 合入修复，代码树与 `56f91be` 相同。下表按原审查的两组意见分别列出验证。子票文档更新见 `0d83f2d`。定向测试的选择有重叠，完整复验单独计数，见[验收汇总](README.md)。

### 项目规范与维护性问题的复验

| 提交 | 审查项 | 修复与证据 |
| --- | --- | --- |
| `ddf1af1`、`d9a9431` | ADR-0005 暂停订单 | `PausedProductionBlocksUpgradesButCarriesNoCreditIntoANewProduct` 保留原暂停单的 17.5 物质投入，升阶被拒。另一产品按原规则实际扣除 35 物质和 120 能量。 |
| `f72ca3f` | 报告语义 | [报告 v2](../benchmark.md) 同时校验 `Scenario` 和 `LoadSource`。旧加速 `Opening` 仅可由只读汇总标为 `Historical`。离线测试验证旧样本不能满足普通局门槛、触发比较重跑或混入普通局中位数，`Growth` 与直接部署保留原含义。 |
| `1af5224` | ADR-0003 教条边界 | 三个教条各自提供预算实现。母厂的挂件、坞口网络算力、母体分裂与保阶在相应阵营判断。共享逻辑汇总报价、维持费、执行者和待交付需求。定向控制组 206 项通过。 |
| `d9a9431` | 换产推算重复 | `UniversalFactoryMath.QuoteRetool` 供 Atlas 教条和结算共用，保留仅有进度的历史订单推算。`DeferredRetoolBudgetsOnlyTheCreditSettlementWillGive` 只改变旧单是否暂停，实际分别完成 2 件和 1 件。 |
| `1af5224` | 参数重复 | `SeatBudget.WorkQuote` 将订单、产品及可执行性一起交给预算检查与登记。开局、重启、换产和三阵营对照复跑。 |
| `ff8de2d` | 战斗单位识别 | `MatchEntryParityTests` 读取阵营、目录定义和侦察角色识别战斗单位。`OpeningEvidenceRecognizesRenumberedLatticeCombatProducts` 把 Lattice 战斗单位重新编号后再由两个核心自然开局。 |

### 规格问题的复验

| 提交 | 新增或扩展的 EditMode 判例 | 可核对结果 |
| --- | --- | --- |
| `f060c49`、`1b318e8` | `LosingAnAnchorDuringConstructionReconnectsOrFundsAnAlternateMine`、`OnlyIdentifiedOccupationReleasesAConstructionCommitment` | 中继损毁前已施工 30 Tick。初始物质 70 时补中继并完成原矿，42 时释放原单改采另一处，两者均恢复每秒 4 物质。相邻建筑挡住矿位须经光学识别才会取消已付订单。 |
| `1b318e8` | `MobileRepairTargetMustRemainInRangeOfAnAssignedBuilder` | Atlas、Lattice 无人够得着目标时取消并转去采集。有协助者可继续时保留订单，实付 17.5，生命恢复到 140。 |
| `42c7b71` | `DistantExitCannotReplaceAPartlyPaidProduct`、`QueuedRetoolConsumesOneCommitmentAndRejectionReleasesIt` | 位置合法但超出作业距离的出口在撤旧单前被拒绝。原付费产品继续完成，失效的新承诺随决策更新释放。 |
| `c1e16af` | `OnlyAnExistingNavalExitCanCoverAnAntiSubRequest` | 受控声呐信号和充足供给下，内陆 T2 无法出海，沿海 T1 支付 140 物质、480 能量升阶并交付反潜单位。已有沿海 T2 时直接交付，无重复升阶。 |
| `69a432f` | `DefenderReachesTheShoreCenterToEngageAnOffshoreIncursion` | 用固定海面目标和 4.5 距离上限复核岸边回防。调回的地面单位抵达判定所用的格心附近，伤害账本增加。 |

规范审查共 6 项，其中 3 项明确违反规范，影响最直接的是改变暂停订单的换单折算。规格审查共 5 项，风险最高的是断锚和维修失效后可能长期锁住席位的经营。
