$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$editor = if ($env:UNITY_EDITOR_PATH) { $env:UNITY_EDITOR_PATH } else { 'D:\Unity\Engine\6000.7.0f1\Editor\Unity.exe' }
[void][IO.Directory]::CreateDirectory((Join-Path $root 'Temp'))
$arguments = '-batchmode -quit -projectPath "{0}" -executeMethod RtsDemo.Editor.WindowsStandaloneBuilder.Build -buildOutput Builds/Windows/RTS_Demo.exe -logFile Temp/build-windows.log' -f $root
$p = Start-Process $editor -WorkingDirectory $root -ArgumentList $arguments -Wait -PassThru -WindowStyle Hidden
if ($p.ExitCode -ne 0 -or !(Test-Path (Join-Path $root 'Builds/Windows/RTS_Demo.exe'))) { throw 'Build failed. See Temp/build-windows.log' }
