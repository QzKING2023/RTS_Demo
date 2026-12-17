# Apply team visibility to the entire live spectator experience

The [first release](../prd/first-release-ai-spectator.md) exposes both teams' accounts and event locations for analysis. A team view must also let a reviewer understand what that team's AI could know, so the same information boundary applies to the battlefield, free camera, effects and live analytics. Keep the complete match record for the default omniscient view and post-match review.

## Consequences

- Changing observer must also update existing selections, follow targets, annotations, event links, totals and charts. Do not let a hidden actor affect camera motion or leave identifiable visual traces.
- A sonar contact retains its permitted information even when the camera goes underwater. Neither the camera nor the HUD may reveal the hidden model or its exact depth.
- [ADR-0022](0022-contact-targeting-and-hidden-height.md) permits attacks on live contacts. A team may revisit its own time-stamped observations at their recorded positions. Neither a historical record nor a shot effect may track a hidden target or reveal its current depth or unobserved damage.
- Apply these limits when presenting the match. Observer changes must leave the simulation and authoritative ledger intact. See the [art bible](../art-bible.md#42-three-intel-states).

## 矿点与选址

[Q210](../gameplay/domains-intel.md#共享与探测条件)与 [Q329](../gameplay/construction.md#开工与用地争夺)要求队伍凭现场观察发现矿点。远程规划建造或降落时，预检结果、用地提示和队伍视角都不得泄露未知矿点，也不能借已知矿点的占用变化监视视野外的活动。实际尝试时，未识别的阻挡只反馈「位置受阻」。全知复盘可另查实际原因。

## Atlas 母厂挂件与生产情报

[02B Q308](../gameplay/atlas.md#挂件与敌方情报)修订[原观战验收](../replays/height-eligibility/README.md#L32)中已目视敌厂仍隐藏生产挂件的要求。观察者能从厂房外观判断已经装好的陆军、空军或海军挂件，以及是否正在改装。敌方 AI 与队伍观战者共享同一边界。识别产线方向有助于提前应对转产，但工程兵能由任一挂件生产，挂件本身不能证明具体订单。

继续隐藏产品、订单列表与进度、资源库存及能源告警。不能借进度环、百分比、订单事件或同挂件换单特效泄露这些信息。仅有雷达或声呐信号时不公开厂型或挂件。失去目视后只保留带时刻的旧观察，即使信号连续也不更新挂件。按 [Q316](../gameplay/atlas.md#挂件与敌方情报)，改装期间只见原挂件与改装动作。新方向在装妥时仍有目视或此后重新识别才可见。

## 席位出局与全局诊断

[Q231～Q232、Q240](../gameplay/strategy-endgame.md#出局公告与母体身份)确认双方 AI 与队伍观战者立即获知具体出局席位，即使核心在视野外被毁。公告仅公开席位、队伍、时间和存活状态变化。允许推断此前行动的结果，不为隐藏的致命伤害提供归属、坐标、镜头跳转或残骸明细。存活母体没有“最后一只”标识，敌方剩余母体数量仍受情报限制。[Q250](0023-atlas-core-structures.md)同样禁止为敌方 Atlas 核心建筑标记是否为最后一座。没有收到出局公告可供推断，不能据此取得其他核心的数量、位置或转移状态。

[Q237](../gameplay/strategy-endgame.md#长局与僵局)将全局诊断留给全知观战、复盘与批量分析。双方 AI 和队伍视角不能借此判断对方是否仍在秘密投资。

## Lattice 坞口锚定、断网、折跃井与相位隐身情报

按 [02C Q449～Q472](0025-lattice-multi-core-topology-and-optical-cloak.md)，已取得敌方**实时光学目视**的观察者（与敌方 AI 同权）可从模型结构直接辨认：
- `208 War-Gate` 的**陆地锚定（陆空门）vs 水面悬浮锚定（海空门）**构型差异，以及 `201 Prime Core` 与 `208 War-Gate` 已完成升阶的外环晶冠；
- 节点当前的连网光束跳数粗细与 `Disconnected` 断网暗灰（`#475569`）休眠态，以及 `262/263` 巨炮转向蓄能、`264/265` 光矛井发射前八瓣开井动作。

**必须严格隐藏的私密状态**：`208 War-Gate` 井内正在扫描成型的产品几何线框、订单队列与进度百分比、子网 `BP` 超频倍率、席位库存与 `Energy Stall` 告警，以及 `Onboard Energy` 剩余电量。失去光学目视后，即使雷达/声呐信号持续，也不得动态更新建筑升阶或断网变化。

**相位折射光学隐身（`202 / 227 / 241 / 233`）剔除铁律**：处于隐身态（及 `233 Veil` 帷幕半径内未破隐）的单位，对距离 `> 4.5` 且未处于 `2.0 秒` 动作破隐窗口内的敌方队伍视角，必须**整棵渲染层级完全剔除**（含网格、阴影、水面尾波、悬浮尘埃、接网余电光丝与 `Veil` 帷幕边界环）。若被敌方雷达或声呐捕捉，仅允许绘制标准匿名实时信号标，严禁泄露真身型号、帷幕中心或被护航的 `218 / 219` 母核晶舱身份。

## Amalgam 母体体量、囊泡蓄流、活体器官与拟态伏击情报

按 [02D Q440～Q474](0026-amalgam-voluntary-tiering-vesicle-logistics-and-evolution.md)，已取得**实时光学目视**的敌方观察者可见：
- `301 Mother-Mass` 的当前阶梯冠冕（`T1 / T2 / T3`）、软封顶内的物理体型缩放、超封顶内核白炽度分级与 `Degeneration` 退化红缘（`#FF2A55`）；
- `307 Siphon Cyst` 处于常规脉动吐球还是蓄流膨胀态，以及已暴露在局部视野内的在途 `313 Nutrient Vesicle`、导丝局部线段、拔根蠕动态活体器官与 `1.8s / 15s` 进化结茧态。

**必须严格隐藏的私密状态**：母体精确数值储量、腹中正在孕育的产品种类与进度、是否为本席最后一只母体、普通单位与器官的 `Evolution Pool` 累积数值，以及 `351 / 345` 灾变巢开裂发射前的内部育孢进度。**局部视野内的生物导丝必须在敌方光学视野边缘平滑裁切消隐**，严禁让敌方顺着未探索迷雾中的导丝反推远端隐藏母体的坐标。

**纳米拟态隐身（链 ⑤、链 ⑨ 与扎根态 `334～336`）剔除铁律**：潜伏期间对无近距识破（`> 4.5`）的敌方队伍视角完全剔除模型、水下微光与涟漪（被雷达/声呐捕捉时仅显示标准匿名信号标）；一旦进入 **`0.7 秒`（`21 Ticks`）沸腾显形攻击前摇的第 1 帧**，立即解除光学隐身向目视范围内的敌方完整渲染沸腾现形动作，确保公平可读的反制窗口。
