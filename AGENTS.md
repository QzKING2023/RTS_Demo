# RTS_Demo

Unity 6.7 LTS (`6000.7.0f1`, Universal 3D / URP) RTS game design portfolio project.

## First release

When planning, resuming or reporting first-release work, read [ROADMAP.md](ROADMAP.md) for the current stage, next step and evidence. Update it when the handoff, scope or stage status changes.

## Agent skills

### Issue tracker

Issues and specs are tracked in GitHub Issues (`QzKING2023/RTS_Demo`) via the `gh` CLI. See `docs/agents/issue-tracker.md`.

### Triage labels

Uses the five default canonical triage labels (`needs-triage`, `needs-info`, `ready-for-agent`, `ready-for-human`, `wontfix`). See `docs/agents/triage-labels.md`.

### Domain docs

Single-context layout (`GLOSSARY.md` at the repo root and ADRs in `docs/adr/`). See `docs/agents/domain.md`.

### Engineering workflow

- Use `/grill-with-docs` → `/to-spec` → `/to-tickets` for substantial multi-session engineering work.
- Prefer one `/implement-spec` invocation per approved spec. Reserve standalone `/implement` for isolated tasks, targeted fixes, and exceptional follow-up work.
- Design independently verifiable vertical slices and record blocking dependencies with native GitHub issue links. Establish shared contracts before dependent parallel work.
- Give concurrent implementers independent Git worktrees.
- Before planning, launching or resuming performance tests, follow the [benchmark budget check](docs/benchmark.md#benchmark-budget-check).
- Review the integration branch against both project standards and the spec. Repeat affected verification after review fixes.
- Do not push code or merge into `main` without authorization.

### Visual & UI direction

Single-source palette tokens, stylized 3D presentation over 2.5D terrain, three-faction silhouette grammar, `Strategic Zoom` icon matrix, and UI Toolkit spectator HUD / `Painter2D` analytics specs live in `docs/art-bible.md` `docs/adr/0004-uitoolkit-spectator-hud-and-silhouette-faction-identity.md`, and `docs/adr/0008-stylized-3d-battlefield-and-strategic-zoom.md`.
