# 天狼星峡湾生产示范

只有协调者核对同版证据原件并放行专项后，才能通过受管入口采集。[首训清单](first_training.json)锁定规则提交 `5c5418d2cc3d528fa9267581396da50d8d8d8d8c`。地图和基准 AI 分别取该提交的 `Assets/RtsDemo/Map` 和 `Assets/RtsDemo/AI` 目录树。地形、教师和记录协议沿用清单中的原版本。缺证时不能创建对局。

受管入口只向采集用例提供 `RTS_ATLAS_DEMO_CHECK=1` 和指向已建绝对空目录的 `RTS_ATLAS_DEMO_OUT`。Unity 从 Git 共用目录的 `phase3-ml-python.txt` 读取批准解释器，按实际清单预检。`AtlasStandardEvidenceTests` 的五项守卫使用同一解释器，以临时目录里的合成原件调用正式签收和读回函数，不启动对局，不写正式清单。

## 归档与签收

原件齐备前保留全部空值。签收时将每处空值换成一个对象，使用下表字段。所有摘要均按文件原始字节计算 SHA-256，使用小写十六进制。保留原始换行和编码。

| 字段 | 填写方式 |
| --- | --- |
| `case`、`result` | 正式规则、合法观察和基准表现各填对应英文键名，结果为 `verified`。八局各填完整开局键名，如 `IsisCaldera2v2/17/original`，结果为 `natural`。 |
| `versions` | 从顶层版本中复制 `rules`、`terrain`、`maps`、`baseline` 四个完整对象名，组成一个对象。 |
| `tested`、`token` | 分别取该次受管运行的 `revision` 和 `token`。受测提交可晚于规则提交，正式文件须一致。八局共用同一个受测提交。 |
| `ref` | 三项受控依据共用 `local-phase3-standard-controls/<时间戳>-focus`，时间戳沿用原目录名。八局分别用 `<新版八局父规格>/<该局令牌>`。 |
| `sha256`、`xml_sha256` | 前者取归档完成的 `run.json`，后者取同目录的 `focus.xml` 或 `atlas-standard-series.xml`。 |

保留 Git 共用目录中的 `rts-specs/<父规格>/state.json`、`rts-approvals/<父规格>/scope.json` 和对应的 `<工单>-1.json`。原件按受管记录的 `root` 定位到 `Builds/AI-checks/<报告目录>`。归档时完整保留报告目录，八局还须保留各自的 `claimed.json`、`records/progress.log` 和 `records/final.json`。末帧摘要取自运行报告和受管记录的 `final.sha256`。核对完成前请保留原工作树和路径，单独复制清单或报告无法签收。

定稿预检、采集前和读回时都会核查原件。受控报告须一次通过 `AtlasTrainingReadinessTests` 的八项测试。八局按伊西斯火山口湾 2v2、天狼星峡湾 1v1 的次序，各用种子 17、73，先原位再换位。每局都要通过原有的逐席行为与自然结算检查。

## 生产示范与读回

训练采用种子 17 和标准对手，验证采用种子 73 和偏防守对手。每组各从 S1、S5 示范一次。示范席使用标准开局，只绑定第一座已部署、配备陆军挂件的 T1 通用母厂（108）。同刻出现多座时选择仿真编号最小的一座。每局只绑定一次，归属版本固定为 1。现有生产入口先构造只读观察和候选，再交给教师选择。未接管、主动等待和失败均保留在逐刻记录里。

每局从绑定刻写到首笔同刻受理且确有生产订单的决定。四局连同预检共用最多 10 分钟，受管入口的 15 分钟总限额还包括 Unity 启停、读回与清理。任何一局缺订单都无法交付。每局的 `.jsonl` 保存协议原文，配套 `.json` 保存实际订单身份、行数、起止刻及清单与原文摘要。摘要用于发现文件变化，证据真实性由协调者核对。

Unity 退出后，受管入口向批准解释器传入 `-I -B -X utf8 ml/phase3/read_production_demo.py --manifest <清单绝对路径> --records <记录目录绝对路径>`。成功时标准输出只有一个 JSON 对象，含 `status=verified`、训练与验证计数及 `samples`。每个样本的 `split` 指定集合，`opening` 标识开局，`record` 载有完整生产决定。模型只能读取 `record.observation[0]` 和 `record.candidates`，原动作为 `record.selected[0]`。其余字段用于核对归属和受理。脚本不写文件，不更新参数。
