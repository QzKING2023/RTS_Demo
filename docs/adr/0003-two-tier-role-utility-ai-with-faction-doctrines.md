# Two-tier role-tagged utility AI decoupled from per-faction economy doctrines

Supporting 1v1 through 5v5 AI spectator battles across three structurally asymmetric factions (`Atlas`, `Lattice`, and `Amalgam`) would triple AI maintenance if each faction used a standalone state machine. We separate skirmish AI into a faction-agnostic upper Strategic Commander—which evaluates influence maps, resource flux health, and the seven shared combat `Tactical Role` tags across `Tech Tier` stages (`T1`, `T2`, `T3`, and `Experimental`)—and lightweight per-faction `Faction Doctrine` modules that translate macro requests into each faction's bespoke production, tech-up, and expansion mechanics.

## Consequences

[ADR-0009](0009-tactical-roles-and-attack-forms.md) clarifies how the seven roles apply to asymmetric rosters and units with multiple attack forms.

- Every combat unit `ScriptableObject` across all factions must declare standardized `Tactical Role` and `Combat Domain` metadata so the upper Strategic Commander never branches on concrete unit IDs.
- Faction-specific mechanics—`Atlas` `Universal Factory` add-on hot-swapping, `Lattice` `Lattice Relay` hop-attenuated expansion and per-`War-Gate` upgrades, and `Amalgam` `Energy`-less `Mother-Mass` fission, structural biomass floor reservation (preventing accidental `Degeneration`), and frontline `Wreckage` feeding—live exclusively in their respective `Faction Doctrine` plug-ins.
