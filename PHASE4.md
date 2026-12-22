# Phase 4: strategic layer prototype

Status (2026-12-22): **Done, 4A to 4F.** What is left goes on in Phase 5 (listed under F4). The work list for the turn-based layer described in [CAMPAIGN.md](CAMPAIGN.md).

**Finish line** (from [DESIGN.md](DESIGN.md), section 12): a full campaign can be played with every battle
auto-resolved, and headless simulations show a sensible economy.

**Beyond the finish line:** the player's own battles can already be fought in real time. That was Phase 5's first task and is
**not to be built again**. What is left of Phase 5 is listed under F4, and only there.

## The phases at a glance

Phase 4 is split into six smaller phases, 4A to 4F, done in order. One model does everything in a phase, so you
only switch models between phases.

| Phase | Model | Effort | Tasks | What you have at the end |
|---|---|---|---|---|
| **4A. Campaign core** | Sonnet 5.6 | medium | 5 | Two nations on a theater map, turns that advance, save and load, and the map on screen |
| **4B. Economy and supply** | Sonnet 5.6 | medium | 6 | Production, research, trade and goods moving through the region network |
| **4C. War and opponent** | **Opus 5.6** | high | 6 | Operations, auto-resolve and a strategic AI: whole campaigns play themselves, headless |
| **4D. Content** | Haiku 5.5 | medium | 3 | About 30 technologies, 12 events, and the trade and nation data |
| **4E. Interface** | Sonnet 5.6 | medium | 7 | You can play a campaign from start to finish |
| **4F. Balance and close** | **Opus 5.6** | high | 4 | A sensible economy, your playtest notes worked in, a handover to Phase 5 |

### Why these models

| Model | List price per million tokens, in / out | Used for |
|---|---|---|
| Haiku 5.5 | $0.10 / $0.50 (five times that for prompts over 100,000 tokens) | Filling in data whose format, limits and tests already exist |
| Sonnet 5.6 | $2 / $10 | Code with a clear specification: data model, economy rules, interface |
| Opus 5.6 | $4 / $20 | Work where the right answer has to be found: the combat model, the strategic AI, balance |
| Fable 5.2 | $8 / $40 | Not planned. Only if Opus is stuck on C4, C5 or F2 after the rounds allowed there |

This split is a judgment, not a measurement. It follows what worked for the AI opponent ([AI_TASKS.md](AI_TASKS.md)):
Sonnet for specified systems, Opus for planning behavior and tuning.

- **4A and 4B are separate** although both use Sonnet, so that you see the map and correct it before the economy is
  built on it.
- **4D comes before 4E** so that the tech tree and event windows are laid out around the real content.
- If a Sonnet or Haiku task fails its tests after three attempts, do **that task** with the next model up, then go back.

## Progress

Tick a task when its tests pass and the user has seen the result. **Unticked doesn't mean unbuilt:** the notes say what is left.

- [x] A1 Project, campaign data and docs
- [x] A2 The theater
- [x] A3 Campaign state, orders and the turn
- [x] A4 Save, load and the campaign runner
- [x] A5 The map on screen
- [x] B1 Facilities and production
- [x] B2 The supply network
- [x] B3 Equipment, manpower and upkeep
- [x] B4 Research
- [x] B5 Trade and relations
- [x] B6 Construction and energy
- [x] C1 Forces, movement and what a nation knows
- [x] C2 Auto-resolve
- [x] C3 Operations and the turn's other fights
- [x] C4 War support, victory and events
- [x] C5 The strategic AI
- [x] C6 Campaign checks
- [x] D1 Technologies
- [x] D2 Events
- [x] D3 Nations and market

Marked complete by the user on 2026-12-22. Changed since they were built by F3; UI_GUIDE.md section 11 is current:

- [x] E1 Shared interface parts
- [x] E2 Campaign screen, top bar and reports
- [x] E3 Regions and overlays
- [x] E4 Economy mode
- [x] E5 Research and the tech tree
- [x] E6 Military mode and the operation window
- [x] E7 Starting, saving and ending a campaign

Marked complete by the user on 2026-12-22:

- [x] F1 First sweep and diagnosis
- [x] F2 Tuning
- [x] F3 Playtest rounds
- [x] F4 Handover to Phase 5

## Decisions

Settled with the user on 2026-12-21:

| Question | Decision |
|---|---|
| Turn length | Two weeks |
| Winning and losing | Hold most of the key regions for several turns, or drive the enemy's **war support** to zero |
| Local nations | They own regions, trade, allow or deny transit, can join a side through events, and defend themselves. They never attack |
| Playable nations | Two, with the vehicles that exist now, one shared tech tree and a few nation bonuses. Separate rosters and trees wait for Phase 6 |

Taken by this plan. Say so if you want any of them different:

| Question | Plan |
|---|---|
| Playing battles | Brought forward from Phase 5 at the user's word (F3, round 2): the player's attacks, raids and defenses are played or auto-resolved. Everything else is auto-resolved |
| Operations | Buildup, offensive, defense and raid. Amphibious and airborne wait for Phase 6 |
| Theater | One handcrafted theater, 28 regions, invented geography, both homelands off the map |
| Air, naval, cyber, reactors | Left out, except sea links that carry supply. No aircraft exist yet |
| Art | The map is drawn in code. No paid generation; tech slots reuse unit, building and goods icons |
| Tuning | At most three rounds before the user decides (F2), so that checks can't hold the phase open |

## How to run a task

Start a new session for each task, choose the phase's model and effort, and say: **"Do task F3 from PHASE4.md."**
At the end of a phase, look at what its **Your check** line names before starting the next.

**The task texts of 4A to 4E are kept as a record**, not as work to do. Where they differ from CAMPAIGN.md, UI_GUIDE.md section 11 or
the data files, those are right.

## Rules for every task

1. Read [CLAUDE.md](CLAUDE.md), the *Decisions* and *Architecture* sections here, the CAMPAIGN.md sections the task
   names, and the files it touches, before changing anything. Interface tasks: [UI_GUIDE.md](UI_GUIDE.md) as well.
2. Work on the phase's branch: `phase-4a-core`, `phase-4b-economy`, `phase-4c-war`, `phase-4d-content`,
   `phase-4e-interface`, `phase-4f-balance`. Ask before committing. Never merge to `main`.
3. Do only this task. If something else looks wrong, say so in the report and leave it.
4. **Battles on their own must not change.** The sandbox, skirmish and base against base play as before, unless a task says otherwise.
5. Figures go in data files, never in code. Those in this plan are starting points for 4F.
6. Tests named in a task are required, with those names, in `src/LogRts.SimTests/CampaignTests.cs`
   (`public static partial class Tests`). Follow `// Adding a test` in `Tests.cs`.
7. Never weaken, delete or skip a test to make it pass.
8. Before reporting, the whole headless suite passes and stays under 20 seconds. Run in-game sections where a task
   says so.
9. Changing what a campaign saves means raising `CampaignSave.CurrentVersion`.
10. Report in a few sentences: what changed, what to look at, what wasn't checked. Tick the task here.

**Stop and ask the user when** the same test fails after three different attempts, an existing test fails for no plain
reason, the code isn't as the task describes it, a decision above gets in the way, or something would cost money.

---

# Architecture

## Where things go

| Path | Contents |
|---|---|
| `src/LogRts.Campaign` | The strategic simulation: plain C#, no Godot. References `LogRts.Sim`; **nothing in `LogRts.Sim` may refer to it** |
| `game/data/campaign/` | `rules.json`, `theater.json`, `nations.json`, `market.json`, `events.json`, `ai.json` |
| `game/data/tech.json`, `units.json` | Extended, not copied: both layers read the same definitions |
| `src/LogRts.SimTests` | `CampaignTests.cs` (rules), `Campaigns.cs` (whole campaigns, like `Duel.cs`) |
| `game/scripts/campaign/` | The campaign screen and its views |

## Main types

```csharp
CampaignData    // GameData plus the campaign files, validated on loading, ids resolved to indices
CampaignState   // everything that is saved: Turn, Rng, Nations, Regions, Forces, Agreements, Reports
CampaignSim     // Data + State; string? Give(int nation, CampaignOrder order); void EndTurn()
CampaignOrder   // one small class per order; saved with the state until the turn ends
NationView      // what one nation knows; the interface and the AI read this, never the enemy's state
```

- **One way in.** The player, the AI and tests all act through `Give`, which returns an error text or null, as orders
  do in `BattleSim`. The AI gets no order the player doesn't have.
- **Everything seeded** from `State.Rng` (the existing `Rng`). The same start and orders give the same campaign.
- **No events or callbacks** out of the simulation: a turn leaves a list of `TurnReport` rows (kind, nation, region,
  figures), which the interface and the logs both read.

## The turn

`EndTurn` runs these steps in this order, for all nations at each step. One partial file of `CampaignSim` per step.

1. Orders of the AI nations are given.
2. Production, at home and in the theater
3. Research
4. Trade
5. Supply: goods move through the network
6. Upkeep, reinforcement and repair
7. Movement of forces
8. Operations, then the turn's other fights
9. Control of regions, damage, casualties, war support
10. Events, reports, and the check for victory

## The bridge between battle and campaign figures

**One level of a facility makes in a turn what one such building makes in `turnMinutes` (60) minutes of battle.** The
recipes are the shared ones, so the chain keeps its proportions, and one turn's output is on the scale of one battle:

| Good | One facility level, per turn | Home supply in a 60-minute battle today (average) |
|---|---|---|
| Steel | 1,350 (steel mill) | 1,200 |
| Fuel | 1,440 (refinery) | 1,200 |
| Parts | 900 (machine shop) | 900 |
| Electronics | 480 (electronics plant) | 144 (4 a minute, arriving in 60% of battles) |

Tech reaches the campaign through `ResolvedStats`, one per nation: a refinery that is 20% faster in battle is 20%
faster here. Modifiers that only matter here use the target `campaign:<subject>`, which battles already ignore.

---

# Phase 4A: Campaign core (Sonnet 5.6, medium)

## A1 Project, campaign data and docs

**Read:** CAMPAIGN.md 2, 4 and 5; `Defs.cs`; `Directory.Build.props`; all three `.csproj` files.

**Build:**
1. The project `src/LogRts.Campaign`, set up like `LogRts.Sim`, in the solution, and referenced by the tests and the game.
2. `CampaignData.Load(Func<string, string> read, GameData data)` with the same strict JSON options as `GameData`. A wrong
   id or an impossible figure is refused with the file and id in the message.
3. `rules.json` with `turnMinutes`, `turnDays` (14), and a section per later subject as it is needed.
4. `nations.json`: two major nations with the ids `west` and `east` and three local ones (`local_a`, `local_b`,
   `local_c`): name, color, starting goods, home facilities, relations, traits (B4 fills these in). Ids never show, so
   names can change later. **Propose three invented names for each nation and ask the user to choose.**
5. Docs: list this file in `CLAUDE.md` and in DESIGN.md section 12, and the new project in `README.md`.

**Tests:** `CampaignDataLoadsAndRefusesUnknownIds`; `TheBattleKnowsNothingOfTheCampaign` (the `LogRts.Sim` assembly has no
reference to `LogRts.Campaign`).

## A2 The theater

**Read:** CAMPAIGN.md 2 and 4.2.

**Build:**
1. `theater.json` holds the map as **rows of characters**, 64 × 40, one character per region and `.` for sea. It can be
   written and corrected by hand, and borders, neighbors, coasts and centers are all worked out from it.
2. Each region: id, name, terrain, owner, urbanization, fortification, `key` (counts for victory), deposits (good and size
   1 to 3), road, rail and port levels (0 to 3), facilities with levels, population, and a battle map seed.
3. 28 regions: a main front, a secondary coastal flank, three local nations between or beside the majors, two entry
   regions for each major nation at opposite sides, and 7 key regions: 2 near each major nation and 3 contested.
4. Oil and rare earths lie mostly where they must be fought or traded for.
5. `Theater`: neighbors by index, land and sea links, centers, and border lines for the map to draw.

**Tests:** `EveryRegionIsOnePieceAndReachable`; `BothSidesStartEvenOnTheTheater` (key regions, deposits and infrastructure within 10%
of each other); `EntryRegionsHaveARouteToTheFront`.

## A3 Campaign state, orders and the turn

**Read:** *Architecture* above; CAMPAIGN.md 1.

**Build:** `CampaignState`, `CampaignSim.New(data, seed, playerNation, difficulty)`, `Give`, and `EndTurn` with all ten
steps in place, most of them empty. Regions have an owner, a controller, damage per facility and a stock per good; each
nation has a home stock. `TurnReport` with its kinds. The date is worked out from the turn.

**Tests:** `ATurnRunsItsStepsInOrder`; `TheSameSeedAndOrdersGiveTheSameCampaign` (20 turns, compared as saved bytes);
`AnOrderForAnotherNationsRegionIsRefused`.

## A4 Save, load and the campaign runner

**Build:**
1. `CampaignSave`, in the manner of `SaveGame`: compressed JSON, a version of its own, and the ids it depends on.
2. `Campaigns.cs`: `-- campaigns --seeds=1-8 --turns=60 [--log=FOLDER]` runs campaigns side by side and prints one row for
   each nation. The word is `campaigns`, so that `-- campaign` still picks tests by name.
3. The log has one line per report, so that a campaign can be read turn by turn.

**Tests:** `ACampaignContinuesTheSameAfterSavingAndLoading` (5 turns, save, load, 5 more; same as 10 straight).

## A5 The map on screen

**Read:** UI_GUIDE.md 11; STYLE_GUIDE.md 16.

**Build:**
1. `--campaign` starts the game in `CampaignScreen` instead of a battle, as `--showroom` does today.
2. `TheaterView` draws the regions from `Theater`: smoothed borders, a muted relief from noise, sea and coast, a tint by
   controller (blue, red, muted for the others), front lines, names, roads and rail, cities, and marks for key and entry
   regions. Wheel zooms, middle drag moves, hover outlines faintly, click outlines in white.
3. The turn number and **End turn** at the top, as plain as possible. E2 replaces it.

**In-game:** a new section `campaign` in `InputTest`, started with a campaign of its own: click a region, end a turn.

**Your check:** is the geography interesting? Which regions do you want moved, renamed or reshaped? This is the
cheapest moment to change the map.

---

# Phase 4B: Economy and supply (Sonnet 5.6, medium)

Until 4C there is no fighting: both majors only produce, build and ship.

**Built and checked.** Where the tasks below left something open, or a better way showed itself:

- Vehicle lines work in step 6, after supply, not in step 2. Run first, they took all the steel at home before any could
  be sent on.
- Lines leave alone what a place is told to keep; each major starts by keeping some steel, parts and electronics.
- Local nations' facilities burn no fuel: they have no home to ship it to them.
- Vehicles bought as arms need crews, as built ones do.
- Crews not named in B3 (recon 3, engineers 2, command post 4, drone launcher 3) are starting points.
- No technology unlocks anything yet; D1 decides which should.
- Vehicles go from the pool to a region by order (B2.2), weighing their steel, after goods sent by order. They join a
  force there. C1 builds forming, moving and reinforcing on this.
- Fuel is not yet "the largest thing shipped early" (B6.3): nothing leaves home in the first turns, because the theater's
  own refinery, mines and mills cover its factories. Forces (C1) should change that; check it in F1.
- Left alone, stores fill to their limits and about 3,000 unused vehicles pile up per side in 60 turns. Nothing spends
  them before 4C and the AI's orders (C5); tune in F1 and F2.

## B1 Facilities and production

**Read:** CAMPAIGN.md 4; DESIGN.md 8.3; `recipes.json`, `buildings.json`.

**Build:**
1. Facilities are the building types that have a recipe, with a level, at home or in a region. Output per turn: recipe
   cycles in `turnMinutes` × level × production speed × (1 − damage).
2. Extraction needs a deposit; the deposit's size caps the level. Home has small deposits of its own (`nations.json`).
3. Facilities take inputs from the stock where they stand. When it isn't enough for all, it is shared by the player's
   priority (high, normal, low, off), then evenly. Work in the order of the chain, so that ore can become parts in one turn.
4. Storage limits per region and at home; what doesn't fit is lost and reported.

**Orders:** set a facility's priority. **Tests:** `AFacilityLevelMakesATurnsWorthOfItsBattleBuilding`;
`ShortInputsGoToHighPriorityFirst`; `ADamagedFacilityMakesLess`.

## B2 The supply network

**Read:** CAMPAIGN.md 4.3, 4.4.

**Build:**
1. A link joins two neighboring regions, or two ports by sea. Its capacity per turn comes from the lower road and rail
   levels of its two ends; each entry region also has a limit on what comes in from home, set by its port or rail level.
2. Goods weigh 1 each; equipment weighs by its steel cost. Damage and an unfriendly controller cut capacity. A nation uses
   its own regions and those that allow it transit.
3. Requests, in this order: the next operation, forces' upkeep, facility inputs, goods sent by order, then surplus home.
4. Each request is filled along the shortest route that has room, then the next shortest, until it is full or nothing is
   left. Ties go by region index. What went through each link is kept for the overlay.
5. Goods arrive within the turn. Distance costs capacity, not time.

**Orders:** send goods from one place to another, once or every turn; set how much a region keeps.

**Tests:** `GoodsStopAtTheNarrowestLink`; `AFullRouteSpillsIntoTheNextShortest`; `ACutRegionGetsNothing`;
`AnOperationIsSuppliedBeforeAFactory`; `NothingIsMadeOrLostInTransport` (totals before and after).

## B3 Equipment, manpower and upkeep

**Read:** CAMPAIGN.md 4.3 and 9; UNITS.md 1.

**Build:**
1. `crew` in `units.json` and `UnitDef` (a tank 4, trucks 2, robots 0). Battles don't read it yet.
2. Production lines: vehicle plants, at home or in the theater, are given vehicle types by share. A line makes what its
   capacity, the goods and the manpower allow, and carries the remainder over to the next turn.
3. Finished vehicles go to the nation's pool.
4. Forces in the theater use fuel and ammunition each turn: a number of full tanks and loads, from the unit data.
5. Manpower grows from home and from the people of controlled regions.

**Orders:** set a line. **Tests:** `ALineTurnsGoodsAndCrewsIntoVehicles`; `RobotsNeedNoCrew`;
`AForceWithoutFuelIsReportedAsUnsupplied`.

## B4 Research

**Read:** CAMPAIGN.md 5; UNITS.md 7 and 8; `ResolvedStats`.

**Build:**
1. `TechDef` gains `branch`, `tier` (1 to 3; 0 for a trait), `cost`, `needs`, `text`, and `unlocks` (unit, building). The two
   technologies in `tech.json` get them.
2. A nation researches up to two at once; points come from home and are split between them.
3. Each nation has its own `ResolvedStats`, made again when a technology is finished.
4. **Nation bonuses are technologies of tier 0** that a nation starts with, so they need no code of their own.
5. Campaign modifiers (`campaign:road`, `campaign:rail`, `campaign:port`, `campaign:power_fuel`, `campaign:research`).
6. `ResolvedStats` lists the stat names it knows. Today a misspelled one is silently ignored, which 4D would run into.
7. Eight technologies as samples, one or two for each kind of effect.

**Orders:** research, stop. **Tests:** `ATechNeedsItsPrerequisites`; `ATechChangesOnlyItsOwnNation`;
`EveryTechModifierNamesARealStat`; `TheTechTreeHasNoLoops`.

## B5 Trade and relations

**Read:** CAMPAIGN.md 3.

**Build:**
1. Money, from home and from controlled regions.
2. A market: a base price per good in `market.json`, which rises as nations buy and falls as they sell.
3. Agreements: a good, an amount per turn, a price, a number of turns. Local nations offer what their regions make.
4. Arms: finished vehicles offered now and then for money.
5. Relations from −100 to 100. They decide who trades and who allows transit, and drift with trade and with events.
6. Every delivery needs a route through B2: by an entry region, or over a shared border. A cut route stops it, and is reported.

**Orders:** buy, sell, accept, cancel, embargo. **Tests:** `PricesRiseWithBuying`; `AnAgreementDeliversUntilItEnds`;
`ACutRouteStopsADelivery`; `AnUnfriendlyNationDeniesTransit`.

## B6 Construction and energy

**Read:** CAMPAIGN.md 4.2 and 4.4; DESIGN.md 8.5.

**Build:**
1. Projects at home or in a region: a facility level, road, rail, port or fortification. They cost goods (from the shared
   building costs, times a factor), and take turns. A project whose goods are short waits.
2. Damage from fighting is repaired over time for goods.
3. Facilities burn fuel for power: their `power.use` against what a diesel generator gives for its fuel. Campaign
   technologies lower it. This makes fuel the largest thing shipped early on, as CAMPAIGN.md 4.4 wants.

**Orders:** build, cancel. **Tests:** `AProjectWaitsForItsGoods`; `FacilitiesBurnFuelForPower`; `SolarTechLowersFuelForPower`;
`TwoNationsLeftAloneForThirtyTurnsKeepProducing` (no essential good at zero for more than 3 turns running).

**Your check:** read one campaign log from `-- campaigns --log`. Nothing to play yet.

---

# Phase 4C: War and opponent (Opus 5.6, high)

**Built and checked.** Where the tasks below left something open, or a better way showed itself:

- **Starting forces** are in `nations.json`, by region. The tasks named none, and a war needs somebody at the front.
- **Local nations** need no supply for their garrisons, which grow back slowly. A major nation may attack one that has
  joined no side: it costs relations with all of them and war support at home.
- **An offensive** can leave a share of its forces behind to hold the region it starts from. Forces use no extra fuel to
  move, and are mended only in regions their own nation holds. Support trucks have no part in forces yet.
- **Upkeep comes out of a region's stock before an operation gets anything.** `NationView.SupplyExpected` plays the supply
  step through and says what would be left. The AI uses it, and the operation window (E6) should show it: an attack at ten
  to one still fails when the roads can't feed it.
- **The AI** counts the goods for an attack in what it makes and buys, sends only as much of a force as can be supplied, and
  sends no more vehicles to a place that already goes short. Before that its armies ate all the fuel there was, and it then
  either attacked with empty tanks or stood still for up to 70 turns.
- **Auto-resolve** is fitted to `campaigns --clash --seeds=1-16`: the exchange of losses goes by the strength ratio to the
  power 1.77, and a side without ammunition has 0.18 of its effect. Down to a quarter of a load, ammunition hardly matters
  in a fight that short.
- **What it can't cover** (still true; such fights can now be played instead): bases and what is built during a battle, long sieges, supply lines cut while it goes
  on, drones, and technology on one side only beyond what it does to strength.

`-- campaigns --check` when 4C was built, with nothing tuned for it. The misses are for F1 and F2:

| Check | Limit | Figure |
|---|---|---|
| Ends with a winner between turns 25 and 60 | 12 of 16 | **3**: all have a winner, but most before turn 25 |
| Neither nation wins too often at equal levels | at most 11 | 9 |
| Hard beats easy | 12 of 16 | **11** |
| No essential good at zero for more than 5 turns running | 14 of 16 | 16 |
| No good piled up for more than 5 turns | 12 of 16 | **0**: always strike drones, which the AI makes, hardly uses, and sells only above 6,000 |
| Fuel is the largest good shipped in turns 1 to 10 | 12 of 16 | 16 |
| Other fights per turn, on average | 1.5 to 3.5 | **1.4**: few borders are left when an operation keeps two regions out |
| Regions change hands, per campaign | at least 10 | 16.4 on average, **4** at least |
| Time for one campaign | under 5 s | 2.3 s |

## C1 Forces, movement and what a nation knows

**Read:** CAMPAIGN.md 7 and 11; `Ai/Strength.cs`; `Ai/SideView.cs` for the idea of a view.

**Build:**
1. A force: a nation, a region, vehicles by type with their health, and its supply. Forces are formed from the pool, merged,
   split and reinforced. They move one region a turn, or up to three along rail, through friendly land.
2. Take the strength formula out of `Ai/Strength.cs` into a function both layers use. **The battle AI must behave as
   before:** the figures of `-- duel --seeds=1-2` are the same before and after.
3. `NationView`: a nation knows its own side exactly, neighboring regions with an error in strength, and the rest as last
   seen with its age. Recon vehicles make the error smaller.

**Orders:** form, merge, split, reinforce, move. **Tests:** `AForceMovesOneRegionOrThreeByRail`; `TheViewHidesDistantForces`;
`ReconMakesTheEstimateBetter`; `BothLayersCountStrengthAlike`.

## C2 Auto-resolve

**Read:** CAMPAIGN.md 10; `BattleSim.Combat.cs`; AI_TASKS.md, "Open duel checks".

**Build:**
1. A fight in rounds. Each side's effect comes from its strength, its supply, terrain, fortification and a little chance. A
   side retreats when its losses pass its limit, or when it runs dry. It gives losses by type, damaged vehicles, goods used,
   and one of five outcomes from decisive win to decisive loss.
2. `Forecast`: the same model run 200 times on the nation's own estimate: the chance to win, expected losses, and the goods
   needed. The player and the AI use the same one.
3. **Calibrate against the real battle.** Add `-- campaigns --clash`: two groups on open ground attack each other in
   `BattleSim` at strength ratios from 0.5 to 3, with and without ammunition, over several seeds. Set `EqualSides`, or the
   enemy never runs out of ammunition. Fit the exchange of losses.
   Don't fit to whole duels: by the latest figures only 2 or 3 of 16 are decisive, so they can't say who should win.
4. Write down what this can't cover (bases, long sieges, technology on one side only) for Phase 5.

**Tests:** `EqualForcesWinAboutHalfTheTime`; `TwiceTheStrengthUsuallyWins`; `AnUnsuppliedForceFightsPoorly`;
`FortificationHelpsTheDefender`; `ForecastsAreHonest` (over 500 fights, a forecast of 70% wins 65 to 75%);
`AutoResolveAgreesWithTheClashFigures` (stored figures, so that the test stays fast).

## C3 Operations and the turn's other fights

**Read:** CAMPAIGN.md 1, 7, 8, 9.

**Build:**
1. **Offensive** from a region into a neighboring one: forces and goods are committed, and staged there through B2.
   **Defense** is the other side of an enemy offensive. **Raid**: a small force damages facilities, roads or stock and comes
   back. **Buildup**: no fight; projects in that region are faster and cheaper this turn.
2. **One main operation per nation and turn.** Beyond that, 2 or 3 smaller clashes along the front each turn, drawn from
   where forces face each other. They cost losses and supply and rarely move a border.
3. The result fills in what CAMPAIGN.md 9 lists: control, survivors, leftover goods, damage, captures, casualties. Keep its
   shape close to `BattleResult`, since real results go into the same place (they do since F3, round 2).
4. A beaten force falls back to friendly land; with none next to it, it is lost. A region taken keeps part of its industry,
   and its new controller gets little from it for some turns.

**Orders:** plan and cancel an operation. **Tests:** `AWonOffensiveTakesTheRegion`; `ANationHasOneMainOperationATurn`;
`ARaidDamagesIndustryAndTakesNothing`; `ACutOffForceIsLostWhenBeaten`; `ALongFrontHasTwoOrThreeOtherFights`.

## C4 War support, victory and events

**Read:** CAMPAIGN.md 3 and 13.

**Build:**
1. War support for each major nation, 0 to 100, starting at 70. It falls with casualties, lost regions (more for key ones) and
   shortages at home, rises with victories, and drifts slowly to its middle.
2. **Won** by holding 5 of the 7 key regions for 3 turns in a row (6 since F2, 8 since 2026-12-22), or when the enemy's war support is zero. **Lost** the same
   way. After 80 turns the campaign ends in an armistice, decided by key regions.
3. Events in `events.json`: a condition, a weight, a text, up to three choices, and effects from a **fixed list** (goods,
   money, relation, war support, joining a side, transit, trade). Three samples; D2 writes the rest.
4. A local nation that joins a side opens its land to it and still never attacks.

**Tests:** `HoldingTheKeyRegionsWins`; `HeavyLossesWearDownWarSupport`; `ANeutralCanJoinASide`; `EveryEventEffectIsKnown`.

## C5 The strategic AI

**Read:** CAMPAIGN.md 11; AI_OPPONENT.md 2 and 4, for the principles.

**Build:**
1. It reads a `NationView` and acts through `Give`, like the player. Its reasons go into the log.
2. **Economy:** find the good that holds up the most, and fix it by priority, project, trade or research.
3. **Army:** a mix from what it can supply; reserves behind the front; key and entry regions guarded.
4. **Operations:** score every possible target by its worth (key region, deposits, links it would cut) and by the forecast,
   attack when that is good enough, otherwise raid or build up. Never two turns idle while strong.
5. Easy, normal and hard differ in the error of their estimates and in how good a chance they want. Only hard gets
   more goods from home (10%), and the player is told so.
6. Local nations trade, garrison their land, and nothing more.

**Tests:** `TheAiKnowsOnlyItsView`; `TheAiFixesItsWorstShortage`; `TheAiAttacksAWeakNeighbor`; `TheAiGuardsItsEntryRegions`;
`LocalNationsNeverAttack`.

## C6 Campaign checks

**Build:** `-- campaigns --check` with the AI on both sides, run with `-c Release`, printing each line with its figure. It played 16 seeds
until 2026-12-22 and plays 400 since, held to the same shares (12 of 16 is 300 of 400):

| Check | Limit |
|---|---|
| Ends with a winner between turns 25 and 60 | 12 of 16 |
| Neither nation wins too often at equal levels | at most 11 of 16 |
| Hard beats easy | 12 of 16 |
| No essential good at zero for more than 5 turns running | 14 of 16 |
| No good piled up beyond 10 turns of use, for more than 5 turns | 12 of 16 |
| Fuel is the largest good shipped into the theater in turns 1 to 10 | 12 of 16 |
| Other fights per turn, on average | 1.5 to 3.5 |
| At least 10 regions change hands | 14 of 16 (every war until 2026-12-22, which no large set of wars can meet) |
| Time for one campaign | under 5 seconds |

**Report the figures; don't tune for them here.** Fix only what is plainly broken: a crash, a nation that does nothing, a
campaign with no fighting. The rest is F2's work.

**Your check:** the log of one whole campaign. Does it read like a war?

---

# Phase 4D: Content (Haiku 5.5, medium) — complete

Data only: **no code changes**, except a mistake in a data file's own test. The formats and their tests exist from 4B and
4C. Keep sessions short, one task each, and read only the files named: Haiku costs five times as much once a prompt passes
100,000 tokens. If something can't be said in the format, stop and ask rather than adding a field.

After each task: the whole suite passes, and `-- campaigns --check` shows no check clearly worse than before the task.

**Built and checked.** Where the tasks below left something open, or a better way showed itself:

- **Technologies:** 30 in the tree, 12 in the first tier, 12 in the second and 6 in the third, two and two and one in each
  branch. Six nation bonuses, three for each major nation. No technology unlocks a vehicle yet: `drone_launcher` is not in
  any starting line, and locking it would change what the arms offers can be used for. Revisit with Phase 6 units.
- **A bonus's cost** is a stat that hurts: fuel per kilometre, speed, health. Campaign power use is not one of them, since
  it changes the economy of the nation that has the bonus. Cheap relays therefore costs building health, not power.
- **Events:** twelve in all. Four on trade, three with the neutrals, three on the home front, two on accidents. The effects
  list has no weather, so the two accidents are a flood and a refinery fire, costed in goods and money. The fuel price rise
  needed its threshold raised from 2,000 to 4,000: home fuel starts at 3,000 and rarely fell that low, so the event never came up.
- **Market:** every recipe's output is worth 1 to 2 times its inputs at the base prices, and every good comes from a deposit.
  No price needed to change.
- **Campaign checks** before and after 4D (16 seeds): winning between turns 25 and 60 went 3 → 5, hard beats easy 11 → 12,
  everything else as before. Regions changed hands 16.4 → 15.6 on average, and the least 4 → 4. Still missed, as before: winner
  timing (5 of 16), piled-up goods (1 of 16), other fights (1.5, just under), regions changed hands (least 4). These are for F1 and F2.
- **Local nations sell only, for now.** They offer what their regions make and buy nothing. Decided by the user; a `wants`
  list in `nations.json` (which trade would have to honour) is a later choice, not part of 4D. Decided since: they will buy too (F4, group E).
- **Descriptions** for regions, facilities and orders moved to E1, where the tooltips first need them.

## D1 Technologies

**Read:** CAMPAIGN.md 5; DESIGN.md 8.5; UNITS.md 7 and 8; `tech.json`; `units.json`; `buildings.json`.

About 30 technologies in 3 tiers over six branches: Armor, Autonomy and drones, Networks, Logistics, Energy, Industry and
extraction. (Artillery, aviation, electronic warfare and cyber have no units yet.)

- Each changes one or two stats by 10 to 25%. Within a tier, costs are within 30% of each other; a tier costs about double the
  one before. Tier 1 needs nothing or one technology, later ones one or two.
- Three or four bonuses (tier 0) for each nation, from UNITS.md 7, each with a cost as well as a gain.
- A `text` of one plain sentence for each. No real vehicles, weapons or companies.

**Tests:** the four from B4, and `TheTechTreeHasItsShape` (counts by tier and branch, cost limits, every one reachable).

## D2 Events

**Read:** CAMPAIGN.md 3; `events.json`; the list of effects from C4.

Twelve events: four on trade, three on neutrals, three on the home front, two on weather or accidents. One to three choices
each, with no choice better in every way. Two or three sentences of neutral text. No real places, people or events.

**Tests:** `EveryEventEffectIsKnown`; `EveryEventCanHappen` (each condition is met in at least one of the 16 campaigns).

## D3 Nations and market

What each local nation makes, wants and offers; market prices in line with what a good takes to make; arms offers. The
user's chosen names from A1 are kept.

**Tests:** `EveryLocalNationHasSomethingToOffer`; `NoGoodCanBeBoughtMadeAndSoldForAProfitWithoutLimit`.

**Your check:** skim the technologies and events. Cut or change anything you don't like: it is all text.

---

# Phase 4E: Interface (Sonnet 5.6, medium)

UI_GUIDE.md is binding, section 11 above all. Every task goes through its checklist (section 12), adds the icons it needs as
SVG with their `.import` files, extends the `campaign` in-game section, and shows screenshots at 1920×1080 and 2560×1440.

## E1 Shared interface parts

`Pane`, `Pin`, `CostRow`, `StatRow`, `Corner`, the question dialog and the dropdown are private to `Hud` and partly tied to a
battle. Move them to shared code, taking what they need as arguments. Battles look and work as before.

**Descriptions for tooltips:** one plain sentence for each region, facility type and order. The data has no text field for
them, so first choose how they are stored. Options: a `descriptions.json` keyed by id (recommended, no change to the loader
for existing files), a `text` field in `theater.json` and `buildings.json` with order text in code, or the same sentences in
code. **Test:** every region, facility and order has one.

**In-game:** all sections, with screenshots before and after to compare.

## E2 Campaign screen, top bar and reports

National stocks, money, manpower, war support and energy; date, **End turn** and menu; warnings below. A turn report window: rows
with icon, place and result, decisions first, and a press goes to the place. Events with their choices. **End turn** asks first
only if something would be lost, and names it.

## E3 Regions and overlays

Selecting a region shows it in the bar: terrain, levels, deposits, facilities, forces, stock, who holds it. Overlays at the
bottom right: supply (how full each link is), resources, industry, front lines, and intelligence (how old and how sure).
Clicking a stock in the top bar lists the regions that hold it.

## E4 Economy mode

Facilities and their priorities, production lines, projects, goods sent by order, the market and agreements. **For each good
short of what is needed, show why:** no input, no capacity on the way, or no facility. This is the screen that makes or breaks
the prototype.

## E5 Research and the tech tree

The full-screen tree: slots joined by thin lines, by branch and tier, with states (done, in progress, possible, not yet and why).
What a technology changes is shown in figures taken from the data, not written by hand.

## E6 Military mode and the operation window

Forces as cards like the companies in battle: form, merge, split, reinforce, move. Planning an operation: target, type, forces and
goods, with the forecast changing as they change: chance to win, expected losses, fuel and ammunition needed, and whether supply
can reach it. The result afterwards, in icons with counts.

## E7 Starting, saving and ending a campaign

**Campaign** in the menu: nation, then level. Save and load with the battle's keys, plus an autosave each turn. A final screen with
the reason, a chart of war support and regions held by turn, and the main moves of both sides. Keys in `README.md`, and
UI_GUIDE.md section 11 updated from draft to what was built.

**In-game:** the `campaign` section plays 5 turns through the interface: a line, a technology, an agreement, an operation.

**Your check:** play a campaign for an hour. Write down what bored you, what you couldn't find, and what you didn't understand.

**Built (E1 to E7).** F3 has since moved **End turn** to a panel of its own, made Military the first
mode, and made the operation window lead into a battle. Screenshots were taken at both sizes with `--size=WxH`. Changes under
the interface: `NationView` answers for waiting orders and shortages; orders can be taken back; waiting research orders now
count toward the two slots; the save format is version 4 (it keeps the course of the war), so older campaign saves don't load.

---

# Phase 4F: Balance and close (Opus 5.6, high)

## F1 First sweep and diagnosis

Run the checks over 16 seeds and read the logs of the worst campaigns. For each check that fails, say **why**, with figures, before
changing anything. Look for one cause behind several failures. Show the user the list, and propose an order.

## F2 Tuning

One cause at a time: data first, rules second, the AI last. Keep a table of rounds here (what changed, figures before and after), and
take out what didn't help. **Three rounds, then stop and ask**, whatever the figures. Checks still open are written down like the
duel checks and don't hold up the phase, unless the user says so.

### What F1 found

16 seeds at equal levels, before any change. Four checks failed, from three causes, and two faults had no check:

| Cause | Checks it fails | Figures |
|---|---|---|
| **Nothing slows a winner down.** A beaten side loses about half its force and the winner little (198 of the 244 offensives won were decisive), and the winner attacks again next turn from the ground it took. The two armies pass each other and each rolls up the land behind the other | Winner between turns 25 and 60; regions changing hands (short wars); other fights (few borders with forces on both sides) | 11 of 16 wars over before turn 25; the largest army is 49% of a side's strength; 70 of 226 regions facing a real enemy have under 0.3 of his strength |
| **Key regions are won too fast.** Two or three captures and three turns decide a war, with no time to strike back | The same | All 16 wars end this way, the shortest in 8 turns |
| **What nobody uses is kept.** Home makes strike drones, almost nothing uses them, and the AI sold only what was over 6,000 | Piled-up goods | Strike drones in 15 of 16 |
| **Money has no use** | None | About 51,000 a side at the end, and growing |
| **War support decides nothing** | None | Casualties cost 0.16 a turn; no war ended by it |

### Rounds of F2

The three rounds are used up. Each was tried in variants first. Because figures over 16 seeds swing by several from chance alone,
the last three columns are over seeds 1 to 48, of which only 1 to 24 were used for choosing.

| Round | What changed |
|---|---|
| 1. Pace | A new rule, `capture.hold`: no offensive can start from a region for 3 turns after it is taken (raids can, and land taken back is free at once). Key regions must be held for 6 turns, not 3 |
| 2. Goods and money | The AI keeps about 3 turns' use of a good and sells the rest (`sellAbove` 0.4 → 0.03). Money from home and from people is halved, and a seller gets 0.5 of the price, not 0.8 |
| 3. War support | Casualties weigh four times as much (−1.5 → −6 per hundred); taking a region cheers less (1 → 0.5, a key one 3 → 2) |

| Check (seeds 1 to 16) | Limit | Before | Round 1 | Round 2 | Now |
|---|---|---|---|---|---|
| Winner between turns 25 and 60 | 12 | **5** | 13 | 15 | 15 |
| Neither nation wins too often | at most 11 | 9 | 9 | 8 | 11 |
| Hard beats easy | 12 | 12 | 15 | 13 | 12 |
| No essential good at zero | 14 | 16 | 16 | 14 | 15 |
| No good piled up | 12 | **1** | **0** | 16 | 16 |
| Fuel is the largest good shipped | 12 | 16 | 16 | 16 | 16 |
| Other fights per turn | 1.5 to 3.5 | **1.5** (just under) | 1.8 | 1.7 | 1.8 |
| Regions change hands, least | 10 | **4** | 11 | **9** | **9** |

| Over seeds 1 to 48 | Before | Now |
|---|---|---|
| Winner between turns 25 and 60 | 11 | 40 |
| Hard beats easy | 32 | 39 |
| No essential good at zero | 48 | 42 |
| No good piled up | 0 | 47 |
| Wars in which under 10 regions changed hands | 8 | 5 |

"Now" includes a small change after round 3: two events, the fuel price rise and the refinery fire, hardly ever came up (once and
twice in 16 wars) and then not at all, so they now need less than 7,000 and 9,000 fuel at home, and the fire is twice as likely.

**Tried and taken out:** sending part of the pool to threatened regions, and calling the attacking army back to guard key regions.
Either one made wars longer or shorter at random and left more of them outside turns 25 to 60. Stronger guards, more
fortification, quicker breaking and less production didn't settle the pace either.

**These figures are from wars in which every fight is auto-resolved.** How the pace holds when the player fights their own battles is
not measured. A player who wins battles that auto-resolve gives poor odds will move faster than the table says.

### Open campaign checks

`-- campaigns --check` plays 400 wars at equal levels and 400 of hard against easy since 2026-12-22, by the user's decision: 16 wars gave
anything from 7 to 15 for the first line. The limits kept their shares, and only "10 regions change hands" went from every war to 14 of 16.
Like the open duel checks, a miss here doesn't hold up a phase. On the same seeds, with the key regions held for 6 turns and for 8:

| Check | Limit | 6 turns | 8 turns (now) |
|---|---|---|---|
| Winner between turns 25 and 60 | 300 of 400 | **275** | **299** |
| Neither nation wins too often | at most 275 | 227 | 227 |
| Hard beats easy | 300 | **286** | **285** |
| No essential good at zero | 350 | 350 | **339** |
| No good piled up | 300 | 395 | 392 |
| Fuel is the largest good shipped | 300 | 400 | 400 |
| Other fights per turn | 1.5 to 3.5 | 1.7 | 1.7 |
| At least 10 regions change hands | 350 | 362 | 374 |

- **The pace is at its limit, not safely inside it:** over 600 wars it is 450, exactly the share asked for.
- **Hard doesn't beat easy often enough.** The eight turns have no part in it, nor do the logistics changes (135 of 192 before them, 139 after).
- **Steel, and sometimes ammunition, runs out** for more than 5 turns in 15% of the wars. The faster mills of the logistics plan (H2) and the
  longer wars both add to it: 8% with the old recipes and 6 turns, over 600 wars. Look at it together with crew pay and battle supplies
  (F4, items 12 and 13), which change the same stocks.
- Not covered by a check: money still piles up (about 60,000 a side at the end), only more slowly. It needs something worth buying, which is a
  design question. The AI also still leaves land behind its main army thinly held.

## F3 Playtest rounds

Work through the user's notes from E7, the ones that touch the most first. Small interface fixes belong here too. Ask for another
playtest when they are done.

**Round 2 (2026-12-22): "I thought that I would get to conduct that battle in RTS mode, but instead it was simulated. I don't want a
checklist."** Round 1's suggestions (`NationView.Advice`) and the guide that opened by itself are gone. Built:

- The turn stops at a battle (`State.Battle`), which the player fights or leaves to the computer (`CampaignSim.Battle.cs`). Figures
  under `operations.battle` in `rules.json`; the rules are in CAMPAIGN.md section 10.
- A panel for this turn with one large button that says where it leads, and "Attack" with its odds on the map.
- Saving in the middle of a battle writes it beside the campaign (`.battle`).
- `campaigns --battles` plays such battles between two commanders. On turn 1 they ran out of time on most attacks: the commander builds
  up slowly and doesn't know goals or time limits. Whether a player finds 90, 45 and 30 minutes right is for the playtest.

**After round 2 (2026-12-22): "It's not clear how to attack a bridge."** The order was F and a click on the bridge, but only on its
cells over water: a click at its ends or just beside it was a plain attack-move. Now a click on or near it counts, also on the minimap;
the bridge is ringed in red before the click, and the hint, the button's tooltip and a right click onto a bridge say how it is done.

**Also after round 2: deposits.** Clicking one tells what it is and what is left in it. Every start now has a second oil and iron
deposit a short drive away, on campaign maps too; battles already saved keep their map.

**Battle figures changed (2026-12-22, at the user's word).** Battles missed their goals because the computer's assaults rarely set out and its
plants lacked steel and parts. Home now sends 30 steel and 25 parts a minute (20 and 15 before), to both sides, in campaign battles too; the
computer needs a forward depot only beyond 1,800 m and attacks at 1.7 to 1. Figures and what was tried: AI_TASKS.md, "Open duel checks".

**Round 1 (2026-12-22, partly replaced by round 2): "I'm not sure what I'm supposed to do, or how I actually start an attack."** Built: a panel with the goal
and this turn's suggestions, a window that explains the war, attacking by right click or by picking a lit region, the odds in
words, names on the mode buttons, and strength for both sides on the map.

- Found, not changed: vehicles sent to a force in the turn it attacks bring no fuel or ammunition, because the attack's goods are
  counted before they arrive. The computer opponent does this to itself. The interface warns.

## F4 Handover to Phase 5

1. **Done 2026-12-22:** CAMPAIGN.md, DESIGN.md, UI_GUIDE.md, UNITS.md, README.md, CLAUDE.md and the older plans agree with what was built.
   Go over them again if F3 changes more.
2. **Done 2026-12-22:** the list for Phase 5, below, checked against the code.
3. **Closed 2026-12-22** at the user's word, without going through the finish line point by point. The open questions have been answered since (end of this file).

**Done when** you have played a campaign to its end, and the open checks are met or accepted by you.

### Phase 5: already built, don't do again

| Part | Where |
|---|---|
| The turn stops for the player's attacks and raids, and for enemy offensives against the player's forces, and goes on after | `CampaignSim.Battle.cs`, `CampaignSim.Operations.cs` |
| A battle setup from the campaign: the forces sent with their health, fuel and ammunition; the goods gathered; the region's seed, deposits and urbanization; the enemy at the campaign's level | `CampaignSim.BattleSetup()` |
| Goals, time limits and retreat for attack, defense and raid | `GoalSpec`, `BattleSim.CheckOutcome`, `Hud.Goal.cs` |
| Losses and damage to vehicles of **both** sides back into the campaign; region taken or held; war support | `CampaignSim.EndBattle` |
| Playing or auto-resolving each battle; saving and loading in the middle of one | `CampaignScreen.Turn.cs`, `Main.cs` |
| Whole campaign battles between two commanders, to measure | `campaigns --battles` |

### Phase 5: what is left

Not yet split into tasks; do that when the phase starts, after F3. The order is a proposal.

**A. Make what the campaign did count in the battle**

1. **Technology.** Campaign battles start with none for either side. `BattleSetup.Tech` applies to both sides, so battles first need
   stats for each side. `unlocks` isn't enforced in battles either (no technology uses it yet).
2. **Supply.** Goods arrive in battle at a fixed, ordinary rate and both sides always have two entry points. The region's links and
   the nations' stocks should set them. The base goods both sides start with cost the campaign nothing.
3. **What stands in the region.** Facilities, roads and rail don't appear on the battle map; a fortification only gives the defender more
   starting goods.

**B. Make what the battle did count in the campaign**

4. **Raids and captures.** A won raid does the set damage from `rules.json`, whatever was destroyed; captured vehicles and damage
   to a taken region are drawn by rule.
5. **Goods.** What the attacker used is worked out from the length of the battle, and the defender uses nothing.
   `BattleResult.LeftoverGoods` isn't read.
6. **Buildings that stay** (CAMPAIGN.md section 12). `BattleResult` lists the player's new buildings with their places, but of roads only how
   many cells; nothing is saved in the campaign.

**C. Make the battles better**

7. **The enemy commander** doesn't know a battle's goal or time limit.
8. **Terrain types.** All battles use the `industrial_mixed` generator with other amounts of hills and water.
9. **Balance:** time limits, and auto-resolve against played battles, so that neither is always better.
10. **Custom battles** (DESIGN.md section 4): any operation played on its own. Most of it exists in the setup now.

**D. New systems of Phase 5, not begun:** electronic warfare; the first energy technologies (hybrid and electric variants, charging,
tactical solar).

**E. Decided by the user on 2026-12-22, not built** except 11 (the decisions are at the end of this file)

11. **Key regions held for 8 turns: built on 2026-12-22** (`victory.turns` in `campaign/rules.json`). Its figures are under F2, "Open campaign checks".
12. **Crew pay.** Each vehicle, in a force or waiting at home, costs money each turn. In a trial with 8 turns on the key regions, 2 a vehicle cut
    what is left at the end from about 58,000 to 35,500 a side, but slightly too many wars ran out of a good (82 of 96 stayed supplied, needs 84);
    3 or more was clearly worse. To decide: what happens when a nation can't pay.
13. **Money for battle supplies.** Extra steel and parts that arrive during a battle. Goes with item 2. Not tried; price, limits and the
    computer's use of it are open. Check items 11 to 13 together with `campaigns --check`.
14. **Local nations buy** a few goods each (a `wants` list in `nations.json`). It brings in more money, so tune it with 12 and 13.
15. **Enemy raids can be played.** Now the turn doesn't stop for them, because they are over quickly (`CampaignSim.Battle.cs`).

**Small things:** vehicles sent to a force in the turn it attacks bring no fuel or ammunition (F3, round 1); the known gaps in UI_GUIDE.md
section 13; comments in `AutoResolve.cs`, `OperationResult.cs` and `BattleResult.cs` that still call campaign battles future work. The save
versions weren't raised when battles were added, because the new fields are optional; raise them with the next change.

### Decided by the user on 2026-12-22

Only the 8 turns on the key regions are built; the other changes are group E above.

| Question | Decision |
|---|---|
| Time limits of battles | Keep 90, 45 and 30 minutes, and adjust once the user has fought a few full battles |
| Pace of a war | Keep three turns before attacking from captured land. Hold the key regions for **8** turns, not 6 |
| What money buys | **Supplies for a battle** (extra steel and parts that arrive during it) and **crew pay** (about 2 money a turn for each vehicle) |
| Local nations | They also **buy**: a few goods each, at better than the world market's price, and deliveries improve relations |
| Enemy raids and buildups | **Enemy raids** can be played, or left to the computer like other battles. Buildups stay worked out by the computer |
