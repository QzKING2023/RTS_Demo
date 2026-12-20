param([switch]$Development)
$ErrorActionPreference = 'Stop'
& "$PSScriptRoot/require-budget.ps1" 'build'
$folder = if ($Development) { 'Builds/Diagnostics' } else { 'Builds/Windows' }
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$editor = if ($env:UNITY_EDITOR_PATH) { $env:UNITY_EDITOR_PATH } else { 'D:\Unity\Engine\6000.7.0f1\Editor\Unity.exe' }
[void][IO.Directory]::CreateDirectory((Join-Path $root 'Temp'))
$arguments = '-batchmode -quit -projectPath "{0}" -executeMethod RtsDemo.Editor.WindowsStandaloneBuilder.Build -buildOutput {1}/RTS_Demo.exe -logFile Temp/build-windows.log' -f $root,$folder
if ($Development) { $arguments += ' -developmentBuild' }
$p = Start-Process $editor -WorkingDirectory $root -ArgumentList $arguments -Wait -PassThru -WindowStyle Hidden
if ($p.ExitCode -ne 0 -or !(Test-Path (Join-Path $root "$folder/RTS_Demo.exe"))) { throw 'Build failed. See Temp/build-windows.log' }
$revision = git -C $root rev-parse --verify HEAD
if ($LASTEXITCODE -ne 0) { throw 'Could not identify player revision' }
Set-Content -LiteralPath (Join-Path $root "$folder/RTS_Demo_Data/revision.txt") -Value $revision -Encoding ascii
