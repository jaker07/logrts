# River crossings and the rail grid

Planned 2026-12-27 from the user's playtest. **Built 2026-12-27 and 28 on branch `rail-grid` (with `crossings` in it); in `main` since 2026-12-28 on the user's word, waits for their playtest.**
Points marked **(user)** are the user's decisions; the rest are defaults to be judged in the playtest. All figures go in `rules.json`, `campaign/rules.json` or `terrain.json`.

**Why.**
- **Crossings:** on 23 of the 28 region maps one fallen bridge cuts the two headquarters apart. Ten tanks bring one down in under ten seconds, and the computer mends one only
  when a truck route is cut. A defense is won by shooting one bridge and the engineers sent to it.
- **Supplies:** goods are moved by hand, one at a time, with *Send* and *Keep*, which nobody can follow. The turn already supplies works, factories and forces by itself, but the screen
  says the opposite, and doesn't say that a good is short everywhere rather than in the wrong place.

**A new campaign is needed** for both: the maps change, and so does where goods are kept. An older campaign is refused with a sentence that says why; its file is left alone.

## Tasks

| Task | What | Files it owns | Who | After |
|---|---|---|---|---|
| [x] **P0** Shared shapes | The names the others build on, without behavior: shallow ground, kinds of bridge, stock by grid, fallen bridges of a region and the order to rebuild them | `MapState.cs`, `BattleState.cs`, `Defs.cs`, `CampaignState.cs` | The orchestrator | |
| [x] **C1** Crossings on the maps | Three bridges and a ford on every map with a river | `MapGenerator*.cs`, `terrain.json`, `TerrainView.cs` | Opus | P0 |
| [x] **C2** Building bridges | Pontoons, permanent bridges, tougher spans, two vehicles at a time | `BattleSim.Bridges.cs`, `.Engineers.cs`, `.Movement.cs`, the road part of `BattleSim.cs`, `rules.json` | Opus | P0 |
| [x] **C3** Bridges in the interface | The two tools, what they cost, why not here, how they look | `Hud.Build.cs`, `PlayerInput*.cs`, `BridgesView.cs`, `Alerts.cs` | Sonnet | C2 |
| [x] **C4** The computer crosses | Other crossings, engineers with the army, pontoons | `src/LogRts.Sim/Ai/`, `ai.json` | Opus | C1, C2 |
| [x] **R1** One stock on the grid | The shared pool, automatic delivery by road, who is cut off | `CampaignSim.Network.cs`, `.Supply.cs`, `.Battle.Supply.cs`, `.Battle.Goods.cs`, everything that reads a place's stock | Opus | P0 |
| [x] **R2** Priorities | The order in which uses are served when a good is short; an account of each shortage | `CampaignOrders.cs`, `CampaignSim.Upkeep.cs`, `NationView.Plans.cs`, `.Ordered.cs` | Sonnet | R1 |
| [x] **R3** Starting rails and texts | Rails in `theater.json`, descriptions, help texts | `theater.json`, `descriptions.json`, tests that name rail levels | Haiku | R1 |
| [x] **R4** The Supplies window | Replaces Send, Keep and Shortages; the build window tells the truth | `CampaignScreen.Economy.cs`, `.Bar.cs`, `.Figures.cs`, `.Checklist.cs`, `.Ordered.cs` | Sonnet | R2 |
| [x] **R5** The grid on the map | Rails, who is on the grid, cut-off regions, broken bridges | `TheaterView*.cs` | Sonnet | R1 |
| [x] **R6** Bridges cut the grid | Fallen bridges stay down between battles, cut a region off, and are rebuilt by order | `CampaignSim.Battle.Damage.cs`, `.Battle.Structures.cs`, `.Construction.cs`, `CampaignOrders.Construction.cs` | Sonnet | C1, R2 |
| [x] **R7** The computer's railways | It lays rail, sets priorities, rebuilds bridges | `StrategicAi*.cs`, `campaign/ai.json` | Opus | R3, R6 |
| [x] **D1** Documents and tour | `CAMPAIGN.md`, `UNITS.md`, `UI_GUIDE.md`, `AI_OPPONENT.md`, the tour's and help's words | Those, `CampaignScreen.Tour.cs`, `.Guide.cs` | Haiku | all others |
| [x] **P1** Balance and handing over | Whole campaigns between computers, duels, pictures, the playtest copy | | The orchestrator | all |

**Models.** Opus where a mistake is hard to see or the design is open; Sonnet for work with a clear description; Haiku for data and words. A Haiku task is read line by line before it is merged.

**Waves.** At most three sessions at a time: the computer has six cores and each runs the tests.

| Wave | At the same time |
|---|---|
| 0 | P0 |
| 1 | C1, C2, R1 |
| 2 | C3, C4, R2 (R3 when one of them is done) |
| 3 | R4, R5, R6 |
| 4 | R7, then D1 |
| 5 | P1 |

**Branches.** `crossings` and `rail-grid`, both cut from `strategy-ui` after P0. Bridges come first **(user)**: `crossings` is complete after wave 2 and can be played by itself while the grid is still being built.
It is then merged into `rail-grid`, which R6 needs. `main` waits for the user, and so does every push.

**Shared files.** A task that must touch another's file changes as little as it can and says so. `Defs.cs` and the save formats are P0's; `rules.json` takes additions in each task's own section.

## C1 Crossings on the maps
1. **Three bridges at least on every map with a river (user),** spread out: no two closer than a quarter of the map's width, one of them away from the main road. Roads lead to all three, also at road level 0.
2. **A ford (user):** one shallow stretch, about 40 m wide, that can't be destroyed. Vehicles cross at about a third of their speed; nothing can be built on it. It lies away from the bridges.
3. Neither side has a crossing clearly nearer than the other: the measure the generator uses for deposits (`Unfairness`) counts crossings too.
4. Maps where the river doesn't part the two sides (Port Averil, Brackenford, Vantor, Valdoro) stay open, with three bridges where they have a river.
5. The ford is easy to see from the usual height: lighter water and stones, and its own mark on the minimap.

**Tests:** every region at every road level has three bridges and a ford; with all bridges down the headquarters still reach each other; fairness; the same seed gives the same map.

## C2 Building bridges
1. **Pontoon bridge (user):** laid by engineers from bank to bank over up to 60 m of water. Costs steel and a little fuel; a first try is 30 steel and 10 fuel for the longest. One engineering vehicle needs about 25 seconds.
   Health 150 against a steel bridge's thousands. **Two vehicles on it at a time**; others wait at the end, and both ends take turns, so that nobody blocks it.
2. **Permanent bridge (user):** wherever there is firm ground at both ends, up to 160 m. Expensive and slow: a first try is 15 steel and 5 parts for each 8 m, and 10 seconds of one engineer's work for each. It carries traffic both ways.
   Today the road tool lays one for 2 steel and a third of a second per 8 m; that goes. A road that meets water stops there and offers a bridge.
3. **Tougher spans:** four times the health, so ten tanks need about half a minute. Mending costs less than building anew.
4. What was built stays for the next battle there if it is permanent. Pontoons are gone.
5. A company ordered across chooses by time: a queue at a pontoon counts.

**Tests:** too wide, no bank, no steel; the limit of two holds with 30 vehicles from both ends and all get across; a pontoon falls to a few shots; what stays and what doesn't; save and load halfway. `bench` before and after.

## C3 Bridges in the interface
Two tools beside the road in the engineers' tools. While aiming: the span, its length, cost and time, green where it can be built and the reason in words where it can't. A selected bridge shows its kind, health and how many may cross at a time.
Pontoons are gray-box and look unlike steel bridges from above. The one-line notice of a fallen bridge names which.

**Tests (in-game, engineers):** both tools by mouse, the refusal over a lake, mending.

## C4 The computer crosses
1. **It looks again** when it learns that a bridge has fallen: an army on its way takes another crossing, the ford included, and doesn't gather at a dead end.
2. **An assault takes engineers along** when the way has a bridge that is down. They stay behind the fighting vehicles, and work begins once those hold the bank.
3. **It lays a pontoon** when every bridge on a sensible way is down or strongly watched, and a permanent one only for its trucks.
4. **Engineers lost at a crossing** make that place dangerous (`DangerMap`), so the next go elsewhere instead of one after another.
5. It still never plans to destroy bridges. It gets no knowledge a player wouldn't have.

**Tests:** all three bridges down, the attack still arrives; two of three down, it takes the third; engineers aren't sent under fire three times. `duel --check=3` must pass; 4, 5 and 6 are reported in one line.

## R1 One stock on the grid
1. **The grid (user):** every region of yours joined by rail to a region that is joined to home, through neighbors that both have rail. All of it and home share **one stock**. No limits and no waiting between them.
2. **Everybody else gets goods by road, automatically (user).** Whatever a region off the grid needs is sent from the stock, and what it makes comes back. It takes one turn and is limited by the road's level; so the turn asks for what the next one will need.
   Ports do the same by sea. Rail is what makes it instant and unlimited.
3. **Room** in the stock: 15,000 of each good, and 5,000 more for each region on the grid.
4. **Losing a region** that is on the grid loses its share of the stock, the same share for each place on the grid and home. A raid burns its 15% from that share, and a region that is cut off takes the share with it, so it isn't empty at once.
5. **Battles** on the grid are supplied from the stock; how fast depends on the rail and road levels there, as today. Higher rail levels are for this and for moving forces.
6. **Local nations** have no home: they keep supplying themselves by road.
7. **Rail costs:** the first level 400 steel and 100 parts over 2 turns, the others 800 and 200 over 4 as now.

**Tests:** a gap in the rail cuts off what lies behind it; both entries lost; no good appears or vanishes over 20 turns; a mine off the grid feeds a mill on it; a region taken, raided and cut off; the forecast says what the turn then does.

## R2 Priorities
1. Every use belongs to one of six: **the next operation, forces, repairs, factories, construction, vehicle plants.** That is also the order they are served in when a good doesn't reach.
2. **For a good that is short, the player can change that order (user)**; it stays until changed. Goods that aren't short need no attention.
3. A single project or factory can be marked *first* or *last* within its kind, as factories can today.
4. *Send*, repeating shipments and *Keep* go, with the amounts held back at the start. Sending vehicles stays, in Reinforce and New force.
5. For each short good the view gives: made, bought, used, stock, and who gets how much this turn.

**Tests:** each order of the six is kept; first and last within a kind; with enough of everything the order changes nothing; the account adds up.

## R3 Starting rails and texts
Rail level 1 in Port Averil, Brackenford and Cadmere **(user)**, and mirrored in Port Ysolde, Vantor and Dunmarrow. None anywhere else, the local nations included. Cadmere's is the small link: home stays reachable when the port is lost.

## R4 The Supplies window
1. One window in place of Send and Shortages. **Short goods come first:** "Steel: you make 1,200 and need 1,725 a turn", with the uses below in their order, each with what it asks for and gets, and arrows to move it up or down. The rest is one quiet line per good.
2. The bar says for the chosen place *On the rail grid*, *By road: up to 1,000 a turn, one turn on the way*, or *Cut off*, with the reason.
3. The build window says where goods come from and when a work will really be finished; a work that waits says what for and who gets it instead.
4. Facts and options, no advice.

**Tests (in-game, campaign):** a short good, its order changed and taken back; the three states of a place; pictures at 1920×1080.

## R5 The grid on the map
Rails between regions on the grid are drawn strongly, those off it dimly; the regions on it are marked in the economy view. A region that is cut off has a **broken bridge** on it **(user)**, with what is wrong and *Rebuild bridges* when it is pressed. While Rail is chosen in the build window, the map shows which regions it would join.

## R6 Bridges cut the grid
1. **All the map's own bridges down (user):** the region leaves the grid until they are rebuilt, and so does whatever is reached only through it. By road it gets a quarter of the usual.
2. **Rebuild bridges (user):** an order from the map or the region's bar; a first try is 400 steel and 100 parts, done at the end of the next turn. All down never mends by itself. With one still standing the rest is mended over the turns as today.
3. **Bridges are kept between battles.** Today only those the player built are; the map's own are whole again each time. One that is down at the start of a battle is down for both sides, and the ford is there.
4. Fights that are worked out never bring down all bridges. So this comes only from battles the player fights.
5. Blowing up your own bridges now costs something: the summary after the battle says "Merrow Plain is off the rail grid".

**Tests:** down, off the grid, rebuilt, on it again; what lies behind; the next battle starts with them down; taken by the enemy while down.

## R7 The computer's railways
It joins regions to the grid where that brings most: mines and factories first, then the front. It rebuilds bridges at once if that cut something off, and changes priorities when a shortage stops its plants. Both major nations play by the same rules as the player.

**Tests:** by turn 10 it has joined at least two regions; whole campaigns between computers at each level end as often and as evenly as before.

## P1 Balance and handing over
Whole campaigns and the campaign's battles before and after; how long a defense lasts with all bridges shot down; duels; all rule tests and in-game sections; pictures of every new screen. Then a new playtest copy with its own save folder, and the exact command.

**Measured 2026-12-28** (everything together):

| Whole campaigns, 400 at equal levels and 400 of hard against easy | Before | Now | Limit |
|---|---|---|---|
| Turns a war takes | 30.4 | 27.7 | |
| A winner between turns 25 and 60 | 327 | **257** | 300 |
| Most wins for one nation at equal levels | 233 | 257 | at most 275 |
| Hard beats easy | 342 | **293** | 300 |
| No essential good at nothing for more than 5 turns | 390 | **255** | 350 |
| The same, without turns when only the vehicle plants went short | | 334 | |
| At least 10 regions change hands | 367 | 380 | 350 |

- Wars end a little sooner: goods are at the front at once. With no *Keep* any more, vehicle plants use electronics up.
- **All bridges down no longer saves a defense** (`campaigns --battles --kind=defense --bridgesdown`, 12 battles): the attacker won 8 of 12 with the bridges standing and 8 of 12 with all of them down.
  In most the fight ended as fast; in one it took 33 minutes instead of 17.
- `duel --check=3` holds. The computer took other ways only in the rule tests: in eight logged duels no bridge fell.

## Risks
- **A slow start.** Fewer rails and a turn on the road could starve the first turns. The starting stock and the first rail's price are the two figures to turn.
- **Attacks may become too strong** once the river no longer holds them. Watched in P1; the ford's speed and the pontoon's health are the figures.
- **The turn at a pontoon** is the hardest part of C2. If queues misbehave, one direction at a time in blocks is the simpler fallback.
- **Every battle map changes,** so figures measured before aren't comparable. P1 measures anew.
