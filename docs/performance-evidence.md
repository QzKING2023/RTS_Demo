# #27 基准证据与 Spec B 候选

## 复算与验收边界

在参考机上一次只运行一个 Unity 进程。按 [Windows 基准流程](benchmark.md) 构建和串行跑完整矩阵。保留每组的 run.json、report.json、player.log 和窗口外截图。用同一提交的完整 EditMode 和 PlayMode XML 生成检查结果。下面的命令只读取现有样本并重算统计。

```powershell
$rev = git rev-parse HEAD # 必须是实际受测提交
$id = $rev.Substring(0,7)
$base = 'Builds/spec17'
$dir = "$base/$id/analysis"
$matrix = 'Builds/matrix/full'
python -B -m unittest discover -s scripts
python -B scripts/evidence.py --revision $rev --out $dir --edit "$base/tests/$id-EditMode.xml" --play "$base/tests/$id-PlayMode.xml"
python -B scripts/benchmark.py full --out $matrix --report-only --checks "$dir/checks.json"
python -B scripts/evidence.py --revision $rev --out $dir --matrix $matrix
```

- 先核对 Unity 退出码、日志和 XML 来源。XML 不含 Git 身份，revision 由操作者提供。checks.json 要求两个平台的实跑数、发现数、通过数一致，并查找四个逐 Tick 判例。若有分歧，在 XML 的 failure/message 中查看首个 Tick 和类别。受控差异预期出现在 Tick 3。
- 七个边界分别查 MapGeneration / MapQuery、SimulationOptimizationParity / StageDiagnostics、StreamingEconomy / 三阵营与斩首、Atlas / MixedAutonomousMatch（1v1 至 4v4）、MatchEntryParity / BatchMatchRunner、BenchmarkLayout / SpectatorHudPlayMode，以及独立包的退出记录、双分辨率实战与截图。逐 Tick 倍率回放覆盖 1v1 至结算，诊断开关覆盖 4v4 前 480 Tick，采集区间 11–470。入口事件与胜负另由 MatchEntryParity 检查。详见[一致性说明](determinism.md)。
- 以 summary.md 的阻断项、comparison.csv 的逐指标中位数与原始记录判定。evidence.json 的 coverage 单列其他提交。runs 保留正常对局和诊断样本的逐次数据，包含尚未凑齐三次的组。slowest 与 atSlowestMs 按同一 Tick 或 Frame 连接，peak 为阶段自身峰值所在编号。诊断时间存在嵌套和并发，不能相加。单个样本或分析脚本正常退出都不足以证明验收通过。
- 复核新增目标时分别看 3,600 的 P95/P99、6,000 的 P95、10,000 挑战的 P95，以及 3,600 ×4 和 6,000 ×2 的倍率与 P95。零分配仅报告可用的主线程口径。无效、缺样、不可比组不能推断性能。诊断开销用相同负载与种子的 Timing 对照。批跑另核对每场释放、内存趋势及吞吐量。

## 分阶段实测，独立于最终集成验收

参考机 Windows 11 26200，Core Ultra 9 275HX，32,212 MB，RTX 5070 Laptop，D3D12，Unity 6000.7.0f1。下列单次观察均为 2560×1600、Twin Straits、种子 42、Sweep、关闭垂直同步与帧率上限。原始目录相对 Builds/spec17。复算这五份报告可用

```powershell
$files = (Get-ChildItem Builds/spec17/3fa879d/speed*/report.json,Builds/spec17/f91af80/*/report.json).FullName
python -B scripts/evidence.py --out Temp/pilot --diagnostic @files
```

### 4× 时慢帧集中在同帧多步

3fa879d 的 speed1、speed2、speed4 均为 Normal4v4，目标下限 3,000。用该版独立包分别传入 `-benchmark4v4 -targetUnits 3000 -seed 42 -speed 1`、2、4，并按基准流程指定分辨率和独立输出目录。三次均为 Tick 3797–5596，实测机动单位最少 3,630、均值 3,693.58、最多 3,835，持续双向交火，在途弹体峰值 467。每行 1,800 步。耗时单位为 ms。

| 倍率 | 实秒 | 达成率 | 帧数 | 帧 P50 / P95 / P99 / Max | Tick 均值 / P50 / P95 / P99 / Max |
|---|---:|---:|---:|---|---|
| 1× | 60.003 | 99.99% | 18,654 | 2.32 / 7.23 / 17.24 / 25.21 | 6.42 / 3.72 / 15.54 / 18.44 / 21.54 |
| 2× | 30.008 | 99.97% | 5,209 | 3.58 / 17.44 / 21.63 / 61.78 | 6.77 / 4.09 / 16.17 / 18.77 / 23.83 |
| 4× | 15.057 | 99.62% | 1,027 | 13.22 / 27.21 / 45.82 / 62.83 | 6.22 / 3.63 / 14.89 / 17.61 / 20.94 |

4× 的 29 个超过 33.33 ms 的帧分别推进 4、5、6、7 步（12、7、7、3 帧）。对应 Tick 合计 1,117.40 ms，占这些帧 1,271.48 ms 的 87.9%。该样本慢帧主要花在模拟。2× 仅两帧超过 33.33 ms，模拟占 27.7%，余下成本无法从纯计时拆分。不能把慢帧都归于同一原因。

首版 15e4851 对应 #1 / #16 的旧报告（Builds/bench，文件本身无提交戳）中，1440 / 1600 帧 P95 为 6.65 / 6.49，最大 188.05 / 195.90。首版窗口包含截图，且起始条件和本次等工作量窗口不同。跨版不可比，无法据此算收益或证明尖峰原因。

### 行军中的移动、结算和经济

f91af80 的 Timing 与 Diagnostics 使用 `-scenario March -spawnUnits 3600 -targetUnits 3600 -duration 5`，后者追加 `-diagnostics`。均为 Tick 312–461，3,600 存活，每步 2,410–2,657 移动（诊断），无弹体。两次均属冒烟。开启诊断前后帧均值 2.310 → 1.881，P95 5.297 → 4.728。Tick 均值 3.169 → 3.099，P95 3.670 → 3.534。单次差值为负，不能断言诊断改善性能。

诊断 150 步中，LandCombat 均值 2.611，占 Tick 均值的 84%。其中 MovementAndConflicts 0.861、CombatResolution 0.748、PathAndFlow 0.192。最慢 Tick 348（3.930）的 Economy 达 1.079，较均值 0.466 多 0.613。移动峰值出现在 Tick 434。JobComplete 均值 0.505 包含主线程协助，JobOnWorkers 的 6.810 是并行累计。2,659 帧中最慢帧 5504（7.707）的 Presentation 为 0.442，自身峰值 3.502 出现在帧 7244。GPU 计时不可用，无法分离纯等待。这版尚无资源报告，GC、内存和流场命中率均未测。

## 建议的 Spec B 验证顺序

1. 先在实战和高密度行军复核移动冲突与交战结算。若耗时排序复现，优先评估共享通行数据、局部绕行及 Jobs + Burst。分开记录移动、路径、结算与 Complete 的 P95、每千单位 Tick 成本和缓存占用。现有样本未证明流场是首要瓶颈。
2. 对照 4× 追赶帧与 1× 同段慢 Tick，检查经济和战斗阶段周期性峰值。按 1,800 步比较 Tick P99、倍率达成率、帧 P99 和超预算帧中模拟占比，同时核对状态及经济判例，保持步数、精度与负载。
3. 单独复查 2× 慢帧和全图切换，取得 GPU 数据后再判断表现更新和插值的优先级。看固定视角与连续缩放的帧 P95/P99、HUD 和终局截图。无批量释放或写盘瓶颈证据前，暂缓异步存档改造。

## 8ca01bc 集成实测（按时间预算停止）

受测版本 8ca01bcf1e672d10eb6672bd36be4552542ce63a。Windows 参考机，接通电源，Unity 6000.7.0f1。EditMode 468/468、PlayMode 16/16、Python 15/15。实测保留在 Builds/spec17/8ca01bc/analysis 和 Builds/matrix/full。共完成 32 组，每组三次，21 组达标、8 组仅观察、2 组分配计数不可用、1 组性能未达标。另 283 组未完成。6,000 单位 Ramp 的首轮中断，不计入结果。没有可比版本基线。

种子 42 的正常 4v4 两种分辨率均连续交战 60 秒，最低 3,632 机动单位。1600p、1440p 各三轮的帧 P95 中位数分别为 7.13、6.79 ms。修复 HUD 字形损坏后，18 张截图通过按钮与数字像素检查。此前出现字形异常或输入干扰的轮次已隔离。

1600p 种子 42，静止 3,600、6,000、10,000 的 P95 分别为 3.24、5.34、8.64 ms。3,600 交战 4× 的 P95 为 6.48 ms，倍率达成率 100.01%。同规模密集晶格 1× 的 P95 为 14.24 ms，高于 8.33 ms。优先复查晶格场景的拓扑、经济和表现开销，当前数据不能确定具体成因。开发构建行军 3,600 的 1,800 Tick 主线程 GC.Alloc 事件为零，发布版计数器与 GPU 数据不可用。未覆盖的组合不推断通过。#17 和 #27 尚未达到原定完整验收条件。
