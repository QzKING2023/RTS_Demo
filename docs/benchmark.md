# 性能专项与 Windows 性能报告 v2

## Benchmark budget check

**先遵守[全项目时限](agents/spec-budget.md)。** 普通规格不跑性能测试。只有设计者本次明确指定的性能专项才安排一次限时运行，不自动补测。旧文中的独立包参数只供识别历史样本，不得直接运行程序。构建、导入、测试和整理结果共用父规格预算。

1. 写清要回答的性能问题，选择足够回答它的最小 [Windows V2 配置](#v2-default-workflow)、[交火运河编辑器专项](#交火运河-3v3-的编辑器专项)或[阿特拉斯仿真对照](#阿特拉斯仿真对照)。笼统的“完整验证”不包含性能测试。
2. **Preview the exact selection.** Keep the intended profile, filters, archive, output path and budget in the preview. For a report update, use `--report-only`. For a plan review, stop after `--dry-run`.

   ```powershell
   python -B scripts/benchmark.py --profile regression --budget-minutes 10 --dry-run
   python -B scripts/benchmark.py --profile targeted --filter '^Lattice-' --budget-minutes 5 --dry-run
   ```

3. 给出可复用的结果、待测场景、预计串行耗时和截止时间。包含启动、构建和收尾时间。无法容纳时不启动，保留未测项。
4. Windows 报告只有已登记 `benchmark` 专项并定稿后，才能用 `python -B scripts/spec_budget.py $spec run benchmark` 加预览过的参数执行，去掉 `--dry-run`。编辑器专项按各自入口执行。到时停止，不重新计时。缺项和无法判定的结果保留原状态。

For the cost of skipping this check, see the [Spec A retrospective](performance-evidence.md#spec-a-retro).

## 阿特拉斯仿真对照

归因阶段比较同一版本下仿真和证据采集各占多少时间。优化阶段只复核已定位的热点，并与归因阶段的原件逐段核对。两阶段分别预览，每次只选当前阶段。以下命令只读，不开表、不占验证位、不建输出目录，也不启动 Unity。

```powershell
python -B scripts/spec_budget.py local-phase3-sim-perf-baseline perf --dry-run
python -B scripts/spec_budget.py local-phase3-sim-perf-optimized perf --dry-run
```

归因阶段验收成功后才能预览优化阶段。即使还没有优化清单，当前 HEAD 也必须是归因提交的后续版本。清单尚未签发时，预览显示当前完整 HEAD、固定路径、筛选条件和 45 分钟上限，工单标识、授权摘要与绝对截止为空。已有父表却缺少清单时拒绝预览。

清单签发后，预览列出实际工单标识、授权摘要、受测版本、分钟数和最迟结束时间（Unix 秒）。授权尚未开始，或剩余时间不足以完成验证、清理和交接时，预览会说明原因并停止。预览不授予执行权。实跑须按[性能对照工单](agents/spec-budget.md#阿特拉斯仿真性能对照)另行登记和定稿。

每阶段只在一个 EditMode 进程内运行一次 `RtsDemo.Tests.AtlasSimPerfTests.Compare()`。固定伊西斯火山口湾 2v2、种子 17、原位、全席阿特拉斯标准基准和 Encounters 开局，沿用正式系统顺序及 `DoctrineOutcomeSystem`。按 full、light、minimal、probe 顺序各从第 0 刻推进至第 18000 刻，每 1800 刻核对 11 类 TickDigest 和关键事件，首次差异即停。前三档只计时，probe 在 minimal 上增加模块探针。冷启动和垃圾回收单列，嵌套计时不能相加。到观察上限不计作自然完赛。

四档合计每阶段最多 45 分钟，含启动和退出。仿真保护截止比本次硬截止提前 45 秒。排队、清理和交接也占父规格时间。时间不足不启动，任一阶段失败、超时或中断后不重试。保留失败、未决和未测的区别。

## 阿特拉斯决策归因与条件终局

方案 C 复用 `3dc8265` 的仿真性能优化原件。要回答两个问题。伊西斯火山口湾 2v2 在第 14400 至 16200 刻，乙队第二席（内部索引 5）的 Apply 时间花在哪里？局部优化后，完整仿真循环和 Apply 是否都更快，且每段行为仍然一致？

三个阶段分别在实际受测提交上预览。只执行当前阶段对应的一行。预览只读，不登记运行，不启动 Unity。清单签发后再次核对清单摘要、用例、参考提交、输出目录、时长和最迟结束时间。缺少已通过的上阶段原件就停止。

```powershell
python -B -X utf8 scripts/spec_budget.py local-phase3-decision-baseline perf --dry-run
python -B -X utf8 scripts/spec_budget.py local-phase3-decision-optimized perf --dry-run
python -B -X utf8 scripts/spec_budget.py local-phase3-decision-finish perf --dry-run
```

三个阶段都只运行 EditMode 的 `RtsDemo.Tests.AtlasDecisionTests.Compare()`，固定种子 17、原位、全席阿特拉斯 Standard、Encounters 开局。归因与优化各一次，每次含启退最多 45 分钟。先跑完整证据档 full，再跑探针档 probe，各自从第 0 刻推进到第 18000 刻。每 1800 刻核对状态摘要、交火散列和关键事件，首次出现差异立即停止。分项统计区分规则专属和模型共享开销，嵌套耗时不可相加。

优化阶段的 `full.stepLoopMs` 和 `probe.segments` 各段 `inclusiveModules` 中 Apply 的 `ms` 总和，必须分别小于本轮归因结果。两项都下降且行为核对通过后，才可在原优化提交上做一次自然终局核验。只采集完整证据，前 18000 刻逐段对照优化版 full。最多 90000 刻或 60 分钟含启退，先到即停。三个阶段串行最多 150 分钟，各自预留 45 秒写末帧和退出，不能调剂、重试或续跑。截断记未决，其他七局未测。详见[工单与原件要求](agents/spec-budget.md#方案-c-决策专项)。

## 交火运河 3v3 的编辑器专项

`canal-validation` 用来回答[大型对局验证性能优化](atlas-specs/validation-performance.md)的问题。它不需要 Windows 构建，也不计入原图自然终局验收。普通多人复盘继续从原有开局出发，只有这个专项会在第零刻部署额外部队。

用全新的目录预览。本次选定种子 73、六席普通 Atlas AI、交火运河原图、初始 2,250 名机动单位。预览会列出提交、地图文件版本、编辑器版本、工作区改动和预算。旧局、其他配置的报告和目录里的残留文件一律不能复用。

```powershell
$selection = @('--profile', 'canal-validation', '--seed', '73', '--out', 'Builds/matrix/canal-validation/atlas-123', '--budget-minutes', '15')
python -B -X utf8 scripts/benchmark.py @selection --dry-run
```

只在本次专项已获授权、父规格登记了 `benchmark`、预览通过且已经定稿时执行一次 `python -B -X utf8 scripts/spec_budget.py $spec run benchmark @selection`。按每刻 89 毫秒粗估 6,000 刻需要 534 秒，另留 300 秒给启动、布置、收尾和离线核对。若不足 834 秒，专项不启动。已占用的工程、改动过的地图和未提交的受测代码也会阻止启动。

- **采样。** 同一编辑器先跑参考实现，再跑优化实现。各自独立进行一次关闭战报的 600 刻对照，再从第零刻分别用普通观战、固定批量两条入口推进 1,200 刻。关闭战报时仍读出完整基础状态和模拟产生的命令，供排查观察器是否影响模拟。所有场次都从头开始。
- **判读。** 先查 `run.json` 的状态和 `result.load`。计量段为第 601 至 1,200 刻，要求机动单位平均存活至少 2,000 名，每队至少 50 名不同的机动作战单位开火，任意连续 150 刻双方都有开火和实际扣血。指挥官计入存活总数，射手数排除指挥官和建筑。护盾拦截单列。交火不足时保留原始耗时并标为 `insufficient-load`。
- **一致性。** 核对 11 类逐刻状态、逐席账目和两条入口的完整战报。战报只跳过 `watch.csv` 的实际耗时列。出现差异时查 `firstDifference.json` 和对应的两份命令表，范围为最早分歧前后各 90 刻，起止点以实际记录为限。中止或缺少记录时不作性能结论。
- **耗时。** `result.savedPercent` 比较两条入口计量段的合计时间。模拟、战报、摘要核对、负载取样和集中刷新分别计时。文件流耗时 `FileMs` 已包含在各段内，模拟系统的 `Stages` 也可能相互包含，都不能再加到总数上。`result.totalSavedPercent` 另比两种实现各自全部场次，包括记录开关对照、预热和收尾。进程启动、退出、离线核对和整次专项耗时见 `run.json`，各入口明细见 `records/report.json`。

## Standalone player reference

下列命令分别需要登记 `build` 和 `bench4v4`，只按明确要求选择，不能与 V2 专项叠加。

```powershell
python -B scripts/spec_budget.py $spec run build
python -B scripts/spec_budget.py $spec run bench4v4
```

诊断构建使用 `run build -Development`，在 `Builds/Diagnostics` 记录版本。不同测量用途的记录分开保存，诊断构建不作正式性能结论。`bench4v4` 会替换 `Builds/bench/{1600,1440}` 内的输出，应先保护已有证据。

The build script records HEAD in the player data directory. If unavailable, Revision is Unknown. The optional `-revision` argument overrides it for externally stamped builds. Identify artifacts with BuildGuid and RunId.

## Boundaries and units

Since C0-01, the default `Normal4v4` uses the ordinary spectator and batch economy (`LoadSource=OrdinaryOpening`). The original accelerated opening requires `-scenario Scale4v4` (`LoadSource=ScaleOpening`). Both retain the load, combat, timing and capture checks below. Only OrdinaryOpening counts toward the normal release gate. A run that never reaches the required population remains incomplete. Reports through `c07917d` with `Scenario=Normal4v4` and `LoadSource=Opening` document the previous accelerated rules. Keep their original revision and purpose. See the [scenario mapping](determinism.md).

Normal4v4 uses Twin Straits, all eight seats and three factions. TargetUnits is a minimum, never a spawn request. LoadReachedTick requires projectiles and damage from both teams in the last second. WarmupSeconds is 10 real seconds at 1×. The Stopwatch window includes completed ticks in (WindowStartTick, WindowEndTick] and whole rendered frame intervals through RequestedSeconds. The camera sweeps from close to strategic zoom during the first 80%. After timing ends the player revisits both views for PNG and layout checks, then advances to victory for the final capture. TimeoutSeconds bounds seeking and settlement separately.

Each sampled tick contributes to mobile min/mean/max and separate structure, wreckage and in-flight projectile peaks. Combat requires eight seats, all factions, shots and damage by each team within each trailing five seconds. Frames uses nearest rank milliseconds and percent at or below 33.3 ms. AvgSimEcsMs and P95SimEcsMs are HUD per-frame values. Width and height use pixels, SystemMemorySize uses MB, times use the indicated suffix. Full baseline acceptance requires both sizes at 2560 wide, seed 42, at least 60 seconds, at least 3000 mobile units, P95 ≤33.3 ms, ≥95% within budget, absolute drift ≤1.5 seconds and passing visual audits. Smoke runs only assess their requested window.

## Consumer contract

Report schema 2 requires both `Scenario` and `LoadSource`. Match `Normal4v4` with `OrdinaryOpening`, `Scale4v4` with `ScaleOpening`, `Growth` with `ParameterizedOpening`, and direct deployments with `Direct`. The serial matrix carries the source separately as `loadSource` in `results.json`, keeping the hardware and allocation-counter fields in their original positions.

Schema 1 `Normal4v4` reports with `Opening` are readable in report-only mode as `Historical`. They retain the original measurements and cannot satisfy ordinary acceptance. A missing or mismatched opening source makes old medians incomparable and cannot trigger a regression repeat. The source for older direct and Growth medians can still be inferred from those unchanged scenarios. The Editor batch ledger has its own [version boundary](determinism.md).

Check SchemaVersion, RunId, Level, Mode, configuration, process exit, Status, Valid, Passed and FailureReasons together. Only codes 0 and 1 have valid performance samples. Missing JSON is a failure. On output failure consult the player log. A malformed invocation without a usable report path can only return a process status.

| Exit | Status |
| --- | --- |
| 0 | Passed, Observed (no tier goal) or Unavailable (allocation counter) |
| 1 | MissedTarget |
| 2 | InvalidArguments |
| 3 | LoadNotReached |
| 4 | InsufficientWindow |
| 5 | Timeout |
| 6 | OutputFailed |
| 7 | RuntimeError (includes failed visual or match audits) |
| 8 | InvalidLoad |

Add fields or serializable groups on partial BenchmarkReportData. Consumers should tolerate additional fields. Change SchemaVersion for incompatible meanings or removals. Document units and list missing metrics and reasons in UnavailableMetrics. Treat uncollected values as unavailable, including default values in partial error reports.

## Stage diagnostics

Presentation includes the fixed-step sampling of visible unit motion and the frame update of the models. Sampling overlaps the fixed step. Do not add its time to the Tick duration.

读取同一场景下带与不带 `-diagnostics` 的已有报告，比较负载相当时每帧与每个模拟刻的均值及第 95 百分位。列出绝对差和相对变化。逐项记录本身可能改变并行任务的调度开销。

Join each `Stages[].Samples` entry to `TickSamples` by Tick for simulation or to `FrameSamples` by Frame for presentation. A frame can contain zero or several Ticks. `Timing` covers all samples in the window, including intervals with no activity. The largest `Ms` in each series locates its peak. Read `StageAccounting` for nesting and `UnavailableMetrics` for measurement gaps. JobComplete measures elapsed time inside Complete including any work done on the caller. JobOnWorkers sums Execute wall time across workers, which may exceed the elapsed Tick. Presentation covers main-thread visual updates and HUD callbacks, excluding rendering on the GPU.

## Equal work (#23)

对照不同倍速时使用相同场景和工作量。只读取本次指定的样本，缺少的倍速不自动补测。

Omit both `-speed` and `-duration` for the original 1× 60-second wall window. The two options are mutually exclusive. `WindowMode` is WallClock or EqualWork, independent of `Mode` (Timing or Diagnostics).

For equal work, match the first qualifying Tick, warm up 300 Ticks at 1×, then run exactly 1,800 steps at the selected speed. Compare only runs with matching load, seed, scene, view and WindowStartTick. The interval excludes WindowStartTick and includes WindowEndTick. RequestedSeconds gives the ideal wall time of 60, 30 or 15 seconds. WallElapsedSeconds includes the last rendered frame. TargetAttainmentPercent is 100 × SimulationSpeed / TargetSpeed. Normal4v4 retains its legacy budget and drift checks for wall-clock windows only. Equal-work windows use the same tier goals across scenarios. At 1×, synthetic workloads allow P95 up to 8.33, 16.67 and 33.33 ms at 3,600, 6,000 and 10,000 units respectively. The 3,600 tier also requires P99 at most 16.67 ms. At 3,600 units at 4× and 6,000 at 2×, speed attainment must reach 97.5% and P95 must stay at or below 33.33 ms. Other synthetic speed cohorts are observational.

## Developer panel (#25)

Press **F3** during unrestricted spectator playback to start or stop capture. Switching to a team, starting a batch or launching another match clears the panel. Return to all-team vision and press F3 again to sample a fresh interval. The panel ignores pointer input. Tab and playback controls remain available.

同一负载下的 Windows 报告应使用相同场景、分辨率、种子、速度和时长。普通计时、仅带 `-diagnostics` 的采集和带 `-diagnostics -panel` 的采集显示分别统计。后两者用于判断面板开销，保留 `PanelEnabled` 的区别。性能模式中 F3 不生效。

The panel refreshes once per real second. Speed is achieved / requested over the displayed interval (interactive) or elapsed window (benchmark). Other timings show the latest individual frame and fixed step. JobComplete includes helping and waiting. Rows overlap. GC is allocated bytes on the main thread. Flow counts are cumulative since capture started. Missing counters and intervals without steps show N/A.

对照性能截图、`FinalPanelText` 与末次采样，核对帧、模拟刻、阶段耗时和资源统计是否一致。实时观战仍按当时场面更新。涉及界面切换、视角、重开或分辨率时，仅按本次范围选取 `SpectatorHudPlayModeTests` 的相关用例。

## Serial matrix and version comparison (#26)

### V2 default workflow

使用 Python 3.10 以上版本和标明提交的 Windows 正式构建。优先复用匹配的构建，同一时间只运行一个程序。
The default is regression. Preview first. A preview launches no player or editor.

```powershell
python -B scripts/benchmark.py --dry-run
python -B scripts/benchmark.py --profile smoke --dry-run
python -B scripts/benchmark.py --profile regression --budget-minutes 10 --dry-run
python -B scripts/benchmark.py --profile milestone --checks checks.json --dry-run
python -B scripts/benchmark.py --profile targeted --filter '^(Lattice|Ramp)-' --dry-run
```

| Profile | Time allowed | Coverage |
|---|---:|---|
| smoke | 3 min | Normal 5 s, Combat 3,600 for 10 s, Static 3,600 with panel for 5 s |
| regression | 12 min | P1–P6 |
| milestone | 30 min | P1–P15 including original dual-resolution acceptance |
| targeted | 15 min | Select one to four milestone groups with a regular expression |
| closeout | 10 min, maximum 15 | One-time #17 supplement in order P12, P13, P8, P9, P14 |

Use seed 42 and 2560×1600 unless stated. Timed synthetic windows last 30 s
after 10 s warmup. Never pool different windows. Equal work always means
1,800 consecutive ticks. Live populations are minimums. Combat starts with
reserves. The challenge target remains separate from original acceptance.

| ID | Workload | Measurement |
|---|---|---|
| P1 | Normal 4v4 ≥3,000 | 60 s wall |
| P2 | Combat 3,600 | 30 s |
| P3 | March 6,000 | 30 s |
| P4 | Combat 3,600 | 4× equal work |
| P5 | Lattice 3,600 | 30 s |
| P6 | Static 10,000 | 30 s |
| P7 | Normal 4v4 ≥3,000 at 2560×1440 | 60 s wall |
| P8 | Ramp 6,000 | 30 s |
| P9 | Dense 6,000 | 30 s |
| P10 | Mixed 6,000 | 30 s |
| P11 | Wreckage 6,000 | 30 s |
| P12 | Combat 6,000 | 2× equal work |
| P13 | Combat 10,000 | 30 s |
| P14 | Lattice 3,600 diagnostic | 30 s |
| P15 | Batch | Three consecutive 1v1 games |

Runtime estimates include startup and warmup. The runner saves after each
launch, defers work unlikely to fit, and enforces the remaining time as the
process timeout. An interrupted run is missing evidence. Build and NUnit
time are separate. The cache under Builds/matrix/v2 is shared by profiles
within the same player build. Use an empty --out directory for an independent
run. Use --archive Builds/matrix/full to reuse complete matching previous
triplets. A closeout combined with that archive requires --report-only.
Review raw samples by following links in summary.md.

默认每组只取一个样本。接近阈值或与基线存在差异不再自动触发两次复查。仅在设计者明确要求复查指定组时预先计入 `--repeat` 的全部成本。三次测量不全不能判定通过。短时结果只代表实际窗口。

### Legacy research matrix

旧版位置参数 `smoke` 和 `full` 仅保留 `--list`、`--dry-run` 与 `--report-only`，不再自动构建或执行。下文介绍旧报告的含义。

Each launch retains the command and exit in `<case>/<repeat>/run.json`,
`report.json`, log and available screenshots. Open `summary.md` for raw links and
ladder outcomes, `comparison.csv` for per-metric medians, hardware, versions and
diagnostic cost relative to timing (vsTimingPct). A blank delta has no comparison.
For a new version use a new `--out` and pass `--baseline <old-folder>/results.json`.
Percent changes are signed current minus previous. Absolute denotes a zero base.
Population, projectile counts, wall clock window length and drift give context.

Full has 315 groups × three launches. Case keys identify scenario, seed, height
(width 2560), minimum population, wall seconds or equal-work speed (1,800 ticks),
camera and mode. Static and Combat cover all speeds. Combat starts above target
to allow casualties. Mixed adds fixed views alongside the default continuous sweep.
Batch uses the Editor batch CLI for three successive 1v1 games per launch
(incrementing seed, Atlas vs Lattice, Twin Straits). Rendering does not apply.
A repeat with a run record is retained even on failure. Archive an interrupted
folder before retrying if it contains raw output without an exit record.
Partial selection still reports all missing groups and exits 1. Full requires
a JSON check result such as `{"functional":true,"determinism":true,"revision":"<full tested SHA>"}` supplied
after reviewing regression and same-build hash tests. The revision must match every sample.
Keep one player BuildGuid per matrix, including resumed and report-only runs.
Editor batch groups share a separate editor identity. An unavailable allocation
counter leaves the allocation target unverified. The report preserves
PerformanceStatus and stage timings. An unavailable counter alone does
not block acceptance. See UnavailableMetrics for the reason. Missing checks,
regressions, invalid samples, incomparable evidence, legacy failures or a
performance regression above 10% block acceptance. Review any explicitly
accepted tradeoff separately. Missed new targets remain visible without
invalidating measurement. Observed means no tier goal applies.
MaxTickAllocation uses diagnostic main-thread bytes or allocation event
counts as identified in the environment column. No inference about worker
allocations is possible.
