$ErrorActionPreference = 'Stop'
& "$PSScriptRoot/require-budget.ps1" 'bench4v4'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$exe = Join-Path $root 'Builds/Windows/RTS_Demo.exe'
$failed = $false
foreach ($height in 1600,1440) {
    $dir = Join-Path $root "Builds/bench/$height"
    [void][IO.Directory]::CreateDirectory($dir)
    $report = Join-Path $dir 'report.json'
    if (Test-Path $report) { Remove-Item -LiteralPath $report }
    $mode = if ($height -eq 1600) { '-screen-fullscreen 1' } else { '-popupwindow -screen-fullscreen 0' }
    $arguments = '{0} -screen-width 2560 -screen-height {1} -benchmark4v4 -width 2560 -height {1} -seed 42 -duration 60 -targetUnits 3000 -report "{2}" -screenshotDir "{3}"' -f $mode,$height,$report,$dir
    try {
        $p = Start-Process $exe -WorkingDirectory $root -ArgumentList $arguments -Wait -PassThru
        $r = Get-Content -Raw -LiteralPath $report | ConvertFrom-Json
        Write-Output ("2560x{0} passed={1} P95={2:N2}ms minUnits={3} peakProjectiles={4} drift={5:N2}s {6}" -f $height,$r.Passed,$r.Frames.P95Ms,$r.MinLiveMobileUnits,$r.PeakInFlightProjectiles,$r.ClockDriftSeconds,($r.FailureReasons -join ', '))
        if ($p.ExitCode -ne 0 -or !$r.Passed) { $failed = $true; break }
    } catch { Write-Warning $_; $failed = $true; break }
}
if ($failed) { exit 1 }
