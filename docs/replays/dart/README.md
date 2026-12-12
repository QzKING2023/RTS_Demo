# Lattice Dart（214）观战复核

## 检查范围

- 在 Spectator 中运行固定交战。从可见模型、效果、掉血和摧毁检查双方的光束、坡道、观察方切换与重新识别，逐 Tick 对照回退外观的模拟摘要。此处只比较受控开场。
- 在真实发射时读取画面，检查正交和透视机位上的光束宽度与暂停、恢复后的可见性。用近景与俯视图复核晶面明暗、席位识别、悬浮间隙和动作。截图不能代替三阵营盲评。

## 复现

Unity 6000.7.0f1 直接加载 [214.prefab](../../../Assets/RtsDemo/Presentation/Dart/Resources/UnitAppearances/214.prefab)。需要重建时用菜单 `RTS Demo/Unit Art/Rebuild Lattice Dart` 或 `-executeMethod RtsDemo.Editor.DartGenerator.Generate`。重复生成保留资产及挂点引用。

启动 Unity 前将 `B1_CAPTURE_DIR` 设为绝对输出目录，在有图形设备的 Test Runner 中运行 PlayMode [DartPlayModeTests](../../../Assets/RtsDemo/Tests/PlayMode/DartPlayModeTests.cs)。沿用 [固定交战](../../unit-appearances.md#固定交战与截图) 的 Twin Straits、种子 42、4v4 静止开场和全知视角。

| 交战与 Tick | 图片名（省略 `214-` 和扩展名） | 复核结果 |
| --- | --- | --- |
| 214 对 214，1 | `turn-1` | 席位 4 橙色晶面错开，核心悬在阴影上方。 |
| 214 对 214，15 | `attack-15`、`above-15`、`hit-15` | 两侧晶面收拢，核心星芒增强。双方同 Tick 发射、掉血，因此攻击与受击图相同。 |
| 214 对 214，16、17 | `release-16`、`flight-17` | 发射端随前端晶体移动，终点保留比赛事件位置。`flight` 是通用截图名，此处仍是瞬发光束。 |
| 214 对 214，33 | `death-33` | 橙方晶面分离，核心变暗，原有残骸出现。 |
| 重开后 1 | `ramp-1` | 悬浮部件沿坡面抬起，根节点保持陆地模拟中心。 |
| 214 对 111，15 | `cyan-26-15`、`cyan-82-15` | 席位 0 青色晶面和内光在低角度与俯视下都可见，光束从前端尖点发出。 |

第二场在光束中点检查 3 像素宽度，栅格化允许 1 像素偏差。暂停时改为 4×，挂点不移动，恢复并提交一 Tick 后发射序号仍为 1。暂停切到队伍 1，先前的光束消失。撤销并恢复识别后，模型恢复且不重播发射。EditMode 的 `LatticeRosterAndPresentationTests` 单独检查光束只显示三个 Tick。

## 资产

两翼共用一份镜像网格。晶面用面内坐标绘制嵌条，席位色由观战层提供。核心外层透镜对内部光源做局部折射。晶面、主轴、核心与光环合计 2,368 个三角形。悬浮、倾斜、转向和聚光都由已提交的动作驱动。
