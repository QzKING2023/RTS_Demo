# Run under PowerShell 7 from this checkout. No scene changes or project-level defines.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateSet('Evidence','Capture')][string] $Step,
    [ValidatePattern('^[a-zA-Z0-9-]+$')][string] $Folder = 'Field'
)

$ErrorActionPreference = 'Stop'
& "$PSScriptRoot/../../../../../scripts/require-budget.ps1" 'art'
$root = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../../..')).Path
Push-Location -LiteralPath $root
try {
    $logRoot = Join-Path $root 'Logs/AtlasBatch2'
    New-Item -Path $logRoot -ItemType Directory -Force | Out-Null
    if ($Step -eq 'Capture') {
        $exe = (Resolve-Path -LiteralPath 'Builds/AtlasBatch2/Evidence/RTS_Demo.exe').Path
        $destination = Join-Path $logRoot $Folder
        if (Test-Path -LiteralPath $destination) { throw "Choose a new output directory. Already exists $destination" }
        New-Item -ItemType Directory -Path $destination | Out-Null
        $width,$height = 2560,1440
        $priorStage = $env:ATLAS_BATCH2_STAGE
        try {
            $env:ATLAS_BATCH2_STAGE = $destination

            $playerArgs = @('-popupwindow','-screen-fullscreen','0','-screen-width',$width,'-screen-height',$height,
                '-logFile',('"' + (Join-Path $destination 'Player.log') + '"'))
            $player = Start-Process -FilePath $exe -ArgumentList $playerArgs -WindowStyle Hidden -PassThru -Wait
            $record = Join-Path $destination 'record.txt'
            if ($player.ExitCode -or !(Test-Path -LiteralPath $record) -or (Get-Content $record -Tail 1) -ne 'COMPLETE') {
                throw "Check $destination/Player.log"
            }
            Get-Content $record -Tail 6
        } finally {
            $env:ATLAS_BATCH2_STAGE = $priorStage
        }
        return
    }
    # A compiler abort can leave an unowned file behind. Leave its lifecycle to Unity.
    if (Test-Path -LiteralPath 'Temp/UnityLockfile') {
        $lock = (Resolve-Path -LiteralPath 'Temp/UnityLockfile').Path
        try {
            $handle = [IO.File]::Open($lock, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::None)
            $handle.Dispose()
        } catch { throw 'An editor is already using this checkout.' }
    }
    $source = Join-Path $PSScriptRoot 'AtlasBatch2Review.cs'
    $staged = Join-Path $root 'Assets/AtlasBatch2Review.cs'
    if ((Test-Path -LiteralPath $staged) -or (Test-Path -LiteralPath "$staged.meta")) { throw 'Occupied temporary path' }
    Copy-Item -LiteralPath $source -Destination $staged
    try {
        $log = "Logs/AtlasBatch2/build-$Step.log"
        unity run . --log-file $log --no-tail --timeout 1500 -- -executeMethod RtsDemo.Editor.WindowsStandaloneBuilder.Build -buildOutput "Builds/AtlasBatch2/$Step/RTS_Demo.exe"
        if ($LASTEXITCODE) {
            Select-String -Path $log -Pattern 'error CS|Exception:|BuildFailed|Build failed' | Select-Object -Last 15
            throw "Check $log"
        }
    } finally {
        if (Test-Path -LiteralPath $staged) {
            if ((Get-FileHash -LiteralPath $staged).Hash -ne (Get-FileHash -LiteralPath $source).Hash) {
                throw 'Review copy changed during the build. Inspect it before the next build.'
            }
            Remove-Item -LiteralPath $staged
            if (Test-Path -LiteralPath "$staged.meta") { Remove-Item -LiteralPath "$staged.meta" }
        }
    }
    Get-FileHash "Builds/AtlasBatch2/$Step/RTS_Demo_Data/Managed/RtsDemo.Presentation.dll"
} finally {
    Pop-Location
}
