# RTS_Demo Art Bible & Spectator UI Specification

> [ADR-0008](adr/0008-stylized-3d-battlefield-and-strategic-zoom.md) defines the target direction. The [Strategic Zoom prototype](../prototype/strategic-zoom/README.md) sets the visual quality bar for Unity, including each faction's materials and motion. Variant M (`prototype/visual-direction`, `4669234`) established the overhead composition, silhouette language and HUD.

**Spec B scope.** Judge the 3D presentation and its performance together in a live Unity 4v4 AI match. Spectators can orbit, follow aircraft and pull back to the whole map. Choose detail per object by projected size, preserving close-up motion, tactical silhouettes and full-map intel. Keep unit control with the AI and preserve the existing economy, combat, victory rules and AI decisions. Evaluate changes to movement and routing separately.

**Height reference.** Spec B0 establishes the [simulation geometry and height bands](adr/0012-simulation-height-and-horizontal-range.md) with [controlled rule checks](height-and-range.md#规则验证场景). Spec B uses that baseline. Compare camera and presentation changes on the same map and rule configuration so that a change in water depth or flight height cannot be mistaken for a rendering effect.

## 1. Visual Direction (Three-Line Bible)

1. **Style Statement** — Show sculpted, stylized 3D units up close, bold ink silhouettes at tactical distance and clear symbols across the whole map. Frame a bright, sunlit battlefield with the dark slate spectator HUD. Use cool stone and blue water to separate elevations and shorelines from vivid grassland.
2. **Lighting & Mood** — Use a directional key light, matte terrain and restrained emissive accents. Contact shadows anchor units. Keep seat markings legible in shade and preserve alert contrast through particles and bloom.
3. **Single-Source Rule**: Author one central `Palette` source in C# alongside matching USS root custom properties (`--palette-*`). `Default-Material`, template skyboxes, and hardcoded `Color.*` constants outside `Palette` are forbidden.

---

## 2. Single-Source Palette Tokens

### 2.1 Battlefield & Stepped Terrain (`Elevation Tier`)

**Selected daylight reference.** Use [the daylight study](../prototype/strategic-zoom/art-study/README.md#daylight) with A's sunlight, sky, fog and vegetation. Set environment brightness to 100 and chroma to 110. Blend rock 50% and seawater 100% toward their cool variants. Enable the experimental Atlas and Amalgam finishes and retain the existing Lattice finish. These values describe the browser reference. The table below records the current Unity palette. Match the rendered scene when translating the reference into Unity's central palette and materials.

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

### 2.1.1 Daylight materials in Spectator

The [Twin Straits daylight captures](replays/daylight/README.md) use the following additional Palette swatches. The original terrain tokens remain available to Space Lab, the map frame and legacy units. The coast materials use a warm directional key, cloud shade, low-contrast strata and a transparent water skin at the blueprint water level. Keep these lighting adjustments local to scenery.

| Token | Hex | Role |
| --- | --- | --- |
| `CoastGrass` | `#749F61` | Plains |
| `CoastField` | `#B9BF83` | Pale meadow patches |
| `CoastHighland` | `#88B588` | Plateau |
| `CoastShelf` | `#5BACCE` | Shallow bed |
| `CoastChannel` | `#2E6EB2` | Deep bed |
| `CoastWater` | `#397DC1AE` | Deep surface |
| `CoastLagoon` | `#68C2DEAE` | Shallow surface |
| `CoastFoam` | `#DBF5E4DC` | Narrow band at the shoreline |
| `CoastSky` | `#69ADD9` | Sky |
| `CoastHaze` | `#C4E2EE` | Horizon and distance fog |
| `CoastPeak` | `#729AAD` | Distant peaks |
| `CoastSun` | `#FFF0D2` | Sunlight |
| `CoastStone` | `#7B899A` | Cool rock faces |
| `CoastRim` | `#ACBBC4` | Ledge trim and pale rock |
| `CoastRamp` | `#988E7B` | Passable ramp |
| `CoastShade` | `#283D5559` | Ledge and pine shade |
| `CoastPine` | `#6B9652` | Yellow-green foliage |
| `CoastFir` | `#30705C` | Blue-green foliage |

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

## 3. Three-Faction Silhouettes, Materials and Motion

Give near models readable sides, undersides and volume. Atlas uses bevelled plates and articulated industrial parts. Lattice suspends faceted pieces around a pulsing core. Amalgam flows as a continuous mass with a spreading contact edge. Test each in monochrome from above and at a low angle. Preserve the `#0B0E12` tactical outline and seat colors across detail changes.

In a local engagement, viewers should be able to identify both factions and describe how each fights with names, UI and seat colors hidden. Look for the weight and inertia of linked mechanical parts on Atlas units, precise crystal alignment and pulses of light on Lattice units, and tissue stretching, contracting and separating on Amalgam units. The examples below describe the current roster.

| Faction | Monochrome Silhouette Rule | Signature Structures & Mechanics Visuals | Weapon & Projectile Signature |
| --- | --- | --- | --- |
| **Atlas**（阿特拉斯重工） | **Chamfered rectangular / boxy industrial armor** (`90°` & `45°` bevel corners, dual shoulder stripes in seat color over `#232C36` gunmetal base). | **`Universal Factory`**: Square industrial berth with a visibly distinct snap-on side gantry module (`LAND` track bay / `AIR` flight deck / `NAVAL` slipway) and a conversion progress ring for authorized observers. | Bright `#FDE047` kinetic ballistic tracer slugs with short muzzle flash & ballistic arc occlusion against cliffs. |
| **Lattice**（晶格网络） | **Acute forward-swept fractal chevrons, darts, and 4-point star polyhedra** (sharp acute angles, `#162330` dark crystalline core with glowing seat-color facets). | **`Prime Core` (`T1–T3`) / `Lattice Relay` / Land & Water `War-Gate`**: Shared edges interlock with glowing crystal latches (`s=0`); airborne hops (`≤8` building cells) render straight energy beams encoding **lossless primary hop vs multi-hop attenuation** (`s=1` = `3.2 px` @ `88%` alpha; `s=2` = `2.2 px` @ `68%`; `s≥3` = `1.6 px` @ `48%`). **`Disconnected`** nodes drop suspended petals, extinguish inner glow and turn `#475569`. **Land `War-Gate`** (ground-spiked star frame) and **Water `War-Gate`** (octagonal hydro-float ring) have distinct silhouettes; **4-seat `Optical Cloak`** renders obsidian refractive glass to authorized observers. | Instant-hit coherent laser lances & arcing plasma orbs in seat color; hexagonal `#00E5FF` `Energy Shield` domes (shatter into `#FFC400` dashed arcs on `Energy Stall` or `Disconnected`); fine resonance filaments linking `On-Grid` buildings/`Tesseract` to active mobile units. |
| **Amalgam**（融聚母群） | **Curved multi-lobed organic metaball / teardrop contours** (zero straight edges or right angles; graphite skin, rolling liquid-silver highlights & pulsing inner `#FFFFFF` nucleus). | **`Mother-Mass`**: Radius scales continuously with `sqrt(CurrentMass)` up to the `3.2` passability soft cap (excess reserve raises core incandescence & ripple frequency), adding `T2/T3` dorsal ridges/crowns on voluntary tier-up; **`Degeneration`** collapses crowns with a `#FF2A55` warning rim. **`Siphon Cyst` & `Nutrient Vesicle`**: Pulses amphibious silver `313` vesicles every `5.0 s` along a dashed bio-vein thread, or swells visibly during voluntary retention upgrade. **Living Organs (`334–351`)**: Uproot into sluggish crawling sacs and re-root into active blossoms/maws/domes. | Curved bio-plasma spore globs, pseudopod `Wreckage` feeding threads, `1.8 s / 15 s` pulsing silver evolution cocoons, `0.6 s` GPU shoreline dual-form morphs, and a mandatory **`0.7 s` boiling silver uncloak wind-up** before predator or ambush-pod strikes. |

**Amalgam motion study.** The leading edge spreads and takes hold before the bulk flows forward. The back settles last. Let small ripples travel at different phases over the surface. Reserve the 2.4 Hz pulse for local details. Scaling an entire cluster of rigid lobes in unison loses this effect. During division, draw material from the main body into a bud through a thinning neck. Check that the gap opens in silhouette. For the [current visual study](../prototype/strategic-zoom/README.md), use a graphite skin with rolling silver highlights, seat-coloured currents and a diffuse internal light. Judge the motion in monochrome before tuning the accents.

**Effect origins.** In the presentation layer, sample the active model's emission marker after interpolating its pose. For Atlas, the flash, first visible projectile position and start of the trail coincide at the active barrel tip. Alternate the two markers on the twin model. A travelling effect keeps its world-space history when the unit turns. A sustained beam follows the moving emitter. Keep authoritative simulation paths and hit results independent of cosmetic transforms. Apply observer visibility to every effect.

### 3.1 Combat Domain & Diegetic Micro-Badges

- **Four `Combat Domain` Visual Cues**:
  - `Submerged` — Place the model below water. Use a water tint and ripple only where observer intel permits.
  - `Sea Surface`: Full opacity + stern wake chevron on water cells.
  - `Land` — Keep contact with slopes and terraces. Ground shadows follow the receiving surface.
  - `Air` — Show clearance through parallax and a separated surface shadow. Keep the aircraft above terrain throughout flight.
- **Diegetic World-Space Micro-Badges**: Rendered directly below key structures/cores (`UF:AIR 42%`, `WG:LAND · 1.5× BP`, `s=1 · 100%`, `✕ DISCONNECTED`, `CYST:RETAIN 75%`, `↓ DEGENERATED T1`, `⚡ STALL`) when camera zoom > `42%` and authorized by [observer intel](#42-three-intel-states); automatically hidden below `42%` zoom so full-map tactical symbols stay uncluttered.

---

### 3.2 Terrain and scenery

**Deposits and industry.** Show [natural deposits](gameplay/economy.md#出生区与外围矿点) only on buildable land, including coasts and islands. Keep the mine center and four adjacent storage positions legible. For [Atlas](gameplay/atlas.md#经济设施与矿区扩张) and [Lattice](gameplay/lattice.md#41-建造条件空间关系工作状态与摧毁后果), keep the silhouettes of waterborne structures recognizable on floating foundations—rectangular industrial pontoons for Atlas versus acute octagonal hydro-stabilizer rings for Lattice (especially distinguishing a water-anchored `War-Gate` from a land-anchored `War-Gate`). For [Amalgam](gameplay/amalgam.md#22-有线汲取囊泡307蓄流主动升阶与实体营养囊球313物流算例q454-a--q473), keep the deposit-wrapping `Siphon Cyst` readable across its `5.0 s` vesicle-pulsing state and its swollen silver retention state. Waterborne industry and rooted aquatic organs must remain visually distinct from a mineral deposit.

The [approved M1b models](replays/atlas/m1b/README.md) show the [three generator silhouettes](replays/atlas/m1b/power.jpg), [storage tiers](replays/atlas/m1b/storage.jpg) and [shoreline arrangement](replays/atlas/m1b/coast.jpg). The mass stores stack drawers while energy stores add cylinders. The three generator types have separate footprints. The [native waterline view](replays/atlas/m1b/urp-float.jpg) shows how the floating deck meets the water. The designer approved the M1b models on 2026-12-16.

The [approved M1c set](replays/atlas/m1c/README.md) compares five families at a [common scale](replays/atlas/m1c/site.jpg). Low shoulders, high forks, twin floats, elevated panels and low round domes distinguish the families. [Two station states](replays/atlas/m1c/power.jpg) retain the same seat stripes while the lights and moving parts change. The [coastal study](replays/atlas/m1c/coast.jpg) includes both integral floats and the M1b pontoon. The designer approved all 15 models and their relative scale on 2026-12-16.

The designer approved the [M1d models](replays/atlas/m1d/README.md) and their relative scale on 2026-12-16, completing model approval for all 32 Atlas buildings. The [eight buildings](replays/atlas/m1d/site.jpg) use sloping shoulders, low split lids, vertical fins and open rings to distinguish four families. Check the tilted shield ring against the [radar and power plant](replays/atlas/m1d/power.jpg), and compare the two shoulder heights with [the M1c ground tower](replays/atlas/m1d/scale.jpg). All eight are land studies. Seat stripes stay visible when the lights go out.

**Land and horizon.** Break up the grid with stratified cliff faces, irregular shore edges, bands of rock, sand, grass and minerals, and clusters of trees, shrubs and loose stones. Extend the horizon beyond the playable area with distant mountains, ocean and sky. Keep ramp directions, traversable ground, deposits and the waterline readable. Fade small foliage and surface detail with distance. Decorative rocks and trees cannot change traversal or imply a blocked route.

**Water.** Distinguish shallow and deep water with a gradual color change. Combine low waves, shore foam, ripples, wakes, restrained sky reflections and highlights. Simplify distant water. Waves affect appearance only. Blend refraction, light and fog continuously as the camera crosses the surface.

**Seabed.** Use deep blue water, light that attenuates with depth, shafts from the surface, suspended particles and occasional bubbles. Break up the floor with rock, mineral seams, sediment and sparse aquatic plants. Show ship undersides from below and give identified submerged units full models, movement disturbances and faction-specific light cues. Settle underwater wreckage on the seabed while preserving its readable shape, horizontal location and existing Reclaim rules.

**Temporary traces.** Give Atlas short-lived tracks, Lattice hover dust or ripples, and Amalgam fading organic traces. Local combat can leave scorch marks, smoke and disturbed ground. Bound the count, lifetime and drawing distance of these effects. Keep them separate from recoverable Wreckage and subject to [observer permissions](#42-three-intel-states).

**Lighting.** Spec B includes a stylized sky, clouds, sunlight and ambient light with fixed dawn, noon and dusk presets. Continuous time of day and dynamic weather are later work. Any gameplay effect of weather needs separate evaluation.

### 3.3 Future attack forms

Follow [ADR-0009](adr/0009-tactical-roles-and-attack-forms.md) when designing new actions. An advanced unit may perform several actions at once. Keep the movement of each source readable even when the effects overlap. These directions guide model design. They do not add new actions to Spec B matches.

| Faction | Visual vocabulary |
| --- | --- |
| Lattice | Crystals align and concentrate light. A brief geometric line reads as an instant beam. Flowing light and resonating facets convey a sustained beam. Plasma has a bright core, a translucent envelope and a streaming tail. A crystal pulse expands in rings and leaves a short afterglow. Amphibious warships (`244 Skiff`, `203 Tangent`) fold their lower hydro-fins upward and extinguish their bow torpedo crystal ports upon sliding onto land. Optical-cloak units (`202`, `227`, `241`, `233`) shift into dark refractive glass with subtle Fresnel edges for authorized observers, flaring back to solid seat-lit facets for `2.0 s` when firing or working. |
| Amalgam | The body itself moves. A limb stretches and recoils. A spore bulges out and separates. Fluid draws into threads during universal `Wreckage` or ally devouring, wrapping the host in a `1.8 s` (`15 s` for `Bloom Titan`) pulsing liquid-silver cocoon during in-place evolution. Non-flying units morph continuously over `0.6 s` across shorelines—spreading skirt-fins for `Sea Surface` lineages or submerging into elongated cavity tentacles for `Submerged` lineages (`302–324`, `325–326`). Stealth melee predators and rooted ambush pods (`334–336`) execute a mandatory `0.7 s` boiling silver uncloak wind-up—flashing their white-hot core and extending curved blades—before their first strike lands. |

### 3.4 Movement, destruction and wreckage

Watch a column cross open ground without combat. The motion alone should give away the faction. Keep weight shifts, deformation and settling on the presentation side of [ADR-0007](adr/0007-spectator-interpolation-over-fixed-simulation-ticks.md). They cannot delay a move, alter a footprint or change the outcome of a hit.

| Moment | Atlas | Lattice | Amalgam |
| --- | --- | --- | --- |
| Idle | A slight mechanical vibration | Facets slowly orbit a hovering core | Breathing and local ripples |
| Starting | Linked parts engage and weight shifts | A smooth glide begins | The leading edge extends and draws the body forward |
| Turning | The body and articulated parts turn with distinct inertia | The body rotates as facets realign | The outline twists and volume flows into the turn |
| Stopping | The chassis rocks once and settles | The glide eases to a stop and facets return to formation | The trailing edge draws in and the mass settles |
| Hit reaction | A metallic jolt and a few sparks | A brief flicker and displacement of crystal faces | A local dent sends a ripple through the surface |
| Destruction | Mechanical sections separate as dust clears | The light goes out and suspended pieces fall | The body loses tension and collapses |
| Wreckage | Twisted metal and separated parts | Broken, dark crystals | Inert organic matter |

Use the shared `WreckageNeutral` token for recoverable remains. Let the shape suggest the former faction. Preserve the existing Mass and Reclaim rules.

### 3.5 Roster coverage and longer-term direction

After the [three prototypes](#43-visual-prototype-checks) pass review, extend full 3D close views to every unit and structure in the catalog. The following grades describe production effort, independent of Tech Tier and runtime detail selection.

| Grade | Coverage | Standard |
| --- | --- | --- |
| S | Atlas Core Base, Planetary Fortress and Core Radar Facility, Prime Core, Mother-Mass, Experimental units and signature structures | Bespoke shape, motion and close-up detail |
| A | Main combat units and faction specialists | Distinct silhouettes and complete actions, with shared faction parts where appropriate |
| B | Support units and ordinary economic structures | Modular construction, clear function and essential motion |

At army scale, the longer-term goal is to recognize Atlas by flexible production, redeployment of its industrial buildings and control of key resource areas, Lattice by geometric network expansion and coordinated hovering units, and Amalgam by flowing groups that divide, spread and converge. These are goals for future AI, movement and faction design. Spec B shows what the current simulation does.

[Atlas core structures and factories](gameplay/atlas.md#建筑转移) need distinct working, takeoff, flight and landing states. Preserve visible battle damage and the chosen specialization throughout relocation. Show production, defensive fire and radar shutting down at the start of takeoff preparation. They stay inactive until deployment finishes. Keep basic optical vision available throughout upgrades and relocation. Show the base and working parts folding into a distinct low-flight silhouette. Airborne structures should remain visibly larger than conventional aircraft. Show the old site clearing at liftoff and the new site becoming occupied as landing begins. A 3×3 Universal Factory can straddle the shore. Each core occupies a 5×5 footprint entirely on land or entirely on water. Show how its floating structure supports the same silhouette on water. All three [Atlas engineer tiers](gameplay/atlas.md#两栖工程兵) need readable land travel, shore transitions, surface travel and construction in both environments. Preserve the visible proportion of battle damage across tier upgrades and specialization. Destruction of an Atlas core has no damaging secondary explosion.

[Lattice multi-core networks and War-Gates](gameplay/lattice.md) contrast rigid crystal architecture with fluid amphibious hovercraft. Every `201 Prime Core` (`5×5` land-only, immobile once rooted) displays its completed tier through one, two, or three orthogonal orbiting crystal crowns; `218 Prime Seed` and `219 Prime Conduit` glide across land and sea as folded diamond pods before splitting four outer petals into the ground to raise a new `T1` or `T2` `Prime Core`. Distinguish a **land-anchored `208 War-Gate`** (four ground-piercing corner pylons framing a horizontal warp star for hover-land and ground-strike air units) from a **water-anchored `208 War-Gate`** (an octagonal hydro-stabilizer float ring framing a submerged acoustic warp well for naval, amphibious and anti-sub units) at `55°` and `65°` in monochrome. Connected buildings (`On-Grid`) project subtle local power resonance filaments to nearby firing or recharging mobile units (`Q471`); `Disconnected` branches immediately drop their link beams, settle orbiting facets downward and turn `#475569` while retaining intact tier crowns and battle damage.

[Amalgam Mother-Masses, vesicle logistics and living organs](gameplay/amalgam.md) express an adaptive liquid-silver nanite swarm with zero rigid concrete installations. Scale `301 Mother-Mass` smoothly up to its `3.2` radius soft cap, then convey higher reserves through inner `#FFFFFF` core incandescence and faster multi-phase silver ripples; differentiate `T1` agile drops, `T2` three-lobed dorsal ridges and `T3` multi-tiered crowns, collapsing the crown with a `#FF2A55` rim on `Degeneration`. Show `307 Siphon Cyst` either squeezing out amphibious `313 Nutrient Vesicle` beads every `5.0 s` along a terrain-hugging bio-vein or visibly swelling with bright silver fluid during voluntary retention upgrades (`Q473`). Every tactical and strategic living organ (`334–351`, `Q474`) needs two distinct states: an **uprooted crawling sac** (fully visible, weapons/sensors/shields/incubation folded and inactive) and a **rooted deployed organism** (radiating anchor tendrils, active spore vents, interception bowls or translucent organic cell-membrane domes distinct from Lattice's hexagonal `#00E5FF` shields).

### 3.6 Model production, motion and shading

Use [Plan B for early model review](agents/blender.md#快速送审) across all factions and production grades. Share a usable preview as soon as the designer can judge shape and scale. Keep the same asset quality standards and follow up with the native Windows views. Run match checks when the model enters live play or a change affects existing match visuals.

Use the [Atlas industrial study](../prototype/strategic-zoom/art-study/README.md#daylight) as the first Unity art reference. The [Linebacker model](replays/atlas/111/README.md) approved on 2026-12-15 sets the quality benchmark for Atlas production. Compare new silhouettes at the same scale in the 55° and 65° Unity views. Make the broad chamfered volumes, offset plate joints, recessed mechanical spaces and twin seat stripes legible at tactical distance. Keep the large value breaks through detail transitions. Use surface markings for fine vents and numbers. Spend geometry on tread links, hubs and hatches only where their silhouette or visible movement justifies the cost. Preserve the finish quality of Lattice as a reference. Defer further cosmetic refinement until the full spectator experience is playable. The [three-unit checks](#43-visual-prototype-checks) still apply in Unity.

The [three representative units](#43-visual-prototype-checks) began as Unity-generated prototypes. For the [Atlas T1 group](replays/atlas/batch0/README.md), keep the editable Blender scenes and [build scripts](../ArtSource/Atlas/T1/README.md) outside `Assets`. Import the three sets of rigid meshes and baked occlusion through the Unity editor generators. Keep the [visual definitions](adr/0013-unit-presentation-assets.md), Palette and pose drivers in Unity. Other factions can continue using the editor generators. The designer can judge a result and request changes from the preview alone.

| Faction | Geometry and motion | Close-up material |
| --- | --- | --- |
| Atlas | Assemble rigid mechanical modules. Give articulated parts separate pivots and coordinated motion. | Matte armor, edge highlights and restrained local wear |
| Lattice | Generate faceted parts, animate their transforms and orbits, and synchronize the material pulse with their alignment. | Facet shading and internal light with localized transparency and refraction |
| Amalgam | Start with an organic mesh and deform it on the GPU. Reserve local surface reconstruction for close shots that need a changing outline or separation. | Moving silver reflections, soft inner light and a subtle surface pulse |

Use custom URP shaders driven by the shared Palette. Keep solid bodies opaque and limit transparent materials to details that need them. Give terrain layered tones and rock texture. Use directional lighting and contact shadows up close, then strengthen the silhouette as details recede. Structures can unfold modules and animate parts independently. Experimental units may combine the techniques above.

### 3.7 Unit art preview

Provide a Unity editor preview scene independent of a running match. Use the spectator's visual definitions, shared Palette and motion states. Start with the three prototypes, then make every unit and structure available as its art is added. A public in-game gallery is a separate future option.

For Atlas, select **RTS Demo / Unit Art / Preview → Atlas T1**. The five-up view places Surveyor, Lobber, Linebacker, Skipper and Engineer in that order. Surveyor and Engineer use the normal spectator bindings. Lobber and Skipper use a separate art collection and Linebacker's display scale until they have catalog entries. The current review covers three mesh levels and the strategic icon. The table below describes the longer-term preview targets.

| Review task | Preview behavior |
| --- | --- |
| Inspect a model | Select a catalog entry, orbit and zoom, then change the lighting between dawn, noon and dusk. |
| Check fit | Overlay the [simulation footprint, body height and clearance](height-and-range.md#模拟尺寸与通行) for the selected unit. Show its reference height and applicable band. Keep these values read-only when editing the model. |
| Check motion | Play applicable idle, movement, turning, hit reaction and destruction actions. Keep future action studies distinct from current match behavior. |
| Judge recognition | Switch seat colors and monochrome. Compare two factions or two revisions side by side with matching camera, lighting and action timing. |
| Inspect detail | Force LOD0 through LOD3, then return to automatic selection. Show triangle counts and available rendering costs for the displayed assets. Identify missing measurements explicitly. Preview costs cannot establish 4v4 performance. |
| Iterate | Adjust a visual parameter, regenerate the preview and compare against the previous appearance. Check the side profile, silhouette and motion at the affected detail levels. |

Extract controls from the first three models after reviewing them. For example, Atlas reviewers may need chassis proportions, panel thickness and angle, part proportions, mechanical detail density, seat marking coverage or motion amplitude and speed. Offer only the controls that matter for the selected model. Cosmetic changes must leave Unit ID, gameplay dimensions, height band, clearance, movement speed and action timing unchanged.

## 4. `Strategic Zoom` & Intel Visual Language

### 4.1 Continuous observation

| Scale | What the observer should see |
| --- | --- |
| Unit detail | A perspective view near the ground, in flight or underwater, with readable side profiles and motion |
| Local engagement | Aircraft above land and water, visible arcs through depth, wakes and short-lived effects |
| Tactical | Formation, faction silhouette, seat ownership and terrain access take priority over ornament |
| Regional | Simplified silhouettes fade into symbols as vegetation and local effects recede |
| Full map | An orthographic overhead view of the entire playable area, strategic terrain, resources and legible tactical symbols |

Follow the interpolated 3D center of a visible unit. Smooth camera motion independently of cosmetic roll and vibration. Avoid clipping through terrain and buildings. Pull back continuously to frame the map, reducing the influence of target altitude. Release tracking smoothly on destruction or loss of authorized visibility. Never follow a hidden unit through a contact marker.

Choose mesh and effect detail per object using projected size. A nearby aircraft and distant ground units can use different levels in one frame. Skip fully hidden layers and refresh on reveal. Keep the current 62%–46% icon blend as a baseline for comparison. [ADR-0010](adr/0010-continuous-spectator-projection.md) fixes the projection endpoints. Tune the curve, blend thresholds and detail budgets in Unity.

| Level | Readable content |
| --- | --- |
| LOD0 | Close-up geometry, articulated parts, detailed materials and fine motion |
| LOD1 | Simplified 3D model, primary actions and local effects |
| LOD2 | Three-dimensional tactical silhouette with essential faction cues |
| LOD3 | Strategic symbol and permitted intel |

Blend transitions and use different entry and exit thresholds to prevent rapid toggling. Tune geometry budgets and projected-size thresholds with the three prototypes. Keep the same action and effect attachment through a transition.

**B3 exception to the [ADR-0007](adr/0007-spectator-interpolation-over-fixed-simulation-ticks.md) crossfade.** [#66](https://github.com/QzKING2023/RTS_Demo/issues/66) requires a single visible target and pick identity throughout the transition. A displaced icon can sit several slots away from the model, so fading both together would show two targets. Models with registered detail sets, currently Linebacker, Surveyor, Engineer, Dart and Lobe Guard, switch exclusively to the symbol below 40 projected pixels and return to the silhouette at 48 pixels. Full map always uses symbols. Other units and buildings retain the existing crossfade. See the [calibration frames](replays/b3/linebacker.md).

- **Strategic Theater View** — Tactical symbols encode the following attributes.
  1. **Outer Shape (`Combat Domain` / `Tactical Role`)**:
     - `Air`: Swept delta chevron (`▲`)
     - `Submerged`: Inverted keel triangle below waterline bar (`▼`)
     - `Land` / `Sea Surface`:
       - Frontline Combat / Mobile Raid / Heavy Breacher / Anti-Sub: Crisp square/hex hull (`■`)
       - Ranged Support: `45°` diamond (`◆`)
       - Recon Sensor: Circle (`●`)
       - AA Interceptor: Horizontal crossbar inside frame (`▬`)
       - `Core Base` / `Planetary Fortress` / `Core Radar Facility` / `Prime Core` / `Mother-Mass`: Crowned star / double-ring emblem (`★`)
       - `Prime Seed` / `Prime Conduit` (`218 / 219` unrooted core delivery pods): Faceted seed-diamond enclosing an unlit core ring (`◈`), upgrading to `★` only when rooting completes
       - Uprooted crawling Amalgam organs (`334–351`): Retain their organ role frame with a forward locomotion chevron tick while crawling, locking back to a static installation frame once rooted
       - `Nutrient Vesicle` (`313` non-controllable logistics glob): Compact `50%`-scale resource bead dot (`•`) along active logistics corridors, excluded from combat army badges so theater formations stay uncluttered
  2. **Fill & Outline**: Seat color fill + `1.6 px` `#090D14` border.
  3. **Bottom `Tech Tier` Marks**: `1`, `2`, or `3` crisp `#FFFFFF` pips for `T1`, `T2`, `T3`; full-width `#FFFFFF` bottom bar + inner core ring for `Experimental`.
  4. **Height Band** for identified Air and Submerged units. Distinguish low from high flight and shallow from deep submergence without reusing seat color, changing the domain silhouette or obscuring the tier marks.
  5. **Faction** through the edge treatment of each identified symbol. Preserve the shared base shape and use squared chamfers for Atlas, acute facets for Lattice and rounded lobes for Amalgam. Check all three in monochrome at actual display size.

When a visually identified Atlas core is airborne, keep its core identity legible alongside its air domain and height band. An unidentified contact must not disclose core status. Enemy observers receive no last-core marker or hidden core totals across Atlas, Lattice or Amalgam. See [ADR-0011](adr/0011-team-view-information-boundary.md), [ADR-0025](adr/0025-lattice-multi-core-topology-and-optical-cloak.md) and [ADR-0026](adr/0026-amalgam-voluntary-tiering-vesicle-logistics-and-evolution.md).

Up close, show height through placement, parallax and shadows on the receiving surface. At tactical distance use lightweight side marks and vertical guides. Retain the side mark at full map. Keep vertically aligned symbols separately readable without moving the underlying units. Unit details report Combat Domain, the assigned band where applicable and current Simulation Height. A bank, bob or camera movement cannot change the readout. Allow height aids to be hidden and suppress them in clean view. Unidentified contacts reveal neither band nor height, including through guide length or placement.

### 4.2 Three Intel States

Start in omniscient view. During a live match, a team view exposes only that team's information. Apply the same permissions to world rendering, camera behavior, HUD, charts, ledger, AI events and location links. Hide enemy production, economy and decision details, including totals that reveal them indirectly. Restore the full record for post-match analysis.

Under [Atlas Q308](gameplay/atlas.md#挂件与敌方情报), an optically identified enemy Universal Factory shows its installed gantry and visible retooling motion. During retooling, keep the old gantry readable and use a neutral motion that conceals the next type. Only reveal the new gantry once installed and under optical observation. Keep the product, queue, progress ring, percentages and energy warnings private. A change of product on the same gantry must not trigger a visible gantry swap. Once optical contact ends, stop updating the gantry even if a radar or sonar track continues.

Under [ADR-0011](adr/0011-team-view-information-boundary.md), apply matching optical boundaries to Lattice and Amalgam: an optically identified enemy `208 War-Gate` reveals its Land versus Water structural variant, completed tier rings and `Disconnected` dark-grey state while hiding its interior warp-wireframe product, queue and `BP` multiplier; Lattice `Optical Cloak` / `233 Veil` shrouded units and Amalgam stealth predators / rooted `334–336` ambush pods completely cull all meshes, shadows, wakes, ripples and veil rings for enemy observers outside `≤4.5` proximity (showing only standard anonymous radar or sonar contacts when tracked) until weapon fire/work (`2.0 s` reveal) or frame 1 of Amalgam's `0.7 s` boiling uncloak wind-up; Amalgam bio-vein guide threads clip cleanly at the enemy optical vision boundary so they never point through fog toward an unobserved `Mother-Mass`.

- **`Optical Vision`** — Visible model or exact tactical role and tier symbol with seat identity.
- **`Radar Contact`** (`Land` / `Sea Surface` / `Air` without optical identification) uses a hollow square and a horizontal velocity vector.
- **`Sonar Contact`** (`Submerged` & `Sea Surface` via hydrophone): Expanding `#38BDF8` concentric acoustic pulse ring + small center diamond.

Under the [combat domain and intel rules](gameplay/domains-intel.md#发现与识别), both signals report combat domain, horizontal position and horizontal velocity. A surface target detected by both sensors counts once. Hide live unit identity, seat, faction, tier, health, height band and exact height until optical identification. Show any previous identification separately with its observation time.

With no contact, hide the target entirely. A [historical observation](gameplay/domains-intel.md#接触变化) may focus the camera on its recorded position only. On any change of observer or identification, suppress unauthorized shadows, trails, wakes and persistent traces immediately. Diving towards a sonar contact must reveal neither a model nor its depth. Even friendly shot paths and effects must conceal hidden impact points and unobserved results under [ADR-0022](adr/0022-contact-targeting-and-hidden-height.md). Switching from omniscient view must also clear unauthorized event focus and cached readouts.

---

### 4.3 Visual prototype checks

Before producing the full roster, build these three T1 land units in Unity. Each fills the Frontline Combat role, so differences in tier and role cannot give away faction identity.

| Faction | Unit and catalog ID | What to look for |
| --- | --- | --- |
| Atlas | Linebacker (111) | A heavy chassis settles after a turn while articulated parts move independently. |
| Lattice | Dart (214) | A hovering body glides as facets align and light gathers for a brief beam. |
| Amalgam | Lobe Guard (311) | The leading edge spreads before the body follows. Watch the outline change as a spore separates. |

For each unit, show movement, turning, attacking, reacting to a hit and destruction. Watch the same action up close and while zooming through the detail transitions. Use the [blind review](#44-clean-view-and-faction-recognition) to check recognition in motion.

Keep live matches faithful to current combat rules. Use separate animation studies for future mechanics. In particular, demonstrate an Amalgam limb extending, striking and retracting in the study. Melee will require proximity in a later combat specification. The study must never suggest a melee hit during a live ranged attack.

Use the [interactive study](../prototype/strategic-zoom/index.html) for visual reference. Press **5** to watch the Amalgam outline stretch, separate and flow together, then **G** for monochrome. The repeating merge is an animation study only. Press **1** and check consecutive Atlas emissions from the side and above. Freeze each first frame to check the active tip, flash and trail after a change in orientation or model scale. Repeat these checks in Unity with interpolated poses and during LOD changes.

Use one representative unit per faction, a structure, a ramp, a wooded cliff and a shoreline. Record the same sequence from ground level, aircraft follow and full map.

1. Pass an aircraft above a land unit and then a ship. Check vertical separation, surface shadows and continuous arc visibility from the side. Orbit and zoom out without a focus jump or duplicate symbols.
2. Check silhouettes in monochrome, then restore seat colors. Verify that vegetation leaves the ramp readable and contact-only targets reveal no model, shadow or trail.
   Check vertically aligned units at tactical distance and on the full map. Confirm that both bands are distinguishable, that tier marks stay readable and that losing identification removes every height cue.
3. Compare fixed views and continuous zoom against matched [performance samples](performance-evidence.md). Include dense Lattice, low-angle long views and the 3,600 / 6,000 / 10,000 stress tiers. Record frame P95/P99, presentation CPU time and GPU time where available. Report unavailable counters explicitly. Check identical match state across camera paths within the same build.

The existing overhead measurements establish a baseline. They do not establish performance for the new views.

### 4.4 Clean view and faction recognition

The [comparison guide](replays/comparison/README.md) covers the editor preview, Spectator keys, capture commands and blind scoring. Both controls work separately or together and preserve camera controls, pause, speed changes and the selected observer's intel limits.

- **H** hides the HUD and all auxiliary overlays, including names, badges, tactical symbols and faction identifiers.
- **G** replaces seat colors with one common identification color across units and effects. Desaturating different colors alone would leave brightness clues.

For the blind review, introduce the three factions briefly. Show six clips with **H** and **G** active, one close and one tactical view for each pairing (Atlas–Lattice, Atlas–Amalgam, Lattice–Amalgam). Each clip should show a local engagement where units are still visible. Ask the viewer to identify both sides and explain what movement or action gave each away.

Record correct identifications and the viewer's explanations separately. The initial target is both sides correct in at least five of six clips, with recognizable cues the viewer can describe. Review the target after the first session. A prepared set of clips alone does not establish a pass.

### 4.5 Camera controls and following

Start in Free Orbit. Orbit any battlefield point or identifiable object. Free Flight allows independent translation, ascent, descent and first-person viewing within the map. In either mode, respect the terrain, buildings, map bounds and observer intel. Scale the closest distance to the subject so an ordinary unit can fill most of the view without the camera entering its model. Allow low angles that show aircraft undersides, ship profiles, cliff faces and the scale of an Experimental unit.

| Input | Spectator action |
| --- | --- |
| Click | Select an identifiable unit or structure for observation |
| Double-click | Focus and follow the selected object in any combat domain |
| Left drag | Orbit the focus, including during follow |
| Right or middle drag | Pan and release follow |
| Wheel | Zoom continuously between detail and the full map |
| WASD | Pan or move in Free Flight |
| Esc | Release follow |
| Space | Pause or resume the match |

Free Follow tracks position while the viewer chooses the angle and distance. Chase Follow eases behind and above the direction of travel, filtering out roll and vibration. Aircraft default to Chase Follow and other objects to Free Follow. Allow switching and manual orbit in either mode.

When zooming out, gradually reduce the target's influence on framing. Reversing before the full map is displayed returns to the target if it remains identifiable. Once the full map is displayed, scrolling in over terrain or water releases follow and zooms toward the pointer. Scrolling over the HUD or map margins leaves follow intact. Panning, choosing another object, destruction or losing identification cancels the previous follow, even at full map. Release camera motion smoothly without sampling any newly hidden position. Radar and sonar contacts alone never authorize a follow.

**Underwater observation.** Allow a continuous passage through the water surface to explore the seabed or follow an identified submerged unit. Use light attenuation, underwater fog and suspended particles to convey depth. Keep the waterline and seabed readable from both sides. Entering the water grants no additional vision.

**Later work.** Director Mode will select viewpoints around match events and yield to manual input. Spec B provides the camera controls it will use. Automatic event selection and editing belong to a separate specification.

### 4.6 Spec B frame-time targets

Use frame P95 on the reference machine. Report views and workloads separately. Apply the [benchmark budget check](benchmark.md#benchmark-budget-check) before planning or running measurements.

| View or workload | Frame P95 | Interpretation |
| --- | ---: | --- |
| Normal 4v4 with at least 3,000 mobile units | ≤16.67 ms | Spec B delivery requirement |
| Near-ground close-up and aircraft follow | ≤16.67 ms each | Spec B delivery requirement |
| Full-map view | ≤8.33 ms | High-performance goal |
| Standard synthetic 3,600 at 1× | ≤8.33 ms | Existing stress target |
| Synthetic 6,000 at 1× | ≤16.67 ms | Existing stress target |
| Synthetic 10,000 at 1× | ≤33.33 ms | Challenge target |

Keep existing benchmark verdicts, P99 checks, speed checks and legacy release thresholds intact. Report the new Spec B requirements alongside them. Overhead results alone cannot establish close-up or aircraft-follow performance.
---

## 5. Spectator HUD & Collapsible Analytics Layout (`16:10` & `16:9`)

Keep the central battleground unobstructed at both `2560×1600` (`16:10`) and `2560×1440` (`16:9`). The full data descriptions below apply to omniscient viewing and post-match review. In live team views, [observer permissions](#42-three-intel-states) also govern the UI.

1. **Top-Center Tug-of-War Header (`min-width: 680 px`, `height: 53 px`)**:
   - Left/Right: Team Alpha vs Team Bravo surviving core count (`4/4`), active mobile unit count, and aggregate `Mass/s` income, underlined by a live two-color tug-of-war ratio bar (`#00E5FF` vs `#FF6D00`).
   - Under [Q250](gameplay/atlas.md#核心建筑与席位存亡), [Q444](gameplay/lattice.md) and [Q453](gameplay/amalgam.md), a single seat of any faction may own several surviving cores (`Core Structures`, `Prime Cores`, or `Mother-Masses`). The example `4/4` reports surviving seats per team and sets no maximum on per-seat core count. A single core loss alone does not imply a seat elimination. Apply the same observer restrictions to any aggregate.
   - Center: Match clock (`MM:SS`), simulation speed controls (`0.5× / 1× / 2× / 4× / Pause`), `⚙ Matchmaker / Batch Runner` modal toggle, and `📊 Analytics (Tab)` drawer toggle.
2. **Dual-Wing 8-Seat Stack (Left Wing = Team Alpha Seats 1–4; Right Wing = Team Bravo Seats 5–8; `width: 244 px`)**:
   - Each card carries a `4 px` left seat-color bar, monochrome-readable faction geometric badge, seat title, `T1..EXP` badge, `Mass` storage bar + `±M/s` net rate, `Energy` storage bar + `±E/s` net rate (`Amalgam` displays aggregate `Mother-Mass` biomass reserve + in-transit/retained flux instead of Energy), and a single-line faction status readout (e.g. Lattice active `BP` supply/load, Amalgam surviving `Mother-Mass` count).
   - **Anomaly States**: `Stall` highlights card border `#FFC400` with `0.9 Hz` pulsing alert text; `Disconnected` / `Degeneration` surface compact faction badges; `Assassination` dims card to `40%` alpha grayscale while surviving teammates remain active.
3. **Top-Right Performance Telemetry Pill (PRD #22)**:
   - Always-accessible compact monospace readout: `Frame ms` (with `P95 <= 33.3 ms` indicator), `Sim ECS ms`, `Active Mobile Units`, and `Peak In-Flight Projectiles`.
4. **Collapsible Bottom Analytics & Post-Match Drawer (`Tab` shortcut, `height: 248 px`, nestled between wings at `left/right: 268 px`)**:
   - Collapsed state: Compact bottom-center pill showing the latest `Faction Doctrine` event (`▲ 📊 Analytics (Tab)`).
   - Expanded state (togglable anytime during live observation and **automatically opened upon team victory/defeat**):
     - **Time-Series Line Charts (`Painter2D`)**: Supports toggling between **Team Aggregate** (shaded area + `2.4 px` stroke) and **All 8 Seats** (`1.7 px` per-seat strokes), timeline event pins (major `Reclaim` / devour spikes, new `Prime Core` rooted, `Disconnected` cuts, `Mother-Mass` `Degeneration`, `Experimental` / `Bloom Titan` completions, `Assassination` eliminations), and mouse hover time-scrubbing crosshair.
     - **8-Seat Comparative Ledger Table**: Tabular side-by-side numeric comparison across all 8 seats.
     - **AI Faction Doctrine Stream**: Timestamped feed translating upper Strategic AI role requests into per-faction doctrine actions ([ADR-0003](adr/0003-two-tier-role-utility-ai-with-faction-doctrines.md)).
5. **Matchmaker & Batch Balance Modal (`⚙`)**:
   - Unified dark-slate modal configuring `1v1 / 2v2 / 3v3 / 4v4` seats, factions, teams, map seed, and multi-match batch run count, outputting per-match records and aggregate win-rate breakdowns separated by faction vs. spawn side.
