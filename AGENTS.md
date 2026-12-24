# RTS_Demo

Unity 6.7 LTS (`6000.7.0f1`, Universal 3D / URP) RTS demo for a game design portfolio and a software engineering capstone. See [ROADMAP.md](ROADMAP.md) for the proposed title and delivery plan.

## Communication & documentation language

Always speak and write in natural, plain, idiomatic Chinese when communicating with the user and authoring docs, handoffs, or issue descriptions. Follow [docs/agents/communication-style.md](docs/agents/communication-style.md):

- Name units, buildings, stages, and batches explicitly in prose (e.g. `T1 轻型坦克（111）`, `阶段 07（扩展地图）`); never use bare numeric Unit IDs or bare stage/batch numbers as nouns.
- Avoid coined two-character telegraphic abbreviations (`选品`, `升厂`, `失厂`, `批跑`, `自战`, `首差`, `四图`, `五车`, etc.), stacked jargon compounds, or rigid literal calques (`教条事件`, `缺哪种战术生态位`); choose natural Chinese phrasing that fits the sentence context.
- Keep historical `Q`-numbers, formula symbols (`BP`, `ΔC`), and test-case codes out of conversational prose and top-level summaries. Historical verification archives (`docs/replays/`, `docs/c0/`, `docs/ai/03a/`) are frozen evidence records — do not load them during ordinary startup or mimic their compressed log style.

准备交接提示词、代用户新开会话或接手续作时，按[跨会话交接](docs/agents/communication-style.md#跨会话交接)传递任务和核对授权。

## First release

When planning, resuming, or reporting first-release work, read [ROADMAP.md](ROADMAP.md) for the current stage, next step, and acceptance criteria. Update it in clear, natural Chinese whenever the handoff, scope, or stage status changes.

## Agent skills

### Issue tracker

Issues and specs are tracked in GitHub Issues (`QzKING2023/RTS_Demo`) via the `gh` CLI. See `docs/agents/issue-tracker.md`.

### Triage labels

Uses the five default canonical triage labels (`needs-triage`, `needs-info`, `ready-for-agent`, `ready-for-human`, `wontfix`). See `docs/agents/triage-labels.md`.

### Domain docs

Single-context layout (`GLOSSARY.md` at the repo root and ADRs in `docs/adr/`). Follow `docs/agents/domain.md` for domain alignment while keeping user-facing prose natural per `docs/agents/communication-style.md`.

### Gameplay design

For gameplay design, balancing, implementation, and handoffs, follow [design collaboration](docs/agents/gameplay-design.md). The user owns creative direction and acceptance; develop the details independently and present a clear, readable proposal for review.

### 所有规格的硬性时限

- **接到实施任务即计时，最迟 3 小时停止实现，含验证和交接最迟 4 小时停止一切工作。** 对所有系统、阵营、工具、美术、单独修复和验收工作生效。先按[工时与验证规则](docs/agents/spec-budget.md)登记父规格和原始接单时间，恢复工作先查同一份记录。子票、并行任务、工作树、会话和重试共用截止时间。等候、构建、审查、修复、写材料都计时。不得改名、另起计时或留后台任务续做。
- **开工前先看能否按时交付。** 只承诺一个能独立验收的结果。预计做不完就先缩小实施范围，保留原验收缺口并说明。实现到 2 小时 30 分钟停止扩展，3 小时前定稿。定稿后只验证和交接。到点未定稿、没有足够时间完成下一项或收到停止要求，立即停下并交接，禁止再修一轮或等一局打完。
- **普通规格默认不启动 Unity。** 先看既有证据和最小反例。必要时只做一次直接相关的短测，首次失败且在定稿前修正后才能再试一次，每次最多 5 分钟。不得自动运行整套测试、跨图回归、旧版重演、长局、多种子、双入口、Windows 构建或实机、性能测试、截图录像或大规模归档。专项仅限设计者本次明确指定的内容，验证累计最多 50 分钟，预留 10 分钟交接。AI 排查见[对局说明](docs/agents/ai-verification.md)。
- **所有耗时验证都从 [spec_budget.py](scripts/spec_budget.py) 启动。** 禁止直接调用 Unity、独立包、其他脚本、旧工作树或外部工具绕过。审查只读差异，修复后只复验受影响项。证据足够立即结束。失败、未决、未测各自列明，不得算通过。旧规格、历史复现命令、技能默认流程及下文验收要求均不得扩大本次执行范围或延长时限。
- **阶段 2 专项生效范围。** 阶段 2（渲染底座重构与画面升级）的多规格预授权接力、子工作树生命周期与列明专项边界见 [阶段 2 启动交接与正式实施准备规格](docs/phase2-execution.md) 与 [阶段 2 实施授权清单与边界](docs/phase2-authorizations.md)，仅在设计者向独立父工作树 `phase2` 发送总启动提示词后对该父工作树及本阶段子工作树生效，单规格工时硬上限与项目其他阶段规则保持不变。

### Engineering workflow
- Use `/grill-with-docs` → `/to-spec` → `/to-tickets` for substantial multi-session engineering work.
- Prefer one `/implement-spec` invocation per approved spec. Reserve standalone `/implement` for isolated tasks, targeted fixes, and exceptional follow-up work.
- Design independently verifiable vertical slices and record blocking dependencies with native GitHub issue links. Establish shared contracts before dependent parallel work.
- Give concurrent implementers independent Git worktrees.
- Before planning, launching, or resuming performance tests, follow the [benchmark budget check](docs/benchmark.md#benchmark-budget-check).
- 在同一时限内，按项目规范和本次规格审查集成分支。
- Do not push code or merge into `main` without authorization.

### Visual & UI direction

For all 3D modeling and asset refinement, read the [Blender workflow](docs/agents/blender.md) and follow [Plan B for early model review](docs/agents/blender.md#快速送审) across all factions. Share the first usable preview in chat as soon as the designer can judge shape and scale. Continue targeted checks without delaying feedback, and package the full review bundle after the designer approves the models.

For Atlas, resume from [the modeling handoff](docs/atlas-modeling.md#新会话入口) and follow the [Atlas modeling workflow](docs/agents/atlas-blender.md). For the [Batch 3 naval vessels trial](docs/agents/atlas-blender.md#第-3-批试行), start from T1 Light Destroyer (`114`): use Arachne CLI for initial shaping, materials, and review revisions, then transfer the approved version to `bpy` for detail finishing and evaluate the result in Unity URP ([record each round](docs/replays/atlas/batch3/README.md#工作流实测)). Other batches use persistent Blender MCP for early reviews and local revisions, followed by `bpy` finishing on the approved `.blend` snapshot. Preserve each reviewed snapshot, record the designer's confirmation by unit name, Unit ID, and version, advance confirmed units independently, and track final modeling acceptance separately. Keep authoring sources outside Unity's `Assets` folder and ship Unity-ready exports per ADR-0013.

Single-source palette tokens, stylized 3D presentation over 2.5D terrain, three-faction silhouette grammar, `Strategic Zoom` icon matrix, and UI Toolkit spectator HUD / `Painter2D` analytics specs live in `docs/art-bible.md`, `docs/adr/0004-uitoolkit-spectator-hud-and-silhouette-faction-identity.md`, and `docs/adr/0008-stylized-3d-battlefield-and-strategic-zoom.md`.
