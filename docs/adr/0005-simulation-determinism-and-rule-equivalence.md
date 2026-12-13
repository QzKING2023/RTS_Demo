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
