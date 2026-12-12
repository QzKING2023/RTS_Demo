# Hybrid ECS 3D-elevation simulation with custom spatial grid and 2.5D layered rendering

To support 4v4 and 5v5 macro battles (3,000–6,000+ active units and tens of thousands of true-ballistic projectiles across Land, Sea Surface, Submerged, and Air domains) while keeping game-design iteration fast, we run high-frequency simulation in Unity ECS (`com.unity.entities` + Burst) over `(x, z, elevation)` coordinates using a custom spatial hash grid, multi-domain flow fields, and analytical projectile collision—deliberately omitting `com.unity.physics` and `NavMesh`. Visuals render via `com.unity.entities.graphics` as batched 2.5D top-down layered quads (chassis, independent 360° rotating turrets, and elevation-offset shadows), while Strategic AI, UI, and modular unit/faction authoring remain in managed C# backed by `ScriptableObject` bakers.

> [ADR-0008](0008-stylized-3d-battlefield-and-strategic-zoom.md) supersedes the layered-quad requirement for close views. The remaining decisions still apply.

## Consequences

- Faction mechanics and unit stats must be authored as composable data definitions (`ScriptableObject` assets baked into unmanaged ECS components/blobs) rather than hardcoded per-unit `MonoBehaviour` scripts.
- All unit separation, cliff/water projectile occlusion, and area queries go through the deterministic spatial grid and heightmap rather than Unity `Collider` or `Rigidbody` components.
