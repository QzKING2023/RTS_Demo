# 构建完成和启动前各读取一次，使用相对路径，使整份候选包可以一起转移。
function Get-AtlasPlayerFileHashes {
    param([Parameter(Mandatory)][string]$Folder)
    $data = Join-Path $Folder 'RTS_Demo_Data'
    $files = @('RTS_Demo.exe', 'UnityPlayer.dll', 'RTS_Demo_Data/revision.txt',
        'RTS_Demo_Data/globalgamemanagers', 'RTS_Demo_Data/level0', 'RTS_Demo_Data/boot.config',
        'RTS_Demo_Data/ScriptingAssemblies.json', 'RTS_Demo_Data/RuntimeInitializeOnLoads.json')
    foreach ($part in 'AI','Core','Map','Presentation','Simulation','Units') {
        $files += "RTS_Demo_Data/Managed/RtsDemo.$part.dll"
    }
    foreach ($asset in (Get-ChildItem -LiteralPath $data -File -Filter '*.assets*' | Sort-Object Name)) {
        $files += "RTS_Demo_Data/$($asset.Name)"
    }
    $hashes = [ordered]@{}
    foreach ($file in $files) {
        $hashes[$file] = (Get-FileHash -Algorithm SHA256 -LiteralPath (Join-Path $Folder $file)).Hash
    }
    return $hashes
}
