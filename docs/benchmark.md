# Windows benchmark report v2

## Benchmark budget check

**先遵守[全项目时限](agents/spec-budget.md)。** 普通规格不跑性能测试。只有设计者本次明确指定的性能专项才安排一次限时运行，不自动补测。旧文中的独立包参数只供识别历史样本，不得直接运行程序。构建、导入、测试和整理结果共用父规格预算。

1. 写清要回答的性能问题，选择足够回答它的最小 [V2 配置](#v2-default-workflow)。笼统的“完整验证”不包含性能测试。
2. **Preview the exact selection.** Keep the intended profile, filters, archive, output path and budget in the preview. For a report update, use `--report-only`. For a plan review, stop after `--dry-run`.

   ```powershell
   python -B scripts/benchmark.py --profile regression --budget-minutes 10 --dry-run
   python -B scripts/benchmark.py --profile targeted --filter '^Lattice-' --budget-minutes 5 --dry-run
   ```

3. 给出可复用的结果、待测场景、预计串行耗时和截止时间。包含启动、构建和收尾时间。无法容纳时不启动，保留未测项。
4. 只有已登记 `benchmark` 专项并定稿后，才能用 `python -B scripts/spec_budget.py $spec run benchmark` 加预览过的参数执行，去掉 `--dry-run`。到时停止，不重新计时。缺项和无法判定的结果保留原状态。

For the cost of skipping this check, see the [Spec A retrospective](performance-evidence.md#spec-a-retro).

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
