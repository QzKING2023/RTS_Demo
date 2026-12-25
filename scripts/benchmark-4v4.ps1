param([ValidateNotNullOrEmpty()][string]$Player)
$ErrorActionPreference = 'Stop'
function Assert-LayoutOutputEmpty([string]$Root) {
    foreach ($height in 1600,1440) {
        $dir = Join-Path $Root "Builds/bench/$height"
        if ((Test-Path -LiteralPath $dir) -and
            (!(Test-Path -LiteralPath $dir -PathType Container) -or
             (Get-ChildItem -LiteralPath $dir -Force | Select-Object -First 1))) {
            throw "布局输出目录已有内容，请先保护原有证据。$dir"
        }
    }
}
& "$PSScriptRoot/require-budget.ps1" 'bench4v4'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
Assert-LayoutOutputEmpty $root
if (!$Player -and $env:RTS_SPEC_ID -like 'local-phase2-*') {
    throw '阶段 2 布局核验须用 -Player 指定正式候选包。'
}
$exe = Join-Path $root 'Builds/Windows/RTS_Demo.exe'
if ($Player) {
    # 与计时矩阵共用正式包检查，先核对清单，再接触布局输出目录。
    $identity = python -B -X utf8 -c @'
import sys, json
sys.path.insert(0, sys.argv[1])
from pathlib import Path
from benchmark import formal_candidate
player = Path(sys.argv[2]).resolve()
info = formal_candidate(player)
print(json.dumps(dict(player=str(player), commit=info["commit"], build=info["build"])))
'@ $PSScriptRoot $Player
    if ($LASTEXITCODE -ne 0 -or !$identity) { throw '正式候选包核对失败。' }
    $candidate = $identity | ConvertFrom-Json
    $exe = $candidate.player
}
$failed = $false
foreach ($height in 1600,1440) {
    $dir = Join-Path $root "Builds/bench/$height"
    [void][IO.Directory]::CreateDirectory($dir)
    $report = Join-Path $dir 'report.json'
    $mode = if ($height -eq 1600) { '-screen-fullscreen 1' } else { '-popupwindow -screen-fullscreen 0' }
    $arguments = '{0} -screen-width 2560 -screen-height {1} -benchmark4v4 -width 2560 -height {1} -seed 42 -duration 60 -targetUnits 3000 -report "{2}" -screenshotDir "{3}"' -f $mode,$height,$report,$dir
    try {
        $p = Start-Process $exe -WorkingDirectory $root -ArgumentList $arguments -Wait -PassThru
        if ($p.ExitCode -ne 0) { throw "布局采集退出码 $($p.ExitCode)。" }
        $r = Get-Content -Raw -LiteralPath $report | ConvertFrom-Json
        if ($Player -and ($r.Revision -cne $candidate.commit -or $r.BuildGuid -cne $candidate.build -or
            $r.ExitCode -ne 0 -or $r.Valid -isnot [bool] -or !$r.Valid -or $r.Passed -isnot [bool] -or
            $r.ActualWidth -ne 2560 -or $r.ActualHeight -ne $height)) {
            throw '布局报告的版本、分辨率或运行结果与正式采集要求不符。'
        }
        Write-Output ("2560x{0} passed={1} P95={2:N2}ms minUnits={3} peakProjectiles={4} drift={5:N2}s {6}" -f $height,$r.Passed,$r.Frames.P95Ms,$r.MinLiveMobileUnits,$r.PeakInFlightProjectiles,$r.ClockDriftSeconds,($r.FailureReasons -join ', '))
        if (!$r.Passed) { $failed = $true; break }
    } catch { Write-Warning $_; $failed = $true; break }
}
if ($failed) { exit 1 }
