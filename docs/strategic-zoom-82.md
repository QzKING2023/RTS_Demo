# 01-02 普通滚轮缩放验证

2026-12-13，Unity 6000.7.0f1，Windows 编辑器批处理，规格 [#80](https://github.com/QzKING2023/RTS_Demo/issues/80)，子票 [#82](https://github.com/QzKING2023/RTS_Demo/issues/82)。本轮以观察中心为准。

[CoastPlayModeTests](../Assets/RtsDemo/Tests/PlayMode/CoastPlayModeTests.cs) 加载 Spectator，使用默认 1v1、种子 42。岸边、坡道、悬崖、基地的固定机位检查中，普通近景和战术俯角分别落在 55° 和 65° 的 ±0.1° 内。全图恢复初始相机及投影矩阵。保持原焦点视野尺寸和 40° 透视视场角。前后排辨识度留给独立包人工评审。

通过 Input System 每帧输入一格，近景至全图和返回各 34 格，最后一格后可见中间画面。另从战术机位对准海面 (56, 3, 46)，连续三帧各拉近三格，再反向半格。观察固定世界点沿 X 轴一单位的投影宽度。五档均在反向输入当帧缩小，之后单调收稳，额外等待 0.21 秒后宽度不变。表中记录从处理反向输入的帧至首次精确到达目标的未缩放时间。

| 播放速度 | 暂停 | 0.5× | 1× | 2× | 4× |
| --- | ---: | ---: | ---: | ---: | ---: |
| 收稳时间（秒） | 0.1191 | 0.1199 | 0.1187 | 0.1189 | 0.1193 |

Unity Test Runner 的 PlayMode 筛选器为 `CoastPlayModeTests;SpectatorSelectionPlayModeTests;SpectatorFollowPlayModeTests;DartPlayModeTests.WheelRoundTrip`，17/17 通过。EditMode 筛选器为 `StrategicZoomAndTacticalIconTests`，18/18 通过。指针落点、完整全图退出跟随和独立包体验由后续子票验证。
