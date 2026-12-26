# 规格工时与验证规则

2026 年 12 月 25 日由设计者澄清。以下适用于后续规格。已关闭记录、原专项次数、历史截止和证据均保留。阶段 2 授权只适用于原范围。

## 先区分轮次、规格和工单

| 对象 | 如何安排 |
|---|---|
| 轮次 | 以约定成果结束，可跨会话和多份规格。没有统一的 12 小时上限，历史近 30 小时也不是新限额。若单独指定阶段截止、成本或资源上限则从严。 |
| 独立规格 | 一个能独立验收的结果。新增功能编码建议 2～3 小时。测试、针对性修复、审查、等待和交接不扣这个编码估算，但从首次实际领取或分派较早时刻连续计入总历时。通常 4 小时内交付。 |
| 小工单 | 属于父规格的局部行为与最小反例。首轮必要测试可按约 10 分钟估算。多票共享原表，不逐票开新表。工单编号本身不分配预算。 |

审阅、静态检查和人工核对计入总历时。没有每份规格累计 10 或 50 分钟的通用验证上限。例：编码 125 分钟、审阅 20 分钟、测试 35 分钟、修复 25 分钟、交接 10 分钟，依次完成共 215 分钟。并行工作按实际经过时间计一次，不把 215 分钟都记成编码。估算不能替代受管入口的实际限制。

## 领取、复核与停止

1. 派发前写明单一结果、可写路径和签名、最小反例、预计编码与验证时间、失败退路。确认剩余时间能容纳下一步。独立任务可分别计时，不能拆分未完成工作规避截止。
2. 接单即记原始时间，首次进度报告正常收尾点与最迟停止点。每 30 分钟以及恢复、派发、合入、运行前核对原表和剩余量。2～3 小时是编码建议，不因墙钟满 2.5 小时自动冻结。预计无法收口时提前停止扩展，保留缺口。
3. 一般 4 小时内连同交接结束。只有已在收尾且有具体理由，如最后一项已授权验证即将结束或局部修正即将完成，负责人方可在 4 小时前登记原因、剩余动作、所需分钟及明确截止，一次、不超过 30 分钟，不能预支、滚动追加或用于新功能。未登记到点即停。最迟原起点加 270 分钟，不能等一局打完或留后台继续。预留交接时间，建议至少 10 分钟，收到停止要求立即停。
4. 复核线与截止分开。同根因累计 60 分钟、连续两轮无新证据或同交付累计 90 分钟时，暂停扩展并复核价值。负责人可在原范围内写明新证据和停止条件后继续，不自动升级成设计者审批。

## 验证只回答本次问题

- 先查同版证据。普通定向短测按已批准范围执行，原规格定稿前允许就首次失败修复并仅复验受影响项一次，编译或夹具错误也占次数。一次最多 5 分钟沿用为当前短测入口限制。第二次失败停该项。不同工单的独立反例不能当成重试，也不能用新增工单绕开失败限制。
- 有必要的功能测试、修复与集成放在定稿前。定稿后只能在授权内验证、归档和交接。失败保留原版与上一个通过点，不改冻结物。完整对局、多种子、跨图、训练、性能、构建、实机、录像等仅按明确批准的专项清单执行。性能先查[性能预算](../benchmark.md#benchmark-budget-check)。单次专项的明示上限仍有效，不能推导成全规格上限。
- 所有耗时验证须经 [spec_budget.py](../../scripts/spec_budget.py)。禁止直接调用 Unity、其他脚本或外部运行器绕过。失败、未决、未测分列，证据充分即停。

## 预检拒绝与计次

受管入口先取得全局串行锁和规格目录的 `busy` 锁，再核对授权、剩余时间及当前工作树的 `Temp/UnityLockfile`。两把运行锁一直保留到结果写回。遇到已有锁时保留现场，由负责人核实占用情况。确认占用解除后，仍须按原授权和原截止时间重新申请运行。

只有在保存运行记录之前就明确拒绝、确定未启动验证的请求才不扣次。每次拒绝在 Git 共用目录的 `rts-specs/preflight-rejections/` 下单独写入一份 JSON，记录时间、规格目录、工作树、工单、入口、参数及原因。可按工单和工作树核对，`started: false` 表示请求止于预检。拒绝记录不授予复验资格，也不改历史次数。

运行记录保存后，子进程启动验证前还会复核项目锁和运行凭据。从登记到复核之间出现新锁时，停止执行并保留已登记次数。编译失败、断言失败、超时或中断同样计次，仍按原有失败限制处理。

## 新旧记录与授权

没有版本号的原表沿用旧规则，包括 180 分钟停止实现、定稿后压缩时间、父表短测次数和专项总额限制。历史追加入口仍只认当时的凭据。现有表只查状态，不迁移、不重开，不能用新版宽限。所有工作树须使用同一版工具，运行期间 Git 共用目录的 `rts-specs/validation.busy` 串行保护新旧表和历史追加验证。若进程异常退出后锁仍存在，保留现场并交负责人核查。

新建父规格只写第 2 版记录。协调方在 Git 共用目录下独立维护 `rts-approvals/<父规格>/`，通过文件权限或单独账户限制执行者只能读取。工具没有签发授权、改清单或补次数的命令。同一账户若能手改授权和原表，脚本无法代替权限隔离。按设计者原文逐条核准清单，模板或一段引文不能自行授予执行权。可用 `git rev-parse --path-format=absolute --git-common-dir` 查看共用目录。

开工前由协调方准备 UTF-8 的 `scope.json`。以下为虚构格式示例，不代表项目授权。

```json
{
  "parent": "local-order-check",
  "since": "2026-12-25T09:00:00-08:00",
  "base": "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa",
  "source": {
    "commit": "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb",
    "path": "docs/approval.md",
    "quote": "允许核对拒绝订单和保留订单，首次失败可修正后复验一次。",
    "dispatch": "示例派发记录"
  },
  "jobs": [
    {
      "ticket": "order-check",
      "example": "订单被拒绝时保留原订单",
      "kind": "focus",
      "args": ["--test", "Orders.Reject", "--test", "Orders.Keep"],
      "minutes": 5,
      "attempts": 2
    }
  ]
}
```

`since` 为首次领取和派发中较早的时刻。`base` 是开工基线，必须包含原文所在的完整提交。工具从该提交核对原文，登记整份清单的 SHA-256。父规格和单项均可另填带时区的 `until` 作为更早截止，不随宽限顺延。工单标识只用小写英文、数字和连字符。反例和短测用例不得跨票重复。普通短测限一次或两次，单次不超过五分钟。专项逐项写明入口、完整参数、次数和分钟数，定稿后执行，训练和交互各自只支持一次。开工后不能改清单。

每次运行前由协调方按实际获准版本提供 `<工单>-<从 1 起的次数>.json`。字段为 `approval`（状态显示的原始清单摘要）、`ticket`、`attempt`（整数）、`revision`（完整提交）和 `args`（实际参数数组）。首次和专项参数必须逐项与清单相同。复验必须是原失败版本的后续修正提交，且只能核对原模式下受影响的用例。子集也会用掉整张工单的复验机会。失败记录留在父表的 `runs` 中。保持工作树干净，换树仍查同一份父表。

## 计时和停止命令

在仓库根目录用 PowerShell 7 和 Python 3.10 以上版本执行。`$spec` 用父规格编号。没有父票时一次性指定稳定的 `local-英文名称`，建票后沿用原标识。`$received` 直接读取协调方清单中的 `since`，保留原时区，登记稍晚也不能改用当前时间。示例按各自时点执行，不要整段连续运行。

```powershell
# 首次开工时读取清单原时间。先将 $spec 设为实际父规格标识。
$common = git rev-parse --path-format=absolute --git-common-dir
$scopePath = Join-Path $common "rts-approvals/$spec/scope.json"
$scope = [System.Text.Json.JsonDocument]::Parse([System.IO.File]::ReadAllText($scopePath))
$received = $scope.RootElement.GetProperty('since').GetString()
python -B -X utf8 scripts/spec_budget.py $spec start --since $received

# 恢复或检查进度。记录已存在时只查状态。
python -B -X utf8 scripts/spec_budget.py $spec status

# 上文示例工单首次短测，需先有 order-check-1.json。
python -B -X utf8 scripts/spec_budget.py $spec run --ticket order-check focus --test Orders.Reject --test Orders.Keep

# 仅在确有必要、仍未到期且已进入收尾时执行，说明具体原因与剩余动作。
python -B -X utf8 scripts/spec_budget.py $spec extend --minutes 15 --reason '最后一项断言已修正' --remaining '复验该断言并交接'

# 实现和审查结束。没有额外验证时可以直接交接。
python -B -X utf8 scripts/spec_budget.py $spec freeze

# 仅当另有下文所示的专项授权和逐次凭据时，才在定稿后执行。
python -B -X utf8 scripts/spec_budget.py $spec run --ticket regression key

# 收到停止要求或交接时执行。可从另一个终端取消正在执行的验证。
python -B -X utf8 scripts/spec_budget.py $spec close
```

同一份记录位于 Git 共用目录的 `rts-specs/<标识>/`，无需提交。新版按原起点加 240 分钟计算，定稿不缩短总历时。一次宽限为 1～30 分钟，明确截止从原起点计算。验证须为交接留下十分钟，为清理再留五秒。主动停止用 `close`，不等待锁释放。旧表运行不传 `--ticket`。

## 独立审阅发现遗漏时补验一次

按[方案 B 的授权原文](../phase3-progress.md)，独立审阅指出同一范围内有漏测、夹具遗漏或覆盖不足时，协调者可以批准一次补验。先比对原工单、候选提交的改动和审阅证据，确认没有新增功能、替换用例、按次数跳过检查或扩大验证范围。只适用于第 2 版父表已登记且最近一次成功结束的短测，允许原表已定稿或关闭。未运行、最近一次失败、父表有中断、超时或未结束的运行，都不能申请。旧表、专项和补验记录本身也不能申请。

- 最近一次已全量通过时，候选提交的文件树必须与该次通过版本不同。空提交不能领取补验。沿用原入口和全部原参数，固定无参检查必须完整执行。
- 原 `focus` 首次失败、修正后仅复验部分用例且通过时，允许在该通过版本或其后继提交补齐遗漏。协调者须查阅逐例结果，确认已知失败均已修正并通过，审阅证据应明确指出漏测项。原表只记整次退出码，不能单凭退出码认定某一例漏测。只批准原清单中未纳入该次复验的用例，保留原名、顺序和运行模式，不能重跑已经复验的用例。例如上文的订单检查若仅复验了 `Orders.Reject`，有漏测依据时可以批准 `["--test", "Orders.Keep"]`。

协调者在原授权目录单独签发 `<原工单>-supplement.json`，执行者只读。各字段填写如下。

| 字段 | 取值 |
| --- | --- |
| `parent`、`ticket`、`approval` | 原父规格标识、原工单标识、原清单摘要 |
| `since`、`until` | 带时区的原起点和原表实际交接截止，计入已登记宽限和更早的明确截止 |
| `revision`、`kind`、`args` | 经审阅的完整提交、原短测入口和按上文规则批准的完整参数数组 |
| `minutes` | 正整数，最多五分钟，不能超过原工单单次时长 |
| `coordinator`、`reviewer`、`implementer` | 协调者、独立审阅者和实施者各自的身份标识，三者须不同 |
| `reason`、`finding` | 原因只填“漏测”“夹具遗漏”或“覆盖不足”，另写清具体遗漏 |
| `evidence`、`dispatch` | 可回查的独立审阅证据位置和协调者批准记录 |

脚本核对身份标识与凭据内容。身份真实性、证据是否充分和代码改动是否属于原范围由协调者核实。保持工作树干净，使用包含原基线、定稿提交和原工单最近通过版本的获准提交。以原规格和原工单为参数，不能另传入口或用例。

```powershell
python -B -X utf8 scripts/spec_budget.py $spec supplement --ticket $ticket
# 查结果或立即停止正在运行的补验时使用独立记录名。
$record = "local-supplement-$spec-$ticket"
python -B -X utf8 scripts/spec_budget.py $record status
python -B -X utf8 scripts/spec_budget.py $record close
```

补验先取全局串行锁，再取原表锁，直至结果写完才释放。期间不能登记宽限或定稿，仍可用补验记录名执行 `close`。原表状态和关闭标记保持不变。沿用原起止、已登记的宽限、工单更早截止、清理和交接预留。

补验取得两把锁后，先核对独立凭据、剩余时间、命令和项目锁。若遇锁或其他预检拒绝，工具按[预检规则](#预检拒绝与计次)以 `supplement` 为入口单独留证，不创建补验目录。占用解除后仍须重新核对原授权。

工具在 `rts-specs/local-supplement-<父规格>-<原工单>/` 记录凭据、摘要、命令、起止和结果。子进程启动时再次核对。该目录一经创建就占用唯一机会，已有历史目录同样生效。失败、中断或超时立即停，保留现场，不能换名、换提交或回到原工单再试。协调者交接时另记实际等待时间。

## 专项登记与入口范围

上述订单清单只含短测。若设计者原文另行批准历史回归，协调方须在首次开工前把相应依据和工单一起写入 `scope.json`。例如，获准一次、最多十五分钟的回归可在 `jobs` 中登记以下条目。

```json
{"ticket":"regression","example":"核对早期交战和地图回归","kind":"key","args":[],"minutes":15,"attempts":1}
```

定稿后，协调方在同一授权目录提供 `regression-1.json`，将 `approval` 填为该父表显示的清单摘要，`revision` 填为定稿提交，`ticket`、`attempt` 和 `args` 分别填为 `"regression"`、`1` 和 `[]`。执行者在该提交的干净工作树中使用 `run --ticket <工单> <入口>`，按清单顺序追加全部参数。即使入口没有额外参数，也必须指定工单。若需要新版尚未接入的构建等步骤，保留缺口，不借用旧表。

新版仅接入能核对实际 Python 命令行的短测、AI 验证、`benchmark` 和阶段三训练、交互入口。其他入口保留旧表行为，新表不接受。入口存在不代表专项已获批准。

| 入口 | 适用记录 | 使用范围 |
| --- | --- | --- |
| `focus` | 新旧表 | 指定 1～10 个准确的测试名，重复写 `--test`，省略 `RtsDemo.Tests.` 前缀。默认 EditMode，加 `--play` 只运行所选 PlayMode 用例。 |
| `quick` | 新旧表 | 仅当现有的 11 项独立交战、出口、扩矿与情报反例正好覆盖改动时使用。旧表与 `focus` 共用两次机会。 |
| `production-bridge`、`budget-selftest` | 新旧表 | 固定无参数短测，分别检查生产记录和隔离模拟时间下的计时规则。 |
| `key`、`probe`、`allies`、`diversity` | 新旧表 | 历史回归、策略诊断、双入口对照或多样性检查。先查[已有对局](ai-verification.md)。 |
| `atlas-baseline-check` | 仅新版 | [第四轮首训基准](../phase3-rounds.md#第四轮的授权边界)，定稿后一次，最多 35 分钟，无参数，不重试。 |
| `atlas-isis-diagnostic` | 仅新版 | 伊西斯火山口湾原位诊断，定稿后一次，最多 60000 刻或 10 分钟，先到即停。 |
| `atlas-segments` | 仅新版 | 仅供今后另行授权的固定清单。定稿后共用一次专项，每次调用只启动下一局。 |
| `atlas-standard-series` | 仅新版 | [第四轮追加授权](../phase3-rounds.md)的首训八局。新候选独立登记，每局只领一次。 |
| `atlas-production-demo` | 仅新版 | [第四轮首批真实生产示范](../phase3-rounds.md#第四轮的授权边界)，定稿后一次，采集、只读加载和清理共用最多 15 分钟，无参数，不重试。 |
| `full`、`EditMode`、`PlayMode` | 新旧表 | 完整测试或指定模式的完整测试。 |
| `benchmark` | 新旧表 | 性能检查，先核对[性能预算](../benchmark.md#benchmark-budget-check)。 |
| `ml-train`、`ml-interact` | 新旧表 | 阶段三训练和交互专项，分别核对授权。 |
| `suite` | 仅旧表 | 旧版 Unity 测试入口。 |
| `build`、`duel`、`bench4v4` | 仅旧表 | Windows 构建、[单种子观战复验](../windows-duel.md)或[天狼星峡湾两种子对照](ai-verification.md#ai-迭代的实机对照)。 |
| `art`、`clearance`、`prototype`、`phase2-visual` | 仅旧表 | 模型取景、巨像工具检查、旧原型复现和阶段 2 画面检查。 |

只读历史报告无需启动验证。命令放不进剩余时间、没有明确依据或预估不可靠时，不开专项。

### 伊西斯火山口湾原位诊断

按[方案 C 原文](../phase3-progress.md)另用已授权的新表，旧八局记录保持关闭。只登记一张 `atlas-isis-diagnostic` 工单，`args` 为 `[]`，`attempts` 为 `1`，`minutes` 为 1 至 10 的整数。定稿和运行前均核对 `210eaf8`、`9cff361` 和候选提交的 `Assets`（排除 `RtsDemo/Tests`）、`Packages` 和 `ProjectSettings`，原基准夹具须与 `9cff361` 一致，诊断夹具 `Assets/RtsDemo/Tests/EditMode/AtlasIsisDiagnosticTests.cs` 和对应的 `.cs.meta` 须已提交。定稿并取得凭据后只允许 `python scripts/spec_budget.py <父规格> run --ticket <工单> atlas-isis-diagnostic`。

工具只选 EditMode 的 `AtlasIsisDiagnosticTests.CaptureOriginal`。Unity 启动、末帧写入和进程清理都计时。夹具只在 `RTS_ATLAS_DIAGNOSTIC_CHECK=1` 时运行，以 `RTS_ATLAS_DIAGNOSTIC_UNTIL`（UTC Unix 毫秒，距硬截止提前 45 秒）、第 60000 刻、自然结束中最早者为准。输出写入 `RTS_ATLAS_DIAGNOSTIC_OUT` 指向的已建绝对目录 `Builds/AI-checks/<运行令牌>/records/`。报告和日志在上一级。

核对 `events.log`、`final.json` 和已到达的第 28000、30000、44000、46000、50000、60000 刻的 `tick-<刻数>.json`。若末刻正好是检查点，须同时写出两个文件，包括第 60000 刻。除检查点的 `stop` 为 `checkpoint` 外，两个 JSON 对象的内容须完全相同。是否复现须对照原日志，任何结果都不计入八项自然完赛。

每份 JSON 是单个 UTF-8 对象。`version` 为 1，`map` 为 `IsisCaldera2v2`，`seed` 为 17，`position` 为 `original`，`profile` 为 `Standard`。`tick` 是 0 到 60000 的整数。结算时 `finished` 为真，`winner` 为 0 或 1，末帧 `stop` 为 `finished`。未结算时 `winner` 为 -1，末帧按刻数或时间截断，分别写 `tick_limit` 或 `time_limit`。

`seats` 含四个对象，席位 `seat` 分别为 0、1、4、5，队伍 `team` 等于席位号整除 4。每席的 `population` 和 `resources` 为对象，`cores`、`factories`、`engineers`、`forces`、`orders`、`decisions`、`receipts`、`contacts`、`targets`、`movement`、`paths` 为对象数组。没有符合条件的记录时允许空数组，未观察到的情况须在证据中说明。

### 阿特拉斯仿真性能对照

先按[性能预算](../benchmark.md#阿特拉斯仿真对照)只读预览。开发入口的父表不能拿来跑性能对照。两个阶段各用一份第 2 版独立清单，每份 `scope.json` 沿用上文的 `parent`、`since`、`source` 和可选的 `until`。`base` 填本阶段受测提交的完整 40 位小写哈希，登记后只能在该提交定稿和运行。

| 阶段 | 父规格 | 唯一工单的 kind | 工单的 reference |
|---|---|---|---|
| 归因 | `local-phase3-sim-perf-baseline` | `atlas-perf-baseline` | 省略 |
| 优化 | `local-phase3-sim-perf-optimized` | `atlas-perf-optimized` | 已验收归因提交的完整哈希，须为优化提交的祖先 |

例如归因清单的 `jobs` 数组只有下列对象。优化阶段替换入口和反例说明，并补上表中的 `reference`。每阶段最多 45 分钟，工单可给更短的正整数分钟数或更早的 `until`。

```json
{"ticket":"compare","kind":"atlas-perf-baseline","example":"区分仿真和证据采集耗时","args":[],"attempts":1,"minutes":45}
```

协调方在同一授权目录提供 `compare-1.json`，其中 `approval` 为原始清单的 SHA-256，`ticket` 为 `compare`，`attempt` 为整数 1，`revision` 与 `base` 相同，`args` 为 `[]`。按上文 `start --since` 和 `freeze` 流程登记、定稿后，仅执行当前获准阶段对应的一条命令。

```powershell
python -B scripts/spec_budget.py local-phase3-sim-perf-baseline run --ticket compare atlas-perf-baseline
python -B scripts/spec_budget.py local-phase3-sim-perf-optimized run --ticket compare atlas-perf-optimized
```

全局锁内先核对版本、凭据、剩余时间和目录。登记运行即用掉唯一机会。旧表、普通 `focus`、跨票、额外参数和已存在的输出目录均不能启动。输出固定在 Git 共用目录的 `rts-specs/<父规格>/evidence/attempt`。子进程新建空的 `records`，通过 `RTS_ATLAS_PERF_` 前缀传入 `CHECK=1`、`OUT`（该目录绝对路径）、`PHASE`（baseline 或 optimized）、`UNTIL`（保护截止的 Unix 整秒）、`REVISION`（完整 HEAD）和 `REFERENCE`（归因时为空，优化时为归因 records 绝对路径）。

只有指定用例唯一通过、进程退出且凭据复核成功，才验收 `records` 下的五份 JSON。对 `verified.json` 只核对四个字段。`phase` 和 `revision` 须与本阶段一致，`ticks` 为整数 18000，`modes` 依次为 full、light、minimal、probe。

对 `full.json`、`light.json`、`minimal.json` 和 `probe.json` 分别核对档位、阶段、受测提交、地图和规则版本、基准策略版本、种子、出生位置、开局、刻频及首档标记。每份原件的 `referenceRevision` 在归因阶段为 `null` 或空字符串，优化阶段须为已批准的归因提交。核对第零刻摘要和每 1800 刻一段的十段记录，逐段比较 11 类状态摘要、交火摘要和关键事件。优化结果还须与已验收的归因记录一致。

父表和 `run.json` 保存五份文件的 SHA-256。归因正常关闭后仍可复核，请保留原始授权清单、父表、报告和原件。优化阶段在预览、登记、定稿及执行时复核归因授权、时限、受测版本、报告中的工作树状态和原件摘要。归因记录仍被占用或复核不符时停止。归档期间关闭或超时，报告保留未通过状态，父表记为中断，不能重试。

### 方案 C 决策专项

先按[性能预算](../benchmark.md#阿特拉斯决策归因与条件终局)预览当前阶段。入口开发表 `local-phase3-decision-entry` 只供协调方执行已授权的计时工具自检。旧性能表和首训八局表只读。每个阶段用独立的第 2 版清单，`base` 为当前受测提交的完整哈希，`jobs` 中仅一张 `compare` 工单。参考提交由上阶段已验收的父表确定，工单如写 `reference` 必须与其完整哈希一致。

| 父规格 | 唯一入口 | 含启退上限 | 版本要求 |
|---|---|---|---|
| `local-phase3-decision-baseline` | `atlas-decision-baseline` | 45 分钟 | 以旧性能优化版 `3dc8265` 为参考，受测提交须在其后 |
| `local-phase3-decision-optimized` | `atlas-decision-optimized` | 45 分钟 | 在本轮归因提交之后，逐段对照归因原件 |
| `local-phase3-decision-finish` | `atlas-decision-finish` | 工单固定填 60 分钟 | 必须与本轮优化提交相同，循环和 Apply 耗时均下降 |

归因工单示例如下。后两阶段按表替换入口、时长和反例说明。

```json
{"ticket":"compare","kind":"atlas-decision-baseline","example":"核对乙队第二席的 Apply 分项与原有行为","args":[],"attempts":1,"minutes":45}
```

按上文 `start --since`、`freeze` 的顺序登记和定稿。协调方在授权目录签发 `compare-1.json`，`approval` 填清单原文的 SHA-256，`revision` 填 `base`，`ticket`、`attempt`、`args` 分别填 `"compare"`、`1`、`[]`。在干净工作树只执行已预览且已批准的那一行。

```powershell
python -B -X utf8 scripts/spec_budget.py local-phase3-decision-baseline run --ticket compare atlas-decision-baseline
python -B -X utf8 scripts/spec_budget.py local-phase3-decision-optimized run --ticket compare atlas-decision-optimized
python -B -X utf8 scripts/spec_budget.py local-phase3-decision-finish run --ticket compare atlas-decision-finish
```

每次运行的原件固定在 Git 共用目录的 `rts-specs/<父规格>/evidence/attempt/records`。环境变量统一加 `RTS_ATLAS_DECISION_` 前缀。传入 `CHECK=1`、`PHASE`（baseline、optimized 或 finish）、`OUT`（本次 records 绝对路径）、`REVISION`（完整 HEAD）、`UNTIL`（硬截止前 45 秒的 Unix 整秒）、`REFERENCE`（上阶段 records 绝对路径）及 `REFERENCE_REVISION`（参考提交）。预览、登记、定稿和运行时沿版本链复核授权、报告、时限、原件和摘要。登记运行后即用掉本阶段机会。

归因和优化保留 `full.json`、`probe.json` 和 `verified.json`，前两份须写本阶段 `phase` 与 `referenceRevision`。验收沿用仿真性能对照的摘要和事件字段，`verified.json` 的 `modes` 只含依次排列的 full、probe。探针每段的 `breakdown` 记录席位 `seat`、模块 `module`、调用次数 `calls`、耗时 `ms`、候选数 `candidates`、拒绝数 `rejected`、原因 `reason` 和范围 `scope`（rule 或 shared），须有乙队第二席的 Apply 行。汇总行的 `reason` 填 `Total`，拒绝明细行填具体的英文原因，均不得留空。

终局只保留 `progress.log`、`timings.json` 和完整末帧 `final.json`，无需 `verified.json`。耗时文件只含受测提交 `revision` 和分段数组 `segments`，每 1800 刻及末刻各记一次。每行只含 `tick`、`wallMs`、`units`，耗时须为非负有限数。末帧的 `tested`、`token`、`rules`、`maps`、`baseline` 都用受测提交，`segment=1`、`ticks=90000`、`seconds=3600`，`until` 为保护截止的 Unix 毫秒。保留首训的自然胜负、逐席活动和两队行为判据。截断仍须写末帧，记未决，不通过也不重试。

### 今后另行授权的分局专项

本次没有分局执行授权。该入口固定使用 `AtlasSegmentTests.CaptureOne` 的普通观战仿真，不接收测试名、外部命令或命令行参数。仅限单张 `atlas-segments` 工单，`args` 为 `[]`，`attempts` 为 `1`，`minutes` 是整张工单的总额。协调者须在开工清单的这张工单中明确写入有序数组 `games`，每项只含以下四个整数。

| 字段 | 含义 |
|---|---|
| `scale` | 每队 2、3 或 4 席，使用人数对应的推荐地图，全席阿特拉斯。 |
| `seed` | 1 至 4294967295，同一人数和种子组合仅可出现一次。 |
| `ticks` | 单局上限 1 至 216000 刻。 |
| `seconds` | 含启动和退出，须大于 45 秒且不超过原总额。 |

定稿后每次使用同一份 `<工单>-1.json` 和同一条 `python scripts/spec_budget.py <父规格> run --ticket <工单> atlas-segments`。父表在全局锁内原子写入下一局的序号、配置、期限和令牌。每局从原总额扣除实际经过时间，单局时限同时受剩余总额约束。父规格及工单的绝对截止继续生效。剩余时间不够写出末帧和退出时拒绝启动。

夹具仅在 `RTS_ATLAS_SEGMENT_CHECK=1` 且 `RTS_ATLAS_SEGMENT_OUT` 指向已建空目录的绝对路径时开局。工具从本局配置传入同前缀的 `SCALE`、`SEED`、`TICKS`、`SECONDS` 和 `UNTIL`（UTC Unix 毫秒，提前 45 秒）。夹具每次推进前检查刻数和时间界限。每局在独立的 `records/final.json` 写入原配置、末刻、结算状态、胜方、停止原因及 `TickDigest` 各类状态摘要。工具核对后写回父表，再释放全局锁，其他规格可穿插已获准的短测。局间等待仍计入父规格总历时。失败、中断、超时、耗时为负、末帧缺失或不符均停止该清单，已登记的对局不能重领。达到观察上限的未决对局保留截断记录。

### 原位诊断与分局专项的退出核对

父进程确认整个作业成功退出后，仅对已核实的 `URP_PAIR` 自动改写，在本次 `run.json` 旁保存 `urp-generated.asset` 并恢复启动前的设置。随后重新核对工作树、原授权、执行凭据和末帧，全部通过才将报告标为通过。遇到未知改写时保留现场，拒绝继续。第二局及以后的复核沿用同一份凭据和全部已完成对局的耗时，不重新分配总额。

### 第四轮追加的首训八局

协调方先冻结候选，另用新版独立父表，保留原授权出处、派发和接单时间。原八局、原位诊断和工具开发的表都不能用于本次运行。`scope.json` 的 `base` 填受测提交，`jobs` 仅一项。沿用 `ticket`、`example`，固定 `kind` 为 `atlas-standard-series`，`args` 为空数组，`attempts` 为 1，`minutes` 为 75。另在这张工单中放入 `versions` 对象，四个值均为 40 位小写 Git 对象名。

| 字段 | 取值 |
| --- | --- |
| `rules` | 登记追加授权的提交 `ec36892` 之后新冻结的规则提交。 |
| `tested` | 与 `base` 一致。可以是规则提交本身，也可以是后续集成提交，两者的正式资源、程序、包和项目设置必须相同。允许测试目录变化。 |
| `maps` | 受测提交下 `Assets/RtsDemo/Map` 的目录树对象名。 |
| `baseline` | 受测提交下 `Assets/RtsDemo/AI` 的目录树对象名。 |

定稿后，八局共用与清单摘要和受测提交绑定的 `<工单>-1.json`。每次只执行一局，命令为 `python -B -X utf8 scripts/spec_budget.py <父规格> run --ticket <工单> atlas-standard-series`。先伊西斯火山口湾 2v2，再天狼星峡湾 1v1。各图先种子 17，再种子 73，每个种子先原位、后双方同序号席位交换出生位置。全席使用阿特拉斯标准基准 AI（Standard）。不接收自选顺序、测试名或额外参数。

每局含启动和退出最多 900 秒、90000 刻，累计最多 4500 秒。按剩余总额收紧单局时限，预留 45 秒写出末帧和退出。局间释放全局锁，等待计入父表总历时。只在上一局成功后继续。中断、超时、截断、错版、证据缺失或行为不达标均保留现场，不再领取。

每局在 `Builds/AI-checks/<令牌>/` 保留运行报告、测试报告和日志。夹具核对全局锁并一次性领取 `series.json`，改名为 `claimed.json`。查看 `records/progress.log` 的开局与分钟记录和 `records/final.json` 的逐席数据。每秒及核心损失、终局时记录经济，按同刻统计全队活跃矿数。武装交付按 1800 刻一分钟分组，从第 1 刻计起。正面单位按同一实体在双方起始核心连线上的投影判断是否越过中点。核心命中保留来源、发射编号和目标，光束只取有武器交付依据且直接击中实体的记录。验收还核对逐席出局、最后核心损失和自然终局的时刻。八局通过也不能替代情报、规则与受控表现的同版核对。

### 首训基准专项

协调者先核对[同版证据](../ai/first-training.md)与预计耗时。清单只登记一张 `kind` 为 `atlas-baseline-check` 的工单，`args` 为 `[]`，`attempts` 为 `1`，`minutes` 为 1 至 35 的整数。定稿并取得该版凭据后，唯一命令为 `python scripts/spec_budget.py <父规格> run --ticket <工单> atlas-baseline-check`。不得通过 `focus` 点名或追加选项。

工具只选 EditMode 的 `RtsDemo.Tests.AtlasTrainingBaselineTests.MissingNaturalFinishes`。本次目录为 `Builds/AI-checks/<时间戳>-atlas-baseline-check/`，保留 `run.json`、NUnit 报告和日志。仅此专项向 Unity 传入 `RTS_ATLAS_BASELINE_CHECK=1` 和 `RTS_ATLAS_BASELINE_OUT`（本次目录下已创建的 `records` 绝对路径）。普通测试发现该夹具时，未开启开关就不得启动对局。已开启但缺少证据目录时须报错。

夹具负责核对同版缺项、配置和结果，在 `records/` 写入逐局证据。全席阿特拉斯标准基准 AI（Standard），仅天狼星峡湾 1v1 和伊西斯火山口湾 2v2，各用种子 17、73，原位和双方互换出生位置各一次。八种配置只补缺项，超时、截断或原位重开不能代替自然完赛与换位证据。工具只验收指定用例恰好通过一次，逐局真实性仍须核查。

### 首批真实生产示范

协调者先审阅正式规则、合法观察、基准表现和八项自然完赛的同版原件。在训练线独立工作树登记一张 `atlas-production-demo` 工单，`args` 为 `[]`，`attempts` 为 `1`，`minutes` 为 1 至 15 的整数。定稿并取得该版本凭据后，只允许 `python scripts/spec_budget.py <父规格> run --ticket <工单> atlas-production-demo`。

定稿和启动时用 `validate_manifest` 检查 `ml/phase3/first_training.json`。规则锁定在 `210eaf8`，地图与基准 AI 取该提交的目录树，地形、教师和协议分别锁定在 `de8587c`、`7b654fc` 和 `37979a8`。清单须填写完整版本。除测试目录外，`Assets/RtsDemo`、协议解码器与清单校验器均须和规则提交一致。缺少采集夹具、读回脚本或阶段三批准的 Python 环境时拒绝执行。

只运行 EditMode 的 `RtsDemo.Tests.AtlasProductionDemoTests.CollectApprovedOpenings`。仅向该次 Unity 传入 `RTS_ATLAS_DEMO_CHECK=1` 和 `RTS_ATLAS_DEMO_OUT`，后者指向本次 `Builds/AI-checks/<时间戳>-atlas-production-demo/records` 的已建绝对目录。夹具只采天狼星峡湾 1v1 的训练开局（种子 17，标准）和验证开局（种子 73，偏防守），各用 S1、S5 两个出生位置。禁止接触独立测试对局或更新权重。

Unity 正常退出且指定用例恰好通过一次后，用批准的解释器执行 `-I -B -X utf8 ml/phase3/read_production_demo.py --manifest <清单绝对路径> --records <记录目录绝对路径>`。读回脚本只读，负责逐样本核对来源、划分和可加载性。退出码须为零，标准输出只能有一个 JSON 对象，`status` 为 `verified`，`train` 和 `validation` 为正整数，`samples` 数组每项为非空对象，长度等于两项计数之和。核对成功后在 `records` 同级保存 `readback.json`。读回失败、超时或清理未完成均不能算通过。

Unity 和读回共用扣除进程清理预留后的截止时间。子进程仅暂存 `readback.pending`，此时 `run.json` 的 `passed` 仍为 `false`。父进程确认全部后代退出、凭据仍有效且未停止或超时后，才发布 `readback.json` 并将报告标为通过。暂存文件不能作为通过证据。

**交接只写四件事。** 已经交付的行为与版本，实际耗时，验证了什么，失败、未决和未测项及下一步建议。局部通过不代表整体验收。必须保留胜负、战争迷雾和确定性标准，不能靠改规则、删失败用例或把中止记作通过来省时间。
