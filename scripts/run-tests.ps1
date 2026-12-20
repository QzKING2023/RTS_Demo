[CmdletBinding()]
param(
    [string]$OutputPath,
    [ValidateSet('EditMode', 'PlayMode')]
    [string]$Mode = 'EditMode'
)

$ErrorActionPreference = 'Stop'
& "$PSScriptRoot/require-budget.ps1" 'suite'
$PSNativeCommandUseErrorActionPreference = $false
$repo = Split-Path -Parent $PSScriptRoot
$temp = Join-Path $repo 'Temp'
if (-not $OutputPath) {
    $run = (Get-Date -Format 'yyyyMMdd-HHmmss-fff') + '-' + $PID
    $OutputPath = Join-Path $temp "TestResults/$run/$($Mode.ToLowerInvariant()).xml"
}
if (-not [IO.Path]::IsPathRooted($OutputPath)) {
    $OutputPath = Join-Path $repo $OutputPath
}
$reportPath = [IO.Path]::GetFullPath($OutputPath)
$tempPrefix = $temp + [IO.Path]::DirectorySeparatorChar
if (-not $reportPath.StartsWith($tempPrefix, [StringComparison]::OrdinalIgnoreCase) -or
    [IO.Path]::GetExtension($reportPath) -ne '.xml') {
    Write-Host 'ERROR: OutputPath must name an XML file under the project Temp directory.'
    exit 1
}

try {
    New-Item -ItemType Directory -Force (Split-Path -Parent $reportPath) | Out-Null
    if (Test-Path -LiteralPath $reportPath -PathType Leaf) {
        Remove-Item -LiteralPath $reportPath
    }

    $unity = (Get-Command unity -CommandType Application | Select-Object -First 1).Source
    $arguments = @('test', $repo, '--mode', $Mode, '--non-interactive', '--output', $reportPath,
        '--report-format', 'nunit', '--timeout', '900')
    if ($env:UNITY_EDITOR_PATH) {
        $arguments += @('--editor-path', $env:UNITY_EDITOR_PATH)
    }
    $runnerLog = [IO.Path]::ChangeExtension($reportPath, '.log')
    $ErrorActionPreference = 'Continue'
    & $unity @arguments *> $runnerLog
    $runnerExit = $LASTEXITCODE
    $ErrorActionPreference = 'Stop'

    if (-not (Test-Path -LiteralPath $reportPath -PathType Leaf) -or
        (Get-Item -LiteralPath $reportPath).Length -eq 0) {
        Write-Host "ERROR: Unity exited $runnerExit without NUnit results. Log: $runnerLog"
        Get-Content -LiteralPath $runnerLog -Tail 12 | Write-Host
        exit 1
    }

    [xml]$report = Get-Content -LiteralPath $reportPath -Raw
    $result = $report.DocumentElement
    if ($result.Name -ne 'test-run' -or [int]$result.GetAttribute('total') -le 0) {
        Write-Host "ERROR: The NUnit report has no tests. Report: $reportPath"
        exit 1
    }

    $total = $result.GetAttribute('total')
    $passed = $result.GetAttribute('passed')
    $failed = $result.GetAttribute('failed')
    $skipped = $result.GetAttribute('skipped')
    $duration = $result.GetAttribute('duration')
    Write-Host "$Mode - $total total, $passed passed, $failed failed, $skipped skipped, ${duration}s."
    foreach ($testCase in $result.SelectNodes(".//test-case[@result='Failed']")) {
        $message = $testCase.SelectSingleNode('failure/message')
        if ($message) {
            Write-Host ("FAIL {0} - {1}" -f $testCase.GetAttribute('fullname'), $message.InnerText.Trim())
        } else {
            Write-Host ("FAIL {0}" -f $testCase.GetAttribute('fullname'))
        }
    }

    if ($runnerExit -ne 0 -or $result.GetAttribute('result') -ne 'Passed' -or [int]$failed -ne 0) {
        Write-Host "FAILED. Unity exit $runnerExit. Report $reportPath. Log $runnerLog"
        exit 1
    }
    Write-Host "PASS $reportPath"
    exit 0
} catch {
    Write-Host "ERROR $($_.Exception.Message)"
    exit 1
}
