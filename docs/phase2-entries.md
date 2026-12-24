# 阶段 2 受管验证入口核对表

本文档服务于准备规格 `local-phase2-prepare`，以只读方式核对 [阶段 2 实施授权清单与边界](phase2-authorizations.md) 所列全部 28 个检查标识（7 项必要目视检查与 21 项任务清单专项验证）在当前仓库基线 `ba64dfa3fdf043e350eb1ecec26b318c79fa7b82`（分支 `QzKING2023/phase2-prep-entries`）下的真实受管入口、参数限制、现状缺口与最小配套方案。

> 本次核对未启动 Unity，未执行任何构建、录屏、性能测试或 `--dry-run` 预览，**本文全部 28 项当前均如实记为未测**。本文仅列出已存在的真实入口与源码依据，严禁假定不存在的脚本入口或绕过 `scripts/spec_budget.py` 直接运行耗时验证。

---

## 一、受管入口与公共约束总览

依据 `scripts/spec_budget.py`（第 18–29、40–50、118–137、145–162 行）：

- **短测入口（`SHORT`）**：仅 `focus`、`quick`，仅限 `freeze` 定稿前使用，最多 2 次、每次上限 5 分钟（300 秒），首次通过或未修复不得重试。
- **专项入口（`SPECIAL`）**：`key`、`probe`、`allies`、`diversity`、`full`、`EditMode`、`PlayMode`、`build`、`duel`、`suite`、`bench4v4`、`benchmark`、`art`、`prototype`、`clearance`。
- **单规格上限**：同一规格 `limits` 除 `build` 外最多允许 1 项专项入口，专项总上限不超过 50 分钟（3,000 秒），另留 10 分钟交接；专项必须在接单 `start` 时登记并在 `freeze` 定稿后执行，每项只执行一次、无自动重试。
- **已有目录硬限制**：`art` 入口仅接受 `Batch1`、`Batch2`、`Batch3`、`Batch4`、`M1b`、`M1c`、`M1d`、`Controlled` 这 8 个既有 Atlas 取景目录（调用 `ArtSource/Atlas/<目录>/proof.ps1`），尚无通用阶段 2 场景截屏入口。
- **关键源码现状**：
  - `ProjectSettings/ProjectSettings.asset` 第 170 行为 `enableFrameTimingStats: 0`，默认未启用 Unity 帧耗时统计。
  - `scripts/benchmark.py` 第 946–961 行支持 `--dry-run`、`--profile`（`smoke`、`regression`、`milestone`、`targeted`、`closeout`、`canal-validation`、`phase0-dual-ledger`），但旧版位置参数 `smoke` / `full` 仅用于预览与读报告，不可直接运行（第 982–983 行）；第 968–969 行限制非双账本模式禁止传入 `--player`，默认固定使用 `Builds/Windows/RTS_Demo.exe`（第 18 行），无法直接指定 `Builds/Candidates/` 下的正式候选包。
  - `scripts/benchmark.py` 第 157–167 行 `performance_misses` 已内置 3,600（1×）`P99 ≤ 16.67 ms`、6,000（1×）`P95 ≤ 16.67 ms`、10,000（1×）`P95 ≤ 33.33 ms`，以及 `(3600, 4)` 与 `(6000, 2)` 等工作量的 `P95 ≤ 33.33 ms` 与达成率 `≥ 97.5%` 判定。
  - `Assets/RtsDemo/Presentation/Spectator/BenchmarkScenario.cs` 第 8 行仅定义 `BenchmarkView { Sweep, Close, Full }` 三种机位枚举，尚无独立贴地近景特写机位或空中战机追踪机位枚举。
  - `scripts/benchmark-4v4.ps1`（`bench4v4` 入口）固定使用 `Builds/Windows/RTS_Demo.exe`（第 4 行，无正式候选包选择参数），固定执行 `-benchmark4v4`、`2560×1600` 与 `2560×1440` 两档分辨率、种子 `42`、目标单位 `3000`、`duration 60`，不支持 `--dry-run`，且会覆盖写入 `Builds/bench/1600/report.json` 与 `Builds/bench/1440/report.json`（第 6–12 行）。
  - `scripts/build-windows.ps1` 的 `-Film` 选项输出至 `Builds/Films/<RTS_SPEC_ID>/Windows`，`-Candidate` 输出至 `Builds/Candidates/<时间戳>-<提交前8位>/Windows`，两者严格互斥且都要求对应工作区干净（第 6–35 行）。
  - `scripts/film/record.ps1`（由 `run-windows-duel.ps1 -Film` 调用）硬编码 `-atlasDuel 73`，要求 `Output` 目录尚不存在；传入 `-IncludeTeamMatch` 时仅在剩余时间至少 `1530` 秒（25 分 30 秒）才启动 2v2 录制，否则跳过并提示（第 34–38、44 行）。
  - `scripts/ai_checks.py` 的 `allies` 入口调用 `AtlasAlliedReplayTests.CompareBothEntries`（第 19、162–163 行），固定支持 `scale=2`（`IsisCaldera`）、`scale=3`（`CrossfireCanal`）、`scale=4`（`SetonsIsthmus`），种子限 `17`、`73`、`42`、`20261218`，上限 `216000` 刻（第 20–22 行），输出至 `Builds/AI-checks/<运行目录>/` 并校验 12 列逐刻摘要 `ordinary.csv` 与 `batch.csv`（第 77–87 行）。

---

## 二、七类必要目视检查核对表（7 项）

七类目视检查各自独立计数，每类授权最多执行一次且无自动重试，工程上限均为 15 分钟。在 `scripts/spec_budget.py` 补齐通用阶段 2 场景截屏入口前，以下七项一律如实记为**未测**，不得借 `art` 入口或绕过脚本直接截屏。

| 标识与项目 | 当前状态 | 真实受管入口 | 主要限制与源码依据 | 现状缺口 | 最小配套动作 |
| --- | --- | --- | --- | --- | --- |
| `V-1` 代表单位视觉样板 | 未测 | 暂无可用受管入口 | `scripts/spec_budget.py` 第 160–162 行限制 `art` 仅接受既有 Atlas 建模目录，无法直接拍摄运行中场景的 T1 轻型坦克（111）、通用母厂（108）、T1 轻型驱逐舰（114）与实验级巨像（122）五档天光及八席辨色样板。 | 缺乏通用阶段 2 场景受控截屏入口与规格专属输出约束（`Builds/VisualChecks/`）。 | 新增受 `spec_budget.py` 监管的轻量场景截屏入口，固定相机机位、天光档位、席位色与只读校验，输出到 `Builds/VisualChecks/<规格标识>/`。 |
| `V-2` 五档天光与色调映射 | 未测 | 暂无可用受管入口 | `scripts/spec_budget.py` 无通用 `screenshot`/`visual` 入口；`scripts/film/record.ps1` 仅录制种子 73 对局流程，不提供固定五档天光与色调映射同机位静帧对照。 | 缺乏同机位切换清晨、正午、午后、黄昏、夜晚固定天光与色调映射对比的受管脚本。 | 复用 `V-1` 配套的通用场景截屏入口，增加天光档位与色调映射切换参数，确保可同机位输出对照图。 |
| `V-3` 遮光阴影与近中远描边 | 未测 | 暂无可用受管入口 | 同上，现有 `art`、`duel`、`bench4v4` 均无遮光高度图崖影、门洞阴影及 40 与 48 像素描边平滑切换的受控取景命令。 | 缺乏固定缩放像素阈值与遮光开关的受管取景入口。 | 复用通用阶段 2 截屏入口，支持指定镜头缩放距离与测试场景以输出近中远描边对照静帧。 |
| `V-4` 连续地形与双巨像登陆 | 未测 | 暂无可用受管入口 | `scripts/canal_validation.py` 为交火运河无头对照脚本，无实机画面取景能力；`bench4v4` 仅覆盖固定 4v4 场景与 `closeup`/`fullmap` 截图。 | 缺乏在交火运河连续地形布置并拍摄双巨像并排上陆及底盘贴地的受管截屏入口。 | 在通用阶段 2 截屏入口中接入交火运河固定场景布阵与低角度贴地观察机位。 |
| `V-5` 真实水深与动态海浪水体 | 未测 | 暂无可用受管入口 | 现有脚本无水深透明度、水下选中轮廓及迷雾水下零透视的专项受管截屏模式。 | 缺乏带水域、水下单位与迷雾遮挡对照的受管取景场景。 | 在通用阶段 2 截屏入口中增加水域深浅与迷雾开关对照拍摄项。 |
| `V-6` 战斗弹体、粒子、痕迹与毁灭沉船 | 未测 | 暂无可用受管入口 | `scripts/film/record.ps1` 虽可录屏，但仅针对完整 1v1/2v2 对局且无按镜头定格采集四类介质命中粒子、痕迹与沉船冻结的受管入口。 | 缺乏定格或短窗口抓取战斗特效与残骸状态的受管入口。 | 复用通用阶段 2 截屏入口，补充短窗口战斗特效触发与切换观察队伍校验流程。 |
| `V-7` 全息施工与授权生产预览 | 未测 | 暂无可用受管入口 | 现有脚本无同时校验通用母厂（108）产线预览、全息实体化与敌方视角零泄露的受管截屏入口。 | 缺乏在同一时刻切换己方与敌方视野对比在制订单预览的受管取景步骤。 | 复用通用阶段 2 截屏入口，支持固定视角下切换观察队伍并导出对照图。 |

---

## 三、任务清单专项验证核对表（21 项）

所有专项在真正执行前，涉及 `scripts/benchmark.py` 或 `scripts/ai_checks.py` 的必须先按最终选型执行 `--dry-run` 预览确认；涉及 `bench4v4`（`scripts/benchmark-4v4.ps1`）的严禁附带不存在的 `--dry-run` 参数。当前 21 项均未执行，状态统一记为**未测**。

| 标识与专项内容 | 当前状态 | 真实受管入口 | 主要限制与源码依据 | 现状缺口 | 最小配套动作 |
| --- | --- | --- | --- | --- | --- |
| `1-7b` 单款千辆合成合批压测 | 未测 | `benchmark` | `scripts/benchmark.py` 第 33、65–70、91–109 行仅内置 `3600`、`6000`、`10000` 档位合成场景（`Static`、`Combat`、`March` 等），无单款 1,000 辆 T1 轻型坦克（111）中景合批预设；`BenchmarkArguments.cs` 需通过 `-scenario`、`-targetUnits`、`-spawnUnits` 传递参数。 | 缺少单款千辆 T1 轻型坦克（111）合批压测的配置预设与主线程提交/批次数断言。 | 在 `scripts/benchmark.py` 与必要场景配置中补齐单款 1,000 辆 T1 轻型坦克（111）合批配置并支持 `--dry-run`。 |
| `1-9` 旧规则新视觉对照版复录 | 未测 | `build`（`-Film`）加 `duel`（`-Film -IncludeTeamMatch`） | `scripts/build-windows.ps1` 第 6–18 行输出至 `Builds/Films/<RTS_SPEC_ID>/Windows` 并要求源码目录干净；`scripts/film/record.ps1` 第 30、34–38、44 行硬编码种子 `73`，要求 `-Output` 尚不存在（如 `Builds/Films/<规格>/Capture`），剩余时间低于 `1530` 秒（25 分 30 秒）跳过 2v2。`scripts/film/film.py` 第 138–139 行读取 `finish.json` 与 `camera.csv` 做封装校验。 | 入口本身已齐备；但 `record.ps1` 不直接验证底层模拟摘要是否与改造前基线一致，也不自动对比历史影片 `camera.csv` 同镜头。 | 复录后另行配套只读无头摘要校验脚本及 `camera.csv` 对照步骤，明确区分 1v1 与 2v2 结果并避免写死原仓库绝对路径。 |
| `2-1c` 新地形双入口逐刻一致核验 | 未测 | `allies` | `scripts/ai_checks.py` 第 19–22、77–87、162–163 行调用 `AtlasAlliedReplayTests.CompareBothEntries`，支持 `2v2`（`IsisCaldera`）、`3v3`（`CrossfireCanal`）、`4v4`（`SetonsIsthmus`），逐刻比对 12 列摘要 `ordinary.csv` 与 `batch.csv`。`Assets/RtsDemo/Tests/EditMode/AtlasAlliedReplayTests.cs` 第 22–32 行读取 `RTS_ALLIES_*` 环境变量。 | 需核实连续地形改造后 `CompareBothEntries` 的开局摘要是否覆盖新高度场摘要；`probe` 入口不能替代双入口逐刻一致证据。 | 在任务 2-1a 合入时确认逐刻摘要包含新地形高度场关键信息，运行前先过 `ai_checks.py allies --dry-run`。 |
| `4-4a` 早期五节点内存分项采样 | 未测 | `benchmark`（配套缺失） | `scripts/benchmark.py` 与 `Benchmark4v4Controller.cs` 现有代码仅记录 `SystemInfo.systemMemorySize`（第 165 行），无“载入、首局、近景、结算、原配置重开”五节点内存分项自动采样逻辑。`BatchMatchRunner.cs` 第 144、149 行仅在批量模式记录 `MemorySample.Read()`。 | 缺少实机播放器五节点内存分项采样钩子与 `benchmark.py` 对应配置。 | 在实机性能控制器补齐五节点内存快照输出，并在 `scripts/benchmark.py` 新增对应配置及 `--dry-run` 预览。 |
| `5-2` 图形通道与整帧耗时采样 | 未测 | `benchmark`（部分缺失） | `ProjectSettings/ProjectSettings.asset` 第 170 行为 `enableFrameTimingStats: 0`，当前未启用帧耗时统计；`scripts/benchmark.py` 第 729–734 行仅在 `phase0-dual-ledger` 解析 `CpuFrame`/`GpuFrame` 摘要，`Benchmark4v4Controller.cs` 第 285 行仅在 `args.AtlasScale != 0` 时调用 `CaptureFrameTiming`。 | 既未默认打开 `enableFrameTimingStats`，也无 Render Graph 通道清单与无消费者拷贝裁剪的受管自动采集入口。 | 开启统计开关（或构建参数控制）并确认普通正式配置输出整帧 GPU 耗时；逐通道清单在无自动入口前明确记为未测或人工专项查看，禁填默认值。 |
| `5-3` 最终候选五节点内存复查 | 未测 | `benchmark`（复用 `4-4a` 配套） | 依赖 `4-4a` 补齐的五节点内存分项采样配置与同一最终正式候选包。 | 与 `4-4a` 相同，目前尚无可用五节点内存采样入口。 | 复用 `4-4a` 完成后的 `benchmark` 配置与同一最终正式候选包，运行前过 `--dry-run`。 |
| `5-4` 3,000 单位纯基础模拟定位 | 未测 | `benchmark`（配套缺失） | `scripts/benchmark.py` 的 `Batch` 场景调用 `RtsDemo.Editor.BatchMatchCli.Run`（第 464–465 行），但 `BatchMatchCli.cs` 第 69–70 行仅支持 `Ordinary` 与 `Scale4v4` 四席普通配置；`phase0-dual-ledger` 无头测试 `Phase0HeadlessProfilingTests.RunPhase0HeadlessProfile` 为 9,000 刻标准对局，未剥离战略 AI。 | 缺少剥离战略 AI、持续交火的 3,000 机动单位纯基础模拟无头采样配置。 | 新增剥离战略 AI 的 3,000 单位持续交火无头采样测试与 `scripts/benchmark.py` 配置入口，支持 `--dry-run`。 |
| `5-5` 新规 1v1 与 2v2 对照影片核验 | 未测 | `build`（`-Film`）加 `duel`（`-Film -IncludeTeamMatch`） | 同 `1-9`：`scripts/build-windows.ps1 -Film` 与 `scripts/film/record.ps1` 硬编码种子 `73`，要求工作区干净且 `-Output` 尚不存在，余量不足 `1530` 秒自动跳过 2v2。 | 入口已齐备，但与正式性能包须严格隔离，且缺自动对比历史 `opening.json`、`finish.json` 与同类事件的脚本。 | 独立以 `-Film` 构建并单独归档 `Builds/Films/<规格>/Capture/`，补充只读对照脚本汇总差异。 |
| `5-6a-1` 均衡画质普通 4v4 实战会战 | 未测 | `benchmark` | `scripts/benchmark.py` 第 60、96、102、150 行包含 `Normal4v4` 场景，但 `Normal4v4` 现有门槛为 `P95 > 33.3 ms`、预算 `< 95%`，且 `scripts/benchmark-4v4.ps1`（`bench4v4`）固定运行 `-targetUnits 3000` 不可代替真实普通 4v4 实战。`BenchmarkArguments.cs` 第 77–86 行允许 `-atlasScale 4`，但默认仅跑 30 秒且机位默认 `Close`。 | 缺少与阶段 2 门槛（`P95 ≤ 16.67 ms`、至少 3,000 机动单位普通 4v4 实战）匹配的 `benchmark` 配置与机位定义。 | 在 `scripts/benchmark.py` 补齐普通 4v4 实战配置及阶段 2 门槛校验，严禁用 `bench4v4` 替代。 |
| `5-6a-2` 贴地近景特写机位 | 未测 | `benchmark` | `Assets/RtsDemo/Presentation/Spectator/BenchmarkScenario.cs` 第 8 行仅定义 `BenchmarkView { Sweep, Close, Full }`；现有 `Close` 为通用近景，未明确对应阶段 2 贴地近景特写机位。 | 缺少独立贴地近景特写机位定义与 `benchmark.py` 对应配置。 | 在 `BenchmarkView` 或机位参数中增加贴地近景特写选项，并在 `scripts/benchmark.py` 绑定 `P95 ≤ 16.67 ms` 判定。 |
| `5-6a-3` 空中战机追踪机位 | 未测 | `benchmark` | `BenchmarkScenario.cs` 第 8 行仅支持 `Sweep`、`Close`、`Full`，无空中战机追踪机位枚举或逻辑。 | 缺少空中战机追踪机位实现与 `scripts/benchmark.py` 配置入口。 | 补充战机追踪机位参数与目标选择逻辑，接入 `scripts/benchmark.py` 并支持 `--dry-run`。 |
| `5-6a-4` 全图战略正交俯瞰机位 | 未测 | `benchmark` | `BenchmarkScenario.cs` 第 8 行已有 `Full` 枚举，`Benchmark4v4Controller.cs` 第 220 行在 `Full` 时切换至 `StrategicZoomMath.MinZoom` 正交全图；`scripts/benchmark.py` 第 139–140 行仅在旧全量矩阵的 `Mixed` 场景使用 `view=Full`，未在限时 `--profile` 中单独暴露 `P95 ≤ 8.33 ms` 核验项。 | 已有 `Full` 机位基础，缺少限时 `--profile` 中针对均衡画质全图俯瞰 `P95 ≤ 8.33 ms` 的独立配置。 | 在 `scripts/benchmark.py` 新增对应限时配置项（可与其他机位合并单次运行但不重复计次），先过 `--dry-run`。 |
| `5-6b-1` 标准合成 3,600 单位（1×） | 未测 | `benchmark` | `scripts/benchmark.py` 第 67–68、96、102、157–162 行已有 `Combat` 3,600 单位 1× 配置（`spawnUnits=4800`），且 `performance_misses` 已同时判定 `P95 > 8.33 ms` 与 `P99 > 16.67 ms`；但非双账本模式禁止传入 `--player`（第 968–969 行），默认固定使用 `Builds/Windows/RTS_Demo.exe`（第 18 行）。 | 判定门槛已齐备，缺的是非双账本 `--profile` 选用 `Builds/Candidates/` 正式候选包的能力。 | 为 `scripts/benchmark.py` 非双账本模式开放 `--player` 或正式候选包选择参数，运行前过 `--dry-run`。 |
| `5-6b-2` 标准合成 3,600 单位（4× 等工作量） | 未测 | `benchmark` | `scripts/benchmark.py` 第 103、163–166 行核心矩阵已包含 `direct("Combat", speed=4)`，且 `performance_misses` 已显式判定 `P95 > 33.33 ms` 与达成率 `< 97.5%`；但非双账本模式禁止传入 `--player`（第 968–969 行）。 | 判定门槛已齐备，缺的是非双账本 `--profile` 选用正式候选包的能力。 | 与 `5-6b-1` 共用补齐的正式候选包选择能力，运行前过 `--dry-run`。 |
| `5-6b-3` 大规模合成 6,000 单位（1×） | 未测 | `benchmark` | `scripts/benchmark.py` 第 67–68、157–160 行已支持 `Combat` 6,000 单位 1×（`spawnUnits=7200`、`P95 > 16.67 ms` 判定）；但 `regression`/`milestone`/`closeout` 限时配置均未直接列入 `Combat` 6,000 1×（第 96–109 行）。 | 限时 `--profile` 缺少直接覆盖 `Combat` 6,000 单位 1× 的配置，且非双账本模式无法经 `--player` 选择正式候选包。 | 在 `scripts/benchmark.py` 补充 `Combat` 6,000 单位 1× 限时配置并支持选用正式候选包，运行前过 `--dry-run`。 |
| `5-6b-4` 大规模合成 6,000 单位（2× 等工作量） | 未测 | `benchmark` | `scripts/benchmark.py` 第 98、163–166 行 `closeout` 矩阵已包含 `direct("Combat", 6000, speed=2)`，且 `performance_misses` 已显式判定 `P95 > 33.33 ms` 与达成率 `< 97.5%`；但非双账本模式禁止传入 `--player`（第 968–969 行）。 | 判定门槛已齐备，缺的是非双账本 `--profile` 选用正式候选包的能力。 | 与 `5-6b-1` 共用补齐的正式候选包选择能力，运行前过 `--dry-run`。 |
| `5-6b-5` 极限合成 10,000 单位（1×） | 未测 | `benchmark` | `scripts/benchmark.py` 第 67–68、98、157–160 行已包含 `Combat` 10,000 单位 1×（`spawnUnits=11500`、`P95 > 33.33 ms`）；但非双账本模式禁止传入 `--player`（第 968–969 行）。 | 用例与门槛已齐备，缺的是非双账本 `--profile` 选用正式候选包的能力。 | 补齐正式候选包选择能力后，使用同一最终正式候选包运行，运行前过 `benchmark.py --dry-run` 并留足 20 分钟上限。 |
| `5-6b-6` 可选 3,600 实战 60 帧冲刺 | 未测 | 无独立运行入口（仅离线复用核算） | 授权表规定本项上限为 `0 分钟`，严禁追加压测运行。 | 仅当已有合格实战性能报告覆盖 3,600 实战时方可核算，否则直接记未测。 | 离线读取既有 `Builds/Benchmarks/` 正式报告做核算，不申请额外运行额度。 |
| `5-6c-1` 双分辨率无遮挡布局截图核验 | 未测 | `bench4v4` | `scripts/benchmark-4v4.ps1` 第 4–12 行固定使用 `Builds/Windows/RTS_Demo.exe`（无正式候选包选择参数），运行 `2560×1600` 全屏与 `2560×1440` 无边框窗口，输出并**删除覆盖** `Builds/bench/<高度>/report.json`；脚本本身不支持 `--dry-run`。 | 无 `--dry-run` 预览，无正式候选包选择参数，且会覆盖历史 `Builds/bench/1600/`、`1440/`；同时仅适用于此固定双分辨率布局，不得代替 `5-6a-1` 普通 4v4 实战。 | 运行前先只读备份或核对既有 `Builds/bench/` 证据，必要时补齐正式候选包路径参数，直接通过 `spec_budget.py <标识> run bench4v4` 串行执行，不传 `--dry-run`。 |
| `5-6c-2` 同版本至少 1,800 刻确定性与双入口逐刻一致 | 未测 | `allies` | `scripts/ai_checks.py` 第 19–22、77–87 行支持 `AtlasAlliedReplayTests.CompareBothEntries`，`--ticks` 支持 `1`～`216000` 刻并校验 `ordinary.csv` 与 `batch.csv` 全列逐刻一致；支持 `--dry-run` 预览。 | 需与最终候选提交绑定运行并明确指定至少 `1800` 刻；`probe` 不得替代双入口证据。 | 在同一最终候选版本上先过 `ai_checks.py allies --dry-run`，再经 `spec_budget.py` 启动 `allies` 核验。 |
| `5-6c-3` 纯净单色盲评 | 未测 | 人工终审（无自动化替代入口） | 授权表明确规定不设自动化替代入口，禁止用自动化指标代替真实盲评；若需生成受控静帧仍须走前文受管目视入口。 | 缺乏通用阶段 2 场景受控静帧入口（与 `V-1` 共享）。 | 复用补齐后的受管目视入口导出单色剪影静帧，并由设计者与人工记录盲评结论，明确区分既有三阵营参考素材与阶段 2 阿特拉斯单阵营范围。 |

---

## 四、后续最小配套优先级建议

1. **优先补齐通用阶段 2 场景截屏入口**：一次性解开 `V-1` 至 `V-7` 以及 `5-6c-3` 单色静帧采集，避免绕过 `scripts/spec_budget.py`。
2. **补齐 `benchmark` 与 `bench4v4` 阶段 2 缺失配置及候选包选择**：按里程碑顺序依次补齐 `1-7b`（单款千辆合批）、`4-4a`/`5-3`（五节点内存分项采样）、`5-2`（开启 `enableFrameTimingStats` 与通道清单说明）、`5-4`（剥离战略 AI 的 3,000 单位无头采样）、`5-6a` 系列独立机位（贴地近景、空中追踪、全图俯瞰限时配置与普通 4v4 实战门槛）、`5-6b-3`（`Combat` 6,000 单位 1× 限时配置），以及非双账本 `benchmark --player` 与 `bench4v4` 选用 `Builds/Candidates/` 正式候选包的能力（`benchmark.py` 第 157–167 行已含 3,600 `P99` 与 `(3600, 4)`/`(6000, 2)` 等工作量达成率及 `P95` 判定，无需重复新建）。
3. **复用现有已齐备入口并补轻量只读核对**：`1-9`、`5-5` 复用 `build -Film` 与 `duel -Film -IncludeTeamMatch`，补齐无头模拟摘要与 `camera.csv`、`opening.json`、`finish.json` 只读对比；`2-1c`、`5-6c-2` 复用 `allies`；`5-6c-1` 复用 `bench4v4`（注意无 `--dry-run` 与输出保护）。

## 五、准备完成后的入口变更

任务 5-6b-3（6,000 单位一倍速合成交火）的限时配置已补齐。专用配置只选择种子 42 的一个 60 秒窗口，目标 6,000 单位，初始生成 7,200 单位。沿用原有 P95 不超过 16.67 毫秒的判定。入口禁止重复运行参数、旧归档和复用已存在的输出目录。仅预览时使用以下命令。

```powershell
python -B -X utf8 scripts/benchmark.py --profile phase2-combat-6000 --budget-minutes 5 --out Builds/Benchmarks/local-phase2-5-6b-3 --dry-run
```

预览估计串行约 80 秒，含启动与收尾，5 分钟仅为这次预览的预算。当前未提供正式候选包，尚未实测。正式执行前仍须核对同一候选包、任务依赖、授权余量与脚本截止时间，重新预览实际参数并通过计时脚本启动。

### 正式候选包整帧计时与图形通道核对清单（任务 5-2 配套）

本节记录构建选项和静态配置。没有启动构建、抓帧或性能采样。任务 5-2（图形通道与整帧耗时）仍未测。

正式候选包首次受管构建时可选用 `build -Candidate -FrameTiming`。该开关只在构建期间请求开启 `PlayerSettings.enableFrameTimingStats`，正常返回或抛出异常时恢复原值。它与开发包、峡湾对照包及影片包互斥。默认构建不切换设置。若进程被强制停止，须先核对工作区和原设置，保留异常现场。

- 候选清单 `build.json` 中的 `frameTimingRequested` 仅记录请求。核对来源提交、构建标识、文件哈希及实测报告中的构建标识后，才能与其他专项共用证据。
- 开启诊断后，报告忽略前八帧的延迟样本并按时间戳去重。仅在 `GpuTimingStatus` 为 `Available` 且 `GpuFrame.Count` 为正时引用整帧图形耗时。纯计时模式不采集，不能从帧间隔反推图形耗时。
- 下表以提交 `8474ac3` 为核对起点。Windows 默认选用 [PC 画质](../ProjectSettings/QualitySettings.asset)，对应 [PC 渲染管线](../Assets/Settings/PC_RPAsset.asset) 与 [PC 渲染器](../Assets/Settings/PC_Renderer.asset)。配置只说明可能产生哪些工作，不能证明某帧执行了哪些通道。

| 核对对象 | 当前配置或代码依据 | 正式候选包需记录的证据 | 本次状态 |
| --- | --- | --- | --- |
| 主光与附加光阴影 | 管线允许两类阴影 | 实际投影光源、阴影贴图写入与采样方 | 未测 |
| 不透明物体与深度 | 渲染器模式值为 2，管线请求深度纹理 | 实际不透明绘制、深度预处理或深度拷贝、读取深度的通道 | 未测 |
| 屏幕空间环境光遮蔽 | 渲染器启用了 ScreenSpaceAmbientOcclusion | 深度或法线输入、遮蔽生成与合成 | 未测 |
| 场景颜色拷贝与透明物体 | 管线请求不透明颜色纹理 | 颜色来源、透明绘制中的实际采样方、无读取方时是否被裁剪 | 未测 |
| 后处理与最终输出 | 管线支持 HDR，当前场景生成脚本关闭相机 HDR | 相机实际设置、色调映射、中间目标与最终拷贝 | 未测 |

正式核验须按候选版本和机位记下 Render Graph Viewer 中的实际通道名称、读写资源、保留或裁剪结论及证据路径。逐通道耗时另引受管采集的图形分析证据。目前两类采集均缺受管入口，保留未测，不以整帧数据代替。

### 任务 1-9 的镜头与模拟摘要离线核对

[比较工具](../scripts/film/compare.py)只读现有证据，不采集对局，不启动播放器。它从 Git 共用目录的上级定位原仓库旧影片。输入为复录的 Capture 目录、复录提交全号和独立无头摘要根目录。调用形式为 `python -B -X utf8 scripts/film/compare.py <Capture目录> --commit <复录提交全号> --evidence <摘要根目录>`。只在对应规格时限内核对已有材料，缺证据时禁止自行重演。

分别按 `<摘要根目录>/<提交全号>/1v1/` 和 `2v2/` 查找原版与候选版的 `ordinary.csv` 及 `source.json`。CSV 沿用 TickDigest.CsvHeader，从第零刻到结算刻逐行记录 CaptureBattle。来源记录须据实提供 revision、map、seed、seats、kind 和 tick，分别表示提交全号、地图、种子、每队席数、摘要类型和结算刻。须另核对实际采集记录，不能仅凭自填来源确认真实性。

两场分别列出开局与结算、逐帧镜头和逐刻摘要结果。任一缺失或不一致均返回非零。工具不验证视频编码和视觉质量，也不代替正式验收。历史录像本身没有逐刻摘要。准备此工具时只核对了原版两场元数据和临时离线样例，未实测候选版。

本工具不依赖观战快照代码，因此只调整了比较工具自身的前置。任务 1-9（旧规则新视觉对照版归档）仍须满足原有全部前置。

### 五节点内存观察入口（任务 4-4a 与任务 5-3 配套）

实现入口独立于单位显隐。实际采样仍须取得对应正式候选包，分别核对授权、构建标识、剩余时限与可行性。下例使用预览路径，不代表候选已生成。

```powershell
python -B -X utf8 scripts/benchmark.py --profile phase2-memory --player Builds/Candidates/preview/Windows/RTS_Demo.exe --out Builds/Benchmarks/local-phase2-4-4a --budget-minutes 24 --dry-run
```

- 工程选择为种子 42、阿特拉斯 4v4、近景，固定步加速至自然结算，只重开到初始化。24 分钟为预览上限，包含候选清单校验和收尾。实际执行前须改为同一候选包及独立输出目录并重新预览。没有可行估时或余量不足时不启动。
- 只有内存模式延后场景自动开局。节点依次为场景载入后、首局初始化、近景双向交火期间观测到的最高机动单位数所在帧、自然结算和原配置重开初始化。近景负载是否充分须另核对，缺少交火或结算时不作完整样本。无截图，无额外一局。
- `run.json` 记录命令和版本，`report.json` 保留原始字节数，`memory.md` 列出各节点及重开差值。Unity 已分配、预留、托管堆和进程工作集可能相互包含，不累加。图形驱动分配仅为估计，真实显存驻留量未测。汇总不自动判断泄漏或资源归属，两项主要内存来源仍须正式采样证据支持。

### 受管场景静帧入口与目视检查 V-2

新增 `phase2-visual` 专项入口，目前仅接受 `local-phase2-v-2`，最多 15 分钟，只在原表定稿后运行一次。入口核查父分支、任务 1-4a 至 1-4c 和取景工具的验收状态、计时关闭标记、工作区与编辑器锁。固定输出 `Builds/VisualChecks/local-phase2-v-2/`，已有目录即拒绝，不接受其他命令或附加参数。其他目视检查尚未接入，不得复用本次额度。

取景使用已保存的观战相机、主光与 Volume，在独立批处理场景中建立固定海岸试样，不保存场景。左侧为通用母厂（108），右侧为两排 T1 轻型坦克（111），分别对应两队各四席，三角形为告警色参照，右下车辆展示开火瞬间。五档 AgX、正午 ACES 与 Neutral、正午旧照明和月夜静止对照共九帧。三角形只用于对照调色，不能证明完整 HUD 布局合格。运行成功只证明文件已生成，仍需在同一专项时限内目视判断。
