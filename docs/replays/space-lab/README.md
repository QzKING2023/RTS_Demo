# B0-11 空间调试场景

飞行、水道、双单位交错和出生占位的重放与图证见 [B0-12 净空试验](clearance/README.md)。

Unity 6000.7.0f1 打开 [SpaceLab.unity](../../../Assets/Scenes/SpaceLab.unity)，进入 Play，初始暂停。点击 Run 以每秒 30 Tick 推进，Pause 暂停，+1 tick 暂停并推进一次。Ramp midpoint 重放至第 160 Tick。切换 Plan XZ 与 Section XY 只改变投影。侧视取当前 Z，纵向放大两倍，坐标仍为世界单位。

点击右侧加减号改变平原至高地的高差（0.5 至 5，步长 0.5），自动以相同指令重放至当前 Tick。Replay 用当前高差从头运行，到达目标时自动暂停。Reset defaults 恢复高差 2，暂停在第 0 Tick。离开场景时独立 ECS World、地图与目录 Blob 随之释放。

## 可复验输入

固定 13 × 8 格，格宽 4，无随机数。海底、浅滩、水面、平原、高地依次为 0、2、3、4、6。海底坡道沿 +X 从 X 12 延至 16，陆地坡道位于格 (8,4)，两侧是悬崖。席位 0 的 Atlas 101 从格 (6,4) 到 (10,4)，开局一次移动指令，世界坐标 (26,18) 到 (42,18)。席位 4 的 201 在格 (12,0)，满足开局条件，图中只跟踪 101。无 AI。

| 第 160 Tick，高差 | X / Z | 地表 Y | 模拟中心 Y | 画面中心 Y | 身体下界 / 上界 |
| --- | --- | --- | --- | --- | --- |
| 2 | 34 / 18 | 5 | 6.30 | 6.30 | 5 / 7.60 |
| 4 | 34 / 18 | 6 | 7.30 | 7.30 | 6 / 8.60 |

[俯视截图](ramp-plan.png)与[侧视截图](ramp-side.png)均为高差 2。青色圈示水平半径 1.30，黑线示中心。黄线标出身体外所需净空的边界，101 上下均要求 0，故与身体边界重合。坡面按中心处的地表支撑刚直的调试几何体，身体不随坡度倾斜。

## 复用与验证

- [SpaceTrial](../../../Assets/RtsDemo/SpaceLab/SpaceTrial.cs) 用 MatchSpawner、默认目录与 LandCombatSystem 提交每个固定步。Start、Goal 和 Center 定义路线，Ramp 生成试验蓝图。模拟读数取 UnitPose，简化几何与画面读数取同 Tick、同位置的 UnitPlacement.At，不插值。
- 在 Test Runner 运行 EditMode 的 SpaceLabTests 和 UnitPlacementTests，对照每次单步、坡道取样和到达位置。运行 PlayMode 的 [SpaceLabSceneTests](../../../Assets/RtsDemo/Tests/PlayMode/SpaceLabSceneTests.cs) 检查视角切换、调高、复位与再次进入。开启图形设备时 Capture 将 1600 × 900 的实际 Unity 面板保存到 Logs/SpaceLab/ramp-plan.png 和 Logs/SpaceLab/ramp-side.png。新增路线时，在 Seek 后以不同文件名前缀调用同一 Capture。
- [SpacePlot](../../../Assets/RtsDemo/SpaceLab/SpacePlot.cs) 用 UI Toolkit Painter2D 绘制调试投影。现场观战与批跑不引用 RtsDemo.SpaceLab，场景未加入正式构建列表。
