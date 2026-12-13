# 01 · Windows 战略缩放基线（#81）

固定提交 `5e4c150350e10976112affe107c9bd3c5ffef51b`，Unity 6000.7.0f1，Windows x64，Spectator 场景，WindowsStandaloneBuilder 普通构建。只临时加入录制脚本，保留原镜头、HUD 与渲染配置。录制包不作为交付包。

## 复录

本机目录 `D:\Unity\Project\RTS_Demo\.builds\spec80`，以下记为 `$d`。录像与临时脚本均留在本机，Git 不分发。复跑使用新的目录名和独立工作树，避免覆盖旧记录。

```powershell
$d = 'D:\Unity\Project\RTS_Demo\.builds\spec80'
$dir = (New-Item -ItemType Directory "$d\repeat01" -ErrorAction Stop).FullName
Copy-Item "$d\Spec80Capture.cs" Assets/RtsDemo/Presentation
$p = & "$d\build.ps1" $dir
$p.WaitForExit()
if ($p.ExitCode) { throw "Check $dir\build.log" }
foreach ($height in 1600,1440) {
    & "$d\record.ps1" $dir $height
    & "$d\verify.ps1" "$dir\$height-take2"
}
```

每个录制目录保留 `player.log`、`trace.csv`、从底向上的 `raw.rgb`（RGB24）与翻正的 `review.mkv`（无损 H.264 RGB）。用帧号对应 CSV，指针像素原点在左下，系统光标不烘入视频。录制后移除工作树临时脚本及其 .meta，再构建干净的独立包。

## 手势时间表

Twin Straits 普通 4v4，种子 42，全知视角（-1）。双方席位分别为 0–3、4–7，各按 Atlas、Lattice、Amalgam、Atlas 排列。Tick 12 暂停，逐帧读取，视频按 30 Hz 回放，每段 390 帧共 13 秒。以下从 0 编号，范围包含两端。滚轮用 Input System 的 MouseState 事件，仅在列出的偶数帧输入，每次 ±1 格。各段起始使用 SetView 准备机位。

| 帧 | 操作 |
| --- | --- |
| 0–91 | 从席位 0 指挥核心近景开始，指针居中，12–78 拉远 34 格，停滚。 |
| 92–103 | 指针 10 帧线性移至全图海峡水面 (78, 3, 62) 的投影，后续滚动保持该屏幕位置。 |
| 104–199 | 104–132 拉近 15 格，134–140 反向拉远 4 格，142–188 再拉近 24 格，停滚。 |
| 200–309 | 全图重置，206、210 帧按下左键双击核心，次帧释放。215 移回海峡屏幕坐标，220–286 拉远 34 格，294–304 拉近 6 格。 |
| 310–389 | 地图角落 XZ (0.1, 0.1) 近景，指针居中，316–382 拉远 34 格并停滚。 |

录制只供交互和画面评审。手势按帧复现，真实帧间隔见 CSV 的 dt（秒），并非恒定 1/30 秒，不能代表真实硬件滚轮手感或渲染性能。历史编辑器截图与本次机位和时刻不同，不能用于像素对照。

## 基线结果与录像索引

构建位于 `before/Player/RTS_Demo.exe`，Unity Build GUID 为 `1aea1973492746e5859d11957b031d55`。两段经 ffprobe 核对均为原尺寸 390 帧，抽查解码画面与输入轨迹一致。首次试录 `1600-take1` 隐藏窗口无法读取帧缓冲，作废。复录时保持玩家窗口可见。

| 原生输出 | 相对 $d 的录像位置 | 全图水面指针 px | 第 189 帧同一点投影 px |
| --- | --- | --- | --- |
| 2560×1600 | `before/1600-take2/review.mkv` | (779.70, 490.83) | (4342.27, 1226.75) |
| 2560×1440 | `before/1440-take2/review.mkv` | (831.61, 442.91) | (4108.49, 1114.17) |

两次均从 XZ (14, 14) 出发。第 78 帧到全图，132、134 帧缩放值从 0.525 立即反向至 0.500。拉近后仍回到 (14, 14)，水面目标移出右边界，近景可见远端天际线。跟随段双击后有选中框，全图后再拉近仍跟随原核心。边角段近景有明显地图外留白，末帧均回到全图中心 XZ (144, 104)。本次未做人手滚轮手感与运动闪烁验收。
