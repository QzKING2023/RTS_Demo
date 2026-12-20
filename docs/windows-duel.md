# 在 Windows 上复核天狼星峡湾单挑

普通观战时，在独立包所在目录运行 `.\RTS_Demo.exe -atlasDuel 17` 或 `.\RTS_Demo.exe -atlasDuel 73`。程序不会代操作观战控件、写取证文件或在决胜后自动退出。

## 复验

下面的命令在仓库根目录用 PowerShell 7 执行。假定 `D:\duel\build` 里有构建清单 `build.json` 和对应非开发版 `Windows` 文件夹，后者含 `RTS_Demo_Data\revision.txt`。在同一提交上运行 `python scripts/ai_checks.py EditMode --out D:\duel\tests` 可得到普通与固定批量的逐刻对照。这部分用 Unity 编辑器，运行独立包和复核已存记录则无须安装编辑器。离线核验使用 Python 3.10 以上及 Pillow。

```powershell
$build = 'D:\duel\build'
$commit = (Get-Content -Raw "$build/build.json" | ConvertFrom-Json).commit
foreach ($seed in 17, 73) {
    $out = "D:\duel\player-$seed"
    ./scripts/run-windows-duel.ps1 -Player "$build/Windows/RTS_Demo.exe" -Seed $seed -Commit $commit -Output $out
    $params = @($out, '--seed', $seed, '--commit', $commit, '--build', "$build/build.json",
                '--reference', "D:\duel\tests\records-duels\duel-$seed")
    python -B -X utf8 scripts/windows_duel.py @params
    if ($LASTEXITCODE) { throw '独立包核验失败。' }
    python -B -X utf8 scripts/test_windows_duel.py @params
    if ($LASTEXITCODE) { throw '拒绝错误记录的测试失败。' }
}
```

每次运行要指定新目录。启动脚本附加 `-atlasDuelEvidence <新绝对目录>`，在隐藏窗口中使用正常图形设备，记录两局后退出。验证逻辑从第 0 刻起只读比赛数据。它通过面板拾取和 UI Toolkit 提交事件操作按钮，切换队伍、缩放、暂停和倍速，在结算页更改后取消种子草稿，再用原配置重开。每局最多观察 216,000 刻。两局结束且自检通过时退出码为 0，异常为 2，达到上限仍未决为 3。

## 查看原图和账目

- `request.json`、`result.json` 和 `player.log` 保留启动参数、程序文件摘要、进程和退出信息。对照两种子时，确认 `evidence/report.json` 的构建标识 `Build` 一致。
- `evidence/1-*.png` 和 `2-*.png` 分别是首局和再战的原图。打开 `opening`、`mining`、`battle`、`core`、`victory` 可检查开局、双方采矿后、双方出现战损后、指挥核心受击后和结算的画面。隐藏窗口可能略过常规相机绘制，验证模式会向同一主相机提交 URP 渲染请求，由原观战面板绘制界面，最后读取同一张原尺寸纹理。
- `report.json` 中的 `Matches` 包含两局开局、地图坐标指纹、席位账目和核心生命变化。`Events` 按帧记录操作与截图。每张图的 `Tick` 是帧末模拟刻，`HudTick` 和 `Clock` 是界面采样刻和实际时钟。观战界面在当帧模拟推进之前取样，所以两者在运行中可能略有差别。结算时必须一致。
- 离线脚本检查原图摘要和可读性、控件顺序、两局结果与普通对局的核心损伤、采矿和战果，并核实普通观战和固定批量逐刻对照通过。省略 `--reference` 仅核对独立包记录。反例测试在临时副本上运行，原件不变。
