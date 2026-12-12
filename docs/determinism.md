# 同版本逐 Tick 验证

混编 4v4 的真实相机、HUD、自然对局与复盘请使用 [B1 PlayMode 对照](replays/mixed-spectator/README.md)。

四域空间规则请使用 [B0-13 复跑命令和首差记录](replays/space-parity/README.md)，其中包含本页的规则对照、观战与批跑入口、受控交错、潜航绕行、高度资格和旧版事件比较。

在仓库根目录用 PowerShell 单独运行 EditMode。关闭此工作树的编辑器，保留 NUnit XML 与日志。此检查不采集性能样本。

```powershell
$editor = 'D:/Unity/Engine/6000.7.0f1/Editor/Unity.exe'
$filter = 'SimulationOptimizationParityTests;StreamingEconomyTests;EnergyStallTests;AtlasRosterAndUniversalFactoryTests;LatticeNetworkEconomyTests;AmalgamSimulationTests;AssassinationMatchTests'
New-Item -ItemType Directory -Force Logs | Out-Null
git rev-parse HEAD
$p = Start-Process -WindowStyle Hidden -Wait -PassThru $editor -ArgumentList "-projectPath `"$pwd`" -batchmode -nographics -runTests -testPlatform EditMode -testFilter $filter -testResults `"$pwd/Logs/parity.xml`" -logFile `"$pwd/Logs/parity.log`""
if ($p.ExitCode -ne 0) { throw "Unity exited $($p.ExitCode)" }
[xml]$report = Get-Content Logs/parity.xml -Raw
$report.'test-run' | Select-Object result,total,passed,failed,skipped
```

只运行逐 Tick 对照时，将 `$filter` 设为 `SimulationOptimizationParityTests`。同次运行内，按 SimId 遍历实体，读取固定步结束时的公开模拟字段和有序缓冲区。每类独立计算 64 位摘要。首次不一致会显示 Tick、类别和两端的摘要，额外或缺失的 Tick 会单独报告。受控移动命令在第 3 Tick 分歧。

- 混编小地图使用相同种子和相反的分配顺序逐步对照，直到斩首。
- Twin Straits 默认 1v1、种子 42 使用批量入口建立参考轨迹，再用观战入口的固定步系统组以 60 Hz 合成帧推进至结算。1× 和 4× 使用当前工作线程数，2× 设为零个工作线程，随后恢复。固定步追赶和批量逐步调度都需复现完整轨迹。
- 此处不启动渲染器。哈希排除实体地址、墙钟、视觉和 UI，也不反映私有 AI 缓存。诊断面板另行验证。
- 按 ADR-0005，跨版本按完整过滤器中的经济、消耗、阵营机制和斩首受控判例核对规则。移动或 AI 调整引起的差异须另行验证并记录原因。
