# 新版基准 AI 独立接管观战

2026 年 12 月 21 日，设计者已确认任务拆分与验收方式。已在本地集成至 `befdaf8`，未通过运行验收。详见[实施交接](#实施交接)。

## 要解决的问题

公开地图、生产扩张、正面交战和科技应变已在本地集成。观众按相同配置再开一局时，应当看到各席从相同条件重新决策。旧版支援任务或上一局的矿点避让一旦影响命令，就无法用新版 AI 作稳定对照。

## 使用场景和交付标准

1. 观众从普通入口开局，每个阿特拉斯席位只由新版策略发令。
2. 复盘者用同一正式配置发起批量对局，策略选择与普通观战一致，不提供旧版切换项。
3. 多人对局中，队友可共享规则允许的情报，各席独立安排生产和交战，不替队友派兵或预订矿点。
4. 观众在结算后按原配置重开，种子、地图、席位和队伍不变。上一局受阻的首选矿点恢复可选时，工程兵应和全新开局一样选择它。
5. 开发者能从实际命令、订单和合法观测解释首轮选择，诊断不再要求旧版集结、撤退或支援事件。

## 实施边界

沿用 ADR-0028 和现有策略注册、模拟结算及观战生命周期。先确认共同入口，再分别清理旧依赖和验证重开。保留出口检查、同权对照、战争迷雾、确定性和其他两阵营兼容。对每条过时断言写明替代行为，不能靠跳过失败用例验收。

## 如何验收

静态追踪两个入口至发令点。沿用现有同一世界重开测试，在受控局面先证明确实发生避让，再结算重开，与同配置全新开局比较同一决策时刻的目标格、生产订单和交战命令。保留未结算拒绝重开及旧结算不能重复触发的检查。没有触发的行为标为未测。

## 留待专项

原观战父票 [#152](https://github.com/QzKING2023/RTS_Demo/issues/152) 继续负责 Windows 实机、自然完赛、原配置重开和双入口逐刻一致等证据。本次不启动整局、构建、训练或模型验收。前置工作见 [#161](https://github.com/QzKING2023/RTS_Demo/issues/161)、[#165](https://github.com/QzKING2023/RTS_Demo/issues/165)、[#168](https://github.com/QzKING2023/RTS_Demo/issues/168)。

## 工时

所有子票共用 local-atlas-baseline-spectator，原始接单时间为 2026-12-21 19:15:00（UTC−08:00）。恢复先查原记录，按脚本剩余时间执行，不另计时。

## 开工时的任务拆分

本地分支 `codex/atlas-baseline-takeover` 从 `codex/atlas-tech` 的 `44b2162` 建立。下列结论来自读代码，尚未在运行中验证。[父票 #172](https://github.com/QzKING2023/RTS_Demo/issues/172) 下的三项任务共用一次集成和验证预算。

### [#173](https://github.com/QzKING2023/RTS_Demo/issues/173) 普通观战与批量对局共用阿特拉斯新版策略

可以先做。从两种正式入口追踪到每席发令点，确认相同配置选用同一策略。

- 同一席位只有一个正式策略负责决策，保留合法命令提交及订单恢复。
- 区分正式对局、规模测试场景和开局实验，保留共用的母厂出口判断及其他阵营注册。
- 列出旧调度、诊断和测试引用，区分仍能发令的路径与只供记录的类型。

### [#174](https://github.com/QzKING2023/RTS_Demo/issues/174) 清理旧版调度与诊断，让各席独立发令

依赖入口核对任务 #173。让阿特拉斯各席按本席状态和合法情报独立行动，旧版任务不再影响实战和复盘。

- 清除旧现金流预测、护卫等待、波次撤退、绕翼和跨席支援依赖，保留新版需要的共用规则。
- 用有可用部队和队友遇险的受控场景核对命令归属，确认没有跨席调兵，不能以双方都没行动作为通过依据。
- 逐项记录旧断言和新反例，核对诊断、逐刻摘要及测试引用，保留迷雾、确定性、胜负与观战检查。

### [#175](https://github.com/QzKING2023/RTS_Demo/issues/175) 按原配置重开后，首轮命令与全新开局一致

依赖入口核对任务 #173。在同一模拟世界结算重开，检查上一局的受阻记录是否干扰新局。

- 先证明全新开局选择目标矿点，首局遇阻后确实暂时绕开它，再经受控结算按原配置重开。
- 对齐种子、地图、队伍、席位和决策时刻，比较目标格、生产订单、搜索或交战命令。重开后重新选择已恢复可用的首选矿点。
- 核对生产轮转、搜索、盈余计时与母厂出口受阻记录。首轮看不出差异的项目单列，保留未结算和重复重开的拒绝条件。

## 清理前的实现与排查顺序

- **共同入口**　普通观战由 `SpectatorBootstrap.LaunchRuntime` 创建运行环境，批量对局由 `BatchMatchRunner.StartMatch` 开局，二者都调用 `SpectatorMatchRuntime.Start`。批量请求默认递增种子，对照时必须固定种子和地图。先核对最终配置和受控席位，无需另建策略选择器。
- **实际发令**　`StrategicAiSystem` 已注册 `AtlasFactionDoctrine`，正式路径调用新版经营、应变、科技和正面交战。检查 `Apply` 之后的 `ResumeWork` 是否只恢复合法订单。规模测试另有分支。新版生产仍调用 `AtlasFactoryPolicy.CanLaunch`，选址仍使用 `HasLandExit`，不能整类删除。
- **旧版引用**　从 `AtlasDispatch`、`AtlasSupport` 和 `AtlasTakeover` 反查调用者。支援事件还出现在 `AtlasTacticalTrace`、`TickDigest` 和旧队友回放测试中。存在类型引用不能证明旧策略还在发令。清理前先列明哪些字段仍被观战、同权检查或摘要使用。
- **同一世界重开**　参考 `MatchEntryParityTests.SettledSpectatorRestartsOriginalAtlasMatchInSameWorld`，通过 `TryRematch` 重用初始配置与地图。换局时 `StrategicAiSystem` 已清空按席位保存的影响图，矿点避让和搜索记录随图保存。优先验证这一机制。受控局面只在上一局制造障碍，重开时不沿用临时布阵。比较稳定的席位、单位标识、目标格和订单内容，避免比较运行时实体句柄。

### 入口核对结果（#173）

以下是清理前在提交 `3173e64` 上的静态核对。两种正式入口已共用策略，无需修改运行代码。未运行对局，逐刻一致性仍由观战专项验证。

- 普通观战经 `SpectatorBootstrap.LaunchRuntime` 和 `SpectatorMatchRuntime.Launch`，批量对局经 `BatchMatchRunner.StartMatch`，都进入 `SpectatorMatchRuntime.Start`。正式配置没有场景部署，`MatchLaunchConfig.Validate` 只接受 `Encounters`。两边按启用席位调用 `StrategicAi.Attach`，使用相同的配置种子。多局对照应固定批量请求的种子与地图。
- `StrategicAiSystem` 按席位遍历，跳过未受控或已失去全部核心的席位。轮到该席决策时，按阵营取一次策略并调用一次 `Apply`。阿特拉斯由 `AtlasFactionDoctrine` 安排转移、建设、补员、敌情应对、科技、轮转生产与正面交战。命令经 `DoctrineCommands` 检查归属。随后 `Budget.ResumeWork` 管理用电，按本席未付清订单决定暂停或请求复工，不另派部队。晶格网络与融聚母群各有独立注册。
- 规模场景由 `LargeMatchMacroConfig` 区分，调用 `ApplyScaleScenario`。若 `ScenarioDeployment.Apply` 已完成布阵并返回真，入口直接返回，不挂接策略。旧开局实验在 `FirstOrderExperiment.CreateLaunch` 和 `AtlasFirstOrders.Attach` 均被拒绝。

清理旧版依赖时可按用途区分以下引用。

| 用途 | 清理前的引用与处理依据 |
| --- | --- |
| 旧版发令 | `AtlasDispatch.Run` 没有正式调用者，`DoctrineContext.Support` 恒为空。`AtlasTakeover.cs` 是 `AtlasSupport` 的一部分，仍与旧调度互相引用。 |
| 新版共用规则 | 保留 `AtlasFactoryPolicy.CanLaunch` 与 `HasLandExit`。前者检查出厂条件，后者参与母厂选址和挂件选择。`AtlasRotation` 仍可写入 `AtlasFactoryDecision` 与 `AtlasFactoryOption`。 |
| 记录与显示 | `AtlasTacticalTrace` 挂接或清空支援事件，`AiDoctrineEvent` 保留支援摘要，`DuelMatchRecord` 记录支援版本，`DuelAssaultRecord` 和 `SpectatorTelemetry` 解释支援阶段，`TickDigest` 读取支援事件。它们均不派兵。 |
| 旧测试及辅助代码 | 核对 `AlliedReplay`、`AlliedTactics`、`AtlasAlliedReplayTests`、`AtlasSupportTests`、`AtlasFrontsTests`、`AtlasMusterTests`、`AtlasSearchDutyTests` 的任务与支援断言。另查 `AtlasDuelTests`、`CanalValidationBenchmark`、`AtlasObserverPlayModeTests`、`TickDigestTests` 的版本、显示与摘要断言。 |

## 实施交接

- **已交付**　2026 年 12 月 21 日，本地 `codex/atlas-baseline-takeover` 集成至 `befdaf8`，未推送。普通观战与批量对局原本已共用新版策略。移除 20 个旧调度脚本，保留其他阵营和通用母厂出口规则。新版按席位记录合法观测、选择和实际命令，复盘拒绝旧支援请求。多人报告沿用旧字段，版本改为 8。详见[旧断言与替代反例](independent-orders.md)。重开使用现有换局清理机制，新增同一世界对照用例。
- **工时**　原始接单时间 19:15，约 23 分钟后进入交接，含准备、等待、审查和两次短测尝试。原记录 `local-atlas-baseline-spectator` 已停止，不再续跑。
- **已核对**　入口与引用静态核对完成，集成差异通过空白检查。审查后统一回防任务分类和报告版本识别，补充观战中对实际集火目标的核对。
- **失败与未测**　首次在 `a68cab1` 编译测试时，匿名回波用例的集合断言误用字符串重载，详见 `Builds/AI-checks/20261221-193456-108338-focus/focus.log`。在 `befdaf8` 拆成两个集合断言后，复验因 `Temp/UnityLockfile` 存在而未启动。之后确认无 Unity 进程且可独占打开该空文件，清理残留锁。首轮对照预置通用母厂（108）与 T1 轻型坦克（111），不覆盖持续盈余计时和已付款母厂出口受阻计时。未运行界面测试、实机报告脚本、整局、双入口或 Windows 专项。原观战父票 #152 的缺口保留，训练尚未启动。

### 设计者特许的一次受控复验

2026 年 12 月 21 日，在 `c97375f` 上按原清单执行 10 项 EditMode 测试，含启动用时 35.35 秒。为执行本次特许，临时修改 `scripts/spec_budget.py`，报告如实记录该差异。原关闭标记、计时与两次尝试均保留。结束后恢复脚本，未改游戏或测试代码。报告位于 `Builds/AI-checks/20261221-194059-387053-focus/focus.xml`。

**通过 7 项。** 包括同一世界按原配置重开、矿点受阻后重开与全新开局的采矿生产搜索对照、分别启用一个或两个友方席位时的命令归属、两席独立申请同一矿点、记录开关与合法情报对照、交火运河席位和重开设置检查。

**失败 3 项。** 正常回放与注入旧支援请求的回放均在第一刻被资源核对拦截。观察器将总质量产出增量直接与矿点产出比较，遗漏核心基地和质量制造的来源。旧支援请求是否会被拒绝仍未验证。另一项在失联前发现多条集火命令，测试却要求只有一条。后续应按发令单位核对目标，并保留失联、隐藏状态变化及重新目视的对照。此次特许已用完，未修改失败用例或再次运行。
