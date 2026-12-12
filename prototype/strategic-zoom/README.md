# 双海峡 · 战略缩放与观战台

直接在支持 WebGL 2 的桌面浏览器中打开 [index.html](./index.html)。场景、脚本和渲染库均在本地，无需安装依赖或启动服务器。

[进入 Figma 演示](https://www.figma.com/proto/rLzEk64bxfpj85zMuY0ar5/RTS-Demo?node-id=2-46&starting-point-node-id=2%3A46&scaling=scale-down) · [编辑战术画面](https://www.figma.com/design/rLzEk64bxfpj85zMuY0ar5/RTS-Demo?node-id=2-46) · [查看组件](https://www.figma.com/design/rLzEk64bxfpj85zMuY0ar5/RTS-Demo?node-id=3-2)

## 阵营图鉴 · 视觉定稿

从[中央母核](./index.html?gallery=core)开始，或在观战时按 **V**。拖动旋转，滚轮缩放，左右键切换模型，空格暂停，R 复位镜头，G 看单色，H 隐藏界面。按 **Esc** 或 **V** 返回原战场。图鉴使用独立的时钟，浏览期间观战时间停留在进入前的一刻。

| 阵营 | 可旋转模型 | 观察重点 |
| --- | --- | --- |
| Atlas | [通用母厂](./index.html?gallery=factory)、[重型装甲](./index.html?gallery=atlas)、[截击机](./index.html?gallery=air)、[水面舰](./index.html?gallery=ship) | 母厂横梁上有移动的吊具和编号，塔顶与两侧风扇在转。近看单位的双肩条纹、分段护板、舱盖、百叶窗和舰桥。 |
| Lattice | [中央母核](./index.html?gallery=core)、[晶格中继桩](./index.html?gallery=relay)、[悬浮单位](./index.html?gallery=lattice)、[跨水悬浮单位](./index.html?gallery=skimmer) | 暗核、四角星和断续光环构成共同的中心。浅色晶面上的黑色槽边包围连续的席位色光带。晶片与核心之间留空。母核展开时视线可穿过建筑，中继桩收束成细长轮廓。 |
| Amalgam | [母体核心](./index.html?gallery=mother)、[融聚子体](./index.html?gallery=amalgam) | 在相同的背景和镜头操作下对照软体的连续外缘与分流。 |

图鉴和战场共用几何与动作。图鉴中三个阵营分别使用 A1、B1、B2 席位色，战场按实际席位换色。型号、机身编号和吊具循环只供美术评审。此版本保留上一轮 Figma 画面用于对照，最新三维模型在本地浏览器原型中查看。

## 试看片段

**新版融聚母群**　按 **5** 或打开[母体近景](./index.html?view=5)。观察前缘铺开、体量沿细颈转移、子体脱离、再回流的过程。按 **G** 看单色轮廓，**H** 隐藏面板。循环回流用于对比形变，游戏中的分裂与资源结算仍按 PRD 执行。

[相连](./index.html?view=5&t=1.78&pause&clean) · [分离](./index.html?view=5&t=3.5&pause&clean) · [回流](./index.html?view=5&t=5.3&pause&clean) · [Figma 母体视图](https://www.figma.com/design/rLzEk64bxfpj85zMuY0ar5/RTS-Demo?node-id=9-1284)

**发射表现**　对比 Atlas 的[第一侧](./index.html?view=1&t=1.248&pause&clean)与[另一侧](./index.html?view=1&t=3.848&pause&clean)。闪光、弹体和拖尾使用同一个模型标记。可按空格继续播放，拖动鼠标从侧面或上方复核。

1. 按 **R** 从岸边半速观看 A1 飞机掠过装甲单位和舰船。按 **2** 接续跟飞。试用 **空格** 定格，拖动环绕，再滚动滚轮拉远。
2. 按 **3** 观察坡道和两支编队。按 **G** 检查单色下的方形装甲、锐角晶面和圆弧多瓣外壳。再次按 **G** 恢复席位色。
3. 按 **4** 查看全图。切换左上角的 ALPHA 或 BRAVO，比较光学符号、雷达空心方框及声呐脉冲。跟飞时切到 BRAVO 会释放对 A1 的追踪。
4. 按 **Tab** 展开分析。点击右侧事件定位图表时间，切换双队或八席，悬停读取数值。点击「结算预览」检查战败席位。顶部调节图标打开对局配置与批量报表示例。

| 操作 | 作用 |
| --- | --- |
| 1 / 2 / 3 / 4 / 5 | 近地、跟飞、战术、全图、母体特写，重置环绕与平移 |
| 左键拖动 / 右键拖动 | 环绕 / 平移，Shift 加左键也可平移 |
| 滚轮 / 底部滑杆 | 连续缩放，15% 为全图 |
| R / 空格 | 岸边半速重放 / 暂停或继续 |
| G / H / ? | 单色 / 隐藏界面 / 操作指南 |
| Tab / Esc | 开关分析 / 关闭弹窗、恢复界面或收起分析 |

## 设计与核对

依据 [美术规范](../../docs/art-bible.md)、[ADR-0008](../../docs/adr/0008-stylized-3d-battlefield-and-strategic-zoom.md)、[ADR-0004](../../docs/adr/0004-uitoolkit-spectator-hud-and-silhouette-faction-identity.md) 和 [首版 PRD](../../docs/prd/first-release-ai-spectator.md)，沿用旧版 M 的双翼布局。低机位能看到机身下表面、分层崖壁和水面。地形保留明确高差，坡道用箭头标示。全图优先显示作战域、席位和科技阶梯。62% 到 46% 用于模型和符号过渡，远处小目标可提前简化。42% 以下无设施微标签。

Figma 采用同一时刻的战场渲染底图。HUD 文字、图标、资源条、指标曲线和按钮可编辑。底部机位及分析入口可点击。连续运动、情报切换和配置交互在浏览器中体验。

- [近地](./index.html?view=1&t=1.65&pause)、[跟飞](./index.html?view=2&t=1.65&pause)、[战术](./index.html?view=3&t=1.65&pause)、[全图](./index.html?view=4&t=1.65&pause) 可在同一时间点检查。附加 `&mono` 检查单色，`&clean` 隐藏观战面板。
- 已在 Chrome 离线检查 2560×1440、2560×1600、1920×1080、1366×768 的全图边缘和分析面板。切换镜头、单方视野、回放速度、账本、示例结算和批量配置经过交互检查。
- 地图是双海峡的美术示意布局，使用 164 个场景实体。席位经济、兵力、弹峰、战报和胜率均为示例。曲线是固定的两分钟样本。浏览器帧间隔与 P95 取最近最多 180 帧。Figma 遥测为静态样例。
- 本原型独立于 Unity 模拟。ECS、Unity 表现层 CPU、GPU 计时和同局状态摘要不可用。未执行密集晶格及 3,600 / 6,000 / 10,000 单位压力测试。[原有性能证据](../../docs/performance-evidence.md) 仅用于确定后续验证项目。

## 文件与交付

- `atlas.js` 生成工业装配细节，`lattice.js` 生成晶片、轨道和反光材质。`gallery.js` 与 `gallery.css` 提供图鉴。导出时额外生成内置图鉴入口的单文件 `Builds/StrategicZoom-Design/Atlas-Lattice.html`。本机的 `Atlas-Lattice.mp4` 和 `Atlas-Lattice.png` 是转台短片和四格对照图。
- `amalgam.js` 使用表面网格法从连续密度场生成三维轮廓，近景提高采样精度。母体与小型单位有各自的流动节奏。材质沿表面叠加银灰反射和席位色流纹。此处的几何和材质用于验证视觉方向，尚未在 Unity 中测量成本。
- `Builds/StrategicZoom-Design/Amalgam.mp4` 前 10 秒展示母体，后 4 秒慢放两次发射。对应的静帧为 `Amalgam.png`。

- `world.js` 生成地形、林地、海岸和网格，`units.js` 生成模型与编队，`observer.js` 控制镜头、视野、符号和后期描边。观战台位于 `hud.js` 与 `hud.css`。
- 在此目录运行 `node package.mjs` 可同步项目的 [Palette.uss](../../Assets/RtsDemo/Presentation/Palette.uss)，并导出单文件离线版到 `Builds/StrategicZoom-Design/Twin-Straits.html`。该目录还留有本机生成的 `Observer.mp4`、`Three-views.mp4` 和 `Tactical.png`。导出命令只生成 HTML，视频和截图不纳入 Git。
- `vendor/three.min.js` 为 Three.js 0.180.0 的本地精简构建，遵循 [MIT 许可](./vendor/THREE-LICENSE.txt)。
