# AI Opponent: Build Tasks

**Finished: all six milestones are built, and this file is a record.** Only the open duel checks near the end are open, and they block
nothing. New work on the commander for campaign battles (goals and time limits) is in [PHASE5.md](PHASE5.md), C1, not here.

The work list for [AI_OPPONENT.md](AI_OPPONENT.md). Each milestone uses one model, so the model only
changes between milestones.

| Milestone | Model | Tasks | What you have at the end |
|---|---|---|---|
| 1. Equal rules | Sonnet 5.5 | 7 | The enemy can build, haul and pay as the player does, on a fair map |
| 2. Knowledge and command core | **Opus 5.5** | 5 | It has its own fog and memory, and a commander that decides what it needs |
| 3. Working economy | Sonnet 5.5 | 7 | It builds a base, expands and recovers |
| 4. Basic fighting | Sonnet 5.5 | 4 | It scouts, defends and raids: first playtest |
| 5. Real attacks | **Opus 5.5** | 4 | It plans supplied assaults and withdraws when losing |
| 6. Character and cleanup | Sonnet 5.5 | 6 | Difficulty, pacing and tuning; the old raids are gone (done) |

## Progress

Tick a task when its tests pass and the user has seen the result.

- [x] 1.1 Full sides and payment
- [x] 1.2 Engineers and construction
- [x] 1.3 A road queue for each side
- [x] 1.4 Trucks, convoys and remote mines
- [x] 1.5 Fuel, ammunition and company lines
- [x] 1.6 Even maps
- [x] 1.7 The base-against-base battle
- [x] 2.1 Fog and memory for each side
- [x] 2.2 Network and targeting for each side
- [x] 2.3 Roads nobody has seen
- [x] 2.4 Commander skeleton
- [x] 2.5 Quartermaster
- [x] 3.1 Debug view
- [x] 3.2 Duel runner
- [x] 3.3 Map analysis
- [x] 3.4 Base planner
- [x] 3.5 Openings
- [x] 3.6 Roads and convoy routes
- [x] 3.7 Expansion, rebuilding and rescue
- [x] 4.1 Scouting
- [x] 4.2 Groups
- [x] 4.3 Base defense
- [x] 4.4 Raids

Milestone 4 is built; `duel --check=4` stays open at 5 of 8 battles with trucks lost on both sides (needs 6). It was first
playtested together with milestone 5.
- [x] 5.1 Strategist
- [x] 5.2 Assault planner
- [x] 5.3 Staging and supply
- [x] 5.4 Withdrawal, follow-up and the danger map

Milestone 5 is built and its twelve tests pass, but `duel --check=5` isn't met: the first assault left between minutes
18 and 28 in 4 of 8 battles (best round 5), a headquarters fell by minute 120 in 2 of 8 (best round 4); both need 6.
Stopped after four rounds of fixes to ask the user. What holds it back, from the logs: fuel-starved economies, forward
depots that can't be paid for or stocked, and both sides calling assaults home to meet the other's. `--check=3` holds;
`--check=4` reached 6 of 8. The user chose to commit and playtest instead of tuning further; first playtest on
2026-12-21 went very well (see Playtest notes), so the tasks are ticked while the duel check stays open.
Milestone 6 is built, tested and, on the user's word of 2026-12-21, considered complete: 6.1 to 6.5 are ticked. Its tests
pass and so do all in-game sections. The duel checks stay open: `duel --a=hard --b=easy --check=6` is not met (before the
supply rounds A won 1 to 2 of 8 and 7 to 8 battles ran to the 90 minutes; needs A winning 7 and 4 lasting 55 to 95), and
`--check=5` isn't either. The holdup is the assault machinery, not the levels: see 6.5. After the supply and depot rounds
of 2026-12-21, over 16 seeds: check 5 at 9 and 2 of 16, check 6 at 3 and 3 of 16; after the defense round kept (round 8),
9 and 2, and 3 and 2. What is left is how assaults fight once they arrive. 6.6 waits for the user's word that the new
opponent replaces the old raids: done (6.6), see below.
- [x] 6.1 Feints
- [x] 6.2 Difficulty
- [x] 6.3 Pacing
- [x] 6.4 Battle timeline
- [x] 6.5 Tuning
- [x] 6.6 Removing the old raids

## How to run a task

Start a new session for each task and say: **"Do task 1.1 from AI_TASKS.md."** Do tasks in order unless
a task's *Needs* line allows otherwise.

## Rules for every task

1. Read [CLAUDE.md](CLAUDE.md), the rules in [AI_OPPONENT.md](AI_OPPONENT.md) sections 2 and 4, the
   sections the task names, and every file under *Files* before changing anything.
2. Work on the milestone's branch: `ai-1-equal-rules`, `ai-2-command-core`, `ai-3-economy`,
   `ai-4-fighting`, `ai-5-attacks`, `ai-6-character`. Ask before committing. Never merge to `main`.
3. Do only this task. If something else looks wrong, say so in the report and leave it.
4. Keep the code style around you: short comments that say why, one `BattleSim` partial file per
   subject, order methods that return an error text or null.
5. Changing what is saved means raising `SaveGame.CurrentVersion` by one.
6. Tests named in a task are required, with those names. Follow `// Adding a test` in `Tests.cs`: the
   smallest battle that shows the rule. Put AI tests in a new file, `src/LogRts.SimTests/AiTests.cs`, as
   `public static partial class Tests` (make the existing class `partial` the first time).
7. Never weaken, delete or skip an existing test to make it pass, unless the task says it is out of date.
8. Numbers for the AI go in `game/data/ai.json`, once task 2.5 has made it.
9. Before reporting: the whole headless suite passes and stays under 20 seconds. Run in-game sections
   only where a task says so.
10. Report in a few sentences: what changed, what to look at, what wasn't checked. Tick the task here.

**Stop and ask the user when:**

- an interface in AI_OPPONENT.md section 4.1 would have to change or go
- the same test still fails after three different attempts
- an existing test fails and the reason isn't plainly in your change
- the code doesn't look as the task describes it
- a rule in AI_OPPONENT.md section 2 gets in the way

In milestones 1, 3, 4 and 6, suggest taking the first and last of these to Opus.

---

# Milestone 1: Equal rules (Sonnet 5.5)

The simulation exempts the enemy from most rules by asking `Owners.Player`. After this milestone a side
can be a **full side** that follows them all. Existing setups must play exactly as before.

In this milestone, test a full enemy by setting `setup.EqualSides = true` and giving orders with
`Owners.Enemy`. There is no AI yet.

## 1.1 Full sides and payment

**Needs:** nothing. **Files:** `BattleSetup.cs`, `BattleSim.cs`, `BattleSim.Costs.cs`.

**Build:**
1. Add `bool EqualSides` to `BattleSetup` (JSON `equalSides`, default false).
2. Add `public bool FullSide(int owner) => owner == Owners.Player || State.Setup.EqualSides;` to
   `BattleSim.cs`, with a comment pointing to AI_OPPONENT.md section 4.2.
3. In `CheckPlacement` and `PlaceBuilding`, ask `FullSide(owner)` instead of `owner == Owners.Player`
   where a building is paid for.
4. Give `BuildingShortfall` and `MissingGoods` an owner parameter that defaults to the player.

**Leave alone:** `TickRoads` (1.3), bridges (1.2), everything else that asks for the player.

**Tests:**
- `AFullEnemyPaysForItsBuildings`: equal sides, an enemy depot with 100 steel and 100 parts placed
  through the setup. Placing a warehouse beside it takes 30 steel; with 10 steel it is refused and nothing
  is taken; demolishing the unfinished site gives the 30 back.
- `AnEnemyWithoutEqualSidesStillPaysNothing`: the same without the flag takes nothing.

## 1.2 Engineers and construction

**Needs:** 1.1. **Files:** `BattleSim.Engineers.cs`, `BattleSim.Economy.cs` (`TickConstruction`),
`BattleSim.Bridges.cs` (`TickBridges`).

**Build:**
1. `Builders(int job)` becomes `Builders(int job, int owner)` and counts only that owner's engineers.
   Callers: `TickConstruction` passes the building's owner, `InputTest.cs` the player. `TickRoads` and
   `TickBridges` too.
2. `SendFreeEngineer` takes an owner and picks only that side's engineers. It returns early only if an
   engineer of that owner has the job.
3. `TickEngineers` offers unfinished buildings of every full side to that side's engineers.
4. Let a full side repair bridges in `AssignBuild`. In `TickBridges`, the side with more engineers at the
   bridge pays (the player on a tie), and all of them count toward the speed.

**Leave alone:** the road queue stays the player's until 1.3.

**Tests:**
- `AFreeEnemyEngineerBuildsItsOwnSite`: the site is finished by the enemy's engineer and the player's free
  engineer, standing nearer, doesn't move.
- `EachSidePaysForTheBridgeItRepairs`: an enemy engineer repairs a fallen bridge with steel from the
  enemy's base, and the player's stock is unchanged.

## 1.3 A road queue for each side

**Needs:** 1.2. **Files:** `BattleState.cs`, `BattleSim.cs`, `BattleSim.Engineers.cs`, `SaveGame.cs`;
callers in `TerrainView.cs`, `Hud.cs`, `PlayerInput.cs`, `Automation.cs`, `InputTest.cs`, `Tests.cs`.

**Build:**
1. Replace `RoadQueue`, `RoadProgress`, `RoadStalled` and `RoadOrder` in `BattleState` with a list of
   `RoadWork { int Owner; List<int> Queue; float Progress; bool Stalled; int Order; }`, and add
   `public RoadWork Roads(int owner)` to `BattleSim`, which makes one if it is missing.
2. `BuildRoad`, `CancelRoads` and `AssignRoads` take an owner. `TickRoads` runs each side's queue with that
   side's engineers and money.
3. `CheckPlacement` and `IsRoadCorner` look only at the queue of the side that is building, so a refusal
   never gives away the other side's plans.
4. An engineer's road job means its own side's queue.
5. A cell queued by both sides is laid once and skipped by the other.
6. The views show only the player's queue.
7. `State.RoadsBuilt` is never counted today, so the result always says no road was built. Count the cells
   the player's side lays.

**Tests:**
- `EachSideLaysAndPaysForItsOwnRoads`: both sides queue a road; each base pays for its own, and canceling
  one leaves the other.
- `TheResultCountsTheRoadThePlayerBuilt`.
- Existing road tests pass with only their calls changed.

**In-game:** `.\run.ps1 --inputtest --only=base+engineers`.

## 1.4 Trucks, convoys and remote mines

**Needs:** 1.1. **Files:** `BattleSim.Convoys.cs`, `BattleSim.Remote.cs`, `BattleSim.Escort.cs`,
`BattleSim.cs` (`New`), `Alerts.cs`.

**Build:**
1. `TickConvoys` drives the trucks of every full side.
2. In `TickTruck`, `ToHub` looks for the nearest hub of the truck's own side.
3. `TickRemoteRoutes` serves the remote sites of every full side.
4. In `New`, a full side's starting cargo trucks begin docked at that side's headquarters, if it has one.
5. Read `BattleSim.Escort.cs` through and replace anything that assumes the player. Most of it already
   uses the route's owner.
6. `Alerts` ignores `ConvoyShort` events of other owners.

**Leave alone:** company lines (1.5).

**Tests:**
- `AFullEnemyHaulsBetweenItsHubs`: two enemy depots joined by a road, a route with two trucks; goods
  arrive.
- `AFullEnemyCollectsFromItsRemoteMine`.
- Step 6 is in the view, so it has no headless test: check it by reading `Alerts.cs`, and say so in the report.

## 1.5 Fuel, ammunition and company lines

**Needs:** 1.4. **Files:** `BattleSim.Fuel.cs`, `BattleSim.Combat.cs` (`UsesAmmo` only),
`BattleSim.Drones.cs` (`IsLowOnDrones`), `BattleSim.Tenders.cs`, `BattleSim.CompanyLines.cs`; callers in
`RouteLines.cs`, `Hud.Companies.cs`, `Hud.Fight.cs`, `InputTest.cs`; `UnitsView.cs`.

**Build:**
1. `BurnsFuel`, `UsesAmmo`, `IsLowOnDrones`, `AmmoLevel`, `TickFuel` and `TickTenders` ask
   `FullSide(u.Owner)`.
2. `CompanyLine` and `CompanyCentre` take an owner that defaults to the player. Every call inside the
   simulation passes the route's or unit's owner. `TickCompanyLines` goes through each full side.
3. Company numbers belong to a side: company 1 of one side has nothing to do with company 1 of the other.
   Check `CompanyNeeds`, `NearestShort` and `TickResupply` for that.
4. `UnitsView` shows fuel and ammunition badges only on the player's vehicles.

**Tests:**
- `AFullEnemyRunsDryAndRefillsAtItsDepot`: fuel and ammunition both.
- `BothSidesCanHaveACompanyOfTheSameNumber`: each gets its own line from its own base, and a tanker of one
  never fills the other's tanks.
- `ScriptedEnemiesStillNeedNoSupply`: without equal sides, an enemy tank drives 2 km and fires 30 shots and
  still counts as full.

**In-game:** `.\run.ps1 --inputtest --only=companies`.

## 1.6 Even maps

**Needs:** nothing. **Read:** AI_OPPONENT.md section 5. **Files:** `MapGenerator.cs`, `BattleSetup.cs`
(`RegionSpec`, `DepositSpec`, `EntrySpec`), `MapState.cs` (`EntryPointState`), `SaveGame.cs`.

**Build:**
1. Add to `RegionSpec` a `Layout` of `"frontier"` (the default, today's maps) or `"even"`. Add `Owner` to
   `EntrySpec` and `EntryPointState` (default 1). Add `Place` to `DepositSpec`: `"near"`, `"home"` or
   `"middle"`, and `Owner`; only `even` reads them.
2. For `even`:
   - flatten the enemy's start as widely as the player's (18 cells)
   - `near`: 8–13 cells from the owner's start
   - `home`: 26–80 cells from it, and at least 15 cells nearer to it than to the other start
   - `middle`: no more than 20 cells nearer to one start than to the other
   - place them in turn, one side and then the other, keeping today's spacing from towns, entry points and
     other deposits
3. Keep roads off the enemy's headquarters site as off the player's. Lay the road start at
   `(EnemyX, EnemyZ + 2)`, join it to the network, and join every entry point.
4. `EnsureReachable` checks every deposit and entry point from both starts.
5. **`frontier` maps must not change at all.** Don't draw any extra random number on that path. Before you
   start, write down a hash of `Heights`, `RoadCells` and `DepositGood` for seeds 1 to 10; compare at the end.

**Tests:**
- `FrontierMapsAreUnchanged`: those ten hashes.
- `EvenMapsAreFairOnManySeeds`: 40 seeds, varying hills, water and towns as `ManySeedsGivePlayableMaps`
  does. Every `near` deposit within 128 m of its headquarters; for each matching pair of deposits and entry
  points, driving distances (`FlowField.Meters`) within a third of each other. If some seeds can't meet it,
  let the generator try up to five variations of the seed, always in the same order, and take the first that does.

## 1.7 The base-against-base battle

**Needs:** 1.1–1.6. **Read:** AI_OPPONENT.md section 5. **Files:** new `game/data/setups/base_vs_base.json`,
`BattleSim.cs` (`New`, `RollSupply`), `BattleResult.cs`, `Hud.cs`, `Hud.Result.cs`, `README.md`.

**Build:**
1. With equal sides and an `even` map, `New` puts up the enemy's headquarters at `(EnemyX, EnemyZ)` with the
   same starting goods. The player's stays first: views and tests use `Hubs[0]`.
2. Entry points belong to the side the map says. `RollSupply` rolls once, and each side receives the same
   lines at its own first or second entry point. Add an owner to `SupplySpec` only if it is needed.
3. Forces without `At` start around their own headquarters, as close as the player's do.
4. The setup: the operation's deposits arranged as in section 5; for each side 2 engineering vehicles, 1
   command post, 1 fuel tanker, 1 supply truck, 8 cargo trucks, 4 main battle tanks, 2 recon vehicles and 4
   armed robots; starting goods 450 steel, 220 parts, 250 fuel, 60 electronics, 120 ammunition; no raids.
5. **Winning:** if the enemy had a headquarters at the start, the battle is won when it is gone, and other
   buildings don't matter. Otherwise the outpost rule stays as it is.
6. Menu item **Base against base**. The result title says which headquarters fell. No outpost counter.

**Tests:**
- `BothSidesStartEven`: equal goods, forces and supply rates; trucks docked at their own headquarters.
- `DestroyingTheEnemyHeadquartersWins`: with another enemy building still standing.
- `AnEvenBattleSavesAndLoads`: identical after 60 seconds.

**In-game:** start it, look at both bases, send a screenshot. The enemy does nothing yet.

---

# Milestone 2: Knowledge and command core (Opus 5.5)

**First:** review milestone 1 (`/code-review` on its branch), above all for places that still ask
`Owners.Player` about a rule, and fix what you find.

## 2.1 Fog and memory for each side

**Needs:** 1.7. **Files:** `BattleSim.Fog.cs`, `BattleSim.Network.cs`, `BattleState.cs`, `SaveGame.cs`.

**Build:**
1. Put what a side knows in one saved class, `SideMemory { Owner, Explored, Ghosts, Memories, bridges as
   last seen }`, in `BattleState`, with the unsaved in-sight map beside it in `BattleSim`.
2. Keep every public member the views use (`CellInSight`, `CellExplored`, `InSight`, `State.Ghosts`,
   `State.Memories`, `FogVersion`) meaning the player's, so that no view has to change here. Add versions
   that take an owner.
3. `LookAround`, `LookOut` and `Remember` work for a side. `_views` depends only on the place and the eyes,
   so both sides share it; raise `MostViews` if needed.
4. Work out the fog for every full side. Scripted enemies get none, as today.
5. A player's building counts as `Seen` by a full enemy by the same rule as the reverse. Scripted enemies
   keep the old one.
6. `Ghost` and remembered buildings record the tick they were last seen.

**Watch:** cost. Run `-- bench` before and after. If the average rises more than 0.5 ms, refresh the sides on
different ticks.

**Tests:**
- `EachSideRemembersOnlyWhatItSaw`: an enemy scout passes a player's depot; only the enemy remembers it;
  damaged out of sight, its memory doesn't change.
- `FogOfWar...` tests pass unchanged.

## 2.2 Network and targeting for each side

**Needs:** 2.1. **Files:** `BattleSim.Network.cs`, `BattleSim.Combat.cs`, `BattleSim.Drones.cs`, `BattleSim.cs`
(`AddUnit`).

**Build:**
1. Coverage for each full side; `Coverage` stays the player's. `InCoverage` takes an owner.
2. `Linked` for units and drones, and the sharing in `Look`, follow the owner's coverage for full sides.
   Scripted enemies stay linked.
3. `Attack`, `FindTarget` and drone hunting: a full side can't target what it hasn't seen.

**Tests:**
- `AFullEnemysRobotsNeedTheNetwork`: out of coverage they take no orders and do less damage; an enemy
  command post restores both.
- `AFullEnemyCantTargetWhatItHasntSeen`: units, buildings and drones.

## 2.3 Roads nobody has seen

**Needs:** 2.1, 1.3. **Files:** `BattleSim.Fog.cs`, `BattleSim.cs` (`PlanRoad`), `TerrainView.cs`, `Minimap.cs`.

Roads laid by the enemy show through the fog today, on the ground and on the minimap.

**Build:**
1. `SideMemory` keeps the roads a side knows: all that stood at the start, its own, and others once seen.
   `KnownRoad(cell, owner)` reads it, and a version number tells the views to redraw.
2. `TerrainView.RoadImage`, its grass and tree clearing, the hub rings and `Minimap` use only what the player
   knows: known roads, own buildings, remembered buildings.
3. `PlanRoad` takes an owner and plans with the roads that side knows. Two refusals for something unseen are
   accepted (AI_OPPONENT.md, section 15).

**Tests:** `EnemyRoadsStayHiddenUntilSeen`, also after loading.

**In-game:** a screenshot of an enemy road before and after a scout passes. `--only=base+operation`.

## 2.4 Commander skeleton

**Needs:** 2.2. **Read:** AI_OPPONENT.md sections 2 and 4. **Files:** new `src/LogRts.Sim/Ai/`
(`Commander.cs`, `CommanderState.cs`, `SideView.cs`, `Orders.cs`, `Operation.cs`, `OperationRunner.cs`),
`BattleSetup.cs`, `BattleState.cs`, `BattleSim.cs`, `SaveGame.cs`, `base_vs_base.json`.

**Build:**
1. The interfaces in section 4.1, complete, with comments that say who uses them.
2. `BattleSim` makes a `Commander` for every `CommanderState`, and `New` makes a state for every
   `CommanderSpec`. They think at the point in `Tick` where raids are handled now.
3. `Commander.Think` gives each part its turn, offset so that two parts or two commanders don't think on the
   same tick.
4. `SideView` is the only source of knowledge; enemy vehicles come out as `Contact`, never as `Unit`.
5. `Orders` fills in the owner, keeps to two group orders in ten ticks (the rest wait their turn, and the
   waiting ones are saved), and logs refusals, repeated ones once with a count.
6. `OperationRunner` moves operations through their phases and hands each to a handler for its kind:
   `interface IOperationHandler { OperationKind Kind { get; } void Tick(Operation op); }`. No handlers yet.
7. Strength estimates from section 9 in `Strength.cs`, for own units and for contacts with their age.
8. Nothing it does shows in the battle yet, apart from a log line at the start.

**Tests:**
- `OnlyTheViewAndOrdersTouchTheSimulation`: no file in `Ai/` except `SideView.cs`, `Orders.cs` and
  `Commander.cs` contains `BattleSim` or `BattleState`.
- `ACommanderSavesAndLoads`: two commanders, saved and loaded, continue identically for 60 seconds.
- `ACommanderActsOnlyOnWhatItHasSeen`: two copies of a battle each get one extra player tank in a different
  unseen corner, so ids stay equal. After 60 seconds both commanders' logs and orders are the same. **Keep
  this test working through every later milestone**: lengthen or move it as the commander does more.

## 2.5 Quartermaster

**Needs:** 2.4. **Read:** AI_OPPONENT.md sections 6 and 7. **Files:** new `Ai/Quartermaster.cs`,
`Ai/Income.cs`, `Ai/AiRules.cs`, `game/data/ai.json`, `Defs.cs` (`GameData.Load`), `Tests.cs` data loading.

**Build:**
1. `ai.json`, read by `GameData` as `AiRules` and checked like the other files: unknown ids, empty openings
   and missing difficulty levels are errors. Begin with a short opening called `test`.
2. `Want { Kind (Building, Unit, Route, Depot), Type, Count, Reason, Near? }` and the list in the state.
3. `Income`: what each good gains and loses a minute, from working buildings, their recipes, power, supply
   from home with trucks on it, and planned use. Derive it from the data, not from section 6's table.
4. The steps in section 7, including the search down the chain, reserving, and power first.
5. Where to build is asked of `IBuildSites { (int X, int Z)? Site(int type, Vector2? near); }`. Until 3.4, a
   simple one takes the nearest legal cell to the headquarters.
6. Write every choice and its reason to the log: "Steel mill: steel is 140 short and income is 12 a minute".

**Tests** (prepared situations, no long battles):
- `AMissingGoodAsksForWhatMakesIt`: wants a vehicle plant, no steel income, iron in reach: mine, then mill.
- `TheChainSearchNeverLoops`: no iron deposit and no income: it ends, with a reason in the log.
- `TheFirstWantReservesItsGoods`.
- `PowerComesBeforeWhatNeedsIt`.
- `TheTestOpeningGetsBuilt`: the `test` opening stands after six minutes on one map.

**Leave for Sonnet, in comments where they belong:** what 3.4 to 3.7 should plug in, and what they mustn't
change.

---

# Milestone 3: Working economy (Sonnet 5.5)

If the quartermaster itself decides badly (asks for the wrong thing, loops, starves the first want), don't
patch around it in the planner. Write down the situation and take it to Opus.

## 3.1 Debug view

**Needs:** 2.4. **Read:** UI_GUIDE.md sections 1–5. **Files:** new `game/scripts/CommanderView.cs`, `Main.cs`,
`Hud.cs`, `README.md`.

**Build:**
1. **F4** switches it on and off. It isn't a player feature, so it needs no icon or button.
2. A panel with the commander's difficulty, opening, stance, first eight wants with reasons, operations with
   phase and reason, stock and income, rescues, and the last 15 log lines.
3. On the map: its units and buildings even in the fog, contacts with their age, operation routes, staging
   points and targets. Reuse `LogisticsOverlay.Ribbon` and `Ring`.
4. With two commanders, F4 again goes to the second, and then off.
5. With the view off it costs nothing.

**Tests:** in-game, in the `controls` section: F4 shows it and names the stance. Send a screenshot.

## 3.2 Duel runner

**Needs:** 2.5. **Read:** AI_OPPONENT.md section 14. **Files:** new `src/LogRts.SimTests/Duel.cs`, `Program.cs`,
`README.md`, `CLAUDE.md` (Testing).

**Build:**
1. `-- duel`, with `--seeds=1-8`, `--minutes=90`, `--a=normal`, `--b=normal`, `--openings=x,y`, `--log=FOLDER`.
   Seeds run side by side.
2. Both sides get a commander. Nobody is the player: make sure nothing needs one.
3. A row for each seed and side: opening finished at, buildings, vehicles built and lost, trucks lost, first
   raid, first assault, rescues, most repeated refusal, winner and time. Then averages, and real seconds used.
4. `--log` writes each commander's log.
5. `--check=3` to `--check=6` apply that milestone's limits from section 14, name each failure and return 1. `--check=3` plays 80 seeds
   (since 2026-12-22), the others 8 unless `--seeds` says otherwise.

**Tests:** none in the suite, beyond running it: `-- duel --seeds=1-2 --minutes=10`. Report how long it took.

## 3.3 Map analysis

**Needs:** 2.4. **Read:** AI_OPPONENT.md section 10. **Files:** new `Ai/MapAnalysis.cs`; `SideView.cs`.

**Build:**
1. At the start and after loading, not saved: approach routes, crossings, staging points and sites, from what
   both sides know.
2. Routes with `GridSearch` on movement cost. For the second and third, multiply the cost within 12 cells of
   the earlier ones by 3, except within 30 cells of either headquarters. Drop one that is more than 1.8 times
   as long as the first, or shares over 60% of its cells with another.
3. A staging point: passable, off the road, room for 15 vehicles within 60 m, at about a third and two thirds
   of each route; prefer trees between it and the enemy's headquarters.
4. Under 100 ms on the PC. Show the routes in the debug view.

**Tests:** `EveryEvenMapHasARouteAndStagingPoints` on 20 seeds: one to three routes, all drivable; each
staging point reachable from both headquarters; at least 12 of the 20 have two routes or more. If that share
isn't reached, report the number rather than loosening the rules.

## 3.4 Base planner

**Needs:** 2.5, 3.3. **Read:** AI_OPPONENT.md section 7, *Base planner*. **Files:** new `Ai/BasePlanner.cs`
(an `IBuildSites`).

**Build:**
1. Candidates: legal cells (`SideView.CheckPlacement`) inside a base's radius; for mines, cells on the deposit;
   for depots, cells near the wanted place.
2. Score as in section 7 and take the best. Weights in `ai.json`.
3. Keep one free cell round every building and the way from the headquarters' gate clear. Vehicles must be able
   to leave: after choosing, check with the map that every plant and the gate still reach the road.
4. Look at no more than 400 candidates for one request. If nothing fits, return none and log it; a warehouse
   or depot elsewhere is the quartermaster's business.

**Tests:**
- `AMineIsPlacedWhereMostOfItIsOnTheDeposit`.
- `ABaseLeavesRoomToDrive`: 15 buildings on five maps; each has a free cell all round, and a vehicle made at
  each plant can reach the entry points.

**In-game:** screenshot of a base it built after ten minutes.

## 3.5 Openings

**Needs:** 3.2, 3.4. **Read:** AI_OPPONENT.md sections 6 and 7. **Files:** `ai.json`.

**Build:**
1. Write `standard`, `fast_armor` and `expander` as section 7 describes. Add up the cost of each step against
   the starting goods and the weakest supply from home (strength 0.7, no extras), and write the running total as
   a comment in the report, not in the file.
2. Vehicles belong in the openings too: trucks, a third engineer, the first tanks.
3. Adjust the order until each is finished by minute 15 in at least 7 of 8 seeds with at most one rescue.

**Leave alone:** costs, recipes and any code. If an opening can't work without changing those, report why.

**Tests:** `EveryOpeningNamesRealThings` (ids, counts, and each plant has its inputs made or delivered before it
is needed). Show the `duel` table for each opening.

## 3.6 Roads and convoy routes

**Needs:** 3.4. **Read:** AI_OPPONENT.md section 7, *Roads and convoys*. **Files:** new `Ai/Logistics.cs`,
`Quartermaster.cs` (only where its comments allow).

**Build:**
1. Every depot and remote mine that has no road gets the cheapest one (`PlanRoad`), if the steel is there after
   the reserve.
2. One route for each good waiting at an entry point, to the nearest base that needs it, most needed first. Two
   trucks each, more when goods pile up there, fewer when the destination is full.
3. Depots are kept stocked from the headquarters: fuel and ammunition first.
4. Ask the quartermaster for trucks or tankers when a route stands short for a minute.
5. A route that lost a truck to an attack in the last ten minutes gets a design with one or two escorts.
6. Roads that lead over a fallen bridge: send an engineer if there is steel, or plan another.

**Tests:**
- `ItFetchesWhatArrivesAtItsEntryPoints`.
- `ARaidedRouteGetsEscorts`.
- `ADepotItBuildsGetsARoadAndSupplies`.

## 3.7 Expansion, rebuilding and rescue

**Needs:** 3.6. **Read:** AI_OPPONENT.md section 7, the last three parts. **Files:** new `Ai/Expansion.cs`,
`Ai/RescueRule.cs`; `Orders.cs` and `BattleSim.Costs.cs` for the one method that grants goods.

**Build:**
1. Expansion, rebuilding and rescue as written there, figures in `ai.json`.
2. The rescue is `BattleSim.GrantRescue(owner, good, amount)`, called only through `Orders`. It refuses anything
   over the limits itself, so a bug can't turn it into free goods.
3. Log every rescue with what it was stuck on.

**Tests:**
- `AnEmptyDepositIsReplaced`.
- `ALostBuildingIsRebuiltOnceTheEnemyHasGone`.
- `RescuesAreLimitedAndLogged`: a base that can't recover gets exactly four, five minutes apart.

**End of milestone:** `-- duel --check=3` passes. Then playtest: watch a battle with F4 on.

---

# Milestone 4: Basic fighting (Sonnet 5.5)

## 4.1 Scouting

**Needs:** 3.3. **Read:** AI_OPPONENT.md section 8. **Files:** new `Ai/Scouts.cs` (with the Scout handler),
`SideView.cs` for the hint.

**Build:**
1. Two recon vehicles, replaced through the quartermaster when lost, on the rounds section 8 describes. Choose
   the next place by how long ago it was last seen.
2. A scout that meets armed enemies within their range plus 60 m turns back toward its nearest base, then picks
   another place.
3. Other parts can ask for a look: `Request(Vector2 at, string why)`.
4. The hint, from a method of `SideView` that applies the waiting times itself.

**Tests:**
- `ScoutsFindTheEnemyBase`: within ten minutes on four of five maps, against an idle player.
- `ScoutsTurnBackFromGuns`.
- `AHintComesOnlyAfterALongBlindSpell`, and it is an area, not a building's position.

## 4.2 Groups

**Needs:** 3.7. **Read:** AI_OPPONENT.md section 9, *Groups*. **Files:** new `Ai/Forces.cs`.

**Build:**
1. Companies with the purposes and numbers in section 9 (planned sizes in `ai.json`). New vehicles go to the
   group farthest below its plan, home guard first.
2. Missing vehicles become wants, so that the plant builds what groups need.
3. Give groups with a tanker or supply truck a convoy design on their company line.
4. Merge what is left of a group under a third of its size into another.
5. Waiting groups stand near the headquarters or a depot, off the roads, on the enemy's side.
6. Robots go only to groups with a command post, or ones that stay in coverage.

**Tests:**
- `NewVehiclesFillTheHomeGuardFirst`.
- `ABrokenGroupIsMerged`.
- `GroupsWaitOffTheRoad`.

## 4.3 Base defense

**Needs:** 4.2. **Read:** AI_OPPONENT.md section 9. **Files:** new `Ai/DefendHandler.cs`.

**Build:**
1. Threats: armed contacts within 350 m of a base, mine or route, put together when within 150 m of each other.
2. Answer with the nearest groups until they reach 1.3 times the threat, home guard first. Anything left over
   goes on with what it was doing.
3. If nothing is strong enough, gather at the headquarters and fight there rather than one by one.
4. Trucks on a threatened route wait if the threat is on their road.
5. Call it off when nothing has been seen there for 30 seconds. Don't chase beyond 400 m.

**Tests:**
- `TheHomeGuardMeetsARaid`.
- `ASmallProbeDoesntPullTheWholeArmyHome`.
- `AWeakDefenseGathersFirst`.

## 4.4 Raids

**Needs:** 4.1, 4.2. **Read:** AI_OPPONENT.md section 9, *Operations*. **Files:** new `Ai/RaidHandler.cs`,
`Ai/Schedule.cs`.

**Build:**
1. Targets: player's trucks and roads where trucks have been seen, remote mines, depots. Score by value, guards
   seen, distance and time since the last visit.
2. The four phases, with the gather and withdraw rules of section 9. A raid on a road waits beside it, in trees
   if there are any, for up to three minutes.
3. Leave after the trucks are dead or a defense at least as strong arrives.
4. Until the strategist exists, `Schedule` starts raids: earliest time and gap from section 12. Keep it small;
   5.1 replaces it.

**Tests:**
- `ARaidHitsAConvoyRoadItHasSeen`.
- `RaidersGatherBeforeTheyGo`.
- `RaidersLeaveWhenAStrongerForceArrives`: at least half get home.

**End of milestone:** `-- duel --check=4` passes. Then the **first real playtest**. Ask the user: did its raids
feel deliberate, did it defend itself, what looked stupid? Write the answers at the end of this file.

---

# Milestone 5: Real attacks (Opus 5.5)

**First:** review milestones 3 and 4 on their branches, read the playtest notes and the logs of eight duels, and
fix what the assaults would stand on: stuck groups, starved wants, unsupplied companies.

## 5.1 Strategist

**Needs:** 4.4. **Read:** AI_OPPONENT.md section 11. **Files:** new `Ai/Strategist.cs`, `Schedule.cs` (goes),
`Commander.cs`.

**Build:**
1. Stances, scoring, holding time and what each stance asks of the other parts, with figures in `ai.json`.
2. It decides which operations start, within the limit on how many run at once.
3. It remembers what each target held and how each assault ended, and asks for more next time.
4. One log line for each change, with the numbers behind it.
5. Leave comments where 6.1 (feints), 6.2 (difficulty) and 6.3 (pacing) plug in, and say what they mustn't change.

**Tests:**
- `AStrongThreatAtHomeTurnsItToDefense`.
- `HeavyLossesMakeItRecover`.
- `StancesDontFlicker`: no more than one change in 90 seconds in a 20-minute battle, apart from Defend.

## 5.2 Assault planner

**Needs:** 5.1. **Read:** AI_OPPONENT.md sections 9 to 11. **Files:** new `Ai/AssaultHandler.cs`, `Ai/Target.cs`.

**Build:**
1. Choose the target: worth, estimated defense, distance and how fresh the look is. Depots and mines on the way
   first; the headquarters when the strength and ammunition for it are there.
2. Choose the route: shortest, adjusted for danger and for what failed last time.
3. Use as many groups as needed for 1.3 times the defense, moving together: the slower sets the pace at every
   waypoint.
4. At the target: defenders first, then buildings that shoot back or supply it, then the rest. Launchers send
   salvos at seen groups from behind the line. The command post stays 150–250 m behind.
5. Look again before the strike: if the defense is now over the limit, wait for more, pick something else or
   call it off.

**Tests:**
- `GroupsStrikeTogether`: two groups from different places reach the target within 20 seconds of each other.
- `AnAssaultIsCalledOffWhenTheDefenseHasGrown`.
- `LaunchersStayBehindTheLine`.

## 5.3 Staging and supply

**Needs:** 5.2. **Read:** AI_OPPONENT.md section 6, *Attacking*, and section 9, *Supply check*. **Files:** new
`Ai/Staging.cs`, `AssaultHandler.cs`, `Logistics.cs`.

**Build:**
1. The supply check, with what is missing passed to the quartermaster as wants.
2. A forward depot on the way for distant targets: site from the map analysis, engineers with a guard, road and
   routes, stocked before the group moves up.
3. Estimate the ammunition the target needs (its health and the defenders') against what the group and its supply
   trucks carry. Not enough means more trucks or a smaller target.
4. During a long fight, whoever is low pulls back to the supply trucks and returns.

**Tests:**
- `NoAssaultLeavesWithoutSupply`.
- `ADistantTargetGetsAForwardDepotFirst`.
- `AnAssaultCanActuallyDestroyAHeadquarters`: a full main force against an undefended one wins without running
  dry.

## 5.4 Withdrawal, follow-up and the danger map

**Needs:** 5.3. **Read:** AI_OPPONENT.md section 9. **Files:** new `Ai/DangerMap.cs`, `AssaultHandler.cs`,
`RaidHandler.cs`, `Scouts.cs`.

**Build:**
1. Withdraw at the limits in section 9. Tanks that can still fire go last. Head for the nearest base with fuel
   and ammunition, not always home.
2. After a win, go on to the next target only if supply and strength still pass; otherwise hold, or go back.
3. The danger map (saved, halving every five minutes), used by routes, raids, scouts and convoys' escorts.
4. Never strand anyone: a group that can't get home on its fuel waits for its tanker.

**Tests:**
- `ALosingAssaultWithdrawsWithSomethingLeft`.
- `ItAvoidsTheRoadWhereItWasAmbushed`.
- `AWinIsFollowedUpOnlyWithSupplies`.

**End of milestone:** `-- duel --check=5` passes, `-- bench` is no slower than before, and a playtest of a whole
battle. Notes at the end of this file.

---

# Milestone 6: Character and cleanup (Sonnet 5.5)

## 6.1 Feints

**Needs:** 5.4. **Files:** new `Ai/FeintHandler.cs`, `Strategist.cs` (where its comments allow).

**Build:** before some assaults (section 12), company 7 takes two to four fast vehicles down a different route, 60
to 90 seconds ahead. It makes sure it is seen or shoots at something at the edge, stays 45 seconds, and goes home.
It never counts toward the assault's strength and never delays it by more than 90 seconds.

**Tests:** `AFeintGoesAnotherWayAndComesHome`; with only one route on the map there is none.

## 6.2 Difficulty

**Needs:** 5.4. **Read:** AI_OPPONENT.md section 12. **Files:** `ai.json`, `Commander.cs`, `Strength.cs`,
`BattleSim.cs` (`New`), `Hud.cs`.

**Build:**
1. Every row of the table. Reaction delay: a new contact or lost building reaches the strategist and the
   operations only after it. Units still shoot back at once.
2. The error is drawn once for each group of enemies and kept for two minutes, so that it doesn't jitter.
3. Hard's extra goods: starting goods and supply from home, in `New`.
4. Menu: **Base against base** opens a choice of Easy, Normal and Hard, with one line on each. Hard says: "The
   enemy starts with 25% more goods and gets 25% more from home."

**Tests:** `OnlyHardGetsMoreGoods`; `ReactionsAreDelayedByTheLevel`.

**In-game:** `--only=controls`, with a check that the choice starts a battle at that level.

## 6.3 Pacing

**Needs:** 6.2. **Read:** AI_OPPONENT.md section 11, *Pacing*. **Files:** `Strategist.cs` (where its comments
allow), `ai.json`.

**Build:** the gaps between assaults, the final push from minute 60, and no raid within 60 seconds of the player
beating off an assault.

**Tests:** `TheLastHalfHourIsDecisive`: from minute 60 the goal is the headquarters and the home guard is two
vehicles.

## 6.4 Battle timeline

**Needs:** 5.4. **Read:** UI_GUIDE.md sections 7 to 9 and 12. **Files:** `BattleResult.cs`, `Hud.Result.cs`.

**Build:**
1. The result holds the enemy commander's main moves from its log: opening, first raid, each assault with target
   and outcome, feints, big losses. At most 12, in plain words: "23:40 Attacked your north depot after a feint to
   the south; withdrew with 5 of 12 vehicles".
2. The result screen shows them under **What the enemy was doing**, in a list that scrolls.
3. Rescues appear as a count, if there were any.

**Tests:** `TheResultTellsWhatTheEnemyDid`. **In-game:** the result screen, with a screenshot at 1920×1080.

## 6.5 Tuning

**Needs:** 6.1–6.3. **Files:** `ai.json` only.

**Build:** run `-- duel --seeds=1-16` at each level, read the logs of the worst battles, change one group of figures
at a time, and keep a table of changes and results in the report. Stop when `--check=6` passes or after ten rounds.
Bring problems that figures can't fix to the user.

**Rounds so far** (`-- duel --seeds=1-8 --minutes=90 --a=hard --b=easy --check=6`; A wins / battles of 55 to 95 minutes):

| Round | Change | Result |
|---|---|---|
| 0 | none | 2 / 2 of 8 (A won seeds 2 and 4; six ran to 90 minutes) |
| 1 | `assaults.depotBeginSeconds` 90 to 240 | 1 / 1 of 8 (the forward depot still wasn't begun in 7 attempts) |
| 2 | `planner.safeMeters` 200 to 120 | 0 / 0 of 8 |

Both changes were taken out again. Figures can't fix what the logs show, which is the same as in milestone 5: of the
assaults that Hard began, 7 gave up because "the forward depot couldn't be begun" (the planner finds "no place for a
forward depot" 70 to 100 times first), 7 because the base would be left with 0 fuel and 0 ammunition after filling
everyone, and 7 were called home to meet the enemy's raids. Those are placement and supply rules in `BasePlanner`,
`Staging` and `AssaultHandler`, not figures. Stopped after two rounds to ask the user.

**Supply and depot rounds (2026-12-21, Opus).** The logs showed that the stock was short at a forward depot, not at
home: 34 of 35 waits, often with the headquarters full. The force drained its own depot as it moved up. The depot
site was refused for armed contacts seen near it, mostly passing scouts (about three quarters of refusals), or had
no room. Rules changed in `AssaultHandler`, `Staging`, `BasePlanner` and `Logistics`, described in AI_OPPONENT.md
section 11 (as built, milestone 5). Each round below was measured on its own. Check 5 is `--a=exact --b=exact`;
check 6 is `--a=hard --b=easy`; 90 minutes. Rounds 0 and 3 to 7 used 16 seeds, rounds 1 to 2 used 8.

| Round | Change | Check 5: first assault 18–28 / HQ destroyed | Check 6: A wins / 55–95 min |
|---|---|---|---|
| 0 | none (16 seeds) | 6 / 4 of 16 | 3 / 2 of 16 |
| 1 | fill at home, depot stocked before moving up, depot road and trucks first, `WaitSince` cleared on setting out | 4 / 1 of 8 | 0 / 0 of 8 |
| 1b | an assault still at home isn't called off by Defend | 4 / 1 of 8 | 0 / 0 of 8 |
| 2 | depot sites the planner can build, contacts weighed against the force, failed sites remembered | 4 / 1 of 8 | 0 / 0 of 8 |
| 3 | 1b for any base, not only the headquarters (16 seeds) | 6 / 2 of 16 | 1 / 0 of 16 |
| 4 | the force guards the depot from outside its reach while it is stocked | 6 / 2 of 16 | 2 / 1 of 16 |
| 5 | routes to other depots stand down while one is awaited | 6 / 2 of 16 | 1 / 0 of 16 |
| 6 | `assaults.depotShort` 550 to 800 | 9 / 2 of 16 | 3 / 3 of 16 |
| 7 | `logistics.mostTankers` 4 to 15 (the user's call; taken out again) | 9 / 2 of 16 | 3 / 3 of 16 |
| 8 | Defend stance only for bases that matter: the headquarters, one with plants, an assault's depot | 9 / 2 of 16 | 3 / 2 of 16 |
| 9 | outlying threats met only if they stay 20 s or do damage; groups meet before going out (taken out again) | 9 / 1 of 16 | 0 / 0 of 16 |

The supply machinery now works as meant. For the Hard side, assaults that never got ready fell from 53 to about
35, and targets taken rose from 2 to 11–20. But headquarters still rarely fall. Most assaults on a headquarters
still time out (12 minutes) while their depot is built or stocked, or lose their groups to base defense, which
the Hard side enters about twice as often as before. Raising `mostTankers` left more fuel in tankers and less at
the headquarters (under 80 in 28% of snapshots, against 16%), and below 80 no fuel goes out to depots, so it went
back to 4: the figures stand as in round 6. What remains
is the defense and fighting side: what triggers Defend, and attrition (about 75 of 100 vehicles built are lost).
Run to the 120 minutes that check 5 allows (16 seeds), headquarters destroyed: 3 of 16 with round 7, 5 of 16 before
any of these changes. The first assault left on time in 9 of 16 battles, against 6.

**Defense rounds (2026-12-21).** Logs with the loss of every vehicle showed that about a third of all losses came in
base defense, mostly 400 to 1200 m from home, chasing enemies past outlying depots, mines and roads (452 defenses
begun by the Hard side in 16 battles, 23 of them won, 419 ended with nothing seen), against 4% in assaults. And 52 of
the Hard side's 53 turns to Defend were for a depot, 35 of them depots nobody waited at, each calling every assault
home. Round 8 halved the turns to Defend (53 to 27) and lets more assaults set out (24 to 27); the checks barely
moved. Round 9 cut the Hard side's defense sorties from 413 to 260 and its losses from 73 to 67 a battle, but both
sides play by it and the Easy side gained more (71 to 58), so the Hard side won none. Round 9 also brought
`--check=4` to 6 of 8 (5 of 8 without it), which passes. The user had round 9 taken out: the figures stand as in
round 8, and `--check=4` is at 5 of 8 again. What is left for checks 5 and 6 is how assaults fight once they arrive:
most still end beaten or never get ready.

**Then** a playtest at each level. The user's impressions count for more than the table.

## 6.6 Removing the old raids

**Done 2026-12-21, on the user's word.** Removed: `BattleSim.Raids.cs` (`RouteCells` moved to `BattleSim.Convoys.cs`), `operation.json`, the setup's `raids` and `maxRaiders`, `Unit.Raid`, `BattleState.Raids` and `RaidDue`, `TickRaids`, the menu item "Buildup operation". Saves are version 24. Tests removed: `RaidsArriveOnScheduleFromTheEdge`, `RaidsHurtUnguardedConvoysAndGuardsHelp`, `AnAssaultGoesForTheHeadquarters`, `SaveAndLoadDuringARaid` (`SaveAndLoadDuringAFight` already covers saving in a fight, on `skirmish`). `OutpostsStandOnManyMaps` and `EnemyBuildingsStayOnceFound` now run on `skirmish` (the first with three outposts set in the test). The in-game `operation` section plays `base_vs_base`; its raid step places enemy vehicles beside a truck. The computer opponent's own raids (`RaidHandler`) stay.

**Needs:** the user's word that the new opponent replaces them. **Files:** `BattleSim.Raids.cs` (goes),
`operation.json` (goes), `BattleSetup.cs`, `BattleState.cs`, `BattleSim.cs`, `SaveGame.cs`, `Hud.cs`,
`InputTest.cs`, `Tests.cs`, and the documents.

**Build:**
1. Move `RouteCells` out of `BattleSim.Raids.cs` first: views use it.
2. Remove raids from the setup, the state, the units (`Unit.Raid`) and `Tick`, the operation setup, and its menu item.
3. Keep `skirmish.json`, scripted enemies and the outpost rule: the skirmish and many tests use them.
4. The in-game `operation` section plays `base_vs_base`. Its raid step places enemy vehicles beside a convoy
   instead.
5. Remove the tests of raids and the operation. Keep what else they covered: outposts on many maps and saving during
   a fight.
6. Update `README.md`, `PHASE3.md` (a note that raids and the operation were replaced), `DESIGN.md`, `CAMPAIGN.md`,
   `AI_OPPONENT.md` (status and what was built differently) and `CLAUDE.md`.

**Tests:** the whole suite, all in-game sections, and `-- duel --check=6`.

---

# Open duel checks

Not met, and not blocking anything (see `CLAUDE.md`). Run them after AI changes and report the figures; don't tune
for them unless the user says to. Later features may move them. Figures as of 2026-12-22, with free supplies for new vehicles, after milestone 6 and the
supply and depot rounds; `--seeds=1-16` unless noted.

| Check | Command | Needs | Now | What is known |
|---|---|---|---|---|
| 4: both sides lost trucks | `-- duel --check=4` (normal against normal, 8 seeds) | 6 of 8 | 6 of 8 (4 before free supplies) | The raid, scouting and defense rules don't make both sides lose trucks often enough. It reached 6 of 8 at milestone 5 and 2 of 8 after the milestone 6 delay and error; round 9 (taken out) brought it to 6 |
| 5: first assault leaves between minutes 18 and 28 | `-- duel --a=exact --b=exact --check=5` | 6 of 8 (12 of 16) | 12 of 16 | Better after the depot rounds (6 before) |
| 5: a headquarters destroyed by minute 120 | same | 6 of 8 (12 of 16) | 2 of 16 | Assaults on a headquarters time out in 12 minutes while their depot is built or stocked, or lose their groups to base defense; about 75 of 100 vehicles built are lost |
| 6: a decisive battle of 55 to 95 minutes | `-- duel --a=hard --b=easy --check=6` | 4 of 8 (8 of 16) | 2 of 16 | Most battles run to the limit: assaults end beaten or never get ready |
| 6: Hard beats Easy | same | 7 of 8 (14 of 16) | 3 of 16 | Same cause: how assaults fight once they arrive, and what triggers Defend |

What the logs point at (details in 6.5, "Supply and depot rounds" and "Defense rounds"): the supply machinery now works,
and what is left is how assaults fight once they arrive and how much of the army is lost in base defense and in
assaults. Ideas for later: smarter targeting and force sizing, fewer defense sorties, repairs or reinforcements
during an assault.

**2026-12-22, after every start got a second oil and iron deposit** (16 seeds; maps differ from the figures above): check 4 is met; check 5 is
at 4 and 3 of 16, the first assault being off its time more often than before; check 6 is at 0 and 2 of 16.

**2026-12-22, battle figures changed at the user's word** (same 16 seeds): check 4 is at 5 of 8 (one below); check 5 is at **13** of 16, so the first
assault is met, and 2 of 16; check 6 is at 2 and 3 of 16. Check 3 holds.

**2026-12-23, with tankers for liquids, ordered convoys and factory levels** (same seeds): check 4 is at 5 of 8; check 5 meets the first
assault and has a headquarters destroyed in 5 of 16; check 6 is at 2 and 3 of 16. Check 3 holds.

**2026-12-24, after the playtest fixes** (`PLAYTEST_FIXES.md`; same 16 seeds): check 4 is at 5 of 8; check 5 meets its first assault and has a headquarters destroyed in
2 of 16; check 6 is at 2 and 2 of 16. Check 3 holds.

- Why the first assault was late: of 47 assaults planned in six battles of 70 minutes, 18 set out and 18 never got ready, mostly because
  a forward depot couldn't be begun or stocked in time. Vehicle plants stood idle in about 80% of the looks for want of steel and parts,
  while fuel, electronics and ammunition piled up.
- Changed: steel from home 20 to 30 a minute and parts 15 to 25 (`rules.json`); a forward depot only beyond 1,800 m, not 1,200; odds 1.3 to
  1.7, pull back 0.6 to 0.4, fewest left 0.4 to 0.25 (`ai.json`).
- Tried and left out: a headquarters of 3,500 health instead of 6,000 (nothing by itself; with the rest 6 destroyed instead of 4 of 16), and tanks
  that burn 5 fuel per km instead of 8 (14 first assaults instead of 13, 4 headquarters instead of 2; but a tank then no longer runs dry on a trip across
  the map, which PHASE3.md asks for). More steel and parts alone: 5 and 2 of 16. Less fuel and the longer distance alone: 7 and 5.
- Still open: armies grow and lose more (111 of 143 vehicles), so headquarters rarely fall. That is about how assaults fight, not about figures.

**2026-12-22, after the logistics and repair changes** (LOGISTICS_PLAN.md; same seeds): check 4 at 4 of 8, check 5 at 10 and 1 of 16, check 6 at
3 and 3 of 16. Repairs take 2 to 3% of the steel and parts, and losses are as before.

- Battles aren't larger after minute 20. Over seeds 1 to 24, a side has built 22 vehicles by minute 20 (18.5 before) but 84 by minute 60 (83), and has
  60 alive then, as before. With faster mills the opponent builds fewer of them (1.1 working instead of 1.4), since it adds one only when it is short.
  Mills 50% faster gave 87, which is within the chance from seed to seed (about 3).
- Three faults in where it builds were fixed: it refused its own copper or rare earth deposit when the drive was longer for it than for the enemy (2 of 200
  starts), took old roads cut through steep ground for impassable (which cut off a deposit in 1 of 200), and forgot a lost mine for good when an enemy passed before the new one was begun.

---

# Playtest notes

Written down after milestones 3, 4, 5 and 6: date, map, level, length, what felt good, what looked stupid.

- **2026-12-21, milestone 5, `base_vs_base`:** the user called it very good. One earlier attempt was cut short by
  a player supply truck stuck on a rail-entry route for a good that never arrives there (iron); fixed in d417884.
  No other details recorded.
