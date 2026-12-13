# Windows benchmark report v2

## Benchmark budget check

Start here when writing a spec, reviewing a test plan, running a benchmark or resuming an interrupted run. Run one benchmark at a time on the reference machine.

1. **Name the decision.** Choose the smallest [V2 profile](#v2-default-workflow) that answers it. Use regression for a routine change, targeted for a specific bottleneck and milestone for release acceptance. Treat a request for “complete verification” as milestone coverage. Reserve the [legacy research matrix](#legacy-research-matrix) for an explicit request for exhaustive coverage with a time budget.
2. **Preview the exact selection.** Keep the intended profile, filters, archive, output path and budget in the preview. For a report update, use `--report-only`. For a plan review, stop after `--dry-run`.

   ```powershell
   python -B scripts/benchmark.py --profile regression --budget-minutes 10 --dry-run
   python -B scripts/benchmark.py --profile targeted --filter '^Lattice-' --budget-minutes 5 --dry-run
   ```

3. **Report cost before launch.** State reused evidence, pending launches, estimated serial time, possible repeats and the hard stop. Count build and NUnit time separately. If the plan exceeds the agreed budget, narrow it to the highest-priority cases or present a revised plan for approval. Preserve required loads and windows. A run count limit alone cannot enforce elapsed time.
4. **Keep one budget across retries.** Remove only `--dry-run` to execute the selected V2 command. Each invocation starts a fresh timer. On restart, subtract time already spent, preview with the remaining minutes and reuse matching evidence. When time runs out, retain partial reports and list missing or inconclusive cases. Never restart just to clear a missing-case count.

For the cost of skipping this check, see the [Spec A retrospective](performance-evidence.md#spec-a-retro).

## Standalone player reference

The direct commands below bypass the V2 time budget. Use them for an isolated player or build check after accounting for its cost.

Run from a clean checkout in PowerShell, on AC with the discrete GPU. Run only one player at a time.

```powershell
./scripts/build-windows.ps1
./scripts/benchmark-4v4.ps1
```

For a separate GC counter probe, run `./scripts/build-windows.ps1 -Development`.
This passes `-developmentBuild` to WindowsStandaloneBuilder and stamps the
revision in `Builds/Diagnostics`. Use that executable with `-diagnostics`
and separate evidence paths. Keep Development samples out of formal timing
and baseline comparisons. Verify the active byte or event counter in Resources.

The launcher replaces evidence in `Builds/bench/{1600,1440}`. Preserve each directory before repeating. For a single run, choose unique paths for both outputs.

```powershell
& ./Builds/Windows/RTS_Demo.exe -screen-fullscreen 1 -screen-width 2560 -screen-height 1600 -benchmark4v4 -width 2560 -height 1600 -seed 42 -duration 60 -targetUnits 3000 -timeoutSeconds 600 -report Builds/run1/report.json -screenshotDir Builds/run1 | Out-Null
$LASTEXITCODE
```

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

Repeat the same player invocation serially with the standalone switch `-diagnostics` and fresh output paths. Keep both reports. Compare frame and Tick means and P95 with the switch off and on at comparable actual load. Report the absolute delta in ms and 100 × (on − off) / off when the denominator is positive. Per-item worker probes can substantially change scheduling costs.

Join each `Stages[].Samples` entry to `TickSamples` by Tick for simulation or to `FrameSamples` by Frame for presentation. A frame can contain zero or several Ticks. `Timing` covers all samples in the window, including intervals with no activity. The largest `Ms` in each series locates its peak. Read `StageAccounting` for nesting and `UnavailableMetrics` for measurement gaps. JobComplete measures elapsed time inside Complete including any work done on the caller. JobOnWorkers sums Execute wall time across workers, which may exceed the elapsed Tick. Presentation covers main-thread visual updates and HUD callbacks, excluding rendering on the GPU.

## Equal work (#23)

Run the player once per speed with fresh output paths, in sequence. For example, from the project root in PowerShell

```powershell
foreach ($speed in 1,2,4) {
    $dir = "$PWD/Builds/bench/equal-$speed"
    & ./Builds/Windows/RTS_Demo.exe -benchmark4v4 -seed 42 -targetUnits 3600 -speed $speed -report "$dir/report.json" -screenshotDir "$dir/images" | Out-Null
}
```

Omit both `-speed` and `-duration` for the original 1× 60-second wall window. The two options are mutually exclusive. `WindowMode` is WallClock or EqualWork, independent of `Mode` (Timing or Diagnostics).

For equal work, match the first qualifying Tick, warm up 300 Ticks at 1×, then run exactly 1,800 steps at the selected speed. Compare only runs with matching load, seed, scene, view and WindowStartTick. The interval excludes WindowStartTick and includes WindowEndTick. RequestedSeconds gives the ideal wall time of 60, 30 or 15 seconds. WallElapsedSeconds includes the last rendered frame. TargetAttainmentPercent is 100 × SimulationSpeed / TargetSpeed. Normal4v4 retains its legacy budget and drift checks for wall-clock windows only. Equal-work windows use the same tier goals across scenarios. At 1×, synthetic workloads allow P95 up to 8.33, 16.67 and 33.33 ms at 3,600, 6,000 and 10,000 units respectively. The 3,600 tier also requires P99 at most 16.67 ms. At 3,600 units at 4× and 6,000 at 2×, speed attainment must reach 97.5% and P95 must stay at or below 33.33 ms. Other synthetic speed cohorts are observational.

## Developer panel (#25)

Press **F3** during unrestricted spectator playback to start or stop capture. Switching to a team, starting a batch or launching another match clears the panel. Return to all-team vision and press F3 again to sample a fresh interval. The panel ignores pointer input. Tab and playback controls remain available.

For matched Windows runs, use the same scenario, resolution, seed, speed and duration with distinct output paths. Run once without flags for timing, once with `-diagnostics` for collection only and once with `-diagnostics -panel` for collection plus display. F3 is disabled in benchmark mode. Compare the latter two for the incremental UI cost. Keep `PanelEnabled` distinct when grouping reports.

The panel refreshes once per real second. Speed is achieved / requested over the displayed interval (interactive) or elapsed window (benchmark). Other timings show the latest individual frame and fixed step. JobComplete includes helping and waiting. Rows overlap. GC is allocated bytes on the main thread. Flow counts are cumulative since capture started. Missing counters and intervals without steps show N/A.

Benchmark screenshots freeze the measured window's final values. Match `FinalPanelText` to the last entries of `FrameSamples`, `TickSamples`, each stage's samples, `Resources.FrameSamples`, `Resources.TickBytes` and `Resources.Flow`. The surrounding HUD continues following the match. Run Unity with `-batchmode -projectPath <checkout> -runTests -testPlatform PlayMode -testFilter SpectatorHudPlayModeTests -testResults <xml>` for the live toggle, observer, restart and dual-resolution checks.

## Serial matrix and version comparison (#26)

### V2 default workflow

Use Python 3.10+ and the stamped Windows release build. Build separately with
`./scripts/build-windows.ps1`. Close Unity, plug in the reference machine and
leave the player visible. Only one timed player should run at a time.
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

One sample is the default. Regression, milestone and targeted runs can add
two repeats after primary cases for near-threshold results or ≥5% degradation
against a comparable --baseline results.json. For percentages near 100 the
margin uses the allowed shortfall. Use --repeat on a targeted group to
confirm a proposed improvement or investigate a spike. Partial triplets
cannot pass. Smoke and closeout never add repeats. Additional seeds are for
investigation only. Short player reports retain the raw Smoke marker and
are interpreted only as the named duration in V2.

### Legacy research matrix

The positional `full` runner has no total time cap. Check the selected count with `--list` and estimate serial cost including repeats, startup, warmup and settlement. If the agreed budget requires a hard cutoff, use a bounded V2 profile.

The positional smoke and full commands retain the original behavior,
including automatic builds. The positional full command is for explicitly
requested research only. It is outside the V2 time limits. Preview safely
with `python -B scripts/benchmark.py full --list`.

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
