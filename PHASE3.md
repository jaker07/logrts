# Phase 3: sandbox slice

Status: **Finished; this file is a record, with no work left in it.** All six milestones are built and playtested in parts. The scripted raids and
the `buildup` setup it mentions were replaced by the AI opponent ([AI_TASKS.md](AI_TASKS.md)) and removed. The goal and the finish line come from
[DESIGN.md](DESIGN.md), section 12: a buildup operation that is satisfying to play from start to finish.

## Where we start

| Already works | Missing |
|---|---|
| All production buildings and recipes, including ammunition and strike drones | Anything that consumes ammunition, strike drones, or vehicle fuel |
| Diesel generators burning fuel | Weapons, damage, destroyed units and buildings |
| Headquarters, forward depots, convoys over roads | An enemy that does anything: only the stress test places enemy units, and only the player owns buildings |
| Supply arriving at entry points | Control network, seeing and losing sight of the enemy |
| Vehicle plant build queue, save and load, headless tests | An end to the battle and a battle result |

New units and buildings are gray boxes.

## Milestones

Each one is a branch and a pull request, playable on its own, with headless tests. You play it and
say what feels wrong before the next one starts.

### 1. Fuel and resupply

- Vehicles burn fuel as they move, and a little while idling.
- Units near the headquarters or a depot refuel from its stock.
- Out of fuel: the unit crawls (a value in `rules.json`, so it can be tuned).
- Fuel bars shown when low or selected ([STYLE_GUIDE.md](STYLE_GUIDE.md), section 8), and a warning.
- **Retune the fuel figures.** A tank now carries 80 fuel and burns 4 per km, so it goes 20 km
  on a map 2 km wide: it would almost never run dry, yet filling six tanks takes one refinery about
  27 minutes. It needs a smaller tank and a higher burn.

**Done when:** an army that drives far from its bases runs out, and a forward depot fixes it.

**Built** with these figures (`units.json`, `rules.json`), all open to tuning:

| Vehicle | Tank | Burn per km | Range | Idle per minute |
|---|---|---|---|---|
| Main battle tank | 24 (was 80) | 8 (was 4) | 3 km | 0.5 |
| Recon vehicle | 12 | 2.5 | 4.8 km | 0.2 |
| Armed robot | 6 | 2 | 3 km | 0.1 |
| Cargo truck | 16 | 1 | 16 km | 0.2 |

An empty vehicle moves at 20% speed, "low" is under 25%, and a pump gives 3 fuel a second. Filling
all six tanks now takes a refinery 8 minutes, and moving the starting combat force 1 km costs 70 fuel.
New vehicles took their first tank from the base's stock; since 2026-12-22 they come with full supplies. Enemy vehicles burn nothing.

### 2. Combat and ammunition

- Weapons as data: range, damage, rate of fire, ammunition per shot.
- Health and ammunition bars, destruction of units and buildings, and wrecks that fade.
- Units pick targets in range on their own; attack and attack-move orders.
- Depots resupply ammunition. Out of ammunition: the unit can't fire.
- Direct fire hits instantly, with a tracer drawn for show. It is much cheaper than simulating shells.
- Cannon and explosion sounds, which exist but play only in the showroom today.
- Rerun the 1,000-unit benchmark with everyone fighting.

**Done when:** two groups fight it out readably, and the benchmark still holds 60 fps.

**Built** with these figures (`units.json`), all open to tuning:

| Unit | Health | Armor | Range | Damage | Armor pierced | Shots a minute | Shots carried |
|---|---|---|---|---|---|---|---|
| Main battle tank | 400 | 10 | 220 m | 60 | 5 | 15 | 12 |
| Recon vehicle | 150 | 4 | 180 m | 12 | 1 | 60 | 40 |
| Armed robot | 100 | 3 | 130 m | 8 | 0 | 75 | 50 |
| Drone launch vehicle | 150 | 2 | 500 m | 100 per drone | 10 | 120 launches | 12 drones |
| Engineering vehicle | 150 | 4 | none | | | | |
| Mobile command post | 200 | 3 | none | | | | |
| Fuel tanker, supply truck | 130 | 1 | none | | | | |
| Cargo truck | 120 | 0 | none | | | | |

Armor cuts the damage a vehicle takes. A weapon ignores as many points of it as it pierces, and
every 10 points left halve the hit (`rules.json`): a tank's shot does 40 to another tank and the
full 60 to a truck. Buildings have no armor.

The **Skirmish** setup (in the menu) puts an enemy group and depot a short drive from the base.
Enemy units hold their ground and have unlimited ammunition. A plain move fires on the way past;
attack-move (F) halts to fight. Shots need no line of sight yet (milestone 4), and turrets don't
turn to aim.

### 3. Outposts and raids

> **Changed after milestone 6 of the AI opponent:** the scripted raids, the `raids` setup list and the **Buildup operation** setup (`operation.json`) were removed; the computer opponent in **Base against base** raids convoys and depots itself ([AI_OPPONENT.md](AI_OPPONENT.md)). Outposts and guards remain, in the **Skirmish** setup. The description below is how it was built.

- Enemy buildings and guard units, placed by the battle setup file. The enemy has no economy.
- Raids enter from the map edge on a schedule and go for convoys and depots.
- Alerts when something of yours is under attack, with a key to jump there.
- A logistics overlay showing depot ranges, convoy routes, and shortages.
- Losing a depot or a truck loses what was in it.

**Done when:** unguarded supply lines get hurt, and escorting or patrolling them helps.

**Built** as the **Buildup operation** setup (`operation.json`, in the menu), all open to tuning:

- Three enemy outposts, each a depot with guards, on the far side of the map. Guards hold their ground.
- A light raid (2 recon vehicles, 2 robots) at 5 minutes, then every 3.5 minutes. A heavier one
  (2 tanks, 1 recon) at 12 minutes, then every 7. No new raid while 16 raiders are still about.
- A raid enters at a map edge at least 300 m from the headquarters and your depots, and picks a
  depot or a spot on a convoy route. With neither, it waits on a supply road. It moves on when its
  depot is gone or it has had nothing to shoot for 90 seconds.
- A destroyed truck takes its load; a destroyed depot takes its stock, its routes and the trucks inside.
- Attack alerts (J jumps there) and a supply view (L).
- There is no patrol order yet: guard a road by parking units beside it or escorting by hand.

### 4. Control network and sight

- Units have a sight range. Enemies nobody sees are hidden.
- The headquarters and a new **mobile command post** project network coverage, shown as an overlay.
- Units in coverage share what they see. Robots and drones outside it keep their last orders,
  react slower, aim worse, and take no new orders.

**Done when:** pushing past coverage is a real risk, and bringing a command post removes it.

**Built** with these figures (`units.json`, `buildings.json`, `rules.json`), all open to tuning:

| | Sight | Weapon range | Network radius |
|---|---|---|---|
| Headquarters | 300 m | | 500 m |
| Mobile command post | 150 m | none | 350 m |
| Recon vehicle | 400 m | 180 m | |
| Main battle tank | 190 m | 220 m | |
| Armed robot (autonomous) | 170 m | 130 m | |
| Cargo truck | 150 m | none | |
| Forward depot | 250 m | | |

- A tank sees less far than it shoots, so it needs a scout and coverage to use its full range.
- A robot out of coverage does 60% damage, takes 1.5 s to open fire on a new target, and takes no
  orders, including stop. It carries on with its last one.
- An attack on an enemy you lose sight of turns into an attack-move to where it was.
- **Fog of war:** ground you have never seen is nearly black. Ground you have seen but can't see now
  is dimmed, and shows the enemy vehicles, buildings and bridges as you last saw them; nothing there
  updates until you look again. A remembered vehicle can't be targeted; a remembered building can.
  Woods hide ground from the fog as they hide vehicles from it (see Terrain, cover).
- Scripted enemies are always linked, keep no fog memory, and don't forget where yours are once found. In base
  against base the enemy has fog and needs a network as you do.
- Roads and bridges the enemy builds show only once you have seen them.
- The command post is built at the vehicle plant; the buildup operation starts with one.
- The network view (N) also shows while a robot or command post is selected. Coverage is clear in
  the middle and colors only toward its edge. Its links between nodes don't animate yet.

### 5. Strike drones

- A new **drone launch vehicle** that loads strike drones at a depot.
- Order it to launch at an area; drones hunt enemies within a leash range on their own.
- Drones are lightweight objects with their own limit, apart from the unit count.

**Done when:** the chain from drone factory to launch vehicle is worth building and supplying.

**Built** with these figures (`units.json`), all open to tuning:

| Launch vehicle | Drones |
|---|---|
| Carries 12, sends 4 per order | 100 damage, 40 m/s, 45 s of battery |
| Launches up to 500 m away | Hunt within 150 m of the chosen point, see 100 m |

- **G**, then click an area. A vehicle out of range drives closer first. Right-clicking an enemy
  sends a salvo at where it is.
- A drone picks the nearest target it can see that other drones won't already destroy. With
  nothing to hit, it circles until its battery is flat and is lost.
- Drones spot for their side. In coverage they also use what others see; outside it they do 60% damage.
- Empty racks load from a headquarters or depot that has strike drones, one a second. A depot needs
  its own convoy route for them.
- Drones have their own limit of 300. Nothing can shoot them down yet (Phase 3 has no enemy drones
  or air defense).
- The buildup operation starts with one loaded launch vehicle.

### 6. A whole session

- Win and lose conditions, and ending early from the menu.
- A battle result file: region control, surviving units and their damage, leftover goods,
  buildings built and lost, casualties ([CAMPAIGN.md](CAMPAIGN.md), section 9).
- A result screen, then a balance pass over a full session: costs, raid timing, supply rates.

**Done when:** you play start to finish and want to play again.

**Built:**

- You win the buildup operation by destroying all three enemy depots (guards can be left alive),
  and lose if the headquarters is destroyed. There is no time limit. **End battle and see the
  result** in the menu stops early. The top bar counts the outposts left.
- The result screen lists time, region held or lost, outposts, survivors and how many need repair,
  losses, buildings built and lost, road built and leftover goods. The same is written to
  `%APPDATA%\Godot\app_userdata\LogRTS\results\` as JSON. Goods are only the player's; there is
  no captured equipment or manpower yet.
- Balance changes from headless full-session runs: an **assault on the headquarters** (5 tanks,
  4 robots) at 25 minutes, then every 8, since raids otherwise never went for it; headquarters
  health 6,000 (was 2,000), because one light raid could destroy it before an army got home.
- Fixed: units shoving each other could strain at one spot until they ran out of fuel.

**Not verified:** that the operation can be won. Simple scripted strategies, using only the
starting army and no production or depots, cleared at most 2 of 3 outposts before losing the
headquarters. No longer to be done: that setup was removed.

## After the milestones

Changes asked for in playtesting.

- **Engineering vehicles** build everything. A placed building is only a site until one is beside
  it, and roads are laid only as far as one can reach. They are built at the headquarters or a
  vehicle plant; the sandbox, skirmish and buildup setups start with two.
  - A free one takes the oldest job nobody is on. More can be sent by selecting them and
    right-clicking the site or planned road; each adds its full rate, up to four (`rules.json`).
  - A move or stop order takes one off its job, and it then only picks up work ordered later.
  - Dragging a box over units leaves engineers out, unless there is nothing else in it.
- **Roads** run at any angle and curve. They are still stored as map cells, which may join corner
  to corner; views and trucks follow a smoothed line through them.
- **Companies** are up to ten numbered groups of vehicles (Ctrl+number), each with a card in
  the bar's fight mode and a panel for removing vehicles, adding the nearest unassigned one of a
  type, or disbanding.
  - A vehicle is in one company at most; trucks can't join. An empty company is gone.
  - A company ordered together marches in formation at the pace of its slowest vehicle: whoever
    gets ahead slows or waits, and stragglers drive flat out.
  - It halts (on arrival, or on X) facing the way it was going, in ranks by armor, with support
    vehicles at the back. Armor is described under Combat above.
  - Support vehicles have their own slots at the top of the panel: one command post, three fuel
    tankers and three supply trucks.
- **Fuel tankers and supply trucks** top up any friendly vehicle within 45 m that drops below 25% (50% since 2026-12-22),
  until it is full. An empty one drives to the nearest base with stock, refills, and returns to its
  company. Ordered about with its company while refilling, it finishes the trip first.
  - They are built at the headquarters or a vehicle plant. The sandbox starts with two of each and
    a command post.
  - Engineers in a company don't take up jobs by themselves; they can still be sent to one.
- **Status displays** are as in [STYLE_GUIDE.md](STYLE_GUIDE.md), section 8.

### Terrain

- **Ground** uses CC0 photo textures (`game/assets/textures`), with ragged borders, rock on steep
  slopes and stony wet banks. Flat grassland in parts of the map is drawn as farm plots, and drifts of
  long grass grow on open ground. Both are looks only: they don't affect movement or sight.
- **Relief:** open country rolls in ridges and hollows and rivers sit in valleys, more so with a
  region's `hilliness`. Only slopes steep enough to be rock block driving, and very uneven spots can't
  be built on. Height doesn't affect sight. The ground is shaded as if steeper than it is, so the
  relief reads from above.
- **Sky and water:** a photographed sky lights the scene, with haze in the distance; water ripples
  and is clear in the shallows.
- **Trees** grow in ragged woods, small groves, and lines along field edges and river banks. They are
  built in code from photographed leaves and bark. Wooded cells still slow vehicles.
- **Cover** (`rules.json`, `cover`): a vehicle among trees is noticed at 45% of the usual sighting
  distance, and one with trees between it and the lookout at 65%. Drones look over tree lines but not
  into them. Tech can change a vehicle's `concealment` or `scouting` stat. What another unit reports
  over the network is still seen at any distance.
- **Bridges:** a road over water is a steel truss bridge (`rules.json`, `bridge`: health 900, armor
  6). Units never shoot one on their own; attack-move (F) onto it, or aim a drone salvo at it. A
  fallen bridge stays in the river, can't be crossed, and takes vehicles on it down with it.
  Engineering vehicles repair it for 12 steel per cell of road. The enemy can attack bridges too, but
  nothing in their raids chooses to yet.

### Building and supply

- **Costs:** buildings and vehicles are paid for when ordered. Buttons grey out, with what is
  missing in red. Calling off anything unfinished returns its goods;
  demolishing a finished building returns half.
- **From home:** a list at the top right shows what arrives at each entry point, how fast, what is waiting there and
  whether a convoy collects it. Rates are rolled per map until the campaign sets them.
- **Remote mines and wells:** buildable beyond the bases; an automatic route brings their output to
  the nearest one by road (tanker for oil, cargo truck for ore). They need no base power.
- **Vehicles** are drawn and take up room at 1.5 times their listed size (`rules.json`, `vehicleScale`),
  and roads are wider to suit.

### Convoys and escorts

- Supply lines are always drawn faintly on the ground. Click one (or its list button in a base's
  panel) to design its convoy.
- **Design:** up to 7 vehicles, at least one carrier. Cargo trucks carry any solid good and fuel;
  fuel tankers carry crude oil and fuel; supply trucks carry ammunition and strike drones. Escorts are
  armed vehicles. A line without a design runs plain trucks as before.
- **Convoys:** each is added only if every vehicle of the design is free: idle at a base, in no company.
  A convoy drives at the speed of its slowest vehicle and sets out only when whole.
- **Attack:** when an enemy comes within its own range of a convoy's vehicle, the escorts leave the road
  and go for it (no farther than 300 m from where the fight began). Carriers drop the speed limit; one
  whose road leads toward the attacker turns back to the other end. All carry on 5 s after it is over.
- **Losses:** replaced automatically from free vehicles. A convoy that can't be made whole finishes the
  run it is on and then waits; the line turns red and an alert is raised.

### Company supply lines

- Every company gets a supply line of its own, from the nearest base to the middle of the company
  (not counting vehicles away on the line). It follows the company, and moves to another base once
  that one is clearly nearer. Click it, or the supply line button in the company's panel.
- Its convoys are made of the company's own vehicles: fuel tankers and supply trucks to carry, armed
  vehicles to escort. They drive across country and need no road.
- A convoy gathers at the base and loads. It sets out when the company is away from the base and some
  vehicle is under 75% fuel or ammunition, tops everyone up to full, and goes back.
- Attack, replacement and the red "short" state work as on other lines. Replacements come only from
  the company.
- Until a convoy is designed, tankers and supply trucks go back to refill on their own, as before.

## Not in this phase

Jamming, signals detection and electric vehicles (Phase 5). Aircraft, air defense and cyber
(Phase 6). Capturing buildings and repairing vehicles: still not built, and in no phase's plan yet. The full-economy enemy is built (Phase 3b).

## Decisions needed

All settled or overtaken; kept as a record.

| Question | Proposal |
|---|---|
| What ends a session? | Built as proposed: win by clearing every outpost; lose if the headquarters is destroyed; no time limit |
| Out of fuel | Crawl slowly, not stop, so a mistake is recoverable |
| New units | The mobile command post and the drone launch vehicle; engineering vehicles, fuel tankers and supply trucks added after playtesting |
| Supply trucks to the front | Later: units resupply at depots first. DESIGN.md has both |
| Hiding unseen enemies | Hide the units; no dark shroud over the terrain |
| Enemy drones | None this phase, so no counter-drone units are needed yet |
| Raid behavior | Plain C# in the simulation. DESIGN.md lists LimboAI for this, but it is a Godot add-on and the simulation runs without Godot |

## Technical notes

- Destroyed units need removal from the unit array and its id lookup; nothing removes units today.
- Health, fuel, ammunition and targets join the `Unit` struct, and the save version goes up.
  Old saves will not load.
- Target searches use the existing spatial hash. A tick averages 1.8 ms with 1,000 units now.
- Owner checks that assume the player (`TickTruck`, road payment, starting buildings) need to
  handle enemy property.
