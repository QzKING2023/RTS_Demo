# Lobe Guard（311）

## 验证范围

- 固定实战通过 Spectator 的公开外观、动作和观察方切换检查移动、转向、发射、受击、摧毁、重新识别和重开。再用同一开场的旧外观对照逐 Tick 模拟摘要。该对照只覆盖固定片段。
- 对照同一场交战的近景和俯视画面，检查接地、薄膜、席位色与孢子脱离的轮廓。动作数值本身不能说明观众能认出阵营。
- 从发射挂点和实际交战画面检查第一枚孢子的起点，以及脱离后孢子与身体间能否看见草地。这个检查覆盖 22° 侧视和 74° 俯视。

## 复现

Unity 6000.7.0f1 中直接使用已提交的 [311.prefab](../../../Assets/RtsDemo/Presentation/LobeGuard/Resources/UnitAppearances/311.prefab)。如需修改造型，运行 `RTS Demo/Unit Art/Rebuild Amalgam Lobe Guard`。编辑器沿等密度面生成连贯的表皮，实战中着色器按已提交的比赛时间传递形变，坡面沿本地法线贴合。修改 `MotionAmplitude` 可调整前缘铺展和主体跟进的幅度。

按 [固定交战](../../unit-appearances.md#固定交战与截图) 运行 [LobeGuardPlayModeTests](../../../Assets/RtsDemo/Tests/PlayMode/LobeGuardPlayModeTests.cs)。使用 Twin Straits 种子 42、4v4、16 个机动单位，席位 0 和 4 均选 Amalgam，各放置一个 311，相向移动。将 `$UnityEditor` 设为 Unity.exe 的完整路径，在项目根目录运行以下命令即可输出 1280×720 画面。须启用图形设备。

```powershell
$env:B1_CAPTURE_DIR = Join-Path $PWD 'Builds/B1/50'
New-Item -ItemType Directory -Force $env:B1_CAPTURE_DIR | Out-Null
& "$UnityEditor" -batchmode -projectPath "$PWD" -runTests -testPlatform PlayMode -testFilter LobeGuardPlayModeTests -testResults "$env:B1_CAPTURE_DIR/results.xml" -logFile "$env:B1_CAPTURE_DIR/unity.log"
```

| Tick | 复核要点 |
| --- | --- |
| 1、4、11 | 转向时前缘改变方向，俯视对照铺展和主体前移。 |
| 15–18 | 发射时冠部鼓起，孢子在第 16 Tick 还和主体相接，第 17 Tick 侧视、第 18 Tick 俯视可见间隙。 |
| 25 | 受击时亮起并下压，底部仍接地。 |
| 35、36、40 | 第二轮孢子在两者之间飞行，摧毁后薄膜塌落并转暗。 |
| 重开后第 1 Tick | 对照坡道上的接触边与主体高度。暂停后切换到双方视角，检查模型消失和恢复时的动作。 |

主体网格有 14,000 个三角形，重复运行生成器后网格、材质和 Prefab 的内容及引用保持不变。薄膜的底色、反光和内光分别取自 Palette 的 `CoastShade`、`CoastRim` 和 `AmalgamNucleus`，细流与接地边缘显示席位色。孢子的圆弧外形由 [ProjectileVisualSystem](../../../Assets/RtsDemo/Presentation/ProjectileVisualSystem.cs) 中 Amalgam 共用的孢子网格提供。首帧取挂点，之后沿模拟中的实际弹道飞行。
