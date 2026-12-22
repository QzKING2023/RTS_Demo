[CmdletBinding()]
param([Parameter(Mandatory)][ValidatePattern('^[A-Za-z0-9-]+$')][string]$Folder)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path "$PSScriptRoot/../../..").Path
& "$root/scripts/require-budget.ps1" art
$names = @{}
foreach ($line in Get-Content "$root/docs/atlas-specs/windows-models.md" -Encoding utf8) {
    if ($line -match '^\| (\d+) \| ([^|]+) \|') {
        $unitId = [int]$Matches[1]
        if ($names.ContainsKey($unitId)) { throw "阵营清单重复编号：$unitId" }
        $names[$unitId] = $Matches[2].Trim()
    }
}
$groups = [ordered]@{
    '基地与生产' = @(175,108)
    '实验级单位' = @(122)
    '经济与辅助' = @(107,109,170,171,172,173,174) + (154..159)
    '防御与战略设施' = (145..153) + (160..167)
    '陆军与工程兵' = @(106,168,169,113,111,102,125,118,123,115,126,124,116,127)
    '海军' = @(114,117,142,119,143,144,104,120)
    '空军' = @(105,121) + (128..141)
}
$ids = @($groups.Values | ForEach-Object { $_ })
$missingIds = @($names.Keys | Where-Object { $_ -notin $ids } | Sort-Object)
$extraIds = @($ids | Where-Object { !$names.ContainsKey($_) } | Sort-Object -Unique)
$duplicates = @($ids | Group-Object | Where-Object Count -gt 1 | ForEach-Object Name)
if ($names.Count -ne 71 -or $ids.Count -ne 71 -or $missingIds.Count -or $extraIds.Count -or $duplicates.Count) {
    throw "阵营清单 $($names.Count) 项，展示分组 $($ids.Count) 项。缺少 [$missingIds]，多出 [$extraIds]，重复 [$duplicates]。"
}
$shots = [ordered]@{}
foreach ($group in $groups.Keys) {
    if ($group -eq '实验级单位') { $shots['0-1'] = @($group,'实验级巨像与基地 · 同屏比例') }
    if ($group -eq '基地与生产') { $shots['0-0'] = @($group,'基地同屏 · 核心、母厂、矿场、发电厂、工程兵与轻型坦克') }
    foreach ($id in $groups[$group]) {
        $label = "$($names[$id])（$id）"
        if ($id -eq 108) {
            foreach ($tier in 1..3) {
                foreach ($kind in 'Land','Air','Naval') {
                    $type = @{Land='陆军';Air='空军';Naval='海军'}[$kind]
                    $shots["108-$tier-$kind"] = @($group,"$label T$tier · $type")
                }
            }
        } elseif ($id -eq 175) {
            foreach ($tier in 1..3) { $shots["175-$tier"] = @($group,"$label T$tier · 常规") }
            $shots['175-3-Land-Fortress'] = @($group,"$label T3 · 要塞")
            $shots['175-3-Land-Radar'] = @($group,"$label T3 · 雷达")
        } else {
            $shots["$id-0"] = @($group,$label)
        }
    }
}
$dest = Join-Path $root "Builds/AtlasControlled/$Folder"
New-Item -ItemType Directory -Path $dest | Out-Null
$shots.Keys | Set-Content "$dest/shots.txt" -Encoding ascii
$env:ATLAS_REVIEW_OUTPUT = $dest
$editor = $env:UNITY_EDITOR_PATH ?? 'D:\Unity\Engine\6000.7.0f1\Editor\Unity.exe'
$argsList = @('-batchmode','-quit','-projectPath',('"' + $root + '"'),'-executeMethod',
    'RtsDemo.Editor.AtlasReviewCapture.Capture','-logFile',('"' + $dest + '/Editor.log"'))
$run = Start-Process -FilePath $editor -ArgumentList $argsList -WindowStyle Hidden -PassThru -Wait
$missing = 0
$html = Get-Content "$PSScriptRoot/gallery.html" -Raw
foreach ($group in $groups.Keys) {
    $html += "<h2 id='$group'>$group</h2>"
    foreach ($key in $shots.Keys) {
        if ($shots[$key][0] -ne $group) { continue }
        $title = [Net.WebUtility]::HtmlEncode($shots[$key][1])
        $html += "<article id='s$key'><h3>$title</h3><section>"
        foreach ($view in 'near','high','wide') {
            $file = "$key-$view.png"
            if (!(Test-Path "$dest/$file")) { $missing++; $html += '<p>未生成</p>'; continue }
            $caption = @{near='近景';high='55° 俯视';wide='65° 远景'}[$view]
            $html += "<a href='$file' target='_blank'><img loading='lazy' src='$file' alt='$title'>$caption</a>"
        }
        $html += '</section></article>'
    }
}
$html + '</main>' | Set-Content "$dest/index.html" -Encoding utf8
Write-Output "$dest · $($shots.Count) 组，缺少 $missing 张"
if ($run.ExitCode -or $missing) { throw "取景未完成，请查阅 $dest/Editor.log" }
