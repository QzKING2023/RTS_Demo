# UI Toolkit spectator HUD with Painter2D charts and silhouette-only faction identity

In 4v4 AI spectator matches (2 teams, 8 seats, 3,000+ units across `Atlas`, `Lattice`, and `Amalgam`) with a collapsible live/post-match analytics drawer and `Strategic Zoom`, encoding faction identity via color collides with 8-seat team identification, while building high-frequency data tables and multi-series time-series line charts out of uGUI `GameObject` hierarchies incurs layout churn and extra dependencies. We build all runtime UI (dual-wing spectator HUD, matchmaker/batch runner, and collapsible `Tab` analytics drawer) in Unity 6.7 UI Toolkit (`PanelRenderer`, single-source USS custom property tokens, and `Painter2D` vector polylines), and strictly decouple color from faction: color channels belong exclusively to seat/team ownership and anomaly alerts (`Stall`, `Disconnected`, `Degeneration`), while faction identity is carried entirely by bold ink-outlined 2.5D geometric silhouettes and weapon/tether motifs (validated on branch `prototype/visual-direction`, commit `4669234`).

> [ADR-0008](0008-stylized-3d-battlefield-and-strategic-zoom.md) supersedes the layered-quad requirement for close views. The remaining decisions still apply.

## Consequences

- All world shaders, procedural 2.5D layered quads, tactical icons, and USS variables must read from one single-source `Palette` definition (`docs/art-bible.md`); default Unity `Lit` materials, default skyboxes, and ad-hoc `Color.*` literals are prohibited.
- Every `Atlas`, `Lattice`, and `Amalgam` chassis, structure, and tactical symbol must remain unmistakably identifiable in flat monochrome silhouette so any faction can occupy any of the 8 seat colors without ambiguity.
- Spectator HUD panels and time-series line charts render via UI Toolkit UXML/USS and `Painter2D` over 1 Hz ring-buffered telemetry samples rather than uGUI `Canvas` prefabs.
