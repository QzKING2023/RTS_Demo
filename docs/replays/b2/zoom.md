# Twin Straits 连续缩放

[#54](https://github.com/QzKING2023/RTS_Demo/issues/54) · [ADR-0010](../../adr/0010-continuous-spectator-projection.md)

## 当前画面

- 从 Spectator 的主相机取得 `StrategicZoomController`。调用 `SetView` 或 `SetZoom` 后可立即用同一相机的 `WorldToScreenPoint` 投影。取反向射线用控制器的 `ScreenPointToRay`，它会处理过渡中的虚拟视点。鼠标坐标以屏幕左下为原点，先用 `OnBattlefield` 排除相机画幅外、HUD 和配置框拦截的输入。
- `FocusPoint` 是显式取景后的三维焦点。`FocusLocation` 记住地图 XZ。向全图拉远时三维焦点逐渐移到地图中心，记忆位置保留。滚轮每格变化 0.025，允许小数输入。连续 34 格可以从近景到达全图，反向亦然。1、2、3 分别对应 1、0.62、0.15，只有完全到达时 `CurrentView` 才返回该机位。
- 识别符号与模型共用对象。用 `UnitLayerLinks.IconEntity` 取得符号，先检查 `UnitVisualParams.Value.x`，再投影 `LocalToWorld` 的位置与网格边缘。符号在靠前的平面绘制，深度仅用于渲染。目标资格由当前观察方获准的身份决定，雷达和声呐位置不代表可选对象。

本次沿用统一的模型与符号混合权重。符号在投影后的标称高度为 28 像素。不同深度的模型可能在同一缩放值下呈现不同大小，垂直对齐的多个目标仍可能重叠。逐对象 LOD 和密集符号排布留待后续处理。

## 复现

Windows，Unity 6000.7.0f1。使用带图形设备的 Unity Test Runner，设置环境变量 `RTS_COAST_CAPTURE` 为本机输出目录后启动编辑器。保存同一次运行的 Git 提交号、XML 与日志。

| 测试 | 操作和证据 |
| --- | --- |
| EditMode · StrategicZoomAndTacticalIconTests | 距地图边缘两单位，按 0.001 逐步往返。1,700 个样本检查投影位置、邻域尺度和射线回投误差。 |
| PlayMode · CoastPlayModeTests | Spectator 入口，Twin Straits 默认 1v1，种子 42，Atlas 席位 0、4。暂停，全知。岸线 (29,46)、坡道 (14,62)、边界 (2,2) 各走近景 → 全图 → 近景。1600×900、1280×800 各三组，每组 69 帧。查看 `path-*.jpg` 及对应 CSV，最后一列为世界 X 轴正向一个单位的像素宽度。单独在队伍 0 视角以 Input System 发送鼠标、键盘事件和 HUD 按钮提交，检查静止、反向、界面滚动与暂停。 |
| PlayMode · EngagementViewPlayModeTests | FixedEngagement 静态 4v4，席位 0 的 111 使用模型，席位 4 的 214 使用回退外观。`handoff-*.png` 从 0.64 到 0.44 再返回，每帧 0.02。另查队伍 0 的 `map-markers-*.png`。同一对手双方均使用回退时，对照固定全图和往返取景的 TickDigest，覆盖 Tick 0–30，15 时另查三种机位。 |
| PlayMode · SpectatorHudPlayModeTests.CleanViewHidesHudAndSymbolsWithoutChangingThePausedView | H 开启后顺序取景 0.46、0.54、0.58、0.54、0.46，符号始终隐藏。 |
