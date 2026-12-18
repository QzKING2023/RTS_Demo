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
