# Windows benchmark report v1

Run from a clean checkout in PowerShell, on AC with the discrete GPU. Run only one player at a time.

```powershell
./scripts/build-windows.ps1
./scripts/benchmark-4v4.ps1
```

The launcher replaces evidence in `Builds/bench/{1600,1440}`. Preserve each directory before repeating. For a single run, choose unique paths for both outputs.

```powershell
$p = Start-Process ./Builds/Windows/RTS_Demo.exe -Wait -PassThru -ArgumentList '-screen-fullscreen 1 -screen-width 2560 -screen-height 1600 -benchmark4v4 -width 2560 -height 1600 -seed 42 -duration 60 -targetUnits 3000 -timeoutSeconds 600 -report Builds/run1/report.json -screenshotDir Builds/run1'
$p.ExitCode
```

The build script records HEAD in the player data directory. If unavailable, Revision is Unknown. The optional `-revision` argument overrides it for externally stamped builds. Identify artifacts with BuildGuid and RunId.

## Boundaries and units

Normal4v4 uses Twin Straits, all eight seats and three factions. TargetUnits is a minimum, never a spawn request. LoadReachedTick requires projectiles and damage from both teams in the last second. WarmupSeconds is 10 real seconds at 1×. The Stopwatch window includes completed ticks in (WindowStartTick, WindowEndTick] and whole rendered frame intervals through RequestedSeconds. The camera sweeps from close to strategic zoom during the first 80%. After timing ends the player revisits both views for PNG and layout checks, then advances to victory for the final capture. TimeoutSeconds bounds seeking and settlement separately.

Each sampled tick contributes to mobile min/mean/max and separate structure, wreckage and in-flight projectile peaks. Combat requires eight seats, all factions, shots and damage by each team within each trailing five seconds. Frames uses nearest rank milliseconds and percent at or below 33.3 ms. AvgSimEcsMs and P95SimEcsMs are HUD per-frame values. Width and height use pixels, SystemMemorySize uses MB, times use the indicated suffix. Full baseline acceptance requires both sizes at 2560 wide, seed 42, at least 60 seconds, at least 3000 mobile units, P95 ≤33.3 ms, ≥95% within budget, absolute drift ≤1.5 seconds and passing visual audits. Smoke runs only assess their requested window.

## Consumer contract

Check SchemaVersion, RunId, Level, Mode, configuration, process exit, Status, Valid, Passed and FailureReasons together. Only codes 0 and 1 have valid performance samples. Missing JSON is a failure. On output failure consult the player log. A malformed invocation without a usable report path can only return a process status.

| Exit | Status |
| --- | --- |
| 0 | Passed |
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

For equal work, match the first qualifying Tick, warm up 300 Ticks at 1×, then run exactly 1,800 steps at the selected speed. Compare only runs with matching load, seed, scene, view and WindowStartTick. The interval excludes WindowStartTick and includes WindowEndTick. RequestedSeconds gives the ideal wall time of 60, 30 or 15 seconds. WallElapsedSeconds includes the last rendered frame. TargetAttainmentPercent is 100 × SimulationSpeed / TargetSpeed. Equal-work reports check 97.5% and 33.33 ms P95 inclusively. Apply the specification's high-speed acceptance to 3,600 units at 4× and 6,000 at 2×. Other equal-work configurations supply comparison data.

## Developer panel (#25)

Press **F3** during unrestricted spectator playback to start or stop capture. Switching to a team, starting a batch or launching another match clears the panel. Return to all-team vision and press F3 again to sample a fresh interval. The panel ignores pointer input. Tab and playback controls remain available.

For matched Windows runs, use the same scenario, resolution, seed, speed and duration with distinct output paths. Run once without flags for timing, once with `-diagnostics` for collection only and once with `-diagnostics -panel` for collection plus display. F3 is disabled in benchmark mode. Compare the latter two for the incremental UI cost. Keep `PanelEnabled` distinct when grouping reports.

The panel refreshes once per real second. Speed is achieved / requested over the displayed interval (interactive) or elapsed window (benchmark). Other timings show the latest individual frame and fixed step. JobComplete includes helping and waiting. Rows overlap. GC is allocated bytes on the main thread. Flow counts are cumulative since capture started. Missing counters and intervals without steps show N/A.

Benchmark screenshots freeze the measured window's final values. Match `FinalPanelText` to the last entries of `FrameSamples`, `TickSamples`, each stage's samples, `Resources.FrameSamples`, `Resources.TickBytes` and `Resources.Flow`. The surrounding HUD continues following the match. Run Unity with `-batchmode -projectPath <checkout> -runTests -testPlatform PlayMode -testFilter SpectatorHudPlayModeTests -testResults <xml>` for the live toggle, observer, restart and dual-resolution checks.
