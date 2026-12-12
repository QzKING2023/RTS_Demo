# Render a stylized 3D battlefield over 2.5D terrain

Close observation and aircraft follow expose the flat sides of layered sprites. We keep deterministic horizontal navigation over stepped terrain and use stylized 3D models, world-space height and continuous Strategic Zoom from unit detail to the whole map. This replaces the close-view quad requirement in [ADR-0001](0001-hybrid-ecs-simulation-without-rigidbody-physics.md) and [ADR-0004](0004-uitoolkit-spectator-hud-and-silhouette-faction-identity.md) while preserving the monochrome silhouette, palette, tactical symbols and HUD.

## Consequences

- Combat Domain determines rules. Simulation Height locates each object vertically. Land follows terrain and ramps, Sea Surface follows water, Submerged lies below water, and Air has its own flight height. [ADR-0012](0012-simulation-height-and-horizontal-range.md) defines height bands and independent terrain elevations while preserving horizontal navigation.
- The camera, models and effects share one world reference. Preserve the existing three-dimensional paths of arcing projectiles. Interpolate visible poses between committed ticks as in [ADR-0007](0007-spectator-interpolation-over-fixed-simulation-ticks.md). Banking, bobbing and camera smoothing affect presentation only. Neither rendering nor camera input can alter match state or be required by batch runs.
- A low camera can see a nearby aircraft and a distant army together. Choose model detail per visible object by projected size. Strategic Zoom controls information density and the transition to symbols. Respect observer intel throughout, including shadows, trails and tracking.
- Keep [ADR-0002](0002-stepped-elevation-grid-maps.md) authoritative for terrain. Decorative geometry must preserve readable traversal boundaries. Validate visual quality and cost with the [art direction checks](../art-bible.md#43-visual-prototype-checks) before fixing budgets.
