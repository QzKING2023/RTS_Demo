# 开发路线图历史设计与验收归档

> **历史归档（新会话默认免读）**：本文件完整归档 `ROADMAP.md` 早期的逐日建模交付记录、实验复验摘要与阶段 02 静态推演流水账，仅供核查历史哈希清单、交付包路径与阶段演进脉络时按需查阅。日常开发、玩法实装与三维建模新会话只需阅读 [开发路线图主视图](../../ROADMAP.md)，默认无需加载本文件。

## 2026 年 12 月 21 日 · 阿特拉斯正式开局与基地经济

[父规格 #137](https://github.com/QzKING2023/RTS_Demo/issues/137) 在 `codex/atlas-base-economy` 集成至 `f7db364`。一次 Unity EditMode 短测通过 10 项，覆盖受控开局建矿、发电贴仓、短缺复工和最后一座核心被毁时的结算。维修、残骸回收等分支及正式对局仍未测。已交付的行为、耗时、失败、未决和未测内容见[本次交接](../atlas-specs/atlas-base-economy.md)。

---

## 12 月 20 日的项目交接

- 按本地 `f6fcdb3` 完成[第七份规格「Windows 交付复验」前置检查](../atlas-specs/windows-preflight.md)。仅核对旧记录。交火运河 3v3 两场未决，西顿地峡 4v4 整局未测，未启动正式复验。

- [大部队通行和残局搜索](../atlas-specs/passage-search.md)从 `1d30147` 开始，受测代码为本地 `codex/119-integration` 的 `7746f8c`。九项受控行为和一项西顿地峡八席配置通过，原图整局待验收。[队友求援和多线调兵](../atlas-specs/allies-verification.md)的交火运河两场僵持仍未决，没有续跑。

- 设计者确认[单挑决胜和重开](../atlas-specs/duel.md)通过验收。验收提交为 `d80cabe`。从 `3060f48` 出发，受测代码为本地 `codex/108-integration` 的 `7c05e68`。原图天狼星峡湾两次独立启动和各自的原配置再战均自然决胜。详见[证据与限制](../atlas-specs/duel-verification.md)和[首次完整试行](../agents/ai-verification.md#duel-trial)。下一份规格「队友求援和多线调兵」继续试行，先观察伊西斯火山口湾 2v2 和交火运河 3v3 的完整对局。

## 12 月 19 日的项目交接

- 设计者确认[矿区遭遇和换路反攻](../atlas-specs/mine-encounters.md)通过验收。验收提交为 `5442190`，受测代码为 `b131697`。第四份规格「单挑决胜和重开」从本地 `codex/ai-verification-trial` 继续，保留[工时与分层验证试行工具](../agents/ai-verification.md)。

## 12 月 18 日的项目交接

- [第 3 批水面舰艇与潜艇](../replays/atlas/batch3/README.md)八款及同屏已通过。[第 4 批巨像（122）](../replays/atlas/batch4/README.md)已交付 v03-p02，待设计者验收。Atlas 共有 32 款建筑与 38 款机动单位通过建模验收。
- 地图制作、三阵营设计与中文文稿已汇入本地基线，四张对战地图已接入。现行 C0 规则在原地图上的八场 Atlas 普通镜像对局均未决。详见[清理与对照记录](atlas-baseline-2026-12-18/README.md)。
- [Atlas 实现计划书](../atlas-implementation-plan.md)提交审阅。12 月 27 日仍为首个可视观战版目标，正式规则与毕业设计模型实验另行验收。
- 设计者随后确认计划。三阵营全部完成且规则 AI 通过实战验收后，再启动 Transformer 训练和接入。以本地基线 `f3efc36` 整理了[规格拆分建议](../atlas-specs/README.md)与[首份开矿草案](../atlas-specs/first-mine.md)，待核对范围和依赖。
- 设计者确认[普通 AI、高级 AI 与四种打法](../ai/playstyles.md)的方向。建议先让三个阵营的普通 AI 通过实战验收，再用均衡打法验证高级 AI。当前观战版范围与 Transformer 训练条件不变。
- 设计者确认[原图开矿与恢复收入](../atlas-specs/first-mine.md)验收通过，以 `codex/92-integration` 的 `a43f0f6` 继续。[第二处矿和连续增援](../atlas-specs/second-mine.md)本地代码 `2b7cd74` 已完成复验，40 次受控观察全部达标，首份规格 200 行逐席账目与验收记录一致。待设计者审阅，尚未启动下一份规格。
- 设计者随后确认[第二处矿和连续增援](../atlas-specs/second-mine.md)通过验收。以本地 `codex/97-integration` 的 `8fbfb38` 为开发基线，下一份规格是“矿区遭遇和换路反攻”。

## 一、三维建模批次验收归档（2026-12-15 ～ 2026-12-17）

- **2026-12-17 · [M3 · Atlas 机动单位第 2 批空军建模验收通过](../replays/atlas/batch2/README.md)**
  涵盖 T1 轻型战斗机（105）、T3 战略侦察机（121）及新增空军序列（128～141）共 16 款，机动单位累计制作并验收 **30 / 39**。第二轮修改重构了 13 款，保留 T1 轻型轰炸机（128）、T2 战术轰炸机（132）、T3 战略轰炸机（138）的首轮定稿造型；[鱼雷轰炸机系列](../replays/atlas/batch2/compare-maritime.jpg)改为半埋挂架与内置重雷舱，[对地攻击炮艇系列](../replays/atlas/batch2/compare-gunships.jpg)与运输机系列改用封闭式矢量喷气发动机，其中 T3 重型对地攻击炮艇（140）双火箭巢造型已定稿（武器射击规则另议）。两轮[编队净空检查](../replays/atlas/batch2/groups.txt)共核验 18,396 个模型实例；[98 份定稿哈希清单](../replays/atlas/batch2/approved.sha256)与[第二轮送审清单](../replays/atlas/batch2/review.sha256)一致，并附[三档 FBX 与动作净空检查](../replays/atlas/batch2/clearance.txt)、[64 张 Windows URP 独立实机取景](../replays/atlas/batch2/native.txt)及[专项 EditMode 测试记录](../replays/atlas/batch2/editmode.txt)（初测 43 项通过，延长 T3 重型鱼雷轰炸机 `141` 离舱行程后复测 38 项全过）。
  证据入口：[定稿交付包](../replays/atlas/batch2/README.md#定稿交付) · [三维评审页（按 V 切换两轮对比）](../../Builds/AtlasBatch2/Gallery/Atlas-Batch2-3D.html) · [五系修改前后对照](../../Builds/AtlasBatch2/Gallery/index.html#changes) · [编队总装图](../replays/atlas/batch2/site.jpg) · [机坪对照图](../replays/atlas/batch2/apron.jpg) · [Windows 与动作图集](../../Builds/AtlasBatch2/Gallery/index.html#motion) · [动作演示短片](../../Builds/AtlasBatch2/Gallery/Atlas-02-motion.mp4) · [制作工作间](../../ArtSource/Atlas/Batch2/README.md)。本批仅进入独立预览目录，C0 目录、实战绑定与对战 AI 保持原状。

- **2026-12-16 · [M2 · Atlas 机动单位第 1 批陆军与工程兵建模验收通过](../replays/atlas/batch1/README.md#定稿交付)**
  涵盖 7 款中高阶陆军与 T2 / T3 工程兵（168 / 169）共 9 款，当时机动单位累计制作并验收 **14 / 39**。设计者先通过 T2 主战坦克（102）、T2 机动火炮（115）、T3 重型主战坦克（125）、T3 重型机动火炮（126）、T3 高级移动防空车（127）及两阶工程兵（[42 份文件清单](../replays/atlas/batch1/approved-seven.sha256)），随后确认[两款复审修改稿](../replays/atlas/batch1/README.md#两款复审)——[T2 自行防空车（116）v4](../replays/atlas/batch1/flak-update.jpg) 改为低炮架双联装 40 mm 机炮，[T3 攻城机甲（118）v5](../replays/atlas/batch1/mech-update.jpg) 改为宽肩低位驾驶舱、分趾屈膝底盘与右臂长管单炮。三份总装与九款单体的 [57 份文件哈希清单](../replays/atlas/batch1/approved.sha256)与送审稿一致，[离线评审包](../../Builds/AtlasBatch1/Atlas-Batch1-Review.zip)、[Blender 源工程包](../../Builds/AtlasBatch1/Atlas-Batch1-Blender.zip)、[Unity 预览增量包](../../Builds/AtlasBatch1/Atlas-Batch1-Unity.zip)及[校验文件](../../Builds/AtlasBatch1/review.sha256)均已解压复核。T2 / T3 工程兵（168 / 169）独立预览半径暂用 `0.78`、`0.96`，未改动现行游戏规则或实战默认外观。
  过程记录：[初稿送审](../replays/atlas/batch1/README.md)（[九款总装](../../ArtSource/Atlas/AtlasBatch1.blend)、[十四款总装](../../ArtSource/Atlas/AtlasBatch1Parade.blend)，[首轮 37 张取景](../replays/atlas/batch1/native-first.txt)）→ [五款首轮反馈修订](../replays/atlas/batch1/revisions.jpg)（[20 项 EditMode 测试](../../Builds/AtlasBatch1/Checks/revision-support.xml)）→ [两款复审通过](../replays/atlas/batch1/README.md#两款复审)（[15 张补拍记录](../replays/atlas/batch1/native.txt)、[21 项 EditMode 测试](../../Builds/AtlasBatch1/Checks/second.xml)）。
  证据入口：[三维前后对照页](../../Builds/AtlasBatch1/Gallery/Atlas-Batch1-3D.html#changes) · [火炮部署演示](../../Builds/AtlasBatch1/Gallery/deployment.mp4) · [本机评审图集](../../Builds/AtlasBatch1/Gallery/index.html) · [九款总装图](../replays/atlas/batch1/site.jpg) · [十四款对照图](../replays/atlas/batch1/parade.jpg) · [基地同屏图](../replays/atlas/batch1/base.jpg)。

- **2026-12-16 · [M1d · Atlas 战略设施八款建模验收通过](../replays/atlas/m1d/README.md)**
  设计者确认 4 系 8 款战略设施（160～167）及同屏比例定稿，Atlas 建筑建模累计验收 **32 / 32**。[定稿清单](../replays/atlas/m1d/approved.sha256)与原送审清单一致，并复核 M1a～M1c 既有 123 份文件无变动；专项美术 EditMode 测试 53 项通过。T3 远程火炮阵地（161）保留 16∶9 [近景裁切记录](../replays/atlas/m1d/urp-161-near-raw.jpg)与 [4∶3 完整对照图](../replays/atlas/m1d/urp-arc-profile-43.jpg)。本批仅作陆地美术独立预览，尚未接入正式玩法与对战 AI。
  证据入口：[四系总装图](../replays/atlas/m1d/site.jpg) · [基地同屏图](../replays/atlas/m1d/base.jpg) · [四系总装工程](../../ArtSource/Atlas/AtlasM1d.blend) · [基地总装工程](../../ArtSource/Atlas/AtlasM1dBase.blend) · [三维评审页](../../Builds/AtlasM1d/Gallery/Atlas-M1d-3D.html) · [Windows 图集](../../Builds/AtlasM1d/Gallery/index.html) · [离线评审包](../../Builds/AtlasM1d/Atlas-M1d-Review.zip)。

- **2026-12-16 · [M1c · Atlas 防御与探测设施 15 款建模验收通过](../replays/atlas/m1c/README.md)**
  设计者确认地面点防御塔、防空塔、水上鱼雷塔、雷达站与水上声呐站五系三阶共 15 款建筑（145～159）及同屏比例按送审版定稿，当时建筑建模累计验收 **24 / 32**。[定稿清单](../replays/atlas/m1c/approved.sha256)记录 62 份源文件与导出。Twin Straits 地图（种子 42）同阵营镜像 1v1 对局于第 17,586 Tick 正常完赛，确认未混入独立预览模型；EditMode 测试 1,009 项通过，PlayMode 测试 115 项通过（5 项按配置跳过），零失败。
  证据入口：[五系总装图](../replays/atlas/m1c/site.jpg) · [沿岸同屏图](../replays/atlas/m1c/coast.jpg) · [五系总装工程](../../ArtSource/Atlas/AtlasM1c.blend) · [沿岸总装工程](../../ArtSource/Atlas/AtlasM1cCoast.blend) · [三维评审页](../../Builds/AtlasM1c/Gallery/Atlas-M1c-3D.html) · [Windows 图集](../../Builds/AtlasM1c/Gallery/index.html) · [15 款同步环绕短片](../../Builds/AtlasM1c/Gallery/fifteen.mp4)。

- **2026-12-16 · [M1b · Atlas 扩张与升级建筑建模验收通过](../replays/atlas/m1b/README.md)**
  设计者确认 T2 / T3 发电厂（170 / 171）、物质储仓（172）、能量储仓（173）、T3 物质制造器（174）共 5 个建筑编号、9 套外观及 17 个升级与部署分件定稿，当时建筑累计验收 **9 / 32**（[定稿清单](../replays/atlas/m1b/approved.sha256)记录 42 份文件）。通用母厂（108）按队伍可见生产情报显示三种生产挂件与科技阶梯；Twin Straits 地图（种子 42）普通 1v1 对局于第 17,586 Tick 完赛，实际观察到通用母厂从空槽切换至陆军挂件并交付 T1 轻型坦克（111）。EditMode 测试 992 项通过，PlayMode 测试 115 项通过（5 项按配置跳过）。
  证据入口：[扩张总装图](../replays/atlas/m1b/site.jpg) · [升阶总装图](../replays/atlas/m1b/district.jpg) · [扩张总装工程](../../ArtSource/Atlas/AtlasM1b.blend) · [升阶总装工程](../../ArtSource/Atlas/AtlasM1bUpgrades.blend) · [三维评审页](../../Builds/AtlasM1b/Gallery/Atlas-M1b-3D.html) · [原生图集](../../Builds/AtlasM1b/Gallery/index.html) · [72 秒转台短片](../../Builds/AtlasM1b/Atlas-M1b.mp4) · [制作工作间](../../ArtSource/Atlas/M1b/README.md)。

- **2026-12-15 · [M1a · Atlas 开局基地四款建筑建模验收通过](../replays/atlas/m1a/README.md)**
  设计者确认核心基地（175）、通用母厂（108）、物质采集器（107）、T1 发电厂（109）四款建筑及与 T1 工程兵（106）、T1 轻型坦克（111）的六件同屏比例按首版定稿，建筑累计验收 **4 / 32**。其中通用母厂（108）、物质采集器（107）、T1 发电厂（109）已接入实战默认外观，切换前后前 640 Tick 模拟摘要完全一致；核心基地（175）暂留独立预览（C0 对局仍由旧版机动指挥官 `101` 开局）。相关 EditMode 测试 131 / 131、PlayMode 测试 51 / 51 通过。
  证据入口：[三维预览页](../../Builds/AtlasM1a/Gallery/Atlas-M1a-3D.html) · [本机评审页](../../Builds/AtlasM1a/Gallery/index.html) · [六件总装图](../replays/atlas/m1a/site.jpg) · [六件总装工程](../../ArtSource/Atlas/AtlasM1a.blend) · [四款同步环绕短片](../../Builds/AtlasM1a/Gallery/four.mp4) · [复现说明](../../ArtSource/Atlas/M1a/README.md)。

- **2026-12-15 · [M0 / M2 · Atlas 机动单位第 0 批五款地面车辆建模验收通过](../replays/atlas/batch0/README.md)**
  先完成首件样模 [T1 轻型坦克（Linebacker，111）](../replays/atlas/111/README.md)（基线 `14d765b`，三档网格 `5,760 / 1,632 / 304` 三角面，EditMode 78 项、PlayMode 41 项通过），随后扩展 T1 地面侦察车（Surveyor，113）、T1 轻型机动火炮（Lobber，123）、T1 轻型防空车（Skipper，124）与 T1 工程兵（Engineer，106），机动单位累计验收 **5 / 39**。按设计者[比例修订反馈](../replays/atlas/batch0/README.md#比例修订)拉长 T1 轻型机动火炮（123）斜向单管轮廓并收细延长 T1 轻型防空车（124）双联机炮，EditMode 86 项、PlayMode 45 项通过。T1 轻型坦克（111）、T1 地面侦察车（113）、T1 工程兵（106）已进入普通对局默认外观，其余两款暂留独立预览。
  证据入口：[本机图鉴](../../Builds/AtlasT1/Gallery/index.html) · [同尺度新旧对照图](../replays/atlas/batch0/plates-proportions.jpg) · [五款编队同屏图](../replays/atlas/batch0/plates-squad.jpg) · [比例同步环绕短片](../../Builds/AtlasT1/Gallery/proportions.mp4) · [四车环绕短片](../../Builds/AtlasT1/Gallery/four.mp4) · [五车总装工程](../../ArtSource/Atlas/AtlasT1.blend)。

---

## 二、对战 AI 实验与基础设施验证归档（2026-12-14 ～ 2026-12-15）

- **2026-12-15 · [阶段 03A 首批基础设施工程复验（#87）](../ai/03a/review.md)**
  以提交 `93ffd10` 为 C0 基准对照，在本地分支 `codex/87-integration`（提交 `04a06ae`）完成观战模式与批量对局测试两端复验（详见[复现步骤](../ai/03a/README.md)与[配对摘要](../ai/03a/summary.json)）。Twin Straits 地图（种子 42）普通 1v1 对局的首个双候选决策点出现在第 451 Tick：选择生产 T1 轻型坦克（111）的分支于第 540 Tick 交付；选择将通用母厂（108）升级至 T2 的分支于第 2,616 Tick 因工厂被毁而取消，两分支 60 秒净战损均为 `-35`（判为无偏好），整局均由 Bravo 席位获胜。正式阶段 02A 设计的 40 秒工厂升阶工时与跨种子采样训练另立规格验证。

- **2026-12-14 · [阶段 AI-02 第一笔生产订单配对原型验证](../../prototype/ai-02/README.md)**
  基于提交 `93ffd10` 的独立原型导出通过 [6 项 EditMode 测试](../../prototype/ai-02/results.txt)。在 Twin Straits 地图（种子 42）普通 1v1 中共统计到 112 段空闲期、1,448 次同时具备“生产单位”与“升级工厂”两项候选的机会，原版规则预算检查通过 0 次；在资源充足的受控后续订单场景中，先将通用母厂升至 T2 可使 T2 机动火炮（115）提前 3 秒交付。

- **2026-12-14 · [阶段 AI-01 设计目标与决策边界确认](../ai/01-decision-boundaries.md#设计者确认)**
  确认双层 AI 授权边界（`AI-01·1～7`）。[C0 代码静态核查](../ai/01-decision-boundaries.md#c0-核查与-ai-02-交接)表明现行规则先判断是否升级工厂，且提交指令时还会二次复查预算；后续实验必须分开记录原定规则选择、实际拍板动作、主动等待、规则接管、未发令、订单被拒与执行结果，并严格区分 C0 原版（升 T2 基础工时 6 秒）与阶段 02A 首轮设计（升 T2 基础工时 40 秒）的规则版本。

---

## 三、阶段 02 三阵营玩法与视觉规范定稿归档（2026-12-13 ～ 2026-12-17）

- **2026-12-17 · [阶段 02D-02 融聚母群（Amalgam）微观细则](../gameplay/amalgam/micro-physics.md)与 [M8～M10 视觉造型规范](../amalgam-visual-design.md)定稿（`Q479～Q482`）**
  在独立工作树 `.worktrees/faction-design` 确认：母体核心（301）在 `5,166` 物质储量处达到半径 `3.20` 的物理体积软封顶，支持沿外圈 12 个方向分裂出兵，并允许最多 4 座母体核心围拢供养实验级巨兽“绽放泰坦”（312）蜕变大茧；营养囊球（313）沿坡道绕行、可穿过友军并在来源母体阵亡后转化为中立残骸；多单位争夺同一残骸按两轮平分结算，结茧蜕变期间匀速增长生命上限，活体器官主动升级途中拔根挪位保留已攒进度；近战隐身单位进入 `4.5` 暴露圈时同步起算 `0.70 秒` 显形前摇，目标在出手瞬间退开触及范围则攻击落空。同步锁定全部 49 款现役单位与活体器官在 `65°` 战术俯角下的单色剪影标准、水陆与拔根双形态、三阶进化外观递进规则及 `M8～M10b` 六小批快速送审计划（未改动 Unity 代码或资产）。

- **2026-12-17 · [阶段 02C-02 晶格网络（Lattice）地形离厂细则](../gameplay/lattice/micro-physics.md)与 [M5～M7 视觉造型规范](../lattice-visual-design.md)定稿（`Q475～Q478`）**
  在独立工作树 `.worktrees/faction-design` 确认：跨高台悬崖连线遮挡几何条件（$d_{\text{high}} < d_{\text{low}}$）、平缓海岸水陆建筑贴边零跳相连、贴岸水面折跃坞口（208）向深海侧偏移 `+0.40` 交付超重型海面战舰（Monolith，246）及水深 `≥ 10` 解锁潜艇折跃、远程支援单位射界与停稳规则、光学隐身单位恢复至 `15%` 机体储能方可重新隐身、多武器同开火优先扣费顺序，以及母核晶舱（218 / 219）扎根展开时单向上调生命上限规则。同步锁定全部 65 款现役单位与建筑在 `65°` 战术俯角下的单色剪影标准、三阶升级结构规矩与 `M5a～M7` 六小批快速送审计划（未改动 Unity 代码或资产）。

- **2026-12-17 · [阶段 02C / 02D 二轮核心机制校准（`Q471～Q474`）与美术圣经同步](../art-bible.md)**
  确认四项跨专题校准：① 放宽晶格网络机动部队接网补能条件至任一已建成连通建筑供电圈（[ADR-0021](../adr/0021-lattice-onboard-energy.md)）；② 将陆地与水面折跃坞口（208）调整为陆空产线与海空产线各有侧重分工（[ADR-0025](../adr/0025-lattice-multi-core-topology-and-optical-cloak.md)）；③ 将汲取囊泡（307）升级方式统一为与母体核心同源的体内蓄流主动升级；④ 将融聚母群全部战术与战略活体器官扩展为 `334～351` 完整主动升级体系并保留拔根缓慢挪位能力（[ADR-0026](../adr/0026-amalgam-voluntary-tiering-vesicle-logistics-and-evolution.md)）。同步更新[美术圣经](../art-bible.md)与[队伍视角情报边界 ADR-0011](../adr/0011-team-view-information-boundary.md)，清理旧版副核中枢残留。

- **2026-12-16 · [阶段 02C 晶格网络](../gameplay/lattice.md)与 [阶段 02D 融聚母群](../gameplay/amalgam.md)玩法设计总纲定稿（`Q436～Q470`）**
  完成双阵营八项交付分册与首轮参考数值算例：晶格网络母核心三阶建造算力 `100 / 300 / 1000`、机体储能与 4 款耗能光学隐身单位续航测算；融聚母群母体核心升阶门槛与保底线 `600 → 1400（保底 800）→ 4800（保底 2640）`、每 `5 秒` 吐出营养囊球定量 `20 / 65 / 180`、全员吞噬残骸 `75%` 转化率与 9 条作战进化链造价差额守恒表；完成两轮水域对照、7 组战略破局对照场景（`S1～S7`）与 6 组残局清剿对照场景（`E1～E6`）的三阵营横向复核，并同步修订阶段 02A 文档与 `GLOSSARY.md`。

- **2026-12-14 · 阶段 02B 阿特拉斯重工（Atlas）12 个专题整体验收通过（`Q246～Q435`）**
  - **阵营基础与军团总表（`Q246～Q393`）**：在[阵营基础](../gameplay/atlas.md)中确立多座核心基地（175）存亡制、不可逆核心专精（行星要塞与核心雷达设施）、核心与通用母厂（108）起飞转移、两栖工程兵隔岸开矿及[三种矿区布局对照](../gameplay/atlas.md#矿区对照)；期间通过 `Q321～Q322` 全局修订[天然矿点仅在可建造陆地（含沿岸与岛屿）生成](../gameplay/economy.md#出生区与外围矿点)，通过 `Q329` 明确[矿点中心格专供采集设施占用](../gameplay/construction.md#正方形建筑网格)。在[军团总表](../gameplay/atlas/roster.md#各阶职责覆盖表)中确立 15 个系列、35 款常规单位分工，明确跨域单位“某域仅供通行”标记与航空母舰专修本席舰载机规则。
  - **分域兵种、设施与终局复核（`Q394～Q435`）**：依次完成[陆军 11 款](../gameplay/atlas/land.md)（含 T3 攻城机甲 `118` 超出自身光学视野压制低阶地面点防御塔）、[空军 16 款](../gameplay/atlas/air.md)、[运输与投送](../gameplay/atlas/transport.md)（三阶总运载量 `4 / 12 / 32`，按乘员阶梯占 `1 / 2 / 4` 跨阶混装，悬停分批装卸、坠机全损且运输机仅限落地由工程兵维修）、[水面舰艇 6 款](../gameplay/atlas/surface.md)（T2 / T3 航空母舰容量 `8 / 24`，逐机独立付费维修、沉舰全损）、[水下单位 2 款](../gameplay/atlas/submerged.md)（含 T3 攻城机甲沿深水海床潜行登陆）、[防御与探测设施 15 款](../gameplay/atlas/defense.md)（常规防御塔断电仍可凭有效探测信号开火，主动探测与核心专精依赖供电）、[战略设施 8 款](../gameplay/atlas/strategic.md)、[实验级巨兽“巨像”（122）](../gameplay/atlas/experimental.md)（主炮零能耗、行进间按 T3 速率生产 7 款 T1 / T2 陆军战斗单位，涉水跨海期间停火停产、登陆恢复）、[联合行动与终局](../gameplay/atlas/joint.md)及[阵营复核与编号迁移交接](../gameplay/atlas/handoff.md)。全部结论均为静态推演定稿，待 Unity 实装与对局验证。

- **2026-12-13 · 阶段 02A 全局玩法框架八个主题确认定稿（`Q1～Q245`）**
  [全局玩法框架汇总](../gameplay/framework.md)确立共通经济、正方形建筑网格、[九种离厂布局二维推演](../gameplay/factory-exit.md#二维推演)、三阶科技与实验级巨兽、七类战场职责、三类攻击形式、四层作战域与队伍共享情报边界，以及[战略博弈与斩首终局规则](../gameplay/strategy-endgame.md)（公开出局席位与时间但隐藏剩余核心位置、[正式终局截断后续战斗伤害](../adr/0005-simulation-determinism-and-rule-equivalence.md#02a-斩首与终局殉爆)、[批量对局测试未决场次](../adr/0014-match-duration-and-assassination.md)单列持续僵局与时长上限两类）。静态核查同时记录了现行 C0 代码与设计目标的差距（如 C0 三阵营均缺直接对空的 T3 常规单位、瞬发光束可越过敌方普通前排、晶格网络机动单位开火直接扣减席位总能量等），留待后续实装与受控测试逐项对齐。
