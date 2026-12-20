# Design Document

Working title: LogRTS (placeholder)

A single-player, modern-military real-time strategy game for one player on one Windows PC.
The pace is slower than classic RTS games, and the focus is on a deep supply, production,
and logistics system. The look is a clean, modernized take on early-2000s 3D RTS games:
readable silhouettes, stylized PBR materials, strong effects, and no hyper-realism.

Status: pre-production. This document records the decisions made so far. Anything marked
**Draft** is a starting point for discussion, not a commitment.

---

## 1. Scope and constraints

| Area | Decision |
|---|---|
| Players | Single player only. No multiplayer, no networking, no lockstep determinism required. |
| Platform | Windows only, tuned for one machine. No Mac or Linux builds. |
| Target hardware | Upper-mid NVIDIA GPU (~12 GB VRAM). CPU, RAM, and monitor details to be recorded once development starts on the target PC. |
| Development setup | Claude Code running on the target Windows PC, so builds can be launched, screenshotted, and profiled directly. |
| Art and audio | AI-generated or royalty-free/CC0 only. No hand-made art. |
| Asset budget | Up to ~$30/month for hosted generation tools during asset-heavy phases; $0 otherwise. |
| Player's art role | Light Blender work is OK (~10–15 minutes per unit, following a checklist), mainly separating turrets and barrels. |

## 2. Engine and technology

- **Engine:** Godot 4.8 (.NET edition), MIT license.
- **Language:** C# for gameplay and simulation. GDScript only where it is clearly simpler (editor tools, small glue).
- **Renderer:** Forward+ on Direct3D 12 (Godot's Windows default since 4.6). HDR output (Godot 4.7+) if the monitor supports it.
- **Physics:** Jolt (Godot default). Used sparingly; unit movement is handled by the simulation, not physics.
- **Simulation architecture:** Plain, data-oriented C# simulation running at a fixed tick, separate from Godot's scene tree. Godot nodes are a view of the simulation, not the source of truth. This keeps 500–1,000 units affordable and makes pause, speed changes, and save/load straightforward.
- **Rendering at scale:** Instanced rendering (MultiMesh) for vehicles and common props; lower-detail models at distance.
- **Pathfinding:** Flow fields for groups, with local avoidance. Road network as a separate graph for convoys.
- **Data-driven balance:** Units, buildings, recipes, and costs live in data files that can be edited without touching code.

### Candidate libraries (verify Godot 4.8 compatibility before adopting)

| Library | License | Use |
|---|---|---|
| Terrain3D | MIT | Terrain editing and rendering |
| godot-open-rts | MIT | Reference only: selection, commands, minimap patterns |
| LimboAI | MIT | Behavior trees / state machines for raids and, later, the AI opponent |
| GdUnit4 | MIT | Automated tests |

## 3. Game modes

1. **Sandbox / economy builder (first).** Build and run the economy with low or tunable enemy pressure. Combat still exists so that field supply matters: scripted raids on convoys and depots, enemy outposts to clear, and neutral targets.
2. **Later, not ruled out:** scripted scenarios, then skirmish against a computer opponent. The economy should stay "legible to code" so an AI can eventually play it.

## 4. Setting and factions

- **Setting:** Modern military, with nations inspired by real-world militaries.
- **Names and insignia:** Invented nation names, flags, and insignia that are recognizably *inspired by* real militaries, rather than real ones. Units and factions are original, not copies of any existing game's roster.
- **First playable version:** One faction, mirrored for the enemy, inspired by the modern US military. A second, asymmetric faction comes later.
- **First map setting:** Industrial / mixed: plains with towns, rail yards, and old factories.
- **Visual direction:** See [STYLE_GUIDE.md](STYLE_GUIDE.md).

## 5. Pacing

- Slower default speed than classic RTS games.
- **Active pause:** orders can be given while paused.
- **Adjustable game speed** at any time (target range roughly 0.5× to 3×).

## 6. Economy and logistics

### 6.1 Logistics model: mixed

- **Inside a base:** Abstract flow. Buildings connected to a base network exchange goods automatically, limited by throughput and storage.
- **Between bases and to the front:** Visible convoys (trucks first; trains or other transport later) travel along player-built roads. Convoys can be raided, escorted, and rerouted.
- **Forward depots** store goods near the front and act as resupply points.

### 6.2 Field supply: ammo and fuel

- Combat units carry limited **ammunition** and **fuel**.
- Out of ammo: the unit cannot fire (or fires at reduced effect; to be tuned).
- Out of fuel: the unit moves slowly or stops (to be tuned).
- Units resupply at depots or from supply trucks.
- Cutting enemy supply lines, and protecting your own, is a core part of play.

### 6.3 Production chains: medium depth (3–4 steps, ~8–12 goods)

**Draft** chain:

| Input(s) | Building | Output |
|---|---|---|
| (extraction) | Oil well | Crude oil |
| (extraction) | Iron mine | Iron ore |
| (extraction) | Copper mine | Copper |
| Crude oil | Refinery | Fuel, Chemicals |
| Iron ore | Steel mill | Steel |
| Steel | Machine shop | Parts |
| Copper | Electronics plant | Electronics |
| Chemicals | Chemical plant | Explosives |
| Steel + Explosives | Munitions factory | Ammunition |

- **Power** is a grid resource (generated by power plants, consumed by most buildings), not a carried good.
- **Example unit cost (draft):** a tank costs Steel + Parts + Electronics to build, and uses Fuel and Ammunition in the field.

Open questions: whether manpower/recruits are a resource; storage limits per building; how much of the chain the player micromanages versus automates.

## 7. Scale and performance targets

- **Unit count:** 500–1,000 units on the map in a large late-game situation, counting both sides and logistics vehicles.
- **Frame rate:** Smooth on the target PC at the monitor's native resolution (exact target to be set once hardware is recorded).
- A placeholder-unit stress test is part of Phase 1, before any final art exists.

## 8. Art and audio pipeline

### 8.1 3D models

1. Concept image in one consistent style (style guide + prompt library).
2. Image-to-3D with a hosted generator (Tripo or Meshy as primary). TRELLIS.2 locally as a backup.
3. Automated Blender cleanup script: reduce polygons, generate lower-detail versions, fix scale, orientation and pivots, export glTF.
4. Manual step (player, ~10–15 min): separate turrets and barrels on vehicles.
5. Import into Godot through a **shared unit shader** (unified palette, team color, edge wear, damage) to keep every asset consistent.
6. Build icons rendered automatically from the in-game models with fixed lighting.

### 8.2 Free / CC0 sources

- **Textures, skies, props:** Poly Haven, ambientCG (CC0).
- **UI and placeholders:** Kenney, Quaternius, KayKit (CC0).
- **Infantry animation:** Mixamo (free, royalty-free use), plus text-to-motion tools to fill gaps.
- **Fonts:** Google Fonts (OFL).

### 8.3 Audio

- **Weapons, explosions, engines:** Recorded royalty-free libraries first (Sonniss GDC bundles, CC0 Freesound), AI generation to fill gaps.
- **Sound effects (AI):** ElevenLabs Sound Effects (hosted) or local open models.
- **Voices (unit responses, base announcer):** Original synthetic voices only (no cloning real people), via local TTS (Kokoro, Chatterbox) or a hosted voice designer. A radio filter hides synthesis artifacts.
- **UI sounds:** Procedurally generated.
- **Music:** Hosted AI music generator for background tracks.

## 9. Development phases

| Phase | Goal | Done when |
|---|---|---|
| 0. Design | Decisions, economy spec, art style guide | This document plus a style guide exist |
| 1. Gray-box prototype | Camera, terrain, roads, building placement, economy simulation, in-base flow and convoys, pause and speed controls | A 1,000-unit placeholder stress test runs smoothly on the target PC |
| 2. Asset pipeline test | 3 vehicles, 2 buildings, ~20 sounds taken fully into the game | Go/no-go decision on AI art quality |
| 3. Sandbox slice | Full production chain, forward depots, ammo and fuel use, raids and outposts | A satisfying sandbox session can be played start to finish |
| 4. Content and polish | Full roster, effects, audio, UI polish | The one-faction sandbox feels finished |
| 5. Later | Second faction, scenarios, skirmish AI, save/load, options | — |

## 10. Known risks

1. **Computer opponent:** an AI that can run this economy well is the hardest programming problem. Deferred by starting with the sandbox.
2. **Art consistency** across many AI-generated assets. Mitigated by the style guide, the shared unit shader, and the pipeline test in Phase 2.
3. **Infantry animation** quality. Mitigated by Mixamo and by keeping infantry small on screen.
4. **Feedback loop:** the developer cannot see or hear the game in real time; the player is art director and playtester, with screenshots and logs as the shared language.
