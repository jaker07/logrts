# Design Document

Working title: LogRTS (placeholder)

A single-player, modern-military strategy game for one player on one Windows PC. Real-time
battles are fought inside a turn-based strategic campaign. The real-time pace is slower than
classic RTS games, and the focus on both layers is a deep supply, production, and logistics
system. The look is a clean, modernized take on early-2000s 3D RTS games: readable
silhouettes, stylized PBR materials, strong effects, and no hyper-realism.

Status (2026-12-23): Phases 1 to 5 are built, and Phase 5 waits for its playtest; see section 12. This document records the decisions made so far. Anything marked
**Draft** is a starting point for discussion, not a commitment.

---

## 1. Game structure

The game has two layers:

- **Strategic layer (turn-based):** a regional war on a 2D theater map of ~25–40 regions,
  an off-map home economy plus captured theater regions, a tech tree, and simple politics
  focused on trade. Usually one obvious primary move per turn. The player chooses where to
  fight next. Full design: [CAMPAIGN.md](CAMPAIGN.md).
- **Battle layer (real-time):** 3D RTS operations in a single region, with in-battle
  production chains, logistics, and field supply. Described in this document.

The layers connect through two documents:

- **Battle setup (campaign → battle):** the map, forces, supplies, strategic supply rate at
  entry points, available tech, enemy forces, and operation rules.
- **Battle result (battle → campaign):** region control, surviving units, leftover goods,
  infrastructure built or destroyed, captures, and casualties.

The first playable iteration was the real-time sandbox. The two layers are now joined for the player's
attacks, raids and defenses; how much crosses over so far is in [CAMPAIGN.md](CAMPAIGN.md), sections 8 to 10.

## 2. Scope and constraints

| Area | Decision |
|---|---|
| Players | Single player only. No multiplayer, no networking, no lockstep determinism required. |
| Platform | Windows only, tuned for one machine. No Mac or Linux builds. |
| Target hardware | NVIDIA GeForce RTX 4070, Intel Core i5-8600K (6 cores), 40 GB RAM, 2560×1440 monitor at 60 Hz. |
| Development setup | Claude Code running on the target Windows PC, so builds can be launched, screenshotted, and profiled directly. |
| Art and audio | AI-generated or royalty-free/CC0 only. No hand-made art. |
| Asset budget | Up to ~$30/month for hosted generation tools during asset-heavy phases; $0 otherwise. |
| Player's art role | Light Blender work is OK (~10–15 minutes per unit, following a checklist), mainly separating turrets and barrels. |

## 3. Engine and technology

- **Engine:** Godot 4.8 (.NET edition), MIT license.
- **Language:** C# for gameplay and simulation. GDScript only where it is clearly simpler (editor tools, small glue).
- **Renderer:** Forward+ on Direct3D 12 (Godot's Windows default since 4.6). HDR output (Godot 4.7+) if the monitor supports it.
- **Physics:** Jolt (Godot default). Used sparingly; unit movement is handled by the simulation, not physics.
- **Simulation architecture:** Plain, data-oriented C# simulation running at a fixed tick, separate from Godot's scene tree. Godot nodes are a view of the simulation, not the source of truth. This keeps 500–1,000 units affordable and makes pause, speed changes, and save/load straightforward.
- **Rendering at scale:** Instanced rendering (MultiMesh) for vehicles and common props; lower-detail models at distance.
- **Pathfinding:** Flow fields for groups, with local avoidance. Road network as a separate graph for convoys.
- **Data-driven balance:** Units, buildings, recipes, and costs live in data files that can be edited without touching code.
- **Strategic layer:** Built in the same Godot project. The 2D map and its menus use Godot's 2D and UI tools; the strategic simulation is plain C# that can run headless.

### Architecture rules that build toward the campaign

These applied from the first prototype and still do:

1. **Battles start from a battle setup and end with a battle result.** The sandbox loads a
   battle setup file (hand-written at first) rather than hard-coding its start. When a
   battle ends, it writes a battle result.
2. **One shared data model.** Goods, recipes, unit types, buildings, and tech effects are
   defined once in data files and read by both layers.
3. **Tech applies through modifiers.** Unit and building stats are base values plus
   modifiers, so tech upgrades never require duplicate unit definitions.
4. **Battle maps are generated.** Battle maps are produced by a seeded generator from region
   data (terrain type, urbanization, deposits, infrastructure), not built by hand (see
   section 10).
5. **Everything serializes.** Battle state and campaign state can be saved and loaded from
   the start; save/load is not a late feature.
6. **Energy is data.** Each vehicle type declares its drive (diesel, hybrid, or electric) and
   each building its power source, so the energy transition adds variants, not new code paths.
7. **Simulations run headless.** Both simulations can run without graphics, so balance can
   be tested by running many simulated turns and battles automatically.

### Candidate libraries (verify Godot 4.8 compatibility before adopting)

| Library | License | Use |
|---|---|---|
| Terrain3D | MIT | Terrain editing and rendering |
| godot-open-rts | MIT | Reference only: selection, commands, minimap patterns |
| GdUnit4 | MIT | Automated tests |

## 4. Game modes

1. **Sandbox / economy builder (first).** Build and run the economy with low or tunable enemy pressure. Combat still exists so that field supply matters: raids on convoys and forward operating bases (scripted at first, now by the computer opponent in base-against-base battles), enemy outposts to clear, and neutral targets. In the campaign a buildup has no battle of its own so far.
2. **Campaign (the main mode; playable).** The turn-based strategic war with real-time operations; see [CAMPAIGN.md](CAMPAIGN.md).
3. **Custom battle.** One operation played on its own: a region of the theater, offensive or raid, attacking or defending, the size of both armies, supply, technology and the enemy's level. Built: it is a campaign state made for the choice and stopped at that battle, so the setup comes from the campaign's own code; only the supply is set directly (a third of the usual, the usual, or half as much again, whatever the region's links), and there are no stocks to take it from. A region without a land neighbor can't be chosen.

The campaign requires an enemy that can fight in battles: an AI commander that builds a real base, pays real costs and knows only what its side has seen. It is built ([AI_OPPONENT.md](AI_OPPONENT.md)) for an even battle, base against base, and also plays the enemy in campaign battles.

## 5. Setting and factions

- **Setting:** Modern military, with nations inspired by real-world militaries.
- **Names and insignia:** Invented nation names, flags, and insignia that are recognizably *inspired by* real militaries, rather than real ones. Units and factions are original, not copies of any existing game's roster.
- **First playable version:** One faction, mirrored for the enemy, inspired by the modern US military.
- **Second faction:** Inspired by the modern Chinese military. It arrives with the campaign, because both factions are playable.
- **Playable nations:** The player chooses a nation at the start of a campaign. The first full campaign offers two: the US-inspired and the Chinese-inspired nation, each with its own roster and tech tree.
- **Purchased equipment:** Arms bought from other nations can be foreign designs. At first these reuse existing faction rosters.
- **First map setting:** Industrial / mixed: plains with towns, rail yards, and old factories. This becomes the first of several region terrain types.
- **Units:** Near-future forces with no dismounted troops: crewed vehicles, ground robots, drones, aircraft, electronic warfare, and cyber. Full roster and rules: [UNITS.md](UNITS.md).
- **Visual direction:** See [STYLE_GUIDE.md](STYLE_GUIDE.md).

## 6. Pacing

- Slower default speed than classic RTS games.
- **Active pause:** orders can be given while paused.
- **Adjustable game speed** at any time (target range roughly 0.5× to 3×).

## 7. Air power

- **Crewed aircraft:** cargo helicopters, fighters, and ground-attack jets. There is no attack helicopter; drones and jets cover that role.
- **Cargo helicopters** are based on the battle map at helipads and carry light cargo, which makes them part of the logistics system (e.g. supplying isolated positions).
- **Fighters and ground-attack jets** fly sorties from airfields, either on the battle map (built or captured) or off-map air bases provided by the campaign. They take off, carry out a mission, and return to rearm and refuel, so each sortie consumes fuel and ammunition at its airfield.
- **Air superiority** is a contested value over the battle map, set at the start by the campaign and changed by fighters and air defenses during the battle. It decides how freely each side's jets, helicopters, and large drones can operate.
- **Air defense:** anti-aircraft guns and missile launchers, as units and buildings.
- **Control (Draft):** Fixed-wing aircraft are given missions (patrol an area, strike a target, escort) rather than micromanaged, which suits the slower pace.
- **Scale (Draft):** roughly 20–60 aircraft and large drones active in a large battle.
- **Drones:** Air and ground drones, the control network, electronic warfare, and cyber are defined in [UNITS.md](UNITS.md).

## 8. Economy and logistics

### 8.1 Logistics model: mixed

- **Stocks and prices:** a stock is shown rounded down, so "8" means 8 can be paid, and a price is payable as soon as the stock reaches it (`StockMath`, a tiny tolerance for float error). A stock never goes below zero.
- **A line that loses vehicles** (deleted, a place removed, its base gone) frees them. Those with nothing to do drive home to the nearest base, where any line can take them; loaded ones keep their load until then.
- **Inside a base:** Abstract flow. Buildings connected to a base network exchange goods automatically, limited by throughput and storage.
- **Between bases and to the front:** Visible convoys (trucks first; trains or other transport later) travel along player-built roads. Convoys can be raided, escorted, and rerouted.
- **Forward operating bases** store goods near the front and act as resupply points.

### 8.2 Field supply: ammo, fuel, and charge

- Combat units carry limited **ammunition** and **fuel**, or **charge** for battery-electric vehicles (section 8.5).
- Out of ammo: the unit cannot fire (or fires at reduced effect; to be tuned).
- Out of fuel or charge: the unit crawls, so a mistake is recoverable (the share of normal speed is in `rules.json`).
- Vehicles within a headquarters' or forward operating base's base radius refuel from its stock; docked trucks refuel
  where they are docked. An enemy without a commander (sandbox, skirmish) uses no fuel.
- Units resupply at forward operating bases or from supply trucks, or recharge at charging stations or from battery carrier trucks.
- **Company vehicles fetch supplies and repairs themselves** from a tanker, supply truck or Field Maintenance Vehicle that stands with their company (within
  400 m): below 50% of fuel, ammunition or health, and in a fight (hit or fired in the last 10 seconds) below 25%, for health 35%. They drive there, wait
  their turn, get whatever else they are short of and go back to their place; the support vehicle stays where it is.
  - At most a quarter of the company is away at once, and of its fighting vehicles a quarter too (but always one may go), counted until they are back.
    Those worst off go first.
  - Only from a company that stands still: never on a march, an attack-move or an attack. Any order ends the trip, and a vehicle that was ordered off one by
    itself isn't sent again until its company next moves or it is no longer short.
  - Nobody drives to a support vehicle that is empty, moving or away to refill. Then the company's supply line does it, as before.
  - Repairs only work out of the fight, so a vehicle goes to the far side of the maintenance vehicle from the enemy, and only if no enemy in sight could shoot
    at it there (nor it at them). Otherwise it stays and fights. If the fight comes to it there, it goes back into line.
  - A tanker or supply truck serves everyone within 45 m who drops below 50%, on the move too. In a supply line's convoy nobody leaves their place: the
    support vehicle serves those in its reach on the way, and at a stop those waiting in the same building if that has none of the good. Only an empty
    Field Maintenance Vehicle leaves its convoy for a while, from an end of the line, to fill up elsewhere (section 8.3).
  The figures are in `rules.json`, `fetch`.
- **New vehicles are complete.** A full tank, ammunition and drones are part of building one, for both sides, and nothing is taken from the stock for them.
  What a tanker, supply truck or Field Maintenance Vehicle carries for others is cargo: it loads that from the stock, before it leaves for a rally point or a company.
  Vehicles a battle starts with, or that come with a force, are as their battle setup says.
- **Rally points.** Any building that makes vehicles can have one. New vehicles drive there; cargo trucks stay in the base, where supply lines take them from.
  - On the ground: the nearest place vehicles can stand. A place with no way to it from the building is refused.
  - On one of the side's own vehicles: it goes along with it. New vehicles are put in the company that vehicle is in when they come out, and drive to
    it. In no company, or in one with its full number of that type, they go there on their own.
  - When that vehicle is lost the nearest of its company takes its place. With nobody left the rally point is gone, and the player is told: new
    vehicles aren't sent one by one to where the others died.
- **A company on the move** keeps together, but always sets off at once: whoever is ahead drives at 40% of its speed while the others close up, and nobody waits for one that is
  wedged, out of fuel or charge, or more than 150 m behind the average. Only while some of it have stopped to fight do the others wait. Where there is no way to the place
  ordered, it goes as near as it can, and the player is told.
- **Formations.** Groups draw up in a block of ranks (the default), a road column, a defensive line or an attack wedge. The computer uses all four (`AI_OPPONENT.md`, section 9). A company
  keeps the one it was given, also in a save, and so do vehicles that join it.
  - **Column:** two abreast, or one with six vehicles or fewer; scouts lead, a fighting vehicle comes last. **Line:** staggered, the ends forward; its fighting vehicles take a
    wooded place within two cells, where they are harder to see. **Wedge:** the heaviest armor at the tip.
  - In line and wedge scouts stand at the ends; drone launchers stand behind the front, then command post and jammer, then everything that carries or repairs, never as wide as the front.
  - The player gives the middle, the facing and the spacing (1 to 3 times normal). A plain click keeps formation and spacing, and faces the way they arrive. A company that is drawn
    up and sent no more than 50 m moves as it stands.
  - A place on blocked ground, or across water from the others, is moved to the nearest free one. Vehicles of a kind share their places so that their ways don't cross.
  - On the way, line and wedge hold their places beside each other where there is room, and take the common way at bridges and between houses.
  - Several companies sent together draw up side by side, each in its own formation. A new formation is taken up at once by a company, and with the next order by vehicles in none.
- **Support vehicles keep out of fire,** on both sides. With an enemy in sight that has them in reach or nearly (40 m), or once hit, those standing, at work or in an attack-move
  drive behind the armed vehicles of their company as seen from the attacker (without a company, behind those nearby), 70 m out of every enemy's reach and no farther than that takes. After
  8 quiet seconds, and with no enemy seen near their place in the last minute, they go back to it, or on with the attack. An order comes first, and on a plain move they carry on.
- **Joining a company.** A vehicle put in a company by any means drives to it by itself, unless it is within 50 m of one of its vehicles already.
  - It heads for where most of the company is or is going, and is sent after it again when that moves. Those of a new company who stand apart go to
    where most of them are (each within 100 m of the next).
  - It drops the move or attack it was on, but finishes work first: building, being repaired, refilling, launching drones. Out of the network it sets off once it is back in it.
  - **An order given to it afterwards ends it.** An order to the whole company doesn't: one more than 250 m behind goes on, to where the others are
    headed now, and they don't wait for it. One closer goes along with them.
  - It moves plainly, shooting as it passes, and isn't sent to fetch supplies until it is there. The company's supply line may take it into a convoy on the way.
- **A suggested company.** With nothing selected, the free company card suggests one: 4 tanks, 3 armed robots, 2 recon vehicles, a command post, a tanker,
  a supply truck and a Field Maintenance Vehicle (figures in `rules.json`), as far as the free vehicles go, and to be adjusted within a company's limits.
  - Free: in no company, not hauling, building, repairing, being repaired or away to refill, and not out of the network. Variants count as their type.
  - Tanks that are short are made up from other armed vehicles. Tanker and supply truck need 3 armed vehicles, the command post 5, maintenance 6.
  - **Form company**, then a click says where they gather; Esc or a right click takes open ground beside the closest base. The free vehicles nearest
    that place are taken at that moment and march there as one.
- Cutting enemy supply lines, and protecting your own, is a core part of play.

### 8.3 Production chains: medium depth (3–4 steps, ~8–12 goods)

**Draft** chain:

| Input(s) | Building | Output |
|---|---|---|
| (extraction) | Oil well | Crude oil |
| (extraction) | Iron mine | Iron ore |
| (extraction) | Copper mine | Copper |
| (extraction) | Rare earth mine | Rare earths |
| Crude oil | Refinery | Fuel, Chemicals |
| Iron ore | Steel mill | Steel |
| Steel | Machine shop | Parts |
| Copper + Rare earths | Electronics plant | Electronics |
| Chemicals | Chemical plant | Explosives |
| Steel + Explosives | Munitions factory | Ammunition |
| Electronics + Parts + Explosives | Drone factory | Strike drones |

- **Power** is a grid resource, not a carried good. It is generated by diesel generators (which burn Fuel) at first, and later by solar and small modular reactors (section 8.5). Most buildings and all charging stations consume it.
- **Example unit cost (draft):** a tank costs Steel + Parts + Electronics to build, and uses Fuel and Ammunition in the field.
- **Strike drones are a good, not a unit:** launcher vehicles use them up like ammunition, so they must be produced and carried to the front ([UNITS.md](UNITS.md), section 5).
- **Rare earths** make electronics, and therefore drones, depend on specific regions, which makes those regions valuable targets.
- **Shared with the campaign:** The same goods and recipes run the home and theater economies on the strategic layer, abstracted to per-turn throughput.
- **Manpower** is a strategic resource representing crews. Crewed vehicles and aircraft cost manpower; drones and robots cost almost none but need a lot of electronics. In battles, crews arrive with committed forces and reinforcements rather than being produced from a goods chain.

**Base networks as built in Phase 1:**

- Each headquarters or forward operating base is the hub of one base network, with one shared stock. Buildings inside its radius join it automatically.
- Hubs can't overlap, so two bases never merge; goods only move between them by convoy, over connected roads.
- A hub has a storage limit per good, raised by warehouses. Hubs and buildings each have a throughput limit.
- **Minimums:** the player can set, per good and per place, how much to keep (default 0, set from the top bar's list of places). Processors and factories take nothing from a hub at or below its minimum, and a recipe won't start if it would take its own building below it, so production waits until there is more. Building, vehicle orders and generator fuel ignore minimums; convoys and vehicles resupplying aren't held back either.
- **Pausing:** any extractor or factory (including a base's own vehicle building) can be paused from its panel. A paused building keeps its place in a cycle, draws no power and pulls no goods; what it holds can still be collected.
- **Factory levels:** a factory (materials and arms, not mines or wells) can be upgraded to level 2 and then level 3. Each upgrade costs 90% of its price, takes engineers for its build time, and the building keeps working at its old level until it is done. Each level works two, then three times as fast on the same recipe amounts, and its power use, health and repair cost scale with it. The footprint grows toward its front (south, unless placed turned) by about half again per level (rows added, width kept), so the outline shown when placing (the highest level) is the footprint that is used. **R** while placing turns a building by a quarter turn: footprint, outline, model, the side vehicles come out of and the direction it grows turn with it, and the choice holds for the next building. Otherwise R is the road tool. An upgrade is paid when it starts, and waits, with an alert, while those cells are not free. The figures are in `buildings.json` under `levels`. The AI opponent doesn't upgrade its factories yet.
- **Maximums on supply lines:** a line can be given a maximum (0 means none). While the destination holds that much of the good, deliveries stop: loaded vehicles still load at the origin, drive to just outside the destination, pull over beside the road and wait there (inside, if there is no room), and unload as soon as the stock falls below the maximum. A vehicle already unloading when the limit is reached waits where it is. Lines to a company have none. On a line with several goods each has its own maximum, and vehicles bring the surplus back instead of waiting outside.
- **New cargo trucks** come out of the building that made them and drive to the start of a line that needs them. With no such line they wait inside a base,
  where the next one takes them; one from a factory drives there first. A line that lacks vehicles says which type.
- **A supply line is two places and a list of vehicles** (at most 7 in a convoy). It can start at a base, an entry point or a remote mine, and ends at a base. Each vehicle that carries has one good for the way out and one for the way back; either may be nothing, and goods are never mixed in one vehicle. A good goes one way only on a line. The rest of the list are armed escorts and at most one support vehicle (a fuel tanker or supply truck that tops up the convoy, or a Field Maintenance Vehicle that repairs it), which has a slot of its own. There is one kind of fuel tanker: in a hauling place it carries fuel or crude oil, in the support slot it tops up the convoy. Trucks and tankers can join any line in any order, as long as there is something at either end that they can carry. Every convoy on a line is made up alike. Goods can't leave through an entry point.
- **A remote mine has one line,** made by itself to the nearest base. Once the player picks another destination it stays there (if that base is destroyed the line is automatic again, and the player is told). A line the player deletes stays deleted until they make a new one. Any line but a company's can be given another destination or deleted.
- **Leaving.** Vehicles load until they are full or the stock has run out for 5 seconds, and leave together. They go if anything aboard can be put down at the other end, or anything there can be fetched, but never with nothing to do at either. A convoy with escorts or support always leaves the loading end whole; plain trucks wait at most 45 seconds for the others. **Driving order:** the first escort always drives in front and a second escort at the rear; any others are spaced evenly through the carriers, and support vehicles count as carriers. Vehicles leave a base in that order, each waiting until the one ahead has left, so the order holds going out and coming back, and a replacement takes its place in it. "Wait until full" can be set for each good, and the line then says what it waits for ("Waiting for copper: 12 of 40").
  On the way back the same order holds: each vehicle waits until those ahead of it have unloaded and set off. A convoy without escorts has no order to keep.
- A vehicle taken off a line on its way finishes the trip first, so that no goods are lost. Setting up a line between two places that already have one adds the good to that line.
- If one product of a recipe has no storage left, the building keeps running and the excess is lost, so a full chemicals store can't stop fuel production.

Open questions: storage limits per building; how much of the chain the player micromanages versus automates.

**Paying for things.** Placing a building or ordering a vehicle takes its goods from a base at once, and
it can't be done without them. Demolishing an unfinished building or taking a vehicle off a queue
gives them back, and a finished building returns half its cost (`rules.json`, `demolishReturn`). An upgrade
counts the same way: all of it while under way, half once it is done. Goods
stored in a demolished building, and what the enemy destroys, are lost.

**Engineers and roads.** Nothing is built without an engineering vehicle beside it. Each road ordered is a job of its own, paid for cell by cell as it is
laid. A free engineering vehicle takes a building site or road that nobody is on; the player can send more to either by right-clicking it. One whose road
is finished or called off goes on to the nearest of the others. Where two planned roads cross, the shared stretch is paid for once. Clicking a planned road
shows how long it still is, what it will cost, who is on it, and a button to call it off. A road stops at water: a bridge is ordered with its own tool (section 10).

**Repairs.** Every building but the headquarters can be repaired by engineering vehicles the player sends to it (a right click). A repair from nothing
to whole takes the building's `repairSteel` (`buildings.json`), never more than half its steel price, or rebuilding would be cheaper; less damage takes
less in proportion. An engineering vehicle carries 20 steel, takes it on inside the reach of a base that has some, and once empty drives to the nearest
one and comes back. One takes the building's construction time over a whole repair, and more are faster as in construction (four at most). Nothing is
repaired within 10 seconds of a hit. The figures are in `rules.json`, `construction`.

Vehicles are repaired at a **Vehicle Repair Depot** (50 steel, 20 parts, in a base's reach). It keeps up to 60 steel and 40 parts, drawn from its base
like a factory's inputs and never below what the base is told to keep, and works on two vehicles at once, up to 100%. A repair from nothing to whole takes
half the vehicle's steel and parts (no electronics) and a third of its `repairSeconds` (`units.json`, the time in the field); less damage takes less.
Nothing is repaired within 10 seconds of being hit or firing. Idle damaged vehicles in the base's reach come by themselves and go back where they stood;
others are sent with a right click, and any other order takes a vehicle out again. Vehicles on a supply line are left alone. Where a depot and a Field
Maintenance Vehicle could both take a vehicle, the depot has it: it is faster, repairs all of it and spares the goods in the field.

In the field they are repaired by a **Field Maintenance Vehicle** (14 steel, 12 parts, made where tankers are), up to 75%. It carries 30 steel and 25
parts, works on one vehicle at a time within 45 m, the worst damaged first, and only while both stand still; never on itself, nor on one bound for a
depot. A repair takes the vehicle's `repairSeconds` and the same price. Out of steel or parts, it goes to the nearest base that has both and comes
back; if none has, it waits and says so. A company may have two, and they are no part of its supply line. In a convoy it takes the support place: it
fills up at the line's ends, and there also repairs what waits in the same base. Out of steel or parts at an end that can't give it what it lacks, it
leaves from there for the nearest base with both, across country, fills up and joins its convoy again at the start of the line. The convoy runs on without it
meanwhile: it isn't waited for, doesn't make the line short, and nobody takes its place. If no base has both, it stays with the convoy. If its line or
place is gone by then, it still fills up, and stands free at that base. Damaged vehicles of its company come to it by themselves (section 8.2).
**A right click on a damaged vehicle orders the repair:** the nearest selected Field Maintenance Vehicle drives up beside it (never onto it), follows it if it
moves, waits out the 10 seconds after a fight, fills up first if it is empty, and takes on nothing else until that one is done. Any other order ends it.

The computer opponent repairs by the same rules (AI_OPPONENT.md, section 7).

**Remote extraction.** Mines and oil wells may be built away from every base. They run on their own
power, store their output on site, and a convoy route to the nearest base sets itself up, unless
the player makes one from there to a base of their choice: a fuel tanker carries crude oil, cargo trucks carry everything solid. A road is needed. Once a base covers
the site, its goods move as for any building.

### 8.4 Strategic supply in battles

- Goods from the national economy arrive during a battle at **entry points**: rail heads, ports, airfields, map-edge roads, and drop zones, depending on the region and operation type.
- The arrival rate is set by the campaign's logistics throughput into the region. Holding, expanding, or losing entry points changes it during the battle.
- In battles on their own, the battle rolls it: a home economy strength (0.7 to 1.3) scales every rate. Steel, fuel, and parts always come; electronics, ammunition, copper, chemicals, and explosives only sometimes (`rules.json`, `supply`). In a campaign battle nothing is rolled: the region network's room and stocks set each side's rates, starting goods and
  entry points ([CAMPAIGN.md](CAMPAIGN.md), section 8), and Hard's 25% more goods doesn't count, because its bonus is in what the nation makes at home.
- Goods wait at their entry point until convoys bring them in; nothing there can be spent.
- A supply line from an entry point can only be set up for a good that arrives there (or is already waiting there).
  A truck that finds nothing at all to load at a line's origin for 90 seconds leaves the line and drives back to a
  base; the line sends trucks again once there is something to load, and is shown at the top of the screen until then.
- In-battle production supplements strategic supply. In a buildup operation it can be most of the supply; in an airborne insertion it starts at zero.

### 8.5 Energy: from diesel to electric

**Starting point: everything runs on diesel.** Vehicles burn Fuel, and base power comes from
diesel generators that also burn Fuel. Fuel demand comes from both, so tankers, forward operating bases, and
the roads between them are critical, vulnerable lines. A base keeps two minutes of its generators' fuel
for them alone: vehicles, tankers and trucks take only what is above that, so a fuel shortage never
switches off the power that the refineries need to end it.

**The Energy tech branch lets the player move away from fuel**, vehicle type by vehicle type
and power source by power source, so how much fuel an operation needs depends on the force
the player brings.

**Vehicle drives** (each vehicle type gets variants through tech):

| Drive | Field supply | Tradeoffs |
|---|---|---|
| **Diesel** (start) | Fuel | Long range, quick to refuel; loud and hot, so it is spotted from farther away |
| **Hybrid-electric** | Fuel, much less of it | Lower fuel use; can run silent for short periods; costs more electronics to build |
| **Battery-electric** | Charge | No fuel at all; shorter operating time per charge; slower to recharge than to refuel (until battery-swap tech); quieter and cooler, so spotted at shorter range; costs more electronics, copper, and rare earths to build |

- **Order of electrification (Draft):** ground robots and light vehicles first, medium
  vehicles next, heavy armor last.
- **Aircraft stay on fuel.** Fighters, ground-attack jets, and cargo helicopters always need
  fuel at their airfields or helipads. Small drones are battery-powered from the start.

**Built so far** (2026-12-23): hybrid and electric versions of the armed robot, the recon vehicle and the cargo truck, a hybrid main battle tank, the
charging station, the battery carrier and the solar field with storage. Hybrids burn 40% less fuel; electric ones go two thirds as far as diesel. Running silent is not built.

**Charge logistics:**

- **Charge** is drawn from the power grid at **charging stations** in bases and forward operating bases.
- **Battery carrier trucks** take charge to the front the way tankers take fuel. Later tech
  adds **battery swapping** for fast recharges.
- Electric forces don't escape logistics: they move it from fuel lines to the power grid.
  The difference is that power can be generated where it's needed.

**Power sources:**

| Source | Needs | Tradeoffs |
|---|---|---|
| **Diesel generator** (start) | Fuel | Cheap, mobile, reliable; burns fuel continuously; loud and hot |
| **Tactical solar + battery storage** | Nothing once built | No fuel; steady but modest output for the space it takes; large, fragile fields that are easy to damage |
| **Small modular reactor (SMR)** (late) | Reactor fuel, supplied by the campaign; lasts the whole battle | Large, steady output with no fuel line; expensive; slow to deploy (arrives in modules and needs setup time); a high-value target. If destroyed, it shuts down safely but leaves a temporary hazard zone |
| **Captured local power plants** | Depends on the plant | Part of the region's infrastructure; can be captured, damaged, or cut off |

**Planning an operation:**

- A fully electric ground force powered by solar or a reactor can fight with **no fuel line
  at all**. A mixed force needs both fuel and power. Aircraft still need fuel wherever they
  are based.
- Before committing, the operation planner shows the force's expected fuel and power needs,
  so force composition is a logistics decision.
- This matters most where fuel is hard to deliver: airborne insertions, deep offensives, and
  regions with cut supply routes.

**Signatures:** How loud and hot a unit or building is sets how far away it can be spotted.
Diesel engines and generators have the largest signatures, hybrids smaller, electric vehicles
and solar the smallest. This ties the energy transition into the near-future detection game
([UNITS.md](UNITS.md)).

**Energy decisions:**

| Question | Decision |
|---|---|
| Batteries as a good | No. Charge comes only from the power grid (charging stations and battery carrier trucks); the goods list stays at 12 |
| A destroyed reactor | Safe shutdown plus a temporary hazard zone nearby that blocks building and slows and damages units passing through, so reactors are risky to place near the front |
| Solar and day/night | Solar stays a steady source, even if a day/night cycle is added later |
| Faction differences | US-inspired: hybrids and transportable reactors earlier. Chinese-inspired: cheaper batteries and solar, electrifies sooner ([UNITS.md](UNITS.md), section 7) |

## 9. Scale and performance targets

- **Unit count:** 500–1,000 units on the map in a large late-game situation, counting both sides and logistics vehicles.
- **Small drones:** simulated as lightweight objects with a separate budget (draft: up to ~300 at once) on top of the unit count.
- **Frame rate:** A steady 60 fps (16.7 ms per frame) on the target PC at 2560×1440, the monitor's refresh rate.
- **Phase 1 stress test:** 1,000 placeholder units, all on the move, in a maximized window (2560×1369) with vsync off: about 450 fps on average, worst frame 9.9 ms, and 2.0 ms per simulation tick on average (worst 7.6 ms, ten ticks per second at normal speed). Final art, combat, and effects still have to fit in what is left. Rerun it with `.\run.ps1 --setup=stress_1000 --bench=30`.

## 10. Battle maps

- **Generated, not hand-built.** A campaign needs many battle maps, so maps come from a seeded generator that reads region data: terrain type, urbanization, resource deposits, existing infrastructure and industry, roads, rail, and coastline.
- **Same region, same geography.** Each region has a fixed seed, so returning to it produces the same basic terrain. When the player returns, player-built structures are restored exactly and everything else is regenerated ([CAMPAIGN.md](CAMPAIGN.md), section 12).
- **The ground comes first.** What a region's levels add (roads, rail, industry, bunkers) is laid on finished ground, so changing a level never moves the ground.
- **Rivers and crossings.** A river is a barrier for ground vehicles. It has at least three bridges, spread over the map, and one ford, which can't be destroyed and is crossed at 35% of
  normal speed; no road runs through a ford, so convoys can't use it. On an even map both sides have about as far to them.
- **Building across water.** Engineering vehicles build two kinds. A **pontoon bridge** spans up to 60 m: at most 30 steel, 10 fuel and 25 seconds for one vehicle, 150 health. Two vehicles at a time
  cross, in one direction; with some waiting at both ends six go, then it is the other end's turn. Shot down it is gone, and so it is after the battle. A **permanent bridge** spans up to 160 m
  for 15 steel, 5 parts and 10 seconds every 8 m, and stays for later battles. Steel and permanent bridges have 3,600 health; mending costs 8 steel every 8 m.
  A company compares the way over a pontoon, its queue included, with the way round.
- **Deposits at the start.** Every base has one oil and one iron deposit in its headquarters' reach (128 m) and one more of each a short drive away (about 180 to 380 m, never over a third farther for one side on an even map). The generator adds what a region's list lacks; a map made by hand sets `"exactDeposits": true` in its region to have only what it lists.
- **Deposits must be found.** A side knows a deposit only once it has explored its ground, the player and the computer alike; until then it shows nowhere (the ground, the minimap, a click, the answer on where a building can go), and known ones stay known. A base's own deposits are in sight from the start.
- **Hand-tuned templates are allowed** where generation falls short (a key city, a capital), but they are the exception.
- **Entry points** (rail heads, ports, airfields, map-edge roads, drop zones) are placed by the generator according to the region's infrastructure and the operation type.
- **Terrain types:** six, each a set of figures in `game/data/terrain.json` (hills, water, sea, woods, tree lines, towns). Plains are open farmland, forest is a third woods with a village or two, hills are high with rock on the slopes, a coast has the sea along one edge, and a city takes up a third of an urban map. Industrial / mixed was the first and is what the others are measured by. They share one look for now: colors, plants and buildings of their own belong to Phase 6.

## 11. Art and audio pipeline

### 11.1 3D models

1. Concept image in one consistent style (style guide + prompt library).
2. Image-to-3D with a hosted generator (Tripo or Meshy as primary). TRELLIS.2 locally as a backup.
3. Automated Blender cleanup script: reduce polygons, generate lower-detail versions, fix scale, orientation and pivots, export glTF.
4. Manual step (player, ~10–15 min): separate turrets and barrels on vehicles.
5. Import into Godot through a **shared unit shader** (unified palette, team color, edge wear, damage) to keep every asset consistent.
6. An interface icon drawn as SVG, by the rules in [UI_GUIDE.md](UI_GUIDE.md), section 6.

The scripts for steps 1–3 and 5 are in [tools/assets](tools/assets/README.md).

### 11.2 Free / CC0 sources

- **Textures, skies, props:** Poly Haven, ambientCG (CC0).
- **Placeholders:** Kenney, Quaternius, KayKit (CC0).
- **Font:** Bahnschrift, which comes with Windows.

### 11.3 Audio

- **Weapons, explosions, engines:** Recorded royalty-free libraries first (Sonniss GDC bundles, CC0 Freesound), AI generation to fill gaps.
- **Sound effects (AI):** ElevenLabs Sound Effects (hosted) or local open models.
- **Voices (unit responses, base announcer):** Original synthetic voices only (no cloning real people), via local TTS (Kokoro, Chatterbox) or a hosted voice designer. A radio filter hides synthesis artifacts. Built: Kokoro, pre-rendered to `vo_*.ogg` by `tools/assets/make_voices.py` from `game/data/voices.json`. Five unit voices by role (combat, logistics, engineer, command, robot) say select, move, attack, work and deny lines; one announcer speaks the alerts. The radio channel is single: a unit line cuts off a unit line, the announcer is never cut off. Volumes (master, music, voices, effects) are set in the menu's Sound window (`SoundSettings`, kept in `user://sound.cfg`) and the music ducks 9 dB under a speaking voice. Not yet: jamming dropouts in the voices.
- **UI sounds:** Procedurally generated.
- **Music:** Hosted AI music generator for background tracks. Built with CC0 tracks for now: `MusicDirector` layers calm, tense and urgent music (`music_calm`, `music_tense`, `music_urgent` in `sounds.json`, several tracks each) and crossfades by `MusicMood` (`src/LogRts.Sim/MusicMood.cs`), which follows how often the player is hit: hits fade out over 20 s, the mood rises in about 3 s and falls over about 25 s. No contact is calm and 9 dB quieter; a sustained fight is urgent at full level. A layer that has been silent for 20 s switches to another of its tracks. The strategic map has music too.

### 11.4 Strategic layer art (2D)

- **Needs:** the strategic map, nation flags and insignia, tech icons, region and resource icons, leader portraits (if used), and event illustrations.
- 2D images are where AI generation is strongest today, so this layer is lower-risk for art than the 3D battles.
- Visual rules are in [STYLE_GUIDE.md](STYLE_GUIDE.md), section 16, and interface rules for both layers in [UI_GUIDE.md](UI_GUIDE.md).

## 12. Development phases

**Sounds:** voices, music, and recorded engines, explosions, guns and ambience are in the game ([SOURCES.md](game/assets/audio/SOURCES.md)).
What is still synthesized is listed in `game/assets/audio/synthesized.json`; the interface sounds among them are meant to stay.

**Models:** the headquarters, refinery, forward operating base and every vehicle in the game except the Field Maintenance Vehicle have generated
models. The go/no-go of Phase 2 was never written down, but the pipeline has been used for every vehicle since. Further generation is
deferred until the user asks, because units and buildings may still be added or removed; other
buildings, and anything new, are drawn with gray-box models. Start from the notes in
[STYLE_GUIDE.md](STYLE_GUIDE.md), section 13.5.

**Plans:** [PHASE5.md](PHASE5.md) is the current one; all of it but the playtest is done. [PHASE4.md](PHASE4.md), [PHASE3.md](PHASE3.md) and
[AI_TASKS.md](AI_TASKS.md) are finished and kept as records.

| Phase | Goal | Done when | Status |
|---|---|---|---|
| 0. Design | Decisions, economy spec, art style guide, campaign design | This document, the style guide, and the campaign design exist | Done |
| 1. Gray-box battle prototype | Camera, generated terrain from a seed, roads, building placement, economy simulation, in-base flow and convoys, pause and speed controls. Battle starts from a battle setup file and can be saved and loaded. | A 1,000-unit placeholder stress test runs smoothly on the target PC | Done |
| 2. Asset pipeline test | 3 vehicles, 2 buildings, ~20 sounds taken fully into the game | Go/no-go decision on AI art quality | Done |
| 3. Sandbox slice (buildup operation) | Full production chain (including strike drones), diesel generators burning fuel for base power, forward operating bases, ammo and fuel use, the control network, launched strike drones, raids and outposts, strategic supply at entry points, battle result written at the end | A satisfying sandbox session can be played start to finish | Built |
| 3b. AI opponent | An AI commander that builds a base, uses its resources, scouts, raids and attacks under the player's rules, in a base-against-base battle. Design: [AI_OPPONENT.md](AI_OPPONENT.md); tasks: [AI_TASKS.md](AI_TASKS.md) | A 60–90 minute battle against it is a good fight on Easy, Normal and Hard | Built; three duel checks open, blocking nothing |
| 4. Strategic layer prototype | 2D region map, turns, macro economy, tech tree skeleton, trade, auto-resolve, strategic AI. Mostly code and UI, so it can overlap phases 2–3. | A full campaign can be played with every battle auto-resolved, and headless simulations show a sensible economy | Built |
| 5. Campaign integration | **Built early:** playing attacks, defenses and raids from the campaign, with goals, time limits and retreat. **Since then:** what the campaign did counting in battles and the other way round, better battles, money, electronic warfare and the first energy technology. Tasks: [PHASE5.md](PHASE5.md) | A short campaign can be played with real-time operations that affect the map | Built; waits for the user's playtest |
| 6. Content and polish | Full rosters and tech trees for both playable factions (US-inspired and Chinese-inspired), fighters, ground-attack jets and air superiority, cyber operations, lasers, small modular reactors, amphibious and airborne operations, more terrain types, effects, audio, UI polish | A full campaign can be played as either nation and feels finished | Not begun, except raids |
| 7. Later | Generated theaters, more factions, events | — | — |

## 13. Known risks

1. **Scope.** The campaign layer roughly doubles the project. Mitigated by building in playable stages: sandbox, then campaign with auto-resolve, then the two joined. Each stage is a game in its own right.
2. **Battle AI.** The campaign needs an enemy that can fight in battles. Mitigated by prepared build orders, a limited rescue when its economy stalls, AI-against-AI test battles ([AI_OPPONENT.md](AI_OPPONENT.md)), and asymmetric operation types.
3. **Making the layers matter to each other.** Battles must feel meaningful without becoming chores. Mitigated by player-chosen operations, auto-resolve for routine fights, and strong, visible links (strategic supply, persistent infrastructure, battle results on the map).
4. **Balance across two layers.** Mitigated by the shared data model and headless simulations of many turns and battles.
5. **Generated battle maps** may look repetitive or produce bad layouts. Mitigated by tuning the generator early (Phase 1) and allowing hand-tuned templates for key regions.
6. **Content volume.** Two playable factions, each with a tech tree, plus aircraft, multiply the number of models. Mitigated by making most tech stat upgrades or visual variants of existing models, and by finishing the asset pipeline test before mass production.
7. **Air power in battles** adds a second layer of combat to balance (air superiority, air defense, sorties). Mitigated by mission-based control and by adding fixed-wing aircraft after ground combat and logistics work.
8. **Art consistency** across many AI-generated assets. Mitigated by the style guide, the shared unit shader, and the pipeline test in Phase 2.
9. **Near-future systems complexity.** The control network, electronic warfare, cyber, and drone swarms add rules the player must read at a glance. Mitigated by strong overlays and effects, and by adding them in stages (network and drones first, electronic warfare next, cyber last).
10. **Feedback loop:** the developer cannot see or hear the game in real time; the player is art director and playtester, with screenshots and logs as the shared language.
