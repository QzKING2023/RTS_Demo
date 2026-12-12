# Interpolate spectator movement between fixed simulation ticks

The simulation advances at 30 ticks per second of match time while the spectator view renders at an independent frame rate. The view interpolates unit motion between consecutive simulation snapshots, accepting up to one tick of visual latency for smoother movement. The simulation and batch runner depend only on committed tick state, so display refresh rate and Strategic Zoom cannot affect the match.

## Consequences

- Interpolated poses stay in the presentation layer. Visibility follows the selected observer's permitted intel, including during view transitions.
- Fully hidden layers can skip repeated updates. Refresh them when they become visible and preserve the Strategic Zoom crossfade.
