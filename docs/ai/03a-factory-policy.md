# 阶段 03A（规则基线与训练环境）首份规格草案

## 让指定席位的一座通用母厂接受可替换的生产决定

2026 年 12 月 25 日待审阅。未立项、未计时、未实施。目标是让同一座空闲通用母厂（108）在相同合法局面下，随注入策略的选择产生不同的真实订单，并能从选择追到经济系统受理。只验证生产决策入口。训练模型、接管其他职责及[多战区验收](seat-command.md#如何验收多战区协调)另行交付。

[接入里程碑 A01](../phase3-tasks.md#接入里程碑)。准备基线见[交接现场](../phase3-progress.md)，派发必须补最新已验收分支、完整提交号、原父规格、剩余预算和验证授权。

## 最短路径

[AtlasRotation.TryProduce](../../Assets/RtsDemo/AI/AtlasRotation.cs#L45) 目前按配比轮转选兵。Observe 把已选答案排在首位，不能直接把这张表当输入。首次只覆盖已部署、空闲、具备陆军挂件的 T1 通用母厂的普通生产机会。补工程兵、升级、换挂件、在制订单和其他席位仍走原路径。用两种确定性测试策略替代模型，不恢复旧订单实验。

**非目标与接管时机**　只替换实际出现的普通生产机会。[阵营决策](../../Assets/RtsDemo/AI/AtlasFactionDoctrine.cs#L184)先处理响应、升级等操作。绑定不抢占这些职责。到达普通轮转、确认所属席位和工厂、排除在制、升级及队列占用后，在规则节流与配比选兵前调用一次。上游已占用或本刻未进入普通轮转，记录未获得决策机会及原因，不计为等待或样本。用一组明确满足上游条件的对照证明入口确实可达。

| 允许改动 | 职责 |
| --- | --- |
| [StrategicAiSystem.cs](../../Assets/RtsDemo/AI/StrategicAiSystem.cs) | 按游戏世界注入，绑定一个席位与工厂，创建决策上下文时传递。禁止进程级静态策略 |
| [FactionDoctrine.cs](../../Assets/RtsDemo/AI/FactionDoctrine.cs) | DoctrineContext 保存本次匹配的可选策略和结果记录入口 |
| [AtlasFactionDoctrine.cs](../../Assets/RtsDemo/AI/AtlasFactionDoctrine.cs) | 仅记录已绑定工厂未到达普通决策点的原因，不更改前序策略 |
| [AtlasRotation.cs](../../Assets/RtsDemo/AI/AtlasRotation.cs) | 在普通轮转挑选之前分流。复用出厂资格、集结点、既有命令提交与观战记录 |
| 新增 Assets/RtsDemo/AI/AtlasProductionPolicy.cs 及对应 .meta | 定义只读输入、选择接口和结果类型 |
| [AtlasFormalPolicyTests.cs](../../Assets/RtsDemo/Tests/EditMode/AtlasFormalPolicyTests.cs) | 用现有正式世界夹具和命令回执完成一个聚焦判例组 |

拟用签名如下，沿用 RtsDemo.AI 命名空间。

```csharp
// StrategicAiSystem 实例方法
public void SetProductionPolicy(byte seat, uint factoryId, IAtlasProductionPolicy policy);

public interface IAtlasProductionPolicy
{
    ushort Choose(in AtlasProductionView view);
}

// AtlasRotation 内的提交入口
internal static bool TryIssueSelected(DoctrineContext c, FriendlyUnit factory, ushort productId, out uint orderId);
```

传 null 解除绑定。输入只含本席当刻物质和能源收支、库存、工厂等级、挂件及只读候选。候选按正式目录与 AtlasFactoryPolicy.CanLaunch 筛选同挂件可生产的普通作战单位，去重、稳定排序。不得使用轮转偏好或节流阈值裁掉合法候选。轮转策略的节流逻辑只留给原路径。禁止传入世界、实体管理器、敌方隐藏资料、配比游标或教师答案。席位、工厂身份和时刻只作追踪。 候选还须检查产品可生产性、科技、陆军挂件与本次范围，CanLaunch 只判断出口，不能单独作为全部资格。

返回产品编号，零表示本轮等待。候选为空时记无可选产品。越界选择记拒绝，不替换为默认产品。等待、拒绝或已提交后，同刻不能由原轮转补发。注入时不推进原轮转游标。未绑定时保持原调用顺序、返回值、预算预留和游标推进。每次机会记录来源、候选、原选、提交状态与订单标识。提交沿用 [DoctrineCommands.Retool](../../Assets/RtsDemo/AI/DoctrineCommands.cs#L218)，由测试按席位、工厂与订单关联 FactoryRetoolReceipt 和实际 WorkOrder。提交不等于受理。

Retool 返回 void。调用前记录命令缓冲长度，调用后重新取缓冲，只有恰好追加一项且工厂和产品匹配，才读取新增项 NewOrderId 并调用原 Observe。未追加、等待、无候选与拒绝均不得索引末项或引用上一张订单。非提交路径返回零订单标识，另记明确结果。验证世界启用回执缓冲，交由真实经济系统推进。

## 独立验收

1. 固定同一合法起点，两种策略分别选择 T1 轻型坦克（111）和 T1 地面侦察车（113）。两次看到相同候选，各只提交一条，受理后实际生产订单分别匹配。无需等待出厂或完赛。
2. 在同一夹具里选择等待和非法产品，分别记录等待及拒绝，均无新增订单、重复扣用预算或偷偷补选。忙碌产线不被覆盖。解除绑定后，下一次普通选择与未绑定基准的轮转一致，其他席位不受影响。
3. 只改变隐藏敌情，保持本席合法历史和可见信号不变，输入、候选与确定性选择必须一致。不得借观战诊断传入答案。 对照两次的上游占用原因、是否得到机会和调用次数，防止两次都没有进入策略却误判通过。
4. 设置已排升级的母厂或已有他厂命令的缓冲。前者策略调用零次，后者等待时原缓冲逐项不变。空缓冲选择零同样不读末项。非法样例使用产品编号 65535，预期拒绝且订单标识为零。

**退路**　若无法核对回执，只交接最后可靠命令与缺失环节，保留本票未通过。接入里程碑还要展示真实模仿权重改变生产，毕业设计另验多战区。建议将上述边界合在 AtlasFormalPolicyTests.ProductionPolicyControlsOnlyEligibleLine 中，获准后按项目模板执行 `python -B -X utf8 scripts/spec_budget.py $spec run focus --test AtlasFormalPolicyTests.ProductionPolicyControlsOnlyEligibleLine`。此为拟建用例，尚未执行。

## 时限与授权

拟用原父规格 `local-phase3-a01`。启动时确认阶段余额和复核线。同一根因累计 60 分钟或两轮无新证据、同一交付累计 90 分钟时暂停扩展和昂贵验证，按[阶段止损办法](../phase3-execution.md#预算与止损)复用证据判断，未获续行依据不盲修。

初估实现及差异审查约两小时，正式派工前核对最近同类记录。若无法在限时内交付，先说明缺口并缩小范围。依[工时规则](../agents/spec-budget.md)按原接单时间登记父规格，2 小时 30 分停止扩展，3 小时前定稿，4 小时内停止全部工作。本草案不授权启动 Unity、训练、性能测试、构建或推送。默认只读差异，未运行的行为判例标未测。另获授权后仅通过 [spec_budget.py](../../scripts/spec_budget.py) 运行本组短测，每次最多 5 分钟，仅首次失败且定稿前修正后可复验一次。失败、未决、未测分列。

严禁空占位、TODO、pass、未实现桩代码、未要求的防御性 try-catch 或冗余参数校验。禁止改动经济结算、兵种参数或以修改基准答案通过验收。
