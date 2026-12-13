# 两架飞机过岸与屏幕投影

[#62](https://github.com/QzKING2023/RTS_Demo/issues/62) · Unity 6000.7.0f1 · Windows · B2 基线 306eda3 · 复验代码 aaad895

战术距离看机身右边，单折角为低空，双折角为高空。白线落在可见地表或水面。全图仅保留折角。V 单独开关高度辅助，H 隐藏 HUD 和符号，G 统一识别色。选中后在底栏上方读取作战域、高度层和已提交的 Sim Y，双击进入 CHASE。

## 复现

设置环境变量 RTS_BANDS_CAPTURE 为新的输出目录，用带图形设备的 PlayMode 运行 AirBandsAtWideScreen、AirBandsAtTallScreen、SpectatorFlightPlayModeTests 和 SpectatorSelectionPlayModeTests。沿用 FixedEngagement 的 Twin Straits、种子 42、4v4 静态受控开场，Alpha 观察，席位 0 的 105 从格 (11,25) 飞到 (17,25)，席位 3 的 121 从 (12,27) 飞到 (18,27)。相机与 HUD 分别输出到 1280×720 和 1280×800 的离屏目标。Input System 虚拟鼠标按下、松开各一帧，按键用虚拟键盘，视角预设由控制器调用。

- Tick 0 战术焦点 (48,107)，点击 SimId 2 再次点击追踪。暂停下手动推进 110 步，每步取半 Tick 插值，逐步核对已提交读数。Picket 从 5.50 降到 4.50，仍属 LowAir。SimId 6 的 Osprey 保持 HighAir 9.00。
- Tick 110 拉远到全图并按 G，保留 SimId 2。V、H 分别验隐藏与恢复。点击 SimId 6 右侧双折角，第二击返回近景追踪 6。切 Bravo，连续写入雷达、光学，中间不绘制，验证不恢复旧选择和跟随。再只保留雷达，核对详情清空、投影移除和空点无身份。
- 每种画幅重新开局同输入运行 110 步，与有镜头操作的每步 TickDigest 一致。10/10 PlayMode 通过。早期测试在鼠标释放同帧读 HUD 过早，改为等 LateUpdate。首版战术镜头将高空目标投到画外，调整两条航线间距和焦点后加入战场可点击检查。详情移到底栏上方以免遮住邻机。

| 画幅 | 战术 2、6 锚点 | 战术模型长边 px | 全图 2、6 锚点 | 全图模型长边 px |
| --- | --- | --- | --- | --- |
| 1280×720 | (477,193) (766,623) | 74.58、68.55 | (399,354) (412,383) | 3.65、5.48 |
| 1280×800 | (480,237) (765,661) | 72.17、69.16 | (370,393) (385,426) | 4.09、6.14 |

本机主工作区 Logs/B3/62/pair 保存 20 张 PNG 和 flight.csv，图名 tactical、near、map、return、radar 各有同名 -hud 层。列依次为画高、阶段、Tick、SimId、层、左下原点 x、y、模型长边、模拟高度、选中、跟随。近景另一个目标可能在画幅外，雷达帧无可识别飞机行。测试 XML 在 Logs/B3/runs/45e96c7/62-PlayMode.xml。仅受控验证，不含真人辨识。

## 后续共用

StrategicZoomController.Projections 每次 LateUpdate 在最终相机之后重建。按本局 Entity 和 Continuity 校验连续资格，SimId 用于记录和稳定排序。Anchor 来自获准的插值中心，选中详情独立读取 UnitPose.Elevation。坐标均为左下原点的输出像素。

- 02 延伸 SideMark 和 GuideEnd，SymbolBounds 合并实际图标网格范围（含科技标记）与侧标。引导线不参与点选。
- 03 在投影后排布，移动 DisplayCenter 和相应矩形，保留 Anchor 和三维跟随中心。HitBounds 是命中包围框，当前精判用已绘制三角形和侧标矩形。排布需裁掉画外区域。
- 05 在排布前使用 ModelPixels，即按当前相机投影外观 VisualBounds 或回退底盘包围盒八角得到的屏幕长边，与图标尺寸无关。回退底盘不计炮塔及特效。
