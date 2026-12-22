# Art and Audio Style Guide

Status: **First version.** This guide is the rulebook every generated asset is checked
against. Its job is consistency: AI tools can make any single asset look good, but only
shared rules make sixty assets look like one game. Values marked "draft" (such as goods
icons) are starting points to refine once they're seen in-game.

---

## 1. Visual pillars

1. **Readable first.** At the default camera height, the player must tell unit type, owner,
   and state (damaged, out of supply, carrying cargo) at a glance. Detail that doesn't help
   that is noise.
2. **Clean, modern, slightly stylized.** Physically based materials and modern lighting,
   but simplified surfaces, chunky silhouettes, and exaggerated proportions. Think
   "premium toy model under good lighting," not photoreal and not cartoon. This is for units
   and buildings. **The landscape aims to look real** (section 10).
3. **Logistics you can see.** Goods, convoys, forward operating bases, and supply state are visible in the
   world, not just in menus. A player should be able to read the economy by looking at
   the map.
4. **One shared finish.** Every unit and building goes through the same shader, palette,
   and wear treatment, whatever tool generated it.

## 2. Camera and scale

- **Default camera:** Perspective, pitched ~55° down, narrow-ish field of view (~35–40°)
  to keep a near-isometric feel. Rotation allowed; zoom from close inspection to a wide
  strategic view.
- **Design for the default height.** Assets are judged at default zoom first, close zoom second.
- **World units:** 1 Godot unit = 1 meter.
- **Exaggerated scale for readability** (relative to real-world sizes):

| Category | Scale vs. real life |
|---|---|
| Small drones | ~3–4× (must read at default zoom) |
| Ground robots and large drones | ~1.25× |
| Vehicles | ~1.9× (1.25× as modeled, then drawn at 1.5×) |
| Aircraft | ~1.0–1.2× |
| Buildings | ~0.75× |
| Props (crates, barrels) | ~1.25× |

- **Silhouettes:** Every unit must be identifiable from its silhouette alone at default
  zoom. Exaggerate the defining feature (long gun, tall mast, wide tracks, big cargo bed).

## 3. Faction design language

**First faction:** A well-equipped, combined-arms force **inspired by the modern US
military**. It uses an invented nation name, flag, and insignia, and original unit
designs, not real vehicles and not copies of any existing game's roster.

- **Shapes:** Angular, faceted armor; flat slab-sided turrets; flat planes with clean
  bevels; boxy modular add-on armor.
- **Fleet character:** Heavy tracked armor alongside many wheeled vehicles (8×8 armored
  carriers, blast-resistant patrol trucks) and a large, prominent logistics fleet (heavy
  cargo trucks, fuel tankers, recovery vehicles). Aircraft and large drones later.
- **Details:** Visible stowage (crates, jerry cans, tarps), antennas, remote weapon
  stations, smoke launchers. Few, larger details, not many small ones.
- **Base paint:** Flat matte, single neutral tone (see palette). **No camouflage**, baked
  in or shader-applied; team-color panels carry the identity.
- **Markings:** Added in-engine as decals (insignia, unit numbers), never generated into textures.
- **Prompts never name real vehicles.** Describe the features wanted ("slab-sided turret,
  long smoothbore gun, wide tracks") so the designs stay original.

**Second faction (Draft):** A large, rapidly modernized force **inspired by the modern
Chinese military**, with an invented nation name, flag, and insignia, and original designs.
It must differ from the first faction in shape language first, color second.

- **Shapes:** Lower, wider hulls; wedge-shaped add-on armor on turret fronts; more sloped,
  smoothed surfaces than the first faction's flat slabs.
- **Fleet character:** A visible mix of generations: sleek new designs alongside older,
  rounder vehicles still in service. Strong emphasis on wheeled vehicles, rocket artillery,
  and air defense; many variants built on shared chassis (which also saves art work).
- **Details:** Integrated, tidier stowage than the first faction; prominent sensor masts and
  launcher boxes.
- **Base paint (Draft):** A cooler, darker green-gray `#5A6352`, so the two factions differ
  even before team color. Flat matte, no camouflage, same as the first faction.

Team colors mark **player vs. enemy**, not nation: whichever nation the player chooses is
blue. Nation identity comes from shape language, base paint, and insignia.

## 4. Color

### 4.1 Base palette (all owned units and buildings)

| Role | Color | Notes |
|---|---|---|
| Vehicle base paint | Desaturated olive-gray `#6B6E5A` (first faction) | Matte. Team color is applied separately. The second faction uses `#5A6352` (section 3). |
| Metal (bare, worn) | Steel gray `#8A8D91` | Edges and wear only. |
| Dark trim | Charcoal `#2E3033` | Tracks, tires, vents, gun barrels. |
| Building walls | Warm concrete `#B5AEA2` | Large flat areas. |
| Building roofs | Mid gray `#7C7F82` | Roofs read from above; keep them clean. |
| Hazard accents | Muted yellow `#C9A43A` | Sparingly: loading zones, cranes, hazard stripes. |

### 4.2 Team colors

On vehicles the team color is laid on at a little over half strength, so that paint and detail show
through it; buildings carry it in full. (Vehicles are also drawn 1.5 times their listed size.)

- Applied only through a **team mask** (roughly 15–20% of a unit's visible surface,
  favoring top-facing panels so it reads from above).
- **Player:** Bright blue `#2F80ED`. **Enemy:** Red `#E5484D`. Extra factions (later):
  Purple `#8E4EC6` and White `#F2F2F2`.
- Team colors are reserved: no other element in the world uses saturated blue or red. (The interface
  has a lighter alarm red of its own, see [UI_GUIDE.md](UI_GUIDE.md) section 4.)

### 4.3 Goods colors and icons

Each good has a color **and** a distinct icon shape. Never rely on color alone. The colors
appear on cargo crates and containers in the world and in the UI.

| Good | Color | Icon shape |
|---|---|---|
| Crude oil | Black-brown `#3B2F2A` | Droplet |
| Fuel | Amber `#F2A93B` | Jerry can |
| Chemicals | Lime green `#9ACD32` | Flask |
| Iron ore | Rust `#9C5B3C` | Rock chunk |
| Steel | Cool gray `#9FB3C8` | I-beam |
| Parts | Bronze `#B08D57` | Gear |
| Copper | Copper `#C97B4A` | Coil |
| Rare earths | Dusty pink `#D4A5A5` | Crystal |
| Electronics | Teal `#22B8B0` | Chip |
| Explosives | Orange `#E86A33` | Burst |
| Ammunition | Olive with brass `#7A7A3A` | Shell |
| Strike drones | Graphite `#4A5560` | Quadcopter |
| Power (grid, not cargo) | Electric yellow `#F5E050` | Lightning bolt |

## 5. Materials and the shared unit shader

All units and buildings use one Godot shader. Generated textures are inputs to it, not the
final look.

- **Inputs:** Generated base color (desaturated and value-normalized on import), plus a
  combined occlusion/roughness/metallic map where available.
- **The shader adds:** Team color via mask; palette tinting toward the base palette;
  edge wear (curvature-based); dust/dirt toward the bottom; damage (scorching and sparks
  by health); "out of supply" and selection highlights. (No camouflage; see section 3.)
- **Surface rules:** Mostly matte (roughness 0.6–0.85). Metal only on worn edges, barrels,
  and machinery. No glossy plastic look. No mirror-like surfaces except glass, used sparingly.

## 6. Technical asset specs

### 6.1 Triangle and texture budgets (target 500–1,000 units on screen)

| Category | Full detail (LOD0) | LOD1 | LOD2 | Texture size |
|---|---|---|---|---|
| Small drone | 300–800 | ~40% | icon/impostor | 256 |
| Ground robot | 1,500–3,000 | ~40% | ~15% | 512–1024 |
| Light vehicle / truck | 4,000–8,000 | ~40% | ~15% | 1024 |
| Tank / heavy vehicle | 6,000–12,000 | ~40% | ~15% | 1024 |
| Aircraft and large drones | 5,000–10,000 | ~40% | ~15% | 1024 |
| Building | 10,000–30,000 | ~40% | ~15% | 2048 |
| Small prop | 200–1,500 | — | — | 256–512 (prefer shared atlas) |

### 6.2 Orientation, pivots, and parts

- **Format:** glTF binary (`.glb`).
- **Forward:** −Z (Godot's forward). Up: +Y.
- **Root pivot:** ground level, center of the footprint.
- **Vehicles are split into parts:** `hull`, `turret` (pivot at turret ring center),
  `barrel` (pivot at trunnion), plus wheels/tracks where animated.
- **Sockets** (empty nodes): `muzzle_0..n`, `exhaust_0..n`, `cargo_0..n`,
  `smoke_0..n` (damage smoke), `hit_0..n` (impact points), `rotor_0..n`.
- **Team mask:** Vertex color or a mask texture channel, as the pipeline settles.

### 6.3 File naming

`<category>_<name>[_<part>]_lod<N>.glb`, lowercase with underscores.
Examples: `veh_mbt_heavy_lod0.glb`, `bld_steel_mill_lod1.glb`, `drn_recon_quad_lod0.glb`.

## 7. Buildings

- **Read from above.** Roofs carry identity: rooftop machinery, tanks, chimneys, solar,
  helipads, and color-coded loading bays.
- **Function is visible.** A refinery looks like it processes oil (tanks, pipes, flare
  stack); a steel mill has a furnace glow and smoke; a forward operating base shows stacked goods.
- **Input/output points** are marked with painted bays in the good's color so the player
  can see where trucks load and unload.
- **Construction states:** Scaffold/frame → partially built → complete, driven by a shader
  "build-up" effect, so the generator only needs the finished model.
- **Damage states:** Shader-driven (scorch, smoke, sparks, fire sockets), plus a rubble
  model for destroyed buildings (one generic rubble set per footprint size).

## 8. Logistics readability

- **Trucks and convoys** visibly carry cargo: crates, containers, or tanks colored by the
  good they carry. Empty trucks look empty.
- **Forward operating bases** show stockpile levels physically (stacks grow and shrink).
- **Roads** are clean and clearly distinct from terrain.
- **Unit status:** Nothing shows over a healthy, supplied vehicle. A bordered health bar
  (green, then yellow at half, red at a quarter) appears above it for one second after it is
  hit. Below half health the bar stays up, under the vehicle. Fuel and ammunition have no
  bars: a gas pump or ammunition badge appears above the vehicle, yellow below 25% and red
  when empty. A launch vehicle's drones count as its ammunition. Enemy units show health
  only, and buildings follow the same health rule.
- **Electric vehicles** (later): show a charge bar in the power color (electric yellow) instead of a fuel bar.
- **Logistics overlay** (toggle): dims the world and shows supply flows as animated
  lines, base ranges, convoy routes, and shortages as pulsing icons.

## 9. Near-future systems readability

- **Drones:** Small drones are scaled up (section 2), carry a team-colored light or marker,
  and are always shown with a clear icon at strategic zoom. Swarms read as a group with a
  count, not as hundreds of specks.
- **Control network:** In the network overlay, coverage is a soft team-tinted area with thin
  animated links between nodes. Units outside coverage show a small "no link" icon.
- **Jamming:** Visible in the world as a subtle distortion/static bubble at its edge;
  strongly highlighted in the network overlay.
- **Emitters:** Units that are transmitting show a faint pulsing ring; silent units don't.
  Detected enemy emitters are marked with a distinct triangulation icon.
- **Cyber:** Shown as glitch effects on affected units and buildings (flicker, scan lines,
  corrupted icons) and in the interface, not as physical models.
- **Lasers:** Thin, bright, brief beams with a heat shimmer at the target; never a
  continuous sci-fi beam.

### 9.1 Energy

- **Drive variants read at a glance:** Diesel vehicles have exhaust stacks and a faint
  exhaust haze when moving. Electric variants of the same models have no exhaust, visible
  battery pods, and a small charging port light. Hybrids keep a smaller exhaust.
- **Diesel generators:** Compact, boxy, with visible exhaust smoke and heat shimmer.
- **Tactical solar:** Neat rows of dark blue-black panels on low frames, with team-colored
  frame edges and a battery storage container. They should look clean and fragile.
- **Small modular reactors:** Containerized modules with cooling fins and a compact
  containment unit; clean, industrial, high-tech. No cartoon radiation symbols; a small,
  sober hazard marking at most.
- **Reactor hazard zone:** When a reactor is destroyed, the area around it gets a faint,
  pulsing amber-tinted boundary and light haze, plus a clear warning icon. It must read as a
  no-go area at a glance without looking like a nuclear explosion.
- **Charging stations:** Simple bays with cables and a lit status panel in the power color.
- **Power overlay:** Shows generation and consumption per source and highlights fuel-burning
  buildings, so the player can see their fuel dependence.

## 10. Terrain and environment

**The landscape should look realistic**, like good aerial photography of real countryside,
not a model-railway layout. The benchmark for realism and detail in the terrain and natural
elements is the look of *Wargame: Red Dragon* (the level of quality only: no art, maps or other
content is copied from it). This covers ground, water, trees, roads, relief, sky and haze.
Units and buildings stay slightly stylized and must still stand out from it.

- **Vegetation has leaves.** Trees and bushes have textured, ragged crowns and real bark, in
  several shapes, sizes and shades. No faceted blobs or smooth cones.
- **Ground has detail and land use:** fields with visible furrows and edges, meadow, scrub,
  worn tracks, stones and tufts. No large patches of one flat color.
- **Water looks like water:** ripples, sky reflection, clear shallows, deeper color midstream,
  and irregular banks.
- **Relief is visible:** rolling ground, river valleys and embankments, not a flat board.
- **Light has depth:** a sky that lights the scene, soft shadows, and haze with distance.
- **Roads and bridges** show wear: shoulders, wheel tracks, joints, rust and stains.

- **Materials:** CC0 PBR sets (Poly Haven, ambientCG), tinted toward a shared palette. The sets in
  use are listed in `game/assets/textures/SOURCES.md`.
- **First biome: industrial / mixed.** Open plains and fields broken up by small towns,
  rail yards, and old, disused factories. Ground tones are muted greens, dry grass, and
  gray-brown earth; built-up areas are faded concrete, rust, and dark asphalt.
- **Keep the busy setting readable.** This biome has a lot of man-made clutter, so:
  - Environment structures are **more desaturated and darker** than player buildings.
  - **Neutral structures never use** team colors, goods-color loading bays, or clean
    concrete; they look weathered, rusted, and abandoned. Player buildings always look new
    and maintained.
  - Open ground stays open: clutter concentrates in towns and industrial zones, leaving
    clear lanes for convoys and armies.
  - Rail yards and old factories are scenery for now; their look should leave room for
    rail logistics later.
- **Units stay readable against it:** the landscape keeps natural, muted colors and never uses
  saturated blue or red.
- **Vegetation and props** are sparse enough not to hide units; trees thin out or fade near
  the cursor if they block the view.

## 11. Lighting and post-processing

- **Sun:** Warm, mid-afternoon key light (~45° elevation) with soft shadows; cool sky fill.
- **Tonemapping:** AgX (or ACES if it reads better), modest contrast.
- **Effects:** Mild ambient occlusion; light bloom only on genuine emitters (muzzle flashes,
  fires, lights); light atmospheric haze at distance. No heavy lens effects, no chromatic
  aberration, no film grain.
- **Time of day and weather:** Later. The first build uses one fixed lighting setup.

## 12. Visual effects

- **Style:** Stylized-real: punchy, fast, readable, slightly oversized.
- **Explosions:** Bright flash → fireball → dark smoke column, size scaled to the weapon.
- **Muzzle flashes and tracers:** Clearly visible at default zoom; tracers in a neutral
  warm white, not team-colored.
- **Drone strikes:** Small, sharp explosions with a distinct high-pitched dive cue, so they
  are readable apart from artillery.
- **Persistent effects:** Scorch decals, tread marks, wrecked drones, and smoke from damaged
  buildings, all fading over time.
- **Budget:** Effects must stay cheap at 500–1,000 units: pooled particles, short lifetimes,
  low-detail versions at distance.

## 13. User interface

The rules for the interface of both layers are in [UI_GUIDE.md](UI_GUIDE.md): layout, colors, type,
icons, components, states, tooltips, questions and input. In short: white icons on dark translucent
strips without frames, corner brackets around things to choose, amber for what is on or selected,
pictures before words, and only the actions that apply now.

## 14. Generation prompts

### 13.1 Concept image template (units)

> Concept render of a [unit description], modern military vehicle, three-quarter
> top-down view of the front and left side, full object visible and centered, chunky readable silhouette, slightly
> exaggerated proportions, clean stylized PBR materials, flat matte olive-gray paint,
> subtle edge wear, few large details, neutral light-gray studio background, soft even
> lighting, no strong shadows, no text, no logos, no insignia, no camouflage pattern,
> no people.

### 13.2 Concept image template (buildings)

> Concept render of a [building description], modern military-industrial building,
> three-quarter top-down view, full building visible and centered on a flat square base,
> function clearly visible from above, chunky miniature model look for a strategy game,
> only a few oversized simple structures with thick shapes, open space between them,
> clean stylized PBR materials, warm concrete walls, plain gray roofs, muted colors,
> neutral light-gray background, soft even lighting, no thin pipes, no lattice towers,
> no railings, no fences, no trees, no grass, no red, no blue, no text, no logos,
> no people, no vehicles.

The building description has to be chunky too: name a few big things ("two large fat
storage tanks", "one thick pipe run", "a stout solid flare stack") and no fine detail.
Thin parts break up or vanish when the image becomes a 3D model, and busy layouts don't
read at default zoom. Red and blue are excluded because they are the team colors.

`tools/assets/manifest.json` holds the templates and descriptions the scripts actually
send. Change them together with this section.

### 13.3 Rules for every generation

- **Neutral, even lighting and a plain background.** Image-to-3D tools bake shadows into
  textures otherwise.
- **Front, side, and back views** of the same design if the 3D tool accepts multiple images.
- **Style anchors:** The first three approved concepts become "golden references" and are
  supplied as style references for every later generation.
- **No text, insignia, or camo** in generated images; markings come from in-engine decals.

### 13.4 Review checklist (before an asset enters the game)

- [ ] Identifiable by silhouette at default zoom
- [ ] Matches the golden references in shape language and detail density
- [ ] No baked lighting, text, insignia, or camo in the texture
- [ ] Within triangle and texture budget; LODs generated
- [ ] Correct scale, forward axis, and pivots; parts split and sockets placed
- [ ] Team mask reads clearly from above
- [ ] Looks right in-game next to existing assets (screenshot comparison)

### 13.5 Notes from the Phase 2 test

**Refinery:** the chunky prompt worked; it reads as a refinery at default zoom.

**Forward operating base:** kept in the game, but redo it when model generation resumes. Its
description was:

> forward operating base with a low open-fronted storage shed, a row of large cargo
> containers, a few big stacked crates, an open loading yard and a short solid radio mast

What was wrong with the result:

- Smeared, streaked textures, worst on the containers and crates.
- A dark triangle on the shed roof, already present in the generated model.
- The whole shed roof became team color, which dominates the building.

Ideas for the next attempt (untested): break up the shed roof with a few large pieces of
rooftop machinery, so team color covers less of it; pick fewer, larger containers; compare
several concepts and check the raw model's textures before cleanup.

**All buildings:** they came out pale and gray against the terrain. The game darkens them
in the shader, but warmer concept images would help more.

## 15. Audio direction

- **Overall:** Punchy and clear, mid-heavy, nothing shrill. Gameplay sounds must cut
  through during big battles; the economy should sound busy but calm.
- **Weapons and explosions:** Recorded royalty-free sources first. Each sound has 3–5
  variations with slight pitch and volume randomization. Distance and occlusion filtering
  in-engine.
- **Vehicles:** Engine loops that change with speed; distinct tones per vehicle class.
  Diesel vehicles rumble; electric variants have a quieter motor whine and tire and track
  noise, which makes an electrified force audibly different. Diesel generators have a
  steady, heavy drone; reactors a low, clean hum.
- **Industry:** Quiet ambient loops per building type (furnace roar, pumps, conveyor
  clatter) that layer into a recognizable "base hum."
- **Voices:** Original synthetic voices only, processed through a radio filter (band-pass,
  light distortion, squelch at start/end). Short, functional unit acknowledgments; a calm,
  clear base announcer for alerts such as "Convoy under attack" or "Low on ammunition."
  The lines are in `game/data/voices.json`; add a role or line there and run `tools/assets/make_voices.py`.
  An alert with no recording falls back to the alert tone.
- **Drones:** The buzz of small drones is the signature sound of the battlefield, with
  distinct tones for recon, strike, and swarm drones.
- **Jamming and cyber:** Radio voices audibly break up (static, dropouts) when a unit is
  jammed or out of network. Cyber operations have short digital glitch sounds.
- **UI:** Soft, short, tonal clicks and confirmations; distinct alert sounds for shortages
  versus attacks.
- **Music:** Modern hybrid orchestral/electronic, low intensity during building, rising
  in combat (adaptive music is built). Music sits well below effects in the mix.
  The score follows how often the player is attacked (see DESIGN.md section 11.3): calm and quiet with no contact,
  urgent and louder under sustained attack. Add tracks by fetching them with `fetch_sounds.py get ID music_calm --music`.

## 16. Strategic map and 2D art

- **Look:** A clean, modern "command table" map: a muted, slightly stylized relief map
  (terrain shading, coastlines, rivers, major cities, rail lines), never photographic
  satellite imagery.
- **Regions:** Tinted by controller with semi-transparent fills; crisp borders; front lines
  drawn as a bold, animated edge. Player nation in the team blue, enemies in red, allies and
  neutrals in muted, desaturated tones so the war reads first.
- **Interface:** The same as in battle: theme, components, colors, font and rules, from
  [UI_GUIDE.md](UI_GUIDE.md); its section 11 covers the strategic layer.
- **Icons:** The same set of solid silhouettes as the battle UI. Resource and goods icons match
  section 4.3 exactly, so the two layers feel like one game.
- **Overlays:** Toggleable map modes (supply throughput, resources, industry, front lines,
  intelligence) that recolor the map rather than piling icons on top of it.
- **Forces on the map:** Clean counters or small unit silhouettes, not 3D models.
- **Flags and insignia:** Invented, simple, bold designs (2–3 colors, one emblem) generated
  as vector-friendly images and redrawn as SVG where possible.
- **Tech tree:** Each technology gets a small illustration in one consistent treatment (for
  example, a monochrome blueprint-style render of the unit or facility on a dark panel), shown
  inside the bracketed slots of the interface.
- **Portraits and event images (if used):** One consistent painted style, desaturated, with
  original faces only (no likenesses of real people).

## 17. Decisions log

| Question | Decision |
|---|---|
| First faction's inspiration | Modern US military (invented nation, original designs) |
| First biome | Industrial / mixed: plains, towns, rail yards, old factories |
| Team colors | Blue (player) vs. red (enemy) |
| Camouflage | None: flat matte paint plus team-color panels |
| Second faction's inspiration | Modern Chinese military (invented nation, original designs) |
| Interface | White icons on dark translucent strips, amber accent, build and fight modes; one style for both layers ([UI_GUIDE.md](UI_GUIDE.md)) |
| Dismounted troops | None; no infantry models or animation needed |
