# Share terrain traversal data and resolve congestion locally

At match initialization, derive read-only traversal data from the generated map blueprint for each movement profile, including passable edges, connected regions and clearance. Strategic AI and movement share these data so that both respect the same Elevation Tier, ramp and Combat Domain rules. Keep four layers separate so that a moving unit can affect its neighbors without invalidating the terrain graph.

## Consequences

- Static terrain data live for the match. Global planning reuses flow fields for compatible goals and movement profiles.
- Local planning tracks building footprints as structures appear or disappear and can route around persistent congestion. Wreckage retains its existing traversal rules.
- Movement checks actual unit footprints and resolves conflicts in a stable order on each movement plane. [ADR-0012](0012-simulation-height-and-horizontal-range.md) defines how air and submerged height bands share horizontal space and constrain passage.
