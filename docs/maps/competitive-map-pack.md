# 对战地图集设计方案（1v1 ～ 4v4 · 待审阅）

**状态**：委托详细设计与蓝图代码已落盘（分支 `gemini/competitive-maps`），**待设计者视觉与体验审阅**。

本方案基于本地解包的《最高指挥官：钢铁同盟》（*Supreme Commander: Forged Alliance*）54 张原版遭遇战地图（`.scmap` 高度图 / 水位层与 `_save.lua` 矿点 / 出生位坐标），结合本项目 **ADR-0002（离散阶梯海拔网格）**、**02A 经济与建造框架（每席 6～9 矿，出生区 3 矿四面可建仓）** 以及 **02B Q321～Q322（全面取消海底矿点，天然矿点仅位于可建陆地）** 完成标定。

## 四张地图总表

| 规模 | 地图 ID / 名称 | 网格尺寸（世界米） | 对称方式 | 陆地矿点（每席 8 处） | 水域 / 高地占比 | SupCom 解包参照原型 | 核心战术母题 |
| :---: | :--- | :---: | :---: | :---: | :---: | :--- | :--- |
| **1v1** | `CanisFjord1v1`<br>**天狼星峡湾 · Canis Fjord** | `44 × 32`<br>(`176m × 128m`) | `Rotational180` | **16**<br>（出生 6 · 扩张 6 · 争夺 4） | 水域 16.8%（深海 9.7%）<br>高地 7.2% | `SCMP_016 Canis River`<br>`SCMP_019 Finn's Revenge`<br>`SCMP_012 Theta Passage` | S 形斜贯深水峡湾切分南北双陆桥，高地台地遮挡低仰角直射；潜艇与两栖力量可横穿峡湾截击岸矿。 |
| **2v2** | `IsisCaldera2v2`<br>**伊西斯火山口湾 · Isis Caldera** | `54 × 40`<br>(`216m × 160m`) | `MirrorX` | **32**<br>（出生 12 · 扩张 12 · 争夺 8） | 水域 20.7%（深海 13.9%）<br>高地 8.4% | `SCMP_015 Fields of Isis`<br>`X1MP_017 Eye of the Storm`<br>`X1MP_014 Flooded Strip Mine` | 北翼伊西斯中央高地脊线重装陆战 + 南翼沉降火山口内海与双资源半岛，通过中央登陆滩头形成跨线互援。 |
| **3v3** | `CrossfireCanal3v3`<br>**交火运河 · Crossfire Canal** | `64 × 46`<br>(`256m × 184m`) | `Rotational180` | **48**<br>（出生 18 · 扩张 18 · 争夺 12） | 水域 19.1%（深海 12.2%）<br>高地 8.1% | `SCMP_024 Crossfire Canal`<br>`SCMP_007 Open Palms`<br>`SCMP_040 The Ditch` | 中央主运河与东西双支流构成舰炮交叉火力网；每队三席呈「品字形」前锋支点 + 北陆桥 + 南港湾协同。 |
| **4v4** | `SetonsIsthmus4v4`<br>**西顿地峡 · Seton's Isthmus** | `76 × 56`<br>(`304m × 224m`) | `Rotational180` | **64**<br>（出生 24 · 扩张 24 · 争夺 16） | 水域 54.6%（深海 45.7%）<br>高地 3.4% | `SCMP_009 Seton's Clutch`<br>`SCMP_001 Burial Mounds`<br>`SCMP_002 Concord Lake` | 双大陆中央收束于「巨岩地峡（The Rock）」残骸绞肉机，两侧大洋由外海深潜绕岬航道贯通，完整复现四席经典职能分工。 |

## 硬性规则与物理几何核对（静态校验通过，待 Unity 实机复验）

1. **单连通陆域与单连通水域（`MapValidator`）**：四张图均满足全部干地（`Plains` + `Plateau`）单连通且全部水域（`Seabed` + `Shallows`）经水下坡道单连通，既杜绝纯岛屿渡海死锁，也保证全图声呐与海军寻路图统一。
2. **陆地矿点与三级经济梯度（`Q36～Q42`、`Q321～Q322`、`Q329`）**：全图 0 海底矿点；每席固定配备 **3 处出生区平地矿**（距锚点 `≤ 6` 格、四周完整 1×1 建筑格可配齐四仓 +50% 增产且互不抢矿）、**3 处外围扩张矿**（含沿岸半岛矿，供 Atlas `Q330` 浮渡工程兵隔岸开建或海军骚扰）与 **2 处前线争夺矿**（位于中央地峡、高地脊线或运河岸头）。
3. **巨兽宽底盘（`ChassisRadius = 2.0`）与深潜航道（`HeightBand.Deep`）**：所有出生位与主陆桥走廊均保留 `≥ 3` 格宽的连续平地（避开单向侧边封锁的坡道格），确保实验级巨兽（`122`、`217`、`312`）可从任意出生位直抵敌方基地；所有深海航道均保持 `≥ 2×2` 连续 `Seabed`（水深 `3.0m > 2.25m`），确保深潜潜艇（`120`）与涉水过海的 Atlas T3 攻城机甲（`Q354`）畅通无阻。

## 代码与测试位置

- 蓝图与席位锚点定义：[CompetitiveMaps.cs](../../Assets/RtsDemo/Map/CompetitiveMaps.cs)
- EditMode 对称、连通、陆矿规范与三阵营全编制可达性测试：[CompetitiveMapTests.cs](../../Assets/RtsDemo/Tests/EditMode/CompetitiveMapTests.cs)
