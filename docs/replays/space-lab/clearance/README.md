# B0-12 空中与水下净空试验

Unity 6000.7.0f1 打开 [SpaceLab.unity](../../../../Assets/Scenes/SpaceLab.unity)，进入 Play。上方选判例，右下切换单个试验条件，以相同输入重放至当前 Tick。Key tick 暂停在参考时刻，Finish 从头跑至到达或首次停步，Min below 重放至这段实际轨迹中下方余量最低的首个 Tick。Replay 从零开始运行，Reset defaults 清除当前判例的选项并返回 Tick 0。Spawn 单独查看 Tick 0。基础操作见[场景说明](../README.md)。

## 如何读图

固定蓝图，无随机数、AI 或交火。每格 4，海底、浅滩、水面、平原、高地标高依次为 0、2、3、4、6。席位 0 用 Atlas 101 及下表单位，席位 4 用 Lattice 201，指挥核心静止。仅跟踪试验单位。每次装载用本地目录副本，正式配置不变。

- Plan 的青色、绿色分别为主单位和同伴。圆圈为真实水平半径，实线连接逐 Tick 已提交位置，虚线为直达方向。斜线格表示主单位在格心无法落位，不能用格心结果推断整格或边上每一点。Section 只画当前 Z 切面，绕行中另一行的障碍和偏离此切面的同伴不会投影到这里。
- TRACK 记录实际轨迹到当前 Tick 为止的最低下方余量，取 UnitPlacement.At 的 AvailableBelow 减去下方要求。DIRECT 独立地按速度每步向 +X 取样，金色箭头为直达样本中的最低余量位置，包含首次拒绝之后的假设位置。红叉为逐段 UnitPlacement.Sweep 首次拒绝所报的 XZ。飞行报告障碍接触点，潜航报告临界中心。First hold 是收到移动指令后实际位置首次不变的 Tick。
- 侧视金线为身体外要求的上下界，黑线为模拟中心。身体和读数取同一个已提交 Tick，不插值。所有数值均为试验值。

## 路线与复验

| 输入与单变量对照 | 实测结果 |
| --- | --- |
| Flight，16 × 3，[沿用 #33](../../flight/README.md) 的同一路线，105、121 一起从 (6,6) 飞向 (58,6)，速度 7.5 | [T80 俯视](coast-plan.png)与[侧视](coast-side.png)可见 Y 6.5、9。105 的 Y 从 4.5 升至 7.5，121 保持 9。T208 同时到达，最低下方余量 0.70、2.50。105 首次最低在 T72 (24,6)。高地上两机间余量 0.60。 |
| Flight，只把 105 下方要求从 0.2 提至 1.1 | [T22](coast-hold-side.png) 报 FlightClearance (12,6)，实际中心停在 (11.25,6)。继续假设直飞至第 72 步才取到最低余量 −0.20。 |
| Channel，9 × 5，104 从 (6,6) 到 (30,6)，速度 30，半径与体高均 0.5，上下要求 0.125 / 0.25 | [浅潜 T10](minimum-side.png) 在 (16,6) 恰剩 0，[T24 到达](shortcut-plan.png)。只选 Deep 后[经 Z=18 绕行，T45 到达](bypass-plan.png)，实际最小下方余量 0.75。 |
| 保持 Deep，添加 Closed | [T45 仍在起点](closed-plan.png)，T1 已停步。直达第 8 步在 (13,6) 报 DiveDepth，第 10 步在 (16,6) 余量 −1.25。 |
| 保持 Closed，关闭 Deep 后可过。只点 +0.01 把下方要求增至 0.26 | [T10 对照](bed-side.png)，直达在 (15.48,6) 报 DiveBed，最低余量 −0.01。 |
| Shoal，7 × 1，[沿用 #34](../../../dive-placement.md)，104 从 (6,2) 到 (22,2)，下方要求 0，其他尺寸同 Channel | 浅潜 T16 到达。Deep 下 T1 原地停步。[第 4 步俯视](shoal-plan.png)与[侧视](shoal-side.png)显示 (9,2) 报 DiveDepth，第 6 步在 (12,2) 余量 −1。保留 Deep，只选 Flat bed，T16 到达。 |

## 同域占位

复用 [LayeredOccupancyTests](../../../../Assets/RtsDemo/Tests/EditMode/LayeredOccupancyTests.cs) 的双单位与 108 编制。16 × 8 格，首尾列平原，其余深水。两单位从同一锚点 (26,14) 出生。Spawn 查看实际开局，关闭时将两单位放至 (22,14)、(24,14)，前者以速度 120 向 (26,14) 移动一个 Tick。红叉取相对于第二单位初始位置的 UnitOccupancy.Sweep 结果，实际停步和避让取固定步提交位置。

| 编制 | 缺省异层 | Same，同兵种 | Tight，只改一侧净空 |
| --- | --- | --- | --- |
| Air pair，105 / 121 | [余量 3.60，通过](AirPair-pass-side.png) | [前者 X≈22.80，后者避至 28](AirPair-same-plan.png) | [121 下方要求 4，余量 −0.20，X≈22.50](AirPair-tight-side.png) |
| Dive pair，104 / 120 | [余量 0.30，通过](DivePair-pass-side.png) | [X≈22.50，未穿越](DivePair-same-plan.png) | [104 下方要求 0.7，余量 −0.20，X≈22.35](DivePair-tight-side.png) |

异层余量扣除两侧要求，同层显示水平余量。Spawn 下两组均只有缺省异层共享锚点，受阻时[第二单位移至 (26,10)](DivePair-spawn-plan.png)。

## 回归入口

PlayMode 的 SpaceLabSceneTests 在图形设备上输出 1600 × 900 PNG 到 Logs/SpaceLab。EditMode 运行 SpaceLabTests、FlightPlacementTests、DivePlacementTests、DiveRouteTests、LayeredOccupancyTests、TeamIntelTests、IntelPresentationTests。SpaceLabTests 比对有无同步试验时正式批跑开局 12 Tick 的 TickDigest 和源目录 104 序列化数据。正式观战与批跑程序集不引用 SpaceLab。完整对局验证另见[同版重放](../../space-parity/README.md)。
