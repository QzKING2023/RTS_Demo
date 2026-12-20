# Atlas 队友求援

本页说明[队友求援与多线调兵](https://github.com/QzKING2023/RTS_Demo/issues/113)中[单处求援的约定](https://github.com/QzKING2023/RTS_Demo/issues/114)。例子来自受控仿真。多人原图的胜负、发射和命中要从该场完整战报另查。

## 怎样读一条求援

打开观战面板的事件列表，筛选战术目标。用 Allied support 查看请求，用同队同号的 Request 跟进。切到单队视角后只会看到这支队伍的请求，界面还会重新编号单位与事件。切回旁观视角时要一起核对队伍和请求号。同号的 Wave 属于出击或换路，和请求分别编号。

例如在受控对局中，S2 指挥核心位于（74，26），目视到敌方 T1 轻型坦克（111）进入射程。S1 留下一辆 T1 轻型坦克（111），让另一辆从（30，26）前往三格防区。按每秒 4 个世界单位计算，直达西缘需要 8 秒。如果水道只在北面留有缺口，最近入口改变，预计耗时变成 13 秒。完全隔断时，S1 会以无路可走为由拒绝。

| 事件 | 对局中发生的事 |
| --- | --- |
| Requested | 本席目视到指挥核心、通用母厂或采矿机面临威胁，说明所需职责、人数和期限。 |
| Accepted、Declined | 队友答应派出一名具体成员，或说明拒绝原因。同一拒绝原因不会每轮重发。 |
| On site | 接令时就在防区内。这类守军单列。 |
| Departed、Arrived | 接令后实际离开原位，随后进入防区。只看下令或自动开火无法证明到达。 |
| Withdrawn | 成员中途被截、所属席位出局、被本席召回、能力不再匹配、通路失效或已赶不上期限。 |
| Released、Closed | 解除成员任务并关闭请求。同一轮的其他任务可以再次使用仍在场的成员。 |

## 何时做决定

仅普通 Encounters 策略、同队开局至少两席时使用协作规则。单挑、旧策略、大规模场景和首次订单实验沿用原入口。队友出局后保留多人侦察与反攻，最后一个队友出局后停止发出普通求援。重开对局时清空全部请求和成员。

每席先安排本土防守。敌军须由本队目视，武器能攻击设施，且已经进入射程或按公开速度五秒内可能进入射程。同一名敌军只触发一个地点，优先处理已经处于射程内的设施。只剩匿名回波时不开新请求。丢失目视后只允许回查已知地点，重新目视后可以继续原任务。如果旧位置已经能够确认安全，或距最后目视超过 15 秒，则解除请求。单次请求最长 45 秒。

停供会让一席提前决策。假如援军席先决策，求援席还没轮到，援军仍按本队当前的目视信息复核原请求。下一步命令只由本轮决策的席位向自己的成员下达。复核时可以对照 `AtlasSupportTests.EarlyDecisionAfterPowerLossChecksTeamSightWithoutCommandingRequester`。保持援军席停供，只改变求援席的供电状态，检查第 6 刻援军候选、次序、观察和实际命令。

所有本轮请求先集中公开，再由每席只在自己剩余的可用成员中确认人选。派人外援时保留基地守军，单纯拒绝不会额外扣留本席成员。核对武器能否接战、公开地形、已知建筑和剩余时间。按实际位置到下一格中心的距离、后续可通行格数及自身速度估计路程。每个防区和通行类型共用一份反向搜索结果。已知建筑或防区位置变化才重建。预计到达必须早于截止刻。实际绕行、拥堵和交火可能延误。最后由本席安排侦察、反攻、集结和待命，已接令的单位不再分配。

## 逐刻复核

普通入口的 `AiDoctrineEvent` 中，`EventKind = Support` 时，`Wave` 是请求号，`Route` 是 `AtlasSupportPhase`，`TargetCell` 是受援防区。战术分配和实际移动指令都用 `Task = Support` 及同一个 `Wave` 对应请求。前者记录任务目的地，后者可能指向途经格。详细复核时在开局后调用 `AtlasTacticalTrace.Attach(manager, match)`，每次仿真结束后立即读取同一实体的缓冲。下一刻开始会清空这些额外记录。决策不读取它们。

| 记录 | 核对方法 |
| --- | --- |
| 请求与来源 | 在 `AtlasSupportEvent` 中按 `Team`、`RequestId` 关联。`Requester` 发起，`Seat` 执行当前动作，`Kind` 标出设施或接替任务，`ParentId` 为来源请求号，没有来源时为零。席位、队伍下标从零开始。 |
| 需求与答复 | `Role`、`Needed` 记录所需职责与人数，`Available`、`Retained` 记录本席可抽调与保留人数。`Phase` 和 `Reason` 区分答应、拒绝、撤回与结束。 |
| 地点与时限 | `Site` 是防区中心，`Origin` 是受领位置，`Goal` 是承诺时的目的格。`OpenedTick`、`ObservedTick`、`ExpiresTick`、`EstimatedTick` 分别表示发起、观察、截止和预计到达的绝对刻数，`TravelSeconds` 以秒计。 |
| 成员与位置 | `Actor` 是成员编号，无成员时为零。将 `Tick` 与 `PositionTick` 分开。前者是决定时刻，后者是 `Position` 所在的实际观察刻。消失的成员只保留上次已知坐标。 |
| 选项与命令 | 按 `Tick`、`Seat`、`Actor` 和 `Ordinal` 将接受记录对应到 `AtlasTacticalOption` 及 `AtlasTacticalDecision.Choice`。无对应选项时序号为负一。`Eligible` 和 `Reason` 说明能不能去。`Written` 表示本轮有无改写命令，`Command` 是实际指令，可能包含临时绕行。 |

出发与到场按决策时可见的实际姿态确认。离开受领地点至少一格，或已经进入防区，才算实际出发。距离防区中心不超过三格算在场。两次决定之间以哪一刻首次越过边界，需再看逐刻位置。要查武器命中，按发射时所属任务关联弹体，不能只看命中时的当前任务。

## 复用测试

在 Unity Test Runner 中按下列名称过滤。独立运行同样可用 Unity CLI 的 `test` 与 `--filter` 参数。

- EditMode 运行 `RtsDemo.Tests.AtlasSupportTests`，覆盖同轮答复、实际移动、道路封闭、能力不符、错过时限、失联与重新目视、被截、出局、守备、私有信息差异、重开和记录开关。
- EditMode 运行 `RtsDemo.Tests.AtlasRecoveryTests`，其中有队友出局后幸存席继续侦察和开火的验证。
- PlayMode 运行 `RtsDemo.Tests.PlayMode.AtlasObserverPlayModeTests.EachTeamCanLocateItsOwnRequestAndSeeWhoWasAlreadyThere`。在伊西斯火山口湾为双方各增加一辆 T1 轻型坦克（111）和一辆 T1 轮式突袭车（112），构造两边同时目视告急的局面，核对实际面板、队伍隔离和定位。
