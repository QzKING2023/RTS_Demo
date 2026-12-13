# 自由环绕和单击选中

[#55](https://github.com/QzKING2023/RTS_Demo/issues/55) · [连续缩放](zoom.md)

## 手势与目标

在战场内按下并松开左键才判定点击。移动至少 5 屏幕像素后，本次手势转为环绕，回到原点松手也不会触发点击。全图不随拖动转向。右键、中键按下时先判定是否由界面消费。WASD 和方向键沿地面平移。

`StrategicZoomController.SelectedUnit` 保存本局 Entity。以当前观察方的 `SpectatorMotion.TryGetPose` 和 continuity 复核资格。首击只选中，0.4 秒内再点中同一实例才将该实例设为 `FollowedUnit`，时间按暂停时仍推进的实时时钟计算。拖动、点击空地、失去识别、销毁和重开均取消待定双击。即使两个显示帧之间短暂切到无权观察该单位的队伍再切回，原选择也失效。雷达方框、声呐圆环和阴影均不参与命中。

拾取沿当前投影反算的射线检查已绘制的模型部件、回退外观、工厂挂件和符号。前景符号重叠时取命中符号中离指针最近的中心，模型取地形未遮挡的最近交点，同分按较小的 SimId。环绕采用选中实例当时的位置，近景按底盘半径取景，沿视线检查坡道、断崖和已识别建筑。H 随 HUD 隐藏白色描边角标，G 不改变角标颜色。

## 复现

Windows，Unity 6000.7.0f1，代码 `724949d`。启动编辑器前设置 `RTS_PICK_CAPTURE` 到本机输出目录。使用带图形设备的 PlayMode Test Runner，输入由虚拟鼠标和键盘的 Input System 事件驱动。下列记录来自 640×480 的游戏视口。

- `CoastPlayModeTests.MapClickAndShortcutsWorkAtPauseAndRespectTheSetupDialog` 在 Spectator 的 Twin Straits 默认 1v1、种子 42、暂停、队伍 0 下，先在水面 (56, 46) 按住、移动 15 像素并返回松开，再单击同一点。只有最后一次释放才进入战术视角。
- `SpectatorSelectionPlayModeTests` 沿用 FixedEngagement 静态 4v4、种子 42、暂停在 Tick 0。席位 0 和 4 各一辆 111，选中 SimId 分别为 9、14。建筑是席位 1 的 201，SimId 为 2。全知下依次检查全图、0.54 过渡、战术和近景。对照 `selection.csv` 的帧号、缩放值、屏幕坐标和实例编号与 `pick-缩放值-实例编号.png`。全图三次点击保持相同构图，战场截帧不包含独立的 HUD。
- 队伍 0 选中 9 后左拖 (105, 70) 像素。把对方隐藏的中央母核移到相机处，比较 `orbit.png` 和 `orbit-hidden.png`，两帧 SHA-256 相同。切全知后，`orbit-identified.png` 显示相机抬高避开建筑。另测了右拖、中拖、跨队切换、雷达和声呐，以及重开。
- `SpectatorHudPlayModeTests.SelectionBracketsTrackTheIdentifiedTargetAndHideWithTheHud` 在战术视角居中选择席位 4 的 111。检查 `brackets.png` 中 UI Toolkit 角标的中心、鼠标穿透、H 隐藏和暂停切换至队伍 0 后清除。

本次输出在集成工作区 `Logs/B2/55/`，Unity 日志及 XML 在 `Logs/B2/runs/724949d/55-PlayMode.*`。
