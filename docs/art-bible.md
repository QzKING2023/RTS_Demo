# RTS_Demo Art Bible & Spectator UI Specification

> Validated via interactive 4-variant prototype (`Variant M` winner: Clean Vector 2.5D battlefield + Dual-Wing Spectator HUD + Collapsible `Tab` Analytics Drawer), archived on git branch `prototype/visual-direction` (`4669234`). Follows [ADR-0001](adr/0001-hybrid-ecs-simulation-without-rigidbody-physics.md), [ADR-0002](adr/0002-stepped-elevation-grid-maps.md), and [ADR-0004](adr/0004-uitoolkit-spectator-hud-and-silhouette-faction-identity.md).

## 1. Visual Direction (Three-Line Bible)

1. **Style Statement**: Crisp high-contrast 2.5D geometric silhouettes with bold `#0B0E12` ink outlines over low-saturation mineral/deep-sea stepped elevation plates, paired with hard-edged dark slate spectator instrumentation.
2. **Lighting & Mood**: Top-down directional tactical key light casting deterministic northeast-to-southeast drop shadows (`+10, +12` world offset for `Elevation Tier` cliffs; `+3` for `Land`/`Sea Surface`; `+14` for `Air`), keeping terrain matte so units, beams, tracers, and intel pulses pop at 3,000-unit density.
3. **Single-Source Rule**: Author one central `Palette` source in C# alongside matching USS root custom properties (`--palette-*`). `Default-Material`, template skyboxes, and hardcoded `Color.*` constants outside `Palette` are forbidden.

---

## 2. Single-Source Palette Tokens

### 2.1 Battlefield & Stepped Terrain (`Elevation Tier`)

| Token | Hex | Role |
| --- | --- | --- |
| `TerrainSeabed` | `#12293D` | `Elevation Tier 0` — Deep seabed (`Submerged` & deep naval channel) |
| `TerrainShallows` | `#1D415E` | `Elevation Tier 1` — Coastal shallows & amphibious crossings |
| `TerrainPlains` | `#2F363D` | `Elevation Tier 2` — Standard land battleground |
| `TerrainPlateau` | `#434C55` | `Elevation Tier 3` — High cliff plateau (blocks low-angle fire & land pathing) |
| `TerrainCliffRim` | `#7C8B99` | Hard 3 px bevel highlight along impassable cliff edges |
| `TerrainCliffShadow` | `#12161A` | Cast drop-shadow under cliff ledges & units |
| `TerrainRamp` | `#55606B` | Explicit passable ramp cell fill (overlaid with directional chevron stripes `rgba(255,255,255,0.28)`) |
| `TerrainGridLine` | `#FFFFFF0D` | Subtle cell grid overlay (`5%` alpha white) |

### 2.2 Economy, Combat & Semantic Signals

| Token | Hex | Role |
| --- | --- | --- |
| `MassDeposit` | `#00E676` | `Mass Deposit` ring & positive `Mass` net flux readout |
| `EnergyAccent` | `#FFC400` | `Energy` storage bar, positive `Energy` readout & `Mass Stall` slowdown alert |
| `EnergyShield` | `#00E5FF` | Active `Energy Shield` dome rim (`68%` alpha) & fill (`11%` alpha) |
| `WreckageNeutral` | `#636E78` | Destroyed unit/structure `Wreckage` & `Assassination`-eliminated seat remnants |
| `AlertDanger` | `#FF2A55` | `Energy Stall` full-seat blackout, `Degeneration` rim & negative energy deficit |
| `DormantGrey` | `#475569` | `Lattice` `Disconnected` structures & disabled UI text |
| `UnitInkOutline` | `#0B0E12` | Mandatory outer silhouette ink stroke (`2.4 px` screen-equivalent) & UI panel border |
| `TurretHighlight` | `#F1F5F9` | Independent 360° turret cap highlight for instant aim-direction readability |

### 2.3 Team & 8-Seat Ownership Colors (Decoupled from Faction)

Team Alpha uses cool cyan/emerald/cobalt hues; Team Bravo uses warm orange/crimson/gold/rose hues. Any faction may use any seat color.

| Team Alpha (Seats 1–4) | Hex | Team Bravo (Seats 5–8) | Hex |
| --- | --- | --- | --- |
| `SeatA1` (Sky Cyan) | `#00E5FF` | `SeatB1` (Signal Orange) | `#FF6D00` |
| `SeatA2` (Emerald) | `#00E676` | `SeatB2` (Crimson) | `#FF2A55` |
| `SeatA3` (Cobalt Blue) | `#448AFF` | `SeatB3` (Tactical Amber) | `#FFC400` |
| `SeatA4` (Aqua Teal) | `#1DE9B6` | `SeatB4` (Magenta Rose) | `#FF4081` |

### 2.4 Spectator HUD Surfaces & Typography

| Token | Hex | Role |
| --- | --- | --- |
| `UiSurfacePrimary` | `#131920ED` | Seat cards, top tug-of-war bar & analytics drawer (`93%–96%` opacity) |
| `UiSurfaceInset` | `#0F141A` | Progress bar tracks, clock pill & table cell wells |
| `UiSurfaceHeader` | `#141B24` | Analytics drawer toolbar & modal headers |
| `UiBorderHard` | `#0B0E12` | Outer `2 px` crisp geometric panel border + `0 4px 0 rgba(0,0,0,0.42)` hard shadow |
| `UiBorderSubtle` | `#263240` | Inner table dividers & inactive pill borders |
| `UiTextPrimary` | `#F8FAFC` | Primary labels & large tabular numbers (contrast > 12:1) |
| `UiTextSecondary` | `#CBD5E1` | Secondary table values & log lines (contrast > 8:1) |
| `UiTextMuted` | `#94A3B8` | Captions & axis ticks (never below `11 px` at 1080p / `14 px` at 1440p) |

- **Typography**: Clean geometric sans-serif for labels/Chinese copy; **tabular monospace** (`font-variant-numeric: tabular-nums` / monospaced digits) for all resource rates, timers, unit counts, and performance ms readouts so columns never jitter during 1 Hz / 60 Hz updates.

---

## 3. Three-Faction 2.5D Procedural Geometry & FX Grammar

Every combat unit renders via `Entities Graphics` as batched 2.5D layered quads (**Shadow → Chassis → Independent 360° Turret**) with `#0B0E12` ink outlines:

| Faction | Monochrome Silhouette Rule | Signature Structures & Mechanics Visuals | Weapon & Projectile Signature |
| --- | --- | --- | --- |
| **Atlas**（阿特拉斯重工） | **Chamfered rectangular / boxy industrial armor** (`90°` & `45°` bevel corners, dual shoulder stripes in seat color over `#232C36` gunmetal base). | **`Universal Factory`**: Square industrial berth with a visibly distinct snap-on side gantry module (`LAND` track bay / `AIR` flight deck / `NAVAL` slipway) and conversion progress ring when hot-swapping orders. | Bright `#FDE047` kinetic ballistic tracer slugs with short muzzle flash & ballistic arc occlusion against cliffs. |
| **Lattice**（晶格网络） | **Acute forward-swept fractal chevrons, darts, and 4-point star polyhedra** (sharp acute angles, `#162330` dark crystalline core with glowing seat-color facets). | **`Prime Core` / `Sub-Core` / `Lattice Relay` / `War-Gate`**: Connected by straight energy beams whose **stroke width and alpha encode hop attenuation** (`1-Hop` = `3.2 px` @ `88%` alpha; `3-Hop` = `1.6 px` @ `48%` alpha). **`Disconnected`** nodes extinguish inner core glow and turn `#475569`. | Instant-hit coherent laser lances in seat color; hexagonal/circular `#00E5FF` `Energy Shield` domes (shatter into `#FFC400` dashed arcs on `Energy Stall`). |
| **Amalgam**（融聚母群） | **Curved multi-lobed organic metaball / teardrop contours** (zero straight edges or right angles; soft pulsing inner `#FFFFFF` nucleus). | **`Mother-Mass`**: Radius scales continuously with `sqrt(CurrentMass)` + gentle `2.4 Hz` lobe breathing. **`Degeneration`** triggers physical shrinkage + `#FF2A55` warning rim. **`Siphon Cyst`**: Pulsing lobe on `Mass Deposit` linked to its parent `Mother-Mass` by an animated dashed bio-vein curve (vanishes immediately if parent dies). | Curved bio-plasma spore globs arcing over terrain; active `Wreckage` feeding particles on contact. |

### 3.1 Combat Domain & Diegetic Micro-Badges

- **Four `Combat Domain` Visual Cues**:
  - `Submerged`: `58%` alpha water-tinted chassis + subtle `#7DD3FC` hydro-ring ripple, no drop shadow.
  - `Sea Surface`: Full opacity + stern wake chevron on water cells.
  - `Land`: Crisp `+3 px` ground contact shadow, occluded by `Elevation Tier` cliff edges.
  - `Air`: Large `+14 px` offset ground shadow + altitude parallax separation.
- **Diegetic World-Space Micro-Badges**: Rendered directly below key structures/cores (`UF:AIR 42%`, `1-HOP · 100% BP`, `✕ DISCONNECTED`, `↓ DEGENERATED T1`, `⚡ STALL`) when camera zoom > `42%`; automatically hidden below `42%` zoom so full-map tactical symbols stay uncluttered.

---

## 4. `Strategic Zoom` & Intel Visual Language

### 4.1 Seamless Zoom Cross-Fade (`62% → 46%`)

- **Close View (`100% – 62%`)**: Full 2.5D layered quads + diegetic micro-badges.
- **Blend Band (`62% – 46%`)**: Alpha cross-fade from 2.5D quads into crisp screen-space-scaled tactical icons.
- **Strategic Theater View (`46% – 15%`)**: Pure tactical symbols encoding three orthogonal axes:
  1. **Outer Shape (`Combat Domain` / `Tactical Role`)**:
     - `Air`: Swept delta chevron (`▲`)
     - `Submerged`: Inverted keel triangle below waterline bar (`▼`)
     - `Land` / `Sea Surface`:
       - Direct Frontline / Mobile Raid / Heavy Breacher / Anti-Sub: Crisp square/hex hull (`■`)
       - Indirect Artillery: `45°` diamond (`◆`)
       - Recon Sensor: Circle (`●`)
       - AA Interceptor: Horizontal crossbar inside frame (`▬`)
       - `Commander` / `Prime Core` / `Mother-Mass`: Crowned star / double-ring emblem (`★`)
  2. **Fill & Outline**: Seat color fill + `1.6 px` `#090D14` border.
  3. **Bottom `Tech Tier` Marks**: `1`, `2`, or `3` crisp `#FFFFFF` pips for `T1`, `T2`, `T3`; full-width `#FFFFFF` bottom bar + inner core ring for `Experimental`.

### 4.2 Three Intel States

- **`Optical Vision`**: Full 2.5D entity / exact tactical role & tier symbol + seat identity.
- **`Radar Contact`** (`Land` / `Sea Surface` / `Air` outside optical range): Hollow unidentified square blip + velocity heading vector line; hides concrete unit ID, faction, and tier.
- **`Sonar Contact`** (`Submerged` & `Sea Surface` via hydrophone): Expanding `#38BDF8` concentric acoustic pulse ring + small center diamond.

---

## 5. Spectator HUD & Collapsible Analytics Layout (`16:10` & `16:9`)

Designed to keep the central battleground unobstructed at both `2560×1600` (`16:10`) and `2560×1440` (`16:9`):

1. **Top-Center Tug-of-War Header (`min-width: 680 px`, `height: 53 px`)**:
   - Left/Right: Team Alpha vs Team Bravo surviving core count (`4/4`), active mobile unit count, and aggregate `Mass/s` income, underlined by a live two-color tug-of-war ratio bar (`#00E5FF` vs `#FF6D00`).
   - Center: Match clock (`MM:SS`), simulation speed controls (`0.5× / 1× / 2× / 4× / Pause`), `⚙ Matchmaker / Batch Runner` modal toggle, and `📊 Analytics (Tab)` drawer toggle.
2. **Dual-Wing 8-Seat Stack (Left Wing = Team Alpha Seats 1–4; Right Wing = Team Bravo Seats 5–8; `width: 244 px`)**:
   - Each card carries a `4 px` left seat-color bar, monochrome-readable faction geometric badge, seat title, `T1..EXP` badge, `Mass` storage bar + `±M/s` net rate, `Energy` storage bar + `±E/s` net rate (`Amalgam` displays biomass pool instead of Energy), and a single-line faction status readout.
   - **Anomaly States**: `Stall` highlights card border `#FFC400` with `0.9 Hz` pulsing alert text; `Assassination` dims card to `40%` alpha grayscale while surviving teammates remain active.
3. **Top-Right Performance Telemetry Pill (PRD #22)**:
   - Always-accessible compact monospace readout: `Frame ms` (with `P95 <= 33.3 ms` indicator), `Sim ECS ms`, `Active Mobile Units`, and `Peak In-Flight Projectiles`.
4. **Collapsible Bottom Analytics & Post-Match Drawer (`Tab` shortcut, `height: 248 px`, nestled between wings at `left/right: 268 px`)**:
   - Collapsed state: Compact bottom-center pill showing the latest `Faction Doctrine` event (`▲ 📊 Analytics (Tab)`).
   - Expanded state (togglable anytime during live observation and **automatically opened upon team victory/defeat**):
     - **Time-Series Line Charts (`Painter2D`)**: Supports toggling between **Team Aggregate** (shaded area + `2.4 px` stroke) and **All 8 Seats** (`1.7 px` per-seat strokes), timeline event pins (major `Reclaim` spikes, `Sub-Core` online, `Disconnected` cuts, `Experimental` completions, `Assassination` eliminations), and mouse hover time-scrubbing crosshair.
     - **8-Seat Comparative Ledger Table**: Tabular side-by-side numeric comparison across all 8 seats.
     - **AI Faction Doctrine Stream**: Timestamped feed translating upper Strategic AI role requests into per-faction doctrine actions ([ADR-0003](adr/0003-two-tier-role-utility-ai-with-faction-doctrines.md)).
5. **Matchmaker & Batch Balance Modal (`⚙`)**:
   - Unified dark-slate modal configuring `1v1 / 2v2 / 3v3 / 4v4` seats, factions, teams, map seed, and multi-match batch run count, outputting per-match records and aggregate win-rate breakdowns separated by faction vs. spawn side.
