# Campaign (Strategic Layer) Design

Status (2026-12-22): **the prototype is playable from start to finish**, and the player's own battles can be fought in real time.
This document is the full design, so it also describes parts that aren't built. The main ones not built yet: aircraft,
air superiority, naval forces and cyber (sections 3 to 6), amphibious and airborne operations (7), much of what passes between the
layers (8 and 9), and separate rosters and technology trees for the two nations (5).
What was built: [PHASE4.md](PHASE4.md). What comes next: [PHASE5.md](PHASE5.md). Items marked **Draft** are starting points to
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
5. **Resolve.** The turn stops at the player's operation, and at an enemy offensive against a region where the player has forces,
   and the player fights it or leaves it to the computer. The 2–3 other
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
  driven by events, war progress, and relations.
- **Trade is the main political activity:**
  - **Buy and sell goods** (steel, fuel, ammunition, etc.) on a market.
  - **Trade agreements:** a recurring delivery of goods each turn in exchange for money or
    other goods.
  - **Local nations buy too:** each wants two or three goods it doesn't make, so much a turn
    (`wants` in `campaign/nations.json`). It offers to buy them from every major nation it trades
    with, at 1.1 times the market price for 6 turns (the market itself pays half); the first to
    take it up has it. The goods go each turn over the network, from what the seller has to spare
    at home and in its regions, after what is kept back and needed there; the buyer's land is open
    to them. Only what arrives is paid, from outside the game, as local nations keep no accounts.
    Deliveries improve relations. A buyer the seller attacks, or that holds no land, buys no more.
    The computer sells only what it has
    enough of in store and more coming in than it uses, and breaks a sale off when it runs short.
  - **Arms purchases:** buy finished equipment (vehicles, aircraft, ammunition), delivered to
    the national reserves (vehicles at home without a force). Purchased equipment can be a foreign design.
  - **Embargoes and blockades:** trade needs a route (shared border, sea lane, or air route),
    and routes can be cut by enemy action.
- **Money:** a national treasury, funded by the home economy, taxes in controlled regions,
  and exports; spent on crew pay and trade.
- **Crew pay:** each vehicle of a major nation, in a force or in reserve, costs 2 money
  a turn, paid after trade (the figures are in `campaign/rules.json`). When the money doesn't
  reach, the nation pays what it can; war support falls by up to 2 in that turn, in proportion
  to the unpaid share; and its vehicle plants stop until all crews are paid again. Nobody
  deserts and no vehicle is lost. Both sides follow the same rule, and local nations see to
  their own. The money's tooltip shows income, pay and what is left next turn, warns two turns
  ahead, and the turn report says when crews went unpaid. The computer keeps money for pay and
  stops building vehicles before it can't pay.
- **Diplomacy:** each major nation courts the local ones with gifts and stepped treaties (the
  figures are in `campaign/rules.json`). Relations record what moved them, by cause and turn.
  - **Gifts:** money, or goods from what is spare (they travel to the nation's land as sales
    do), by order. 100 of market value warms relations by one, 0.7 times as much for each gift to
    the same nation in the last 4 turns, and no more than 10 a turn.
  - **Treaties,** signed by order, resolved at the end of the turn, one step at a time:
    **trade treaty** at 25 relations (its offers are 15 % better for you, agreements last half as
    long again); **right of passage** at 50 (goods and forces may cross its land and stand there,
    supplied, but take no part in its fights and start no attacks); **alliance** at 75 (attacks may
    start from its land; every 4 turns it sends vehicles to the reserves, more from a larger nation,
    crewed from your people; it stays out of the war). A nation allied to one major nation signs and
    takes nothing from the other, whose treaties with it end.
  - **An ally the enemy attacks** joins your side at once, as an event would make it.
  - **Ends:** 15 below its level a treaty is warned, and a turn later its highest part lapses. An
    embargo, stopping trade, an attack or losing all its land ends all at once. Forces passing
    through march home to the nearest region of their side (with none, into the reserves).
  - **Nations already in the war** (joined by an event) sign treaties with their own side only.
  - The computer signs what it can (an alliance only when it can pay the crews) and gives 1,000 to
    the friendliest nation when it has 3,000 to spare beyond what pay and reserves take. It will still
    attack a nation it has a trade or passage treaty with, but not an ally.
- **Deliberately left out:** elections, ideologies, puppet states, treaties between the major
  nations or between local ones.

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
  the reserves.
- **Getting it to the theater:** Goods and equipment from home enter the theater through
  **entry regions**: ports, airfields, and border crossings. Each has a throughput limit set
  by its infrastructure and tech, reduced by damage, occupation, and blockades.
- **The rail grid** (built 2026-12-28): every region of a major nation that has rail, bridges that stand, and a chain of such neighbors to an entry region with rail
  shares **one stock** with home, at once and without limit. It holds 15,000 of each good and 5,000 more for each region on the grid. The war begins with three regions a side on it.
  The first level of rail costs 400 steel and 100 parts over 2 turns, each later one 800 and 200 over 4; those speed supply in battles and moves of forces.
- **Off the grid** goods come by road or sea without being sent: 1,000, 2,500 or 4,500 a turn by the lesser road level on the way, one turn ahead of the need.
  What is made there comes back the same way. Such a region holds 5,000 of each good. Local nations supply themselves like this.
- **Leaving the grid** (taken, cut off, bridges down) a region takes its share of the stock along: the same for each region and for home. A raid burns 15% of that share only.
- **Who goes first** when a good doesn't reach: the next operation, forces, repairs, factories, construction, vehicle plants. The player can change this for each good, and mark a
  work as first or last among works. Vehicle plants may use a good up. There is no sending of goods and no minimum to keep any more.
- **What reaches a battle** is what the turn's own supply leaves of the links' room, for goods that are really in stock (section 8).
- **Hurting the enemy economy:** Capturing resource regions and entry regions, destroying
  theater industry in raids, and cutting supply links weaken the enemy's future battles.
- **The account:** every change of money, manpower and war support is recorded by cause (and by region
  for taxes and recruits), for the last 30 turns, and saved. The causes of a turn add up to its change.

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
- **Upkeep:** a hybrid uses 40% less fuel a turn than the vehicle it is a version of, as in a battle.

## 5. Tech tree

- **One tree per playable nation**, sharing most structure but with faction-specific units
  and strengths.
- **Branches (Draft):** Armor; Artillery and Air Defense; Aviation; Autonomy and Drones;
  Networks and Electronic Warfare; Cyber; Logistics; Energy; Industry and Extraction. See
  [UNITS.md](UNITS.md), section 8.
- **Research points** come mainly from the home economy, plus some from trade and events, and
  are spent on technologies over several turns.
- **Research labs** (strategic layer only): one in each region held, none at home, no levels. Each adds a
  tenth of the home points. Damage (raids, captures, played battles) lowers it, it is mended like a
  facility, and it goes with the region. 800 steel, 400 parts, 200 electronics over 4 turns. The computer
  builds them in safe regions while 20 turns of war are left.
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
- **Size (Draft):** ~60–100 technologies per nation in 3–4 tiers. The prototype has one shared tree of 30 in 3 tiers and six branches,
  and none of them unlocks a unit or building yet.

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
| **Speed up construction** (`Buildup` in the code; this is the sandbox) | Friendly region, little or no enemy contact | Full strategic supply via rail, road, and port | Build infrastructure, stockpiles, and forces for a later operation |
| **Offensive** | Staging area at the edge of an enemy region, launched from a friendly neighbor | Map-edge entry points fed by the staging region | Capture objectives and take control of the region |
| **Defense** | Your developed region under attack (can be forced on you by enemy moves) | Your existing infrastructure in the region | Hold key objectives for a set time or defeat the attack |
| **Amphibious landing** | Forces at sea, landing on a coast | By sea through captured beaches or ports | Secure a beachhead and a port |
| **Airborne insertion** | Small force dropped into an isolated area, no infrastructure | Air drops only, until an airfield or ground link is secured | Seize an airfield, bridge, or resource site |
| **Raid / sabotage** | Small strike force | Whatever it brings | Destroy specific industry or supply targets, then withdraw |

**Built so far:** offensive, defense and raid, fought or auto-resolved (section 10 has their goals), and speeding up construction, which has no battle: it hurries the
region's works for a turn, and can only be ordered where something is being built or ordered. Amphibious landing and airborne insertion wait for Phase 6. In battles both sides start from a headquarters
with two entry points each, which is simpler than the table.

**Consolidation:** a region that was just taken can't be the start of an offensive for the next three turns, so
that the beaten side has time to answer. Raids can start from it, and land taken back is free at once.

**An answer to an attack.** The turn stops for the player at every attack or raid on their own land, also where nobody stands, and on an
ally's land where they have forces. Whoever is attacked can:

- **Send help:** whole forces from neighboring regions of their side that haven't moved or fought this turn and aren't part of an operation still
  to come, and any part of the reserves, if there is a way from home through their side's land. It can be changed until the battle begins, and nobody leaves
  before that. Help comes late (section 8).
- **Fall back:** the region is given up without a fight, and its forces go to a friendly region next to it. From a raid nobody has to go, but the raiders do
  their damage.

The computer has the same choice and makes it by itself (section 11), also against another computer. Local nations send no help. An attack of the player's on an
empty region needs no battle unless the computer sends help there.

**The news of the turn** (`State.News`) list what each operation came to, in order: a region taken (with or without anyone to defend it) or given up, an attack
or a raid beaten off, a raid that got through, an operation that could no longer be carried out.

Each operation type defines its start state, entry points, supply channels, victory and
defeat conditions, any time limit, and retreat rules. More types can be added later.

## 8. From campaign to battle: the battle setup

When an operation starts, the campaign produces a **battle setup** that fully defines the
starting state of the real-time battle:

- **Map:** generated from the region's data (terrain type, urbanization, deposits, existing
  infrastructure and industry, roads and rail, coastline) with the region's fixed seed, plus
  any saved player-built structures (section 12).
- **Player forces:** the units the player committed from the national reserves, with their tech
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

**Built so far:** the region's seed, deposits and urbanization, on ground made by its terrain type (`terrain.json`); both sides' forces with their health,
fuel and ammunition; the goods gathered for the operation; the enemy commander; the operation rules; strategic supply; each side's technology; and what stands in the region (section 12).
**Not yet:** the air situation.

**Strategic supply** (figures in `campaign/rules.json`, `operations.battle`; a turn is 60 minutes of battle):

- **Where from:** the attacker is fed through the region it starts from: only that region's roads, rail, port and damage
  count, not the target's. The defender is fed over the links into the region it holds. Goods in the region itself go
  first, then those of other places with a free way there. The turn's own supply has used its part of the links already.
- **How much:** eight goods share the room by their usual rates. Each comes at up to 1.5 times its usual rate (`mostSupply`),
  and never at less than a third (`leastSupply`). What stocks and links don't cover up to that third is free.
- **At the start:** the headquarters has its usual goods and what the forces brought, as far as the region has them in
  stock, and again at least a third. Ground and fortification give no extra goods.
- **Entry points:** one by road and one by rail or port, whichever of those carries more, as far as such links exist. Each has a share
  of the goods by its room. A side that nothing reaches still has one road. They always lie in the same places, so a
  new railway doesn't change the region's map.
- **Paid afterwards:** except for what the forces brought, these goods stay in the stocks until the battle is over (section 9).

**Help for the defender** (`operations.help`) arrives 15 minutes after the battle began, reserves and forces from next door alike. It drives in at the
defender's two entry points, with the health, fuel and ammunition it has, and the enemy commander takes his over like new vehicles. A side doesn't lose for having no
vehicles: with nobody there it begins with what every headquarters is lent, and has to keep that headquarters standing until help comes.

**Bought for the battle** (`buy` and `buyPrice` in the same place): money can add steel and parts to that, each up to half its usual rate
over the whole battle, at 1.5 times the market price.

- They are ordered with the operation, or in the window before a battle, also one the enemy starts. They arrive evenly over the battle's
  time at the entry point the rest of that good comes by.
- The money is set aside when the battle opens, after the crews are paid; an order shrinks to what there is money for. When the battle
  ends, you pay for what arrived and get the rest back.
- A battle left to the computer uses none and costs nothing. The computer buys some for attacks it isn't sure of, from money it can spare.

## 9. From battle to campaign: the battle result

When the battle ends, it produces a **battle result** that the campaign applies:

- **Region control:** captured, held, or lost.
- **Surviving units** return to the national reserves; damaged units cost goods to repair.
- **Leftover goods** stay in the region as a stockpile or return to the national stockpile.
- **Infrastructure and industry** built or destroyed in the battle update the region, and
  player-built structures are saved for the next battle there.
- **Captured** equipment and resources.
- **Casualties** reduce manpower.

**Built so far:** control, surviving and damaged vehicles of both sides, casualties, goods, damage to the region and captured vehicles. What the
player builds stays (section 12).

**Goods in a played battle** (fights that are worked out keep their own rule):

- Both sides pay for what they used, from the stocks it was taken from: the region, its neighbors or home. What is left of it stays there.
- A side's goods are used up in this order: the free ones of the supply's floor (section 8), then those bought for the battle, then those from the
  stocks, then those made in the battle. Free goods that are left over are nobody's, and vehicles go home with the loads they came with.
- Goods made in the battle or bought for it and not used stay in the region for whoever holds it afterwards, as far as the storage holds. A raider's are lost.
- The attacker who loses, and the defender who loses the region, leave everything on the field. The winner gets the capture share of it
  (the share of a taken region's stock that survives). A raided side stays where it is and keeps its goods, whoever won the raid, but
  for what the raid burns (below).

**Damage in a played battle is what was wrecked**, whoever won (a fight that is worked out goes by set figures):

- **Facilities:** the buildings of a facility share its levels evenly. A destroyed one takes its share of what still worked, a damaged one in
  proportion, and one repaired in the battle is repaired afterwards. The site's forward operating base and generators stand for nothing.
- **Roads, rail and port:** only bridges can be destroyed in a battle, so they are what counts: the map's own, not those built during the battle. All
  of them down is 60% damage.
- **All the map's own bridges down** also takes the region off the rail grid, with whatever is reached only through it, and its roads and port carry a quarter of the usual. This never mends
  by itself: *Rebuild bridges* costs 400 steel and 100 parts and is done at the end of the next turn. With one still standing the rest is mended with the roads. Fights that are
  worked out never bring this about.
- **Fortification:** every two bunkers destroyed take a level. A taken region loses one level anyway, so only further ones count. Damaged bunkers are whole again.
- **Retreating from an enemy raid** leaves the raiders the time to do what they came for: the region, and what you built there, suffers at least as in a raid that is worked out.
- **Stock:** a won raid that left the industry alone burns 15% of the region's goods. A taken region's stock goes by the set share.
- **Captured vehicles** are drawn by the set share of the enemy's real losses.

**Help is counted once.** A force that comes to help is in the campaign where it was until the battle is over, and reserves at home. Afterwards:

- The region held: the survivors stay there, and the reserves join a force of theirs or form one.
- The region lost: they go back where they came from, reserves home.
- The battle was over before they came: they go back whole.
- Losses are shared between those who were there and the help by their numbers of each type, as nobody can tell them apart afterwards.

No force fights twice in a turn: help and everyone who was in an operation stay out of the turn's small clashes.

The turn report names what was destroyed, to both sides, and the region's panel shows it until the next turn ends.

## 10. Played battles and auto-resolve

- **A played battle** is on the region's own map, always the same for that region. Both sides start from a headquarters with the
  forces the campaign put there; the enemy is the AI commander at the campaign's level.
- **Goals:** an attack must destroy the enemy headquarters within 90 minutes; a defense holds for 45; a raid destroys 3 of 4 forward operating bases
  within 30. In an enemy raid it is the player who has the four and must keep two; destroying the raiding force ends it early.
  When time runs out the defender wins. Either side's headquarters falling ends any of them.
- **What comes back:** see section 9. Engineers, trucks and the command post are lent to the
  battle and not counted, and vehicles built in it only replace losses.
- **Always auto-resolved:** small clashes, and fights on others' land in which the player has no forces.

- All engagements the player doesn't fight are resolved by a simple combat model that uses
  force strength (with tech), supply, terrain and fortification, and later air superiority.
- The player can auto-resolve their own operations to skip routine ones.
- Auto-resolve must roughly agree with what happens when the same battle is fought in real
  time, so neither choice is always better. How strength and supply count is fitted to clashes on open ground in the real
  battle (`campaigns --clash`). How long a side holds out is set by whole battles (`campaigns --battles`, which works each one out too): a side is
  beaten when it has lost 70% of its strength, and loses 40% of the rest as it is driven off, because in a battle hardly anyone gets away.
- Both sides of an operation also have the free goods of a battle (`leastSupply`, section 8), those of 15 minutes. They are always as many, so they
  carry a raid without supply and do little for an army. Small clashes don't get them.
- Help that comes late counts for half of its strength, and loses in proportion. That is fitted to about fifty played battles with as much help as there
  were defenders: worked out like that, the attacker's chances add up to about as many wins as he had. One-sided fights are over before 15 minutes.
- Against a raid that is worked out, help counts for nothing and stays where it was: most played raids were over after 7 to 9 minutes. In one that
  is played it still comes if the defender lasts that long.
- What it leaves out: the time limits, what is built during a battle, supply lines cut while it goes on.

## 11. Opponents

- **Strategic AI:** Other nations take turns: production, research, trade, and attacks.
  Turn-based AI is much simpler to build than real-time AI.
  - **Drives:** when it misses fuel, and misses it more than electronics, it works on nothing but the technologies for hybrid and electric
    vehicles; when electronics are what it lacks, it stops. Its plants make the version of each vehicle that gives the most strength for its
    price and upkeep, with whatever is short counted dearer. While fuel is short it builds solar fields in regions where they save at least 40 fuel a turn.
  - **Vehicles without a weapon:** once it has the technologies, about two jammers and two signals-detection vehicles for every hundred that fight, and
    twelve battery carriers for every hundred electric ones. They go to the forces that lack them, where it gathers first.
  - **Railways:** it lays up to two rails at once, besides its other works, to the regions that bring the most: deposits and industry, then the front and where it gathers. Bridges whose
    fall cut its grid it rebuilds at once and first. A good whose lack stopped factories goes to them before repairs, as long as no force goes short of it.
  - **When it is attacked** it sends help if that makes the region at least 30% more likely to hold, and no more than it takes to be 60% sure: reserves
    first, then forces next door. A key region or a way in from home that is threatened itself keeps its guard. It judges the attacker by what it has seen.
  - **Before it attacks** it reckons with help for the enemy: half of the strength it has seen next door to the target and an allowance for reserves, at what
    coming late leaves of it. Its forecast has both chances, without help and with it, and it goes by a chance a fifth of the way from the first to the second.
- **Battle AI:** one AI commander that builds a real base, runs production chains and convoys, and fights
  under the player's rules. It follows prepared build orders and gets a small rescue if its economy
  stalls. Raiding its supply lines works because it depends on them. Design:
  [AI_OPPONENT.md](AI_OPPONENT.md). In campaign battles it gets the forces and goods of
  its nation, and plays for the battle's goal and time limit.

## 12. Persistence of battle maps (hybrid)

When the player returns to a region:

- **Terrain** is regenerated from the region's fixed seed, so the geography is always the same.
- **Player-built structures** (buildings, roads, forward operating bases, fortifications) are **saved exactly**
  and restored, minus anything destroyed or captured since.
- **Everything else** (neutral buildings, the enemy's facilities, scattered props) is
  regenerated from the region's current infrastructure and industry levels.

**What the player built** (built 2026-12-23) is saved for each region after a played battle and stands there when the next one begins:

- **Buildings:** the finished ones, where they were and as damaged as they were left, on their base's network, without goods. Supply lines, rally points and other
  settings aren't kept. They are kept only while the player's side holds the region: a lost region, a failed attack or a raid on enemy land leaves none.
- **Roads and bridges** stay whoever holds the region, the map's own bridges too. One that was down is still down, for both sides, and can be repaired; pontoons are gone. The enemy knows neither these nor the buildings until it sees them.
- **Where something is in the way**, the saved building stays and the region's industry and bunkers go round it; industry that finds no room is left out of that battle,
  unharmed. Only an entry point that is open now and was closed before goes first: the building under it is left out of that battle, and kept.
- **Left to the computer,** an enemy raid that gets through takes as much health from every saved building as from a facility (40%); one at nothing is gone.
- **In an enemy raid** they don't count among the bases to keep, and their labels say so (below). Otherwise a player with more bases would be easier to beat.
- **In the campaign** they make nothing. The region's panel shows what stands there, with the full list in the tooltip.

**What stands in a region already** (built), put on the map after the ground is made, so no level ever moves a hill, a river or a deposit:

- **Industry:** its facilities as working buildings of whoever holds the region, as damaged as they are in the campaign. A facility of several
  levels is several buildings, six in all at most and one of each kind first. They share a forward operating base and generators, by the
  region's deposit when there is a mine. They can be destroyed, not taken over. In a raid that base doesn't count as a target.
  In every raid the bases that count are labeled "raid target" and the others "not a raid target", and the goal names lost ones that don't count on a line of their own.
- **Roads:** level 0 leaves only the road from the map's edge to each headquarters, 1 adds the one between them, 2 is the full network, and 3 adds a
  second main road and one to every deposit. A change that would make an even map unfair is left out. **Rail:** a line with sidings by level; nothing runs on it.
- **Fortification:** two bunkers for each level round the holder's headquarters, facing the attacker. They have no guns, can't be built or repaired, and the
  holder's vehicles within 48 m take 40% less damage. Vehicles fire on them only when ordered to.

## 13. Campaign structure

- **Player nation:** chosen at the start: the US-inspired or the Chinese-inspired nation.
- **Starting world:** one handcrafted theater first. Generated theaters are added once the
  systems are proven.
- **Length:** ~30–50 operations per campaign, with battles of 30–90 minutes (roughly 20–60
  hours per campaign).
- **Turn length:** two weeks per turn, so a campaign covers roughly one to two years.
- **Victory and defeat:** win by holding most of the theater's key regions for several turns (5 of 7 for 8 turns), or by
  driving the enemy's war support to zero; lose the same way. An armistice after turn 80 gives the war to whoever holds more
  of them. A **short war** can be chosen at the start: 4 turns, and the armistice after turn 30.
- **War support:** a value for each major nation. It falls with casualties, lost regions and shortages
  at home and unpaid crews, and rises with victories. The figures are in `game/data/campaign/rules.json`; how they were
  tuned is in [PHASE4.md](PHASE4.md), Phase 4F.

## 14. Decisions log

| Question | Decision |
|---|---|
| Strategic scale | A regional war in a limited theater; much smaller and simpler than Hearts of Iron IV |
| Theater map size | ~25–40 regions |
| Playing battles | The player's attacks, raids and defenses, also against raids, stop the turn and are fought in real time or left to the computer (2026-12-22) |
| Moves per turn | Usually one obvious primary operation, plus 2–3 auto-resolved engagements or events |
| Homelands | May or may not be in the theater; each major nation has an off-map home economy |
| Player nation | Choice of nation; two playable at first (US-inspired, Chinese-inspired) |
| Campaign start | Handcrafted theater first; generated theaters later |
| Campaign length | ~30–50 operations, 30–90 minute battles |
| Battle-map persistence | Hybrid: seeded terrain, player-built structures saved exactly, the rest regenerated |
| Battle AI | One AI commander with a real but simplified economy ([AI_OPPONENT.md](AI_OPPONENT.md)); replaces the earlier plan of an abstracted economy first |
| Air and naval scope | Cargo helicopters, fighters, ground-attack jets, drones, and air superiority in battles; navies on the campaign map only |
| War structure | Simple shifts: fixed starting sides; neutrals can join, change trade, or deny transit; major nations court them with gifts and treaties |
| Turn length | Two weeks |
| Victory and defeat | Hold most key regions for several turns, or drive the enemy's war support to zero |
| Pace of a war | After a capture, three turns before an offensive can start from that region. Key regions are to be held for 8 turns. A short war (4 turns, armistice after 30) is an option at the start |
| Money | Pays crews, a little for every vehicle each turn and buys extra supplies for a battle (built 2026-12-23) |
| Battle time limits | 90 minutes for an attack, 45 for a defense, 30 for a raid; adjusted after the user has fought a few full battles |
| Enemy raids | Can be played or left to the computer (built 2026-12-22); speeding up construction has no battle |
| Local nations | Own regions, trade (also buying a few goods each), allow or deny transit, can join a side through events, and defend themselves; they never attack, and their forces never leave their own land (those that lose it with nowhere of their own to fall back to are lost) |
| Nations in the prototype | Both playable, with the existing vehicles, one shared tech tree and a few nation bonuses; separate rosters and trees in Phase 6 |

## 15. Remaining open questions

None at the moment. The last five were answered on 2026-12-22 (above); building them is part of
[PHASE5.md](PHASE5.md), which has open questions of its own.
