param([switch]$Development, [switch]$Candidate, [switch]$FjordPair, [switch]$Film, [switch]$FrameTiming, [switch]$TankDiagnostic)
$ErrorActionPreference = 'Stop'
& "$PSScriptRoot/require-budget.ps1" 'build'
if ($env:RTS_PHASE2_FOLLOWUP -clike 'retest-*' -and
    ($env:RTS_SPEC_ID -cne 'local-phase2-1-7b' -or !$TankDiagnostic -or
     $env:RTS_PHASE2_FOLLOWUP -cnotmatch '^retest-[0-9a-f]{40}$')) {
    throw '千辆复验仅允许对应修正版本的开发诊断构建。'
}
if ($TankDiagnostic -and (!$Development -or $Candidate -or $FjordPair -or $Film -or $FrameTiming)) {
    throw '千辆坦克诊断包仅允许搭配 -Development。'
}
if ($FrameTiming -and (!$Candidate -or $Development -or $FjordPair -or $Film)) {
    throw '整帧计时开关仅用于非开发版正式候选包。'
}
$folder = if ($Development) { 'Builds/Diagnostics' } else { 'Builds/Windows' }
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$log = 'Temp/build-windows.log'
if ($Film) {
    if ($Development -or $Candidate -or $FjordPair) { throw '录像使用单独的非开发版目录。' }
    $folder = "Builds/Films/$env:RTS_SPEC_ID/Windows"
    if ($env:RTS_PHASE2_FOLLOWUP -ceq 'film-recheck') {
        $bundle = "Builds/Films/$env:RTS_SPEC_ID-film-recheck"
        $folder = "$bundle/Windows"
        $log = "$bundle/build-windows.log"
        New-Item -ItemType Directory -Path (Join-Path $root $bundle) | Out-Null
    }
    $capture = Join-Path $root 'Assets/RtsDemo/Presentation/Spectator/AtlasFilm.cs'
    $source = Join-Path $PSScriptRoot 'film/AtlasFilm.cs'
    if ((Test-Path -LiteralPath (Join-Path $root $folder)) -or (Test-Path -LiteralPath $capture) -or
        (Test-Path -LiteralPath "$capture.meta") -or (Test-Path -LiteralPath "$root/Temp/UnityLockfile")) {
        throw '录像目录、临时脚本或编辑器锁已存在。'
    }
    $changes = git -C $root status --porcelain -- Assets Packages ProjectSettings
    if ($LASTEXITCODE -or $changes) { throw '请先核对游戏源码和资源变动。' }
    $sourceHash = (Get-FileHash -LiteralPath $source).Hash
}
if ($FjordPair) {
    if ($Candidate -or $Development) { throw '峡湾对照使用独立的非开发版输出目录。' }
    $folder = "Builds/AI-checks/$env:RTS_SPEC_ID/Windows"
    if (Test-Path -LiteralPath (Join-Path $root $folder)) { throw '本次专项已存在构建。' }
}
if ($Candidate -or $TankDiagnostic) {
    if ($Candidate -and $Development) { throw '候选包必须使用非开发版。' }
    . "$PSScriptRoot/atlas-player-files.ps1"
    $commit = git -C $root rev-parse --verify HEAD
    if ($LASTEXITCODE -ne 0) { throw '无法读取构建提交。' }
    $changes = git -C $root status --porcelain
    if ($LASTEXITCODE -ne 0 -or $changes) { throw '构建需要能从提交复原，请先核对工作区改动。' }
    $started = Get-Date -AsUTC -Format o
    $bundle = if ($TankDiagnostic) { "Builds/Diagnostics/tank-$env:RTS_SPEC_ID" }
              else { "Builds/Candidates/$(Get-Date -AsUTC -Format 'yyyyMMdd-HHmmss')-$($commit.Substring(0, 8))" }
    if ($Candidate -and $env:RTS_PHASE2_FOLLOWUP -ceq 'memory-recheck') {
        $bundle = "Builds/Candidates/$env:RTS_SPEC_ID-$env:RTS_PHASE2_FOLLOWUP"
        $log = "$bundle/build-windows.log"
    }
    if ($TankDiagnostic -and ($env:RTS_PHASE2_FOLLOWUP -cin @('followup-20261224', 'recheck-20261224') -or
        $env:RTS_PHASE2_FOLLOWUP -cmatch '^retest-[0-9a-f]{40}$')) {
        $bundle += "-$env:RTS_PHASE2_FOLLOWUP"
        $log = "$bundle/build-windows.log"
    }
    if (Test-Path -LiteralPath (Join-Path $root $bundle)) { throw '构建目录已存在。' }
    if ($log -ne 'Temp/build-windows.log') {
        New-Item -ItemType Directory -Path (Join-Path $root $bundle) | Out-Null
    }
    $folder = "$bundle/Windows"
}
$editor = if ($env:UNITY_EDITOR_PATH) { $env:UNITY_EDITOR_PATH } else { 'D:\Unity\Engine\6000.7.0f1\Editor\Unity.exe' }
[void][IO.Directory]::CreateDirectory((Join-Path $root 'Temp'))
$arguments = '-batchmode -quit -projectPath "{0}" -executeMethod RtsDemo.Editor.WindowsStandaloneBuilder.Build -buildOutput {1}/RTS_Demo.exe -logFile {2}' -f $root,$folder,$log
if ($Development) { $arguments += ' -developmentBuild' }
if ($Candidate) { $arguments += ' -atlasCandidate' }
if ($TankDiagnostic) { $arguments += ' -tankDiagnostic' }
if ($FrameTiming) {
    $arguments += ' -candidateFrameTiming'
    $settingsPath = Join-Path $root 'ProjectSettings/ProjectSettings.asset'
    # Latin1 保留每个字节的位置，包括 BOM 和换行符。
    $before = [Text.Encoding]::Latin1.GetString([IO.File]::ReadAllBytes($settingsPath))
    $flags = [regex]::Matches($before, '(?m)^  enableFrameTimingStats: ([01])\r?$')
    if ($flags.Count -ne 1) { throw '无法唯一定位整帧计时设置。' }
    $flag = $flags[0].Groups[1]
}
try {
    # 仅录像包编入取景工具。普通构建和候选包均不含录像入口。
    if ($Film) {
        [IO.File]::Copy($source, $capture, $false)
        $staged = $true
    }
    $p = Start-Process $editor -WorkingDirectory $root -ArgumentList $arguments -Wait -PassThru -WindowStyle Hidden
} finally {
    if ($FrameTiming -and $flag.Value -eq '0') {
        $stream = [IO.File]::Open($settingsPath, 'Open', 'ReadWrite', 'None')
        try {
            $reader = [IO.BinaryReader]::new($stream, [Text.Encoding]::Latin1, $true)
            $after = [Text.Encoding]::Latin1.GetString($reader.ReadBytes($stream.Length))
            $reader.Dispose()
            if (!$before.Equals($after)) {
                if (!$before.Remove($flag.Index, 1).Insert($flag.Index, '1').Equals($after)) {
                    throw '项目设置另有变化，保留现场，未自动恢复。'
                }
                $stream.Position = $flag.Index
                $stream.WriteByte(48)
            }
        } finally { $stream.Dispose() }
    }
    if ($Film -and $staged -and (Test-Path -LiteralPath $capture) -and
        (Get-FileHash -LiteralPath $capture).Hash -ceq $sourceHash) {
        Remove-Item -LiteralPath $capture
        if (Test-Path -LiteralPath "$capture.meta") { Remove-Item -LiteralPath "$capture.meta" }
    }
}
if ($p.ExitCode -ne 0 -or !(Test-Path (Join-Path $root "$folder/RTS_Demo.exe"))) { throw "构建失败，请检查 $log" }
$revision = git -C $root rev-parse --verify HEAD
if ($LASTEXITCODE -ne 0) { throw 'Could not identify player revision' }
Set-Content -LiteralPath (Join-Path $root "$folder/RTS_Demo_Data/revision.txt") -Value $revision -Encoding ascii
if ($Film) {
    . "$PSScriptRoot/atlas-player-files.ps1"
    $player = Join-Path $root $folder
    [ordered]@{ revision = $revision; recorder = $sourceHash; files = Get-AtlasPlayerFileHashes -Folder $player } |
        ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path (Split-Path $player) 'film.json') -Encoding utf8
    Write-Output "录像包位于 $player"
}
if ($Candidate -or $TankDiagnostic) {
    $changes = git -C $root status --porcelain
    if ($LASTEXITCODE -ne 0 -or $changes -or $revision -cne $commit) { throw '构建期间版本或工作区发生变化。' }
    $player = Join-Path $root $folder
    $guid = (Get-Content -LiteralPath "$player/RTS_Demo_Data/build-guid.txt" -Raw).Trim()
    if ($guid -cnotmatch '^[0-9a-f]{32}$' -or $guid -eq ('0' * 32)) { throw '缺少有效构建标识。' }
    $manifest = [ordered]@{
        commit = $commit
        build = $guid
        target = 'StandaloneWindows64'
        development = [bool]$Development
        frameTimingRequested = [bool]$FrameTiming
        scene = 'Assets/Scenes/Spectator.unity'
        started = $started
        ended = Get-Date -AsUTC -Format o
        exit = $p.ExitCode
        sha256 = Get-AtlasPlayerFileHashes -Folder $player
    }
    if ($TankDiagnostic) { $manifest['purpose'] = 'phase2-tank' }
    $manifest | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $root "$bundle/build.json") -Encoding utf8
    if ($TankDiagnostic) { Write-Output "千辆坦克诊断包与清单位于 $(Join-Path $root $bundle)，不能用作正式性能成绩。" }
    else { Write-Output "候选包与清单位于 $(Join-Path $root $bundle)" }
}
