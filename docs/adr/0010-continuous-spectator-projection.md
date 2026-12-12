# Transition from perspective close-ups to an orthographic full map

The [browser study](../../prototype/strategic-zoom/README.md) uses perspective throughout, while the original Unity spectator and its framing checks assume an orthographic camera throughout. Perspective gives close views depth and parallax, and orthographic framing keeps the full map at a uniform scale. Keep one continuous [Strategic Zoom](0008-stylized-3d-battlefield-and-strategic-zoom.md) across the waterline, ground and air, gradually reducing perspective until the camera reaches an orthographic overhead view.

## Consequences

- Preserve the apparent size and screen position of the focal area through the projection transition. At full map, fit the battlefield inside the available viewport. A followed unit can stay selected without shifting the map.
- Derive projected size and check framing using the active view. The original orthographic scale calculation applies only at the orthographic endpoint. Test intermediate views for jumps and duplicate symbols in both zoom directions.
- Keep camera movement independent of simulation and observer permissions. Crossing the waterline changes the view, while the same terrain, entity positions and intel rules continue to apply.
