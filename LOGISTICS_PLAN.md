# Logistics and repair plan

Status (2026-12-22): **approved by the user. H1 done. Every other task is built and merged on logistics-convoys, not in main, and waits for the user to see it. Next: the user plays the two battles under O4.** The user's 13 suggestions for battles, the answers to the 24 questions about them,
and three additions (a rename, headquarters that can't be repaired, faster production), split into tasks by model.

## Which model does what

| Model | List price per million tokens, in / out | Tasks | Used here for |
|---|---|---|---|
| **Opus 5.6** | $4 / $20 | 4 | Where the right answer has to be found: convoys that can't lock up, vehicles deciding for themselves, the computer opponent, balance |
| **Sonnet 5.6** | $2 / $10 | 8 | Features whose rules are settled below |
| **Haiku 5.5** | $0.10 / $0.50 (five times that for prompts over 100,000 tokens) | 3 | Renaming, changing figures, bringing docs up to date |

**11 of the 15 tasks don't need Opus.** The split is a judgment, not a measurement; it follows what worked in [PHASE4.md](PHASE4.md).
The four Opus tasks are the largest, so expect the saving to be smaller than the count suggests.

- If a Sonnet or Haiku task fails its tests after three attempts, do that task with the next model up, then go back.
- A cheaper model stops and asks when the code contradicts its brief. It doesn't redesign.

## Order

| # | Task | Model, effort | Suggestion | Needs |
|---|---|---|---|---|
| 1 | [H1](#h1-rename-the-forward-depot) Rename to Forward Operating Base | Haiku, medium | added | |
| 2 | [S1](#s1-top-bar-totals-and-what-a-truck-carries) Top bar totals, what a truck carries | Sonnet, medium | 8, 9 | |
| 3 | [S2](#s2-mine-lines-delete-and-choose-the-destination) Delete lines; choose where a mine's line goes | Sonnet, medium | 7, 10 | |
| 4 | [S3](#s3-contact-alerts) Contact alerts | Sonnet, medium | 6 | |
| 5 | [S4](#s4-engineers-on-a-chosen-road) Engineers on a chosen road | Sonnet, high | 5 | |
| 6 | [O1](#o1-convoys-with-several-goods-in-both-directions) Convoys with several goods, both ways | **Opus, high** | 11, 12, 13 | S2 |
| 7 | [S5](#s5-the-supply-line-panel) The supply line panel | Sonnet, medium | 11, 12, 13 | O1 |
| 8 | [S6](#s6-engineers-repair-buildings) Engineers repair buildings | Sonnet, medium | 1 | |
| 9 | [S7](#s7-vehicle-repair-depot) Vehicle Repair Depot | Sonnet, medium | 3 | S6 |
| 10 | [S8](#s8-field-maintenance-vehicle) Field Maintenance Vehicle | Sonnet, high | 2 | O1, S7 |
| 11 | [O2](#o2-vehicles-fetch-supplies-and-repairs-themselves) Vehicles fetch supplies and repairs | **Opus, high** | 4 | S8 |
| 12 | [H2](#h2-faster-mines-mills-and-machine-shops) Faster mines, mills and machine shops | Haiku, medium | added | |
| 13 | [O3](#o3-the-computer-opponent-repairs) The computer opponent repairs | **Opus, high** | 1 to 3 | O2, H2 |
| 14 | [O4](#o4-balance) Balance | **Opus, high** | | O3 |
| 15 | [H3](#h3-closing-the-docs) Closing the docs | Haiku, medium | | O4 |

Tasks 1 to 5 stand alone: each can go to `main` by itself and be played at once.

**Saves.** O1, S7 and S8 each make old battle saves unreadable (a new convoy format, a new building, a new vehicle), and S7 and S8 campaign saves
too. Keep tasks 6 to 10 on one branch and merge them together, so your saves break once. Finish a campaign you care about before that merge.

**Playtest stops:** after 5, after 7, after 11 and after 14.

## Progress

Tick a task when its tests pass and the user has seen the result.

- [x] H1 · [ ] S1, S2, S3, S4 (built, not yet seen by the user)
- [ ] O1 (built, not yet seen by the user) · [ ] S5, S6, S7, S8 (built, not yet seen by the user)
- [ ] O2, O3, H2 (built, not yet seen by the user) · [ ] O4 (measured, waits for the user's two battles) · [ ] H3 (done, not yet seen by the user)

## How to run a task

Start a new session with the task's model and effort, and say: **"Do task S1 from LOGISTICS_PLAN.md."** Every task:

- Works on a branch and follows CLAUDE.md: tests for the rule in `src/LogRts.SimTests`, input and interface checks in `game/scripts/InputTest.cs`,
  the whole sim set before reporting.
- Follows [UI_GUIDE.md](UI_GUIDE.md) and its checklist (section 12) for anything on screen, and shares a screenshot of it.
- Adds saved fields with a default that means "as before", so that old saves still load. Only O1 raises the save version.
- Updates the design docs it makes wrong, ticks itself here, and notes anything the next task must know under its heading.
- Uses gray-box models. No paid model generation.

## Decided

Settled with the user on 2026-12-22. Don't reopen these in a task.

| Subject | Decision |
|---|---|
| Names | "Forward depot" becomes **Forward Operating Base**. The new building is the **Vehicle Repair Depot** |
| Headquarters | **Can't be repaired**, by anything. Every other building can |
| Building repair | Costs steel: half the build cost at most, less for simple buildings, in proportion to the damage. Not within 10 seconds of a hit. An engineer carries 20 steel. Bridges and roads still take steel straight from a base |
| Vehicle repair | Costs steel and parts. In the field up to 75%, at a Vehicle Repair Depot up to 100% and about three times as fast |
| Field Maintenance Vehicle | One vehicle at a time. Up to 2 in a company, 1 in a convoy (inside its limit of 7). Refills at the nearest base that has **both** steel and parts, then returns |
| Vehicle Repair Depot | Two vehicles at once. Only idle vehicles inside its base's reach come by themselves |
| Fetching supplies | Below 50% out of combat. In combat below 25% for fuel and ammunition, 35% for health. At most a quarter of a company at once. Never during a march, and the player's orders come first |
| Mine lines | The automatic line stays as a start. Once the player picks a destination it stays there. If the player deletes it, the mine has no line until they make one |
| Convoys | A line joins two places. Every truck has one good for the way out and one for the way back, never a mixed load. Loose trucks and designed convoys become one system |
| Loading | Load until the stock runs out, then go, but never with every truck empty. "Wait until full" can be switched on for each good |
| Full destination | On a two-way line, trucks bring the surplus back instead of waiting outside. Goods still can't leave through entry points |
| Top bar | With nothing selected, the total of headquarters and Forward Operating Bases; goods at entry points only in the tooltip. A selected factory still shows its base's stock |
| Contact alerts | Contact is being hit or firing, not seeing. One entry a fight, about four at most, hidden while the fight is on screen, gone 20 seconds after it ends |
| Computer opponent | Repairs too, as a second step (O3) |

---

# Opus tasks

## O1 Convoys with several goods, in both directions

**Why Opus:** it replaces the format that dispatch, escorts, company lines, mine lines and much of the computer opponent rest on, and the ways it can
fail are lock-ups that only show after minutes of play.

**Read:** `BattleSim.Convoys.cs`, `Escort.cs`, `Remote.cs`, `CompanyLines.cs`; `ConvoyRoute` in `BattleState.cs`; `Ai/Logistics.cs`, and every other use of
`route.Good`, `Trucks` and `Design` in `src/LogRts.Sim/Ai`.

**Build:**
1. A line is two places and a list of vehicles. Each hauler has a good out and a good back, either of which may be "nothing". Escorts, and one support
   vehicle, are part of the same list. Vehicles still only haul what they can (`hauls` in `units.json`).
2. One way of leaving, for all convoys, by the loading rule above. "Wait until full" and the maximum are set for each good and direction.
3. The line says what it waits for, by name: "Waiting for copper: 12 of 40".
4. A mine can be the start of a line the player makes (now `CreateRoute` wants a base at both ends).
5. Company lines and automatic mine lines keep working. The computer opponent's lines carry one good out and nothing back, as today.
6. Keep the present panel usable with the smallest change; S5 replaces it. Raise `SaveGame.CurrentVersion`.

**Watch for:** both ends waiting for each other; a waiting truck blocking the return load; a line deleted or a base lost while trucks are loaded (goods must not
vanish or double); a designed convoy with one empty truck, which waits forever today; a duplicate check that now has to mean "same two places".

**Tests:** each case above; two goods out and one back arrive in the right amounts; the total of goods is conserved; save and load in mid-run.
Then `-- bench`, and `-- duel` with the same seeds before and after: the computer opponent should do about as well as before.

**Done when** the tests pass, the duel averages hold, and the existing in-game sections pass.

**As built (2026-12-22), before S2, since it needs none of it:**
- `ConvoyRoute.Places` holds the vehicles (`Place`: type, `Out`, `Back`), `Rules` the maximum and "wait until full" of each good. `Unit.Place` is a
  vehicle's place; -1 means it only finishes its trip. `Design` and `Trucks` are now read from `Places`. `Escorted` says a convoy must go whole.
- A good goes one way only on a line, so a rule for a good is a rule for its direction.
- Several lines between the same two places are still allowed if their goods differ, because the computer opponent makes one for each good. The player's
  convoy tool never makes a second one: it calls `LineBetween` and `AddGood`.
- **For S2:** a line made from a mine replaces its automatic one, and deleting it brings the automatic one back. S2 still has to allow deleting for good.
- **For S5:** use `SetLoad`, `AddGood`, `SetDesign`, `SetSupport`, `SetRouteMax(…, good)`, `SetWaitUntilFull` and `WaitingFor`. The panel can't yet set
  "wait until full", a support vehicle, or the load of one vehicle, and shows only the first good's maximum.
- **For S8:** the support place takes any type with a `tender` (`IsSupportPlace`, `Support`); add the FMV there.

## O2 Vehicles fetch supplies and repairs themselves

**Why Opus:** it is movement decided during fights, marches and orders. The rules are short; what vehicles do between them isn't.

**Read:** `BattleSim.Tenders.cs`, `Fuel.cs`, `Formation.cs`, `Companies.cs`, `Combat.cs`, and what S6 and S8 added.

**Build:** a vehicle short of something goes to the support vehicle of its own company or convoy that has it, waits its turn, and goes back to its place. Thresholds
and limits as decided. A tanker's own 45 m reach stays, and starts below 50% instead of 25%. "In combat" is a hit or a shot in the last 10 seconds
(`LastFight`, from S6). When nobody embedded has the goods, it does what it does today.

**Watch for:** a company that drains out of the line one quarter after another; two vehicles circling each other when the support vehicle is itself on its way to
refill; support vehicles drawn into a fight; escorts leaving a moving convoy.

**Tests:** each threshold, in and out of combat; the quarter limit; an order cancels it; none on a march; back in place afterwards. `-- bench`, `-- duel`.

**As built (2026-12-22):** `BattleSim.Supplies.cs`; the figures are in `rules.json`, `fetch`. Only a company vehicle standing idle goes, to a support vehicle standing with the same company. A quarter of the company, and of its
fighting vehicles, at least one. Any order ends the trip, and it isn't sent again until its company marches or it is no longer short.
- For a repair in a fight it goes to the far side of the maintenance vehicle, and only if no visible enemy reaches that place: the vehicle has to stand more than about 215 m from the nearest enemy tank to be of use.
- A Vehicle Repair Depot wins over a maintenance vehicle whenever it would take the vehicle. Tankers and supply trucks start at 50%. Convoy vehicles never leave their place for supplies.
- **For O3:** the opponent's handlers give orders again every 4 to 15 seconds, and each ends a trip: leave vehicles with `SupplyNeed != None` out, and don't count them as moving where a check waits for a group to stand.
- **For O4:** `duel --check=3` still 6 of 8; open checks 4 at 4 of 8, 5 at 9 and 3 of 16, 6 at 0 and 1 of 16. The in-game test takes 2 min 9 s: S5 to O2 added about 23 s, and `campaign` was 30 s before.

## O3 The computer opponent repairs

**Why Opus:** planning behavior, and the parts of `AI_OPPONENT.md` that say when to spend.

**Build:** engineers repair damaged buildings when no fight is near; a Vehicle Repair Depot joins the build plans (`ai.json`) at a sensible point; companies get a Field
Maintenance Vehicle; badly damaged groups come home to be repaired before the next attack, if that is sooner than building new ones. It follows the same rules as the
player and gets no free goods. Update `AI_OPPONENT.md`, whose "Units" row leaves repairs to a separate decision.

**Watch for:** steel and parts already limit it: its vehicle plants stood idle in about 80% of looks (`AI_TASKS.md`). Repairs must not starve new vehicles.

**Tests:** it repairs, it doesn't repair its headquarters, it doesn't strip its reserve. `-- duel --check=3`, and the open duel checks reported in one line.

**As built (2026-12-22):** `Ai/Repairs.cs`; the figures are in `ai.json`, `repairs`; described in `AI_OPPONENT.md`, sections 7 and 9. One engineer at a time repairs buildings below 75% with no armed enemy seen near for a minute. One depot, wanted
after the opening once its vehicles' damage would take 30 steel. A field vehicle for each main force group with four fighting vehicles. A main force group below 70% is held until 90%, at most four minutes, if repairs are sooner than new vehicles.
- To protect the reserve it sets a minimum of 40 steel at the depot's base, which that base's factories leave alone too.
- **For O4, before and after on seeds 1 to 8:** built, lost and alive at minute 60: 96.6, 57.8, 61.8 before, 90.0, 51.5, 61.5 after. Alive at minute 40: 57.3 before, 54.3 after (about 4% fewer on seeds 17 to 40; neither the field vehicles nor
  the minimum causes it). Repairs take 3.0% of steel and 2.8% of parts. The depot does nearly all vehicle repairs; field vehicles use 4 to 7 steel a side in 90 minutes. The duel printout now shows these figures.
- **For O4:** `duel --check=3` still 6 of 8, and 34 of 40. Open checks: 4 at 3 of 8, 5 at 10 and 1 of 16, 6 at 1 and 1 of 16.

## O4 Balance

**Why Opus:** every figure here moves the others.

Tune, in at most three rounds before the user decides: repair prices and times, the capacity of the two new units, and production speed (H2). Look at:

| Question | How |
|---|---|
| Are battles bigger? | Vehicles built and alive at minutes 20, 40 and 60 in duels, against the figures under H2 |
| Do repairs matter without making armies immortal? | Share of steel and parts spent on repairs; losses per side |
| Do battles still end? | Decisive battles and their length. Repairs help the defender |
| Is two-way hauling too strong? | Goods delivered per truck, one-way against two-way |
| Does the campaign still hold? | `campaigns --check`. It uses the same recipes, and fewer wars ended on time in the H2 trial |

**Done when** the user has played two battles and accepts the feel. The open duel checks are reported, not chased.

**Measured (2026-12-22), no balance figure changed.** Per side over 24 battles, before O1 and now; the averages are uncertain by about 1 vehicle at minute 20 and 2.5 at minute 60.

| | Before O1 | Now |
|---|---|---|
| Built by minute 20 / 40 / 60 | 18.5 / 50.4 / 83.3 | 22.2 / 52.9 / 83.8 |
| Alive at minute 20 / 40 / 60 | 38.6 / 52.9 / 59.6 | 40.0 / 52.5 / 59.9 |
| Lost by minute 60 | 46.7 | 46.9 |
| Repairs' share of steel / parts, 90 minutes | 0 | 2.8% / 2.5% |
| Decisive within 90 minutes | 1 of 16 | 1 of 16 |
| Campaign wars that end on time, of 600 | 69.0% | 68.7% |

- Between computer opponents, battles are bigger only early on: with faster mills the opponent builds fewer of them. Production 50% faster, and repairs at a quarter of the price with a bigger, faster depot, made no difference larger than chance.
- A truck with goods both ways carries 1.5 to 2 times as much as one way.
- Three faults in where the opponent builds are fixed: it refused its own deposit when the drive was longer for it than for the enemy, took old roads through steep ground for impassable, and forgot a lost mine when an enemy drove by.
- By the user's decision of 2026-12-22 the checks play more seeds. `duel --check=3` plays 80 battles and passes (72, needs 70). `campaigns --check` plays 400 wars each way and misses three limits: 299 end on time (needs 300), hard beats easy in
  285 (needs 300), no essential good runs out for long in 339 (needs 350). See `PHASE4.md`, "Open campaign checks".
- Steel or ammunition runs out for more than five turns in 13.8% of 600 wars, 8.0% with the old recipes (both with key regions held for 6 turns).
- Open duel checks: 4 at 4 of 8, 5 at 10 and 1 of 16, 6 at 3 and 3 of 16.

**For the user to decide after the two battles:** whether bigger early and the same later is enough. If not, faster production won't change it: the opponent would have to keep building mills, or put more of its steel into vehicles.
Key regions are now held for 8 turns, built with O4 on the user's word.

**The two battles:**
1. Base against base, Normal, about 60 minutes. Build a second steel mill and a machine shop early, a Vehicle Repair Depot by about minute 15, and one supply line with goods both ways. Does the army feel larger, is a repair worth it
   next to a new tank, is the depot fast enough with two vehicles at once?
2. Base against base, Hard, up to 90 minutes. Attack with a company that has two Field Maintenance Vehicles, pull it back damaged and attack again; hit the enemy's remote mines and its depot. Do repairs up to 75% keep an attack going,
   does the enemy recover too easily, are its early raids fun, does the battle reach an end?

---

# Sonnet tasks

## S1 Top bar totals, and what a truck carries

**Read:** `Hud.cs` (`UpdateTopBar`), `Hud.Popups.cs` (the stores list already adds up totals), `Hud.Fight.cs` (`Bars`), `UnitsView.cs` (the tinted crate).

**Build:**
1. Nothing selected: totals of all headquarters and forward bases, with a label that says so. The tooltip lists each place, and entry points apart. A base or a building in its reach
   selected: that base's stock, with its name.
2. Things are paid from **one** base's stock. Where a price is refused although the total would cover it, the message says which base is short.
3. A selected truck shows the good's icon, name and "14/20". A tanker hauling crude shows that load, not the fuel it carries for others. Selected trucks have the good's icon above them.

**Tests:** in-game, `base` and `controls`: totals with two bases, the switch on selection, a loaded truck, an empty one, a hauling tanker.

**As built (2026-12-22):** `Hud.cs` (`UpdateTopBar`, `DrawCargoMarks`), `Hud.Fight.cs` (`Hauling`, `LoadRow`), `ShortAt` in `BattleSim.Costs.cs` names the base that is short.

## S2 Mine lines: delete, and choose the destination

**The bug behind it:** `TickRemoteRoutes` (`BattleSim.Remote.cs`) sets every mine line to the nearest base again and again, by straight-line distance. A copper line meant for the
headquarters therefore goes to a nearer forward base.

**Build:**
1. `SetRouteTarget(route, base, owner)`: moves the line and marks it as the player's choice. `TickRemoteRoutes` leaves such a line alone. If the chosen base is destroyed, the line becomes
   automatic again and the player is told.
2. A deleted automatic line stays deleted: remember it on the mine. The mine's panel then says "No supply line" with a button to make one.
3. The line panel gets **Change destination** (then click a base) and a clear **Delete line** button, for ordinary and mine lines. The Delete key does it too. A company's line has neither.
4. Starting a new line by clicking a remote mine (`ClickRoute` in `PlayerInput.cs`) uses the same order, not a refusal.

**Tests:** the choice survives a nearer base being built; the chosen base destroyed; deleted stays deleted, also after saving and loading; trucks of a deleted line are freed with their goods accounted for.
The computer opponent's mine lines behave as before.

**As built (2026-12-22):** a mine has exactly one line (`CreateRoute` from a mine moves it). `ConvoyRoute.Chosen` and `ChoiceLost`, `Building.NoLine`, `SendFromSite`,
`SetRouteTarget`; the save version is unchanged.
- **For S5:** keep the panel's `ChangeDestination` and `DeleteLine` buttons and `Tool.LineTo`.

## S3 Contact alerts

**Read:** `Alerts.cs` (one latest alert, fights joined within 250 m), `Hud.cs` (`UpdateAlert`), `Main.cs` (the J key), `Minimap.cs` (the ring).

**Build:** keep a list of fights instead of one alert, fed by the player's units and buildings being hit, and by their firing. Each off-screen fight has a row: icon, what is fighting, where. A click
moves the camera there. Rows follow the decided rules, and keep their place while others come and go. J goes to the next one. The sound plays for a new fight, not for each hit.

**Tests:** in-game, `combat`: two fights give two rows; one on screen hides; it comes back when the camera leaves; it goes 20 seconds after the last shot; a click lands on it.

**As built (2026-12-22):** `Alerts.cs` (`Fights`), `Hud.Alerts.cs` (rows and J). Convoys short of vehicles, destroyed bridges and a mine line turning automatic stay one-line notices.
- **For S6:** `Alerts` reads the battle's events; it does not need `LastHit` or `LastFight`.

## S4 Engineers on a chosen road

**Now:** each side has one queue of road cells (`RoadWork`), and `AssignRoads` puts engineers on all of it.

**Build:** a list of road jobs, each with its own id, cells and progress. Engineers are assigned to one; those without a job help the nearest. A right-click on a planned road with engineers selected assigns them, as with a
building, and a click on it shows its length, cost left and engineers, with a cancel button.

**Watch for:** `BuildJob = -1` means "roads" today, also in old saves; crossing roads that share cells; `GoRound`; `SideView.RoadsPlanned` and the computer opponent's `AssignRoads`, which should keep working unchanged.

**Tests:** two roads, engineers on the second build the second; two crews at once; cancel one, the other goes on; a shared cell is paid for once. In-game, `engineers`.

**As built (2026-12-22):** `sim.Roads(owner)` lists `RoadWork` jobs with `Id`, `Queue` and `Length`; `FindRoad`, `CancelRoad`, `RoadsAt`, `PlannedRoad`. The Delete key cancels a selected road.
- A road with nobody on it gets a free engineer by itself. Each segment of a shift-chained road is a road of its own.
- **For S6:** `Unit.BuildJob` can be a road's id: use `sim.RoadOf(unit)` to tell. `AssignBuild` still refuses a finished building. A new kind of selection must clear `PlayerInput.RoadId`.

## S5 The supply line panel

**Needs O1.** Rebuild the panel in `Hud.Routes.cs` for what O1 made: a row of vehicle slots, and for each hauler a good out and a good back, chosen from a dropdown (UI_GUIDE.md, section 7; this also
closes the known gap about the goods popup). For each good and direction a "wait until full" switch and a maximum. The two directions must read at a glance: from, to, and arrows with goods on them.
The status line names what is waited for. `RouteLines.cs` colors a line by its goods; with several, use a neutral color and icons.

**Tests:** in-game, `base` and `companies`: set two goods out and one back, switch on waiting, remove a truck. The panel fits at 1920×1080 with 7 vehicles.

**As built (2026-12-22):** one column per vehicle in `Hud.Routes.cs` (`VehicleColumn`); all lists are one `Dropdown` (`OpenList`, `ListRow`, `CloseList`). New in the simulation: `RemovePlace`, `CantLoad`.
- **For S8:** the add list offers every tender as support by itself. `VehicleColumn` assumes that a support vehicle has one good: its icon and tooltip need a case for two. For a company's line, see `Carries`.

## S6 Engineers repair buildings

**Build:**
1. `Building.LastHit` and `Unit.LastFight` (the tick of the last hit, for units also of the last shot), set in `BattleSim.Combat.cs`. S7, S8 and O2 use them.
2. `repairSteel` in `buildings.json`: the steel for a repair from 0 to 100%. Without it a building can't be repaired: the headquarters has none.
3. An engineer carries 20 steel, taken from a base, and shows it. Right-click a damaged building to repair it; health rises as steel is used. Empty, it refills at the nearest base with steel and comes back.
   Several engineers on one building are faster, with the same diminishing return as building.
4. Refusals say why: "A headquarters can't be repaired", "Under fire", "No steel at a base".

| Building | `repairSteel` | Building | `repairSteel` |
|---|---|---|---|
| Generator | 6 | Refinery | 30 |
| Oil well, iron and copper mine | 8 | Steel mill, electronics, chemical plant | 25 |
| Rare earth mine | 10 | Munitions, drone factory | 30 |
| Warehouse | 12 | Vehicle plant | 40 |
| Forward Operating Base, machine shop | 20 | Vehicle Repair Depot (S7) | 25 |

**None may be above half the steel price**, because tearing down returns half: above it, rebuilding is cheaper. Make that a test over all buildings.

**Tests:** cost in proportion to damage; the 10 seconds; refill and return; the headquarters refused; an oil well far cheaper than a vehicle plant.

**As built (2026-12-22):** `UnderFire`, `RepairSteel`, `RepairCost`, `RepairRefusal`, `Repairers`, `TickRepairs` and `FetchSteel` in `BattleSim.Engineers.cs`; the figures are in `rules.json`, `construction`.
- One engineer takes a building's construction time for 0 to 100%; up to four add up in a straight line, as construction does (it has no diminishing return).
- An engineer's steel is `Unit.Store`, though it isn't a tender. It ignores the player's "keep" minimum, as tankers do. `Unit.LastFight` is set by a shot, a drone launch and a hit.
- **For S7:** the price test requires `repairSteel` on every buildable building. **For O3:** `AssignBuild` on a damaged building is enough; fetching steel is automatic. Nothing starts a repair by itself.

## S7 Vehicle Repair Depot

**Build:** a building in the base category, 50 steel and 20 parts, that must stand in a base's reach. It keeps up to 60 steel and 40 parts, which it draws from its base like a factory's inputs (`ExchangeGoods` only knows
recipes and generator fuel, so it needs its own rule). It repairs two vehicles at once, to 100%. Idle damaged vehicles in the base's reach come by themselves; others can be sent with a right-click.

Add `repairSeconds` to `units.json`, the time from 0 to 100% **in the field**. The depot takes a third of it. The price is half the vehicle's steel and parts, in proportion to the health restored. Electronics aren't needed.

| Vehicle | `repairSeconds` | Vehicle | `repairSeconds` |
|---|---|---|---|
| Main battle tank | 120 | Engineer, tanker, supply truck, field maintenance | 60 |
| Mobile command post | 100 | Recon vehicle, cargo truck | 45 |
| Drone launch vehicle | 90 | Armed robot | 40 |

**Watch for:** a draw that empties the base below the player's set minimums; trucks at work on a line (leave them alone); a vehicle that is given an order while in the bay.

**Tests:** two at once, a third waits; price and time for a tank and a robot; stops without steel or parts and says so; in-game, `base`.

**As built (2026-12-22):** `BattleSim.VehicleRepairs.cs`. `RepairVehicle(ref u, ref steel, ref parts, limit, speed)` is one tick of the rule, for any repairer; `VehicleRepairCost`, `InFight`, `SendToRepair`,
`AtDepot`, `Coming`. Every order calls `LeaveDepot`. The figures are in `buildings.json` (`repair`), `units.json` (`repairSeconds`) and `rules.json` (`vehicleRepair`).
- Any damage is enough to come by itself (`Idle`); company vehicles come too once their march is over, and go back to where they stood. One ordered out isn't fetched again until it is hit, leaves the reach or is sent.
- **For S8:** call `RepairVehicle` with limit 0.75 and speed 1; leave vehicles with `RepairAt != 0` to the depot; the new vehicle needs `repairSeconds` 60.
- **For O3:** the opponent's own orders take vehicles out of a depot, so its withdrawals may need `SendToRepair`.

## S8 Field Maintenance Vehicle

**Build:** a support vehicle, role `maintenance`, 14 steel and 12 parts, made at the headquarters and wherever tankers are. It carries 30 steel and 25 parts, enough for about three tanks from 25% to 75%.
- `TenderDef` has one good and `Unit.Store` one amount: this vehicle needs two. Extend them without changing tankers and supply trucks.
- It repairs one vehicle at a time within 45 m, the worst first, up to 75%, and only while both stand still. Never itself.
- Out of either good, it goes to the nearest base that has both, fills up, and returns to its company, convoy or place.
- Company slot with a limit of 2 (`Hud.Companies.cs`, `CompanyLimit`); in a convoy's support slot from O1. Selected, it shows both stocks and what it is repairing.
- Icon `unit_field_maintenance_vehicle.svg` with its `.import`, drawn by the rules in UI_GUIDE.md, section 6; add it to the support vehicles in `campaign/rules.json`.

**Tests:** stops at 75%; one at a time; a tank takes longer than a robot; refills and returns; no base has both, so it waits and says so; the company limit; a convoy with one. In-game, `companies`.

**As built (2026-12-22):** `TenderDef.Good2`, `Capacity2`, `RepairsTo`; saved `Unit.Store2` and `Unit.Patient`; `FieldRepair`, `IsRepairer`, `TenderEmpty`, `CanRefill` in `BattleSim.Tenders.cs`. It stays with a vehicle until done; two take
different ones. It travels with its company and is never part of the company's supply convoy.
- In a convoy it fills up at the ends of its line. Where an end can't give it what it is out of, it goes from there to the nearest base with both goods and back to the start of the line, while the convoy runs on without it (built with
  O2, `FillsUpElsewhere`). Docked, it also repairs what is docked with it.
- **For O2:** repairs need both vehicles idle within 45 m, and the patient out of a fight for 10 seconds. No vehicle should drive to one that is empty (`TenderEmpty`) or away to refill (`Resupplying`). Where a Vehicle
  Repair Depot would take the same vehicle (`Idle` in `BattleSim.VehicleRepairs.cs`), one of the two has to win.
- **For O3:** once a company has one, repairs and refills go by themselves; it only has to be built (`ai.json`).

---

# Haiku tasks

## H1 Rename the forward depot

Only what people read changes. **The id `depot` stays** in data, code, saves and asset names.

1. `buildings.json`: the name becomes "Forward Operating Base". In running text "forward operating base", and "FOB" only where space is short (say it in full in the tooltip).
2. Texts in `PlayerInput.cs`, `Hud.cs`, `Hud.Goal.cs`, `Hud.Result.cs`, `CommanderView.cs`, `CampaignScreen.Turn.cs`, `CampaignScreen.Military.cs`, `BattleSim.cs`, `BattleSim.Convoys.cs`,
   `BattleSim.Drones.cs`, and the log texts in `Ai/AssaultHandler.cs`, `Staging.cs`, `Logistics.cs`, `RaidHandler.cs`.
3. The docs, except finished records (`AI_TASKS.md`, `PHASE3.md`, `PHASE4.md`). List this file in `CLAUDE.md`.

**Watch for:** `AssaultHandler.cs` **compares** texts such as "the forward depot couldn't be begun": change both places. `AiTests.cs` (about lines 1545 to 1600) and `InputTest.cs:463` look for the old words.
`Ai/Words.cs` turns "their …" into "your …". "Flooding at the depots" in `events.json` means home stores: leave it.

**Done when** a search for "depot" in texts finds only ids, records, that event and the Vehicle Repair Depot, all tests pass, and a screenshot shows that the longer name fits the build menu and panels.

## H2 Faster mines, mills and machine shops

**Tried on 2026-12-22** on a copy of the project: six duels of 60 minutes each, averages per side.

| | Today | 25% faster | 50% faster |
|---|---|---|---|
| Vehicles built | 83 | 98 | 98 |
| Vehicles lost | 48 | 60 | 53 |
| Buildings at the end | 26.9 | 28.3 | 29.9 |

**Use 25%.** It gives about 17% more vehicles; 50% gives no more, so something else is the limit by then (electronics is the likely one, not checked). Six duels
show the direction, not exact figures. Repairs weren't in the trial.

**Build:** in `recipes.json`, `extract_iron` from 10 to 8 seconds, `make_steel` from 20 to 16, `make_parts` from 15 to 12. Nothing else: the three stay in step.

| Building, per minute | Today | New |
|---|---|---|
| Iron mine | 30 ore | 37.5 ore |
| Steel mill | 30 ore to 18 steel | 37.5 ore to 22.5 steel |
| Machine shop | 16 steel to 12 parts | 20 steel to 15 parts |

Then the tables in `AI_OPPONENT.md` section 6 and the facility table in `PHASE4.md` (steel 1,350 and parts 900 a turn).

**Seven tests fail with it.** Four in `CampaignTests.cs` compare with fixed figures and get the new ones: `AFacilityLevelMakesATurnsWorthOfItsBattleBuilding`, `ADamagedFacilityMakesLess`,
`ShortInputsGoToHighPriorityFirst`, `FacilitiesBurnFuelForPower`. For the other three, find out **why** first: `TheChainSearchNeverLoops`, `PowerShortageSlowsProduction`, `LocalNationsNeverAttack`. If the
rule itself is broken and not just a figure or the timing in the test, stop and pass that test to Sonnet.

**The campaign gets faster too**, because it uses the same recipes. In the trial `campaigns --check` went from 15 to 11 of 16 wars ending between turns 25 and 60 (needs 12). Report the figure and leave it: O4 settles it.
("Regions change hands" misses its limit by one today already, a known miss.)

**As built (2026-12-22):** `campaigns --check` gives 8 at least for "Regions change hands" (needs 10; 9 before).
- `LocalNationsNeverAttack` failed because of an older fault that the new figures brought out: a local nation's force that lost its region fell back into an ally's land. It is now lost when it has no land of its
  own beside it (`Take` in `CampaignSim.Operations.cs`).
- **For O4: `duel --check=3` misses since H2.** The opening finished by minute 15 in 6 of 8 battles (needs 7), and in 34 of 40 (needs 35) over seeds 1 to 40 of 20 minutes; before O1 it was 37, with O1 and S4 35.
  In the two late battles looked at (seeds 3 and 7) the opponent had ordered the whole opening by minutes 7.7 and 3.6. The check wants everything standing at once, and some had been lost by then.
  Vehicles lost by minute 20 went from 2.8 to 4.9 a side. The limit is unchanged.

## H3 Closing the docs

Go through `DESIGN.md`, `UNITS.md`, `AI_OPPONENT.md`, `UI_GUIDE.md`, `CAMPAIGN.md` and `README.md` (keys) and make them agree with what was built: convoys, repairs, the two new units, alerts, the top bar, the production table.
Correct "Nothing repairs vehicles" where it still stands. Report contradictions between code and docs; don't decide them.

**As built (2026-12-22):** the documents already agreed with the game but for three lines, corrected in `DESIGN.md`, `AI_OPPONENT.md` and `UNITS.md`. `CLAUDE.md` has two outdated statements, left to the user: generated models exist for every
vehicle except the Field Maintenance Vehicle, and check 5's first assault is no longer on time (10 of 16, needs 12).
