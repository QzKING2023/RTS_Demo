# 通用母厂的生产决策记录

第一版只覆盖[现有生产入口](03a-factory-policy.md)的 T1 通用母厂（108）和陆军挂件。每次决定对应一行 UTF-8 JSON。记录器不推进仿真、不提交命令，也不创建回执。

## 何时取值

1. 对局入口为同一局、同一席位、同一工厂的每次决定分配序号。调用 AI 后立即取 `LastProductionResult`。解绑后结果为空，不写记录。策略实际收到的输入随本次只读候选保留，不能用结算后的库存重建。
2. 在经济系统清空缓冲区前，按工厂、订单和产品身份复制对应的 `FactoryRetoolCommand`。同一挂件的普通生产不升阶。没有提交时不传命令。
3. 经济系统处理后，在同一对局和归属版本内按仿真刻及完整命令找到 `FactoryRetoolReceipt`。有订单时还核对席位、生产者、订单号、产品和生产类型。缺少回执时保留提交状态。由调用方保证对局和归属一致，原始命令不含这两项。
4. 构造 `AtlasProductionRecord(result, rules, map, split, policy, match, ownerVersion, sequence, submitted, response)`，用 `Encode()` 写一行。最后两项可省略。批量和交互使用相同字段，经济结算前后对照时沿用同一个追踪键，最终样本只收一条。Python 用 `decode_record(line)` 读取，未知协议版本或字段不匹配时抛出 `ValueError`。

## 字段与含义

| 字段 | 读取约定 |
| --- | --- |
| `version` | 整数 1。规则、地图、数据划分和策略版本由对局入口提供，导入批次另行核对这些版本。 |
| `rules, map, split, policy, source` | 依次为规则版本、带版本的地图标识、数据划分版本、策略版本、实际策略类型全名。 |
| `match, seat, tick, factory, ownerVersion, sequence` | 对局、席位、仿真刻、工厂实体编号、归属版本和序号共同定位一次决定。 |
| `task, opportunity, status` | 任务固定为 `production`。机会标志和具体原因沿用 `AtlasProductionResult`。 |
| `observation` | 策略收到的物质和能源产量、支出、库存，以及工厂等级和挂件。字段分别为 `massGeneration, energyGeneration, massSpent, energySpent, massStored, energyStored, tier, module`。 |
| `candidates, selected` | 候选只列合法产品，列表成员即合法掩码，没有填充项。原选按产品编号保存，等待单独编码。交换候选位置不会改变 T1 轻型坦克（111）的身份。 |
| `reservedMass, reservedEnergy, order, command` | 本次预算预留量、订单号及原命令。命令保留工厂、挂件、产品、订单、集结坐标和升级字段。预算预留不代表实际扣费。 |
| `receipt` | 回执内的 `tick, factory, order, product` 来自经济系统反馈，`rejection` 保留拒绝原因，`created` 只存实际创建的订单号。 |

除候选外，观察、原选、命令、回执和新订单号都用空数组或单元素数组表示缺失或存在。只把观察和候选送给生产策略。

- 未获得机会时 `opportunity=false`，例如产线占用为 `Occupied`。有机会却没有合法候选时为 `NoCandidates`。这两种情况都没有策略输入和原选。
- `Waiting` 的原选为 `[0]`。`Rejected` 保留非法产品，`SubmissionFailed` 保留合法但未提交成功的产品。三者都没有命令。
- `Submitted` 只证明已提交。回执为空时受理结果未知。回执的 `rejection` 为 `None` 才表示受理，其余值表示经济系统拒绝。受理不能证明单位已经出厂。执行、中断和接管不由本入口推断。

## 逐字段对照

`AtlasProductionRecordTests.ReadBackProduction` 通过真实生产入口分别选择 T1 轻型坦克（111）、T1 地面侦察车（113）、等待和非法产品。测试输出同时保留策略实收值、命令、经济回执关键字段和编码行。获准验证后，向模块 `ml.phase3.test_production_record` 提供该测试的 NUnit XML 路径作为首个参数。它核对四种选择的完整字典、提交和受理两个时点、后续占用、候选换序、订单错配和未知版本。缺少任何一种选择会失败。测试使用的版本名只标识测试局面。

本次仅静态检查。尚未运行 Unity 或 Python，也没有接入批量对局采集。
