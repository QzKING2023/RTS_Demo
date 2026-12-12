# 三阵营对照与真人盲评

[#51](https://github.com/QzKING2023/RTS_Demo/issues/51) · Unity 6000.7.0f1，URP。**真人盲评待评**。已生成六段真实交战片段。生成片段和自动检查均不计入识别成绩。

## 编辑器预览

打开 **RTS Demo → Unit Art → Preview**，无需进入 Play。Compare 同步显示三者，也可点兵种单独查看。用 Orbit、Pitch 和 Distance 检查侧面、俯视与细节。右上角可选八种席位色、与实战 G 一致的公共识别色或在公共色基础上转为灰度的 Monochrome。Simulation fit 叠加模拟占位圆柱，下面只读显示高度层、半径 R、体高、中心高度 Y 和上下净空。

拖动进度条会暂停。每轮 90 个姿态按每秒 30 个播放，18 开始转向，33 和 51 开火，58 受击，84 开始摧毁。Motion × 临时调整实战模型已有的动作幅度，包括车体起伏、悬浮和薄膜流动，1 为原值。Reload 重新读取资产。预览按固定时间表调用同一套 `UnitAppearance.Pose`，仅供比较美术效果。下方片段使用已提交的比赛事件。

## Spectator

打开 `Assets/Scenes/Spectator.unity` 进入 Play。关闭比赛配置框，在 Game 视图使用下列按键。

- **H** 隐藏 HUD、战术符号、信号、地面标记与经济辅助覆盖。近景和战术仍可看到获准的模型、阴影和交火。全图的符号也会消失。
- **G** 用同一 Palette 色 `TurretHighlight` 替换模型、符号、光束、孢子和其他效果中的席位色。HUD 保有自己的配色。
- 两键可独立按回，重开比赛保留选择。隐藏 HUD 时，空格暂停或继续，`[` 和 `]` 降速或提速并继续播放，O 在全知、Alpha、Bravo 间循环。[机位与平移](../daylight/README.md#机位验证)照常可用。

## 真人盲评记录

主持人先介绍三方。Atlas 是重工业履带单位，Lattice 是悬浮晶体，Amalgam 是流动软体。将六个文件打乱并改名为 A–F，单独保管映射。只向观看者提供匿名视频，不展示下面的开场说明。允许重播，先逐一记录左右判断和依据，全部收齐再对答案。

| 片段 | 左方判断 | 左方动作依据 | 右方判断 | 右方动作依据 | 双方均正确 | 能否说出线索 |
| --- | --- | --- | --- | --- | --- | --- |
| A | | | | | | |
| B | | | | | | |
| C | | | | | | |
| D | | | | | | |
| E | | | | | | |
| F | | | | | | |

另记观看者代号、日期、版本和播放速度。首轮目标为至少 5/6 段双方都正确且有可描述的动作线索。首轮之后再评估目标。

## 固定开场与采集

`FixedEngagement` 使用 Twin Straits 4v4、种子 42、默认海拔、全知、静态开场 16。停用战略 AI，给席位 0 和 4 的代表单位下达互换目标格的指令。左方从格 (34,12)、XZ (138,50) 出发，右方从格 (37,12)、XZ (150,50) 出发。对照为 111–214、111–311、214–311。每组重开相同开场，焦点 XZ (144,50)，分别用 Near 与 Tactical。两键同开，暂停自动步进，逐 Tick 推进真实 Spectator 固定步长组，捕获 Tick 0–31，每帧一个 Tick。画面为 1920×1080，30 fps，文件名按左方 ID、右方 ID、机位排列。

在仓库根目录用 PowerShell 执行。请使用图形设备和带 libx264 的 FFmpeg。环境变量只用于导出证据，未设置时测试照常验证，不写图片。

```powershell
$out = "$PWD/Builds/B1/51"
New-Item -ItemType Directory -Path $out -Force | Out-Null
$env:RTS_DUEL_CAPTURE = $out
$env:RTS_PREVIEW_CAPTURE = $out
$editor = 'D:/Unity/Engine/6000.7.0f1/Editor/Unity.exe'
$tests = @{ EditMode = 'UnitArtPreviewTests'; PlayMode = 'SpectatorHudPlayModeTests.CleanView' }
foreach ($mode in $tests.Keys) {
    $arguments = "-batchmode -projectPath `"$PWD`" -job-worker-count 3 -runTests -testPlatform $mode -testFilter $($tests[$mode]) -testResults `"$out/$mode.xml`" -logFile `"$out/$mode.log`""
    $run = Start-Process -WindowStyle Hidden -Wait -PassThru -FilePath $editor -ArgumentList $arguments
    if ($run.ExitCode -ne 0) { throw "检查 $out/$mode.log" }
}
foreach ($pair in '111-214','111-311','214-311') {
    foreach ($view in 'Near','Tactical') {
        $clip = "$pair-$view"
        ffmpeg -v error -y -framerate 30 -i "$out/$clip-%02d.png" -frames:v 32 -c:v libx264 -preset fast -crf 14 -pix_fmt yuv420p -movflags +faststart "$out/$clip.mp4"
        if ($LASTEXITCODE -ne 0) { throw $clip }
    }
}
```

- EditMode 以实际渲染像素检查三个模型的席位色、公共色和姿态变化。`UnitArtPreview.png` 上排为 A1 待机，下排为公共色开火。
- PlayMode 检查按键、显示状态、相机与时钟、暂停中切队和重开。光学降为雷达时检查隐藏信号、模型、阴影和在途孢子，再恢复显示和识别，核对旧攻击不会重播。采集用例检查两方持续在镜头内且实际开火。
