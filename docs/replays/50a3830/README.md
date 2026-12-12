# B0-01 旧版重放

[Spec A #17](https://github.com/QzKING2023/RTS_Demo/issues/17) 和 [集成验收 #27](https://github.com/QzKING2023/RTS_Demo/issues/27) 的[原始存档](../../performance-evidence.md)保持原样。历史 `Builds/spec17/tests/8ca01bc-EditMode.xml` 只保留了 1×、2×、4× 与批跑逐 Tick 一致的结论、时长和胜方。这里的 CSV 是为 [#29](https://github.com/QzKING2023/RTS_Demo/issues/29) **新采集**的功能轨迹。

## 版本与结果

Unity 6000.7.0f1，Windows EditMode。模拟提交 `50a3830cdc57b3a062ed8743794e882af2ee69ff`，仅叠加 [EditMode 记录工具](../../../Assets/RtsDemo/Tests/EditMode/SpaceReplay.cs)。`git diff --stat 8ca01bc..50a3830` 仅含脚本、脚本测试和文档。两个入口都通过 UnitRosterFactory.CreateDefaultCatalog 烘焙默认目录，生成器 Git 对象 `e626e7106e0cf0b620f44bcdabfade495e154fa5`，对应 49 个定义的 DefaultUnitCatalog.asset 对象 `ff056db22ee2cdf838a3567a866c78bb4153bf64`。格宽 4，海底、浅滩、水面、平原、高地依次为 0、2、3、4、6。每秒 30 Tick。

- [Twin Straits](twin-straits.csv.gz) 在 Tick **17,016** 淘汰席位 4，**队伍 0 胜**。与历史摘要一致。新录的 270,159 行中有 225,420 条位置记录、7,775 条 AI 事件。再次运行后逐行一致。
- [受控移动](controlled.csv) 的陆地和空中单位在 Tick 20 的 Elevation 约为 5，在 Tick 26 首次越过 x = 20，达到标高 6。潜航单位至 Tick 90 仍在 (10,18)，Elevation 为 1.5，旧规则下浅滩截断整条水道。
- 相同输入重放及只将 VisualScale 从 1 改成 2 均无差异。额外在 Tick 3 下达改向命令，首差为 `Tick 3 Movement`，SimId 1 的 x 从 11.1999989 变成 10.4。
- 严格核对通过 27/27，包含 SpaceReplayTests、CombatDomainMovementTests 及 SimulationOptimizationParityTests 的受控命令与显示参数两例。未启动性能采样。

## 有序输入

**默认对局**调用 `MatchLaunchConfig.CreateDefault(1, MapPreset.TwinStraits, 42)`。地图生成器 Git 对象 `84118c74b037fc3aa2370f8bc08093cac24ffbbf`，34 × 26 格，旋转对称。席位 0、4 分属队伍 0、1，均为 Atlas，各一台 101，锚点 (3,12)、(30,13)，物质 210，能量 720。地图与 AI 种子均为 42，按席位 0、4 启用 AI，无外部指令。通过 SpectatorEntryFixture 先采集 Tick 0，再每步依次推进拓扑、AI、经济、交战和结果，采集已提交状态直到斩首。

**受控对局**使用 CombatTestWorld，16 × 8，无随机输入、AI 或经济步。z < 4 的陆地在 x = 4 格沿 +X 从平原爬至高地，z ≥ 4 的深海被 x = 5 格浅滩截断。席位 0（队伍 0，Atlas，锚点 (2,3)）按 101、104、105 各一台编入，SimId 分别为 1、2、3。席位 4（队伍 1，Lattice，锚点 (12,3)）固定 201 一台。关闭攻击，前三台移速统一为 12。Tick 1 前依次将 1、2、3 的目标格设为 (7,3)、(7,4)、(7,3)。只在差异判例的 Tick 3 前将 1 改派至 (1,3)。共推进 90 步。

## 复现与对比

从仓库根目录运行。复现旧版时用 `git log --diff-filter=A --format=%H -- docs/replays/50a3830/controlled.csv` 找到首次提交，在对应独立工作树执行。脚本将新轨迹写入 Logs，保留存档。

```powershell
$editor = 'D:/Unity/Engine/6000.7.0f1/Editor/Unity.exe'
New-Item -ItemType Directory -Force Logs | Out-Null
$prior = $env:RTS_VERIFY_50A3830
$env:RTS_VERIFY_50A3830 = '1'  # 跨版本观察时改为 '0'，保留差异报告
try {
    $p = Start-Process -WindowStyle Hidden -Wait -PassThru $editor -ArgumentList "-projectPath `"$pwd`" -batchmode -nographics -runTests -testPlatform EditMode -testFilter SpaceReplayTests -testResults `"$pwd/Logs/b0.xml`" -logFile `"$pwd/Logs/b0.log`""
    if ($p.ExitCode) { throw "Unity exited $($p.ExitCode)" }
    Select-String -Path Logs/b0.xml -Pattern 'Tick |Identical'
} finally {
    $env:RTS_VERIFY_50A3830 = $prior
}
```

UTF-8 无表头，每行由 Tick、类别及下列字段组成。用文本编辑器读取受控记录。整局先用 gzip 解压，或用 Python 的 `gzip.open(path, 'rt')` 流式读取。按 SimId 排序，仅使用明确命名的模拟字段。

| 类别 | 后续各列 |
| --- | --- |
| Spawn | SimId、席位、Unit ID、作战域 |
| Movement | SimId、世界 x、世界 z、UnitPose.Elevation |
| Passage | SimId、中心是否越过 x = 20（含边界，仅受控） |
| Health | SimId、当前生命值，转残骸记 0 |
| Doctrine | 序号、事件 Tick、席位、种类、执行者 SimId、订单 ID、Unit ID、目标格 x/z、位置 x/z |
| Economy | 席位、物质库存、能量库存、当步物质消耗、当步能量消耗 |
| Seat | 席位、队伍、存活核心数（初始及淘汰时） |
| Winner | 获胜队伍 |

整局位置和生命值只记初值及变化，受控位置逐 Tick 记录。旧版 Elevation 是 UnitPose 的高度参照，空中为地面和水面较高者，潜航为海床与水面中点。空中模拟中心另受高地和半径影响。Passage 仅描述指定断面上的实际结果。

B0-02、03、13 可在 [SpaceReplayTests](../../../Assets/RtsDemo/Tests/EditMode/SpaceReplayTests.cs) 查看 FirstDifference 的两行原值。若初始高度已不同，以下 Python 示例可单独定位首个不同的 AI 事件、经济或斩首记录。

```python
import gzip, itertools
def events(path):
    with gzip.open(path, "rt") as rows:
        for row in rows:
            if row.split(",", 2)[1] in {"Doctrine", "Economy", "Seat", "Winner"}:
                yield row.strip()
old = events("docs/replays/50a3830/twin-straits.csv.gz")
new = events("Logs/twin-straits.csv.gz")
print(next(((a, b) for a, b in itertools.zip_longest(old, new) if a != b), "identical"))
```

首差是排查起点。变更一项输入或配置后，结合前后位置、命令和地形解释原因。按 [ADR-0005](../../adr/0005-simulation-determinism-and-rule-equivalence.md) 在相同条件下另验经济、消耗和斩首。此记录只覆盖选定字段，不能复原私有缓存、每次交互或渲染状态。同版完整核对沿用[逐 Tick 验证](../../determinism.md)。
