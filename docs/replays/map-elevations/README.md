# B0-02 地图标高与坡道

[#30](https://github.com/QzKING2023/RTS_Demo/issues/30) 在 [B0-01 对照](../50a3830/README.md) 上验证实际地形。Unity 6000.7.0f1，Twin Straits 1v1，种子 42，34 × 26 格，格宽 4，旋转对称。只更改本次对局的 `MatchLaunchConfig.Elevations`，再调用 `BuildMap()`。正式默认值仍为旧版，以下试验不调整兵种或地图平衡。

| 输入 | 海底 | 浅滩 | 水面 | 平原 | 高地 |
| --- | ---: | ---: | ---: | ---: | ---: |
| MapElevations.Legacy | 0 | 2 | 3 | 4 | 6 |
| 只加深海底 | -3 | 2 | 3 | 4 | 6 |
| 只加深浅滩 | 0 | 1 | 3 | 4 | 6 |
| 只抬高高地 | 0 | 2 | 3 | 4 | 10 |
| 截图组合 | -3 | 1 | 3 | 4 | 10 |

![Unity 观战地形的陆地与海底坡道](ramps.png)

截图使用当前 BattlefieldRenderer、观战材质和斜视正交相机，焦点为 (24, 3, 62)，俯角 39°。绿色圆环标出资源点，海上圆环在水面上方。沿世界 z = 62 向 −X 取样，格宽内每隔 1 个世界单位读取烘焙后的 `MapQuery.TryGetSurfaceHeight`，下表包括两端。

| 坡道 | 世界 x | 世界 y |
| --- | --- | --- |
| 平原到高地 | 16、15、14、13、12 | 4、5.5、7、8.5、10 |
| 海底到浅滩 | 36、35、34、33、32 | -3、-2、-1、0、1 |

[EditMode 判例](../../../Assets/RtsDemo/Tests/EditMode/MapElevationTests.cs)逐格核对单变量输入。旧版摘要首次在 `5264fe8` 上采集，包含各格阶梯、坡向、中心标高、向 +X 和 +Z 的通行结果及有序资源点。另用镜像地图覆盖四个坡向、坡边和悬崖，在极端海底标高 -60 下复测全图取景。合并 #31 后在 `d656d48` 运行下列 90 项功能测试，全部通过。复现截图和数值时，在仓库根目录执行以下命令，结果写入 `Logs/Temp`。

```powershell
$prior = $env:RTS_MAP_CAPTURE
$env:RTS_MAP_CAPTURE = '1'
try {
    New-Item -ItemType Directory -Force Logs/Temp | Out-Null
    $editor = 'D:/Unity/Engine/6000.7.0f1/Editor/Unity.exe'
    $filters = 'MapGenerationTests;MapElevationTests;MapQueryTests;CombatDomainMovementTests;StrategicZoomAndTacticalIconTests;SpectatorOrchestratorAndTelemetryTests'
    $p = Start-Process -WindowStyle Hidden -Wait -PassThru $editor -ArgumentList "-batchmode -projectPath `"$pwd`" -runTests -testPlatform EditMode -testFilter $filters -testResults `"$pwd/Logs/Temp/map.xml`" -logFile `"$pwd/Logs/Temp/map.log`" -job-worker-count 3"
    if ($p.ExitCode) { throw "Unity exited $($p.ExitCode)" }
    Select-String Logs/Temp/map.xml -Pattern 'ramp at|test-run id'
} finally {
    $env:RTS_MAP_CAPTURE = $prior
}
```
