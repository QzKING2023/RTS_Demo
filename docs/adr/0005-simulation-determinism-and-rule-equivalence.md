# Deterministic matches within a version and stable rules across versions

The spectator and batch runners share a simulation, so the same version must reproduce the same match from the same initial state, seed and ordered inputs, regardless of job completion order. Across versions, identical inputs to economy, resource consumption and Assassination rules must yield identical results. A verified change to movement, congestion handling or strategic AI may change which events occur and therefore the outcome of a match, provided the change explains the divergence.

## Consequences

- Test repeatability within a version and compare rule outcomes across versions with controlled scenarios. When a route changes the arrival time at a Mass Deposit, the extraction start tick may change. The same extractor operating for the same ticks under the same conditions must still yield the same Mass.
- Keep normal unit composition, combat workload and balance parameters intact when comparing performance. Report separate stress scenarios independently.

## C0 例外 · Atlas 通用母厂升阶（#70、#75）

截至 B3 `c07917d` 和 C0 模式分离 `709f4b1`，Atlas 的升阶请求会即时免费抬高母厂阶梯，甚至能和换产同时生效。从 `7c3b58e` 起，同一版本的普通、规模验证、观战和批跑都执行下表。此例外只改变 Atlas 升阶。升级订单占用一座母厂，使解锁更高阶部队有可观察的资源和产线代价。

| 目标阶梯 | 物质 | 能量 | 基础工作量 | 建造算力 2 且供给充足时的 Tick 数 |
| --- | ---: | ---: | ---: | ---: |
| T2 | 140 | 480 | 12 | 180 |
| T3 | 315 | 1080 | 18 | 270 |
| Experimental | 560 | 1920 | 24 | 360 |

每座母厂从 T1 起一次只升一阶。当前订单完成并腾出产线后才能升级。升级期间拒绝换挂件、生产和重复升阶，完成时才解锁。缺物质按实际供给同比降速，缺能停摆后保留已付进度，复工只结算余额。母厂被毁或席位出局终止升级。挂件保留已解锁阶梯，升级投入不能折算为生产进度。原生产换单、其余经济、Lattice 坞口、Amalgam 体量和斩首规则不变。

Atlas 参数在 `WorkCosts.ForUpgrade` 独立列出，首版对齐 Lattice 公式。AI 预估和模拟结算读取同一处数据。跨版本比较时，第一次升阶请求可能使订单、收支、解锁时刻及后续战况分歧。同版仍须逐 Tick 一致。详见[受控验证和旧用例映射](../c0/75.md)。

## 02A 经济规则变更

**2026-12-13 · 设计已确认，尚待实现与回归。** 为让仓储真正支撑集中投资、让不同阵营的生产决策可以观察和比较，以下判例按[02A 经济设计](../gameplay/economy.md)调整。以上 C0 记录保留当时的判定。观战与批跑仍须使用同一版本的同一规则。本轮经济调整未改斩首，后续 [02B 的 Atlas 例外](#02b-atlas-核心与重建)另列。

| 受影响的判例 | C0 行为 | 02A 目标 |
| --- | --- | --- |
| 物质供给不足且库存耗尽 | 耗物质的订单按供应比例推进 | 相关工作停摆并保留进度，双资源订单停扣两种资源。纯用能设施在供能充足时继续工作。 |
| 新矿恢复少量收入 | 两条线可以同时按比例缓慢推进 | 按恢复后的负荷判断自动复工。供给不足时，允许 AI 主动暂停、积累储备并重启选定项目。 |
| Lattice 机动单位耗能攻击 | [两台 Dart 共用 5 能量](../../Assets/RtsDemo/Tests/EditMode/LatticeMovementAndBeamTests.cs#L116)，编号较小者开火。席位停摆时即使库存有 50 也无法开火。 | 按 [ADR-0021](0021-lattice-onboard-energy.md)，同样的席位库存不能直接供机动攻击。无余电、本机各有 5 且其他条件满足时，两台都能出手，即使席位已停摆。两台机体都空且无余电时均不能出手。 |
| Lattice 多台同时取电 | [光束逐发扣席位库存](../../Assets/RtsDemo/Simulation/LandCombatSystem.cs#L848)，无机体回充 | 原有支出优先。两台各需 10、自带 5、合计余电 10 时各得 5，交换编号后仍都能出手。未出手时[回充受速率和容量限制](../gameplay/combat-damage.md#供能算例)。交付的初始满储能计入造价，不能重复扣费。固定建筑仍按原规则供能。 |
| 仓容下降 | 物质超额可在当步支付订单后再裁减，能量先裁减 | 两种库存均在失去仓容时立即裁减超额，断网仍保留仓容。 |
| 晶格网络调度 | 坞口提供算力，生产与升阶平分网络供给 | 核心和专用算力节点供给，施工、维修、生产、升级和有效协助按额定需求占用，算力倍率封顶 1.5。 |
| 生产设施内部订单 | 原工时不受发电设施邻接影响 | 同席电厂的有效共边占[产线完整周长](../gameplay/construction.md#满额邻接与建筑周长)的比例决定加速程度，按已完成的产线阶梯计算，最高 +50%。基础速率与有效协助先相加，再统一乘邻接、算力与距离倍率，单件总成本不变。 |
| 工厂升阶与生产负荷 | [母厂与坞口](../../Assets/RtsDemo/Simulation/EconomySystem.cs#L852)完成升阶后开放新产品，基础工作速率不随阶梯增长 | [Q87～Q90](../gameplay/tech-tiers.md#常规工厂与生产周期)将常规三阶基础速率定为 2、6、20，重新标定工作量与资源总价。T3 代表订单无加速时 60 秒支付 2,160 物质，三倍速时 20 秒支付同样的总价。 |
| 高阶工程与巨兽 | [生产设施可升至实验级](../../Assets/RtsDemo/Simulation/EconomyComponents.cs#L70)，升级与厂内生产 Colossus 分别支付 560 物质 | 按 [ADR-0018](0018-engineering-tier-and-experimental-construction.md)，两类常规工厂止于 T3。厂内拒绝实验级升阶、生产与换单，检查[直接提交满进度生产单](../../Assets/RtsDemo/Tests/EditMode/PhysicalTruthLedgerTests.cs#L231)也不能交付巨兽。T3 建造者在厂外开工，相关费用独立核算。 |
| 在建建筑与战损 | [交付时](../../Assets/RtsDemo/Simulation/EconomySystem.cs#L868)才创建建筑，施工期间没有独立的工地残骸 | [首次支付起生成工地](../gameplay/construction.md#建筑工地)。建造者离开后保留进度，按新增进度增加生命值，完工保留战损，已支付 80 物质的工地被毁时留下 40 物质。 |
| 开工占位与同刻争夺 | [移动单位占位](../../Assets/RtsDemo/Tests/EditMode/StreamingEconomyTests.cs#L58)时可先付到 100%，[旧矿权测试](../../Assets/RtsDemo/Tests/EditMode/StreamingEconomyTests.cs#L38)处理已建成设施重叠后的收入 | 首次支付前检查实际占位。对[同时满足开工条件的席位](../gameplay/construction.md#开工与用地争夺)按种子、位置和 Tick 可复现地等概率抽签，每席一次，囊泡一并裁定。仅胜方支付。 |
| 工地撤销与建筑拆除 | [施工订单取消](../c0/73.md#L5)无退款，作业现场尚无独立工地 | 在建项目撤销立即腾地，已付 360 物质留下 180。已建成的非核心建筑须由同席建造者[现场拆除](../gameplay/construction.md#主动拆除)，完成时按被毁规则留下残骸并裁减超额库存。 |
| 工程协助 | [同席有效出力求和](../../Assets/RtsDemo/Simulation/EconomySystem.cs#L569)，Atlas 与 Lattice 的产线协助距离基准不同 | 协助按目标设施中心判定。施工、维修线性叠加。厂内生产、产线升阶、采集设施和仓库原位升级的有效协助上限，分别取该任务的基础工作速率。 |
| 待产与暂停 | [暂停单可与新单共存](../../Assets/RtsDemo/Tests/EditMode/AtlasFactoryUpgradeTests.cs#L135)，旧单保留 17.5 物质，新单另付 35 | [每厂一条队列](../gameplay/construction.md#生产队列)，待产改序免费，已付进度只有一份。暂停生产或升阶仍占线。Atlas 通用母厂可对未付清的生产单换单折算，Lattice 须撤单重开。 |
| Atlas 换单 | [现行公式](../../Assets/RtsDemo/Simulation/UniversalFactory.cs#L74)只看物质与能量，套用 Q95 代表价，T2 主力完成 90% 换造 T3 可得 25% 进度 | [Q107 修订 Q77](../gameplay/tech-tiers.md#atlas-换单的工作量上限)，再以实际完成的工作量限制进度，上例只得 13.5%。同速率下总工时由 53.1 秒回到 60 秒。连续换单不得恢复损失。工作量充足时仍应通过[三组资源折算判例](../../Assets/RtsDemo/Tests/EditMode/AtlasRosterAndUniversalFactoryTests.cs#L236)。 |
| 生产和升阶撤单 | [原有测试](../../Assets/RtsDemo/Tests/EditMode/AtlasFactoryUpgradeTests.cs#L109)验证失厂或出局会终止已付升阶，暂停也不退款 | [主动撤单](../gameplay/construction.md#撤单与换单)损失本单投入，满进度未交付也不能折算。撤销升阶保留旧阶，本次投入从后续残骸计价中剔除。 |
| 维修 | [合修 70 至 140 生命](../../Assets/RtsDemo/Tests/EditMode/StreamingEconomyTests.cs#L158)支付 17.5 物质、60 能量，[基价](../../Assets/RtsDemo/Simulation/EconomySystem.cs#L615)不随设施升阶增长 | 同一判例改付 8.75 物质、30 能量。[按已完成阶梯累计计价](../gameplay/construction.md#维修)，资源五折，工作量按实际修复比例足额计算。禁自修、跨席维修及维修工地。 |
| 完工等候与单位交付 | [落点受阻不重复扣费](../../Assets/RtsDemo/Tests/EditMode/StreamingEconomyTests.cs#L128)，联网坞口仍参与[同网分摊](../../Assets/RtsDemo/Simulation/EconomySystem.cs#L561) | 满进度未交付时占线，释放算力并停止扣费。按 [ADR-0017](0017-factory-egress-and-delivery.md) 在生成时结算一次并腾出产线，离厂与集结不重复记账。 |
| 采集设施与仓库升级 | 只有固定产出的采集设施 | 升矿停采并保留原仓容，升仓保留旧仓容和邻接。[Q106](../gameplay/economy.md#投资回收期)允许两类升级接受协助，满协助、其他倍率为 1 时工时减半。电厂邻接无效，Lattice 另计同网算力。 |
| 仓库与采集或发电设施共边 | 只有基础及附带仓容，直接相邻不增产 | [仓储邻接增产](../gameplay/economy.md#储存设施邻接增产)最高 50%。同阶仓库占满一格矿的四边时，T1 每秒产量从 4 增到 6。对角无效，升矿后重算仓库权重。 |
| [Q329 矿心与建造](../gameplay/construction.md#正方形建筑网格) | [普通 AI 选址](../../Assets/RtsDemo/AI/FactionDoctrine.cs#L719)避开已知矿点所在候选格 | 所有阵营只保留矿心一格供采集设施使用。新建与降落查完整占地，角落压住矿心也不得参加争地。未知矿心不得通过远程选址暴露。 |
| 矿点与发电规模 | 仅 4v4 额外配置矿点，普通局只有基础采集与发电设施 | 按 [Q321～Q322](../gameplay/economy.md#出生区与外围矿点) 在可建陆地规划天然矿点。沿岸和岛屿仍须现场发现，海图沿用相同数量参考。采集设施逐阶提升，高阶电厂由合格建造者独立新建，低阶电厂仍可继续工作，不能原位扩建。按 [Q105](../gameplay/economy.md#采集与发电规模)，单名同阶工程师无加速时各需 6、12、12 秒。 |
| 无新矿点时的增长 | 没有能量转物质的工业设施 | T3 物质制造器按[首轮参数](../gameplay/economy.md#物质制造与供电)每秒消耗 243 能量产出 4 物质。主动关闭或供能停摆时停止转化。 |
| 设施全失且无库存、无残骸 | 核心没有固定物质收入 | Atlas 按 [Q254、Q271](#02b-atlas-核心与重建)分开验证普通基地收入和工程能力，无独立席位保底。中央母核持续提供少量物质和能量。按 [Q170](../gameplay/economy.md#核心收入与重建)，中央母核每秒 2 能量可被驻军用完，净积累可为零。Amalgam 按席位限制保底恢复总量，避免随母体数量倍增。 |
| 汲取囊泡支付 | 普通分裂由母体支付，[旧通用施工判例](../../Assets/RtsDemo/Tests/EditMode/EnergyStallTests.cs#L93)还能使用席位库存 | 按 [ADR-0015](0015-faction-resource-ownership.md) 只允许来源母体支付。验证其他母体与席位统计值均不能替它支付，仍无能量消耗。 |
| 母厂永久升阶投入 | 按目录造价留下 17.5 物质，与升阶状态无关 | [永久升级已付部分计入残骸](../gameplay/economy.md#常规残骸计价)。按 [Q317 本体](../gameplay/atlas.md#母厂建设与战损)与 Q97 升级价，升 T2 支付一半时被毁留 245 物质，完成后留 445。订单取消仍无退款。 |
| 工程单位争夺尾量 | 按编号逐一取用，[同席回收测试](../../Assets/RtsDemo/Tests/EditMode/StreamingEconomyTests.cs#L79)检查合计收入 | 余额不足时按能力比例分配。跨席两名相同工程单位各能取 0.2、余额 0.3 时各得 0.15。同席总收入与当步支付规则保持不变。 |
| 母体同时接触 | [现行判例](../../Assets/RtsDemo/Tests/EditMode/AmalgamSimulationTests.cs#L61)由编号较小的母体独吞 | 工程单位当次取用后的余量，按[同时接触的席位均分](../gameplay/economy.md#多方回收和同刻争夺)，再分给各席接触的母体。交换编号后仍应保持席位所得。 |
| 母体阵亡后的残骸 | 初始和次级母体均按目录造价 560 留下 280 | [按尚未恢复的实际战损计价](../gameplay/economy.md#母体残骸计价)。分裂转移的体量不计战损。体量 195 的次级母体未经成长或分裂便阵亡时留下 97.5。 |

[同地争夺](../gameplay/construction.md#开工与用地争夺)不应奖励固定席位编号或重复发单。固定种子、位置、Tick 和合格席位集合，分别改变建造者数量、实体分配和遍历顺序，复核胜方一致，落选方无开工支出。对未识别的阻挡者只反馈受阻，沿用[队伍视角信息边界](0011-team-view-information-boundary.md)。

复核时区分[最后一份库存已经支付的进度](../../Assets/RtsDemo/Tests/EditMode/EnergyShieldTests.cs#L124)与此后的停摆。覆盖[失矿后重建](../../Assets/RtsDemo/Tests/EditMode/RecoveryDecisionTests.cs#L181)、[母厂升阶](../../Assets/RtsDemo/Tests/EditMode/AtlasFactoryUpgradeTests.cs#L72)与[中继衰减](../../Assets/RtsDemo/Tests/EditMode/LatticeNetworkEconomyTests.cs#L182)。晶格网络用新算力倍率计算基础进度，再验证最近核心的距离衰减只应用一次。

**[Q90、Q96～Q97 · 升阶成本](../gameplay/tech-tiers.md#工厂的两次升阶)重新标定。** 原定保留 Atlas 的 C0 升阶工时和总价。工厂提速后照搬旧工作量，会使升 T3 仅需 3 秒，失去停产投资的意义。保留逐厂逐阶、完成解锁和占线规则。两次升级分别需要 80、1,080 工作量，基础工时为 40、180 秒。按目标阶主力的基础每秒消耗定价，分别支付 800 物质、2,880 能量和 6,480 物质、21,600 能量。升级加速仅改变支付速率与工时。

**02A 历史价格对照。** T1 母厂本体取 35 物质、120 能量、6 工作量。按 Q79 从半血修满 T2 母厂，若沿用 C0 升级价格需 43.75 物质、150 能量、9 工作量，改用 Q97 后需 208.75 物质、750 能量、43 工作量。按 02A 计入永久升级的规则，升 T2 恰好支付一半和全部完成时被毁的残骸也从旧价格下的 52.5、87.5 变为 217.5、417.5 物质。

**[02B Q317 的回归基准](../gameplay/atlas.md#母厂建设与战损)。** T1 本体改用 90 物质、300 能量、15 工作量，Q97 两次升级的增量不变。T2 从半血修满需 222.5 物质、795 能量、47.5 工作量。升 T2 支付一半时被毁留 245 物质，先撤销再被毁留 45。已完工 T2、T3 分别留 445、3,685。

核对[经济增长与投资回收](../gameplay/economy.md#经济增长与投资回收)时，固定地图、采集阶梯、[仓库布局](0016-square-building-grid.md)和工作时间，分列矿点收入、核心收入、制造所得和回收所得。按 Q271 将 Atlas 的核心收入逐座归于正常经营的普通基地，无额外补发。地图调整另行核对每席 3 处出生矿、全图每席 6～9 处的参考量，以及[水上扩张与增援路线](../gameplay/domains-intel.md#第二轮--保护水上扩张与增援路线)。旧海底矿点仅作 C0 记录。沿用旧阶梯和参数且无增产时，同一处矿点在相同采集时间内的产出仍须一致。

活母体的[生命值与体量同步变化](../../Assets/RtsDemo/Simulation/AmalgamMechanics.cs#L65)。复核分裂、战损、囊泡供养和吞噬时，应逐个母体验证一比一增减。[开局母体留下 280 的旧判例](../../Assets/RtsDemo/Tests/EditMode/AssassinationMatchTests.cs#L68)仍需成立。次级母体另按实际体量校验，避免因末次伤害过量、重复受伤和恢复、分裂或融合而重复计价。

## 02A 斩首与终局殉爆

**2026-12-13 · [Q227～Q228](../gameplay/strategy-endgame.md#团队分工与出局) 已确认，待实现与回归。** C0 [先结算殉爆再登记核心死亡](../../Assets/RtsDemo/Simulation/MatchResolution.cs#L97)，连锁死亡可在写入胜方后继续。按源码推断，近距离互为最后核心时可能出现胜方已定、双方均无核心的局面。这与[普通局按存活队伍核对胜方](../../Assets/RtsDemo/Tests/PlayMode/OrdinarySpectatorPlayModeTests.cs#L259)的条件冲突，尚无专项实测。

为使胜方与终局存活状态一致，先判核心死亡、席位淘汰与队伍胜负。对局继续才处理允许的后续伤害，连锁中每次淘汰都要检查终局。正式终局后停止追加战斗损伤。保留队伍判负条件与[同刻独立命中的顺序](../../Assets/RtsDemo/Tests/EditMode/AssassinationMatchTests.cs#L96)。

**原判例的适用范围。** Q228 原以指挥官殉爆检验两种结果。1v1 已决时不得追加伤害，另有队友存活时则可能发生连锁淘汰。Q251 取消 Atlas 的伤害性殉爆，旧例仅保留为历史依据。继续用已发出的独立攻击验证比赛继续与正式终局的区别。

**[Q234 · 一次范围伤害](../gameplay/strategy-endgame.md#伤害与结算顺序)。** C0 的同次殉爆按遍历顺序扣血。新规则按爆点到受击者模拟中心的三维距离由近到远逐个处理。等距时结合比赛种子和本次事件作可复现的等概率排序，避免固定席位偏向。受控测试直接给定一次范围伤害，同时覆盖两队最后核心时，较近者先出局，正式终局立即截断其余伤害。复测交换距离、等距重跑、改变实体遍历顺序及未触发终局时各目标受全额伤害。

## 02B Atlas 核心与重建

**2026-12-14 · [核心制度](../gameplay/atlas.md#核心建筑与席位存亡)、[核心建设与专精](../gameplay/atlas.md#核心基地建设与升阶)、[运行规则](../gameplay/atlas.md#核心建筑的运行规则)、[转移](../gameplay/atlas.md#建筑转移)、[生产挂件](../gameplay/atlas.md#通用母厂与首轮参照)、[母厂和工程兵参数](../gameplay/atlas.md#母厂建设与战损)、[经济设施](../gameplay/atlas.md#经济设施与矿区扩张)、[矿区对照](../gameplay/atlas.md#矿区对照)及[耐久](../gameplay/atlas.md#建筑与工程兵耐久)已确认至 Q337，待实现与回归。[Q271](../gameplay/atlas.md#第一座基地与保底收入)取消 Atlas 独立的席位保底。** 为让多基地经营、区域部署与永久专精影响胜负，[ADR-0023](0023-atlas-core-structures.md)修订 Atlas 的跨版本等价要求。以下差异需要在同版观战与批跑中分别得到相同结果，其他阵营的核心判定不变。

| 受控局面 | 原 Atlas 设计 | 02B 验证预期 |
| --- | --- | --- |
| 标准开局与扩建 | 唯一机动指挥官 | 每席一座 T1 普通核心基地和一名 T1 工程兵。高阶工程兵可直建同阶普通基地，不能直建专精形态。分别在首次实付前后撤走合格工程兵，核对低阶工程兵能否接手 |
| 最后一座普通基地选择专精 | 无此路线 | 专精占用本座工程兵产线，暂停仍占线。完成前撤销损失本次投入，完成后即使已无其他工程来源也不能回退 |
| 摧毁开局核心 | 唯一指挥官阵亡即出局 | 另有已建成核心则继续。若只余新建工地则出局，99% 也不例外。升阶、专精、断电与转移不改变已建核心数 |
| 核心被毁，附近仍有敌友 | 比赛继续时，指挥官殉爆可造成连带伤害 | 三种核心均无此伤害，仍结算残骸。分别核对队友存活时独立在途攻击继续生效和正式终局后停止 |
| 库存与经济设施全失 | 单个指挥官提供固定收入且可亲自施工 | 只有一座经营中的 T1 基地，无其他收支，35 秒积累 35 / 140。仅余专精核心且无其他收入、无残骸时，即使有工程兵或母厂也无法靠等待积累资源。另测有库存但无工程来源 |
| 所有母厂仍为 T1 | 工程能力升至 T3 的指挥官可以直接开工建造巨兽 | T3 普通基地可生产 T3 工程兵，须等工程兵到场开工。低阶接手规则保留 |
| 同阶普通基地从零直建与逐阶建设 | 无此路线 | 直建高阶基地总投入较低。按各自路线复核工地、维修、升阶中被毁与主动撤销后的残骸，确认没有按另一条路线多计物质 |
| 核心升级与供能 | 无三形态 | 普通基地升阶或专精停收，要塞或雷达升阶停用。分别检验启用时空闲仍耗能、主动关闭、物质短缺、停电及复工 |
| 同一座 5×5 核心接受满协助和满额电厂邻接 | 无此布局 | 普通基地生产工程兵和普通升阶最高 3 倍速。专精改造及专精后升阶最高 2 倍速。经营收入、火力和探测不随共边增长 |
| 升级中的核心停摆或暂停 | 无此路线 | 保留基础光学、已付进度与仓容，经营、生产和专精职能不恢复。撤销时损失本次投入，完成按当时生命值比例换算 |
| 核心从陆地转移到水面 | 无此状态 | 起飞准备即停收且保留仓容，5×5 跨岸位置拒绝部署，完整合法水面允许部署。另测反向转移、空中被毁与裁减超额库存 |
| 同一 T1 普通基地发展为 T2 要塞 | 无此路线 | [两种顺序](../gameplay/atlas.md#专精改造与后续升阶)的追加投入均为 1,240 物质、4,160 能量、324 工作量。无加速、无停摆，连续工作时先专精 162 秒，先升阶 102 秒 |
| 远海基地或母厂补充工程兵 | [106 为 T1、非两栖](../../Assets/RtsDemo/Units/DefaultUnitCatalog.asset#L165) | [Q283](../gameplay/atlas.md#两栖工程兵)三阶均能在水面交付、浮渡和施工。出口受阻时保留已付进度，畅通后只交付一次。另测无法跨岸的地形 |
| [零能量转移](../gameplay/atlas.md#起降与停工) | 无此状态 | 起飞准备即停工、失去邻接，离地才释放原址。悬停和改向不限时，全程无额外能耗。开始部署才占新址，部署完成才恢复工作。保留原战损、阶梯、专精及核心资格 |
| [母厂携带订单](../gameplay/atlas.md#转移与生产订单) | 无此状态 | [Q310](../gameplay/atlas.md#开工地形与迁厂复查) 用 70%、99% 和满付的纯陆地产品转移至远海。部署完成时前两单取消全损，满付受阻仍占线，不能换单。静态地形合格而临时堵口不取消。已交付单位仍在原址独立离厂，不重复生成。自身升阶未结束不能转移 |
| [母厂跨岸及同刻争地](../gameplay/atlas.md#落点与岸厂) | [允许跨岸放置母厂](../../Assets/RtsDemo/Simulation/DomainMovement.cs#L63)，无降落争地 | 3×3 母厂可跨岸部署。降落与开工争同一位置时每席只有一次机会。固定种子、位置和时刻，改变同席请求数及处理顺序，获地席位应不变。落选工地不收费，落选建筑仍在空中 |
| [母厂所属域与光学](../gameplay/atlas.md#切域受击与基础光学) | [108 目录定义为陆地](../../Assets/RtsDemo/Units/UnitRosterFactory.cs#L88)，水面用例只检查放置、阶梯及高度 | 中心格决定唯一部署域。升级、停电与转移保留基础光学，另测核心雷达停工后失去主动探测。对照浅潜目标在离地前、离地后和落地时的可见性 |
| [起降与切域](../gameplay/atlas.md#飞行尺寸与起降净空) | 无建筑转移 | 起降开始前查净空，开始后保留必要空间，受损不打断。切域同刻用新域及占位判断接触。对照范围内外的维修、部署后立即起飞及最后核心在降落期间被毁 |
| [局部重叠争地](../gameplay/atlas.md#局部重叠的用地争夺) | 无降落与开工共同争地 | 三席依次相交，首尾互不冲突。枚举六种席位优先顺序，四种首尾同获地，两种仅中间获地。另验同席重复请求不增加机会 |
| [初装、工程兵与开工地形](../gameplay/atlas.md#初始挂件与产品分工) | [新厂未装挂件，106 号按陆军产品匹配](../gameplay/atlas.md#c0-换挂件与换单) | 开工锁定首件，三种挂件均能造工程兵。内陆无下水地形不能开工造舰，另测岸厂开工后堵口 |
| [改装、排队与换单](../gameplay/atlas.md#换挂件与换单) | 立即换件，单独换件可能撤销不兼容活动单 | 改装固定 3 秒，断电可完成。拒绝跨挂件混排。单独改装不能自动撤单，明确跨挂件换单仍按三项折算。升阶和迁厂保留挂件 |
| [改装中断与排队](../gameplay/atlas.md#改装时序与队列) | 无独立工时 | 拒绝无效请求时保留原单。改装开始后禁止取消、改向、起飞。完成才折算一次，保留主动暂停，移除不兼容未付项，含不兼容项的循环组停止循环。单独换件时 60% 工程兵仍为 60% |
| [母厂战损与工程兵生产](../gameplay/atlas.md#工程兵生产参数) | 升阶未改变生命上限，工程兵 106 仅 T1 | 40% 生命的母厂升阶后仍为 40%，改装和转移不改上限。三阶工程兵在同阶普通基地和三种挂件母厂的基础生产工时均为 3、10、20 秒 |
| [经济设施与选址](../gameplay/atlas.md#经济设施与矿区扩张) | 107、109 均为 T1 陆地建筑，均需 35 物质 | T1 矿机需 36 物质，电厂仍需 35。矿机只建在陆地矿心，电厂、两类仓库和制造器整座建在陆地或水面，核对共边与所属域 |
| [升阶与制造](../gameplay/atlas.md#矿机与升矿) | 无对应高阶经济设施对照 | 同阶同进度核对已付资源、停采、原仓容与仓库邻接，完成时用最后的生命值比例换算。T3 制造器比较利用余电和配套发电两种投入 |
| [隔岸施工](../gameplay/atlas.md#两栖工程兵)与[耐久](../gameplay/atlas.md#生命上限首轮参考) | 工程兵 106 仅陆地，T1 母厂与矿机同为 140 生命 | 工程兵浮渡时可在距离 8 开建陆矿，8.01 不可。各阶无主动攻击。不同路线同阶同形态核心上限一致，维修基数按实际投入。核对专精完成时生命比例及起飞前后存亡 |
| [敌方目视识别挂件](0011-team-view-information-boundary.md#atlas-母厂挂件与生产情报) | [敌厂挂件与进度都隐藏](../../Assets/RtsDemo/Tests/EditMode/AtlasRosterAndUniversalFactoryTests.cs#L569) | 敌方 AI 与队伍视角在目视时均能识别外露挂件与改装动作，继续隐藏产品、队列、进度及能源告警。改装途中仅见原挂件，第 2 秒失去目视后信号不更新方向，重新识别才见结果 |
