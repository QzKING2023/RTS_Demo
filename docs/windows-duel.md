# 在 Windows 上复核 Atlas 普通对局和原配置重开

**默认只核对已存报告。** 伊西斯火山口湾 2v2 种子 17 已通过[同一候选包的首局及重开核对](atlas-specs/windows-delivery.md)。其他七种配置尚未在此包验证。独立包普通观战不会自动退出。只有设计者明确指定一次 Windows 实机复验、已按[统一时限](agents/spec-budget.md)登记 `duel` 且估时足够，才按指定规模和种子执行。

| 每队席位数 | 原图 | 参战席位 |
| --- | --- | --- |
| 1 | 天狼星峡湾 | 甲队 S1，乙队 S5 |
| 2 | 伊西斯火山口湾 | 甲队 S1、S2，乙队 S5、S6 |
| 3 | 交火运河 | 甲队 S1 至 S3，乙队 S5 至 S7 |
| 4 | 西顿地峡 | 甲队 S1 至 S4，乙队 S5 至 S8 |

各席均使用 Atlas 普通开局。正式种子为 17 和 73。启动脚本用 `-Scale` 指定每队席位数，传给独立包的多人参数是 `-atlasSeatsPerTeam`。规模省略时沿用天狼星峡湾单挑。

## 固定候选包

若本次专项确实需要一次构建，须在接单时一并登记 `build`。仅在定稿、工作区干净且时间足够时运行 `python -B -X utf8 scripts/spec_budget.py $spec run build -Candidate`。构建脚本会在 `Builds/Candidates/` 下新建目录，内含 `build.json` 和非开发版 `Windows/`。按全长提交号、构建标识和每个文件的相对路径与摘要核对。移动时保留完整目录，记录写在 `Windows/` 外。重新构建后即使提交相同，也不能沿用前一个包的场次。

## 复验

在仓库根目录使用 PowerShell 7。`$spec` 为已登记的规格，`$scale` 和 `$seed` 为获准的一种规模和一个种子，`$build` 指向含 `build.json` 的目录，`$out` 指向新的记录目录。下列命令分时使用。离线核对只读已有结果，使用 Python 3.10 以上及 Pillow，所用时间也计入验证上限。

```powershell
$commit = (Get-Content -Raw "$build/build.json" | ConvertFrom-Json).commit
python -B -X utf8 scripts/spec_budget.py $spec run duel -Player "$build/Windows/RTS_Demo.exe" -Scale $scale -Seed $seed -Commit $commit -Output $out
if ($LASTEXITCODE) { throw '独立包复验未完成。' }
python -B -X utf8 scripts/windows_duel.py $out --scale $scale --seed $seed --commit $commit --build "$build/build.json"
```

每次运行要指定新目录。启动脚本附加 `-atlasDuelEvidence <新绝对目录>`，在隐藏窗口中使用正常图形设备，记录两局后退出。验证逻辑从第 0 刻起只读比赛数据。它通过面板拾取和 UI Toolkit 提交事件操作按钮，切换队伍、缩放、暂停和倍速，在结算页更改后取消种子草稿，再用原配置重开。每局最多观察 216,000 刻。两局结束且自检通过时退出码为 0，异常为 2，达到上限仍未决为 3。

## 查看原图和账目

- 多人记录默认核对协作版本 7。只读[第七份规格的旧候选包](atlas-specs/windows-delivery.md)时，在上面的离线核对命令末尾加 `--support-version 6`，沿用原构建清单、提交和两局记录。两个版本的结果分别保留。
- `request.json`、`result.json` 和 `player.log` 保留启动参数、文件摘要、进程和退出信息。候选包启动前和退出后均与原清单比对。`evidence/report.json` 的 `Build` 来自实机。旧版单挑记录可按原格式核对，不能计入新包验收。
- `evidence/1-*.png` 和 `2-*.png` 分别是首局和再战的原图。打开 `opening`、`mining`、`battle`、`core`、`victory` 可检查开局、采矿进度、双方战损、指挥核心受击和结算画面。`FocusSeat` 为受击时镜头所对席位，从零起算。隐藏窗口可能略过常规相机绘制，验证模式会向同一主相机提交 URP 渲染请求，由原观战面板绘制界面，最后读取同一张原尺寸纹理。
- `report.json` 中的 `Matches` 包含两局开局、地图坐标指纹、席位账目和核心生命变化。`Events` 按帧记录操作与截图。每张图的 `Tick` 是帧末模拟刻，`HudTick` 和 `Clock` 是界面采样刻和实际时钟。观战界面在当帧模拟推进之前取样，所以两者在运行中可能略有差别。结算时必须一致。
- 多人对局按席位记录首次采矿、首分钟内首次观察到生命降低、首次造成伤害和首次损失。开局遭袭或未及时采矿要另查原因。直接阵亡可能没有受损采样，要结合 `FirstLoss`。出局当刻检查指挥核心的残骸，`WreckTick` 应等于 `Eliminated`。以后即使残骸被回收，也应保留这两个时刻。胜方允许有席位提前出局，败方最后一席出局应与正式结算在同一刻。
- 传入 `--reference` 才核对同一提交的普通观战和固定批量结果。单挑沿用原记录目录与七张战斗表的文件摘要。多人指定[多人对照](atlas-specs/allied-replay.md)的 `records/` 目录，保留上级的 `run.json` 和 `allies.xml`。脚本核对两条编辑器入口的逐刻摘要，再与独立包逐席核对出生点、采矿、战损、交付、核心生命变化及整局发射数和胜负。缺少对照时只能说明独立包记录本身是否一致。重复开局不增加验收场次。

### 如何看攻坚记录

本次构建增加以下逐席字段。读取发生在本刻模拟结算之后，只用于指定输出目录的实机复验。正式战报依旧按原有规则结算。

- `FactoryOrders` 包括生产和母厂升级。按 `Id` 查订单，`Factory` 是实际生产者的实例号，也可能是直接生产工程兵的指挥官。`Start` 是首次进入订单表的时刻，`End` 是完成或取消时刻，未结束时为零。`Status` 区分活动、暂停、完成或取消。`Mass` 和 `Energy` 是订单账面累计投入，转产时可能含沿用进度，不能直接把所有订单相加当作总支出。`BlockedTicks` 是结算后出口受阻的记录刻数。`ExperimentalBuilt` 来自席位战报，与实验级巨像（122）的完成订单数核对。
- `CoreAttacks` 按射手、任务原因、进攻轮次和集火位置归并。先读实际生效的集火命令，核对射手本刻是否重新装填、目标是否为相应位置上的敌方核心。只统计结算后还可核实的开火。`FirstOrder` 是首次观察到该命令的时刻。`FirstFire`、`LastFire`、`Fires` 是本组首次、末次开火时刻及总次数，`FirstTarget` 为首次开火指向的核心实例。没有观察到开火时保留零。时间跨度内不保证持续集火。拦截、溅射与伤害归属须另查逐弹记录。
- `AssistanceEvents` 保留求援、接受、已在现场、到场和撤回。按队伍和请求号串联，接受时核对派出成员与当时留守人数。仅有答应支援的记录不能证明已经到达。`MassStallTicks` 和 `EnergyStallTicks` 分别来自本席的物质受限和缺电账目，两者可能重叠。
- 在上述离线命令末尾加 `--assaults` 可要求报告必须含这些字段。两局的逐席记录须一致。独立包的两次观战不能代替同一版本下普通观战与固定批量入口的逐刻状态对照。

## 从单挑中的一次核心命中查回当时的选择

1. 从 `coreHits.csv` 取弹号，到 `shots.csv` 对照发射时瞄准的目标和碰撞时实际受伤的目标。按同一座核心、同一刻汇总实际伤害，与 `cores.csv` 和实机记录中的生命变化核对。再从 `units.csv` 查射手身份，从 `losses.csv` 确认最后一座核心被毁的时刻。结算时仍在飞行的炮弹没有命中记录。
2. 按射手和席位，在 `orders.csv` 查发射当刻或此前最近一次任务。留意同一移动指令可能沿用到新任务，不能只查新写入的指令。该表保留决策前、后的真实移动指令。
3. 用决策刻、席位、成员和候选序号（`tick,seat,id,n`）在 `options.csv` 查选中的动作和其他候选。这里的目标是当时拟定的目的地，实际移动指令可能只指向绕行时的中间路点。脚本逐刻读取全部候选，检查每一次选择对应的动作、目标情报和可用性。
