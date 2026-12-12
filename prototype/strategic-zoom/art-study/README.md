# 双海峡 · 战场基调对照

<a id="daylight"></a>

## 已选日照与 Atlas 工业试样

[已选战场](../../../Builds/DaylightReview/Selected.html)保留目前的模型。采用 A 的日照、天空、雾和植被，明度 100、彩度 110、岩石冷调 50%、海水冷调 100%，开启 Atlas 和 Amalgam 试验材质。Lattice 保持原样。这是供 Unity 美术制作参考的浏览器预设。

[工业试样战场](../../../Builds/DaylightReview/Industrial.html)沿用同一预设。点击底部的 Atlas 按钮可在同一时刻切换新旧外壳。两个战场入口的「复位」都恢复所选环境和材质。[工业造型评审](../../../Builds/DaylightReview/Atlas.html)支持同步环绕、俯视、灰模和约 60 像素宽的远距对照。前两列沿用同一取景倍率，第三列以 Lattice 为参照。原图鉴仍展示原版。

本次仅试做重型装甲的外观。连续侧裙、斜切分件、前后明暗和肩部双条纹跨距离保留。近景标识与细缝用少量平面表现。页面按当前可见网格统计单个样模三角面，原版近景 12,540、远距 3,312，工业试样近景 1,732、远距 1,568。为便于即时切换，两个版本同时驻留内存。没有据此估算帧率、显存或正式工程的性能收益。

[打开四图对照](../../../Builds/ArtStudy/Compare.html) · [进入实时场景](../../../Builds/ArtStudy/Live.html) · [Figma 评审板](https://www.figma.com/design/rLzEk64bxfpj85zMuY0ar5/RTS-Demo?node-id=15-1560)

本地交付在 Builds/ArtStudy 下。离线分发时将两个 HTML 放在一起，从 Compare.html 开始。静帧页不需要 WebGL。实时页需要支持 WebGL 2 的桌面浏览器。

- 四图使用[原三维原型](../README.md)的同一段演示，在 1.65 秒取景。点图进入滑动对照，左右可任选两个方案。进入 3D 会带入右侧方案和所选机位。
- O 原版、A 青岚海岸、B 冰川峡湾、C 琥珀台地。实时页可直接用字母切换。1 至 4 分别进入近地、跟飞、战术、全图。空格播放或暂停，F 净屏，H 切换观战面板。左键拖动环绕、右键平移、滚轮缩放。
- 三个实验方案共用一组环境明度和彩度滑杆。滑杆只调环境材质，原版不受影响。复位会重置当前机位、时间和滑杆。席位色、单位造型和演示事件沿用原型。场景光照随方案变化。
- 评审时可留意近景的暗部、战术距离的单位轮廓、远处席位色和全图矿点。建议分别记录第一眼偏好和连续观看后的感受。

## 第二轮 · 海岸光色

[滑动对比](../../../Builds/CoastStudy/Compare.html)默认左右对照 X 和 Y。[实时演示](../../../Builds/CoastStudy/Live.html)按 A、X、Y、B 切换。四种方案分别保留本次打开页面期间的滑杆调整。复位只恢复当前方案。

A 沿用晴日海岸，环境明度 100、彩度 110。X 维持这组参数与地表颜色，改用 B 的光照、天空、云影和雾。Y 延续 X 的光照与海水，向 B 的岩层、草地和植被颜色靠拢。B 保留第一轮默认的 100 / 100。均为评审方案。

下方三条命令各自加上 `--coast` 即可单独构建第二轮。两轮输出目录独立。

## 第三轮 · 晴日海岸与阵营材质

[战场对照](../../../Builds/DaylightReview/Compare.html)固定 A 的日照、雾、植被、明度 100 和彩度 110。S 调冷岩石，W 调冷海水，M 同时调整两者。[实时页](../../../Builds/DaylightReview/Live.html)选 M 并打开调色，可独立调节两项。0% 为 A，100% 为各自的冷色端点。[中间试样](../../../Builds/DaylightReview/Balance.html)使用 50% 冷岩和 65% 冷海。场景默认使用原材质。

[阵营造型](../../../Builds/DaylightReview/Models.html)将三个现有网页样模按起始画面宽度取景，统一席位色和机位角度。拖动任一画面同步旋转，空格播放。三组对照分别检查材质、灰模和远距几何。远距几何在近景镜头放大展示，不能代替真实战术距离的判读。在实时战场点击「原材质」切换试样，Lattice 保持原样。

从本目录依次运行下列命令，生成前两轮之外的独立目录。离线分发时将 DaylightReview 下的所有 HTML 放在一起。试样没有改写原始模型和 Unity 工程。

```sh
node build.mjs --rock
node capture.mjs --rock
node build.mjs --rock --pack
node review.mjs
```

## 复现

在本目录运行 `node build.mjs` 生成实时页。安装 Playwright 和 Chromium 后运行 `node capture.mjs` 获取 16 张 1920 × 1080 截图，再运行 `node build.mjs --pack` 生成包含截图的对照页。可以用 PW_CORE 和 PW_BROWSER 分别指定现有 Playwright 模块路径和 Chromium 可执行文件。产物由仓库的 Builds 忽略规则管理。

构建脚本在打包时接入原型的场景和渲染循环，保留原入口。临时色板只用于浏览器对照，未写入 Unity 的 Palette。此实验不验证实战性能或长时间观看舒适度。
