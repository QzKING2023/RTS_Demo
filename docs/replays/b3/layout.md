# 重叠符号与跟随

[#64](https://github.com/QzKING2023/RTS_Demo/issues/64) · Windows · Unity 6000.7.0f1 · 18b37c8 · 合入 #66 后 4ae8fbb

## 排布与点选

相机 LateUpdate 在 ProjectUnits 后排布。只给投影锚点在画幅内、有符号并且可识别的单位分配位置。先放选中或跟随对象，其余按 SimId 升序。优先原位，其次沿用同一 Entity、同一 Continuity 上帧仍可用的偏移，再尝试上下 40 px、左右 52 px、四个对角，最大位移约 65.6 px。检查实际 SymbolBounds 与已放矩形的间距，默认 2 px，保留旧槽需 1 px，移回原位需 5 px。角点及中心都须通过 OnBattlefield。双击窗口内优先保留合法旧槽，避免选中后第二击落空。

白线指回真实中心。偏移只作用于前景绘制矩阵、侧标、选中角标和命中区域。图标仍按绘制三角形精判，真实位置的模型在过渡期可命中同一实例。选择、跟随和战斗逻辑不读屏幕偏移。九个位置均不可用时置 Crowded，当前保留原位，交由 #65 处理计数和展开。此处的局部搜索不保证密集队形无重叠。

## 复现与结果

设置 RTS_LAYOUT_CAPTURE 为新目录，带图形设备运行 PlayMode 的 OverlappingAirWide、OverlappingAirTall、AirBands、SpectatorSelectionPlayModeTests 和 SpectatorFollowPlayModeTests。使用 FixedEngagement 的 Twin Straits 种子 42 静态混编 4v4，Alpha 观察。离屏相机、HUD 分层输出，采用 Input System 虚拟键鼠，按下和释放各一帧，近景全图往返连续滚轮各 12 帧。坐标为左下原点像素。

- 暂停开场将席位 0、3 的 105、121 放在 (15,25)。1280×720 下点 (373.15,357.78) 选 2，点 (373.15,397.78) 选 6，再点同处追踪 6。1280×800 对应 (340.90,397.51) 和 (340.90,437.51)。前一坐标是 6 未错开时的投影位置。检查近景焦点和往返后的身份。
- 重开，两架 105 分别从 (14,25)、(16,26) 向 (24,25)、(6,26) 交错。将席位 1 友军放到 (62,2,102)，复验 15% 与 15.1% 缩放、边缘目标 4 和三者点选。800 高时目标 4 从 x=165.82 移至 217.82，避开左栏。将隐藏敌方移到相同水平位置的高度 -12，赋予声呐信号，三者显示中心不变。跟随 6 到第 180 Tick，留存 16、17、18 和 180 Tick（图名为从 0 开始的步号），检查交错后的身份和恢复原位。
- 首次误设同水平位置的投影完全相同，修正为允许高度带来的 4–5 px 差值。两种画幅随后均复现遮挡。首版错开后旧测试仍点三维锚点，改点显示中心。首击后第二击落空的问题通过优先保留偏移修复。上述 13 项通过。
- 主工作区 Logs/B3/64 下 layout-*.csv 逐帧记录位置、选中与跟随，clicks-*.csv 记录实点与命中。PNG 同名 -hud 为界面层。仅受控自动验证，不含真人辨识。
- 合入 #66 并加入 LinebackerPlayModeTests、PausedSonarEcho 后 20/20 通过。XML 位于 Logs/B3/runs/4ae8fbb/64-PlayMode.xml。另设 RTS_FOLLOW_CAPTURE 指向 Logs/B3/64/echo，深浅匿名声呐的 echo-*-013.png SHA256 均为 3EBA2A7FCE9252C2DB4EEFD448B0B8285C496057E33872B49A9ABE2F27DCDB01。
