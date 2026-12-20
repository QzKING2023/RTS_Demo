# Windows 122 study capture, invoked only from the isolated evidence player.
[CmdletBinding()]
param([Parameter(Mandatory)][ValidatePattern('^[a-zA-Z0-9-]+$')][string]$Folder,
      [switch]$Movie,[switch]$OnlyMovie,[int]$Width=2560,[int]$Height=1440)
$ErrorActionPreference='Stop'
& "$PSScriptRoot/../../../scripts/require-budget.ps1" 'art'
$base=(Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../../../Builds/AtlasBatch4')).Path
if (!(Test-Path -LiteralPath "$base/Integration/.atlas-122")) {throw 'Expected isolated review build'}
$exe=(Resolve-Path -LiteralPath "$base/Evidence/RTS_Demo.exe").Path
$output=Join-Path $base $Folder
if(Test-Path -LiteralPath $output){throw "Use a fresh capture folder. $Folder exists."}
New-Item -ItemType Directory -Path $output | Out-Null
$paths=Get-Content "$base/Shape/egress.json" -Raw | ConvertFrom-Json
foreach ($vehicle in $paths.vehicles){
   $vehicle.stations=@(foreach($p in $vehicle.stations){[pscustomobject]@{x=$p[0];y=$p[1];z=$p[2]}})
}
$paths|ConvertTo-Json -Compress -Depth 6|Set-Content -LiteralPath "$output/path.json" -Encoding utf8NoBOM
$vars=@{ATLAS_BATCH4_STAGE=$output;ATLAS_BATCH4_MOVIE=[int]($Movie -or $OnlyMovie);ATLAS_BATCH4_ONLY_MOTION=[int]$OnlyMovie.IsPresent}
$launch=@('-popupwindow','-screen-fullscreen','0','-screen-width',$Width,'-screen-height',$Height,
          '-logFile',('"' + (Join-Path $output 'Player.log') + '"'))
$process=Start-Process -FilePath $exe -ArgumentList $launch -WindowStyle Hidden -Environment $vars -PassThru -Wait
if($process.ExitCode -or !(Test-Path "$output/record.txt") -or (Get-Content "$output/record.txt" -Tail 1) -ne 'COMPLETE'){
    Get-Content "$output/Player.log" -Tail 35
    throw "See $output/Player.log"
}
Get-Content "$output/record.txt" -Tail 10
