# Campaign (Strategic Layer) Design

Status: **First version.** This document describes the turn-based strategic layer that
surrounds the real-time battles. It is a target to build toward. The first playable iteration
is still the real-time sandbox (see [DESIGN.md](DESIGN.md)), but the battle layer is built from
the start so it can plug into this campaign. Items marked **Draft** are starting points to
refine; decisions are collected in section 14.

Inspiration: the strategic map, national production, and tech tree of grand strategy games
such as Hearts of Iron IV, but **much smaller and simpler**. A campaign is a **regional war in
a limited theater**, not a world war. Politics is light; industry, logistics, and technology
are where the depth is.

---

## 1. Core loop

A campaign is one regional war played over many turns on a 2D theater map. Between turns the
player fights real-time operations (battles) in regions they choose.

**Scale rule:** In a typical turn there is **one obvious primary move** for the player, plus
**2–3 other engagements or events** that are auto-resolved. The strategic layer should never
feel like managing dozens of fronts.

Each turn:

1. **Reports.** Results of last turn, intelligence on enemy moves, trade offers, events.
2. **Economy.** Set home production, research, and trade; manage theater regions.
3. **Military planning.** Move forces between theater regions; assign units and supplies to
   the next operation.
4. **Choose an operation.** Pick a region and an operation type (section 7). The player can
   fight it in real time or auto-resolve it.
5. **Resolve.** The player's operation is fought (or auto-resolved). The 2–3 other
   engagements and events of the turn are auto-resolved.
6. **Update.** Region control, damage, stockpiles, and casualties are applied. Other nations
   take their turns.

## 2. The theater map

- **A 2D map of ~25–40 regions:** enough for a main front plus a secondary front or coastal
  flank.
- **The theater may or may not include the warring nations' homelands.** Often the war is
  fought in a third region, with the main participants projecting force into it (see
  section 4).
- Each region has:
  - **Terrain type** (plains, industrial/mixed, hills, forest, desert, urban, coast, etc.),
    which also selects the battle-map biome.
  - **Natural resources:** deposits of crude oil, iron ore, copper, rare earths, and others, each with a size.
  - **Infrastructure:** road, rail, port, and airfield levels. These set how much supply can
    move through and into the region.
  - **Industry:** installed facilities (mines, refineries, steel mills, factories) with
    capacity levels.
  - **Population:** local manpower and some money, depending on who controls the region.
  - **Urbanization and fortification levels.**
  - **Owner and controller** (they differ when a region is occupied).
- **Presentation:** a clean, modern "command table" map. Regions are tinted by controller,
  with icons for resources, industry, and forces, and toggleable overlays for supply
  throughput, resources, front lines, and enemy intelligence. The map follows
  [STYLE_GUIDE.md](STYLE_GUIDE.md), section 16; everything around it follows the same interface rules as
  battles, in [UI_GUIDE.md](UI_GUIDE.md) (section 11 for this layer).

## 3. Nations and politics (simple)

Politics exists mainly to give the economy outside options.

- **Playable nations:** two in the first full campaign: the **US-inspired nation** and the
  **Chinese-inspired nation**, each with its own faction roster and tech tree. Both have
  invented names, flags, and insignia.
- **Other nations:** local nations of the theater, allies, and neutrals. Each has a relation
  score with the player. Local nations may fight using equipment bought from the major powers.
- **War structure: simple shifts.** The campaign sets who is at war at the start. During the
  campaign, neutrals can **join a side, stop or start trading, or allow and deny transit**,
  driven by events, war progress, and relations. No full diplomacy system.
- **Trade is the main political activity:**
  - **Buy and sell goods** (steel, fuel, ammunition, etc.) on a market.
  - **Trade agreements:** a recurring delivery of goods each turn in exchange for money or
    other goods.
  - **Arms purchases:** buy finished equipment (vehicles, aircraft, ammunition), delivered to
    the national pool. Purchased equipment can be a foreign design.
  - **Embargoes and blockades:** trade needs a route (shared border, sea lane, or air route),
    and routes can be cut by enemy action.
- **Money:** a national treasury, funded by the home economy, taxes in controlled regions,
  and exports; spent on trade and some construction. **Draft.**
- **Deliberately left out:** elections, ideologies, complex diplomacy, puppet states.

## 4. Economy: home and theater

The macro economy determines what is available to the player in each battle. It has two
parts.

### 4.1 Home economy (off-map)

- Each major nation has a **home economy that is not on the theater map**: its core industry,
  research, manpower, and money.
- The player develops it through menus: building and upgrading industry, assigning
  production lines, and funding research.
- It has its own base natural resources, but they are rarely enough on their own: theater
  resources and trade make up the difference.
- It can be affected indirectly: blockades and cut supply routes limit what reaches the
  theater, and events can raise or lower output. It is not attacked directly.

### 4.2 Theater economy (on-map)

- Captured or allied theater regions add **natural resources, local industry, forward
  production, and infrastructure** (ports, airfields, rail).
- Theater facilities can be built, damaged, captured, and destroyed in battles.

### 4.3 Shared rules

- **One shared goods list.** Both parts use the **same goods and recipes** as the battle
  layer (crude oil → fuel, iron ore → steel → parts, and so on), abstracted to per-turn
  throughput. The player learns one economy, not two.
- **Strategic-only resources:** Money, Manpower, Research points, and Reactor fuel (made
  only in home economies or bought through trade; needed for small modular reactors).
- **Production lines:** The player assigns factory capacity (home and theater) to equipment
  types (tanks, trucks, aircraft, ammunition). Output goes to the national stockpile and
  equipment pool.
- **Getting it to the theater:** Goods and equipment from home enter the theater through
  **entry regions**: ports, airfields, and border crossings. Each has a throughput limit set
  by its infrastructure and tech, reduced by damage, occupation, and blockades.
- **Inside the theater:** Goods move over the region network by road, rail, sea, and air,
  with throughput limits on each link. This decides how much supply reaches a battle.
- **Hurting the enemy economy:** Capturing resource regions and entry regions, destroying
  theater industry in raids, and cutting supply links weaken the enemy's future battles.

### 4.4 The energy transition

Battles start on diesel and can move toward electric vehicles, solar, and reactors through
the Energy tech branch ([DESIGN.md](DESIGN.md), section 8.5). On the strategic layer:

- **Fuel dependence:** Early in a campaign, fuel is the largest share of what must be shipped
  into the theater. Oil regions and refineries are top targets, and fuel shortages cripple
  operations.
- **Shifting value:** As forces electrify, demand moves from crude oil and fuel to copper,
  rare earths, and electronics. Which regions are worth fighting for changes over the course
  of a campaign.
- **Freed-up throughput:** Less fuel to ship means entry ports, airfields, and roads can carry
  more of everything else.
- **Lasting power:** Solar fields and reactors built in a theater region persist with the
  player's other structures, so a developed region can power and recharge forces without
  fuel imports.
- **Reactor fuel** becomes a small but strategic import, and a trade and blockade target.

## 5. Tech tree

- **One tree per playable nation**, sharing most structure but with faction-specific units
  and strengths.
- **Branches (Draft):** Armor; Artillery and Air Defense; Aviation; Autonomy and Drones;
  Networks and Electronic Warfare; Cyber; Logistics; Energy; Industry and Extraction. See
  [UNITS.md](UNITS.md), section 8.
- **Research points** come mainly from the home economy, plus some from trade and events, and
  are spent on technologies over several turns.
- **What technology does:**
  - Unlocks unit types and upgrades in battles, including aircraft.
  - Unlocks battle buildings and production recipes, or makes recipes more efficient.
  - Improves home and theater extraction and production.
  - Raises logistics throughput on both layers (better trucks, rail, airlift, port capacity).
  - Unlocks operation types (airborne insertion needs airlift; amphibious landing needs
    landing craft).
- **Designed for an AI-art budget:** Most technologies are stat upgrades or visual variants
  of existing models (add-on armor, new turret, new weapon pod). Whole new models are reserved
  for major unlocks.
- **Size (Draft):** ~60–100 technologies per nation in 3–4 tiers.

## 6. Air and naval power

- **In battles:** cargo helicopters, **fighters, ground-attack jets, drones, and the fight
  for air superiority** are part of real-time battles (details in [DESIGN.md](DESIGN.md) and
  [UNITS.md](UNITS.md)).
- **On the campaign map:** air superiority over a region carries into battles in it (for
  example, which side's jets can operate freely at the start). Strategic bombing of theater
  industry and airlift capacity are resolved on the campaign map.
- **Cyber operations** against enemy home production, trade, or theater infrastructure are
  also resolved on the campaign map ([UNITS.md](UNITS.md), section 4).
- **Naval forces are campaign-map only:** sea transport, blockades, and protecting sea lanes.
  Naval support in battles (e.g. for amphibious landings) is represented abstractly, such as
  off-map fire support or supply arrival rates, not with ships on the battle map.

## 7. Operations

The player chooses where to fight next. Which operations are available depends on the map
(adjacency, control), committed forces, logistics, and tech.

| Operation type | Starting situation | Supply in battle | Typical goal |
|---|---|---|---|
| **Buildup** (this is the sandbox) | Friendly region, little or no enemy contact | Full strategic supply via rail, road, and port | Build infrastructure, stockpiles, and forces for a later operation |
| **Offensive** | Staging area at the edge of an enemy region, launched from a friendly neighbor | Map-edge entry points fed by the staging region | Capture objectives and take control of the region |
| **Defense** | Your developed region under attack (can be forced on you by enemy moves) | Your existing infrastructure in the region | Hold key objectives for a set time or defeat the attack |
| **Amphibious landing** | Forces at sea, landing on a coast | By sea through captured beaches or ports | Secure a beachhead and a port |
| **Airborne insertion** | Small force dropped into an isolated area, no infrastructure | Air drops only, until an airfield or ground link is secured | Seize an airfield, bridge, or resource site |
| **Raid / sabotage** | Small strike force | Whatever it brings | Destroy specific industry or supply targets, then withdraw |

Each operation type defines its start state, entry points, supply channels, victory and
defeat conditions, any time limit, and retreat rules. More types can be added later.

## 8. From campaign to battle: the battle setup

When an operation starts, the campaign produces a **battle setup** that fully defines the
starting state of the real-time battle:

- **Map:** generated from the region's data (terrain type, urbanization, deposits, existing
  infrastructure and industry, roads and rail, coastline) with the region's fixed seed, plus
  any saved player-built structures (section 12).
- **Player forces:** the units the player committed from the national pool, with their tech
  upgrades, including any aircraft and the airfields they fly from.
- **Starting supplies:** goods the player allocated to the operation.
- **Strategic supply:** goods that keep arriving during the battle at **entry points** (rail
  head, port, airfield, map-edge road, drop zone). The rate is limited by strategic logistics
  throughput. This is how the home and theater economies feed a battle; local production in
  the battle supplements it.
- **Air situation:** which side holds air superiority at the start.
- **Available tech:** which units, buildings, and recipes the player can build in the battle.
- **Enemy:** forces, fortifications, and infrastructure in the region, and the enemy's own
  supply and reinforcement schedule.
- **Operation rules:** goals, time limits, and retreat options for this operation type.

## 9. From battle to campaign: the battle result

When the battle ends, it produces a **battle result** that the campaign applies:

- **Region control:** captured, held, or lost.
- **Surviving units** return to the national pool; damaged units cost goods to repair.
- **Leftover goods** stay in the region as a stockpile or return to the national stockpile.
- **Infrastructure and industry** built or destroyed in the battle update the region, and
  player-built structures are saved for the next battle there.
- **Captured** equipment and resources.
- **Casualties** reduce manpower.

## 10. Auto-resolve

- All engagements the player doesn't fight are resolved by a simple combat model that uses
  force strength, supply, terrain, fortification, air superiority, and tech.
- The player can auto-resolve their own operations to skip routine ones.
- Auto-resolve must roughly agree with what happens when the same battle is fought in real
  time, so neither choice is always better. Its losses are fitted to clashes on open ground in the real
  battle; what it can't cover yet is listed in [PHASE4.md](PHASE4.md), Phase 4C.

## 11. Opponents

- **Strategic AI:** Other nations take turns: production, research, trade, and attacks.
  Turn-based AI is much simpler to build than real-time AI.
- **Battle AI:** one AI commander that builds a real base, runs production chains and convoys, and fights
  under the player's rules. It follows prepared build orders and gets a small rescue if its economy
  stalls. Raiding its supply lines works because it depends on them. Design:
  [AI_OPPONENT.md](AI_OPPONENT.md). It is built first for even, base-against-base battles; the campaign
  later sets its starting base, goods and supply from the enemy's strategic strength, and adds the other
  operation types.

## 12. Persistence of battle maps (hybrid)

When the player returns to a region:

- **Terrain** is regenerated from the region's fixed seed, so the geography is always the same.
- **Player-built structures** (buildings, roads, depots, fortifications) are **saved exactly**
  and restored, minus anything destroyed or captured since.
- **Everything else** (neutral buildings, the enemy's facilities, scattered props) is
  regenerated from the region's current infrastructure and industry levels.

## 13. Campaign structure

- **Player nation:** chosen at the start: the US-inspired or the Chinese-inspired nation.
- **Starting world:** one handcrafted theater first. Generated theaters are added once the
  systems are proven.
- **Length:** ~30–50 operations per campaign, with battles of 30–90 minutes (roughly 20–60
  hours per campaign).
- **Turn length:** two weeks per turn, so a campaign covers roughly one to two years.
- **Victory and defeat:** win by holding most of the theater's key regions for several turns, or by
  driving the enemy's war support to zero; lose the same way.
- **War support:** a value for each major nation. It falls with casualties, lost regions and shortages
  at home, and rises with victories. The figures are in [PHASE4.md](PHASE4.md) until they are tuned.

## 14. Decisions log

| Question | Decision |
|---|---|
| Strategic scale | A regional war in a limited theater; much smaller and simpler than Hearts of Iron IV |
| Theater map size | ~25–40 regions |
| Moves per turn | Usually one obvious primary operation, plus 2–3 auto-resolved engagements or events |
| Homelands | May or may not be in the theater; each major nation has an off-map home economy |
| Player nation | Choice of nation; two playable at first (US-inspired, Chinese-inspired) |
| Campaign start | Handcrafted theater first; generated theaters later |
| Campaign length | ~30–50 operations, 30–90 minute battles |
| Battle-map persistence | Hybrid: seeded terrain, player-built structures saved exactly, the rest regenerated |
| Battle AI | One AI commander with a real but simplified economy ([AI_OPPONENT.md](AI_OPPONENT.md)); replaces the earlier plan of an abstracted economy first |
| Air and naval scope | Cargo helicopters, fighters, ground-attack jets, drones, and air superiority in battles; navies on the campaign map only |
| War structure | Simple shifts: fixed starting sides; neutrals can join, change trade, or deny transit |
| Turn length | Two weeks |
| Victory and defeat | Hold most key regions for several turns, or drive the enemy's war support to zero |
| Local nations | Own regions, trade, allow or deny transit, can join a side through events, and defend themselves; they never attack |
| Nations in the prototype | Both playable, with the existing vehicles, one shared tech tree and a few nation bonuses; separate rosters and trees in Phase 6 |

## 15. Remaining open questions

None. The first four (turn length, victory and defeat, local nations, war support) were settled on
2026-12-21 and are in section 14.
