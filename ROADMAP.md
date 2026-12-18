# RTS_Demo · 毕业设计与求职 Demo 开发路线图

**毕业设计交付版（G3）** 用 Atlas 证明训练所得的轻量级 Transformer 能在 Unity 对局中作出可检验的决策。[暂拟题名](docs/capstone.md)为《基于轻量级 Transformer 的即时战略游戏生产决策系统设计与实现》。正式题名和校方时间表待定。

**作品集展示版（G4）** 交付可独立运行的 Windows AI 观战 Demo。评审者能安排 1v1 至 4v4 对局，看出三个阵营如何扩张、把资源转化为战力，并在战后指出哪次决策或损失改变了胜负。设计者能批量重跑对阵，区分阵营与出生位的影响。范围见[首版 PRD](docs/prd/first-release-ai-spectator.md)。

## 从这里继续

**2026-12-17 · 双阵营设计线（独立工作树 `.worktrees/faction-design` / `gemini/faction-design`）已全部定稿收官**：设计者已确认 `Q479～Q482` **[02D-02 Amalgam 生兵与抢残骸细则](docs/gameplay/amalgam/micro-physics.md)** 及 **[Amalgam M8～M10 视觉造型规范](docs/amalgam-visual-design.md)**，连同此前已确认的 Lattice **[02C-02 地形离厂细则](docs/gameplay/lattice/micro-physics.md)** 与 **[Lattice M5～M7 视觉造型规范](docs/lattice-visual-design.md)**（`Q475～Q478`），**`02C / 02D` 玩法分域细则与 `M5～M10` 视觉造型设计双线全部完成（至 `Q482`，未改 Unity 代码或资产）**。后续实装拆票或分批建模入口见[谱系总表交接入口](docs/gameplay/lattice-amalgam-roster.md#新会话接续入口02c--02d-设计收官后实装或建模分流)。

**2026-12-16 · 设计者确认后续所有阵营的建模与修订采用[方案 B 快速送审](docs/agents/blender.md#快速送审)。** 首件能看清轮廓和比例就发预览。设计者审阅期间继续本批专项检查，补齐同屏和 Windows 实机画面。定稿后再打完整评审包。资产质量和集成交付标准不变。

Atlas 从[建模启动提示词](docs/atlas-modeling.md#新会话入口)继续。[本机已验证](docs/agents/blender.md#本机记录)后台建模、Cycles 渲染和 FBX/GLB 回读，新模型的 Unity 导入与绑定按批逐款检查。

**2026-12-17 · [Atlas 移动单位第 2 批](docs/replays/atlas/batch2/README.md)16 款空军建模验收通过。第二轮重构 13 款，保留 128、132、138。移动单位累计制作并验收 30 / 39。** [定稿交付包](docs/replays/atlas/batch2/README.md#定稿交付) · [定稿清单](docs/replays/atlas/batch2/approved.sha256) · [三维评审，按 V 切换](Builds/AtlasBatch2/Gallery/Atlas-Batch2-3D.html) · [五系前后对照](Builds/AtlasBatch2/Gallery/index.html#changes) · [编队总装](docs/replays/atlas/batch2/site.jpg) · [机坪对照](docs/replays/atlas/batch2/apron.jpg) · [Windows 与动作图集](Builds/AtlasBatch2/Gallery/index.html#motion) · [动作短片](Builds/AtlasBatch2/Gallery/Atlas-02-motion.mp4) · [工作间](ArtSource/Atlas/Batch2/README.md)。本批仅作独立预览，C0、实战绑定和 AI 保持原状。

**2026-12-16 · [Atlas 移动单位第 1 批](docs/replays/atlas/batch1/README.md)九款建模验收通过。116 v4 和 118 v5 按本轮送审版定稿。当时移动单位已制作并验收 14 / 39。** [定稿交付包](docs/replays/atlas/batch1/README.md#定稿交付) · [两款三维对照，按 V 切换](Builds/AtlasBatch1/Gallery/Atlas-Batch1-3D.html#changes) · [部署演示](Builds/AtlasBatch1/Gallery/deployment.mp4) · [本机评审图集](Builds/AtlasBatch1/Gallery/index.html) · [九款总装](docs/replays/atlas/batch1/site.jpg) · [十四款对照](docs/replays/atlas/batch1/parade.jpg) · [基地同屏](docs/replays/atlas/batch1/base.jpg) · [定稿清单](docs/replays/atlas/batch1/approved.sha256)。七款陆军和两款工程兵只进入独立预览，C0 目录、实战绑定和 AI 保持原状。168、169 的展示半径暂用 0.78、0.96。

**2026-12-16 · [M1d 战略设施](docs/replays/atlas/m1d/README.md)八款及同屏比例已通过设计者建模验收，按送审版本定稿。Atlas 建筑建模已验收 32 / 32。** [四系总装](docs/replays/atlas/m1d/site.jpg) · [基地同屏](docs/replays/atlas/m1d/base.jpg) · [三维页](Builds/AtlasM1d/Gallery/Atlas-M1d-3D.html) · [Windows 图集](Builds/AtlasM1d/Gallery/index.html) · [评审包](Builds/AtlasM1d/Atlas-M1d-Review.zip) · [定稿清单](docs/replays/atlas/m1d/approved.sha256)。160～167 仅供陆地美术预览。161 保留 16∶9 的[近景裁切记录](docs/replays/atlas/m1d/urp-161-near-raw.jpg)和 [4∶3 完整对照](docs/replays/atlas/m1d/urp-arc-profile-43.jpg)。

**2026-12-16 · [M1c 防御与探测](docs/replays/atlas/m1c/README.md)的 15 款建筑及同屏比例已通过设计者建模验收，按送审版本定稿。** 当时建筑累计制作并验收 **24 / 32**。先对照[五系总装](docs/replays/atlas/m1c/site.jpg)与[沿岸同屏](docs/replays/atlas/m1c/coast.jpg)，再看[三维页](Builds/AtlasM1c/Gallery/Atlas-M1c-3D.html)、[Windows 图集](Builds/AtlasM1c/Gallery/index.html)和[同步环绕](Builds/AtlasM1c/Gallery/fifteen.mp4)。145～159 各自保留独立 ID，现阶段只供美术预览。C0、101 开局身份和 AI 均未改。[定稿清单](docs/replays/atlas/m1c/approved.sha256)记录 62 份源文件与导出。

**2026-12-16 · [M1b 扩张与升级](docs/replays/atlas/m1b/README.md)已通过设计者建模验收，按送审版本定稿。** 当时累计制作并验收 **9 / 32**。[定稿清单](docs/replays/atlas/m1b/approved.sha256)记录 42 份源文件与导出。新增 170～174 五个 ID、九套外观和 17 个升级与部署分件。先看[扩张总装](docs/replays/atlas/m1b/site.jpg)与[升阶总装](docs/replays/atlas/m1b/district.jpg)，再用[三维页](Builds/AtlasM1b/Gallery/Atlas-M1b-3D.html)点选单体、切换三矿布局、阶级、挂件和部署。另有[原生图集](Builds/AtlasM1b/Gallery/index.html)、[72 秒转台](Builds/AtlasM1b/Atlas-M1b.mp4)和[工作间](ArtSource/Atlas/M1b/README.md)。C0 仍由 101 开局，170～175 只独立预览。普通局实际观察到 108 从空槽切换至陆军挂件。

**2026-12-15 · [M1a 开局基地四款及六件同屏](docs/replays/atlas/m1a/README.md)已通过设计者验收，按本轮版本定稿。** [三维预览](Builds/AtlasM1a/Gallery/Atlas-M1a-3D.html)可旋转模型、切换配色和检查出口。[本机评审页](Builds/AtlasM1a/Gallery/index.html)可看[六件总装](docs/replays/atlas/m1a/site.jpg)、[四款同步环绕](Builds/AtlasM1a/Gallery/four.mp4)、三档网格、八席配色与普通对局。108 通用母厂、107 矿机、109 电厂已接入默认外观。目标仍为 12 月 27 日交付[首个可视观战版](#首个可视观战版)。

**2026-12-15 · [Atlas 第 0 批](docs/atlas-modeling.md)五款建模及五车同屏已通过设计者验收。** 以 [111 Linebacker](docs/replays/atlas/111/README.md) 为比例参照，123 和 124 采用修订版。[本机图鉴](Builds/AtlasT1/Gallery/index.html)可看同尺度[新旧对照](docs/replays/atlas/batch0/plates-proportions.jpg)、[同步环绕](Builds/AtlasT1/Gallery/proportions.mp4)、五车编队与真实对局。[图文记录](docs/replays/atlas/batch0/README.md)保留缩略图和验证范围。113 Surveyor、106 Engineer 已进入普通对局，123 Lobber、124 Skipper 先独立预览。移动单位已制作并验收 5 / 39。

**下一步**　从[第 3 批水面单位](docs/gameplay/atlas/surface.md)的 **114 T1 轻型驱逐舰** 开始，先核对水线、吃水和同屏尺度，见[建模交接](docs/atlas-modeling.md#新会话入口)。第 2 批 140 的双火箭巢造型已定稿，武器规则另议。第 1 批[部署和防空分工提案](docs/gameplay/atlas/land.md#第-1-批五款造型与玩法提案)仍待玩法审阅。M1～M3 玩法、实战外观和 AI 接入按实际进度另记。M0 六段真人盲评独立记录。

**建模范围**　Codex 按 [Q435 目录](docs/gameplay/atlas/handoff.md#编号与价格复核)制作 35 款常规军团、3 阶工程兵和 122 巨像，共 39 款移动单位。另列 [M1 建筑阶段计划](docs/atlas-modeling.md#建筑阶段计划)（32 个建筑 ID 均已通过建模验收）。Gemini 并行制作四图。移动单位余下 8 款舰艇和 122 巨像待制作，后续排期需分别估算建模和玩法接入工作量。先联调 1v1 自战与 Windows 观战，再逐图验证 2v2 至 4v4。

### 首个可视观战版

目标是让观众看懂 Atlas 双方如何发展、交战并决出胜负。Gemini 正在制作四张地图，1v1、2v2、3v3、4v4 各一张。四图均列入本周期开局与完赛验收目标。

| 检查项 | 通过条件 |
| --- | --- |
| 地图与画面 | 各图按对应人数完成[出生、生产出口与通行检查](docs/map-reachability.md)。全图能辨认双方基地、资源区和争夺路线，拉近后能分清敌我、出兵和交火。检查实战中有无地形穿插、遮挡或部队长期堵塞。 |
| 规则 AI | 复用 C0，允许硬编码，无需训练或搜索。各席按本队已知信息发展经济、持续生产、侦察和进攻。遇袭能回防或换取对方目标，受阻或损失后能重新组织，有优势时能推进到敌方核心。逐席排查长期空转、反复折返和无效送兵。 |
| 独立完赛 | Windows 包能启动四种对局，全程无需人工下令，按正常胜负规则结算并可重开。每图保留一场完整记录，换种子或互换出生位复查。记录版本、配置、终局、关键攻守片段和已知问题。超时、强制判胜或脚本指定赢家均不算通过。 |

已有 [C0 四场记录](docs/c0/79.md)仅覆盖 Twin Straits 和种子 42。新图与同阵营自战需另验。优先保证实战可读性和自然完赛，暂不以完整 02B、全量建模、正式菜单或 G1 为前置条件。此版单独验收，保留 G1～G4 原标准。

### 研究与玩法线交接

**2026-12-15 · [03A 首批 #87](https://github.com/QzKING2023/RTS_Demo/issues/87) 已在本地 `codex/87-integration` 完成实现与工程复验，待设计者审阅。** 见[复现步骤](docs/ai/03a/README.md)、[配对摘要](docs/ai/03a/summary.json)与[集成审查](docs/ai/03a/review.md)。复验所用代码为 `04a06ae`。

普通 1v1 中，原版观察、同权限规则和两张指定首单均由观战与批跑独立运行。首个双候选在第 451 Tick，60 秒净战损两路均为 −35，判为无偏好。种子 42 仅供诊断。采样、训练和 Unity 本地推理另立规格，G1 尚未通过。

[AI-02·1 首单配对实验](docs/ai/02-first-experiment.md)于 2026-12-14 整体验收。[C0 原型](prototype/ai-02/README.md)先验证同一座母厂能分别受理生产 111 和升 T2。日常对局仍用规则 AI，尚未训练权重。G0 的技术范围已确认。

1. **审阅首批实战证据。** 对照[四张子票](docs/ai/README.md#03a-首批工程交接)检查本队观察、实际受理、交付与失厂。同一开局第 541 Tick，原版没有发令，换成两张指定首单后偏好先产 111。
2. **后续采样与训练另立规格。** 按[分组与停止条件](docs/ai/02-first-experiment.md#样本从哪里来)寻找两种选择各自有利的局面。种子 42 只用于诊断。G1 仍需训练、Unity 本地推理和模型改变实际订单的证据。
3. **玩法线已在 `.worktrees/faction-design` 完成阶段 `02` 三阵营玩法定型及双阵营视觉造型规范全部定稿（`02A～02D` 至 `Q482`，含 [02C Lattice 分册](docs/gameplay/lattice.md) + [细则](docs/gameplay/lattice/micro-physics.md) + [M5～M7 造型册](docs/lattice-visual-design.md)、[02D Amalgam 分册](docs/gameplay/amalgam.md) + [细则](docs/gameplay/amalgam/micro-physics.md) + [M8～M10 造型册](docs/amalgam-visual-design.md) 与 `02A / GLOSSARY` 同步修订）。** 无需等待 G1 通过，后续按优先级分批实装并做受控/对局验证。AI 专题单独记录，不占用玩法题号。

**已有依据**　[C0 功能与一致性](docs/c0/README.md)、[01 战略缩放与 Windows 开发验证版](docs/zoom-acceptance.md)已验收。[02A 八个主题](docs/gameplay/framework.md)与 [02B Atlas 至 Q435](docs/gameplay/atlas/handoff.md)设计已确认。新规则与模型决策仍待实装和对局验证，详见[历次设计与验证记录](#历次设计与验证记录)。

## 交付里程碑

毕设与作品集共用仿真、训练工具与观战记录。**G3 可在 03B 验收并备齐实验材料后独立交付**，对手可以使用规则策略。其余阵营、全量美术、扩展地图与完整菜单都不阻塞毕设。G4 仍须通过阶段 10 的全部验收。

| 节点 | 当前状态 | 验收时要拿出的证据 |
| --- | --- | --- |
| G0　选题与研究范围 | [技术范围已确认](docs/ai/02-first-experiment.md)，[正式题名与校方时间待定](docs/capstone.md) | 记录拟题与正式题名的状态、模型权限、实验问题、规则版本和对照方法。校方要求另记，技术原型可先行。 |
| 首个可视观战版 | [12 月 27 日目标](#首个可视观战版)，四图制作中 | 单阵营规则 AI 在四张对应人数的地图上自主完赛，保留 Windows 包、逐图记录与关键画面。 |
| G1　原型可行性 | [首单配对可复现](docs/ai/03a/README.md)，尚未训练和接入权重 | 用 C0 采集数据、训练轻量级 Transformer。在 Unity 加载权重，同一局面下对照模型与规则策略，核对不同的实际受理订单和后果。 |
| G2　中期检查版 | 待开始 | 演示一场可复现的 Atlas 1v1，展示与规则策略的对照、初步训练结果及一次决策的后果。 |
| G3　毕业设计交付版 | 待开始 | 03B 通过。保存可运行版本、训练程序、Atlas 权重、选品与升阶判例、独立测试、复现步骤、实验分析和[论文材料](docs/capstone.md#实验与交付材料)。 |
| G4　作品集展示版 | 待开始 | 10 通过。Windows 包逐阵营展示训练权重改变实际命令，复核[三组投资取舍](docs/ai/01-decision-boundaries.md#三阵营的投资取舍)，完成观战、批跑与复盘。 |

## 交付顺序

**2026-12-15 调整**　提前开展 07 的四图制作与接入，配合规则 AI 和必要的战场表现完成首个可视观战版。03A 首批审阅可并行，后续训练和 02C、02D 不阻塞本次交付。03 仍分为共用能力、Atlas 毕设验证和三阵营适配，分别验收。04 与 05 继续按[美术会话表](#美术会话表)交错制作。

| 阶段 | 状态与记录 | 完成时应能看到什么 |
| --- | --- | --- |
| 01　基础画质、战略缩放与构建 | [规格 #80](https://github.com/QzKING2023/RTS_Demo/issues/80) [已验收](docs/zoom-acceptance.md) | **开发验证版**能独立开局。滚轮可从全图直接拉近到指针所指的战场，普通近景仍能看清队形。留存同一路径调整前后的连续画面，检查落点、俯角、平滑度、清晰度和闪烁，记录美术评审条件与剩余问题。 |
| 02　三阵营玩法定型 | [02A～02D 全部设计及细则已验收定稿（至 Q482）](#02-的四步安排)，新机制与首轮参考值待实装与对局验证 | 逐阵营定下经济、科技、兵种、建筑和影响造型与动作的规则。对关键取舍列出可知情报、可选动作和结果。优先实装 Atlas 实验依赖的规则并用受控局面验证。 |
| AI-01　设计目标与决策边界 | [AI-01·7 整体验收通过](docs/ai/01-decision-boundaries.md) | 已区分 G3 和 G4 权限、共用信息与阵营动作，留下可比局面、反例及待实测问题。 |
| AI-02　首个实验与可行性设计 | [AI-02·1 整体验收通过](docs/ai/02-first-experiment.md) | 已确认首单配对、对照、数据来源和成败判据。[C0 订单验证](prototype/ai-02/README.md)已交给 03A。 |
| 03A　规则基线与训练环境 | [首批 #87 工程复验完成，待审阅](docs/ai/03a/review.md) | 已在观战与批跑复现同一首单配对。后续实现批量采样、训练和策略切换，复用指令校验和结算，追溯输入、候选、选择、实际命令和结果。 |
| 03B　Atlas 训练与实战验证 | 待 03A 和所选版本的 Atlas 规则验证通过 | 固定实验版本，训练 Atlas 权重并在 Unity 本地推理。用受控对照和普通 1v1 解释真实决策、失败案例及开销，完成 G2 至 G3 所需验证。 |
| 03C　三阵营玩法适配 | 待各阵营机制可用后分批验证 | 用普通对局核查规则负责的 Atlas 核心专精、建筑转移和工程兵补充。为 08 验证三方的候选与执行，包括母厂转产升阶、网络扩张与断网恢复、母体分裂与保阶。 |
| 04　全单位与建筑建模 | [Atlas 移动单位已制作并验收 30 / 39](docs/atlas-modeling.md)，[Atlas 建筑 32 / 32 已验收，M1a～M1d 定稿](docs/replays/atlas/m1d/README.md) | 按 02 确认的清单逐项核对稳定 Unit ID、三维外观、剪影、尺寸、可动部件和细节切换。每项都能在预览与实战中查看。 |
| 05　动画与战场表现 | 待开始 | 三方的移动、生产、交战、受击、摧毁与残骸表现符合各自的阵营特征，动画和特效与真实事件一致。完成混编复查，产出**内容整合版**，验证独立包能加载全部资产并完成对局。 |
| 06　整体视觉打磨 | 待开始 | 在完整阵容下统一地形、材质、光照、接触阴影、水面与水下氛围。近景、战术距离和全图都能分清通路、归属及事件。复查开启本地推理时的独立包观战体验。 |
| 07　扩展地图 | [四图制作中，待接入与验证](#首个可视观战版) | 每张新地图都能说明它如何改变扩张路线、资源争夺或部队构成，并有[出生、生产出口与通行验证](docs/map-reachability.md)和自然对局记录。沿用首次训练前划分的训练、验证与独立测试用途。 |
| 08　三阵营权重与平衡 | 待开始 | 完整规则下复测 Atlas 权重，按需重训。训练并验证 Lattice 和 Amalgam 权重。逐阵营核对[生产、科技与投资取舍](docs/ai/01-decision-boundaries.md#三阵营的投资取舍)。跨地图、种子、对手与互换出生位检查泛化、侦察、应变、团队协同、僵局和胜负。固定规则比较策略，固定策略版本比较平衡调整。 |
| 09　菜单与战后复盘 | 待开始 | 从主菜单快速观战、自定义对局、进入批量分析、调整设置或退出。能预览地图、配置席位与种子。复盘时结合策略来源、关键命令、曲线和战损解释转折，再战或返回主菜单。 |
| 10　交付验收 | 待开始 | 完成集成审查、修复与回归。在 2560×1600 和 2560×1440 下通过完整流程、视觉和性能验收。逐阵营核对[权重、实际决策与复现证据](#对战-ai-的交付范围)。保存**作品集展示版**、对应提交、运行说明、验收记录和已知限制。 |

## 对战 AI 的交付范围

- **共用边界**　按 [ADR-0024](docs/adr/0024-policy-authority-and-candidate-actions.md)，战略 AI 负责侦察、攻守、调派与协作，阵营教条按本队可知信息列候选，模型在授权内拍板，仿真校验与结算。预算预测只提示风险，经济抢救预先交给规则。保留规则 AI 供训练、对照、调试和担任对手。
- **毕设**　只要求 Atlas 特化的轻量级 Transformer 与训练所得权重。逐座空闲母厂选择当前挂件下的具体常规军团产品、升一阶或主动等一轮。工程兵补充、改装、在制换单与跨厂调度归规则。详见[交付边界](docs/ai/01-decision-boundaries.md#两项交付)。
- **完整 Demo**　Atlas、Lattice、Amalgam 各自需要可用权重和实际命令证据。除生产与科技外，[三组取舍](docs/ai/01-decision-boundaries.md#三阵营的投资取舍)分别为保留原单或转产、优先投资中继或坞口、立即分裂或积蓄保阶。核心专精和建筑转移归规则。参数共享和文件组织后定。
- **版本与证据**　C0 原型和正式实验分别记录规则、数据、权重及推理配置。规则变化后复测受影响的选择，再决定是否重训。分别验证[同版本](docs/determinism.md)观战与批跑独立推理时的逐 Tick 一致性，以及按已记录指令重跑的结果。详见[实验记录要求](docs/ai/README.md#实验记录与复现)。

## 02 的四步安排

| 步骤 | 状态 | 设计重点 |
| --- | --- | --- |
| **02A　全局玩法框架** | [八个主题设计已确认](docs/gameplay/framework.md)，机制待验证 | 从战争节奏推导经济、生产与科技的取舍，明确战术生态位、战斗、四作战域、情报与终局规则。 |
| **02B　Atlas · 阿特拉斯重工** | [Q435 设计整体验收通过](docs/gameplay/atlas/handoff.md) | [12 个专题](docs/gameplay/atlas/README.md)已完成设计。保留受控场景、跨阵营对照与平衡验证。 |
| **02C　Lattice · 晶格网络** | [Q475～Q478 细则与视觉规范已确认定稿](docs/gameplay/lattice.md) | 已完成[核心专题](docs/gameplay/lattice.md)、[地形遮挡与离厂对位细则](docs/gameplay/lattice/micro-physics.md)及 [M5～M7 视觉造型规范](docs/lattice-visual-design.md)。锁定多母核阶梯投送、高台崖边遮挡几何、陆/水双坞分工与净空、4 席耗能隐身及 65 款资产单色防撞脸标准，待分批实装与建模。 |
| **02D　Amalgam · 融聚母群** | [Q479～Q482 细则与视觉规范已确认定稿](docs/gameplay/amalgam.md) | 已完成[核心专题](docs/gameplay/amalgam.md)、[生兵矿球与抢残骸近战细则](docs/gameplay/amalgam/micro-physics.md)及 [M8～M10 视觉造型规范](docs/amalgam-visual-design.md)。锁定母体 `3.20` 软封顶与 12 方向吐兵、4 母围喂泰坦大茧、`313` 矿球绕坡道穿友军、抢残骸两轮平分、喂器官搬家保进度、`0.70s` 现身前摇与后退打空规则及 49 款资产单色防撞脸标准，待分批实装与建模。 |

每个阵营按[设计阶段分会话](docs/gameplay/README.md#阵营内的会话拆分)。Atlas 的[专题顺序](docs/gameplay/atlas/README.md#建议顺序)保留作参考。每定下一个阵营，都用同一组战场问题复核 02A，向 03C 交接可观察的选择与反例。08 再结合多地图、多种子的对局调整数值。

## 美术会话表

按[快速送审流程](docs/agents/blender.md#快速送审)先看造型和比例。实机表现以 Windows 独立包原生画面为基准，普通近景与战术俯角分别为 55° 和 65°。此前用户只在 Unity Game 视图（Free Aspect，Scale 1.5×）观察到明显模糊和锯齿。截图机位与时刻不同，预览问题成因未定，暂缓调整 URP。

本轮按 [Atlas 第 0～5 批](docs/atlas-modeling.md)推进，沿用 M0 样模复审，提前做 M2～M4 和工程兵。[M1 建筑](docs/atlas-modeling.md#建筑阶段计划)独立跟踪，与移动单位同屏验收。下表保留全项目编号，其余工作按行推进，逐阵营验收。完成一项时在编号旁链接对应记录。

| 顺序 | 建模或准备 | 动画或验收 |
| --- | --- | --- |
| 样模复审 | **M0**　[Linebacker（111）建模已验收](docs/replays/atlas/111/README.md)，Dart（214）、Lobe Guard（311）沿用现有样模。统一尺寸参照、细节档位、枢轴和动作挂点的制作规范。 | 全量制作前，在近景与战术距离完成[六段真人盲评](docs/replays/comparison/README.md)，记录阵营判断和识别依据。 |
| Atlas | **M1**　核心基地、行星要塞、核心雷达设施、通用母厂与其他建筑（[M1a 四款已验收](docs/replays/atlas/m1a/README.md)，[M1b 五款已验收](docs/replays/atlas/m1b/README.md)，[M1c 十五款已验收](docs/replays/atlas/m1c/README.md)，[M1d 八款已验收](docs/replays/atlas/m1d/README.md)）<br>**M2**　陆地单位（[第 0 批五款已验收](docs/replays/atlas/batch0/README.md)，[第 1 批九款已验收](docs/replays/atlas/batch1/README.md)）<br>**M3**　海面、水下与空中单位（[第 2 批空军 16 款已验收](docs/replays/atlas/batch2/README.md)）<br>**M4**　高阶特色单位与实验级巨兽 | **A1**　机械联动、建筑转移、工作状态与生产<br>**A2**　交战、受击、摧毁与残骸 |
| Lattice | **M5**　三阶一体母核心（201）、母核晶舱（218/219）、中继桩（213）、折跃坞口（208）与其他建筑<br>**M6**　常规海陆双向作战与支援单位<br>**M7**　高阶特色单位、战略巨构与实验级巨兽（217 Tesseract）<br>*（[M5～M7 视觉造型规范已确认定稿](docs/lattice-visual-design.md)）* | **A3**　悬浮、晶环升阶、上岸折鳍锁鱼雷、跳线与断网状态<br>**A4**　交战、折射破隐、受击、摧毁与残骸 |
| Amalgam | **M8**　无上限母体核心（301）、有线汲取囊泡（307）与营养囊球（313），先验证缩放软封顶与分裂吐球<br>**M9**　九链常规双形态作战单位与活体器官<br>**M10**　高阶巅峰体与实验级巨兽（312 Bloom Titan）<br>*（[M8～M10 视觉造型规范已确认定稿](docs/amalgam-visual-design.md)）* | **A5**　软体运动、跨水际 GPU 变形、吞噬进化与退化红缘<br>**A6**　`0.7s` 沸腾显形出刀、交战、受击、坍缩与残骸 |
| 混编复查 | **V1**　对照清单检查三方同场的识别度、席位色、战略缩放和残骸。 | 切换观察方检查情报边界。纯外观变更前后以同配置、同种子核对模拟摘要。 |

制作投入沿用[美术规范的 S、A、B 分级](docs/art-bible.md#35-roster-coverage-and-longer-term-direction)。指挥核心、实验级巨兽与标志性建筑优先做专属造型和动作。按[外观资产决策](docs/adr/0013-unit-presentation-assets.md)与[接入说明](docs/unit-appearances.md)共用预览和实战资产，保持模拟尺寸独立。

## 起点与验收依据

- **对局与 AI**　[C0 验收](docs/c0/README.md)（[规格 #70](https://github.com/QzKING2023/RTS_Demo/issues/70)，复验提交 `830196f`）记录了 1v1 至 4v4 四场普通对局从开局到终局的逐 Tick 一致性。[逐席记录](docs/c0/79.md#逐席记录)中，四场的 Atlas 母厂均停在 T1，4v4 的 6 号 Amalgam 席位终局有 252 个母体。四场都使用 Twin Straits 和种子 42。这些现象留给 02、03 和 08 调查，尚不足以判定平衡性。
- **美术**　C0 时[默认目录](Assets/RtsDemo/Units/DefaultUnitCatalog.asset)有 49 项，Atlas 22、Lattice 17、Amalgam 10。三方各有一个独立三维样模，其余 46 项待扩展。已有六段交战片段，真人盲评结果待记录。实际制作范围随 02 更新。
- **地图与界面**　已有 Twin Straits、Split Basin、High Cliffs 三个预设，以及对局配置、统计抽屉、终局重开和批跑入口。可从开阔平原、峡谷、内海、集中与分散矿点等方案中选取有明显差异的布局。首版合计 5～7 张是建议，数量按实际评审调整。
- **发布**　沿用[同版本验证](docs/determinism.md)、[Windows 普通局验收条件](docs/benchmark.md#boundaries-and-units)与[观战视角目标](docs/art-bible.md#46-spec-b-frame-time-targets)，分列普通局、规模验证和合成负载的证据。C0 本轮只完成了功能与一致性验证。规划、启动或续跑性能测试前先做[预算检查](docs/benchmark.md#benchmark-budget-check)。

## 历次设计与验证记录

**2026-12-17 · [02D-02 Amalgam 生兵与抢残骸细则](docs/gameplay/amalgam/micro-physics.md)与 [M8～M10 视觉造型规范](docs/amalgam-visual-design.md)（Q479～Q482）确认定稿，02C/02D 玩法与视觉设计双线收官。** 在 `.worktrees/faction-design` 锁定母体 `5,166` 矿半径 `3.20` 软封顶、外圈 12 方向吐兵与 4 母围喂 `312` 泰坦大茧，`313` 矿球绕坡道穿友军与母体死后残骸结算，多单位抢残骸两轮平分、结茧匀速涨血、喂器官升级中途搬家保进度，以及 `4.5` 贴脸圈同步起算 `0.70s` 现身前摇与后退打空规则，核对四组跨阵营对打时间账；同时锁定全部 49 个现役 `Unit ID` 的 `65°` 单色防撞脸轮廓、水陆/搬家双形态、三阶升级长相规矩、配色比例与 `M8～M10b` 六小批快速送审计划。未改动 Unity 代码或资产。

**2026-12-17 · [02C-02 Lattice 地形离厂细则](docs/gameplay/lattice/micro-physics.md)与 [M5～M7 视觉造型规范](docs/lattice-visual-design.md)（Q475～Q478）确认定稿。** 在 `.worktrees/faction-design` 锁定高台悬崖遮挡条件（$d_{\text{high}} < d_{\text{low}}$）、平缓海岸陆水贴边相连、贴岸水坞海向 `+0.40` 挪位出 `246` 巨舰与深水 `≥ 10` 造潜艇、`216` 射界与停稳、隐身 `15%` 回充重隐、多武器优先扣费及晶舱扎根单向涨上限规则，核对四组跨阵营对位时间账；同时锁定全部 65 个现役 `Unit ID` 的 `65°` 单色防撞脸轮廓、三阶升级结构规矩、配色占比与 `M5a～M7` 六小批快速送审计划。未改动 Unity 代码或资产。

**2026-12-17 · [02C / 02D 二轮核心机制校准（Q471～Q474）与全局视觉圣经/情报边界同步](docs/art-bible.md)。** 在 `.worktrees/faction-design` 确认并落实四项关键调整：放宽 Lattice 部队接网余电至任一已建成连通建筑（[ADR-0021](docs/adr/0021-lattice-onboard-energy.md)）、将陆地与水面 `208 War-Gate` 改为陆空门/海空门各有侧重分工（[ADR-0025](docs/adr/0025-lattice-multi-core-topology-and-optical-cloak.md)）、将 `307 Siphon Cyst` 升级统一为与母体同源的蓄流主动升级、将全部战术与高阶战略活体器官扩展为 `334～351` 可主动升级且保留拔根蠕动机动体系（[ADR-0026](docs/adr/0026-amalgam-voluntary-tiering-vesicle-logistics-and-evolution.md)）。同步升级 [美术圣经](docs/art-bible.md) 与 [队伍视角情报边界 ADR-0011](docs/adr/0011-team-view-information-boundary.md)，清理旧 `Sub-Core` 残留并补齐双阵营视觉状态、`LOD3` 战略符号及零泄密剔除规则。

**2026-12-17 · [M3 · Atlas 第 2 批空军建模验收通过](docs/replays/atlas/batch2/README.md)。** 105、121、128～141 共 16 款。[鱼雷机](docs/replays/atlas/batch2/compare-maritime.jpg)改为半埋挂架和内置重雷舱，[炮艇](docs/replays/atlas/batch2/compare-gunships.jpg)与运输机改用封闭式矢量喷气发动机。两轮[编队净空](docs/replays/atlas/batch2/groups.txt)共查 18,396 个模型实例。[98 份定稿摘要](docs/replays/atlas/batch2/approved.sha256)与[第二轮送审清单](docs/replays/atlas/batch2/review.sha256)一致。另有[三档 FBX 和动作检查](docs/replays/atlas/batch2/clearance.txt)及 [64 张 Windows URP 独立取景](docs/replays/atlas/batch2/native.txt)。[专项 EditMode](docs/replays/atlas/batch2/editmode.txt)通过 43 项，延长 141 离舱行程后复测 38 项均通过。[三个定稿包](docs/replays/atlas/batch2/README.md#定稿交付)已解压复核。玩法接入和实战表现另行验证。

**2026-12-16 · [M2 · Atlas 第 1 批建模验收通过](docs/replays/atlas/batch1/README.md#定稿交付)。** 设计者确认 116 v4 与 118 v5 通过，连同此前七款共九款定稿。三份总装和九款单体的 [57 份文件摘要](docs/replays/atlas/batch1/approved.sha256)与送审稿一致。[离线评审包](Builds/AtlasBatch1/Atlas-Batch1-Review.zip)、[Blender 源包](Builds/AtlasBatch1/Atlas-Batch1-Blender.zip)、[Unity 预览增量](Builds/AtlasBatch1/Atlas-Batch1-Unity.zip)均已解压核对，[校验文件](Builds/AtlasBatch1/review.sha256)覆盖三包和两个入口。独立预览未改变游戏规则或默认外观。

**2026-12-16 · [M2 · 七款通过，两款复审](docs/replays/atlas/batch1/README.md#两款复审)。** 设计者通过 102、115、125、126、127、168、169 的建模，[42 份文件](docs/replays/atlas/batch1/approved-seven.sha256)已核对。[116 v4](docs/replays/atlas/batch1/flak-update.jpg)为双联装 40 mm 机炮。[118 v5](docs/replays/atlas/batch1/mech-update.jpg)改为宽肩、低位驾驶舱和分趾屈膝底盘，保留右臂长管单炮。仅重建两款预览 Prefab，[21 项相关 EditMode](Builds/AtlasBatch1/Checks/second.xml)通过。Windows URP [15 张新取景](docs/replays/atlas/batch1/native.txt)覆盖两款及对应系列。游戏参数和默认绑定未变。

**2026-12-16 · [M2 · 五款按反馈修订](docs/replays/atlas/batch1/revisions.jpg)。** 115、126 降低炮架并加装可部署支腿，116、127 分别采用大口径单管和弹炮组合，四车更新至 v3。118 v4 改为中央驾驶舱和右前臂单门长炮。另四款保留原稿。Windows URP 独立预览复拍 [37 张](docs/replays/atlas/batch1/native-first.txt)，补支腿动作，复测 [20 项 EditMode](Builds/AtlasBatch1/Checks/revision-support.xml) 全过。三维页支持同机位对照，已查当轮同屏动作净空。

**2026-12-16 · [M2 · Atlas 第 1 批初稿送审](docs/replays/atlas/batch1/README.md)。** 102、115、116、118、125～127、168、169 共九款。[九款总装](ArtSource/Atlas/AtlasBatch1.blend)和[含 T1 的十四款总装](ArtSource/Atlas/AtlasBatch1Parade.blend)使用相对引用。三档回读与姿态检查通过。Windows URP 在 Tick 0 独立取景，保留五组 55°、65° 原图与水面、姿态和配色对照。相关美术 EditMode 68 项通过，118、168、169 远景修订后复测本批 12 项通过。定稿、实战接入及 AI 使用待后续确认。

**2026-12-16 · [M1d · 战略设施建模验收通过](docs/replays/atlas/m1d/README.md)。** 设计者确认 160～167 八款及同屏比例，M1 建筑建模验收 32 / 32。[定稿清单](docs/replays/atlas/m1d/approved.sha256)与原送审清单一致。[四系总装](ArtSource/Atlas/AtlasM1d.blend)、[基地总装](ArtSource/Atlas/AtlasM1dBase.blend)、三档导出及独立预览就绪。专项美术 EditMode 53 项通过。Windows URP 抽查 55°、65°、运行与停机，保留 16∶9 和 4∶3 取景对照。M1a～M1c 原清单 123 份均吻合。本批没有接入正式玩法、实战外观或 AI。

**2026-12-16 · [M1c · 防御与探测建模验收通过](docs/replays/atlas/m1c/README.md)。** 设计者确认 145～159 五系三阶共 15 款及同屏比例按本轮送审版本定稿，建筑建模累计验收 24 / 32。保留[五系总装](ArtSource/Atlas/AtlasM1c.blend)、[沿岸总装](ArtSource/Atlas/AtlasM1cCoast.blend)、九色、三档、24 种陆水形态和状态对照。Windows 按 55°、65° 两种预设逐排取景。普通 Twin Straits 种子 42 镜像 1v1 于 Tick 17,586 完赛，抽查未混入预览模型。EditMode 1,009 通过，PlayMode 115 通过、5 项按配置跳过，零失败。M1a、M1b 两批定稿清单未变。M1c 正式玩法、实战外观与 AI 使用仍待实装。

**2026-12-16 · [02C Lattice](docs/gameplay/lattice.md) 与 [02D Amalgam](docs/gameplay/amalgam.md) 玩法设计总纲（Q436～Q470）。** 在独立工作树 `.worktrees/faction-design` 完成双阵营八项交付分册、首轮数值算例（算力 `100/300/1000 BP`、机载储能与四席隐身沙漏、母体门槛/保底 `600→1400/800→4800/2640`、`5s` 营养囊球 `20/65/180`、全员吞噬 $\eta=0.75$ 与九链 $\Delta C$ 守恒表）、两轮水域与 `S1～S7`、`E1～E6` 三阵营横向总复核，并同步修订 `02A` 与 `GLOSSARY.md` 受影响条目。仅静态推演，尚未修改 Unity 资产或运行实测。

**2026-12-16 · [M1b · 扩张与升级建模验收通过](docs/replays/atlas/m1b/README.md)。** 设计者确认 170～174 九套外观及 17 个升级与部署分件按本轮版本定稿，建筑建模累计验收 9 / 32。 [扩张区](ArtSource/Atlas/AtlasM1b.blend)和[升阶区](ArtSource/Atlas/AtlasM1bUpgrades.blend)按 02B 比例链接。已检查四仓围矿、三种矿区摆放、浮式基础、转移前后形态、三档网格和九色。108 仅按可见的生产状态显示三种挂件和阶级。Windows Twin Straits 种子 42 普通 1v1 在 Tick 17,586 完赛，观测到 T1 陆军模块与 111 交付，其他挂件及高阶只在受控检查中验证。EditMode 992 通过，PlayMode 115 通过、5 项按配置跳过，均零失败。新建筑正式玩法、A1 连续动作及真人辨识仍待跟进。

**2026-12-15 · [M1a · Atlas 开局基地建模验收通过](docs/replays/atlas/m1a/README.md)。** 设计者确认 175、108、107、109 四款及与 106、111 的同屏比例，按首次送审版本定稿。建筑建模验收累计 4 / 32。[六件总装](ArtSource/Atlas/AtlasM1a.blend)以 106、111 为比例参照。三档导出已复测门洞和吊具净空。Windows Twin Straits 1v1 种子 42 记录至 Tick 1560，确认两侧 AI 建成 107、109、108 并交付 111。现行目录缺少 175，核心门与母厂行车动作只在预览里演示。切换三款建筑外观后前 640 Tick 摘要一致，相关 EditMode 131 / 131、PlayMode 51 / 51 通过。[复现步骤](ArtSource/Atlas/M1a/README.md)区分取景包和正常 Windows 构建。

**2026-12-15 · [M2 · Atlas 第 0 批建模验收通过](docs/replays/atlas/batch0/README.md)。** 设计者确认 111、113、123、124、106 的建模与[五车同屏](docs/replays/atlas/batch0/plates-squad.jpg)通过。123、124 以[对照图](docs/replays/atlas/batch0/plates-proportions.jpg)右列为准。保留本批作为后续 Atlas 造型和比例参照。移动单位建模验收累计 5 / 39。

**2026-12-15 · [M2 · 第 0 批比例修订](docs/replays/atlas/batch0/README.md#比例修订)。** 根据设计者反馈，123 改为较长的单线斜向轮廓，124 收细并延长双管。保留 111、113、106 的原模型。两款均已更新 Blender 源工程、三档 FBX、AO、URP 预览和五车总装图。相关 EditMode 86 项、PlayMode 45 项通过。Windows 取景包和普通包均构建成功，普通包启动及正常关闭通过。123、124 的玩法和 AI 接入另列。

**2026-12-15 · [M2 · Atlas 第 0 批五车对照初版](docs/replays/atlas/batch0/README.md)。** 在 `14d765b` 与现有 111 工作区基础上新增 113、123、124、106。[五车总装](ArtSource/Atlas/AtlasT1.blend)引用原始可编辑工程。[Windows 四车环绕](Builds/AtlasT1/Gallery/four.mp4)和 55°、65° 画面均已检查。Twin Straits 种子 42 的普通 1v1 在 Tick 276 观察到 106，在 Tick 452 观察到 113。123、124 缺少当前玩法定义，只进入美术预览。相关 EditMode 84 项、PlayMode 45 项通过，113 与 106 的双车路线启停新外观后连续 48 步摘要一致。普通 Windows 包已验证启动、正常退出。此轮验收只覆盖建模与相应外观接入。

**2026-12-15 · [M0 / M2 · 111 Linebacker](docs/replays/atlas/111/README.md)。** 基线 `14d765b` 加工作区改动。三档 5,760 / 1,632 / 304 三角面，相关 EditMode 78 项、PlayMode 41 项通过，固定交战摘要一致。Windows 正常包已构建并检查启动。受控编队和普通开局分别取证。设计者已通过 111 单款建模验收。真人盲评、性能与四图完赛另验。

**2026-12-15 · [03A 首批工程复验](docs/ai/03a/review.md)。** 以 `93ffd10` 为 C0 对照，在 `04a06ae` 核对普通观战和批跑。首个配对中，生产 111 在第 540 Tick 交付，升级单因失厂于第 2,616 Tick 取消。两路整局均为 Bravo 胜。未验证升级对胜率的影响，正式 Atlas 40 秒升阶另验。

**2026-12-14 · [AI-02 首单验证](prototype/ai-02/README.md)。** 在 `93ffd10` 的独立导出中，[6 项 EditMode 测试](prototype/ai-02/results.txt)通过。Twin Straits、种子 42 的普通 1v1 有 1,448 次双候选，分布在 112 段空闲期，原升级预算均未通过。0 号席 Tick 451 只改一单，111 在 Tick 540 交付，另一分支升阶获受理后于 Tick 2616 失厂取消，两路均由 Bravo 获胜。充足供给的受控续单中，先升厂让 115 早 3 秒交付。尚无模型或泛化证据。

**2026-12-14 · [AI-01·1～7](docs/ai/01-decision-boundaries.md#设计者确认) 已确认。** [C0 静态核查](docs/ai/01-decision-boundaries.md#c0-核查与-ai-02-交接)发现，当前规则先决定是否升级，提交时还会复查预算。既有普通局记录不能说明两项同时可选的次数。AI-02 须分开记录原定规则、真实选择、主动等待、规则接管、未发令、拒绝和执行后果。C0 升 T2 基础 6 秒，02A 首轮设计 40 秒，实验按版本分开。

<details>
<summary>展开 02A、02B 的判例、静态推演和待实装项</summary>

**02A 全局玩法框架已确认 8 / 8 个主题，讨论至 Q245。** [八主题汇总](docs/gameplay/framework.md)列出共通规则、跨主题判例、首轮参考值和三方各自需要回答的问题。[战略博弈与终局 Q214～Q245](docs/gameplay/strategy-endgame.md)确认公开出局席位、队伍、时间与状态，隐藏核心位置仍受情报限制。席位淘汰后若比赛继续，独立生效的在途攻击仍可命中。[正式终局](docs/adr/0005-simulation-determinism-and-rule-equivalence.md#02a-斩首与终局殉爆)截断后续战斗伤害。[批跑未决](docs/adr/0014-match-duration-and-assassination.md)分为持续僵局与时长上限两类。

**验证进展。** 科技算例与[战斗目录算例](docs/gameplay/combat-damage.md#c0-现行参照)已复核，[九种离厂布局](docs/gameplay/factory-exit.md#二维推演)已完成独立二维推演。[C0 目录与代码核对](docs/gameplay/unit-roles.md#c0-现行参照)发现三方均缺少直接对空的 T3 常规兵种，留给 02B～02D。C0 光束可以越过普通敌方前排，Lattice 机动单位的光束直接扣席位能量。新规则、[两轮守矿](docs/gameplay/unit-roles.md#外围矿点防空对照)、[三组地形](docs/gameplay/combat-damage.md#对照局面)与[供能对照](docs/gameplay/combat-damage.md#供能算例)尚待 Unity 实现与验证。

**2026-12-14 · [Q321～Q322 全局修订](docs/gameplay/economy.md#出生区与外围矿点)。** 天然矿点只在可建陆地生成，包括沿岸和岛屿。保留每席 6～9 处、出生区 3 处的参考量及现场发现规则。海图按同一总量将矿点移到陆地。[C0 地图](docs/gameplay/economy.md#现有地图与产线能否匹配)仍含海底矿点，普通 AI 会跳过。[两轮水域对照](docs/gameplay/domains-intel.md#对照局面)先在固定水域查探测与交战，再比较保护水上扩张、运输和增援路线的能力。C0 的 5 个反潜定义均自带声呐。跨水面近距识别暂取观察者光学范围的一半。

**2026-12-14 · [02B-03 Atlas 陆军](docs/gameplay/atlas/land.md)风格方案通过，已交接至 Q413。** [机甲直射](docs/gameplay/atlas/land.md#攻城机甲与地面点防御)超出自身光学，射程压过低阶地面点防御，可与 T3 正面对抗。11 款规格与数值待实装验证，02B-08 联查点防御。[02B-04 空军](docs/gameplay/atlas/air.md)16 款设计风格通过至 Q416。 [02B-05 运输与投送](docs/gameplay/atlas/transport.md)整体通过至 Q421。Q417、Q420 替换 Q416，总运载量 4 / 12 / 32，按乘员阶梯占 1 / 2 / 4，可跨阶混装。悬停分批交接，坠机时舱内全损。仅静态推演，待实装验证。[02B-06 水面舰艇](docs/gameplay/atlas/surface.md)六款设计已验收至 Q425。航母容量 8 / 24，逐机全速独立付费维修，沉舰时停靠机全损。运输机仅可落地由本席工程兵维修。仅静态推演，待实装验证。[02B-07 水下单位](docs/gameplay/atlas/submerged.md)整体设计已验收至 Q427。机甲整机潜入，可独立沿深水海床穿海，登陆突袭岸防或斩首。水深 6 / 14 为首轮参考，待实装验证。[02B-08 防御与探测设施](docs/gameplay/atlas/defense.md)整体设计已验收至 Q428。常规塔断供后仍可凭有效接触交战，主动探测与专精职能依赖供能。仅静态推演，待实装验证。[02B-09 战略设施](docs/gameplay/atlas/strategic.md)八座设施与核潜艇战略任务已整体验收至 Q429。仅静态推演，待实装验证。[02B-10 实验级巨兽](docs/gameplay/atlas/experimental.md)已于 Q432 整体验收，Q434 跨海修订已通过。巨像主炮不收费，按 T3 速率只造七款 T1/T2 陆军战斗单位。[02B-11 联合行动与终局](docs/gameplay/atlas/joint.md)已纳入隔海决战，巨像涉水停火停产，登陆恢复。Q433 整案已通过。[02B-12 阵营复核与交接](docs/gameplay/atlas/handoff.md)已于 Q435 整体验收。仅静态推演，待实装验证。

**02B-02 设计已验收。** [清单与职责静态核对](docs/gameplay/atlas/roster.md#各阶职责覆盖表)共 15 个系列、35 款产品。计入兼任后 T1 覆盖六项，T2、T3 各七项。T2 的重型攻坚只覆盖承压。T3 在产品清单上已为七项职责各提供主责单位。[Q354 修订 Q185](docs/gameplay/domains-intel.md#四域协同)，攻城机甲水下仅供通行。Q366 撤下陆军移动雷达，保留 T1 地面侦察。[Q383～Q384 修订 Q252](docs/gameplay/construction.md#维修)，航母可专修本席飞机。[八类局面、两矿对照与换代](docs/gameplay/atlas/roster.md#证据与交接)仍待实现和对局验证。

[阵营基础](docs/gameplay/atlas.md)已确定多核心、永久专精、转移、通用母厂与两栖工程、经济扩张和[生命上限首轮参考](docs/gameplay/atlas.md#生命上限首轮参考)。[Q329](docs/gameplay/construction.md#正方形建筑网格)全局补充矿心专供采集设施，Q330 允许 Atlas 工程兵隔岸开矿。[三种矿区布局](docs/gameplay/atlas.md#矿区对照)按实际建筑和部队的作用比较。已核对 C0 目录并复算经济和耐久，转移、军团换代与新布局尚待实现及验证。

</details>

## 跨会话维护

1. 先读「从这里继续」，按主题进入 [AI 专题](docs/ai/README.md)、[毕设材料](docs/capstone.md)、[玩法交接](docs/gameplay/README.md#阶段交接)或[美术会话表](#美术会话表)。接手工程时再查关联规格、子票和阻塞项。
2. 设计按[协作约定](docs/agents/gameplay-design.md)使用 `/grill-with-docs`。能独立验收的工程范围明确后，按 [AGENTS.md](AGENTS.md) 走 `/to-spec` → `/to-tickets` → `/implement-spec`，在 [GitHub Issues](https://github.com/QzKING2023/RTS_Demo/issues) 记录规格、任务和实际依赖，回链到对应阶段。
3. 进度变化时分别更新顶部交接、阶段和受影响的 G 节点，附日期、版本、结果、未决项和下一步。设计确认、原型跑通、正式验收分开记录。调整范围或顺序时说明原因，04、05 按美术编号分别验收。
