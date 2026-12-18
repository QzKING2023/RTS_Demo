# RTS_Demo

Unity 6.7 LTS (`6000.7.0f1`, Universal 3D / URP) RTS demo for a game design portfolio and a software engineering capstone. See [ROADMAP.md](ROADMAP.md) for the proposed title and delivery plan.

## First release

When planning, resuming or reporting first-release work, read [ROADMAP.md](ROADMAP.md) for the current stage, next step and evidence. Update it when the handoff, scope or stage status changes.

## Agent skills

### Issue tracker

Issues and specs are tracked in GitHub Issues (`QzKING2023/RTS_Demo`) via the `gh` CLI. See `docs/agents/issue-tracker.md`.

### Triage labels

Uses the five default canonical triage labels (`needs-triage`, `needs-info`, `ready-for-agent`, `ready-for-human`, `wontfix`). See `docs/agents/triage-labels.md`.

### Domain docs

Single-context layout (`GLOSSARY.md` at the repo root and ADRs in `docs/adr/`). See `docs/agents/domain.md`.

### Gameplay design

For gameplay design, balancing, implementation and handoffs, follow [design collaboration](docs/agents/gameplay-design.md). The user owns creative direction and acceptance. Develop the details independently and present the complete proposal for review.

### Engineering workflow

- Use `/grill-with-docs` → `/to-spec` → `/to-tickets` for substantial multi-session engineering work.
- Prefer one `/implement-spec` invocation per approved spec. Reserve standalone `/implement` for isolated tasks, targeted fixes, and exceptional follow-up work.
- Design independently verifiable vertical slices and record blocking dependencies with native GitHub issue links. Establish shared contracts before dependent parallel work.
- Give concurrent implementers independent Git worktrees.
- Before planning, launching or resuming performance tests, follow the [benchmark budget check](docs/benchmark.md#benchmark-budget-check).
- Review the integration branch against both project standards and the spec. Repeat affected verification after review fixes.
- Do not push code or merge into `main` without authorization.

### Visual & UI direction

For all 3D modeling and asset refinement, read the [Blender workflow](docs/agents/blender.md) and follow [Plan B for early model review](docs/agents/blender.md#快速送审) across all factions. Share the first usable preview in chat as soon as the designer can judge shape and scale. Continue targeted checks without delaying feedback. Package the full review after the designer approves the models.

For Atlas, resume from [the modeling handoff](docs/atlas-modeling.md#新会话入口) and follow the [Atlas modeling workflow](docs/agents/atlas-blender.md). For the [Batch 3 vessel trial](docs/agents/atlas-blender.md#第-3-批试行), start with Unit 114. Use Arachne CLI for shape, materials and review revisions, then transfer the approved version to `bpy` for finishing and assess the result in Unity URP. [Record each round](docs/replays/atlas/batch3/README.md#工作流实测). Other batches retain persistent Blender MCP for early reviews and local revisions, followed by `bpy` on the approved `.blend`. Preserve each reviewed snapshot, record the designer's confirmation by Unit ID and version, advance confirmed units independently and track final modeling acceptance separately. Keep authoring sources outside Unity's Assets folder and ship Unity-ready exports per ADR-0013.

Single-source palette tokens, stylized 3D presentation over 2.5D terrain, three-faction silhouette grammar, `Strategic Zoom` icon matrix, and UI Toolkit spectator HUD / `Painter2D` analytics specs live in `docs/art-bible.md` `docs/adr/0004-uitoolkit-spectator-hud-and-silhouette-faction-identity.md`, and `docs/adr/0008-stylized-3d-battlefield-and-strategic-zoom.md`.
