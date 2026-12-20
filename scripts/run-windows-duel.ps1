# PowerShell 7。只运行指定的非开发版独立包，保留命令、进程、退出码与原始日志。
param(
    [Parameter(Mandatory)][string]$Player,
    [Parameter(Mandatory)][ValidateSet(17,73)][int]$Seed,
    [Parameter(Mandatory)][string]$Output,
    [Parameter(Mandatory)][ValidatePattern('^[0-9a-f]{40}$')][string]$Commit
)
$ErrorActionPreference = 'Stop'
& "$PSScriptRoot/require-budget.ps1" 'duel'
$exe = (Get-Item -LiteralPath $Player).FullName
$root = Split-Path -Parent $exe
$data = Join-Path $root 'RTS_Demo_Data'
if ((Get-Content -LiteralPath "$data/revision.txt" -Raw -Encoding ascii).Trim() -cne $Commit) {
    throw '构建提交与本次要求不符。'
}
if (Test-Path -LiteralPath $Output) { throw '请使用新目录，已有输出不会被覆盖。' }
$out = (New-Item -Path $Output -ItemType Directory).FullName
$hashes = [ordered]@{}
foreach ($file in @($exe, "$root/UnityPlayer.dll") + (Get-ChildItem "$data/Managed/RtsDemo.*.dll").FullName) {
    $hashes[(Split-Path -Leaf $file)] = (Get-FileHash -Algorithm SHA256 -LiteralPath $file).Hash
}
$arguments = @('-screen-fullscreen','0','-screen-width','1920','-screen-height','1080',
    '-atlasDuel',"$Seed",'-atlasDuelEvidence',"$out/evidence",'-logFile',"$out/player.log")
$request = [ordered]@{
    Player = $exe
    Commit = $Commit
    Seed = $Seed
    Sha256 = $hashes
    Arguments = $arguments
    Started = Get-Date -AsUTC -Format o
}
$request | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath "$out/request.json" -Encoding utf8
$quoted = foreach ($arg in $arguments) { '"' + $arg + '"' }
$process = Start-Process -FilePath $exe -WorkingDirectory $root -ArgumentList $quoted -WindowStyle Hidden -PassThru
$process.WaitForExit()
$result = [ordered]@{ ProcessId = $process.Id; Exit = $process.ExitCode; Ended = Get-Date -AsUTC -Format o }
$result | ConvertTo-Json | Set-Content -LiteralPath "$out/result.json" -Encoding utf8
if ($process.ExitCode -ne 0) { throw "实机退出码为 $($process.ExitCode)，请查阅 $out/player.log 和已保存的报告。" }
$report = Get-Content -Raw -Encoding utf8 -LiteralPath "$out/evidence/report.json" | ConvertFrom-Json
if ($report.ProcessId -ne $process.Id -or $report.Status -cne 'Completed' -or $report.Commit -cne $Commit) {
    throw '进程、版本或完成状态不符。'
}
Write-Output "实机记录已保存至 $out，请用 windows_duel.py 核对两局证据。"
