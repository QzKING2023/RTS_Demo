# Synthetic battle workloads

Run one player at a time after the Windows build in [benchmark.md](benchmark.md). This ladder requests the same initial and minimum live mobile counts. Preserve reports even if a rung fails.

```powershell
foreach ($n in 3600,6000,10000) {
    $out = "Builds/ladder/$n"
    & ./Builds/Windows/RTS_Demo.exe -screen-fullscreen 1 -screen-width 2560 -screen-height 1600 -benchmark4v4 -scenario March -spawnUnits $n -targetUnits $n -seed 42 -map TwinStraits -view Sweep -report $out/report.json -screenshotDir $out | Out-Null
    if ($LASTEXITCODE) { Write-Warning "Inspect $out/report.json"; break }
}
```

Use `-view Close`, `Full` or `Sweep` (default). The output captures both endpoint views after timing. Direct workloads have no victory requirement. Maps are TwinStraits, SplitBasin and HighCliffs. For Growth and direct scenarios, override seat order with `-factions Atlas,Lattice,Amalgam,Atlas,Atlas,Lattice,Amalgam,Atlas`.

* Normal4v4 (default) uses the ordinary spectator economy. Scale4v4 starts with eight command cores and explicitly selects the pre-C0 accelerated economy and assault thresholds. Both reject spawnUnits. Growth uses the accelerated opening and sets the AI production target per seat to the ceiling of spawnUnits / 8. Actual AI development depends on resources and combat. Keep [scenario evidence](determinism.md) separate.
* Direct scenarios keep the original eight command cores and count mobile cores toward spawnUnits. Additional troops use `-domains 65,10,10,15` as relative weights in Land, SeaSurface, Submerged, Air order. This is the Mixed default. Other scenarios default to land reinforcements. The deployment divides each team's reinforcements by cumulative rounded-down weights. Each domain cycles over four seats. Terrain capacity failures invalidate the run. Deployment reserves whole cells per movement plane, so failure describes this formation's capacity.
* Static holds positions without firing. March crosses each home flank. Dense converges on one rally point per side. Ramp sends ground troops onto each plateau through its single land ramp. Mixed requires all four domains. Wreckage scatters at least 500 additional salvage entities. Lattice requires a Lattice seat on each side and places 96 relays around each selected core.
* Combat sends heavy breachers, scouts and frontline troops toward a shared contact zone. Allow for attrition with `-scenario Combat -spawnUnits 4800 -targetUnits 3600`. Shots and both teams' damage must stay within the trailing 150 ticks. Beam-only factions can fight without projectiles.

Inspect LoadSource, SeatFactions, DomainWeights, FirstTickPopulation and TickSamples. MovedUnits counts actual displacements only for direct orders. LatticeLinks counts live topology links.

March, Ramp and Dense require evidence on at least 10% of sampled ticks and at least two ticks. March requires 5% of deployed units moving (minimum two) and at least two cell crossings on each qualifying tick. Ramp requires two or more land units on ramps or plateaus and at least ten units within two cells of their goal. Dense requires at least 100 units within that distance. Both require at least two moving units. NearGoalUnits counts the five-by-five square centered on each ordered destination before movement. RampUnits counts actual occupation of terrain excluded from deployment. Neither measure guarantees a sustained throughput through the bottleneck. A short run checks its own window only. Never infer a passed scale from SpawnUnits.

## EditMode verification

Unity 6000.7.0f1, commit 3f40a26, filter `SyntheticScenarioTests` passed 13/13. For TwinStraits seed 42, the first 2,100 simulation ticks produced the following observations. This test checks continuity and population only. Windows timing and screen evidence are collected separately.

| Deployed | Required minimum | Lowest live mobile count | Longest interval without damage by either side (ticks) |
| ---: | ---: | ---: | ---: |
| 4,800 | 3,600 | 4,077 | 56 |
| 7,200 | 6,000 | 6,461 | 60 |
| 11,500 | 10,000 | 10,586 | 18 |

```powershell
& D:/Unity/Engine/6000.7.0f1/Editor/Unity.exe -batchmode -nographics -projectPath "$pwd" -runTests -testPlatform EditMode -testFilter SyntheticScenarioTests -testResults "$pwd/a22.xml" -logFile "$pwd/a22.log"
```
