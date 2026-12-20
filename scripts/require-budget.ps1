param([Parameter(Mandatory)][string]$Kind)
$ErrorActionPreference = 'Stop'
if (!$env:RTS_SPEC_ID -or !$env:RTS_SPEC_RUN) {
    throw '请通过 scripts/spec_budget.py 的 run 入口执行。'
}
python -B -X utf8 "$PSScriptRoot/spec_budget.py" $env:RTS_SPEC_ID check $Kind
if ($LASTEXITCODE -ne 0) { throw '规格计时记录不允许本次启动。' }
