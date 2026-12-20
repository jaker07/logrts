# Campaign (Strategic Layer) Design

Status: **Draft.** This document describes the turn-based strategic layer that surrounds the
real-time battles. It is a target to build toward. The first playable iteration is still the
real-time sandbox (see [DESIGN.md](DESIGN.md)), but the battle layer is built from the start
so it can plug into this campaign.

Inspiration: the strategic map, national production, and tech tree of grand strategy games
such as Hearts of Iron IV, made much simpler. Politics is light; industry, logistics, and
technology are deep.

---

## 1. Core loop

A campaign is one long war played over many turns on a 2D strategic map. Between turns the
player fights real-time operations (battles) in regions they choose.

Each turn:

1. **Reports.** Results of last turn, intelligence on enemy moves, trade offers, events.
2. **Economy.** Set national production, research, and trade.
3. **Military planning.** Move and allocate forces between regions; assign units and supplies
   to operations.
4. **Choose an operation.** Pick a region and an operation type (section 6). The player can
   fight it in real time or auto-resolve it.
5. **Resolve.** The player's operation is fought (or auto-resolved). All other engagements
   on the map are auto-resolved.
6. **Update.** Region control, damage, stockpiles, and casualties are applied. Other nations
   take their turns.

## 2. Strategic map

- A **2D map divided into regions** (provinces). Region count: **Open** (draft: ~60–150).
- Each region has:
  - **Terrain type** (plains, industrial/mixed, hills, forest, desert, urban, coast, etc.),
    which also selects the battle-map biome.
  - **Natural resources:** deposits of crude oil, iron ore, copper, and others, each with a size.
  - **Infrastructure:** road, rail, port, and airfield levels. These set how much supply can
    move through and into the region.
  - **Industry:** installed facilities (mines, refineries, steel mills, factories) with
    capacity levels.
  - **Population:** provides manpower and some research and money.
  - **Urbanization and fortification levels.**
  - **Owner and controller** (they differ when a region is occupied).
- **Presentation:** a clean, modern "command table" map. Regions are tinted by controller,
  with icons for resources, industry, and forces, and toggleable overlays for supply
  throughput, resources, front lines, and enemy intelligence. See the style guide.

## 3. Nations and politics (simple)

Politics exists mainly to give the economy outside options.

- **Nations:** the player, enemies, allies, and neutrals. Each has a relation score with the
  player. War and alliances are mostly fixed by the campaign setup in the first version.
- **Trade is the main political activity:**
  - **Buy and sell goods** (steel, fuel, ammunition, etc.) on a market.
  - **Trade agreements:** a recurring delivery of goods each turn in exchange for money or
    other goods.
  - **Arms purchases:** buy finished equipment (vehicles, aircraft, ammunition), delivered to
    the national pool. Purchased equipment can be a foreign design.
  - **Embargoes and blockades:** trade needs a route (shared border, sea lane, or air route),
    and routes can be cut by enemy action.
- **Money:** a national treasury, funded by taxes and exports, spent on trade and some
  construction. **Draft.**
- **Deliberately left out:** elections, ideologies, complex diplomacy, puppet states.

## 4. Macro economy

The macro economy determines what is available to the player in each battle. It is driven by
the regions the player controls and by the tech tree.

- **One shared goods list.** The macro economy uses the **same goods and recipes** as the
  battle layer (crude oil → fuel, iron ore → steel → parts, and so on), abstracted to
  per-turn throughput. The player learns one economy, not two.
- **Strategic-only resources:** Money, Manpower, and Research points.
- **Extraction:** Regions with deposits produce raw resources once extraction facilities are
  built there. Capacity depends on deposit size, facility level, and tech.
- **National industry:** Facilities in controlled regions turn raw resources into goods and
  equipment. Capacity is built over several turns and can be damaged or captured.
- **Production lines:** The player assigns factory capacity to equipment types (tanks,
  trucks, artillery, ammunition). Output goes to the national stockpile and equipment pool.
- **Strategic logistics:** Goods and equipment travel over the region network by road, rail,
  sea, and air. Each link has a throughput limit set by infrastructure and tech. Damage,
  occupation, and blockades reduce it. This decides how much supply can reach a battle.
- **Hurting the enemy economy:** Capturing resource regions, destroying industry in raids,
  and cutting supply links weaken the enemy's future battles.

## 5. Tech tree

- **Branches (Draft):** Armor; Infantry and Support; Artillery and Air Defense; Aviation;
  Logistics; Industry and Extraction; Electronics and Command.
- **Research points** come from research facilities, population, and some trade, and are
  spent on technologies over several turns.
- **What technology does:**
  - Unlocks unit types and upgrades in battles.
  - Unlocks battle buildings and production recipes, or makes recipes more efficient.
  - Improves macro extraction and production.
  - Raises logistics throughput on both layers (better trucks, rail, airlift).
  - Unlocks operation types (airborne insertion needs airlift; amphibious landing needs
    landing craft).
- **Designed for an AI-art budget:** Most technologies are stat upgrades or visual variants
  of existing models (add-on armor, new turret, new weapon pod). Whole new models are reserved
  for major unlocks.
- **Size (Draft):** ~60–100 technologies in 3–4 tiers.

## 6. Operations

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

## 7. From campaign to battle: the battle setup

When an operation starts, the campaign produces a **battle setup** that fully defines the
starting state of the real-time battle:

- **Map:** generated from the region's data (terrain type, urbanization, deposits, existing
  infrastructure and industry, roads and rail, coastline) with a stored seed, so the same
  region always produces the same basic geography.
- **Player forces:** the units the player committed from the national pool, with their tech
  upgrades.
- **Starting supplies:** goods the player allocated to the operation.
- **Strategic supply:** goods that keep arriving during the battle at **entry points** (rail
  head, port, airfield, map-edge road, drop zone). The rate is limited by strategic logistics
  throughput. This is how the national economy feeds a battle; local production in the battle
  supplements it.
- **Available tech:** which units, buildings, and recipes the player can build in the battle.
- **Enemy:** forces, fortifications, and infrastructure in the region, and the enemy's own
  strategic supply rate.
- **Operation rules:** goals, time limits, and retreat options for this operation type.

## 8. From battle to campaign: the battle result

When the battle ends, it produces a **battle result** that the campaign applies:

- **Region control:** captured, held, or lost.
- **Surviving units** return to the national pool; damaged units cost goods to repair.
- **Leftover goods** stay in the region as a stockpile or return to the national stockpile.
- **Infrastructure and industry** built or destroyed in the battle update the region.
- **Captured** equipment and resources.
- **Casualties** reduce manpower.

## 9. Auto-resolve

- All engagements the player doesn't fight are resolved by a simple combat model that uses
  force strength, supply, terrain, fortification, and tech.
- The player can auto-resolve their own operations to skip routine ones.
- Auto-resolve must roughly agree with what happens when the same battle is fought in real
  time, so neither choice is always better. It will be calibrated against real-time results.

## 10. Opponents

- **Strategic AI:** Other nations take turns: production, research, trade, and attacks.
  Turn-based AI is much simpler to build than real-time AI.
- **Battle AI (recommended approach):** Enemies in battles are run by a "commander" AI with
  an **abstracted economy**. It receives reinforcements and supplies on a schedule set by its
  strategic strength and the battle map's infrastructure, instead of running full production
  chains itself. Its units still use ammo and fuel and depend on its depots and convoys, so
  raiding its supply lines still works. This is far simpler than an AI that plays the full
  economy, and it fits the operation types, which are rarely symmetric.

## 11. Campaign structure

**Open** (draft in parentheses):

- **World:** fictional world, real-world geography with invented nations, or one fictional
  theater (draft: one fictional theater at continental scale).
- **Player nation:** always the US-inspired nation, or a choice of nations (draft: always the
  US-inspired nation at first).
- **Start:** handcrafted or generated for each campaign (draft: handcrafted first).
- **Length:** number of turns and operations, and typical battle length (draft: ~30–50
  operations per campaign, battles of 30–90 minutes).
- **Victory and defeat:** (draft: win by capturing the enemy's key regions or forcing a
  surrender; lose if the capital falls or war support collapses).

## 12. Persistence of battle maps

**Open.** When the player returns to a region, how much of the previous battle is remembered?

- **Abstract (simplest):** Regions store infrastructure and industry levels. The map
  generator rebuilds a plausible layout from those levels.
- **Exact:** The full battle map state is saved per region and reloaded. Bases built in a
  buildup operation appear exactly as left. Larger saves, more complex.
- **Hybrid (draft recommendation):** The terrain comes from the region's seed; buildings and
  roads the player placed are saved exactly; everything else is regenerated from levels.

## 13. Open questions

1. World type and scale (section 11).
2. Player nation: fixed or chosen.
3. Handcrafted or generated campaign starts.
4. Campaign length and typical battle length.
5. Battles per turn: one player-led operation per turn (draft) or several.
6. Battle-map persistence (section 12).
7. Battle AI: abstracted commander economy (draft) or full symmetric economy.
8. Air and naval scope: draft is helicopters and some aircraft in battles; naval forces and
   strategic bombing abstracted on the campaign map only.
9. War structure: one war with fixed sides, or dynamic diplomacy with nations joining and
   leaving.
