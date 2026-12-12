# Windows benchmark report v1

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

Normal4v4 uses Twin Straits, all eight seats and three factions. TargetUnits is a minimum, never a spawn request. LoadReachedTick requires projectiles and damage from both teams in the last second. WarmupSeconds is 10 real seconds at 1×. The Stopwatch window includes completed ticks in (WindowStartTick, WindowEndTick] and whole rendered frame intervals through RequestedSeconds. The camera sweeps from close to strategic zoom during the first 80%. After timing ends the player revisits both views for PNG and layout checks, then advances to victory for the final capture. TimeoutSeconds bounds seeking and settlement separately.

Each sampled tick contributes to mobile min/mean/max and separate structure, wreckage and in-flight projectile peaks. Combat requires eight seats, all factions, shots and damage by each team within each trailing five seconds. Frames uses nearest rank milliseconds and percent at or below 33.3 ms. AvgSimEcsMs and P95SimEcsMs are HUD per-frame values. Width and height use pixels, SystemMemorySize uses MB, times use the indicated suffix. Full baseline acceptance requires both sizes at 2560 wide, seed 42, at least 60 seconds, at least 3000 mobile units, P95 ≤33.3 ms, ≥95% within budget, absolute drift ≤1.5 seconds and passing visual audits. Smoke runs only assess their requested window.

## Consumer contract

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

Use Python 3.10+ on Windows with the Unity project closed. Keep the player visible,
the laptop plugged in and other benchmarks stopped. Check the reported CPU, GPU
and memory against the reference machine. Use a clean checkout per revision.

```powershell
python -B -m unittest discover scripts
python scripts/benchmark.py smoke
python scripts/benchmark.py full --list
python scripts/benchmark.py full --checks checks.json
```

A fresh invocation builds once. Use `--reuse` after a separate build. Smoke runs
five-second windows for the normal opening and Static at 3,600 units with
diagnostics off, on and on with the panel. It cannot establish acceptance.
The default outputs are under `Builds/matrix/smoke` and `Builds/matrix/full`.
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
Reserve a full day or more. To stage the work use the same output folder.

```powershell
python scripts/benchmark.py full --limit 6
python scripts/benchmark.py full --filter '^Static-42-1600-'
python scripts/benchmark.py full
python scripts/benchmark.py full --report-only --checks checks.json
```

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
