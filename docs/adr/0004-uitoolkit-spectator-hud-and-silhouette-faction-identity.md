# 基于 UI Toolkit 与 Painter2D 的观战界面及纯剪影阵营识别

在 4v4 AI 观战会战（2 支队伍、8 个席位、三大阵营同屏 3,000+ 单位）中，既要提供可随时折叠的实时/战后统计抽屉与无极战略缩放（`Strategic Zoom`），又要让观察者一眼分清敌我与阵营。若用颜色区分阵营，必然与 8 席队伍归属色冲突；而用传统 uGUI `GameObject` 层级拼装高频刷新数据表与多序列时间折线图，则会引发频繁布局重算与额外依赖。因此，所有运行时界面（双翼观战 HUD、对局配置与批量对局测试面板、按 `Tab` 展开的统计复盘抽屉）统一采用 Unity 6.7 UI Toolkit（`PanelRenderer`、单一真源 USS 自定义属性变量与 `Painter2D` 矢量折线）构建，并严格将颜色与阵营身份解耦：颜色通道专用于表达席位/队伍归属以及异常状态告警（资源停滞 `Stall`、断网休眠 `Disconnected`、母体退化降阶 `Degeneration`），阵营身份则完全依靠深墨描边的高辨识度几何剪影与武器/连线视觉特征传达（已在分支 `prototype/visual-direction`、提交 `4669234` 完成原型验证）。

> **后续演进说明**：[ADR-0008](0008-stylized-3d-battlefield-and-strategic-zoom.md) 已用风格化三维模型取代近景 2.5D 分层图元要求；本记录关于单一真源色板、纯单色剪影阵营识别及 UI Toolkit / `Painter2D` 界面的其余决策继续有效。

## 影响与约束

- 所有场景着色器、战术符号与 USS 样式变量必须读取同一份集中定义的色板真源（`Palette`，详见 `docs/art-bible.md`），严禁使用默认 Unity `Lit` 材质、默认天空盒或零散硬编码的 `Color.*` 常量。
- 阿特拉斯重工（`Atlas`）、晶格网络（`Lattice`）与融聚母群（`Amalgam`）的每一款单位底盘、建筑与战略缩放符号，在纯单色剪影下都必须具备清晰无误的阵营辨识度，确保任意阵营分配到 8 种席位色中的任何一种时都不会混淆。
- 观战 HUD 面板与时间序列折线图统一基于 1 Hz 环形缓冲遥测采样，通过 UI Toolkit UXML/USS 与 `Painter2D` 绘制，不使用 uGUI `Canvas` 预制体。
