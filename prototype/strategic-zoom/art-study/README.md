# 双海峡 · 战场基调对照

[打开四图对照](../../../Builds/ArtStudy/Compare.html) · [进入实时场景](../../../Builds/ArtStudy/Live.html) · [Figma 评审板](https://www.figma.com/design/rLzEk64bxfpj85zMuY0ar5/RTS-Demo?node-id=15-1560)

本地交付在 Builds/ArtStudy 下。离线分发时将两个 HTML 放在一起，从 Compare.html 开始。静帧页不需要 WebGL。实时页需要支持 WebGL 2 的桌面浏览器。

- 四图使用[原三维原型](../README.md)的同一段演示，在 1.65 秒取景。点图进入滑动对照，左右可任选两个方案。进入 3D 会带入右侧方案和所选机位。
- O 原版、A 青岚海岸、B 冰川峡湾、C 琥珀台地。实时页可直接用字母切换。1 至 4 分别进入近地、跟飞、战术、全图。空格播放或暂停，F 净屏，H 切换观战面板。左键拖动环绕、右键平移、滚轮缩放。
- 三个实验方案共用一组环境明度和彩度滑杆。滑杆只调环境材质，原版不受影响。复位会重置当前机位、时间和滑杆。席位色、单位造型和演示事件沿用原型。场景光照随方案变化。
- 评审时可留意近景的暗部、战术距离的单位轮廓、远处席位色和全图矿点。建议分别记录第一眼偏好和连续观看后的感受。

## 复现

在本目录运行 `node build.mjs` 生成实时页。安装 Playwright 和 Chromium 后运行 `node capture.mjs` 获取 16 张 1920 × 1080 截图，再运行 `node build.mjs --pack` 生成包含截图的对照页。可以用 PW_CORE 和 PW_BROWSER 分别指定现有 Playwright 模块路径和 Chromium 可执行文件。产物由仓库的 Builds 忽略规则管理。

构建脚本在打包时接入原型的场景和渲染循环，保留原入口。临时色板只用于浏览器对照，未写入 Unity 的 Palette。此实验不验证实战性能或长时间观看舒适度。
