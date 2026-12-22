# RTS_Demo · 毕业设计与求职 Demo 开发路线图

**2026 年 12 月 21 日，确立极简四循环基准规则 AI 与开局公开地形矿点规则（[ADR-0028](docs/adr/0028-simplified-baseline-ai-and-public-map-deposits.md)）。** 第一版正式规则 AI（`codex/atlas-spectator`）因补丁叠加过于复杂，将整块替换为“生产、侦察、扩张、战斗”四条最简主干（沿用《最高指挥官》做法：开局全图静态地形与天然物质矿点对所有队伍透明公开，敌情与矿点占用继续走战争迷雾；流式配比轮转生产并保留阿特拉斯核心特色触发、无阻塞贪婪扩矿且不刻意骚扰敌矿、持续正面平推、平推部队顺带开视野、多人各席独立且废除跨席求援协议、轻度解耦合法观察/执行与规则大脑）。取消推演搜索式“高级规则 AI”，将多打法精简为同一套基准 AI 的开局与参数微调；阿特拉斯正式规则稳定、标准基准 AI 能稳定完赛且通过情报边界核查后，再启动整席 Transformer 训练。

**2026 年 12 月 21 日，毕业设计改为阿特拉斯重工整席指挥。** [暂拟题名](docs/capstone.md)为《基于轻量级 Transformer 的即时战略游戏宏观决策系统设计与实现》，正式题名和校方日程待定。模型统筹本席作战、侦察、生产、科技、建设与经济，规则负责执行和校验。模仿学习和近端策略优化（PPO）都要交付。[范围确认](docs/adr/0027-seat-macro-command.md)只改变后续研究目标，当前观战版仍用规则 AI，未训练或接入整席模型。

**2026 年 12 月 20 日 · 开发方向已完成校准，主线直接切入阿特拉斯正式规则与三维模型实战接入。** 此前基于 C0 旧原型规则（旧版机动指挥官（101）、35 物质统一定价与 22 项旧定义）推进的过渡观战线已在提交 `bc8169f` 原地封存（本地归档分支 `codex/c0-spectator-archive`、标签 `archive/c0-spectator-2026-12-20`），遗留的 C0 多人规格 [#119](https://github.com/QzKING2023/RTS_Demo/issues/119) 与 [#132](https://github.com/QzKING2023/RTS_Demo/issues/132) 已按规划调整关闭。主线代码卸下运行时双轨兼容 C0 旧目录与旧经济参数的包袱，按以下四步纵向推进：

1. **本周（至 12 月 27 日）交付包含阿特拉斯正式规则与全系新模型的[首个可视观战版](#首个可视观战版)**：落地正式核心基地与专精、正方形网格与邻接经济、通用母厂三阶与海陆空三类生产挂件转产、核心与母厂低空起飞转移、常规海陆空潜军团与防御护盾以及全部 71 项三维模型实战表现；以天狼星峡湾 1v1 与伊西斯火山口湾 2v2 正常完赛为验收下限（交火运河 3v3 与西顿地峡 4v4 仅要求正式规则可正常开局观战），本周不在 AI 微操上做精修。
2. **12 月 27 日之后补齐阿特拉斯剩余弹性机制并稳定极简基准 AI**：收尾本周顺延的复合状态机弹性项，按 [ADR-0028](docs/adr/0028-simplified-baseline-ai-and-public-map-deposits.md) 继续验证观战版已接入的极简四循环基准 AI（含可选轻量开局/参数微调，不再开发复杂搜索式高级 AI），使其在正式经济与 40 秒母厂升阶工时下稳定自然完赛，作为 Transformer 的冷启动最简教师与同权限对照基线。
3. **在阿特拉斯重工上完成毕业设计。** 规则和对手达标后，先记录整席示范，训练模仿策略，接着让它用 PPO 在对局中继续练习。两个版本都要接入 Unity，和同权限规则 AI 进行实战对照。
4. **横向扩展晶格网络与融聚母群（G4）**：毕业设计主线闭环后，再依次推进晶格网络（65 项）与融聚母群（49 项）的规则实装、三维建模与多阵营权重扩展，交付作品集展示版（G4）。

## 从这里继续

**2026 年 12 月 22 日，第三份父规格 S3（`local-atlas-baseline-ai-industrial-loop`：极简基准 AI 工业闭环、多工程兵协助与残骸回收、分区布防与战略设施触发、需停稳火炮就地开火收口及观察器诊断分桶）已完成验证并定稿入库。** 父规格 `local-atlas-baseline-ai-industrial-loop`（当地 `14:38:58` 接单，总用时约 20 分钟，已定稿关闭）在本地分支 `codex/atlas-baseline-takeover`（基于 `8f56e6d`）完成全部改动且未触碰底层正式仿真与胜负规则：① **粘性母厂升阶与巨像预算节流**：在 [StrategicInfluenceMap.cs](Assets/RtsDemo/AI/StrategicInfluenceMap.cs)、[AtlasTechnology.cs](Assets/RtsDemo/AI/AtlasTechnology.cs)、[AtlasRotation.cs](Assets/RtsDemo/AI/AtlasRotation.cs) 与 [AtlasFactionDoctrine.cs](Assets/RtsDemo/AI/AtlasFactionDoctrine.cs) 为 T1→T2 与 T2→T3 母厂升阶补充总产出资格与最长 60 秒粘性预留（避免多厂满载耗尽净盈余反复清零），在升阶预留/进行中或巨像（122）施工且余量紧张时节流额外低阶母厂扩建与新排产（物质停滞时仅暂挂低阶作战产线，不影响工程兵、电力与优先工程），同时保持巨像开工严格校验干地；② **多工程兵协同协助与可见残骸回收**：新增 [AtlasEngineering.cs](Assets/RtsDemo/AI/AtlasEngineering.cs) 并在 [DoctrineCommands.cs](Assets/RtsDemo/AI/DoctrineCommands.cs) 补充 `Assist` 指令，允许闲置工程兵按上限协同加速巨像（122）工地（最多 3 人，优先 T3 工程兵并随 T3 厂扩充上限）、母厂升阶（按 `AtlasLinePower` 上限提速至 2 倍）及高阶建筑工地（`160/161/166/167/170/171/108`），并仅依据本队合法视野集合 `c.Wrecks` 回收无敌军看守的战场残骸；③ **分区布防、战略设施触发与需停稳火炮收口**：在 [AtlasResponse.cs](Assets/RtsDemo/AI/AtlasResponse.cs) 改用核心/母厂/矿点分区限建与分阶防御塔选择，补齐 `166/167` 区域护盾及严格依赖合法目视/雷达射程内目标的 `160/161` 长程火炮触发；在 [AtlasFrontCombat.cs](Assets/RtsDemo/AI/AtlasFrontCombat.cs) 为 `123/115/126` 需停稳火炮增加原地开火优先级、合法雷达曲射停稳与部署滞回，避免因远处核心或微小重算打断驻锄部署；④ **只读旁路观察器与离线报告分桶**：在 [BatchMatchLedger.cs](Assets/RtsDemo/Presentation/Spectator/BatchMatchLedger.cs)、[BatchMacroObserver.cs](Assets/RtsDemo/Presentation/Spectator/BatchMacroObserver.cs) 与 [ai_diversity_report.py](scripts/ai_diversity_report.py) 新增 T2/T3 升阶启动刻、长程火炮 `160/161`、T3 护盾 `167`、多工程兵协同、首次回收刻及需停稳火炮部署率指标与异常分桶（向下兼容历史账本）；⑤ 新增 [AtlasIndustrialLoopTests.cs](Assets/RtsDemo/Tests/EditMode/AtlasIndustrialLoopTests.cs)、[AtlasDefenseAndArtilleryTests.cs](Assets/RtsDemo/Tests/EditMode/AtlasDefenseAndArtilleryTests.cs) 并扩展 [AtlasDiversitySweepTests.cs](Assets/RtsDemo/Tests/EditMode/AtlasDiversitySweepTests.cs)。验证记录：[首次受控短测 10/10 全部通过](Builds/AI-checks/20261222-145706-970343-focus/focus.xml)（53.97 秒，覆盖全部 9 项 S3 新增用例及既有 `AtlasTechnologyTests.ProactivePowerAndPendingUpgradeAllowFactoryTier2AlongsideMineUpgrades`，旁路零漂移验证通过），离线脚本 [ai_diversity_report.py](scripts/ai_diversity_report.py) 已通过语法与历史账本回放冒烟检查。全量 EditMode/PlayMode 回归、完整对局、`diversity` 批量体检、跨图 2v2、双入口逐刻对照与 Windows 构建本轮按规未跑。**新会话下一步入口**：登记第四份父规格 **S4**（带授权专项预算），执行天狼星峡湾 1v1 `diversity` 复验（核对新分桶覆盖与 10～20 分钟节奏区间）、伊西斯火山口湾 2v2 跨图验证、双入口逐刻对照及 Windows 独立包实机封板。

**2026 年 12 月 22 日，第二份父规格 S2（`local-atlas-compact-timeline-wading`：紧凑工业时间轴套餐 B、前期战斗微调、已建成巨像封舱海床潜渡与默认轮转清理）已完成验证并定稿入库。** 父规格 `local-atlas-compact-timeline-wading`（当地 `07:41:27` 接单，总用时约 20.0 分钟，已定稿关闭）在本地分支 `codex/atlas-baseline-takeover`（基于 `923d181`）完成全部改动：① 工业与前期战斗目录参数同步写入 [AtlasRoster.cs](Assets/RtsDemo/Units/AtlasRoster.cs)、[AtlasWeapons.Defense.cs](Assets/RtsDemo/Units/AtlasWeapons.Defense.cs)、[AtlasWeapons.Land.cs](Assets/RtsDemo/Units/AtlasWeapons.Land.cs)、[EconomyComponents.cs](Assets/RtsDemo/Simulation/EconomyComponents.cs) 与 [DefaultUnitCatalog.asset](Assets/RtsDemo/Units/DefaultUnitCatalog.asset)（T1 通用母厂 `108` 新建 `210 / 700 / 30`、保留 T1→T2 `800 / 2880 / 80`、T2→T3 压缩至 `3600 / 12000 / 600`、实验级巨像 `122` 校准为 `18000 / 60000 / 7200 / 110000` 生命、T1 普通/雷达核心 `175` 生命升至 `4400` 且保留 T1 要塞 `4800`、T1 地面点防 `145` 改为 `180 / 600 / 30 / 800` 生命 / 射程 `24`、T1 轻型机动火炮 `123` 射程收至 `8～30`）；② 前置已建成巨像（122）封舱海床潜渡：在 [UnitComponents.cs](Assets/RtsDemo/Units/UnitComponents.cs)、[LandCombatSystem.cs](Assets/RtsDemo/Simulation/LandCombatSystem.cs)、[LandCombatSystem.Aiming.cs](Assets/RtsDemo/Simulation/LandCombatSystem.Aiming.cs)、[BuildingGrid.cs](Assets/RtsDemo/Simulation/BuildingGrid.cs)、[AtlasColossusRoute.cs](Assets/RtsDemo/AI/AtlasColossusRoute.cs)、[StrategicObservation.cs](Assets/RtsDemo/AI/StrategicObservation.cs)、[UnitAppearanceSystem.cs](Assets/RtsDemo/Presentation/UnitAppearanceSystem.cs) 与 [AtlasColossusStudyAppearance.cs](Assets/RtsDemo/Presentation/AtlasColossusStudyAppearance.cs) 复用 `118` 现成 `WalksOnSeabed` 与 `GunStowed` 链路，排除未完工工地 `IsSite` 与机甲专属 `TurnHull`，接通 `v03-p02` 入水封舱收炮、潜没隐藏阴影、水下透明度与战略缩放潜航符号切换，并保持巨像开工选址严格要求干地；③ 在 [AtlasRotation.cs](Assets/RtsDemo/AI/AtlasRotation.cs) 将 `139` 重型运输机与 `143` T2 航母移出默认轮转（T3 空军改为 `137 / 138 / 137 / 140`，T2 海军改为 `117 / 104 / 117`）；④ 同步更新 `docs/gameplay/**` 下 12 份玩法文档及受旧价格/旧生命硬编码断言影响的 12 份 EditMode 测试并补充巨像潜渡、水线封舱、点防/火炮射程与轮转清理回归用例。验证记录：[首次短测](Builds/AI-checks/20261222-075849-479441-focus/focus.xml) 9/10 通过（21.12 秒，唯一失败为新用例 `ColossusSealsAtTheWaterlineAndHidesItsShadowOnlyWhenSubmerged` 连续单步 `game.Step()` 在 EditMode 静止时钟下命中 `UnitPoseSamples` 相邻单刻插值），改为 `game.Step(2)` 后[第二次短测 10/10 全部通过](Builds/AI-checks/20261222-080025-801348-focus/focus.xml)（45.61 秒）。全量 EditMode/PlayMode 回归、完整对局、跨图与 Windows 构建本轮按规未跑。**新会话下一步入口**：登记第三份独立父规格 **S3**，推进极简基准 AI 工业闭环与火炮收口（粘性升阶/巨像预算节流、残骸回收、多工程兵协助、防区布防与 `160/161/166/167` 触发、需停稳火炮就地开火及观察器诊断分桶）；随后进入 **S4**（天狼星峡湾 1v1 复验、伊西斯火山口湾 2v2 跨图、双入口逐刻对照及 Windows 实机封板）。

**2026 年 12 月 22 日，紧凑工业时间轴全套参数与阶段 03A 弹性边界已拍板确认，且第一份父规格 S1（`local-atlas-base-traffic-lanes`：基地交通礼让、切向滑移与防窄缝选址寻路）已完成验证入库。** 经对照原版《最高指挥官：钢铁联盟》蓝图与双模型两轮净流推演，设计者正式拍板：① **工业与巨像曲线采用套餐 B**（T1 通用母厂 `108` 新建调为 `210 物质 / 700 能量 / 30 工作量`、保留 T1→T2 母厂 `800/2880/80` 共 40 秒、T2→T3 母厂压缩为 `3,600 物质 / 12,000 能量 / 600 工作量` 共 100 秒、实验级巨像 `122` 调为 `18,000 物质 / 60,000 能量 / 7,200 工作量 / 110,000 生命`、保留常规主力 `10/30/60 秒` 工时）；② **前期三项战斗微调**（T1 普通/雷达核心 `175` `3,200→4,400 生命`、T1 点防 `145` `180 物质 / 600 能量 / 30 工作量 / 800 生命 / 射程 24`、T1 轻型火炮 `123` 射程 `8～36→8～30`）；③ **阶段 03A 前弹性边界**：仅前置“巨像（122）封舱海床潜渡”（复用 `118` 现成 `WalksOnSeabed` 链路），其余项（巨像行进间移动产线、运输机空投、航母维修、导弹井/反导与核潜艇潜射整备）顺延至 03A 之后，并先从默认轮转移出 `139 / 143`；④ **分四份顺序父规格（S1→S2→S3→S4）推进**。

首份父规格 `local-atlas-base-traffic-lanes`（当地 `06:31:27` 接单，总用时约 54 分钟，已定稿关闭）在本地分支 `codex/atlas-baseline-takeover` 完成落地：① 在 [LandCombatSystem.FactoryExit.cs](Assets/RtsDemo/Simulation/LandCombatSystem.FactoryExit.cs) 与 [AtlasFactoryExit.cs](Assets/RtsDemo/Simulation/AtlasFactoryExit.cs) 实现本席空闲工程兵与驻厂协助工程兵的确定性离厂走廊退避（协助者退开出口仍保持在 `WorkRange = 8` 内，避免围满小电加工程兵堵门误触发起飞搬迁）；② 在 [LandMovement.cs](Assets/RtsDemo/Simulation/LandMovement.cs) 实现机动圆盘间的中心对称确定性切向滑移（不沿静态墙体盲滑入内院）；③ 新增 Burst 安全的 [BuildingClearance.cs](Assets/RtsDemo/Simulation/BuildingClearance.cs) 并接入 [LandCombatSystem.cs](Assets/RtsDemo/Simulation/LandCombatSystem.cs)、[FactionDoctrine.cs](Assets/RtsDemo/AI/FactionDoctrine.cs) 与 [AtlasFactoryPolicy.cs](Assets/RtsDemo/AI/AtlasFactoryPolicy.cs)，落实“正交贴边聚类或留出 `≥3` 建筑格主干道”选址、既有母厂/核心出口硬保护及分体型建筑净空绕路；④ 新增 [AtlasBaseTrafficTests.cs](Assets/RtsDemo/Tests/EditMode/AtlasBaseTrafficTests.cs) 并修正 [AtlasPatrolTrafficTests.cs](Assets/RtsDemo/Tests/EditMode/AtlasPatrolTrafficTests.cs) 历史浅滩干地夹具。验证记录：[首次短测](Builds/AI-checks/20261222-071015-752565-focus/focus.xml) 9/10 通过（23.04 秒，唯一失败为 `ASingleFilePatrolKeepsExploringWithAFriendlyTankAhead` 旧浅滩夹具受 `NeedsDryLand` 限制零决策），修正该测试干地台沿后[第二次短测 10/10 全部通过](Builds/AI-checks/20261222-072256-935611-focus/focus.xml)（45.06 秒）。完整对局、跨图与 Windows 构建本轮按规未跑。**新会话下一步入口**：登记父规格 **S2**，落地上述已确认的紧凑工业时间轴套餐 B 数值、前期三项战斗微调、已建成巨像（122）海床潜渡与 `139 / 143` 默认轮转清理；随后依次推进 **S3**（基准 AI 粘性升阶/巨像预算节流、残骸回收、多工程兵协助、防区布防与 `160/161/166/167` 触发、需停稳火炮就地开火及观察器诊断分桶）与 **S4**（1v1 复验、伊西斯火山口湾 2v2 跨图、双入口逐刻对照及 Windows 实机封板）。

**2026 年 12 月 22 日，已完成前序基准 AI 改动本地收口，并提出紧凑工业时间轴方向（1v1 约 10～20 分钟，多人 20～30 分钟或更长）。** 父规格 `local-atlas-baseline-win-fix` 在 `codex/atlas-baseline-takeover` 上的全部已验证改动现已整理提交至本分支（未推送、未合入 `main`），工作区干净。设计者针对“产能疏通后 1v1 中位时长缩至约 7 分钟、高阶与实验级难以出场”的问题，已明确后续节奏方向采用**紧凑工业时间轴**（见 [战争规模与节奏](docs/gameplay/pace.md#对局规模)）：在不扭曲基准 AI 极简行为的前提下，通过调整前期核心与防线抗压、梳理高阶科技与实验级巨像（122）的时间成本比例，使 1v1 稳定在 10～20 分钟呈现 T1 至 T2/T3 演进、多人对局在 20～30 分钟或更长时间内常规出现 T3 与实验级破局。

**2026 年 12 月 22 日，基准 AI 经济产能转化、科技解耦、防挂件震荡与沿海海军建厂已完成修复并通过天狼星峡湾 1v1 无头批量体检（自然完赛率升至 93.8%）。** 父规格 `local-atlas-baseline-win-fix` 当地 04:00:30 接单，在本地分支 `codex/atlas-baseline-takeover`（基于 `57160e9`）完成实施、受控短测与定稿后无头批量体检，已正常关闭并整理入库。核心改动：① 撤回物质提取器（107）临时降价，恢复[阿特拉斯正式经济参数](docs/gameplay/atlas.md#矿机与升矿)（T1 升 T2 为 200 物质 / 720 能量 / 60 工作量、30 秒；T2 升 T3 为 1200 物质 / 4320 能量 / 360 工作量、建造算力 6、60 秒）；② 在 [AtlasFactionDoctrine.cs](Assets/RtsDemo/AI/AtlasFactionDoctrine.cs) 与 [AtlasFactoryPolicy.cs](Assets/RtsDemo/AI/AtlasFactoryPolicy.cs) 新增主动补电与分阶发电厂选择、将扩建额外通用母厂（108）改为流式资金判断并优先于跨图远矿、工程兵上限随母厂数扩展至 2～4 名并自动补产 T2/T3 两栖工程兵（168 / 169）、抽中海军副厂时凭公开静态地图寻找海岸浅滩建厂；③ 在 [AtlasTechnology.cs](Assets/RtsDemo/AI/AtlasTechnology.cs) 与 [AtlasRotation.cs](Assets/RtsDemo/AI/AtlasRotation.cs) 解耦矿机升级与母厂升阶、计入流式库存缓冲与预留待升阶母厂；④ 在 [AtlasResponse.cs](Assets/RtsDemo/AI/AtlasResponse.cs) 施加 35 秒统一挂件切换冷却与 15 秒空袭记忆，根治 90 刻（3 秒）陆空空转震荡，并要求普通核心基地（175）在非危急状态下具备两座母厂与电力富余且符合种子倾向时才专精核心雷达；⑤ 在 [BatchMacroObserver.cs](Assets/RtsDemo/Presentation/Spectator/BatchMacroObserver.cs) 与 [ai_diversity_report.py](scripts/ai_diversity_report.py) 修正浅水建筑误计海军问题并补充产能健康度与异常分桶。

验证记录：首次短测因 `AtlasTechnology.cs` 漏 `using RtsDemo.Units;` 编译中止（13 秒）并遗留 `Temp/UnityLockfile` 导致第二次短测未启动即拦截；经设计者授权清理残留锁文件并补跑两次受控短测（[9/10 通过](Builds/AI-checks/20261222-042504-174283-focus/focus.xml)，50 秒，唯一失败为测试夹具敌方轰炸机被我方新建战斗机击毁；修正夹具后[4/4 复验通过](Builds/AI-checks/20261222-042856-146677-focus/focus.xml)，24.29 秒），13 项直接相关 EditMode 用例全部通过，临时限次入口已移除。定稿后执行经授权的 `diversity` 无头批量体检（端到端 738.17 秒，[diversity-report.md](Builds/AI-checks/20261222-043159-163775-diversity/diversity-report.md)）：① 五轴种子化组 16 局自然完赛率由 12/16（75.0%）提升至 **15/16（93.8%）**，原先超时的种子 17、20、21 与试调未决的种子 23 全部自然决胜，中位决胜时长由 835.6 秒缩短至 435.1 秒，唯一轨迹与唯一开局均保持 16/16（100%），两两宏观距离中位数升至 `0.3851`，完赛局甲队胜率 8/15（53.3%）；② 真实动作覆盖全面破冰——第二座母厂 29/32（90.6%）、三座及以上母厂 23/32（71.9%）、空军 26/32（81.2%）、真实海军舰艇 18/32（56.2%）、有效挂件切换 9/32（28.1%）且 5 秒内短时震荡为 **0 次**、官方原价下提取器 T2 升级 14/32（43.8%）与 T3 升级 3/32（9.4%）、母厂 T2 升阶 2/32（6.2%）、区域护盾 1/32（3.1%）、行星要塞 18/32（56.2%）、核心雷达 10/32（31.2%）；③ 配对换位对称性（`Aggro` 双杀翻转）与种子 17 连续 1800 刻确定性零漂移均通过；④ 高经济低产能异常与短时震荡异常均清零。剩余遗留与未测项：仅种子 25 一局超时（乙队核心专精行星要塞并配建 4 座防御塔，甲队 4 座 T1 厂满载耗尽净盈余未升 T2、单兵持续送防）；T3 科技与实验级巨像（122）因对局 7 分钟左右自然决胜仍为 0 覆盖；需停稳火炮开火率为 67.5%（2 个低开火率离群席位待按需抽查）；跨图 2v2、全量 EditMode/PlayMode 回归与 Windows 独立包实机抽查本轮未测。下一步建议：先审阅并提交当前工作区改动；可选做一轮小修（多座 T1 厂满载高收入时允许预留 1 座升 T2 破要塞僵局），随后做一次伊西斯火山口湾 2v2 跨图/Windows 观战抽查，即可封板基准 AI 并正式进入阶段 03A（规则基线与训练环境）与阶段 03B（Atlas 训练与实战验证）。

[12 月 22 日天狼星峡湾陆空开局与经济试调记录](docs/atlas-specs/atlas-fjord-air-economy.md)汇总了升级成本、生产轮转、种子 23 的对局数据和待讨论的转产方案。

**2026 年 12 月 22 日，提取器升级与空军开局已完成天狼星峡湾 1v1 试跑，20 分钟未决。** 本地分支 `codex/atlas-baseline-takeover` 在 `57160e9` 上保留未提交改动。父规格 `local-atlas-air-mine-duel` 当地 01:42 接单，02:14 获准追加一次针对性修复复验并继续原定对局，沿用原计时，约 37 分钟完成交接（含等待）。物质提取器升级仍停采，升 T2 需 100 物质、360 能量和 20 秒，升 T3 需 500 物质、1800 能量和 100 秒，均按正常供给计算。普通种子档首厂陆空比例为 7∶3，副厂内陆各半，陆空海出口均可用时为 4∶3∶3。T1 空军按轻型轰炸机、拦截机、轻型轰炸机、侦察机轮转。

[首次短测](Builds/AI-checks/20261222-014522-716968-focus/focus.xml) 48.43 秒，5/6 通过。固定厂址首席 200 个种子有 61 个空军开局，从 17 起首个陆空组合为种子 23。[第二次短测](Builds/AI-checks/20261222-014630-576513-focus/focus.xml) 41.34 秒，按种子 73 实际盈余门槛等待 11 轮后提取器开始付款，但误将历史交付计入当前生产。[授权复验](Builds/AI-checks/20261222-021505-633784-focus/focus.xml) 23.81 秒，1/1 通过。两座母厂各已完成一辆侦察车，且各有一辆轻型坦克在制并已付款。仅修正测试，临时限次入口已移除。

[普通观战入口排查](Builds/AI-checks/20261222-021545-260355-probe/run.json) 端到端 143.23 秒，NUnit 1/1。种子 23 同配置重复两遍，[事件](Builds/AI-checks/20261222-021545-260355-probe/candidate.csv)和[建筑状态](Builds/AI-checks/20261222-021545-260355-probe/candidate.buildings.csv)两份 CSV 各自逐字节一致。两次均到 36000 刻未决，只计一个样本。甲空军开局，69.5 秒交付首架轻型轰炸机，119.2 秒首次炸中乙队提取器，此前甲已转过陆军。乙陆军开局。甲乙累计交付轰炸机 37、43 架，累计总伤害约 16246、17516。首座 T2 提取器分别在 394、190.5 秒出现，累计 6、10 座升至 T2，无 T3。双方各一座 T1 母厂，分别观测到 34、15 次挂件切换，无海军挂件。

按半秒采样，两队共 24 次从空军切到陆军再返回空军，其中 13 次陆军阶段不超过 5 秒且未交付陆军战斗或侦察车辆。下一步建议先区分工程兵补员与敌情应对引发的转产，并核查母厂升级和扩产被拒的原因。现有记录不能证明切换导致未升阶。未测其他种子、跨图、全量回归和 Windows 实机。

**2026 年 12 月 21 日，旁路宏观观察器残骸异常已修复，天狼星峡湾 1v1 无头批量多样性对照已全部跑通并产出体检报告。** 续接已关闭的 `local-atlas-diversity-pipeline`，新父规格 `local-atlas-diversity-wreckage-fix`（当地 23:27 接单，已关闭，成果已在本地分支 `codex/atlas-baseline-takeover` 整理提交）在 [BatchMacroObserver.cs](Assets/RtsDemo/Presentation/Spectator/BatchMacroObserver.cs) 的实体查询中排除 `Wreckage` 并在读取火炮类单位 `WeaponState` 前补齐存在性判断，同时在 [AtlasDiversitySweepTests.cs](Assets/RtsDemo/Tests/EditMode/AtlasDiversitySweepTests.cs) 新增残骸与缺失武器状态回归测试。2 项受控 EditMode 短测全部通过（耗时 26.3 秒，覆盖残骸保护与 450 刻旁路零漂移）；定稿后执行经设计者授权的 `diversity` 无头批量专项（测试阶段 882.52 秒，端到端 882.54 秒，详见 [diversity-report.md](Builds/AI-checks/20261221-233424-632715-diversity/diversity-report.md)），核心结果如下：① 固定标准档基线 8 局全部坍缩为同一轨迹（唯一轨迹 1/8、两两宏观距离中位数 `0.0000`、决胜时长全部为 890.5 秒、甲队 0/8 全败），而五轴种子化风格档 16 局达到 16/16 唯一轨迹与 16/16 唯一开局（两两宏观距离中位数 `0.3535`、首次交火覆盖全部 4 个象限、完赛局甲队胜率 5/12 为 41.7%）；② `Aggro` 与 `Tech` 甲乙配对换位 2 局均由 `Aggro` 获胜（1173.8 秒与 873.0 秒），仅涉及种子 17，无法排除其他种子或地图的出生位偏置；③ 种子 17 重复运行 1800 刻逐刻零漂移通过；④ 需停稳火炮类单位全局开火率在基线为 192/224（85.7%）、种子化组为 436/493（88.4%），无低开火率离群席位。当前遗留两项待设计者拍板的宏观缺口：其一，种子化组有 4/16 局达到 36,000 刻（1200 秒）上限超时未决（种子 17、20、21、25，每席累计交付 155 至 177 个单位，造成约 18770 至 34674 点伤害，符合 T1 拉锯特征，汇总数据无法证明全程交火）；其二，高阶与跨军种动作覆盖偏低（第二座通用母厂（108）仅 5/32 席位触发，空军挂件、海军挂件、挂件切换转产、T2/T3 科技升阶、行星要塞专精、区域护盾与实验级巨像（122）在 32 个席位中均为 0 触发；报告中海军产线/舰艇单位 13/32 席位均由水面计数触发且未开启海军挂件）。全量 EditMode/PlayMode 回归与 Windows 独立包观战抽查本轮未测。下一步与设计者讨论 T1 拉锯，先区分经济余量、产线占用与已知敌情对升阶和转产的影响。尚未调整 AI 或启动新对局。

*前序记录*：父规格 `local-atlas-diversity-pipeline`（当地 22:54 接单，用时约 28 分钟，已关闭）完成了五轴种子化席位风格档（[AtlasSeatProfile.cs](Assets/RtsDemo/AI/AtlasSeatProfile.cs)）、只读宏观指纹采集、离线体检脚本（[ai_diversity_report.py](scripts/ai_diversity_report.py)）与 10 项受控短测（58.18 秒全部通过），首次无头批量扫描因 `BatchMacroObserver.cs` 读取阵亡火炮残骸的 `WeaponState` 中止，该缺陷已由本次规格关闭。

**2026 年 12 月 21 日，基准 AI 的首轮生产变化已通过受控短测。** 本地提交 `a8d15f9` 按种子和席位调整 T1 轻型机动火炮（123）与 T1 轻型防空车（124）的出厂先后。[受控测试与交接](docs/atlas-specs/atlas-fjord-review.md#首轮生产验证)已核对指令、工单和交付。[天狼星峡湾首轮实机对照](docs/atlas-specs/atlas-fjord-review.md#首轮实机对照)已完成。两局首次伤害时刻一致，后续战损不同，种子 17 甲队胜、种子 73 乙队胜。[早期行进与交战研究](docs/atlas-specs/atlas-fjord-review.md#首门火炮为何未必先开火)已确认，种子 17 的甲队首门火炮早出厂 19.6 秒，却比乙队晚开火至少 80 秒。现有记录无法确定是哪条命令或哪项射击条件造成延迟。建议保留生产顺序与配比，下一步只追踪甲队首门火炮在第 210 秒附近的目标、移动命令和停稳过程。旧版乙队全胜原因仍未查明。

**2026 年 12 月 21 日，Transformer 启动前的两项工作。** 设计者已确定 Atlas 全系受控展示后抽查自然对局，地图固定，换种子通过 AI 战术产生差异。[打开 Atlas 全系受控展示图册](Builds/AtlasControlled/Review02/index.html)。Unity 编辑器已生成 71 款模型、含不同形态及同屏对比共 85 组，近景、55° 俯视和 65° 远景共 255 张。设计者已确认全部静态展示通过。固定细节等级、按模型调节视距，潜艇抬高展示，不能据此判定实际潜深、动态表现和战略缩放。[天狼星峡湾自然对局抽查与种子排查](docs/atlas-specs/atlas-fjord-review.md)已核对核心形态、阵营色和全图标记。混战遮挡和连续缩放缺少证据。旧版常规生产从固定顺序开始，搜索时的随机变化通常被更高优先级目标覆盖。

受控展示沿用父规格 `local-atlas-controlled-review`（当地 21:59 接单，约 9 分钟）。首次分组检查误将键集合当作单个对象，修正后经设计者特许在原专项截止前恢复一次，保留失败记录，完成后已再次关闭。设计者已确认实验级巨像（122）v03-p02 建模通过。全部 71 款建模和[静态展示](docs/atlas-specs/windows-models.md)均已验收。

**2026 年 12 月 21 日 · [基准 AI 重构路线](docs/atlas-specs/atlas-baseline-roadmap.md)**　[公开地图与远程选址](docs/atlas-specs/public-map-intel.md)和[基地生产与扩张](docs/atlas-specs/base-production.md)已在本地集成。[经营父票 #161](https://github.com/QzKING2023/RTS_Demo/issues/161) 的受测代码为 `4017575`，10 项受控短测全部通过。[正面交战与搜索](docs/atlas-specs/front-combat.md)（[父票 #165](https://github.com/QzKING2023/RTS_Demo/issues/165)）已在本地 `codex/atlas-front` 接管交战，受测代码 `43012e9`，10 项受管短测通过。[科技与阵营应变](docs/atlas-specs/tech-response.md)（[父票 #168](https://github.com/QzKING2023/RTS_Demo/issues/168)）已在本地 `codex/atlas-tech` 集成，定稿 `289efdf`。首轮 10 项通过 9 项，修复后复验 5 项全部通过。[新版基准 AI 独立接管观战](docs/atlas-specs/baseline-takeover.md)（父票 [#172](https://github.com/QzKING2023/RTS_Demo/issues/172)）已在本地 `codex/atlas-baseline-takeover` 修复回放核账和无武器侦察车错误集火。受测提交 `75f5ed7` 的 10 项受管短测全部通过，覆盖上次三项失败、各席独立发令、同矿申请和受阻重开。计时特许已结束，待设计者核对受控结果。[Windows 正式包观战验收](docs/windows-duel.md)已完成。候选包 `b25dfe6` 从天狼星峡湾 1v1 到西顿地峡 4v4 的八组均通过观战、自然完赛和原配置重开。交火运河种子 73 未复现僵持。全系静态展示已通过。乙队全胜原因仍未确定，双入口逐刻对照未做。

**2026 年 12 月 21 日确认实施顺序。** 第一版正式规则 AI 已在本地分支 `codex/atlas-first-ai-archive`（`1a13810`）归档。正式经营已由新规则接管，交战暂时沿用第一版策略。接下来替换交战和搜索，再验收首个观战版。12 月 27 日之后继续验证稳定性并补齐顺延机制。普通对局自然使用阵营特色，低频动作另用受控场景验收。

开局只公开可能的出生区域，矿点分布可供推测，敌方实际出生位置仍须侦察。规则 AI 和模型都只共享队伍视野。PPO 成功看能否自主发现并有效运用未主动示范的战术，胜率如实报告，不设固定门槛。保留失败训练与有分析价值的败局，详见[整席指挥方案](docs/ai/seat-command.md)。

**2026 年 12 月 21 日 · [阿特拉斯正式开局与基地经济](docs/atlas-specs/atlas-base-economy.md)** 已在本地分支 `codex/atlas-base-economy` 集成，代码版本 `f7db364`。[父规格 #137](https://github.com/QzKING2023/RTS_Demo/issues/137) 覆盖正式目录、开局、现场工程、收支和多核心斩首。一次 Unity EditMode 短测通过 10 项，覆盖受控开局建矿、发电贴仓、短缺复工和最后一座核心被毁时的结算。维修、残骸回收等分支及正式对局仍未测。

**2026 年 12 月 21 日 · [核心专精、母厂转产与建筑转移](docs/atlas-specs/atlas-factory-mobility.md)**　本地分支 `codex/atlas-factory-mobility` 已集成至 `b7d948d`。10 项受控短测通过。通用母厂（108）跨挂件转产后低空跨海，在矿心上方拒绝降落，改降后只补剩余投入，只交付一辆 T1 轻型坦克（111）。完整对局仍未测。 [父规格 #142](https://github.com/QzKING2023/RTS_Demo/issues/142) 的未测范围见[交接记录](docs/atlas-specs/atlas-factory-mobility.md)。

**2026 年 12 月 21 日 · [阿特拉斯正式部队交战与全系模型接入](docs/atlas-specs/atlas-battlefield.md)**　[父规格 #147](https://github.com/QzKING2023/RTS_Demo/issues/147) 已在本地分支 `codex/atlas-battlefield` 集成至 `14904b0`。10 项受控短测通过。默认模型与 32 款建筑和 39 款机动单位逐项匹配。T1 轻型坦克（111）驶离通用母厂（108）后保持同一模型，首次命中使敌方核心损失 40 点生命。当时未测实机画面，实验级巨像（122）使用 `v03-p02`，由设计者终审。

**2026 年 12 月 21 日 · [正式规则 AI 与可视观战交付](docs/atlas-specs/atlas-spectator.md)**　[父规格 #152](https://github.com/QzKING2023/RTS_Demo/issues/152) 已在本地分支 `codex/atlas-spectator` 集成至 `73cfc70`（第一版正式规则 AI，10 项受控短测通过，Windows 独立包与四张地图实机未核对）。复盘后确认第一版 AI 过度复杂，已按 [ADR-0028](docs/adr/0028-simplified-baseline-ai-and-public-map-deposits.md) 拍板：**公开地图与基地经营已集成，接下来依次替换交战和阵营应变策略**，随后完成观战版整体验收。

- **三项待决资产与武器细则已拍板落定**：① **实验级巨像（122）** 的 `v03-p02` 三维模型直接随全系 71 项资产接入实战画面，并在实机对局中完成终审；② [陆军第 1 批五款车型的动作与火力细化方案](docs/gameplay/atlas/land.md#第-1-批五款造型与玩法提案)（T2 机动火炮（115）与 T3 重型机动火炮（126）停稳展开液压驻锄开火、T2 自行防空系统（116）对空近炸爆点、T3 高级移动防空系统（127）按距离自动切换机炮与防空导弹）直接实装；③ **T3 重型对地攻击炮艇（140）** 本周直接按 [空军分册](docs/gameplay/atlas/air.md) 现行双管重机炮参数落地，不因火箭齐射扩展阻塞目录接入。
- **玩法设计已确认，阿特拉斯正式规则率先实装**：[全局框架与三阵营玩法](docs/gameplay/README.md#阶段交接)已经定稿。阿特拉斯重工从[阵营交接表](docs/gameplay/atlas/handoff.md)核对 71 项现役编号（退役旧版机动指挥官（101）、间接支援舰（103）、旧护盾建筑（110）与轮式突袭车（112））。晶格网络与融聚母群的兵种、补充规则和视觉规范保留在[双阵营分流入口](docs/gameplay/lattice-amalgam-roster.md#新会话接续入口02c--02d-设计收官后实装或建模分流)，待毕业设计实验闭环后启动实装与建模。
- **C0 过渡观战线历史证据已封存**：前序基于 C0 旧原型的开矿、连续增援、矿区换路、天狼星峡湾 1v1 实机完赛（`d80cabe`）、伊西斯火山口湾 2v2 种子 17 实机完赛（`6cea461`）以及残局追击受控短测（`bc8169f`）均完整保留在本地归档分支 `codex/c0-spectator-archive` 与 `docs/atlas-specs/` 对应记录中，仅供历史查阅，不再续跑旧局。所有规格继续遵守[统一工时上限](docs/agents/spec-budget.md)。

### 首个可视观战版

目标仍为 **12 月 27 日**，交付内容直接对齐**阿特拉斯重工正式规则与全系三维模型实战表现**。让观战者在无需人工干预的情况下，在正式经济与兵种体系下看清阿特拉斯双方如何依托普通核心基地（175）与两栖工程兵（106）开矿建厂、切换通用母厂（108）生产挂件、升级科技、专精或转移建筑并最终决出胜负：

- **本周必保硬底线**：① 正式开局（T1 普通核心基地（175）与 T1 两栖工程兵（106））、基地按阶自产收入、多核心斩首存亡、行星要塞与核心雷达设施不可逆专精；② 正方形建筑网格、正式流式经济与贴边邻接加成、7 款经济仓储建筑与三阶两栖工程兵（106 / 168 / 169）；③ 通用母厂（108）三阶升级、陆/空/海三类生产挂件切换与中途转产折算；④ 海陆空潜常规作战军团、15 款防御与探测设施、区域护盾与长程火炮、T3 两栖工程兵厂外建造实验级巨像（122）；⑤ 核心建筑与通用母厂低空起飞转移；⑥ **全部 71 项阿特拉斯建筑与机动单位三维模型接入实战画面**。
- **本周弹性冲刺项**（7 天内尽力推进，未完部分顺延至 12 月 27 日之后，不阻塞周日可视版交付）：三阶运输机（129 / 133 / 139）配载与分批空投、两阶航空母舰（143 / 144）收容与舰载机维修、战术与战略导弹/反导拦截及 T3 核潜艇（120）潜射整备、实验级巨像陆地行进间车载产线造兵。

| 检查维度 | 本周（12 月 27 日）验收通过条件 |
| --- | --- |
| 正式规则与模型画面 | 71 项阿特拉斯正式目录（除去顺延弹性子系统的专属动作外）与全部三维模型均接入实战表现。全图俯瞰能一眼辨认双方正式基地、资源矿区与主争夺路线，拉近镜头后能看清核心形态、母厂外露挂件、敌我席位归属与新兵种交火表现，核查出厂净空、水面水线与战略缩放符号切换。 |
| 基础规则 AI 适配 | 本周**不在 AI 战术微操上多做精修**，仅完成正式经济造价、40 秒升阶工时与新目录的基础适配：各席位仅凭本队合法情报完成开矿供电、建造与升级通用母厂、切换挂件或中途转产、派兵侦察交战，确保阿特拉斯核心特色规则与新兵种能在观战画面中被实际触发和看见。 |
| 对局完赛与观战下限 | Windows 独立构建包能够直接启动 1v1 至 4v4 四张对战地图：**必保天狼星峡湾 1v1 与伊西斯火山口湾 2v2 按正常斩首胜负规则自然完赛并支持原配置重开**（先保完赛下限，暂不追求战术高质量）；交火运河 3v3 与西顿地峡 4v4 仅要求在正式规则与新模型下可顺畅开局观战，不把多人大地图完赛作为本周阻塞门槛。 |

### 研究与玩法线交接

[旧版第一笔生产订单实验](docs/ai/02-first-experiment.md)已在 C0 原型上验证可追踪两种生产订单的后果。它没有验证整席指挥。通用母厂升至 T2 的基础工时已从 6 秒改为 40 秒。旧数据、60 秒判分窗口和阈值均不能直接移用。当前研究以[整席指挥方案](docs/ai/seat-command.md)为准。

1. **先落地阿特拉斯正式规则与极简四循环基准 AI**。按 [ADR-0028](docs/adr/0028-simplified-baseline-ai-and-public-map-deposits.md) 整块替换第一版复杂规则 AI 并落地开局公开地形矿点，确保基准 AI 在阿特拉斯正式规则下稳健开矿、持续出兵、触发阵营特色并正面推进自然完赛；12 月 27 日交付首个可视观战版后收尾剩余弹性机制。
2. **达到[阿特拉斯单阵营训练启动条件](docs/atlas-specs/README.md#training)后开始研究。** 先在小战局中打通本队观察、临时分队、军令下达与受理追踪，再以同一接口完成模仿学习、PPO 训练及 Unity 本地对照。正式训练不依赖其他阵营。
3. **毕业设计闭环后再扩展其余两个阵营**。完成毕业设计交付版（G3）核心实验后，再依次推进晶格网络与融聚母群的正式规则实装、三维建模、AI 适配与多阵营权重训练，冲击作品集展示版（G4）。

[C0 核心仿真与确定性一致性](docs/c0/README.md)、[阶段 01 战略缩放与 Windows 开发验证版](docs/zoom-acceptance.md)已通过验收。

## 交付里程碑

**先在阿特拉斯单阵营纵向打穿正式规则、AI 补强与毕业设计实验，再横向扩展三阵营作品集。** 毕业设计交付版（G3）仅要求阿特拉斯重工（Atlas）权重和阶段 03B（Atlas 训练与实战验证）的完整证据，不再等待晶格网络与融聚母群实装。作品集展示版（G4）仍须交付三大阵营完整玩法、模型与训练权重并通过阶段 10（交付验收）。校方日程确定后再核对具体日期。

| 里程碑节点 | 当前状态 | 验收时须交付的核心证据 |
| --- | --- | --- |
| **G0　选题与研究范围** | [整席指挥范围已确认](docs/adr/0027-seat-macro-command.md)，[校方题名与日程待定](docs/capstone.md) | 明确一席的宏观权限、三部分军令、两阶段训练和同权对照。 |
| **首个可视观战版** | [目标 12 月 27 日交付](#首个可视观战版)。已在本地集成[正式开局与基地经济](docs/atlas-specs/atlas-base-economy.md)、[核心专精、母厂转产与建筑转移](docs/atlas-specs/atlas-factory-mobility.md)、[正式部队交战与全系模型接入](docs/atlas-specs/atlas-battlefield.md)和[正式规则 AI 与可视观战交付](docs/atlas-specs/atlas-spectator.md)。完整对局与实机画面待验收。 | 正式规则与全系三维模型在 Windows 独立包中上场。天狼星峡湾 1v1 与伊西斯火山口湾 2v2 自然完赛并支持重开，交火运河 3v3 与西顿地峡 4v4 可正常开局观战。 |
| **G1　原型可行性** | 待正式规则和规则 AI 达标 | 在小战局加载模仿权重，记录与同权规则选择不同、确已受理并改变分队行动的命令及后果。 |
| **G2　中期检查版** | 待原型可行性验证 | 复现一场正式阿特拉斯 1v1，展示前线调兵与后方投入的联系、受理结果和未接入项。 |
| **G3　毕业设计交付版** | 待阿特拉斯正式版 AI 补强和训练 | 整席指挥在完整对局中运行。交付模仿学习、PPO 两阶段权重及源码，和规则对照。归档构建、数据划分、复现说明、真实军令与失败案例。报告胜负、未决、接管和运行开销。 |
| **G4　作品集展示版** | 待毕业设计闭环后扩展晶格网络与融聚母群 | 完成晶格网络与融聚母群实装建模，阶段 10（交付验收）全部通过。Windows 独立构建包逐阵营展示训练权重改变实际生产指令，验证[三大阵营的核心投资取舍](docs/ai/01-decision-boundaries.md#三阵营的投资取舍)，完整跑通实时观战、批量对局测试与战后复盘。 |

## 交付顺序

**阶段编号沿用原名，执行先后按阿特拉斯单阵营纵向闭环优先推进。** 先在 12 月 27 日交付包含阿特拉斯正式规则与全系新模型的[首个可视观战版](#首个可视观战版)，随后补齐阿特拉斯剩余弹性机制并系统补强阿特拉斯对战 AI（完成阶段 02B 与阶段 03C 的阿特拉斯部分），紧接着直接恢复阶段 03A 的正式版采样管线并完成阶段 03B 的阿特拉斯 Transformer 实验（达成 G1～G3）；其后再横向开展晶格网络（02C）与融聚母群（02D）的规则实装、三维建模及阶段 08 的多阵营权重平衡。建模与战场表现依[美术会话表](#美术会话表)推进，沿用[方案 B 快速送审](docs/agents/blender.md#快速送审)。

| 阶段编号与名称 | 当前状态与记录 | 阶段完成时的可验证成果 |
| --- | --- | --- |
| **01　基础画质、战略缩放与构建** | [规格 #80](https://github.com/QzKING2023/RTS_Demo/issues/80) [已验收通过](docs/zoom-acceptance.md) | **开发验证版**可独立启动开局；滚轮可从全图俯瞰平滑拉近至鼠标指向的局部战场，近景清晰呈现编队队形。留存调整前后同路径连续画面，核验落点稳定性、俯角过渡、清晰度与抗闪烁表现。 |
| **02　三阵营玩法定型** | [阶段 02A～02D 的玩法与视觉规范已定稿](#阶段-02三阵营玩法定型的四步安排)。阶段 02B（阿特拉斯重工）已集成[正式目录、开局与基地经济](docs/atlas-specs/atlas-base-economy.md)，尚待整体验收 | 先完成阿特拉斯的科技、核心与母厂、部队和防御设施。毕业设计实验完成后再依次实装晶格网络与融聚母群。 |
| **AI-01　设计目标与决策边界** | [整席范围已确认](docs/adr/0027-seat-macro-command.md) | 模型统筹本席，规则执行和校验。[旧生产权限](docs/ai/01-decision-boundaries.md)仅作历史对照。 |
| **AI-02　首个实验与可行性设计** | [原型方案](docs/ai/02-first-experiment.md)已归档 | 保留旧订单追踪方法。新实验以[整席军令](docs/ai/seat-command.md)为准。 |
| **03C　三阵营玩法适配** | **按 [ADR-0028](docs/adr/0028-simplified-baseline-ai-and-public-map-deposits.md) 重构**：先用极简四循环基准 AI 整块替换阿特拉斯旧复杂状态机，标准基准 AI 稳定完赛即可启动阶段 03A / 03B；其余两阵营随后续实装跟进 | 落地清爽的阿特拉斯极简基准 AI（开局公开地形矿点、流式配比轮转与特色触发、无阻塞贪婪扩矿、持续正面平推、多人各席独立且轻度解耦决策接口）；后续再适配晶格网络与融聚母群的基准规则 AI。 |
| **03A　规则基线与训练环境** | 旧原型已归档，待阿特拉斯正式规则与对手达标 | 按本队情报生成候选，在拆成单兵指令前记录示范。用同一记录核对真实受理与执行结果。 |
| **03B　Atlas 训练与实战验证** | 在阿特拉斯正式采样后启动 | 先模仿再用 PPO 实战训练。保留两套权重，接入本机，同规则 AI 在未见对局中对照。 |
| **04　全单位与建筑建模** | [Atlas 建筑已验收 32 / 32](docs/replays/atlas/m1d/README.md)，[Atlas 机动单位建模已验收 39 / 39](docs/atlas-modeling.md)；本周全系接入实战 | 本周率先完成阿特拉斯全部 71 项三维模型从独立预览库到实战目录的绑定与出厂净空核查；晶格网络（65 项）与融聚母群（49 项）建模在毕业设计闭环后按已定稿视觉规范分批推进。 |
| **05　动画与战场表现** | 阿特拉斯基础实战表现随本周可视版接入，完整三阵营混编待后续推进 | 各阵营的移动、生产交付、开火交战、受击反馈、摧毁表现与战场残骸契合各自阵营气质，动画及特效与底层模拟事件严格同步。三阵营齐备后完成混编同场复查并产出**内容整合版**。 |
| **06　整体视觉打磨** | 待开始 | 在完整兵种阵容下统一地形材质、主光照、接触阴影、海面反射与水下深度氛围，确保近景、战术俯角与全图战略符号三层距离均能清晰辨认通行道路、席位归属与关键交战事件。接入权重后另查本地推理时的观战流畅度。 |
| **07　扩展地图** | [四张对战地图已接入](#首个可视观战版)；本周在阿特拉斯正式规则下验证 1v1 与 2v2 完赛及 3v3 / 4v4 开局观战，后续为阶段 03B 划分训练图、验证图与独立测试图 | 每张地图均具备鲜明的扩张路线、矿区分布或海陆通道特征，按正式单位尺寸复查[出生点、生产出口与通行可达性](docs/map-reachability.md)，并在首次正式训练前严格隔离训练图、验证图与独立测试图。 |
| **08　三阵营权重与平衡** | 待毕业设计（G3）完成且晶格网络、融聚母群实装验收后开展 | 完成晶格网络与融聚母群的权重训练与接入，在完整三阵营规则下按需重训校准 Atlas 权重，逐阵营核对[生产、科技与专属投资取舍](docs/ai/01-decision-boundaries.md#三阵营的投资取舍)及跨阵营多地图胜率平衡。 |
| **09　菜单与战后复盘** | 待开始 | 提供完整主菜单流程：支持快速观战、自定义地图与席位种子配置、进入批量对局分析、调整画面设置与正常退出；战后复盘界面结合策略来源、关键生产与战术指令、经济战力曲线及战损明细解释胜负转折，并支持原配置再战或返回主菜单。 |
| **10　交付验收** | 待开始 | 完成全系统集成代码审查、问题修复与回归测试；在 `2560 × 1600` 与 `2560 × 1440` 分辨率下通过完整功能流程、视觉辨识度与帧率性能验收，逐阵营核对[训练权重、实际决策记录与复现证据](#对战-ai-的交付范围)，封存**作品集展示版（G4）** 构建包、对应代码提交、运行指南与已知限制说明。 |

## 对战 AI 的交付范围

- **按“阿特拉斯极简基准 AI 重构与观战交付 → 弹性机制收尾 → 阿特拉斯 Transformer 训练 → 扩展其余两阵营”顺序推进。** 依 [ADR-0028](docs/adr/0028-simplified-baseline-ai-and-public-map-deposits.md)，主线整块替换第一版臃肿的阿特拉斯规则 AI，落地四循环极简基准 AI（含阿特拉斯特色触发与轻度观察/执行分层，不再开发多步推演搜索式“高级规则 AI”，原[四种打法](docs/ai/playstyles.md)精简为同一套基准 AI 的开局与参数微调）。标准基准 AI 满足[阿特拉斯单阵营训练启动条件](docs/atlas-specs/README.md#training)后，立即启动阶段 03B 的 Transformer 冷启动模仿学习与 PPO 训练，不再等待晶格网络与融聚母群完工。
- **本版由规则 AI 决策。** 按[策略权限与候选动作约定](docs/adr/0024-policy-authority-and-candidate-actions.md)，上层统筹侦察、攻防与兵力需求，下层只凭本队情报列出合法行动。紧急抢修先处理，预算风险影响优先级。由规则 AI 选定行动，再由确定性仿真校验和结算。记录当时所见、可选行动、实际受理的指令及后果。以下模型权限用于以后两项交付。
- **毕业设计交付版（G3）** 按[整席指挥方案](docs/ai/seat-command.md)验收阿特拉斯重工。跨厂生产、工程建设、供电抢救、专精迁移、侦察与调兵均由模型决定。规则不得覆盖模型的合法选择。作品集展示实际指令与执行结果，注意力单独展示。
- **作品集展示版（G4）范围**：阿特拉斯重工（Atlas）、晶格网络（Lattice）、融聚母群（Amalgam）三大阵营均须配备可用训练权重并留存模型改变实际下达指令的实战证据。除常规造兵与升阶决策外，模型还须分别覆盖[三组阵营特色投资取舍](docs/ai/01-decision-boundaries.md#三阵营的投资取舍)——Atlas 通用母厂保留当前在制订单或中途转产、Lattice 优先铺设晶格中继桩延伸子网或投资折跃坞口扩充产线、Amalgam 母体核心立即割肉分裂暴兵或积蓄物质保住高阶形态。阿特拉斯重工延续整席指挥。其他阵营的具体指令与权重组织在后续扩展时确认。
- **版本隔离与确定性复现证据**：C0 原型实验与正式玩法版本实验须各自独立记录仿真规则版本、训练数据集、权重文件哈希及推理参数配置；玩法数值或机制变更后须先复测受影响的决策判例，再决定是否重新采样训练。验收时须分别验证[同版本确定性条件下](docs/determinism.md)观战模式与批量对局测试各自独立运行模型推理时的逐 Tick 状态一致性，以及按已保存指令序列重放对局的一致性（详见[实验记录与复现规范](docs/ai/README.md#实验记录与复现)）。

## 阶段 02（三阵营玩法定型）的四步安排

| 子阶段 | 当前状态 | 核心设计成果与后续验证重点 |
| --- | --- | --- |
| **02A　全局玩法框架** | [八大主题全部确认定稿](docs/gameplay/framework.md)，待实装验证 | 从宏观战争节奏推导出流式经济、生产队列与三阶科技的投资取舍，确立七类通用战场职责（兵种定位）、三类攻击物理结算、海陆空潜四层作战域、队伍共享情报视野与斩首终局规则。 |
| **02B　Atlas · 阿特拉斯重工** | [12 个专题整体验收通过](docs/gameplay/atlas/handoff.md)，待实装验证 | 完成[全部 12 个分域专题](docs/gameplay/atlas/README.md)设计定稿，锁定多座核心基地（175）与不可逆专精、核心与通用母厂（108）起飞转移、三类生产挂件与中途转产、39 款机动单位与 32 款建筑参数基线，留待受控场景与跨阵营对局验证。 |
| **02C　Lattice · 晶格网络** | [专题分册、细则与视觉规范全部定稿](docs/gameplay/lattice.md)，待分批实装与建模 | 完成[阵营专题分册](docs/gameplay/lattice.md)、[地形遮挡与离厂对位细则](docs/gameplay/lattice/micro-physics.md)及 [M5～M7 视觉造型规范](docs/lattice-visual-design.md)。锁定三阶一体母核心（201）孕育晶舱阶梯投送、高台悬崖隔空连线遮挡几何、陆地与水面折跃坞口（208）产线侧重分工与大体型舰艇离厂净空、4 款消耗机体储能维持光学隐身单位的回充重隐规则，以及全部 65 款现役资产在 `65°` 战术俯角下的单色剪影辨识标准。 |
| **02D　Amalgam · 融聚母群** | [专题分册、细则与视觉规范全部定稿](docs/gameplay/amalgam.md)，待分批实装与建模 | 完成[阵营专题分册](docs/gameplay/amalgam.md)、[母体生兵、营养囊球与近战细则](docs/gameplay/amalgam/micro-physics.md)及 [M8～M10 视觉造型规范](docs/amalgam-visual-design.md)。锁定母体核心（301）半径 `3.20` 物理体积软封顶与外圈 12 方向分裂出兵、最多 4 座母体核心围拢供养实验级巨兽“绽放泰坦”（312）大茧、营养囊球（313）沿坡道绕行并穿过友军的寻路规则、多单位争夺残骸两轮平分、活体器官升级途中拔根挪位保留进度、近战隐身单位 `0.70 秒` 显形前摇与目标后退落空判定，以及全部 49 款现役资产在 `65°` 战术俯角下的单色剪影辨识标准。 |

各阵营在设计阶段按[阵营内部会话拆分约定](docs/gameplay/README.md#阵营内的会话拆分)推进（可参考 [Atlas 分专题目录](docs/gameplay/atlas/README.md#建议顺序)），每完成一个阵营均回查阶段 02A 共通规则并向阶段 03C 移交可观察的投资取舍与反例局面；最终多地图、多随机种子下的跨阵营数值平衡将在阶段 08 集中调优。

## 美术会话表

三维资产制作全程按[方案 B 快速送审流程](docs/agents/blender.md#快速送审)优先确认大轮廓与同屏比例。实机画质与辨识度统一以 Windows 独立构建包原生画面为准，常规近景观察俯角为 `55°`，战术距离俯角为 `65°`（此前仅在 Unity Editor Game 视图 `Free Aspect, Scale 1.5×` 下观察到边缘锯齿与模糊，因取景机位与采样倍率不同，成因待查，暂不盲目改动 URP 管线配置）。

当前优先按 [Atlas 第 0～5 批机动单位计划](docs/atlas-modeling.md)推进，其中 [M1 建筑四小批](docs/atlas-modeling.md#建筑阶段计划)独立跟踪并与机动单位同屏核对比例。下表汇总全项目 `M0～M10` 建模编号与 `A1～A6` 动画表现编号，每完成一批即在对应条目旁补齐验收档案链接。

| 阵营与环节 | 三维建模与资产准备（阶段 04） | 动画、特效与混编验收（阶段 05） |
| --- | --- | --- |
| **样模基准复审** | **M0**　[T1 轻型坦克（Linebacker，111）建模已验收](docs/replays/atlas/111/README.md)；晶格网络 T1 悬浮突击艇（Dart，214）与融聚母群 T1 叶瓣卫士（Lobe Guard，311）暂沿用既有样模。统一全项目比例尺参照、三档细节网格（LOD）、旋转枢轴与动作挂点规范。 | 全量铺开建模前，在近景与战术距离完成[六段交战画面真人盲评](docs/replays/comparison/README.md)，记录观察者对阵营归属与兵种职能的识别依据。 |
| **Atlas · 阿特拉斯重工** | **M1**　核心基地、行星要塞、核心雷达设施、通用母厂及全系经济/防御/战略建筑（32 款已全部验收：[M1a 开局基地 4 款](docs/replays/atlas/m1a/README.md)、[M1b 扩张与升级 5 款](docs/replays/atlas/m1b/README.md)、[M1c 防御与探测 15 款](docs/replays/atlas/m1c/README.md)、[M1d 战略设施 8 款](docs/replays/atlas/m1d/README.md)）<br>**M2**　陆地车辆、机甲与两栖工程兵（[第 0 批基础地面车辆 5 款已验收](docs/replays/atlas/batch0/README.md)，[第 1 批中高阶陆军与工程兵 9 款已验收](docs/replays/atlas/batch1/README.md)）<br>**M3**　海面舰艇、水下潜艇与空中机群（[第 2 批空军 16 款已验收](docs/replays/atlas/batch2/README.md)，[第 3 批舰艇 8 款已验收](docs/replays/atlas/batch3/README.md)）<br>**M4**　[第 4 批实验级巨像（122）v03-p02 已交付，随本周全系直接接入实战画面终审](docs/replays/atlas/batch4/README.md) | **A1**　工业机械联动、核心与母厂起飞转移、生产挂件切换及施工状态表现<br>**A2**　武器开火、部署支腿、受击反馈、爆炸解体与金属残骸 |
| **Lattice · 晶格网络** | **M5**　三阶一体母核心（201）、两栖母核晶舱（218 / 219）、晶格中继桩（213）、陆地与水面折跃坞口（208）及全系联网建筑<br>**M6**　常规水陆双向悬浮军团、两栖晶格舰与勤务支援单位<br>**M7**　高阶专精单位、战略巨构与实验级巨兽“超立方体”（Tesseract，217）<br>*（[M5～M7 视觉造型规范已确认定稿](docs/lattice-visual-design.md)）* | **A3**　离地悬浮呼吸、母核晶环升阶、两栖舰上岸收鳍闭锁鱼雷、隔空光束连线与断网休眠降暗表现<br>**A4**　光束与弹体交火、光学隐身破隐显形折射、受击反馈与几何晶块残骸 |
| **Amalgam · 融聚母群** | **M8**　无硬上限母体核心（301）、汲取囊泡（307）与营养囊球（313），先行验证母体半径软封顶缩放与分裂吐球表现<br>**M9**　9 条一对一作战进化链常规双形态机动单位与活体战术器官<br>**M10**　高阶战略巨囊与实验级巨兽“绽放泰坦”（Bloom Titan，312）<br>*（[M8～M10 视觉造型规范已确认定稿](docs/amalgam-visual-design.md)）* | **A5**　流银有机体蠕动、跨越水陆边界双形态平滑变形、吞噬结茧原位进化与母体退化降阶红缘警示<br>**A6**　近战隐身单位 `0.70 秒` 沸腾显形前摇与挥击、孢体交战、受击坍缩与有机残骸 |
| **三阵营混编复查** | **V1**　对照全兵种目录核查三阵营同场混战时的轮廓辨识度、队伍席位色可读性、战略缩放符号切换与残骸区分度。 | 切换观战队伍视角严查迷雾情报零泄密边界；纯外观资产替换前后，以相同对局配置与随机种子核对确定性模拟摘要零漂移。 |

单款资产制作精细度严格遵循[美术圣经的 S / A / B 三级投入标准](docs/art-bible.md#35-roster-coverage-and-longer-term-direction)，优先保障指挥核心、实验级巨兽与标志性生产/战略建筑的专属结构造型与可动细节。所有模型均按 [ADR-0013（单位外观资产分离架构）](docs/adr/0013-unit-presentation-assets.md)与[单位外观接入指南](docs/unit-appearances.md)共用独立预览与实战资源，确保视觉网格迭代绝不篡改底层确定性模拟尺寸。

## 起点与验收依据

- **对局仿真与基准 AI**：[C0 基线验收报告](docs/c0/README.md)（对应 [规格 #70](https://github.com/QzKING2023/RTS_Demo/issues/70)，复验提交 `830196f`）已验证 1v1 至 4v4 四场普通对局从开局到终局的跨运行逐 Tick 确定性一致。在 [C0 逐席复盘记录](docs/c0/79.md#逐席记录)（Twin Straits 地图，固定种子 `42`）中曾观察到四场对局的 Atlas 通用母厂全程停留在 T1、4v4 对局的 6 号 Amalgam 席位在终局繁殖出 252 个母体等早期现象——这些问题留待阶段 02 新规则实装、阶段 03 AI 升级与阶段 08 平衡测试系统性解决，不直接作为正式平衡结论。
- **既有美术资产底数**：C0 基线时期[默认单位目录](Assets/RtsDemo/Units/DefaultUnitCatalog.asset)共收录 49 项定义（Atlas 22 项、Lattice 17 项、Amalgam 10 项），当时三大阵营仅各有一款独立三维样模，其余均为占位几何体；现已按阶段 02 定稿目录全面扩充并在 `ArtSource/` 与 `UnitArtStudies/` 分批推进正式建模。
- **地图与观战界面底数**：工程内已有 Twin Straits、Split Basin、High Cliffs 三张地形预设，并已具备对局参数配置、实时统计抽屉、终局重开与批量对局测试入口。扩展地图将围绕开阔平原、高台峡谷、内海岛链以及集中或分散矿区等显著改变战术走向的布局展开（首版合计建议 5～7 张地图，按实际观战评审效果动态微调）。
- **发布性能与确定性红线**：全程沿用[同版本确定性验证规范](docs/determinism.md)、[Windows 普通对局性能验收口径](docs/benchmark.md#boundaries-and-units)与[观战视角帧耗时目标](docs/art-bible.md#46-spec-b-frame-time-targets)，分开建立普通实战对局、大规模同屏验证与合成极限压力测试三类证据；规划、启动或续跑任何性能基准测试前，必须先执行[性能测试预算检查](docs/benchmark.md#benchmark-budget-check)。

## 历次设计与验证记录

为保持路线图主视图清爽易读，项目自 2026-12-13 以来的逐日三维建模批次验收、阶段 03A / AI-02 原型实验摘要以及阶段 02A～02D 玩法与视觉规范定稿流水账，已完整迁移至 **[开发路线图历史设计与验收归档](docs/archive/roadmap-history.md)**（该归档仅供核查历史哈希清单与早期实验快照，新会话默认无需阅读）。

## 跨会话维护

1. **按任务查阅。** 先读[从这里继续](#从这里继续)。工程见[规格拆分与当前交接](docs/atlas-specs/README.md)，设计依据见 [Atlas 实现计划书](docs/atlas-implementation-plan.md)和[玩法设计交接](docs/gameplay/README.md#阶段交接)，实验见[对战 AI 交接](docs/ai/README.md)和[毕业设计选题](docs/capstone.md)，造型见[Atlas 建模](docs/atlas-modeling.md#新会话入口)。
2. **严守设计与工程流程**：玩法设计讨论遵循[玩法设计协作规范](docs/agents/gameplay-design.md)并使用 `/grill-with-docs`；当独立可验收的工程边界明确后，按 [AGENTS.md](AGENTS.md) 执行 `/to-spec` → `/to-tickets` → `/implement-spec`，在 [GitHub Issues](https://github.com/QzKING2023/RTS_Demo/issues) 登记规格与依赖关系并回链到对应开发阶段。
3. **用自然中文同步进度**：每当阶段状态或交接入口发生变化时，遵循[自然中文表达与文档写作规范](docs/agents/communication-style.md)更新本页顶部交接区、受影响的阶段行与里程碑节点（写明日期、代码或资产版本、核心结论、遗留问题与下一步动作；逐日细节追加至[历史验收归档](docs/archive/roadmap-history.md)），严格区分“设计方案确认”“最小原型跑通”与“正式实机验收”三种状态。
