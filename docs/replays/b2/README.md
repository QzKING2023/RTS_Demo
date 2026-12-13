# B2 连续战略缩放与四域跟随

[#53](https://github.com/QzKING2023/RTS_Demo/issues/53) · [整局验收 #60](https://github.com/QzKING2023/RTS_Demo/issues/60) · Windows · Unity 6000.7.0f1 · URP

在 [Spectator 场景](../../../Assets/Scenes/Spectator.unity) 进入全图，单击可识别对象选中它，再在 0.4 秒内点一次开始跟随。飞机默认 CHASE，其余目标默认 FREE。左拖环绕，F 切换模式，滚轮拉远到全图再拉回。Esc 或平移可放开镜头。若中途失去识别，即使重新看到它也需要再次双击。

本机可离线打开集成工作区的 `Logs/B2/index.html`，逐帧查看或拖动进度条。下文路径相对 `Logs/B2/`。相机画面与 HUD 独立采集，CSV 屏幕坐标原点在左下。采集和复验都按固定步推进，仅验证功能与模拟一致性。未做正式独立包、帧率、实际倍率或性能矩阵验收。[B1 六段真人辨识](../comparison/README.md)仍待评。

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
