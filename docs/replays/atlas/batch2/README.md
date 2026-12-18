# Atlas 移动单位第 2 批 · 空军

**2026-12-17 · 设计者确认第二轮 16 款空军建模全部通过。** Atlas 移动单位累计制作并验收 30 / 39，建筑 32 / 32。第二轮重构 13 款。128、132、138 沿用首轮造型，三架共 18 份文件与[首轮摘要](first.sha256)完全一致。全部模型仅进入独立预览。

[三维评审，按 V 比较两轮](../../../../Builds/AtlasBatch2/Gallery/Atlas-Batch2-3D.html) · [五系前后同屏](../../../../Builds/AtlasBatch2/Gallery/index.html#changes) · [Windows 动作分解](../../../../Builds/AtlasBatch2/Gallery/index.html#motion) · [20 秒动作短片](../../../../Builds/AtlasBatch2/Gallery/Atlas-02-motion.mp4) · [编队俯视](site-plan.jpg) · [机坪](apron.jpg) · [机坪俯视](apron-plan.jpg)

![同一比例下的 16 款飞机。近排 T1，中排 T2，远排 T3](site.jpg)

从左至右为对地炮艇、战斗机、侦察机、运输机、轰炸机、鱼雷轰炸机。两端从 T2 起步。机坪另放 108 通用母厂、111 轻型坦克、106 工程兵和 118 攻城机甲作尺度参照。

## 定稿交付

| 交付件 | 内容和入口 |
| --- | --- |
| [离线评审包](../../../../Builds/AtlasBatch2/Atlas-Batch2-Review.zip) | 完整解压后打开 `Gallery/index.html`。含三维总页、六个系列页、26 张 Blender 图、10 张前后对照、64 张 Windows 取景和 20 秒动作短片。每张图均有原图及缩略图 |
| [Blender 可编辑源包](../../../../Builds/AtlasBatch2/Atlas-Batch2-Blender.zip) | 保留相对目录，打开 `ArtSource/Atlas/AtlasBatch2.blend`。含 16 款单体、编队和机坪、四款地面参照及复核所需的脚本和导出。首轮工程独立存放在 `Batch2/Prior/Round1` |
| [Unity 预览增量](../../../../Builds/AtlasBatch2/Atlas-Batch2-Unity.zip) | 用于已有第 0、1 批和 M1a～M1d 的同一 RTS_Demo 项目。含三档网格、AO、材质、挂点、预览 Prefab、工具、测试和原始 `.meta`。当前工作区已经具备这些文件 |
| [交付 SHA-256](../../../../Builds/AtlasBatch2/review.sha256) | 两个离线入口、短片及三个 ZIP。[98 份工程文件定稿清单](approved.sha256)与[第二轮送审清单](review.sha256)逐字节一致 |

三个包已逐项校验并解压。用解压后的源工程重开首轮、定稿各两份总装，复查 16 款三档模型及 2,544 组姿态。独立重建的三维总页和编队检查记录与交付版逐字节一致。断网打开交付包内七个三维页，复查旋转及两轮切换。另查图集、窄屏与短片播放。Unity 增量的 218 个文件与原项目一致。

## 首轮反馈与改动

设计者希望保留三款轰炸机的辨识度，减少其他系列只换配件的相似感，去掉鱼雷机的浮筒和运输机、炮艇的外露风扇。下图从同一机位对照原始网格和本轮网格。三维页点编号查看单机，按 V 或点版本按钮切换，镜头、姿态进度、网格细节和席位色保持一致。

| 系列 | 同机位 | 俯视剪影 | 本轮造型 |
| --- | --- | --- | --- |
| 鱼雷轰炸机 | [首轮与本轮](compare-maritime.jpg) | [剪影](compare-maritime-top.jpg) | 136 前掠翼、短鸭翼、单雷半埋。141 宽机首、回折翼，重雷收入机腹 |
| 对地炮艇 | [首轮与本轮](compare-gunships.jpg) | [剪影](compare-gunships-top.jpg) | 135 串列座舱、长尾梁、双发。140 短宽机身、四发和两座六联装火箭巢 |
| 运输机 | [首轮与本轮](compare-lifters.jpg) | [剪影](compare-lifters-top.jpg) | 129 短舱双发。133 偏置驾驶舱、前窄后宽的错列四发。139 宽驾驶台、双纵梁、六发 |
| 战斗机 | [首轮与本轮](compare-fighters.jpg) | [剪影](compare-fighters-top.jpg) | 105 单尾短三角翼。131 宽肩后掠双尾。137 机首分成两根炮梁，座舱后移 |
| 侦察机 | [首轮与本轮](compare-scouts.jpg) | [剪影](compare-scouts-top.jpg) | 130 上折翼尖。134 短翼端板与横向阵列。121 闭合长翼与中空环形雷达 |

![136、141 两轮造型，用同一镜头显示](compare-maritime.jpg)

## 逐款定稿

点击编号看单体图，点击机型打开三维页，点击英文名打开 Blender。半径与全高采用[空军清单](../../../gameplay/atlas/air.md)的模拟尺寸，单位为世界单位。三角面数来自交付 FBX 回读，分件与挂点在每档各保留一套。除 Picket、Osprey 外，英文名仅供本地文件定位。

| 编号 | 机型 | 版本 | 层 | 半径 / 全高 | 近 / 中 / 远三角面 | 分件 / 挂点 | 源工程 | Windows |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| [105](105.jpg) | [T1 轻型战斗机](../../../../Builds/AtlasBatch2/Gallery/Atlas-Batch2-3D.html#105) | v2 | 低 | 0.55 / 0.6 | 2579 / 1015 / 362 | 4 / 7 | [Picket](../../../../ArtSource/Atlas/Picket/Picket.blend) | [55°](urp-105-near.jpg) |
| [131](131.jpg) | [T2 战斗机](../../../../Builds/AtlasBatch2/Gallery/Atlas-Batch2-3D.html#131) | v3 | 高 | 0.75 / 0.8 | 4591 / 1899 / 656 | 4 / 8 | [Lancer](../../../../ArtSource/Atlas/Lancer/Lancer.blend) | [55°](urp-131-near.jpg) |
| [137](137.jpg) | [T3 制空战斗机](../../../../Builds/AtlasBatch2/Gallery/Atlas-Batch2-3D.html#137) | v3 | 高 | 0.95 / 1 | 5210 / 2114 / 994 | 5 / 9 | [Rapier](../../../../ArtSource/Atlas/Rapier/Rapier.blend) | [55°](urp-137-near.jpg) |
| [128](128.jpg) | [T1 轻型轰炸机](../../../../Builds/AtlasBatch2/Gallery/Atlas-Batch2-3D.html#128) | v1 | 低 | 0.75 / 0.8 | 4592 / 1728 / 412 | 4 / 7 | [Kestrel](../../../../ArtSource/Atlas/Kestrel/Kestrel.blend) | [55°](urp-128-near.jpg) |
| [132](132.jpg) | [T2 战术轰炸机](../../../../Builds/AtlasBatch2/Gallery/Atlas-Batch2-3D.html#132) | v1 | 高 | 1 / 1 | 6596 / 2806 / 798 | 5 / 9 | [Harrier](../../../../ArtSource/Atlas/Harrier/Harrier.blend) | [55°](urp-132-near.jpg) |
| [138](138.jpg) | [T3 战略轰炸机](../../../../Builds/AtlasBatch2/Gallery/Atlas-Batch2-3D.html#138) | v1 | 高 | 1.35 / 1.3 | 6752 / 2613 / 916 | 6 / 10 | [Albatross](../../../../ArtSource/Atlas/Albatross/Albatross.blend) | [55°](urp-138-near.jpg) |
| [130](130.jpg) | [T1 侦察机](../../../../Builds/AtlasBatch2/Gallery/Atlas-Batch2-3D.html#130) | v2 | 低 | 0.45 / 0.5 | 2827 / 1147 / 344 | 4 / 7 | [Swift](../../../../ArtSource/Atlas/Swift/Swift.blend) | [55°](urp-130-near.jpg) |
| [134](134.jpg) | [T2 高级侦察机](../../../../Builds/AtlasBatch2/Gallery/Atlas-Batch2-3D.html#134) | v2 | 高 | 0.7 / 0.7 | 4277 / 1755 / 308 | 6 / 8 | [Watcher](../../../../ArtSource/Atlas/Watcher/Watcher.blend) | [55°](urp-134-near.jpg) |
| [121](121.jpg) | [T3 战略侦察机](../../../../Builds/AtlasBatch2/Gallery/Atlas-Batch2-3D.html#121) | v2 | 高 | 0.9 / 0.9 | 5724 / 2477 / 922 | 6 / 9 | [Osprey](../../../../ArtSource/Atlas/Osprey/Osprey.blend) | [55°](urp-121-near.jpg) |
| [129](129.jpg) | [T1 轻型运输机](../../../../Builds/AtlasBatch2/Gallery/Atlas-Batch2-3D.html#129) | v4 | 低 | 0.9 / 1.1 | 5887 / 1770 / 378 | 7 / 12 | [Porter](../../../../ArtSource/Atlas/Porter/Porter.blend) | [55°](urp-129-near.jpg) |
| [133](133.jpg) | [T2 运输机](../../../../Builds/AtlasBatch2/Gallery/Atlas-Batch2-3D.html#133) | v4 | 低 | 1.25 / 1.4 | 9858 / 3261 / 1000 | 19 / 20 | [Hauler](../../../../ArtSource/Atlas/Hauler/Hauler.blend) | [55°](urp-133-near.jpg) |
| [139](139.jpg) | [T3 重型运输机](../../../../Builds/AtlasBatch2/Gallery/Atlas-Batch2-3D.html#139) | v4 | 低 | 1.65 / 1.8 | 13667 / 4615 / 996 | 30 / 28 | [Overland](../../../../ArtSource/Atlas/Overland/Overland.blend) | [55°](urp-139-near.jpg) |
| [135](135.jpg) | [T2 对地攻击炮艇](../../../../Builds/AtlasBatch2/Gallery/Atlas-Batch2-3D.html#135) | v2 | 低 | 0.95 / 1.1 | 5558 / 2084 / 622 | 6 / 11 | [Shrike](../../../../ArtSource/Atlas/Shrike/Shrike.blend) | [55°](urp-135-near.jpg) |
| [140](140.jpg) | [T3 重型对地攻击炮艇](../../../../Builds/AtlasBatch2/Gallery/Atlas-Batch2-3D.html#140) | v2 | 低 | 1.2 / 1.4 | 10089 / 3341 / 934 | 11 / 27 | [Goshawk](../../../../ArtSource/Atlas/Goshawk/Goshawk.blend) | [55°](urp-140-near.jpg) |
| [136](136.jpg) | [T2 鱼雷轰炸机](../../../../Builds/AtlasBatch2/Gallery/Atlas-Batch2-3D.html#136) | v2 | 低 | 0.95 / 0.9 | 5174 / 2319 / 720 | 6 / 13 | [Petrel](../../../../ArtSource/Atlas/Petrel/Petrel.blend) | [55°](urp-136-near.jpg) |
| [141](141.jpg) | [T3 重型鱼雷轰炸机](../../../../Builds/AtlasBatch2/Gallery/Atlas-Batch2-3D.html#141) | v2 | 低 | 1.2 / 1.1 | 6248 / 2718 / 992 | 6 / 13 | [Cormorant](../../../../ArtSource/Atlas/Cormorant/Cormorant.blend) | [55°](urp-141-near.jpg) |

16 架各一架共 99,629 / 37,662 / 11,354 个三角面，129 个分件、198 个挂点。面数用于模型复查，未进行性能基准测试。

## 重点对照

| 系列与造型 | 同屏 | 近景 LOD0 | 战术 LOD2 | B1 动作 | 公共色 LOD1 |
| --- | --- | --- | --- | --- | --- |
| 战斗机 · 单尾三角翼、宽肩双尾、双叉炮梁 | [比例](fighters.jpg) | [55°](urp-fighters-near.jpg) | [65°](urp-fighters-tactical.jpg) | [近景](urp-fighters-active.jpg) | [中景](urp-fighters-mid.jpg) |
| 轰炸机 · 宽直翼单腹挂、双发宽翼、厚飞翼 | [比例](bombers.jpg) | [55°](urp-bombers-near.jpg) | [65°](urp-bombers-tactical.jpg) | [近景](urp-bombers-active.jpg) | [中景](urp-bombers-mid.jpg) |
| 侦察机 · 折翼鼻镜、横向阵列、闭合翼环形雷达 | [比例](scouts.jpg) | [55°](urp-scouts-near.jpg) | [65°](urp-scouts-tactical.jpg) | [近景](urp-scouts-active.jpg) | [中景](urp-scouts-mid.jpg) |
| 运输机 · 双发短舱、错列四发、双梁六发 | [比例](lifters.jpg) | [55°](urp-lifters-near.jpg) | [65°](urp-lifters-tactical.jpg) | [近景](urp-lifters-active.jpg) | [中景](urp-lifters-mid.jpg) |
| 对地炮艇 · 双发长尾、四发双火箭巢 | [比例](gunships.jpg) | [55°](urp-gunships-near.jpg) | [65°](urp-gunships-tactical.jpg) | [近景](urp-gunships-active.jpg) | [中景](urp-gunships-mid.jpg) |
| 鱼雷轰炸机 · 前掠翼半埋单雷、回折翼内置重雷 | [比例](maritime.jpg) | [55°](urp-maritime-near.jpg) | [65°](urp-maritime-tactical.jpg) | [近景](urp-maritime-active.jpg) | [中景](urp-maritime-mid.jpg) |

- **鱼雷轰炸机**　[136 半埋](urp-cradle-held.jpg) → [夹臂打开 51°](urp-cradle-open.jpg) → [单雷离架](urp-cradle-released.jpg)。[141 收舱](urp-fish-held.jpg) → [舱门打开 90°](urp-fish-open.jpg) → [重雷离舱](urp-fish-released.jpg)。重雷的演示行程从 0.385 延至 0.605 个归一化模型单位，确保弹体完全越过舱门。两机均只放一枚。
- **对地炮艇**　[140 巡航](urp-salvo-cruise.jpg)与[俯攻](urp-salvo-aim.jpg)可对照火箭巢的 18° 俯角。[首管](urp-chin-left.jpg)与[次管](urp-chin-right.jpg)独立后坐。12 枚火箭有独立挂点，未接入发射、伤害或自动索敌。
- **运输机**　[129 平飞](urp-vector-cruise.jpg) → [喷口转向](urp-vector-tilt.jpg) → [悬停](urp-vector-hover.jpg)。发动机前端封闭，两翼的转轴随发动机数量成对布置。[139 平飞](urp-cargo-hover.jpg) → [开舱](urp-cargo-open.jpg) → [吊钩伸出](urp-cargo-transfer.jpg) → [回收](urp-cargo-stowed.jpg) → [落地](urp-cargo-landed.jpg)。[运力](../../../gameplay/atlas/transport.md)为 4 / 12 / 32，同时装卸位为 1 / 2 / 4。139 背部装置指示护盾状态。原生机位下 129 在左上、133 在左下、139 在右侧。
- **战斗机**　[俯视](../../../../Builds/AtlasBatch2/Gallery/Atlas-Batch2-3D.html#fighters/top)比较三款机头与尾翼。137 两门炮分别后坐。
- **侦察机**　130 只带光学头。134 和 121 有独立雷达。对照 121 [开机](urp-radar-on.jpg)与[停扫](urp-radar-off.jpg)，停扫时保留光学头。
- **轰炸机**　保留固有机型。132 对称挂两弹，演示单次左侧投放。138 的[机腹](../../../../Builds/AtlasBatch2/Gallery/Atlas-Batch2-3D.html#138/belly)能看清[闭舱](urp-bay-held.jpg)、[开门](urp-bay-open.jpg)、[重弹脱离](urp-bay-released.jpg)的顺序。

## 已做检查

- [WebGL 动作短片](../../../../Builds/AtlasBatch2/Gallery/Atlas-02-motion.mp4)　使用独立模型的动作链，依次演示 136 解锁、141 离舱、129 喷口偏转和 140 俯瞄。每段 5 秒，1080p、30 帧每秒，共 600 帧。镜头随动作调整，时长不代表游戏参数。
- [Blender 与 FBX](clearance.txt)　16 个单体和两个相对链接总装。核对法线、UV、AO、枢轴、挂点、喷口方向、火箭弹头及挂架净空。每款每档采样 53 个相位，共 2,544 组。运输机落地时脚底归零。
- [离线编队](groups.txt)　29 种布局、21 个相位、三档细节、两个版本，共 18,396 个实例，未发现跨模型网格相交。使用 Chrome 验证 13 款同机位切换、三档模型、动作、点击、旋转、席位色、停扫和窄屏操作。
- [Windows URP](native.txt)　64 张独立预览，Tick 0，Direct3D 12，2560 × 1440。28 张原生画面包含 16 张单机近景和六组 55°、65° 对照，另有 36 张专门构图。常规组地面 Y=4，机体中心 Y=5.5。[分层图](urp-bands.jpg)单独将 121 放在 Y=9，105 保持 Y=5.5。轮廓阴影取自中立姿态的远景网格。
- [EditMode](editmode.txt)　飞机、预览、调色板共 43 项通过。141 延长离舱行程后复测 38 项飞机用例均通过。批处理日志有授权客户端校验与 Pipeline Server 端口提示，Player 有 D3D12 信息队列查询提示。导入、复测、构建和取景均已完成。
- [本轮送审清单](review.sha256)包含 98 份文件，另核对 131 个 Unity GUID 及引用。可打开[首轮总装](../../../../ArtSource/Atlas/Batch2/Prior/Round1/AtlasBatch2.blend)、[本轮总装](../../../../ArtSource/Atlas/AtlasBatch2.blend)、[本轮机坪](../../../../ArtSource/Atlas/AtlasBatch2Apron.blend)。[工作间与复现](../../../../ArtSource/Atlas/Batch2/README.md) · [外观接入说明](../../../unit-appearances.md#新增或替换一个兵种)。

## 设计者意见与待验证项

**设计者意见**　2026-12-17 确认本批质量通过，按[逐款定稿表](#逐款定稿)中的 16 款第二轮送审版本封存。136、141 的机腹收纳、运输机与炮艇的封闭式转向喷口和 140 的双火箭巢均保留。火箭的瞄准、射击与伤害规则由[空军玩法设计](../../../gameplay/atlas/air.md)另行确定。

| 模型预览 | 玩法实装 | 实战外观 | AI 使用 | 观战可读性 |
| --- | --- | --- | --- | --- |
| 16 款独立预览，建模全部通过 | C0 仅有 105、121 的原定义，121 仍有武器。本批按 02B 制作无武装侦察机和 129 | 仅在 `UnitArtStudies` 注册，默认绑定未改 | 本批未接入 | 已看独立镜头。真实对局、遮挡、选取、识别与战略图标待查 |

侧炮在预览中向外转动、俯角为 0～24°，尚需验证 133、139 对空和对地的全向射界。吊钩、弹药、雷达、护盾仅演示模型状态。未模拟载员、能耗、碰撞或伤害，残骸只留挂点。

[下一批交接](../../../atlas-modeling.md#新会话入口)从 114 T1 轻型驱逐舰开始。
