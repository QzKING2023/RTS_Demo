# Linebacker · 111

## 验证范围

- 在 Spectator 的固定交战中，核对已提交的移动、转向、攻击、受击、摧毁、坡道、重开与双方视野，并对照关闭外观后的逐 Tick 摘要。这里只覆盖固定开场。
- 用同场连续两次实际攻击，核对画面上的发射端与效果起点，分别查看侧面与俯视。亮度层次、板缝和收势需要目视复核。

## 复现

Unity 6000.7.0f1 直接使用已保存的 [111.prefab](../../../Assets/RtsDemo/Presentation/Linebacker/Resources/UnitAppearances/111.prefab)。需要重建时用菜单 `RTS Demo/Unit Art/Rebuild Atlas Linebacker` 或 `-executeMethod RtsDemo.Editor.LinebackerGenerator.Generate`。再次生成后资产引用保持不变。

启动编辑器前将 `B1_CAPTURE_DIR` 设为截图目录的绝对路径，在 Test Runner 单独运行 PlayMode [LinebackerPlayModeTests](../../../Assets/RtsDemo/Tests/PlayMode/LinebackerPlayModeTests.cs)。使用 [固定交战](../../unit-appearances.md#固定交战与截图) 的 Twin Straits、种子 42、4v4 静止开场、席位 0 和 4 均为 Atlas。截图为 1280 × 720 的正交近照，使用同一观战实例。只运行此夹具可避免样模同名截图覆盖。

| Tick | 图片名（省略 `111-` 和扩展名） | 核对结果 |
| --- | --- | --- |
| 1、14 | `turn-1`、`side-14`、`cyan-14`、`plan-14` | 底盘已转向，车体带着倾角跟进并回正。浅色切角肩甲与后部深色排风口分开，双条纹从顶面延伸至侧裙。 |
| 15、33 | `tip-15`、`overhead-15`、`tip-33`、`overhead-33` | 两次发射从不同侧起始。此项检查在首发后将席位 4 的表现缩放改为 0.8，两次首帧弹体中心到活动挂点的距离均小于 0.001 世界单位。 |
| 16、17、21、35 | `release-16`、`flight-17`、`hit-21`、`death-35` | 常规比例下拍摄。独立滑轨回位，弹体继续飞行，车体在受击后闪亮并下沉，摧毁后上部翘起再回收。 |
| 重开后 1 | `ramp-1` | 履带顺坡贴地。切换观察方后失去识别的外观消失，恢复时无旧动作。 |

## 资产

每辆车共 1,232 个三角形，包含两次使用的同一滑轨网格。下部保留连续履带轮廓，舱盖改变顶部轮廓，编号、格栅和双肩条纹使用同一张 512 × 512 表面遮罩。哑光底色、裸露金属与日光取自 Palette。席位色由观战层提供。缩小了 Atlas 共用的闪光与曳光网格，使挂点附近仍可看清另一侧的轮廓。模拟尺寸、射击时刻与弹道沿用比赛规则。
