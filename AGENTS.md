# RTS_Demo

Unity 6.7 LTS (`6000.7.0f1`, Universal 3D / URP) RTS demo for a game design portfolio and a software engineering capstone. See [ROADMAP.md](ROADMAP.md) for the proposed title and delivery plan.

## Communication & documentation language

Always speak and write in natural, plain, idiomatic Chinese when communicating with the user and authoring docs, handoffs, or issue descriptions. Follow [docs/agents/communication-style.md](docs/agents/communication-style.md):

- Name units, buildings, stages, and batches explicitly in prose (e.g. `T1 轻型坦克（111）`, `阶段 07（扩展地图）`); never use bare numeric Unit IDs or bare stage/batch numbers as nouns.
- Avoid coined two-character telegraphic abbreviations (`选品`, `升厂`, `失厂`, `批跑`, `自战`, `首差`, `四图`, `五车`, etc.), stacked jargon compounds, or rigid literal calques (`教条事件`, `缺哪种战术生态位`); choose natural Chinese phrasing that fits the sentence context.
- Keep historical `Q`-numbers, formula symbols (`BP`, `ΔC`), and test-case codes out of conversational prose and top-level summaries. Historical verification archives (`docs/replays/`, `docs/c0/`, `docs/ai/03a/`) are frozen evidence records — do not load them during ordinary startup or mimic their compressed log style.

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

### Engineering workflow

- **AI 规格试行约定**。开始、拆分、实现和交接 AI 规格时，按[规格工时与对局排查](docs/agents/ai-verification.md)记录耗时与范围。先对照验收版本，再修改行为。同一问题连续三次修复无效时重新定位。先做快速验证和关键对局回归，最终保留完整验收。时间检查点用于调整工作顺序，不自动停工。
- Use `/grill-with-docs` → `/to-spec` → `/to-tickets` for substantial multi-session engineering work.
- Prefer one `/implement-spec` invocation per approved spec. Reserve standalone `/implement` for isolated tasks, targeted fixes, and exceptional follow-up work.
- Design independently verifiable vertical slices and record blocking dependencies with native GitHub issue links. Establish shared contracts before dependent parallel work.
- Give concurrent implementers independent Git worktrees.
- Before planning, launching, or resuming performance tests, follow the [benchmark budget check](docs/benchmark.md#benchmark-budget-check).
- Review the integration branch against both project standards and the spec. Repeat affected verification after review fixes.
- Do not push code or merge into `main` without authorization.

### Visual & UI direction

For all 3D modeling and asset refinement, read the [Blender workflow](docs/agents/blender.md) and follow [Plan B for early model review](docs/agents/blender.md#快速送审) across all factions. Share the first usable preview in chat as soon as the designer can judge shape and scale. Continue targeted checks without delaying feedback, and package the full review bundle after the designer approves the models.

For Atlas, resume from [the modeling handoff](docs/atlas-modeling.md#新会话入口) and follow the [Atlas modeling workflow](docs/agents/atlas-blender.md). For the [Batch 3 naval vessels trial](docs/agents/atlas-blender.md#第-3-批试行), start from T1 Light Destroyer (`114`): use Arachne CLI for initial shaping, materials, and review revisions, then transfer the approved version to `bpy` for detail finishing and evaluate the result in Unity URP ([record each round](docs/replays/atlas/batch3/README.md#工作流实测)). Other batches use persistent Blender MCP for early reviews and local revisions, followed by `bpy` finishing on the approved `.blend` snapshot. Preserve each reviewed snapshot, record the designer's confirmation by unit name, Unit ID, and version, advance confirmed units independently, and track final modeling acceptance separately. Keep authoring sources outside Unity's `Assets` folder and ship Unity-ready exports per ADR-0013.

Single-source palette tokens, stylized 3D presentation over 2.5D terrain, three-faction silhouette grammar, `Strategic Zoom` icon matrix, and UI Toolkit spectator HUD / `Painter2D` analytics specs live in `docs/art-bible.md`, `docs/adr/0004-uitoolkit-spectator-hud-and-silhouette-faction-identity.md`, and `docs/adr/0008-stylized-3d-battlefield-and-strategic-zoom.md`.
