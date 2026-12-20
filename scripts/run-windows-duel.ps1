# PowerShell 7。只运行指定的非开发版独立包，保留命令、进程、退出码与原始日志。
param(
    [Parameter(Mandatory)][string]$Player,
    [Parameter(Mandatory)][ValidateSet(17,73)][int]$Seed,
    [ValidateRange(1,4)][int]$Scale = 1,
    [Parameter(Mandatory)][string]$Output,
    [Parameter(Mandatory)][ValidatePattern('^[0-9a-f]{40}$')][string]$Commit
)
$ErrorActionPreference = 'Stop'
& "$PSScriptRoot/require-budget.ps1" 'duel'
$exe = (Get-Item -LiteralPath $Player).FullName
if ((Split-Path -Leaf $exe) -cne 'RTS_Demo.exe') { throw '需要与清单同名的 RTS_Demo.exe。' }
$root = Split-Path -Parent $exe
$data = Join-Path $root 'RTS_Demo_Data'
if ((Get-Content -LiteralPath "$data/revision.txt" -Raw -Encoding ascii).Trim() -cne $Commit) {
    throw '构建提交与本次要求不符。'
}
if (Test-Path -LiteralPath $Output) { throw '请使用新目录，已有输出不会被覆盖。' }
. "$PSScriptRoot/atlas-player-files.ps1"
$guid = ''
if ($Scale -ne 1 -or (Test-Path -LiteralPath "$data/build-guid.txt")) {
    $destination = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Output)
    if ($destination.StartsWith("$root\", [StringComparison]::OrdinalIgnoreCase)) {
        throw '记录必须写在候选包的 Windows 目录之外。'
    }
    $manifest = Get-Content -Raw -Encoding utf8 -LiteralPath (Join-Path (Split-Path -Parent $root) 'build.json') |
        ConvertFrom-Json -AsHashtable
    $guid = (Get-Content -Raw -LiteralPath "$data/build-guid.txt").Trim()
    if ($manifest.commit -cne $Commit -or $manifest.build -cne $guid -or $guid -cnotmatch '^[0-9a-f]{32}$' -or
        $guid -eq ('0' * 32) -or
        $manifest.target -cne 'StandaloneWindows64' -or $manifest.scene -cne 'Assets/Scenes/Spectator.unity' -or
        $manifest.development -ne $false -or $manifest.exit -ne 0 -or !$manifest.sha256) {
        throw '候选构建清单与本次要求不符。'
    }
    $hashes = Get-AtlasPlayerFileHashes -Folder $root
    Assert-AtlasCandidateFiles -Expected $manifest.sha256 -Actual $hashes
} else {
    # 旧版单挑记录按文件名保存，保留原来的离线核对格式。
    $hashes = [ordered]@{}
    foreach ($file in @($exe, "$root/UnityPlayer.dll") + (Get-ChildItem "$data/Managed/RtsDemo.*.dll").FullName) {
        $hashes[(Split-Path -Leaf $file)] = (Get-FileHash -Algorithm SHA256 -LiteralPath $file).Hash
    }
}
$out = (New-Item -Path $Output -ItemType Directory).FullName
$arguments = @('-screen-fullscreen','0','-screen-width','1920','-screen-height','1080',
    '-atlasDuel',"$Seed")
if ($Scale -ne 1) { $arguments += @('-atlasSeatsPerTeam', "$Scale") }
$arguments += @('-atlasDuelEvidence',"$out/evidence",'-logFile',"$out/player.log")
$request = [ordered]@{
    Player = $exe
    Commit = $Commit
    Seed = $Seed
    Scale = $Scale
    Build = $guid
    Sha256 = $hashes
    Arguments = $arguments
    Started = Get-Date -AsUTC -Format o
}
$request | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath "$out/request.json" -Encoding utf8
$quoted = foreach ($arg in $arguments) { '"' + $arg + '"' }
$process = Start-Process -FilePath $exe -WorkingDirectory $root -ArgumentList $quoted -WindowStyle Hidden -PassThru
$process.WaitForExit()
$result = [ordered]@{ ProcessId = $process.Id; Exit = $process.ExitCode; Ended = Get-Date -AsUTC -Format o }
if ($guid -and $process.ExitCode -eq 0) {
    $result['Sha256'] = Get-AtlasPlayerFileHashes -Folder $root
}
$result | ConvertTo-Json | Set-Content -LiteralPath "$out/result.json" -Encoding utf8
if ($process.ExitCode -ne 0) { throw "实机退出码为 $($process.ExitCode)，请查阅 $out/player.log 和已保存的报告。" }
if ($guid) { Assert-AtlasCandidateFiles -Expected $manifest.sha256 -Actual $result.Sha256 }
$report = Get-Content -Raw -Encoding utf8 -LiteralPath "$out/evidence/report.json" | ConvertFrom-Json
if ($report.ProcessId -ne $process.Id -or $report.Status -cne 'Completed' -or $report.Commit -cne $Commit -or
    ($guid -and $guid -cne $report.Build) -or $report.Matches.Count -ne 2) {
    throw '进程、版本、构建标识或完成状态不符。'
}
foreach ($match in $report.Matches) {
    if ($match.Seed -ne $Seed -or $match.Seats.Count -ne 2 * $Scale -or
        ($Scale -ne 1 -and $match.SeatsPerTeam -ne $Scale)) { throw '实机开局与指定场次不符。' }
}
Write-Output "实机记录已保存至 $out，请用 windows_duel.py 核对两局证据。"
