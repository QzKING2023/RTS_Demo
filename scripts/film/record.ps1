# 单项录像。只允许一次普通开局和有足够余量时的一场双人组队对局，均使用种子 73。
param(
    [Parameter(Mandatory)][string]$Player,
    [Parameter(Mandatory)][string]$Commit,
    [Parameter(Mandatory)][string]$Output,
    [switch]$IncludeTeamMatch
)
$ErrorActionPreference = 'Stop'
& "$PSScriptRoot/../require-budget.ps1" 'duel'
. "$PSScriptRoot/../atlas-player-files.ps1"
$repo = (Resolve-Path "$PSScriptRoot/../..").Path
$common = git -C $repo rev-parse --path-format=absolute --git-common-dir
$state = "$common/rts-specs/$env:RTS_SPEC_ID"
$film = "Builds/Films/$env:RTS_SPEC_ID"
$recheck = $env:RTS_PHASE2_FOLLOWUP -ceq 'film-recheck'
if ($recheck) {
    $state += '/film-recheck'
    $film += '-film-recheck'
    if (!$IncludeTeamMatch -or $Output -cne "$film/Capture") { throw '复录目录或组队参数不符。' }
}
$budget = Get-Content -LiteralPath "$state/state.json" -Raw | ConvertFrom-Json
if ($recheck -and ($budget.runs[-1].token -cne $env:RTS_SPEC_RUN -or $budget.revision -cne $Commit)) {
    throw '复录凭据或定稿版本不符。'
}
$deadline = $budget.runs[-1].deadline
function Get-FilmSecondsLeft {
    [math]::Floor($deadline - [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds() / 1000)
}
$exe = (Get-Item -LiteralPath $Player).FullName
$root = Split-Path -Parent $exe
$bundle = Split-Path -Parent $root
$manifest = Get-Content -LiteralPath "$bundle/film.json" -Raw | ConvertFrom-Json -AsHashtable
if ($manifest.revision -cne $Commit -or (git -C $repo rev-parse HEAD) -cne $Commit -or
    $manifest.recorder -cne (Get-FileHash "$PSScriptRoot/AtlasFilm.cs").Hash -or
    $exe -ine (Resolve-Path -LiteralPath "$repo/$film/Windows/RTS_Demo.exe").Path) {
    throw '录像包、取景工具或版本号不一致。'
}
Assert-AtlasCandidateFiles -Expected $manifest.files -Actual (Get-AtlasPlayerFileHashes -Folder $root)
$env:RTS_FILM_FFMPEG = (Get-Command ffmpeg.exe -CommandType Application).Source
$null = Get-Command ffprobe.exe -CommandType Application
if (Test-Path -LiteralPath $Output) { throw '请使用新的录像目录。' }
$out = (New-Item -Path $Output -ItemType Directory).FullName
Copy-Item -LiteralPath "$bundle/film.json" -Destination $out
foreach ($scale in 1,2) {
    if ($scale -eq 2 -and !$IncludeTeamMatch) { break }
    # 旧版同种子的两局组队对照约 19 分钟。本次仅一局，留出逐帧读回和封装时间。
    if ($scale -eq 2 -and (Get-FilmSecondsLeft) -lt 1530) {
        Write-Output '余量不足 25 分 30 秒，不再开始组队局。'
        break
    }
    & "$PSScriptRoot/../require-budget.ps1" 'duel'
    $folder = (New-Item -ItemType Directory -Path "$out/$($scale)v$scale").FullName
    $env:RTS_FILM_SECONDS = [string]((Get-FilmSecondsLeft) - 105)
    $arguments = @('-screen-fullscreen','0','-screen-width','1920','-screen-height','1080',
        '-atlasDuel','73','-atlasSeatsPerTeam',"$scale",'-atlasFilm',$folder,'-logFile',"$folder/player.log")
    $request = [ordered]@{ Commit = $Commit; Arguments = $arguments; StartedUtc = Get-Date -AsUTC -Format o }
    $request | ConvertTo-Json | Set-Content -LiteralPath "$folder/request.json" -Encoding utf8
    $quoted = foreach ($arg in $arguments) { '"' + $arg + '"' }
    Write-Output "开始录制 $($scale)v$scale，剩余 $(Get-FilmSecondsLeft) 秒。"
    $process = Start-Process -FilePath $exe -ArgumentList $quoted -WorkingDirectory $root -WindowStyle Hidden -PassThru
    if (!$process.WaitForExit([int](((Get-FilmSecondsLeft) - 65) * 1000))) {
        $process.Kill($true)
        throw "录像未按时结束，未决。请查 $folder/player.log。"
    }
    $request['EndedUtc'] = Get-Date -AsUTC -Format o
    $request['Exit'] = $process.ExitCode
    $request | ConvertTo-Json | Set-Content -LiteralPath "$folder/request.json" -Encoding utf8
    if ($process.ExitCode -ne 0) { throw "录像未完成，退出码 $($process.ExitCode)。请查 $folder/player.log。" }
    if ($recheck -and ((Get-Item -LiteralPath "$folder/player.log").Length -eq 0 -or
        (Select-String -LiteralPath "$folder/player.log" -Quiet -Pattern '[\w.]*Exception\b|^\s*(Error:|Fatal error|Shader error |Assertion failed|Crash!!!)'))) {
        throw "录像日志为空或出现异常，停止复录。请查 $folder/player.log。"
    }
    $result = Get-Content -Raw -LiteralPath "$folder/finish.json" | ConvertFrom-Json
    if ($result.winner -notin 0,1 -or $result.seats -ne $scale -or $result.seed -ne 73 -or $result.tableFrames -lt 150) {
        throw '没有对应的正式结算。'
    }
    Assert-AtlasCandidateFiles -Expected $manifest.files -Actual (Get-AtlasPlayerFileHashes -Folder $root)
    Write-Output "完整结算于第 $($result.tick) 刻，胜方 $($result.winner)，共 $($result.frames) 帧。"
    python -B -X utf8 "$PSScriptRoot/film.py" $folder
    if ($LASTEXITCODE) { throw "视频封装或核对失败，保留原始录像 $folder/take.mkv。" }
}
Write-Output "录像已保存至 $out。"
