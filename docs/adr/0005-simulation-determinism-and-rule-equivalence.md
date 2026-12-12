# Deterministic matches within a version and stable rules across versions

The spectator and batch runners share a simulation, so the same version must reproduce the same match from the same initial state, seed and ordered inputs, regardless of job completion order. Across versions, identical inputs to economy, resource consumption and Assassination rules must yield identical results. A verified change to movement, congestion handling or strategic AI may change which events occur and therefore the outcome of a match, provided the change explains the divergence.

## Consequences

- Test repeatability within a version and compare rule outcomes across versions with controlled scenarios. When a route changes the arrival time at a Mass Deposit, the extraction start tick may change. The same extractor operating for the same ticks under the same conditions must still yield the same Mass.
- Keep normal unit composition, combat workload and balance parameters intact when comparing performance. Report separate stress scenarios independently.
