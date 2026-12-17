# Discrete stepped elevation grid maps instead of continuous Terrain meshes

In a 2.5D top-down viewport with `Strategic Zoom` and true 3D ballistic trajectories across four `Combat Domain` spaces (`Land`, `Sea Surface`, `Submerged`, and `Air`), continuous `UnityEngine.Terrain` slopes make cliff line-of-fire occlusion ambiguous to read and costly to query at multi-thousand-unit scale. We represent maps as a discrete 2D grid of `Elevation Tier` levels (deep seabed, coastal shallows, plains, and cliff plateaus) connected by explicit passable ramps and generated with mirror or rotational symmetry around `Mass Deposit` clusters. This gives Burst flow-field pathfinding and analytical ballistic occlusion `O(1)` cell lookups while keeping elevation advantages visually unmistakable in 2.5D.

## Consequences

- Map authoring and procedural generation emit grid blueprint data (`Elevation Tier`, ramp orientation, water plane, and `Mass Deposit` coordinates) rather than sculpted `UnityEngine.Terrain` assets, using connected coastal/inland-sea layouts that avoid pure-island transport-ferry deadlocks.
- [Q321–Q322](../gameplay/economy.md#出生区与外围矿点) place natural deposits on buildable land only, including coastal and island sites. Keep the same per-seat reference counts on naval maps. Allocate expansion and contested sites to suitable land, preserving symmetry, access and space for the intended facilities. Water crossings remain relevant to [expansion and reinforcement](../gameplay/domains-intel.md#对照局面).
- Cliff traversal blocking and low-angle projectile occlusion resolve deterministically against grid `Elevation Tier` edges rather than mesh raycasts.
