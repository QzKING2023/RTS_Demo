# 晴日海岸与三阵营观战验收

[#43](https://github.com/QzKING2023/RTS_Demo/issues/43) · Windows · Unity 6000.7.0f1 · URP · 本地分支 `codex/b1-integration`

## 从哪里看

打开 [Spectator 场景](../../../Assets/Scenes/Spectator.unity)，选择 Twin Straits、4v4、种子 42，使用默认席位与 AI。在全图点击地图选点，按 1 看近景、2 看战术、3 返回全图。H 隐藏 HUD 和辅助标记，G 统一识别色。要单独对照模型，在编辑器菜单选择 **RTS Demo → Unit Art → Preview**。

| 子票 | 功能 | 实现 | 复现说明 |
| --- | --- | --- | --- |
| [#44](https://github.com/QzKING2023/RTS_Demo/issues/44) | 晴日海岸、坡道、断崖和接地 | `3b2cfc7`、`8a0f43a` | [取景与参考](../daylight/README.md) |
| [#45](https://github.com/QzKING2023/RTS_Demo/issues/45) | 按稳定 ID 登记外观，缺省回退 | `908cd9e` | [替换一个单位](../../unit-appearances.md) |
| [#46](https://github.com/QzKING2023/RTS_Demo/issues/46) | 三档机位与观察方权限 | `c59b473` | [定位与切换](../daylight/README.md#机位验证) |
| [#47](https://github.com/QzKING2023/RTS_Demo/issues/47) | 动作、挂点与识别状态 | `3a68d64` | [连续识别下的动作](../../unit-appearances.md#动作与表现挂点) |
| [#48](https://github.com/QzKING2023/RTS_Demo/issues/48) | Atlas Linebacker · 111 | `4bf9d32` | [工业装甲与转向](../linebacker/README.md) |
| [#49](https://github.com/QzKING2023/RTS_Demo/issues/49) | Lattice Dart · 214 | `c82561f` | [悬浮与晶面](../dart/README.md) |
| [#50](https://github.com/QzKING2023/RTS_Demo/issues/50) | Amalgam Lobe Guard · 311 | `bc9f091` | [形变与孢子分离](../lobe-guard/README.md) |
| [#51](https://github.com/QzKING2023/RTS_Demo/issues/51) | 编辑器预览和固定实战 | `46b2762` | [六段采集与评分表](../comparison/README.md) |
| [#52](https://github.com/QzKING2023/RTS_Demo/issues/52) | 混编 4v4 终局、观察方与逐步对照 | `a630e9c` | [自然对局脚本](../mixed-spectator/README.md) |

## 功能验收

从 `418b89d` 开始，九张子票在 `f73d9ea` 汇合，修复后以 `b667954` 的代码与资源复验。每组观战和批跑使用相同版本、地图、种子、阵营、席位与输入。

| 检查 | 结果 |
| --- | --- |
| EditMode | 656/656 通过。用 `-testFilter "!InvalidPlayerInvocationExitsWithTwo"` 排除依赖独立 Windows Player 的参数检查。 |
| PlayMode | 48/48 通过，包含设置 `RTS_B1_MATCH=1` 的整局验证。 |
| Twin Straits 4v4，种子 42 | 8,964 个 Tick 逐一一致，队伍 1 获胜。8 席统计一致。复盘可查 72,470 条事件、300 个图表采样，重新定位事件 3 成功。 |
| 另一条镜头路径 | 移动镜头、H 和 G 同开、改变渲染频率，开场 630 个 Tick 全部一致。 |
| Twin Straits 默认 1v1，种子 42 | 1×、2×、4× 各有 12,066 个 Tick 与批跑逐一一致，均为队伍 0 获胜。 |

自然 4v4 共出现 38 个不同的存活单位或建筑 ID。Tick 600 核对了 111、214、311 与旧指挥官、中央母核同场，Tick 4,200 核对了交战双方的战术构图。三名代表都在正常生产中出现。逐步比较未发现摘要差异。

4v4 通过观战 HUD 启动，测试脚本逐步推进真实固定步长组，通常每 30 步渲染一次。1v1 使用合成帧核对速度调度。详见[席位、输入与操作时间表](../mixed-spectator/README.md#输入与操作)。

固定交战独立于自然对局。启用 H、G 后，111–214、111–311 和 214–311 各录近景、战术两种机位，Tick 0–31，每段 32 帧，1920 × 1080，30 fps。独立复跑采集用例 3/3 通过，两次采集的 192 对 PNG 的 SHA-256 逐一相同。六段 H.264 文件均通过完整解码。

本机的 `Builds/B1/final` 下，`duels` 存交战录像和预览，`match` 存自然对局截图，`coast` 存机位与海岸，`models` 存单兵动作。XML 与日志在 `Builds/B1/runs/b667954`。这些目录为本地生成物，复现命令见子票表中的链接。

**真人识别待评。** 首轮目标是至少 5/6 段能正确识别双方并解释动作线索。编辑器预览经过离屏渲染检查，未手动操作预览窗口。未执行性能矩阵、实际倍率测量或独立包验收。

## 修复与复验

| 审查项 | 提交 | 验证行为 |
| --- | --- | --- |
| Standards 1、Spec 1 | `8dc1ac2` | 在近景结束比赛，最后一步即回收败方的新模型，保留胜方。普通阵亡仍按 Tick 播放。 |
| Standards 2、Spec 2 | `4d73735` | 暂停于一次发射，往返全图后姿态和挂点保持，后续动作按原序继续。观察权限丢失仍会清除记录。 |
| Standards 3 | `2968aba` | 连续推进多个 Tick 再绘制，首帧从发射挂点显示，暂停重绘不推进轨迹。 |
| Standards 4 | `8dc1ac2` | 固定步与逐帧的外观更新都纳入表现阶段。诊断说明标出计时重叠，本次未运行性能测试。 |
| Standards 5、6 | `0723e49` | 受击和开火叠加时，样模顶点仍在界内。重新生成样模、Dart 和 Linebacker，共用写入逻辑保留既有引用。 |
| Spec 3 | `6500323` | 混编中按发射源是否有外观定义选择效果。实拍核对旧单位的闪光、曳光和孢子。 |
| Spec 4 | `2b278b0` | 同次采集保留 `sample-111-attack-15.png`、`111-attack-15.png` 两份独立证据。 |
| 额外画面检查 | `6108916` | 云影和水面随比赛 Tick 推进。相同 Tick 的截图一致，往后 60 Tick 的草地和水面发生变化。 |
| 额外画面检查 | `8740cf7` | 全图按屏幕像素留出边距，沿相机轴调整符号渲染深度。1600 × 900 和 1280 × 800 下核对地形上方的单位标识、边缘雷达方框和方向标。 |

全图保持单位在地图上的投影位置。密集编队中不同单位的符号仍会互相遮挡。同一单位在近景和战术显示模型，在全图显示符号。

## 审查范围

两路审查均比较 `git diff 418b89d...f73d9ea`。以下保留修复前的发现，行号指向该版本。两组分别计数，同一问题可能出现在两组中。

## Standards

路径相对 `Assets/RtsDemo/`。以下是五项规范问题。

1. **最严重，终局时阵亡模型可能永久停留。** `Presentation/UnitAppearanceSystem.cs:117–130,230–236` 只靠 `tick - deathTick >= 6` 回收。最后一个核心被摧毁时，同席单位转为残骸，`Simulation/LandCombatSystem.cs:89–91` 随即停止推进 Tick。若此时处于近景或战术视角，原模型会带着席位色停在摧毁动作中，与残骸重叠。违反 `docs/unit-appearances.md:37` 的回收约定。终局应直接完成回收或用表现时钟收尾，补测近景斩首。
2. `Presentation/UnitAppearanceSystem.cs:133–146,238–242` 把切全图与失去识别都交给 `Release()`，同时清空动作记录。暂停在首次发射时切全图再返回，后坐消失，下一发还会重复使用同侧挂点。违反 `docs/unit-appearances.md:31–39` 和 `docs/art-bible.md:114`。拆分模型回收与识别记录重置，补测两次发射间切档。
3. `Presentation/ProjectileVisualSystem.cs:177–186` 仅在 `ticks == 0` 使用挂点。若一帧跨过发射 Tick，首次显示的弹体已在模拟轨迹上，与仍可见的闪光分离。违反 `docs/art-bible.md:114` 的首个可见位置约定。按 ShotId 记录首次显示，测试连续推进两步再渲染。
4. `Presentation/UnitAppearanceSystem.cs:21–26,216–259` 两次更新均未计入 `Stage.Presentation`，模型生成、姿态、材质和回收成本在表现诊断中缺失。按 `docs/benchmark.md:74` 补计主线程表现开销，注明固定步计时重叠。
5. `Editor/UnitAppearanceSample.cs:41–45` 将静态网格边界作为动作范围。`Presentation/UnitAppearance.cs:40–41` 满强度受击或发射会使顶点超出边界 0.12。按 `docs/unit-appearances.md:21` 扩大样模边界并重新生成。

另有一项判断性建议。

6. 可能有 **Duplicated Code**。`Editor/DartGenerator.cs:96–110` 和 `Editor/LinebackerGenerator.cs:74–87` 重复 `EditorUtility.CopySerialized(asset, existing)`、标脏和销毁临时资产。可抽取保留 GUID 的公共保存函数。

只读静态审查，未运行 Unity。`docs/replays/daylight/README.md:15` 已明确本阶段不做连续过渡和实体跟随，未将其列作本阶段缺陷。

## Spec

共 4 项，最严重的是终局残留。以下路径均相对 `Assets/RtsDemo/`。

1. **高 · 终局可能永久保留被摧毁的模型。** #52「无越权信息、残留表现或重复符号。」`Presentation/UnitAppearanceSystem.cs:117–130,230–236` 依靠后续 6 Tick 回收模型。最后一座核心失守时，同席单位一起转为残骸，模拟随即停止推进。近景或战术下，全知或败方观察者会看到模型停在摧毁首帧。建议终局立即回收或用表现层计时收尾，并补近景终局测试。现有整局测试在 Tick 4230 已切回全图。

2. **中 · 暂停往返全图会丢失动作和效果挂点。** #43「以 30 Hz 已提交的姿态和当前可见事件驱动表现。」`Presentation/UnitAppearanceSystem.cs:133–146,174–178,238–257` 将全图隐藏机身当作失去识别，清掉动作历史。首发 Tick 15 暂停，近景切全图再返回，开火姿态归零，仍在场的效果改用模拟起点。应分开处理隐藏模型与撤销权限，补同 Tick 往返检查。

3. **中 · 旧兵种的效果也被替换。** #43「无新定义时保持原表现。」`Presentation/ProjectileVisualSystem.cs:58–64,88–126,174–190` 按阵营统一缩小 Atlas 曳光和闪光、替换 Amalgam 孢子，关闭新外观后仍生效。建议由外观定义选择效果样式，未配置者保留旧效果。

4. **低 · 合并采集会覆盖实车证据。** #48「保留近距离和俯视轮廓对照。」`Tests/PlayMode/FixedEngagement.cs:224–237` 仅按 ID、动作和 Tick 命名。已确认 `Builds/B1/models/111-attack-15.png` 是测试样模，`48/final` 才是实车。建议给样模单独目录或前缀。

已核对 `52/review.xml` 两项通过，4v4 共 8,964 Tick 一致。六段录像齐全，真人盲评待评符合规格。

**审查小结**　Standards 共 6 项，最严重的是终局回收依赖已停止的 Tick。Spec 共 4 项，最严重的是近景和战术终局中已摧毁的模型仍留在战场上。
