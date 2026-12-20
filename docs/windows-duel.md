# 在 Windows 上复核天狼星峡湾单挑

**默认只核对已存报告。** 独立包普通观战不会自动退出，不得用来做无人值守验证。仅在设计者本次明确要求 Windows 单挑实机复验、已按[统一时限](agents/spec-budget.md)登记 `duel` 且确认时限足够时，才运行指定种子的一次复验。

## 复验

下面的命令在仓库根目录用 PowerShell 7 执行。`$spec` 是已登记的规格，`$seed` 是本次指定的种子。假定 `D:\duel\build` 里有构建清单 `build.json` 和对应的非开发版 `Windows` 文件夹，后者含 `RTS_Demo_Data\revision.txt`。逐刻对照只读同一提交的已有记录，缺少时记为未核对。离线核验使用 Python 3.10 以上及 Pillow。

```powershell
$build = 'D:\duel\build'
$commit = (Get-Content -Raw "$build/build.json" | ConvertFrom-Json).commit
$out = "D:\duel\player-$seed"
python -B scripts/spec_budget.py $spec run duel -Player "$build/Windows/RTS_Demo.exe" -Seed $seed -Commit $commit -Output $out
if ($LASTEXITCODE) { throw '独立包复验未完成。' }
python -B -X utf8 scripts/windows_duel.py $out --seed $seed --commit $commit --build "$build/build.json"
```

每次运行要指定新目录。启动脚本附加 `-atlasDuelEvidence <新绝对目录>`，在隐藏窗口中使用正常图形设备，记录两局后退出。验证逻辑从第 0 刻起只读比赛数据。它通过面板拾取和 UI Toolkit 提交事件操作按钮，切换队伍、缩放、暂停和倍速，在结算页更改后取消种子草稿，再用原配置重开。每局最多观察 216,000 刻。两局结束且自检通过时退出码为 0，异常为 2，达到上限仍未决为 3。

## 查看原图和账目

- `request.json`、`result.json` 和 `player.log` 保留启动参数、程序文件摘要、进程和退出信息。对比两个随机种子的实机记录时，确认 `evidence/report.json` 的构建标识 `Build` 一致。
- `evidence/1-*.png` 和 `2-*.png` 分别是首局和再战的原图。打开 `opening`、`mining`、`battle`、`core`、`victory` 可检查开局、双方采矿后、双方出现战损后、指挥核心受击后和结算的画面。隐藏窗口可能略过常规相机绘制，验证模式会向同一主相机提交 URP 渲染请求，由原观战面板绘制界面，最后读取同一张原尺寸纹理。
- `report.json` 中的 `Matches` 包含两局开局、地图坐标指纹、席位账目和核心生命变化。`Events` 按帧记录操作与截图。每张图的 `Tick` 是帧末模拟刻，`HudTick` 和 `Clock` 是界面采样刻和实际时钟。观战界面在当帧模拟推进之前取样，所以两者在运行中可能略有差别。结算时必须一致。
- 离线脚本检查原图摘要和可读性、控件顺序与两局结果。传入 `--reference` 时，还会对比普通对局的采矿和战果，核对普通观战与固定批量的逐刻对照结果，以及同一份测试报告里七张战斗记录表的文件摘要。省略该参数仅核对独立包记录。反例测试在临时副本上运行，原件不变。

## 从一次核心命中查回当时的选择

1. 从 `coreHits.csv` 取弹号，到 `shots.csv` 对照发射时瞄准的目标和碰撞时实际受伤的目标。按同一座核心、同一刻汇总实际伤害，与 `cores.csv` 和实机记录中的生命变化核对。再从 `units.csv` 查射手身份，从 `losses.csv` 确认最后一座核心被毁的时刻。结算时仍在飞行的炮弹没有命中记录。
2. 按射手和席位，在 `orders.csv` 查发射当刻或此前最近一次任务。留意同一移动指令可能沿用到新任务，不能只查新写入的指令。该表保留决策前、后的真实移动指令。
3. 用决策刻、席位、成员和候选序号（`tick,seat,id,n`）在 `options.csv` 查选中的动作和其他候选。这里的目标是当时拟定的目的地，实际移动指令可能只指向绕行时的中间路点。脚本逐刻读取全部候选，检查每一次选择对应的动作、目标情报和可用性。
