# 用相对路径核对整个候选包，包括引擎依赖、场景、资源和运行配置。记录另存到包外。
function Get-AtlasPlayerFileHashes {
    param([Parameter(Mandatory)][string]$Folder)
    $hashes = [ordered]@{}
    foreach ($file in (Get-ChildItem -LiteralPath $Folder -Recurse -Force -File | Sort-Object FullName)) {
        $relative = [IO.Path]::GetRelativePath($Folder, $file.FullName).Replace('\', '/')
        $hashes[$relative] = (Get-FileHash -Algorithm SHA256 -LiteralPath $file.FullName -ErrorAction Stop).Hash
    }
    foreach ($required in 'RTS_Demo.exe', 'UnityPlayer.dll', 'RTS_Demo_Data/level0',
        'RTS_Demo_Data/Managed/Unity.Entities.dll', 'RTS_Demo_Data/Managed/RtsDemo.Simulation.dll') {
        if (!$hashes.Contains($required)) { throw "缺少运行文件 $required" }
    }
    return $hashes
}

function Assert-AtlasCandidateFiles {
    param([System.Collections.IDictionary]$Expected, [System.Collections.IDictionary]$Actual)
    if ($Expected.Count -ne $Actual.Count) { throw '运行文件数量与候选清单不符。' }
    foreach ($file in $Actual.Keys) {
        if ($Actual[$file] -cne $Expected[$file]) { throw "运行文件与候选包不符。$file" }
    }
}
