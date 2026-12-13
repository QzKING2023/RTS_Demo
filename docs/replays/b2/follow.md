# 自由跟随与识别撤销

[#57](https://github.com/QzKING2023/RTS_Demo/issues/57) · [单击和环绕](selection.md) · [连续缩放](zoom.md) · [动作姿态](../../unit-appearances.md)

## 观战操作

全图首击只选中，白色角标指向该实例。双击同一对象转到近景，角标变为能源强调色并增加四个向内的箭头。H 隐藏整套标记。跟随中左拖环绕，滚轮和机位按钮改变距离。拉回时沿原方向看对象的当前位置。右拖、中拖、WASD、方向键或 Esc 放开跟随。选择其他目标、在全图点空地进入战术视角或定位获准事件也会放开。近景、战术与过渡视角点空地保留当前选择和跟随。解除跟随后左拖围绕留下的地点旋转。全图放开后再拉近，从地图中心开始。

`StrategicZoomController.FollowedUnit` 是本局跟随实例，未跟随时为 `Entity.Null`。它始终等于当前有效选择或为空。`UnitMotionSystem.Observed` 在每次固定提交和暂停切队后触发资格复核。只有同一实例仍然获准且识别连续时才保留。局部取景失联时保留最后一次获准的静态构图，之后不再读取该单位的位置或朝向。全图失联则清除返回点。重开清除整个选择。

## 受控开场

```csharp
using var duel = new FixedEngagement();
duel.LaunchRoute((111, new int2(34, 12), new int2(37, 12)), observer: 0,
    other: (111, new int2(36, 11), new int2(33, 11)), allied: true);
yield return null;
// 通过 SpectatorInput 在画面中双击 duel.Left。
duel.Step(.5f);
yield return null;
duel.Order(duel.Left, new int2(34, 12));
```

- 在 PlayMode 里运行。Twin Straits 4v4、种子 42、静态部署 16 个机动单位，额外预备队按陆地分配。沿用目录、开场编队、固定步系统和输入。单位按目录阵营加入起始编队，`Left` 对应席位 0，可选的 `Right` 默认席位 4，`allied: true` 使用席位 3。观察方默认全知，0、1 分别为两队。起点与目标使用格坐标。开场检查地形、净空和占用，后续路径由实际移动系统决定。
- 低空和高空可分别用 105、205。舰船、浅潜和深潜可分别用 114、104、120，在可通行的水域设置起终点。使用 `Order` 分段改变目标格。每次 `Step` 走一个固定步，参数控制采样相位。等待一个渲染帧再读表现。只移动规则实体，不手工改动渲染模型。
- 追踪模式在 `Select` 双击成功后选定默认模式。以 `CenterOnSelection` 接收的合法姿态为准。镜头在固定步组之后、HUD 和 ECS 表现之前的 `LateUpdate` 发布。水面上下的取景在 `Frame` 和 `ClearOrbit` 处理。两种扩展都沿用 `StopFollowing` 和资格复核，避免另存可恢复的目标。

## 评审回归

- `SpectatorChartsPlayModeTests.AuthorizedEventTakesOverBuildingFollowAt16By9` 和 `At16By10` 用 1600×900、1600×1000 的相机和同尺寸面板纹理。检查实际像素尺寸和 HUD 宽高比。Alpha 在暂停时双击己方建筑、滚轮往返、按 2、提交 HUD 全图按钮。检查未获准事件无法夺走跟随，向获准事件第 2 行发送 UI Toolkit 点击后再左拖，焦点保持在 (52, 36)。
- `UnitMotionPlayModeTests.PausedObserverKeepsOnlyContinuouslyAuthorizedMotionAndShots` 在半个 Tick 处切到 Bravo，对比己方姿态、动作和已飞离的效果。对方曾短暂失联，重新识别只显示当前获准的状态。另以 301 的呼吸周期检查镜头距离只受实体半径影响。

## 验证

**集成复验**　[整局与四域实拍](README.md#集成验证)在 `3d53f93` 修正了下述陆地序列的截图时序，现看 `Logs/B2/60/linebacker-000.png` 至 `054` 和同目录的 CSV。移动时每步在渲染前调用 `ZoomBy`，沿用下文的缩放增量与指令。Tick 54 暂停后另由 Input System 发送滚轮事件核对全图往返。以下保留首次采集条件。

Windows，Unity 6000.7.0f1，提交 `5fc0e9c`。启动编辑器前设 `RTS_FOLLOW_CAPTURE` 指向本机输出目录。本次用图形设备运行 PlayMode，游戏视口 640×480。Input System 虚拟设备发送鼠标和键盘事件，HUD 按钮接收 UI Toolkit 的提交事件。战场和 HUD 分开截帧。

- `SpectatorFollowPlayModeTests` 在全知下双击全图 111，连续 20 次在相邻 Tick 的中点核对可见模型和相机焦点，另查销毁和重开。队伍 0 下按上例开场，跟随 SimId 2。暂停左拖 (85, −35) 像素。Tick 1–12 每帧滚轮 −3，保持至 39，40–54 每帧 +3，42 前给出返程目标。36 时两辆 111 已在全图交错，54 时回到 X≈141.8 的原车。两条路径与相同开场和指令、无跟随的逐 Tick 摘要分别对照至 20、54。
- `linebacker-000.png` 到 `054` 和 CSV 连续记录构图。另用 111 对 111 的静态交战，队伍 0 在 Tick 15 跟随席位 4，16 失联，17 重新识别，中间不绘制。雷达、声呐分别由固定信号加相反的隐藏轨迹验证，逐帧比较相机矩阵。查看 `Radar` 和 `Sonar` 各 14 帧与 CSV。未跟随时屏幕坐标为 (−1,−1)。
- HUD 的 `FollowMarkerAndInputSurvivePlaybackChangesButNotARelaunch` 检查 `follow-brackets.png`、2 倍速、G/H、暂停、配置框屏蔽和重开。图表测试用获准和拒绝的事件检查建筑跟随。动作测试检查斩首。共 21 项 PlayMode 检查。输出在集成工作区 `Logs/B2/57/`，日志、命令和 XML 在 `Logs/B2/runs/5fc0e9c/57-PlayMode.*`。
