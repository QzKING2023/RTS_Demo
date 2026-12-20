[CmdletBinding()]
param([string]$EditorPath = $env:UNITY_EDITOR_PATH)

$ErrorActionPreference = 'Stop'
& "$PSScriptRoot/../../scripts/require-budget.ps1" 'prototype'
$revision = '93ffd10363b91220ed38d0a447586bf5acef9598'
$repo = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$root = Join-Path ([IO.Path]::GetTempPath()) ('RTS-AI02-' + [guid]::NewGuid().ToString('N'))
$project = Join-Path $root 'C0'
$archive = Join-Path $root 'source.zip'
New-Item -ItemType Directory -Path $project | Out-Null
Write-Host "C0 snapshot and results in $root"
git -C $repo archive --format=zip -o $archive $revision -- Assets Packages ProjectSettings
if ($LASTEXITCODE) { throw "Cannot export $revision." }
[IO.Compression.ZipFile]::ExtractToDirectory($archive, $project)

# Instrument this disposable export only. Leave the live project, settlement and game data intact.
$ai = Join-Path $project 'Assets/RtsDemo/AI'
function Edit-ProbeSource([string]$File, [string]$Before, [string]$After) {
    $path = Join-Path $ai $File
    $source = [IO.File]::ReadAllText($path)
    if ($source.IndexOf($Before) -lt 0 -or $source.IndexOf($Before) -ne $source.LastIndexOf($Before)) {
        throw "Expected one occurrence of '$Before' in $File."
    }
    [IO.File]::WriteAllText($path, $source.Replace($Before, $After))
}
Edit-ProbeSource 'AtlasFactionDoctrine.cs' 'namespace RtsDemo.AI' @'
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("RtsDemo.Tests.EditMode")]
namespace RtsDemo.AI
'@
Edit-ProbeSource 'AtlasFactionDoctrine.cs' 'public Faction Faction =>' @'
internal static System.Func<DoctrineContext, FriendlyUnit, StrategicPlan, bool, bool> Probe;
        public Faction Faction =>
'@
Edit-ProbeSource 'AtlasFactionDoctrine.cs' 'if(!restoringPower) Produce' `
    'if(Probe?.Invoke(c,unit,plan,restoringPower) != true && !restoringPower) Produce'
# The two forced branches still use Retool's original IDs, commitments, reservations and events.
Edit-ProbeSource 'DoctrineCommands.cs' 'bool relocated=false)' 'bool relocated=false,bool forceProbe=false)'
Edit-ProbeSource 'DoctrineCommands.cs' 'if (!c.Budget.CanFund(quote)) return;' `
    'if (!forceProbe && !c.Budget.CanFund(quote)) return;'
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'FirstOrderProbe.cs') -Destination (Join-Path $project 'Assets/RtsDemo/Tests/EditMode')

$xml = Join-Path $root 'probe.xml'
$log = Join-Path $root 'editor.log'
$arguments = @('test', $project, '--mode', 'EditMode', '--non-interactive', '--output', $xml,
    '--report-format', 'nunit', '--filter', 'RtsDemo.Tests.FirstOrderProbe', '--timeout', '600')
if ($EditorPath) { $arguments += @('--editor-path', $EditorPath) }
$arguments += @('--', '-nographics', '-logFile', $log)
& unity @arguments
$result = $LASTEXITCODE
if (!(Test-Path -LiteralPath $xml)) { throw "No NUnit results. See $log." }
[xml]$report = Get-Content -LiteralPath $xml -Raw
$summary = foreach ($test in $report.SelectNodes('//test-case')) {
    "$($test.GetAttribute('name')) $($test.GetAttribute('result'))"
    if ($test.output) { $test.output.InnerText.TrimEnd() }
    if ($test.failure) { $test.failure.InnerText }
}
$summary | Tee-Object -FilePath (Join-Path $root 'results.txt')
if ($result -or $report.DocumentElement.GetAttribute('result') -ne 'Passed' -or
    [int]$report.DocumentElement.GetAttribute('passed') -ne 6) { throw "Probe failed. See $xml." }

# Retain the small reports. Only dispose of the fresh export created above.
$target = (Resolve-Path -LiteralPath $project).Path
if ($target -ne (Join-Path (Resolve-Path -LiteralPath $root).Path 'C0') -or
    (Split-Path -Leaf $root) -notmatch '^RTS-AI02-[a-f0-9]{32}$') { throw "Unexpected export path $target." }
Remove-Item -LiteralPath $target -Recurse -Force
Remove-Item -LiteralPath $archive
