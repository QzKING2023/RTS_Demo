# RTS_Demo

Unity 6.7 LTS（`6000.7.0f1`，URP）的即时战略观战项目。

**当前交接**　[Atlas 实现计划书](docs/atlas-implementation-plan.md)和[规格拆分](docs/atlas-specs/README.md)已确认。[原图开矿与恢复收入](docs/atlas-specs/first-mine.md)和[第二处矿和连续增援](docs/atlas-specs/second-mine.md)均已通过验收。[矿区遭遇和换路反攻](docs/atlas-specs/mine-encounters.md)也已通过验收。下一份规格是「单挑决胜和重开」。当前由普通规则 AI 决策。三个阵营的普通 AI 全部通过验收后再开发高级 AI。暂不训练或接入 Transformer。旧版在四张原图的开局实测见[基线记录](docs/archive/atlas-baseline-2026-12-18/README.md)。

| 要查的内容 | 入口 |
| --- | --- |
| 交付顺序和当前状态 | [路线图](ROADMAP.md#从这里继续) · [首版需求](docs/prd/first-release-ai-spectator.md) |
| 已确认的玩法和首轮参数 | [三阵营总览](docs/gameplay/README.md) · [Atlas 分册](docs/gameplay/atlas/README.md) · [正式目录](docs/gameplay/atlas/handoff.md#编号与价格复核) |
| 规则 AI 和训练实验 | [完整对战方案](docs/atlas-implementation-plan.md#ai) · [毕业设计实验](docs/ai/README.md) |
| 美术和地图 | [Atlas 建模验收](docs/atlas-modeling.md#新会话入口) · [地图说明](docs/maps/competitive-map-pack.md) · [尺度与经济调研](docs/gameplay/supcom-research.md) |
| 协作与工程 | [项目约定](AGENTS.md) · [术语表](GLOSSARY.md) · [架构决策](docs/adr/) · [性能验证预算](docs/benchmark.md#benchmark-budget-check) |

用指定版本的 Unity 打开项目根目录，首次启动会重建 `Library`。观战入口是 [Spectator 场景](Assets/Scenes/Spectator.unity)。复查同阵营对局时，需选定对应地图，并把所有启用席位设为 Atlas。本机的 `output/pdf/Atlas-Implementation-Plan.pdf` 是首次送审时的快照。批准后的排期和训练顺序以仓库中的 Markdown 为准。大型审阅包和本机验证材料保存在本地 `Builds`、`Logs` 等目录，单独检出 Git 仓库不会自动带上这些文件。
