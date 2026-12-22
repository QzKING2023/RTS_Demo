# 各席独立发令的测试变更（#174）

本页对应 [新版基准 AI 独立接管观战](baseline-takeover.md) 和 [ADR-0028](../adr/0028-simplified-baseline-ai-and-public-map-deposits.md)。以下是代码与断言的对应关系，未启动 Unity。文件名均指 `Assets/RtsDemo/Tests` 下的测试。旧用例可从提交 `a787767` 查回。

## 先看真实命令

- `AtlasFormalPolicyTests.OnlyNearbyOwnerReturnsWhileAllyAndDistantTankAdvance` 中，第一席核心附近有目视敌军，同时全队看得到敌方核心。检查第一席近处的 T1 轻型坦克（111）回防，远处的同型坦克攻击敌方核心。第二席受控时，即便其坦克离袭击者更近，也继续攻击敌方核心。只启用第一席时，第二席原命令不变。每条移动事件的席位、单位、目标和实际命令必须相符，禁止多发、漏发及跨席求援。
- `AtlasFormalPolicyTests.AlliedEngineersCanBothRequestTheSamePublicDepositBeforeSettlement` 让两席的 T1 两栖工程兵（106）同时到达同一公共矿点。模拟扣款前，两席应各自提交一份未付款的采矿机（107）订单。队友的私有计划不能提前占地。实际开工冲突仍由 `AtlasEngineeringTests` 检查。
- `AtlasAlliedReplayTests.ReplayRequiresOwnCommandAndMatchingDecision` 用真实决策作对照，再分别加入旧求援、重复成员、改错席位、删除决策、改写命令或删除候选。回放应拒绝每种损坏记录，仍检查当刻目视、单位归属、目标命令和选择序号。

## 旧断言的去向

| 原测试文件 | 已退役的要求 | 新的检查依据 |
| --- | --- | --- |
| AtlasSupportTests、AtlasFrontsTests | 先求援再答复，按人数、路线和时限派兵，记录到达、解除、改派与接管 | 上述两种受控席位组合与回放损坏对照。共享目视不改变指挥权。 |
| AtlasAlliedReplayTests | 请求沿用编号、增减人数、终局解除承诺，发射归入支援任务 | 按发射时的实际命令归属弹丸，保留命中、损失、最后核心、胜负、付款和逐刻摘要检查。向摘要注入支援数据仍应使比较失败。旧 CSV 支援表仅留表头，兼容列写零。 |
| AtlasMainForceTests、AtlasOrdinaryMainForceTests、AtlasMusterTests | 等侦察车、两辆车集结、补位、整队出发和保留固定守军 | `AtlasFormalPolicyTests` 检查单车立即攻击及母厂独立生产。`AtlasEncounterBattleTests` 按实际搜索、前进、发射、命中、损失和补员记录核对普通对局。 |
| AtlasFrontReserveTests、AtlasSearchDutyTests、AtlasSurvivorSearchTests | 固定接应人数、队友分区、搜索编队以及接管空缺 | `AtlasFrontSearchTests` 检查公开出生点、矿点、未探索区域和最后目视核心位置。各席自行选择，不保证搜索区域互斥。 |
| AtlasMineDefenseTests | 矿点固定留守、按预估到达时间拦截、调回远处部队 | 近处本席基地遇袭才优先回防。用第一席的两辆坦克区分距离，另由 `AtlasGreedyMineTests` 检查工程兵受阻和隐藏占用。 |
| AtlasManeuverTests、AtlasPassageTests、AtlasRecoveryTests | 战损触发全队撤退、侦察侧翼、找替补领队、重试绕行 | `AtlasFormalPolicyTests.TankSkipsIsolatedCoreForReachableEnemy` 要求放弃不可达核心，转攻可达目标。普通道路和母厂出口仍受通行规则约束。 |
| AtlasSiegeTests、AtlasStrongholdTests、AtlasBreakthroughTests | 围攻进度、巨像护卫等待、按炮击进度转产、整队撤回 | `AtlasCoreContactTests` 检查单车就地集火、失去视野、在途炮弹、护盾和单席淘汰。`AtlasColossusPassageTests` 保留巨像出口与道路检查，科技与生产分别见 `AtlasTechnologyTests` 和 `AtlasRotationTests`。 |
| AtlasEncounterTests、AtlasDuelOrderTests | 每个单位必须列出多个备选任务，雷达失联后保留历史任务，旧开局继续调度 | 每个实际决策对应一项选择，核对生效命令和未改写的旧命令。匿名回波不携带身份，旧开局应被拒绝。保留隐藏条件对照、同一世界重开和开启记录前后的确定性比较。 |
| AtlasObserverPlayModeTests | 界面必须显示支援请求、推进波次、旧任务与路线说明 | 从本队实际移动事件检查目标、镜头定位和对手隔离。手工构造的路线记录仍用于验证可见范围。 |

共用的订单结算、母厂出口、其他阵营预算与规模场景分支保持原样。旧版逐秒现金流预测在本轮开始前已不在阿特拉斯正式路径中。本轮没有把其他阵营需要的预算规则一起删除。旧版特有的到达时限、固定编队人数、护卫间距和绕翼成功率已退出验收，不能用新版命令检查声称这些旧行为已通过。
