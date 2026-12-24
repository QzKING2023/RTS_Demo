param([switch]$Development, [switch]$Candidate, [switch]$FjordPair, [switch]$Film)
$ErrorActionPreference = 'Stop'
& "$PSScriptRoot/require-budget.ps1" 'build'
$folder = if ($Development) { 'Builds/Diagnostics' } else { 'Builds/Windows' }
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
if ($Film) {
    if ($Development -or $Candidate -or $FjordPair) { throw '录像使用单独的非开发版目录。' }
    $folder = "Builds/Films/$env:RTS_SPEC_ID/Windows"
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
if ($Candidate) {
    if ($Development) { throw '候选包必须使用非开发版。' }
    . "$PSScriptRoot/atlas-player-files.ps1"
    $commit = git -C $root rev-parse --verify HEAD
    if ($LASTEXITCODE -ne 0) { throw '无法读取候选提交。' }
    $changes = git -C $root status --porcelain
    if ($LASTEXITCODE -ne 0 -or $changes) { throw '候选包需要能从提交复原，请先核对工作区改动。' }
    $started = Get-Date -AsUTC -Format o
    $bundle = "Builds/Candidates/$(Get-Date -AsUTC -Format 'yyyyMMdd-HHmmss')-$($commit.Substring(0, 8))"
    if (Test-Path -LiteralPath (Join-Path $root $bundle)) { throw '候选目录已存在。' }
    $folder = "$bundle/Windows"
}
$editor = if ($env:UNITY_EDITOR_PATH) { $env:UNITY_EDITOR_PATH } else { 'D:\Unity\Engine\6000.7.0f1\Editor\Unity.exe' }
[void][IO.Directory]::CreateDirectory((Join-Path $root 'Temp'))
$arguments = '-batchmode -quit -projectPath "{0}" -executeMethod RtsDemo.Editor.WindowsStandaloneBuilder.Build -buildOutput {1}/RTS_Demo.exe -logFile Temp/build-windows.log' -f $root,$folder
if ($Development) { $arguments += ' -developmentBuild' }
if ($Candidate) { $arguments += ' -atlasCandidate' }
try {
    # 仅录像包编入取景工具。普通构建和候选包均不含录像入口。
    if ($Film) {
        [IO.File]::Copy($source, $capture, $false)
        $staged = $true
    }
    $p = Start-Process $editor -WorkingDirectory $root -ArgumentList $arguments -Wait -PassThru -WindowStyle Hidden
} finally {
    if ($Film -and $staged -and (Test-Path -LiteralPath $capture) -and
        (Get-FileHash -LiteralPath $capture).Hash -ceq $sourceHash) {
        Remove-Item -LiteralPath $capture
        if (Test-Path -LiteralPath "$capture.meta") { Remove-Item -LiteralPath "$capture.meta" }
    }
}
if ($p.ExitCode -ne 0 -or !(Test-Path (Join-Path $root "$folder/RTS_Demo.exe"))) { throw 'Build failed. See Temp/build-windows.log' }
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
if ($Candidate) {
    $changes = git -C $root status --porcelain
    if ($LASTEXITCODE -ne 0 -or $changes -or $revision -cne $commit) { throw '构建期间版本或工作区发生变化。' }
    $player = Join-Path $root $folder
    $guid = (Get-Content -LiteralPath "$player/RTS_Demo_Data/build-guid.txt" -Raw).Trim()
    if ($guid -cnotmatch '^[0-9a-f]{32}$' -or $guid -eq ('0' * 32)) { throw '缺少有效构建标识。' }
    $manifest = [ordered]@{
        commit = $commit
        build = $guid
        target = 'StandaloneWindows64'
        development = $false
        scene = 'Assets/Scenes/Spectator.unity'
        started = $started
        ended = Get-Date -AsUTC -Format o
        exit = $p.ExitCode
        sha256 = Get-AtlasPlayerFileHashes -Folder $player
    }
    $manifest | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $root "$bundle/build.json") -Encoding utf8
    Write-Output "候选包与清单位于 $(Join-Path $root $bundle)"
}
