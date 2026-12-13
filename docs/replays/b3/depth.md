# 四域同框与水下识别

[#63](https://github.com/QzKING2023/RTS_Demo/issues/63) · Windows · Unity 6000.7.0f1 · 基线 588f56d · 复验代码 e089be1

全图先看水线下的倒三角，右边一个向下折角为浅潜，两个为深潜。上折角仍表示飞机。战术距离用引导线连接目标与水面。V 隐藏高度辅助，H 隐藏 HUD 与图标，G 统一识别色。陆地和水面无高度侧标，保留各自的 Ground 和 SeaSurface 读数。

## 复现与证据

在主工作区 Logs/B3/63 查看原尺寸 PNG，相机与透明 HUD 分层，同名 -hud 为上层。设置 RTS_DEPTH_CAPTURE 到输出目录，带图形设备运行 DepthBandsAtWideScreen 和 DepthBandsAtTallScreen。用 FixedEngagement 启动 Twin Straits，种子 42，静态混编 4v4，暂停在 Tick 0。1280×720 和 1280×800 各一组。采用 Input System 虚拟键鼠，每次按下和释放各一帧，预设镜头由控制器切换。

1. Alpha 看己方。席位 0 的 104 在格 (34,24)，席位 3 的 120 在 (34,30)。战术镜头分别居中，点击浅潜、深潜侧标。全图重复。核对选中实例和 HUD 上的 Submerged、Shallow 或 Deep、已提交 Sim Y。对照 Tactical 与 FullMap 的 Shallow、Deep 帧。
2. 全图按 G，查看 Mono。席位 0 的 103 在两潜艇中间 (34,27)，两机 105、121 位于 (28,24)、(28,30)，分别属席位 0、3。南岸从左到右为席位 0、1、2 的 111、214、311，格 (30,12)、(34,12)、(38,12)。28 px 标称高度下依次为方切角、锐角双折面和四瓣圆弧。实测三者占宽取整后互异，逐个点选并查验作战域。最初三者共用同一轮廓，首次修订中三瓣过于接近三角，改用四瓣。
3. V 核对侧标退出命中范围，H 核对符号消失。恢复后点击 120 侧标，暂停切 Bravo，仅给声呐，核对投影移除、详情清空，见 Sonar 帧。
4. 设置 RTS_FOLLOW_CAPTURE 到独立子目录 sonar，运行 WaterFollowPlayModeTests。640×480 原测试窗口，echo-shallow 和 echo-deep 从同一许可姿态跟随 104，下潜后切 Bravo。只改未知 Y 为 2.50 或 1.25，25 帧缩放往返，逐帧核对镜头矩阵、匿名菱形变换、无身份投影和无详情，双击回声无法跟随。sensor 系列另检验撤回传感器，water 系列覆盖 103、104、120。

26 对 echo 图片含切队前起始帧。中央 180×180 像素逐对一致。整帧首次不同为 012，012–014 仅右侧基地重叠友军图标的前后次序不同，013 差异在左上原点 (538,229) 到 (561,252) 的半开矩形。其余 23 对整帧一致。重叠排布由 #64 处理。

## 验证

复验 XML 在 Logs/B3/runs/e089be1。PlayMode 7 项覆盖 DepthBands、AirBands、WaterFollowPlayModeTests。EditMode 36 项覆盖 StrategicZoomAndTacticalIconTests、UnitCatalogAndVisualTests、IntelPresentationTests，包括三阵营 × 七种外形 × 四个阶梯的槽位、色板和科技标记。受控观察未做真人辨识。

#69 自 9c72c8c 起的复查在首次采样前把 103 移到 111 的姿态，以便追加同点错开与轮廓点击验证。重跑上述用例时 Mono 中 103 也会随之移动。原始图保留在 63，集成图见 69/controlled。
