# B2 连续战略缩放与四域跟随

[#53](https://github.com/QzKING2023/RTS_Demo/issues/53) · [整局验收 #60](https://github.com/QzKING2023/RTS_Demo/issues/60) · Windows · Unity 6000.7.0f1 · URP

在 [Spectator 场景](../../../Assets/Scenes/Spectator.unity) 进入全图，单击可识别对象选中它，再在 0.4 秒内点一次开始跟随。飞机默认 CHASE，其余目标默认 FREE。左拖环绕，F 切换模式，滚轮拉远到全图再拉回。Esc 或平移可放开镜头。若中途失去识别，即使重新看到它也需要再次双击。

本机可离线打开集成工作区的 `Logs/B2/index.html`，逐帧查看或拖动进度条。下文路径相对 `Logs/B2/`。相机画面与 HUD 独立采集，CSV 屏幕坐标原点在左下。采集和复验都按固定步推进，仅验证功能与模拟一致性。未做正式独立包、帧率、实际倍率或性能矩阵验收。[B1 六段真人辨识](../comparison/README.md)仍待评。

**审查后结果**　[最终复验](#复验版本)使用本地集成版本 `3ba5483` 的代码和资源。EditMode 658 项、PlayMode 77 项通过。下文各子票目录保留开发与首轮验收记录，离线查看器加载复验后的画面。

## 受控实拍

沿用 [FixedEngagement 受控开场](follow.md#受控开场)与 [Twin Straits 地形](zoom.md)。除注明的 1v1 地形外均为 4v4、种子 42。静态开局固定对象、位置和移动目标。受控测试可以改变部署与传感器输入。自然对局另列。

| 入口 | 证据与核对方法 |
| --- | --- |
| [#54 连续缩放](zoom.md) | `54/verifiedPlay-captures/`。全知暂停，1600×900 和 1280×800 各有岸线、坡道、边界三条路径，每条往返 69 帧。另看 `handoff-00…20`，111 模型和 214 回退外观在 0.44 反向，符号与机身透明度之和为 1，符号中心与投影锚点相差不足 0.25 像素。全图边缘核对雷达方向标。 |
| [#55 点选与环绕](selection.md) | `55/`。全图、过渡、战术和近景点选 111 与建筑 201。比较 `orbit`、`orbit-hidden` 与 `orbit-identified`，Alpha 看不到的建筑移到眼点时画面不变，全知可见后相机抬升。 |
| [#56 动作与挂点](../../unit-appearances.md) | `56/`。全知，1280×720，111、214、311 各与回退外观对战。Tick 1、2、14–17 对照同一 Tick 的 half 和 end。核对机身、转向、坡面阴影、首发挂点和后续独立弹道，19 步摘要分别与只推进固定步的同版开场对照。 |
| [#57 陆地](follow.md) | `60/linebacker`。Alpha 跟随 111，左拖后拉到全图。两辆同型车在第 36 帧已交错，54 回到原车。看 `57/Radar`、`57/Sonar` 的失联过程以及 `57/follow-brackets.png` 的跟随提示。 |
| [#58 低空与高空](chase.md) | `58/flight-105`、`flight-121`。Alpha 跟飞 Picket 和 Osprey，各 201 帧，先过陆地与舰船 114，返航时拉远再拉近。`ramp` 取样检查地形净空，`air-radar` 第 13 帧失去识别。 |
| [#59 海面、浅潜与深潜](water.md) | `59/water-103`、`water-104`、`water-120`。Alpha 跟随 Broadside、Sounder、Undertow，各 63 帧。环绕穿过水面，眼点保持在海床上方。再对照 `sensor-map-*` 和 `sensor-dive-*` 的切队、失联与重新识别。 |

六条跟随主路径共 646 帧，640×480。逐行核对 `renderFrame`，各段连续且 `selected` 和 `followed` 始终是本局 SimId 2。筛选 `zoom = 1` 的 136 帧，将 `screenX`、`screenY` 分别与 320、240 比较，单轴最大偏差为 0.0027 像素。过渡时焦点移向地图中心，全图不要求居中目标。密集队形中其他实例仍可相互遮挡。

**观察权限**　暂停切换全知、Alpha 和 Bravo 后即时复核。两次绘制之间的 Tick 16 短暂失联、全图丢失光学识别或销毁都解除选择与跟随，重新识别不自动恢复。对照仅改变隐藏位置的两条雷达、声呐路径，以及仅改变隐藏深度的两条声呐路径。相机矩阵一致，匿名回波不可点选。深浅两组各 26 帧的菱形矩阵一致，PNG 的 SHA-256 逐对相同。另在 Alpha 跟随建筑时，将无权查看的 Bravo 事件 3 分别放在格 (4,7) 与 (48,7)，两次均拒绝定位，无高亮，相机、选择与跟随不变。获准事件 2 可接管镜头。

## 自然 4v4

[MixedSpectatorPlayModeTests](../../../Assets/RtsDemo/Tests/PlayMode/MixedSpectatorPlayModeTests.cs) 从 HUD 的比赛配置框启动默认 Twin Straits，种子 42，72×52 格，格宽 4。沿用 [#52 的席位配置](../mixed-spectator/README.md#输入与操作)。Alpha 0–3、Bravo 4–7 均依次为 Atlas、Lattice、Amalgam、Atlas，八席启用 AI。只用固定步工具建立相机、战场和推进时钟，未注入场景部署、单位指令或侦测结果。

使用 Input System 虚拟键鼠发送按键、移动、按下和释放事件。按钮通过 UI Toolkit 的 NavigationSubmitEvent 操作，事件定位调用 HUD 的 `TryFocusDoctrineEvent`。输入视口为 640×480，`60/4v4-*.png` 离屏截图为 1600×900，返回跟随的 `630-return` 为 1280×800。未使用物理键鼠手工操作。

| 提交后 | 操作 |
| --- | --- |
| 0 | HUD 选择 1×、全图，全知，H 和 G 均关。通常每 30 步绘制一次，操作另留画面帧。 |
| 600 | HUD 暂停，Tab 打开抽屉，切到事件页并定位 Bravo 的首条带位置事件。切 Alpha 核对拒绝，再回全知并按 Tab 收起。近景取 SimId 最小的 Alpha 111。Alpha 下按 H，随后 G、O、2 切到 Bravo 战术。再按 H，回到全知，按 G 恢复默认颜色。 |
| 600，仍暂停 | 切 Alpha，在 (320,240) 点选 SimId 68，再点同一对象跟随。左拖 (+45,−18)，F 切追踪，滚轮依次 −3、+3、−3，按 3 到全图，HUD 选 2×。 |
| 630 | 按 1 返回，核对焦点等于被跟随模型的位置。Esc 解除跟随，按 3 回全图。 |
| 1,200 | HUD 选 4×，切全知。 |
| 4,200、4,230 | 从全图定位到仍有在途弹体、与当前目标距离最短的交战双方中点，核对战术画幅。此次 ShotId 1575，双方中心高度分别为 5.50 和 9.00。随后回到 Alpha 全图直至终局。 |
| 终局 | 核对胜利标题、自动展开的 Ledger、Charts 所有席位和时间点、完整事件序列，重新定位前述 Bravo 事件。HUD 选择 REMATCH，检查 Tick 0 无跨局选择、跟随或事件高亮。 |
| 第二条路径 | 同配置重开，全知、1×、H+G，近景 XZ (144,50)，第 300 步切战术 XZ (144,104)，每 15 步向右平移 1 并绘制。 |

每场主路径均另起同版 `BatchMatchRunner`。逐步比较 [TickDigest](../../../Assets/RtsDemo/Tests/Support/TickDigest.cs)，第二条路径对照已与批跑相符的开场。首差会在 XML 给出 Tick、类别和两侧摘要。按日志中最近一次 `Twin Straits 42 4v4 Tick` 与上表定位输入，使用相同提交和配置复跑。首轮脚本遗漏了开场 1×，暂停夹具令 Tick 0 的时钟保持为 0。补上 HUD 速度提交后重跑开场，见 `runs/7330df2/60-trace*`，未改动对局逻辑。

## 集成验证

EditMode 运行 `runs/7330df2/full-EditMode`，654 项通过，0 项失败。四项因工作树没有历史截图与报告而跳过。用已有的 `Builds/bench/{1440,1600}/closeup.png`、`report.json` 作为只读测试数据，`fixtures-EditMode` 单独补验四项通过，合计 **658 项**。未启动性能测试。仅排除依赖独立 Windows Player 的 `InvalidPlayerInvocationExitsWithTwo`。默认 1v1 的 1×、2×、4× 合成帧对照各有 12,066 步与批跑一致，均为 Alpha 获胜。

`7330df2` 已含 #54–59。`2cb8433` 只修改 PlayMode 验收，完整运行 `runs/2cb8433/60-PlayMode` 共 73 项，全部通过，无跳过。自然对局与批跑逐一匹配 **Tick 1–8,964**，Bravo 获胜。第二条镜头路径匹配 **Tick 1–630**。终局恢复 72,470 条教条事件，逐条核对顺序和内容。图表有 300 个时间点，含起点、每个整秒和终局，八席均可查。事件 3 可以重新定位，重开后选择、跟随与高亮均为空。

| 席位 | 阵营 | 剩余核心 | 淘汰 Tick | 损失 / 击毁 | 造成伤害 | 累计物质收入 |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| 0 | Atlas | 0 | 6,377 | 579 / 48 | 22,890.00 | 69,171.20 |
| 1 | Lattice | 0 | 6,622 | 559 / 350 | 131,088.33 | 70,761.60 |
| 2 | Amalgam | 0 | 7,993 | 772 / 159 | 118,322.91 | 140,875.01 |
| 3 | Atlas | 0 | 8,964 | 631 / 264 | 169,514.55 | 96,488.01 |
| 4 | Atlas | 1 | — | 292 / 135 | 183,934.00 | 98,467.01 |
| 5 | Lattice | 0 | 6,577 | 571 / 394 | 133,015.00 | 71,523.20 |
| 6 | Amalgam | 5 | — | 267 / 216 | 169,842.90 | 159,970.31 |
| 7 | Atlas | 1 | — | 140 / 161 | 50,072.62 | 97,371.31 |

与批跑按原值逐席比较，表内伤害和收入保留两位小数。逐步统计有 SimId、生命值为正的单位和建筑，共 38 种。按[单位目录](../../unit-space-v1.csv)分类，陆地为 101、102、106–113、115、118、122、201、202、206–217、301、302、307、311、312。低空为 105、309，高空为 121、205、305，海面为 203。未出现潜航单位。自然对局只对 111 做了跟随操作，其他域的跟随证据均来自受控实拍。

[陆地跟随](follow.md)首次按可见位置复核符号时，`runs/2cb8433/60-land-red-PlayMode` 在第 7 帧测得 71.06 像素误差。离屏截帧前，队列中的滚轮事件已推进相机，ECS 仍是上一帧符号。`3d53f93` 只调整采集测试，改在渲染前应用同样的缩放增量，另在 Tick 54 暂停时通过 Input System 各发 12 帧滚轮 −3、+3。复跑 `runs/3d53f93/60-land-PlayMode` 通过，所有显示符号的帧偏差均小于 0.25 像素。新 55 帧见 `60/linebacker`，取代 `57/` 下的旧序列。

## 集成审查与复验

审查范围为 `git diff 5d635cf...221b6b8`，两路审查独立开展。修复合入 `c3c5d55`。以下编号分别对应两路原始发现，文件路径相对 `Assets/RtsDemo/`。

### Standards

1. **遮挡检查没有使用最终机位。** `StrategicZoomController.Frame` 原先检查混合前的距离与俯角，在 0.46 停止避让，可能在过渡中穿地或突然改变方向。按美术手册 §4.1、§4.5 与 ADR-0010，`9db3021` 改为核对混合后的眼点与视线，进入纯符号区后逐步减弱修正。
2. **母体呼吸影响构图。** `UnitVisualSystem` 的装饰缩放曾参与取景。按美术手册 §4.1，`75b4295` 将稳定半径与呼吸分开。母体的实际体量变化仍会改变所需距离。
3. **透视机位测量误用了正交尺寸。** `Spectator/BenchmarkLayoutAudit.Framing` 按 ADR-0010 改为实测焦平面投影跨度，见 `1f9a261`。这里只验证构图计算。另修复从近景滚动 34 次后仍停在 0.15000039 的舍入问题。
4. **已知范围限制。** ADR-0008 与美术手册 §4.1 的逐对象细节分级和垂直重叠符号分离尚未完整落地。依 #53 沿用统一混合权重，按实际投影计算标记位置和尺度。本次检查同一实例只有一个可选身份。多个不同实例投影重合时仍可能互相遮挡。
5. 四条维护建议均已处理。将 `UnitAppearanceSystem` 中重复的识别条件收拢到 `Observation`，把三个相同的滚轮往返操作移入 `SpectatorInput`，在 `FixedEngagement.LaunchRoute` 成组传入对象与起终点，去掉仅测试订阅的 `DoubleClicked`，改为检查实际跟随结果。

### Spec

1. **放开后再次左拖会回到旧目标。** 原来 `StopFollowing` 保留选中实例，`Orbit` 会重新读取其当前位置。`57b0f7a` 分离退出后的固定焦点，`dbb2889` 另修正从原目标切换到曾失联的新实例时的识别记录。复验 Esc、平移、事件定位后再次环绕。
2. **暂停切队会推进动作并丢失获准效果。** `SpectatorMotion` 和 `UnitAppearanceSystem` 原来在切队时无条件重置历史。`8c19153` 对历史样本逐步求可见队伍的交集，保留持续获准的插值、动作和在途效果。未获准的历史不得带入新视角。
3. **宽屏输入和事件行点击缺少实测。** `dbb2889` 与 `a9ba560` 以配对的 1600×900 和 1600×1000 相机与面板纹理，核对实际尺寸、双击、界面拦截、滚轮、数字键、HUD 机位按钮和事件行点击。成功定位后左拖不会恢复旧跟随。详见[评审回归](follow.md#评审回归)。
4. **局部空地点击意外退出。** `57b0f7a` 限定空地跳转只在全图生效。近景、战术和中间距离点空地保留当前选择与跟随。

### 复验版本

- `dbb2889` 的 `runs/dbb2889/review-EditMode.xml` 一次通过 658 项，0 失败、0 跳过。排除项仍为独立包参数测试。四项依赖历史数据的测试只读取已有文件。之后没有再改动运行时代码或 EditMode 测试。
- 同版 `review-PlayMode.xml` 通过 75/76。旧的 Dart 测试要求切到 Bravo 时光束宽度变成 0，实际仍为 3 像素。复查发现 Bravo 在发射时及后续一直光学识别发射方，目标属于 Bravo。`04c7cc3` 对照发射前后的双方资格、同一 ShotId、画面宽度和动作强度，确认已显示的光束继续存在且没有重放动作。另设发射时中断识别的对照，要求切队后不可见，重新识别也不恢复。Dart 与动作测试 15/15 通过。
- `a9ba560` 统一输入、受控路径参数和宽屏断言后，34 项相关 PlayMode 检查通过。`3ba5483` 的文件树与 `04c7cc3` 完全一致。之后提交只更新验收记录。
- 最终运行 `runs/04c7cc3/final-PlayMode.xml` **77/77 通过**，0 跳过。复跑自然 4v4 和独立批跑，8,964 个 Tick 逐一一致。Bravo 获胜，八席统计及 38 种对象与上表一致，复盘恢复 72,470 条事件和 300 个图表采样，事件 3 可定位。第二条路径对照 Tick 1–630 通过。
- 最终画面见 `04c7cc3/` 下的 `54`、`55`、`56`、`57-and-59`、`58`、`60`。离线查看器 `index.html` 使用这批画面，分 25 组，共 1,313 帧。重新核对六条往返路径，反向对应帧的坐标和尺度误差均为 0。六段跟随的 646 帧中有 136 帧位于近景，最大单轴偏差为 0.0027 像素。隐藏建筑对照和 26 对隐藏深度对照逐一比对 PNG 摘要，结果完全相同。

两路审查共记录 4 条规格发现和 8 条规范发现，后者含 4 条维护建议。规格中影响最大的是已放开的目标重新接管镜头，规范中影响最大的是避让检查与实际机位不一致。两项均已复验。完整逐对象 LOD 与密集符号排布保留为范围外限制。

## 复跑

与下面命令等效的本机运行参数、日志和 NUnit XML 分别保存在 `runs/<提交>/<标签>-<模式>.args`、`.log` 和 `.xml`。关闭当前工作树的 Unity 编辑器，从仓库根目录运行 PowerShell。使用图形设备，保留独立的输出目录。去掉采集变量可以省略图片，仍需设置 `RTS_B1_MATCH=1` 才会运行到终局。

```powershell
$editor = 'D:/Unity/Engine/6000.7.0f1/Editor/Unity.exe'
$rev = git rev-parse --short HEAD
$out = "$PWD/Logs/B2/$rev"
New-Item -ItemType Directory -Path $out -Force | Out-Null
$vars = @{
    RTS_B1_MATCH = '1'
    RTS_B1_MATCH_CAPTURE = "$out/60"
    RTS_COAST_CAPTURE = "$out/54"
    RTS_PICK_CAPTURE = "$out/55"
    B2_MOTION_CAPTURE_DIR = "$out/56"
    RTS_FOLLOW_CAPTURE = "$out/57-and-59"
    RTS_FLIGHT_CAPTURE = "$out/58"
}
$prior = @{}
try {
    foreach ($name in $vars.Keys) {
        $prior[$name] = [Environment]::GetEnvironmentVariable($name)
        [Environment]::SetEnvironmentVariable($name, $vars[$name])
    }
    foreach ($mode in 'EditMode','PlayMode') {
        $options = "-batchmode -job-worker-count 3 -projectPath `"$PWD`" -runTests -testPlatform $mode -testResults `"$out/$mode.xml`" -logFile `"$out/$mode.log`""
        if ($mode -eq 'EditMode') { $options += ' -testFilter "!InvalidPlayerInvocationExitsWithTwo"' }
        $p = Start-Process -WindowStyle Hidden -Wait -PassThru -FilePath $editor -ArgumentList $options
        if ($p.ExitCode) { throw "检查 $out/$mode.log" }
        [xml]$report = Get-Content "$out/$mode.xml" -Raw -Encoding UTF8
        $report.'test-run' | Select-Object total,passed,failed,skipped,inconclusive
    }
    Select-String "$out/PlayMode.log" -Pattern '^4v4 |^Twin Straits 42 4v4'
} finally {
    foreach ($name in $prior.Keys) {
        [Environment]::SetEnvironmentVariable($name, $prior[$name])
    }
}
```

若只复跑自然对局，在 PlayMode 参数中追加 `-testFilter MixedSpectatorPlayModeTests`。#57 和 #59 共用 `RTS_FOLLOW_CAPTURE`。历史记录按票分目录，统一采集时可用文件名前缀区分。
