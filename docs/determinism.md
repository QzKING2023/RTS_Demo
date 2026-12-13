# 同版本逐 Tick 验证

## C0 对局入口与历史回放

默认混编四种人数的终局、审查修复和复验命令见 [C0 验收汇总](c0/README.md)。

从 C0-01（#71）开始，普通观战和批跑共用 `MatchLaunchConfig.CreateDefault(人数, 地图, 种子)`。每队可选 1 至 4 席。4v4 仍使用 72 × 52 地图和 32 对附加矿点。对局类型随配置复制、批跑换图换种子和 REMATCH 保留。在观战设置中选择人数会回到普通模式。

| 批跑记录的 Scenario | 入口 | 开局与用途 |
| --- | --- | --- |
| Ordinary | 默认配置，玩家基准场景名为 Normal4v4 | 每席一个核心。Atlas 和 Lattice 为 210 物质、720 能量。Amalgam 为 560 体量，无能量。 |
| Scale4v4 | `MatchLaunchConfig.CreateScale4v4()`，或在 4v4 批跑 JSON 中指定 `"Scenario":"Scale4v4"` | 从核心进行原规模增长。保留 840 物质、2880 能量、14 倍采集与发电、5 倍建造算力以及集中出击。 |
| Growth | [参数化增长](synthetic-scenarios.md) | 在规模规则上指定目标产量。 |
| Static、March 等 | [直接部署](synthetic-scenarios.md) | 按请求生成机动单位，使用场景命令。 |

批跑账本 v2 在每条记录及两份 CSV 中写入 Scenario。读取 v1 账本时标为 Legacy，原文件保持不变。旧版未记录场景，须结合提交、配置与原实验目的解释。普通 4v4 的发布门槛见[基准说明](benchmark.md#boundaries-and-units)，规模与合成证据单列。

**首个差异在 Tick 0。** 对 `c07917d` 的 Twin Straits、种子 42，旧入口的 4v4 Atlas 已有 840 物质，普通 1v1 至 3v3 为 210。旧版按人数选择了规模规则。C0 普通 4v4 的同席起始物质为 210。EditMode `MatchModeTests` 另以同库存、同一座采集器和发电设施、同一名指挥官施工六个 Tick。四种普通人数均取得 0.8 物质、2.4 能量、1/15 进度。显式 Scale4v4 取得 11.2 物质、33.6 能量、1/3 进度。隐蔽对照仅改变未被发现的敌军增援，队友无生产，逐 Tick 核对侦察单位的目的地与位置。

**旧版覆盖迁移。** [B1](replays/mixed-spectator/README.md)、[B2](replays/b2/README.md) 与 [B3](replays/b3/README.md) 记录仍对应各自提交。`MixedSpectatorPlayModeTests` 现在显式使用 Scale4v4，保留 Tick 600 跟随 111、Tick 4200 集群、镜头切换、双向交火、复盘和重开检查。原 `RTS_B1_MATCH=1` 仍选择完整规模回放。截图前缀改为 Scale4v4。`StageDiagnosticsTests` 的 480 Tick 并行任务覆盖和 `LargeMatchProductionTests` 的八席存活、三阵营、至少 3,000 个存活机动单位、连续 60 秒双向交火及随后斩首也使用该场景。上述检查不会给普通对局指定部队数、固定时刻、胜方或终局 Tick。

## 同版本模拟对照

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
